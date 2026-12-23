"""Deterministic generator of the progression rework's placeholder sprites and tiles (every
output is listed in USER_TODO.md).

Ore blocks, chunks and crushed piles use original pixel patterns. Each other output is a palette swap of an existing sprite or tile, never noise: the source's chosen pixels (a predicate:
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
    "coke": ((34, 34, 38), (58, 58, 64), (86, 86, 94), (120, 122, 130), (160, 162, 170)),
    "lead": ((44, 48, 60), (70, 76, 92), (100, 108, 126), (132, 140, 158), (168, 176, 192)),
    "silver": ((90, 96, 108), (140, 148, 160), (186, 192, 202), (220, 224, 232), (248, 250, 255)),
    "gold": ((110, 70, 10), (170, 120, 20), (220, 170, 40), (246, 210, 80), (255, 240, 150)),
    "pewter": ((70, 74, 72), (104, 110, 106), (140, 146, 140), (172, 178, 170), (204, 208, 200)),
    "sterling": ((100, 98, 100), (150, 148, 150), (196, 194, 194), (228, 226, 224), (252, 250, 246)),
    "electrum": ((120, 96, 40), (170, 146, 70), (212, 190, 110), (236, 220, 150), (252, 242, 196)),
    "steel": ((40, 46, 56), (68, 78, 92), (104, 116, 132), (146, 158, 174), (196, 206, 220)),
    "hot_steel": ((120, 20, 10), (190, 50, 15), (235, 110, 30), (250, 175, 60), (255, 235, 150)),
    "fang": ((95, 85, 70), (150, 140, 115), (200, 190, 160), (230, 222, 195), (250, 246, 230)),
}

# (output dir, output name, source dir, source name, predicate, ramp)
SPRITES = (
    (ITEMS, "fireclay_ball", ITEMS, "mudball", "all", "fireclay"),
)

# Every cast metal: ingot and ring; the tool metals also their heads and tools
for _metal in ("lead", "silver", "gold", "pewter", "sterling", "electrum"):
    SPRITES += (
        (ITEMS, _metal + "_ingot", ITEMS, "tin_ingot", "all", _metal),
        (ITEMS, _metal + "_ring", ITEMS, "tin_ring", "all", _metal),
    )
for _metal in ("lead", "silver", "gold"):
    SPRITES += (
        (ITEMS, _metal + "_pickaxe_head", ITEMS, "tin_pickaxe_head", "all", _metal),
        (ITEMS, _metal + "_axe_head", ITEMS, "tin_axe_head", "all", _metal),
        (ITEMS, _metal + "_sword_head", ITEMS, "tin_sword_head", "all", _metal),
        (ITEMS, _metal + "_pickaxe", ITEMS, "tin_pickaxe", "cool", _metal),
        (ITEMS, _metal + "_axe", ITEMS, "tin_axe", "cool", _metal),
        (ITEMS, _metal + "_sword", ITEMS, "tin_sword", "cool", _metal),
    )
# Steel: the bloom, tool heads hot (glowing) and finished, and the tools, all recolored from iron's
SPRITES += ((ITEMS, "steel_bloom", ITEMS, "bloom", "all", "steel"),)
for _part in ("pickaxe_head", "axe_head", "sword_head"):
    SPRITES += (
        (ITEMS, "steel_" + _part, ITEMS, "iron_" + _part, "all", "steel"),
        (ITEMS, "hot_steel_" + _part, ITEMS, "iron_" + _part, "all", "hot_steel"),
    )
for _tool in ("pickaxe", "axe", "sword"):
    SPRITES += ((ITEMS, "steel_" + _tool, ITEMS, "iron_" + _tool, "cool", "steel"),)

# The sandworm's dagger
SPRITES += (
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


PREDICATES = {
    # every opaque pixel
    "all": lambda px: px[3] > 0,
    # a tin or iron tool's cool gray metal (blue at or over red); the warm brown haft is kept
    "cool": lambda px: px[3] > 0 and px[2] >= px[0],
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


# Each mineral has its own cleavage, shared by the vein, broken chunks and fines.
# Rows run from the lit upper edges down to the recessed faces.
MINERALS = {
    "tin": ("cassiterite", "342d36 504149 705655 7b7880 9298a4 b2bcc7 d5dee3 f5f4ec", (
        (".....6654...", "....676554..", "...65544332.", "..554543322.", ".4545433221.",
         ".344543221..", "..34543221..", "..3443221...", "...33221....", "....221....."),
        ("..6654..", ".765544.", "65544332", ".5544322", ".4544321", "..45432.", "...4321.", "....21.."),
        (".665.", "65443", "45432", ".4432", "..32."),
        (".65", "543", ".32"))),
    "cinnabar": ("cinnabar", "361825 521e2b 722532 932e36 b63e39 d55242 eb7354 f8a274", (
        ("...4555554...", ".45666554432.", "4554433333221", "3433222122111", ".23211233211.",
         "...12344321..", "....221110..."),
        ("..56654..", ".67665543", "554443332", "443332221", ".3322211.", "..2110..."),
        ("..654.", ".76543", "544332", ".3321."),
        ("653", "432"))),
    "lead": ("galena", "242432 343447 47495e 5c6079 777e96 959eb4 b6bfd1 dce1e8", (
        ("....66555...", "..66555544..", "665554444433", "554443333321", "433332223321",
         "433332223321", "433322223211", "332222123211", ".22221112210", "...1111110..", ".....110...."),
        ("...7665..", ".65555443", "654444332", "543333221", "433332221", "433232211", "32222110.", "..1110..."),
        ("..6554", "655443", "433221", "432221", ".2211.", "...0.."),
        ("654", "432", "21."))),
    "silver": ("argentite", "16202b 253442 374b59 4e6572 718691 99acb3 c3d2d5 edf5ef", (
        ("......544...", "....565443..", "...65443332.", "..6543322321", ".44332212321",
         "34322211221.", "2321112321..", ".22112331...", "..11121.....", "...10......."),
        (".....65..", "...67543.", "..6544332", ".54322321", "43212321.", "3212321..", ".21211...", "..10....."),
        ("...76.", "..6543", ".53221", "32211.", ".11..."),
        (".64", "53.", "2.."))),
    "gold": ("gold", "473134 644332 856034 a87b35 ca9a3c e6b848 f7d76b ffefa4", (
        ("....5666....", "..5677665...", ".5666554654.", ".65444444553", "544433334443",
         "443332233332", ".3322233221.", "..22332111..", "....1110...."),
        ("..566...", ".677655.", "56555664", "54434553", ".3323442", "..22332.", "....11.."),
        ("..66..", ".67554", "554443", "43332.", ".211.."),
        (".65", "543", ".2."))),
}


def mineral_image(metal, form):
    _, ramp, pieces = MINERALS[metal]
    colors = [tuple(bytes.fromhex(h)) + (255,) for h in ramp.split()]
    pixels = [[(0, 0, 0, 0)] * 32 for _ in range(32)]

    def stamp(x, y, rows, shift=0, flip=False):
        for j, row in enumerate(rows):
            for i, c in enumerate(row[::-1] if flip else row):
                if c != ".":
                    pixels[(y+j) % 32][(x+i) % 32] = colors[max(0, min(7, int(c) + shift))]

    if form == "block":
        # Stagger the dark beds across the seams before painting the exposed faces.
        for y, starts in enumerate(((0, 10, 21), (5, 16, 26), (1, 12, 22), (6, 17, 27), (2, 13, 23))):
            for x in starts:
                stamp(x, y*6, pieces[0], -2, True)
        if metal == "tin":
            # Twinned pale prisms in a warm, iron-stained fracture bed.
            layout = [(0, -3, 0, 0), (1, 6, 5, -1), (0, 14, -3, -1), (1, 24, 2, 0),
                      (0, 9, 12, 0), (1, 0, 15, -1), (0, 21, 12, -1), (2, 17, 10, 0),
                      (0, 1, 23, -1), (1, 14, 24, 0), (2, 22, 22, 0), (2, 28, 26, -1)]
        elif metal == "cinnabar":
            # Vermilion terraces break into small, brighter plates along the fault.
            layout = [(0, -4, 2, 0), (0, 7, -2, -1), (0, 17, 5, 0), (0, 2, 13, -1),
                      (0, 19, 17, -1), (0, 8, 24, 0), (1, 8, 7, 0), (1, 15, 13, -1),
                      (1, -2, 21, 0), (1, 23, 26, -1), (2, 6, 18, 0), (2, 24, 1, 0),
                      (2, 27, 12, -1), (3, 19, 22, 0), (3, 2, 29, -1)]
        elif metal == "lead":
            layout = [(0, -3, -3, 0), (1, 10, 0, -1), (0, 19, -2, -1), (0, 4, 8, -1),
                      (2, 1, 6, 0), (1, 16, 9, 0), (1, 25, 12, -1), (0, 12, 18, 0),
                      (1, 3, 21, 0), (2, 9, 19, -1), (2, 23, 23, 0), (2, 16, 29, -1)]
        elif metal == "silver":
            layout = [(0, 3, 0, -1), (0, 16, -4, -1), (1, 25, 7, -1), (0, -2, 13, -1),
                      (0, 10, 9, 0), (1, 18, 16, -1), (0, 7, 23, -1), (0, 22, 22, 0),
                      (2, 1, 20, 0), (2, 18, 2, 0), (3, 6, 12, 0), (3, 15, 20, 0)]
            # Fine native silver tracing a fork in the dark sulfide.
            stamp(21, 5, ("..45...", ".54....", "65..34.", ".6554..", "..46...", "...75..", "....64.", ".....4."))
            stamp(1, 24, ("...45.", "..54..", ".65.34", "54754.", "...5..", "...43."))
        else:
            # Keep the broad diagonal vein, hooked left pocket and scattered smaller nuggets.
            layout = [(0, 0, -1, 0), (1, 12, 3, 0), (2, 18, 8, 0), (2, 21, 10, -1),
                      (1, 4, 14, 0), (2, 8, 18, -1), (1, 27, 17, 0), (0, -2, 24, 0),
                      (1, 18, 25, 0), (2, 27, 4, 0), (3, 24, 7, 0), (3, 18, 22, 0)]
        for row in pixels:
            for i, color in enumerate(row):
                if not color[3]:
                    row[i] = colors[1]
    elif form == "chunk":
        layout = {
            "tin": [(0, 8, 3, 0), (1, 18, 7, -1), (0, 1, 10, -1), (0, 11, 10, 0),
                    (1, 21, 14, 0), (1, 6, 17, 0), (0, 13, 19, -1), (2, 10, 14, -1)],
            "lead": [(0, 14, 5, -1), (0, 5, 7, 0), (1, 2, 14, -1), (0, 10, 15, 0),
                     (1, 21, 13, -1), (2, 7, 20, 0), (2, 19, 21, -1), (3, 5, 13, 0)],
            "silver": [(0, 12, 3, -1), (1, 5, 9, 0), (0, 18, 10, 0), (0, 9, 12, 0),
                       (1, 2, 17, -1), (1, 15, 19, 0), (2, 9, 23, 0), (2, 23, 18, -1)],
            "gold": [(0, 6, 6, -1), (1, 17, 5, 0), (0, 17, 11, -1), (0, 2, 13, 0),
                     (0, 9, 15, 0), (1, 18, 19, 0), (2, 6, 20, -1), (3, 13, 10, 0)]
        }[metal]
    else:
        layout = {
            "tin": [(1, 12, 9, 0), (2, 6, 14, -1), (2, 16, 16, 0), (3, 23, 12, 0),
                    (3, 11, 19, 0), (3, 21, 20, -1), (3, 4, 19, 0), (3, 7, 9, -1)],
            "lead": [(2, 8, 10, 0), (3, 18, 9, 0), (1, 14, 13, 0), (3, 4, 16, -1),
                     (2, 8, 17, -1), (2, 20, 17, 0), (3, 14, 21, 0), (3, 25, 14, -1)],
            "silver": [(2, 15, 9, 0), (3, 6, 12, 0), (1, 9, 13, 0), (3, 4, 18, -1),
                       (2, 17, 16, 0), (3, 23, 13, 0), (3, 13, 21, 0), (3, 24, 20, -1)],
            "gold": [(3, 9, 9, 0), (2, 16, 11, 0), (1, 9, 14, 0), (3, 4, 16, 0),
                     (2, 16, 18, -1), (3, 23, 16, 0), (3, 8, 21, -1), (3, 21, 9, -1)]
        }[metal]
    for kind, x, y, shift in layout:
        stamp(x, y, pieces[kind], shift)
    if form == "chunk" and metal == "silver":
        stamp(9, 12, ("...46...", "..57....", ".56...45", "45.4565.", ".6764...", "...54...", "....4..."))
    if form != "block":
        for y in range(1, 31):
            for x in range(1, 31):
                if pixels[y][x][3] and pixels[y][x] != colors[0]:
                    for i, j in ((x-1, y), (x+1, y), (x, y-1), (x, y+1)):
                        if not pixels[j][i][3]:
                            pixels[j][i] = colors[0]
    return png_bytes(32, 32, lambda x, y: pixels[y][x])


def outputs():
    result = []
    for out_dir, name, src_dir, source, predicate, ramp in SPRITES:
        width, height, rows = read_png(os.path.join(src_dir, source + ".png"))
        texel = recolor(rows, PREDICATES[predicate], RAMPS[ramp])
        result.append((os.path.join(out_dir, name + ".png"), png_bytes(width, height, texel)))
    for metal, (ore, _, _) in MINERALS.items():
        result.append((os.path.join(BLOCKS, ore + "_ore.png"), mineral_image(metal, "block")))
        if metal == "cinnabar":
            continue
        for name, form in ((ore + "_ore", "chunk"), ("crushed_" + metal, "crushed")):
            result.append((os.path.join(ITEMS, name + ".png"), mineral_image(metal, form)))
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
