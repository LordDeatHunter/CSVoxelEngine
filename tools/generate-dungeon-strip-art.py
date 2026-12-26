"""Placeholder icons of the HUD's dungeon strip (logged in USER_TODO.md; replace the PNGs, then delete this script).

Writes to OpenGLTest/assets/textures/ui/dungeons/:
  <dungeon>.png   32x32, the emblem in the strip's well, one a dungeon
  pieces.png      3x8 cells of 16x16: a piece whole, cracked and broken (columns), one row a DungeonPiece
  bosses.png      4x5 cells of 24x24: a boss asleep, stirring, awake and slain (columns), one row a DungeonBossFace
  doors.png       2x1 cells of 16x16: a lock shut and sprung open
Small fixed ramps lit from the top left, hard pixels, no blends; every outline is the darkest step of what it borders.
Shapes are masks shaded by rule, details are set texel by texel, so re-running reproduces every file. Run from the repo
root:
    python tools/generate-dungeon-strip-art.py
"""
from pathlib import Path

from PIL import Image

OUT = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "ui" / "dungeons"


def ramp(hexes):
    return [tuple(bytes.fromhex(h)) + (255,) for h in hexes.split()]


# Darkest first: 0 is the outline
BONE = ramp("4a4034 8a7a5e b8a984 dccfa8 f4ecd0")
DUSK = ramp("24201d 443d35 5f574b 7b7162 978c79")
LINEN = ramp("4b3a26 8a6d47 b4935f d6b981 efdcae")
GOLD = ramp("4f3110 8f5d1a c98c28 efbf46 fde48e")
LAPIS = ramp("14234a 21407e 2f63b4 4f91d8 8cc4f0")
SAND = ramp("5a3c1e 97693a c4924f e2b970 f6dda0")
STONE = ramp("262a30 454b54 666d76 8a9198 b0b6b8")
RUST = ramp("33201a 5c3826 875336 b0754a d49c68")
FUR = ramp("33401f 566b2f 7d9440 a4b85a c8d684")
SILK = ramp("4a4152 7c7088 a89cb4 d0c6da f0eaf4")
VENOM = ramp("33183f 5a2a6c 85429a b468c4 dc9ee4")
CARAPACE = ramp("1f1524 38263f 543a5c 74527c 9a749f")
EMBER = ramp("4c130c 8e2413 cf4a1b f58a30 ffd26a")
BASALT = ramp("1c1519 33272c 4c3b40 685257 877074")
LEAF = ramp("263f32 31553a 57803d 719844 91ae54")
DRY = ramp("2a2219 4b3c2a 6b563a 8b724e a88f66")
SNOW = ramp("3d5a7c 6f95b8 a2c4dc cfe4f0 f4fbfd")
WOOD = ramp("2e1c10 543620 7c5330 a57444 c99a62")
GOBLIN = ramp("20361c 37592a 54803a 78a64e a4c86e")
EYE = ramp("5c1210 a8241c ea4a2c ff8f50 ffd694")
BLOOM = ramp("5a1c3c 932f5c c9507f e98aac f8c4d4")


class Canvas:
    """An image that is drawn in shaded masks: each gets its ramp's outline and light from the top left."""

    def __init__(self, size):
        self.size = size
        self.image = Image.new("RGBA", (size, size))

    def put(self, x, y, color):
        if 0 <= x < self.size and 0 <= y < self.size:
            self.image.putpixel((x, y), color)

    def dots(self, color, *cells):
        for x, y in cells:
            self.put(x, y, color)

    def row(self, color, y, x0, x1):
        for x in range(x0, x1 + 1):
            self.put(x, y, color)

    def col(self, color, x, y0, y1):
        for y in range(y0, y1 + 1):
            self.put(x, y, color)

    def shape(self, colors, cells, light=None):
        """Shades a set of cells: its rim is the outline; inside, light falls from the top left corner of its box."""
        cells = set(cells)
        xs, ys = [c[0] for c in cells], [c[1] for c in cells]
        x0, y0 = min(xs), min(ys)
        span = max(1, (max(xs) - x0) + (max(ys) - y0))
        for x, y in cells:
            if not all(n in cells for n in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1))):
                self.put(x, y, colors[0])
                continue
            shade = light(x, y) if light else None
            if shade is None:
                t = ((x - x0) + (y - y0)) / span
                shade = 4 if t < 0.3 else 3 if t < 0.52 else 2 if t < 0.74 else 1
            self.put(x, y, colors[shade])


def ellipse(cx, cy, rx, ry):
    r = int(max(rx, ry)) + 2
    return {(x, y) for x in range(int(cx) - r, int(cx) + r + 1) for y in range(int(cy) - r, int(cy) + r + 1)
            if ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 <= 1.0}


def box(x0, y0, x1, y1):
    return {(x, y) for x in range(x0, x1 + 1) for y in range(y0, y1 + 1)}


def poly(*pts):
    """Every cell whose middle lies in a polygon."""
    xs, ys = [p[0] for p in pts], [p[1] for p in pts]
    cells = set()
    for y in range(int(min(ys)), int(max(ys)) + 1):
        for x in range(int(min(xs)), int(max(xs)) + 1):
            inside, j = False, len(pts) - 1
            for i in range(len(pts)):
                (xi, yi), (xj, yj) = pts[i], pts[j]
                if (yi > y + .5) != (yj > y + .5) and x + .5 < (xj - xi) * (y + .5 - yi) / (yj - yi) + xi:
                    inside = not inside
                j = i
            if inside:
                cells.add((x, y))
    return cells


def grid(rows, colors):
    lines = rows.strip().splitlines()
    size = len(lines)
    assert all(len(line) == size for line in lines), [(i, len(line)) for i, line in enumerate(lines) if len(line) != size]
    image = Image.new("RGBA", (size, size))
    for y, line in enumerate(lines):
        for x, c in enumerate(line):
            if c != ".":
                image.putpixel((x, y), colors[c])
    return image


# ---- pieces: digits are the piece's ramp, letters a second one (a = its darkest)

BONE_WHOLE = """
................
...........00...
..........0440..
..........043000
.........0443430
........04334430
.......0433200..
......0433200...
.....0433200....
....0433200.....
.0003432200.....
0443332100......
0434320.........
.000220.........
...0210.........
....00..........
"""
BONE_CRACKED = """
................
...........00...
..........0440..
..........043000
.........0443430
........04334430
.......0033200..
......0403200...
.....0430000....
....0433020.....
.0003432200.....
0443332100......
0434320.........
.000220.........
...0210.........
....00..........
"""
BONE_BROKEN = """
................
................
............00..
...........0330.
..........032000
.........0322320
........00321200
.........000.00.
................
...00.0.........
.000200.........
0322110.........
0212100..00.....
.00010..0210....
...010...00.0...
....0...........
"""
MUMMY_WHOLE = """
................
.....00000......
....0443320.....
...044332210....
...033000010....
...00ee00e00....
...033000010....
...044433210....
....0332210.....
...00443200.....
..0433000210....
..0044433200....
..0433322110....
..0000033210....
...04433000.....
...00000000.....
"""
MUMMY_CRACKED = """
................
.....00000......
....0443020.....
...044330210....
...033000010....
...00ee00e00....
...033000010....
...040433210....
....0032210.....
...00403200.....
..0433000010....
..0040433200....
..0433022110....
..0000033210....
...04403000.....
...00000000.....
"""
MUMMY_BROKEN = """
................
................
................
................
................
.....0000.......
....032210......
...03000010.....
...00000000.....
...02200110.....
....022110......
.....0000.00....
.000..00.0210...
03320022002110..
0221103221100200
.00000000000.00.
"""
SLEEPER_WHOLE = """
................
..........eeee..
............e...
...........e....
......eee.eeee..
........e.......
.......e........
......eee.......
................
.0000...........
0aabb000000000..
0abbb0444333320.
0ab000433332210.
0000333322221100
0cc0000000000dc0
0c0..........0c0
"""
SLEEPER_CRACKED = """
................
......e...e.....
......ee.ee.....
......e.e.e.....
................
................
.0000...........
0aabb0..........
0abbb0..........
0ab0b0..........
000b00000000....
0c0004443033200.
0c00433302322100
0000332022221100
0cc0000000000dc0
0c0..........0c0
"""
SLEEPER_BROKEN = """
................
................
................
................
................
................
................
................
................
................
00..............
0c0..0000000....
0c000322221100..
0c02221110110000
0cc0000000000dc0
0c0..........0c0
"""
GUARD_WHOLE = """
................
.....000000.....
....04333220....
...0433332210...
...0433222210...
...0000000000...
...0eee00eee0...
...0fee00eef0...
...0000000000...
...0432002110...
...0430ff0110...
...0430ee0110...
....030ee010....
....00eeee00....
.....0eeee0.....
......0000......
"""
GUARD_CRACKED = """
................
.....000000.....
....04330220....
...0433302210...
...0433022210...
...0000000000...
...0eee00aaa0...
...0fee00aaa0...
...0000000000...
...0432002110...
...0400ff0010...
...0430ee0110...
....030ee010....
....00aaaa00....
.....0aaaa0.....
......0000......
"""
GUARD_BROKEN = """
................
................
................
................
................
......00........
.....0320.0.....
....032100200...
...0322002210...
...0000000000...
...0aaa00aaa0...
...0aa000000.00.
...000.0110.0210
..0210.0010.0110
..0110..00...00.
...00...........
"""
YETI_WHOLE = """
................
..00........00..
.0420.0000.0310.
.0420044330210..
..00443333210...
...04333332210..
..0433333322110.
..0400000000110.
..00eb0000be010.
..0400000000110.
..0433000032110.
..0430000003110.
..0430400402110.
...03300003110..
....00332100....
.....000000.....
"""
YETI_BROKEN = """
................
................
................
................
..00........00..
.0320.0000.0210.
.0210033220110..
..00332222110...
..0322222211100.
..0200000000110.
..00a0a00a0a010.
..02a0a00a0a110.
..0200000000110.
...02200001110..
....00221100....
.....000000.....
"""
CHEST_WHOLE = """
................
................
................
..000000000000..
.04444333333220.
0433333333322210
0433333222222110
0000000ee0000000
0444330de0322210
0433330dd0222110
0433332002221110
0433322222211110
0332222221111110
.00000000000000.
................
................
"""
CHEST_CRACKED = """
................
................
..000000000000..
.04444333333220.
0433333333322210
0433333222222110
0000000dd0000000
0eeffffffffeeee0
0000000000000000
0433330dd0222110
0433332002221110
0433322222211110
0332222221111110
.00000000000000.
................
................
"""
CHEST_BROKEN = """
.00000000000000.
0322222211111110
0211111111111110
0211111111111110
0211111111111110
0000000000000000
0aaaaaaaaaaaaaa0
0aaaaaaaaaaaaaa0
0000000000000000
0322220000111110
0222221111111110
0222211111111110
0221111111111110
.00000000000000.
................
................
"""
PIP = """
................
...........000..
.........00340..
.......0033440..
......02334340..
.....022334240..
....0123432320..
....0124323220..
...0124323220...
...0143222210...
...0432221100...
...021111000....
..0200000.......
.020............
.00.............
................
"""
PIP_HALF = """
................
...........000..
.........00340..
.......0033440..
......02334340..
.....022334240..
....0123432320..
....01a4323220..
...01aa323220...
...0aba222210...
...0bbaaa1100...
...0aaaaa000....
..0a00000.......
.0a0............
.00.............
................
"""


def keyed(colors, **letters):
    return {**{str(i): c for i, c in enumerate(colors)}, **letters}


def egg_sac(state):
    """A silk ball hung on threads, a brood dark within: whole, slit, burst."""
    c = Canvas(16)
    if state == 2:
        c.shape(DUSK, ellipse(7.5, 11.5, 6, 3.4))
        c.shape(SILK, poly((2, 9), (5, 7), (6, 11), (4, 13), (2, 12)))
        c.shape(SILK, poly((13, 9), (10, 6), (9, 11), (11, 13), (14, 12)))
        c.dots(VENOM[2], (7, 12), (8, 13), (8, 11))
        c.dots(SILK[1], (4, 5), (3, 4), (11, 4), (12, 3))
        return c.image
    c.dots(SILK[1], (3, 0), (4, 1), (5, 2), (12, 0), (11, 1), (10, 2), (7, 0), (7, 1))
    c.shape(SILK, ellipse(7.5, 8.5, 5.6, 6.4))
    c.dots(VENOM[2], (6, 8), (9, 10), (7, 12), (10, 7))
    c.dots(VENOM[3], (5, 8), (8, 10))
    c.dots(SILK[1], (4, 5), (5, 6), (6, 6), (9, 5), (10, 5), (5, 11), (6, 10), (9, 13))
    if state == 1:
        for x, y in ((8, 3), (8, 4), (7, 5), (8, 6), (7, 7), (8, 8), (9, 9), (8, 10), (8, 11)):
            c.put(x, y, VENOM[0])
        c.dots(VENOM[3], (9, 7), (6, 8), (9, 11))
    return c.image


def pieces():
    eyes = dict(e=EYE[3], f=EYE[4], b=LAPIS[2], a=EMBER[0])
    yeti = keyed(SNOW, e=LAPIS[1], b=LAPIS[0], a=SNOW[0])
    yeti_done = keyed(DUSK, a=DUSK[4])
    sleeper = keyed(RUST, e=SNOW[3], a=GOBLIN[3], b=GOBLIN[2], c=WOOD[2], d=WOOD[1])
    guard = keyed(BASALT, e=EMBER[3], f=EMBER[4], a=EMBER[1])
    chest = keyed(WOOD, e=GOLD[3], d=GOLD[2], f=GOLD[4])
    mummy = keyed(LINEN, e=LAPIS[3])
    leaf_half = {**keyed(DRY), **dict(a=LEAF[2], b=LEAF[3])}
    rows = [
        [grid(BONE_WHOLE, keyed(BONE)), grid(BONE_CRACKED, keyed(BONE)), grid(BONE_BROKEN, keyed(DUSK))],
        [grid(MUMMY_WHOLE, mummy), grid(MUMMY_CRACKED, mummy), grid(MUMMY_BROKEN, keyed(DUSK))],
        [grid(SLEEPER_WHOLE, sleeper), grid(SLEEPER_CRACKED, sleeper), grid(SLEEPER_BROKEN, keyed(DUSK, c=DUSK[3], d=DUSK[2]))],
        [egg_sac(i) for i in range(3)],
        [grid(GUARD_WHOLE, guard), grid(GUARD_CRACKED, guard), grid(GUARD_BROKEN, keyed(DUSK, a=DUSK[1]))],
        [grid(PIP, keyed(DRY)), grid(PIP_HALF, leaf_half), grid(PIP, keyed(LEAF))],
        [grid(YETI_WHOLE, yeti), grid(YETI_WHOLE, {**yeti, "e": EYE[2], "b": EYE[1]}),
         grid(YETI_BROKEN, yeti_done)],
        [grid(CHEST_WHOLE, chest), grid(CHEST_CRACKED, chest), grid(CHEST_BROKEN, keyed(DUSK, a=DUSK[0]))],
    ]
    return sheet(rows, 16)


def sheet(rows, size):
    image = Image.new("RGBA", (size * len(rows[0]), size * len(rows)))
    for y, row in enumerate(rows):
        for x, cell in enumerate(row):
            assert cell.size == (size, size)
            image.paste(cell, (x * size, y * size))
    return image


# ---- bosses, 24x24: state 0 asleep, 1 stirring, 2 awake, 3 slain

def eyes(c, state, lit, dark, left, right, y):
    """A pair of eyes three texels wide: shut, a slit, wide open, crossed out."""
    for x in (left, right):
        if state == 0:
            c.dots(dark, (x - 1, y), (x, y + 1), (x + 1, y))
        elif state == 1:
            c.row(dark, y - 1, x - 1, x + 1)
            c.row(lit[2], y, x - 1, x + 1)
        elif state == 2:
            c.row(lit[2], y - 1, x - 1, x + 1)
            c.row(lit[3], y, x - 1, x + 1)
            c.row(lit[1], y + 1, x - 1, x + 1)
            c.put(x, y, lit[4])
        else:
            c.dots(dark, (x - 1, y - 1), (x + 1, y - 1), (x, y), (x - 1, y + 1), (x + 1, y + 1))


def king(state):
    c = Canvas(24)
    bone, gold = (DUSK, DUSK) if state == 3 else (BONE, GOLD)
    c.shape(bone, poly((7, 15), (17, 15), (17, 22), (7, 22)))
    c.shape(bone, ellipse(11.5, 11.5, 8, 6.6))
    c.shape(gold, poly((3, 9), (3, 2), (7, 6), (12, 0), (17, 6), (21, 2), (21, 9)))
    c.dots((EYE if state != 3 else DUSK)[3], (11, 6), (12, 6))
    c.dots((EYE if state != 3 else DUSK)[2], (11, 7), (12, 7))
    for x in (8, 15):
        for y in (11, 12, 13):
            if state in (1, 2):
                c.row(bone[0], y, x - 1, x + 1)
    lids = bone[0]
    eyes(c, state, EYE, lids, 8, 15, 12)
    c.dots(bone[0], (11, 14), (12, 14), (11, 15), (12, 15))
    for x in (9, 11, 13, 15):
        c.col(bone[0], x, 18, 20)
    return c.image


def pharaoh(state):
    c = Canvas(24)
    gold, blue, skin = (DUSK, DUSK, DUSK) if state == 3 else (GOLD, LAPIS, LINEN)
    cloth = poly((6, 1), (18, 1), (22, 9), (23, 20), (16, 20), (16, 8), (8, 8), (8, 20), (1, 20), (2, 9))
    c.shape(gold, cloth, lambda x, y: (3 if x < 12 else 2) if (y + abs(x - 11)) % 4 < 2 else None)
    for x, y in cloth:
        if (y + abs(x - 11)) % 4 >= 2 and all(n in cloth for n in ((x-1, y), (x+1, y), (x, y-1), (x, y+1))):
            c.put(x, y, blue[2 if x < 12 else 1])
    c.shape(skin, poly((6, 6), (18, 6), (18, 14), (15, 19), (9, 19), (6, 14)))
    c.shape(gold, box(10, 0, 13, 5))
    c.dots((EYE if state != 3 else DUSK)[2], (11, 2), (12, 2))
    c.shape(gold, box(10, 17, 13, 23), lambda x, y: 3 if y % 2 else 1)
    eyes(c, state, EMBER if state == 2 else LAPIS, skin[0], 9, 14, 11)
    c.row(skin[0], 15, 10, 13)
    return c.image


def elemental(state):
    c = Canvas(24)
    rock = DUSK if state == 3 else BASALT
    c.shape(rock, poly((4, 5), (9, 1), (16, 2), (21, 7), (22, 16), (17, 22), (7, 22), (1, 16)))
    glow = {0: EMBER[1], 1: EMBER[2], 2: EMBER[3], 3: DUSK[1]}[state]
    core = {0: EMBER[1], 1: EMBER[3], 2: EMBER[4], 3: DUSK[1]}[state]
    c.dots(glow, (12, 2), (12, 3), (11, 4), (12, 5), (11, 6), (10, 7), (5, 8), (4, 9), (5, 15), (4, 14), (18, 17), (19, 16),
           (19, 15), (17, 18), (19, 8), (18, 7), (6, 17), (6, 18))
    c.dots(core, (11, 5), (5, 16), (18, 16))
    eyes(c, state, EMBER, rock[0] if state == 3 else EMBER[0], 7, 15, 11)
    mouth = [(7, 17), (8, 16), (9, 17), (10, 18), (11, 17), (12, 16), (13, 17), (14, 18), (15, 17), (16, 16)]
    c.dots(rock[0], *[(x, y - 1) for x, y in mouth])
    c.dots(glow, *mouth)
    if state == 2:
        c.dots(core, *[(x, y + 1) for x, y in mouth[1:-1]])
    return c.image


def broodmother(state):
    c = Canvas(24)
    shell = DUSK if state == 3 else CARAPACE
    mark = DUSK if state == 3 else VENOM
    legs = [[(6, 10), (4, 8), (2, 6), (1, 4)], [(5, 13), (3, 12), (1, 12), (0, 14)], [(6, 16), (4, 17), (2, 19), (1, 21)]]
    for leg in legs:
        for (x0, y0), (x1, y1) in zip(leg, leg[1:]):
            n = max(abs(x1 - x0), abs(y1 - y0))
            for i in range(n + 1):
                x, y = round(x0 + (x1 - x0) * i / n), round(y0 + (y1 - y0) * i / n)
                for px in (x, 23 - x):
                    c.put(px, y, shell[3])
                    c.put(px, y + 1, shell[0])
    c.shape(shell, ellipse(11.5, 7.5, 7, 6.6))
    c.dots(mark[3], (11, 3), (12, 3), (10, 4), (13, 4), (11, 6), (12, 6), (10, 7), (13, 7))
    c.dots(mark[2], (11, 4), (12, 4), (11, 7), (12, 7))
    c.shape(shell, ellipse(11.5, 15.5, 6.2, 5.6))
    eyes(c, state, VENOM if state < 2 else EYE, shell[0] if state == 3 else mark[3], 9, 14, 14)
    if state == 2:
        c.dots(EYE[3], (7, 17), (16, 17), (11, 11), (12, 11))
    fang = BONE if state != 3 else DUSK
    for x in (9, 14):
        c.dots(fang[4], (x, 19))
        c.dots(fang[3], (x, 20))
        c.dots(fang[2], (x, 21))
    return c.image


def guardian(state):
    c = Canvas(24)
    wood, leaf, bloom = (DUSK, DUSK, DUSK) if state == 3 else (DRY, LEAF, BLOOM)
    for cx, cy, r in ((5, 7, 4.2), (18, 7, 4.2), (11.5, 4.5, 4.6), (3.5, 13, 3.4), (19.5, 13, 3.4)):
        c.shape(leaf, ellipse(cx, cy, r, r))
    c.shape(wood, poly((6, 7), (18, 7), (20, 14), (16, 22), (8, 22), (4, 14)))
    c.dots(wood[1], (11, 9), (12, 10), (11, 16), (7, 17), (8, 18), (16, 16), (15, 17), (12, 21))
    c.dots(bloom[3], (11, 3), (13, 3), (12, 2), (12, 4))
    c.dots(GOLD[3] if state != 3 else DUSK[4], (12, 3))
    c.dots(bloom[2], (4, 6), (6, 6), (5, 5), (5, 7), (18, 8), (20, 8), (19, 7), (19, 9))
    c.dots(bloom[4], (5, 6), (19, 8))
    eyes(c, state, GOLD, wood[0], 8, 15, 13)
    c.dots(wood[0], (9, 19), (10, 18), (11, 18), (12, 18), (13, 18), (14, 19))
    return c.image


# ---- the lock

def door(opened):
    c = Canvas(16)
    metal, plate = (GOLD, LEAF) if opened else (STONE, GOLD)
    lift = 3 if opened else 0
    for x, y in ((4, 7), (4, 6), (4, 5), (5, 4), (5, 3), (6, 2), (7, 2), (8, 2), (9, 2), (10, 3), (10, 4), (11, 5), (11, 6), (11, 7)):
        if opened and x >= 10 and y >= 5:
            continue
        c.put(x, y - lift + 1, STONE[3] if x < 8 else STONE[2])
        c.put(x + (1 if x < 7 else -1), y - lift + 2, STONE[0])
    if opened:
        c.col(STONE[3], 4, 4, 7)
        c.col(STONE[0], 5, 5, 7)
    c.shape(plate, box(2, 7, 13, 15))
    c.dots(plate[0], (7, 10), (8, 10), (7, 11), (8, 11), (7, 12), (8, 12), (7, 13))
    return c.image


# ---- emblems, 32x32

def battle_tower():
    c = Canvas(32)
    c.shape(STONE, box(8, 9, 23, 30), lambda x, y: (1 if y % 5 == 0 or (x + (y // 5) * 3) % 6 == 0 else 4 if x < 12 else 3 if x < 18 else 2))
    for x in (5, 11, 17, 23):
        c.shape(STONE, box(x, 3, x + 3, 8))
    c.shape(STONE, box(5, 7, 26, 12), lambda x, y: 4 if y == 8 else 3 if x < 16 else 2)
    c.shape(BASALT, ellipse(15.5, 25, 3.6, 5) | box(12, 25, 19, 30), lambda x, y: 1)
    c.shape(STONE, box(13, 13, 18, 19), lambda x, y: 0)
    for y in range(14, 19):
        c.row(EMBER[4 if y < 17 else 3], y, 15, 16)
    c.row(STONE[0], 16, 14, 17)
    c.dots(WOOD[3], (15, 0), (15, 1), (15, 2), (15, 3))
    c.dots(EYE[2], (16, 0), (17, 0), (18, 0), (16, 1), (17, 1), (18, 1), (19, 1), (16, 2), (17, 2))
    c.dots(EYE[1], (18, 2), (20, 1))
    return c.image


def desert_pyramid():
    c = Canvas(32)
    left = {(x, y) for y in range(4, 29) for x in range(16 - (y - 3) * 5 // 9 - 1, 17)}
    right = {(x, y) for y in range(4, 29) for x in range(16, 16 + (y - 3) * 5 // 9 + 2)}
    c.shape(SAND, left | right, lambda x, y: (1 if x >= 17 else 2) if y % 4 == 0 else (2 if x >= 17 else 4 if (x + y) % 9 else 3))
    c.shape(GOLD, {(x, y) for x, y in left | right if y < 10}, lambda x, y: 4 if x < 17 else 2)
    c.shape(BASALT, poly((13, 21), (20, 21), (21, 29), (12, 29)), lambda x, y: 1)
    c.row(GOLD[3], 20, 12, 20)
    c.dots(LAPIS[3], (15, 20), (17, 20))
    c.dots(LAPIS[4], (16, 20))
    for x in range(1, 31):
        c.put(x, 29, SAND[3] if (x * 7) % 5 else SAND[4])
        c.put(x, 30, SAND[1] if (x * 3) % 7 else SAND[2])
    c.shape(GOLD, ellipse(26.5, 5.5, 3.6, 3.6))
    return c.image


def volcano():
    c = Canvas(32)
    cone = poly((11, 11), (21, 11), (25, 18), (31, 30), (1, 30), (7, 18))
    c.shape(BASALT, cone)
    c.shape(EMBER, ellipse(15.5, 11.5, 5.4, 2.4), lambda x, y: 4 if y < 12 else 3)
    for x, y0, y1 in ((12, 13, 19), (13, 13, 22), (17, 13, 17), (18, 13, 25), (19, 15, 24)):
        for y in range(y0, y1 + 1):
            c.put(x, y, EMBER[4] if y < y0 + 2 else EMBER[3] if y < y1 - 2 else EMBER[2])
    c.dots(EMBER[2], (13, 23), (19, 25), (18, 26), (20, 21), (11, 17))
    c.dots(EMBER[3], (10, 5), (16, 4), (21, 6), (13, 2), (19, 2))
    c.dots(EMBER[4], (15, 7), (17, 6), (14, 8), (16, 8))
    c.dots(EMBER[2], (10, 6), (16, 5), (21, 7), (13, 3), (19, 3), (15, 6), (17, 7))
    c.shape(BASALT, box(13, 26, 18, 30), lambda x, y: 0)
    return c.image


def lost_garden():
    c = Canvas(32)
    c.shape(STONE, box(5, 9, 10, 30), lambda x, y: 1 if y % 6 == 0 else 4 if x < 7 else 3)
    c.shape(STONE, box(21, 9, 26, 30), lambda x, y: 1 if y % 6 == 2 else 3 if x < 23 else 2)
    arch = {p for p in ellipse(15.5, 13, 11.5, 11) if p[1] <= 13} - {p for p in ellipse(15.5, 13, 5.6, 5.6)}
    c.shape(STONE, arch)
    for cx, cy, r in ((6, 7, 4), (12, 3.5, 3.4), (19, 4, 3), (25, 8, 3.8), (4, 14, 2.8), (27, 15, 2.6)):
        c.shape(LEAF, ellipse(cx, cy, r, r))
    for x, y0, y1 in ((9, 9, 19), (22, 8, 16), (25, 17, 24), (6, 16, 25)):
        for y in range(y0, y1):
            c.put(x + (y // 3) % 2, y, LEAF[3 if y % 3 else 4])
            if y % 3 == 1:
                c.put(x + 1 - (y // 3) % 2, y, LEAF[1])
    c.shape(BLOOM, ellipse(15.5, 21.5, 4.2, 4.2))
    c.dots(GOLD[3], (15, 21), (16, 21), (15, 22))
    c.dots(GOLD[4], (16, 22))
    c.col(LEAF[2], 15, 26, 30)
    c.col(LEAF[1], 16, 26, 30)
    c.dots(LEAF[3], (13, 27), (14, 28), (18, 27), (17, 28), (12, 27))
    return c.image


def spider_den():
    c = Canvas(32)
    ends = [(1, 1), (16, 0), (30, 1), (31, 16), (30, 30), (15, 31), (1, 30), (0, 15)]
    for ex, ey in ends:
        for i in range(17):
            c.put(round(15.5 + (ex - 15.5) * i / 16), round(15.5 + (ey - 15.5) * i / 16), SILK[2])
    for r, shade in ((0.45, 3), (0.7, 2), (0.93, 1)):
        pts = [(15.5 + (x - 15.5) * r, 15.5 + (y - 15.5) * r) for x, y in ends]
        for (x0, y0), (x1, y1) in zip(pts, pts[1:] + pts[:1]):
            for i in range(17):
                t = i / 16
                sag = 1 - 0.18 * 4 * t * (1 - t)
                c.put(round(15.5 + (x0 + (x1 - x0) * t - 15.5) * sag), round(15.5 + (y0 + (y1 - y0) * t - 15.5) * sag), SILK[shade])
    for side in (-1, 1):
        for dy, tip in ((-4, -7), (-1, -2), (2, 3), (5, 8)):
            for i in range(9):
                x = round(15.5 + side * (3 + i))
                y = round(15 + dy + (tip - dy) * i / 8 - (2 if 2 < i < 6 else 0))
                c.put(x, y, CARAPACE[3])
                c.put(x, y + 1, CARAPACE[0])
    c.shape(CARAPACE, ellipse(15.5, 19, 5.6, 6))
    c.shape(CARAPACE, ellipse(15.5, 11.5, 4, 3.8))
    c.dots(VENOM[3], (15, 16), (16, 16), (14, 17), (17, 17), (15, 19), (16, 19), (14, 21), (17, 21), (15, 22), (16, 22))
    c.dots(VENOM[2], (15, 17), (16, 17), (15, 20), (16, 20), (15, 21), (16, 21))
    c.dots(EYE[3], (14, 11), (17, 11))
    c.dots(EYE[2], (13, 12), (18, 12), (15, 13), (16, 13))
    return c.image


def igloo():
    c = Canvas(32)
    dome = {p for p in ellipse(15.5, 26, 14.5, 19) if p[1] <= 27}

    def brick(x, y):
        course = (y - 7) // 5
        if (y - 7) % 5 == 0 or (x + course * 4) % 8 == 0:
            return 1
        return 4 if x + y < 26 else 3 if x + y < 38 else 2
    c.shape(SNOW, dome, brick)
    c.shape(SNOW, {p for p in ellipse(15.5, 26, 7, 9) if p[1] <= 27}, lambda x, y: 4 if x < 13 else 2)
    c.shape(LAPIS, {p for p in ellipse(15.5, 27, 4.4, 6.4) if p[1] <= 28}, lambda x, y: 1)
    c.dots(EMBER[3], (15, 26), (16, 26), (16, 25))
    c.dots(EMBER[4], (15, 27), (16, 27))
    for x in range(0, 32):
        c.put(x, 28, SNOW[4] if x % 5 else SNOW[3])
        c.put(x, 29, SNOW[3] if x % 7 else SNOW[2])
        if 1 < x < 30:
            c.put(x, 30, SNOW[1])
    return c.image


def catacombs():
    c = Canvas(32)
    c.shape(STONE, {p for p in ellipse(15.5, 13, 14.5, 12.5) if p[1] <= 13} | box(1, 13, 30, 30),
            lambda x, y: 1 if (y % 6 == 0 or (x + (y // 6) * 4) % 8 == 0) else 4 if x + y < 20 else 3 if x + y < 36 else 2)
    c.shape(BASALT, {p for p in ellipse(15.5, 14, 10, 9) if p[1] <= 14} | box(6, 14, 25, 30), lambda x, y: 0 if y < 12 else 1)
    c.shape(BONE, ellipse(15.5, 16, 7, 6.4))
    c.shape(BONE, box(11, 20, 20, 25))
    for x in (12, 18):
        c.shape(BASALT, box(x - 1, 15, x + 2, 18), lambda x, y: 0)
    c.dots(BONE[0], (15, 19), (16, 19), (15, 20), (16, 20))
    for x in (13, 15, 17):
        c.col(BONE[0], x + (x > 15), 22, 24)
    c.shape(BONE, box(7, 27, 24, 29))
    c.shape(WOOD, box(3, 21, 5, 28))
    c.dots(EMBER[4], (4, 19), (4, 20))
    c.dots(EMBER[3], (4, 18), (3, 20), (5, 20), (3, 19))
    c.dots(EMBER[2], (5, 19), (4, 17))
    return c.image


def collapsed_mineshaft():
    c = Canvas(32)
    c.shape(BASALT, box(5, 7, 26, 30), lambda x, y: 0 if y < 16 else 1)
    for cx, cy, r in ((8, 27, 4.5), (15, 28, 4), (22, 26, 5.2), (18, 23, 3.6), (12, 24, 3)):
        c.shape(STONE, ellipse(cx, cy, r, r * 0.85))
    grain = lambda x, y: 1 if (x * 5 + y * 3) % 11 == 0 else None
    c.shape(WOOD, box(2, 6, 7, 30), lambda x, y: 2 if (y * 3 + x) % 9 == 0 else 4 if x < 4 else 3)
    c.shape(WOOD, box(24, 6, 29, 30), lambda x, y: 1 if (y * 3 + x) % 9 == 0 else 3 if x < 27 else 2)
    c.shape(WOOD, poly((0, 3), (15, 2), (17, 6), (14, 9), (0, 8)), grain)
    c.shape(WOOD, poly((17, 6), (20, 4), (32, 10), (31, 15), (28, 14), (16, 9)), grain)
    c.dots(WOOD[4], (15, 4), (16, 5), (18, 6))
    c.dots(STONE[4], (4, 5), (26, 10))
    c.dots(STONE[1], (5, 6), (27, 11))
    c.shape(GOLD, box(10, 13, 14, 18), lambda x, y: 4)
    c.dots(STONE[2], (12, 10), (12, 11), (11, 12), (13, 12))
    return c.image


def deep_forge_hall():
    c = Canvas(32)
    c.shape(BASALT, {p for p in ellipse(15.5, 13, 14.5, 12.5) if p[1] <= 14} | box(1, 13, 30, 22),
            lambda x, y: 1 if (y % 5 == 0 or (x + (y // 5) * 4) % 8 == 0) else 3 if x + y < 30 else 2)
    c.shape(EMBER, {p for p in ellipse(15.5, 14, 9.5, 8.5) if p[1] <= 15} | box(6, 14, 25, 19),
            lambda x, y: 4 if y > 15 and 9 < x < 22 else 3 if y > 11 - (x * 7 % 4) else 2 if y > 8 else 1)
    c.shape(STONE, poly((3, 18), (28, 18), (28, 22), (21, 24), (21, 27), (24, 31), (8, 31), (11, 27), (11, 24), (7, 22), (3, 20)))
    c.row(STONE[4], 19, 6, 26)
    c.row(EMBER[3], 18, 13, 19)
    c.dots(EMBER[4], (15, 18), (16, 18), (17, 18))
    c.dots(EMBER[4], (12, 5), (20, 7), (17, 3))
    return c.image


def goblin_hideout():
    c = Canvas(32)
    c.shape(GOBLIN, poly((0, 9), (8, 13), (8, 19), (4, 17)))
    c.shape(GOBLIN, poly((32, 9), (24, 13), (24, 19), (28, 17)))
    c.shape(GOBLIN, ellipse(15.5, 17, 9.4, 10))
    c.shape(RUST, {p for p in ellipse(15.5, 11, 10.5, 9.5) if p[1] <= 12}, lambda x, y: 1 if x in (15, 16) else None)
    c.shape(STONE, box(5, 10, 26, 13), lambda x, y: 4 if x < 15 else 3)
    c.dots(STONE[0], (9, 11), (15, 11), (21, 11))
    for x in (11, 20):
        c.row(GOBLIN[0], 15, x - 2, x + 2)
        c.row(GOLD[3], 16, x - 1, x + 1)
        c.row(GOLD[2], 17, x - 1, x + 1)
        c.put(x, 16, GOBLIN[0])
        c.put(x, 17, GOBLIN[0])
    c.dots(GOBLIN[1], (15, 18), (16, 18), (14, 20), (17, 20), (15, 21), (16, 21))
    c.dots(GOBLIN[4], (15, 19), (15, 20))
    c.row(GOBLIN[0], 23, 11, 20)
    c.dots(BONE[3], (12, 22), (19, 22), (12, 21), (19, 21))
    c.dots(BONE[4], (12, 20), (19, 20))
    return c.image


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    for emblem in (battle_tower, desert_pyramid, volcano, lost_garden, spider_den, igloo, catacombs, collapsed_mineshaft,
                   deep_forge_hall, goblin_hideout):
        emblem().save(OUT / f"{emblem.__name__}.png")
    pieces().save(OUT / "pieces.png")
    sheet([[face(s) for s in range(4)] for face in (king, pharaoh, elemental, broodmother, guardian)], 24).save(OUT / "bosses.png")
    sheet([[door(False), door(True)]], 16).save(OUT / "doors.png")
