#!/usr/bin/env python3
"""Pack the Mac's icon pictures into one Windows icon. Usage: scripts/icon-windows.py vendor/Otium.iconset windows/App/otium.ico"""
import pathlib
import struct
import sys

folder, target = map(pathlib.Path, sys.argv[1:])
pictures = [(size, (folder / name).read_bytes()) for size, name in [
    (16, "icon_16x16.png"), (32, "icon_32x32.png"), (64, "icon_32x32@2x.png"), (128, "icon_128x128.png"), (256, "icon_256x256.png")]]
start = 6 + 16 * len(pictures)
head = struct.pack("<HHH", 0, 1, len(pictures))
for size, data in pictures:
    head += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(data), start)
    start += len(data)
target.write_bytes(head + b"".join(data for _, data in pictures))
