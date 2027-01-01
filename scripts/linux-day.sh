#!/bin/sh
# Live in the Linux app for a while, on a screen that is not there. Needs dist/Otium.deb installed, xvfb, dbus and openbox, since only a window manager can make a window full. Usage: linux-day.sh TEST_PROGRAM PICTURES
set -eu
exec dbus-run-session -- xvfb-run -a -s "-screen 0 1280x860x24" sh -c 'openbox & "$0" "$1"; done=$?; kill $!; exit $done' "$1" "$2"
