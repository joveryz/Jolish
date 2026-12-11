#!/usr/bin/env bash
# Renders every Jolish window (Light + Dark) off screen into ./screenshots-mac.
# The Popup and Ask windows call Copilot (about 1-3 AI credits); pass --no-ai to skip them.
set -euo pipefail
cd "$(dirname "$0")"

dotnet run --project src/Jolish.Screenshots/Jolish.Screenshots.csproj -c Release -- --out "$PWD/screenshots-mac" "$@"
