"""The underground jungle's ground, plants and its duskfig wood (USER_TODO.md, "Underground jungle").

  blocks/duskfig_log_side.png, _log_top   dark blue-green bark in twisting ridges; a pale ring round a dusky heart
  blocks/hollow_duskfig_log_inner.png     the face of a log split on a stump
  blocks/duskfig_leaves.png, _fringe      broad dark leaves, and the loose clumps in front of them
  blocks/duskfig_planks.png               narrow boards of the dusky heart
  blocks/duskfig_door_bottom.png, _top    a door of three boards, a round window in its upper half
  blocks/duskfig_trapdoor.png             a braced hatch
  blocks/deep_moss.png                    the moss of a floor that never sees the sun
  blocks/giant_leaf.png, _blade           a clump of broad arching leaves, and one leaf lying flat
  blocks/hanging_root.png                 thin roots hanging from the roof (repeats downward)
  blocks/lampbell.png                     a drooping flower with a lit throat
  blocks/lumen_cluster.png                glowing pods hanging from the roof
  blocks_emissive/lampbell.png, lumen_cluster   what of those two glows
  blocks/tar.png                          black tar: slow folds with a dull violet sheen
  particles/tar_bubble.png                a bubble in it: it swells, thins and pops into a ring of flecks
  items/duskfig.png                       the fig that plants a duskfig

Run from anywhere: python -I tools/generate-under-jungle-art.py
"""
import math
import random
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from PIL import Image

from arcana_fx_kit import D, K, L, M, blank, clean, dashes, disc, ease_out, ring  # noqa: E402
from arcana_fx_kit import grid as fx_grid  # noqa: E402
from sky_building_kit import BLOCKS, EMISSIVE, ITEMS, SIZE, Tile, grid, noise, patches, rank, relief, save  # noqa: E402

XS, YS = grid()
ALL = np.ones((SIZE, SIZE), bool)

# Darkest first; shadows lean blue, lights lean green
BARK = ["182226", "223034", "2e4043", "3d5252", "506762", "687f74"]
WOOD = ["1b2b30", "263b3f", "334d4f", "42605e", "55766f", "6c8d81"]
SAPWOOD = ["6b7c6a", "87967d", "a3ae91"]
LEAVES = ["12282d", "1a3a3e", "244f4f", "326660", "468072"]
MOSS = ["17332f", "1f443c", "2a574a", "386c59", "4d856b"]
LEAF = ["16343a", "1f4a4c", "2a625c", "3a7c6c", "55987d", "79b38f"]
ROOT = ["2a2622", "3d3830", "544c3f", "6d6351", "877c66"]
STEM = ["1c4038", "2b5a4a", "3f765c"]
BELL = ["4b3a72", "6a539c", "8d74c4", "b49ee0", "dccff2"]
THROAT = ["e8c98a", "f7e6b4"]
GLOW = ["1d6f6c", "2f9a8d", "55c4aa", "93e6c8", "d3fae6"]
FIG = ["231c33", "33294b", "473a66", "5f5084", "8274a6"]
TAR = ["0d0b0f", "151218", "1e1a22", "29232d", "39313c", "50465a"]
IRON = ["23282d", "3a4249", "56616a", "7b8890"]


def streaks(seed, shares, sway=1.5):
    """Long uneven streaks up the tile that lean one way and back."""
    field = noise(seed, 2, 16) + 0.5 * noise(seed + 1, 1, 8) + 0.12 * np.random.default_rng(seed).random((SIZE, SIZE))
    shift = np.round(np.sin(YS / SIZE * 2 * math.pi) * sway).astype(int)
    field = rank(field[YS, (XS + shift) % SIZE])
    steps, edge = np.zeros((SIZE, SIZE), int), 0.0
    for share in shares[:-1]:
        edge += share
        steps += field > edge
    return steps


def log_side():
    tile = Tile(BARK, 2)
    tile.put(ALL, 1 + streaks(5, [0.3, 0.45, 0.25]), BARK)
    # Ridges that twist up the trunk, each lit on its left and dark behind it, some running out halfway
    for index, (x0, start, length, sway) in enumerate(
            [(2, 0, 32, 2.4), (8, 20, 25, 1.8), (13, 0, 32, 2.8), (19, 6, 22, 2.0), (25, 0, 32, 2.2), (29, 14, 17, 1.4)]):
        for i in range(length):
            y = (start + i) % SIZE
            x = int(round(x0 + math.sin((y / SIZE + index * 0.19) * 2 * math.pi) * sway)) % SIZE
            thin = length < SIZE and (i < 3 or i > length - 4)
            tile.step[y, x] = 4 if not thin else 3
            tile.step[y, (x + 1) % SIZE] = 3
            tile.step[y, (x + 2) % SIZE] = 0 if not thin else 1
            if (y * 5 + index * 7) % 9 == 0:
                tile.step[y, x] = 5
    # Moss caught in the furrows
    moss = patches(31, [0.9, 0.1], cell=4) == 1
    tile.put(moss & (tile.step <= 2), 1 + patches(33, [0.5, 0.5], cell=2), MOSS)
    return tile


def log_top():
    tile = Tile(WOOD, 2)
    reach = (np.abs(XS - 15.5) ** 3.4 + np.abs(YS - 15.5) ** 3.4) ** (1 / 3.4)
    rings = reach + 1.1 * (noise(9, 8) - 0.5)
    ring = (rings * 0.55).astype(int)
    tile.put(ALL, np.where(ring % 2 == 0, 2, 3) + (rings < 2.4), WOOD)
    tile.nudge(patches(17, [0.86, 0.14], cell=2) == 1, 1)
    tile.put((rings >= 10.6) & (rings < 14.2), 1, SAPWOOD)
    tile.put((rings >= 10.6) & (rings < 11.5), 0, SAPWOOD)
    tile.put((rings >= 12.4) & (rings < 13.2), 2, SAPWOOD)
    tile.put(reach >= 14.2, 2 + patches(19, [0.5, 0.5], cell=2), BARK)
    tile.put((reach >= 14.2) & ((XS == 0) | (YS == 0) | (XS == 31) | (YS == 31)), 1, BARK)
    for x, y in [(15, 9), (15, 8), (14, 7), (22, 17), (23, 17), (24, 18), (10, 20), (9, 21)]:
        tile.put((XS == x) & (YS == y), 0, WOOD)
    return tile


def log_inner():
    tile = Tile(WOOD, 3)
    tile.put(ALL, 2 + streaks(23, [0.35, 0.45, 0.2], 0.8), WOOD)
    for x0, step in [(0, 0), (31, 0), (1, 1), (30, 1)]:
        tile.put(XS == x0, step, SAPWOOD)
    return tile


def blade(tile, x0, y0, x1, y1, width, tone, ramp):
    """A broad leaf from its stalk (x0, y0) to its tip: lit above its rib, dark below it, the rib pale."""
    dx, dy = x1 - x0, y1 - y0
    length = math.hypot(dx, dy)
    t = ((XS - x0) * dx + (YS - y0) * dy) / (length * length)
    off = ((XS - x0) * dy - (YS - y0) * dx) / length
    half = width * np.sin(np.clip(t, 0, 1) ** 0.75 * math.pi) ** 0.8
    inside = (t > 0) & (t < 1) & (np.abs(off) <= half)
    above = off * (1 if dx >= 0 else -1) > 0
    steps = tone + np.where(above, 1, 0) - (np.abs(off) > half - 1.0) * 1
    veins = (np.abs((t * length + np.abs(off) * 0.8) % 4 - 2) < 0.5) & (np.abs(off) > 0.8)
    tile.put(inside, np.maximum(steps - veins, 0), ramp)
    tile.put(inside & (np.abs(off) < 0.5), tone + 2, ramp)


def leaves():
    """Overlapping broad leaves, the front ones lighter, with holes to the dark between them."""
    tile = Tile(LEAVES, 0)
    tile.clear(rank(noise(76, 8) + 0.5 * noise(78, 4)) < 0.3)
    rng = random.Random(71)
    for layer in range(3):
        for _ in range(15):
            cx, cy = rng.uniform(0, SIZE), rng.uniform(0, SIZE)
            angle = rng.uniform(0.15, 0.85) * math.pi
            reach = rng.uniform(4.2, 5.8)
            for ox in (-SIZE, 0, SIZE):
                for oy in (-SIZE, 0, SIZE):
                    x0, y0 = cx + ox, cy + oy
                    if -9 < x0 < SIZE + 9 and -9 < y0 < SIZE + 9:
                        blade(tile, x0, y0, x0 + math.cos(angle) * reach * 1.5, y0 + math.sin(angle) * reach * 1.5, 2.6, layer, LEAVES)
    return tile


def fringe(tile):
    rng = random.Random(77)
    keep = np.zeros((SIZE, SIZE), bool)
    for _ in range(24):
        cx, cy, r = rng.uniform(0, SIZE), rng.uniform(0, SIZE), rng.uniform(2.0, 3.6)
        dx = (XS - cx + SIZE / 2) % SIZE - SIZE / 2
        dy = (YS - cy + SIZE / 2) % SIZE - SIZE / 2
        keep |= np.hypot(dx, dy) <= r * (1 + 0.25 * np.sin(np.arctan2(dy, dx) * 3 + cx))
    tile.clear(~keep)
    return tile


def boards(tile, vertical, edges, seed, ramp=WOOD):
    """Boards between the given edges, each its own cut: lit along one edge, dark at the seam."""
    across = XS if vertical else YS
    for index, (a, b) in enumerate(zip(edges, edges[1:])):
        cell = (2, 16) if vertical else (16, 2)
        field = rank(noise(seed + index, *cell) + 0.5 * noise(seed + 20 + index, *(cell[0] // 2 or 1, cell[1] // 2 or 1))
                     + 0.12 * np.random.default_rng(seed + index).random((SIZE, SIZE)))
        steps = 2 + (field > 0.34) + (field > 0.86) - (field < 0.08) + (index % 2 == 0) * (field > 0.62)
        steps = np.where(across == a, np.minimum(steps + 1, 5), steps)
        steps = np.where(across == b - 2, np.maximum(steps - 1, 1), steps)
        steps = np.where(across == b - 1, 0, steps)
        tile.put((across >= a) & (across < b), steps, ramp)


def planks():
    tile = Tile(WOOD, 2)
    edges = [0, 6, 11, 16, 22, 27, 32]
    boards(tile, False, edges, 40)
    for (a, b), joint in zip(zip(edges, edges[1:]), [7, 23, 14, 29, 3, 19]):
        tile.put((XS == joint) & (YS >= a) & (YS < b), 0, WOOD)
        tile.put((XS == (joint + 1) % SIZE) & (YS >= a) & (YS < b - 1), 4, WOOD)
        for peg in (3, 29):
            tile.put((XS == (joint + peg) % SIZE) & (YS == a + 2), 0, WOOD)
    return tile


def strap(tile, y):
    for d, step in enumerate([3, 2, 0]):
        tile.put((YS == y + d) & (XS > 1) & (XS < 30), step, IRON)
    for x in (4, 15, 27):
        tile.put((XS == x) & (YS == y + 1), 3, IRON)


def door(top):
    tile = Tile(WOOD, 2)
    boards(tile, True, [0, 11, 21, 32], 60 if top else 64)
    edge = np.minimum(XS, 31 - XS)
    tile.put(edge == 0, 1, WOOD)
    if top:
        tile.put(YS == 0, 1, WOOD)
        reach = np.hypot(XS - 15.5, YS - 14.5)
        tile.clear(reach < 6)
        tile.put((reach >= 6) & (reach < 8), np.where(XS + YS < 30, 5, 1), WOOD)
        tile.put((reach < 6) & ((XS == 15) | (XS == 16)), np.where(XS == 15, 4, 2), WOOD)
        strap(tile, 26)
    else:
        tile.put(YS == 31, 0, WOOD)
        strap(tile, 22)
        for x, y, step in [(26, 4, 3), (26, 5, 2), (26, 6, 2), (26, 7, 1), (27, 4, 1), (27, 7, 0)]:
            tile.put((XS == x) & (YS == y), step, IRON)
    return tile


def trapdoor():
    tile = Tile(WOOD, 2)
    boards(tile, True, [0, 8, 16, 24, 32], 80)
    edge = np.minimum(np.minimum(XS, YS), np.minimum(31 - XS, 31 - YS))
    lit = XS + YS < 31
    for y0 in (5, 22):
        for d, step in enumerate([5, 3, 3, 2, 0]):
            tile.put((YS == y0 + d) & (XS > 2) & (XS < 29), step, WOOD)
    tile.put(edge < 3, 3, WOOD)
    tile.put(edge == 0, np.where(lit, 5, 1), WOOD)
    tile.put(edge == 2, np.where(lit, 1, 4), WOOD)
    for x in (7, 24):
        for y in (7, 24):
            tile.put((XS == x) & (YS == y), 3, IRON)
            tile.put((XS == x) & (YS == y + 1), 0, IRON)
    return tile


def deep_moss():
    height = noise(91, 8) + 0.7 * noise(92, 4) + 0.35 * noise(93, 2)
    slope = relief(height, -2.2)
    tile = Tile(MOSS, 1)
    tile.put(ALL, 1 + patches(95, [0.42, 0.42, 0.16], cell=4) + (slope > 0.75) - (slope < -0.75), MOSS)
    # Short tufts: a lit tip over a dark foot
    rng = random.Random(96)
    for _ in range(34):
        x, y = rng.randrange(SIZE), rng.randrange(SIZE)
        tile.step[y, x] = min(4, tile.step[y, x] + 1)
        tile.step[(y + 1) % SIZE, x] = max(0, tile.step[(y + 1) % SIZE, x] - 1)
    return tile


def curve(x0, y0, x1, y1, lift, n=60):
    for i in range(n + 1):
        t = i / n
        yield t, x0 + (x1 - x0) * t, y0 + (y1 - y0) * t - lift * 4 * t * (1 - t)


def arching_leaf(tile, x0, x1, y1, lift, width, tone):
    """A leaf that rises off the ground and bows over, its blade widest past the middle."""
    points = list(curve(x0, 31, x1, y1, lift))
    for t, x, y in points:
        half = width * math.sin(min(1, max(0, (t - 0.22) / 0.78)) ** 0.8 * math.pi) if t > 0.22 else 0
        for d in range(-int(half + 1), int(half + 1) + 1):
            if abs(d) > half and d:
                continue
            step = tone + (1 if d < 0 else -1 if d == int(half) and half >= 1 else 0)
            tile.put((XS == int(round(x))) & (YS == int(round(y)) + d), max(0, step), LEAF)
    for t, x, y in points:
        if t > 0.25:
            tile.put((XS == int(round(x))) & (YS == int(round(y))), tone + 2, LEAF)


def giant_leaf():
    tile = Tile(LEAF, -1)
    for args in [(15, 2, 14, 13, 3.2, 0), (16, 29, 12, 12, 3.2, 0), (15, 8, 3, 6, 3.6, 1), (16, 24, 5, 7, 3.4, 1),
                 (14, 1, 24, 9, 2.8, 2), (17, 30, 25, 10, 2.8, 2), (16, 17, 9, 4, 3.0, 2)]:
        arching_leaf(tile, *args)
    return tile


def giant_leaf_blade():
    """One leaf seen from above, its stalk at the bottom."""
    tile = Tile(LEAF, -1)
    for y in range(1, 32):
        t = (31 - y) / 30
        half = 13.4 * math.sin(math.pi * min(1, t ** 0.72)) ** 0.75 if t < 1 else 0
        for x in range(SIZE):
            off = x - 15.5
            if abs(off) > half:
                continue
            step = 2 + (off < 0) - (abs(off) > half - 1.3)
            if abs((y + abs(off) * 0.7) % 5 - 2.5) < 0.6 and abs(off) > 1.5:
                step -= 1
            if abs(off) < 1:
                step = 5 if off < 0 else 4
            tile.step[y, x] = max(0, step)
    return tile


def hanging_root():
    tile = Tile(ROOT, -1)
    for index, (x0, sway, start, length) in enumerate([(6, 1.6, 0, 32), (12, 2.2, 0, 32), (17, 1.4, 0, 32), (23, 2.0, 0, 32), (27, 1.2, 5, 15), (9, 1.0, 18, 11)]):
        for i in range(length):
            y = (start + i) % SIZE
            x = int(round(x0 + sway * math.sin((y / SIZE + index * 0.23) * 2 * math.pi)))
            tile.put((XS == x) & (YS == y), 3 + (index % 2) - (i % 7 == 3), ROOT)
            if index < 4:
                tile.put((XS == x + 1) & (YS == y), 1, ROOT)
        # Hair roots off the thick ones
        for k in range(3):
            y = (start + 5 + k * 10 + index * 3) % SIZE
            x = int(round(x0 + sway * math.sin((y / SIZE + index * 0.23) * 2 * math.pi)))
            side = -1 if (k + index) % 2 else 1
            for d in range(1, 4):
                tile.put((XS == x + side * d + (side > 0)) & (YS == (y + d) % SIZE), 2 if d < 3 else 1, ROOT)
    return tile


def lampbell():
    tile = Tile(STEM, -1)
    for t, x, y in curve(13, 31, 20, 9, 8):
        tile.put((XS == int(round(x))) & (YS == int(round(y))), 1 + (t > 0.5), STEM)
    for t, x, y in curve(13, 31, 7, 17, 5):
        tile.put((XS == int(round(x))) & (YS == int(round(y))), 1, STEM)
    for x0, x1, y1 in [(12, 3, 25), (14, 24, 24)]:
        blade(tile, x0, 31, x1, y1, 1.9, 0, STEM)
    for cx, top, tall in [(20, 9, 9), (7, 17, 7)]:
        for i in range(tall):
            half = [1, 2, 2, 3, 3, 3, 4, 4, 5][i + (9 - tall if i > 3 else 0)]
            for d in range(-half, half + 1):
                step = 3 if d < 0 else 2
                step = 1 if d >= half - 0 or i == 0 else 4 if d == -half + 1 else step
                if i == tall - 1 and (d + half) % 3 == 1:
                    continue
                tile.put((XS == cx + d) & (YS == top + i), step, BELL)
        for d, i, step in [(-1, tall - 2, 0), (0, tall - 2, 1), (1, tall - 2, 0), (0, tall - 1, 1), (0, tall, 0)]:
            tile.put((XS == cx + d) & (YS == top + i), step, THROAT)
    return tile


def lumen_cluster():
    tile = Tile(STEM, -1)
    for index, (x0, x1, tall, r) in enumerate([(14, 6, 11, 3), (17, 25, 13, 3), (15, 13, 21, 4), (17, 20, 25, 3), (15, 9, 20, 2), (16, 27, 22, 2)]):
        for i in range(tall):
            x = x0 + (x1 - x0) * (i / tall) ** 0.6
            tile.put((XS == int(round(x))) & (YS == i), 1 + index % 2, STEM)
        dx, dy = XS - x1, (YS - tall) * 0.85
        reach = np.hypot(dx, dy)
        lit = np.hypot(dx + r * 0.3, dy + r * 0.3)
        tile.put(reach <= r + 0.3, np.where(reach > r - 0.6, 1, np.where(lit < r * 0.42, 4, np.where(lit < r * 0.8, 3, 2))), GLOW)
    tile.put((YS < 2) & (np.abs(XS - 15.5) < 4), 1, STEM)
    return tile


def fig():
    tile = Tile(FIG, -1)
    for y in range(6, 29):
        t = (y - 6) / 22
        half = 10.2 * math.sin(math.pi * t ** 1.25) ** 0.62 if 0 < t < 1 else 1.2
        cx = 15.5 + 0.8 * math.sin(t * 3)
        for x in range(SIZE):
            off = x - cx
            if abs(off) > half:
                continue
            light = -off / 10 * 0.75 + (0.55 - t) * 0.9
            step = 1 + (light > -0.35) + (light > 0.22) + (light > 0.62)
            # Long ribs from stalk to eye
            if abs((off / max(half, 1)) * 4.2 % 1 - 0.5) < 0.12 and abs(off) < half - 1.5:
                step -= 1
            tile.step[y, x] = 0 if abs(off) > half - 1 else max(1, step)
    for x, y, step in [(15, 6, 2), (16, 6, 1), (15, 5, 2), (16, 5, 1), (15, 4, 2), (16, 4, 1), (16, 3, 2), (17, 3, 1), (17, 2, 2), (18, 2, 1)]:
        tile.put((XS == x) & (YS == y), step, STEM)
    return tile


def tar():
    tile = Tile(TAR, 1)
    # A few long slow swells that wrap, their crests drawn thin; nothing grainy, it is one smooth skin
    turn = 2 * math.pi / SIZE
    bend = 3.2 * np.sin((XS + 5) * turn) + 1.7 * np.sin((2 * XS + YS) * turn + 1.3)
    swell = np.sin((2 * YS + XS) * turn + bend * 0.42) + 0.55 * np.sin((XS - YS) * turn + 2.2 + bend * 0.2)
    tile.put(ALL, 1 + (swell > -0.15) + (swell > 0.75), TAR)
    tile.put(swell < -1.05, 0, TAR)
    rise = np.roll(swell, -1, 0) - swell
    crest = (np.roll(rise, 1, 0) > 0) & (rise <= 0) & (swell > 0.7)
    tile.put(crest, 4, TAR)
    # The sheen breaks along the crest and is brightest only here and there
    broken = noise(74, 8)
    tile.put(crest & (broken < 0.42), 3, TAR)
    tile.put(crest & (broken > 0.72), 5, TAR)
    # Two old bubbles that never quite rose
    for cx, cy, r in ((9, 21, 2.4), (24, 8, 1.7)):
        reach = np.hypot(XS - cx, YS - cy)
        tile.put(reach < r + 0.6, 1, TAR)
        tile.put(reach < r - 0.3, 3, TAR)
        tile.put((np.abs(XS - cx + 1) < 1) & (np.abs(YS - cy + 1) < 1), 5, TAR)
    return tile


def tar_bubble(frames=9, size=16):
    """The strip of one bubble, frames side by side."""
    table = np.zeros((6, 4), np.uint8)
    for index, swatch in ((K, TAR[0]), (D, TAR[2]), (M, TAR[4]), (L, "7a6d86")):
        table[index] = tuple(int(swatch[k:k + 2], 16) for k in (0, 2, 4)) + (255,)
    xs, ys = fx_grid(size)
    strip = []
    for t in range(frames):
        u, img = t / frames, blank(size)
        if u < 0.75:
            r = 1.2 + 4.2 * ease_out(u / 0.75, 1.6)
            img[disc(xs, ys, 8, 8, r)] = D
            img[ring(xs, ys, 8, 8, r - 0.5, 1.1)] = K
            img[ring(xs, ys, 8, 8, r - 1.4, 1.1) & (ys < 8) & (xs < 9)] = M
            if r > 2.4:
                img[disc(xs, ys, 8 - r * 0.4, 8 - r * 0.45, 0.8)] = L
        else:
            pop = (u - 0.75) / 0.25
            img[ring(xs, ys, 8, 8, 5.3 + 1.2 * pop, 1.1) & dashes(xs, ys, 8, 8, 6, 0.42 - 0.2 * pop, 0.08)] = D
        strip.append(clean(img))
    return Image.fromarray(table[np.hstack(strip)])


def glow(tile, ramps):
    """The emissive mask of a tile: white where it is drawn from one of the ramps."""
    lit = np.isin(tile.ramp, [tile.ramps.index(r) for r in ramps]) & (tile.step >= 0)
    mask = np.zeros((SIZE, SIZE, 4), np.uint8)
    mask[..., 3] = 255
    mask[lit, :3] = 255
    return Image.fromarray(mask)


def main():
    save(tar(), BLOCKS, "tar")
    save(tar_bubble(), BLOCKS.parent / "particles", "tar_bubble")
    save(glow(lampbell(), [BELL, THROAT]), EMISSIVE, "lampbell")
    save(glow(lumen_cluster(), [GLOW]), EMISSIVE, "lumen_cluster")
    for name, tile in {
        "duskfig_log_side": log_side(), "duskfig_log_top": log_top(), "hollow_duskfig_log_inner": log_inner(),
        "duskfig_leaves": leaves(), "duskfig_leaves_fringe": fringe(leaves()), "duskfig_planks": planks(),
        "duskfig_door_bottom": door(False), "duskfig_door_top": door(True), "duskfig_trapdoor": trapdoor(),
        "deep_moss": deep_moss(), "giant_leaf": giant_leaf(), "giant_leaf_blade": giant_leaf_blade(),
        "hanging_root": hanging_root(), "lampbell": lampbell(), "lumen_cluster": lumen_cluster(),
    }.items():
        save(tile, BLOCKS, name)
    save(fig(), ITEMS, "duskfig")


if __name__ == "__main__":
    main()
