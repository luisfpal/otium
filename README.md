# Otium

One calm player for the music and videos you keep.

**[Install it](https://luisfpal.github.io/otium/)** on Android, Windows or Mac. On iPhone and iPad it opens inside Expo Go, by invitation.

- **Plays nearly every format.** MP4, MKV, WebM, AVI, MP3, FLAC, OGG, with the screen locked, from where you left it.
- **YouTube, quietly.** Search, your subscriptions and your playlists, without Shorts or autoplay. A video opens in the same player as your own files.
- **Saves for offline.** One video, a whole playlist, or a page of links. Each can be video or only sound.
- **One library.** Playlists, queue, shuffle, repeat, speed, subtitles, sleep timer.

There is no server and no account of ours, and nothing is collected.

## How it is built

Each platform has its own native app: SwiftUI on the Mac, Kotlin and Compose on Android, C# and WPF on Windows, React Native on iPhone and iPad. What they must agree on lives once, in [`shared/`](shared): formats, link rules, queue rules, and the script for YouTube's pages. The apps' tests read the same cases from there, so they cannot drift apart unseen.

[yt-dlp](https://github.com/yt-dlp/yt-dlp), [FFmpeg](https://ffmpeg.org) and [libVLC](https://www.videolan.org/vlc/libvlc.html) do the heavy work. Every engine is pinned by checksum.

<details>
<summary>Build it</summary>

```
./check                     tests and the Mac, iPhone and Android builds
scripts/build-mac.sh        dist/Otium.app
scripts/build-android.sh    dist/Otium.apk
scripts/build-windows.sh    dist/Otium-Setup.exe, on Windows, Linux or a Mac
```

</details>

## Limits

- YouTube changes often. Saving can stop working until the next update.
- Signing in uses YouTube's sign-in for televisions, which is not meant for other apps. Everything except your own lists works without it.
- The Mac and Windows apps are not signed with a paid certificate, so each asks once before it opens.

Otium is an independent project, not made or approved by YouTube or Google. Save only what you have the right to keep.

[GPL 3](LICENSE) · [What it is built on](THIRD-PARTY.md)
