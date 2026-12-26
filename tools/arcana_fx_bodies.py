"""The 17 body loops of the spell effect strips: one draw function per aspect, each returning a 32x32 frame of palette
indices for a loop time t in [0, 1). generate-arcana-fx.py turns them into strips.

A body is drawn on one upright billboard, large in flight and small in a cloud or a patch, so each is a whole object
with a clear outline that stays inside its frame. Motion is whole turns and periodic noise, so t = 1 would equal t = 0.
"""

import math

import numpy as np

from arcana_fx_kit import TAU, blank, clean, disc, hash01, looped, pnoise, ring, seg
from arcana_fx_forms import (
    LIGHT,
    SHARD,
    bell,
    black_hole,
    blood_arrow,
    bolt_distance,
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
    sound_arcs,
    steel_solid,
    turn3,
    whirlwind,
)

SIZE = 32


def void_body(t, X, Y):
    """A singularity with its disk of light turning."""
    img = blank(32)
    black_hole(img, X, Y, 16, 16, 1.0, t)
    return clean(img, 2)


def water_ball(img, X, Y, cx, cy, R, t, wob=1.0, seed=0):
    """A ball of water whose edge wobbles, lit from the upper left with light gathering low inside it."""
    a = np.arctan2(Y - cy, X - cx)
    r = np.hypot(X - cx, Y - cy)
    edge = R * (
        1
        + wob
        * (0.045 * np.sin(2 * a + t * TAU) + 0.045 * np.sin(3 * a - t * TAU * 2 + 1) + 0.03 * np.sin(5 * a + t * TAU))
    )
    q = r / edge
    m = q < 1
    z = np.sqrt(np.clip(1 - q * q, 0, 1))
    nx, ny = ((X - cx) / edge, (Y - cy) / edge)
    lon = np.arctan2(nx * 0.94 + ny * 0.34, z + 0.001) / TAU
    lat = ny * 0.94 - nx * 0.34
    li = nx * LIGHT[0] + ny * LIGHT[1] + z * LIGHT[2]
    img[m] = levels(li, (-0.25, 0.12, 0.52, 0.86))[m]
    p = (lon * 3 - t * 1 + lat * 0.62 + 0.05 * np.sin(lat * 5 + t * TAU)) % 1.0
    w = 0.085 + 0.075 * (1 - np.abs(lat))
    cur = m & (p < w * 2) & (np.abs(lat) < 0.9)
    img[cur] = np.minimum(6, img[cur] + 2)
    img[cur & (p < w * 0.8) & (li > -0.1)] = 7
    under = m & (p > w * 2) & (p < w * 2 + 0.1) & (np.abs(lat) < 0.9)
    img[under] = np.maximum(2, img[under] - 1)
    img[m & (q > 0.8) & (q < 0.93) & (li < -0.05) & (nx > -0.35)] = 4
    img[m & (q >= 0.93) & (li < 0.1)] = 2
    return m


def water_body(t, X, Y):
    """A ball of water that wobbles as it flies."""
    img = blank(32)
    m = water_ball(img, X, Y, 16, 16.3, 12.2, t)
    img[disc(X, Y, 11.2, 10.6, 2.0) & m] = 7
    img[disc(X, Y, 14.6, 8.6, 0.9) & m] = 7
    for k in range(3):
        w = (t + k / 3) * TAU
        x, y = (16 + math.cos(w) * 13.2, 16.5 + math.sin(w) * 4.6 * (1 if k != 1 else -1) - (k - 1) * 4)
        if math.sin(w) * (1 if k != 1 else -1) > -0.35 or abs(math.cos(w)) > 0.8:
            img[disc(X, Y, x, y, 1.9)] = 4
            img[disc(X, Y, x - 0.4, y - 0.5, 1.0)] = 7
    return rim(clean(img, 2), 1)


ROCK = rock_planes(17, 15, 0.24)


def earth_body(t, X, Y):
    """A rough rock that tumbles."""
    img = blank(32)
    R = turn3((0.25, 0.35, 1), t * TAU) @ turn3((1, 0.3, 0), 0.5)
    m, P, li = rock(img, X, Y, 16, 16, ROCK, R, 12.6, grain=0.55)
    c = np.abs(P[..., 0] * 0.8 + P[..., 1] * 0.5 + 0.16 * np.sin(P[..., 2] * 7 + P[..., 1] * 5))
    img[m & (c < 0.055)] = 1
    return rim(img, 1)


def metal_body(t, X, Y):
    """A steel dart spinning about its length."""
    img = blank(32)
    R = turn3((0, 0, 1), t * TAU) @ turn3((1, 0, 0), t * TAU + 0.6) @ turn3((0, 1, 0), 0.12)
    steel_solid(img, X, Y, 16 - 5 * math.cos(t * TAU), 16 - 5 * math.sin(t * TAU), SHARD, R, 19)
    return rim(clean(img, 2), 1)


def fire_body(t, X, Y):
    """A churning ball of fire with tongues licking off it."""
    img = blank(32)
    cx, cy = (16, 18.2)
    r = np.hypot(X - cx, Y - cy)
    lick = looped("flame", t, 10)[::-1][::2, ::2]
    v = (
        np.maximum(flame_tongues(X, Y, cx, cy, 9, 31, t, 5.5, 7.5, 4.2, 0.45), 1.18 - (r / 9.3) ** 2)
        + (lick - 0.5) * 0.5
    )
    m = v > 0.08
    img[m] = levels(v, (0.12, 0.26, 0.42, 0.6, 0.8, 1.02))[m]
    return rim(clean(img, 3), 1)


def snowflake(X, Y, cx, cy, R, turn, th=1.35, part=None):
    """The distance to a six-armed snowflake and which side of an arm is lit; part breaks the arms off."""
    d = np.full(X.shape, 99.0)
    np.zeros(X.shape)
    for i in range(6):
        a = turn + i * TAU / 6
        ux, uy = (math.cos(a), math.sin(a))
        o = 0 if part is None else part
        ax, ay = (cx + ux * o, cy + uy * o)
        q = seg(X, Y, ax, ay, ax + ux * R, ay + uy * R)
        d = np.minimum(d, q)
        for s, l in ((0.42, 0.34), (0.7, 0.26)):
            for sd in (-1, 1):
                b = a + sd * TAU / 6
                q = seg(
                    X,
                    Y,
                    ax + ux * R * s,
                    ay + uy * R * s,
                    ax + ux * R * s + math.cos(b) * R * l,
                    ay + uy * R * s + math.sin(b) * R * l,
                )
                d = np.minimum(d, q)
    return d


def frost_body(t, X, Y):
    """A snowflake that turns."""
    img = blank(32)
    turn = t * TAU / 6 + 0.2
    d = snowflake(X, Y, 16, 16, 13.6, turn, 1.3)
    np.hypot(X - 16, Y - 16)
    hx = np.max(
        [
            np.abs(
                (X - 16) * math.cos(turn + k * TAU / 6 + TAU / 12)
                + (Y - 16) * math.sin(turn + k * TAU / 6 + TAU / 12)
            )
            for k in range(3)
        ],
        0,
    )
    m = d < 1.5
    img[m] = 3
    li = (X - 16) * -0.5 + (Y - 16) * -0.75
    img[m & (li > -3)] = 4
    img[d < 0.95] = 5
    img[(d < 0.7) & (li > -4)] = 6
    img[hx < 4.6] = 3
    img[(hx < 4.6) & (li > 0)] = 4
    img[hx < 2.9] = 5
    img[(hx < 2.9) & (li > -0.5)] = 6
    return rim(clean(img, 2), 1)


def air_body(t, X, Y):
    """A small whirlwind."""
    img = blank(32)
    whirlwind(img, X, Y, 16, 3.5, 30.5, 13.2, 1.6, t, 9, 1.6)
    m = disc(X, Y, 16 + 1.6 * math.sin(-t * TAU), 3.8, 12.2, 0.24)
    img[m] = 2
    img[m & ~disc(X, Y, 16 + 1.6 * math.sin(-t * TAU), 4.3, 9.8, 0.2)] = 5
    for k in range(3):
        b = (t + k / 3) * TAU
        x, y = (16 + math.cos(b) * 11, 27.5 + math.sin(b) * 2.4 - k * 5)
        img[(np.abs(Y - y) < 0.8) & (np.abs(X - x) < 2.2)] = 5 if math.sin(b) > 0 else 3
    return rim(clean(img, 3), 1)


def growth_body(t, X, Y):
    """A sprout whose leaves sway."""
    img = blank(32)
    s = math.sin(t * TAU)
    c = math.cos(t * TAU)
    stem = [(16 + math.sin(u * 3) * 1.8 + s * 2.0 * u * u, 31 - u * 15) for u in np.linspace(0, 1, 20)]
    x, y = stem[-1]
    img = layer(img, lambda T: ribbon(T, X, Y, stem, lambda u: 1.5 - 0.4 * u, (4, 5, 2)))
    for u, a, L, w in ((0.42, -0.25 + 0.1 * c, 9.5, 2.9), (0.5, -2.95 - 0.1 * c, 9.5, 2.9)):
        px, py = stem[int(u * 19)]
        img = layer(img, lambda T: leaf(T, X, Y, px, py, a, L, w))
    img = layer(img, lambda T: leaf(T, X, Y, x, y + 0.5, -0.72 + 0.13 * s, 15.5, 4.6))
    img = layer(img, lambda T: leaf(T, X, Y, x, y + 0.5, -2.42 + 0.13 * s, 15.5, 4.6))
    img = layer(img, lambda T: leaf(T, X, Y, x, y + 1, -TAU / 4 + 0.12 * s, 8.5 + 0.8 * c, 2.1))
    return clean(img, 2)


def storm_body(t, X, Y, f):
    """Ball lightning: a hot core with arcs that jump every frame."""
    img = blank(32)
    d = np.full(X.shape, 99.0)
    r = np.hypot(X - 16, Y - 16)
    n = 5
    for k in range(n):
        a = TAU * (k + 0.6 * hash01(91, f, k)) / n + f * 1.1
        L = 12.6 + 2.4 * hash01(92, f, k)
        e = (16 + math.cos(a) * L, 16 + math.sin(a) * L)
        p = jagged(16 + math.cos(a) * 4, 16 + math.sin(a) * 4, *e, 4, 2.6, 93, f, k)
        d = bolt_distance(d, X, Y, p, 0.55, 0)
        if k % 2 == 0:
            m = p[2]
            b = a + (0.9 if hash01(94, f, k) > 0.5 else -0.9)
            d = bolt_distance(d, X, Y, [m, (m[0] + math.cos(b) * 4.5, m[1] + math.sin(b) * 4.5)], 0.2, 0)
    paint_bolt(img, d)
    n1 = pnoise(X / 2.2 + f * 3, Y / 2.2, 32, 32, 95 + f)
    R = 5.7 + (n1 - 0.5) * 2.4 + 0.6 * (f % 2)
    m = r < R
    img[m] = levels(1 - r / R + (n1 - 0.5) * 0.5, (-1, -0.5, -0.1, 0.12, 0.3, 0.5))[m]
    return clean(img, 2)


def light_body(t, X, Y):
    """The old held beam as a whole thing: straight sides, a hot core with streaks running along it, a surge that
    travels down it, and both ends drawn out to a point."""
    img = blank(32)
    u = np.abs(X - 16) / 16
    off = np.abs(Y - 16)
    env = np.clip((1 - u) / 0.34, 0, 1) ** 0.62
    flare = (pnoise(X / 4 - t * 8, X * 0 + 0.5, 8, 1, 31) - 0.5) * 1.7
    node = np.maximum(0, np.cos((X / 32 - t) * TAU)) ** 6
    e = env * (7.4 + flare + node * 1.3)
    v = 1 - off / np.maximum(e, 0.01)
    m = off < e
    fl = pnoise(X / 8 - t * 8, Y / 1.6, 4, 64, 33)
    img[m] = levels(v + (fl - 0.5) * 0.34 * (v < 0.72), (-9, -9, 0.1, 0.24, 0.46, 9))[m]
    img[(off < env * (2.2 + node * 1.8)) & m] = 7
    for row, L, lead, laps in ((-5.2, 0.2, 0, 2), (-3.4, 0.34, 0.55, 1), (3.4, 0.32, 0.8, 1), (5.2, 0.22, 0.4, 2)):
        p = (X / 32 - t * laps - lead) % 1
        k = (np.abs(Y - 16 - row * env) < 0.6) & (p < L) & m
        img[k] = np.where(img[k] >= 6, 5, 7)
    return rim(clean(img, 2), 3)


def blood_body(t, X, Y):
    """An arrow of blood, its point gone soft, that drips as it flies."""
    return blood_arrow(t, X, Y, 0)


def hourglass(img, X, Y, cx, cy, s, ang, lev, fall=True, t=0.0):
    """lev 1..0: how much sand is still in the upper bulb (by its own frame)."""
    c, sn = (math.cos(ang), math.sin(ang))
    u = ((X - cx) * c + (Y - cy) * sn) / s
    v = (-(X - cx) * sn + (Y - cy) * c) / s
    au, av = (np.abs(u), np.abs(v))
    g = 1.1 + 6.2 * np.clip(av / 9.5, 0, 1) ** 1.15
    gl = (av < 10.2) & (au < g)
    img[gl] = 9
    img[gl & (au > g - 1.5 / s)] = 10
    img[gl & (np.abs(u + g * 0.55) < 0.75)] = 11
    sand = (v < 0) & (v > -9.6 * lev - 0.0) & (lev > 0.02) | (v > 0) & (v > 9.9 - 9.0 * (1 - lev) + au * 0.35)
    sm = gl & sand & (au < g - 0.6)
    img[sm] = 5
    img[sm & (u < -0.6)] = 6
    img[sm & (u > g * 0.45)] = 4
    if fall:
        img[(au < 0.75) & (v > -1) & (v < 10) & gl] = 6
    post = (au > 8.0) & (au < 10.0) & (av < 11)
    img[post] = 3
    img[post & (u * c < 0)] = 4
    cap = (av > 10.4) & (av < 13.6) & (au < 11.2)
    img[cap] = 4
    img[cap & (av > 12.4)] = 3
    img[cap & ((v * c + u * sn < 0) & (av < 12.2))] = 5
    img[cap & (av < 11.1)] = 2
    img[cap & (np.abs(au - 7) < 0.7) & (av > 11)] = 6


def time_body(t, X, Y):
    """An hourglass that runs out, then turns over."""
    img = blank(32)
    q = t / 0.72
    if q < 1:
        hourglass(img, X, Y, 16, 16, 1.08, 0, 1 - q * 0.96)
    else:
        w = (t - 0.72) / 0.28
        hourglass(
            img, X, Y, 16, 16, 1.08 - 0.19 * math.sin(math.pi * w), math.pi * (w * w * (3 - 2 * w)), 0.04, False
        )
    return rim(clean(img, 2), 1)


def chevron(T, X, Y, cx, y, W, H, th):
    """One beveled chevron pointing down."""
    k = Y - y - (H - np.abs(X - cx) * H / W)
    m = (np.abs(k) < th) & (np.abs(X - cx) < W)
    T[m] = 4
    T[m & (k < -th * 0.15)] = 5
    T[m & (k < -th * 0.55)] = 6
    T[m & (X > cx + 0.5)] = np.maximum(2, T[m & (X > cx + 0.5)] - 1)
    T[m & (k > th * 0.55)] = 2
    T[m & (np.abs(X - cx) < 1.6) & (k < -th * 0.3)] = 7


def gravity_body(t, X, Y):
    """Beveled chevrons falling onto a pressed ring."""
    img = blank(32)
    p = t * 2 % 1
    sq = 1 + 0.16 * math.cos(p * TAU)
    img = layer(
        img,
        lambda T: (
            T.__setitem__(ring(X, Y, 16, 27.3, 11.4 * sq, 4.4, 0.26), 3),
            T.__setitem__(ring(X, Y, 16, 27.0, 11.4 * sq, 2.2, 0.26), 5),
            T.__setitem__(ring(X, Y, 16, 26.8, 11.4 * sq, 1.6, 0.26) & (X < 13), 6),
            T.__setitem__(disc(X, Y, 16, 27.3, 5.2 * sq, 0.26), 2),
        ),
    )
    for i in range(3):
        y = -9 + (i + t * 1) % 3 * 10.6
        img = layer(
            img,
            lambda T: (
                chevron(T, X, Y, 16, y, 9.4 - 0.12 * y, 6.5, 2.7),
                T.__setitem__(Y > 27 - 0, 0) if y > 14 else None,
            ),
        )
    return clean(img, 2)


def mirror_body(t, X, Y):
    """The icon's oval mirror; the glass stays open, so a pane cast close never walls off the view."""
    img = blank(32)
    mirror_frame(img, X, Y, 16, 16, 12.6, 15.0, t)
    return rim(img, 1)


def hunger_body(t, X, Y):
    """A round toothed mouth that opens and shuts, never quite closing."""
    img = blank(32)
    g = 0.5 - 0.5 * math.cos(t * TAU) if t < 0.7 else 0
    g = (t / 0.62) ** 0.7 if t < 0.62 else max(0, 1 - (t - 0.62) / 0.14)
    g = 0.2 + 0.8 * max(0, min(1, g))
    maw(img, X, Y, 16, 16, 14.4 + 0.6 * g, g, t)
    return rim(clean(img, 2), 1)


def echo_body(t, X, Y):
    """A bell that swings and rings."""
    img = blank(32)
    ang = 0.36 * math.sin(t * TAU)
    T = blank(32)
    bell(T, X, Y, 16, 14, 0.86, ang)
    rim(T, 1)
    for k in range(2):
        q = (t * 2 + k * 0.5) % 1
        r = 9.8 + 6.2 * q
        A = blank(32)
        sound_arcs(A, X, Y, 16, 17, r, 1.5 * (1 - 0.5 * q), 5 if q < 0.5 else 4)
        rim(A, 1)
        img = over(img, A)
    return clean(over(img, T), 2)


def soul_body(t, X, Y):
    """A little spirit whose tail sways, with motes rising off it."""
    img = blank(32)
    bob = 1.5 * math.sin(t * TAU)
    cx, cy = (16.0, 11.6 + bob)
    down = np.clip((Y - cy) / 17, 0, 1)
    sway = (pnoise(X * 0 + 0.5, Y / 5 - t * 4, 1, 4, 41) - 0.5) * 9 * down
    width = 7.9 * (1 - down) ** 0.72
    u = X - cx - sway
    r = np.hypot(X - cx, Y - cy) / 8.0
    head = r < 1
    tail = (np.abs(u) < width) & (Y >= cy) & (down < 1)
    m = head | tail
    z = np.sqrt(np.clip(1 - r * r, 0, 1))
    lh = ((X - cx) * LIGHT[0] + (Y - cy) * LIGHT[1]) / 8 + z * LIGHT[2]
    lt = 0.3 - 0.55 * u / np.maximum(width, 0.5) - 0.55 * down
    k = np.clip((Y - cy) / 5, 0, 1)
    v = np.where(head, lh * (1 - k) + lt * k, lt)
    img[m] = levels(v, (-0.35, 0.0, 0.34, 0.7))[m] + 1
    for ex in (-2.8, 2.4):
        img[(np.abs(X - cx - ex) < 1.25) & (np.abs(Y - cy - 0.3) < 2.0)] = 1
        img[(np.abs(X - cx - ex + 0.5) < 0.55) & (np.abs(Y - cy + 0.9) < 0.55)] = 6
    for i in range(3):
        p = (t + i / 3) % 1
        mx = cx + (hash01(43, i) - 0.5) * 22
        my = 27.5 - p * 14
        s = 2.1 * (1 - p)
        if p < 0.8:
            T = blank(32)
            T[np.abs(X - mx) + np.abs(Y - my) <= s] = 5
            T[np.abs(X - mx + 0.4) + np.abs(Y - my + 0.4) <= s * 0.45] = 6
            rim(T, 2)
            img = np.where(img > 0, img, T)
    return rim(clean(img, 2), 1)


# aspect: (draw, frames, seconds a frame, whether it draws by frame number as well)
BODIES = {
    "void": (void_body, 12, 0.07),
    "water": (water_body, 12, 0.08),
    "earth": (earth_body, 16, 0.07),
    "metal": (metal_body, 12, 0.05),
    "fire": (fire_body, 12, 0.06),
    "frost": (frost_body, 12, 0.09),
    "air": (air_body, 10, 0.06),
    "growth": (growth_body, 10, 0.11),
    "storm": (storm_body, 6, 0.05, True),
    "light": (light_body, 8, 0.08),
    "blood": (blood_body, 12, 0.08),
    "time": (time_body, 16, 0.09),
    "gravity": (gravity_body, 8, 0.08),
    "mirror": (mirror_body, 10, 0.1),
    "hunger": (hunger_body, 12, 0.07),
    "echo": (echo_body, 12, 0.07),
    "soul": (soul_body, 8, 0.1),
}
