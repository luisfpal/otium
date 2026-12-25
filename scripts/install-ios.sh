#!/bin/sh
# Put Otium on every iPhone and iPad of his that this Mac can reach, by cable or Wi-Fi.
# Once before: sign in to an Apple Account in Xcode (Settings, Accounts), connect the device by cable, tap Trust.
# A free account's app runs for 7 days. Running this again renews it and keeps the library.
set -eu
cd "$(dirname "$0")/.."

TEAM="${TEAM:-$(defaults export com.apple.dt.Xcode - 2>/dev/null | python3 -c '
import plistlib, sys
known = plistlib.loads(sys.stdin.buffer.read()).get("IDEProvisioningTeamByIdentifier") or {}
teams = [team for group in known.values() for team in group]
teams.sort(key=lambda team: bool(team.get("isFreeProvisioningTeam")))
print(teams[0]["teamID"] if teams else "")')}"
# Xcode 27 no longer writes its teams down. The signing certificate names the team too.
[ -n "$TEAM" ] || TEAM=$(security find-certificate -c "Apple Development" -p 2>/dev/null | openssl x509 -noout -subject 2>/dev/null | sed -nE 's/.*OU ?= ?([A-Z0-9]{10}).*/\1/p')
if [ -z "$TEAM" ]; then
  open -a Xcode
  echo "install-ios: Xcode has no Apple Account yet. In Xcode: Settings, Apple Accounts, Sign In. A free one works. Then open it there, Personal Team, Manage Certificates, +, Apple Development. Then run this again." >&2; exit 1
fi

LIST=$(mktemp)
xcrun devicectl list devices --json-output "$LIST" >/dev/null 2>&1 || true
DEVICES=$(python3 - "$LIST" <<'P'
import json, sys
for device in json.load(open(sys.argv[1]))["result"]["devices"]:
    kind, link = device["hardwareProperties"], device["connectionProperties"]
    if kind.get("reality") != "simulated" and kind.get("platform") in ("iOS", "iPadOS") and link.get("pairingState") == "paired":
        print(kind["udid"], device["deviceProperties"]["name"], sep="\t")
P
)
rm "$LIST"
if [ -z "$DEVICES" ]; then
  echo "install-ios: no iPhone or iPad found. Connect it by cable, unlock it and tap Trust. Then run this again." >&2; exit 1
fi

scripts/fetch-engine.sh
DERIVED="$HOME/Library/Developer/Xcode/DerivedData/otium"
FAILED=0
TAB=$(printf '\t')
LOG=$(mktemp)
while IFS="$TAB" read -r UDID NAME <&3; do
  echo "install-ios: $NAME"
  if ! xcodebuild -project apple/iPhone/Otium.xcodeproj -scheme Otium -configuration Release -destination "id=$UDID" -derivedDataPath "$DERIVED" \
      -allowProvisioningUpdates -allowProvisioningDeviceRegistration DEVELOPMENT_TEAM="$TEAM" build >"$LOG" 2>&1; then
    grep -E 'error:' "$LOG" | sort -u | head -8 >&2
    grep -q "Developer Mode" "$LOG" && echo "On the device: Settings, Privacy & Security, Developer Mode, on. It restarts. Then run this again." >&2
    FAILED=1; continue
  fi
  if xcrun devicectl device install app --device "$UDID" "$DERIVED/Build/Products/Release-iphoneos/Otium.app" >"$LOG" 2>&1; then
    echo "install-ios: installed on $NAME. The first time, on the device: Settings, General, VPN & Device Management, your account, Trust."
  else
    tail -5 "$LOG" >&2; FAILED=1
  fi
done 3<<D
$DEVICES
D
rm "$LOG"
exit $FAILED
