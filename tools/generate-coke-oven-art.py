"""Deterministic generator of the coke oven's block tiles and the treated wood (USER_TODO.md, "Coke oven").

Writes 32x32 opaque tiles, each from one small fixed ramp with nothing blended at draw time:
  blocks/fire_bricks.png      - fire bricks laid in a basket weave, which no other brick tile is
  blocks/bronze_plating.png   - one bronze sheet edge to edge, shaded like the metal plate sprites
  blocks/coke_oven_sheet.png  - the same bronze without seams or rivets, for the oven's cap and pipe
  blocks/coke_oven_band.png   - the bronze strap round the shaft
  blocks/creosote_still.png   - creosote: dark brown-green, thinner and livelier than oil
  blocks/treated_planks.png   - planks soaked in creosote: near-black boards with a green cast

Run from the repo root:
    python -I tools/generate-coke-oven-art.py           (writes the tiles)
    python -I tools/generate-coke-oven-art.py --check   (exit 1 if any file differs)
"""
import math
import os
import random
import sys

from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

SIZE = 32


def tile(pick):
    image = Image.new("RGBA", (SIZE, SIZE))
    px = image.load()
    for y in range(SIZE):
        for x in range(SIZE):
            px[x, y] = pick(x, y)
    return image


def patches(seed, count, low, high):
    """Matte patches over a wrapping tile: a tone offset per texel, from a few overlapping ragged rectangles."""
    rng = random.Random(seed)
    field = [[0] * SIZE for _ in range(SIZE)]
    for _ in range(count):
        cx, cy = rng.randrange(SIZE), rng.randrange(SIZE)
        width, height, tone = rng.randint(3, 7), rng.randint(2, 3), rng.choice((low, high))
        for dy in range(height):
            inset, tail = rng.randint(0, 2), rng.randint(0, 2)
            for dx in range(inset, width - tail):
                field[(cy + dy) % SIZE][(cx + dx) % SIZE] = tone
    return field


# mortar, then the brick from its shadow to its lit edge: the fire brick item's clay, paler and yellower toward the light
FIRE = art.ramp("3f1f1e 6b3529 8a4632 a65a3b bd6f47 d28a59 e6ab78")


def fire_bricks():
    # Each 16x16 quarter holds two bricks, lying in one and standing in the next
    tones = {(0, 0, 0): 3, (0, 0, 1): 4, (1, 0, 0): 4, (1, 0, 1): 3, (0, 1, 0): 3, (0, 1, 1): 4, (1, 1, 0): 4, (1, 1, 1): 3}
    field = patches(11, 22, -1, 1)

    def pick(x, y):
        qx, qy = x // 16, y // 16
        standing = (qx + qy) % 2 == 1
        along, across = (y % 16, x % 16) if standing else (x % 16, y % 16)
        brick, depth = across // 8, across % 8
        if along == 15 or depth == 7:
            return FIRE[0]
        base = tones[qx, qy, brick]
        # Lit along its top and left, in shadow along its bottom and right, whichever way it lies
        bx, by = (depth, along) if standing else (along, depth)
        end_x, end_y = (6, 14) if standing else (14, 6)
        if by == 0 or bx == 0:
            return FIRE[min(6, base + (2 if by == 0 and bx < end_x - 2 else 1))]
        if by == end_y or bx == end_x:
            return FIRE[base - 2 if by == end_y else base - 1]
        return FIRE[max(1, min(5, base + field[y][x]))]

    return tile(pick)


# The bronze of the metal plate sprites (tools/generate-metal-plate-sprites.py): outline, dark line, sheet, shine, rim
BRONZE = art.ramp("45240e 5f3c15 906023 b37b2f cf9c49 f0c468")


def bronze_plating():
    def pick(x, y):
        edge = min(x, y, SIZE - 1 - x, SIZE - 1 - y)
        if edge == 0:
            # The seam darkens from the top to the bottom
            return BRONZE[1] if y < 20 else BRONZE[0]
        near_lit, near_low = x + y < 30, x + y > 34
        if edge == 1:
            if y == 1 or x == 1:
                return BRONZE[5] if near_lit else BRONZE[3]
            return BRONZE[5] if x + y > 48 else BRONZE[2]
        for rx, ry in ((4, 4), (26, 4), (4, 26), (26, 26)):
            dx, dy = x - rx, y - ry
            if (dx, dy) == (0, 0) or (dx, dy) == (1, 0):
                return BRONZE[5 if dx == 0 else 4]
            if 0 <= dx <= 1 and dy == 1:
                return BRONZE[2]
        band = x + y
        if band == 29:
            return BRONZE[2]
        # A 1 px streak that stops short of the edges, thinning out at both ends
        if band == 20 and 6 <= x <= 14 and x not in (7, 13):
            return BRONZE[5]
        if band == 47 and 20 <= x <= 27 and x not in (21, 26):
            return BRONZE[5]
        if 14 <= band < 29 or 43 <= band < 51:
            return BRONZE[4]
        return BRONZE[3]

    return tile(pick)


def coke_oven_sheet():
    # Bands two texels wide a step apart, wrapping at the tile's edge, so any crop of it is one calm sheet
    def pick(x, y):
        band = (x + y) % SIZE
        if band in (3, 24) and (x * 5 + y) % 16 < 9:
            return BRONZE[5] if band == 3 else BRONZE[2]
        return BRONZE[4] if band < 10 or 27 <= band else BRONZE[3]

    return tile(pick)


def coke_oven_band():
    # Four straps to a tile, 8 texels each, so a strap of the model's height shows a whole one
    def pick(x, y):
        row = y % 8
        if row == 7:
            return BRONZE[0]
        if row == 0:
            return BRONZE[5] if x % 16 in (2, 3, 4, 5, 6, 7, 9) else BRONZE[4]
        if row in (3, 4) and x % 16 in (11, 12):
            return BRONZE[5] if (row, x % 16) == (3, 11) else BRONZE[1] if (row, x % 16) == (4, 12) else BRONZE[4]
        if row == 6:
            return BRONZE[2]
        return BRONZE[4] if 2 <= (x + row) % 16 <= 6 else BRONZE[3]

    return tile(pick)


CREOSOTE = art.ramp("1e1e10 262512 2f2d15 3a3719 4b4622")


def creosote_still():
    waves = [(1, 2, 0.4, 1.0), (2, -1, 1.9, 0.9), (3, 2, 2.6, 0.55), (-2, 4, 0.9, 0.45)]

    def pick(x, y):
        value = sum(amp * math.sin(2 * math.pi * (fx * x + fy * y) / SIZE + phase) for fx, fy, phase, amp in waves)
        step = 4 if value > 2.3 else 3 if value > 1.6 else 2 if value > 0.0 else 1 if value > -1.7 else 0
        return CREOSOTE[step]

    return tile(pick)


# seam, then the boards: soaked wood, a brown gone nearly black whose lights turn olive
TREATED = art.ramp("120e09 20190f 2e2516 3c311e 4b3f28 5e5335")


def treated_planks():
    boards = [(0, 8, 21), (8, 16, 6), (16, 24, 27), (24, 32, 13)]
    tones = [3, 2, 3, 2]
    rng = random.Random(5)
    grain = {}
    for index, (top, _, joint) in enumerate(boards):
        for _ in range(7):
            row, start, length, tone = top + rng.randint(2, 5), rng.randrange(SIZE), rng.randint(5, 13), rng.choice((-1, -1, 1))
            for step in range(length):
                grain[(start + step) % SIZE, row] = tone

    def pick(x, y):
        index = y // 8
        top, bottom, joint = boards[index]
        row = y - top
        if row == 7 or x == joint:
            return TREATED[0]
        after = (x - joint) % SIZE
        base = tones[index] + (1 if after < 14 and index % 2 == 0 else 0)
        # A nail each side of the joint
        if row == 3 and after in (3, SIZE - 3):
            return TREATED[0]
        if row == 2 and after in (3, SIZE - 3):
            return TREATED[5]
        if row == 0:
            return TREATED[min(5, base + (1 if after % 11 < 8 else 0))]
        if row == 6:
            return TREATED[max(1, base - 1)]
        return TREATED[max(1, min(4, base + grain.get((x, y), 0)))]

    return tile(pick)


def outputs():
    return [(os.path.join(art.BLOCKS, name + ".png"), paint()) for name, paint in (
        ("fire_bricks", fire_bricks), ("bronze_plating", bronze_plating), ("coke_oven_sheet", coke_oven_sheet),
        ("coke_oven_band", coke_oven_band), ("creosote_still", creosote_still), ("treated_planks", treated_planks))]


if __name__ == "__main__":
    sys.exit(art.run(outputs(), sys.argv))
