#!/usr/bin/env bash
# Run on a Mac: builds the cross-platform Jolish (Avalonia, Release) into ./publish-mac/Jolish.app,
# signs it ad hoc, stops the running instance and starts the new one.
# Requires the .NET 10 SDK. Usage: ./build-mac.sh [arm64|x64]   (default: this Mac's architecture)
set -euo pipefail
cd "$(dirname "$0")"

case "${1:-$(uname -m)}" in
  arm64) RID=osx-arm64 ;;
  x64|x86_64) RID=osx-x64 ;;
  *) echo "Unknown architecture: ${1:-}" >&2; exit 1 ;;
esac

OUT="$PWD/publish-mac"
APP="$OUT/Jolish.app"
STAGE="$OUT/stage"

# Compile into a staging folder first, so a broken build leaves the existing Jolish.app alone.
echo "Publishing for $RID..."
rm -rf "$STAGE"
dotnet publish src/Jolish.Desktop/Jolish.Desktop.csproj -c Release -r "$RID" --self-contained \
  -o "$STAGE" --nologo -v q

if pgrep -x Jolish.Desktop >/dev/null; then
  echo "Stopping the running Jolish..."
  pkill -x Jolish.Desktop || true
  sleep 1
fi

rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
mv "$STAGE"/* "$APP/Contents/MacOS/"
rmdir "$STAGE"
cp src/Jolish.Desktop/Assets/jolish.icns "$APP/Contents/Resources/"

# LSUIElement: menu-bar app, no Dock icon.
cat > "$APP/Contents/Info.plist" <<'EOF'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>Jolish</string>
  <key>CFBundleDisplayName</key><string>Jolish</string>
  <key>CFBundleIdentifier</key><string>io.github.joveryz.jolish</string>
  <key>CFBundleExecutable</key><string>Jolish.Desktop</string>
  <key>CFBundleIconFile</key><string>jolish.icns</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleVersion</key><string>1.0</string>
  <key>CFBundleShortVersionString</key><string>1.0</string>
  <key>LSMinimumSystemVersion</key><string>13.0</string>
  <key>LSUIElement</key><true/>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
EOF

# Ad-hoc signature: enough to run on this Mac. It changes with every build, so macOS may ask
# again for Accessibility / Input Monitoring (remove the old Jolish entry, then add the new one).
codesign --force --deep --sign - "$APP"

echo "Built $APP"
open "$APP"
