"""Deterministic placeholder sprite of the scythe (32x32 RGBA, items/scythe.png).

A long wooden snath running from the bottom left to the top right, with a curved flint
blade sweeping left from its head, in a small fixed palette (a 3-step wood ramp, a
3-step flint ramp and a dark outline). Recorded in USER_TODO.md; replace with
hand-drawn art and delete this script.
Run: python tools/generate-scythe-sprite.py
"""
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "items"

OUTLINE = (30, 24, 20, 255)
WOOD = [(92, 60, 34, 255), (138, 94, 52, 255), (180, 132, 78, 255)]
FLINT = [(62, 66, 74, 255), (112, 118, 128, 255), (176, 182, 192, 255)]


def main():
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    px = img.load()

    # The snath: a two-pixel diagonal from (4, 29) up to (25, 6), lit on its upper edge
    for i in range(22):
        x, y = 4 + i, 29 - i
        px[x, y] = WOOD[1]
        px[x + 1, y] = WOOD[2]
        px[x, y + 1] = WOOD[0]
    # A grip peg halfway up
    for x, y in [(12, 20), (11, 19), (10, 18)]:
        px[x, y] = WOOD[0]

    # The blade: a crescent hanging from the snath's head, curving down and to the left
    for x in range(6, 27):
        t = (26 - x) / 20.0
        top = 4 + int(round(7 * t * t))
        depth = 3 if x > 9 else 2
        for d in range(depth):
            y = top + d
            px[x, y] = FLINT[2] if d == 0 else FLINT[1] if d == 1 else FLINT[0]
        px[x, top + depth] = OUTLINE
        if top - 1 >= 0:
            px[x, top - 1] = OUTLINE

    # Outline the snath where it shows against empty texels
    src = img.copy().load()
    for y in range(32):
        for x in range(32):
            if src[x, y][3] or not any(
                0 <= x + dx < 32 and 0 <= y + dy < 32 and src[x + dx, y + dy] in WOOD
                for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))
            ):
                continue
            px[x, y] = OUTLINE

    colors = {px[x, y] for y in range(32) for x in range(32) if px[x, y][3]}
    print(f"scythe.png: {len(colors)} colors")
    img.save(ROOT / "scythe.png")


if __name__ == "__main__":
    main()
