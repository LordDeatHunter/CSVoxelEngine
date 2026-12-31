"""Deterministic generator of the two freshwater fish. Writes, under OpenGLTest/assets:

    models/entity/trout.bbmodel, catfish.bbmodel     models with embedded skins, on the salmon's rig and clip names
    textures/items/{raw,cooked}_{trout,catfish}.png  their 32x32 drops, siblings of the salmon's and the cod's

The rig is the shared fish class's (Fish.cs): Body > (Head > Jaw, DorsalFin, FinR, FinL, Tail > TailFin) and the clips
idle, swim, dart, flop, hurt and death. The catfish adds WhiskerR and WhiskerL under its Head and WhiskerC under its Jaw.
Run from the repo root: python -I tools/generate-fish-art.py
"""
import importlib.util
import math
from pathlib import Path

from PIL import Image
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("lowpoly_kit", HERE / "lowpoly_kit.py")
kit = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(kit)
ramp, hash2, wave = kit.ramp, kit.hash2, kit.wave

ASSETS = HERE.parent / "OpenGLTest" / "assets"
ENTITIES = ASSETS / "models" / "entity"
ITEMS = ASSETS / "textures" / "items"
DENSITY = 4  # the salmon's: four texels to a model unit

OLIVE = ramp("20291f 3a4727 5b6a2e 83903c b0b358")
ROSE = ramp("7d3145 b54a55 de7468 f5a88a")
PEARL = ramp("8b9384 b9bfa6 dcdcc0 f5f1dd")
# The trout model's back and stripe: the sprite's hues with calmer lights, since daylight in the engine saturates them
BACK = ramp("38402c 485331 5f6b39 778148 92965c")
BLUSH = ramp("87454b a85a59 c47368 db9080")
EYE = ramp("14141c 3a2f24 d8a13a f6e3a0")

UMBER = ramp("292330 463c42 685851 8c7762 b09a78")
CREAM = ramp("a08f77 c7b694 e0d4b3 f1ead0")
LIP = ramp("6e4544 9a6458 c08d76")


def hexagon(z, y, half, top, bottom, crown=0.45, keel=0.5, belt=0.0):
    """A body ring: a crown and a keel, flat, and the flanks' ridge between them at belt above y."""
    return [[half * crown, y + top, z], [half, y + belt, z], [half * keel, y - bottom, z],
            [-half * keel, y - bottom, z], [-half, y + belt, z], [-half * crown, y + top, z]]


def grid(t):
    """The texel's place along the body and up it, in texels: the same on both flanks."""
    return math.floor(t.pz * DENSITY), math.floor(t.py * DENSITY)


def eye_paint(iris):
    def paint(t):
        if t.face not in ("east", "west"):
            return iris[1] if t.face == "up" else iris[0]
        ring = t.x in (0, t.w - 1) or t.y in (0, t.h - 1)
        if ring:
            return iris[2] if t.y < t.h - 1 else iris[1]
        return EYE[3] if (t.x, t.y) == (1, 1) else EYE[0]
    return paint


def rays(shades, spots=None, tip=None):
    """A fin: bright rays with dark skin between them, darker at the root; a ray's end stands past the skin."""
    def paint(t):
        if t.face == "rim":
            return shades[1]
        lane = (t.x + t.y // 3) % 3
        if t.y == 0 and lane == 2:
            return None
        if spots and hash2(t.x // 2, t.y // 2, 5) % 5 == 0 and lane != 0:
            return spots
        if tip and t.y < 2:
            return tip[1 if lane == 0 else 0]
        return shades[3 if lane == 0 else 2 if t.y < t.h * 0.6 else 1]
    return paint


# ---- the trout ------------------------------------------------------------------------------------

TROUT_Y = 3.2


def speckle(a, b, cell, percent):
    """One dark spot at a hashed place in some cells of a lattice: a single texel, or a pair along the body."""
    ca, cb = a // cell, b // cell
    seed = hash2(ca, cb, 41)
    if seed % 100 >= percent:
        return False
    da, db = a - ca * cell - (seed >> 8) % (cell - 1), b - cb * cell - (seed >> 12) % cell
    return db == 0 and 0 <= da <= (seed >> 16) % 2


def trout_paint(t):
    along, up = grid(t)
    level = t.py - TROUT_Y
    jag = (hash2(along // 2, 0, 2) % 3 - 1) * 0.25
    if t.ny > 0.8:  # the back
        if speckle(along, round(t.px * DENSITY) + 50, 3, 50):
            return BACK[0]
        return BACK[1 if hash2(along // 3, round(t.px * 4) // 2, 3) % 3 == 0 else 2]
    if t.ny < -0.8:
        return PEARL[1 if hash2(along // 3, t.y // 2, 4) % 4 else 2]
    # The gill cover's edge, a dark crescent with a lit rim behind it
    gill = -4.15 - 0.35 * level * level * 0.5
    if -1.3 < level < 1.2 and 0 <= t.pz - gill < 0.25:
        return BACK[0]
    if level > 0.62 + jag:
        if speckle(along, up, 3, 40):
            return BACK[0]
        if level > 1.35:
            return BACK[2]
        return BACK[4 if hash2(along // 3, up, 6) % 5 == 0 else 3]
    if level > -0.38 + jag * 0.5:
        if speckle(along, up, 4, 32):
            return BLUSH[0]
        tone = 2 if level > 0.12 else 1
        streak = hash2(along // 4, up, 9) % 6
        return BLUSH[min(3, tone + 1) if streak == 0 else max(0, tone - 1) if streak == 1 else tone]
    if level > -0.9 + jag:
        return PEARL[1 if hash2(along // 2, up, 7) % 5 == 0 else 2]
    return PEARL[3 if hash2(along // 3, up, 7) % 4 == 0 else 2]


def trout():
    rig = kit.Rig("trout", 128, DENSITY)
    y = TROUT_Y
    rig.bone("Body", (0, y, 0))
    rig.bone("Head", (0, y, -4), "Body")
    rig.bone("Jaw", (0, y - 0.7, -5), "Head")
    rig.bone("DorsalFin", (0, y + 1.8, 0), "Body")
    rig.bone("FinR", (1.1, y - 1.1, -3.3), "Body")
    rig.bone("FinL", (-1.1, y - 1.1, -3.3), "Body")
    rig.bone("Tail", (0, y, 3.6), "Body")
    rig.bone("TailFin", (0, y, 7.4), "Tail")

    rig.loft("trunk", "Body", [hexagon(-4.2, y, 1.25, 1.65, 1.6), hexagon(-1.2, y, 1.5, 2.05, 2.05),
                               hexagon(1.4, y, 1.4, 1.9, 1.85), hexagon(4.2, y, 1.0, 1.3, 1.25)], trout_paint)
    rig.loft("tail", "Tail", [hexagon(3.6, y, 1.02, 1.32, 1.28), hexagon(7.6, y, 0.45, 0.75, 0.75)], trout_paint)
    rig.loft("skull", "Head", [hexagon(-7.9, y - 0.05, 0.5, 0.45, 0.35), hexagon(-6.6, y, 0.95, 1.1, 0.75),
                               hexagon(-4.0, y, 1.22, 1.6, 1.5)], trout_paint)
    rig.loft("jaw", "Jaw", [hexagon(-7.6, y - 0.55, 0.4, 0.2, 0.2), hexagon(-4.6, y - 0.8, 0.9, 0.3, 0.6)],
             lambda t: BLUSH[1] if t.ny > 0.7 else PEARL[1 if t.py > y - 0.6 else 2])
    for side, name in ((1, "R"), (-1, "L")):
        rig.box("eye", "Head", (side * 0.92 - 0.25, y + 0.1, -6.75), (side * 0.92 + 0.25, y + 1.1, -5.75), eye_paint(BACK[:2] + EYE[2:]))
        rig.plate("pectoral", "Fin" + name, [[side * 3.4, y - 1.1, -2.3], [side * 3.1, y - 1.1, -1.4],
                                             [side * 0.95, y - 1.1, -2.6], [side * 0.95, y - 1.1, -3.8]], 0.12,
                  rays(ramp("5a2f35 7d3145 b54a55 de7468")), axis=1)
        rig.plate("pelvic", "Body", [[side * 1.5, y - 2.9, 2.6], [side * 1.3, y - 2.7, 3.2], [side * 0.55, y - 1.7, 1.9],
                                     [side * 0.6, y - 1.8, 0.7]], 0.12, rays(ROSE), axis=0)
    rig.plate("sail", "DorsalFin", [[0, y + 1.75, -0.9], [0, y + 3.2, 0.1], [0, y + 2.75, 1.9], [0, y + 1.6, 2.1]], 0.14,
              rays(BACK[:4], BACK[0], ROSE))
    rig.plate("adipose", "Tail", [[0, y + 1.0, 5.0], [0, y + 1.75, 5.9], [0, y + 1.5, 6.3], [0, y + 0.8, 5.9]], 0.12,
              lambda t: BLUSH[1] if t.py > y + 1.4 else BACK[3])
    rig.plate("anal", "Tail", [[0, y - 0.95, 4.4], [0, y - 2.0, 5.3], [0, y - 1.7, 6.2], [0, y - 0.7, 6.0]], 0.12, rays(ROSE))
    for up in (1, -1):
        rig.plate("fork", "TailFin", [[0, y, 7.3], [0, y + 0.72 * up, 7.3], [0, y + 2.5 * up, 10.2], [0, y, 9.5]], 0.14,
                  tail_paint(BACK, BACK[0], BLUSH, y, 7.3))
    return rig


def tail_paint(shades, spot, edge, y, root):
    """Rays that fan out from the tail's root, spotted, with a colored outer edge."""
    def paint(t):
        if t.face == "rim":
            return shades[1]
        dz, dy = t.pz - root + 1.5, t.py - y
        lane = math.floor((math.atan2(dy, dz) + 2) * 13) % 2
        if abs(dy) > 0.55 + (t.pz - root) * 0.55:
            return edge[1 + lane]
        if hash2(math.floor(t.pz * 2), math.floor(t.py * 2), 3) % 6 == 0:
            return spot
        return shades[3 if lane else 2]
    return paint


# ---- the catfish ----------------------------------------------------------------------------------

CAT_Y = 4.2


def catfish_paint(t):
    """Smooth skin: big dark blotches over the back and flank, a few pale ones, stepping into the pale belly."""
    along, up = grid(t)
    level = t.py - CAT_Y
    if t.ny < -0.7:
        return CREAM[1 if hash2(along // 4, round(t.px * 2) // 2, 4) % 4 else 2]
    lift = (hash2(along // 3, 0, 2) % 3 - 1) * 0.25
    if level < -1.35 + lift:
        return CREAM[2 if hash2(along // 4, up // 2, 7) % 4 else 1]
    if level < -0.85 + lift:
        return CREAM[1]
    if level < -0.6 + lift:
        return CREAM[0]
    # Blotches on a coarse brick lattice; every second row of texels in one is shifted, which rounds its corners
    across = up if abs(t.ny) < 0.8 else round(t.px * DENSITY) + 40
    row = across // 3
    cell = hash2((along + (row % 2) * 3 + (across % 3 == 1)) // 6, row, 13) % 10
    tone = 3 if level < 0.5 and t.ny < 0.8 else 2
    if cell < 4:
        return UMBER[1]
    return UMBER[tone + 1 if cell == 9 else tone]


def skin_fin(t):
    """A fleshy fin: umber with a darker margin and a few soft rays."""
    if t.face == "rim":
        return UMBER[1]
    if t.y < 1:
        return UMBER[1]
    return UMBER[3 if (t.x + t.y // 4) % 4 == 0 else 2]


def catfish():
    rig = kit.Rig("catfish", 192, DENSITY)
    y = CAT_Y
    rig.bone("Body", (0, y, 0))
    rig.bone("Head", (0, y, -6), "Body")
    rig.bone("Jaw", (0, y - 1.2, -7.5), "Head")
    rig.bone("WhiskerR", (2.6, y - 0.5, -11.2), "Head")
    rig.bone("WhiskerL", (-2.6, y - 0.5, -11.2), "Head")
    rig.bone("WhiskerC", (0, y - 1.8, -10.4), "Jaw")
    rig.bone("DorsalFin", (0, y + 2.6, -3), "Body")
    rig.bone("FinR", (2.4, y - 1.2, -5.2), "Body")
    rig.bone("FinL", (-2.4, y - 1.2, -5.2), "Body")
    rig.bone("Tail", (0, y, 4), "Body")
    rig.bone("TailFin", (0, y + 0.2, 10.6), "Tail")

    rig.loft("trunk", "Body", [hexagon(-6.2, y, 3.05, 1.98, 2.1, 0.66, 0.7), hexagon(-3, y, 2.7, 2.7, 2.6, 0.5, 0.6),
                               hexagon(0.8, y, 2.2, 2.4, 2.4, 0.45, 0.5), hexagon(4.6, y, 1.45, 1.8, 1.7, 0.45, 0.5)],
             catfish_paint)
    rig.loft("tail", "Tail", [hexagon(3.9, y, 1.47, 1.82, 1.74, 0.45, 0.5), hexagon(10.8, y + 0.2, 0.5, 0.95, 0.95)],
             catfish_paint)
    rig.loft("skull", "Head", [hexagon(-12, y - 0.35, 2.3, 0.55, 0.2, 0.75, 0.85), hexagon(-10.2, y - 0.2, 3.1, 1.05, 0.7, 0.72, 0.8),
                               hexagon(-5.9, y, 3.1, 1.95, 1.9, 0.66, 0.75)], catfish_paint)

    def jaw_paint(t):
        if t.ny > 0.7:
            return LIP[0]
        if t.pz < -11.2:
            return LIP[2 if t.py > y - 1.2 else 1]
        return CREAM[2 if hash2(t.x // 3, t.y, 3) % 4 else 1]
    rig.loft("jaw", "Jaw", [hexagon(-11.8, y - 1.0, 2.1, 0.4, 0.4, 0.95, 0.7, 0.2), hexagon(-7, y - 1.3, 2.7, 0.6, 0.8, 0.95, 0.7, 0.2)],
             jaw_paint)
    whisker = lambda t: UMBER[0 if t.py < y - 0.9 else 1]
    for side, name in ((1, "R"), (-1, "L")):
        rig.box("eye", "Head", (side * 2.45 - 0.35, y + 0.35, -9.9), (side * 2.45 + 0.35, y + 1.1, -9.15), eye_paint(UMBER[1:3] + EYE[2:]))
        rig.box("nostril", "Head", (side * 1.1 - 0.2, y + 0.1, -11.8), (side * 1.1 + 0.2, y + 0.75, -11.4), lambda t: UMBER[1])
        # The long whisker sweeps out from the mouth's corner and back along the flank
        path = [(2.4, -0.45, -11.4, 0.34), (4.6, -0.7, -10.6, 0.27), (5.6, -1.1, -8.2, 0.2), (5.7, -1.7, -5.4, 0.1)]
        rig.loft("whisker", "Whisker" + name,
                 [[[side * (x + dx * r), y + h + dy * r, z] for dx, dy in ((-1, 1), (1, 1), (1, -1), (-1, -1))] for x, h, z, r in path],
                 whisker)
        rig.loft("chin_whisker", "WhiskerC",
                 [[[side * (x + dx * r), y + h + dy * r, z] for dx, dy in ((-1, 1), (1, 1), (1, -1), (-1, -1))]
                  for x, h, z, r in ((0.8, -1.5, -10.8, 0.24), (1.3, -2.8, -9.9, 0.18), (1.5, -3.5, -8.4, 0.08))],
                 lambda t: CREAM[0] if t.py > y - 2.6 else UMBER[2])
        rig.plate("pectoral", "Fin" + name, [[side * 6.0, y - 1.5, -3.2], [side * 5.0, y - 1.5, -1.6],
                                             [side * 2.0, y - 1.2, -3.4], [side * 2.0, y - 1.2, -5.8]], 0.2, skin_fin, axis=1)
        rig.plate("pelvic", "Body", [[side * 2.5, y - 3.2, 2.9], [side * 2.0, y - 3.1, 3.9], [side * 0.8, y - 2.0, 2.6],
                                     [side * 0.9, y - 2.1, 1.0]], 0.16, skin_fin, axis=0)
    rig.plate("sail", "DorsalFin", [[0, y + 2.45, -3.7], [0, y + 5.1, -2.2], [0, y + 4.6, -0.6], [0, y + 2.35, -0.9]], 0.2, skin_fin)
    rig.plate("adipose", "Tail", [[0, y + 1.25, 6.6], [0, y + 2.2, 8.3], [0, y + 1.9, 8.9], [0, y + 1.0, 8.6]], 0.16, skin_fin)
    rig.plate("anal", "Tail", [[0, y - 1.5, 4.4], [0, y - 3.0, 5.6], [0, y - 2.2, 9.8], [0, y - 0.8, 10.0]], 0.16, skin_fin)
    for up in (1, -1):
        rig.plate("lobe", "TailFin", [[0, y + 0.2, 10.5], [0, y + 0.2 + 0.95 * up, 10.5], [0, y + 0.2 + 2.5 * up, 13.4],
                                      [0, y + 0.2, 13.0]], 0.18, skin_fin)
    return rig


# ---- the sprites ----------------------------------------------------------------------------------
# Digits are the fish's own dark-to-light skin (0 the outline), r-u its rose or lip, w-z its belly, o the eye's glint.

TROUT_ICON = """
................................
................................
................................
................................
................................
................................
................................
....................00000.......
................0000233320......
...........00.0022334433230.....
..........0220023303443333320...
..........013223332333333o020...
.........012233033323330300tu0..
.........0012333033ttts0wtttzz0.
..........02330ttttttss0yzzzzy0.
...00....0233tttutttssy0yzzzw0..
..0rr0..0233ttuuttssyyz0xyww0...
..0stt00233tuuttssyyzzzx000.....
..0r3ss333ttttssyyzzzyw0........
...0r03s3ttssyyzzzyw0rs0........
...0r23s2ssyyzzyw00.0rt0........
....0r3s22xywwww0...0r0.........
.....0r32300000......0..........
......0r3230....................
......0rs320....................
......0rst0.....................
......0rst0.....................
.......0s0......................
........0.......................
................................
................................
................................
"""
CATFISH_ICON = """
................................
................................
................................
................................
................................
................................
................................
..........00..................2.
.........03200...000000.......2.
.........02322000222222000....2.
.........02322312343333o020..2..
..........0232111441333003202...
..........0223111313333333320...
..........0244433311122223320...
.........01113112211122220002...
..0.....02111111222wxxxy0zz0.2..
.02000.023111211xxxwyyyzxx0...2.
.0122100111112xyyyzzzzzx00....2.
.02122121112xyyzzzzzxx002.....2.
.022122232xyyyxxx23200..2.....2.
..0221222yyx120002320...2.....2.
...00222xx2212200230...2.....2..
....02xx21221200320...2.....2...
....0212202210..00.......222....
....021220200...................
....0212200.....................
....02120.......................
....02120.......................
....0210........................
.....00.........................
................................
................................
"""


def sprite(name, art, skin, rose, belly, slits=None):
    """slits: the color of the grill's marks, which cross the body of a cooked fish."""
    inks = {**dict(zip("01234", skin)), **dict(zip("rstu", rose)), **dict(zip("wxyz", belly)), "o": belly[3]}
    rows = art.strip("\n").split("\n")
    assert len(rows) == 32 and all(len(row) == 32 for row in rows), [(i, len(r)) for i, r in enumerate(rows) if len(r) != 32]
    img = Image.new("RGBA", (32, 32), kit.CLEAR)
    for y, row in enumerate(rows):
        for x, ink in enumerate(row):
            if ink == ".":
                continue
            color = inks[ink]
            inner = ink != "0" and 0 < x < 31 and all(row[x + d] not in "0." for d in (-1, 1)) and rows[y - 1][x] not in "0." and rows[y + 1][x] not in "0."
            if slits and inner and 11 <= x <= 21 and (x - y) % 4 == 0:
                color = slits
            img.putpixel((x, y), color)
    img.save(ITEMS / (name + ".png"))


def sprites():
    sprite("raw_trout", TROUT_ICON, OLIVE, ROSE, PEARL)
    crust = ramp("33191c 5e2f25 8a4a2d b06a3b cf9252")
    sprite("cooked_trout", TROUT_ICON, crust, ramp("7a3a2a b35f3c d98352 f2ad74"), ramp("a8703f cf9252 e3b46e f4d596"), crust[1])
    sprite("raw_catfish", CATFISH_ICON, UMBER, LIP, CREAM)
    char = ramp("2a1c20 4d312b 6f4a37 946646 ba8a5c")
    sprite("cooked_catfish", CATFISH_ICON, char, ramp("4d312b 7f4a38 a8694a"), ramp("946646 ba8a5c d8b07a f0d4a0"), char[1])


# ---- clips ----------------------------------------------------------------------------------------

def hold(length, *value):
    return [(0, *value), (length, *value)]


def fish_clips(idle, swim, dart, sway, beat, gape, ground, fin_out, dart_whip=1.0, whiskers=None):
    """The salmon's clips with a kind's own times (seconds) and angles. sway: the body's yaw in a stroke; beat: the
    tail's; gape: the jaw's rest; ground: how far the body drops to lie on its side; fin_out: the fins' droop."""
    def stroke(length, steps, body, tail, fin_yaw, fin_roll, flap, slide):
        tracks = {
            "Body": {"position": wave(length, steps, lambda s: (slide * s, 0, 0), phase=0.25),
                     "rotation": wave(length, steps, lambda s: (0, body * s, 0))},
            "Head": {"rotation": wave(length, steps, lambda s: (0, -0.8 * body * s, 0))},
            "Tail": {"rotation": wave(length, steps, lambda s: (0, tail * s, 0), phase=-0.14)},
            "TailFin": {"rotation": wave(length, steps, lambda s: (0, 1.45 * tail * s, 0), phase=-0.27)},
            "DorsalFin": {"rotation": wave(length, steps, lambda s: (0, 0, body * 0.65 * s), phase=-0.1)},
            "FinR": {"rotation": wave(length, steps, lambda s: (0, -fin_yaw, -fin_roll + flap * s))},
            "FinL": {"rotation": wave(length, steps, lambda s: (0, fin_yaw, fin_roll - flap * s))},
        }
        if whiskers:
            for bone, sign, lag in (("WhiskerR", 1, 0.45), ("WhiskerL", -1, 0.45), ("WhiskerC", 0, 0.55)):
                fold = sign * whiskers * min(1.0, tail / 18)
                tracks[bone] = {"rotation": wave(length, steps, lambda s, f=fold: (4 * s, -f + 0.9 * body * s, 3 * s),
                                                 phase=-lag)}
        return tracks

    resting = stroke(idle, 8, 2, beat * 0.42, 20, fin_out, 0, 0)
    resting["Body"]["position"] = wave(idle, 8, lambda s: (0, 0.3 * s, 0))
    resting["FinR"]["rotation"] = wave(idle, 24, lambda s: (0, -20, -fin_out + 11 * s), cycles=3)
    resting["FinL"]["rotation"] = wave(idle, 24, lambda s: (0, 20, fin_out - 11 * s), cycles=3)
    resting["Jaw"] = {"rotation": wave(idle, 16, lambda s: (-gape + gape * 0.85 * s, 0, 0), cycles=2)}
    clips = {
        "idle": (idle, True, resting),
        "swim": (swim, True, stroke(swim, 8, sway, beat, 40, fin_out + 4, 5, 0.24)),
        "dart": (dart, True, stroke(dart, 8, sway * 1.6 * dart_whip, beat * 1.35 * dart_whip, 70, fin_out, 0, 0.4)),
    }

    def keys(*frames):
        return {"rotation": list(frames)}

    def y(*frames):
        return keys(*((t, 0, a, 0) for t, a in frames))

    clips["flop"] = (0.9, True, {
        "Body": {"position": [(t, 0, -ground + lift, 0) for t, lift in ((0, 0), (0.15, 2.5), (0.3, 0), (0.45, 1.5), (0.6, 0), (0.9, 0))],
                 "rotation": [(t, 0, 0, a) for t, a in ((0, 90), (0.15, 78), (0.3, 90), (0.45, 100), (0.6, 90), (0.9, 90))]},
        "Head": y((0, 0), (0.12, 16), (0.3, -4), (0.42, 12), (0.6, 0), (0.9, 0)),
        "Tail": y((0, 0), (0.12, -34), (0.3, 8), (0.42, -26), (0.6, 4), (0.9, 0)),
        "TailFin": y((0, 0), (0.15, -30), (0.33, 12), (0.45, -22), (0.63, 6), (0.9, 0)),
        "Jaw": keys((0, -4, 0, 0), (0.2, -22, 0, 0), (0.5, -4, 0, 0), (0.7, -20, 0, 0), (0.9, -4, 0, 0)),
        "FinR": keys((0, 0, -20, -20), (0.15, 0, -20, 20), (0.3, 0, -20, -20), (0.9, 0, -20, -20)),
        "FinL": keys(*hold(0.9, 0, 60, 10)),
    })
    clips["hurt"] = (0.3, False, {
        "Body": keys((0, 0, 0, 0), (0.07, 0, 14, 10), (0.18, 0, -5, -3), (0.3, 0, 0, 0)),
        "Head": y((0, 0), (0.07, -10), (0.3, 0)),
        "Tail": y((0, 0), (0.07, -28), (0.18, 12), (0.3, 0)),
        "TailFin": y((0, 0), (0.09, -30), (0.2, 14), (0.3, 0)),
        "Jaw": keys((0, 0, 0, 0), (0.07, -20, 0, 0), (0.3, 0, 0, 0)),
    })
    clips["death"] = (1.0, False, {
        "Body": {"position": [(0, 0, 0, 0), (0.3, 0, 0.5, 0), (1, 0, 1.5, 0)],
                 "rotation": [(0, 0, 0, 0), (0.1, 0, 14, 15), (0.25, 0, -10, 50), (0.7, 0, 0, 170), (1, 0, 0, 180)]},
        "Tail": y((0, 0), (0.1, -30), (0.25, 22), (0.45, -12), (1, 10)),
        "TailFin": y((0, 0), (0.12, -30), (0.28, 24), (0.5, -12), (1, 12)),
        "Jaw": keys((0, 0, 0, 0), (0.15, -24, 0, 0), (1, -18, 0, 0)),
        "FinR": keys((0, 0, 0, 0), (0.3, 0, -30, -20), (1, 0, -20, 30)),
        "FinL": keys((0, 0, 0, 0), (0.3, 0, 30, 20), (1, 0, 20, -30)),
    })
    if whiskers:
        clips["flop"][2].update({
            "WhiskerR": keys((0, 0, 0, 0), (0.18, 0, -25, 20), (0.36, 0, 10, -8), (0.5, 0, -16, 12), (0.7, 0, 0, 0), (0.9, 0, 0, 0)),
            "WhiskerL": keys((0, 0, 20, 30), (0.18, 0, 35, 55), (0.36, 0, 15, 20), (0.5, 0, 30, 42), (0.7, 0, 20, 30), (0.9, 0, 20, 30)),
        })
        clips["hurt"][2].update({
            "WhiskerR": keys((0, 0, 0, 0), (0.1, -10, 22, 0), (0.22, 4, -8, 0), (0.3, 0, 0, 0)),
            "WhiskerL": keys((0, 0, 0, 0), (0.1, -10, -22, 0), (0.22, 4, 8, 0), (0.3, 0, 0, 0)),
        })
        clips["death"][2].update({
            "WhiskerR": keys((0, 0, 0, 0), (0.3, 0, -20, -30), (0.7, 0, 0, 25), (1, 0, 0, 35)),
            "WhiskerL": keys((0, 0, 0, 0), (0.3, 0, 20, 30), (0.7, 0, 0, -25), (1, 0, 0, -35)),
            "WhiskerC": keys((0, 0, 0, 0), (0.4, -30, 0, 0), (1, -70, 0, 0)),
        })
    return clips


def main():
    sprites()
    trout().save(ENTITIES / "trout.bbmodel", fish_clips(2.2, 0.6, 0.26, 6, 19, 6, TROUT_Y - 1.7, 21))
    catfish().save(ENTITIES / "catfish.bbmodel",
                   fish_clips(3.6, 1.3, 0.5, 7, 17, 5, CAT_Y - 3.9, 12, dart_whip=0.85, whiskers=14))


if __name__ == "__main__":
    main()
