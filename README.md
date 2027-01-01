<p align="center"><img src="docs/media/icon.png" width="84" height="84" alt="Otium logo"></p>

<h1 align="center">Otium</h1>

<p align="center"><strong>Your music and videos, without the noise.</strong></p>

<p align="center">Play your own files, browse YouTube in peace, and keep what you like offline.<br>
<sub>Free · No ads · No tracking · Open source · Six languages</sub></p>

<p align="center">
  <a href="https://github.com/luisfpal/otium/releases/latest/download/Otium-Mac.zip"><img src="docs/media/icons/apple.svg" width="14" height="14" alt="">&nbsp;Mac</a> ·
  <a href="https://github.com/luisfpal/otium/releases/latest/download/Otium-Setup.exe"><img src="docs/media/icons/windows.svg" width="14" height="14" alt="">&nbsp;Windows</a> ·
  <a href="https://github.com/luisfpal/otium/releases/latest/download/Otium.deb"><img src="docs/media/icons/linux.svg" width="14" height="14" alt="">&nbsp;Linux</a> ·
  <a href="https://github.com/luisfpal/otium/releases/latest/download/Otium.apk"><img src="docs/media/icons/android.svg" width="14" height="14" alt="">&nbsp;Android</a> ·
  <a href="https://luisfpal.github.io/otium/"><img src="docs/media/icons/ios.svg" width="14" height="14" alt="">&nbsp;iPhone,&nbsp;iPad</a>
</p>

<p align="center">
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/hero-dark.webp"><img src="docs/media/hero-light.webp" alt="Otium playing a film on a Mac, with the same library open on a phone" width="100%"></picture>
</p>

<table align="center">
  <tr>
    <td align="center" width="50%">
      <picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/library-dark.webp"><img src="docs/media/library-light.webp" alt="The library, with films, music and playlists in one list" width="100%"></picture>
      <br><b>Library</b><br>Films, music, playlists
    </td>
    <td align="center" width="50%">
      <picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/youtube-dark.webp"><img src="docs/media/youtube-light.webp" alt="A YouTube channel inside Otium, with a save button on every video" width="100%"></picture>
      <br><b>YouTube</b><br>Only the channels you follow
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/save-dark.webp"><img src="docs/media/save-light.webp" alt="Four videos about to be saved, each with its own format" width="100%"></picture>
      <br><b>Save</b><br>One video or a playlist
    </td>
    <td align="center" width="50%">
      <img src="docs/media/listen.webp" alt="A song playing, with its cover, speed, repeat and sleep timer" width="100%">
      <br><b>Listen</b><br>Speed, repeat, sleep timer
    </td>
  </tr>
</table>

## How it works

<p align="center">
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/how-dark.svg"><img src="docs/media/how-light.svg" alt="Your files and YouTube go through one set of shared rules into four native apps. The engines run on your device, with no server in between." width="100%"></picture>
</p>

Every app is written for its own system. What they must agree on lives once, in [`shared/`](shared), and each app's tests read the same cases from there, so a rule changed for one is changed for all.

[yt-dlp](https://github.com/yt-dlp/yt-dlp), [FFmpeg](https://ffmpeg.org) and [libVLC](https://www.videolan.org/vlc/libvlc.html) do the heavy work on the Mac, Windows, Linux and Android, where every update is checked against a signature. iPhone and iPad use [YouTube.js](https://github.com/LuanRT/YouTube.js) and the system's own player.

<details>
<summary><b>Install notes</b></summary>
<br>

- **Mac:** macOS 26 on Apple silicon. Move Otium to Applications. The first time, open **System Settings** > **Privacy & Security** > **Open Anyway**.
- **Windows:** 10 or 11. The first time, press **More info**, then **Run anyway**.
- **Linux:** Ubuntu 24.04 or later, Debian 13, Mint 22 and their like, on a 64-bit Intel or AMD computer. Open the file with the software installer, or run `sudo apt install ./Otium.deb`.
- **Android:** 10 or later. Allow the installation once.
- **iPhone and iPad:** Otium opens inside Expo Go, a free app from the App Store, [by invitation](https://luisfpal.github.io/otium/). Nothing to renew.

</details>

<details>
<summary><b>Known limits</b></summary>
<br>

- YouTube changes often. Saving can stop working until the next update.
- Signing in uses YouTube's sign-in for televisions, which is not meant for other apps. Everything except your own lists works without it.
- There is no store version, and the Mac and Windows apps carry no paid certificate.

</details>

<details>
<summary><b>Build from source</b></summary>
<br>

```
./check                     tests, and the Mac, iPhone and Android builds
scripts/build-mac.sh        dist/Otium.app
scripts/build-android.sh    dist/Otium.apk
scripts/build-windows.sh    dist/Otium-Setup.exe, on Windows, Linux or a Mac
scripts/build-linux.sh      dist/Otium.deb, on Linux or a Mac
```

</details>

<br>

<p align="center">
  <a href="LICENSE">GPL 3</a> · <a href="THIRD-PARTY.md">Built on, and picture credits</a>
  <br>
  Not made or approved by YouTube or Google. Save only what you have the right to keep.
</p>
