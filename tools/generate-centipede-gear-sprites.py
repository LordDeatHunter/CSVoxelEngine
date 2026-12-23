"""Deterministic generator of the centipede hide, leather and armor sprites (placeholder art, in USER_TODO.md).

Writes, under OpenGLTest/assets/textures/items: centipede_hide, salted_centipede_hide, centipede_leather and the five
centipede_<piece> armor icons, all in the centipede skin's own swatches (models/entity/centipede.bbmodel): dark
red-brown plates, amber on some plate edges, near-black gaps.

The armor keeps the silhouette of the matching leather icon and is rebuilt inside it from two kinds of plate, each lit
from the top left: an arched band (a segment whose lower edge curves, overlapping the one below it) and a dome (a
shoulder, a knee, a toe cap, a spine plate). The plates of a piece are listed bottom-up so every plate overlaps the
one under it and throws a dark gap onto it; amber sits only on lit lower edges and is broken into short runs. Legs are
two-texel spurs on the outline. The leather is a folded piece drawn here, covered in rows of scales that turn into the fold; the
hide is the hide's shape in plain drooping segments.

Run from the repo root:
    python -I tools/generate-centipede-gear-sprites.py           (writes the sprites)
    python -I tools/generate-centipede-gear-sprites.py --check   (exit 1 if any file differs)
"""
import os
import sys

from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

# Swatches of the centipede skin. Plates darkest first, then the amber edge's two steps.
INK = art.rgba("171826")
GAP = art.rgba("100612")
PLATE = art.ramp("300c1a 45212f 6d1323 822838 944130")
AMBER = art.ramp("c96632 e8a746")
SALT = art.ramp("9e8d83 e2dbcd f6f0dd")

# Salt crystals on the salted hide: plus-shaped grains (center texels), as on the salted hide.
SALT_GRAINS = ((10, 9), (20, 8), (15, 13), (8, 17), (22, 16), (13, 21), (19, 22), (16, 5))


class Sheet:
    """A piece being painted: its image, the texels inside its outline, and each source texel's light (0..1)."""

    def __init__(self, source_name, ink_ranks=2):
        source = art.load(art.ITEMS, source_name)
        src = source.load()
        shades = sorted({src[x, y] for y in range(32) for x in range(32) if src[x, y][3] > 0}, key=art.luma)
        self.image = Image.new("RGBA", (32, 32), art.CLEAR)
        self.px = self.image.load()
        self.inside = set()
        self.light = {}
        for y in range(32):
            for x in range(32):
                if src[x, y][3] == 0:
                    continue
                rank = shades.index(src[x, y])
                edge = any(not (0 <= x + dx < 32 and 0 <= y + dy < 32) or src[x + dx, y + dy][3] == 0
                           for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)))
                self.light[x, y] = rank / max(1, len(shades) - 1)
                if edge or rank < ink_ranks:    # the source's outline colors, wherever they are used
                    self.px[x, y] = INK
                    continue
                self.inside.add((x, y))
                self.px[x, y] = PLATE[1 + (self.light[x, y] > 0.45) + (self.light[x, y] > 0.75)]

    def darken(self, x0, y0, x1, y1, below):
        """Inks the texels of a rectangle whose source light is under `below` (an opening, a deep fold)."""
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                if (x, y) in self.inside and self.light[x, y] < below:
                    self.px[x, y] = INK
                    self.inside.discard((x, y))

    def band(self, x0, x1, top, bottom, bend, ident, light=None):
        """An arched plate over x0..x1 from `top` down to its lower edge, which sits at `bottom` in the middle and
        `bend` texels higher at both ends (lower, for a negative bend). `light` is the x range the shading runs
        across, the plate's own by default."""
        center, half = (x0 + x1) / 2, max(1.0, (x1 - x0) / 2)
        left, right = light or (x0, x1)
        for x in range(x0, x1 + 1):
            edge = round(bottom - bend * ((x - center) / half) ** 2)
            side = 2 * (x - left) / max(1, right - left) - 1
            base = 3 if side < -0.35 else 2 if side < 0.35 else 1
            for y in range(top, edge + 2):
                if (x, y) not in self.inside:
                    continue
                above = edge - y
                if above == -1:
                    self.px[x, y] = GAP
                elif above == 0:
                    self.px[x, y] = amber(x, ident, side) or PLATE[base - 1]
                elif above == 1:
                    self.px[x, y] = PLATE[base]
                else:
                    self.px[x, y] = PLATE[base + 1 if side < 0.35 else base]

    def dome(self, cx, cy, rx, ry, ident):
        """A rounded plate: lit at the top left, amber along the lit part of its lower rim, a dark gap around it."""
        for y in range(int(cy - ry) - 1, int(cy + ry) + 3):
            for x in range(int(cx - rx) - 1, int(cx + rx) + 3):
                if (x, y) not in self.inside:
                    continue
                nx, ny = (x - cx) / rx, (y - cy) / ry
                reach = nx * nx + ny * ny
                if reach > 1:
                    if ((x - cx) / (rx + 1)) ** 2 + ((y - cy) / (ry + 1)) ** 2 <= 1:
                        self.px[x, y] = GAP
                    continue
                lit = -(nx + ny) / 1.414
                if reach > 0.5 and ny > 0.3:
                    self.px[x, y] = amber(x, ident, nx) or PLATE[1 if nx < 0.3 else 0]
                else:
                    self.px[x, y] = PLATE[4 if lit > 0.45 else 3 if lit > 0.05 else 2 if lit > -0.4 else 1]

    def spur(self, x, y, direction):
        """A short leg outside the outline: two amber texels stepping out and down, inked around."""
        for tx, ty, shade in ((x, y, AMBER[0]), (x + direction, y + 1, AMBER[1])):
            self.px[tx, ty] = shade
        for tx, ty in ((x, y), (x + direction, y + 1)):
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                if 0 <= tx + dx < 32 and 0 <= ty + dy < 32 and self.px[tx + dx, ty + dy][3] == 0:
                    self.px[tx + dx, ty + dy] = INK


def amber(x, ident, side):
    """The amber of a lower edge at x, or None: only on the lit side, in runs of five with gaps of three."""
    run = (x + ident * 3) % 8
    if side >= 0.15 or run >= 5:
        return None
    return AMBER[1] if run == 0 and side < -0.2 else AMBER[0]


def cap():
    sheet = Sheet("leather_cap")
    sheet.darken(8, 16, 23, 27, 0.2)                      # the face opening
    for ident, bottom in enumerate((10, 6)):              # the dome's segments, arched over the skull
        sheet.band(4, 27, 3, bottom, -2.5, ident)
    sheet.band(3, 28, 13, 15, 0, 3)                       # the brow plate
    for ident, cy in enumerate((4.5, 9.0)):               # the crest
        sheet.dome(15.5, cy, 2.0, 1.5, 4 + ident)
    for ident, bottom in enumerate((26, 21)):             # cheek plates either side of the opening
        sheet.band(4, 7, 17, bottom, 0, 7 + ident, light=(4, 27))
        sheet.band(24, 27, 17, bottom, 0, 10 + ident, light=(4, 27))
    sheet.spur(2, 15, -1)                                 # mandibles at the brow's ends
    sheet.spur(29, 15, 1)
    return sheet.image


def tunic():
    sheet = Sheet("leather_tunic")
    sheet.darken(11, 4, 20, 6, 0.4)                       # the collar
    for ident, bottom in enumerate((28, 23, 18, 13)):
        sheet.band(6, 25, 4, bottom, 2, ident)            # belly and chest segments
    sheet.dome(5.0, 13.0, 4.5, 3.5, 6)                    # upper-arm plates under the shoulders
    sheet.dome(26.0, 13.0, 4.5, 3.5, 7)
    sheet.dome(6.0, 8.5, 5.5, 4.5, 8)                     # the shoulders
    sheet.dome(25.0, 8.5, 5.5, 4.5, 9)
    for ident, cy in enumerate((10.5, 15.5, 20.5, 25.5)):
        sheet.dome(15.5, cy, 2.0, 1.5, 10 + ident)        # the spine line
    for y in (18, 23):                                    # legs
        sheet.spur(5, y, -1)
        sheet.spur(26, y, 1)
    return sheet.image


def pants():
    sheet = Sheet("leather_pants")
    for leg, (x0, x1) in enumerate(((5, 14), (17, 26))):
        for ident, bottom in enumerate((27, 23)):         # shin
            sheet.band(x0, x1, 18, bottom, 1, leg * 8 + ident)
        for ident, bottom in enumerate((17, 13)):         # thigh
            sheet.band(x0, x1, 9, bottom, 1, leg * 8 + 3 + ident)
        sheet.dome((x0 + x1) / 2, 19.5, 4.5, 2.2, leg * 8 + 6)   # the knee
    sheet.band(5, 26, 4, 7, 1, 16)                        # the waist plate
    for y in (12, 23):
        sheet.spur(3, y, -1)
        sheet.spur(28, y, 1)
    return sheet.image


def boots():
    sheet = Sheet("leather_boots")
    for ident, bottom in enumerate((23, 18, 13)):         # the far boot's shaft, then its cuff
        sheet.band(17, 25, 8, bottom, 1, ident)
    sheet.band(15, 26, 3, 6, 0, 4)
    sheet.band(2, 15, 20, 28, 0, 5)                       # the near boot: heel, shaft, cuff, toe cap
    for ident, bottom in enumerate((19, 16)):
        sheet.band(7, 15, 13, bottom, 1, 6 + ident)
    sheet.band(6, 16, 8, 11, 0, 8)
    sheet.band(8, 15, 20, 23, -1.5, 9)
    sheet.dome(6.0, 25.0, 5.0, 3.5, 10)
    sheet.spur(5, 15, -1)
    sheet.spur(26, 14, 1)
    return sheet.image


def gloves():
    sheet = Sheet("leather_gloves")
    for ident, bottom in enumerate((22, 17, 12)):         # the far glove's hand, then its cuff
        sheet.band(18, 26, 7, bottom, 1, ident)
    sheet.band(16, 27, 2, 4, 0, 4)
    for ident, bottom in enumerate((23, 15)):             # the near glove: hand, cuff, knuckle plate, thumb
        sheet.band(8, 16, 12, bottom, 1, 5 + ident)
    sheet.band(7, 17, 7, 9, 0, 8)
    sheet.dome(12.0, 17.5, 4.0, 3.0, 9)
    sheet.dome(5.0, 20.5, 3.0, 3.0, 10)
    for x in (8, 11, 14):                                 # claws on the fingertips
        if (x, 28) in sheet.inside:
            sheet.px[x, 28] = AMBER[0]
    return sheet.image


def leather():
    """A folded piece of centipede leather: the top leaf over the bottom one, joined by a rounded fold on the left.
    Rows of 6x4 scales (a lit crown, a body, a shaded foot with a notch between neighbors) run along both leaves and
    turn down into the fold on the top leaf and up into it on the bottom one."""
    image = Image.new("RGBA", (32, 32), art.CLEAR)
    px = image.load()
    for y in range(32):
        for x in range(32):
            fold = x < 7 and ((x - 6.5) / 4.5) ** 2 + ((y - 16.0) / 10.5) ** 2 <= 1
            top = 7 <= x <= 27 and 6 <= y <= 19 and (x, y) not in ((27, 6), (27, 19))
            bottom = 7 <= x <= 29 and 20 <= y <= 26 and (x, y) not in ((29, 26), (29, 20))
            if not (fold or top or bottom):
                continue
            upper = y <= 19 if not fold else y <= 16
            turn = max(0, 7 - x)                           # how far the rows have turned into the fold
            row_y = y - turn if upper else y + turn
            if not fold and y in (20, 21):                 # the top leaf's shadow on the bottom one
                px[x, y] = GAP if y == 20 else PLATE[0]
                continue
            row, step = row_y // 4, row_y % 4
            column = (x + 3 * (row % 2)) % 6
            body = (3 if x < 13 else 2 if x < 22 else 1) - (0 if upper else 1)
            body = max(1, body - (1 if x < 4 else 0))
            if step == 0:
                px[x, y] = PLATE[body + 1]
            elif step == 3 and column in (0, 5) or step == 2 and column == 0:
                px[x, y] = GAP
            elif step == 3:
                lit = upper and column in (2, 3) and x < 20 and (row + x // 6) % 2 == 0
                px[x, y] = (AMBER[1] if x < 10 else AMBER[0]) if lit else PLATE[body - 1]
            else:
                px[x, y] = PLATE[body]
    return art.outline(image, INK)


def hide():
    """The hide's outline in plain drooping segments, an amber edge and a shadow line on each."""
    sheet = Sheet("hide", ink_ranks=1)
    for x, y in sheet.inside:
        t = sheet.light[x, y]
        side = (x - 15.5) / 15.5
        row = (y - round(4 * side * side)) % 6
        if row == 5:
            sheet.px[x, y] = AMBER[1] if t > 0.5 else AMBER[0]
        elif row == 0:
            sheet.px[x, y] = PLATE[0]
        elif row == 1:
            sheet.px[x, y] = PLATE[1] if t < 0.6 else PLATE[2]
        else:
            sheet.px[x, y] = PLATE[4] if t > 0.75 else PLATE[3] if t > 0.4 else PLATE[1]
    return sheet.image


def salted(image):
    out = image.copy()
    px = out.load()
    for x, y in SALT_GRAINS:
        for dx, dy, shade in ((0, 0, 2), (1, 0, 1), (-1, 0, 1), (0, 1, 0), (0, -1, 1)):
            if px[x + dx, y + dy][3] > 0 and px[x + dx, y + dy] != INK:
                px[x + dx, y + dy] = SALT[shade]
    return out


def outputs():
    images = {
        "centipede_cap": cap(),
        "centipede_tunic": tunic(),
        "centipede_pants": pants(),
        "centipede_boots": boots(),
        "centipede_gloves": gloves(),
        "centipede_leather": leather(),
        "centipede_hide": hide(),
    }
    images["salted_centipede_hide"] = salted(images["centipede_hide"])
    return [(os.path.join(art.ITEMS, name + ".png"), image) for name, image in images.items()]


if __name__ == "__main__":
    sys.exit(art.run(outputs(), sys.argv))
