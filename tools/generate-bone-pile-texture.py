"""Placeholder bone pile tile: blocks/bone_pile.png (32x32, opaque).

The pebble renderer cuts its chips from this tile, so it only needs to read as old bone: an ivory field with a darker
grain and a few worn pits, 4 colors. Deterministic. Run from the repo root: python tools/generate-bone-pile-texture.py.
Replace with hand-drawn art, then delete this script (USER_TODO.md).
"""
import random
from PIL import Image

SIZE = 32
IVORY = (226, 218, 194, 255)
LIGHT = (240, 234, 214, 255)
GRAIN = (198, 188, 160, 255)
PIT = (158, 146, 118, 255)

rng = random.Random(0x5D1D)
img = Image.new("RGBA", (SIZE, SIZE), IVORY)
# Lengthwise grain: short horizontal runs
for _ in range(70):
    x, y = rng.randrange(SIZE), rng.randrange(SIZE)
    for dx in range(rng.randint(2, 6)):
        img.putpixel(((x + dx) % SIZE, y), GRAIN)
# Highlights
for _ in range(40):
    img.putpixel((rng.randrange(SIZE), rng.randrange(SIZE)), LIGHT)
# Worn pits
for _ in range(10):
    img.putpixel((rng.randrange(SIZE), rng.randrange(SIZE)), PIT)

img.save("OpenGLTest/assets/textures/blocks/bone_pile.png")
print(f"bone_pile.png: {len(set(img.get_flattened_data()))} colors")
