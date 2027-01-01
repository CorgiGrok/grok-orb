#!/usr/bin/env bash
# Run the hub in the foreground. Press Ctrl+C to stop.
set -euo pipefail
cd "$(dirname "$0")"
exec python3 -B server.py "$@"
