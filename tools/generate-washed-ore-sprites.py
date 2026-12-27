"""Placeholder 32x32 sprites for the ore washer's products (plans/TODO.md P-21): each washed ore is its crushed ore's
sprite with a scatter of clean glints, and each trace's flecks are a pinch of small grains in that
metal's crushed colors.

Reads OpenGLTest/assets/textures/items/crushed_<metal>.png and writes washed_<metal>.png and <metal>_flecks.png next to
them, keeping each sprite's own palette (no new blends). Logged in USER_TODO.md; once hand-drawn art replaces them,
delete this script so a re-run cannot put the placeholders back.
"""
import os
import random
import sys

from PIL import Image

ITEMS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures", "items")
WASHED = ["copper", "tin", "lead", "silver", "gold", "nickel"]
FLECKS = ["copper", "tin", "lead", "silver"]


def palette(im):
    colors = sorted({px[:3] for px in im.getdata() if px[3] > 0}, key=sum)
    return colors


def washed(metal):
    # The crushed ore's own grains, rinsed: a scatter of clean glints in its lightest color (its palette shifted a step
    # would swap the hues of a two-mineral ore such as malachite on rock)
    im = Image.open(os.path.join(ITEMS, f"crushed_{metal}.png")).convert("RGBA")
    ramp = palette(im)
    px = im.load()
    rng = random.Random(f"washed-{metal}")
    lit = [(x, y) for y in range(im.height) for x in range(im.width) if px[x, y][3] > 0]
    for x, y in rng.sample(lit, min(14, len(lit))):
        px[x, y] = ramp[-1] + (255,)
    return im


def flecks(metal):
    source = Image.open(os.path.join(ITEMS, f"crushed_{metal}.png")).convert("RGBA")
    ramp = palette(source)
    im = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    px = im.load()
    rng = random.Random(f"flecks-{metal}")
    for _ in range(9):
        cx, cy = rng.randint(9, 22), rng.randint(11, 24)
        px[cx, cy] = ramp[-1] + (255,)
        px[cx + 1, cy] = ramp[len(ramp) // 2] + (255,)
        px[cx, cy + 1] = ramp[0] + (255,)
    return im


def main():
    for metal in WASHED:
        im = washed(metal)
        im.save(os.path.join(ITEMS, f"washed_{metal}.png"))
        print(f"washed_{metal}.png: {len({c for c in im.getdata() if c[3] > 0})} colors")
    for metal in FLECKS:
        im = flecks(metal)
        im.save(os.path.join(ITEMS, f"{metal}_flecks.png"))
        print(f"{metal}_flecks.png: {len({c for c in im.getdata() if c[3] > 0})} colors")


if __name__ == "__main__":
    sys.exit(main())
