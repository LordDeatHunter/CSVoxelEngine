"""Draws the UI look's sprite sheet, assets/textures/ui/looks/bronze.png: the cast frames, the item slots
and the plates, each a nine-slice piece at the place UI/Look/SkinSheet.cs names. One pixel is one art pixel (two canvas
units). Every piece is a height field lit from the top left and cut to the look's ramp, so each edge knows which way it
faces. A later look (oak, steel, magmasteel) is one more sheet with the same pieces at the same places.
Run: python tools/generate-ui-look-art.py"""
import random
from pathlib import Path

import numpy as np
from PIL import Image

OUT = Path(__file__).resolve().parents[1] / "OpenGLTest/assets/textures/ui/looks"


def hexes(text):
    return [tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) for h in text.split()]


RAMP = hexes("22110f 4f2a20 734025 945529 af7031 c6873d e0a758 f7c777 ffe6a6")
VERDIGRIS = hexes("1f4038 2f6655 4f9478")
BED = hexes("2a1a15 301e17 38241b 43291b")
WELL = hexes("0a0504 1a100d 20140f")
SHEET = (272, 272)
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


def plate(base, sunk=False, green=True):
    """A button, tab or label: slanting glints repeating every 116 pixels along it. Corners of 6."""
    w, h = 128, 44
    r = Relief(w, h, base)
    d = r.inside(0, 0, w, h, 4)
    rise = -1 if sunk else 1
    r.lay(d > 0, 3 + rise * np.interp(d, [0, 1, 2.6, 4, 5], [0, 1.6, 2.4, 1.9, 1.9]))
    k = (r.x + r.y) % 116
    face = (r.x > 3) & (r.x < w - 5) & (r.y > 2) & (r.y < h - 5)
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


# Each piece at the place SkinSheet.cs reads it from
PIECES = {(0, 0): frame(), (140, 0): slim(), (210, 0): slot(False), (238, 0): slot(True),
          (210, 30): sprue(), (0, 140): plate(2), (128, 140): plate(3), (0, 184): plate(6, green=False),
          (128, 184): plate(2, sunk=True), (0, 228): mold()}

sheet = np.zeros((SHEET[1], SHEET[0], 4), np.uint8)
for (px, py), art in PIECES.items():
    ph, pw = art.shape[:2]
    sheet[py:py + ph, px:px + pw] = art
OUT.mkdir(parents=True, exist_ok=True)
Image.fromarray(sheet).save(OUT / "bronze.png")
