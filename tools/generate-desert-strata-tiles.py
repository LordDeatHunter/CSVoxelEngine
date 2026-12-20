"""Placeholder 32x32 tiles for the desert rock formations' extra sandstone strata (USER_TODO.md "Desert strata").

Writes OpenGLTest/assets/textures/blocks/{orange,cream,dark_red}_sandstone.png: fine wavy bedding laminae in five
shades of one hue (no blends), a few single-pixel grains, seamless on both axes. Deterministic.
"""
import math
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


def tile(name, palette, seed):
    rng = random.Random(seed)
    # Laminae: a repeating stack of layer shades over the 32 rows, each 1-4 rows thick
    layers = []
    while len(layers) < SIZE:
        shade = rng.choice([1, 2, 2, 3, 3, 4]) if not layers or rng.random() < 0.8 else 0
        if layers and shade == layers[-1]:
            shade = max(0, shade - 1)
        layers += [shade] * rng.choice([1, 2, 2, 3, 4])
    layers = layers[:SIZE]
    # Two seamless waves bend the laminae, so they read as cross-bedding rather than ruled lines
    a1, a2 = rng.uniform(0.6, 1.1), rng.uniform(0.3, 0.6)
    p1, p2 = rng.uniform(0, math.tau), rng.uniform(0, math.tau)
    img = Image.new("RGB", (SIZE, SIZE))
    px = img.load()
    for x in range(SIZE):
        off = a1 * math.sin(math.tau * x / SIZE + p1) + a2 * math.sin(2 * math.tau * x / SIZE + p2)
        for y in range(SIZE):
            px[x, y] = palette[layers[int(math.floor(y + off)) % SIZE]]
    # Sparse single grains one shade off, never two side by side (no mixels)
    taken = set()
    for _ in range(70):
        x, y = rng.randrange(SIZE), rng.randrange(SIZE)
        if any(((x + dx) % SIZE, (y + dy) % SIZE) in taken for dx in (-1, 0, 1) for dy in (-1, 0, 1)):
            continue
        taken.add((x, y))
        i = palette.index(px[x, y])
        i = min(4, i + 1) if rng.random() < 0.5 else max(0, i - 1)
        px[x, y] = palette[i]
    img.save(OUT / f"{name}.png")


for n, (name, palette) in enumerate(PALETTES.items()):
    tile(name, palette, 9100 + n)
