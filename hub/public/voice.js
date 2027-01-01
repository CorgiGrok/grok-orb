// Voice mode: push-to-talk speech in, spoken replies out.
(() => {
  const overlay = document.getElementById("voice");
  const stateEl = document.getElementById("voiceState");
  const liveEl = document.getElementById("voiceLive");
  const hintEl = document.getElementById("voiceHint");
  const micBtn = document.getElementById("voiceMic");
  const autoEl = document.getElementById("voiceAuto");
  const SR = window.SpeechRecognition || window.webkitSpeechRecognition;

  let bot = null;
  let state = "idle";
  let rec = null;
  let finalText = "";
  let silenceTimer = 0;
  let waitTimer = 0;
  let pollTimer = 0;
  let waitStart = 0;
  let baseline = null;   // ts of latest bot message before our send
  let audio = null;
  let ttsAvailable = null;

  function setState(s, label) {
    state = s;
    overlay.dataset.state = s;
    stateEl.textContent = label;
  }

  // ---- text cleanup for speech ----
  function speakable(md) {
    let t = md;
    t = t.replace(/!\[[^\]]*\]\([^)]*\)/g, "");
    t = t.replace(/\[([^\]]+)\]\((https?:\/\/[^)]+)\)/g, "$1");
    t = t.replace(/https?:\/\/\S+/g, (u) => (u.length > 30 ? "a link" : u.replace(/^https?:\/\/(www\.)?/, "").split("/")[0]));
    t = t.replace(/`{1,3}([^`]*)`{1,3}/g, "$1");
    t = t.replace(/(\*\*|__)(.*?)\1/g, "$2");
    t = t.replace(/(\*|_)(.*?)\1/g, "$2");
    t = t.replace(/^\s{0,3}#{1,6}\s+/gm, "");
    t = t.replace(/^\s*[-*•]\s+/gm, "");
    t = t.replace(/\[file\]/g, "a file");
    t = t.replace(/\s+/g, " ").trim();
    if (t.length > 600) {
      let cut = t.slice(0, 600);
      const stop = Math.max(cut.lastIndexOf(". "), cut.lastIndexOf("! "), cut.lastIndexOf("? "));
      if (stop > 300) cut = cut.slice(0, stop + 1);
      t = cut + " The rest is in the chat.";
    }
    return t;
  }

  // ---- speech out ----
  function stopSpeaking() {
    if (audio) { audio.pause(); audio = null; }
    if (window.speechSynthesis) speechSynthesis.cancel();
  }

  function speakBrowser(text) {
    return new Promise((resolve) => {
      if (!window.speechSynthesis) return resolve();
      const u = new SpeechSynthesisUtterance(text);
      const f = { pitch: bot.browserPitch ?? 1, rate: bot.browserRate ?? 1 };
      u.pitch = f.pitch; u.rate = f.rate; u.lang = "en-US";
      const voices = speechSynthesis.getVoices().filter((v) => v.lang.startsWith("en"));
      if (voices.length) {
        const idx = Math.abs([...bot.id].reduce((a, c) => a + c.charCodeAt(0), 0)) % voices.length;
        u.voice = voices[idx];
      }
      u.onend = resolve; u.onerror = resolve;
      speechSynthesis.speak(u);
    });
  }

  async function speak(text) {
    if (!text) return;
    if (ttsAvailable !== false) {
      try {
        const res = await fetch("api/tts", {
          method: "POST", headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ bot: bot.id, text }),
        });
        if (res.ok && (res.headers.get("Content-Type") || "").startsWith("audio/")) {
          ttsAvailable = true;
          const url = URL.createObjectURL(await res.blob());
          await new Promise((resolve) => {
            audio = new Audio(url);
            audio.onended = resolve; audio.onerror = resolve;
            audio.play().catch(resolve);
          });
          URL.revokeObjectURL(url);
          audio = null;
          return;
        }
        if (res.status === 503) ttsAvailable = false;
      } catch { /* fall through */ }
    }
    await speakBrowser(text);
  }

  // ---- speech in ----
  function stopListening() {
    clearTimeout(silenceTimer);
    if (rec) { try { rec.stop(); } catch {} }
  }

  function listen() {
    if (!bot) return;
    if (!SR) {
      setState("error", "Voice input isn't available");
      liveEl.textContent = "This browser doesn't support speech recognition. Try Chrome.";
      return;
    }
    if (!window.isSecureContext) {
      setState("error", "Mic needs HTTPS");
      liveEl.textContent = "Open the hub over https to use the microphone.";
      return;
    }
    stopSpeaking();
    finalText = "";
    liveEl.textContent = "";
    rec = new SR();
    rec.lang = "en-US";
    rec.interimResults = true;
    rec.continuous = true;
    let heard = false;
    rec.onresult = (e) => {
      let interim = "";
      finalText = "";
      for (const r of e.results) {
        if (r.isFinal) finalText += r[0].transcript + " ";
        else interim += r[0].transcript;
      }
      heard = true;
      liveEl.textContent = (finalText + interim).trim();
      clearTimeout(silenceTimer);
      silenceTimer = setTimeout(() => stopListening(), 1800);
    };
    rec.onerror = (e) => {
      if (e.error === "not-allowed" || e.error === "service-not-allowed") {
        setState("error", "Microphone blocked");
        liveEl.textContent = "Allow microphone access for this site in Chrome, then try again.";
      } else if (e.error !== "no-speech" && e.error !== "aborted") {
        liveEl.textContent = "Didn't catch that. Tap the mic to try again.";
      }
    };
    rec.onend = () => {
      clearTimeout(silenceTimer);
      rec = null;
      if (!bot || state !== "listening") return;
      const text = (finalText || liveEl.textContent).trim();
      if (text) sendVoice(text);
      else {
        setState("ready", "Ready");
        if (!heard) liveEl.textContent = "Didn't hear anything. Tap the mic to talk.";
      }
    };
    try {
      rec.start();
      setState("listening", "Listening");
      hintEl.textContent = "Talk now. It sends when you pause.";
      silenceTimer = setTimeout(() => { if (!heard) stopListening(); }, 8000);
    } catch {
      setState("ready", "Ready");
    }
  }

  async function fetchChat() {
    const res = await fetch(`api/chat?bot=${encodeURIComponent(bot.id)}&limit=20`, { cache: "no-store" });
    if (!res.ok) throw new Error("chat");
    return res.json();
  }

  async function sendVoice(text) {
    const b = bot;
    setState("sending", "Sending");
    hintEl.textContent = "";
    try {
      const msgs = await fetchChat();
      const bots = msgs.filter((m) => m.role === "bot");
      baseline = bots.length ? bots[bots.length - 1].ts : 0;
    } catch { baseline = 0; }
    try {
      const res = await fetch("api/send", {
        method: "POST", headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ bot: b.id, message: text }),
      });
      const data = await res.json().catch(() => ({}));
      if (!(res.ok && data.ok)) {
        setState("ready", "Not sent");
        liveEl.textContent = data.error || "Couldn't send. Tap the mic to try again.";
        return;
      }
    } catch {
      setState("ready", "Not sent");
      liveEl.textContent = "Hub server unreachable.";
      return;
    }
    if (bot !== b) return;
    setState("waiting", `Waiting for ${b.name}`);
    waitStart = Date.now();
    clearTimeout(waitTimer);
    waitTimer = setTimeout(() => {
      if (state === "waiting") liveEl.textContent = `No reply from ${b.name} yet. Still checking.`;
    }, 90000);
    pollReply();
  }

  async function pollReply() {
    clearTimeout(pollTimer);
    if (!bot || state !== "waiting") return;
    try {
      const msgs = await fetchChat();
      const reply = msgs.find((m) => m.role === "bot" && m.ts > baseline);
      if (reply) {
        clearTimeout(waitTimer);
        setState("speaking", "Speaking");
        liveEl.textContent = reply.text;
        await speak(speakable(reply.text));
        if (!bot || state !== "speaking") return;
        setState("ready", "Ready");
        liveEl.textContent = "";
        hintEl.textContent = "Tap the mic and talk.";
        if (autoEl.checked) listen();
        return;
      }
    } catch { /* keep polling */ }
    pollTimer = setTimeout(pollReply, 3000);
  }

  // ---- open / close ----
  async function openVoice() {
    const id = document.getElementById("chat").dataset.bot;
    bot = BOTS.find((b) => b.id === id) || null;
    if (!bot) return;
    overlay.style.setProperty("--c", bot.color);
    document.getElementById("voiceName").textContent = bot.name;
    document.getElementById("voiceAvatar").src = bot.avatar;
    liveEl.textContent = "";
    hintEl.textContent = "Tap the mic and talk.";
    setState("ready", "Ready");
    overlay.hidden = false;
    requestAnimationFrame(() => overlay.classList.add("show"));
    if (ttsAvailable === null) {
      try { ttsAvailable = (await (await fetch("api/tts/status")).json()).available; } catch { ttsAvailable = false; }
    }
  }

  function closeVoice() {
    bot = null;
    stopListening();
    stopSpeaking();
    clearTimeout(waitTimer); clearTimeout(pollTimer); clearTimeout(silenceTimer);
    overlay.classList.remove("show");
    setTimeout(() => { if (!bot) overlay.hidden = true; }, 200);
    state = "idle";
  }

  document.getElementById("voiceOpen").addEventListener("click", openVoice);
  document.getElementById("voiceHang").addEventListener("click", closeVoice);
  micBtn.addEventListener("click", () => {
    if (state === "listening") { stopListening(); return; }
    if (state === "speaking") { stopSpeaking(); setState("ready", "Ready"); return; }
    if (state === "waiting" || state === "sending") return;
    listen();
  });
  document.addEventListener("keydown", (e) => {
    if (e.key === "Escape" && bot) { e.stopImmediatePropagation(); closeVoice(); }
  }, true);
  document.getElementById("chatClose").addEventListener("click", () => { if (bot) closeVoice(); });
})();
