"""Grok Orb hub server: serves the hub page and forwards prompts to the bot webhook.

The sender key is read from the environment and never printed, logged, written
to disk, or sent to the browser.
"""
import json
import re
import socket
import sys
import urllib.error
import urllib.request
from datetime import datetime, timezone
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import parse_qs, urlparse

from config import C
import chat
import tts
from tts import open_url

ROOT = Path(__file__).resolve().parent
PUBLIC = ROOT / "public"
FAIL_LOG = ROOT / "failed-sends.jsonl"
WEBHOOK = C["webhook_url"]
KEY = C["webhook_secret"]
HOST = C["host"]
PORT = C["port"]
MAX_BODY = 16_384
BOT_IDS = set(C["bots"])
LINKED = bool(WEBHOOK and KEY)
ALLOWED_HOSTS = {"localhost", "127.0.0.1", "::1"} | C["allowed_hosts"]
if HOST not in ("0.0.0.0", "::"):
    ALLOWED_HOSTS.add(HOST.lower().strip("[]"))

NOT_LINKED = "Hub not linked yet"


def log_failure(payload, reason):
    entry = {"at": datetime.now(timezone.utc).isoformat(), "reason": reason, "payload": payload}
    with FAIL_LOG.open("a", encoding="utf-8") as f:
        f.write(json.dumps(entry) + "\n")


def forward(payload):
    """POST payload to the webhook once, 8s timeout. Returns (http_status, ok, error, code)."""
    if not LINKED:
        log_failure(payload, "missing key")
        return 503, False, NOT_LINKED, "not_linked"
    req = urllib.request.Request(
        WEBHOOK,
        data=json.dumps(payload).encode("utf-8"),
        method="POST",
        headers={
            "Content-Type": "application/json",
            "Authorization": "Bearer " + KEY,
            "X-Automation-Key": KEY,
        },
    )
    try:
        with open_url(req, timeout=8) as resp:
            status = resp.status
    except urllib.error.HTTPError as e:
        status = e.code
    except Exception as e:  # timeout, DNS, connection refused
        log_failure(payload, "network: " + type(e).__name__)
        return 502, False, "Couldn't reach the bot service", "network"
    if status == 200:
        return 200, True, "", "ok"
    log_failure(payload, f"webhook status {status}")
    if status in (401, 403):
        return 503, False, NOT_LINKED, "not_linked"
    return 502, False, f"Bot service answered {status}", "upstream"


class Handler(SimpleHTTPRequestHandler):
    server_version = "GrokOrbHub/1.0"

    def __init__(self, *a, **kw):
        super().__init__(*a, directory=str(PUBLIC), **kw)

    def log_message(self, fmt, *args):
        sys.stderr.write("%s %s\n" % (self.log_date_time_string(), fmt % args))

    def reply(self, status, obj):
        body = json.dumps(obj).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def list_directory(self, path):
        self.send_error(404, "Not found")
        return None

    def allowed_request(self, check_origin=False):
        host = self.headers.get("Host", "")
        try:
            name = urlparse("//" + host).hostname
        except ValueError:
            name = None
        if not name or name.lower() not in ALLOWED_HOSTS:
            self.reply(403, {"ok": False, "error": "Host not allowed"})
            return False
        if check_origin:
            origin = self.headers.get("Origin")
            if origin is not None:
                try:
                    o = urlparse(origin)
                    same = o.scheme in ("http", "https") and o.netloc.lower() == host.lower()
                except ValueError:
                    same = False
                if not same:
                    self.reply(403, {"ok": False, "error": "Origin not allowed"})
                    return False
            if self.headers.get("Sec-Fetch-Site") == "cross-site":
                self.reply(403, {"ok": False, "error": "Origin not allowed"})
                return False
        return True

    def end_headers(self):
        self.send_header("X-Content-Type-Options", "nosniff")
        self.send_header("Referrer-Policy", "no-referrer")
        super().end_headers()

    def do_HEAD(self):
        if not self.allowed_request():
            return
        return super().do_HEAD()

    def do_GET(self):
        if not self.allowed_request():
            return
        url = urlparse(self.path)
        if url.path == "/api/bots":
            public = [
                {k: b[k] for k in ("id", "name", "color", "title", "role", "avatar", "quick", "browserPitch", "browserRate")}
                for b in C["bots"].values()
            ]
            return self.reply(200, public)
        if url.path == "/api/status":
            return self.reply(200, {"linked": LINKED})
        if url.path == "/api/chat":
            return self.chat(parse_qs(url.query))
        if url.path == "/api/latest":
            return self.latest()
        if url.path == "/api/tts/status":
            return self.reply(200, {"available": bool(tts.KEY)})
        if url.path.startswith("/api/media/"):
            return self.media(url.path[len("/api/media/"):])
        return super().do_GET()

    def chat(self, query):
        bot = (query.get("bot") or [""])[0]
        if bot not in BOT_IDS:
            return self.reply(400, {"ok": False, "error": "Unknown bot"})
        try:
            limit = int((query.get("limit") or ["50"])[0])
        except ValueError:
            return self.reply(400, {"ok": False, "error": "limit must be a number"})
        limit = max(1, min(limit, 200))
        try:
            msgs = chat.load_chat(bot)
        except Exception as e:
            sys.stderr.write("chat read failed: %s\n" % type(e).__name__)
            return self.reply(503, {"ok": False, "error": "Chat history unavailable"})
        out = [
            {"role": m["role"], "text": m["text"], "ts": m["ts"], "images": m["images"]}
            for m in msgs[-limit:]
        ]
        return self.reply(200, out)

    def latest(self):
        try:
            msg = chat.latest_bot_message()
        except Exception as e:
            sys.stderr.write("latest read failed: %s\n" % type(e).__name__)
            return self.reply(503, {"ok": False, "error": "Chat history unavailable"})
        return self.reply(200, msg or {})

    def media(self, token):
        if not re.fullmatch(r"[0-9a-f]{32}", token):
            return self.reply(404, {"ok": False, "error": "Not found"})
        hit = chat.media_file(token)
        if not hit:
            return self.reply(404, {"ok": False, "error": "Not found"})
        path, mime = hit
        try:
            with open(path, "rb") as f:
                data = f.read()
        except OSError:
            return self.reply(404, {"ok": False, "error": "Not found"})
        self.send_response(200)
        self.send_header("Content-Type", mime)
        self.send_header("Content-Length", str(len(data)))
        self.send_header("Cache-Control", "private, max-age=3600")
        self.end_headers()
        self.wfile.write(data)

    def tts_route(self):
        try:
            n = int(self.headers.get("Content-Length") or 0)
        except ValueError:
            n = 0
        if n <= 0 or n > MAX_BODY:
            return self.reply(400, {"ok": False, "error": "Bad request body"})
        try:
            data = json.loads(self.rfile.read(n).decode("utf-8"))
        except Exception:
            return self.reply(400, {"ok": False, "error": "Body must be JSON"})
        if not isinstance(data, dict) or not isinstance(data.get("text"), str):
            return self.reply(400, {"ok": False, "error": "Body must include text"})
        status, audio, error = tts.synthesize(data.get("bot"), data["text"])
        if status != 200:
            return self.reply(status, {"ok": False, "error": error})
        self.send_response(200)
        self.send_header("Content-Type", "audio/mpeg")
        self.send_header("Content-Length", str(len(audio)))
        self.send_header("Cache-Control", "private, max-age=86400")
        self.end_headers()
        self.wfile.write(audio)

    def do_POST(self):
        if not self.allowed_request(check_origin=True):
            return
        if self.path.split("?")[0] == "/api/tts":
            return self.tts_route()
        if self.path.split("?")[0] != "/api/send":
            return self.reply(404, {"ok": False, "error": "Not found"})
        try:
            n = int(self.headers.get("Content-Length") or 0)
        except ValueError:
            n = 0
        if n <= 0 or n > MAX_BODY:
            return self.reply(400, {"ok": False, "error": "Bad request body"})
        try:
            data = json.loads(self.rfile.read(n).decode("utf-8"))
        except Exception:
            return self.reply(400, {"ok": False, "error": "Body must be JSON"})
        if not isinstance(data, dict):
            return self.reply(400, {"ok": False, "error": "Body must be a JSON object"})
        bot, message = data.get("bot"), data.get("message")
        if not isinstance(bot, str) or bot not in BOT_IDS:
            return self.reply(400, {"ok": False, "error": "Unknown bot"})
        if not isinstance(message, str) or not 1 <= len(message.strip()) <= 2000:
            return self.reply(400, {"ok": False, "error": "Message must be 1-2000 characters"})
        status, ok, error, code = forward({"action": "ask", "bot": bot, "message": message.strip()})
        out = {"ok": ok, "code": code}
        if not ok:
            out["error"] = error
        return self.reply(status, out)


def ping():
    status, ok, error, code = forward(
        {"action": "ping", "bot": next(iter(C["bots"])), "message": "ping"}
    )
    print(json.dumps({"hub_status": status, "ok": ok, "code": code, "error": error, "key_present": bool(KEY)}))


def main():
    if "--ping" in sys.argv:
        return ping()
    class Server(ThreadingHTTPServer):
        address_family = socket.AF_INET6 if ":" in HOST else socket.AF_INET

    with Server((HOST, PORT), Handler) as srv:
        shown = f"[{HOST}]" if ":" in HOST else HOST
        print(f"Grok Orb hub on http://{shown}:{PORT} ({'webhook linked' if LINKED else 'read-only: webhook not linked'})", flush=True)
        if not chat.available():
            print("Chat history is empty until dataDir points to a folder containing search-index.db.", flush=True)
        try:
            srv.serve_forever()
        except KeyboardInterrupt:
            pass


if __name__ == "__main__":
    main()
