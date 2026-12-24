"""Generates pyramid_bricks_cracked.png, the desert pyramid's mineable look-alike brick, from its committed brick art.

Writes OpenGLTest/assets/textures/blocks/pyramid_bricks_cracked.png: pyramid_bricks.png with two hairline cracks in the
dusk shade and the highlights of one brick dropped a step, so it passes for a wall brick unless looked at closely.
Only the five shades already in pyramid_bricks.png; no blends, no single white pixels. Run from the repo root:
  python tools/generate-pyramid-cracked-bricks.py
"""
from pathlib import Path

from PIL import Image

BLOCKS = Path("OpenGLTest/assets/textures/blocks")

PALE = (217, 204, 164, 255)
MID = (206, 194, 154, 255)
SHADE = (193, 180, 140, 255)
DUSK = (176, 158, 114, 255)
MORTAR = (150, 128, 88, 255)

# Two jagged hairlines, one in the top-left brick and one in the bottom middle brick (x, y)
CRACKS = [
    [(4, 3), (5, 4), (5, 5), (6, 6), (7, 7), (7, 8), (8, 9), (9, 10)],
    [(17, 17), (16, 18), (16, 19), (15, 20), (15, 21), (14, 22), (14, 23)],
]
# The top-right brick, whose highlights drop a shade
DIM_BOX = (17, 1, 29, 13)


def main():
    image = Image.open(BLOCKS / "pyramid_bricks.png").convert("RGBA")
    pixels = image.load()
    x0, y0, x1, y1 = DIM_BOX
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            if pixels[x, y] == PALE:
                pixels[x, y] = MID
            elif pixels[x, y] == MID:
                pixels[x, y] = SHADE
    for crack in CRACKS:
        for x, y in crack:
            if pixels[x, y] != MORTAR:
                pixels[x, y] = DUSK
    image.save(BLOCKS / "pyramid_bricks_cracked.png")


if __name__ == "__main__":
    main()
