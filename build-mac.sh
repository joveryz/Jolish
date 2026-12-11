#!/usr/bin/env bash
# Run on a Mac: builds Jolish (Avalonia, Release) into ./publish-mac/Jolish.app and signs it ad hoc.
# Doesn't stop or start it: start-mac.sh does that and calls this.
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

rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
mv "$STAGE"/* "$APP/Contents/MacOS/"
rmdir "$STAGE"
# The Copilot runtime's plugins (browser-use, computer-use, ...) are CLI features Jolish never loads (it runs with no
# tools). One of them is a plain folder named ".plugin", which codesign takes for a nested bundle and rejects.
rm -rf "$APP/Contents/MacOS/runtimes/$RID/native/plugins"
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
