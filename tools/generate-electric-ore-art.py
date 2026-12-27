"""Deterministic generator of the art of the electric machines' raw materials: nickel's ore, graphite and lithium salt.
Writes, at native 32x32, under OpenGLTest/assets/textures:

    blocks/pentlandite_ore.png   bronze-yellow blocky crystals bedded in the gray of the stone tile
    blocks/graphite_ore.png      a seam of dark thin flakes with a soft sheen
    blocks/salt_flat.png         a white pan dried into cracked plates, their rims curled up a little
    blocks/lithium_crust.png     a crumbly pale crust, faintly pink
    items/pentlandite_ore.png    a chunk of the bronze-yellow crystals
    items/crushed_nickel.png     the same crystals ground small
    items/graphite.png           a stack of gray flakes slid apart
    items/lithium_salt.png       a few pale pink crystals on crumbs of crust

The tiles wrap on both axes. Every texel is a swatch of a small fixed ramp, nothing is blended; a sprite's outline is one
texel in the darkest tone of its own hue. The nickel ingot, plate, wire, spring and washed ore come from the generators of
the other metals. Placeholder art, listed in USER_TODO.md.

Run from the repo root: python -I tools/generate-electric-ore-art.py [sheet.png]
"""
import importlib.util
import math
import random
import sys
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("minerals", HERE / "generate-mineral-art.py")
minerals = importlib.util.module_from_spec(spec)
spec.loader.exec_module(minerals)

ROOT, SIZE = minerals.ROOT, minerals.SIZE
ramp, cells, nearest, offset, lattice = minerals.ramp, minerals.cells, minerals.nearest, minerals.offset, minerals.lattice

BRONZE = "2f2620 4e3f2e 75603f 98804f b59c65 cfb985 eadcb4"
GRAPHITE = "17191f 252830 363a45 4b505c 666c79 868d9a"
SALT = "a59c90 c2bab0 d9d3ca ebe7e0 f8f6f1"
LITHIUM = "a28488 c4a6a9 dec5c6 efdedd fbf4f2"


def wrap(value):
    return value % SIZE


# ==== tiles ==========================================================================================

def blocky(points, x, y):
    """Nearest seed by a squarish distance (crystals that split into blocks), and the gap to the next one."""
    best, second, index = 9e9, 9e9, -1
    for i, (px, py) in enumerate(points):
        ax, ay = minerals.torus(x + 0.5, px), minerals.torus(y + 0.5, py)
        d = max(ax + ay * 0.35, ay + ax * 0.35)
        if d < best:
            second, best, index = best, d, i
        elif d < second:
            second = d
    return index, second - best


def pentlandite_ore():
    """Masses of blocky metal in the stone tile's own rock: each block a flat face with a lit upper left edge and a
    dark lower right one, and the rock in shadow below and right of the mass."""
    metal = ramp(BRONZE)
    image = Image.open(ROOT / "blocks" / "stone.png").convert("RGBA")
    stone = image.copy()
    rock = sorted({c for _, c in stone.getcolors(99)}, key=sum)
    rng = random.Random(28)
    blocks = cells(rng, 38, 3.9)
    # The masses: blocks near one of these hearts are metal
    hearts = ((7, 7, 7.2), (22, 12, 6.4), (11, 23, 6.6), (27, 27, 5.6))
    ore = {i for i, (px, py) in enumerate(blocks)
           if any(math.hypot(minerals.torus(px, hx), minerals.torus(py, hy)) < r for hx, hy, r in hearts)}
    level = [rng.choice((3, 3, 4, 4, 5)) for _ in blocks]
    owner = [[blocky(blocks, x, y) for x in range(SIZE)] for y in range(SIZE)]

    def is_ore(x, y):
        return owner[wrap(y)][wrap(x)][0] in ore

    for y in range(SIZE):
        for x in range(SIZE):
            i, _ = owner[y][x]
            if not is_ore(x, y):
                if is_ore(x - 1, y) or is_ore(x, y - 1):
                    image.putpixel((x, y), rock[0])
                continue
            tone = level[i]
            before = owner[wrap(y)][wrap(x - 1)][0], owner[wrap(y - 1)][wrap(x)][0]
            after = owner[wrap(y)][wrap(x + 1)][0], owner[wrap(y + 1)][wrap(x)][0]
            if any(n != i for n in after):
                tone = 1 if all(n != i for n in after) or not (is_ore(x + 1, y) and is_ore(x, y + 1)) else 2
            elif any(n != i for n in before):
                tone = min(6, tone + 1)
            elif sum(offset(blocks, i, x, y)) > 1.6:
                tone -= 1
            image.putpixel((x, y), metal[tone])
    return image


def graphite_ore():
    """Thin flakes lying on each other, long across the tile: a sheen along the upper lip of some, dark gaps between."""
    flake = ramp(GRAPHITE)
    rng = random.Random(6)
    seeds = cells(rng, 34, 4.0)
    level = [rng.choice((2, 2, 3, 3, 4)) for _ in seeds]
    bend = lattice(rng, 8)

    def sample(x, y):
        # The bed dips across the tile in one gentle wave, which still wraps
        dip = 2.4 * math.sin(math.tau * x / SIZE) + 1.6 * bend(x % SIZE, y % SIZE)
        i, d1, d2 = nearest(seeds, x, (y + dip) % SIZE, stretch=(0.42, 1.5))
        return i, d2 - d1

    grid = [[sample(x, y) for x in range(SIZE)] for y in range(SIZE)]
    image = Image.new("RGBA", (SIZE, SIZE))
    for y in range(SIZE):
        for x in range(SIZE):
            i, gap = grid[y][x]
            above, below = grid[wrap(y - 1)][x][0], grid[wrap(y + 1)][x][0]
            tone = level[i]
            if below != i:
                tone = 0 if level[i] < 3 else 1
            elif above != i:
                tone = min(5, tone + 1)
            elif gap < 0.35:
                tone -= 1
            image.putpixel((x, y), flake[tone])
    return image


def salt_flat():
    """Plates of dried salt: a hairline crack round each, a lit rim on the side that faces the light, calm middles."""
    salt = ramp(SALT)
    rng = random.Random(14)
    plates = cells(rng, 9, 8.6)
    stain = lattice(rng, 4)
    grid = [[nearest(plates, x, y) for x in range(SIZE)] for y in range(SIZE)]
    image = Image.new("RGBA", (SIZE, SIZE))

    def crack(x, y):
        i = grid[wrap(y)][wrap(x)][0]
        return grid[wrap(y)][wrap(x + 1)][0] != i or grid[wrap(y + 1)][wrap(x)][0] != i

    for y in range(SIZE):
        for x in range(SIZE):
            if crack(x, y):
                tone = 0 if stain(x, y) > 0.42 else 1
            elif crack(x - 1, y) or crack(x, y - 1):
                tone = 4
            elif crack(x + 1, y) or crack(x, y + 1):
                tone = 2
            else:
                tone = 2 if stain(x, y) > 0.74 else 3
            image.putpixel((x, y), salt[tone])
    return image


def lithium_crust():
    """Small knobs of crust grown into each other, lit from the upper left, pinker in the hollows between."""
    pink = ramp(LITHIUM)
    rng = random.Random(3)
    knobs = cells(rng, 46, 3.5)
    level = [rng.choice((2, 3, 3)) for _ in knobs]
    image = Image.new("RGBA", (SIZE, SIZE))
    for y in range(SIZE):
        for x in range(SIZE):
            i, d1, d2 = nearest(knobs, x, y)
            lean = sum(offset(knobs, i, x, y))
            tone = level[i]
            if d2 - d1 < 0.7:
                tone = 1 if lean > 0 else 2
            elif lean < -1.4:
                tone += 1
            elif lean > 2.0:
                tone -= 1
            image.putpixel((x, y), pink[tone])
    return image


# ==== sprites ========================================================================================

def grown(pieces, outline):
    """Overlays facet groups back to front, each darkening the texels it borders in the ones behind it, then outlines
    the whole. A piece is a list of (color, polygon) facets."""
    image = Image.new("RGBA", (SIZE, SIZE))
    for facets in pieces:
        layer = Image.new("RGBA", (SIZE, SIZE))
        draw = minerals.ImageDraw.Draw(layer)
        for color, points in facets:
            draw.polygon(points, fill=color)
        solid = {(x, y) for y in range(SIZE) for x in range(SIZE) if layer.getpixel((x, y))[3]}
        # The contact shadow falls on the lower right side only
        for x, y in solid:
            for near in ((x + 1, y), (x, y + 1)):
                if near not in solid and near[0] < SIZE and near[1] < SIZE and image.getpixel(near)[3]:
                    image.putpixel(near, outline)
        image.alpha_composite(layer)
    return traced(image, outline)


def traced(image, outline):
    solid = {(x, y) for y in range(SIZE) for x in range(SIZE) if image.getpixel((x, y))[3]}
    for x, y in {(x + ox, y + oy) for x, y in solid for ox, oy in ((1, 0), (-1, 0), (0, 1), (0, -1))} - solid:
        if 0 <= x < SIZE and 0 <= y < SIZE:
            image.putpixel((x, y), outline)
    return image


def crystals(seed, spacing, inside, gap=0.0, rocky=()):
    """A lump of the ore tile's own blocks: those whose seed inside(x, y) holds, parted by gap; the ones near a point of
    rocky are the gray of the host rock."""
    metal = ramp(BRONZE)
    rock = ramp("2f2620 565656 656565 797979 909090 9c9c9c 9c9c9c")
    rng = random.Random(seed)
    blocks = cells(rng, round(620 / spacing ** 2), spacing)
    level = [rng.choice((3, 3, 4, 4, 5)) for _ in blocks]
    image = Image.new("RGBA", (SIZE, SIZE))

    def owner(x, y):
        i, apart = blocky(blocks, x, y)
        return i if inside(*blocks[i]) and apart >= gap else -1

    for y in range(2, SIZE - 2):
        for x in range(2, SIZE - 2):
            i = owner(x, y)
            if i < 0:
                continue
            colors = rock if any(math.dist(blocks[i], near) < 4 for near in rocky) else metal
            right, below = owner(x + 1, y), owner(x, y + 1)
            tone = level[i]
            if right != i or below != i:
                tone = 1 if right != i and below != i else 2
            elif owner(x - 1, y) != i or owner(x, y - 1) != i:
                tone = min(6, tone + 1)
            image.putpixel((x, y), colors[tone])
    return traced(image, metal[0])


def pentlandite_chunk():
    return crystals(16, 4.6, lambda x, y: ((x - 16) / 11.5) ** 2 + ((y - 16.5) / 9) ** 2 < 1, rocky=((9, 21), (22, 11)))


def crushed_nickel():
    return crystals(12, 4.4, lambda x, y: ((x - 16) / 11.5) ** 2 + ((y - 17) / 8) ** 2 < 1, gap=1.1)


def graphite():
    """Five flakes slid off each other, the top one catching the light across half its face."""
    g = ramp(GRAPHITE)

    def leaf(x, y, w, tone, glint=False):
        face = [(x, y), (x + 5, y - 4), (x + w - 2, y - 5), (x + w, y - 2), (x + w - 5, y + 3), (x + 3, y + 3)]
        lip = [(px, py + 1) for px, py in face]
        shine = [(x + 4, y - 2), (x + 6, y - 3), (x + 11, y - 4), (x + 6, y + 1), (x + 3, y + 1)]
        return [(g[max(1, tone - 2)], lip), (g[tone], face)] + ([(g[5], shine)] if glint else [])

    return grown([
        leaf(8, 25, 19, 2),
        leaf(3, 21, 18, 3),
        leaf(11, 18, 18, 3),
        leaf(5, 14, 17, 4),
        leaf(12, 10, 14, 4, True),
    ], g[0])


def lithium_salt():
    """Three stubby prisms leaning apart out of a low heap of crust."""
    p = ramp(LITHIUM)

    def prism(left, top, width, height, lean):
        mid = left + width // 2
        foot = top + height
        return [
            (p[4], [(left + lean, top + 3), (mid + lean, top), (mid + lean, top + 5)]),
            (p[3], [(left + lean, top + 3), (mid + lean, top + 5), (mid, foot), (left, foot)]),
            (p[2], [(mid + lean, top), (left + width + lean, top + 3), (mid + lean, top + 5)]),
            (p[1], [(mid + lean, top + 5), (left + width + lean, top + 3), (left + width, foot), (mid, foot)]),
        ]

    heap = [
        (p[2], [(4, 25), (8, 21), (15, 19), (23, 21), (28, 25), (24, 28), (8, 28)]),
        (p[3], [(4, 25), (8, 21), (15, 20), (13, 24), (7, 26)]),
        (p[1], [(19, 28), (22, 24), (28, 25), (24, 28)]),
    ]
    return grown([
        prism(18, 9, 7, 15, 2),
        prism(6, 11, 6, 13, -2),
        prism(11, 4, 8, 19, 0),
        heap,
    ], p[0])


ART = {
    "blocks/pentlandite_ore.png": pentlandite_ore,
    "blocks/graphite_ore.png": graphite_ore,
    "blocks/salt_flat.png": salt_flat,
    "blocks/lithium_crust.png": lithium_crust,
    "items/pentlandite_ore.png": pentlandite_chunk,
    "items/crushed_nickel.png": crushed_nickel,
    "items/graphite.png": graphite,
    "items/lithium_salt.png": lithium_salt,
}


if __name__ == "__main__":
    made = {name: draw() for name, draw in ART.items()}
    for name, image in made.items():
        image.save(ROOT / name)
        print(name, len(image.getcolors(999)), "colors")
    if len(sys.argv) > 1:
        minerals.sheet(made, sys.argv[1])
