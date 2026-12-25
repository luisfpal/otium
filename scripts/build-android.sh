#!/bin/sh
# Test and build dist/Otium.apk. The release key lies outside the repository, in ~/.android/otium.
set -eu
cd "$(dirname "$0")/.."
scripts/fetch-engine.sh
export ANDROID_HOME="${ANDROID_HOME:-$HOME/Library/Android/sdk}"
KEY="$HOME/.android/otium/env.sh"
[ -f "$KEY" ] && . "$KEY"
android/gradlew --quiet -p android :app:testDebugUnitTest :app:assembleRelease
[ -n "${OTIUM_KEYSTORE:-}" ] || { echo "build-android: built without the release key, so there is no dist/Otium.apk"; exit 0; }
mkdir -p dist
cp android/app/build/outputs/apk/release/app-release.apk dist/Otium.apk
echo "build-android: dist/Otium.apk $(du -h dist/Otium.apk | cut -f1)"
