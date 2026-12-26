"""The 17 impact one-shots of the spell effect strips: one draw function per aspect, each returning a 64x64 frame of
palette indices for a time t in [0, 1]; the frame at t = 1 is left empty. generate-arcana-fx.py makes the strips.

Each hit is its own event in its own matter, not one recipe recolored. Particles are flung on hashed, fixed paths;
the rolling detail of smoke, foam and dust comes from the Pixel Composer fields.
"""

import math

import numpy as np

from arcana_fx_kit import TAU, blank, clean, dashes, disc, ease_out, field, hash01, path, pnoise, ring, seg
from arcana_fx_forms import (
    bell,
    black_hole,
    bolt_distance,
    crystal,
    flame_tongues,
    jagged,
    layer,
    leaf,
    levels,
    maw,
    mirror_frame,
    over,
    paint_bolt,
    ribbon,
    rim,
    rock,
    rock_planes,
    shard_planes,
    solid3,
    sound_arcs,
    steel_solid,
    turn3,
    whirlwind,
)
from arcana_fx_debris import (
    clock_face,
    crumbs,
    dust_bank,
    fling,
    flower,
    glint_flash,
    icon_weight,
    liquid,
    pane_cells,
    rock_slab,
    smoke_bank,
    sparks,
    steel_sliver,
    tumbling_shards,
    water_crown,
)

SIZE = 64


def void_impact(t, X, Y):
    """Everything is drawn into the singularity, which snaps shut and lets go a ring."""
    img = blank(64)
    r = np.hypot(X - 32, Y - 32)
    g = ease_out(t / 0.22)
    shut = max(0, (t - 0.42) / 0.36)
    s = (0.5 + 1.75 * g) * (1 - min(1, shut)) ** 0.7
    if s > 0.28:
        black_hole(img, X, Y, 32, 32, s, t * 7, -0.3, 1 + 0.5 * math.sin(t * 20) * 0, 1.0 + 0.12 * g)
    if t < 0.3:
        q = t / 0.3
        m = ring(X, Y, 32, 32, 8 + 23 * ease_out(q), 3.4 * (1 - q) + 0.7)
        img[m & (img == 0)] = [7, 6, 5, 4, 3][min(4, int(q * 5))]
    if 0.7 < t < 0.99:
        q = (t - 0.7) / 0.29
        u = (X - 32) * math.cos(-0.3) + (Y - 32) * math.sin(-0.3)
        v = -(X - 32) * math.sin(-0.3) + (Y - 32) * math.cos(-0.3)
        L = 29 * (1 - q) ** 0.5
        th = 2.6 * (1 - q) * (1 - np.clip(abs(u) / L, 0, 1))
        img[(abs(v) < th + 0.45) & (abs(u) < L)] = 5
        img[(abs(v) < th) & (abs(u) < L * 0.8)] = 6
        img[(abs(v) < th * 0.55) & (abs(u) < L * 0.6)] = 7
        img[r < 4.5 * (1 - q)] = 7
    return clean(img, 2)


def water_impact(t, X, Y):
    """A crown splash; it stands on a ground line near the bottom of the frame."""
    img = blank(64)
    cx, cy = (32, 48)
    rise = math.sin(math.pi * min(1, (t + 0.04) / 0.74)) ** 0.7 if t < 0.7 else 0
    rx = 6 + 13 * ease_out(t / 0.55)
    for k, st in enumerate((0.12, 0.34)):
        if t > st:
            q = (t - st) / (1 - st)
            m = ring(X, Y, cx, cy + 1, rx + 2 + (27 - rx) * ease_out(q), 2.6 * (1 - q) + 1.1, 0.36) & dashes(
                X, Y, cx, cy, 6, 1 - 0.75 * q, 0.05 * k + 0.02
            )
            img[m] = [6, 5, 4, 3][min(3, int(q * 4))]
    if t > 0.45:
        q = min(1, (t - 0.45) / 0.4)
        m = disc(X, Y, cx, cy + 1, (rx + 2) * (1 - q) ** 0.5 + 0.1, 0.36)
        img[m] = 3
        img[m & (pnoise(X / 5 + t * 3, Y / 2, 16, 32, 4) > 0.58)] = 5
    if rise > 0.06:
        T, tip, H = water_crown(img, X, Y, cx, cy, rx, 27 * rise, t, 2)
    for i in range(11):
        q = t / 0.92
        a = TAU * (i + 0.3 * hash01(5, i)) / 11
        far = (9 + 15 * ease_out(q)) * (0.75 + 0.35 * hash01(6, i))
        x = cx + math.cos(a) * far
        y = cy + math.sin(a) * far * 0.36 - 8 - (44 + 44 * hash01(7, i)) * q + (70 + 14 * hash01(9, i)) * q * q
        if q < 0.05 or y > cy + math.sin(a) * far * 0.36:
            continue
        s = 1.3 + 1.2 * hash01(8, i)
        img[disc(X, Y, x, y, s + 0.9)] = 1
        img[disc(X, Y, x, y, s)] = 5
        img[disc(X, Y, x - 0.5, y - 0.5, s * 0.55)] = 7
    return rim(clean(img, 3), 1) if t < 0.8 else clean(img, 2)


def earth_impact(t, X, Y):
    """Slabs of rock burst out of the ground in a bank of dust, on a ground line."""
    img = blank(64)
    cx, cy = (32, 51)
    tex = field("vapor")[min(31, int(t * 18))]
    items = [(-1.0, 24, 4.2, -10), (1.0, 25, 4.3, 10), (-0.5, 35, 5.4, -6), (0.55, 32, 5.2, 7), (0.03, 45, 6.6, 0)]
    die = max(0, (t - 0.5) / 0.42)
    for i, (a, L, w, dx) in enumerate(items):
        st = 0.02 + 0.03 * (4 - i) * 0.6
        up = ease_out((t - st) / 0.16, 3)
        sk = 1 - up + die**1.4 * 1.05
        if sk < 1:
            img = rock_slab(img, X, Y, cx + dx, cy, -TAU / 4 + a, L, w, 60 + i, sk)
    out = ease_out(t / 0.4)
    d2 = max(0, (t - 0.3) / 0.68)
    dust_bank(
        img,
        X,
        Y,
        [
            (
                cx + (i - 3.5) * (3 + 4.6 * out),
                cy - 1 - 2.5 * hash01(66, i),
                (3.5 + 4.6 * out * (0.75 + 0.5 * hash01(67, i))) * (1 - 0.35 * d2),
            )
            for i in range(8)
        ],
        tex,
        (7, 8, 9),
        0.2 + d2 * 3.0,
    )
    for i in range(8):
        q = min(1, t / 0.7)
        ax = (i - 3.5) / 3.5
        x = cx + (ax * 22 + math.copysign(7, ax)) * ease_out(q, 1.6)
        y = cy - 4 - 4 * (8 + 26 * hash01(68, i) * abs(ax)) * q * (1 - q)
        if 0.05 < q < 0.96:
            tmp = blank(64)
            rock(
                tmp,
                X,
                Y,
                x,
                y,
                rock_planes(80 + i, 10, 0.3),
                turn3((0.3, 0.4, 1), q * 9),
                1.9 + 1.3 * hash01(69, i),
                edge=False,
            )
            rim(tmp, 1)
            img = np.where(tmp > 0, tmp, img)
    img[Y > 55] = 0
    return clean(img, 3)


def metal_impact(t, X, Y):
    """A flash, sparks and steel splinters thrown off the hit."""
    img = blank(64)
    c = 32
    if 0.03 < t < 0.45:
        q = t / 0.45
        img[ring(X, Y, c, c, 7 + 22 * ease_out(q), 2.4 * (1 - q) + 0.8)] = [6, 5, 4, 3][min(3, int(q * 4))]
    sparks(img, X, Y, c, c, t, 14, 30, 31)
    for i in range(9):
        q = min(1, t / 0.9)
        a = TAU * (i + 0.6 * hash01(32, i)) / 9
        far = 5 + 24 * ease_out(q, 2.4) * (0.7 + 0.4 * hash01(33, i))
        x, y = (c + math.cos(a) * far, c + math.sin(a) * far + 15 * q * q)
        s = (8.5 + 4.5 * hash01(34, i)) * (1 if q < 0.55 else max(0, (1 - q) / 0.45) ** 0.7)
        if s < 2.2:
            continue
        R = turn3((0, 0, 1), a + q**1.5 * 3 * (1 if i % 2 else -1)) @ turn3((1, 0, 0), i + q * 9)
        tmp = blank(64)
        steel_solid(tmp, X, Y, x, y, shard_planes(1, 0.3, 0.2, 0.5), R, s, edge=s > 5)
        rim(tmp, 1)
        img = np.where(tmp > 0, tmp, img)
    if t < 0.3:
        glint_flash(img, X, Y, c, c, t / 0.3, 24)
        img[disc(X, Y, c, c, 7 * (1 - t / 0.3))] = 7
    return clean(img, 2)


def fire_impact(t, X, Y):
    """A ring of flame tongues that spreads and burns out."""
    img = blank(64)
    c = 32
    r = np.hypot(X - c, Y - c)
    go = ease_out((t + 0.05) / 0.6)
    die = max(0, (t - 0.4) / 0.58)
    roll = field("flame")[min(31, int(t * 20))][::-1]
    v = flame_tongues(
        X,
        Y,
        c,
        c,
        15,
        33,
        t * 1.6,
        3 + 17 * go,
        (6 + 8 * math.sin(math.pi * min(1, t + 0.2))) * (1 - 0.5 * die),
        6.2 * (1 - 0.55 * die),
        0.25,
    )
    core = 1.35 - (r / (6 + 15 * go)) ** 2 - t * 1.3
    v = np.maximum(v * (1.12 - 0.5 * t), core)
    hole = r < 24 * ease_out(max(0, t - 0.16) / 0.5)
    v = v + (roll - 0.5) * 0.55 - np.where(hole, (24 * ease_out(max(0, t - 0.16) / 0.5) - r) * 0.09, 0)
    m = v > 0.1 + die * 0.42
    img[m] = levels(v - die * 0.3, (0.1, 0.22, 0.38, 0.56, 0.74, 0.95))[m]
    return rim(clean(img, 3), 1)


def frost_impact(t, X, Y):
    """Crystals burst outward in a frosty ring, then shatter."""
    img = blank(64)
    g = ease_out(t / 0.2, 3)
    br = max(0, (t - 0.5) / 0.3)
    r = np.hypot(X - 32, Y - 32)
    q = t / 0.8
    tex = field("vapor")[min(31, int(t * 18))]
    if t < 0.8:
        m = np.abs(r - (8 + 22 * ease_out(q))) < (5 * (1 - q) + 1) * (0.3 + tex * 1.2)
        img[m] = 4 if q < 0.4 else 3
        img[m & (tex > 0.6)] = 5
    if br < 1:
        for i in sorted(range(11), key=lambda i: -hash01(63, i)):
            a = TAU * (i + 0.5 * hash01(64, i)) / 11
            L = (15 + 14 * hash01(63, i)) * (0.25 + 0.75 * g)
            o = br * 10
            if br > 0.0:
                L *= 1 - 0.75 * br
            img = layer(
                img,
                lambda T: crystal(
                    T,
                    X,
                    Y,
                    32 + math.cos(a) * (1 + o),
                    32 + math.sin(a) * (1 + o),
                    a,
                    max(4, L),
                    (2.6 + 1.2 * hash01(65, i)) * (1 - 0.5 * br),
                ),
            )
    if t > 0.42:
        for i in range(16):
            q = (t - 0.42) / 0.55
            a = TAU * (i + hash01(66, i)) / 16
            far = 8 + 20 * hash01(67, i) + 9 * ease_out(q)
            s = (3.4 + 2.6 * hash01(68, i)) * (1 - q) ** 0.7
            if s > 1.4:
                img = layer(
                    img,
                    lambda T: steel_sliver(
                        T,
                        X,
                        Y,
                        32 + math.cos(a) * far,
                        32 + math.sin(a) * far + 12 * q * q,
                        turn3((0, 0, 1), a + q * 6) @ turn3((1, 0, 0), i + q * 8),
                        s,
                    ),
                )
    if t < 0.2:
        img[r < 12 * (1 - t / 0.2)] = 6
    return clean(img, 2)


def air_impact(t, X, Y):
    """A tornado in a bank of dust that tears itself apart."""
    img = blank(64)
    if t >= 0.98:
        return img
    go = ease_out((t + 0.08) / 0.3)
    die = max(0, (t - 0.55) / 0.43)
    tex = field("vapor")[min(31, int(t * 18))]
    its = [
        (
            32 + math.cos(TAU * i / 10 - t * 5) * (8 + 18 * go),
            56 + math.sin(TAU * i / 10 - t * 5) * (2 + 3 * go),
            (5.5 - 2.5 * die) * (1 - die) ** 0.4,
        )
        for i in range(10)
    ]

    def dust(which):
        nonlocal img
        h, li, _ = smoke_bank(X, Y, [p for p in its if (p[1] > 56) == which], tex, 2.0)
        m = h > 0.3 + die * 1.5
        T = blank(64)
        T[m] = 3
        T[m & (li > 0.45)] = 4
        T[m & (li > 0.75)] = 5
        rim(T, 2)
        img = over(img, T)

    dust(False)
    T = blank(64)
    top = 50 - 46 * go
    whirlwind(T, X, Y, 32, top, 58, (10 + 15 * go) * (1 + 0.25 * die), 3.0, t * 3, 9, 3.4, die * 0.9)
    if die < 0.5:
        c = 32 + 3.4 * math.sin(-t * 3 * TAU)
        m = disc(X, Y, c, top + 0.5, (9 + 14.5 * go) * (1 + 0.25 * die), 0.2)
        T[m] = 2
        T[m & ~disc(X, Y, c, top + 1.4, (7 + 13.5 * go) * (1 + 0.25 * die), 0.17)] = 5
    if die > 0:
        T[pnoise(X / 5 + t * 9, Y / 2.2, 64, 64, 79) < die * 1.05] = 0
    rim(T, 1)
    img = over(img, clean(T, 3))
    dust(True)
    return clean(img, 3)


def growth_impact(t, X, Y):
    """Leafy vines curl out round a flower that opens, then wither."""
    img = blank(64)
    g = ease_out((t + 0.03) / 0.42)
    die = max(0, (t - 0.62) / 0.36)
    if t >= 0.98:
        return img
    for i in range(6):
        a = TAU * (i + 0.4 * hash01(81, i)) / 6
        way = 1 if i % 2 else -1
        R = (23 + 5 * hash01(82, i)) * g
        pts = []
        for u in np.linspace(0, 1, 44):
            v = min(1, u / 0.7)
            b = a + way * (0.22 * math.sin(v * 4.2))
            x, y = (32 + math.cos(b) * R * v, 32 + math.sin(b) * R * v)
            if u > 0.7:
                q = (u - 0.7) / 0.3
                g2 = q * TAU * 0.8
                C = R * 0.17 * (1 - 0.45 * q)
                nx, ny = (-math.sin(b) * way, math.cos(b) * way)
                ox, oy = (x + nx * R * 0.17, y + ny * R * 0.17)
                x, y = (
                    ox - nx * C * math.cos(g2) + math.cos(b) * C * math.sin(g2),
                    oy - ny * C * math.cos(g2) + math.sin(b) * C * math.sin(g2),
                )
            pts.append((x, y))
        st = int(43 * die * 0.9)
        pp = pts[st:]
        if len(pp) < 5:
            continue
        img = layer(
            img,
            lambda T: ribbon(
                T, X, Y, pp, lambda u: 2.3 * (1 - 0.65 * u) * (0.5 + 0.5 * g) * (1 - 0.3 * die), (4, 5, 2)
            ),
        )
        for k, u in enumerate((0.28, 0.45, 0.62)):
            if g < u + 0.15 or st > u * 43:
                continue
            j = int(u * 43)
            dx, dy = (pts[j][0] - pts[j - 2][0], pts[j][1] - pts[j - 2][1])
            sd = 1 if (k + i) % 2 else -1
            L = (8.5 - 1.2 * k) * min(1, (g - u) * 4)
            img = layer(img, lambda T: leaf(T, X, Y, *pts[j], math.atan2(dy, dx) + sd * 0.95, L, L * 0.3))
    op = min(1, max(0, (t - 0.12) / 0.3))
    if op > 0 and die < 0.8:
        img = flower(img, X, Y, 32, 32, 9.5 * (1 - die * 0.8), ease_out(op), t * 0.8)
    elif t <= 0.12:
        img = layer(img, lambda T: T.__setitem__(disc(X, Y, 32, 32, 4 + t * 20), 5))
    return clean(img, 2)


def storm_impact(t, X, Y, f):
    """Lightning branching out from the hit, new every frame."""
    img = blank(64)
    s = f // 2
    go = ease_out((t + 0.08) / 0.3)
    q = max(0, (t - 0.35) / 0.62)
    d = np.full(X.shape, 99.0)
    r = np.hypot(X - 32, Y - 32)
    if q < 0.97:
        for k in range(8):
            a = TAU * (k + 0.55 * hash01(111, k)) / 8
            L = (20 + 11 * hash01(112, k)) * go
            st = L * q
            ux, uy = (math.cos(a), math.sin(a))
            p = jagged(32 + ux * st, 32 + uy * st, 32 + ux * L, 32 + uy * L, 5, 3.4, 113, s, k)
            w = 1.7 * (1 - q)
            d = bolt_distance(d, X, Y, p, w, 0)
            for j in (2, 3):
                m = p[j]
                b = a + (0.75 if (j + k) % 2 else -0.75)
                d = bolt_distance(
                    d,
                    X,
                    Y,
                    jagged(
                        *m, m[0] + math.cos(b) * (8 - q * 5), m[1] + math.sin(b) * (8 - q * 5), 2, 1.5, 114, s, k, j
                    ),
                    w * 0.25,
                    0,
                )
    paint_bolt(img, d)
    if t < 0.45:
        R = 13 * (1 - t / 0.45) ** 0.7
        n = pnoise(X / 3 + f * 4, Y / 3, 32, 32, 115)
        m = r < R + (n - 0.5) * 5
        img[m] = levels(1 - r / R + (n - 0.5) * 0.4, (-1, -0.5, -0.1, 0.1, 0.25, 0.45))[m]
    if t < 0.4:
        img[ring(X, Y, 32, 32, 8 + 22 * ease_out(t / 0.4), 2 * (1 - t / 0.4) + 0.7) & (img == 0)] = (
            4 if t < 0.2 else 3
        )
    return clean(img, 2)


def light_impact(t, X, Y):
    """A pillar of light with rings running out along the ground."""
    img = blank(64)
    gx, gy = (32, 54)
    go = ease_out((t + 0.1) / 0.2)
    die = max(0, (t - 0.45) / 0.5)
    w = 11.5 * go * (1 - die) ** 0.9
    if t >= 0.98:
        return img
    for k, st in enumerate((0, 0.22)):
        if t > st:
            q = (t - st) / (0.98 - st)
            R = 8 + 22 * ease_out(q)
            m = ring(X, Y, gx, gy, R, 3.8 * (1 - q) + 1, 0.27)
            img[m] = [6, 5, 4, 3][min(3, int(q * 4))]
    m = disc(X, Y, gx, gy, w * 1.45 + 0.1, 0.27)
    img[m] = 5
    img[disc(X, Y, gx, gy, w * 1.05 + 0.1, 0.27)] = 6
    fl = pnoise(X / 2.6, Y / 11 + t * 9, 64, 64, 123)
    d = np.abs(X - gx) / max(w, 0.1)
    col = (d < 1) & (Y < gy)
    v = 1 - d + (fl - 0.5) * 0.6
    img[col] = levels(v, (-0.4, -0.1, 0.12, 0.32, 0.52, 0.7))[col]
    img[col & (img < 3)] = 3
    for i in range(12):
        q = (t * 1.25 + hash01(124, i)) % 1.0
        x = gx + (hash01(125, i) - 0.5) * (30 - 6 * q)
        y = gy - 4 - 44 * q
        s = 2.5 * (1 - q)
        if 0.05 < t < 0.9 and s > 0.8:
            ax, ay = (abs(X - x), abs(Y - y))
            img[(ax < 0.8) & (ay < s) | (ay < 0.8) & (ax < s)] = 7 if q < 0.5 else 5
    return rim(clean(img, 2), 1)


def blood_impact(t, X, Y):
    """A splat that runs down."""
    img = blank(64)
    go = ease_out((t + 0.06) / 0.28, 3)
    die = max(0, (t - 0.6) / 0.38)
    it = [
        (32, 28, 14.5 * go * (1 - die) ** 0.6),
        (26, 31, 9 * go * (1 - die) ** 0.5),
        (39, 30, 9 * go * (1 - die) ** 0.5),
    ]
    if t >= 0.98:
        return img
    for i in range(13):
        a = TAU * (i + 0.6 * hash01(131, i)) / 13
        L = (13 + 13 * hash01(132, i) ** 1.4) * go
        for u in np.linspace(0.3, 1, 7):
            it.append(
                (
                    32 + math.cos(a) * L * u,
                    29 + math.sin(a) * L * u * 0.92,
                    (4.6 * (1 - u) + 2.0 + (1.5 * hash01(133, i) if u == 1 else 0))
                    * (1 - die) ** 0.7
                    * min(1, 0.4 + go),
                )
            )
    for i in range(6):
        st = 0.16 + 0.12 * hash01(134, i)
        q = max(0, t - st) / (1 - st)
        x = 18 + i * 5.6 + 2 * hash01(135, i)
        L = (14 + 17 * hash01(136, i)) * ease_out(q * 1.3, 1.6)
        y0 = 30 + 4 * hash01(137, i)
        if q > 0:
            for y in np.arange(y0 + L * die * 0.9, y0 + L, 1.2):
                it.append((x, y, 2.4 * (1 - 0.45 * die)))
            it.append((x, y0 + L, 3.2 * (1 - 0.5 * die)))
    m, v = liquid(img, X, Y, it)
    for i in range(12):
        q = t / 0.8
        if q < 1:
            x, y, a = fling(138, i, 12, q, 32, gravity=26)
            s = (1.4 + 1.5 * hash01(139, i)) * (1 - 0.4 * q)
            T = blank(64)
            T[disc(X, Y, x, y, s)] = 4
            T[disc(X, Y, x - 0.5, y - 0.6, s * 0.45)] = 6
            rim(T, 1)
            img = np.where(img > 0, img, T)
    if t < 0.72:
        img[disc(X, Y, 26.5, 22.5, 3.2 * go) & m] = 6
        img[disc(X, Y, 26, 22, 2.0 * go) & m] = 7
        img[disc(X, Y, 33, 19.4, 1.4 * go) & m] = 6
    return rim(clean(img, 3), 1)


def time_impact(t, X, Y):
    """A clock whose hands whirl until it breaks into slices and sand."""
    img = blank(64)
    go = ease_out((t + 0.12) / 0.25, 3)
    die = max(0, (t - 0.5) / 0.48)
    if t >= 0.98:
        return img
    if die <= 0:
        clock_face(
            img,
            X,
            Y,
            32,
            32,
            25 * go,
            -TAU / 4 + ease_out(t / 0.5, 1.6) * TAU * 2,
            -TAU / 4 + ease_out(t / 0.5, 1.6) * TAU / 3,
        )
        a = -TAU / 4 + ease_out(t / 0.5, 1.6) * TAU * 2
        r = np.hypot(X - 32, Y - 32)
        da = (a - np.arctan2(Y - 32, X - 32)) / TAU % 1
        sw = (r < 25 * go * 0.68) & (r > 5) & (da < 0.3 * (1 - t / 0.5)) & (img < 4)
        img[sw] = np.where(da < 0.1, 5, 4)[sw]
        return rim(clean(img, 2), 1)
    base = blank(64)
    clock_face(base, X, Y, 32, 32, 25, -TAU / 4, -TAU / 4 + TAU / 3)
    rim(base, 1)
    np.arctan2(Y - 32, X - 32)
    for k in range(12):
        b = TAU * (k + 0.5) / 12
        far = 13 * ease_out(die) * (0.6 + 0.6 * hash01(151, k))
        dx, dy = (math.cos(b) * far, math.sin(b) * far + 10 * die * die)
        tw = (hash01(152, k) - 0.5) * 1.6 * die
        c, s = (math.cos(tw), math.sin(tw))
        mx, my = (32 + math.cos(b) * 17, 32 + math.sin(b) * 17)
        x = (X - dx - mx) * c + (Y - dy - my) * s + mx
        y = -(X - dx - mx) * s + (Y - dy - my) * c + my
        ang = (np.arctan2(y - 32, x - 32) - b + math.pi) % TAU - math.pi
        r = np.hypot(x - 32, y - 32)
        ins = (
            (np.abs(ang) < TAU / 24 - 0.03)
            & (r < 25.8)
            & (r > 4 + 18 * die)
            & (pnoise(x / 2.5, y / 2.5, 64, 64, 153) > die * 1.15 - 0.25)
        )
        ix, iy = (np.clip(np.floor(x).astype(int), 0, 63), np.clip(np.floor(y).astype(int), 0, 63))
        img = np.where(ins, base[iy, ix], img)
    for i in range(16):
        q = die
        x, y, a = fling(154, i, 16, 0.3 + 0.7 * q, 30, gravity=16 * q)
        if q < 0.9:
            img[disc(X, Y, x, y, 1.3 * (1 - 0.4 * q))] = [6, 5][i % 2]
    return clean(img, 3)


def gravity_impact(t, X, Y):
    """The aspect icon's weight slams down, cracks the ground and lifts pebbles; on a ground line."""
    img = blank(64)
    gy = 53
    hit = 0.2
    W = icon_weight()
    q = max(0, (t - hit) / (1 - hit))
    die = max(0, (q - 0.55) / 0.45)
    if t >= 0.98:
        return img
    if t >= hit:
        for k, st in enumerate((0, 0.16)):
            if q > st:
                p = (q - st) / (1 - st)
                m = ring(X, Y, 32, gy, 13 + 18 * ease_out(p), 4 * (1 - p) + 1, 0.25)
                img[m] = [7, 6, 5, 4, 3][min(4, int(p * 5))]
        d = ease_out(q * 4) * (1 - die)
        T = blank(64)
        T[disc(X, Y, 32, gy, 19 * d + 0.1, 0.25)] = 2
        T[disc(X, Y, 32, gy + 0.5, 15 * d + 0.1, 0.22)] = 1
        img = over(img, T)
        for i in range(9):
            a = TAU * (i + 0.5 * hash01(161, i)) / 9
            L = (15 + 12 * hash01(162, i)) * ease_out(q * 3)
            p0 = jagged(32, gy, 32 + math.cos(a) * L, gy + math.sin(a) * L * 0.25, 4, 1.8, 163, i)
            m = path(X, Y, p0) < 1.1 * (1 - die)
            img[m] = 1 if die < 0.5 else 2
        for i in range(10):
            a = TAU * (i + 0.5 * hash01(164, i)) / 10
            x = 32 + math.cos(a) * (17 + 9 * hash01(165, i))
            up = ease_out(q * 1.8) * (10 + 20 * hash01(166, i))
            y = gy + math.sin(a) * 5 - up * (1 - die**1.5) + math.sin(q * 6 + i)
            s = (1.8 + 1.9 * hash01(167, i)) * (1 - 0.3 * die)
            if die < 0.95:

                def f(T):
                    m, fac, li, z, P_ = solid3(
                        X, Y, x, y, rock_planes(170 + i, 9, 0.3), turn3((1, 0.5, i), q * 4 + i), s
                    )
                    T[m] = levels(li, (0.15, 0.6))[m] + 7

                img = layer(img, f)
    y0 = int(gy - 28 - (38 * (1 - (t / hit) ** 2) if t < hit else 0) + (1.6 if hit <= t < hit + 0.08 else 0))
    T = blank(64)
    ys, xs = np.nonzero(W)
    yy = ys + y0
    ok = (yy >= 0) & (yy < 64)
    if die > 0:
        ok &= pnoise(xs / 2.6, ys / 2.6, 64, 64, 168) > die * 1.1 - 0.05
    T[yy[ok], xs[ok] + 16] = W[ys[ok], xs[ok]]
    img = over(img, T)
    if t < hit:
        for dx in (-9, -3, 4, 10):
            img[(np.abs(X - 32 - dx) < 0.9) & (Y < y0 + 6) & (Y > y0 - 16 + abs(dx)) & (img == 0)] = (
                5 if dx in (-3, 4) else 4
            )
    return clean(img, 2)


def mirror_impact(t, X, Y):
    """The mirror cracks from the middle, then its shards tumble away."""
    img = blank(64)
    if t >= 0.98:
        return img
    w, h = (17.5, 21)
    ax, ay = (np.abs(X - 32) / w, np.abs(Y - 32) / h)
    q = (ax**2.5 + ay**2.5) ** (1 / 2.5)
    ins = q < 1
    C, cr = pane_cells(ins, 190, 13)
    if t < 0.26:
        o, i = mirror_frame(img, X, Y, 32, 32, w, h, 0.2 + t, 1.4)
        r = np.hypot(X - 32, Y - 32)
        k = cr & (r < 4 + t * 110)
        img[k] = 1
        k2 = np.roll(k, 1, 0) & ~k & ins
        img[k2] = 6
        rim(img, 1)
        if t < 0.12:
            s = 9 * (1 - t / 0.12) + 3
            axx, ayy = (np.abs(X - 32), np.abs(Y - 32))
            img[(axx * ayy < 3) & (axx < s) & (ayy < s)] = 6
        return img
    img = tumbling_shards(img, X, Y, C, (t - 0.26) / 0.74, 3.0, None)
    if t < 0.5:
        p = (t - 0.26) / 0.24
        T = blank(64)
        T[ring(X, Y, 32, 32, 14 + 15 * ease_out(p), 2.2 * (1 - p) + 0.7)] = 6 if p < 0.4 else 9
        img = np.where(img > 0, img, T)
    return clean(img, 2)


def hunger_impact(t, X, Y):
    """The mouth gapes, shuts on the bite and shrinks to crumbs."""
    img = blank(64)
    if t >= 0.98:
        return img
    if t < 0.34:
        q = t / 0.34
        R = 12 + 17 * ease_out(q * 1.4)
        g = min(1, 0.4 + q)
    else:
        q = (t - 0.34) / 0.64
        R = 29 * (1 - ease_out(min(1, q * 1.15), 1.4) * 0.98)
        g = max(0.2, 1 - q / 0.35)
    if R > 2.5:
        maw(img, X, Y, 32, 32, R, g, t, 11)
    if t < 0.4:
        for i in range(9):
            p = (t / 0.4 + hash01(203, i)) % 1
            a = TAU * (i + 0.5 * hash01(204, i)) / 9 + p
            f = 30 * (1 - p)
            x, y = (32 + math.cos(a) * f, 32 + math.sin(a) * f)
            m = seg(X, Y, x, y, 32 + math.cos(a - 0.1) * (f + 4), 32 + math.sin(a - 0.1) * (f + 4)) < 1.0
            img[m] = 6 if i % 2 else 5
    rim(img, 1) if R > 2.5 else None
    return clean(crumbs(img, X, Y, 0.5, t, 12, 205, 26), 2)


def echo_impact(t, X, Y):
    """One great toll of the bell, its sound arcs spreading."""
    img = blank(64)
    if t >= 0.98:
        return img
    die = max(0, (t - 0.62) / 0.36)
    ang = 0.42 * math.sin(t * 22) * (1 - t)
    for k in range(4):
        st = 0.02 + k * 0.15
        q = (t - st) / (0.96 - st)
        if 0 < q < 1:
            r = 13 + 18 * ease_out(q, 1.4)
            A = blank(64)
            sound_arcs(A, X, Y, 32, 34, r, 3.2 * (1 - q) ** 0.7, [6, 5, 5, 4, 3][int(q * 5)], 0.95)
            rim(A, 1)
            img = over(img, A)
    T = blank(64)
    bell(T, X, Y, 32, 28, 1.55 * min(1, 0.6 + t * 4), ang)
    T[pnoise(X / 3, Y / 3, 64, 64, 220) < die * 1.15] = 0
    if t < 0.1:
        T[T > 0] = 6
    rim(T, 1)
    img = over(img, clean(T, 3))
    return clean(img, 2)


def soul_impact(t, X, Y):
    """The spirit comes apart: a flash, a ring that opens, and five small spirits that curl outward until each is a glint, then a ring."""
    img = blank(64)
    if t >= 0.98:
        return img
    r = np.hypot(X - 32, Y - 32)
    if 0.06 < t < 0.62:
        a = (t - 0.06) / 0.56
        R = 8 + 21 * ease_out(a, 1.6)
        w = 4.4 * (1 - a) + 1
        d = r - R
        T = blank(64)
        m = np.abs(d) < w / 2
        c = [6, 5, 4, 3][int(a * 4)]
        T[m] = max(2, c - 1)
        T[m & (d > -w * 0.12)] = c
        T[m & (X + Y - 64 > R * 0.7)] = np.maximum(2, T[m & (X + Y - 64 > R * 0.7)] - 1)
        img = over(img, rim(T, 1))
    if t < 0.3:
        a = t / 0.3
        L = 7 + 17 * ease_out(a)
        th = 4.2 * (1 - a) + 1
        ax, ay = (np.abs(X - 32), np.abs(Y - 32))
        st = (ax < th * np.clip(1 - ay / L, 0, 1) ** 0.6) | (ay < th * np.clip(1 - ax / L, 0, 1) ** 0.6)
        st &= r > 9 * a
        T = blank(64)
        T[st] = 5
        T[st & (np.minimum(ax, ay) < th * 0.45)] = 6
        img = over(img, rim(T, 1))
    for i in range(5):
        st = 0.04 + 0.03 * i
        if t < st:
            continue
        a = (t - st) / (1 - st)
        way = -TAU / 4 + i * TAU / 5
        tr = []
        for j in np.linspace(0, 9.5, 30):
            u = max(0, a - j * 0.035)
            far = 27 * ease_out(u, 1.7)
            sw = math.sin(u * 7 + i * 1.9) * 5 * u
            tr.append(
                (32 + math.cos(way) * far - math.sin(way) * sw, 32 + math.sin(way) * far + math.cos(way) * sw - 4 * u)
            )
        x, y = tr[0]
        if a > 0.9:
            q = (a - 0.9) / 0.1
            T = blank(64)
            T[ring(X, Y, x, y, 2.6 + 2.6 * q, 1.5)] = 5 if q < 0.5 else 4
            img = over(img, rim(T, 2))
            continue
        if a > 0.78:
            q = (a - 0.78) / 0.12
            T = blank(64)
            ax, ay = (np.abs(X - x), np.abs(Y - y))
            L = 4.6 - 1.0 * q
            T[(ax * ay < 1.4) & (ax < L) & (ay < L)] = 5
            T[(ax * ay < 0.5) & (ax < L - 1.2) & (ay < L - 1.2)] = 6
            img = over(img, rim(T, 1))
            continue
        h = 4.6 * (1 - a) + 2.0
        T = blank(64)
        ribbon(T, X, Y, tr, lambda u: h * (1 - u) ** 0.8 + 0.3, (4, 5, 3))
        z = np.hypot(X - x, Y - y) / h
        T[z < 0.9] = 5
        T[(z < 0.9) & ((X - x) * 0.6 + (Y - y) * 0.8 > h * 0.42)] = 4
        T[disc(X, Y, x - h * 0.25, y - h * 0.3, h * 0.42)] = 6
        if h > 3.0:
            for e in (-1, 1):
                T[(np.abs(X - x - e * h * 0.36) < 0.6) & (np.abs(Y - y - h * 0.12) < 1.05)] = 1
        img = over(img, rim(T, 1))
    return clean(img, 2)


# aspect: (draw, frames, whether it draws by frame number as well)
IMPACTS = {
    "void": (void_impact, 16),
    "water": (water_impact, 14),
    "earth": (earth_impact, 16),
    "metal": (metal_impact, 14),
    "fire": (fire_impact, 14),
    "frost": (frost_impact, 14),
    "air": (air_impact, 14),
    "growth": (growth_impact, 16),
    "storm": (storm_impact, 14, True),
    "light": (light_impact, 16),
    "blood": (blood_impact, 16),
    "time": (time_impact, 18),
    "gravity": (gravity_impact, 16),
    "mirror": (mirror_impact, 16),
    "hunger": (hunger_impact, 14),
    "echo": (echo_impact, 16),
    "soul": (soul_impact, 14),
}
