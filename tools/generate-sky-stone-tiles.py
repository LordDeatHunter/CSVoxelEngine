"""The sky people's dressed skystone (USER_TODO.md, "Sky people's building blocks").

  blocks/cobbled_skystone.png   flat rubble, wider than tall
  blocks/skystone_bricks.png    a tall and a low course twice over, so half a tile (a slab) holds one of each
  blocks/carved_skystone.png    two squared hooks curled into each other, cut into a smooth block
  blocks/skystone_tiles.png     floor pavers in pairs, laid in turns along and across

Run from anywhere: python -I tools/generate-sky-stone-tiles.py
"""
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from sky_building_kit import BLOCKS, SIZE, STONE, Tile, grid, patches, save  # noqa: E402

XS, YS = grid()


def dressed(tile, x0, y0, width, height, seed, base=2):
    """One cut stone, wrapping over the tile's edges: matte patches, a lit top and left edge, a shaded foot."""
    grain = patches(seed, [0.3, 0.45, 0.25], cell=4)
    lx, ly = (XS - x0) % SIZE, (YS - y0) % SIZE
    inside = (lx < width) & (ly < height)
    steps = base - 1 + grain
    steps = np.where(ly == 0, base + 2, steps)
    steps = np.where((lx == 0) & (ly > 0), np.maximum(steps, base + 1), steps)
    steps = np.where((ly == height - 1), base - 1, steps)
    steps = np.where((lx == width - 1) & (ly > 0), np.minimum(steps, base), steps)
    # Worn corners: the lit edge breaks off before it ends
    corner = ((lx == 0) & (ly == 0)) | ((lx == width - 1) & (ly == 0)) | ((lx == width - 1) & (ly == height - 1))
    steps = np.where(corner, base, steps)
    tile.put(inside, steps, STONE)


def cobbled():
    tile = Tile(STONE, 0)
    # Hand-placed centers: rubble in loose courses, no two stones alike
    stones = [(5, 4, 6.2, 4.4), (17, 3, 5.6, 3.6), (28, 6, 5.2, 4.8), (11, 12, 5.8, 4.2), (21, 13, 4.6, 4.4),
              (2, 15, 4.6, 5.0), (30, 17, 4.4, 4.0), (8, 21, 5.4, 4.2), (19, 22, 6.2, 4.4), (29, 26, 5.4, 4.4),
              (3, 28, 4.4, 3.6), (13, 29, 5.0, 3.6), (22, 31, 4.0, 3.0)]
    best = np.full((SIZE, SIZE), 9.0)
    second = np.full((SIZE, SIZE), 9.0)
    owner = np.zeros((SIZE, SIZE), int)
    local = np.zeros((SIZE, SIZE, 2))
    for index, (cx, cy, rx, ry) in enumerate(stones):
        dx = (XS - cx + SIZE / 2) % SIZE - SIZE / 2
        dy = (YS - cy + SIZE / 2) % SIZE - SIZE / 2
        # Between a diamond and a box: flat rubble with blunt corners
        ax, ay = np.abs(dx) / rx, np.abs(dy) / ry
        reach = (ax ** 2.6 + ay ** 2.6) ** (1 / 2.6)
        closer = reach < best
        second = np.where(closer, best, np.minimum(second, reach))
        best = np.where(closer, reach, best)
        owner = np.where(closer, index, owner)
        local[closer] = np.stack([dx / rx, dy / ry], -1)[closer]
    gap = second - best
    body = (gap > 0.3) & (best < 1.12)
    lean = -(0.55 * local[..., 0] + 0.85 * local[..., 1])
    tone = np.array([1, 0, 1, 0, 1, 0, 0, 1, 1, 0, 1, 0, 0])[owner]
    grain = patches(41, [0.35, 0.65], cell=4)
    steps = 1 + tone + grain + (lean > 0.1) + (lean > 0.62) - (lean < -0.5)
    tile.put(body, np.clip(steps, 1, 5), STONE)
    # The joint is deepest under a stone and lighter where it faces up
    deep = ~body & np.roll(body, 1, 0)
    tile.put(~body, 1, STONE)
    tile.put(deep, 0, STONE)
    return tile


def bricks():
    tile = Tile(STONE, 0)
    # Tall course 9 + joint, low course 5 + joint, twice; each row's joints stand clear of the row over it
    rows = [(0, 9, [(3, 17), (21, 13)]), (10, 5, [(12, 11), (24, 19)]),
            (16, 9, [(8, 12), (21, 18)]), (26, 5, [(0, 14), (15, 16)])]
    seed = 60
    for y0, height, stones in rows:
        for x0, width in stones:
            dressed(tile, x0, y0, width, height, seed, base=2 if (seed // 7) % 2 else 3)
            seed += 7
    # A few chips out of the lower edges
    for x, y in [(9, 8), (10, 8), (27, 14), (14, 24), (30, 24), (6, 30), (22, 30)]:
        tile.step[y, x] = 1
    return tile


def carved():
    tile = Tile(STONE, 3)
    tile.put(np.ones((SIZE, SIZE), bool), 2 + patches(91, [0.35, 0.5, 0.15], cell=8, grit=0.25), STONE)
    # The hook on a 16 x 16 lattice of two-texel cells; the other hook is this one turned half round
    path = [(2, 12), (2, 2), (11, 2), (11, 6), (5, 6), (5, 4), (8, 4)]
    cut = np.zeros((16, 16), bool)
    for (ax, ay), (bx, by) in zip(path, path[1:]):
        for x in range(min(ax, bx), max(ax, bx) + 1):
            for y in range(min(ay, by), max(ay, by) + 1):
                cut[y, x] = True
                cut[15 - y, 15 - x] = True
    groove = np.kron(cut, np.ones((2, 2), bool)).astype(bool)
    above, left = np.roll(groove, 1, 0), np.roll(groove, 1, 1)
    below, right = np.roll(groove, -1, 0), np.roll(groove, -1, 1)
    # Cut in: the wall under the upper left lip lies in shadow, the far wall catches the light
    tile.put(groove, 1, STONE)
    tile.put(groove & (~above | ~left), 0, STONE)
    tile.put(~groove & (above | left), 5, STONE)
    tile.put(~groove & (below | right) & ~(above | left), 2, STONE)
    # The block's own edge, a fine bevel
    tile.put(YS == 0, 4, STONE)
    tile.put(XS == 0, 4, STONE)
    tile.put(YS == SIZE - 1, 1, STONE)
    tile.put(XS == SIZE - 1, 1, STONE)
    return tile


def pavers():
    tile = Tile(STONE, 1)
    seed = 130
    for qx in range(2):
        for qy in range(2):
            for half in range(2):
                along = (qx + qy) % 2 == 0
                x0, y0 = qx * 16 + (0 if along else half * 8), qy * 16 + (half * 8 if along else 0)
                width, height = (15, 7) if along else (7, 15)
                dressed(tile, x0, y0, width, height, seed, base=3)
                seed += 11
    # Walked smooth: the lit edges are quieter than a wall brick's
    tile.nudge((tile.step == 5), -1)
    return tile


def main():
    save(cobbled(), BLOCKS, "cobbled_skystone")
    save(bricks(), BLOCKS, "skystone_bricks")
    save(carved(), BLOCKS, "carved_skystone")
    save(pavers(), BLOCKS, "skystone_tiles")


if __name__ == "__main__":
    main()
