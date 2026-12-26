"""The shaded forms the spell effect strips are built from: faceted solids, crystals, leaves, ribbons, liquid, bolts,
and the larger things (a bell, a mouth, a mirror, a whirlwind) that a body and its hit share. Used by
arcana_fx_bodies.py, arcana_fx_impacts.py and generate-spell-shapes.py; nothing here writes a file.

A frame is an array of palette indices, 0 empty and 1 the dark edge, rising to the lightest swatch. Everything is lit
from the upper left (LIGHT). Parts are rimmed before they are laid over each other, so they read apart.
"""

import math

import numpy as np

from arcana_fx_kit import TAU, blank, clean, hash01, outline, path, pnoise, poly, seg

LIGHT = np.array([-0.5, -0.72, 0.48])
LIGHT = LIGHT / np.linalg.norm(LIGHT)


def levels(v, th):
    """Steps a value field into swatches: 1, then one more for each rising threshold it is over."""
    out = np.ones(v.shape, np.int64)
    for i, x in enumerate(th):
        out[v > x] = i + 2
    return out


def rim(img, c=1):
    """Rims a drawing with the dark edge, or another swatch."""
    return outline(img, c)


def turn3(ax, ang):
    """The matrix of a turn by an angle about an axis."""
    ax = np.array(ax, float)
    ax /= np.linalg.norm(ax)
    x, y, z = ax
    c, s = (math.cos(ang), math.sin(ang))
    C = 1 - c
    return np.array(
        [
            [c + x * x * C, x * y * C - z * s, x * z * C + y * s],
            [y * x * C + z * s, c + y * y * C, y * z * C - x * s],
            [z * x * C - y * s, z * y * C + x * s, c + z * z * C],
        ]
    )


def solid3(X, Y, cx, cy, planes, R, scale=1.0):
    """planes [(nx,ny,nz,d)] in object space; seen along z. -> mask, facet, normal light, depth z, object point"""
    near = np.full(X.shape, -1000000000.0)
    far = np.full(X.shape, 1000000000.0)
    fac = np.zeros(X.shape, int)
    ok = np.ones(X.shape, bool)
    px, py = ((X - cx) / scale, (Y - cy) / scale)
    lights = []
    for i, (a, b, c, d) in enumerate(planes):
        n = np.array([a, b, c], float)
        L = np.linalg.norm(n)
        n = R @ (n / L)
        d = d / L
        lights.append(float(n @ LIGHT))
        rest = d - n[0] * px - n[1] * py
        if abs(n[2]) < 1e-06:
            ok &= rest >= 0
            continue
        z = rest / n[2]
        if n[2] > 0:
            m = z < far
            far = np.where(m, z, far)
            fac = np.where(m, i, fac)
        else:
            near = np.maximum(near, z)
    mask = ok & (far > near) & (far < 100000000.0)
    P = np.stack([px, py, far], -1) @ R
    return (mask, fac, np.array(lights)[fac], far, P)


def facet_edges(mask, fac):
    """Where two facets of a solid meet."""
    e = np.zeros(mask.shape, bool)
    e[:, :-1] |= (fac[:, :-1] != fac[:, 1:]) & mask[:, :-1] & mask[:, 1:]
    e[:-1, :] |= (fac[:-1, :] != fac[1:, :]) & mask[:-1, :] & mask[1:, :]
    return e


def rock_planes(seed, n=13, rough=0.22):
    """The facet planes of a rough rock, spread evenly round it."""
    P = []
    g = math.pi * (3 - 5**0.5)
    for i in range(n):
        y = 1 - 2 * (i + 0.5) / n
        r = (1 - y * y) ** 0.5
        a = g * i + hash01(seed, i) * 0.7
        P.append(
            (r * math.cos(a), y + (hash01(seed, i, 5) - 0.5) * 0.3, r * math.sin(a), 1 - rough * hash01(seed, i, 9))
        )
    return P


def black_hole(img, X, Y, cx, cy, s, t, tilt=-0.3, flare=1.0, disk=1.0):
    """The singularity: a black core in a bright rim, with a tilted disk of light round it."""
    r = np.hypot(X - cx, Y - cy)
    u = (X - cx) * math.cos(tilt) + (Y - cy) * math.sin(tilt)
    v = -(X - cx) * math.sin(tilt) + (Y - cy) * math.cos(tilt)
    core = 5.6 * s
    halo = (r > core) & (r < core + 3.4 * s * flare)
    h = 1 - (r - core) / (3.4 * s * flare + 1e-06)
    a = np.arctan2(v, u) / TAU
    n = pnoise((a - t / 3) * 12 % 12, r / 2.0, 12, 64, 8)
    img[halo & (h + (n - 0.5) * 0.6 > 0.18)] = 3
    img[halo & (h + (n - 0.5) * 0.6 > 0.42)] = 4
    img[halo & (h + (n - 0.5) * 0.5 > 0.62)] = 5
    img[r <= core + 0.9 * s] = 6
    img[(r <= core + 0.9 * s) & (v < 0)] = 7
    img[r <= core] = 1
    e = np.hypot(u, v / 0.26)
    ea = np.arctan2(v / 0.26, u) / TAU
    R0, R1 = (core * 1.28, core * 2.55 * disk)
    d = (e > R0) & (e < R1) & ((v > -0.2) | (r > core + 0.9 * s))
    q = (e - R0) / (R1 - R0 + 1e-06)
    st = pnoise((ea - t / 3) * 15 % 15, e / 1.7, 15, 64, 9)
    b = 1 - q + (st - 0.5) * 0.9 + 0.22 * (-u / (core * 2.5))
    img[d] = levels(b, (-0.05, 0.12, 0.3, 0.5, 0.72, 0.95))[d]
    img[d & (b < -0.05)] = 0
    return r


def rock(img, X, Y, cx, cy, planes, R, s, th=(-0.3, 0.0, 0.32, 0.62, 0.9), grain=0.0, seed=3, edge=True):
    """A rough rock in flat facets, its lit edges picked out."""
    m, fac, li, z, P = solid3(X, Y, cx, cy, planes, R, s)
    g = pnoise(P[..., 0] * 4 + 16, P[..., 1] * 4 + P[..., 2] * 3 + 16, 32, 32, seed) if grain else 0.5
    v = li + (g - 0.5) * grain
    img[m] = levels(v, th)[m]
    if edge:
        e = facet_edges(m, fac)
        img[e & (li > 0.25)] = np.minimum(6, img[e & (li > 0.25)] + 1)
        img[e & (li <= 0.0)] = 1
    return (m, P, li)


def shard_planes(L=1.0, w=0.4, d=0.25, back=0.45):
    """The eight facet planes of a long dart."""
    P = []
    for sy in (1, -1):
        for sz in (1, -1):
            P.append((w * d / L, sy * d, sz * w, w * d))
            P.append((-w * d / back, sy * d, sz * w, w * d))
    return P


SHARD = shard_planes()


def steel_solid(img, X, Y, cx, cy, P, R, s, edge=True):
    """A solid of brushed steel: facets lit by the light with a grain along their length."""
    m, fac, li, z, O = solid3(X, Y, cx, cy, P, R, s)
    br = pnoise(O[..., 0] * 2.2 + 16, O[..., 1] * 16 + O[..., 2] * 9 + 64, 32, 128, 7)
    v = li + (br - 0.5) * 0.42
    img[m] = levels(v, (-0.38, -0.08, 0.2, 0.5, 0.78, 1.0))[m]
    if edge:
        e = facet_edges(m, fac)
        img[e] = np.where(li[e] > -0.1, 7, 3)
    return (m, O, li)


def over(img, tmp):
    """Lays one drawing over another."""
    return np.where(tmp > 0, tmp, img)


def layer(img, fn, rimc=1):
    """Draws a part on its own, rims it and lays it over the picture, so parts keep their edges against each other."""
    t = np.zeros(img.shape, np.int64)
    fn(t)
    if rimc:
        rim(t, rimc)
    return over(img, t)


def ribbon(img, X, Y, pts, w, cols=(4, 5, 3)):
    """A tapered ribbon, w(u) wide along it: base color, lit upper-left edge, shaded lower-right edge."""
    n = len(pts) - 1
    best = np.full(X.shape, 9.0)
    hi = np.zeros(X.shape)
    for i in range(n + 1):
        x, y = pts[i]
        ww = max(0.55, w(i / n))
        d = np.hypot(X - x, Y - y) / ww
        m = d < best
        best = np.where(m, d, best)
        hi = np.where(m, ((X - x) * -0.55 + (Y - y) * -0.8) / ww, hi)
    m = best < 1
    img[m] = cols[0]
    img[m & (hi > 0.3)] = cols[1]
    img[m & (hi < -0.35)] = cols[2]
    return m


def leaf(img, X, Y, x, y, a, L, w, c=(2, 3, 4, 5, 6)):
    """A pointed leaf from its stem at (x, y): a lit half, a shaded half and veins."""
    ux, uy = (math.cos(a), math.sin(a))
    u = ((X - x) * ux + (Y - y) * uy) / L
    v = -(X - x) * uy + (Y - y) * ux
    prof = w * np.sin(np.pi * np.clip(u, 0, 1) ** 0.8) ** 0.9 * 1.0
    m = (u >= 0) & (u <= 1.0) & (np.abs(v) <= prof + 0.25)
    up = (-uy * LIGHT[0] + ux * LIGHT[1]) * v > 0
    img[m] = c[1]
    img[m & up] = c[3]
    vein = np.abs((u * L - np.abs(v) * 0.8) / 2.6 % 1 - 0.5) < 0.16
    img[m & up & vein] = c[4]
    img[m & ~up & vein] = c[2]
    img[m & (np.abs(v) < 0.55) & (u < 0.88)] = c[4] if L > 9 else c[2]


def flame_tongues(X, Y, cx, cy, n, seed, t, base, reach, wid, lift=0.0, laps=1):
    """Flames licking out all round a center: the hottest of n curved tongues at every texel."""
    v = np.full(X.shape, -1.0)
    for k in range(n):
        q = (t * laps + hash01(seed, k, 1)) % 1.0
        a = TAU * (k + 0.5 * hash01(seed, k)) / n
        L = reach * (0.55 + 0.45 * math.sin(TAU * q) ** 2) * (0.75 + 0.4 * hash01(seed, k, 2))
        bend = (0.5 if k % 2 else -0.5) * math.sin(TAU * q + k)
        for i in range(12):
            u = i / 11
            b = a + bend * u * u * 0.8
            x = cx + math.cos(b) * (base + L * u)
            y = cy + math.sin(b) * (base + L * u) - lift * u * u * L
            w = wid * (1 - u) ** 0.8 + 0.55
            v = np.maximum(v, (1 - (np.hypot(X - x, Y - y) / w) ** 2) * (1 - 0.72 * u))
    return v


def crystal(img, X, Y, bx, by, a, L, w, c=(2, 3, 4, 5, 6), cutfoot=None):
    """A six-sided crystal from its foot along angle a: a lit side, a shaded side and a cut tip."""
    ux, uy = (math.cos(a), math.sin(a))
    nx, ny = (-uy, ux)
    if nx * LIGHT[0] + ny * LIGHT[1] < 0:
        nx, ny = (-nx, -ny)
    f = lambda s, k: (bx + ux * s * L + nx * k * w, by + uy * s * L + ny * k * w)
    s = 1 - min(0.5, 1.75 * w / L)
    for p, col in (
        ([f(0, 1), f(s, 1), f(s + 0.02, 0.3), f(0, 0.3)], c[3]),
        ([f(0, 0.35), f(s + 0.02, 0.35), f(s - 0.03, -0.42), f(0, -0.42)], c[2]),
        ([f(0, -0.4), f(s - 0.03, -0.4), f(s, -1), f(0, -1)], c[0]),
        ([f(s, 1), f(1, 0.05), f(s + 0.02, 0.3)], c[4]),
        ([f(s + 0.02, 0.33), f(1, 0.05), f(s - 0.03, -0.42)], c[3]),
        ([f(s - 0.03, -0.42), f(1, 0.05), f(s, -1)], c[1]),
    ):
        img[poly(X, Y, p)] = col
    img[seg(X, Y, *f(0.08, 0.33), *f(s, 0.33)) < 0.55] = c[4]


def whirlwind(img, X, Y, cx, top, bot, wt, wb, t, seed, sway, thin=0.0):
    """A twister: bands of cloud running round a cone that narrows to the ground."""
    u = np.clip((Y - top) / (bot - top), 0, 1)
    c = cx + sway * np.sin(u * 4.2 - t * TAU) * (1 - u * 0.4)
    w = wt + (wb - wt) * u**0.72
    q = (X - c) / w
    ins = (np.abs(q) < 1) & (Y >= top) & (Y <= bot)
    lon = np.arcsin(np.clip(q, -0.999, 0.999)) / TAU * 1.0 + 0.25
    tilt = (Y - top) / 3.6 - np.sqrt(np.clip(1 - q * q, 0, 1)) * w * 0.09
    n = pnoise((lon - t) * 8 % 8, tilt * 1.0 + 20, 8, 64, seed)
    b = (tilt * 1.0 + n * 0.9) % 1
    v = 0.62 - 0.45 * q + (np.abs(b - 0.45) < 0.24) * 0.42 - 0.28 * (b > 0.8)
    gap = (n > 0.66 + 0.2 * u - thin) & (np.abs(q) > 0.25) | (b > 0.94 - thin * 0.6) & (np.abs(q) > 0.1)
    img[ins] = levels(v, (0.24, 0.5, 0.72, 0.98))[ins]
    img[ins & (img == 1)] = 2
    img[ins & gap] = 0


def jagged(x0, y0, x1, y1, n, j, *key):
    """The points of a jagged line; the key picks which one."""
    L = math.hypot(x1 - x0, y1 - y0) or 1
    nx, ny = (-(y1 - y0) / L, (x1 - x0) / L)
    pts = []
    for i in range(n + 1):
        u = i / n
        o = (
            0
            if i in (0, n)
            else (hash01(*key, i) - 0.5) * 2 * j * (1 if i % 2 else -1) * (0.6 + 0.4 * hash01(*key, i, 3))
        )
        pts.append((x0 + (x1 - x0) * u + nx * o, y0 + (y1 - y0) * u + ny * o))
    return pts


def bolt_distance(d, X, Y, pts, w0, w1):
    """Adds a jagged line, w0 wide narrowing to w1, to a distance field."""
    n = len(pts) - 1
    for i in range(n):
        u = (i + 0.5) / n
        d = np.minimum(d, path(X, Y, pts[i : i + 2]) - (w0 + (w1 - w0) * u))
    return d


def paint_bolt(img, d, core=0.0):
    """Paints a bolt from its distance field: a dark edge, amber and a white core."""
    img[d < 1.75] = 1
    img[d < 1.05] = 3
    img[d < 0.5] = 5
    img[d < 0.08] = 6
    img[d < -0.4] = 7


def polygon_distance(X, Y, p):
    """Signed distance to a polygon, negative inside."""
    d = path(X, Y, list(p) + [p[0]])
    ins = np.zeros(X.shape, bool)
    for (x0, y0), (x1, y1) in zip(p, list(p[1:]) + [p[0]]):
        c = (y0 > Y) != (y1 > Y)
        ins ^= c & (X < (x1 - x0) * (Y - y0) / (y1 - y0 or 1e-09) + x0)
    return np.where(ins, -d, d)


def smooth_min(a, b, k):
    """The nearer of two distances, run together like liquid over a width of k."""
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0, 1)
    return b * (1 - h) + a * h - k * h * (1 - h)


def arrow_distance(X, Y, t, melt, drips=True):
    """The blood arrow along +x as a distance field: the old arrow's outline with its points rounded off, its parts run
    together, a bulge or two sliding back along the shaft, and drops pulling off. melt 0..1: how far it sags."""
    S = lambda k: math.sin(TAU * (t + k))
    c = 15.0
    w = 0.35 * S(0)
    head = [(27.2, c), (16.2 - w, c - 6.6), (19.2, c), (16.2 + w - melt, c + 6.8 + melt)]
    d = polygon_distance(X, Y, head) - 1.35
    shaft = np.where(
        (X > 4.5) & (X < 21),
        np.abs(Y - c - 0.35 * np.sin(X * 0.55 + t * TAU))
        - (1.95 + 0.15 * melt + (0.75 + 0.35 * melt) * np.maximum(0, np.sin(X * TAU / 9 + t * TAU)) ** 2),
        99,
    )
    shaft = np.minimum(shaft, np.hypot(X - 4.8, Y - c) - 1.9)
    d = smooth_min(d, shaft, 1.6)
    barb = (
        np.minimum(
            polygon_distance(X, Y, [(14.5, c), (9.2, c - 4.0), (11.2, c)]),
            polygon_distance(X, Y, [(14.5, c), (9.2, c + 4.0), (11.2, c)]),
        )
        - 0.75
    )
    d = smooth_min(d, barb, 1.3)
    for k in range(2):
        q = (t + k * 0.5) % 1
        d = smooth_min(
            d, np.hypot(X - (4.6 - 5.6 * q), Y - c - (1.1 if k else -0.9) * q) - (1.9 - 1.0 * q), 1.6 * (1 - q) + 0.05
        )
    for k, (x, y0, L) in enumerate(
        ((15.6, c + 7.4, 4.5 + 3 * melt), (9.0, c + 4.2, 3.5 + 4 * melt), (21.8, c + 4.0, 2 + 3 * melt))
    ):
        q = (t + k * 0.37) % 1
        st = min(1, q / 0.55)
        if not drips or (melt < 0.5 and k == 2):
            continue
        if q < 0.68:
            d = smooth_min(
                d,
                np.minimum(
                    seg(X, Y, x, y0, x - 1.4 * st, y0 + L * st) - 0.7,
                    np.hypot(X - x + 1.4 * st, Y - y0 - L * st) - 1.35 * st,
                ),
                1.2,
            )
        else:
            u = (q - 0.68) / 0.32
            d = np.minimum(d, np.hypot(X - x + 1.4 + 3.5 * u, Y - y0 - L - 4 * u) - 1.45 * (1 - 0.6 * u))
    return d


def blood_arrow(t, X, Y, melt, drips=True):
    """The blood arrow, flying right."""
    img = blank(32)
    d = arrow_distance(X, Y, t, melt, drips)
    m = d < 0
    gx, gy = (np.gradient(d)[1], np.gradient(d)[0])
    e = np.clip(1 + d / 2.4, 0, 1)
    v = 0.5 + -(gx * 0.35 + gy * 0.95) * e * 0.75 - (Y - 15) * 0.035
    img[m] = levels(v, (-0.12, 0.16, 0.42, 0.8, 1.06))[m]
    img[m & (img == 1)] = 2
    hi = [(24.6, 13.2), (18.6, 9.9)]
    img[(seg(X, Y, *hi[0], *hi[1]) < 0.75) & m] = 7
    img[(seg(X, Y, 18.2, 14.0, 7.5, 14.0) < 0.6) & m] = 6
    g = 17 - 9 * t
    img[(np.abs(X - g) < 1.7) & (np.abs(Y - 14.0) < 0.6) & m] = 7
    return rim(clean(img, 2), 1)


def maw(img, X, Y, cx, cy, R, gape, t, n=9, seed=200):
    """A round mouth seen head on: a ring of flesh, a dark throat, teeth pointing in."""
    r = np.hypot(X - cx, Y - cy)
    a = np.arctan2(Y - cy, X - cx) / TAU
    e = R * (0.93 + 0.09 * pnoise(a * 10 % 10, a * 0 + t * 2, 10, 2, seed) + 0.03 * np.sin(a * TAU * 3 + t * TAU))
    m = r < e
    q = r / e
    I = 0.18 + 0.56 * gape
    li = -((X - cx) * 0.5 + (Y - cy) * 0.8) / R
    bump = 1 - np.abs((q - (1 + I) / 2) / ((1 - I) / 2 + 0.01))
    fl = pnoise(a * 22 % 22, q * 4, 22, 16, seed + 1)
    v = li * 0.75 * q + bump * 0.42 + (fl - 0.5) * 0.4 + 0.05
    img[m] = levels(v, (-0.35, -0.05, 0.2, 0.45, 0.72))[m]
    g = r < e * (I + 0.1)
    img[g] = 8
    th = r < e * I
    img[th] = 7
    img[th & (r < e * I * 0.62) & ((a * 3 + r * 0.12 - t) % 1 < 0.35)] = 8
    for k in range(n):
        an = TAU * (k + 0.5 * hash01(seed, k) * 0.6) / n + 0.15
        L = R * (0.34 + 0.13 * hash01(seed, k, 2))
        b = e.mean() * (I + 0.11)
        ux, uy = (math.cos(an), math.sin(an))
        w = R * 0.135
        root = (cx + ux * b, cy + uy * b)
        tip = (cx + ux * max(0, b - L), cy + uy * max(0, b - L))
        p = [(root[0] - uy * w, root[1] + ux * w), tip, (root[0] + uy * w, root[1] - ux * w)]
        T = poly(X, Y, p) & (r < e)
        img[T] = 11
        up = -uy * LIGHT[0] + ux * LIGHT[1] > 0
        h = poly(X, Y, [p[0], tip, root]) & (r < e)
        img[h if up else T & ~h] = 12
        img[h if not up else T & ~h] = 10


def bell(img, X, Y, cx, cy, s, ang):
    """A bell swinging by ang from its top."""
    c, sn = (math.cos(ang), math.sin(ang))
    px, py = (cx, cy - 11 * s)
    u = ((X - px) * c + (Y - py) * sn) / s
    v = (-(X - px) * sn + (Y - py) * c) / s
    w = np.where(
        v < 4,
        2.2 + 3.6 * np.sqrt(np.clip((v - 1.5) / 2.5, 0, 1)),
        5.8 + 0.8 * (v - 4) / 9 + 3.6 * np.clip((v - 11) / 5.5, 0, 1) ** 1.8,
    )
    b = (v > 1.5) & (v < 17) & (np.abs(u) < w)
    q = u / np.maximum(w, 0.1)
    cl = np.hypot(u + 2.2 * math.sin(ang * 2.6) * -1, v - 19) < 2.5
    img[cl] = 8
    img[cl & (u < -0.4)] = 9
    img[b] = levels(-q + 0.0, (-0.62, -0.25, 0.12, 0.62))[b] + 1
    img[b & (np.abs(q + 0.38) < 0.16)] = 6
    img[b & (np.abs(v - 11.4) < 0.6)] = 2
    img[b & (v > 15.2)] = np.maximum(2, img[b & (v > 15.2)] - 1)
    img[b & (v > 14) & (v < 15.2)] = np.minimum(6, img[b & (v > 14) & (v < 15.2)] + 1)
    k = np.abs(np.hypot(u, v - 0.2) - 2.0) < 0.85
    img[k & (v < 2)] = 4


def sound_arcs(img, X, Y, cx, cy, r, w, k, half=0.72):
    """A sound arc to each side of a point."""
    a = np.arctan2(Y - cy, np.abs(X - cx))
    d = np.hypot(X - cx, Y - cy) - r
    ww = w * np.clip(1 - (a / half) ** 2, 0, 1) ** 0.5
    m = (np.abs(d) < ww) & (np.abs(a) < half)
    img[m] = k
    img[m & (d < -ww * 0.2)] = max(2, k - 1)


def mirror_frame(img, X, Y, cx, cy, w, h, t, k=1.0):
    """The aspect icon's mirror with its glass left open: a thick silver oval, a slant of sky and a glint that crosses at t."""
    dx, dy = (X - cx, Y - cy)
    ax, ay = (np.abs(dx) / w, np.abs(dy) / h)
    q = np.maximum((ax**2.5 + ay**2.5) ** (1 / 2.5), 0)
    fr = 0.27
    out = q < 1
    ins = q < 1 - fr
    f = out & ~ins
    b = dx + dy
    li = -(dx / w * 0.62 + dy / h * 0.78) / np.maximum(q, 0.05)
    e = (q - (1 - fr)) / fr
    img[f] = levels(li, (-0.72, -0.2, 0.3))[f] + 2
    img[f & (li > 0.0) & (e > 0.28) & (e < 0.75)] = 6
    img[f & (li > 0.55) & (e < 0.8)] = 6
    img[f & (li < -0.25) & (e < 0.36)] = 5
    img[f & (e < 0.16) & (li > 0.1)] = 2
    S = w + h
    img[ins & (b > S * 0.3)] = 8
    img[ins & (b > S * 0.46)] = 7
    img[ins & (np.abs(b - S * 0.3) < 0.8 * k)] = 9
    for o, wd, c in ((-0.34, 1.1 * k, 9), (-0.2, 0.6 * k, 9)):
        img[ins & (np.abs(b - S * o) < wd)] = c
    s = S * (-1.1 + 2.6 * t)
    img[ins & (np.abs(b - s) < 1.8 * k)] = 6
    img[ins & (np.abs(b - s - 4 * k) < 0.8 * k)] = 9
    img[f & (np.abs(b - s) < 2.2 * k)] = 6
    return (out, ins)
