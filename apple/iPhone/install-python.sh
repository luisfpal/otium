#!/bin/sh
# Xcode runs this: puts Python's library in the app, without the parts a downloader never loads.
set -e
APP="$CODESIGNING_FOLDER_PATH"
# Built without an account, the parts are signed for nobody: AltStore signs them again.
export EXPANDED_CODE_SIGN_IDENTITY="${EXPANDED_CODE_SIGN_IDENTITY:--}"
. "$PROJECT_DIR/../../vendor/python/Python.xcframework/build/utils.sh"
rm -rf "$APP/python"
install_python ../../vendor/python/Python.xcframework
LIB=$(echo "$APP"/python/lib/python3.*)
rm -rf "$LIB"/test "$LIB"/idlelib "$LIB"/tkinter "$LIB"/turtle* "$LIB"/ensurepip "$LIB"/lib2to3 "$LIB"/pydoc_data "$LIB"/unittest "$LIB"/config-*
cp "$PROJECT_DIR/../../vendor/yt-dlp/VERSION" "$TARGET_BUILD_DIR/$UNLOCALIZED_RESOURCES_FOLDER_PATH/yt-dlp.version"
