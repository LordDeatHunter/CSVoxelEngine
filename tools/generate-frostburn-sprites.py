"""Deterministic generator of the frostburn item sprites (placeholder art, listed in USER_TODO.md).

Writes, under OpenGLTest/assets/textures/items: frostburn_shard, refined_frostburn, rime_amulet and the five
rimesteel_<piece> armor icons. Frostburn is cold fire, one six-step ramp from a violet-black through deep blue to an
icy cyan-white. The shard and the amulet are faceted polygons banded with that ramp (hot tip, cold base); the ingot is
the refined vulcanite ingot repainted by rank; each rimesteel piece is its steel icon repainted pale (steel by rank
onto the pale ramp, straps and rivets by rank onto the frostburn ramp, so the rivets glow as gems) with a few cracks
spreading from those gems, cold fire behind them: an icy core two texels across inside a violet-blue rim.

Run from the repo root:
    python -I tools/generate-frostburn-sprites.py           (writes the sprites)
    python -I tools/generate-frostburn-sprites.py --check   (exit 1 if any file differs)
"""
import math
import os
import random
import sys

from PIL import Image, ImageDraw

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

# Darkest first: violet-black, deep violet-blue, blue, azure, icy cyan, cyan-white.
FROST = art.ramp("16103c 2a1c7a 2c4cd0 3a9cf0 86e4fa e4fcff")
PALE_STEEL = art.ramp("1c2236 3a475e 5c6e86 8296ac a8bccc c8d8e2 e2eef2 f8fdff")
STRAPS = art.ramp("16103c 201a5c 2a1c7a 2c4cd0 3a9cf0 86e4fa e4fcff")
INK = FROST[0]
RIM = art.rgba("3c2cc0")   # the violet-blue edge of a burning crack


def facet(image, points, top, bottom, shades, wave=0):
    """Fills a polygon with ramp bands from its hot top to its cold bottom: shades lists ramp indices top to bottom.
    The band edges zigzag by `wave` texels so they lick upward like flame."""
    mask = Image.new("1", image.size, 0)
    ImageDraw.Draw(mask).polygon(points, fill=1)
    px, on = image.load(), mask.load()
    for y in range(image.height):
        for x in range(image.width):
            if not on[x, y]:
                continue
            lick = (0, wave, 0, -wave)[x % 4]
            t = (y + lick - top) / max(1, bottom - top)
            px[x, y] = FROST[shades[min(len(shades) - 1, max(0, int(t * len(shades))))]]


def shard():
    image = Image.new("RGBA", (32, 32), art.CLEAR)
    # (lit left face, shaded right face) per crystal, back to front
    facet(image, [(22, 27), (26, 14), (27, 14), (28, 27)], 14, 27, (3, 2, 1, 1))
    facet(image, [(20, 27), (24, 16), (26, 14), (24, 27)], 14, 27, (4, 3, 2, 1))
    facet(image, [(4, 27), (7, 10), (8, 10), (9, 27)], 10, 27, (5, 4, 3, 2), 1)
    facet(image, [(9, 27), (8, 10), (12, 20), (12, 27)], 10, 27, (4, 3, 2, 1), 1)
    facet(image, [(10, 28), (15, 8), (19, 2), (18, 28)], 2, 28, (5, 5, 4, 4, 3, 3, 2), 2)
    facet(image, [(18, 28), (19, 2), (23, 11), (23, 28)], 2, 28, (4, 4, 3, 2, 2, 1, 1), 2)
    return art.outline(image, INK)


def amulet():
    image = Image.new("RGBA", (32, 32), art.CLEAR)
    px = image.load()
    # the chain: two runs of pale links falling to the bail
    for i in range(7):
        shade = PALE_STEEL[5 if i % 2 == 0 else 3]
        px[11 + i // 2, 1 + i] = shade
        px[20 - i // 2, 1 + i] = shade
    draw = ImageDraw.Draw(image)
    draw.rectangle([14, 8, 17, 10], fill=PALE_STEEL[5])   # the bail
    draw.rectangle([15, 9, 16, 9], fill=PALE_STEEL[1])
    draw.polygon([(15, 11), (16, 11), (24, 19), (16, 30), (15, 30), (7, 19)], fill=PALE_STEEL[4])
    draw.polygon([(15, 11), (7, 19), (15, 30), (15, 27), (10, 19), (15, 14)], fill=PALE_STEEL[6])
    draw.polygon([(16, 27), (16, 30), (24, 19), (21, 19)], fill=PALE_STEEL[2])
    facet(image, [(15, 14), (15, 27), (10, 19)], 14, 27, (5, 4, 3, 2), 1)
    facet(image, [(16, 14), (16, 27), (21, 19)], 14, 27, (4, 3, 2, 1), 1)
    return art.outline(image, PALE_STEEL[0])


def warm(color):
    """The steel icons' straps and rivets: every color redder than it is blue."""
    return color[0] > color[2]


def crack(plate, start, angle, length, rng, wide):
    """One crack walked from start along angle (degrees, 0 = right, 90 = down), turning sharply every few texels.
    Returns its core texels; the first `wide` steps are two texels across."""
    core = []
    x, y = start
    heading, turn, missed = angle, rng.choice((-1, 1)), 0
    for step in range(length):
        if step % 3 == 2:
            turn = -turn
            heading = angle + turn * rng.choice((20, 35))
        x += math.cos(math.radians(heading))
        y += math.sin(math.radians(heading))
        cell = (round(x), round(y))
        if cell not in plate:             # inside the gem it starts from, or crossing a strap
            missed += 1
            if missed > 3:
                break
            continue
        missed = 0
        core.append(cell)
        if step < wide:
            flat = abs(math.cos(math.radians(angle))) > abs(math.sin(math.radians(angle)))
            beside = (cell[0], cell[1] + 1) if flat else (cell[0] + 1, cell[1])
            if beside in plate:
                core.append(beside)
    return core


def veins(image, plate, cracks, rng):
    """Cold fire showing through cracks that spread from a piece's gems: an icy core, two texels across where the
    crack is young, inside a violet-blue rim. Every main crack throws one short side crack."""
    px = image.load()
    core, hot = [], set()
    for start, angle, length in cracks:
        main = crack(plate, start, angle, length, rng, wide=length // 2)
        core += main
        hot.update(main[:length * 2 // 3])
        if len(main) > 4:
            fork = main[len(main) // 2]
            core += crack(plate, fork, angle + rng.choice((-60, 60)), max(3, length // 3), rng, wide=0)
    cells = set(core)
    for x, y in cells:
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            if (x + dx, y + dy) in plate and (x + dx, y + dy) not in cells:
                px[x + dx, y + dy] = RIM
    for cell in cells:
        px[cell] = FROST[5] if cell in hot else FROST[4]


# Cracks per piece: (the gem's texel, angle in degrees with 0 = right and 90 = down, length).
CRACKS = {
    "cap": (((15, 14), -150, 10), ((16, 14), -30, 10)),
    "tunic": (((15, 11), 150, 11), ((16, 11), 30, 11), ((15, 11), 90, 9)),
    "pants": (((10, 23), -100, 11), ((21, 23), -80, 11)),
    "boots": (((12, 15), 100, 11), ((21, 10), 90, 11)),
    "gloves": (((12, 14), 105, 10), ((21, 9), 90, 10)),
}


def rimesteel(piece):
    source = art.load(art.ITEMS, "steel_" + piece)
    src = source.load()
    plates = art.recolor(source, PALE_STEEL, keep=warm)
    straps = art.recolor(source, STRAPS, keep=lambda color: not warm(color))
    px, strap_px = plates.load(), straps.load()
    plate = set()
    for y in range(32):
        for x in range(32):
            if src[x, y][3] == 0:
                continue
            if warm(src[x, y]):
                px[x, y] = strap_px[x, y]
            elif art.luma(src[x, y]) > 40:
                plate.add((x, y))
    rng = random.Random("rimesteel_" + piece)
    veins(plates, plate, CRACKS[piece], rng)
    return plates


def outputs():
    images = {
        "frostburn_shard": shard(),
        "refined_frostburn": art.recolor(art.load(art.ITEMS, "vulcanite_ingot"), FROST),
        "rime_amulet": amulet(),
    }
    for piece in CRACKS:
        images["rimesteel_" + piece] = rimesteel(piece)
    return [(os.path.join(art.ITEMS, name + ".png"), image) for name, image in images.items()]


if __name__ == "__main__":
    sys.exit(art.run(outputs(), sys.argv))
