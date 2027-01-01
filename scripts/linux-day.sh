#!/bin/sh
# Live in the Linux app for a while, on a screen that is not there. Run on Linux, after installing dist/Otium.deb for what it needs. Usage: linux-day.sh TEST_PROGRAM PICTURES
set -eu
exec dbus-run-session -- xvfb-run -a -s "-screen 0 1280x860x24" "$1" "$2"
