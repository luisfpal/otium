#!/bin/sh
# Download the pinned engines into vendor/ and check each against its checksum.
set -eu
cd "$(dirname "$0")/.."
YTDLP=2026.12.12
mkdir -p vendor android/app/src/main/res/raw

# Git Bash on Windows has no shasum on its path.
sum() { if command -v sha256sum >/dev/null; then sha256sum "$1"; else shasum -a 256 "$1"; fi | cut -d' ' -f1; }

# Nor unzip, but Windows brings a tar that reads zip files. unpack ZIP FOLDER [ONE FILE, two folders deep]
WINTAR=/c/Windows/System32/tar.exe
unpack() {
  if command -v unzip >/dev/null; then unzip -q -o ${3:+-j} "$1" ${3:+"*/$3"} -d "$2"
  else "$WINTAR" -xf "$1" -C "$2" ${3:+--strip-components 2} ${3:+"*/$3"}; fi
}

get() { # url file sha256
  if [ -f "$2" ] && [ "$(sum "$2")" = "$3" ]; then return; fi
  curl -fL --silent --show-error -o "$2.part" "$1"
  found=$(sum "$2.part")
  if [ "$found" != "$3" ]; then
    rm "$2.part"; echo "fetch-engine: $1 has checksum $found, expected $3" >&2; exit 1
  fi
  mv "$2.part" "$2"
}

# Linux. "fetch-engine.sh linux" stops here. FFmpeg and VLC come from the distribution.
linux() {
  mkdir -p vendor/linux
  get "https://github.com/yt-dlp/yt-dlp/releases/download/$YTDLP/yt-dlp_linux.zip" vendor/yt-dlp_linux.zip 37490532c844b62736f0625b355ef7af7f9006ffc7a7fcb51a4a0edd07294367
  get "https://github.com/quickjs-ng/quickjs/releases/download/v0.18.0/qjs-linux-x86_64" vendor/linux/qjs 85ded23b9fabe8c1644fc40a8d2bbdd71157affcbd807359c618cc717ee24d7d
  if [ "$(cat vendor/linux/yt-dlp/VERSION 2>/dev/null)" != "$YTDLP" ]; then
    rm -rf vendor/linux/yt-dlp && mkdir vendor/linux/yt-dlp
    unpack vendor/yt-dlp_linux.zip vendor/linux/yt-dlp
    echo "$YTDLP" > vendor/linux/yt-dlp/VERSION
  fi
  chmod +x vendor/linux/qjs vendor/linux/yt-dlp/yt-dlp_linux
}
if [ "${1:-}" = linux ]; then linux; echo "fetch-engine: ready for Linux"; exit 0; fi

# Windows. "fetch-engine.sh windows" stops here, "fetch-engine.sh" brings all.
mkdir -p vendor/windows
get "https://github.com/yt-dlp/yt-dlp/releases/download/$YTDLP/yt-dlp_win.zip" vendor/yt-dlp_win.zip 838224680e56894d2873fad6441c29a6f52641d96f7ecfd03dd3c799be53a9d7
get "https://github.com/quickjs-ng/quickjs/releases/download/v0.18.0/qjs-windows-x86_64.exe" vendor/windows/qjs.exe ff03398d74ea6e6bd3a8e58058f7003225abcac229d7d57775b7aaae812a49c7
get "https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip" vendor/ffmpeg_win.zip b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd
get "https://github.com/electron-userland/electron-builder-binaries/releases/download/nsis@2.0.4/nsis-bundle-3.13.tar.gz" vendor/nsis.tar.gz c18e9ad9684cf4c5bbd7b768cbf1b056d40771d7bd9ae1b513346452decf89d2
if [ "$(cat vendor/windows/yt-dlp/VERSION 2>/dev/null)" != "$YTDLP" ]; then
  rm -rf vendor/windows/yt-dlp && mkdir vendor/windows/yt-dlp
  unpack vendor/yt-dlp_win.zip vendor/windows/yt-dlp
  echo "$YTDLP" > vendor/windows/yt-dlp/VERSION
fi
[ -f vendor/windows/ffmpeg.exe ] || unpack vendor/ffmpeg_win.zip vendor/windows bin/ffmpeg.exe
[ -d vendor/nsis ] || { mkdir vendor/nsis && tar xzf vendor/nsis.tar.gz -C vendor/nsis; }
[ "${1:-}" != windows ] || { echo "fetch-engine: ready for Windows"; exit 0; }

get "https://github.com/yt-dlp/yt-dlp/releases/download/$YTDLP/yt-dlp_macos.zip" vendor/yt-dlp_macos.zip 29148ce37b511c90c7df1972b0c42746b20eef22dfc307224a1364ca3b5e1991
get "https://github.com/yt-dlp/yt-dlp/releases/download/$YTDLP/yt-dlp" android/app/src/main/res/raw/ytdlp 64dc23fcd1838b1c085d20b4e60c63add7d8847f93348f58f28dc91ddf9a07cf
get "https://github.com/quickjs-ng/quickjs/releases/download/v0.18.0/qjs-darwin-arm64" vendor/qjs 91fe89916d3b0a6c01c4dc8382a99c3c1fd91ecfc214aa81ca051902bcce590d
get "https://ffmpeg.martin-riedl.de/download/macos/arm64/1795207104_9.1/ffmpeg.zip" vendor/ffmpeg.zip 1f66e9a690a7f1c9e60b012379f8869c11818d1797f45b21dbb2f2564ba61ae1

get "https://github.com/beeware/Python-Apple-support/releases/download/3.13-b20/Python-3.13-iOS-support.b20.tar.gz" vendor/python.tar.gz 817b564fc4cc89be39ae1b165c8e1840efcbbfa3dfdd4e66dc2937319ce229a5
cmp -s android/app/src/main/res/raw/ytdlp vendor/yt-dlp.zip || cp android/app/src/main/res/raw/ytdlp vendor/yt-dlp.zip


if [ "$(cat vendor/python/VERSION 2>/dev/null)" != 3.13-b20 ]; then
  rm -rf vendor/python && mkdir vendor/python
  tar xzf vendor/python.tar.gz -C vendor/python Python.xcframework
  echo 3.13-b20 > vendor/python/VERSION
fi
if [ "$(cat vendor/yt-dlp/VERSION 2>/dev/null)" != "$YTDLP" ]; then
  rm -rf vendor/yt-dlp && mkdir vendor/yt-dlp
  unzip -q vendor/yt-dlp_macos.zip -d vendor/yt-dlp
  echo "$YTDLP" > vendor/yt-dlp/VERSION
fi
[ -x vendor/ffmpeg ] || { unzip -q -o vendor/ffmpeg.zip ffmpeg -d vendor && chmod +x vendor/ffmpeg; }
chmod +x vendor/qjs
linux
echo "fetch-engine: ready"
