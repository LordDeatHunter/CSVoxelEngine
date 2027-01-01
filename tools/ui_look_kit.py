"""What every look's sheet is drawn with (generate-ui-look-art.py): a height field lit from the top left and cut to a ramp, and
the parts that differ between looks only by their ramp."""
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ASSETS = Path(__file__).resolve().parents[1] / "Voxelite/assets"
FRAME_ROOM = 6  # what sticks out of a big frame at its corners


def hexes(text):
    return [tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) for h in text.split()]


HOT = hexes("762d22 ca5625 fa872a ffca65 fff0b8")


class Relief:
    """A height field with the look's ramp; lit and cut to its shades by draw()."""

    def __init__(self, w, h, base, ramp):
        self.w, self.h, self.base, self.ramp = w, h, base, ramp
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

    def rivet(self, cx, cy, radius=2.4, base=None):
        """A round rivet head standing on what is there, in the dark ring of its own shadow."""
        q = np.hypot(self.x - cx, self.y - cy)
        base = self.base if base is None else base
        self.lay((q <= radius) & self.on, 1.1 * np.sqrt(np.maximum(radius * radius - q * q, 0)), base)
        self.add = np.where((q > radius) & (q <= radius + 1.1) & self.on, self.add - 2, self.add)

    def draw(self, gain=1.7):
        z = np.pad(self.z, 1, mode="edge")
        gx, gy = (z[1:-1, 2:] - z[1:-1, :-2]) / 2, (z[2:, 1:-1] - z[:-2, 1:-1]) / 2
        light = self.base + self.add + gain * np.clip(gx * .75 + gy, -2.2, 2.2)
        shade = np.clip(np.rint(light), 1, len(self.ramp) - 1).astype(int)
        out = np.zeros((self.h, self.w, 4), np.uint8)
        out[..., :3] = np.array(self.ramp)[shade]
        out[..., 3] = self.on * 255
        p = np.pad(self.on, 1)
        core = p[2:, 1:-1] & p[:-2, 1:-1] & p[1:-1, 2:] & p[1:-1, :-2]
        out[self.on & ~core, :3] = self.ramp[0]
        for (x, y), color in self.paint.items():
            if self.on[y, x]:
                out[y, x, :3] = color
        return out


def over(under, top):
    out = under.copy()
    mask = top[..., 3] > 0
    out[mask] = top[mask]
    return out


def shade_under(im, edge):
    """What the frame throws on its bed along the inner top and left."""
    h, w = im.shape[:2]
    for k, keep in enumerate((.35, .45, .65, .82)):
        q = edge + k
        im[q, q:w - q, :3] = im[q, q:w - q, :3] * keep
        im[q + 1:h - q, q, :3] = im[q + 1:h - q, q, :3] * keep


def tube(q, radius):
    """The height of a round bar at distance q from its middle line."""
    return np.sqrt(np.maximum(radius * radius - q * q, 0))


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


def streaks(length, rows, rnd, short=5, long=17):
    """Wood grain: every row in runs a shade darker, plain or lighter, closing on itself after length pixels."""
    out = np.zeros((rows, length), int)
    for y in range(rows):
        x = 0
        while x < length:
            n = rnd.randrange(short, long)
            out[y, x:x + n] = rnd.choice((-1, 0, 0, 1))
            x += n
    return out


def slot(edge_ramp, well, lit_well, cut_by, lit):
    """One item's slot: a well inside one thin edge of (light, dark) color, or the selected one's of two pixels. The corners
    are cut by cut_by pixels. Corners of 8."""
    n, edge = 28, 2 if lit else 1
    y, x = np.mgrid[0:n, 0:n]
    near = np.minimum(np.minimum(x, y), np.minimum(n - 1 - x, n - 1 - y))
    cut = np.minimum(x, n - 1 - x) + np.minimum(y, n - 1 - y)
    lit_side = x + y < n - 1
    out = np.zeros((n, n, 4), np.uint8)
    out[..., :3] = lit_well if lit else well[2]
    out[(y < n // 2) & ~np.bool_(lit), :3] = well[1]
    rim = (near < edge) | (cut < edge + cut_by)
    out[rim & lit_side, :3] = edge_ramp[0]
    out[rim & ~lit_side, :3] = edge_ramp[1]
    out[..., 3] = np.where(cut < cut_by, 0, 255)
    return out, near, cut


def title(word, ramp, scale=8, drop=4):
    """The game's name in letters of the ramp, thick enough to throw a shadow, with glints across their faces."""
    font = ImageFont.truetype(str(ASSETS / "fonts/kongtext.ttf"), 8)
    # The font's cells are all 8 wide: each letter keeps only the columns it fills and one after it
    letters = []
    for letter in word:
        cell = Image.new("1", (8, 8))
        ImageDraw.Draw(cell).text((0, 0), letter, 1, font)
        cell = np.array(cell)
        filled = np.flatnonzero(cell.any(0))
        letters.append(np.pad(cell[:, filled[0]:filled[-1] + 1], ((0, 0), (0, 1))))
    small = np.hstack(letters)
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
        out[np.roll(mask, (k, k), (0, 1))] = (*ramp[0 if k > 2 else 1], 255)
    r = Relief(w, h, 6, ramp)
    r.lay(mask, np.minimum(depth, 3) * 1.3)
    r.add += np.where((r.x + r.y) % 61 < 6, 1, 0)
    face = r.draw(1.4)
    out[mask] = face[mask]
    return out
