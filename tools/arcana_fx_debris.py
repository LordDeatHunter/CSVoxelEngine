"""What the impacts of the spell effect strips throw off and leave behind: sparks, dust, slabs, splinters, shards,
crumbs, petals, and the larger things only a hit shows (a clock, a crown of water, the gravity icon's weight). Used by
arcana_fx_impacts.py; nothing here writes a file. Particles are flung on hashed, fixed paths.
"""

import functools
import math
import os

import numpy as np
from PIL import Image, ImageDraw

import arcana_art_common as art
from arcana_fx_kit import TAU, blank, disc, ease_out, grid, hash01, pnoise, poly, rot, seg
from arcana_fx_forms import LIGHT, SHARD, layer, levels, over, rim, solid3

# The colors of the gravity icon, as swatches of the gravity palette
WEIGHT_SWATCHES = {
    "150B3E": 1,
    "160C40": 1,
    "1C1058": 1,
    "2A1B80": 2,
    "2F2190": 2,
    "4334B4": 3,
    "5242CC": 4,
    "6554DC": 4,
    "7A6CFF": 5,
    "9C90FF": 6,
    "ADA4FF": 6,
    "EAE6FF": 7,
}


def fling(seed, i, count, age, reach, gravity=0.0, lift=0.0, spread=TAU, aim=0.0, center=(32, 32)):
    """Where particle i of count is at age 0..1: eased out along its hashed direction, then pulled by gravity.
    Returns (x, y, direction)."""
    if spread < TAU:
        a = aim + (hash01(seed, i, 1) - 0.5) * spread
    else:
        a = TAU * (i + hash01(seed, i, 1) * 0.8) / count
    far = reach * (0.55 + 0.45 * hash01(seed, i, 2)) * ease_out(age)
    return center[0] + math.cos(a) * far, center[1] + math.sin(a) * far + gravity * age * age - lift * age, a


@functools.cache
def icon_weight():
    """The weight of the gravity icon as swatches of the gravity palette, without the icon's four orbs."""
    icon = np.asarray(
        Image.open(os.path.join(art.TEXTURES, "arcana", "aspects", "gravity.png")).convert("RGBA")
    ).astype(int)
    weight = np.zeros((32, 32), int)
    for color, swatch in WEIGHT_SWATCHES.items():
        weight[(icon[..., 3] > 0) & (icon[..., :3] == np.array(art.rgb(color))).all(-1)] = swatch
    part = np.zeros((32, 32), int)
    part[16, 10] = 1  # a texel of the weight: what it is joined to is the weight
    for _ in range(80):
        grown = part | np.roll(part, 1, 0) | np.roll(part, -1, 0) | np.roll(part, 1, 1) | np.roll(part, -1, 1)
        part = grown & (weight > 1)
    near = part.copy()
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            near |= np.roll(np.roll(part, dy, 0), dx, 1)
    return weight * (near & ((weight == 1) | part))


def water_crown(img, X, Y, cx, cy, rx, h, t, seed, flare=0.34, n=7, sq=0.36):
    """The crown a splash throws up: a ring wall with n points, the far side drawn first."""
    size = img.shape[0]
    T = np.linspace(0, TAU, 560, endpoint=False)
    order = np.argsort(np.sin(T))
    tip = np.array(
        [
            max(0, math.cos((a * n + seed) / 1.0)) ** 2.2
            * (0.62 + 0.38 * hash01(seed, int((a * n + seed) / TAU + 0.5) % n))
            for a in T
        ]
    )
    H = h * (0.42 + 0.58 * tip)
    U = np.linspace(0, 1, 64)
    for back in (True, False):
        for a_i in order:
            a = T[a_i]
            s = math.sin(a)
            if (s < 0) != back:
                continue
            hh = H[a_i]
            f = 1 + flare * U**1.6 * (0.7 + 0.5 * tip[a_i])
            xs = cx + math.cos(a) * rx * f
            ys = cy + s * rx * sq * f - hh * U
            fl = pnoise(np.full(64, a / TAU * 20) % 20, U * 3 - t * 7 + 20, 20, 64, seed + 3)
            v = 0.4 - 0.34 * math.cos(a) if not back else 0.12 + 0.2 * math.cos(a)
            v = v + (fl - 0.5) * 0.75 + U * 0.42 - (0.12 if back else 0)
            c = levels(v, (0.08, 0.26, 0.46, 0.66, 0.84, 1.06))
            c[U > 1 - 1.9 / max(hh, 2)] = 7 if not back else 6
            ix = np.floor(xs).astype(int)
            iy = np.floor(ys).astype(int)
            ok = (ix >= 0) & (ix < size) & (iy >= 0) & (iy < size)
            img[iy[ok], ix[ok]] = c[ok]
    return (T, tip, H)


def dust_bank(img, X, Y, items, tex, cols, cut):
    """A bank of dust: one height field of round puffs, lit as one body."""
    h = np.full(X.shape, -9.0)
    for x, y, r in items:
        if r > 0.6:
            h = np.maximum(h, (1 - ((X - x) ** 2 + (Y - y) ** 2) / (r * r)) * r * 0.5)
    h = h + (tex - 0.5) * 3.2
    m = h > cut
    hh = np.where(m, h, cut)
    gx = np.roll(hh, -1, 1) - np.roll(hh, 1, 1)
    gy = np.roll(hh, -1, 0) - np.roll(hh, 1, 0)
    v = (gx * 0.5 + gy * 0.8) * 0.42 + 0.45 + (tex - 0.5) * 0.3
    img[m] = cols[0]
    img[m & (v > 0.42)] = cols[1]
    img[m & (v > 0.78)] = cols[2]
    return m


def rock_slab(img, X, Y, bx, by, a, L, w, seed, sink):
    """A slab of rock driven up out of the ground at (bx, by), leaning along angle a."""
    ux, uy = (math.cos(a), math.sin(a))
    nx, ny = (-uy, ux)
    o = -L * sink
    f = lambda s, k: (bx + ux * (o + s * L) + nx * k * w, by + uy * (o + s * L) + ny * k * w)
    j = [(hash01(seed, i) - 0.5) * 0.35 for i in range(8)]
    lit = [
        f(0, -1),
        f(0.62 + j[0], -1.05),
        f(0.86 + j[1], -0.75),
        f(1, -0.05 + j[2]),
        f(0.55, 0.15 + j[3] * 0.5),
        f(0, 0.1),
    ]
    dk = [f(0, 0.1), f(0.55, 0.15 + j[3] * 0.5), f(1, -0.05 + j[2]), f(0.8 + j[4], 0.6), f(0.5 + j[5], 1.0), f(0, 1)]
    if nx * LIGHT[0] + ny * LIGHT[1] > 0:
        lit, dk = (dk, lit)

    def fill(p):
        im = Image.new("L", (img.shape[1] * 4, img.shape[0] * 4))
        ImageDraw.Draw(im).polygon([(x * 4, y * 4) for x, y in p], fill=255)
        return np.asarray(im.resize(img.shape[::-1], Image.BOX)) > 127

    A, B = (fill(lit), fill(dk))
    al = ((X - bx) * ux + (Y - by) * uy) / L - o / L
    tx = pnoise(((X - bx) * nx + (Y - by) * ny) / 3 + 16, al * 9 + seed * 3, 32, 64, seed)
    tmp = blank(img.shape[0])
    tmp[B] = 2
    tmp[B & (tx > 0.6)] = 3
    tmp[A] = 4
    tmp[A & (tx > 0.45)] = 5
    tmp[A & (tx > 0.75)] = 6
    tmp[A & (tx < 0.2)] = 3
    rim(tmp, 1)
    tmp[Y > by] = 0
    return np.where(tmp > 0, tmp, img)


def sparks(img, X, Y, cx, cy, t, n, reach, seed, g=26, span=0.8, spread=TAU, aim=0):
    """Sparks thrown from a point, each a short streak that cools and falls."""
    for i in range(n):
        q = t / (span * (0.6 + 0.4 * hash01(seed, i, 4)))
        if q >= 1:
            continue

        def at(u):
            x, y, _ = fling(seed, i, n, max(0, u), reach, gravity=g, spread=spread, aim=aim, center=(cx, cy))
            return (x, y)

        p0, p1 = (at(q), at(q - 0.13))
        c = [7, 8, 8, 9, 10][min(4, int(q * 5))]
        img[seg(X, Y, *p0, *p1) < (1.0 if q < 0.6 else 0.75)] = c
        if q < 0.55:
            img[disc(X, Y, *p0, 1.1)] = 7


def glint_flash(img, X, Y, cx, cy, q, L, cols=(6, 7)):
    """A four-pointed flash that shrinks as q runs 0 to 1."""
    ax, ay = (abs(X - cx), abs(Y - cy))
    L = L * (1 - q)
    img[(ax * ay < L * 0.55) & (ax < L) & (ay < L)] = cols[0]
    img[(ax * ay < L * 0.2) & (ax < L - 1.5) & (ay < L - 1.5)] = cols[1]


def steel_sliver(T, X, Y, x, y, R, s):
    """One small steel dart."""
    m, fac, li, z, O = solid3(X, Y, x, y, SHARD, R, s)
    T[m] = levels(li, (-0.3, 0.05, 0.4, 0.7))[m] + 1


def smoke_bank(X, Y, items, tex, amp=3.0):
    """The height field of round puffs, and which puff is in front at every texel."""
    h = np.full(X.shape, -9.0)
    own = np.zeros(X.shape)
    for k, (x, y, r) in enumerate(items):
        if r <= 0.6:
            continue
        q = (1 - ((X - x) ** 2 + (Y - y) ** 2) / (r * r)) * r * 0.5
        m = q > h
        h = np.where(m, q, h)
        own = np.where(m, k, own)
    h = h + (tex - 0.5) * amp
    hh = np.maximum(h, 0)
    gx = np.roll(hh, -1, 1) - np.roll(hh, 1, 1)
    gy = np.roll(hh, -1, 0) - np.roll(hh, 1, 0)
    return (h, (gx * 0.5 + gy * 0.8) * 0.42 + 0.45, own)


def petal(T, X, Y, cx, cy, a, L, w):
    """One petal from a flower's heart."""
    ux, uy = (math.cos(a), math.sin(a))
    u = ((X - cx) * ux + (Y - cy) * uy) / max(L, 0.1)
    v = -(X - cx) * uy + (Y - cy) * ux
    m = (u >= 0) & (u <= 1) & (np.abs(v) < w * np.sin(np.pi * np.clip(u, 0, 1) ** 1.25) ** 0.7 + 0.2)
    T[m] = 8
    T[m & (u > 0.42)] = 9
    T[m & (np.abs(v) < 0.6) & (u < 0.7)] = 8
    T[m & ((X - cx) * -0.4 + (Y - cy) * -0.8 < -L * 0.45) & (u > 0.6)] = 8


def flower(img, X, Y, cx, cy, R, op, turn):
    """A flower opening: two rings of petals round a heart; op is how far it is open."""
    for n, rr, o in ((7, 1.0, 0), (5, 0.62, 0.4)):
        for k in range(n):
            a = turn + o + k * TAU / n
            img = layer(img, lambda T: petal(T, X, Y, cx, cy, a, R * rr * op, R * 0.3 * rr), 7)

    def heart(T):
        T[disc(X, Y, cx, cy, max(1.2, R * 0.2))] = 10

    return layer(img, heart, 7)


def liquid(img, X, Y, items, th=(0.05, 0.3, 0.62, 0.95, 1.35), gloss=True, sharp=1.0):
    """Balls of liquid flowing into each other, lit as one wet body."""
    f = np.zeros(X.shape)
    gx = np.zeros(X.shape)
    gy = np.zeros(X.shape)
    for x, y, r in items:
        if r < 0.5:
            continue
        d2 = ((X - x) ** 2 + (Y - y) ** 2) / (r * r) + 0.02
        k = np.clip(1.6 - d2, 0, None) ** 2
        f += k
        gx += k * (X - x) / r
        gy += k * (Y - y) / r
    m = f > 0.36
    nx, ny = (gx / (f + 1e-06), gy / (f + 1e-06))
    v = -(nx * 0.55 + ny * 0.85) * sharp + 0.45 + np.clip(f - 0.36, 0, 1.2) * 0.28
    img[m] = levels(v, th)[m]
    img[m & (img == 1)] = 2
    return (m, v)


def clock_face(img, X, Y, cx, cy, R, hm, hh, ticks=12, turn=0.0, face=True):
    """A brass clock with its hands at the given turns."""
    r = np.hypot(X - cx, Y - cy)
    li = -((X - cx) * 0.55 + (Y - cy) * 0.83) / np.maximum(r, 0.1)
    m = r < R
    img[m] = 3
    img[m & (li > -0.2)] = 4
    img[m & (li > 0.45)] = 5
    img[m & (li > 0.88)] = 6
    img[r < R * 0.84] = 1
    if face:
        f = r < R * 0.8
        img[f] = 2
        img[f & (X - cx + (Y - cy) < -R * 0.5)] = 3
    for k in range(ticks):
        a = turn + k * TAU / ticks
        e = k % 3 == 0
        img[
            seg(
                X,
                Y,
                cx + math.cos(a) * R * (0.56 if e else 0.64),
                cy + math.sin(a) * R * (0.56 if e else 0.64),
                cx + math.cos(a) * R * 0.7,
                cy + math.sin(a) * R * 0.7,
            )
            < (0.8 if R < 20 or e else 0.7)
        ] = (
            6 if e else 4
        )
    for a, L, w, c in ((hh, 0.42, 0.95, 5), (hm, 0.66, 0.85, 7)):
        e = (cx + math.cos(a) * R * L, cy + math.sin(a) * R * L)
        img[seg(X, Y, cx + 0.6, cy + 0.8, e[0] + 0.6, e[1] + 0.8) < w] = 1
        img[seg(X, Y, cx, cy, *e) < w] = c
    img[r < R * 0.12 + 0.6] = 6


def tumbling_shards(img, X, Y, cells, q, spin, tx, sz=64):
    """Pieces of a pane, each a flat plate that tumbles and falls: cells are pane_cells'."""
    for cx, cy, m0, dx, dy, sd in cells:
        x0, y0 = (cx + dx * ease_out(q, 1.6), cy + dy * ease_out(q, 1.6) + 20 * q * q)
        w = q * spin * (1 + hash01(sd, 1)) * (1 if sd % 2 else -1)
        fl = math.cos(q * (5 + 6 * hash01(sd, 2)))
        s = 1 - max(0, q - 0.45) / 0.6
        if s < 0.15:
            continue
        c, sn = (math.cos(w), math.sin(w))
        f = max(0.22, abs(fl))
        u = ((X - x0) * c + (Y - y0) * sn) / f / s
        v = (-(X - x0) * sn + (Y - y0) * c) / s
        ix, iy = (np.floor(u + cx).astype(int), np.floor(v + cy).astype(int))
        ok = (ix >= 0) & (ix < sz) & (iy >= 0) & (iy < sz)
        m = np.zeros(X.shape, bool)
        m[ok] = m0[iy[ok], ix[ok]]
        T = blank(sz)
        b = X - x0 + (Y - y0)
        base = [4, 9, 8, 5][int(hash01(sd, 3) * 4)] if fl > 0 else [3, 7, 8][int(hash01(sd, 4) * 3)]
        T[m] = base
        T[m & (np.abs((b + sd * 3) / 9 % 1 - 0.5) < 0.16)] = 6
        T[m & (np.abs((b + sd * 3) / 9 % 1 - 0.8) < 0.1)] = 9
        rim(T, 1 if fl > 0 else 2)
        img = over(img, T)
    return img


def pane_cells(inside, seed, n, cx=32, cy=32, push=22):
    """Breaks a pane into n + 1 pieces round its middle, and the cracks between them."""
    X, Y = grid(64)
    P_ = [(cx, cy)]
    for i in range(n):
        a = TAU * (i + 0.6 * hash01(seed, i)) / n
        r = (6 if i % 2 else 14) * (0.8 + 0.5 * hash01(seed, i, 2))
        P_.append((cx + math.cos(a) * r, cy + math.sin(a) * r * 1.1))
    d = np.stack([np.hypot(X - x, Y - y) for x, y in P_])
    o = np.argmin(d, 0)
    so = np.sort(d, 0)
    out = []
    for i, (x, y) in enumerate(P_):
        m = inside & (o == i)
        if m.sum() < 4:
            continue
        mx, my = (X[m].mean(), Y[m].mean())
        a = math.atan2(my - cy, mx - cx) if i else -1.2
        k = push * (0.55 + 0.6 * hash01(seed, i, 4))
        out.append((mx, my, m, math.cos(a) * k, math.sin(a) * k - 5, seed + i))
    return (out, (so[1] - so[0] < 1.1) & inside)


def crumbs(img, X, Y, t0, t, n, seed, reach, c=(4, 5, 12)):
    """Crumbs that fly out from the middle from t0 on, and fall."""
    q = (t - t0) / (1 - t0)
    if q <= 0:
        return img
    for i in range(n):
        x, y, a = fling(seed, i, n, q, reach, gravity=24)
        s = (1.3 + 1.6 * hash01(seed, i, 7)) * (1 - q) ** 0.5
        if s > 0.8:
            T = blank(64)
            T[poly(X, Y, rot([(-1, -0.6), (0.9, -0.8), (1, 0.5), (-0.5, 1)], x, y, a + q * 7, s))] = c[i % len(c)]
            rim(T, 1)
            img = np.where(img > 0, img, T)
    return img
