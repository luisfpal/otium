#!/bin/sh
# Build dist/Otium.deb, for Ubuntu, Debian, Mint and their like. Works on a Mac and on Linux.
set -eu
cd "$(dirname "$0")/.."
scripts/fetch-engine.sh linux
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 AVALONIA_TELEMETRY_OPTOUT=1
if [ -d vendor/dotnet ]; then PATH="$PWD/vendor/dotnet:$PATH"; fi
command -v dotnet >/dev/null || { echo "build-linux: install the .NET 10 SDK, https://dot.net, or put it in vendor/dotnet" >&2; exit 1; }
VERSION=$(sed -n 's/.*CFBundleShortVersionString.*<string>\([0-9.]*\)<.*/\1/p' apple/Info.plist)
[ -n "$VERSION" ] || { echo "build-linux: no version in apple/Info.plist" >&2; exit 1; }
rm -rf build/linux/Otium
dotnet publish linux/App -c Release -o build/linux/Otium -p:Version="$(echo "$VERSION.0.0" | cut -d. -f1-3)" -v quiet
mkdir -p dist
python3 scripts/deb.py "$VERSION" build/linux/Otium dist/Otium.deb
echo "build-linux: dist/Otium.deb $(du -h dist/Otium.deb | cut -f1)"
