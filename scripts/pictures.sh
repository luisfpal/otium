#!/bin/sh
# The pictures of the front page: the real Mac app on a library of open films and public domain music.
# The phone's two (build/pictures/phone-light.png and phone-dark.png) are screenshots of the same library on Android.
set -eu
cd "$(dirname "$0")/.."
RAW=build/demo/raw; SHOW=build/demo/library; mkdir -p "$RAW" "$SHOW"
fetch() { [ -s "$RAW/$1" ] || curl -sfL --retry 3 -A "otium-pictures/1.0" -G -o "$RAW/$1" "https://commons.wikimedia.org/wiki/Special:FilePath/$(python3 -c 'import sys, urllib.parse; print(urllib.parse.quote(sys.argv[1]))' "$2")" ${3:+-d width=$3}; }
film() { # name, title, maker, second of the cover
  [ -s "$SHOW/$2.mp4" ] || { vendor/ffmpeg -loglevel error -y -ss "$4" -i "$RAW/$1.webm" -frames:v 1 -q:v 2 "$RAW/$1.jpg"
    vendor/ffmpeg -loglevel error -y -i "$RAW/$1.webm" -i "$RAW/$1.jpg" -map 0:v:0 -map 0:a:0 -map 1 -c:v:0 h264_videotoolbox -b:v:0 5M -pix_fmt yuv420p -c:a aac -c:v:1 mjpeg -disposition:v:1 attached_pic -metadata artist="$3" -metadata title= "$SHOW/$2.mp4"; }; }
song() { # number, painting
  [ -s "$SHOW/Gymnopédie No. $1.m4a" ] || { fetch "p$1.jpg" "$2" 960; sips -c 960 960 "$RAW/p$1.jpg" --out "$RAW/q$1.jpg" >/dev/null
    fetch "g$1.flac" "Satie Gymnopedie No $1 performed by Michael Laucke.flac"
    vendor/ffmpeg -loglevel error -y -i "$RAW/g$1.flac" -i "$RAW/q$1.jpg" -map 0:a -map 1 -c:a aac -b:a 192k -c:v mjpeg -disposition:v attached_pic -metadata artist="Erik Satie" "$SHOW/Gymnopédie No. $1.m4a"; }; }
fetch coffee.webm "Coffee Run - Blender Open Movie-full movie.webm"; film coffee "Coffee Run" "Blender Studio" 38
fetch wing.webm "WING IT! - Blender Open Movie-full movie.webm"; film wing "WING IT!" "Blender Studio" 120
fetch sprite.webm "Sprite Fright - Blender Open Movie-full movie.webm"; film sprite "Sprite Fright" "Blender Studio" 90
fetch llamigos.webm "Caminandes 3 - Llamigos - Blender Animated Short.webm"; film llamigos "Llamigos" "Caminandes" 30
fetch dillama.webm "Caminandes - Gran Dillama - Blender Foundation's new Open Movie.webm"; film dillama "Gran Dillama" "Caminandes" 30
song 1 "Monet - Impression, Sunrise.jpg"; song 2 "Tsunami by hokusai 19th century.jpg"; song 3 "Claude Monet - Water Lilies - 1906, Ryerson.jpg"
OTIUM_PICTURES="$PWD/$SHOW" scripts/mac-test.sh PublicPictures
python3 scripts/pictures.py
