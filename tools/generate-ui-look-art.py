"""Draws the UI look's sprite sheet, assets/textures/ui/looks/bronze.png: the cast frames, the item slots,
the plates and the main menu's stem, each a nine-slice piece at the place UI/Look/SkinSheet.cs names. One pixel is one art pixel (two canvas
units). Every piece is a height field lit from the top left and cut to the look's ramp, so each edge knows which way it
faces. A later look (oak, steel, magmasteel) is one more sheet with the same pieces at the same places. The game's name in cast letters is a picture of its own,
bronze-title.png.
Run: python tools/generate-ui-look-art.py"""
import random
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ASSETS = Path(__file__).resolve().parents[1] / "OpenGLTest/assets"
OUT = ASSETS / "textures/ui/looks"


def hexes(text):
    return [tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) for h in text.split()]


RAMP = hexes("22110f 4f2a20 734025 945529 af7031 c6873d e0a758 f7c777 ffe6a6")
VERDIGRIS = hexes("1f4038 2f6655 4f9478")
BED = hexes("2a1a15 301e17 38241b 43291b")
WELL = hexes("0a0504 1a100d 20140f")
HOT = hexes("762d22 ca5625 fa872a ffca65 fff0b8")
SHEET = (272, 336)
FRAME_ROOM = 6  # what the corner bosses and sprues stick out of the frame by


class Relief:
    """A height field with the look's ramp; lit and cut to its shades by draw()."""

    def __init__(self, w, h, base):
        self.w, self.h, self.base = w, h, base
        self.z, self.on, self.add = np.zeros((h, w)), np.zeros((h, w), bool), np.zeros((h, w))
        self.y, self.x = np.mgrid[0:h, 0:w].astype(float)
        self.paint = {}

    def inside(self, x0, y0, x1, y1, r=0):
        """How far inside the rounded box each pixel is (negative outside)."""
        qx = np.abs(self.x - (x0 + x1 - 1) / 2) - ((x1 - x0) / 2 - r)
        qy = np.abs(self.y - (y0 + y1 - 1) / 2) - ((y1 - y0) / 2 - r)
        return r - (np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0))

    def lay(self, mask, z, base=None):
        self.z = np.where(mask, z, self.z)
        self.on |= mask
        self.add = np.where(mask, 0 if base is None else base - self.base, self.add)

    def draw(self, gain=1.7):
        z = np.pad(self.z, 1, mode="edge")
        gx, gy = (z[1:-1, 2:] - z[1:-1, :-2]) / 2, (z[2:, 1:-1] - z[:-2, 1:-1]) / 2
        light = self.base + self.add + gain * np.clip(gx * .75 + gy, -2.2, 2.2)
        shade = np.clip(np.rint(light), 1, len(RAMP) - 1).astype(int)
        out = np.zeros((self.h, self.w, 4), np.uint8)
        out[..., :3] = np.array(RAMP)[shade]
        out[..., 3] = self.on * 255
        p = np.pad(self.on, 1)
        core = p[2:, 1:-1] & p[:-2, 1:-1] & p[1:-1, 2:] & p[1:-1, :-2]
        out[self.on & ~core, :3] = RAMP[0]
        for (x, y), color in self.paint.items():
            if self.on[y, x]:
                out[y, x, :3] = color
        return out


def over(under, top):
    out = under.copy()
    mask = top[..., 3] > 0
    out[mask] = top[mask]
    return out


def bed(w, h, x0, y0, x1, y1):
    """The panel's floor inside the box: dark, with slanting casting marks repeating every 46 pixels both ways."""
    yy, xx = np.mgrid[0:h, 0:w]
    k = (xx + yy) % 46
    i = np.where(k < 5, 2, np.where(k < 14, 1, 0))
    i = np.where((k == 2) & (yy % 23 < 9), 3, i)
    out = np.zeros((h, w, 4), np.uint8)
    out[y0:y1, x0:x1, :3] = np.array(BED)[i][y0:y1, x0:x1]
    out[y0:y1, x0:x1, 3] = 255
    return out


def shade_under(im, edge):
    """What the frame throws on its bed along the inner top and left."""
    h, w = im.shape[:2]
    for k, keep in enumerate((.35, .45, .65, .82)):
        q = edge + k
        im[q, q:w - q, :3] = im[q, q:w - q, :3] * keep
        im[q + 1:h - q, q, :3] = im[q + 1:h - q, q, :3] * keep


def weather(r, start, end, room, groove, pits, seed):
    """Sand pits and verdigris in the groove along the four runs between the corners, whole patches only."""
    rnd = random.Random(seed)
    w, h = r.w, r.h

    def spot(side, a, b):
        return [(a, b), (a, h - 1 - b), (b, a), (w - 1 - b, a)][side]

    for side in range(4):
        for _ in range((end - start) // 16):
            a, b = rnd.randrange(start + 2, end - 3), room + rnd.choice(pits)
            r.paint[spot(side, a, b)] = RAMP[1]
            r.paint[spot(side, a + 1, b + 1)] = RAMP[7]
        a = start + rnd.randrange(2, 9)
        while a < end - 13:
            n = rnd.randrange(4, 12)
            if rnd.random() < .6:
                for k in range(n):
                    r.paint[spot(side, a + k, room + groove)] = VERDIGRIS[1]
                    r.paint[spot(side, a + k, room + groove + 1)] = VERDIGRIS[0]
                    if 1 < k < n - 2:
                        r.paint[spot(side, a + k, room + groove - 1)] = VERDIGRIS[2]
            a += n + rnd.randrange(8, 20)


def frame():
    """The big panels' cast frame, 14 thick, a round boss on every corner, over the bed. Corners of 24, runs of 92."""
    n, m = 140, FRAME_ROOM
    r = Relief(n, n, 4)
    d = r.inside(m, m, n - m, n - m, 10)
    r.lay((d > 0) & (d <= 14), np.interp(d, [0, 1, 3, 5, 7, 7.9, 8.6, 10, 12, 14],
                                         [0, 2.6, 4.4, 4.7, 3.6, 1.2, 2.6, 3.8, 3.0, 0]))
    for cx in (m + 6, n - m - 7):
        for cy in (m + 6, n - m - 7):
            q = np.hypot(r.x - cx, r.y - cy)
            r.lay(q < 11.2, np.interp(q, [0, 1.5, 3, 4, 5, 6.5, 8, 10, 11.5],
                                      [6.5, 6.2, 4.6, 3.4, 3.6, 5.4, 5.6, 3.6, 0]))
    weather(r, 24, n - 24, m, 7, (3, 4, 5, 10, 11), 7)
    floor = bed(n, n, m + 4, m + 4, n - m - 4, n - m - 4)
    shade_under(floor, m + 14)
    return over(floor, r.draw())


def slim():
    """The thin frame of popups, cards and the minimap, 8 thick with rounded corners, over the bed. Corners of 12."""
    n = 70
    r = Relief(n, n, 4)
    d = r.inside(0, 0, n, n, 8)
    r.lay((d > 0) & (d <= 8), np.interp(d, [0, 1, 3, 4.5, 5.5, 6.5, 8], [0, 2, 3.4, 3, 1.4, 2.2, 0]))
    weather(r, 12, n - 12, 0, 5, (2, 3), 3)
    floor = bed(n, n, 3, 3, n - 3, n - 3)
    shade_under(floor, 8)
    return over(floor, r.draw())


def slot(lit):
    """One item's slot: a calm well inside a single thin cast edge. The selected one's edge is polished and twice as thick,
    in place of the thin one. Never a second line inside or outside it: slots stand side by side. Corners of 8."""
    n, edge = 28, 2 if lit else 1
    y, x = np.mgrid[0:n, 0:n]
    near = np.minimum(np.minimum(x, y), np.minimum(n - 1 - x, n - 1 - y))
    cut = np.minimum(x, n - 1 - x) + np.minimum(y, n - 1 - y)
    lit_side = x + y < n - 1
    out = np.zeros((n, n, 4), np.uint8)
    out[..., :3] = hexes("46291c")[0] if lit else WELL[2]
    out[(y < n // 2) & ~np.bool_(lit), :3] = WELL[1]
    rim = (near < edge) | (cut < edge + 1)
    out[rim & lit_side, :3] = RAMP[8 if lit else 5]
    out[rim & ~lit_side, :3] = RAMP[6 if lit else 4]
    out[..., 3] = np.where(cut < 1, 0, 255)
    return out


def plate(base, sunk=False, green=True, h=44):
    """A button, tab or label: slanting glints repeating every 116 pixels along it. Corners of 6."""
    w = 128
    r = Relief(w, h, base)
    d = r.inside(0, 0, w, h, 4)
    rise = -1 if sunk else 1
    r.lay(d > 0, 3 + rise * np.interp(d, [0, 1, 2.6, 4, 5], [0, 1.6, 2.4, 1.9, 1.9]))
    k = (r.x + r.y) % 116
    # Clear of the far corners, which draw apart from the runs: a glint there would not meet its other half
    face = (r.x > 3) & (r.x < w - 6) & (r.y > 2) & (r.y < h - 6)
    for at, wide in ((25, 5), (34, 2), (104, 4), (110, 1)):
        r.add += np.where((np.abs(k - at) < wide) & face, 1, 0)
    out = r.draw(1.6)
    if green:  # wet sits in two of the corners
        for cx, cy, sx, sy in ((3, h - 4, 1, -1), (w - 4, 3, -1, 1)):
            for a in range(3):
                out[cy, cx + sx * a, :3] = VERDIGRIS[1]
                out[cy + sy * (a // 2), cx, :3] = VERDIGRIS[0]
    return out


def mold():
    """The button that cannot be pressed: the hollow its metal would fill."""
    w, h = 128, 44
    r = Relief(w, h, 2)
    d = r.inside(0, 0, w, h, 4)
    r.lay(d > 0, 0)
    out = r.draw()
    out[d > 0, :3] = WELL[2]
    out[(d > 0) & (d <= 1), :3] = RAMP[0]
    out[(d > 1) & (d <= 2), :3] = RAMP[1]
    out[(d > 2) & (d <= 3) & (r.y < h / 2), :3] = WELL[0]
    return out


def sprue():
    """A stub on the frame's top edge where the metal went in, sawn off."""
    r = Relief(18, 11, 5)
    d = r.inside(0, 0, 18, 11, 3)
    r.lay(d > 0, np.minimum(d, 2) * 1.2 + 3)
    for x in range(3, 16, 3):
        r.add[2:8, x] -= 1
    return r.draw()


def tube(q, radius):
    """The height of a round bar at distance q from its middle line."""
    return np.sqrt(np.maximum(radius * radius - q * q, 0))


def stem():
    """The main menu's upright bar, 18 thick with round ends. Corners of 8, a run of 46."""
    w, h = 18, 62
    r = Relief(w, h, 4)
    q = np.hypot(r.x - 8.5, np.maximum(np.maximum(8.5 - r.y, r.y - (h - 9.5)), 0))
    r.lay(q < 9, tube(q, 9))
    for y0, n in ((14, 7), (38, 10)):
        for k in range(n):
            r.paint[(3, y0 + k)] = VERDIGRIS[1]
            r.paint[(2, y0 + k)] = VERDIGRIS[0]
    for x, y in ((12, 24), (6, 32), (13, 49)):
        r.paint[(x, y)], r.paint[(x + 1, y + 1)] = RAMP[1], RAMP[7]
    return r.draw(1.3)


def branch():
    """The bar from the stem to an entry's plate, 12 thick, flaring to 20 at both ends. Corners of 8."""
    w, h = 62, 20
    r = Relief(w, h, 4)
    flare = 6 + np.maximum(0, 8 - np.minimum(r.x, w - 1 - r.x)) * .5
    q = np.abs(r.y - 9.5) / flare * 6
    r.lay(q < 6, tube(q, 6))
    return r.draw(1.3)


def joint():
    """The boss where a branch leaves the stem. Corners of 7."""
    r = Relief(16, 16, 5)
    q = np.hypot(r.x - 7.5, r.y - 7.5)
    r.lay(q < 7.6, tube(q, 8))
    return r.draw(1.3)


def molten(w, h, upright):
    """The metal running in the stem (round ends) or a branch (cut flat, so it opens into the stem): 10 thick. Corners of 4."""
    y, x = np.mgrid[0:h, 0:w].astype(float)
    if upright:
        q = np.hypot(x - 4.5, np.maximum(np.maximum(4.5 - y, y - (h - 5.5)), 0))
    else:
        q = np.abs(y - 4.5)
    wave = ((x + y) // 5 % 4 == 0) * .8
    out = np.zeros((h, w, 4), np.uint8)
    for limit, color in ((5, HOT[0]), (4, HOT[1]), (3 - wave, HOT[2]), (2 - wave, HOT[3]), (.6, HOT[4])):
        out[q < limit] = (*color, 255)
    return out


def title(word, scale=6, drop=4):
    """The game's name in cast letters, thick enough to throw a shadow, with glints across their faces."""
    font = ImageFont.truetype(str(ASSETS / "fonts/kongtext.ttf"), 8)
    small = Image.new("1", (8 * len(word), 8))
    ImageDraw.Draw(small).text((0, 0), word, 1, font)
    small = np.array(small)
    rows, cols = np.flatnonzero(small.any(1)), np.flatnonzero(small.any(0))
    big = np.kron(small[rows[0]:rows[-1] + 1, cols[0]:cols[-1] + 1], np.ones((scale, scale), bool))
    mask = np.pad(big, ((0, drop), (0, drop)))
    h, w = mask.shape
    depth, core = np.zeros((h, w)), mask.copy()
    while core.any():
        depth += core
        p = np.pad(core, 1)
        core = core & p[2:, 1:-1] & p[:-2, 1:-1] & p[1:-1, 2:] & p[1:-1, :-2]
    out = np.zeros((h, w, 4), np.uint8)
    for k in range(1, drop + 1):
        out[np.roll(mask, (k, k), (0, 1))] = (*RAMP[0 if k > 2 else 1], 255)
    r = Relief(w, h, 6)
    r.lay(mask, np.minimum(depth, 3) * 1.3)
    r.add += np.where((r.x + r.y) % 61 < 6, 1, 0)
    face = r.draw(1.4)
    out[mask] = face[mask]
    return out


# Each piece at the place SkinSheet.cs reads it from
PIECES = {(0, 0): frame(), (140, 0): slim(), (210, 0): slot(False), (238, 0): slot(True),
          (210, 30): sprue(), (0, 140): plate(2), (128, 140): plate(3), (0, 184): plate(6, green=False),
          (128, 184): plate(2, sunk=True), (0, 228): mold(),
          (212, 42): stem(), (232, 42): molten(10, 58, True), (128, 228): branch(), (192, 228): molten(58, 10, False),
          (128, 250): joint(), (0, 272): plate(2, h=62), (128, 272): plate(6, green=False, h=62)}

sheet = np.zeros((SHEET[1], SHEET[0], 4), np.uint8)
for (px, py), art in PIECES.items():
    ph, pw = art.shape[:2]
    sheet[py:py + ph, px:px + pw] = art
OUT.mkdir(parents=True, exist_ok=True)
Image.fromarray(sheet).save(OUT / "bronze.png")
Image.fromarray(title("CSVOXELENGINE")).save(OUT / "bronze-title.png")
