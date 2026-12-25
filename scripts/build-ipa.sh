#!/bin/sh
# Build dist/Otium.ipa, unsigned: AltStore or SideStore signs it on the way to the device.
set -eu
cd "$(dirname "$0")/.."
scripts/fetch-engine.sh
DERIVED="$HOME/Library/Developer/Xcode/DerivedData/otium"
LOG=$(mktemp)
xcodebuild -project apple/iPhone/Otium.xcodeproj -scheme Otium -configuration Release -destination 'generic/platform=iOS' \
  -derivedDataPath "$DERIVED" CODE_SIGNING_ALLOWED=NO build >"$LOG" 2>&1 || { grep -E 'error:' "$LOG" | sort -u | head -20; exit 1; }
rm "$LOG"
WORK=$(mktemp -d)
mkdir "$WORK/Payload"
cp -R "$DERIVED/Build/Products/Release-iphoneos/Otium.app" "$WORK/Payload/"
mkdir -p dist && rm -f dist/Otium.ipa
(cd "$WORK" && zip -qry "$OLDPWD/dist/Otium.ipa" Payload)
rm -r "$WORK"
echo "build-ipa: dist/Otium.ipa ($(du -h dist/Otium.ipa | cut -f1 | tr -d ' '))"
