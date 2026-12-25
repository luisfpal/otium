#!/bin/sh
# Build dist/Otium-Setup.exe. Works on a Mac, on Linux and in Git Bash on Windows.
set -eu
cd "$(dirname "$0")/.."
scripts/fetch-engine.sh windows
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
if [ -d vendor/dotnet ]; then PATH="$PWD/vendor/dotnet:$PATH"; fi
command -v dotnet >/dev/null || { echo "build-windows: install the .NET 10 SDK, https://dot.net, or put it in vendor/dotnet" >&2; exit 1; }
# Windows wants three numbers.
VERSION=$(sed -n 's/.*CFBundleShortVersionString.*<string>\([0-9.]*\)<.*/\1.0.0/p' apple/Info.plist | cut -d. -f1-3)
[ -n "$VERSION" ] || { echo "build-windows: no version in apple/Info.plist" >&2; exit 1; }
rm -rf build/windows/Otium
dotnet publish windows/App -c Release -o build/windows/Otium -p:Version="$VERSION" -v quiet
cp LICENSE THIRD-PARTY.md build/windows/Otium/
# The endings that "Open with" offers are those the app knows.
grep -E 'HashSet<string> (Video|Audio) ' windows/Core/Shelf.cs | grep -oE '"[a-z0-9]+"' | tr -d '"' | sort -u | sed 's/^/!insertmacro Kind /' > build/windows/kinds.nsh
mkdir -p dist
# Without a UTF-8 language makensis stops with bad_alloc.
MAKE="sh vendor/nsis/nsis-bundle/makensis"; FROM="$PWD/build/windows/Otium/*"
OUT="$PWD/dist/Otium-Setup.exe"; KINDS="$PWD/build/windows/kinds.nsh"
# A Windows program does not know Git Bash's /d/folder, and this one looks for files only behind backslashes.
if command -v cygpath >/dev/null; then
  MAKE=vendor/nsis/nsis-bundle/windows/makensis.exe; export NSISDIR="$(cygpath -w "$PWD/vendor/nsis/nsis-bundle/windows")"
  FROM="$(cygpath -w "$PWD/build/windows/Otium")\\*"; OUT=$(cygpath -w "$OUT"); KINDS=$(cygpath -w "$KINDS")
fi
LC_ALL=en_US.UTF-8 $MAKE -V2 -DVERSION="$VERSION" -DFROM="$FROM" -DOUT="$OUT" -DKINDS="$KINDS" windows/installer.nsi
echo "build-windows: dist/Otium-Setup.exe $(du -h dist/Otium-Setup.exe | cut -f1)"
