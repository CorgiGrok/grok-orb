"""Read-only chat history for the hub, from the Grok Bot search index.

Source: <dataDir>/search-index.db (tables messages, media).
Opened read-only (mode=ro).
"""
import hashlib
import os
import re
import sqlite3
import threading
from pathlib import Path

from config import C

DATA = C["data_dir"]
DB = DATA / "search-index.db" if DATA else None
AGENTS = DATA / "agents" if DATA else None

USER_ID = re.compile(r"^t\d+u$")
BOT_ID = re.compile(r"^(t\d+s\d+|tbs\d+)$")

# User-role rows in a main chat that another bot or agent wrote, not the user.
# The index has no sender column, so these rows are judged by relay phrasing.
_names = "|".join(re.escape(n) for b in C["bots"].values() for n in {b["name"], b["name"].replace("_", " ")})
RELAY = re.compile(
    r"^\s*(?:"
    r"welcome to the team"
    r"|quick add-on from"
    r"|quick request from"
    r"|sent!|sent the"
    r"|i have the .* ready to send"
    r"|the call ended"
    r"|heads-up:"
    r"|(?:" + _names + r") here\b"
    r")",
    re.I,
)

FILE_PATH = re.compile(r"(?<![\w/])/(?:workspace|home|tmp|mnt|Users|root|opt|var|etc)(?:/\S*)?")
PREFIX = re.compile(r"^\s*\[(?:Sent from|In reply to|Sent via)[^\]]*\]\s*", re.I)
HIDDEN = re.compile(r"\[GROK_BOT_HIDDEN_PROMPT\]|<system_reminder>|GROK_BOT_HIDDEN", re.I)

_lock = threading.Lock()
_cache = {}  # bot -> (stamp, messages)
_media = {}  # token -> (path, mime)


def available():
    return DB is not None and DB.is_file()


def connect():
    return sqlite3.connect(DB.as_uri() + "?mode=ro", uri=True, timeout=2)


def _stamp():
    out = []
    for suffix in ("", "-wal"):
        try:
            st = os.stat(str(DB) + suffix)
            out.append((st.st_mtime_ns, st.st_size))
        except OSError:
            out.append(None)
    return tuple(out)


def _redact(m):
    s = m.group(0)
    return "[file]" + s[len(s.rstrip(".,;:!?)")):]


def clean_user(text):
    prev = None
    while prev != text:
        prev = text
        text = PREFIX.sub("", text)
    return text.strip()


def _dims_index(attachments):
    try:
        from PIL import Image
    except ImportError:
        return {}
    out = {}
    for p in attachments:
        if not p.lower().endswith((".png", ".jpg", ".jpeg", ".gif", ".webp")):
            continue
        try:
            with Image.open(p) as im:
                out.setdefault(im.size, []).append(p)
        except Exception:
            continue
    return out


def _resolve_images(bot, rows):
    if not rows:
        return {}
    folder = (AGENTS / bot / "attachments").resolve()
    attachments = [
        str(p) for p in sorted(folder.glob("*"))
        if p.is_file() and p.resolve().parent == folder
    ] if AGENTS else []
    by_hash = {os.path.basename(p).split(".")[0]: p for p in attachments}
    dims = None
    found = {}
    for entry_id, file_name, ext, mime, ts, w, h in rows:
        path = None
        stem = os.path.splitext(file_name or "")[0]
        if re.fullmatch(r"[0-9a-f]{64}", stem):
            path = by_hash.get(stem)
        if path is None and file_name and "/" not in file_name and "\\" not in file_name:
            for cand in attachments:
                if os.path.basename(cand) == file_name:
                    path = cand
                    break
        if path is None and w and h:
            if dims is None:
                dims = _dims_index(attachments)
            same = dims.get((w, h), [])
            if len(same) == 1:
                path = same[0]
            else:
                near = [p for p in same if abs(os.path.getmtime(p) - ts / 1000) <= 90]
                if len(near) == 1:
                    path = near[0]
        if path is None or not os.access(path, os.R_OK):
            continue
        mime_type = mime if mime and mime.startswith("image/") else {
            ".png": "image/png", ".jpg": "image/jpeg", ".jpeg": "image/jpeg",
            ".gif": "image/gif", ".webp": "image/webp",
        }.get(os.path.splitext(path)[1].lower())
        if not mime_type:
            continue
        token = hashlib.sha256(f"{bot}:{path}".encode()).hexdigest()[:32]
        _media[token] = (path, mime_type)
        found.setdefault(entry_id, []).append(f"api/media/{token}")
    return found


def load_chat(bot):
    """Visible main-chat messages for bot, oldest first. Cached by db/wal mtime."""
    if not available():
        return []
    stamp = _stamp()
    with _lock:
        hit = _cache.get(bot)
        if hit and hit[0] == stamp:
            return hit[1]
    con = connect()
    try:
        rows = con.execute(
            "select entry_id, role, timestamp_ms, body from messages "
            "where agent_id=? and in_main_chat=1 order by timestamp_ms, seq",
            (bot,),
        ).fetchall()
        media = con.execute(
            "select entry_id, file_name, ext, mime, timestamp_ms, width, height from media "
            "where agent_id=? and kind='image' order by timestamp_ms",
            (bot,),
        ).fetchall()
    finally:
        con.close()

    kept = []
    for entry_id, role, ts, body in rows:
        if not isinstance(body, str):
            continue
        if role == "user" and USER_ID.match(entry_id):
            if RELAY.search(body):
                continue
            text, who = clean_user(body), "user"
        elif role == "assistant" and BOT_ID.match(entry_id):
            text, who = body.strip(), "bot"
        else:
            continue  # agent-to-agent traffic, voice leftovers, notices
        if not text or HIDDEN.search(text):
            continue
        text = FILE_PATH.sub(_redact, text)
        kept.append({"id": entry_id, "role": who, "text": text, "ts": ts, "images": []})

    images = _resolve_images(bot, media)
    if images:
        by_id = {m["id"]: m for m in kept}
        for entry_id, urls in images.items():
            target = by_id.get(entry_id)
            if target is None:
                m = re.match(r"^(t\d+u)a\d+$", entry_id)
                if m:
                    target = by_id.get(m.group(1))
            if target is not None:
                target["images"].extend(urls)

    with _lock:
        _cache[bot] = (stamp, kept)
    return kept


def media_file(token):
    return _media.get(token)


# ---- newest bot message across all bots, for the desktop orb ----

BOT_LOOK = {bid: (b["name"], b["color"]) for bid, b in C["bots"].items()}


def plain_text(text):
    """Markdown to plain text: links keep their label, markers and fences go."""
    text = re.sub(r"```[^\n]*\n?", "", text)
    text = re.sub(r"!\[([^\]]*)\]\([^)]*\)", r"\1", text)
    text = re.sub(r"\[([^\]]+)\]\([^)]*\)", r"\1", text)
    text = re.sub(r"\[([^\]]+)\]\[[^\]]*\]", r"\1", text)
    text = re.sub(r"(?m)^\s{0,3}#{1,6}\s+", "", text)
    text = re.sub(r"(?m)^\s{0,3}>\s?", "", text)
    text = re.sub(r"(?m)^\s*(?:[-*+]|\d+[.)])\s+", "", text)
    text = re.sub(r"(?m)^\s*(?:[-*_]\s*){3,}$", "", text)
    text = re.sub(r"\*\*(.+?)\*\*", r"\1", text, flags=re.S)
    text = re.sub(r"__(.+?)__", r"\1", text, flags=re.S)
    text = re.sub(r"~~(.+?)~~", r"\1", text, flags=re.S)
    text = re.sub(r"(?<![\w*])\*(?!\s)(.+?)(?<!\s)\*(?![\w*])", r"\1", text)
    text = re.sub(r"(?<![\w_])_(?!\s)(.+?)(?<!\s)_(?![\w_])", r"\1", text)
    text = text.replace("`", "")
    return re.sub(r"\s+", " ", text).strip()


def latest_bot_message():
    """Newest visible bot-written message across all configured bots, or None."""
    best = None
    for bot, (name, color) in BOT_LOOK.items():
        for m in reversed(load_chat(bot)):
            if m["role"] != "bot":
                continue
            text = plain_text(m["text"])
            if not text and m["images"]:
                text = "[image]"
            if not text:
                continue
            if best is None or m["ts"] > best["ts"]:
                best = {
                    "bot_id": bot,
                    "name": name,
                    "color_hex": color,
                    "text": text,
                    "ts": m["ts"],
                    "id": bot + ":" + m["id"],
                }
            break
    return best
