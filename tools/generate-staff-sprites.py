"""Deterministic generator of the two staffs' inventory icons and their glow masks (placeholder art, USER_TODO.md).

Writes, under OpenGLTest/assets/textures:
  items/wooden_staff.png, items/crystal_staff.png                    the 32x32 icons
  items_emissive/wooden_staff.png, items_emissive/crystal_staff.png  what glows of a flat copy lying in a station

The icons show the staffs their held models are (assets/models/item/<name>.bbmodel, built in Blockbench): the wooden
one a crooked branch bound with cord, a veined stone wedged in its fork and a bone-and-feather charm; the crystal one
a dark turned shaft with steel bands and a leather grip, a four-armed steel claw and the crystal floating in it. Each
lies on the icon's diagonal, head to the top right, like every tool sprite. Palettes are the models' own ramps.

Run from the repo root:
    python -I tools/generate-staff-sprites.py           (writes the four files)
    python -I tools/generate-staff-sprites.py --check   (exit 1 if any file differs)
"""
import io
import os
import sys

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TEXTURES = os.path.join(ROOT, "OpenGLTest", "assets", "textures")
SIZE = 32

OUTLINE_WOOD = (36, 24, 16)
OAK = [(58, 38, 24), (86, 58, 34), (116, 82, 48), (146, 108, 66), (176, 138, 90)]
CORD = [(92, 70, 40), (134, 106, 62), (172, 144, 92), (204, 180, 128)]
STONE = [(52, 60, 70), (78, 90, 102), (108, 122, 134), (142, 156, 166), (178, 190, 196)]
VEIN = [(60, 150, 170), (120, 214, 226), (206, 246, 248)]
BONE = [(150, 140, 116), (196, 188, 160), (232, 226, 204)]
FEATHER = [(96, 34, 30), (150, 52, 40), (198, 84, 56)]

OUTLINE_DARK = (18, 14, 24)
EBONY = [(30, 22, 34), (48, 34, 50), (70, 50, 68), (96, 70, 88), (124, 96, 112)]
STEEL = [(40, 46, 58), (66, 76, 92), (98, 110, 128), (134, 146, 162), (172, 182, 194), (208, 216, 224)]
LEATHER = [(64, 34, 26), (98, 54, 36), (134, 78, 48), (166, 106, 68)]
GEM = [(18, 70, 110), (28, 124, 168), (56, 184, 214), (124, 232, 240), (206, 250, 250), (255, 255, 255)]


class Sprite:
    def __init__(self):
        self.px = {}
        self.glow = set()

    def put(self, x, y, color, glow=False):
        if 0 <= x < SIZE and 0 <= y < SIZE:
            self.px[(x, y)] = color
            if glow:
                self.glow.add((x, y))
            else:
                self.glow.discard((x, y))

    def rows(self, x, y, rows, palette, glow=""):
        """Stamps text rows at (x, y): each character is a palette key, '.' leaves the texel alone."""
        for dy, row in enumerate(rows):
            for dx, ch in enumerate(row):
                if ch != ".":
                    self.put(x + dx, y + dy, palette[ch], ch in glow)

    def shaft(self, x0, y0, x1, y1, lit, mid, dark, band=None):
        """A three-texel diagonal band from the lower left (x0, y0) up to (x1, y1): lit on its upper edge."""
        steps = max(abs(x1 - x0), abs(y1 - y0))
        for i in range(steps + 1):
            x = round(x0 + (x1 - x0) * i / steps)
            y = round(y0 + (y1 - y0) * i / steps)
            l, m, d = band(i) if band and band(i) else (lit, mid, dark)
            self.put(x, y - 1, l)
            self.put(x, y, m)
            self.put(x + 1, y, m)
            self.put(x + 1, y + 1, d)

    def outline(self, color):
        """One texel of outline round the finished silhouette."""
        edge = set()
        for (x, y) in self.px:
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                p = (x + dx, y + dy)
                if p not in self.px and 0 <= p[0] < SIZE and 0 <= p[1] < SIZE:
                    edge.add(p)
        for p in edge:
            self.px[p] = color

    def images(self):
        icon = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
        mask = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 255))
        for (x, y), c in self.px.items():
            icon.putpixel((x, y), c + (255,))
        for p in self.glow:
            mask.putpixel(p, (255, 0, 0, 255))
        return icon, mask


def wooden():
    s = Sprite()
    # the crooked branch: a straight foot, a knee to the left, then back over the foot's line to the fork
    s.shaft(3, 28, 11, 20, OAK[4], OAK[2], OAK[1])
    s.shaft(11, 20, 13, 14, OAK[3], OAK[2], OAK[0])
    s.shaft(13, 14, 20, 9, OAK[4], OAK[3], OAK[1])
    # the grip's cord, wound across the shaft
    for i, (x, y) in enumerate(((6, 24), (7, 23), (8, 22))):
        s.rows(x, y, ["a.", "ba", ".b"], {"a": CORD[3], "b": CORD[1 + i % 2]})
    # a stub of a twig at the knee
    s.rows(14, 17, ["a.", ".b"], {"a": OAK[3], "b": OAK[1]})
    # the fork cradling the stone, bound with cord below it
    s.rows(18, 8, ["c.c", "bcb", ".b."], {"b": CORD[1], "c": CORD[3]})
    s.rows(19, 3, [
        "..o....",
        ".o.....",
        "o......",
        "o...o..",
        ".o.o...",
    ], {"o": OAK[3]})
    s.rows(21, 1, [
        ".4433.",
        "44v332",
        "43v322",
        "33v221",
        "3322v1",
        ".2211.",
    ], {"1": STONE[0], "2": STONE[1], "3": STONE[2], "4": STONE[4], "v": VEIN[1]}, glow="v")
    # the charm: a cord from the binding, a bone and a feather
    s.rows(22, 11, ["c", "c", "c"], {"c": CORD[2]})
    s.rows(21, 14, ["hh", "bh", "bb"], {"h": BONE[2], "b": BONE[1]})
    s.rows(21, 17, ["f.", "rf", "rf", ".r"], {"f": FEATHER[2], "r": FEATHER[1]})
    s.outline(OUTLINE_WOOD)
    return s


def crystal():
    s = Sprite()

    def bands(i):
        if i in (0, 1):
            return STEEL[4], STEEL[3], STEEL[1]            # the ferrule
        if i in (6, 12):
            return STEEL[5], STEEL[3], STEEL[1]            # the two bands
        if 6 < i < 12:
            return (LEATHER[3], LEATHER[2], LEATHER[0]) if i % 2 else (LEATHER[2], LEATHER[1], LEATHER[0])
        return None

    s.shaft(3, 28, 19, 12, EBONY[4], EBONY[2], EBONY[0], bands)
    # the collar, then the claw's four arms round the floating crystal
    s.rows(18, 9, [
        "..54.",
        ".5432",
        "54321",
        ".321.",
    ], {"1": STEEL[0], "2": STEEL[1], "3": STEEL[2], "4": STEEL[3], "5": STEEL[5]})
    s.rows(17, 1, [
        "......5444....",
        ".....5....3...",
        "....5......3..",
        "...5........2.",
        "..5.........2.",
        ".4..........2.",
        "4..........2..",
        "4.........2...",
        ".3......22....",
        "..3..22.......",
    ], {"2": STEEL[1], "3": STEEL[2], "4": STEEL[3], "5": STEEL[5]})
    s.rows(22, 2, [
        "...65..",
        "..6543.",
        ".65432.",
        "654321.",
        ".54321.",
        "..321..",
        "...1...",
    ], {"1": GEM[0], "2": GEM[1], "3": GEM[2], "4": GEM[3], "5": GEM[4], "6": GEM[5]}, glow="123456")
    s.outline(OUTLINE_DARK)
    return s


def png(image):
    buffer = io.BytesIO()
    image.save(buffer, "PNG")
    return buffer.getvalue()


def outputs():
    files = []
    for name, build in (("wooden_staff", wooden), ("crystal_staff", crystal)):
        icon, mask = build().images()
        files.append((os.path.join(TEXTURES, "items", name + ".png"), png(icon)))
        files.append((os.path.join(TEXTURES, "items_emissive", name + ".png"), png(mask)))
    return files


def main():
    check = "--check" in sys.argv
    stale = 0
    for path, data in outputs():
        if check:
            if not os.path.exists(path) or open(path, "rb").read() != data:
                print("differs:", os.path.relpath(path, ROOT))
                stale += 1
            continue
        with open(path, "wb") as out:
            out.write(data)
        print("wrote", os.path.relpath(path, ROOT))
    sys.exit(1 if stale else 0)


if __name__ == "__main__":
    main()
