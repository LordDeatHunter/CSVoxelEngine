"""Generates particles/lava_bubble.png, the skin of the bubbles that swell out of lava (LavaBubbleRenderer).

The sheet is a grid of 64x64 cells: one row per variant and three columns, the same skin in the shade of the dome's
dark flank, its middle and its lit side. A cell is the skin seen flattened from above: its center is the crown, and a
texel's distance from it is the way along the skin, at the world's 32 texels a block, so a small bubble shows only the
middle. The colors are the lava's display palette (tools/generate-lava-texture.py), as the game shows them.

The alpha is not opacity but when the texel tears away as the bubble bursts: 1 first, 255 last. Veins near the crown go
first, whole plates follow, the collar at the foot goes last.

    python tools/generate-lava-bubble-texture.py [--preview PATH]
"""
import argparse
import math
from pathlib import Path
from random import Random

import numpy as np
from PIL import Image

CELL = 64
VARIANTS = 4
OUT = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "particles" / "lava_bubble.png"


def rgb(color):
    return tuple(int(color[i:i + 2], 16) for i in (1, 3, 5))


# The lava's own palette: the melt runs up the first four, the crust uses the last four
PALETTE = np.array([rgb(c) for c in ("#9d3320", "#c75624", "#f98a14", "#ffc928",
                                     "#241f28", "#37303a", "#4c3d42", "#605050")], dtype=np.uint8)
EMBER, DARK, BRIGHT, YELLOW, ROCK_CORE, ROCK_BODY, ROCK_LIT, ROCK_EDGE = range(8)
# What each color turns into on the dark flank and on the lit side
DIM = np.array([EMBER, EMBER, DARK, BRIGHT, ROCK_CORE, ROCK_CORE, ROCK_BODY, ROCK_LIT])
LIT = np.array([DARK, BRIGHT, BRIGHT, YELLOW, ROCK_BODY, ROCK_LIT, ROCK_EDGE, ROCK_EDGE])


def skin(seed):
    """One variant: its palette indices and its tear ranks."""
    random = Random(seed)
    ys, xs = np.mgrid[0:CELL, 0:CELL]
    x, y = xs + 0.5 - CELL / 2, ys + 0.5 - CELL / 2
    # Bent borders, as the lava's plates have
    wx = x + 1.2 * np.sin(y * 0.55 + random.uniform(0, 6)) + 0.6 * np.sin(x * 0.9 + random.uniform(0, 6))
    wy = y + 1.2 * np.sin(x * 0.5 + random.uniform(0, 6)) + 0.6 * np.sin(y * 0.85 + random.uniform(0, 6))
    seeds = []
    while len(seeds) < 58:
        point = (random.uniform(-34, 34), random.uniform(-34, 34))
        if all(math.dist(point, other) > 6.2 for other in seeds) or random.random() < 0.02:
            seeds.append(point)
    distance = np.stack([np.hypot(wx - sx, wy - sy) for sx, sy in seeds])
    order = np.argsort(distance, axis=0)
    plate = order[0]
    near = np.take_along_axis(distance, order[:1], axis=0)[0]
    border = np.take_along_axis(distance, order[1:2], axis=0)[0] - near
    kinds = np.array([random.choices((BRIGHT, DARK, ROCK_BODY), (0.24, 0.42, 0.34))[0] for _ in seeds])
    picture = kinds[plate].copy()
    rock = picture == ROCK_BODY
    # A cooler heart in the melt plates, a lit upper left edge and a dark lower right one on the crust
    picture[~rock & (near < 1.7)] -= 1
    away_x = wx - np.array([s[0] for s in seeds])[plate]
    away_y = wy - np.array([s[1] for s in seeds])[plate]
    side = away_x + away_y
    picture[rock & (side < -2.0)] = ROCK_LIT
    picture[rock & (side < -3.6)] = ROCK_EDGE
    picture[rock & (side > 2.6)] = ROCK_CORE
    # Veins: one crisp pixel, wider where three plates meet
    vein = (plate != np.roll(plate, -1, axis=1)) | (plate != np.roll(plate, -1, axis=0))
    third = np.take_along_axis(distance, order[2:3], axis=0)[0] - near
    vein |= (third < 1.5)
    banks_rock = rock & (kinds[order[1]] == ROCK_BODY)
    picture[vein] = np.where(banks_rock[vein], BRIGHT, YELLOW)

    ranks = np.array([random.random() for _ in seeds])
    out = np.clip(np.hypot(x, y) / 24.0, 0.0, 1.0)
    tear = 0.62 * out + 0.38 * ranks[plate]
    tear[vein] -= 0.16
    return picture, np.clip(np.round(1 + 254 * tear), 1, 255).astype(np.uint8)


def sheet():
    image = np.zeros((CELL * VARIANTS, CELL * 3, 4), dtype=np.uint8)
    for row in range(VARIANTS):
        picture, tear = skin(4100 + row)
        for column, shades in enumerate((DIM[picture], picture, LIT[picture])):
            cell = image[row * CELL:(row + 1) * CELL, column * CELL:(column + 1) * CELL]
            cell[..., :3] = PALETTE[shades]
            cell[..., 3] = tear
    return image


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--preview", help="also write the sheet enlarged and opaque to this path")
    args = parser.parse_args()
    image = sheet()
    Image.fromarray(image, "RGBA").save(OUT)
    if args.preview:
        Image.fromarray(image[..., :3], "RGB").resize((CELL * 3 * 4, CELL * VARIANTS * 4), Image.NEAREST).save(args.preview)


if __name__ == "__main__":
    main()
