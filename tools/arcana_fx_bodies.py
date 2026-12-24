"""The 17 body loops of the spell effect strips: one draw function per aspect, each returning a 32x32 frame of
palette indices for a loop phase t in [0, 1). generate-arcana-fx.py turns them into strips.

Motion that must close is driven by whole turns, periodic noise and the looped Pixel Composer fields, so a frame
at t = 1 would equal the frame at t = 0. The bodies in TILES_X also repeat along x (a held jet, a beam, a gust,
a vine, a chain bolt): everything in them is periodic over the 32 texels or drawn once per wrapped copy.
"""
import math

import numpy as np

from arcana_fx_kit import (D, INK, K, L, M, TAU, W, X1, X2, angle_of, blank, clean, dashes, disc, hash01, looped,
                           outline, path, pnoise, poly, ring, rot, seg, shade, spiral, tiled, wrapped)

SIZE = 32
TILES_X = ("water", "air", "growth", "storm", "light")


def fire_body(t, X, Y):
    """A held spray of flame: tongues climb through a fixed warp and break off near the top."""
    img = blank(SIZE)
    lick = looped("flame", t, 10.0)[::-1][::2, ::2]  # the field falls; turned over, the flames rise
    up = (30 - Y) / 28.0
    lean = np.clip(up, 0, 1)
    width = 11.5 * np.clip(1 - up, 0, 1) ** 0.45 + 1.5
    v = 1 - np.abs(X - 16) / width - lean * 0.5 + (lick - 0.5) * (0.6 + 2.4 * lean)
    v -= np.clip((Y - 27.5) / 3, 0, 1) * 1.2
    v[up > 1] = -1
    shade(img, v > 0.05, v, ((0.05, K), (0.15, D), (0.32, M), (0.55, L), (0.8, W)))
    return clean(img, 2)


def frost_body(t, X, Y):
    img = blank(SIZE)
    shards = [((16, 2), 5.0, 27, 0.0), ((7, 12), 3.6, 28, -0.22), ((25, 9), 4.0, 28, 0.2), ((12, 19), 2.4, 29, -0.5)]
    for (tx, ty), half, base, lean in shards:
        bx = tx - lean * (base - ty)
        left = poly(X, Y, [(tx, ty), (bx - half, base), (bx, base), (tx + 0.1, ty + half * 2.2)])
        right = poly(X, Y, [(tx, ty), (bx + half, base), (bx, base), (tx + 0.1, ty + half * 2.2)])
        face = poly(X, Y, [(tx, ty), (bx - half, base - 4), (bx - half * 0.55, base), (bx + half, base)])
        img[face] = D
        img[left] = L
        img[right] = M
        img[poly(X, Y, [(tx, ty), (bx - half * 0.2, base), (bx + half * 0.25, base)])] = W
    sweep = -14 + t * 74
    glint = (np.abs((X + Y) - sweep) < 2.2) & (img > 0)
    img[glint & (img != W)] = W
    img[(np.abs((X + Y) - sweep + 5) < 1.0) & (img == M)] = L
    return img


def water_body(t, X, Y):
    """A held jet: wavy skins, foam streaks from the flame field laid on its side, spray off both edges."""
    img = blank(SIZE)
    top = 9.5 + (pnoise(X / 4 - t * 8, Y * 0 + 0.5, 8, 1, 3) - 0.5) * 5
    bottom = 23.5 + (pnoise(X / 4 - t * 8, Y * 0 + 0.5, 8, 1, 4) - 0.5) * 5
    foam = wrapped(tiled(looped("flame", t, 8.0).T[16:48, :], 1), X, Y)
    body = (Y >= top) & (Y <= bottom)
    img[body] = M
    inside = body & (Y > top + 2) & (Y < bottom - 2.5)
    img[inside & (foam > 0.58)] = L
    img[inside & (foam < 0.3)] = D
    img[inside & (foam > 0.84) & (Y < 17)] = W
    img[body & (Y > bottom - 2.5)] = D
    img[body & (Y > bottom - 1.2)] = K
    img[body & (Y < top + 1.8)] = W
    spray = pnoise(X / 4 - t * 16, Y / 3, 8, 16, 6)
    img[(~body) & (spray > 0.78) & ((np.abs(Y - top) < 3.2) | (np.abs(Y - bottom) < 2.2))] = L
    return clean(img, 2, wrap=True)


def earth_body(t, X, Y):
    img = blank(SIZE)
    cx = cy = 16.0
    ball = disc(X, Y, cx, cy, 12.2)
    turn = t * TAU
    seeds = [(math.cos(turn + i * TAU / 7 + hash01(9, i) * 0.6) * (3.5 + 6.5 * hash01(9, i, 1)),
              math.sin(turn + i * TAU / 7 + hash01(9, i) * 0.6) * (3.5 + 6.5 * hash01(9, i, 1))) for i in range(7)]
    seeds.append((0.0, 0.0))
    dist = np.stack([np.hypot(X - cx - sx, Y - cy - sy) for sx, sy in seeds])
    order = np.sort(dist, axis=0)
    cell = np.argmin(dist, axis=0)
    light = (-(X - cx) - (Y - cy) * 1.2) / 12.2
    tone = light + (np.vectorize(lambda c: hash01(11, c) - 0.5)(cell)) * 0.75
    img[ball] = D
    img[ball & (tone > -0.25)] = M
    img[ball & (tone > 0.45)] = L
    img[ball & (tone > 0.95)] = W
    img[ball & (tone < -0.8)] = K
    img[ball & (order[1] - order[0] < 0.9)] = K
    img[ball & ~disc(X, Y, cx, cy, 11.2) & (light < -0.2)] = K
    return img


def air_body(t, X, Y):
    """A gust: three tapered wind bands, each fat at its head where it curls over, frayed at its tail."""
    img = blank(SIZE)
    fray = wrapped(tiled(looped("vapor", t, 8.0)[16:48, :], 1), X, Y)
    bands = ((16.0, 3.0, 3.6, 0.8, 0.0, 1), (6.5, 1.6, 2.2, 0.6, 0.45, 2), (25.5, 1.6, 2.4, 0.65, 0.2, 1))
    for i, (y0, amp, thick, length, lead, laps) in enumerate(bands):
        line = y0 + amp * np.sin((X / 32 + i * 0.3) * TAU)
        phase = (X / 32 - t * laps - lead) % 1.0  # 0 at the tail of the band, length at its head
        on = phase < length
        along = np.clip(phase / length, 0, 1)
        half = thick * (0.25 + 0.75 * along)
        band = (np.abs(Y - line) < half) & on & ((along > 0.45) | (fray > 0.36))
        img[band] = L
        img[band & (Y > line + half * 0.35)] = M
        img[band & (Y > line + half - 0.9)] = D
        img[band & (Y < line - half * 0.3) & (along > 0.3)] = W
        head = ((t * laps + lead + length) % 1.0) * 32
        for wrap in (-32, 0, 32):  # the curl at the head, once per wrapped copy
            hx = head + wrap
            hy = y0 + amp * math.sin((head / 32 + i * 0.3) * TAU)
            curl = path(X, Y, spiral(hx - 0.5, hy - thick - 1.6, thick + 1.6, thick * 0.5, TAU / 4, -0.62, 10))
            img[curl < 1.0] = L
            img[(curl < 1.0) & (Y < hy - thick - 1.6)] = W
    return clean(img, 2, wrap=True)


def growth_body(t, X, Y):
    """A creeping vine: the stem is one sine over the tile and every leaf is drawn once per wrapped copy."""
    img = blank(SIZE)
    line = 16 + 5.5 * np.sin(X / 32 * TAU)
    img[np.abs(Y - line) < 2.0] = D
    img[np.abs(Y - line + 0.6) < 0.8] = M
    for i, x0 in enumerate((4, 12, 20, 28)):
        side = -1 if i % 2 == 0 else 1
        angle = side * (1.15 + 0.35 * math.sin(t * TAU + i * 1.7))
        for wrap in (-32, 0, 32):
            x = x0 + wrap
            y = 16 + 5.5 * math.sin(x0 / 32 * TAU)
            tip = rot([(7.5, 0)], x, y, angle)[0]
            img[poly(X, Y, rot([(0, 0), (3.6, -2.6), (7.5, 0), (3.6, 2.6)], x, y, angle))] = M
            img[poly(X, Y, rot([(0, 0), (3.6, -2.6 * -side), (7.5, 0)], x, y, angle))] = L
            img[seg(X, Y, x, y, tip[0], tip[1]) < 0.55] = D
            bud = rot([(5.2, -1.2 * side)], x, y, angle)[0]
            img[disc(X, Y, bud[0], bud[1], 1.0)] = W
    curl = (X / 32 * 2 + 0.25) % 1.0  # two tendrils a tile, each a small hook off the stem
    hook = np.abs(Y - line - 4.5 * np.sin(curl * TAU) * (curl < 0.5)) < 0.7
    img[hook & (curl < 0.5) & (img == 0)] = D
    return img


def bolt_points(frame, seed, x0, y0, x1, y1, joints, jitter):
    points = [(x0, y0)]
    for j in range(1, joints):
        u = j / joints
        off = (hash01(seed, frame, j) - 0.5) * 2 * jitter
        points.append((x0 + (x1 - x0) * u + (hash01(seed, frame, j, 7) - 0.5) * 2, y0 + (y1 - y0) * u + off))
    points.append((x1, y1))
    return points


def storm_body(t, X, Y, frame=0):
    """A chain bolt, struck anew every frame between the tile's two edge points: a white core in a stepped
    sheath, two forks and a spark where it kinks hardest."""
    img = blank(SIZE)
    points = bolt_points(frame, 21, 0, 16, 32, 16, 6, 8.5)
    near = np.full(X.shape, 99.0)
    forks = np.full(X.shape, 99.0)
    kink = max(points[1:-1], key=lambda p: abs(p[1] - 16))
    spark = np.zeros(X.shape, bool)
    for wrap in (-32, 0, 32):  # the bolt joins itself at the tile's edges: one copy per neighbor
        near = np.minimum(near, path(X, Y, [(x + wrap, y) for x, y in points]))
        for k in range(2):
            start = points[1 + (frame + k * 2) % 4]
            way = 1 if hash01(23, frame, k) > 0.5 else -1
            mid = (start[0] + wrap + 3.5, start[1] + way * 4.5)
            end = (mid[0] + 2 + hash01(22, frame, k) * 3, mid[1] + way * (3 + 3 * hash01(24, frame, k)))
            forks = np.minimum(forks, path(X, Y, [(start[0] + wrap, start[1]), mid, end]))
        ax, ay = np.abs(X - kink[0] - wrap), np.abs(Y - kink[1])
        spark |= ((ax < 0.8) & (ay < 3.6)) | ((ay < 0.8) & (ax < 3.6))
    img[near < 3.3] = K
    img[forks < 1.7] = K
    img[near < 2.4] = D
    img[near < 1.6] = M
    img[forks < 1.0] = M
    img[near < 1.0] = L
    img[forks < 0.5] = L
    img[near < 0.55] = W
    img[spark] = W
    return img


def void_body(t, X, Y):
    img = blank(SIZE)
    cx = cy = 16.0
    r = np.hypot(X - cx, Y - cy)
    a = (angle_of(X, Y, cx, cy) / TAU) % 1.0
    swirl = (a * 3 + r / 7.0 - t) % 1.0
    img[(r < 14.5) & (r > 7.5) & (swirl < 0.42)] = D
    img[(r < 13) & (r > 8) & (swirl < 0.22)] = M
    img[(r < 11.5) & (r > 8.6) & (swirl < 0.1)] = L
    img[r <= 8.0] = L
    img[r <= 7.2] = W
    img[r <= 6.2] = INK
    lens = ((a * 2 - t * 2) % 1.0 < 0.3) & (r <= 8.0) & (r > 6.2)
    img[lens] = M
    return img


def light_body(t, X, Y):
    """A held beam: a white core that swells where a node runs along it, a pale body with dark streaks, a gold
    edge with bright dashes, and a thin flaring rim."""
    img = blank(SIZE)
    off = np.abs(Y - 16)
    flare = (pnoise(X / 4 - t * 8, Y * 0 + 0.5, 8, 1, 31) - 0.5) * 2.6
    node = np.maximum(0, np.cos((X / 32 - t) * TAU)) ** 6
    img[off < 9.6 + flare] = D
    img[off < 8.4 + flare] = M
    img[off < 5.6 + node * 1.5] = L
    img[off < 2.0 + node * 2.4] = W
    streaks = ((-7.0, 0.22, 0.0, 2, W), (-4.2, 0.4, 0.55, 1, M), (-3.0, 0.2, 0.2, 2, M), (3.4, 0.35, 0.8, 1, M),
               (4.6, 0.2, 0.35, 2, M), (7.0, 0.25, 0.6, 2, W))
    for row, length, lead, laps, color in streaks:
        phase = (X / 32 - t * laps - lead) % 1.0
        img[(np.abs(Y - 16 - row) < 0.6) & (phase < length) & (img != W)] = color
    return img


def blood_body(t, X, Y):
    """A barbed lance flying right, drawn thick and rimmed in ink so it reads at a distance: a broad head with two
    swept barbs, a wet highlight along its top, a thick shaft, and two threads that trail off its tail with a bead
    sliding back along each."""
    img = blank(SIZE)
    shaft = (np.abs(Y - 15.5) < 2.6) & (X > 4) & (X < 20)
    img[shaft] = M
    img[shaft & (Y > 16.4)] = K
    img[shaft & (Y < 14.4)] = L
    for tip, root, notch, spread in ((30.5, 16.0, 20.5, 8.5), (16.5, 9.0, 12.0, 5.5)):
        img[poly(X, Y, [(tip, 15.5), (root, 15.5 - spread), (notch, 15.5)])] = L
        img[poly(X, Y, [(tip, 15.5), (root, 15.5 + spread), (notch, 15.5)])] = D
        img[seg(X, Y, tip, 15.5, notch, 15.5) < 0.6] = M
    img[seg(X, Y, 27.5, 14.0, 19.5, 10.0) < 0.8] = W
    img[seg(X, Y, 18.0, 14.2, 7.0, 14.2) < 0.6] = W
    outline(img)
    # The threads come after the rim: a thick wet line each, not an outline of their own
    for k, y0 in enumerate((13.5, 17.5)):
        back = 5.0 - X
        wave = y0 + np.sin(back * 0.6 - t * TAU + k * 2.6) * (0.4 + back * 0.35)
        thread = (np.abs(Y - wave) < 1.0) & (back > -1) & (back < 6)
        img[thread & (img == 0)] = D
        bead = 5.0 - ((t + k / 2) % 1.0) * 6
        by = y0 + math.sin((5.0 - bead) * 0.6 - t * TAU + k * 2.6) * (0.4 + (5.0 - bead) * 0.35)
        img[disc(X, Y, bead, by, 1.5)] = M
    return clean(img, 2)


def time_body(t, X, Y):
    img = blank(SIZE)
    cx = cy = 16.0
    img[ring(X, Y, cx, cy, 14, 1.4)] = M
    img[ring(X, Y, cx, cy, 14, 1.4) & dashes(X, Y, cx, cy, 4, 0.5, -t)] = L
    img[ring(X, Y, cx, cy, 10.6, 2.2) & dashes(X, Y, cx, cy, 12, 0.34, 0.5 / 12 + 0.17 / 12)] = D
    angle = t * TAU - TAU / 4
    ghost = angle - 0.55
    img[seg(X, Y, cx, cy, cx + math.cos(ghost) * 8.5, cy + math.sin(ghost) * 8.5) < 0.7] = D
    img[seg(X, Y, cx, cy, cx + math.cos(angle) * 9.5, cy + math.sin(angle) * 9.5) < 1.1] = W
    slow = 2.2
    img[seg(X, Y, cx, cy, cx + math.cos(slow) * 5.5, cy + math.sin(slow) * 5.5) < 1.1] = L
    img[disc(X, Y, cx, cy, 1.8)] = W
    return img


def gravity_body(t, X, Y):
    """Chevrons falling onto a ring that presses flat as each one lands, solid and rimmed in ink (it covers the
    scene rather than adding light, so it reads on a bright sky)."""
    img = blank(SIZE)
    for i in range(3):
        y = -8 + ((i + t) % 3) * 11.0
        depth = np.clip(y / 26, 0, 1)
        arm = 8.5 - depth * 1.5
        offset = (Y - y) - (7 - np.abs(X - 16)) * 0.8
        chevron = (np.abs(offset) < 2.0) & (np.abs(X - 16) < arm)
        img[chevron] = M
        img[chevron & (offset < -0.6)] = L
        img[chevron & (offset < -0.6) & (np.abs(X - 16) < 2.5)] = W
        img[chevron & (offset > 1.0)] = D
    img[Y > 24.5] = 0
    squash = 1 + 0.25 * math.sin(t * 3 * TAU)
    img[ring(X, Y, 16, 28, 11.0 * squash, 3.2, 0.28)] = D
    img[ring(X, Y, 16, 28, 11.0 * squash, 1.6, 0.28) & (Y < 28)] = L
    img[ring(X, Y, 16, 28, 5.5 * squash, 2.6, 0.28)] = M
    return outline(img)


def mirror_body(t, X, Y):
    """A pane of mirror glass: a thin rim (ink outside, a lit and a shaded side) round glass that is mostly open, so a
    pane cast close to the eye never walls off the view. A sky tint lies in one corner, two fixed streaks cross the
    glass and a glint sweeps over it."""
    img = blank(SIZE)
    outer = poly(X, Y, [(9, 1), (23, 1), (27, 5), (27, 27), (23, 31), (9, 31), (5, 27), (5, 5)])
    glass = poly(X, Y, [(10, 3), (22, 3), (25, 6), (25, 26), (22, 29), (10, 29), (7, 26), (7, 6)])
    rim = outer & ~glass
    img[rim] = L
    img[rim & (X + Y > 32)] = D
    img[glass & (X + Y > 41)] = X1
    img[glass & (X + Y > 47)] = M
    band = X + Y
    img[glass & (np.abs(band - 18) < 0.8)] = L
    img[glass & (np.abs(band - 22) < 0.6)] = M
    sweep = -6 + t * 80
    img[glass & (np.abs(band - sweep) < 1.6)] = W
    img[glass & (np.abs(band - sweep + 5) < 0.7)] = L
    return outline(img)


def hunger_body(t, X, Y):
    """A ragged maw seen from the front, floating: two torn jaws round a dark gullet. It gapes slowly while
    drool stretches between the teeth and shreds are drawn in, snaps shut, and holds the bite."""
    img = blank(SIZE)
    gape = (1 - (1 - t / 0.62) ** 2) if t < 0.62 else max(0.0, 1 - (t - 0.62) / 0.1)
    cx, cy = 16.0, 16.0 + round(math.sin(t * TAU))
    gap = 1.0 + 6.5 * gape  # from the middle to each gum line
    half = 13.0 - 1.5 * gape
    column = np.floor(X / 2).astype(np.int64)
    side = np.abs(X - cx) / half
    throat = (side < 0.93) & (np.abs(Y - cy) < gap + 1)
    img[throat] = INK
    img[disc(X, Y, cx, cy, min(half - 4, gap * 1.4), 0.5) & throat] = X2
    for jaw in (-1, 1):
        gum = cy + jaw * gap
        rag = np.vectorize(lambda c: hash01(31, c, jaw))(column)
        depth = 4.6 + 3.2 * rag - side ** 3 * 3.5
        into = (Y - gum) * jaw
        flesh = (side < 1) & (into >= 0) & (into < depth)
        img[flesh] = M
        img[flesh & (into > depth - 1.6)] = D if jaw < 0 else K
        img[flesh & (into < 1.3)] = D
        if jaw < 0:
            img[flesh & (into > 1.3) & (into < depth - 1.6) & (X < cx - 1) & (rag > 0.35)] = L
        else:
            img[flesh & (X > cx + 5) & (into > 1.3)] = D
    img[(side >= 0.86) & (side < 1) & (np.abs(Y - cy) <= gap)] = D
    for jaw in (-1, 1):
        gum = cy + jaw * gap
        for i in range(6):
            x = cx - 11 + i * 4.4 + (2.2 if jaw > 0 else 0)
            if abs(x - cx) > half - 1.5:
                continue
            long = 5.2 if i in (1, 4) else 4.2
            img[poly(X, Y, [(x - 1.9, gum), (x + 1.9, gum), (x, gum - jaw * long)])] = X1
            img[poly(X, Y, [(x + 0.5, gum), (x + 1.9, gum), (x, gum - jaw * long)])] = W
    if 0.12 < gape < 0.75 and t < 0.62:  # drool: two strands that thin and part as the jaws open
        for x in (cx - 6.6, cx + 4.4):
            broke = gape > 0.5
            strand = (np.abs(X - x) < 0.7) & (np.abs(Y - cy) < gap - 3.5)
            img[strand & ((np.abs(Y - cy) > gap * 0.35) | (not broke))] = W
    for i in range(4):  # shreds drawn in from around, swallowed in the dark
        phase = (t / 0.62 + i / 4) % 1.0
        if t >= 0.62 or phase > 0.85:
            continue
        a = TAU * (i / 4 + 0.07) + phase * 1.6
        far = 15.5 * (1 - phase) ** 0.8
        x, y = cx + math.cos(a) * far, cy + math.sin(a) * far * 0.45
        bit = np.abs(X - x) + np.abs(Y - y) <= 1.9 * (1 - phase * 0.6)
        img[bit & ((img == 0) | (img == INK) | (img == X2))] = L if phase < 0.5 else M
    return clean(img, 2)


def echo_body(t, X, Y):
    img = blank(SIZE)
    cx = cy = 16.0
    for k in range(4):
        r = (k + t) * 4.4
        color = (W, L, M, D)[min(3, int(r / 4.4))]
        width = 2.2 if r < 9 else 1.5
        mask = ring(X, Y, cx, cy, r, width)
        if r > 13:
            mask &= dashes(X, Y, cx, cy, 16, 1 - (r - 13) / 4.4 * 0.8, 0.02)
        img[mask] = color
    img[disc(X, Y, cx, cy, 1.6 + 0.8 * (1 - t))] = W
    return img


def metal_body(t, X, Y):
    """A broad shard spinning end over end: a long kite with a lit and a shaded face that swap as it turns, a dark
    spine and a glint near the point, rimmed in ink."""
    img = blank(SIZE)
    angle = t * TAU
    blade = [(-12, 0), (-1, -6.0), (13, 0), (-1, 6.0)]
    img[poly(X, Y, rot(blade, 16, 16, angle))] = M
    lit = rot([(-12, 0), (-1, -6.0), (13, 0)], 16, 16, angle)
    dark = rot([(-12, 0), (-1, 6.0), (13, 0)], 16, 16, angle)
    upper, lower = (lit, dark) if math.sin(angle + 0.9) > 0 else (dark, lit)
    img[poly(X, Y, upper)] = L
    img[poly(X, Y, lower)] = D
    tip, tail = rot([(13, 0), (-12, 0)], 16, 16, angle)
    img[seg(X, Y, tip[0], tip[1], tail[0], tail[1]) < 0.7] = K
    near_tip = rot([(5, -2.2)], 16, 16, angle)[0]
    glint = rot([(10, -0.9)], 16, 16, angle)[0]
    img[seg(X, Y, glint[0], glint[1], near_tip[0], near_tip[1]) < 0.9] = W
    return outline(img)


def soul_body(t, X, Y):
    img = blank(SIZE)
    bob = 1.5 * math.sin(t * TAU)
    cx, cy = 16.0, 11.5 + bob
    down = np.clip((Y - cy) / 17, 0, 1)
    sway = (pnoise(X * 0 + 0.5, Y / 5 - t * 4, 1, 4, 41) - 0.5) * 9 * down
    width = 7.2 * (1 - down) ** 0.8
    tail = (np.abs(X - cx - sway) < width) & (Y >= cy) & (down < 1)
    img[tail] = M
    img[tail & (np.abs(X - cx - sway) < width - 2)] = L
    head = disc(X, Y, cx, cy, 7.4)
    img[head] = M
    img[disc(X, Y, cx, cy, 6.2)] = L
    img[disc(X, Y, cx - 1.5, cy - 1.5, 3.6)] = W
    for ex in (-2.6, 2.4):
        img[(np.abs(X - cx - ex) < 1.1) & (np.abs(Y - cy - 0.4) < 1.6)] = INK
    for i in range(3):
        phase = (t + i / 3) % 1.0
        mx = cx + (hash01(43, i) - 0.5) * 20
        my = 27 - phase * 14
        if phase < 0.8:
            img[np.abs(X - mx) + np.abs(Y - my) <= 1.3 * (1 - phase) + 0.4] = M
    return img


BODIES = {"fire": fire_body, "frost": frost_body, "water": water_body, "earth": earth_body, "air": air_body,
          "growth": growth_body, "storm": storm_body, "void": void_body, "light": light_body, "blood": blood_body,
          "time": time_body, "gravity": gravity_body, "mirror": mirror_body, "hunger": hunger_body,
          "echo": echo_body, "metal": metal_body, "soul": soul_body}
PER_FRAME = {storm_body}  # struck anew every frame: these also take the frame number
FRAMES = {"storm": 6, "time": 12, "metal": 12, "earth": 12, "hunger": 12, "fire": 10, "blood": 8}
SECONDS = {"storm": 0.05, "time": 0.1, "earth": 0.07, "metal": 0.05, "mirror": 0.1, "frost": 0.1, "soul": 0.1,
           "hunger": 0.07, "growth": 0.12, "fire": 0.07}
