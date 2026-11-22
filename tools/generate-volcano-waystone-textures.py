"""Deterministic generator of the volcanic waystone's tiles (placeholder art, listed in USER_TODO.md).

Writes OpenGLTest/assets/textures/blocks/waystone_volcano_stone.png, waystone_volcano_runes.png and
waystone_volcano_runes_upper.png by recoloring the committed underground waystone tiles (read, never written): every
texel keeps its alpha, a saturated (glowing rune) texel takes the ember ramp by its brightness and every other texel
the charred stone ramp, each ramp four fixed colors. The PNG encoder and the write/--check routine are the hell mobs'
generator's (tools/generate-hell-mob-models.py). Run from the repo root:
    python -I tools/generate-volcano-waystone-textures.py           (writes the files)
    python -I tools/generate-volcano-waystone-textures.py --check   (exit 1 if a file differs)
"""
import importlib.util
import os
import struct
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

BLOCK_DIR = os.path.join(hell.ROOT, "OpenGLTest", "assets", "textures", "blocks")

STONE = [(28, 24, 26), (46, 40, 42), (66, 58, 58), (92, 82, 80)]
EMBER = [(140, 36, 12), (206, 78, 20), (246, 140, 40), (255, 214, 120)]

# A texel whose channels spread by at least this much counts as rune glow, not stone
SATURATION = 48


def read_png(path):
    """The texels of an 8-bit RGBA, non-interlaced PNG (the committed tiles' format), as rows of RGBA tuples."""
    with open(path, "rb") as f:
        data = f.read()
    pos = 8
    width = height = 0
    idat = b""
    while pos < len(data):
        length, tag = struct.unpack(">I4s", data[pos:pos + 8])
        body = data[pos + 8:pos + 8 + length]
        if tag == b"IHDR":
            width, height, depth, color, _, _, interlace = struct.unpack(">IIBBBBB", body)
            assert depth == 8 and color == 6 and interlace == 0, path
        elif tag == b"IDAT":
            idat += body
        pos += 12 + length
    raw = zlib.decompress(idat)
    stride = width * 4
    rows = []
    prev = bytearray(stride)
    for y in range(height):
        kind = raw[y * (stride + 1)]
        line = bytearray(raw[y * (stride + 1) + 1:(y + 1) * (stride + 1)])
        for i in range(stride):
            left = line[i - 4] if i >= 4 else 0
            up = prev[i]
            corner = prev[i - 4] if i >= 4 else 0
            if kind == 1:
                line[i] = (line[i] + left) & 255
            elif kind == 2:
                line[i] = (line[i] + up) & 255
            elif kind == 3:
                line[i] = (line[i] + (left + up) // 2) & 255
            elif kind == 4:
                p = left + up - corner
                pa, pb, pc = abs(p - left), abs(p - up), abs(p - corner)
                pred = left if pa <= pb and pa <= pc else up if pb <= pc else corner
                line[i] = (line[i] + pred) & 255
        rows.append([tuple(line[x * 4:x * 4 + 4]) for x in range(width)])
        prev = line
    return rows


def recolor(rgba):
    r, g, b, a = rgba
    if a == 0:
        return (0, 0, 0, 0)
    light = (r * 3 + g * 6 + b) / 2550
    ramp = EMBER if max(r, g, b) - min(r, g, b) >= SATURATION else STONE
    return ramp[min(len(ramp) - 1, int(light * len(ramp)))] + (a,)


def outputs():
    files = []
    for part in ("stone", "runes", "runes_upper"):
        rows = read_png(os.path.join(BLOCK_DIR, f"waystone_underground_{part}.png"))
        size = len(rows)
        files.append((os.path.join(BLOCK_DIR, f"waystone_volcano_{part}.png"),
                      hell.png_bytes(size, lambda x, y, rows=rows: recolor(rows[y][x])), False))
    return files


if __name__ == "__main__":
    print("colors:", len(STONE) + len(EMBER))
    hell.main(outputs)
