"""Deterministic generator of the Ring of Plenty sprite (placeholder art, listed in USER_TODO.md).

The hand-drawn base ring (items/tin_ring.png, read here and never written) with its seven shades repainted by rank
with a brass ramp, so the band keeps its drawn shape and shading, and a sprout-green grain set on the upper-left shoulder
where the other found rings wear their stone. Nothing is blended.

Run from the repo root:
    python -I tools/generate-ring-of-plenty-sprite.py           (writes the sprite)
    python -I tools/generate-ring-of-plenty-sprite.py --check   (exit 1 if the file differs)
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

BRASS = "2c2410 4c3e18 6c5a22 948030 bca63e e2cc5e fcf0a8"
# The stone: o (setting), d, m, l, w (glint)
SPROUT = "34420c 627c16 94b426 c8e45a eefcc4"
GRAIN = (
    "...o...",
    "..olo..",
    "..olo..",
    ".olwmo.",
    "olwlmdo",
    "ollmmdo",
    ".ommdo.",
    "..ooo..",
)
STONE_AT = (6, 4)


def sprite():
    image = art.recolor(art.load(art.ITEMS, "tin_ring"), art.ramp(BRASS))
    art.stamp(image, GRAIN, art.keyed("odmlw", SPROUT), STONE_AT)
    return image


if __name__ == "__main__":
    sys.exit(art.run([(os.path.join(art.ITEMS, "ring_of_plenty.png"), sprite())], sys.argv))
