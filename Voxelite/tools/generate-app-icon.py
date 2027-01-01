"""Writes the game's application icon, assets/icon/app.ico, from a player-made item sprite.

The source is assets/textures/items/iron_pickaxe.png (32x32, not placeholder art). Every size is
a nearest-neighbor resample of that sprite, so the pixel art stays crisp and the transparent
background is kept. The .ico holds six PNG-compressed entries (16, 32, 48, 64, 128, 256 px);
the 256 entry is stored as PNG and Windows reads it directly.

Run from anywhere: python OpenGLTest/tools/generate-app-icon.py
Re-running rewrites the same bytes (Pillow's PNG encoder is deterministic), so `--check`
compares the committed icon with a fresh one and exits 1 on a difference.
"""

import io
import os
import struct
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
GAME = os.path.normpath(os.path.join(HERE, ".."))
SOURCE = os.path.join(GAME, "assets", "textures", "items", "iron_pickaxe.png")
OUTPUT = os.path.join(GAME, "assets", "icon", "app.ico")
SIZES = (16, 32, 48, 64, 128, 256)


def encode_ico(source):
    # Each entry is a complete PNG; a 0 width or height byte means 256 in the ICO directory.
    entries = []
    for size in SIZES:
        frame = source.resize((size, size), Image.Resampling.NEAREST)
        buffer = io.BytesIO()
        frame.save(buffer, format="PNG")
        entries.append((size, buffer.getvalue()))

    header = struct.pack("<HHH", 0, 1, len(entries))
    directory = b""
    offset = len(header) + 16 * len(entries)
    for size, png in entries:
        dim = size if size < 256 else 0
        # width, height, palette count, reserved, color planes, bits per pixel, data size, offset
        directory += struct.pack("<BBBBHHII", dim, dim, 0, 0, 1, 32, len(png), offset)
        offset += len(png)
    return header + directory + b"".join(png for _, png in entries)


def main():
    source = Image.open(SOURCE).convert("RGBA")
    data = encode_ico(source)

    if "--check" in sys.argv:
        with open(OUTPUT, "rb") as f:
            committed = f.read()
        if committed != data:
            print(f"{OUTPUT} is out of date: re-run generate-app-icon.py")
            return 1
        print(f"{OUTPUT} is up to date")
        return 0

    os.makedirs(os.path.dirname(OUTPUT), exist_ok=True)
    with open(OUTPUT, "wb") as f:
        f.write(data)
    print(f"wrote {OUTPUT} ({len(data)} bytes, sizes {', '.join(map(str, SIZES))})")
    return 0


if __name__ == "__main__":
    sys.exit(main())
