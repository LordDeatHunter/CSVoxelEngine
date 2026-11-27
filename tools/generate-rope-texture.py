"""Placeholder rope tile: blocks/rope.png (32x32, cutout).

A hanging hemp rope: a 4 px wide twisted strand down the middle of the tile, tiling vertically (the twist
repeats every 8 px), in a 4-color palette. Deterministic. Run from the repo root:
python tools/generate-rope-texture.py. Replace with hand-drawn art, then delete this script (USER_TODO.md).
"""
from PIL import Image

SIZE = 32
LIGHT = (214, 184, 122, 255)
MID = (176, 142, 84, 255)
DARK = (128, 98, 54, 255)
SHADE = (88, 64, 34, 255)

img = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
# One 8 px twist: each row is the strand's four texels, the lay running down to the right
TWIST = [
    (DARK, LIGHT, MID, SHADE),
    (DARK, LIGHT, LIGHT, SHADE),
    (SHADE, MID, LIGHT, DARK),
    (SHADE, DARK, LIGHT, MID),
    (DARK, SHADE, MID, LIGHT),
    (MID, DARK, SHADE, LIGHT),
    (LIGHT, MID, DARK, SHADE),
    (LIGHT, LIGHT, DARK, SHADE),
]
for y in range(SIZE):
    for i, color in enumerate(TWIST[y % len(TWIST)]):
        img.putpixel((SIZE // 2 - 2 + i, y), color)

img.save("OpenGLTest/assets/textures/blocks/rope.png")
colors = {p for p in img.getdata() if p[3] > 0}
print(f"rope.png: {len(colors)} colors")
