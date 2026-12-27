"""The faces of the rocks sitting in an ore block's open faces (FaceCluster, ClusterShape.Rocks): one tile per ore.

Writes, for every ore in ORES, under OpenGLTest/assets/textures:
  blocks/<ore>_ore_rocks.png           32x32, opaque, at most seven shades (and two of an inclusion)
  blocks_emissive/<ore>_ore_rocks.png  its glow, for the ores whose block has a mask

The upper half holds two 16x16 patches of a rock's flat top: turned to the light, and turned away one shade darker. A rock
shows the middle of its patch, up to 13 texels across for the biggest. The lower half holds four strips of 8 texels, one
per facing of a side: turned to the light, half lit, half dark, in shadow. Their first row is the edge of the flat top,
worn bright, and at most ten rows show, the last two sunk in the block.

The top is broken into a few planes, each one shade with a chipped edge, like the lumps on the ore tiles. The shades are
the ore tile's own; coal, hematite and vulcanite, whose tiles are mostly dark rock, borrow the light end from their item's
sprite, and malachite, whose lightest green covers half its tile, has one lighter shade for the edges. A new ore is a
palette here and a "rocks" line in its block JSON. Needs Pillow; run from anywhere: python tools/generate-ore-rocks.py
"""
from pathlib import Path

from PIL import Image

TEXTURES = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures"
SIZE = 32
PATCH = 16
STRIP = 8

# Seven steps each, darkest first; a repeated shade is a step the ore's own ramp does not have
ORES = {
    "argentite": "16202b 253442 374b59 4e6572 718691 99acb3 c3d2d5",
    "cassiterite": "342d36 504149 705655 7b7880 9298a4 b2bcc7 d5dee3",
    "cinnabar": "361825 521e2b 722532 932e36 b63e39 d55242 eb7354",
    "coal": "101114 16181d 1b1d23 262931 30343e 3d3d49 50505f",
    "frostburn": "202044 2c3264 354b87 4066a5 5089c2 69b2d9 95dbe9",
    "galena": "242432 343447 47495e 5c6079 777e96 959eb4 b6bfd1",
    "gold": "473134 644332 856034 a87b35 ca9a3c e6b848 f7d76b",
    "graphite": "1c1e24 292c34 393d47 4c515c 646a76 828994 a6adb6",
    "hematite": "121620 1a1f2b 232937 28333f 35444f 35444f a56376",
    "malachite": "172c26 193a31 124b38 14644a 208964 27a377 4fc08f",
    "pentlandite": "2f2620 4e3f2e 75603f 98804f b59c65 cfb985 eadcb4",
    "vulcanite": "290f22 501838 501838 762438 762438 c94149 ed6b5e",
}
# Grains of a second mineral, a dark and a light shade
INCLUSIONS = {
    "hematite": ("733646", "955c6d"),
    "malachite": ("895920", "af8453"),
}
# How much of its color each step gives off in the dark
MASKED = {"frostburn": [0x00, 0x00, 0x00, 0x18, 0x40, 0x80, 0xC0]}

# The flat top's planes: a texel belongs to the nearest seed (x, y, step). The middle ones are what a small rock shows
PLANES = [(7.5, 8.0, 5), (4.2, 4.4, 6), (10.5, 3.5, 5), (13.0, 9.0, 4), (3.5, 11.5, 4), (9.0, 12.6, 3)]
# Texels of the inclusion on the flat top, and on every side strip
TOP_GRAINS = {(5, 6): 1, (6, 6): 1, (6, 7): 0, (10, 9): 1, (11, 9): 0, (11, 10): 0, (4, 11): 0, (12, 4): 1, (8, 12): 0}
SIDE_GRAINS = {(2, 3): 1, (3, 3): 0, (3, 4): 0, (5, 6): 0}

# Per strip: the steps from the edge down, and the row each of the later ones starts at in the strip's middle
STRIPS = [
    ([6, 5, 4, 3], [1, 4, 8]),
    ([5, 4, 3, 2], [1, 4, 8]),
    ([4, 2, 1, 0], [1, 5, 9]),
    ([3, 1, 0, 0], [1, 5, 9]),
]
SLANT = [0.0, 0.45, -0.3]


def nearest(x, y):
    """The plane of a top texel, and how much nearer it is than the next one."""
    ranked = sorted((((x - sx) ** 2 + (y - sy) ** 2) ** 0.5, i) for i, (sx, sy, _) in enumerate(PLANES))
    return ranked[0][1], ranked[1][1], ranked[1][0] - ranked[0][0]


def top_step(x, y):
    plane, other, gap = nearest(x, y)
    step = PLANES[plane][2]
    # The seam toward a plane further down the light is a chipped, darker line
    if gap < 1.0 and PLANES[other][2] <= step and other > plane:
        step -= 1
    return step


def side_step(strip, x, y):
    steps, breaks = STRIPS[strip]
    step = steps[sum(y >= row + (x - 3.5) * slant for row, slant in zip(breaks, SLANT))]
    # One plane of the side catches a little more light than the rest
    if 1 <= y < 7 and x - y * 0.4 < 1.6:
        step += 1
    return step


def texel(x, y):
    """The step of the ramp a texel wears, and its inclusion shade or None."""
    if y < PATCH:
        patch, column = divmod(x, PATCH)
        grain = TOP_GRAINS.get((column, y))
        return top_step(column, y) - patch, None if grain is None else max(grain - patch, 0)
    strip, column = divmod(x, STRIP)
    grain = SIDE_GRAINS.get((column, y - PATCH))
    return side_step(strip, column, y - PATCH), None if grain is None else grain * (strip < 2)


def rgba(color):
    return tuple(bytes.fromhex(color)) + (255,)


def main():
    texels = [texel(x, y) for y in range(SIZE) for x in range(SIZE)]
    for ore, ramp in ORES.items():
        colors = [rgba(color) for color in ramp.split()]
        grains = [rgba(color) for color in INCLUSIONS.get(ore, ())]
        tile = Image.new("RGBA", (SIZE, SIZE))
        tile.putdata([colors[max(step, 0)] if grain is None or not grains else grains[grain] for step, grain in texels])
        tile.save(TEXTURES / "blocks" / f"{ore}_ore_rocks.png")
        if ore in MASKED:
            mask = Image.new("RGBA", (SIZE, SIZE))
            mask.putdata([(MASKED[ore][max(step, 0)],) * 3 + (255,) for step, _ in texels])
            mask.save(TEXTURES / "blocks_emissive" / f"{ore}_ore_rocks.png")


if __name__ == "__main__":
    main()
