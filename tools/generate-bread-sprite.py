"""Deterministic placeholder sprite of bread (32x32 RGBA): textures/items/bread.png.

A domed loaf with a flat base, lit from the upper left: a five-step golden crust ramp under a dark outline, three scored
cuts showing the pale crumb (a two-step cream ramp) and a few flour specks. Fixed palette, no blends (the script prints
the color count). Recorded in USER_TODO.md; replace with hand-drawn art and delete this script.
Run: python tools/generate-bread-sprite.py
"""
from pathlib import Path

from PIL import Image

OUT = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "items" / "bread.png"
SIZE = 32

OUTLINE = (84, 44, 20, 255)
CRUST = [(124, 68, 28, 255), (160, 96, 38, 255), (196, 130, 52, 255), (222, 164, 76, 255), (240, 198, 112, 255)]
CRUMB = [(226, 196, 138, 255), (248, 232, 184, 255)]
CENTER_X, CENTER_Y = 15.5, 18.0
HALF_WIDTH, RISE, BASE = 13.0, 10.0, 6.5
CUTS = (9.5, 15.5, 21.5)


def inside(x, y):
    dx = abs(x - CENTER_X) / HALF_WIDTH
    dy = (y - CENTER_Y) / (RISE if y < CENTER_Y else BASE)
    return dx ** 2.3 + abs(dy) ** 2.1 <= 1.0


def speck(x, y):
    """A fixed hash per texel, 0..15, for the crust's grain."""
    return (x * 7 + y * 13 + (x * y) % 5 * 3) % 16


def crust(x, y):
    dx = (x - CENTER_X) / HALF_WIDTH
    dy = (y - CENTER_Y) / (RISE if y < CENTER_Y else BASE)
    light = 0.52 - 0.44 * dy - 0.22 * dx + (speck(x, y) - 7.5) * 0.03
    step = 0 if light < 0.2 else 1 if light < 0.42 else 2 if light < 0.66 else 3 if light < 0.9 else 4
    return CRUST[step]


def cut(x, y):
    """0 off a cut, 1 on its shaded lower lip, 2 and 3 on the crumb (dark, light)."""
    if y < 11 or y > 20:
        return 0
    for center in CUTS:
        across = (x - center) + (y - 16) * 0.5
        if -0.5 <= across < 1.5:
            return 3 if across < 0.5 and 12 <= y <= 19 else 2
        if 1.5 <= across < 2.5 and 12 <= y <= 20:
            return 1
    return 0


def main():
    img = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    px = img.load()
    body = {(x, y) for y in range(SIZE) for x in range(SIZE) if inside(x, y)}
    for x, y in body:
        edge = any((x + ox, y + oy) not in body for ox, oy in ((1, 0), (-1, 0), (0, 1), (0, -1)))
        if edge:
            px[x, y] = OUTLINE
            continue
        kind = cut(x, y)
        px[x, y] = CRUST[0] if kind == 1 else CRUMB[kind - 2] if kind else crust(x, y)
    img.save(OUT)
    print(OUT.name, len({px[x, y] for y in range(SIZE) for x in range(SIZE) if px[x, y][3]}), "colors")


if __name__ == "__main__":
    main()
