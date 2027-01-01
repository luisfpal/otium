#!/bin/sh
# Publish what dist/ holds as a release. Every installed app finds it by itself. Usage: scripts/release.sh 2.1 "What is new"
# The files are built and signed on this Mac, so no key ever leaves it.
set -eu
cd "$(dirname "$0")/.."
VERSION="${1:?which version, such as 2.1}"
NEWS="${2:?say what is new, in one sentence}"
KEY="$HOME/.android/otium/update.pem"
[ -f "$KEY" ] || { echo "release: $KEY is missing. Without it no installed app will take the update." >&2; exit 1; }
[ -z "$(git status --porcelain)" ] || { echo "release: commit your changes first" >&2; exit 1; }
# One number for every platform.
sed -i '' "s|\(CFBundleShortVersionString</key><string>\)[0-9.]*|\1$VERSION|; s|\(CFBundleVersion</key><string>\)[0-9.]*|\1$VERSION|" apple/Info.plist
sed -i '' "s|MARKETING_VERSION = [0-9.]*|MARKETING_VERSION = $VERSION|" apple/iPhone/Otium.xcodeproj/project.pbxproj
sed -i '' "s|\"version\": \"[0-9.]*\"|\"version\": \"$VERSION\"|" expo/app.json
./check
scripts/build-windows.sh
scripts/build-linux.sh
(cd dist && rm -f Otium-Mac.zip && ditto -c -k --keepParent Otium.app Otium-Mac.zip)
scripts/sign-update.py "$KEY" "$VERSION" "$NEWS" dist/update.json mac=dist/Otium-Mac.zip windows=dist/Otium-Setup.exe linux=dist/Otium.deb android=dist/Otium.apk
git add expo/app.json apple/Info.plist apple/iPhone/Otium.xcodeproj/project.pbxproj && git commit -qm "Release $VERSION"
git push origin main
gh release create "v$VERSION" dist/Otium.apk dist/Otium-Setup.exe dist/Otium.deb dist/Otium-Mac.zip dist/update.json --title "Otium $VERSION" --notes "$NEWS"
echo "release: v$VERSION is out"
