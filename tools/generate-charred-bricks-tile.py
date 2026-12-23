"""Placeholder art: blocks/charred_bricks.png, the volcano dungeon's masonry (USER_TODO.md "Charred bricks").

Remaps the tower bricks' value pattern (so the courses stay seamless) onto the charred stone's own dark ramp and
lays a few ember-red pixels along the mortar. Run from the repo root: python tools/generate-charred-bricks-tile.py
"""
from PIL import Image

SRC = "OpenGLTest/assets/textures/blocks/tower_bricks.png"
DST = "OpenGLTest/assets/textures/blocks/charred_bricks.png"
# Dark to light: the charred stone's grays, one per step of the source's five
RAMP = [(28, 27, 29), (38, 36, 39), (52, 49, 53), (65, 62, 66), (80, 76, 80)]
EMBER = [(74, 54, 50), (100, 59, 48)]

bricks = Image.open(SRC).convert("RGB")
w, h = bricks.size
shades = sorted({sum(bricks.getpixel((x, y))) for y in range(h) for x in range(w)})
out = Image.new("RGBA", (w, h))
for y in range(h):
    for x in range(w):
        step = shades.index(sum(bricks.getpixel((x, y)))) * (len(RAMP) - 1) // max(1, len(shades) - 1)
        color = RAMP[step]
        # Embers only in the mortar (the darkest step), a fixed sparse scatter
        if step == 0 and (x * 13 + y * 29) % 23 == 0:
            color = EMBER[(x + y) % 2]
        out.putpixel((x, y), color + (255,))
out.save(DST)
