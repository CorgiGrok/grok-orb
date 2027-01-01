// Grok Orb hub front end. Talks only to this local server.
const BOTS = [];

const cards = document.getElementById("cards");
const tpl = document.getElementById("cardTpl");
const toastEl = document.getElementById("toast");
let toastTimer = 0;

function toast(text, kind) {
  toastEl.textContent = text;
  toastEl.dataset.kind = kind;
  toastEl.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { toastEl.hidden = true; }, 4200);
}

async function send(bot, message, button) {
  const text = message.trim();
  if (!text) { toast("Type a prompt first.", "fail"); return false; }
  if (text.length > 2000) { toast("That prompt is over 2000 characters.", "fail"); return false; }
  button.disabled = true;
  try {
    const res = await fetch("api/send", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ bot: bot.id, message: text }),
    });
    const data = await res.json().catch(() => ({}));
    if (res.ok && data.ok) {
      toast(`Sent to ${bot.name}.`, "ok");
      setLink("linked");
      return true;
    }
    toast(`Not sent to ${bot.name}: ${data.error || "server error " + res.status}`, "fail");
    if (data.code === "not_linked") setLink("unlinked");
    return false;
  } catch {
    toast(`Not sent to ${bot.name}: hub server unreachable.`, "fail");
    setLink("offline");
    return false;
  } finally {
    button.disabled = false;
  }
}

function setLink(state) {
  const el = document.getElementById("link");
  el.dataset.state = state;
  document.getElementById("linkText").textContent = {
    linked: "Hub linked", unlinked: "Hub not linked yet", offline: "Hub offline", checking: "Checking link",
  }[state];
}

async function checkLink() {
  try {
    const res = await fetch("api/status");
    const data = await res.json();
    setLink(data.linked ? "linked" : "unlinked");
  } catch {
    setLink("offline");
  }
}

function initialsAvatar(bot) {
  const first = Array.from(bot.name.trim())[0] || "?";
  const escaped = first.replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&apos;" })[c]);
  const svg = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 128 128">' +
    '<rect width="128" height="128" fill="#17132e"/>' +
    '<text x="64" y="66" dominant-baseline="middle" text-anchor="middle" font-family="sans-serif" font-size="64" font-weight="700" fill="' +
    bot.color + '">' + escaped.toUpperCase() + '</text></svg>';
  return "data:image/svg+xml;charset=utf-8," + encodeURIComponent(svg);
}

function renderCards() {
for (const bot of BOTS) {
  const card = tpl.content.firstElementChild.cloneNode(true);
  card.style.setProperty("--c", bot.color);
  card.dataset.bot = bot.id;
  const img = card.querySelector("img");
  img.src = bot.avatar;
  img.alt = bot.name;
  card.querySelector(".name").textContent = bot.name;
  card.querySelector(".title").textContent = bot.title;
  card.querySelector(".role").textContent = bot.role;

  const form = card.querySelector("form");
  const box = form.querySelector("textarea");
  const go = form.querySelector(".go");
  form.addEventListener("submit", async (e) => {
    e.preventDefault();
    if (await send(bot, box.value, go)) box.value = "";
  });
  box.addEventListener("keydown", (e) => {
    if (e.key === "Enter" && !e.shiftKey) { e.preventDefault(); form.requestSubmit(); }
  });

  const quick = card.querySelector(".quick");
  for (const q of bot.quick) {
    const b = document.createElement("button");
    b.type = "button";
    b.className = "chip";
    b.textContent = q;
    b.addEventListener("click", () => send(bot, q, b));
    quick.appendChild(b);
  }
  cards.appendChild(card);
}
}

async function loadBots() {
  try {
    const res = await fetch("api/bots", { cache: "no-store" });
    if (!res.ok) throw new Error("bots unavailable");
    for (const bot of await res.json()) {
      if (!bot.avatar) bot.avatar = initialsAvatar(bot);
      BOTS.push(bot);
    }
    renderCards();
    document.dispatchEvent(new Event("botsloaded"));
  } catch {
    toast("Couldn't load bots from the hub.", "fail");
  }
}

loadBots();
checkLink();
