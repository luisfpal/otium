#!/bin/sh
# Real downloads on the phone or emulator named by ANDROID_SERIAL. Does nothing without OTIUM_LIVE=1.
set -eu
cd "$(dirname "$0")/.."
[ "${OTIUM_LIVE:-}" = 1 ] || exit 0
: "${ANDROID_SERIAL:?set it to one device from 'adb devices', so no other app under test is disturbed}"
export ANDROID_SERIAL ANDROID_HOME="${ANDROID_HOME:-$HOME/Library/Android/sdk}"
scripts/make-media.sh
android/gradlew --quiet -p android :app:connectedDebugAndroidTest
echo "test-android: PASS on $ANDROID_SERIAL"
