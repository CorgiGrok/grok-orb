// Per-bot chat panel. Reads /api/chat, sends through /api/send.
(() => {
  const panel = document.getElementById("chat");
  const backdrop = document.getElementById("chatBackdrop");
  const log = document.getElementById("chatLog");
  const jump = document.getElementById("chatJump");
  const form = document.getElementById("chatForm");
  const input = document.getElementById("chatInput");
  const sendBtn = document.getElementById("chatSend");
  const POLL_MS = 8000;
  const LIMIT = 60;

  let current = null;      // bot
  let timer = 0;
  let rendered = "";       // signature of what's on screen
  let pending = [];        // optimistic sends: {text, ts, state}
  let lastFocus = null;

  const timeFmt = new Intl.DateTimeFormat("en-US", {
    hour: "numeric", minute: "2-digit",
  });
  const dayFmt = new Intl.DateTimeFormat("en-US", {
    weekday: "short", month: "short", day: "numeric",
  });
  const dayKeyFmt = new Intl.DateTimeFormat("en-CA", {
    year: "numeric", month: "2-digit", day: "2-digit",
  });

  // ---- safe light markdown ----
  function inline(parent, text) {
    const re = /(`[^`\n]+`)|(\*\*[^*\n]+\*\*)|(\[[^\]\n]+\]\(https?:\/\/[^\s)]+\))|(https?:\/\/[^\s<>"')\]]+)/g;
    let last = 0;
    for (const m of text.matchAll(re)) {
      if (m.index > last) parent.appendChild(document.createTextNode(text.slice(last, m.index)));
      const tok = m[0];
      if (m[1]) {
        const c = document.createElement("code");
        c.textContent = tok.slice(1, -1);
        parent.appendChild(c);
      } else if (m[2]) {
        const b = document.createElement("strong");
        inline(b, tok.slice(2, -2));
        parent.appendChild(b);
      } else {
        const a = document.createElement("a");
        let label = tok, href = tok;
        if (m[3]) {
          const k = tok.indexOf("](");
          label = tok.slice(1, k);
          href = tok.slice(k + 2, -1);
        } else {
          href = tok.replace(/[.,;:!?]+$/, "");
          label = href;
        }
        a.href = href;
        a.target = "_blank";
        a.rel = "noopener noreferrer";
        a.textContent = label;
        parent.appendChild(a);
        if (label === href && tok.length > href.length) parent.appendChild(document.createTextNode(tok.slice(href.length)));
      }
      last = m.index + tok.length;
    }
    if (last < text.length) parent.appendChild(document.createTextNode(text.slice(last)));
  }

  function renderMarkdown(el, text) {
    const lines = text.replace(/\r/g, "").split("\n");
    let list = null;
    let para = null;
    const flushPara = () => { para = null; };
    for (const line of lines) {
      const ul = line.match(/^\s*[-*•]\s+(.*)$/);
      const ol = line.match(/^\s*\d+[.)]\s+(.*)$/);
      if (ul || ol) {
        const kind = ul ? "ul" : "ol";
        if (!list || list.tagName.toLowerCase() !== kind) {
          list = document.createElement(kind);
          el.appendChild(list);
        }
        const li = document.createElement("li");
        inline(li, (ul || ol)[1]);
        list.appendChild(li);
        para = null;
        continue;
      }
      list = null;
      if (!line.trim()) { para = null; if (el.lastChild) el.lastChild.classList?.add("gap"); continue; }
      if (!para) {
        para = document.createElement("p");
        el.appendChild(para);
      } else {
        para.appendChild(document.createElement("br"));
      }
      inline(para, line);
    }
    flushPara();
  }

  // ---- rendering ----
  function nearBottom() {
    return log.scrollHeight - log.scrollTop - log.clientHeight < 80;
  }

  function bubble(msg) {
    const row = document.createElement("div");
    row.className = "msg " + (msg.role === "user" ? "me" : "bot") + (msg.state ? " " + msg.state : "");
    const b = document.createElement("div");
    b.className = "bubble";
    if (msg.text) renderMarkdown(b, msg.text);
    for (const src of msg.images || []) {
      const img = document.createElement("img");
      img.src = src;
      img.alt = "Attached image";
      img.loading = "lazy";
      b.appendChild(img);
    }
    row.appendChild(b);
    const meta = document.createElement("div");
    meta.className = "meta";
    if (msg.state === "sending") meta.textContent = "Sending…";
    else if (msg.state === "failed") meta.textContent = "Not sent";
    else if (msg.state === "sent") meta.textContent = "Sent · " + timeFmt.format(msg.ts);
    else meta.textContent = timeFmt.format(msg.ts);
    row.appendChild(meta);
    return row;
  }

  function draw(msgs) {
    const stick = nearBottom() || !rendered;
    const prevHeight = log.scrollHeight;
    const prevTop = log.scrollTop;
    log.replaceChildren();
    if (!msgs.length && !pending.length) {
      const e = document.createElement("p");
      e.className = "chat-empty";
      e.textContent = "No messages yet.";
      log.appendChild(e);
    }
    let day = "";
    for (const m of msgs) {
      const k = dayKeyFmt.format(m.ts);
      if (k !== day) {
        day = k;
        const d = document.createElement("div");
        d.className = "day";
        d.textContent = dayFmt.format(m.ts);
        log.appendChild(d);
      }
      log.appendChild(bubble(m));
    }
    for (const p of pending) log.appendChild(bubble(p));
    if (stick) {
      log.scrollTop = log.scrollHeight;
      jump.hidden = true;
    } else {
      log.scrollTop = prevTop + (log.scrollHeight - prevHeight) * 0;
      jump.hidden = false;
    }
  }

  function reconcile(msgs) {
    // Drop optimistic copies once the real message shows up.
    pending = pending.filter((p) => {
      if (p.state === "failed") return true;
      return !msgs.some((m) => m.role === "user" && m.ts >= p.ts - 5000 && m.text.trim() === p.text.trim());
    });
  }

  let lastMsgs = [];
  async function refresh() {
    if (!current) return;
    const bot = current;
    try {
      const res = await fetch(`api/chat?bot=${encodeURIComponent(bot.id)}&limit=${LIMIT}`, { cache: "no-store" });
      if (!res.ok) throw new Error("bad status");
      const msgs = await res.json();
      if (current !== bot) return;
      reconcile(msgs);
      const sig = JSON.stringify([msgs.map((m) => [m.role, m.ts, m.text, m.images]), pending]);
      if (sig !== rendered) {
        const first = !rendered;
        lastMsgs = msgs;
        draw(msgs);
        rendered = sig;
        if (first) log.scrollTop = log.scrollHeight;
      }
    } catch {
      if (!rendered) {
        log.replaceChildren();
        const e = document.createElement("p");
        e.className = "chat-empty";
        e.textContent = "Couldn't load this chat.";
        log.appendChild(e);
      }
    }
  }

  function startPolling() {
    stopPolling();
    timer = setInterval(() => { if (!document.hidden) refresh(); }, POLL_MS);
  }
  function stopPolling() { clearInterval(timer); timer = 0; }
  document.addEventListener("visibilitychange", () => {
    if (!document.hidden && current) refresh();
  });

  // ---- open / close ----
  function openChat(bot) {
    current = bot;
    rendered = "";
    pending = [];
    lastFocus = document.activeElement;
    panel.style.setProperty("--c", bot.color);
    document.getElementById("chatAvatar").src = bot.avatar;
    panel.dataset.bot = bot.id;
    document.getElementById("chatName").textContent = bot.name;
    document.getElementById("chatTitle").textContent = bot.title;
    input.placeholder = `Message ${bot.name}…`;
    log.replaceChildren();
    const e = document.createElement("p");
    e.className = "chat-empty";
    e.textContent = "Loading…";
    log.appendChild(e);
    panel.hidden = false;
    backdrop.hidden = false;
    document.body.classList.add("chat-open-lock");
    requestAnimationFrame(() => { panel.classList.add("show"); backdrop.classList.add("show"); });
    refresh();
    startPolling();
    if (window.innerWidth > 600) input.focus({ preventScroll: true });
  }

  function closeChat() {
    if (!current) return;
    current = null;
    stopPolling();
    panel.classList.remove("show");
    backdrop.classList.remove("show");
    document.body.classList.remove("chat-open-lock");
    setTimeout(() => { if (!current) { panel.hidden = true; backdrop.hidden = true; } }, 220);
    if (lastFocus && lastFocus.focus) lastFocus.focus({ preventScroll: true });
  }

  document.getElementById("chatClose").addEventListener("click", closeChat);
  backdrop.addEventListener("click", closeChat);
  document.addEventListener("keydown", (e) => { if (e.key === "Escape" && current) closeChat(); });
  jump.addEventListener("click", () => { log.scrollTo({ top: log.scrollHeight, behavior: "smooth" }); jump.hidden = true; });
  log.addEventListener("scroll", () => { if (nearBottom()) jump.hidden = true; });

  // Cards: Chat button, avatar and name open the chat.
  document.addEventListener("botsloaded", () => {
  for (const card of document.querySelectorAll(".card")) {
    const bot = BOTS.find((b) => b.id === card.dataset.bot);
    if (!bot) continue;
    const open = () => openChat(bot);
    card.querySelector(".chat-open").addEventListener("click", open);
    for (const el of [card.querySelector(".avatar"), card.querySelector(".name")]) {
      el.classList.add("opens-chat");
      el.tabIndex = 0;
      el.setAttribute("role", "button");
      el.setAttribute("aria-label", `Open chat with ${bot.name}`);
      el.addEventListener("click", open);
      el.addEventListener("keydown", (e) => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); open(); } });
    }
  }


  });

  // ---- composer ----
  function autosize() {
    input.style.height = "auto";
    input.style.height = Math.min(input.scrollHeight, 140) + "px";
  }
  input.addEventListener("input", autosize);
  input.addEventListener("keydown", (e) => {
    if (e.key === "Enter" && !e.shiftKey) { e.preventDefault(); form.requestSubmit(); }
  });

  form.addEventListener("submit", async (e) => {
    e.preventDefault();
    if (!current) return;
    const bot = current;
    const text = input.value.trim();
    if (!text) return;
    const p = { role: "user", text, ts: Date.now(), images: [], state: "sending" };
    pending.push(p);
    input.value = "";
    autosize();
    rendered = "";
    draw(lastMsgs);
    sendBtn.disabled = true;
    try {
      const res = await fetch("api/send", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ bot: bot.id, message: text }),
      });
      const data = await res.json().catch(() => ({}));
      if (res.ok && data.ok) {
        p.state = "sent";
      } else {
        p.state = "failed";
        toast(`Not sent to ${bot.name}: ${data.error || "server error " + res.status}`, "fail");
      }
    } catch {
      p.state = "failed";
      toast(`Not sent to ${bot.name}: hub server unreachable.`, "fail");
    } finally {
      sendBtn.disabled = false;
    }
    if (current === bot) {
      rendered = "";
      draw(lastMsgs);
      log.scrollTop = log.scrollHeight;
      setTimeout(refresh, 2500);
    }
  });
})();
