#!/bin/sh
# Test the iPhone app on the simulator named in $1. Its own simulators are "otium-iphone" and "otium-ipad".
set -eu
cd "$(dirname "$0")/.."
SIM="${1:-otium-iphone}"; shift || true
# Not inside Documents: macOS would ask him before a simulator may read an app there.
LOG=$(mktemp)
# Xcode hands a test only what carries this prefix.
export TEST_RUNNER_OTIUM_LIVE="${OTIUM_LIVE:-}"
set +e
xcodebuild test -project apple/iPhone/Otium.xcodeproj -scheme Otium -destination "platform=iOS Simulator,name=$SIM" -derivedDataPath "$HOME/Library/Developer/Xcode/DerivedData/otium" "$@" >"$LOG" 2>&1
CODE=$?
grep -E 'error:|^LAP|failed|Fatal|Executed' "$LOG" | grep -vE 'ScanDependencies|libvlc' | sort -u | head -60
rm "$LOG"
[ $CODE = 0 ] && echo "ios-test: PASS on $SIM"
exit $CODE
