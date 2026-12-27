"""The sky people's roof, plaster and fittings (USER_TODO.md, "Sky people's building blocks").

  blocks/slate_roof_tiles.png     rows of round-ended roof tiles, two rows to half a tile so stairs and slabs show whole rows
  blocks/slate_roof_eave.png      the round caps that close a roof's edge
  blocks/white_plaster.png        warm white, faintly troweled
  blocks/framed_plaster*.png      plaster in a timber frame; a block's edge holds half a timber, so two blocks side by side
                                  share a whole one: plain, _diagonal and _diagonal_back (its mirror), _crossed, _post
  blocks/paper_screen.png         paper behind a lattice
  blocks/paper_lantern.png        the lantern's sheet: ribbed paper, its caps, cord and foot (paper_lantern.json has the crops)
  blocks_emissive/paper_lantern.png  the paper alone glows
  blocks/straw_mat.png            a woven mat between two cloth hems
  blocks/bronze_bell.png          the bell's sheet: side, loop and clapper (bronze_bell.json has the crops)
  blocks/bronze_bell_top.png, _inside  its upward steps, and the hollow seen from below
  items/raw_roof_tile.png, roof_tile.png  one tile shaped of clay, and fired

Run from anywhere: python -I tools/generate-sky-home-art.py
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
from sky_building_kit import (BLOCKS, BRONZE, EMISSIVE, ITEMS, PAPER, PLASTER, SIZE, SLATE, STRAW, TIMBER, Tile,  # noqa: E402
                              grid, noise, patches, rank, save)

XS, YS = grid()
ALL = np.ones((SIZE, SIZE), bool)
CLAY = ["5a4a44", "76625a", "937c70", "ad9688", "c4b0a0"]


def roof_tiles():
    """Four rows of eight texels, each tile eight wide with a round lower end over the row below it."""
    tile = Tile(SLATE, 1)
    tones = np.random.default_rng(5).permutation(np.array([0, 0, 0, 0, 1, 1, 1, 1, 0, 1, 0, 1, 0, 0, 1, 0])).reshape(4, 4)
    grit = patches(7, [0.2, 0.6, 0.2], cell=4)
    # From the top row down, each row laid over the one under it (roofs are laid the other way; the look is the same)
    for row in (3, 2, 1, 0):
        shift = 4 if row % 2 else 0
        for column in range(4):
            lx = (XS - column * 8 - shift) % SIZE
            ly = (YS - row * 8 + 4) % SIZE - 4
            foot = np.array([5, 7, 8, 9, 9, 8, 7, 5])[np.minimum(lx, 7)]
            body = (lx < 8) & (ly >= 0) & (ly < foot)
            # Barrel: lit shoulder left of the middle, turning away to the right
            barrel = np.array([2, 4, 4, 3, 3, 2, 2, 1])[np.minimum(lx, 7)]
            steps = barrel + (tones[row, column] if row else tones[row, column]) - (grit == 0) * 1
            steps = np.where(ly == 0, steps - 1, steps)
            lip = ly == foot - 1
            steps = np.where(lip, np.minimum(barrel + 1, 5), steps)
            steps = np.where(ly == foot - 2, np.maximum(steps - 1, 1), steps)
            tile.put(body, np.clip(steps, 1, 5), SLATE)
            tile.put((lx < 8) & (ly == foot), 0, SLATE)
    return tile


def roof_eave():
    """Two rows of round caps, sixteen texels each, so a half-height front shows one row whole."""
    tile = Tile(SLATE, 1)
    tile.put(ALL, 1 + (patches(11, [0.6, 0.4], cell=4) == 1), SLATE)
    for y0 in (0, 16):
        tile.put(YS == y0, 4, SLATE)
        tile.put(YS == y0 + 1, 3, SLATE)
        tile.put(YS == y0 + 2, 0, SLATE)
        for x0 in range(0, SIZE, 8):
            dx, dy = XS - x0 - 3.5, YS - y0 - 7.5
            reach = np.hypot(dx, dy)
            lean = -(dx + dy)
            tile.put(reach < 4.4, 0, SLATE)
            tile.put(reach < 3.9, np.where(lean > 1, 5, np.where(lean > -2, 3, 2)), SLATE)
            tile.put(reach < 2.4, np.where(lean > 0, 1, 2), SLATE)
            tile.put(reach < 1.2, np.where(lean > 0, 5, 4), SLATE)
        # The board the caps are bedded on
        tile.put(YS == y0 + 12, 0, SLATE)
        steps = 2 + (rank(noise(13, 8, 2)) > 0.5)
        tile.put((YS > y0 + 12) & (YS < y0 + 16), np.where(YS == y0 + 13, 4, np.where(YS == y0 + 15, 1, steps)), TIMBER)
    return tile


def plaster_field(seed=21):
    """Warm white, troweled in broad slanting passes; nothing in it repeats loudly on a big wall."""
    slant = np.roll(noise(seed, 16, 8), 0) + 0.6 * noise(seed + 1, 8, 4)
    rng = np.random.default_rng(seed)
    field = rank(slant + 0.35 * rng.random((SIZE, SIZE)))
    steps = 2 + (field > 0.3) + (field > 0.88)
    return steps


def plaster():
    tile = Tile(PLASTER, 3)
    tile.put(ALL, plaster_field(), PLASTER)
    for x, y, length in [(4, 6, 4), (19, 12, 5), (10, 23, 4), (26, 27, 3)]:
        tile.step[y, x:x + length] = 1
        tile.step[y + 1, x:x + length - 1] = 4
    return tile


def grain(seed, upright):
    rng = np.random.default_rng(seed)
    field = noise(seed, 2, 16) + 0.5 * noise(seed + 1, 1, 8) + 0.12 * rng.random((SIZE, SIZE))
    field = rank(field)
    steps = 2 + (field > 0.35) + (field > 0.86)
    return steps if upright else steps.T


def timber_line(tile, along, across, half, seed, clip=ALL):
    """A brace: every texel within half of the line across = 0, shaded over its width and with a shadow on the plaster."""
    tile.put(clip & (across > half) & (across <= half + 1.1), 0, PLASTER)
    body = clip & (np.abs(across) <= half)
    rng = np.random.default_rng(seed)
    streak = rng.random(80)[(np.round(across * 1.0) + 40).astype(int)]
    knots = noise(seed, 8, 8)
    steps = 2 + (streak + 0.8 * knots > 0.75)
    steps = np.where(across < -half + 1.0, 5, steps)
    steps = np.where(across > half - 1.0, 1, steps)
    tile.put(body, steps, TIMBER)


def frame(tile):
    """Half a timber along every edge. The outermost texels carry no outline, so a neighbor's half joins them."""
    level, upright = grain(31, False), grain(33, True)
    inner = (XS > 2) & (XS < 29)
    tile.put(inner & (YS == 3), 0, PLASTER)
    tile.put((XS == 3) & (YS > 2) & (YS < 29), 0, PLASTER)
    # Posts first, the rails run over them
    for x, step in [(29, 5), (30, None), (31, None), (0, None), (1, None), (2, 1)]:
        tile.put(XS == x, upright if step is None else step, TIMBER)
    for y, step in [(29, 5), (30, None), (31, None), (0, None), (1, None), (2, 1)]:
        tile.put(YS == y, level if step is None else step, TIMBER)
    # The pegged joints: a dark seam where rail meets post, one texel of peg beside it
    for y in (30, 31, 0, 1):
        tile.put(((XS == 3) | (XS == 28)) & (YS == y), 1, TIMBER)
    for x, y in [(6, 0), (25, 0), (6, 31), (25, 31)]:
        tile.put((XS == x) & (YS == y), 0, TIMBER)
        tile.put((XS == x + 1) & (YS == y), 4, TIMBER)


def framed(kind):
    tile = Tile(PLASTER, 3)
    tile.put(ALL, plaster_field(23 if kind != "back" else 23), PLASTER)
    slash = (XS + YS - 31) / np.sqrt(2)
    backslash = (YS - XS) / np.sqrt(2)
    if kind == "diagonal":
        timber_line(tile, backslash, slash, 2.6, 41)
    elif kind == "back":
        timber_line(tile, slash, backslash, 2.6, 41)
    elif kind == "crossed":
        timber_line(tile, slash, backslash, 2.3, 43)
        timber_line(tile, backslash, slash, 2.3, 41)
    elif kind == "post":
        timber_line(tile, YS - 15.5, XS - 15.5, 2.5, 45)
        tile.put(np.abs(XS - 15.5) < 1.6, grain(47, True), TIMBER)
    frame(tile)
    return tile


def paper_screen():
    tile = Tile(PAPER, 2)
    tile.put(ALL, 1 + patches(51, [0.2, 0.55, 0.25], cell=8, grit=0.25), PAPER)
    # Bars split the sheet in three by four; each throws a line of shade on the paper
    for y in (8, 16, 24):
        tile.put(YS == y, 0, PAPER)
    for x in (11, 21):
        tile.put(XS == x, 0, PAPER)
    for y in (7, 15, 23):
        tile.put(YS == y, 3, TIMBER)
    for x in (10, 20):
        tile.put(XS == x, 4, TIMBER)
    # The frame's outer texels join the next screen's
    for x, step in [(0, 2), (1, 1), (30, 5), (31, 3)]:
        tile.put(XS == x, step, TIMBER)
    for y, step in [(0, 2), (1, 1), (30, 5), (31, 3)]:
        tile.put(YS == y, step, TIMBER)
    return tile


def paper_lantern():
    """0..19 by 0..19 the paper side; 20..31 by 0..11 the cap's top; 0..23 by 20..23 the cap's side; 28..29 by 12..19
    the cord; 24..31 by 20..27 the foot; 0..19 by 24..31 spare timber."""
    tile = Tile(TIMBER, 2)
    tile.put(ALL, grain(61, False), TIMBER)
    side = (XS < 20) & (YS < 20)
    warm = ["b98a4e", "e0b86f", "f3d793", "fbeabd", "fff6dc"]
    reach = np.hypot((XS - 9.5) / 10.5, (YS - 10.5) / 11.5)
    steps = np.where(reach < 0.45, 4, np.where(reach < 0.78, 3, 2))
    tile.put(side, steps, warm)
    for y in range(3, 20, 4):
        tile.put(side & (YS == y), np.maximum(steps - 2, 0), warm)
        tile.put(side & (YS == y - 1), np.minimum(steps, 3), warm)
    for x, step in [(0, 1), (19, 0)]:
        tile.put(side & (XS == x), step, warm)
    # A small brushed mark: a flower of four strokes
    for x, y in [(9, 6), (10, 6), (9, 7), (10, 7), (9, 13), (10, 13), (9, 12), (10, 12), (6, 9), (6, 10), (7, 9), (7, 10),
                 (12, 9), (12, 10), (13, 9), (13, 10)]:
        tile.put((XS == x) & (YS == y), 3 if (x + y) % 2 else 4, TIMBER)
    top = (XS >= 20) & (YS < 12)
    edge = np.minimum(np.minimum(XS - 20, YS), np.minimum(31 - XS, 11 - YS))
    tile.put(top & (edge == 0), np.where(XS - 20 + YS < 11, 5, 1), TIMBER)
    tile.put(top & (edge == 1), 1, TIMBER)
    band = (YS >= 20) & (YS < 24) & (XS < 24)
    tile.put(band, np.array([5, 3, 2, 1])[np.clip(YS - 20, 0, 3)], TIMBER)
    cord = (XS >= 28) & (XS < 30) & (YS >= 12) & (YS < 20)
    tile.put(cord, np.where((XS + YS) % 3 == 0, 1, np.where(XS == 28, 4, 2)), STRAW)
    foot = (XS >= 24) & (YS >= 20) & (YS < 28)
    tile.put(foot & (YS == 20), 4, TIMBER)
    tile.put(foot & (YS == 27), 1, TIMBER)
    return tile


def lantern_glow():
    """Red channel: how strongly each texel glows. Dark ribs and corners keep the paper from burning to one patch."""
    glow = np.zeros((SIZE, SIZE), int)
    reach = np.hypot((XS - 9.5) / 10.5, (YS - 10.5) / 11.5)
    side = (XS < 20) & (YS < 20)
    glow[side] = np.where(reach < 0.45, 190, np.where(reach < 0.78, 140, 90))[side]
    glow[side & (YS % 4 == 3)] = 50
    for x, y in [(9, 6), (10, 6), (9, 7), (10, 7), (9, 13), (10, 13), (9, 12), (10, 12), (6, 9), (6, 10), (7, 9), (7, 10),
                 (12, 9), (12, 10), (13, 9), (13, 10)]:
        glow[y, x] = 0
    rgba = np.stack([glow, glow, glow, np.full_like(glow, 255)], -1).astype(np.uint8)
    return Image.fromarray(rgba, "RGBA")


def straw_mat():
    """Woven across, the bundles stepping half a stitch from row to row; a slate cloth hem along both long sides."""
    tile = Tile(STRAW, 2)
    rng = np.random.default_rng(71)
    bundle = rng.integers(0, 2, (16, 8))
    row = YS // 2
    stitch = ((XS + 2 * (row % 2)) // 4) % 8
    steps = 2 + bundle[row % 16, stitch] + (YS % 2 == 0) * 1 - (YS % 2 == 1) * 1
    steps = np.where((XS + 2 * (row % 2)) % 4 == 3, steps - 1, steps)
    tile.put(ALL, np.clip(steps, 0, 4), STRAW)
    for x, step in [(0, 1), (1, 3), (2, 2), (3, 1), (28, 3), (29, 2), (30, 2), (31, 0)]:
        tile.put(XS == x, step, SLATE)
    # A diamond stitched into the hem
    for y in range(2, SIZE, 8):
        for x in (1, 29):
            tile.put((XS == x) & (YS == y + 1), 5, SLATE)
            tile.put((XS == x + 1) & ((YS == y) | (YS == y + 2)), 4, SLATE)
            tile.put((XS == x + 1) & (YS == y + 1), 1, SLATE)
    tile.put((XS == 4), np.maximum(tile.step - 1, 0), STRAW)
    return tile


def bell():
    """0..27 by 0..25 the side, shoulder to lip; 0..31 by 26..31 the crown's and lip's flats and the loop."""
    tile = Tile(BRONZE, 2)
    # Round: a lit shoulder a third in from the left, a dark right side, a thin light back from the ground
    column = np.array([1, 1, 2, 2, 3, 3, 4, 4, 5, 4, 4, 3, 3, 3, 3, 2, 2, 2, 2, 2, 1, 1, 1, 1, 1, 2, 2, 1, 2, 2, 2, 2])
    wear = patches(81, [0.18, 0.64, 0.18], cell=4)
    steps = column[XS] + (wear == 2) * 1 - (wear == 0) * 1
    tile.put(ALL, np.clip(steps, 1, 5), BRONZE)
    # Cast bands: raised lines with a dark foot
    for y in (5, 8, 17, 22):
        tile.put(YS == y, np.clip(column[XS] + 1, 0, 5), BRONZE)
        tile.put(YS == y + 1, np.clip(column[XS] - 2, 0, 5), BRONZE)
    # Studs between the upper bands, and a round striking boss below
    for x in range(1, 32, 4):
        tile.put((XS == x) & (YS == 7), np.clip(column[XS] + 1, 0, 5), BRONZE)
    dx, dy = XS - 13.5, YS - 13
    reach = np.hypot(dx, dy)
    tile.put(reach < 3.1, np.where(-(dx + dy) > 0.5, 5, 2), BRONZE)
    tile.put(reach < 1.9, np.where(-(dx + dy) > 0.5, 3, 4), BRONZE)
    # Green in the hollows, sparingly
    verdigris = ["34504a", "4c7265", "6d9482"]
    seat = rank(noise(83, 4, 4) + 0.3 * np.random.default_rng(84).random((SIZE, SIZE)))
    tile.put((seat > 0.8) & ((YS == 6) | (YS == 9) | (YS == 18) | (YS == 23)), 1, verdigris)
    tile.put((seat > 0.93) & (YS < 26), 0, verdigris)
    flat = YS >= 26
    tile.put(flat, 1 + patches(85, [0.35, 0.45, 0.2], cell=2), BRONZE)
    tile.put(YS == 26, 4, BRONZE)
    return tile


def bell_top():
    """The bell's upward steps: patchy bronze, lit from the upper left."""
    tile = Tile(BRONZE, 3)
    edge = np.minimum(np.minimum(XS, YS), np.minimum(31 - XS, 31 - YS))
    tile.put(ALL, 2 + patches(87, [0.3, 0.45, 0.25], cell=4) - ((edge < 6) & (XS + YS > 38)), BRONZE)
    return tile


def bell_inside():
    """Seen from under the lip: a bright worn rim round a hollow that darkens inward."""
    tile = Tile(BRONZE, 0)
    reach = np.maximum(np.abs(XS - 15.5), np.abs(YS - 15.5))
    grain = patches(89, [0.5, 0.5], cell=4)
    tile.put(ALL, 3 + grain, BRONZE)
    tile.put(reach < 11, np.where(XS + YS > 31, 2, 1), BRONZE)
    tile.put(reach < 9, grain, BRONZE)
    tile.put(reach < 6, 0, BRONZE)
    return tile


ROOF_TILE = """
................................
................................
................................
................................
.................aaaa...........
...............aaeedaa..........
.............aaeedddcbaa........
...........aaeeddddcccbbaa......
.........aaeedddddccccbbbba.....
.......aaeedddddcccccbbbbba.....
......aeedddddcccccbbbbbaba.....
.....aedddddcccccbbbbbaabba.....
.....aeddddccccbbbbbaabbba......
.....adedddcccbbbbaabbbbba......
.....adeeddccbbbaabbbbbba.......
......adeedccbaabbbbbbba........
......addeedbabbbbbbbba.........
......acddeeabbbbbbbba..........
.......acddeabbbbbbba...........
.......acdddabbbbbba............
........accddabbbba.............
........aacddabbba..............
..........accdabba..............
...........aaccaa...............
.............aaa................
................................
................................
................................
................................
................................
................................
................................
"""


def roof_tile(ramp):
    tile = Tile(ramp, -1)
    for y, row in enumerate(ROOF_TILE.strip("\n").splitlines()):
        for x, letter in enumerate(row):
            tile.step[y, x] = ".abcde".index(letter) - 1
    return tile


def main():
    save(roof_tiles(), BLOCKS, "slate_roof_tiles")
    save(roof_eave(), BLOCKS, "slate_roof_eave")
    save(plaster(), BLOCKS, "white_plaster")
    save(framed("plain"), BLOCKS, "framed_plaster")
    save(framed("diagonal"), BLOCKS, "framed_plaster_diagonal")
    save(framed("back"), BLOCKS, "framed_plaster_diagonal_back")
    save(framed("crossed"), BLOCKS, "framed_plaster_crossed")
    save(framed("post"), BLOCKS, "framed_plaster_post")
    save(paper_screen(), BLOCKS, "paper_screen")
    save(paper_lantern(), BLOCKS, "paper_lantern")
    save(lantern_glow(), EMISSIVE, "paper_lantern")
    save(straw_mat(), BLOCKS, "straw_mat")
    save(bell(), BLOCKS, "bronze_bell")
    save(bell_top(), BLOCKS, "bronze_bell_top")
    save(bell_inside(), BLOCKS, "bronze_bell_inside")
    save(roof_tile(CLAY), ITEMS, "raw_roof_tile")
    save(roof_tile(SLATE[1:]), ITEMS, "roof_tile")


if __name__ == "__main__":
    main()
