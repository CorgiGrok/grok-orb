#!/usr/bin/env python3
"""Discover local Grok Bots and write hub config without hand-editing JSON.

Typical use on a Grok Bot computer:

    python3 hub/bootstrap.py --write-config --start
    python3 hub/bootstrap.py --webhook-url URL --webhook-secret-file PATH --restart
    python3 hub/bootstrap.py --allowed-host your-hub.your-tailnet.ts.net --restart
"""
from __future__ import print_function

import argparse
import json
import os
import re
import signal
import subprocess
import sys
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parent
REPO = ROOT.parent
ID = re.compile(r"[A-Za-z0-9][A-Za-z0-9_-]{0,127}")
COLORS = (
    "#FF2A8A", "#00D9FF", "#7C5CFF", "#3DDC97",
    "#FFB020", "#FF5C5C", "#4DA3FF", "#E879F9",
)
PID_FILE = ROOT / "hub.pid"
LOG_FILE = ROOT / "hub.log"


def data_dir_candidates():
    env_dir = os.environ.get("GROK_HUB_DATA_DIR", "").strip()
    sand = os.environ.get("SAND_DATA_ROOT", "").strip()
    home = Path.home()
    out = []
    for value in (
        env_dir,
        sand,
        "/home/box/agent-data",
        "/home/box/sand-data",
        str(home / "agent-data"),
        str(home / "sand-data"),
    ):
        if value and value not in out:
            out.append(value)
    return out


def find_data_dir():
    for value in data_dir_candidates():
        path = Path(value).expanduser()
        if (path / "search-index.db").is_file() or (path / "agents").is_dir():
            return path.resolve()
    raise SystemExit(
        "Could not find the Grok Bot data folder. Expected search-index.db or agents/ "
        "under /home/box/agent-data."
    )


def profile_name(agent_dir, fallback):
    path = agent_dir / "profile.json"
    try:
        data = json.loads(path.read_text(encoding="utf-8-sig"))
    except (OSError, ValueError):
        return fallback
    if not isinstance(data, dict):
        return fallback
    for key in ("name", "title"):
        value = data.get(key)
        if isinstance(value, str) and value.strip():
            name = value.strip()
            return name[:100]
    return fallback


def discover_bots(data_dir):
    agents = data_dir / "agents"
    if not agents.is_dir():
        raise SystemExit("No agents folder found in %s" % data_dir)
    bots = []
    for entry in sorted(agents.iterdir(), key=lambda p: p.name.lower()):
        if not entry.is_dir():
            continue
        bid = entry.name
        if bid.startswith("sand-subagent-"):
            continue
        if not ID.fullmatch(bid):
            continue
        if not (entry / "profile.json").is_file():
            continue
        name = profile_name(entry, bid)
        bots.append({
            "id": bid,
            "name": name,
            "color": COLORS[len(bots) % len(COLORS)],
            "title": "",
            "role": "",
        })
    if not bots:
        raise SystemExit("No Grok Bots with profile.json were found in %s" % agents)
    return bots


def read_json(path):
    if not path.exists():
        return {}
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    if not isinstance(data, dict):
        raise SystemExit("%s must contain a JSON object" % path)
    return data


def write_private(path, text):
    path.write_text(text, encoding="utf-8")
    try:
        os.chmod(path, 0o600)
    except OSError:
        pass


def merge_env(updates):
    path = REPO / ".env"
    existing = {}
    order = []
    if path.exists():
        for line in path.read_text(encoding="utf-8-sig").splitlines():
            stripped = line.strip()
            if not stripped or stripped.startswith("#") or "=" not in stripped:
                order.append(("raw", line))
                continue
            key, _, value = stripped.partition("=")
            key = key.strip()
            existing[key] = value
            order.append(("key", key))
    for key, value in updates.items():
        if value is None:
            continue
        existing[key] = value
        if ("key", key) not in order:
            order.append(("key", key))
    lines = []
    seen = set()
    for kind, item in order:
        if kind == "raw":
            lines.append(item)
            continue
        if item in seen:
            continue
        seen.add(item)
        lines.append("%s=%s" % (item, existing.get(item, "")))
    for key, value in existing.items():
        if key not in seen:
            lines.append("%s=%s" % (key, value))
    write_private(path, "\n".join(lines) + "\n")


def write_config(data_dir, bots, allowed_hosts):
    path = ROOT / "config.json"
    current = read_json(path)
    current["hubUrl"] = current.get("hubUrl") or "http://localhost:8787"
    current["host"] = current.get("host") or "127.0.0.1"
    current["port"] = current.get("port") or 8787
    current["dataDir"] = str(data_dir)
    current["bots"] = bots
    hosts = list(current.get("allowedHosts") or [])
    for host in allowed_hosts:
        host = host.strip()
        if host and host not in hosts:
            hosts.append(host)
    current["allowedHosts"] = hosts
    webhook = current.get("webhook")
    if not isinstance(webhook, dict):
        webhook = {}
    webhook.setdefault("url", "")
    webhook.setdefault("secretEnv", "GROK_HUB_WEBHOOK_SECRET")
    current["webhook"] = webhook
    write_private(path, json.dumps(current, indent=2) + "\n")
    return path


def read_secret(path):
    secret = Path(path).read_text(encoding="utf-8").strip()
    if not secret:
        raise SystemExit("Webhook secret file is empty")
    return secret


def hub_pid():
    if not PID_FILE.exists():
        return None
    try:
        pid = int(PID_FILE.read_text(encoding="utf-8").strip())
    except (OSError, ValueError):
        return None
    try:
        os.kill(pid, 0)
    except OSError:
        return None
    return pid


def stop_hub():
    pid = hub_pid()
    if pid is None:
        if PID_FILE.exists():
            PID_FILE.unlink()
        return
    try:
        os.kill(pid, signal.SIGTERM)
    except OSError:
        pass
    for _ in range(20):
        try:
            os.kill(pid, 0)
        except OSError:
            break
        time.sleep(0.1)
    else:
        try:
            os.kill(pid, signal.SIGKILL)
        except OSError:
            pass
    if PID_FILE.exists():
        PID_FILE.unlink()


def start_hub():
    if hub_pid() is not None:
        print("Hub already running (pid %s)" % hub_pid())
        return
    log = LOG_FILE.open("a", encoding="utf-8")
    proc = subprocess.Popen(
        [sys.executable, "-B", str(ROOT / "server.py")],
        cwd=str(ROOT),
        stdout=log,
        stderr=subprocess.STDOUT,
        start_new_session=True,
    )
    PID_FILE.write_text(str(proc.pid) + "\n", encoding="utf-8")
    time.sleep(0.4)
    if proc.poll() is not None:
        raise SystemExit("Hub failed to start. See hub/hub.log")
    print("Hub started on http://127.0.0.1:8787 (pid %s)" % proc.pid)


def main():
    parser = argparse.ArgumentParser(description="Configure and start the Grok Orb hub")
    parser.add_argument("--write-config", action="store_true", help="Discover bots and write hub/config.json")
    parser.add_argument("--data-dir", help="Grok Bot data folder containing search-index.db")
    parser.add_argument("--webhook-url", help="HTTPS webhook URL of the relay routine")
    parser.add_argument("--webhook-secret-file", help="File containing the webhook secret")
    parser.add_argument("--allowed-host", action="append", default=[], help="Hostname the hub should accept")
    parser.add_argument("--start", action="store_true", help="Start the hub in the background")
    parser.add_argument("--restart", action="store_true", help="Restart the hub in the background")
    parser.add_argument("--stop", action="store_true", help="Stop the background hub")
    args = parser.parse_args()

    if args.stop:
        stop_hub()
        print("Hub stopped")
        return

    data_dir = Path(args.data_dir).expanduser().resolve() if args.data_dir else find_data_dir()
    if args.write_config or not (ROOT / "config.json").exists():
        bots = discover_bots(data_dir)
        write_config(data_dir, bots, args.allowed_host)
        print("Wrote hub/config.json with %d bot(s):" % len(bots))
        for bot in bots:
            print("  %s  %s  %s" % (bot["id"], bot["name"], bot["color"]))
    elif args.allowed_host:
        current = read_json(ROOT / "config.json")
        bots = current.get("bots") or discover_bots(data_dir)
        write_config(data_dir, bots, args.allowed_host)

    env_updates = {
        "GROK_HUB_DATA_DIR": str(data_dir),
        "GROK_HUB_HOST": "127.0.0.1",
        "GROK_HUB_PORT": "8787",
    }
    if args.webhook_url:
        env_updates["GROK_HUB_WEBHOOK_URL"] = args.webhook_url.strip()
    if args.webhook_secret_file:
        env_updates["GROK_HUB_WEBHOOK_SECRET"] = read_secret(args.webhook_secret_file)
    if args.allowed_host:
        existing = []
        env_path = REPO / ".env"
        if env_path.exists():
            for line in env_path.read_text(encoding="utf-8-sig").splitlines():
                if line.startswith("GROK_HUB_ALLOWED_HOSTS="):
                    existing = [h.strip() for h in line.split("=", 1)[1].split(",") if h.strip()]
        for host in args.allowed_host:
            host = host.strip()
            if host and host not in existing:
                existing.append(host)
        env_updates["GROK_HUB_ALLOWED_HOSTS"] = ",".join(existing)
    merge_env(env_updates)

    if args.restart:
        stop_hub()
        start_hub()
    elif args.start:
        start_hub()


if __name__ == "__main__":
    main()
