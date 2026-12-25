#!/bin/sh
# Run some of the Mac tests: scripts/mac-test.sh 'PlayerTests|CoreTests'. VLC's own chatter is left out.
set -eu
cd "$(dirname "$0")/.."
LOG=$(mktemp)
set +e
swift test --package-path apple --filter "${1:-.}" >"$LOG" 2>&1
CODE=$?
sed 's/\x1b\[[0-9;]*m//g' "$LOG" | grep -E '✘|^LAP|error:|Test run with|Fatal' | grep -v 'libvlc' | cut -c1-300 | sort -u
rm "$LOG"
exit $CODE
