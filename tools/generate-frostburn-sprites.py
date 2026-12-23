"""Deterministic generator of the frostburn item sprites (placeholder art, listed in USER_TODO.md).

Writes, under OpenGLTest/assets/textures/items: frostburn_shard, refined_frostburn, rime_amulet and the five
rimesteel_<piece> armor icons. Frostburn is cold fire, one six-step ramp from a violet-black through deep blue to an
icy cyan-white. The shard and the amulet are faceted polygons banded with that ramp (hot tip, cold base); the ingot is
the refined vulcanite ingot repainted by rank; each rimesteel piece is its steel icon repainted pale (steel by rank
onto the pale ramp, straps and rivets by rank onto the frostburn ramp, so the rivets glow) with burning veins walked
up the plate from fixed starts by a seeded walk.

Run from the repo root:
    python -I tools/generate-frostburn-sprites.py           (writes the sprites)
    python -I tools/generate-frostburn-sprites.py --check   (exit 1 if any file differs)
"""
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


def vein(image, plate, start, steps, rng):
    """Walks one burning vein up the plate from start, a texel per step with a sideways lean now and then, and stops
    where the plate ends. Blue along its length, cyan at every third texel, cyan-white at the tip."""
    px = image.load()
    x, y = start
    lean = rng.choice((-1, 1))
    trail = []
    for _ in range(steps):
        if (x, y) not in plate:
            break
        trail.append((x, y))
        if rng.random() < 0.25:
            lean = -lean
        x, y = (x + lean, y) if rng.random() < 0.3 else (x + (lean if rng.random() < 0.55 else 0), y - 1)
    for i, (tx, ty) in enumerate(trail):
        px[tx, ty] = FROST[4] if i % 3 == 2 else FROST[2] if i < 2 else FROST[3]
    if len(trail) > 2:
        px[trail[-1]] = FROST[5]


# Vein starts per piece: (x, y, steps), texels from the top-left.
VEINS = {
    "cap": (((8, 24), 14), ((23, 24), 14), ((15, 14), 9), ((19, 20), 7)),
    "tunic": (((10, 26), 14), ((21, 26), 14), ((6, 13), 7), ((25, 13), 7), ((16, 20), 8)),
    "pants": (((9, 26), 14), ((22, 26), 14), ((13, 12), 6), ((19, 14), 6)),
    "boots": (((6, 27), 13), ((11, 22), 9), ((20, 22), 13), ((24, 14), 8)),
    "gloves": (((7, 24), 11), ((11, 16), 7), ((19, 20), 11), ((23, 11), 7)),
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
    for start, steps in VEINS[piece]:
        vein(plates, plate, start, steps, rng)
    return plates


def outputs():
    images = {
        "frostburn_shard": shard(),
        "refined_frostburn": art.recolor(art.load(art.ITEMS, "vulcanite_ingot"), FROST),
        "rime_amulet": amulet(),
    }
    for piece in VEINS:
        images["rimesteel_" + piece] = rimesteel(piece)
    return [(os.path.join(art.ITEMS, name + ".png"), image) for name, image in images.items()]


if __name__ == "__main__":
    sys.exit(art.run(outputs(), sys.argv))
