#!/bin/sh
# One short file of every kind he may own, for the Android player's tests.
set -eu
cd "$(dirname "$0")/.."
OUT=build/media
[ "$OUT/done" -nt scripts/make-media.sh ] && exit 0
mkdir -p "$OUT"
make() { name=$1; shift; vendor/ffmpeg -loglevel error -y "$@" -t 6 "$OUT/$name"; }
P="-f lavfi -i testsrc2=size=640x360:rate=24"
S="-f lavfi -i sine=440:r=48000"
for n in mp4 mov; do make a.$n $P $S -c:v libx264 -pix_fmt yuv420p -c:a aac -ac 2; done
for n in mkv webm; do make a.$n $P $S -c:v libvpx-vp9 -deadline realtime -c:a libopus; done
make a.avi $P $S -c:v msmpeg4 -c:a libmp3lame
make a.wmv $P $S -c:v msmpeg4 -c:a wmav2
make a.mpg $P $S -c:v mpeg2video -c:a ac3
make a.mp3 $S -ac 2 -metadata artist="Test Artist"
for n in m4a wav flac wma; do make a.$n $S -ac 2; done
make a.ogg $S -ac 2 -c:a libvorbis
printf '1\n00:00:00,000 --> 00:00:06,000\nHello from beside\n' > "$OUT/a.srt"
touch "$OUT/done"
