"""Cuts the sparse leaf-fringe tiles the bushy canopies wear (`<tile>_fringe.png`).

A leaf block with a `fringe` tile grows an X of crossed fins out of every outward face
(LeafFringe), reaching past the cell's edges, so the canopy's outline breaks up
into loose leaf clumps instead of a cube's straight edges. That quad needs a sparse tile: this
script keeps the source tile's own texels only inside a set of jagged round clumps scattered
over the tile, wrapped at the borders so the tile still repeats seamlessly. Each tinted species
cuts its gray `_textureless` tile (the fringe takes the same climate tint as the leaves); the
clump layout is seeded by the species, so neighboring species do not share one pattern, and a
re-run writes the same files.

Run: python -I tools/generate-leaf-fringe-textures.py
"""
import math
import random
from pathlib import Path

from PIL import Image

# source tile -> fringe tile
TILES = {
    "oak_leaves_textureless": "oak_leaves_fringe_textureless",
    "spruce_leaves_textureless": "spruce_leaves_fringe_textureless",
    "baobab_leaves_textureless": "baobab_leaves_fringe_textureless",
    "stone_pine_leaves_textureless": "stone_pine_leaves_fringe_textureless",
    "mahogany_leaves_textureless": "mahogany_leaves_fringe_textureless",
    "rubber_tree_leaves_textureless": "rubber_tree_leaves_fringe_textureless",
    "sky_oak_leaves": "sky_oak_leaves_fringe",
}
CLUMPS = 26
RADIUS = (2.2, 3.6)
BLOCKS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "blocks"


def mask_for(seed, size):
    rng = random.Random(seed)
    keep = [[False] * size for _ in range(size)]
    for _ in range(CLUMPS):
        cx, cy = rng.uniform(0, size), rng.uniform(0, size)
        r = rng.uniform(*RADIUS)
        # Jagged rim: each clump's radius wobbles with the angle
        lobes = [rng.uniform(0.75, 1.15) for _ in range(6)]
        reach = int(math.ceil(r * 1.2))
        for dy in range(-reach, reach + 1):
            for dx in range(-reach, reach + 1):
                angle = (math.atan2(dy, dx) + math.pi) / (2 * math.pi) * len(lobes)
                i = int(angle) % len(lobes)
                t = angle - int(angle)
                wobble = lobes[i] * (1 - t) + lobes[(i + 1) % len(lobes)] * t
                if math.hypot(dx, dy) <= r * wobble:
                    keep[int(cy + dy) % size][int(cx + dx) % size] = True
    return keep


def cut(source, target):
    src = Image.open(BLOCKS / f"{source}.png").convert("RGBA")
    w, h = src.size
    keep = mask_for(target, w)
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    for y in range(h):
        for x in range(w):
            p = src.getpixel((x, y))
            if keep[y][x] and p[3] > 0:
                out.putpixel((x, y), p)
    out.save(BLOCKS / f"{target}.png")
    covered = sum(1 for y in range(h) for x in range(w) if out.getpixel((x, y))[3] > 0)
    print(f"{target}.png: {covered * 100 // (w * h)}% covered")


for source, target in TILES.items():
    cut(source, target)
