#!/usr/bin/env python3
"""Make a Debian package without Debian's tools, so that it is built on any computer. Usage: deb.py VERSION FOLDER_OF_THE_APP OUT.deb"""
import io, pathlib, sys, tarfile

version, app, out = sys.argv[1], pathlib.Path(sys.argv[2]), pathlib.Path(sys.argv[3])
root = pathlib.Path(__file__).parent.parent
NEEDS = "libwebkit2gtk-4.1-0, libvlc5, vlc-plugin-base, ffmpeg, libglib2.0-bin, xdg-utils, pkexec | policykit-1, gstreamer1.0-plugins-good"


def box(mode):
    data = io.BytesIO()
    return data, tarfile.open(fileobj=data, mode=mode, format=tarfile.GNU_FORMAT)


def put(tar, name, content=None, mode=0o644, link=None):
    """One file, folder or link that belongs to root."""
    entry = tarfile.TarInfo("./" + name)
    entry.uname = entry.gname = "root"
    entry.mode = mode
    if link:
        entry.type, entry.linkname = tarfile.SYMTYPE, link
    elif content is None:
        entry.type, entry.mode = tarfile.DIRTYPE, 0o755
    else:
        entry.size = len(content)
    tar.addfile(entry, io.BytesIO(content) if content else None)


data, tar = box("w:xz")
made, size = set(), 0


def place(name, content=None, mode=0o644, link=None):
    for folder in reversed(pathlib.PurePath(name).parents):
        if str(folder) != "." and folder not in made:
            made.add(folder)
            put(tar, str(folder))
    put(tar, name, content, mode, link)


for file in sorted(app.rglob("*")):
    if file.is_file():
        content = file.read_bytes()
        size += len(content)
        runs = file.name in ("Otium", "qjs", "yt-dlp_linux")
        place(f"usr/lib/otium/{file.relative_to(app)}", content, 0o755 if runs else 0o644)
place("usr/bin/otium", link="../lib/otium/Otium")
place("usr/share/applications/otium.desktop", (root / "linux/otium.desktop").read_bytes())
place("usr/share/icons/hicolor/512x512/apps/otium.png", (root / "docs/icon.png").read_bytes())
place("usr/share/doc/otium/copyright", (root / "LICENSE").read_bytes() + b"\n" + (root / "THIRD-PARTY.md").read_bytes())
tar.close()

control, tar = box("w:gz")
put(tar, "control", f"""Package: otium
Version: {version}
Architecture: amd64
Maintainer: Otium <https://github.com/luisfpal/otium>
Installed-Size: {size // 1024}
Depends: {NEEDS}
Section: video
Priority: optional
Homepage: https://github.com/luisfpal/otium
Description: Your songs, videos and YouTube, in peace
 A media player that plays any file, and YouTube without distraction.
""".encode())
tar.close()

with out.open("wb") as deb:
    deb.write(b"!<arch>\n")
    for name, part in (("debian-binary", b"2.0\n"), ("control.tar.gz", control.getvalue()), ("data.tar.xz", data.getvalue())):
        deb.write(f"{name:<16}{0:<12}{0:<6}{0:<6}{'100644':<8}{len(part):<10}`\n".encode() + part + (b"\n" if len(part) % 2 else b""))
