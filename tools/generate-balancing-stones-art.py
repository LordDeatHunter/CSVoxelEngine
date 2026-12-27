"""The ground, the stones and the dwarf pine of the sky's biome of balancing stones (USER_TODO.md, "Balancing stones").

  blocks/pale_gravel.png           gravel.png's middle tile in pale, cool grays
  blocks/raked_gravel.png, _falling, _across, _rising
                                   the same gravel raked: grooves along the tile's x, down its diagonal, along its y and
                                   up the other diagonal; four across a tile (three on a diagonal, which lie as far apart)
  blocks/weathered_skystone.png    skystone the wind has rubbed smooth: broad soft blotches, faint layers, a little lichen
  blocks/dwarf_pine_log_side.png, _top   the stone pine's bark and rings in gray-brown
  blocks/dwarf_pine_leaves.png, _fringe  the windcedar's sprays in a deep blue-green

Run from anywhere: python -I tools/generate-balancing-stones-art.py
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
from sky_building_kit import BLOCKS, SIZE, Tile, grid, noise, patches, relief, rgb, save  # noqa: E402

XS, YS = grid()
# Darkest first, a narrow range: a calm bed for the stones
GRAVEL = ["636a71", "70787f", "7b8389", "868e93", "90989c", "9ba2a5"]
ROCK = ["56625f", "64716e", "717f7b", "7f8c87", "8e9992", "9da69d"]
LICHEN = ["75826a", "8a9677", "a0aa88"]

SOURCE_GRAVEL = ["3b3944", "44404c", "4c4953", "57555d", "64626a", "6e6c74"]
BARK = {"371912": "332d2b", "4a2115": "463d39", "5d2a18": "5a4f48", "6f341e": "6e6157"}
RINGS = {"371912": "332d2b", "4a2115": "5a4f48", "5d2a18": "86735f", "6f341e": "9c8871", "813e24": "b19d84"}
NEEDLES = {"3a4a45": "263a37", "4d6056": "344c46", "637768": "456156", "7b8f7b": "597868", "98a992": "739080"}


def swapped(name, codes, crop=None):
    image = Image.open(BLOCKS / f"{name}.png").convert("RGBA")
    if crop:
        image = image.crop(crop)
    swap = {rgb(old): rgb(new) for old, new in codes.items()}
    pixels = image.load()
    for y in range(image.height):
        for x in range(image.width):
            if pixels[x, y][3]:
                if pixels[x, y][:3] not in swap:
                    sys.exit(f"{name}.png holds #{'%02x%02x%02x' % pixels[x, y][:3]}, which the palette does not map: was it redrawn?")
                pixels[x, y] = swap[pixels[x, y][:3]] + (255,)
    return image


def raked(gravel_steps, phase):
    """Grooves over the gravel's own grain: a dark furrow, a lit far bank, a rounded ridge."""
    profile = np.array([0, 1, 4, 5, 4, 3, 3, 1])
    tile = Tile(GRAVEL, 3)
    grain = np.where(gravel_steps <= 1, -1, 0) + np.where(gravel_steps >= 5, 1, 0)
    # A tooth of the rake never runs quite true
    waver = (noise(71, 8) > 0.66).astype(int) - (noise(72, 8) > 0.66).astype(int)
    steps = profile[(np.floor(phase).astype(int) + (waver * (noise(73, 4) > 0.6))) % 8]
    tile.put(np.ones((SIZE, SIZE), bool), np.clip(steps + grain, 0, 5), GRAVEL)
    return tile


def weathered():
    tile = Tile(ROCK, 2)
    field = noise(31, 16) + 0.6 * noise(32, 8) + 0.25 * noise(33, 4)
    layers = 0.35 * np.sin((YS + 2.2 * np.sin(XS / SIZE * 2 * np.pi)) / SIZE * 2 * np.pi * 3)
    body = patches(34, [0.12, 0.3, 0.34, 0.24], cell=8, grit=0.12)
    lit = np.clip(np.round(relief(field + layers, 2.4)), -1, 1).astype(int)
    tile.put(np.ones((SIZE, SIZE), bool), 1 + np.clip(body + lit, 0, 4), ROCK)
    # Pits the rain left, each lit on its lower right
    for x, y in [(5, 7), (19, 4), (26, 17), (11, 22), (22, 27), (2, 28)]:
        tile.put((XS == x) & (YS == y), 0, ROCK)
        tile.put((XS == (x + 1) % SIZE) & (YS == y), 1, ROCK)
        tile.put((XS == (x + 1) % SIZE) & (YS == (y + 1) % SIZE), 5, ROCK)
    lichen = (noise(35, 8) + 0.5 * noise(36, 4)) > 1.16
    tile.put(lichen, patches(37, [0.35, 0.45, 0.2], cell=4), LICHEN)
    return tile


def main():
    middle = (SIZE, SIZE, 2 * SIZE, 2 * SIZE)
    pale = swapped("gravel", dict(zip(SOURCE_GRAVEL, GRAVEL)), middle)
    save(pale, BLOCKS, "pale_gravel")
    lookup = {rgb(code): step for step, code in enumerate(GRAVEL)}
    steps = np.array([[lookup[pale.getpixel((x, y))[:3]] for x in range(SIZE)] for y in range(SIZE)])
    diagonal = 3 * 8 / SIZE
    save(raked(steps, YS.astype(float)), BLOCKS, "raked_gravel")
    save(raked(steps, (YS - XS) * diagonal + 8 * SIZE), BLOCKS, "raked_gravel_falling")
    save(raked(steps, XS.astype(float)), BLOCKS, "raked_gravel_across")
    save(raked(steps, (YS + XS) * diagonal), BLOCKS, "raked_gravel_rising")
    save(weathered(), BLOCKS, "weathered_skystone")

    save(swapped("stone_pine_log_side", BARK), BLOCKS, "dwarf_pine_log_side")
    save(swapped("windcedar_leaves", NEEDLES), BLOCKS, "dwarf_pine_leaves")
    save(swapped("windcedar_leaves_fringe", NEEDLES), BLOCKS, "dwarf_pine_leaves_fringe")
    save(swapped("stone_pine_log_top", RINGS), BLOCKS, "dwarf_pine_log_top")


if __name__ == "__main__":
    main()
