"""Hub configuration. Precedence: process environment, .env, hub/config.json, defaults."""
import json
import math
import os
import re
import sys
from pathlib import Path
from urllib.parse import urlparse

ROOT = Path(__file__).resolve().parent
REPO = ROOT.parent
ID = re.compile(r"[A-Za-z0-9][A-Za-z0-9_-]{0,127}")
COLOR = re.compile(r"#[0-9A-Fa-f]{6}")
ENV_NAME = re.compile(r"[A-Za-z_][A-Za-z0-9_]*")
AVATAR = re.compile(r"avatars/[A-Za-z0-9][A-Za-z0-9_.-]*\.(?:png|jpg|jpeg|gif|webp)", re.I)


def local_http(url):
    u = urlparse(url)
    return u.scheme == "http" and u.hostname in ("localhost", "127.0.0.1", "::1")


def check_url(url, label):
    try:
        u = urlparse(url)
        port = u.port  # raises on an invalid port
        del port
    except ValueError:
        raise ValueError(f"{label} is not a valid URL") from None
    if (not u.hostname or u.username is not None or u.password is not None
            or u.fragment or any(c.isspace() or ord(c) < 32 for c in url)
            or not (u.scheme == "https" or local_http(url))):
        raise ValueError(f"{label} must be an HTTPS URL (HTTP is allowed only for localhost)")


def read_dotenv(path):
    values = {}
    if not path.exists():
        return values
    for n, line in enumerate(path.read_text(encoding="utf-8-sig").splitlines(), 1):
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        if line.startswith("export "):
            line = line[7:].lstrip()
        key, sep, value = line.partition("=")
        key, value = key.strip(), value.strip()
        if not sep or not ENV_NAME.fullmatch(key):
            raise ValueError(f"{path.name}:{n}: expected KEY=VALUE")
        if value[:1] in ("'", '"'):
            if len(value) < 2 or value[-1] != value[0]:
                raise ValueError(f"{path.name}:{n}: unmatched quote")
            value = value[1:-1]
        values[key] = value
    return values


DOTENV = read_dotenv(REPO / ".env")


def env(name, default=""):
    value = os.environ.get(name, "")
    if not value:
        value = DOTENV.get(name, "")
    return value.strip() if value and value.strip() else default


def resolve(value, base):
    p = Path(value).expanduser()
    return (p if p.is_absolute() else base / p).resolve()


def number(b, key, default, low, high):
    v = b.get(key, default)
    if isinstance(v, bool) or not isinstance(v, (int, float)) or not math.isfinite(v) or not low <= v <= high:
        raise ValueError(f"bot {b.get('id')}: {key} must be a number from {low} to {high}")
    return v


def text(b, key, default, required=False):
    v = b.get(key, default)
    if not isinstance(v, str) or (required and not v.strip()):
        raise ValueError(f"bot {b.get('id')}: {key} must be a non-empty string" if required
                         else f"bot {b.get('id')}: {key} must be a string")
    return v


def parse_bots(raw):
    if not isinstance(raw, list) or not raw:
        raise ValueError("bots must be a non-empty JSON list")
    bots = {}
    seen = set()
    for b in raw:
        if not isinstance(b, dict):
            raise ValueError("each bot must be a JSON object")
        bid = b.get("id")
        if not isinstance(bid, str) or not ID.fullmatch(bid):
            raise ValueError("each bot needs an id of 1-128 letters, digits, '-' or '_'")
        if bid.lower() in seen:
            raise ValueError(f"duplicate bot id: {bid}")
        seen.add(bid.lower())
        color = text(b, "color", "", required=True)
        if not COLOR.fullmatch(color):
            raise ValueError(f"bot {bid}: color must look like #1084FE")
        avatar = text(b, "avatar", "")
        if avatar and not AVATAR.fullmatch(avatar):
            raise ValueError(f"bot {bid}: avatar must be an image under avatars/ in hub/public")
        quick = b.get("quick", ["What can you help me with?", "Summarize your recent work", "What's next on your list?"])
        if not isinstance(quick, list) or not all(isinstance(q, str) for q in quick):
            raise ValueError(f"bot {bid}: quick must be a list of strings")
        bots[bid] = {
            "id": bid,
            "name": text(b, "name", "", required=True),
            "color": color,
            "title": text(b, "title", ""),
            "role": text(b, "role", ""),
            "avatar": avatar,
            "quick": quick,
            "voice": text(b, "voice", "eve", required=True),
            "speed": number(b, "speed", 1.0, 0.5, 2.0),
            "browserPitch": number(b, "browserPitch", 1.0, 0, 2),
            "browserRate": number(b, "browserRate", 1.0, 0.1, 10),
        }
    return bots


def load():
    explicit = env("GROK_HUB_CONFIG")
    path = resolve(explicit, Path.cwd()) if explicit else ROOT / "config.json"
    if path.exists() or explicit:
        data = json.loads(path.read_text(encoding="utf-8-sig"))
    else:
        data = {}
    if not isinstance(data, dict):
        raise ValueError("hub config must be a JSON object")
    base = path.resolve().parent
    bots_env = env("GROK_HUB_BOTS")
    raw_bots = json.loads(bots_env) if bots_env else data.get("bots")
    if raw_bots is None:
        raise ValueError("No bots configured. Copy hub/config.example.json to hub/config.json, or set GROK_HUB_BOTS.")
    bots = parse_bots(raw_bots)

    webhook = data.get("webhook", {})
    if not isinstance(webhook, dict):
        raise ValueError("webhook must be a JSON object")
    url = env("GROK_HUB_WEBHOOK_URL", webhook.get("url", ""))
    secret_env = env("GROK_HUB_WEBHOOK_SECRET_ENV", webhook.get("secretEnv", "GROK_HUB_WEBHOOK_SECRET"))
    if not isinstance(url, str) or not isinstance(secret_env, str) or not ENV_NAME.fullmatch(secret_env):
        raise ValueError("webhook needs a URL string and the name of the environment variable holding its secret")
    url = url.strip()
    if url:
        check_url(url, "Webhook URL")

    def setting(name, key, default):
        return env(name, data.get(key, default)) if not env(name) else env(name)

    host = setting("GROK_HUB_HOST", "host", "127.0.0.1")
    port = int(setting("GROK_HUB_PORT", "port", 8787))
    if not isinstance(host, str) or not host:
        raise ValueError("host must be an IP address or hostname")
    if not 1 <= port <= 65535:
        raise ValueError("port must be between 1 and 65535")

    allowed = env("GROK_HUB_ALLOWED_HOSTS", data.get("allowedHosts", []))
    if isinstance(allowed, str):
        allowed = [h.strip() for h in allowed.split(",") if h.strip()]
    if not isinstance(allowed, list) or not all(isinstance(h, str) for h in allowed):
        raise ValueError("allowedHosts must be a list of hostnames")

    data_dir = None
    if env("GROK_HUB_DATA_DIR"):
        data_dir = resolve(env("GROK_HUB_DATA_DIR"), REPO)
    elif data.get("dataDir"):
        data_dir = resolve(data["dataDir"], base)

    return {
        "bots": bots, "webhook_url": url, "webhook_secret": env(secret_env),
        "host": host, "port": port,
        "allowed_hosts": {h.lower().strip("[]") for h in allowed},
        "data_dir": data_dir,
    }


try:
    C = load()
except (OSError, ValueError, TypeError) as e:
    sys.exit(f"Configuration error: {e}")
