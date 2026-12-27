"""Tiles of what stands in the sky people's homes: hearth, kettle, table, bedding, glazed ware and their chest.

Cut from the ramps of sky_building_kit.py. The models crop every face out of its tile by the face's place in the cell, so a
tile is painted the way the piece stands: its rows are heights.

  blocks/hearth_embers.png         a bed of ash with coals in it; blocks_emissive/ the coals alone
  blocks/hearth_curb.png           the dressed stone round it, soot on its inner edge
  blocks/bronze_kettle.png         the kettle's bronze: lit shoulder, dark belly, a band of beading
  blocks/bronze_kettle_top.png     its lid from above
  blocks/lacquer_table.png         a lacquered table top, a slate cloth down its middle
  blocks/glazed_ware.png           pale glaze with brushed blue bands, for jars, pots and cups
  blocks/sky_quilt.png, sky_quilt_pillow.png  a slate-blue quilt, and its end with the pillow on it
  blocks/sky_quilt_side.png        their folded edge
  chests/chest_sky_home.png and blocks/chest_sky_home_<part>.png  a windcedar chest (generate-chest-textures.py paints it)

Run from anywhere: python -I tools/generate-sky-furniture.py
"""
import importlib.util
import sys
from pathlib import Path

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
from sky_building_kit import (BLOCKS, BRONZE, EMISSIVE, PAPER, PLANK, PLASTER, ROOT, SIZE, SLATE, STONE, TIMBER, Tile,
                              grid, noise, patches, relief, save)

XS, YS = grid()
ALL = np.ones((SIZE, SIZE), bool)
ASH = ["2b2628", "3d3635", "544b48", "6f6560", "8a807a"]
EMBER = ["5a1c12", "94301a", "cf5a20", "f08c35", "ffc766"]
GLAZE = ["8d9c97", "a9b8b1", "c3cfc6", "d9e1d7", "ebefe5"]
CLOTH_RED = ["45201f", "602b28", "7d3a33", "985043"]


def embers():
    """Coals of three sizes set apart in the ash, each hottest on its lower side where the air reaches it."""
    tile = Tile(ASH, 2)
    tile.put(ALL, 1 + patches(301, [0.3, 0.45, 0.25], cell=4, grit=0.5), ASH)
    glow = np.zeros((SIZE, SIZE), int)
    rng = np.random.default_rng(303)
    coals = [(16, 16, 4.2), (9, 14, 3.1), (22, 12, 3.4), (13, 23, 3.0), (21, 22, 3.6), (15, 8, 2.8), (7, 21, 2.3), (25, 18, 2.2),
             (8, 7, 1.9), (24, 27, 1.9), (17, 27, 2.0), (26, 6, 1.7)]
    for cx, cy, r in coals:
        squash = 0.75 + 0.4 * rng.random()
        d = np.hypot((XS - cx) * squash, (YS - cy) / squash) / r + 0.22 * (noise(307, 4) - 0.5)
        lump = d < 1
        heat = np.clip(4 - (d * 3.2).astype(int) - ((YS - cy) < -r * 0.35), 0, 4)
        tile.put((d >= 1) & (d < 1.35) & (YS > cy), 0, ASH)
        tile.put(lump, heat, EMBER)
        glow[lump] = np.array([30, 90, 160, 215, 255])[heat][lump]
    # A crack of dark crust along the top of the largest
    for x, y in [(14, 14), (15, 14), (16, 15), (17, 15), (18, 14), (20, 10), (21, 10), (22, 11), (19, 20), (20, 20), (21, 21)]:
        tile.put((XS == x) & (YS == y), 1, EMBER)
        glow[y, x] = 50
    rgba = np.stack([glow, glow, glow, np.full_like(glow, 255)], -1).astype(np.uint8)
    return tile, Image.fromarray(rgba, "RGBA")


def curb():
    """Two dressed stones a side; the rows near the bottom of the tile are the curb's outer face."""
    tile = Tile(STONE, 3)
    tile.put(ALL, 2 + patches(311, [0.28, 0.5, 0.22], cell=4, grit=0.5), STONE)
    for y in (0, 21, 31):
        tile.put(YS == y, 1, STONE)
    tile.put(YS == 22, 5, STONE)
    for x0, y0, y1 in [(15, 22, 31), (7, 0, 5), (23, 0, 5), (15, 26, 31), (0, 0, 21), (31, 0, 21)]:
        tile.put((XS == x0) & (YS >= y0) & (YS <= y1), 1, STONE)
        tile.put((XS == x0 + 1) & (YS > y0) & (YS < y1), 4, STONE)
    # Soot on the edge that faces the fire
    inner = (XS >= 4) & (XS < 28) & (YS >= 4) & (YS < 21)
    ring = inner & ~((XS >= 6) & (XS < 26) & (YS >= 6) & (YS < 20))
    tile.nudge(ring, -1)
    return tile


def kettle():
    tile = Tile(BRONZE, 2)
    row = np.array([4, 4, 4, 4, 3, 3, 3, 3, 3, 4, 4, 4, 3, 3, 3, 3, 3, 2, 2, 2, 2, 2, 2, 1, 1, 1, 1, 1, 0, 0, 0, 0])[YS]
    dents = patches(321, [0.25, 0.5, 0.25], cell=4, grit=0.25) - 1
    tile.put(ALL, np.clip(row + np.where(dents < 0, -1, 0), 0, 5), BRONZE)
    # A round belly: light a third in from the left, dark to the right
    tile.nudge((XS >= 9) & (XS <= 11) & (YS > 8) & (YS < 20), 1)
    tile.nudge(XS >= 23, -1)
    tile.put((YS == 15), np.where(XS % 3 == 0, 4, np.where(XS % 3 == 1, 2, 1)), BRONZE)
    tile.put((YS == 16), 1, BRONZE)
    return tile


def kettle_top():
    tile = Tile(BRONZE, 3)
    d = np.hypot(XS - 15.5, YS - 15.5)
    light = (-(XS - 15.5) - (YS - 15.5)) / np.maximum(d, 1)
    ring = np.where(d < 3.2, 4, np.where(d < 4.4, 1, np.where(d < 8.2, 3, np.where(d < 9.3, 1, 3))))
    tile.put(ALL, np.clip(ring + (light > 0.8) * 1 - (light < -0.8) * 1, 0, 5), BRONZE)
    tile.nudge(patches(325, [0.18, 0.82], cell=4) == 0, -1)
    return tile


def table():
    """Lacquer over fine boards, worn paler where hands rest, and a cloth runner across the middle."""
    tile = Tile(TIMBER, 2)
    boards = np.isin(YS, (10, 21))
    tile.put(ALL, 2 + patches(331, [0.3, 0.52, 0.18], cell=8, grit=0.2), TIMBER)
    tile.put(boards, 1, TIMBER)
    tile.nudge((np.abs(XS - YS + 3) < 2) & ~boards, 1)
    runner = (XS >= 10) & (XS < 22)
    weave = 2 + ((XS + YS) % 2) - (patches(333, [0.2, 0.8], cell=4) == 0)
    tile.put(runner, weave, SLATE)
    for x, step in [(10, 1), (21, 0)]:
        tile.put(XS == x, step, SLATE)
    for x in (12, 19):
        tile.put(XS == x, 4, SLATE)
    for y in range(3, SIZE, 8):
        for dx, dy in [(0, -1), (0, 1), (-1, 0), (1, 0), (1, -1), (2, 0), (1, 1)]:
            tile.put((XS == 15 + dx) & (YS == y + dy), 5, SLATE)
    for y, step in [(0, 4), (1, 3), (30, 1), (31, 0)]:
        tile.put((YS == y) & ~runner, step, TIMBER)
    return tile


def ware():
    """Pale celadon glaze; two brushed bands and dabs between them, the foot left as bare clay."""
    tile = Tile(GLAZE, 3)
    row = np.array([4] * 6 + [3] * 14 + [2] * 9 + [1] * 3)[YS]
    tile.put(ALL, row - (patches(341, [0.22, 0.78], cell=4, grit=0.2) == 0), GLAZE)
    tile.nudge(XS % 16 >= 12, -1)
    tile.nudge((XS % 16 == 3) & (YS % 16 > 2) & (YS % 16 < 11), 1)
    for y, step in [(8, 3), (9, 2), (18, 3), (24, 2)]:
        tile.put(YS == y, step + (noise(343, 8)[y] > 0.6), SLATE)
    for x in range(2, SIZE, 6):
        for dx, dy in [(0, 13), (1, 12), (1, 13), (2, 14), (0, 14)]:
            tile.put((XS == x + dx) & (YS == dy), 2 + (dx == 1), SLATE)
    tile.put(YS >= 30, 2, PLANK)
    return tile


def quilt(pillow):
    """A quilt in stitched squares, a red hem along its long sides; the end piece holds a buckwheat pillow."""
    tile = Tile(SLATE, 3)
    puff = np.minimum(np.minimum(XS % 8, 7 - XS % 8), np.minimum(YS % 8, 7 - YS % 8))
    shade = (relief(np.minimum(puff, 2).astype(float), 0.75) + 0.5).astype(int)
    tile.put(ALL, 2 + (puff > 0) + shade, SLATE)
    tile.nudge(patches(351, [0.2, 0.8], cell=4, grit=0.2) == 0, -1)
    # Every other square is a paler cloth with a cross stitched in it
    pale = ((XS // 8 + YS // 8) % 2 == 0) & (puff > 0)
    tile.nudge(pale, 1)
    cross = pale & (np.abs(XS % 8 - 3.5) == np.abs(YS % 8 - 3.5)) & (puff > 1)
    tile.put(cross, 1, SLATE)
    for x, step in [(0, 0), (1, 2), (2, 3), (3, 1), (28, 1), (29, 3), (30, 2), (31, 0)]:
        tile.put(XS == x, np.maximum(step - (YS % 4 == 0), 0), CLOTH_RED)
    if pillow:
        sheet = YS < 15
        tile.put(sheet, 2 + patches(355, [0.3, 0.7], cell=8, grit=0.15), PLASTER)
        tile.put(sheet & (YS >= 13), 4, PLASTER)
        tile.put(YS == 15, 0, SLATE)
        head = (XS >= 5) & (XS <= 26) & (YS >= 2) & (YS <= 11)
        corner = ((XS == 5) | (XS == 26)) & ((YS == 2) | (YS == 11))
        tile.put(head & ~corner, 2 + (YS < 7) + (patches(357, [0.35, 0.65], cell=4) > 0), PAPER)
        tile.put(sheet & (XS >= 6) & (XS <= 26) & (YS == 12), 0, PLASTER)
        for x in (5, 6, 25, 26):
            tile.put(head & ~corner & (XS == x), 1 + (x in (6, 25)), CLOTH_RED)
    return tile


def quilt_side():
    tile = Tile(SLATE, 2)
    tile.put(ALL, 2 + (YS % 4 == 2) - (YS % 4 == 0) - (patches(361, [0.25, 0.75], cell=4) == 0), SLATE)
    tile.put(YS >= 28, np.array([3, 2, 1, 0])[np.clip(YS - 28, 0, 3)], PLASTER)
    return tile


def chest():
    """The chest generator's painter with the sky people's own finish; its other chests are not written."""
    spec = importlib.util.spec_from_file_location("chests", ROOT / "tools" / "generate-chest-textures.py")
    chests = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(chests)
    chests.SIGILS["sky_home"] = (".##...", ".##.##", "..####", "####..", "##.##.", "...##.")
    # Its boards are the windcedar planks' own
    wood = chests.ramp(" ".join(PLANK))
    planks = Image.open(BLOCKS / "windcedar_planks.png").convert("RGB")
    chests.GRAIN = [[min(range(len(wood)), key=lambda i: sum((a - b) ** 2 for a, b in zip(wood[i], planks.getpixel((x, y)))))
                     for x in range(SIZE)] for y in range(SIZE)]
    pal = chests.finish(wood, chests.ramp(" ".join(SLATE)), chests.ramp(" ".join(BRONZE)), "sky_home")
    (Path(chests.SKIN_DIR) / "chest_sky_home.png").write_bytes(chests.png_bytes(chests.skin(pal)))
    for part, canvas in chests.tiles(pal).items():
        (BLOCKS / f"chest_sky_home_{part}.png").write_bytes(chests.png_bytes(canvas))
    print("wrote chest_sky_home")


if __name__ == "__main__":
    bed, coals = embers()
    save(bed, BLOCKS, "hearth_embers")
    save(coals, EMISSIVE, "hearth_embers")
    save(curb(), BLOCKS, "hearth_curb")
    save(kettle(), BLOCKS, "bronze_kettle")
    save(kettle_top(), BLOCKS, "bronze_kettle_top")
    save(table(), BLOCKS, "lacquer_table")
    save(ware(), BLOCKS, "glazed_ware")
    save(quilt(False), BLOCKS, "sky_quilt")
    save(quilt(True), BLOCKS, "sky_quilt_pillow")
    save(quilt_side(), BLOCKS, "sky_quilt_side")
    chest()
