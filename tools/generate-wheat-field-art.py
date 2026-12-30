"""Writes the wild wheat fields' tiles (WorldGen/Features/WheatFields): the standing wheat and the goldenrod of their
patches, and how a stretch of each looks from above, which the far LOD and the map show (a block's farTop).

    python tools/generate-wheat-field-art.py [out folder]
"""
import random
import sys
from pathlib import Path

from PIL import Image

SIZE = 32


def ramp(hexes):
    return [tuple(bytes.fromhex(h)) + (255,) for h in hexes.split()]


# Paler than the ripe crop's golds (wheat_stage3), which burn orange over a whole field, with an olive depth
WHEAT = ramp("5e5a26 877431 b0983f d0b752 e6d074 f6eaa4")
# Deeper and warmer than the wheat, so a patch stands out of a field
ROD = ramp("6b4a0a 9a7209 c99a0c ebc11c fae256")
LEAF = ramp("29462e 396037 55803e 789e46")

# An ear leaning right, lit from the left, its beard at the top: steps of WHEAT
EAR = ["..5..", ".45..", ".4.3.", "3542.", ".453.", "3542.", ".432.", ".32.."]
EAR_BACK = ["..3..", ".34..", ".3.2.", "2431.", ".342.", "2431.", ".32..", ".21.."]

# A plume: florets crowd the upper side of an arching tip, darker under it. Steps of ROD
PLUME = [
    ".....34...",
    "...4.43...",
    "..443.321.",
    ".3.4431...",
    "443.32143.",
    ".33244321.",
    "3.4432.210",
    "443321431.",
    ".32.33210.",
    "..433210..",
    "...3210...",
    "....21....",
]
SPRAY = [
    "...4...",
    ".4.33..",
    "443.21.",
    ".334431",
    "4.33210",
    ".34321.",
    "..3210.",
    "...21..",
]


class Tile:
    def __init__(self, fill=(0, 0, 0, 0)):
        self.image = Image.new("RGBA", (SIZE, SIZE), fill)
        self.px = self.image.load()

    def put(self, x, y, color, wrap=False):
        if wrap:
            x, y = x % SIZE, y % SIZE
        if 0 <= x < SIZE and 0 <= y < SIZE:
            self.px[x, y] = color

    def lay(self, rows, x, y, colors, flip=False, wrap=False):
        for dy, row in enumerate(rows):
            for dx, step in enumerate(row[::-1] if flip else row):
                if step != ".":
                    self.put(x + dx, y + dy, colors[int(step)], wrap)


def stalk(tile, x, top, colors, bend=0):
    """A stalk from the ground up to row top, stepping bend columns aside near the top; darker toward the ground."""
    for y in range(SIZE - 1, top - 1, -1):
        depth = (SIZE - 1 - y) / (SIZE - 1 - top)
        aside = bend if depth > 0.6 else 0
        tile.put(x + aside, y, colors[0 if depth < 0.3 else 1 if depth < 0.65 else 2])


def wheat():
    tile = Tile()
    # The depth of the stand: dim stalks close together, so that no ground shows between the front ones
    for x in range(SIZE):
        if x % 3 == 2:
            continue
        top = 13 + (x * 7 % 5)
        for y in range(top, SIZE):
            tile.put(x, y, WHEAT[1 if x % 3 == 0 and y < 26 else 0])
    # The back row, a shade down, in the gaps of the front one
    for x, top in ((4, 9), (10, 7), (16, 10), (22, 7), (28, 9)):
        stalk(tile, x, top + 6, [WHEAT[0], WHEAT[1], WHEAT[2]])
        tile.lay(EAR_BACK, x - 2, top - 2, WHEAT, flip=x % 4 == 0)
    front = ((1, 7, 0), (7, 4, 1), (13, 6, 0), (18, 2, 1), (25, 4, 0), (30, 8, 0))
    for x, top, bend in front:
        stalk(tile, x, top + 6, [WHEAT[2], WHEAT[3], WHEAT[3]], bend)
        tile.lay(EAR, x + bend - 2, top - 1, WHEAT, flip=x in (13, 30))
    # Blades folding off the stalks, lit on their upper edge
    for x, y, d in ((1, 23, 1), (7, 21, -1), (13, 24, 1), (18, 20, 1), (25, 22, -1), (30, 25, -1), (18, 27, -1), (7, 28, 1),
                    (4, 17, 1), (22, 16, 1), (11, 18, -1)):
        for k, dy in enumerate((0, -1, -1, 0, 1)):
            tile.put(x + d * (k + 1), y + dy, WHEAT[4 if k in (1, 2) else 3 if k == 0 else 2])
    return tile.image


def goldenrod():
    tile = Tile()
    stems = ((6, 13, -1), (15, 6, 0), (24, 11, 1), (11, 17, 0), (20, 17, 0))
    for x, top, lean in stems:
        for y in range(top, SIZE):
            up = (SIZE - 1 - y) / (SIZE - 1 - top)
            tile.put(x + (lean if up > 0.55 else 0), y, LEAF[0 if up < 0.25 else 1 if up < 0.6 else 2])
    # Narrow leaves in pairs up the stems, lit from the left
    for x, y in ((6, 28), (6, 24), (6, 20), (15, 29), (15, 25), (15, 21), (24, 27), (24, 23), (24, 19), (11, 26), (11, 22),
                 (20, 28), (20, 22), (2, 30), (28, 30)):
        for d in (-1, 1):
            tile.put(x + d, y, LEAF[1])
            tile.put(x + 2 * d, y - 1, LEAF[3 if d < 0 else 2])
            tile.put(x + 3 * d, y - 1, LEAF[3 if d < 0 else 1])
            tile.put(x + 4 * d, y, LEAF[2 if d < 0 else 0])
    tile.lay(SPRAY, 8, 12, ROD)
    tile.lay(SPRAY, 17, 12, ROD, flip=True)
    tile.lay(PLUME, 0, 6, ROD)
    tile.lay(PLUME, 21, 4, ROD, flip=True)
    tile.lay(PLUME, 10, 0, ROD)
    tile.lay(SPRAY, 12, 7, ROD, flip=True)
    return tile.image


def from_above(ground, tuft, shades, seed, green=()):
    """A stand seen from above: tufts scattered over its shaded depth, the farther ones first, wrapping so it tiles."""
    rng = random.Random(seed)
    tile = Tile(ground)
    spots = sorted((y * 4 + rng.randrange(4), x * 4 + rng.randrange(4)) for y in range(8) for x in range(8))
    for y, x in spots:
        colors = shades[rng.randrange(len(shades))]
        if green and rng.random() < 0.14:
            colors = green
        tile.lay(tuft, x, y, colors, flip=rng.random() < 0.5, wrap=True)
    return tile.image


def wheat_top():
    tuft = [".32.", "3432", "2321", ".10."]
    light, dim = WHEAT[1:6], WHEAT[1:5] + WHEAT[4:5]
    return from_above(WHEAT[1], tuft, [light, light, dim], 5)


def goldenrod_top():
    tuft = [".43.", "4432", "3321", ".21."]
    return from_above(ROD[1], tuft, [ROD], 9, LEAF + LEAF[3:])


def main():
    default = Path(__file__).resolve().parent.parent / "OpenGLTest/assets/textures/blocks/plants"
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else default
    for name, image in (("field_wheat", wheat()), ("goldenrod", goldenrod()),
                        ("wheat_field_top", wheat_top()), ("goldenrod_field_top", goldenrod_top())):
        image.save(out / f"{name}.png")


if __name__ == "__main__":
    main()
