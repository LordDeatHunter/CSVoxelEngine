"""The windcedar and everything sawn from it (USER_TODO.md, "Sky people's building blocks").

  blocks/windcedar_log_side.png          pale bark in long strips, the red heart showing in its splits
  blocks/windcedar_log_top.png           pale bark, cream sapwood, dark red heartwood
  blocks/hollow_windcedar_log_inner.png  the face of a log split on a stump
  blocks/windcedar_leaves.png            flat sprays of gray-green needles, and _fringe, the loose clumps in front of them
  blocks/windcedar_planks.png            broad oiled boards
  blocks/windcedar_beam_side.png, _end   a squared timber (the grain runs up the tile)
  blocks/windcedar_door_bottom.png, _top a framed door, its upper half papered behind a lattice
  blocks/windcedar_ladder.png            two rails and four rungs
  blocks/carved_windcedar.png            a framed panel with a round flower
  items/windcedar_cone.png               the cone that plants one

Run from anywhere: python -I tools/generate-windcedar-art.py
"""
import math
import random
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from sky_building_kit import (BARK, BLOCKS, BRONZE, ITEMS, LEAVES, PAPER, PLANK, SIZE, STRAW, TIMBER, Tile, grid,  # noqa: E402
                              noise, patches, rank, relief, save)

XS, YS = grid()
SAPWOOD = ["a67c5a", "c09a74", "d6b68f"]


def grain_up(seed, shares):
    """Long streaks up the tile: noise stretched along y."""
    rng = np.random.default_rng(seed)
    field = noise(seed, 2, 16) + 0.5 * noise(seed + 1, 1, 8) + 0.12 * rng.random((SIZE, SIZE))
    field = rank(field)
    steps, edge = np.zeros((SIZE, SIZE), int), 0.0
    for share in shares[:-1]:
        edge += share
        steps += field > edge
    return steps


def log_side():
    tile = Tile(BARK, 3)
    tile.put(np.ones((SIZE, SIZE), bool), 2 + grain_up(5, [0.3, 0.45, 0.25]), BARK)
    # Strips of bark, each lifting at its left edge; their edges wander a texel
    edges = [0, 6, 11, 17, 22, 28]
    for index, x0 in enumerate(edges):
        wander = np.round(np.sin((np.arange(SIZE) / SIZE + index * 0.37) * 2 * math.pi) * 0.9).astype(int)
        for y in range(SIZE):
            x = (x0 + wander[y]) % SIZE
            tile.step[y, x] = 1 if (y * 7 + index * 11) % 13 else 2
            tile.step[y, (x + 1) % SIZE] = min(5, tile.step[y, (x + 1) % SIZE] + 1)
            tile.step[y, (x - 1) % SIZE] = max(1, tile.step[y, (x - 1) % SIZE] - 1)
    # Splits down to the red heart
    for x, y0, length in [(6, 3, 9), (17, 14, 11), (28, 25, 10), (12, 22, 6), (22, 1, 6)]:
        for i in range(length):
            y = (y0 + i) % SIZE
            wide = 1 < i < length - 2
            tile.put((XS == x) & (YS == y), 1 if wide else 2, TIMBER)
            if wide:
                tile.put((XS == (x + 1) % SIZE) & (YS == y), 3, TIMBER)
    # Short level pores
    for x, y in [(2, 8), (14, 5), (19, 28), (25, 13), (8, 19)]:
        tile.step[y, x:x + 3] = 0
        tile.step[(y + 1) % SIZE, x:x + 3] = 4
    return tile


def log_top():
    tile = Tile(TIMBER, 2)
    cx = cy = 15.5
    # Between a circle and a square, like the other logs' ends
    reach = (np.abs(XS - cx) ** 3.4 + np.abs(YS - cy) ** 3.4) ** (1 / 3.4)
    wobble = 0.7 * (noise(9, 8) - 0.5)
    rings = reach + wobble
    heart = rings < 11
    ring = (rings * 0.62).astype(int)
    tile.put(heart, np.where(ring % 2 == 0, 2, 3) + (rings < 2.2) * 1, TIMBER)
    tile.put(heart & (patches(17, [0.86, 0.14], cell=2) == 1), 4, TIMBER)
    tile.put(~heart, 1, SAPWOOD)
    tile.put((rings >= 11) & (rings < 11.9), 0, SAPWOOD)
    tile.put((rings >= 12.7) & (rings < 13.6), 2, SAPWOOD)
    rim = reach >= 14.2
    tile.put(rim, 2 + patches(19, [0.5, 0.5], cell=2), BARK)
    tile.put(rim & ((XS == 0) | (YS == 0) | (XS == 31) | (YS == 31)), 1, BARK)
    # Drying cracks out of the heart
    for x, y in [(16, 9), (16, 8), (17, 7), (9, 18), (8, 18), (7, 19), (21, 20), (22, 21)]:
        tile.put((XS == x) & (YS == y), 0, TIMBER)
    return tile


def log_inner():
    tile = Tile(TIMBER, 3)
    tile.put(np.ones((SIZE, SIZE), bool), 2 + grain_up(23, [0.35, 0.45, 0.2]), TIMBER)
    for x0, step in [(0, 1), (31, 1), (1, 2), (30, 2)]:
        tile.put(XS == x0, step, SAPWOOD)
    return tile


def leaves():
    """Level sprays of short needles: patches stretched sideways, a few lit tips on their upper edges."""
    tile = Tile(LEAVES, 1)
    rng = np.random.default_rng(71)
    field = noise(72, 8, 4) + 0.7 * noise(74, 4, 2) + 0.3 * rng.random((SIZE, SIZE))
    shade = rank(field)
    steps = 0 + (shade > 0.17) + (shade > 0.48) + (shade > 0.8)
    # Light catches where a spray rises over the one behind it
    crest = (steps > np.roll(steps, 1, 0)) & (steps >= 2) & (rng.random((SIZE, SIZE)) < 0.6)
    tile.put(np.ones((SIZE, SIZE), bool), steps + crest, LEAVES)
    # Needles hang off the lower edges
    hang = (np.roll(steps, 1, 0) >= 2) & (steps < 2) & (XS % 2 == 0)
    tile.put(hang, 2, LEAVES)
    gaps = rank(noise(76, 8, 4) + 0.5 * noise(78, 4, 2) + 0.15 * rng.random((SIZE, SIZE)))
    tile.clear(gaps < 0.13)
    return tile


def fringe(leaf_tile):
    """The leaf tile's own texels inside flat scattered clumps, as tools/generate-leaf-fringe-textures.py cuts the
    others' round ones: the windcedar's lie level like its sprays."""
    rng = random.Random(77)
    keep = np.zeros((SIZE, SIZE), bool)
    for _ in range(24):
        cx, cy = rng.uniform(0, SIZE), rng.uniform(0, SIZE)
        rx, ry = rng.uniform(2.8, 4.8), rng.uniform(1.2, 2.0)
        dx = (XS - cx + SIZE / 2) % SIZE - SIZE / 2
        dy = (YS - cy + SIZE / 2) % SIZE - SIZE / 2
        ragged = 1 + 0.25 * np.sin(dx * 2.1 + cx)
        keep |= (dx / rx) ** 2 + (dy / ry) ** 2 <= ragged
    leaf_tile.clear(~keep)
    return leaf_tile


def planks():
    tile = Tile(PLANK, 2)
    joints = [9, 25, 15, 4]
    for row in range(4):
        y0 = row * 8
        band = (YS >= y0) & (YS < y0 + 8)
        rng = np.random.default_rng(30 + row)
        # Each board is a cut of its own: its grain and its shade
        field = rank(noise(31 + row, 16, 2) + 0.5 * noise(41 + row, 8, 1) + 0.15 * rng.random((SIZE, SIZE)))
        along = (XS - joints[row]) % SIZE
        tone = 1 if row % 2 else 0
        steps = 2 + (field > 0.3) + (field > 0.82) + tone * (along < 17) - (1 - tone) * (field < 0.12)
        steps = np.where(YS == y0, np.minimum(steps + 1, 5), steps)
        steps = np.where(YS == y0 + 6, np.maximum(steps - 1, 1), steps)
        steps = np.where(YS == y0 + 7, 0, steps)
        # The butt joint, and the peg to each side of it
        steps = np.where((along == 0) & (YS < y0 + 7), 0, steps)
        steps = np.where((along == 1) & (YS < y0 + 6), np.minimum(steps + 1, 5), steps)
        for side in (3, 29):
            steps = np.where((along == side) & (YS == y0 + 3), 0, steps)
            steps = np.where((along == side) & (YS == y0 + 4), 4, steps)
        tile.put(band, steps, PLANK)
    return tile


def beam_side():
    tile = Tile(TIMBER, 3)
    field = rank(noise(51, 2, 32) + 0.35 * noise(52, 1, 8) + 0.1 * np.random.default_rng(51).random((SIZE, SIZE)))
    tile.put(np.ones((SIZE, SIZE), bool), 2 + (field > 0.35) + (field > 0.84), TIMBER)
    # Seams of the grain running the whole timber: nothing crosses it, so blocks in a row read as one beam
    for x, sway, turn in [(9, 1.2, 0.0), (17, 0.8, 2.1), (23, 1.2, 4.0)]:
        seam = np.round(x + np.sin(YS / SIZE * 2 * math.pi + turn) * sway).astype(int)
        tile.nudge(XS == seam, -1)
        tile.nudge(XS == seam + 1, 1)
    # Chamfered edges, the left one lit
    for x, step in [(0, 3), (1, 5), (2, 4), (3, 1), (28, 4), (29, 1), (30, 1), (31, 0)]:
        tile.put(XS == x, step, TIMBER)
    worn = patches(53, [0.25, 0.75], cell=4) == 0
    tile.nudge(worn & ((XS == 1) | (XS == 2)), -1)
    return tile


def beam_end():
    tile = Tile(TIMBER, 2)
    reach = np.maximum(np.abs(XS - 15.5), np.abs(YS - 15.5))
    off = np.hypot(XS - 19, YS - 22) + 1.2 * (noise(57, 8) - 0.5)
    ring = (off * 0.42).astype(int) % 2
    tile.put(np.ones((SIZE, SIZE), bool), 2 + ring + (patches(58, [0.85, 0.15], cell=2) == 1), TIMBER)
    # Checks run out from the heart
    for i in range(9):
        tile.step[21 - i, 19 - i // 3] = 0
    for i in range(6):
        tile.step[23 + i // 3, 21 + i] = 1
    lit = (XS + YS) < 31
    tile.put(reach > 14, np.where(lit, 4, 1), TIMBER)
    tile.put(reach > 15, np.where(lit, 3, 0), TIMBER)
    tile.put((reach > 13) & (reach < 14), np.where(lit, 1, 4), TIMBER)
    return tile


def bar(tile, x0, y0, x1, y1, seed):
    """A framing timber from corner to corner (inclusive): lit top and left, dark foot and right."""
    upright = y1 - y0 > x1 - x0
    grain = grain_up(seed, [0.3, 0.5, 0.2])
    steps = 2 + (grain if upright else grain.T)
    steps = np.where((XS == x0) | (YS == y0), 5 if min(x1 - x0, y1 - y0) > 1 else 4, steps)
    steps = np.where((XS == x1) | (YS == y1), 1, steps)
    tile.put((XS >= x0) & (XS <= x1) & (YS >= y0) & (YS <= y1), steps, TIMBER)


def door_bottom():
    tile = Tile(PLANK, 2)
    grain = grain_up(61, [0.35, 0.45, 0.2])
    tile.put(np.ones((SIZE, SIZE), bool), 1 + grain, PLANK)
    # Two sunk panels of upright boards in a dark frame
    for x in (11, 21):
        tile.put(XS == x, 0, PLANK)
        tile.put(XS == x + 1, 4, PLANK)
    bar(tile, 0, 0, 4, 31, 62)
    bar(tile, 27, 0, 31, 31, 63)
    bar(tile, 5, 27, 26, 31, 64)
    bar(tile, 5, 9, 26, 12, 65)
    tile.put((YS == 13) & (XS > 4) & (XS < 27), 0, PLANK)
    tile.put((XS == 5) & ((YS < 9) | ((YS > 12) & (YS < 27))), 0, PLANK)
    # A ring pull on its plate, on the center line: the two faces of the door mirror each other
    for x, y, step in [(15, 9, 3), (16, 9, 2), (15, 10, 4), (16, 10, 3), (14, 11, 4), (17, 11, 2), (14, 12, 3), (17, 12, 1),
                       (15, 13, 2), (16, 13, 1)]:
        tile.put((XS == x) & (YS == y), step, BRONZE)
    return tile


def door_top():
    tile = Tile(TIMBER, 2)
    paper = 1 + patches(66, [0.25, 0.55, 0.2], cell=8, grit=0.2)
    tile.put(np.ones((SIZE, SIZE), bool), paper, PAPER)
    # A lattice over the paper: one upright and three rungs, each shading the sheet behind it
    for y in (10, 15, 20):
        tile.put(YS == y, 3, TIMBER)
        tile.put(YS == y + 1, 0, PAPER)
    for x in (15, 16):
        tile.put(XS == x, 4 if x == 15 else 2, TIMBER)
    tile.put(XS == 17, 0, PAPER)
    bar(tile, 0, 0, 4, 31, 66)
    bar(tile, 27, 0, 31, 31, 67)
    bar(tile, 5, 0, 26, 4, 68)
    bar(tile, 5, 26, 26, 31, 69)
    tile.put((YS == 5) & (XS > 4) & (XS < 27), 0, PAPER)
    tile.put((XS == 5) & (YS > 4) & (YS < 26), 0, PAPER)
    return tile


def ladder():
    tile = Tile(TIMBER, -1)
    tile.clear(np.ones((SIZE, SIZE), bool))
    for y in (3, 11, 19, 27):
        for d, step in enumerate([5, 3, 1]):
            tile.put((YS == y + d) & (XS >= 2) & (XS <= 29), step, TIMBER)
        # Bound to the rails
    grain = grain_up(81, [0.35, 0.65])
    for x0 in (4, 24):
        for d, step in enumerate([5, 3, 2, 1]):
            tile.put(XS == x0 + d, np.where((d in (1, 2)) & (grain == 1), step + 1, step), TIMBER)
        for y in (3, 11, 19, 27):
            for d, step in enumerate([3, 4, 1]):
                tile.put((YS == y + d) & (XS >= x0) & (XS < x0 + 4), step - (XS == x0 + 3), STRAW)
    return tile


def carved():
    tile = Tile(TIMBER, 2)
    tile.put(np.ones((SIZE, SIZE), bool), 2 + grain_up(85, [0.4, 0.6]), TIMBER)
    dx, dy = XS - 15.5, YS - 15.5
    reach, angle = np.hypot(dx, dy), np.arctan2(dy, dx)
    # A height map: a raised round border, eight broad petals inside it and a boss, on a sunk ground
    petal = np.cos(4 * (angle - math.pi / 8)) ** 2
    height = np.zeros((SIZE, SIZE))
    outline = 3.4 + 6.6 * np.abs(np.cos(4 * angle)) ** 0.45
    inside = (reach > 3.6) & (reach < outline)
    height = np.where(inside, 1.2 + 0.8 * np.sin(np.clip((reach - 3.6) / 6.4, 0, 1) * math.pi), height)
    height = np.where(inside & (np.abs(np.sin(4 * angle)) < 0.2) & (reach < 7.5), height - 0.5, height)
    height = np.where(reach < 2.9, 2.6 - 0.28 * reach, height)
    ring = (reach > 11.2) & (reach < 13.4)
    height = np.where(ring, 1.8, height)
    lit = -relief(height, 1.0, wrap=False)
    sunk = (reach < 13.4) & (height <= 0)
    steps = np.where(sunk, 1, np.where(reach < 13.4, 3, 2))
    steps = steps + np.where(reach < 14.6, (-lit > 0.5).astype(int) + (-lit > 1.5) - (lit > 0.5) - (lit > 1.5), 0)
    tile.put(reach < 14.2, steps, TIMBER)
    # The panel's own frame, and a small leaf in each corner
    edge = np.minimum(np.minimum(XS, YS), np.minimum(31 - XS, 31 - YS))
    upper = (XS + YS) < 31
    tile.put(edge == 0, np.where(upper, 4, 1), TIMBER)
    tile.put(edge == 1, np.where(upper, 3, 2), TIMBER)
    tile.put((edge == 2) & (reach >= 13.4), np.where(upper, 1, 4), TIMBER)
    for sx, sy in [(1, 1), (-1, 1), (1, -1), (-1, -1)]:
        for ox, oy, step in [(4, 4, 4), (5, 4, 3), (4, 5, 3), (6, 4, 1), (4, 6, 1), (5, 5, 1)]:
            x, y = (ox if sx > 0 else 31 - ox), (oy if sy > 0 else 31 - oy)
            tile.put((XS == x) & (YS == y), step, TIMBER)
    return tile


CONE = """
................................
................................
.................aa.............
................abca............
...............abca.............
...............aba..............
..........aaa.aba...............
.........acddaaba...............
........acdedcaaaaa.............
.......aaabccbabcddca...........
......acddaaaaabbcdeca..........
.....acdeddcaacddaabbaa.........
.....abcddcbaacdeedcaacda.......
....aaabccbabaabcddcbacdea......
...acddaaaacddaabccbabcddca.....
...acdeedcacdeedcaaaaaabccba....
...abcddcbabcdddcbacddcaaaaa....
...aabccbacabcccbaacdeedcacda...
...acdaaaacddaaaaabbcdddcbcda...
...acdeddcacdeedcacdabccbaaba...
....abcddcbabcdddcbacdaaaacda...
....aabccbacabcccbaacdeddcaa....
.....aaaaacddaaaaacdabcccba.....
.....acddcacdeedcabcdaaaaa......
......abcdcbabcddcbabcddca......
.......aabbacaabccbaaabba.......
.........aaaacdaaaaacdaa........
...........aabcddcbabaa.........
.............aabbcbaa...........
...............aaaa.............
................................
................................
"""


def cone():
    ramp = ["3b231d", "6a4030", "8d5c41", "ae7d57", "c99f74"]
    tile = Tile(ramp, -1)
    for y, row in enumerate(CONE.strip("\n").splitlines()):
        for x, letter in enumerate(row):
            tile.step[y, x] = ".abcde".index(letter) - 1
    return tile


def main():
    save(log_side(), BLOCKS, "windcedar_log_side")
    save(log_top(), BLOCKS, "windcedar_log_top")
    save(log_inner(), BLOCKS, "hollow_windcedar_log_inner")
    save(leaves(), BLOCKS, "windcedar_leaves")
    save(fringe(leaves()), BLOCKS, "windcedar_leaves_fringe")
    save(planks(), BLOCKS, "windcedar_planks")
    save(beam_side(), BLOCKS, "windcedar_beam_side")
    save(beam_end(), BLOCKS, "windcedar_beam_end")
    save(door_bottom(), BLOCKS, "windcedar_door_bottom")
    save(door_top(), BLOCKS, "windcedar_door_top")
    save(ladder(), BLOCKS, "windcedar_ladder")
    save(carved(), BLOCKS, "carved_windcedar")
    save(cone(), ITEMS, "windcedar_cone")


if __name__ == "__main__":
    main()
