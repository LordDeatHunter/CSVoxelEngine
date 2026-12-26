"""Draws the Heartwood Cudgel's sprite (item/heartwood_cudgel), the forest ent's drop: a knotted bough with its red heart
showing through the split bark and a sprig still green on its neck. 32x32, a small fixed palette, outlined in the darkest
bark.

    python -I tools/generate-heartwood-cudgel.py
"""
import math
import os

from PIL import Image

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures", "items",
                   "heartwood_cudgel.png")

OUTLINE = (44, 28, 22)
BARK = [(66, 43, 31), (88, 59, 40), (113, 79, 52), (140, 102, 67), (169, 129, 86)]
HEART = [(122, 34, 24), (178, 56, 28), (226, 100, 40), (250, 158, 72)]
LEAF_OUTLINE = (24, 50, 26)
LEAF = [(42, 84, 34), (66, 118, 42), (100, 154, 54), (142, 186, 76)]
WRAP = [(74, 56, 58), (108, 84, 78), (146, 118, 100)]

# The bough's axis, foot to head, and its half width along it (0 foot .. 1 head)
FOOT, HEAD = (5.0, 27.0), (25.2, 6.8)
WIDTH = [(0.0, 1.9), (0.06, 2.3), (0.12, 1.6), (0.42, 1.7), (0.55, 2.6), (0.68, 4.3), (0.84, 5.1), (0.95, 4.6), (1.06, 2.6)]
# Knots that stand out of it: along the axis, to the side (+ is its lower right), radius
KNOTS = [(0.70, 4.6, 1.9), (0.88, -4.9, 1.8)]
# The split in its bark, as (along, side) points, and how wide it gapes
SPLIT = [((0.60, 0.6), 0.5), ((0.68, -0.6), 0.9), ((0.76, 0.8), 1.2), ((0.85, -0.4), 1.2), ((0.94, 0.9), 0.7)]


def lerp_table(table, t):
    for (a, va), (b, vb) in zip(table, table[1:]):
        if a <= t <= b:
            return va + (vb - va) * (t - a) / (b - a)
    return 0.0


def frame(x, y):
    """A pixel's place on the bough: how far along (0..1) and how far to its lower right, in pixels."""
    ax, ay = HEAD[0] - FOOT[0], HEAD[1] - FOOT[1]
    length = math.hypot(ax, ay)
    dx, dy = x - FOOT[0], y - FOOT[1]
    return (dx * ax + dy * ay) / (length * length), (dx * -ay + dy * ax) / length


def in_bough(x, y):
    t, side = frame(x, y)
    if abs(side) <= lerp_table(WIDTH, t) and -0.01 <= t <= 1.06:
        return True
    return knot_at(x, y) is not None


def knot_at(x, y):
    length = math.hypot(HEAD[0] - FOOT[0], HEAD[1] - FOOT[1])
    t, side = frame(x, y)
    for along, off, radius in KNOTS:
        if math.hypot((t - along) * length, side - off) <= radius:
            return along, off, radius
    return None


def split_depth(x, y):
    """How deep in the split a pixel lies: 1 in its middle, 0 at its lips and outside."""
    length = math.hypot(HEAD[0] - FOOT[0], HEAD[1] - FOOT[1])
    t, side = frame(x, y)
    for ((ta, sa), wa), ((tb, sb), wb) in zip(SPLIT, SPLIT[1:]):
        if ta <= t <= tb:
            k = (t - ta) / (tb - ta)
            off = abs(side - (sa + (sb - sa) * k))
            width = wa + (wb - wa) * k
            return max(0.0, 1.0 - off / (width + 0.45)) if length else 0.0
    return 0.0


def bark(x, y):
    t, side = frame(x, y)
    half = max(lerp_table(WIDTH, t), 1.0)
    # Lit from the upper left, furrowed along the grain
    shade = 2.3 - 1.9 * side / half + (0.8 if math.sin(side * 2.6 + t * 9.0) > 0.35 else -0.35)
    knot = knot_at(x, y)
    if knot:
        length = math.hypot(HEAD[0] - FOOT[0], HEAD[1] - FOOT[1])
        ring = math.hypot((t - knot[0]) * length, side - knot[1])
        shade = 1 if ring < 0.8 else 3.4 - 0.9 * (side - knot[1])
    return BARK[max(0, min(len(BARK) - 1, round(shade)))]


def wrap(x, y):
    t, side = frame(x, y)
    band = (x + y * 3) % 4
    return WRAP[0] if band == 0 else WRAP[2] if side < -0.4 else WRAP[1]


def main():
    image = Image.new("RGBA", (32, 32))
    put = image.putpixel
    solid = {(x, y) for x in range(32) for y in range(32) if in_bough(x + 0.5, y + 0.5)}
    for x, y in solid:
        px, py = x + 0.5, y + 0.5
        edge = any((x + dx, y + dy) not in solid for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)))
        t, _ = frame(px, py)
        depth = split_depth(px, py)
        if edge:
            color = OUTLINE if t < 0.5 or frame(px, py)[1] > -1.5 else BARK[0]
        elif depth > 0:
            color = HEART[min(3, int(depth * 4))]
        elif 0.13 < t < 0.4:
            color = wrap(px, py)
        else:
            color = bark(px, py)
        put((x, y), color + (255,))

    # The sprig: a short stem off the neck with two leaves, each a midrib with a light and a dark half
    leaves = [
        "..ooo...",
        ".o321o..",
        "o3321o..",
        "o3211o..",
        "o2110oo.",
        ".oo0o32o",
        "...oo21o",
        "....ooo.",
    ]
    for row, line in enumerate(leaves):
        for column, mark in enumerate(line):
            if mark == ".":
                continue
            color = LEAF_OUTLINE if mark == "o" else LEAF[int(mark)]
            put((8 + column, 9 + row), color + (255,))
    image.save(OUT)
    print("wrote", os.path.normpath(OUT), len(image.getcolors()) - 1, "colors")


if __name__ == "__main__":
    main()
