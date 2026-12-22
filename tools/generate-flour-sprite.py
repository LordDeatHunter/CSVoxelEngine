"""Deterministic placeholder sprite of flour (32x32 RGBA): textures/items/flour.png.

An open cloth sack with its rim rolled down and a mound of flour heaped in the mouth, lit from the upper left: a
four-step burlap ramp under a dark outline, a three-step off-white flour ramp, and a tie cord around the neck. Fixed
palette, no blends (the script prints the color count). Recorded in USER_TODO.md; replace with hand-drawn art and delete
this script.
Run: python tools/generate-flour-sprite.py
"""
from pathlib import Path

from PIL import Image

OUT = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "items" / "flour.png"
SIZE = 32

OUTLINE = (78, 56, 34, 255)
CLOTH = [(122, 92, 56, 255), (158, 124, 78, 255), (190, 158, 104, 255), (216, 190, 136, 255)]
FLOUR = [(202, 196, 180, 255), (232, 228, 214, 255), (254, 252, 244, 255)]
CENTER_X = 15.5
# The sack's half width per row, from the rolled rim (row 11) down to the base (row 28)
HALF_WIDTHS = {11: 8, 12: 9, 13: 9, 14: 8, 15: 9, 16: 10, 17: 11, 18: 11.5, 19: 12, 20: 12, 21: 12, 22: 12, 23: 12,
               24: 12, 25: 11.5, 26: 11, 27: 10, 28: 8}
RIM_ROWS = (11, 12, 13)
CORD_ROW = 14
MOUND_HALF_WIDTH, MOUND_TOP = 7.0, 5.0


def weave(x, y):
    """A fixed hash per texel, 0..15, for the cloth's weave and the flour's grain."""
    return (x * 7 + y * 13 + (x * y) % 5 * 3) % 16


def in_sack(x, y):
    return y in HALF_WIDTHS and abs(x - CENTER_X) <= HALF_WIDTHS[y]


def in_mound(x, y):
    if y >= RIM_ROWS[0] or y < MOUND_TOP:
        return False
    return abs(x - CENTER_X) / MOUND_HALF_WIDTH <= ((y - MOUND_TOP + 1) / (RIM_ROWS[0] - MOUND_TOP)) ** 0.6


def main():
    img = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    px = img.load()
    body = {(x, y) for y in range(SIZE) for x in range(SIZE) if in_sack(x, y) or in_mound(x, y)}
    for x, y in body:
        if any((x + ox, y + oy) not in body for ox, oy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
            px[x, y] = OUTLINE
            continue
        side = (x - CENTER_X) / 12.0
        grain = (weave(x, y) - 7.5) * 0.016
        if in_mound(x, y):
            light = 0.6 - 0.5 * side - (y - MOUND_TOP) * 0.03 + grain
            px[x, y] = FLOUR[0 if light < 0.36 else 1 if light < 0.72 else 2]
        elif y == CORD_ROW:
            px[x, y] = OUTLINE if (x % 3) else CLOTH[0]
        else:
            lift = 0.18 if y in RIM_ROWS else 0.0
            light = 0.52 - 0.5 * side - (y - 20) * 0.022 + lift + grain
            px[x, y] = CLOTH[0 if light < 0.26 else 1 if light < 0.5 else 2 if light < 0.76 else 3]
    img.save(OUT)
    print(OUT.name, len({px[x, y] for y in range(SIZE) for x in range(SIZE) if px[x, y][3]}), "colors")


if __name__ == "__main__":
    main()
