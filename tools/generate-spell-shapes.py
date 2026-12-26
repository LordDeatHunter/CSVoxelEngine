"""Deterministic generator of the spell shape strips: the neutral gray art the spell shapes, the jet and the
charge orbs are drawn with (ShapeStrips), which the game tints to the spell's color.

Writes OpenGLTest/assets/textures/arcana/fx/shape_<name>.png and .json for
  spike   an ice spike with splinters round its foot, point up
  vine    a stretch of leafy stem, tiling along y (2 variants)
  arc     a stretch of lightning from the middle of the bottom edge to the middle of the top (4 flickers)
  lance   the blood arrow, point up
  shard   a dart, point up
  thread  two thin strands twining, tiling along y
  patch   a ragged blot seen from above
  ice     a pane of ice
  gust    a crescent of wind, bulging up
  orb     a small orb (16 px)
  jet     a hard stream of water, tiling along y and flowing up

A strip is equal square frames side by side; the top of a frame is the way the shape points or flows. Six grays from
the dark edge to the glint, hard alpha, no lone texels. Nothing is random: every variation is a hash.

Run from the repo root:
    python -I tools/generate-spell-shapes.py           (writes every strip and JSON)
    python -I tools/generate-spell-shapes.py --check   (exit 1 if any file differs)
"""

import math
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import arcana_fx_strips as strips  # noqa: E402
from arcana_fx_kit import TAU, blank, clean, disc, field, hash01, path, pnoise, poly, seg, tiled, wrapped
from arcana_fx_forms import LIGHT, blood_arrow, bolt_distance, crystal, jagged, layer, leaf, levels, rim

# dark edge -> glint; a tint multiplies these
GRAYS = ["38384A", "565664", "86868F", "B2B2BA", "DEDEE4", "FFFFFF"]


def spike_shape(t, X, Y):
    """An ice spike with splinters round its foot, point up."""
    img = blank(32)
    for x, y, a, L, w in ((7.2, 33, -0.2, 17, 3.3), (25.2, 33, 0.22, 14, 3.1), (16, 33.5, 0, 33, 6.0)):
        img = layer(img, lambda T: crystal(T, X, Y, x, y, -TAU / 4 + a, L, w))
    for x, L, a in ((11.4, 8, -0.1), (21.6, 9, 0.12)):
        img = layer(img, lambda T: crystal(T, X, Y, x, 33, -TAU / 4 + a, L, 2.1))
    b = (X * 0.5 + Y * 1.1) % 11
    img[(img == 4) & (b < 1.1)] = 5
    img[(img == 2) & (b > 9.8)] = 3
    return img


def tile_y(fn, X, Y):
    """Draws with the frame above and below in place, so what is cut at the top edge comes in at the bottom."""
    Xb, Yb = np.meshgrid(np.arange(32) + 0.5, np.arange(96) + 0.5)
    return fn(Xb, Yb - 32)[32:64]


def vine_shape(t, X, Y):
    """A leafy stem twined with a thinner one, tiling along y; the two halves of t are the two variants."""
    sg = 1 if t < 0.5 else -1

    def go(X, Y):
        img = np.zeros(X.shape, np.int64)
        cx = lambda y: 16 + sg * 4 * math.sin(TAU * y / 32)
        c2 = 16 - sg * 3.2 * np.sin(TAU * Y / 32)
        T = np.zeros(X.shape, np.int64)
        T[np.abs(X - c2) < 1.1] = 2
        T[np.abs(X - c2 + 0.3) < 0.5] = 3
        rim(T, 1)
        img = np.where(T > 0, T, img)
        c = 16 + sg * 4 * np.sin(TAU * Y / 32)
        T = np.zeros(X.shape, np.int64)
        d = X - c
        T[np.abs(d) < 2.2] = 3
        T[(np.abs(d) < 2.2) & (d < -0.2)] = 4
        T[(np.abs(d) < 2.2) & (d < -1.1)] = 5
        T[(np.abs(d) < 2.2) & (d > 1.2)] = 2
        kn = (Y + d * 0.6) % 8 < 1
        T[kn & (T > 2)] -= 1
        rim(T, 1)
        img = np.where(T > 0, T, img)
        for k in range(-1, 3):
            for i, y0 in enumerate((4, 12, 20, 28)):
                y = y0 + 32 * k
                sd = sg * (1 if i % 2 == 0 else -1)
                img = layer(
                    img,
                    lambda T: leaf(
                        T,
                        X,
                        Y,
                        cx(y) + sd * 1.2,
                        y,
                        -0.55 if sd > 0 else math.pi + 0.55,
                        9.6 - i % 2 * 1.6,
                        3.0,
                        (1, 2, 3, 4, 5),
                    ),
                )
        return img

    return tile_y(go, X, Y)


def arc_shape(t, X, Y, f):
    """A stretch of lightning with side forks, from the middle of the bottom edge to the middle of the top."""
    img = blank(32)
    p = jagged(16, 33, 16, -1, 6, 6.4, 250, f)
    d = bolt_distance(np.full(X.shape, 99.0), X, Y, p, 1.25, 1.25)
    for k in range(2):
        m = p[2 + k * 2]
        sd = 1 if hash01(251, f, k) > 0.5 else -1
        d = bolt_distance(
            d, X, Y, jagged(*m, m[0] + sd * (6 + 4 * hash01(252, f, k)), m[1] - 7, 3, 1.6, 253, f, k), 0.35, 0
        )
    img[d < 1.5] = 2
    img[d < 0.95] = 3
    img[d < 0.4] = 5
    img[d < -0.05] = 6
    return clean(img, 2)


def lance_shape(t, X, Y, f):
    """The blood arrow, point up; the game stretches it along its length, so it has no drips."""
    src = blood_arrow(t, X, Y, 0, False)
    img = np.rot90(src).copy()
    to = np.array([0, 1, 2, 3, 4, 5, 5, 6])
    img = to[img]
    return np.roll(np.roll(img, 1, 1), -2, 0)


def shard_shape(t, X, Y):
    """A cut steel dart, point up."""
    img = blank(32)
    tip, L, R, bot, mid = ((16, 0.5), (7, 12.5), (25, 12.5), (16, 31.5), (15.2, 13))
    br = pnoise(X / 1.6, Y / 9, 32, 32, 255)
    for p, c in (([tip, L, mid], 5), ([tip, R, mid], 3), ([bot, L, mid], 4), ([bot, R, mid], 2)):
        m = poly(X, Y, p)
        img[m] = c
        img[m & (br > 0.68)] = min(6, c + 1)
        img[m & (br < 0.22)] = max(1, c - 1)
    for a, b in ((tip, mid), (L, mid), (mid, bot)):
        img[(seg(X, Y, *a, *b) < 0.6) & (img > 0)] = 6
    img[(seg(X, Y, *mid, *R) < 0.6) & (img > 0)] = 4
    img[(seg(X, Y, 14.7, 3, 8.6, 11.4) < 0.8) & (img > 0)] = 6
    return rim(img, 1)


def thread_shape(t, X, Y):
    """Two strands twining, tiling along y."""

    def go(X, Y):
        img = np.zeros(X.shape, np.int64)
        c = 16 + 3.0 * np.sin(TAU * (Y / 32 + t)) + 1.5 * np.sin(TAU * (2 * Y / 32 - t))
        w = 1.5 + 0.75 * np.sin(TAU * (Y / 32 * 2 + t))
        d = X - c
        c2 = 16 - 3.4 * np.sin(TAU * (Y / 32 + t + 0.12))
        T = np.zeros(X.shape, np.int64)
        T[np.abs(X - c2) < 0.75] = 3
        img = T
        T = np.zeros(X.shape, np.int64)
        m = np.abs(d) < w
        T[m] = 4
        T[m & (d < -0.1)] = 5
        T[m & (d > 0.9)] = 3
        T[m & (np.abs(d + 0.5) < 0.6) & ((Y / 16 + t * 2) % 1 < 0.5)] = 6
        rim(T, 1)
        return np.where(T > 0, T, img)

    return tile_y(go, X, Y)


def patch_shape(t, X, Y, f):
    """A ragged blot seen from above."""
    img = blank(32)
    r = np.hypot(X - 16, Y - 16)
    a = np.arctan2(Y - 16, X - 16) / TAU
    tex = (
        pnoise(X / 4.5 + f * 0.45, Y / 4.5, 32, 32, 256) * 0.6 + pnoise(X / 2.2, Y / 2.2 - f * 0.5, 32, 32, 257) * 0.4
    )
    e = 11.2 + 4.6 * (pnoise(a * 13 % 13, a * 0 + f * 0.35, 13, 4, 258) - 0.35) + 1.3 * np.sin(a * TAU * 3 + 1)
    m = r < e
    h = np.clip((e - r) / 3, 0, 1) + tex * 1.9
    gx = np.roll(h, -1, 1) - np.roll(h, 1, 1)
    gy = np.roll(h, -1, 0) - np.roll(h, 1, 0)
    v = (gx * 0.6 + gy * 0.8) * 0.62 + 0.42 + (tex - 0.5) * 0.7
    img[m] = levels(v, (0.0, 0.22, 0.46, 0.72, 0.98))[m]
    for i in range(7):
        b = TAU * (i + 0.6 * hash01(259, i)) / 7
        x, y = (16 + math.cos(b) * 14.2, 16 + math.sin(b) * 14.2)
        k = disc(X, Y, x, y, 1.25 + 0.6 * hash01(260, i) + 0.25 * f)
        img[k & (img == 0)] = 4
    return rim(clean(img, 2), 1)


def ice_shape(t, X, Y):
    """A pane of ice with a beveled edge and a crack."""
    img = blank(32)
    ax, ay = (np.abs(X - 16), np.abs(Y - 16))
    m = (ax < 15) & (ay < 15) & (ax + ay < 27)
    b = X + Y
    n = pnoise(X / 3 + Y / 9, Y / 3 - X / 9, 64, 64, 261)
    img[m] = levels(0.55 - (b - 32) / 60 + (n - 0.5) * 0.3, (-9, 0.3, 0.5, 0.74, 9))[m]
    e = np.maximum(np.maximum(ax - 12.2, ay - 12.2), (ax + ay - 23.4) * 0.8)
    br = m & (e > 0)
    up = Y - 16 < -(X - 16)
    img[br & up] = 5
    img[br & ~up] = 2
    img[br & up & (e > 1.6)] = 6
    img[br & ~up & (e < 0.9)] = 3
    ins = m & ~br
    for o, w, c in ((22, 2.2, 6), (27.5, 0.8, 5), (43, 1.4, 5)):
        img[ins & (np.abs(b - o) < w)] = c
    for p in (
        jagged(27, 8, 17, 17, 4, 1.8, 262),
        jagged(17, 17, 9, 26, 4, 1.8, 263),
        jagged(17, 17, 24, 25, 3, 1.6, 264),
    ):
        d = path(X, Y, p)
        img[ins & (d < 0.6)] = 2
        k = np.roll(d, 1, 0)
        img[ins & (k < 0.6) & (d >= 0.6)] = 6
    return rim(img, 1)


def gust_shape(t, X, Y, f):
    """A crescent of wind bulging up, with two streaks sliding under it."""
    img = blank(32)
    r = np.hypot(X - 16, Y - 31)
    a = np.arctan2(X - 16, -(Y - 31))

    def crescent(R, w, a0, H, c, edge):
        nonlocal img
        ww = w * np.clip(1 - ((a - a0) / H) ** 2, 0, 1) ** 0.8
        d = r - R
        m = (np.abs(d) < ww) & (np.abs(a - a0) < H)
        T = blank(32)
        T[m] = c[1]
        T[m & (d > ww * 0.2)] = c[0]
        T[m & (d < -ww * 0.4)] = c[2]
        T = clean(T, 2)
        rim(T, edge)
        img = np.where(img > 0, img, T)

    crescent(26.0, 2.9, 0, 0.62, (6, 5, 4), 2)
    s = [-0.1, 0.02, 0.12][f]
    crescent(19.8, 1.5, s, 0.5, (5, 4, 3), 1)
    crescent(14.6, 1.25, -s * 1.4, 0.46, (4, 3, 3), 1)
    return clean(img, 2)


def orb_shape(t, X, Y, f):
    """A small shaded orb."""
    img = blank(16)
    R = 5.0 + 0.9 * f
    r = np.hypot(X - 8, Y - 8) / R
    m = r < 1
    z = np.sqrt(np.clip(1 - r * r, 0, 1))
    li = ((X - 8) * LIGHT[0] + (Y - 8) * LIGHT[1]) / R + z * LIGHT[2]
    img[m] = levels(li, (-0.3, 0.02, 0.42, 0.72, 2))[m]
    img[m & (r > 0.7) & (li < -0.05)] = 3
    img[disc(X, Y, 8 - R * 0.36, 8 - R * 0.4, R * 0.3)] = 6
    return rim(img, 1)


def jet_shape(t, X, Y):
    """A hard stream of water flowing up, with drops flung off both sides; tiles along y."""
    yy = (Y + t * 32) % 32
    fl = wrapped(tiled(field("flame")[9][:, 16:48], 0), X, yy)
    fl = np.where(True, fl, fl)
    n = lambda k, p, s: pnoise(yy / 32 * p, X * 0 + k, p, 64, s)
    L = 7.0 + (n(1, 8, 270) - 0.5) * 4.2
    Rr = 25.0 + (n(2, 8, 271) - 0.5) * 4.2
    q = (X - L) / (Rr - L)
    m = (q > 0) & (q < 1)
    st = pnoise(X / 2.1 + 20 + (n(3, 4, 272) - 0.5) * 2, yy / 8, 64, 4, 273)
    v = 0.86 - 0.8 * q + (st - 0.5) * 0.85 + (fl - 0.5) * 0.25
    img = blank(32)
    img[m] = levels(v, (-9, 0.12, 0.36, 0.62, 0.9))[m]
    img[m & (q > 0.88)] = 2
    img[m & (q < 0.13)] = 5
    img[m & (np.abs(q - 0.27) < 0.07) & (n(5, 8, 274) > 0.42)] = 6
    img[m & (np.abs(q - 0.6) < 0.05) & (n(6, 8, 275) > 0.58)] = 6
    for k in range(4):
        y0 = hash01(276, k) * 32
        dy = (yy - y0 + 16) % 32 - 16
        sd = -1 if k % 2 else 1
        x = (4.2 if sd < 0 else 27.8) + sd * 1.0 * hash01(277, k)
        s = 1.2 + 0.7 * hash01(278, k)
        d = (X - x) ** 2 + (dy / 1.5) ** 2 < s * s
        img[d & ~m] = 5
        img[d & ~m & (X > x + 0.3)] = 4
    w = np.vstack([img, img, img])
    rim(w, 1)
    return clean(w[32:64], 2, wrap=True)


# name: (draw, frame size, frames, seconds a frame, whether it draws by frame number as well)
SHAPES = {
    "spike": (spike_shape, 32, 1, 0.5, False),
    "vine": (vine_shape, 32, 2, 0.5, False),
    "arc": (arc_shape, 32, 4, 0.05, True),
    "lance": (lance_shape, 32, 8, 0.07, True),
    "shard": (shard_shape, 32, 1, 0.5, False),
    "thread": (thread_shape, 32, 3, 0.08, False),
    "patch": (patch_shape, 32, 2, 0.45, True),
    "ice": (ice_shape, 32, 1, 0.5, False),
    "gust": (gust_shape, 32, 3, 0.07, True),
    "orb": (orb_shape, 16, 2, 0.16, True),
    "jet": (jet_shape, 32, 8, 0.04, False),
}


def jobs():
    """Yields (name, strip, meta) for every shape; the lightning is light, so it glows."""
    for name, (draw, size, frames, seconds, per_frame) in SHAPES.items():
        strip = strips.render("shape_" + name, draw, size, frames, strips.palette(GRAYS), True, per_frame)
        yield "shape_" + name, strip, strips.meta(size, frames, seconds, True, "glow" if name == "arc" else "alpha")


if __name__ == "__main__":
    strips.write(jobs(), "--check" in sys.argv)
