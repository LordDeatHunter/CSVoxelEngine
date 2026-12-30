"""The provision crate's four 32 px tiles (blocks/storage/crate_provision_*.png).

An open-slatted crate of pale willow under a linen cloth: the food shows between the slats, so it reads as the larder
crate next to the closed brown ones. The model is models/block/crate.json, whose faces crop these tiles: a side shows
columns 2..29 (rows 0..7 the lid's edge, 8..31 the body); the lid's top columns and rows 3..28; the inside
(the body's top, seen under an askew lid) columns and rows 2..29. Run from the repository root.
"""
from pathlib import Path

from PIL import Image

OUT = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "blocks" / "storage"
SIZE = 32


def ramp(*colors):
    return [tuple(int(c[i:i + 2], 16) for i in (0, 2, 4)) + (255,) for c in colors]


# Each ramp runs dark to light
WOOD = ramp("5a4630", "7d6640", "a08a58", "c0ab72", "d9c890", "eee0ae")
DARK = ramp("17100c", "251a12", "35261a", "473322")
APPLE = ramp("5c1018", "8e1c1e", "c1342a", "e8604a", "f8a286")
BREAD = ramp("5e3012", "8c4e1c", "b8742a", "d99c44", "f0c676")
LINEN = ramp("7a6e5c", "a39680", "c6bba2", "e2dabf", "f6f1dc")
RED = ramp("6e1a20", "962a2c", "b84038", "d4604c")
LEAF = ramp("1f4018", "356624", "549034", "86bc4c")
MEAT = ramp("46141a", "76262a", "a4413a", "c9685a", "ecd6bc")
CHEESE = ramp("8a5a10", "bc8a1c", "e4b834", "f8dc6c")


def grain(x, y, salt):
    """Streaks along a board: -1, 0 or 1 steps of shade, in runs, never single-pixel noise."""
    run = (x + (y * 7 + salt * 13) % 11) // 5
    h = (run * 73856093 ^ y * 19349663 ^ salt * 83492791) & 0xffff
    return (-1, 0, 0, 0, 1)[h % 5]


class Tile:
    def __init__(self):
        self.im = Image.new("RGBA", (SIZE, SIZE), DARK[1])

    def px(self, x, y, color):
        if 0 <= x < SIZE and 0 <= y < SIZE:
            self.im.putpixel((x, y), color)

    def rect(self, x0, y0, x1, y1, color):
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                self.px(x, y, color)

    def board(self, x0, y0, x1, y1, salt, vertical=False, base=3):
        """A board lit from the top left: a bright upper edge, a shaded lower one and grain along its length."""
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                along, across, lo, hi = (y, x, x0, x1) if vertical else (x, y, y0, y1)
                shade = base + grain(along, across, salt)
                if across == lo:
                    shade = base + 2
                elif across == hi:
                    shade = base - 2
                self.px(x, y, WOOD[max(0, min(len(WOOD) - 1, shade))])

    def nail(self, x, y):
        self.px(x, y, WOOD[0])
        self.px(x + 1, y + 1, WOOD[5])

    def ball(self, cx, cy, rx, ry, colors):
        """A rounded thing lit from the top left, with a dark rim underneath."""
        for y in range(cy - ry, cy + ry + 1):
            for x in range(cx - rx, cx + rx + 1):
                nx, ny = (x - cx) / (rx + .35), (y - cy) / (ry + .35)
                r = nx * nx + ny * ny
                if r > 1:
                    continue
                light = -(nx * .6 + ny * .8)
                i = 2 + (1 if light > .25 else 0) + (1 if light > .65 else 0) - (1 if light < -.25 else 0)
                if r > .62 and light < -.45:
                    i = 0
                self.px(x, y, colors[max(0, min(len(colors) - 1, i))])

    def apple(self, cx, cy):
        self.ball(cx, cy, 2, 2, APPLE)
        self.px(cx - 1, cy - 1, APPLE[4])
        self.px(cx, cy - 3, DARK[3])
        self.px(cx + 1, cy - 3, LEAF[3])

    def loaf(self, cx, cy, rx=4, ry=2):
        self.ball(cx, cy, rx, ry, BREAD)
        for x in range(cx - rx + 2, cx + rx - 1, 3):
            self.px(x, cy - 1, BREAD[4])
            self.px(x + 1, cy - 2, BREAD[1])

    def ham(self, cx, cy):
        self.ball(cx, cy, 3, 3, MEAT[:4])
        self.rect(cx + 2, cy - 3, cx + 3, cy - 3, MEAT[4])
        self.px(cx + 4, cy - 4, MEAT[4])
        self.px(cx - 1, cy - 1, MEAT[4])

    def sack(self, cx, cy, rx=3, ry=3):
        self.ball(cx, cy, rx, ry, LINEN)
        self.rect(cx - 1, cy - ry - 1, cx + 1, cy - ry - 1, LINEN[2])
        self.rect(cx - 1, cy - ry, cx + 1, cy - ry, RED[1])

    def cheese(self, x, y):
        self.rect(x, y, x + 5, y + 3, CHEESE[2])
        self.rect(x, y, x + 5, y, CHEESE[3])
        self.rect(x, y + 3, x + 5, y + 3, CHEESE[1])
        self.px(x + 2, y + 2, CHEESE[0])
        self.px(x + 4, y + 1, CHEESE[1])

    def save(self, name):
        self.im.save(OUT / f"crate_provision_{name}.png")


def lid_edge(t):
    """The lid's rim: a plank with the cloth hanging over it in scallops."""
    t.board(0, 0, 31, 7, 1)
    t.rect(0, 3, 31, 3, WOOD[1])
    for x in range(SIZE):
        drop = (0, 1, 2, 2, 1, 0, 0, 0)[x % 8]
        for y in range(4):
            t.px(x, y, (LINEN[4], LINEN[3], LINEN[3], LINEN[2])[y])
        t.px(x, 4, LINEN[4])
        t.px(x, 5, RED[2] if x % 4 < 2 else LINEN[3])
        for k in range(drop):
            t.px(x, 6 + k, LINEN[2 - k])


def body(t):
    """Two open gaps between three slats, posts at the corners."""
    t.rect(0, 8, 31, 31, DARK[1])
    t.rect(0, 9, 31, 9, DARK[0])
    t.rect(0, 19, 31, 19, DARK[0])


def frame(t):
    for y0, y1, salt in ((15, 18, 3), (25, 30, 4)):
        t.board(0, y0, 31, y1, salt)
        t.rect(0, y1 + 1, 31, y1 + 1, DARK[0])
    t.board(0, 8, 31, 8, 2, base=2)
    for x0 in (2, 26):
        t.board(x0, 8, x0 + 3, 31, 5 + x0, vertical=True, base=2)
        for y in (16, 27):
            t.nail(x0 + 1, y)


def side():
    t = Tile()
    body(t)
    for x, y in ((9, 13), (14, 12), (19, 13)):
        t.apple(x, y)
    t.sack(23, 13, 2, 2)
    t.loaf(11, 22)
    t.loaf(21, 23, 4, 2)
    frame(t)
    lid_edge(t)
    return t


def front():
    t = Tile()
    body(t)
    t.loaf(10, 12)
    t.loaf(21, 13)
    t.ham(10, 22)
    for x, y in ((18, 23), (23, 22)):
        t.apple(x, y)
    frame(t)
    # A linen label tied to the slats, a wheat ear stitched on it
    t.rect(11, 14, 20, 27, LINEN[3])
    t.rect(11, 14, 20, 14, LINEN[4])
    t.rect(20, 15, 20, 27, LINEN[1])
    t.rect(12, 27, 20, 27, LINEN[1])
    t.rect(11, 28, 20, 28, WOOD[0])
    for x in (12, 19):
        t.px(x, 15, DARK[3])
    t.rect(15, 18, 16, 25, BREAD[1])
    for y in (17, 20, 23):
        t.rect(13, y, 14, y + 1, BREAD[2])
        t.rect(17, y, 18, y + 1, BREAD[3])
        t.px(13, y, BREAD[3])
        t.px(18, y + 1, BREAD[1])
    t.rect(15, 16, 16, 17, BREAD[3])
    lid_edge(t)
    return t


def top():
    """The lid: pale boards with a checked cloth thrown cornerwise over them, a loaf on it."""
    t = Tile()
    for i, y in enumerate((3, 9, 16, 22)):
        t.board(0, y, 31, y + (6 if y in (9, 22) else 5), 7 + i)
        t.rect(0, y, 31, y, WOOD[1])
    for y in (5, 25):
        for x in (4, 26):
            t.nail(x, y)
    for y in range(3, 29):
        for x in range(3, 29):
            d = abs(x - 15.5) + abs(y - 15.5)
            if d > 12:
                if d <= 13.5 and y > 15:
                    t.px(x, y, WOOD[1])
                continue
            stripes = ((x // 3) % 2) + ((y // 3) % 2)
            color = (LINEN[3], RED[3], RED[1])[stripes]
            if d > 11:
                color = LINEN[4] if y < 16 else LINEN[1]
            t.px(x, y, color)
    t.loaf(15, 15, 6, 4)
    return t


def inside():
    """The stores packed in straw, seen where the lid lies askew."""
    t = Tile()
    t.rect(0, 0, 31, 31, DARK[2])
    for i in range(46):
        x, y = (i * 13 + 3) % 30, (i * 7 + i // 5 + 2) % 30
        for k in range(3):
            t.px(x + k, y + (k if i % 2 else -k) // 2, WOOD[2 + i % 3])
    t.loaf(9, 7, 5, 3)
    t.loaf(10, 13, 4, 2)
    t.sack(22, 8, 4, 4)
    for x, y in ((18, 16), (23, 17), (21, 21), (26, 22), (17, 22)):
        t.apple(x, y)
    t.ham(8, 22)
    t.cheese(12, 24)
    t.sack(24, 27, 3, 2)
    for i in range(32):
        for x, y in ((i, 0), (i, 1), (0, i), (1, i), (i, 30), (i, 31), (30, i), (31, i)):
            t.px(x, y, WOOD[1])
    return t


for name, draw in (("side", side), ("front", front), ("top", top), ("inside", inside)):
    draw().save(name)
