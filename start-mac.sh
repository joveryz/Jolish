#!/usr/bin/env bash
# Run on a Mac: stops the running Jolish, rebuilds ./publish-mac/Jolish.app (build-mac.sh) and starts it.
# Usage: ./start-mac.sh [arm64|x64]   (default: this Mac's architecture)
set -euo pipefail
cd "$(dirname "$0")"

if pgrep -x Jolish.Desktop >/dev/null; then
  echo "Stopping the running Jolish..."
  pkill -x Jolish.Desktop || true
  sleep 1
fi

./build-mac.sh "$@"

echo "Starting Jolish..."
open publish-mac/Jolish.app
