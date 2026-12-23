"""Deterministic generator of the crystal staff's inventory icon and its glow mask (placeholder art, USER_TODO.md).

Writes, under OpenGLTest/assets/textures:
  items/crystal_staff.png           the 32x32 icon
  items_emissive/crystal_staff.png  what glows of a flat copy lying in a station

The icon shows the staff its held model is (assets/models/item/crystal_staff.bbmodel, built in Blockbench): a dark
turned shaft with gold bands and a teal leather grip, a four-armed gold claw and the crystal floating in it. It lies on
the icon's diagonal, head to the top right, like every tool sprite. The palette is the model's own ramps.

The wooden staff's icon is hand-drawn: never write it from a script.

Run from the repo root:
    python -I tools/generate-staff-sprites.py           (writes the two files)
    python -I tools/generate-staff-sprites.py --check   (exit 1 if any file differs)
"""
import io
import os
import sys

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TEXTURES = os.path.join(ROOT, "OpenGLTest", "assets", "textures")
SIZE = 32

OUTLINE_DARK = (18, 14, 28)
EBONY = [(26, 22, 38), (42, 34, 56), (63, 51, 80), (90, 74, 108), (122, 106, 140)]
GOLD = [(52, 28, 24), (90, 50, 32), (135, 82, 42), (182, 124, 52), (216, 165, 72), (246, 220, 132)]
GRIP = [(18, 48, 58), (28, 74, 84), (44, 106, 112), (74, 148, 144)]
GEM = [(42, 42, 122), (47, 98, 184), (54, 168, 224), (124, 230, 242), (210, 251, 244), (255, 255, 255)]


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


def crystal():
    s = Sprite()

    def bands(i):
        if i in (0, 1):
            return GOLD[4], GOLD[3], GOLD[1]            # the ferrule
        if i in (6, 12):
            return GOLD[5], GOLD[3], GOLD[1]            # the two bands
        if 6 < i < 12:
            return (GRIP[3], GRIP[2], GRIP[0]) if i % 2 else (GRIP[2], GRIP[1], GRIP[0])
        return None

    s.shaft(3, 28, 19, 12, EBONY[4], EBONY[2], EBONY[0], bands)
    # the collar, then the claw's four arms round the floating crystal
    s.rows(18, 9, [
        "..54.",
        ".5432",
        "54321",
        ".321.",
    ], {"1": GOLD[0], "2": GOLD[1], "3": GOLD[2], "4": GOLD[3], "5": GOLD[5]})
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
    ], {"2": GOLD[1], "3": GOLD[2], "4": GOLD[3], "5": GOLD[5]})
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
    icon, mask = crystal().images()
    files.append((os.path.join(TEXTURES, "items", "crystal_staff.png"), png(icon)))
    files.append((os.path.join(TEXTURES, "items_emissive", "crystal_staff.png"), png(mask)))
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
