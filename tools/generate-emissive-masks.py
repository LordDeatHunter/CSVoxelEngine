"""
Writes the emissive masks: OpenGLTest/assets/textures/blocks_emissive/<tile>.png (and, for items,
items_emissive/<sprite>.png), one per texture listed in MASKS below. A mask is white where the texel glows
and black where it does not; the engine reads its red channel (TextureAtlas.BuildEmissive). Each is picked
from the texture's own texels by a simple rule (warm and bright for flames and molten cracks, a hue for
gems and glyphs, brightness for specks), so it is placeholder art: logged in USER_TODO.md, and a mask the
user repaints by hand should be removed from MASKS so a rerun never overwrites it. A texture that glows
whole needs no mask at all (no file means all of it glows), so it is not listed.

Deterministic, standard library only (the PNG codec is inline). --check compares instead of writing and
exits 1 on any difference.
"""
import os
import struct
import sys
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
TEXTURES = os.path.join(HERE, "..", "OpenGLTest", "assets", "textures")


def read_png(path):
    """The texels of an 8-bit non-interlaced PNG (RGBA, RGB, gray or palette) as rows of RGBA tuples."""
    with open(path, "rb") as f:
        data = f.read()
    pos, idat, plte, trns = 8, b"", None, None
    while pos < len(data):
        length, tag = struct.unpack(">I4s", data[pos:pos + 8])
        body = data[pos + 8:pos + 8 + length]
        if tag == b"IHDR":
            width, height, depth, color, _, _, interlace = struct.unpack(">IIBBBBB", body)
            assert depth == 8 and interlace == 0, path
        elif tag == b"PLTE":
            plte = body
        elif tag == b"tRNS":
            trns = body
        elif tag == b"IDAT":
            idat += body
        pos += 12 + length
    bpp = {6: 4, 2: 3, 3: 1, 4: 2, 0: 1}[color]
    raw = zlib.decompress(idat)
    stride = width * bpp
    prev = bytearray(stride)
    rows = []
    for y in range(height):
        kind = raw[y * (stride + 1)]
        line = bytearray(raw[y * (stride + 1) + 1:(y + 1) * (stride + 1)])
        for i in range(stride):
            left = line[i - bpp] if i >= bpp else 0
            up = prev[i]
            corner = prev[i - bpp] if i >= bpp else 0
            if kind == 1:
                line[i] = (line[i] + left) & 255
            elif kind == 2:
                line[i] = (line[i] + up) & 255
            elif kind == 3:
                line[i] = (line[i] + (left + up) // 2) & 255
            elif kind == 4:
                p = left + up - corner
                pa, pb, pc = abs(p - left), abs(p - up), abs(p - corner)
                line[i] = (line[i] + (left if pa <= pb and pa <= pc else up if pb <= pc else corner)) & 255
        row = []
        for x in range(width):
            px = line[x * bpp:(x + 1) * bpp]
            if color == 6:
                row.append(tuple(px))
            elif color == 2:
                row.append((px[0], px[1], px[2], 255))
            elif color == 0:
                row.append((px[0], px[0], px[0], 255))
            elif color == 4:
                row.append((px[0], px[0], px[0], px[1]))
            else:
                index = px[0]
                alpha = trns[index] if trns and index < len(trns) else 255
                row.append((plte[index * 3], plte[index * 3 + 1], plte[index * 3 + 2], alpha))
        rows.append(row)
        prev = line
    return rows


def png_bytes(rows):
    """Minimal RGBA8 PNG: IHDR, one IDAT (filter 0 on every row, zlib level 9), IEND."""
    height, width = len(rows), len(rows[0])

    def chunk(tag, body):
        return struct.pack(">I", len(body)) + tag + body + struct.pack(">I", zlib.crc32(tag + body) & 0xFFFFFFFF)

    raw = b"".join(b"\x00" + bytes(c for texel in row for c in texel) for row in rows)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def luma(r, g, b):
    return 0.2126 * r + 0.7152 * g + 0.0722 * b


def saturation(r, g, b):
    hi, lo = max(r, g, b), min(r, g, b)
    return 0.0 if hi == 0 else (hi - lo) / hi


# The rules: each takes the texel's (r, g, b) and returns whether it glows.
def warm(min_luma, min_warmth=60):
    """Flames, embers, molten cracks: bright, and far more red than blue."""
    return lambda r, g, b: luma(r, g, b) >= min_luma and r >= g and r - b >= min_warmth


def bright(min_luma):
    """Specks and panes: anything at least this bright."""
    return lambda r, g, b: luma(r, g, b) >= min_luma


def vivid(min_saturation, min_luma):
    """Glyphs and gems on a gray ground: saturated and bright enough."""
    return lambda r, g, b: saturation(r, g, b) >= min_saturation and luma(r, g, b) >= min_luma


def bluish(min_lead, min_luma):
    """Blue and cyan gems and caps: blue leads red by at least min_lead."""
    return lambda r, g, b: b - r >= min_lead and luma(r, g, b) >= min_luma


# (folder, texture, rule). Blocks name their atlas tile; items their sprite.
MASKS = [
    ("blocks", "torch", warm(150)),
    ("blocks", "lantern_lit", bright(150)),
    ("blocks", "glow_mushroom", bluish(40, 90)),
    ("blocks", "glow_moss", vivid(0.45, 70)),
    ("blocks", "fungal_cap", bright(190)),
    ("blocks", "ember_bloom", warm(110)),
    ("blocks", "crystal_block", bright(170)),
    ("blocks", "crystal_log_side", bright(150)),
    ("blocks", "crystal_log_top", bright(150)),
    ("blocks", "magma_block", warm(120, 90)),
    ("blocks", "tower_altar_top", bluish(60, 90)),
    ("blocks", "waystone_surface_runes", vivid(0.35, 90)),
    ("blocks", "waystone_surface_runes_upper", vivid(0.35, 90)),
    ("blocks", "waystone_hell_runes", vivid(0.45, 70)),
    ("blocks", "waystone_hell_runes_upper", vivid(0.45, 70)),
    ("blocks", "waystone_sky_runes", bluish(25, 185)),
    ("blocks", "waystone_sky_runes_upper", bluish(25, 185)),
    ("blocks", "waystone_underground_runes", vivid(0.45, 90)),
    ("blocks", "waystone_underground_runes_upper", vivid(0.45, 90)),
    ("blocks", "waystone_volcano_runes", vivid(0.45, 90)),
    ("blocks", "waystone_volcano_runes_upper", vivid(0.45, 90)),
]

WHITE = (255, 255, 255, 255)
BLACK = (0, 0, 0, 255)


def mask_of(source, rule):
    return [[WHITE if a > 0 and rule(r, g, b) else BLACK for (r, g, b, a) in row] for row in source]


def outputs():
    for folder, name, rule in MASKS:
        source = read_png(os.path.join(TEXTURES, folder, name + ".png"))
        rows = mask_of(source, rule)
        lit = sum(texel == WHITE for row in rows for texel in row)
        if lit == 0:
            raise SystemExit(f"{folder}/{name}: the rule picks no texel")
        yield os.path.join(TEXTURES, folder + "_emissive", name + ".png"), png_bytes(rows), lit


def main():
    check = "--check" in sys.argv[1:]
    stale = False
    for path, data, lit in outputs():
        rel = os.path.relpath(path, os.path.join(HERE, ".."))
        if check:
            same = os.path.exists(path) and open(path, "rb").read() == data
            stale |= not same
            print(("ok    " if same else "STALE ") + rel)
            continue
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "wb") as f:
            f.write(data)
        print(f"wrote {rel} ({lit} glowing texels)")
    sys.exit(1 if stale else 0)


if __name__ == "__main__":
    main()
