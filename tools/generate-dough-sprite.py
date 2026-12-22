"""Deterministic placeholder sprite of dough (32x32 RGBA): textures/items/dough.png.

A soft, slightly slumped ball of raw dough lit from the upper left: a five-step pale cream ramp under a tan outline, with
one folded seam across the top and a dusting of flour specks. Fixed palette, no blends (the script prints the color
count). Recorded in USER_TODO.md; replace with hand-drawn art and delete this script.
Run: python tools/generate-dough-sprite.py
"""
from pathlib import Path

from PIL import Image

OUT = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "items" / "dough.png"
SIZE = 32

OUTLINE = (128, 98, 62, 255)
DOUGH = [(176, 144, 98, 255), (206, 178, 130, 255), (228, 206, 160, 255), (242, 228, 190, 255), (252, 246, 222, 255)]
CENTER_X, CENTER_Y = 15.5, 17.5
HALF_WIDTH, RISE, BASE = 11.5, 10.0, 8.0


def inside(x, y):
    dx = abs(x - CENTER_X) / HALF_WIDTH
    dy = (y - CENTER_Y) / (RISE if y < CENTER_Y else BASE)
    return dx ** 2.2 + abs(dy) ** 2.2 <= 1.0


def speck(x, y):
    """A fixed hash per texel, 0..15, for the surface's unevenness."""
    return (x * 11 + y * 5 + (x * y) % 7 * 3) % 16


def seam(x, y):
    """The fold: a shallow arc sagging across the upper half, one texel thick."""
    if not 8 <= x <= 22:
        return False
    return y == round(12.0 + ((x - 15.0) / 7.0) ** 2 * 2.5 + (x - 15.0) * 0.25)


def main():
    img = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    px = img.load()
    body = {(x, y) for y in range(SIZE) for x in range(SIZE) if inside(x, y)}
    for x, y in body:
        if any((x + ox, y + oy) not in body for ox, oy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
            px[x, y] = OUTLINE
            continue
        dx = (x - CENTER_X) / HALF_WIDTH
        dy = (y - CENTER_Y) / (RISE if y < CENTER_Y else BASE)
        light = 0.56 - 0.4 * dy - 0.3 * dx + (speck(x, y) - 7.5) * 0.022
        step = 0 if light < 0.14 else 1 if light < 0.38 else 2 if light < 0.64 else 3 if light < 0.92 else 4
        if seam(x, y):
            step = max(0, step - 2)
        elif seam(x, y - 1):
            step = min(4, step + 1)
        px[x, y] = DOUGH[step]
    img.save(OUT)
    print(OUT.name, len({px[x, y] for y in range(SIZE) for x in range(SIZE) if px[x, y][3]}), "colors")


if __name__ == "__main__":
    main()
