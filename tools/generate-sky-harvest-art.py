"""Draws the sky people's harvest: the foxtail millet's tiles, the tea bush's, the lantern pod's and
the icons of what they become. Every sprite is 32x32, drawn at native size from fixed ramps of five to seven shades, its
outline the darkest shade of its own ramp.

    python -I tools/generate-sky-harvest-art.py [--out DIR] [name ...]

Without names it writes every sprite; name the ones to redraw, so a tile edited by hand is never lost. --out writes
them flat into another folder, to look at first."""
import math
import os
import random
import sys

from PIL import Image

N = 32
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures")


def ramp(*hexes):
    return [tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) for h in hexes]


# Darkest first. Shadows lean cool, lights lean warm.
BLADE = ramp("17403f", "22594d", "33775a", "4f9868", "7cbb7d", "add79a")
HEAD = ramp("4d1f33", "74304a", "9d4a56", "c26d62", "dd9a78", "f2c79a")
GREENHEAD = ramp("2a4a3c", "3f6b48", "5f8f55", "8bb166", "b7cf86")
STRAW = ramp("5a4327", "7f6233", "a78645", "caad62", "e6d28e")
TEA = ramp("123a33", "1b4e3c", "276645", "387f4e", "559a58")
FLUSH = ramp("3b6b34", "5c9440", "86b84c", "b5d766", "dcef97")
TWIG = ramp("33241f", "50382b", "71523a", "94714f")
DRIED = ramp("2a2119", "413423", "5c4b2d", "7b673a", "9c8850")
CORD = ramp("6d5a3f", "a08a60", "d3c195")
HUSK = ramp("5c1f2e", "8e2f36", "c04f3c", "e07f45", "f4ae5c", "fdd98a")
UNRIPE = ramp("23483c", "356849", "528a56", "7fae68", "b0cd86")
CAKE = ramp("5f3221", "8a4f2c", "b57a3f", "d6a259", "ecc67e", "f8e2ab")
DOUGH = ramp("7a5a52", "a88577", "cdb09a", "e6d2b8", "f6ead4", "fff8e8")
CUP = ramp("2f4a5e", "4f7288", "7a9fae", "a9c8cd", "d3e6e2", "f2f9f2")
GREENTEA = ramp("5c7a35", "88a748", "b6cb67", "dbe597")
CORAL = ramp("9a3a38", "cc6246", "ea9457", "f8c47c")


class Tile:
    """A 32x32 sprite of (ramp, shade) texels."""

    def __init__(self):
        self.px = {}

    def put(self, x, y, r, shade):
        x, y = int(x), int(y)
        if 0 <= x < N and 0 <= y < N:
            self.px[x, y] = (r, max(0, min(len(r) - 1, int(shade))))

    def stamp(self, other, dx=0, dy=0):
        for (x, y), v in other.px.items():
            if 0 <= x + dx < N and 0 <= y + dy < N:
                self.px[x + dx, y + dy] = v

    def outlined(self):
        """The silhouette's own rim in the darkest shade of what it touches, one texel thick, added outside."""
        rim = {}
        for (x, y), (r, _) in self.px.items():
            for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                if (nx, ny) not in self.px and 0 <= nx < N and 0 <= ny < N:
                    rim.setdefault((nx, ny), r)
        for (x, y), r in rim.items():
            self.px[x, y] = (r, 0)
        return self

    def image(self):
        im = Image.new("RGBA", (N, N), (0, 0, 0, 0))
        for (x, y), (r, s) in self.px.items():
            im.putpixel((x, y), r[s] + (255,))
        return im


def curve(p0, p1, p2, steps=90):
    for i in range(steps + 1):
        t = i / steps
        a, b, c = (1 - t) ** 2, 2 * t * (1 - t), t * t
        x, y = a * p0[0] + b * p1[0] + c * p2[0], a * p0[1] + b * p1[1] + c * p2[1]
        dx = 2 * (1 - t) * (p1[0] - p0[0]) + 2 * t * (p2[0] - p1[0])
        dy = 2 * (1 - t) * (p1[1] - p0[1]) + 2 * t * (p2[1] - p1[1])
        d = math.hypot(dx, dy) or 1
        yield t, x, y, dx / d, dy / d


def ribbon(tile, r, pts, width, light=0):
    """A blade along a curve: lit on the side that looks up, dark on the other, a thin tip."""
    texels = {}
    for t, x, y, dx, dy in curve(*pts):
        w = width(t)
        nx, ny = -dy, dx
        if ny > 0:
            nx, ny = -nx, -ny  # the normal that looks up
        k = -w
        while k <= w:
            q = (math.floor(x + nx * k), math.floor(y + ny * k))
            s = 0.5 + 0.5 * (k / w if w > 0.3 else 0)
            if q not in texels or abs(k) < texels[q][0]:
                texels[q] = (abs(k), s, t)
            k += 0.34
    for (x, y), (_, s, t) in texels.items():
        shade = 1 + s * 2.6 + light + (0.5 if t > 0.55 else 0) - (0.9 if t < 0.16 else 0)
        tile.put(x, y, r, shade)


def foxtail(tile, r, pts, width, seed, light=0.0):
    """A bristled millet head along a curve: rows of grain over a rounded body, bristles off its rim."""
    rng = random.Random(seed)
    texels = {}
    for t, x, y, dx, dy in curve(*pts, steps=140):
        w = width(t)
        nx, ny = -dy, dx
        k = -w
        while k <= w:
            q = (math.floor(x + nx * k), math.floor(y + ny * k))
            if q not in texels or abs(k) < texels[q][0]:
                texels[q] = (abs(k), k / max(w, 0.5), nx, ny, t)
            k += 0.34
    last = len(r) - 1
    for (x, y), (_, k, nx, ny, t) in texels.items():
        # lit from the upper left over a round body
        lit = 0.55 - 0.5 * (k * nx * 0.75 + k * ny * 0.8)
        grain = ((x + 2 * y) % 4 == 0) * 0.9 - ((x + 2 * y) % 4 == 2) * 0.7
        tile.put(x, y, r, 1 + lit * (last - 1.4) + grain * 0.8 + light)
    for (x, y), (_, k, nx, ny, t) in texels.items():
        if abs(k) > 0.7 and rng.random() < 0.34:
            side = 1 if k > 0 else -1
            q = (math.floor(x + 0.5 + nx * side * 1.2), math.floor(y + 0.5 + ny * side * 1.2))
            if q not in tile.px:
                tile.put(*q, r, 3 if side * (nx + ny) < 0 else 1)


def leaf(tile, r, x0, y0, angle, length, width, bend=0.0, light=0.0, vein=True):
    """A pointed leaf from its stalk: two halves either side of a midrib, the upper one lit."""
    a = math.radians(angle)
    for py in range(N):
        for px in range(N):
            dx, dy = px + 0.5 - x0, py + 0.5 - y0
            u = (dx * math.cos(a) + dy * math.sin(a)) / length
            if not 0 <= u <= 1:
                continue
            v = -dx * math.sin(a) + dy * math.cos(a) - bend * math.sin(u * math.pi) * length
            half = width * math.sin(math.pi * min(1, u * 0.92 + 0.08)) ** 0.8
            if abs(v) > half:
                continue
            up = -v * math.cos(a) + 0.0001  # above the rib on the page
            s = 2.4 if up > 0 else 1.4
            if vein and abs(v) < 0.5 and 0.08 < u < 0.86:
                s = 3.6
            elif abs(v) > half - 0.9:
                s -= 0.6
            tile.put(px, py, r, s + light + (0.5 if u > 0.6 and up > 0 else 0))


def solid(tile, r, cx, cy, rx, ry, lo=0.6, hi=None, patches=0, seed=0, mask=None, light=(-0.55, -0.7, 0.46)):
    """An ellipsoid lit from the upper left, its shades in matte patches."""
    rng = random.Random(seed)
    spots = [(rng.uniform(cx - rx, cx + rx), rng.uniform(cy - ry, cy + ry), rng.uniform(1.2, 2.6), rng.choice((-1, 1)))
             for _ in range(patches)]
    hi = len(r) - 1 if hi is None else hi
    for y in range(N):
        for x in range(N):
            u, v = (x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry
            d = u * u + v * v
            if d > 1 or (mask and not mask(x, y)):
                continue
            z = math.sqrt(1 - d)
            lit = max(0.0, u * light[0] + v * light[1] + z * light[2])
            s = lo + lit * (hi - lo + 0.6)
            for sx, sy, sr, sign in spots:
                if math.hypot(x - sx, y - sy) < sr:
                    s += 0.55 * sign
            tile.put(x, y, r, s)


# ---------------------------------------------------------------- foxtail millet

def taper(w, tip=0.25):
    return lambda t: w * (1 - t) ** 0.7 + tip


def spindle(w):
    return lambda t: max(0.6, w * math.sin(math.pi * (0.16 + 0.8 * t)) ** 0.55)


def blades(t, specs, width):
    """Blades arching out of the ground, each (foot, reach, height, how far its tip hangs back down)."""
    for i, (x, reach, h, droop) in enumerate(specs):
        ribbon(t, BLADE, ((x, 32.5), (x + reach * 0.22, 32 - h * (1.1 + droop)), (x + reach, 32 - h * (1 - droop))), taper(width, 0.1),
               light=0.35 if i % 2 else -0.15)


def millet_stage0():
    t = Tile()
    blades(t, ((5, -3, 7, 0.1), (6, 3, 9, 0.0), (15, -3.5, 9, 0.1), (16, 4, 6, 0.2), (26, -3, 8, 0.05), (27, 3, 5, 0.1)), 0.8)
    return t


def millet_stage1():
    t = Tile()
    blades(t, ((6, -5, 12, 0.25), (8, 5.5, 14, 0.3), (7, 1, 17, 0.0), (17, -6, 16, 0.25), (18, 6.5, 12, 0.3), (18, 1.5, 19, 0.0),
               (26, -5, 10, 0.3), (27, 4.5, 15, 0.2)), 1.0)
    return t


def stalks(t, r, stems):
    for x, dx, h in stems:
        for _, px, py, _, _ in curve((x, 32), (x, 32 - h * 0.6), (x + dx, 32 - h)):
            t.put(px, py, r, 3)
            t.put(px + 1, py, r, 1)


def millet_blades(t):
    blades(t, ((6, -6, 12, 0.35), (8, 6, 17, 0.3), (15, -7, 19, 0.3), (17, 6.5, 13, 0.35), (25, -7, 14, 0.3), (27, 5, 18, 0.3)), 1.15)


def millet_stage2():
    t = Tile()
    millet_blades(t)
    stalks(t, BLADE, ((7, 0, 19), (16, 0, 23), (26, 0, 17)))
    for (x, y), dx, s in (((7, 14), -1, 1), ((16, 10), 2, 2), ((26, 16), 2, 3)):
        foxtail(t, GREENHEAD, ((x + 0.8, y), (x + 0.8, y - 5), (x + dx + 0.5, y - 9)), spindle(1.7), s)
    return t


def millet_stage3():
    t = Tile()
    millet_blades(t)
    stalks(t, BLADE, ((7, -1, 21), (16, 0, 27), (26, 0, 20)))
    # Three heavy heads nodding over
    foxtail(t, HEAD, ((6.5, 11), (2.5, 7), (2.8, 19.5)), spindle(2.1), 11)
    foxtail(t, HEAD, ((26.5, 12), (30, 8), (29.4, 20.5)), spindle(2.0), 13)
    foxtail(t, HEAD, ((16, 5), (21.5, -1), (20.8, 16)), spindle(2.7), 12)
    return t


def wild_millet():
    t = Tile()
    blades(t, ((9, -6, 9, 0.35), (11, 5, 14, 0.3), (20, -6, 12, 0.3), (23, 6, 9, 0.35), (21, 3, 15, 0.1)), 0.95)
    stalks(t, BLADE, ((10, 0, 17), (21, 1, 22)))
    foxtail(t, HEAD, ((10, 15), (6.5, 11), (5.4, 20)), spindle(1.6), 21)
    foxtail(t, HEAD, ((22, 10), (26.5, 6), (26.5, 17.5)), spindle(1.8), 22)
    return t


# ---------------------------------------------------------------- tea bush

def tea_leaves_tile():
    """Close clipped foliage, tileable: small pointed leaves laid over each other, a few holes."""
    rng = random.Random(5)
    t = Tile()
    for y in range(N):
        for x in range(N):
            t.put(x, y, TEA, 0)
    spots = [(gx * 5.33 + (gy % 2) * 2.6 + rng.uniform(-1, 1), gy * 4 + rng.uniform(-0.8, 0.8)) for gy in range(8) for gx in range(6)]
    rng.shuffle(spots)
    for i, (cx, cy) in enumerate(spots):
        a = math.radians(rng.choice((-58, -34, 28, 52, 74, 120, 148)))
        lit = 0.4 if i % 5 == 0 else 0
        for oy in range(-5, 6):
            for ox in range(-5, 6):
                x, y = math.floor(cx) + ox, math.floor(cy) + oy
                dx, dy = x + 0.5 - cx, y + 0.5 - cy
                u, v = dx * math.cos(a) + dy * math.sin(a), -dx * math.sin(a) + dy * math.cos(a)
                if abs(u) > 3.9 or abs(v) > 2.0 * (1 - (u / 3.9) ** 2):
                    continue
                s = 3 if v * math.cos(a) < -0.3 else 2 if abs(v) < 0.8 else 1
                t.px[x % N, y % N] = (TEA, min(4, int(s + lit + (0.6 if u > 2 else 0))))
    return t


def tea_fringe():
    """The clipped rim: leaves poking out of a dense body, for the sloping sprays round the bush."""
    rng = random.Random(8)
    body = tea_leaves_tile()
    t = Tile()
    for (x, y), v in body.px.items():
        edge = 4.5 + 1.6 * math.sin(x * 0.9) + 1.2 * math.sin(x * 2.1 + 1)
        side = 2.2 + 1.3 * math.sin(y * 1.1)
        if y > edge and side < x < N - side:
            t.px[x, y] = v
    for i in range(9):
        x = 3.5 + i * 3.2 + rng.uniform(-0.6, 0.6)
        leaf(t, TEA, x, 8 + rng.uniform(-0.5, 1.5), rng.uniform(-125, -55), 6.5, 1.7, light=0.6)
    return t


def flush_sprig(t, x, y, h, lean=0, r=FLUSH):
    """Two leaves and a bud."""
    for i in range(h):
        t.put(x + lean * i / h, y - i, r, 1)
    top = y - h
    leaf(t, r, x + lean + 0.5, top + 2.5, -152, 4.6, 1.5, light=0.3)
    leaf(t, r, x + lean + 0.5, top + 2.5, -28, 4.6, 1.5, light=0.3)
    leaf(t, r, x + lean + 0.5, top + 1.5, -90, 4.4, 1.1, light=1.2, vein=False)


def tea_flush():
    """The fresh tips standing over the clipped top."""
    t = Tile()
    for x, h, lean in ((4, 5, -1), (11, 8, 0), (17, 5, 1), (22, 8, 0), (28, 5, 1)):
        flush_sprig(t, x, 31, h, lean)
    return t


def tea_flush_top():
    """The same tips from above, scattered over the top's leaves."""
    t = tea_leaves_tile()
    for cx, cy in ((5, 6), (14, 4), (24, 7), (9, 14), (19, 13), (28, 17), (4, 23), (14, 22), (23, 24), (10, 29), (29, 29)):
        for a, l in ((-150, 3.6), (-30, 3.6), (90, 3.2)):
            leaf(t, FLUSH, cx + 0.5, cy + 0.5, a, l, 1.2, light=0.4, vein=False)
        t.put(cx, cy, FLUSH, 4)
    return t


# ---------------------------------------------------------------- lantern pod

def husk(t, r, cx, top, w, h, ribs=True):
    """A papery lantern: a heart-shaped husk with ribs running from the stalk to its point."""
    for y in range(N):
        v = (y + 0.5 - top) / h
        if not 0 <= v <= 1:
            continue
        half = w * (math.sin(math.pi * min(1, v * 0.86 + 0.12)) ** 0.62) * (1 if v < 0.45 else 1 - 0.75 * ((v - 0.45) / 0.55) ** 1.7)
        for x in range(N):
            u = (x + 0.5 - cx) / max(half, 0.5)
            if abs(u) > 1:
                continue
            lit = 0.62 - 0.42 * u - 0.32 * (v - 0.4)
            s = 1 + lit * (len(r) - 2.2)
            if ribs:
                rib = min(abs(u - k) for k in (-0.62, 0.0, 0.62)) * half
                if rib < 0.55:
                    s -= 1.5
                elif rib < 1.5:
                    s += 0.35
            t.put(x, y, r, s)


def pod_stalk(t, cx, y1, r=BLADE):
    for y in range(0, y1):
        t.put(cx - 1, y, r, 2)
        t.put(cx, y, r, 1)


def lantern_pod_ripe():
    t = Tile()
    pod_stalk(t, 16, 9)
    leaf(t, BLADE, 15, 4, 152, 9, 2.3, light=0.4)
    leaf(t, BLADE, 17, 4, 28, 9, 2.3, light=0.4)
    p = Tile()
    husk(p, HUSK, 16, 8, 7.4, 19)
    t.stamp(p.outlined())
    for x, y in ((13, 8), (15, 9), (17, 8), (19, 9), (14, 8), (18, 8), (16, 8)):
        t.put(x, y, BLADE, 3 if x < 16 else 2)
    return t


def lantern_pod_unripe():
    t = Tile()
    pod_stalk(t, 16, 9)
    leaf(t, BLADE, 15, 4, 152, 9, 2.3, light=0.4)
    leaf(t, BLADE, 17, 4, 28, 9, 2.3, light=0.4)
    p = Tile()
    husk(p, UNRIPE, 16, 8, 3.6, 9)
    t.stamp(p.outlined())
    return t


def lantern_pod_glow():
    """The emissive mask of the ripe pod: its husk between the ribs."""
    p = Tile()
    husk(p, HUSK, 16, 8, 7.4, 19)
    im = Image.new("RGBA", (N, N), (0, 0, 0, 255))
    for x, y in p.px:
        # brightest where the fruit sits, low in the husk; the ribs stay dark
        near = 1 - math.hypot((x + 0.5 - 16) / 8.5, (y + 0.5 - 17) / 10.5)
        v = 0 if near <= 0 else 90 if near < 0.3 else 160 if near < 0.62 else 235
        half = [q for q in range(N) if (q, y) in p.px]
        w = (half[-1] - half[0] + 1) / 2
        if min(abs((x + 0.5 - 16) / w - k) for k in (-0.62, 0.0, 0.62)) * w < 0.55:
            v //= 3
        im.putpixel((x, y), (v, v, v, 255))
    return im


# ---------------------------------------------------------------- icons

def millet_item():
    t = Tile()
    stem = Tile()
    ribbon(stem, BLADE, ((6, 29), (6, 15), (12, 8)), lambda k: 0.9)
    ribbon(stem, BLADE, ((6.5, 24), (12, 13), (17.5, 27)), taper(1.6, 0.3))
    t.stamp(stem.outlined())
    h = Tile()
    foxtail(h, HEAD, ((11, 8), (25, -1), (25, 24)), spindle(4.3), 31)
    t.stamp(h.outlined())
    return t


def millet_seeds():
    t = Tile()
    for i, (x, y) in enumerate(((9, 13), (15, 11), (21, 13), (6, 18), (12, 17), (18, 17), (24, 18), (9, 23), (15, 22), (21, 23), (15, 27))):
        g = Tile()
        solid(g, STRAW if i % 3 else HEAD, x + 0.5, y + 0.5, 2.3, 2.1, lo=1.6)
        t.stamp(g.outlined())
    return t


def tea_leaves_item():
    t = Tile()
    parts = []
    for x0, y0, a, l, w, r, lt in ((15, 21, 168, 12, 3.4, TEA, 0.8), (17, 20, 12, 12, 3.4, TEA, 0.8),
                                   (15, 15, -142, 12, 3.1, FLUSH, 0), (17, 15, -38, 12, 3.1, FLUSH, 0), (16, 12, -90, 10, 2.1, FLUSH, 0.8)):
        p = Tile()
        leaf(p, r, x0 + 0.5, y0 + 0.5, a, l, w, light=lt)
        parts.append(p.outlined())
    s = Tile()
    for y in range(11, 30):
        s.put(15, y, FLUSH, 2)
        s.put(16, y, FLUSH, 1)
    t.stamp(s.outlined())
    for p in parts:
        t.stamp(p)
    return t


def dried_tea_item():
    t = Tile()
    for x0, y0, a, l, w, b in ((14, 20, -160, 11, 2.0, 0.16), (18, 20, -20, 11, 2.0, -0.16), (15, 19, -128, 13, 2.0, -0.12),
                               (17, 19, -52, 13, 2.0, 0.12), (16, 19, -97, 15, 2.1, 0.08), (16, 20, -74, 11, 1.7, -0.1)):
        p = Tile()
        leaf(p, DRIED, x0 + 0.5, y0 + 0.5, a, l, w, bend=b, light=0.3)
        t.stamp(p.outlined())
    s = Tile()
    for i, x in enumerate((13, 14, 15, 16, 17, 18)):
        for y in range(20, 29 - (i % 3)):
            s.put(x + (0 if y < 24 else (-1 if x < 15 else 1 if x > 16 else 0)), y, TWIG, 1 + (i % 2) + (x < 15))
    t.stamp(s.outlined())
    for y in (20, 21, 22):
        for x in range(12, 20):
            t.put(x, y, CORD, 2 if y == 20 and x < 17 else 1 if (x + y) % 3 else 0)
    return t


def lantern_pod_item():
    t = Tile()
    s = Tile()
    ribbon(s, BLADE, ((16, 9), (16, 4), (21, 2)), lambda k: 0.8)
    t.stamp(s.outlined())
    p = Tile()
    husk(p, HUSK, 16, 6, 11.6, 24)
    t.stamp(p.outlined())
    for x0, a, l in ((16, 158, 8), (16, 22, 8), (16, 100, 5)):
        c = Tile()
        leaf(c, BLADE, x0, 7.5, a, l, 1.7, light=0.5)
        t.stamp(c.outlined())
    return t


def millet_cake():
    t = Tile()
    b = Tile()
    # a thick round cake seen from a little above: its side, then its top
    solid(b, CAKE, 16, 19, 13, 8.2, lo=0.6, hi=2.2)
    for y in range(12, 20):
        for x in range(N):
            if abs(x + 0.5 - 16) <= 13 and ((x + 0.5 - 16) / 13) ** 2 + ((y + 0.5 - 15) / 7.2) ** 2 <= 1.0:
                b.put(x, y, CAKE, 3)
    solid(b, CAKE, 16, 15, 13, 7.2, lo=2.3, hi=4.6, patches=9, seed=3)
    rng = random.Random(4)
    for _ in range(26):
        x, y = rng.randint(5, 26), rng.randint(9, 20)
        if ((x + 0.5 - 16) / 11.5) ** 2 + ((y + 0.5 - 15) / 6) ** 2 < 1:
            b.put(x, y, HEAD, rng.choice((2, 3, 3, 4)))
    # the seared cross of the griddle
    for i in range(-7, 8):
        b.put(16 + i, 15 + i * 0.42, CAKE, 1 if i % 4 else 2)
        b.put(16 + i, 15 - i * 0.42, CAKE, 1 if i % 4 else 2)
    return b.outlined()


def pod_dumpling():
    t = Tile()
    b = Tile()
    for y in range(9, 30):
        v = (y - 9) / 20
        half = 12.8 * math.sqrt(1 - ((v - 0.6) / 0.63) ** 2)
        for x in range(N):
            u = (x + 0.5 - 16) / half
            if abs(u) > 1:
                continue
            s = 3.9 - 1.5 * u - 1.3 * max(0, v - 0.55) - (0.7 if u > 0.75 else 0)
            # pleats swirl from the knot, fading into the round belly
            if v < 0.62:
                fold = (u * 2.6 / (0.45 + v) * 0.62 + 0.2) % 1.0
                s += -1.7 if fold < 0.2 else 0.7 if fold < 0.42 else 0
            b.put(x, y, DOUGH, max(1, s))
    for x in range(13, 19):
        for y in (7, 8):
            b.put(x, y, DOUGH, 4 if x < 16 else 2)
    t.stamp(b.outlined())
    # the pod's flesh showing at the open knot
    for x, y, s in ((14, 7, 3), (15, 7, 4), (16, 7, 3), (17, 7, 2), (15, 6, 4), (16, 6, 4), (14, 8, 2), (15, 8, 3), (16, 8, 3), (17, 8, 1)):
        t.put(x, y, HUSK, s)
    return t


def vessel(t, r, cx, rim_y, rx, ry, depth, foot, drink):
    """A cup seen from a little above: body, foot, rim and the drink in it."""
    b = Tile()
    for y in range(rim_y, rim_y + depth + 1):
        v = (y - rim_y) / depth
        half = rx * (1 - v ** 2.4 * (1 - foot / rx))
        sag = 0
        for x in range(N):
            u = (x + 0.5 - cx) / half
            if abs(u) <= 1:
                lit = 0.66 - 0.5 * u - 0.3 * v - (0.22 if abs(u) > 0.86 else 0)
                b.put(x, y + sag, r, 1 + lit * (len(r) - 2))
    solid(b, r, cx, rim_y, rx, ry, lo=len(r) - 1.2, hi=len(r) - 1)
    for y in range(N):
        for x in range(N):
            u, v = (x + 0.5 - cx) / (rx - 1.6), (y + 0.5 - rim_y - 0.3) / (ry - 1.1)
            if u * u + v * v <= 1:
                n = len(drink)
                b.put(x, y, drink, 0 if v < -0.55 else 1 if v < -0.1 + 0.25 * u else 2 if u > -0.45 or v < 0.35 else n - 1)
    t.stamp(b.outlined())


def painted_cup(drink):
    """The sky people's cup with its painted cloud, holding a drink or its own shaded inside."""
    t = Tile()
    vessel(t, CUP, 16, 12, 11, 3.8, 13, 5.5, drink)
    for x, y in ((13, 18), (14, 18), (12, 19), (15, 19), (16, 19), (11, 20), (17, 20), (12, 21), (13, 21), (14, 21), (15, 21), (16, 21)):
        t.put(x, y, CUP, 1)
    return t


def tea_cup():
    return painted_cup(CUP[1:5])


def raw_tea_cup():
    t = Tile()
    vessel(t, CLAY, 16, 12, 11, 3.8, 13, 5.5, CLAY[1:4])
    return t


def cloud_tea():
    t = painted_cup(GREENTEA)
    # a leaf afloat
    leaf(t, TEA, 14, 12.8, -8, 6, 1.1, light=0.6)
    return t


def pod_cordial():
    t = painted_cup(CORAL)
    p = Tile()
    husk(p, HUSK, 19, 7, 3.4, 6.5)
    t.stamp(p.outlined())
    for x in range(14, 25):
        if (x, 14) in t.px:
            t.put(x, 14, CORAL, 3 if x % 3 else 2)
    leaf(t, FLUSH, 9, 12, 12, 4.5, 1.2, light=0.4)
    return t


CLAY = ramp("4a332f", "6b4d43", "8f6b5a", "b18c75", "cdac92", "e2c8ae")

BLOCKS = {
    "millet_stage0": millet_stage0, "millet_stage1": millet_stage1, "millet_stage2": millet_stage2, "millet_stage3": millet_stage3,
    "wild_millet": wild_millet, "tea_bush_leaves": tea_leaves_tile, "tea_bush_spray": tea_fringe, "tea_bush_flush": tea_flush,
    "tea_bush_flush_top": tea_flush_top, "lantern_pod_ripe": lantern_pod_ripe, "lantern_pod_unripe": lantern_pod_unripe,
}
ITEMS = {
    "millet": millet_item, "millet_seeds": millet_seeds, "tea_leaves": tea_leaves_item, "dried_tea": dried_tea_item,
    "lantern_pod": lantern_pod_item, "millet_cake": millet_cake, "pod_dumpling": pod_dumpling, "cloud_tea": cloud_tea,
    "tea_cup": tea_cup, "raw_tea_cup": raw_tea_cup,
    "pod_cordial": pod_cordial,
}
MASKS = {"lantern_pod_ripe": lantern_pod_glow}


def main(args):
    out = None
    if args[:1] == ["--out"]:
        out, args = args[1], args[2:]
    unknown = set(args) - set(BLOCKS) - set(ITEMS)
    if unknown:
        sys.exit(f"unknown: {', '.join(sorted(unknown))}")
    for folder, group in (("blocks", BLOCKS), ("items", ITEMS), ("blocks_emissive", MASKS)):
        for name, draw in group.items():
            if args and name not in args:
                continue
            made = draw()
            image = made if isinstance(made, Image.Image) else made.image()
            path = os.path.join(out, f"{folder}-{name}.png") if out else os.path.join(ROOT, folder, f"{name}.png")
            os.makedirs(os.path.dirname(path), exist_ok=True)
            image.save(path)
            print(path)


if __name__ == "__main__":
    main(sys.argv[1:])
