#!/bin/sh
# Build dist/Otium.app with everything it needs inside.
set -eu
cd "$(dirname "$0")/.."
scripts/fetch-engine.sh
swift build --package-path apple -c release --product OtiumMac
APP=dist/Otium.app
rm -rf "$APP" && mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources/engine"
cp apple/.build/release/OtiumMac "$APP/Contents/MacOS/Otium"
# The names of this computer's folders stay out of it.
strip -Sx "$APP/Contents/MacOS/Otium" 2>/dev/null
cp apple/Info.plist "$APP/Contents/"
cp -R shared "$APP/Contents/Resources/"
cp vendor/qjs vendor/ffmpeg "$APP/Contents/Resources/engine/"
ditto vendor/yt-dlp "$APP/Contents/Resources/engine/yt-dlp"
[ -f vendor/Otium.icns ] && [ vendor/Otium.icns -nt scripts/icon.swift ] || {
  swift scripts/icon.swift vendor/Otium.iconset
  iconutil -c icns vendor/Otium.iconset -o vendor/Otium.icns
}
cp vendor/Otium.icns "$APP/Contents/Resources/"
codesign --force --sign - "$APP"
echo "build-mac: $APP $(du -sh "$APP" | cut -f1)"
