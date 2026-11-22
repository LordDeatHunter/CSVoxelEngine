"""Deterministic generator of the progression rework's placeholder sprites and tiles (plans/PROGRESSION.md; every
output is listed in USER_TODO.md).

Every output is a palette swap of an existing sprite or tile, never noise: the source's chosen pixels (a predicate:
every opaque pixel, or only the cool gray metal of a tin or iron tool, leaving its wooden haft) are repainted with a
small fixed ramp (5 shades, darkest first), each picked by the source shade's luminance rank spread over the ramp; the
rest is kept. So an output keeps its source's silhouette and shading and only its material changes.

No randomness and no image library: the stdlib PNG reader and writer of generate-vulcanite-sprites.py, so re-running
reproduces every file byte for byte. Run from the repo root:
    python -I tools/generate-progression-sprites.py           (writes every output)
    python -I tools/generate-progression-sprites.py --check   (exit 1 if any file differs)
"""
import os
import struct
import sys
import zlib

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ITEMS = os.path.join(ROOT, "OpenGLTest", "assets", "textures", "items")
BLOCKS = os.path.join(ROOT, "OpenGLTest", "assets", "textures", "blocks")

RAMPS = {
    "fireclay": ((120, 108, 92), (156, 142, 120), (190, 176, 150), (216, 204, 178), (236, 228, 206)),
    "fire_brick": ((110, 82, 52), (160, 120, 74), (200, 160, 104), (226, 192, 132), (244, 220, 170)),
    "coke": ((34, 34, 38), (58, 58, 64), (86, 86, 94), (120, 122, 130), (160, 162, 170)),
    "lead": ((44, 48, 60), (70, 76, 92), (100, 108, 126), (132, 140, 158), (168, 176, 192)),
    "silver": ((90, 96, 108), (140, 148, 160), (186, 192, 202), (220, 224, 232), (248, 250, 255)),
    "gold": ((110, 70, 10), (170, 120, 20), (220, 170, 40), (246, 210, 80), (255, 240, 150)),
    "pewter": ((70, 74, 72), (104, 110, 106), (140, 146, 140), (172, 178, 170), (204, 208, 200)),
    "sterling": ((100, 98, 100), (150, 148, 150), (196, 194, 194), (228, 226, 224), (252, 250, 246)),
    "electrum": ((120, 96, 40), (170, 146, 70), (212, 190, 110), (236, 220, 150), (252, 242, 196)),
    "steel": ((40, 46, 56), (68, 78, 92), (104, 116, 132), (146, 158, 174), (196, 206, 220)),
    "hot_steel": ((120, 20, 10), (190, 50, 15), (235, 110, 30), (250, 175, 60), (255, 235, 150)),
    "wormscale": ((70, 50, 30), (115, 85, 50), (165, 125, 75), (205, 170, 110), (235, 210, 160)),
    "fang": ((95, 85, 70), (150, 140, 115), (200, 190, 160), (230, 222, 195), (250, 246, 230)),
}

# The ore blocks and their chunk items, by metal, with the ore tile each is recolored from and which pixels: galena is
# the coal tile's dark cobbles in lead gray, argentite the hematite tile's specks in silver, gold ore the cassiterite
# tile's specks in gold
ORES = {
    "lead": ("galena_ore", "coal_ore", "all"),
    "silver": ("argentite_ore", "hematite_ore", "warm"),
    "gold": ("gold_ore", "cassiterite_ore", "warm"),
}

# (output dir, output name, source dir, source name, predicate, ramp)
SPRITES = (
    (BLOCKS, "fireclay", BLOCKS, "sea_clay", "all", "fireclay"),
    (ITEMS, "fireclay_ball", ITEMS, "mudball", "all", "fireclay"),
    (ITEMS, "fireclay_brick_raw", ITEMS, "mud_brick", "all", "fireclay"),
    (ITEMS, "fire_brick", ITEMS, "mud_brick", "all", "fire_brick"),
    (ITEMS, "coke", ITEMS, "coal", "all", "coke"),
    (BLOCKS, "faucet", BLOCKS, "mud_bricks", "all", "fire_brick"),
)

# Every cast metal: ingot, ring and the ingot pile's face; the tool metals also their heads, tools, crushed ore, ore
# chunk and ore tile; lead and silver their ring-made armor
for _metal in ("lead", "silver", "gold", "pewter", "sterling", "electrum"):
    SPRITES += (
        (ITEMS, _metal + "_ingot", ITEMS, "tin_ingot", "all", _metal),
        (ITEMS, _metal + "_ring", ITEMS, "tin_ring", "all", _metal),
        (BLOCKS, _metal + "_ingot_block", BLOCKS, "tin_ingot_block", "all", _metal),
    )
for _metal, (_ore, _ore_tile, _ore_pixels) in ORES.items():
    SPRITES += (
        (ITEMS, _metal + "_pickaxe_head", ITEMS, "tin_pickaxe_head", "all", _metal),
        (ITEMS, _metal + "_axe_head", ITEMS, "tin_axe_head", "all", _metal),
        (ITEMS, _metal + "_sword_head", ITEMS, "tin_sword_head", "all", _metal),
        (ITEMS, _metal + "_pickaxe", ITEMS, "tin_pickaxe", "cool", _metal),
        (ITEMS, _metal + "_axe", ITEMS, "tin_axe", "cool", _metal),
        (ITEMS, _metal + "_sword", ITEMS, "tin_sword", "cool", _metal),
        (ITEMS, "crushed_" + _metal, ITEMS, "crushed_tin", "all", _metal),
        (ITEMS, _ore, ITEMS, "cassiterite_ore", "all", _metal),
        (BLOCKS, _ore, BLOCKS, _ore_tile, _ore_pixels, _metal),
    )
for _metal in ("lead", "silver"):
    for _piece in ("cap", "tunic", "pants", "boots", "gloves"):
        SPRITES += ((ITEMS, _metal + "_" + _piece, ITEMS, "bronze_" + _piece, "all", _metal),)

# Steel: the bloom, every forged part hot (glowing) and finished, and the tools, all recolored from iron's
SPRITES += ((ITEMS, "steel_bloom", ITEMS, "bloom", "all", "steel"),)
for _part in ("pickaxe_head", "axe_head", "sword_head", "cap", "tunic", "pants", "boots", "gloves"):
    SPRITES += (
        (ITEMS, "steel_" + _part, ITEMS, "iron_" + _part, "all", "steel"),
        (ITEMS, "hot_steel_" + _part, ITEMS, "iron_" + _part, "all", "hot_steel"),
    )
for _tool in ("pickaxe", "axe", "sword"):
    SPRITES += ((ITEMS, "steel_" + _tool, ITEMS, "iron_" + _tool, "cool", "steel"),)

# The sandworm's uniques
SPRITES += (
    (ITEMS, "wormscale_tunic", ITEMS, "bronze_tunic", "all", "wormscale"),
    (ITEMS, "fang_dagger", ITEMS, "copper_dagger", "all", "fang"),
)


def _paeth(a, b, c):
    p = a + b - c
    pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
    if pa <= pb and pa <= pc:
        return a
    return b if pb <= pc else c


def read_png(path):
    """Returns (width, height, rows of RGBA tuples) for an 8-bit RGB or RGBA, non-interlaced PNG."""
    with open(path, "rb") as f:
        data = f.read()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError(path + ": not a PNG")
    pos, idat, width, height, channels = 8, b"", 0, 0, 0
    while pos < len(data):
        length = struct.unpack(">I", data[pos:pos + 4])[0]
        tag = data[pos + 4:pos + 8]
        body = data[pos + 8:pos + 8 + length]
        pos += 12 + length
        if tag == b"IHDR":
            width, height, depth, color, _, _, interlace = struct.unpack(">IIBBBBB", body)
            if depth != 8 or color not in (2, 6) or interlace != 0:
                raise ValueError(path + ": only 8-bit RGB/RGBA, non-interlaced PNGs are read")
            channels = 3 if color == 2 else 4
        elif tag == b"IDAT":
            idat += body
        elif tag == b"IEND":
            break
    raw = zlib.decompress(idat)
    stride = width * channels
    rows, prev, i = [], bytearray(stride), 0
    for _ in range(height):
        kind = raw[i]
        line = bytearray(raw[i + 1:i + 1 + stride])
        i += 1 + stride
        for x in range(stride):
            a = line[x - channels] if x >= channels else 0
            b = prev[x]
            c = prev[x - channels] if x >= channels else 0
            if kind == 1:
                line[x] = (line[x] + a) & 0xFF
            elif kind == 2:
                line[x] = (line[x] + b) & 0xFF
            elif kind == 3:
                line[x] = (line[x] + ((a + b) >> 1)) & 0xFF
            elif kind == 4:
                line[x] = (line[x] + _paeth(a, b, c)) & 0xFF
            elif kind != 0:
                raise ValueError(path + ": bad filter type")
        prev = line
        row = []
        for x in range(width):
            px = tuple(line[x * channels:(x + 1) * channels])
            row.append(px if channels == 4 else px + (255,))
        rows.append(row)
    return width, height, rows


def png_bytes(width, height, texel):
    """Minimal RGBA8 PNG: IHDR, one IDAT (filter 0 on every row, zlib level 9), IEND."""

    def chunk(tag, data):
        body = tag + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    rows = []
    for y in range(height):
        row = bytearray()
        for x in range(width):
            row += bytes(texel(x, y))
        rows.append(b"\x00" + bytes(row))
    png = b"\x89PNG\r\n\x1a\n"
    png += chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(b"".join(rows), 9))
    png += chunk(b"IEND", b"")
    return png


def _luma(px):
    return 299 * px[0] + 587 * px[1] + 114 * px[2]


def _luma(px):
    return 299 * px[0] + 587 * px[1] + 114 * px[2]


PREDICATES = {
    # every opaque pixel
    "all": lambda px: px[3] > 0,
    # a tin or iron tool's cool gray metal (blue at or over red); the warm brown haft is kept
    "cool": lambda px: px[3] > 0 and px[2] >= px[0],
    # an ore tile's warm specks (red well over blue); the cool rock around them is kept
    "warm": lambda px: px[3] > 0 and px[0] > px[2] + 20,
}


def recolor(rows, chosen, ramp):
    """A texel function: the source with every chosen shade repainted by its luminance rank, spread over the ramp."""
    shades = sorted({_luma(px) for row in rows for px in row if chosen(px)})
    last = max(len(shades) - 1, 1)

    def texel(x, y):
        px = rows[y][x]
        if not chosen(px):
            return px
        rank = shades.index(_luma(px))
        return ramp[round(rank * (len(ramp) - 1) / last)] + (px[3],)

    return texel


def outputs():
    result = []
    for out_dir, name, src_dir, source, predicate, ramp in SPRITES:
        width, height, rows = read_png(os.path.join(src_dir, source + ".png"))
        texel = recolor(rows, PREDICATES[predicate], RAMPS[ramp])
        result.append((os.path.join(out_dir, name + ".png"), png_bytes(width, height, texel)))
    return result


def main():
    check = "--check" in sys.argv
    stale = []
    for path, data in outputs():
        old = None
        if os.path.exists(path):
            with open(path, "rb") as f:
                old = f.read()
        same = old == data
        if check:
            if not same:
                stale.append(os.path.relpath(path, ROOT))
            continue
        if not same:
            with open(path, "wb") as f:
                f.write(data)
        print("wrote" if not same else "unchanged", os.path.relpath(path, ROOT))
    if check:
        for path in stale:
            print("differs:", path)
        sys.exit(1 if stale else 0)


if __name__ == "__main__":
    main()
