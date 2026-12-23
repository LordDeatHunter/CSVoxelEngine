"""Deterministic placeholder art of the mineral-springs minerals (32x32 RGBA), recorded in USER_TODO.md:

    textures/blocks/sulfur_block.png     yellow crystal clumps (a seamless tile of lumps lit from the top left)
    textures/blocks/saltpeter_crust.png  white crystal crust over gray rock
    textures/blocks/magnetite.png        dark blue-black lodestone lumps (the magnetite pebble pile's stones)
    textures/items/sulfur.png            the coal sprite's silhouette and shading, in the sulfur palette
    textures/items/saltpeter.png         the salt sprite's silhouette and shading, in the saltpeter palette
    textures/items/magnetite_pebble.png  the stone pebble sprite's silhouette and shading, in the magnetite palette

A tile is a wrapping Voronoi of lumps: each texel takes a step of a small fixed palette by how far it lies toward its
lump's lit top-left or shadowed bottom-right side, the seams between lumps darkest, so there are no blends. A sprite
maps each texel of its source by luminance rank onto the palette. The desert-fauna branch draws the final art under the
same names; replace this script's output with it and delete the script.
Run: python tools/generate-mineral-placeholder-art.py
"""
import random
from pathlib import Path

from PIL import Image

TEXTURES = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures"
BLOCKS = TEXTURES / "blocks"
ITEMS = TEXTURES / "items"
SIZE = 32

# Dark to light, one ramp per mineral
SULFUR = [(92, 70, 18), (138, 108, 24), (184, 150, 30), (214, 186, 44), (236, 214, 84), (248, 236, 150)]
SALTPETER = [(96, 94, 92), (134, 132, 128), (176, 174, 168), (208, 206, 198), (230, 228, 220), (244, 243, 236)]
MAGNETITE = [(20, 22, 28), (36, 40, 50), (54, 60, 74), (76, 84, 102), (104, 114, 136), (140, 152, 176)]


def wrap_delta(a, b):
    d = a - b
    if d > SIZE / 2:
        d -= SIZE
    if d < -SIZE / 2:
        d += SIZE
    return d


def lump_tile(ramp, seeds, seed, floor_step=0):
    """A seamless tile of lumps; floor_step is the ramp step of the seams (the rock between)."""
    rng = random.Random(seed)
    centers = [(rng.uniform(0, SIZE), rng.uniform(0, SIZE), rng.uniform(3.0, 6.0)) for _ in range(seeds)]
    img = Image.new("RGBA", (SIZE, SIZE))
    px = img.load()
    for y in range(SIZE):
        for x in range(SIZE):
            best = second = None
            for cx, cy, r in centers:
                dx, dy = wrap_delta(x + 0.5, cx), wrap_delta(y + 0.5, cy)
                d = (dx * dx + dy * dy) ** 0.5 / r
                if best is None or d < best[0]:
                    second = best
                    best = (d, dx, dy, r)
                elif second is None or d < second[0]:
                    second = (d, dx, dy, r)
            d, dx, dy, r = best
            edge = second[0] - d
            if edge < 0.12:
                step = floor_step
            else:
                # Lit from the top left: the side facing it bright, the far side dark, the middle mid
                lit = -(dx + dy) / (r * 1.4)
                t = 0.55 + 0.45 * lit - 0.35 * max(0.0, d - 0.6)
                step = floor_step + 1 + int(max(0.0, min(0.999, t)) * (len(ramp) - floor_step - 1))
            px[x, y] = ramp[min(len(ramp) - 1, step)] + (255,)
    return img


def crust_tile(seed):
    """White crystal crust: clumps of saltpeter over the gray rock showing through between them."""
    img = lump_tile(SALTPETER, 16, seed, floor_step=0)
    px = img.load()
    rng = random.Random(seed + 1)
    # Gray rock through the crust in a few broken spots
    for _ in range(5):
        cx, cy = rng.randrange(SIZE), rng.randrange(SIZE)
        for oy in range(-1, 2):
            for ox in range(-2, 2):
                if rng.random() < 0.7:
                    px[(cx + ox) % SIZE, (cy + oy) % SIZE] = SALTPETER[1] + (255,)
    return img


def luminance(c):
    return 0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2]


def largest_shape(img):
    """The opaque texels of the sprite's largest 4-connected shape: the salt sprite's loose grains are dropped, so no
    stray sparkle floats beside the lump."""
    px = img.load()
    seen, best = set(), set()
    for y in range(img.height):
        for x in range(img.width):
            if px[x, y][3] == 0 or (x, y) in seen:
                continue
            shape, stack = set(), [(x, y)]
            seen.add((x, y))
            while stack:
                cx, cy = stack.pop()
                shape.add((cx, cy))
                for nx, ny in ((cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1)):
                    if 0 <= nx < img.width and 0 <= ny < img.height and (nx, ny) not in seen and px[nx, ny][3] > 0:
                        seen.add((nx, ny))
                        stack.append((nx, ny))
            if len(shape) > len(best):
                best = shape
    return best


def recolor_sprite(source, ramp):
    img = Image.open(source).convert("RGBA")
    px = img.load()
    opaque = sorted({px[x, y][:3] for y in range(img.height) for x in range(img.width) if px[x, y][3] > 0}, key=luminance)
    rank = {c: i for i, c in enumerate(opaque)}
    keep = largest_shape(img)
    out = Image.new("RGBA", img.size)
    po = out.load()
    for y in range(img.height):
        for x in range(img.width):
            c = px[x, y]
            if c[3] == 0 or (x, y) not in keep:
                continue
            step = rank[c[:3]] * len(ramp) // max(1, len(opaque))
            po[x, y] = ramp[min(len(ramp) - 1, step)] + (255,)
    return out


def main():
    lump_tile(SULFUR, 12, 11).save(BLOCKS / "sulfur_block.png")
    crust_tile(23).save(BLOCKS / "saltpeter_crust.png")
    lump_tile(MAGNETITE, 9, 37).save(BLOCKS / "magnetite.png")
    recolor_sprite(ITEMS / "coal.png", SULFUR).save(ITEMS / "sulfur.png")
    recolor_sprite(ITEMS / "salt.png", SALTPETER).save(ITEMS / "saltpeter.png")
    recolor_sprite(ITEMS / "stone_pebble.png", MAGNETITE).save(ITEMS / "magnetite_pebble.png")


if __name__ == "__main__":
    main()
