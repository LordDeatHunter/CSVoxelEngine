"""Paints the desert pyramid's mural and cuts it into its four block tiles.

One 64 x 64 painting in a sunk field: the sandworm rears out of the dunes with its petals open at a dragonfly, which is what
calls it (the dragonfly wing). Written as pyramid_mural_top_left, _top_right, _bottom_left and _bottom_right, 32 x 32 each and mirrored,
as a block's side shows them.
The stone takes the shades of pyramid_bricks.png, the paint those of the carved bricks and the coffins; the signs are invented.

    python tools/generate-pyramid-mural-tiles.py [sheet.png]    # a sheet: also writes the whole painting enlarged 10 times
"""
import math
import os
import sys

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "OpenGLTest", "assets", "textures", "blocks")
SIZE = 64


def rgb(text):
    return tuple(int(text[i:i + 2], 16) for i in (0, 2, 4))


STONE = {"light": rgb("e6d9b3"), "pale": rgb("d9cca4"), "base": rgb("cec29a"), "mid": rgb("c1b48c"), "low": rgb("b09e72"),
         "dark": rgb("968058")}
LINE = rgb("5a3a26")
RED, RUST = rgb("9c4a34"), rgb("7a3428")
OCHRE, GOLD, SAND = rgb("b9803a"), rgb("dcaa4a"), rgb("8f5c2e")
BLUE, SKY, NAVY = rgb("3f5f96"), rgb("7fa6bf"), rgb("2c4270")
GREEN = rgb("5d8a5a")
IVORY = rgb("f3e9c8")

pixels = {}


def put(x, y, color):
    if 0 <= x < SIZE and 0 <= y < SIZE:
        pixels[(x, y)] = color


def noise(x, y, salt=0):
    n = (x * 374761393 + y * 668265263 + salt * 2147483647) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((n ^ (n >> 16)) & 0xFFFF) / 65535.0


# --- The stone: a beveled block edge round the four, a frame and the sunk, plastered field ---

FIELD = 7   # the field's first texel; it ends as far from the other side


def stone():
    for y in range(SIZE):
        for x in range(SIZE):
            edge = min(x, y, SIZE - 1 - x, SIZE - 1 - y)
            n = noise(x // 2, y, 1) if noise(x, y, 5) < 0.6 else noise(x, y, 2)
            if edge == 0:
                color = STONE["pale"] if x == 0 or y == 0 else STONE["dark"]
                if x == SIZE - 1 or y == SIZE - 1:
                    color = STONE["dark"]
            elif edge < 3:
                color = STONE["base"] if n < 0.72 else STONE["mid"] if n < 0.9 else STONE["pale"]
            elif edge == 3:
                color = STONE["dark"] if x == 3 or y == 3 else STONE["light"]
            else:
                color = STONE["pale"] if n < 0.62 else STONE["light"] if n < 0.8 else STONE["base"]
            put(x, y, color)


def border():
    # The painted band inside the frame: blocks of blue, gold and red between two lines
    order = (BLUE, BLUE, BLUE, STONE["light"], RED, RED, STONE["light"], GOLD, GOLD, GOLD, STONE["light"], RED, RED, STONE["light"])
    for i in range(4, SIZE - 4):
        for x, y in ((i, 4), (i, 5), (i, SIZE - 5), (i, SIZE - 6), (4, i), (5, i), (SIZE - 5, i), (SIZE - 6, i)):
            put(x, y, order[(i - 4) % len(order)])
    for x, y in [(x, y) for x in (4, 5, SIZE - 6, SIZE - 5) for y in (4, 5, SIZE - 6, SIZE - 5)]:
        put(x, y, GOLD)
    for i in range(6, SIZE - 6):
        for x, y in ((i, 6), (i, SIZE - 7), (6, i), (SIZE - 7, i)):
            put(x, y, LINE)


# --- Figures ---

def dune(x):
    return 49.5 + 1.8 * math.sin(x * 0.21 + 0.6) + 0.8 * math.sin(x * 0.47)


def dunes():
    for x in range(FIELD, SIZE - FIELD):
        top = round(dune(x))
        for y in range(top, SIZE - FIELD):
            depth = y - top
            # Rows of dots under a dark crest, the way such walls paint the desert
            dot = depth % 3 == 0 and (x + depth) % 4 == 0
            put(x, y, LINE if depth == 0 else STONE["light"] if depth == 1 else RED if dot else GOLD)


def spline(points, steps=60):
    path = []
    pts = [points[0], *points, points[-1]]
    for i in range(len(pts) - 3):
        p0, p1, p2, p3 = pts[i:i + 4]
        for s in range(steps):
            t = s / steps
            path.append(tuple(0.5 * (2 * p1[k] + (p2[k] - p0[k]) * t + (2 * p0[k] - 5 * p1[k] + 4 * p2[k] - p3[k]) * t * t
                                     + (3 * p1[k] - p0[k] - 3 * p2[k] + p3[k]) * t ** 3) for k in (0, 1)))
    return path


def body(points, radius, plate, below_sand=True):
    """A ringed body along the points: plates over its back, a pale belly, a dark line round it and between its rings."""
    path = spline(points)
    lengths = [0.0]
    for a, b in zip(path, path[1:]):
        lengths.append(lengths[-1] + math.dist(a, b))
    total = lengths[-1]
    cells = {}
    for y in range(FIELD, SIZE - FIELD):
        for x in range(FIELD, SIZE - FIELD):
            if below_sand and y >= dune(x):
                continue
            i = min(range(len(path)), key=lambda k: (path[k][0] - x) ** 2 + (path[k][1] - y) ** 2)
            d = math.dist(path[i], (x, y))
            r = radius(lengths[i] / total)
            if d > r + 0.5:
                continue
            a, b = path[max(0, i - 2)], path[min(len(path) - 1, i + 2)]
            side = (b[0] - a[0]) * (y - path[i][1]) - (b[1] - a[1]) * (x - path[i][0])
            cells[(x, y)] = (lengths[i], d / max(r, 0.1) * (1 if side > 0 else -1))
    for (x, y), (along, across) in cells.items():
        rim = any((x + dx, y + dy) not in cells and (y + dy < dune(x + dx) - 0.5)
                  for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)))
        ring = (along - across * 0.8) % plate
        if rim or ring < 1.0:
            color = LINE
        elif across > 0.25:
            color = IVORY if ring > 2.0 else STONE["low"]
        elif across > -0.45:
            color = OCHRE
        else:
            color = RED
        put(x, y, color)
    return path


def stamp(left, top, rows, key):
    for dy, row in enumerate(rows):
        for dx, char in enumerate(row):
            if char != "." and char != " ":
                put(left + dx, top + dy, key[char])


KEY = {"#": LINE, "r": RED, "R": RUST, "o": OCHRE, "g": GOLD, "s": SAND, "b": BLUE, "n": NAVY, "k": SKY, "e": GREEN, "w": IVORY,
       "m": STONE["low"]}

# The head from the side, its petals thrown open to the right round a red gullet
HEAD = [
    "..........#####..",
    ".......###ooow##.",
    "....###oooo#w.w#.",
    "..##oorroo#w.....",
    ".#oorrrro#.......",
    "#oorrrr##w.......",
    "#orrrr#RR#w......",
    "#orrr#RRRR#####..",
    "#orr#RRRRRRrrr##.",
    "#orr#RRRRRRrrr##.",
    "#orrr#RRRR#####..",
    "#oorrr#RR#w......",
    "#wooorr##w.......",
    ".#wwooro#........",
    "..##wwooo#w......",
    "....###woo#w.w...",
    ".......###oow#w#.",
    "..........#####..",
]

# From above, as painters of such walls would: every wing in full, the head toward the worm
DRAGONFLY = [
    ".....##....##.....",
    "....#kk#..#kk#....",
    "....#kwk##kwk#....",
    ".....#kwkkwk#.....",
    ".....#kkwwkk#.....",
    ".rr...#kwwk#......",
    "#rr##eee##########",
    "#w#eegeeebbnbbnbb#",
    "#rr##eee##########",
    ".rr...#kwwk#......",
    ".....#kkwwkk#.....",
    ".....#kwkkwk#.....",
    "....#kwk##kwk#....",
    "....#kk#..#kk#....",
    ".....##....##.....",
]

SUN = [
    "..rrr..",
    ".rgggr.",
    "rgggggr",
    "rgggggr",
    "rgggggr",
    ".rgggr.",
    "..rrr..",
]

# Invented signs, each five or six wide
SIGNS = {
    "gate": ["#####", "#.b.#", "#.b.#", "#...#"],
    "water": ["b.b.b.", ".b.b.b"],
    "reed": ["..r", ".r#", "..#", "..#", ".##"],
    "wing": ["bbbb.", ".bbbb", "..bb.", "..#.."],
    "stair": ["....#", "..###", "#####"],
    "coil": [".##.", "#..#", "#.#.", "#..#", ".##."],
}


def signs():
    for left, top, name in ((33, 31, "wing"), (40, 30, "reed"), (45, 31, "gate"),
                            (33, 38, "coil"), (39, 39, "water"), (46, 37, "stair")):
        stamp(left, top, SIGNS[name], KEY)


def wear():
    # Where the paint flaked: small patches of the plaster, a crack; the figures' heads are left whole
    for cx, cy, r in ((9, 47, 1.8), (32, 53, 1.8), (55, 55, 1.8), (28, 38, 1.4), (55, 29, 1.6), (6, 20, 1.8), (43, 5, 1.8)):
        for y in range(SIZE):
            for x in range(SIZE):
                if math.dist((x, y), (cx, cy)) < r * (0.7 + 0.6 * noise(x, y, 9)):
                    put(x, y, STONE["mid"] if noise(x, y, 4) < 0.6 else STONE["base"])


def paint():
    stone()
    border()
    dunes()
    body([(28, 60), (20, 50), (15, 38), (16.5, 26), (24, 19.5)], lambda t: 6.2 - 0.6 * t, 5.0)
    body([(37, 58), (41, 48), (48, 47.5), (52.5, 43), (53.5, 38)], lambda t: 3.9 - 3.3 * t * t, 4.0)
    stamp(19, 10, HEAD, KEY)
    stamp(38, 11, DRAGONFLY, KEY)
    stamp(9, 9, SUN, KEY)
    signs()
    wear()
    image = Image.new("RGBA", (SIZE, SIZE))
    for (x, y), color in pixels.items():
        image.putpixel((x, y), (*color, 255))
    return image


def main():
    mural = paint()
    half = SIZE // 2
    if len(sys.argv) > 1:
        mural.resize((SIZE * 10, SIZE * 10), Image.NEAREST).save(sys.argv[1])
        print(len(set(pixels.values())), "colors")
        return
    for name, x, y in (("top_left", 0, 0), ("top_right", half, 0), ("bottom_left", 0, half), ("bottom_right", half, half)):
        # A block's side shows its tile mirrored
        mural.crop((x, y, x + half, y + half)).transpose(Image.FLIP_LEFT_RIGHT).save(os.path.join(OUT, f"pyramid_mural_{name}.png"))


main()
