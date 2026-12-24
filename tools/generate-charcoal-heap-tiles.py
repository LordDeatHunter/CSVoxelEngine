"""Placeholder tiles of the charcoal heap (a log charred under a covered pile): its side and its end.

Writes OpenGLTest/assets/textures/blocks/charcoal_heap_side.png and charcoal_heap_top.png (32x32, opaque, tileable on
both axes). The side is split wood gone black: vertical grain broken by the blocky cross checks charcoal cracks into,
a few silver-sheened edges. The end shows the rings, cracked from the heart out. One small fixed palette of seven
charcoal shades, separated ramps, no blends. Recorded in USER_TODO.md: never re-run it over hand-edited tiles.
"""
import math
import os
import random
import sys

from PIL import Image

ROOT = os.path.join(os.path.dirname(__file__), "..", "OpenGLTest", "assets", "textures", "blocks")

# Charcoal: blue-black to a dull silver sheen, seven separated shades
PAL = [
    (18, 17, 20),    # 0 crack
    (29, 28, 32),    # 1 deep
    (40, 38, 43),    # 2 shadow
    (52, 49, 55),    # 3 body
    (66, 62, 68),    # 4 body light
    (86, 82, 89),    # 5 sheen
    (116, 112, 120), # 6 sheen high (sparse)
]


def side():
    rng = random.Random(41)
    img = Image.new("RGB", (32, 32))
    px = img.load()
    # Grain: vertical strips of body shades, each strip a column band two or three wide
    bands = []
    x = 0
    while x < 32:
        w = rng.choice([2, 3, 3, 4])
        bands.append((x, min(32, x + w), rng.choice([2, 3, 3, 4])))
        x += w
    for x0, x1, shade in bands:
        for x in range(x0, x1):
            for y in range(32):
                px[x, y] = PAL[shade]
        # A dark grain line at the band's left edge
        for y in range(32):
            px[x0, y] = PAL[2 if shade > 2 else 1]
    # Cross checks: horizontal cracks every 5-7 rows, staggered per band, the cubes charcoal breaks into
    for x0, x1, _ in bands:
        y = rng.randrange(0, 6)
        while y < 32:
            for x in range(x0, x1):
                px[x, y % 32] = PAL[0]
            # The top edge of the block under the crack catches the light
            for x in range(x0 + 1, x1):
                if rng.random() < 0.55:
                    px[x, (y + 1) % 32] = PAL[5]
            y += rng.choice([5, 6, 6, 7])
    # A few deep vertical splits
    for _ in range(3):
        x = rng.randrange(32)
        y0 = rng.randrange(32)
        for d in range(rng.randrange(5, 11)):
            px[x, (y0 + d) % 32] = PAL[0]
    # Sparse sheen highs on lit edges
    for _ in range(7):
        x, y = rng.randrange(32), rng.randrange(32)
        if px[x, y] == PAL[5]:
            px[x, y] = PAL[6]
    return img


def top():
    rng = random.Random(17)
    img = Image.new("RGB", (32, 32))
    px = img.load()
    cx, cy = 15.5, 15.5
    for y in range(32):
        for x in range(32):
            r = ((x - cx) ** 2 + (y - cy) ** 2) ** 0.5
            ring = int(r) % 4
            shade = [3, 4, 3, 2][ring]
            if r > 15:
                shade = 1  # the charred bark rim
            px[x, y] = PAL[shade]
    # Radial cracks from the heart out
    for angle_i in range(7):
        a = angle_i * 0.9 + rng.random() * 0.4
        for step in range(2, 15):
            x = int(round(cx + math.cos(a) * step))
            y = int(round(cy + math.sin(a) * step))
            if 0 <= x < 32 and 0 <= y < 32:
                px[x, y] = PAL[0]
    # The heart and a sheen on a ring
    for (x, y) in [(15, 15), (16, 15), (15, 16), (16, 16)]:
        px[x, y] = PAL[1]
    for _ in range(9):
        x, y = rng.randrange(4, 28), rng.randrange(4, 28)
        if px[x, y] == PAL[4]:
            px[x, y] = PAL[5]
    return img


def main():
    out = {"charcoal_heap_side.png": side(), "charcoal_heap_top.png": top()}
    for name, img in out.items():
        img.save(os.path.join(ROOT, name))
    if len(sys.argv) > 1:
        sheet = Image.new("RGB", (32 * 2 * 8 + 8, 32 * 8))
        for i, img in enumerate(out.values()):
            sheet.paste(img.resize((256, 256), Image.NEAREST), (i * 264, 0))
        sheet.save(sys.argv[1])


if __name__ == "__main__":
    main()
