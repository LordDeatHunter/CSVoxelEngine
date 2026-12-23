"""Placeholder 32x32 tiles for the desert rock formations' extra sandstone strata (USER_TODO.md "Desert strata").

Writes OpenGLTest/assets/textures/blocks/{orange,cream,dark_red}_sandstone.png: wavy sediment beds in five
shades of one hue (no blends), short mineral streaks, seamless on both axes. Deterministic.
"""
import random
from pathlib import Path

from PIL import Image

OUT = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "blocks"
SIZE = 32

PALETTES = {
    # dark -> light, one ramp each
    "orange_sandstone": [(156, 76, 46), (184, 96, 58), (206, 116, 72), (224, 140, 94), (238, 166, 120)],
    "cream_sandstone": [(196, 160, 128), (216, 184, 152), (232, 206, 176), (243, 224, 200), (251, 239, 220)],
    "dark_red_sandstone": [(86, 34, 26), (108, 44, 32), (128, 56, 40), (148, 70, 48), (166, 86, 60)],
}


# Heights at four-pixel intervals around the tile. Independent contours let beds
# thicken, pinch out and cut into one another without a common vertical seam.
BEDS = {
    "cream_sandstone": [
        (2, [0, 1, 1, 0, -1, -2, -2, -1]),
        (3, [4, 4, 3, 2, 1, 1, 2, 3]),
        (2, [9, 9, 8, 6, 5, 5, 6, 8]),
        (1, [11, 10, 10, 9, 9, 10, 12, 12]),
        (2, [13, 12, 11, 11, 12, 14, 15, 14]),
        (3, [17, 16, 16, 17, 19, 19, 19, 18]),
        (4, [19, 18, 18, 19, 21, 22, 21, 20]),
        (3, [22, 21, 22, 23, 24, 24, 23, 22]),
        (2, [27, 27, 26, 26, 26, 25, 24, 25]),
        (1, [30, 31, 31, 30, 29, 28, 27, 28]),
    ],
    "orange_sandstone": [
        (2, [0, -2, -3, -2, 0, 1, 1, 1]),
        (3, [4, 2, 1, 1, 2, 4, 6, 6]),
        (2, [7, 5, 5, 6, 8, 9, 9, 8]),
        (1, [9, 8, 8, 10, 11, 11, 10, 10]),
        (2, [13, 12, 13, 14, 14, 13, 12, 12]),
        (3, [18, 18, 19, 19, 18, 17, 15, 16]),
        (2, [21, 22, 22, 21, 20, 18, 17, 19]),
        (1, [26, 25, 24, 24, 23, 23, 24, 25]),
        (2, [28, 26, 26, 27, 28, 29, 30, 30]),
    ],
    "dark_red_sandstone": [
        (2, [0, 1, 3, 4, 3, 1, 0, 0]),
        (1, [5, 6, 7, 7, 6, 5, 4, 4]),
        (2, [7, 8, 9, 10, 9, 7, 6, 6]),
        (3, [10, 12, 14, 14, 13, 12, 10, 10]),
        (2, [16, 17, 17, 16, 15, 14, 14, 15]),
        (1, [19, 19, 18, 18, 18, 19, 20, 20]),
        (2, [21, 21, 21, 21, 22, 24, 25, 23]),
        (3, [24, 25, 26, 28, 29, 29, 28, 26]),
        (2, [28, 29, 31, 32, 31, 30, 29, 28]),
    ],
}


def tile(name, palette, seed):
    rng = random.Random(seed)
    img = Image.new("RGB", (SIZE, SIZE))
    beds = BEDS[name]
    for x in range(SIZE):
        i, step = divmod(x, 4)
        heights = [round(h[i] + (h[(i + 1) % 8] - h[i]) * step / 4) for _, h in beds]
        for j, (shade, _) in enumerate(beds):
            top = heights[j]
            bottom = heights[j + 1] if j + 1 < len(beds) else heights[0] + SIZE
            for y in range(top, bottom):
                # Thin broken mineral seams inside the broad bands.
                lens = (x + j * 13 + seed) % 32
                c = shade
                if y == top and shade in (1, 3) and lens < 10:
                    c += 1 if shade == 3 else -1
                elif y == bottom - 1 and 15 <= lens < 23 and bottom - top >= 3:
                    c = shade - 1 if shade > 1 else 2
                img.putpixel((x, y % SIZE), palette[c])
    # Flecks of coarser sediment collect in short horizontal runs.
    for _ in range(36):
        x, y = rng.randrange(SIZE), rng.randrange(SIZE)
        base = palette.index(img.getpixel((x, y)))
        c = max(0, min(4, base + rng.choice((-1, 1))))
        for u in range(rng.choice((1, 2, 2, 3, 4))):
            point = ((x + u) % SIZE, y)
            if img.getpixel(point) != palette[base]:
                break
            img.putpixel(point, palette[c])
    img.save(OUT / f"{name}.png")


for n, (name, palette) in enumerate(PALETTES.items()):
    tile(name, palette, 9100 + n)
