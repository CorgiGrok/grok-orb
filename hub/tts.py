"""Text-to-speech proxy for voice mode. The xAI key stays on the server."""
import hashlib
import json

import threading
import urllib.error
import urllib.request
from pathlib import Path

from config import C, env

TTS_URL = "https://api.x.ai/v1/tts"
KEY = env("XAI_API_KEY").strip()
CACHE = Path(__file__).resolve().parent / "tts-cache"
MAX_CHARS = 900

# bot id -> (voice_id, speed)
VOICES = {bid: (b["voice"], b["speed"]) for bid, b in C["bots"].items()}

_lock = threading.Lock()


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None  # never forward credentials to a redirected address


def open_url(req, timeout):
    return urllib.request.build_opener(NoRedirect).open(req, timeout=timeout)


def synthesize(bot, text):
    """Returns (status, bytes_or_none, error)."""
    if not isinstance(bot, str) or bot not in VOICES:
        return 400, None, "Unknown bot"
    text = (text or "").strip()
    if not text or len(text) > MAX_CHARS:
        return 400, None, f"Text must be 1-{MAX_CHARS} characters"
    if not KEY:
        return 503, None, "TTS not configured"
    voice, speed = VOICES[bot]
    digest = hashlib.sha256(f"{voice}|{speed}|{text}".encode()).hexdigest()
    path = CACHE / f"{digest}.mp3"
    if path.exists():
        return 200, path.read_bytes(), ""
    body = json.dumps({"text": text, "voice_id": voice, "language": "en", "speed": speed}).encode()
    req = urllib.request.Request(
        TTS_URL, data=body, method="POST",
        headers={"Content-Type": "application/json", "Authorization": "Bearer " + KEY},
    )
    try:
        with open_url(req, timeout=20) as resp:
            audio = resp.read()
    except urllib.error.HTTPError as e:
        return 502, None, f"TTS service answered {e.code}"
    except Exception as e:
        return 502, None, "TTS unreachable: " + type(e).__name__
    if not audio:
        return 502, None, "TTS returned no audio"
    with _lock:
        CACHE.mkdir(exist_ok=True)
        tmp = path.with_suffix(".part")
        tmp.write_bytes(audio)
        tmp.replace(path)
    return 200, audio, ""
