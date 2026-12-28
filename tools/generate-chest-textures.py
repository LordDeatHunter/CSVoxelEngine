"""Deterministic generator of the chest art.

Every chest block shares one Blockbench model (OpenGLTest/assets/models/block/chest.bbmodel: a hollow base, a
hinged lid and a latch) and differs only in its skin. For each variant this writes:
  OpenGLTest/assets/textures/chests/chest_<variant>.png              the 128 x 128 skin the model's face UVs address
                                                                     (64 x 64 UV units, two texels per model pixel,
                                                                     the density of a block tile)
  OpenGLTest/assets/textures/blocks/chest_<variant>_{front,back,left,right,top,bottom}.png   the 32 x 32 tiles of the static twin,
                                                                     models/block/chest.json (the inventory icon,
                                                                     the held block, drops and break particles),
                                                                     cut from the very faces the skin is built of

The skin layout (REGIONS, in model pixels) is the one the model's faces were mapped to in Blockbench; moving a
region means remapping those faces. The chests of one place each are designed in chest_designs.py. Every texel comes from a fixed rule and a
small hand-picked palette, and the PNG writer (stdlib zlib and struct, filter 0, level 9) is the one the other
generators use, so re-running reproduces every file byte for byte. Run from the repo root:
    python -I tools/generate-chest-textures.py           (writes every file)
    python -I tools/generate-chest-textures.py --check   (exit 1 if any file differs)
"""
import base64
import json
import os
import struct
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder
import chest_designs as designs

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SKIN_DIR = os.path.join(ROOT, "OpenGLTest", "assets", "textures", "chests")
BLOCK_DIR = os.path.join(ROOT, "OpenGLTest", "assets", "textures", "blocks")

TEXELS = 2          # texels per model pixel
SKIN_UNITS = 64     # the skin is 64 x 64 model pixels
TILE = 32           # a block tile, 16 model pixels a side

# ---- the skin layout, in model pixels: name -> (x, y, width, height) ------------------------------

REGIONS = {
    "base_front": (0, 0, 14, 10),
    "base_back": (14, 0, 14, 10),
    "base_left": (28, 0, 14, 10),
    "base_right": (42, 0, 14, 10),
    "base_bottom": (0, 10, 14, 14),
    "base_rim": (14, 10, 14, 14),      # the top of the base walls
    "base_floor": (28, 10, 14, 14),    # the inside floor
    "base_inner": (42, 10, 14, 10),    # every inside wall of the base
    "lid_top": (0, 24, 14, 14),
    "lid_front": (14, 24, 14, 4),
    "lid_back": (14, 28, 14, 4),
    "lid_left": (14, 32, 14, 4),
    "lid_right": (14, 36, 14, 4),
    "lid_rim": (28, 24, 14, 14),       # the underside of the lid walls
    "lid_ceiling": (42, 24, 14, 14),   # the inside of the lid's top
    "lid_inner": (0, 38, 14, 4),       # every inside wall of the lid
    "latch_front": (14, 40, 2, 4),
    "latch_side": (16, 40, 1, 4),
    "latch_end": (17, 40, 2, 1),
    "latch_back": (19, 40, 2, 4),
}

ramp = designs.ramp


# The oak planks the chests were first cut from, as shades of OAK. Kept here, so redrawing the block's tile does not
# change (or break) the chests.
OAK = ramp("583e27 7b5b39 8b6840 9e794c ac8656 b8915e")
GRAIN = [[int(shade) for shade in row] for row in """
    55555544554044444444444444444445
    33333332235151433333344443322333
    33213331135154333443333444322213
    23113331133034453444333221133111
    13331132241014443444332221133311
    33332233341011333455432222322333
    21122222112012111111112221122112
    00000000000001100000011111011000
    44444444444444444444444444414444
    23333344433322114422321131404131
    33333444443422243311121333405355
    34443453444442233331123333311354
    55443335444444333332233311212333
    55444355433333321332222321212133
    22211222211222221112221122212222
    01100011000110000110110000011100
    44404444554455444455444555544444
    41405144444432233213333333553333
    44515444334433333111333333553354
    43515433334111333111333333443354
    44111333312222223112333333443335
    41101133322332223223344333333455
    22102112221122211222111122111111
    01000111100000001100000110111011
    54444444554444455440444444445545
    33443222333333322141414434445544
    44441233332233321541433354443344
    44331213331133334430333554433355
    33332213333322333410233444433333
    23333333333222333120214433333332
    21121111112222222220222221112222
    00000000000000000000011110110000
""".split()]

# The pickaxe's blue-gray iron with midtones for the broad faces. Leave the darkest
# swatch to the keyhole and the brightest to the edge of a catch.
IRON = ramp("393e48 454b56 555b67 6b737f 848c9a a9b1bd")
BRASS = ramp("64462e 795637 906b43 a87f4d bf995e d8b77e")
HIDE = ramp("503827 61432d 755339 886442 9b7754 b8915e")
MOSS = ramp("3b473b 505b42 66704e 7d845a 92986b aab080")
ASH = ramp("403339 503f41 634d48 765e54 896f60 a08672")
SLATE = ramp("33313c 423f4b 524e5b 665f69 79717a 908993")
COPPER = ramp("613d34 754a3c 8e5d47 a57355 ba8d69 d4a982")
FROST = ramp("495867 586d7d 718696 8ca1ad a5b9c0 c3d1d2")
TEAL = ramp("33484d 435d60 527572 678e87 82a79b a6c8b5")
# The Lost Garden's: damp old boards, the vine that binds them, and the treasury's red heartwood under amber
DAMP = ramp("33261a 463421 5c462b 735a37 8b7046 a88b5a")
VINE = ramp("263f32 31553a 426939 57803d 719844 91ae54")  # the bush of garden_greens.py
HEARTWOOD = ramp("3c1f18 52291d 6b3825 844a2d 9f6138 bf8149")
AMBER = ramp("6e3a10 945213 bd7018 dc9128 f2b445 ffdb85")


def finish(boards, band, clasp, motif, metal=False, overgrown=False):
    return dict(body=boards, trim=band, latch=clasp, motif=motif, metal=metal, overgrown=overgrown)


VARIANTS = {
    "wooden": finish(OAK, OAK, IRON, None),
    "iron": finish(IRON, IRON, BRASS, "iron", True),
    "bronze": finish(BRASS, COPPER, TEAL, "bronze", True),
    "ruin_surface": finish(HIDE, MOSS, BRASS, "ruin_surface"),
    "ruin_underground": finish(ASH, IRON, COPPER, "ruin_underground"),
    "ruin_sky": finish(FROST, BRASS, FROST, "ruin_sky"),
    "ruin_hell": finish(ASH, SLATE, COPPER, "ruin_hell"),
    "volcanic": finish(SLATE, COPPER, BRASS, "volcanic", True),
    "garden": finish(DAMP, VINE, BRASS, "garden", overgrown=True),
    "garden_treasury": finish(HEARTWOOD, AMBER, VINE, "garden_treasury", overgrown=True),
}

VARIANTS |= {name: finish(pal["body"], pal["trim"], pal["latch"], None) | pal | {"design": name}
             for name, pal in designs.DESIGNS.items()}

# What grows over a garden chest: pale roots up from the ground (column, the row they reach) and moss hanging off the lid
PALE_ROOT = ramp("5d432b 94734a b8975f")
ROOTS = ((8, 17), (1, 12), (21, 14), (25, 19))
MOSS_DRIP = (2, 3, 1, 1, 2, 4, 3, 1, 0, 1, 2, 1, 0, 2, 3, 2, 1)


def paint(width, height, texel):
    return [[texel(x, y) for x in range(width)] for y in range(height)]


def panel(pal, x, y, seed, top=False):
    # All plank faces use a crop, including the staggered joints and one-texel seams.
    grain = GRAIN[y % 32][(x + 7 * seed) % 32]
    if pal["metal"]:
        # Broad broken reflections catch the bevel on the top and left.
        diagonal = (x + y // 2 + seed * 3) % 28
        grain = 2 + (diagonal < 9) + (diagonal in (1, 2, 6)) + (grain == 5)
        if y % 12 == 11:
            grain = 1
        elif y % 12 == 0:
            grain = 4
    if top:
        return pal["body"][grain]
    return pal["body"][max(0, grain - (x in (0, 27)))]


SIGILS = {
    "iron": ("######", ".####.", "..##..", "..##..", ".####.", "######"),
    "bronze": ("..##..", "#.##.#", ".####.", ".####.", "#.##.#", "..##.."),
    "ruin_surface": ("....##", "...###", "##.##.", ".###..", "..#...", "..#..."),
    "ruin_underground": (".####.", "##.###", "...##.", "..##..", ".##...", "##...."),
    "ruin_sky": ("#....#", "##..##", ".####.", "..##..", ".####.", "..##.."),
    "ruin_hell": ("...#..", ".#.##.", ".####.", "##.###", "##..##", ".####."),
    "volcanic": ("..##..", "#....#", "..##..", ".####.", ".#..#.", "##..##"),
    "garden": ("...###", ".#####", ".####.", "####..", ".##...", "#....."),
    "garden_treasury": ("#.##.#", ".####.", "##..##", "##..##", ".####.", "#.##.#"),
}


def binding(pal, edge, along):
    # Slim leather or metal bindings, with a rolled edge and a pair of sunk pins.
    band = pal["trim"]
    if edge == 5 and along in (3, 15, 24):
        return band[5]
    if edge == 5 and along in (4, 16, 25):
        return band[1]
    return band[(3, 4, 2, 1)[edge - 3] - (along % 13 in (7, 8))]


def growth(x, row, face):
    """The root or moss texel of an overgrown chest's side, or None where its boards show."""
    drip = MOSS_DRIP[(x + face * 5) % len(MOSS_DRIP)]
    if row < drip:
        return VINE[4 if row == 0 else 2 if row == drip - 1 else 3]
    for i, (column, reach) in enumerate(ROOTS):
        at = (column + face * 3) % 26 + ((row + 2 * i) // 6 % 2)
        if row >= reach and x in (at, at + 1):
            return PALE_ROOT[(2 if row % 5 else 1) if x == at else 0]
    return None


def side_face(pal, width, height, seed, lid):
    body, trim = pal["body"], pal["trim"]
    face = seed % 10

    def texel(x, y):
        e = min(x, width - 1 - x)
        row = y if lid else y + 8
        if row == 8:
            return body[0]
        grown = growth(x, row, face) if pal["overgrown"] else None
        if grown and not (face == 1 and e >= 10 and row >= 4):
            return grown
        if face == 1 and 4 <= row <= 14 and e >= 10 + max(0, row - 12, 6 - row):
            # Cast shadow, inset stepped lock plate and two screws.
            if e == 10 and row in (7, 11):
                return trim[4]
            return trim[1 if row >= 12 or e == 10 else 2]
        if face == 2 and 3 <= e <= 7 and 5 <= row <= 11:
            return trim[4 if row in (5, 9) else 2]
        if face <= 2 and 3 <= e <= 6:
            return binding(pal, e, row)
        if face >= 3 and 7 <= e <= 10 and 13 <= row <= 18:
            return trim[1 if row == 18 else 3]
        if 2 <= row <= 5 and e < 3 or row >= 22 and e < 5:
            return trim[4 if row in (2, 22) else 2]
        if row == 27:
            return body[1]
        return panel(pal, x, row, face)
    return paint(width, height, texel)


def top_face(pal, size, seed):
    motif = SIGILS.get(pal["motif"])

    def texel(x, y):
        u, v = min(x, 27 - x), min(y, 27 - y)
        # Moss creeping in over an overgrown lid's edges, deepest in two corners
        creep = MOSS_DRIP[(x * 3 + y * 5) % len(MOSS_DRIP)] + (4 if (x < 14) == (y < 14) else 0)
        if pal["overgrown"] and u + v < creep + 1:
            return VINE[4 if (x + 2 * y) % 5 == 0 else 3 if u + v < creep - 1 else 2]
        if 3 <= u <= 6:
            return binding(pal, u, y)
        if motif:
            if 11 <= x <= 16 and 11 <= y <= 16 and motif[y - 11][x - 11] == "#":
                return pal["latch"][5 if y < 14 else 4]
            # Inlaid diamond with chamfered corners.
            d = max(14-u, 14-v, 25-u-v)
            if d <= 6:
                return pal["trim"][3 if d == 6 else 1]
        return panel(pal, x, y + 2, seed, top=True)
    return paint(size, size, texel)


def bottom_face(pal, size, seed):
    return paint(size, size, lambda x, y: panel(pal, x, y, seed))


def rim_face(pal, size):
    return paint(size, size, lambda x, y: pal["body"][2 + (GRAIN[y][x] >= 3)])


def inside_face(pal, width, height, seed, lit_rows):
    def texel(x, y):
        grain = GRAIN[y][(x + seed) % 32]
        return pal["body"][max(0, grain - 2 + (y < lit_rows))]
    return paint(width, height, texel)


def stamp(ramp, rows):
    return [[ramp[int(i)] for i in row] for row in rows]


def latch_front(pal):
    return stamp(pal["latch"], ("1441", "2531", "2431", "2321", "1231", "2321", "2321", "1111"))


def faces(pal):
    """Every face of the skin, by region name, as rows of RGB texels."""
    l_dark, l_mid = pal["latch"][1], pal["latch"][3]
    t = TEXELS
    out = {}
    if "design" in pal:
        for i, part in enumerate(("front", "back", "left", "right")):
            rows = designs.side(pal, pal["design"], 1 + i, GRAIN)
            out["lid_" + part], out["base_" + part] = rows[:4 * t], rows[4 * t:]
        out["lid_top"] = designs.lid(pal, pal["design"], GRAIN)
    else:
        for i, name in enumerate(("base_front", "base_back", "base_left", "base_right")):
            out[name] = side_face(pal, 14 * t, 10 * t, 11 + i, lid=False)
        for i, name in enumerate(("lid_front", "lid_back", "lid_left", "lid_right")):
            out[name] = side_face(pal, 14 * t, 4 * t, 21 + i, lid=True)
        out["lid_top"] = top_face(pal, 14 * t, 31)
    out["base_bottom"] = bottom_face(pal, 14 * t, 32)
    out["base_rim"] = rim_face(pal, 14 * t)
    out["lid_rim"] = rim_face(pal, 14 * t)
    out["base_floor"] = inside_face(pal, 14 * t, 14 * t, 35, lit_rows=0)
    out["lid_ceiling"] = inside_face(pal, 14 * t, 14 * t, 36, lit_rows=0)
    out["base_inner"] = inside_face(pal, 14 * t, 10 * t, 37, lit_rows=3)
    out["lid_inner"] = inside_face(pal, 14 * t, 4 * t, 38, lit_rows=0)
    out["latch_front"] = latch_front(pal)
    out["latch_side"] = paint(1 * t, 4 * t, lambda x, y: l_dark if y in (0, 4 * t - 1) else l_mid)
    out["latch_end"] = paint(2 * t, 1 * t, lambda x, y: l_mid)
    out["latch_back"] = paint(2 * t, 4 * t, lambda x, y: l_dark)
    return out


def blit(canvas, face, x0, y0):
    for y, row in enumerate(face):
        for x, color in enumerate(row):
            canvas[y0 + y][x0 + x] = color + (255,)


def skin(pal):
    size = SKIN_UNITS * TEXELS
    canvas = [[(0, 0, 0, 0)] * size for _ in range(size)]
    painted = faces(pal)
    for name, (x, y, _, _) in REGIONS.items():
        blit(canvas, painted[name], x * TEXELS, y * TEXELS)
    # The first five columns wrap the corner shoes and the raised lid tabs.
    strip = stamp(pal["trim"], ("34432", "23221", "24221", "21221", "22331", "11111", "32321", "21111"))
    strip = designs.strip(pal) if "design" in pal else strip + strip[:2]
    blit(canvas, [row * 2 for row in strip], 0, 94)
    plate = stamp(pal["latch"], ("145441", "432233", "320023", "330032", "432232", "122221"))
    blit(canvas, plate, 34, 94)
    return canvas


def tiles(pal):
    """The static twin's six tiles. models/block/chest.json crops each face out of its tile by the face's place
    in the cell (the top and the bottom their 14 x 14 face, one pixel in), so the lid lands on tile rows 2..6 and the base on rows 6..16 (in model pixels), one pixel in from
    each side; the rest of a tile is trim, opaque so the tile never reads as a cutout."""
    painted = faces(pal)
    t = TEXELS
    fill = pal["trim"][1] + (255,)

    def blank():
        return [[fill] * TILE for _ in range(TILE)]

    front = blank()
    blit(front, painted["lid_front"], 1 * t, 2 * t)
    blit(front, painted["base_front"], 1 * t, 6 * t)
    blit(front, painted["latch_front"], 7 * t, 4 * t)
    out = {"front": front}
    # Each side wears its own skin face (the back and the two walls are painted apart), so the static twin
    # matches the world chest from every angle; "left" and "right" are the model's west and east walls.
    for part, lid, base in (("back", "lid_back", "base_back"), ("left", "lid_left", "base_left"),
                            ("right", "lid_right", "base_right")):
        tile = blank()
        blit(tile, painted[lid], 1 * t, 2 * t)
        blit(tile, painted[base], 1 * t, 6 * t)
        out[part] = tile
    top = blank()
    blit(top, painted["lid_top"], 1 * t, 1 * t)
    out["top"] = top
    bottom = blank()
    blit(bottom, painted["base_bottom"], 1 * t, 1 * t)
    out["bottom"] = bottom
    return out


# ---- PNG -----------------------------------------------------------------------------------------

def png_bytes(canvas):
    height, width = len(canvas), len(canvas[0])

    def chunk(tag, data):
        body = tag + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    raw = bytearray()
    for row in canvas:
        raw.append(0)
        for r, g, b, a in row:
            raw += bytes((r, g, b, a))
    return (b"\x89PNG\r\n\x1a\n"
            + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(bytes(raw), 9))
            + chunk(b"IEND", b""))


def same(current, data):
    """Whether two files hold the same art: PNGs by their pixels, since zlib builds compress the same rows differently."""
    if current is None or not current.startswith(b"\x89PNG") or not data.startswith(b"\x89PNG"):
        return current == data
    return pixels(current) == pixels(data)


def pixels(png):
    """The header and the unpacked rows of a PNG."""
    at, header, packed = 8, b"", b""
    while at < len(png):
        size, tag = struct.unpack(">I4s", png[at:at + 8])
        body = png[at + 8:at + 8 + size]
        if tag == b"IHDR":
            header = body
        elif tag == b"IDAT":
            packed += body
        at += 12 + size
    return header, zlib.decompress(packed)


def outputs():
    files = {}
    for name, pal in VARIANTS.items():
        files[os.path.join(SKIN_DIR, f"chest_{name}.png")] = png_bytes(skin(pal))
        for part, canvas in tiles(pal).items():
            files[os.path.join(BLOCK_DIR, f"chest_{name}_{part}.png")] = png_bytes(canvas)
    # Blockbench previews the embedded skin. Keep the model formatting and animation data intact.
    model = os.path.join(ROOT, "OpenGLTest", "assets", "models", "block", "chest.bbmodel")
    with open(model, "rb") as f:
        raw = f.read()
    source = json.loads(raw)["textures"][0]["source"].encode()
    png = files[os.path.join(SKIN_DIR, "chest_wooden.png")]
    embedded = base64.b64decode(source.split(b",", 1)[1])
    files[model] = raw if same(embedded, png) else raw.replace(source, b"data:image/png;base64," + base64.b64encode(png), 1)
    return files


def main():
    check = "--check" in sys.argv[1:]
    stale = 0
    for path, data in outputs().items():
        current = None
        if os.path.exists(path):
            with open(path, "rb") as f:
                current = f.read()
        if same(current, data):
            continue
        stale += 1
        if check:
            print(f"differs: {os.path.relpath(path, ROOT)}")
            continue
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "wb") as f:
            f.write(data)
        print(f"wrote {os.path.relpath(path, ROOT)}")
    if check and stale:
        sys.exit(1)
    if not stale:
        print("chest textures up to date")


if __name__ == "__main__":
    main()
