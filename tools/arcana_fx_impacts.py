"""The 17 impact one-shots of the spell effect strips: one draw function per aspect, each returning a 64x64 frame
of palette indices for a time t in [0, 1]; the frame at t = 1 is empty. generate-arcana-fx.py makes the strips.

Each hit is its own event in its own matter (flame balls that smoke out, a crown splash, chunks and a dust skirt,
panes that spin away), not one recipe recolored. Particles are flung on hashed, fixed paths; the rolling detail
of flame, smoke, foam and dust comes from the Pixel Composer fields.
"""
import math

import numpy as np

from arcana_fx_kit import (D, INK, K, L, M, TAU, W, X1, X2, angle_of, blank, clean, dashes, disc, ease_out, fade,
                           field, hash01, path, poly, ring, rot, seg, shade, spiral)
from arcana_fx_bodies import bolt_points

SIZE = 64
C = SIZE / 2


def fling(seed, i, count, age, reach, gravity=0.0, lift=0.0, spread=TAU, aim=0.0, center=(C, C)):
    """Where particle i of count is at age 0..1: eased out along its hashed direction, then pulled by gravity.
    Returns (x, y, direction)."""
    if spread < TAU:
        a = aim + (hash01(seed, i, 1) - 0.5) * spread
    else:
        a = TAU * (i + hash01(seed, i, 1) * 0.8) / count
    far = reach * (0.55 + 0.45 * hash01(seed, i, 2)) * ease_out(age)
    return center[0] + math.cos(a) * far, center[1] + math.sin(a) * far + gravity * age * age - lift * age, a


def plus(img, X, Y, x, y, size, color):
    """A sparkle that is never one texel: a plus whose arms are `size` long."""
    ax, ay = np.abs(X - x), np.abs(Y - y)
    img[((ax < 0.8) & (ay < size + 0.5)) | ((ay < 0.8) & (ax < size + 0.5))] = color


def frame_of(name, t, rate=20):
    return field(name)[min(31, int(t * rate))]


def fire_impact(t, X, Y):
    """Flame balls roll out and up from the hit, cool from white through yellow and orange to red, and smoke
    eats holes into them until only torn smoke is left."""
    img = blank(SIZE)
    roll = frame_of("flame", t)[::-1]
    puff = frame_of("vapor", t)
    heat = np.full(X.shape, -9.0)
    swell = ease_out((t + 0.06) / 0.3) * (1 - max(0.0, (t - 0.4) / 0.6)) ** 0.6
    for i in range(7):
        x, y, _ = fling(51, i, 6, min(1.0, t / 0.7), 17 if i else 0, lift=9 + 5 * hash01(52, i))
        r = (13.0 if i == 0 else 7.5 + 4 * hash01(53, i)) * swell
        if r > 0.5:
            heat = np.maximum(heat, 1 - np.hypot(X - x, Y - y) / r)
    v = heat + (roll - 0.5) * 0.8
    inside = (v > 0.1) & (puff > (t - 0.45) * 1.7)
    temp = v + 0.6 - 1.7 * t - (puff < 0.3 + t * 0.5) * 0.5
    img[inside] = X2
    shade(img, inside, temp, ((-0.45, X1), (-0.2, K), (-0.02, D), (0.16, M), (0.4, L), (0.68, W)))
    return clean(img, 2)


def frost_impact(t, X, Y):
    """The hit shatters: long splinters fly out turning over, and a six-armed rime star with side barbs is
    left behind, which breaks into beads from the center out."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    grow = ease_out(t / 0.22)
    gone = max(0.0, (t - 0.55) / 0.42)
    r = np.hypot(X - C, Y - C)
    star = np.full(X.shape, 99.0)
    for i in range(6):
        a = TAU * i / 6 + 0.26
        reach = 23 * grow
        tip = (C + math.cos(a) * reach, C + math.sin(a) * reach)
        star = np.minimum(star, seg(X, Y, C, C, *tip))
        for u, barb in ((0.45, 6.0), (0.72, 4.0)):
            if grow < u + 0.1:
                continue
            bx, by = C + math.cos(a) * reach * u, C + math.sin(a) * reach * u
            for side in (-1, 1):
                star = np.minimum(star, seg(X, Y, bx, by, bx + math.cos(a + side * 1.0) * barb,
                                            by + math.sin(a + side * 1.0) * barb))
    alive = (r > gone * 26) & ((gone < 0.3) | ((r % 6) < 6 - gone * 5))
    img[(star < 1.7) & alive] = D if gone < 0.5 else K
    img[(star < 1.1) & alive] = fade(t, (W, L, L, M, D))
    img[(star < 0.55) & alive & (r < 12 * grow)] = W if t < 0.5 else L
    if t < 0.2:
        img[poly(X, Y, rot([(-7, 0), (-3.5, -6), (3.5, -6), (7, 0), (3.5, 6), (-3.5, 6)], C, C, 0.26,
                           1.2 - t * 3))] = W
    for i in range(11):
        age = min(1.0, t / 0.85)
        x, y, a = fling(54, i, 11, age, 31)
        size = (2.6 + 1.6 * hash01(55, i)) * (1 - age) ** 0.6
        if size < 0.7:
            continue
        turn = a + (hash01(56, i) - 0.5) * 2.5 * age
        flat = 0.25 + 0.75 * abs(math.cos(age * 5 + i))
        img[poly(X, Y, rot([(-2.6, 0), (0, -0.75), (3.4, 0), (0, 0.75)], x, y, turn, size))] = L if flat > 0.6 else M
        img[poly(X, Y, rot([(-2.6, 0), (0, -0.75), (3.4, 0)], x, y, turn, size))] = W if flat > 0.6 else L
    return clean(img, 2)


def water_impact(t, X, Y):
    """A crown splash: a ring wall of water stands up in tongues and sinks back, the drops it threw fall back
    into it, and two ripples run out over the surface."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    cx, cy, squash = C, 45.0, 0.36
    foam = frame_of("flame", t, 16)
    rise = math.sin(math.pi * min(1.0, t / 0.72)) ** 0.75
    rx = 7 + 15 * ease_out(t / 0.6)
    for k, start in enumerate((0.1, 0.34)):
        if t > start:
            age = (t - start) / (1 - start)
            mask = ring(X, Y, cx, cy, rx + 3 + 22 * ease_out(age), 3.2 * (1 - age) + 1, squash)
            mask &= dashes(X, Y, cx, cy, 7, 1.0 - 0.8 * age, 0.04 * k)
            img[mask] = fade(age, (L, M, M, D))
    dx = (X - cx) / rx
    inside = np.abs(dx) < 1
    lip = np.sqrt(np.clip(1 - dx * dx, 0, 1)) * rx * squash
    wave = np.abs(np.cos(np.arcsin(np.clip(dx, -1, 1)) * 2.5 + 0.4))
    tall = rise * (9 + 15 * wave ** 1.5) + (foam - 0.5) * 5 * rise
    back = inside & (Y < cy - lip + 1) & (Y > cy - lip - tall * 0.8)
    img[back] = D
    img[back & (Y < cy - lip - tall * 0.8 + 1.6)] = M
    hole = inside & (np.abs(Y - cy) < lip) & (rise > 0.2)
    img[hole] = K
    front = inside & (Y <= cy + lip) & (Y > cy + lip - tall)
    img[front] = M
    img[front & (foam > 0.6)] = L
    img[front & (dx > 0.45)] = D
    img[front & (Y < cy + lip - tall + 2.2)] = W
    img[front & (Y > cy + lip - 1.3)] = D
    for i in range(9):
        age = min(1.0, t / 0.88)
        x, y, _ = fling(57, i, 9, age, 21, gravity=42, spread=2.4, aim=-TAU / 4, center=(cx, cy - 6))
        size = 1.3 + 1.5 * hash01(58, i)
        if y > cy + 2 or age > 0.97:
            continue
        fall = 42 * 2 * age - 30
        img[disc(X, Y, x, y, size)] = L
        img[seg(X, Y, x, y, x, y - max(-3.0, min(4.0, fall * 0.15)) - 1.5) < 0.75] = L
        img[disc(X, Y, x - 0.4, y - 0.4, size * 0.5)] = W
    return clean(img, 2)


def earth_impact(t, X, Y):
    """The ground breaks: angular chunks are thrown up tumbling and drop back, and a skirt of dust billows out
    low and wide, then tears open."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    cx, cy = C, 46.0
    billow = frame_of("vapor", t, 14)
    rx = 9 + 21 * ease_out(t / 0.55)
    dx = (X - cx) / rx
    dome = np.sqrt(np.clip(1 - dx * dx, 0, 1)) * (5 + 9 * ease_out(t / 0.35)) * (1 - 0.5 * max(0.0, t - 0.4))
    v = (dome - (cy - Y)) / 6 + (billow - 0.5) * 1.8 - max(0.0, t - 0.38) * 4.2
    skirt = (np.abs(dx) < 1) & (Y < cy + 3) & (v > 0)
    img[skirt] = X2
    shade(img, skirt, v + (billow - 0.5) * 0.8, ((0.45, X1), (1.15, W)))
    img[skirt & (Y > cy + 0.5)] = D
    img[skirt & (v < 0.3) & (Y < cy - 1)] = D
    for i in range(8):
        age = min(1.0, t / 0.9)
        peak = 13 + 22 * hash01(159, i)
        x = cx + (hash01(163, i) - 0.5) * 2 * (4 + 22 * ease_out(age))
        y = cy - 4 - 4 * peak * age * (1 - age) + 10 * age
        size = (3.6 + 3.0 * hash01(60, i)) * (1 - 0.3 * age)
        if y > cy + 1:
            continue
        turn = hash01(61, i) * TAU + age * (3 + 4 * hash01(62, i)) * (1 if i % 2 else -1)
        chunk = rot([(-1, -0.5), (-0.3, -1), (0.8, -0.7), (1, 0.3), (0.2, 1), (-0.8, 0.7)], x, y, turn, size)
        img[poly(X, Y, [(px + 0.9, py + 0.9) for px, py in chunk])] = K
        body = poly(X, Y, chunk)
        img[body] = M
        img[body & ((X - x) + (Y - y) > size * 0.35)] = D
        img[body & ((X - x) + (Y - y) < -size * 0.3)] = L
        img[body & ((X - x) + (Y - y) < -size * 0.95)] = W
    if t < 0.16:
        for i in range(7):
            a = -TAU / 4 + (i - 3) * 0.42
            img[seg(X, Y, cx, cy - 3, cx + math.cos(a) * (9 + t * 80), cy - 3 + math.sin(a) * (9 + t * 80)) < 0.9] = W
    return clean(img, 2)


def air_impact(t, X, Y):
    """A vortex bursts: three spiral arms unwind outward and thin, and curls of wind peel off and spin away."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    puff = frame_of("vapor", t, 14)
    age = ease_out(t / 0.9, 1.6)
    for arm in range(3):
        points = spiral(C, C, 2 + 9 * age, 7 + 23 * age, arm * TAU / 3 + t * 5.0, 0.7, 16)
        near = path(X, Y, points)
        along = np.clip((np.hypot(X - C, Y - C) - (2 + 9 * age)) / (5 + 14 * age), 0, 1)
        half = (3.4 * (1 - t) + 0.9) * (0.45 + 0.55 * along)
        band = (near < half) & ((t < 0.5) | (puff > (t - 0.5) * 1.5))
        img[band] = fade(t, (L, L, M, M, D))
        img[band & (near < half * 0.45)] = fade(t, (W, W, L, M, D))
        img[band & (near > half - 0.9) & (along < 0.6)] = fade(t, (M, D, D, D, K))
    for i in range(6):
        x, y, a = fling(63, i, 6, min(1.0, t / 0.9), 27)
        size = 4.2 * (1 - t) + 0.8
        if t > 0.86 or t < 0.08:
            continue
        curl = path(X, Y, spiral(x, y, size, 0.8, a + 1.2 + t * 6, 0.85, 9))
        img[curl < 0.9] = fade(t, (W, L, L, M, D))
    return clean(img, 2)


def growth_impact(t, X, Y):
    """Tendrils burst from the hit, each curling over at its tip and putting out leaves and a bud, then wither
    from the root while the leaves drift down."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    grow = ease_out(t / 0.45)
    wither = max(0.0, (t - 0.6) / 0.36)
    for i in range(7):
        a = TAU * (i + hash01(64, i) * 0.6) / 7
        length = 17 + 6 * hash01(65, i)
        bend = (1 if i % 2 else -1) * (0.5 + 0.4 * hash01(66, i))
        points = []
        for j in range(13):
            u = j / 12 * grow
            turn = a + bend * u * 1.3
            points.append((C + math.cos(turn) * length * u, C + math.sin(turn) * length * u, u))
        live = [(x, y) for x, y, u in points if u >= wither * 1.05]
        if len(live) < 2:
            continue
        stem = path(X, Y, live)
        img[stem < 1.35] = D
        img[stem < 0.6] = M
        tip_x, tip_y = live[-1]
        end = a + bend * grow * 1.3
        if grow > 0.5:
            radius = 4.2 * (grow - 0.5) * 2 * (1 - wither * 0.6)
            hub = (tip_x + math.cos(end + bend * 1.6) * radius, tip_y + math.sin(end + bend * 1.6) * radius)
            curl = path(X, Y, spiral(hub[0], hub[1], radius, 0.9, end + bend * 1.6 + math.pi, math.copysign(1.1, bend), 12))
            img[curl < 1.0] = M
            img[curl < 0.5] = L
            if 0.3 < t < 0.9:
                plus(img, X, Y, hub[0], hub[1], 1.2, X1 if i % 2 else W)
        for u_leaf, side in ((0.42, 1), (0.7, -1)):
            if grow < u_leaf + 0.08:
                continue
            index = min(12, int(u_leaf / grow * 12))
            lx, ly, _ = points[index]
            drop = wither * wither * 14 if u_leaf < wither * 1.05 else 0.0
            size = min(1.0, (grow - u_leaf) * 4) * (1 - 0.5 * wither)
            turn = a + bend * u_leaf * 1.3 + side * 1.1 + wither * side * 1.5
            leaf = rot([(0, 0), (3.2, -2.3), (7.0, 0), (3.2, 2.3)], lx, ly + drop, turn, size)
            img[poly(X, Y, leaf)] = M
            img[poly(X, Y, [leaf[0], leaf[1], leaf[2]])] = L
            img[seg(X, Y, *leaf[0], *leaf[2]) < 0.5] = D
    if t < 0.14:
        img[disc(X, Y, C, C, 3 + t * 40)] = L
        img[disc(X, Y, C, C, 1.5 + t * 25)] = W
    return clean(img, 2)


def storm_impact(t, X, Y, frame=0):
    """Forks branch out from the hit, struck anew every other frame, then let go of the center and die back
    toward their tips, each tip ending in a spark."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    reach = 9 + 21 * ease_out(t / 0.4)
    freed = max(0.0, (t - 0.5) / 0.45)
    strike = frame // 2
    near = np.full(X.shape, 99.0)
    twig = np.full(X.shape, 99.0)
    tips = []
    for i in range(5):
        a = TAU * (i + hash01(67, i) * 0.7) / 5
        far = reach * (0.7 + 0.3 * hash01(68, i, strike))
        points = bolt_points(strike * 7 + i, 69, C + math.cos(a) * far * freed, C + math.sin(a) * far * freed,
                             C + math.cos(a) * far, C + math.sin(a) * far, 4, 4.5 * (1 - freed))
        near = np.minimum(near, path(X, Y, points))
        tips.append(points[-1])
        for k in (1, 2):
            if freed > 0.5:
                continue
            sx, sy = points[k]
            b = a + (1 if hash01(70, i, k, strike) > 0.5 else -1) * (0.7 + 0.5 * hash01(71, i, k))
            size = far * 0.32
            mid = (sx + math.cos(b) * size * 0.5 + 1.5, sy + math.sin(b) * size * 0.5 - 1.5)
            twig = np.minimum(twig, path(X, Y, [(sx, sy), mid, (sx + math.cos(b) * size, sy + math.sin(b) * size)]))
    img[near < 3.0] = K
    img[twig < 1.8] = K
    img[near < 2.1] = D
    img[near < 1.4] = M
    img[twig < 1.0] = M
    img[near < 0.85] = L if freed > 0.6 else W
    img[twig < 0.5] = L
    if freed <= 0:
        img[disc(X, Y, C, C, 8.5 - t * 9)] = L
        img[disc(X, Y, C, C, 6 - t * 8)] = W
    for x, y in tips:
        plus(img, X, Y, x, y, 2.4 * (1 - freed) + 0.8, W if freed < 0.7 else L)
    return clean(img, 2)


def void_impact(t, X, Y):
    """Everything falls inward: a ring of light closes on a black core, streaks are drawn in after it, and the
    core shuts with a last white point."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    pull = 1 - t
    r = 28 * pull ** 1.6
    img[ring(X, Y, C, C, r + 4 * pull, 1.4)] = D
    img[ring(X, Y, C, C, r, 2 + 4 * pull)] = fade(t, (D, M, L, W))
    if r > 5:
        img[ring(X, Y, C, C, r * 0.55, 2.6) & dashes(X, Y, C, C, 5, 0.5, t * 0.6)] = L
        img[ring(X, Y, C, C, r * 0.8, 1.4) & dashes(X, Y, C, C, 9, 0.4, -t * 0.4)] = M
    for i in range(10):
        a = TAU * (i + hash01(72, i) * 0.7) / 10 + t * 1.5
        far, close = r + 10 * pull, r + 3 * pull
        if pull > 0.22:
            img[seg(X, Y, C + math.cos(a) * close, C + math.sin(a) * close,
                    C + math.cos(a) * far, C + math.sin(a) * far) < 0.8] = M if i % 2 else L
    core = min(7.5, r * 0.5 + 3 * pull)
    img[disc(X, Y, C, C, core + 1.2)] = K
    img[disc(X, Y, C, C, core)] = INK
    if t > 0.8:
        plus(img, X, Y, C, C, 4.5 * (1 - t) / 0.2 + 1, W)
    return img


def light_impact(t, X, Y):
    """A flare: a stepped white core, long rays up, down and to the sides with shorter ones between, a halo
    that runs out, and sparkles that open from dot to plus to ring where the rays ended."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    bell = math.sin(math.pi * min(1.0, (t + 0.04) / 0.79)) ** 0.6 if t < 0.75 else 0.0
    ax, ay = np.abs(X - C), np.abs(Y - C)
    if t > 0.08:
        age = (t - 0.08) / 0.92
        halo = ring(X, Y, C, C, 8 + 21 * ease_out(age), 2.4 * (1 - age) + 0.8)
        img[halo & ((age < 0.45) | dashes(X, Y, C, C, 12, 1.3 - age * 1.2))] = fade(age, (L, M, M, D, K))
    diag = np.minimum(np.abs((X - C) - (Y - C)), np.abs((X - C) + (Y - C))) / 1.414
    far = np.hypot(X - C, Y - C)
    img[(diag < 2.2) & (far < 17 * bell)] = M
    img[(diag < 1.0) & (far < 15 * bell)] = L
    for mask_far, width, color in ((30, 3.4, M), (29, 2.0, L), (27, 0.9, W)):
        img[((ay < width * bell) & (ax < mask_far * bell)) | ((ax < width * bell) & (ay < mask_far * bell))] = color
    img[disc(X, Y, C, C, 12 * bell)] = M
    img[disc(X, Y, C, C, 9.5 * bell)] = L
    img[disc(X, Y, C, C, 7 * bell)] = W
    for i in range(6):
        start = 0.3 + 0.07 * i
        if not start < t < start + 0.42:
            continue
        age = (t - start) / 0.42
        a = TAU * i / 6 + 0.5
        x, y = C + math.cos(a) * (20 + 5 * hash01(73, i)), C + math.sin(a) * (20 + 5 * hash01(73, i))
        if age < 0.3:
            img[disc(X, Y, x, y, 1.3)] = W
        elif age < 0.7:
            plus(img, X, Y, x, y, 2.6, W if age < 0.5 else L)
        else:
            img[ring(X, Y, x, y, 3.0, 1.3)] = M
    return clean(img, 2)


def blood_impact(t, X, Y):
    """A splatter: a spiked blot slaps open with a wet highlight, throws drops on threads, then runs: drips
    crawl down from its lower edge while the blot itself tears away."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    tear = frame_of("vapor", t, 10)
    cx, cy = C, 27.0
    a = (angle_of(X, Y, cx, cy) / TAU) % 1.0
    lobe = a * 13
    low, high = np.floor(lobe), np.floor(lobe) + 1
    spike = np.vectorize(lambda v: hash01(74, int(v) % 13))
    mix = lobe - low
    mix = mix * mix * (3 - 2 * mix)
    edge = (spike(low) * (1 - mix) + spike(high) * mix) ** 2
    r = np.hypot(X - cx, Y - cy)
    size = 15 * ease_out(t / 0.18, 3)
    gone = max(0.0, (t - 0.45) / 0.5)
    blot = (r < size * (0.55 + 0.75 * edge)) & (tear > gone * 1.25 - (Y - cy) * 0.012)
    img[blot] = M
    img[blot & ((X - cx) + (Y - cy) > size * 0.35)] = D
    img[blot & (r > size * (0.55 + 0.75 * edge) - 1.4) & (Y > cy)] = K
    wet = blot & (np.hypot(X - cx + size * 0.28, Y - cy + size * 0.3) < size * 0.3) & (t < 0.6)
    img[wet] = L
    img[wet & (np.hypot(X - cx + size * 0.34, Y - cy + size * 0.36) < size * 0.12)] = W
    for i in range(5):
        if t < 0.22:
            continue
        age = min(1.0, (t - 0.22) / 0.7)
        x = cx - 10 + i * 5 + (hash01(75, i) - 0.5) * 2
        top = cy + 5 + 3 * hash01(76, i)
        bottom = top + (10 + 14 * hash01(77, i)) * ease_out(age, 1.5)
        start = top + (bottom - top) * max(0.0, (age - 0.55) / 0.45) * 0.9
        img[(np.abs(X - x) < 1.0) & (Y > start) & (Y < bottom)] = M if i % 2 else D
        if age < 0.97:
            img[disc(X, Y, x, bottom, 1.9 * (1 - age * 0.4))] = M
            img[disc(X, Y, x - 0.4, bottom - 0.5, 0.75)] = L
    for i in range(10):
        age = min(1.0, t / 0.8)
        x, y, way = fling(78, i, 10, age, 27, gravity=14, center=(cx, cy))
        drop = (1.5 + 1.5 * hash01(79, i)) * (1 - age) ** 0.5
        if drop < 0.7:
            continue
        if age < 0.45:
            img[seg(X, Y, x, y, cx + math.cos(way) * size * 0.7, cy + math.sin(way) * size * 0.7) < 0.65] = D
        img[disc(X, Y, x, y, drop)] = M
        img[seg(X, Y, x, y, x - math.cos(way) * drop * 2.2, y - math.sin(way) * drop * 2.2) < 0.75] = M
        img[disc(X, Y, x - 0.4, y - 0.5, drop * 0.45)] = L
    return clean(img, 2)


def time_impact(t, X, Y):
    """A dial strikes: tick rings run out, and a hand races a turn and a half round the center dragging a
    stepped wedge of where it has just been."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    for start, reach, gaps, width, steps in ((0.0, 29, 12, 3.2, (W, L, M, D)), (0.12, 21, 4, 2.6, (L, M, D, D)),
                                             (0.26, 13, 12, 2.0, (M, M, D, K))):
        if t < start:
            continue
        age = (t - start) / (1 - start)
        mask = ring(X, Y, C, C, reach * ease_out(age, 2.2), max(1.2, width * (1 - age)))
        img[mask & dashes(X, Y, C, C, gaps, 1.0 - 0.75 * age, 0.03)] = fade(age, steps)
    if t < 0.74:
        age = t / 0.74
        angle = -TAU / 4 + age * TAU * 1.5
        length = 21 * (1 - age) + 4
        sweep = ((angle - angle_of(X, Y, C, C)) % TAU) / TAU
        wedge = (np.hypot(X - C, Y - C) < length) & (sweep < 0.2)
        img[wedge] = D
        img[wedge & (sweep < 0.11)] = M
        img[wedge & (sweep < 0.045)] = L
        img[seg(X, Y, C, C, C + math.cos(angle) * length, C + math.sin(angle) * length) < 1.3] = W
        slow = -TAU / 4 + age * TAU * 0.25 + 2.0
        img[seg(X, Y, C, C, C + math.cos(slow) * length * 0.55, C + math.sin(slow) * length * 0.55) < 1.3] = L
        img[disc(X, Y, C, C, 2.6)] = W
    return clean(img, 2)


def gravity_impact(t, X, Y):
    """A slam: a weight drives down into the ground, which dents in rings and cracks; pebbles are pulled up
    off it, hang, and drop back."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    cx, cy, squash = C, 47.0, 0.34
    hit = 0.2
    if t >= hit:
        age = (t - hit) / (1 - hit)
        rim = 9 + 16 * ease_out(age / 0.5)
        gone = max(0.0, (age - 0.6) / 0.4)
        keep = dashes(X, Y, cx, cy, 11, 1.0 - gone * 0.95, 0.02)
        for i in range(7):
            a = TAU * (i + hash01(80, i) * 0.6) / 7
            out = rim + (5 + 5 * hash01(81, i)) * min(1.0, age * 3)
            crack = path(X, Y, [(cx + math.cos(a) * rim * 0.8, cy + math.sin(a) * rim * 0.8 * squash),
                                (cx + math.cos(a + 0.12) * (rim + out) * 0.5, cy + math.sin(a + 0.12) * (rim + out) * 0.5 * squash),
                                (cx + math.cos(a) * out, cy + math.sin(a) * out * squash)])
            img[(crack < 0.8) & (gone < 0.6)] = K
        dent = disc(X, Y, cx, cy, rim, squash) & keep
        img[dent] = D
        img[disc(X, Y, cx, cy + 1, rim * 0.82, squash) & keep] = K
        img[disc(X, Y, cx, cy + 1.5, rim * 0.5, squash) & keep] = INK
        lip = ring(X, Y, cx, cy, rim, 2.0, squash) & keep
        img[lip] = M
        img[lip & (Y < cy)] = L
        img[lip & (Y < cy - rim * squash * 0.7)] = W
        if age < 0.5:
            wave = ring(X, Y, cx, cy, rim + 4 + 22 * age, 2.4 * (1 - age * 2) + 0.8, squash)
            img[wave & dashes(X, Y, cx, cy, 9, 1.0 - age, 0.05)] = L
        for i in range(9):
            x = cx + (i - 4) * 5.2 + (hash01(82, i) - 0.5) * 3
            top = 10 + 16 * hash01(83, i)
            if age < 0.5:
                height = top * ease_out(age / 0.5)
            elif age < 0.72:
                height = top + math.sin((age - 0.5) * 28 + i) * 0.8
            else:
                height = top * (1 - ((age - 0.72) / 0.24) ** 2)
            if height < 1.0:
                continue
            y = cy - 3 - height + abs(i - 4) * 0.8
            size = 1.6 + 1.5 * hash01(84, i)
            stone = poly(X, Y, rot([(-1, -0.4), (-0.2, -1), (0.9, -0.5), (0.8, 0.7), (-0.6, 0.9)], x, y, i * 1.3 + age * 2, size))
            img[stone] = X1
            img[stone & ((X - x) + (Y - y) > 0.4)] = X2
            img[stone & ((X - x) + (Y - y) < -size * 0.7)] = W
    drop = min(1.0, t / hit)
    if t < hit + 0.22:
        y = 6 + (cy - 8) * drop ** 2
        fadeout = t >= hit
        head = poly(X, Y, [(cx - 9, y - 11), (cx + 9, y - 11), (cx, y)])
        img[head & ((not fadeout) | dashes(X, Y, cx, y - 6, 6, 0.5))] = W if not fadeout else L
        img[head & (X > cx + 1.5) & (not fadeout)] = L
        trail = (np.abs(X - cx) < 4) & (Y < y - 10.5) & (Y > y - 12 - 22 * drop * (0 if fadeout else 1))
        img[trail] = M
        img[trail & (np.abs(X - cx) < 1.4)] = L
        for side in (-1, 1):
            img[(np.abs(X - cx - side * 8) < 0.8) & (Y < y - 14) & (Y > y - 14 - 12 * drop) & (not fadeout)] = D
    return clean(img, 2)


def mirror_impact(t, X, Y):
    """The pane breaks: a star of cracks, then cut panes of glass spin away, flashing white each time one
    turns its face to the eye and thinning to a line as it turns edge on."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    if t < 0.28:
        for i in range(7):
            a = TAU * (i + hash01(85, i) * 0.7) / 7
            reach = 7 + 22 * t / 0.28
            bend = (C + math.cos(a + 0.2) * reach * 0.55, C + math.sin(a + 0.2) * reach * 0.55)
            crack = path(X, Y, [(C, C), bend, (C + math.cos(a) * reach, C + math.sin(a) * reach)])
            img[crack < 0.8] = W if t < 0.18 else L
    for i in range(9):
        age = min(1.0, t / 0.92)
        x, y, a = fling(86, i, 9, age, 27, gravity=9)
        size = (4.2 + 2.6 * hash01(87, i)) * (1 - age) ** 0.45
        if size < 1.2:
            continue
        spin = age * (7 + 5 * hash01(88, i)) + hash01(89, i) * TAU
        face = abs(math.cos(spin))
        turn = a + age * 2.0 * (1 if i % 2 else -1)
        shape = [(-1, -1.2), (0.5, -1.2), (1, -0.6), (1, 1.2), (-1, 1.2)]
        pane = poly(X, Y, rot(shape, x, y, turn, size, max(0.16, face)))
        local = (X - x) * math.cos(turn + 0.8) + (Y - y) * math.sin(turn + 0.8)
        if face < 0.3:
            img[pane] = D
            continue
        img[pane] = M
        img[pane & (local > size * 0.25)] = X1
        img[pane & (local < -size * 0.45)] = L
        if face > 0.82:
            img[pane & (np.abs(local) < size * 0.3)] = W
        img[pane & (np.abs(local - size * 0.62) < 0.6)] = D
    return clean(img, 2)


def hunger_impact(t, X, Y):
    """The bite: two ragged jaws close on the hit, strike with a white line and a spray of shreds, then hold
    and wear away."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    close = min(1.0, t / 0.28)
    hold = max(0.0, (t - 0.28) / 0.72)
    gap = 1.0 + 19 * (1 - close) ** 2
    half = 25.0 - hold * 6
    side = np.abs(X - C) / half
    column = np.floor(X / 3).astype(np.int64)
    worn = dashes(X, Y, C, C, 14, 1.25 - hold * 1.2, 0.02) if hold > 0.25 else np.ones(X.shape, bool)
    if close < 1:
        throat = (side < 0.9) & (np.abs(Y - C) < gap)
        img[throat] = INK
        img[disc(X, Y, C, C, min(half - 8, gap * 1.2), 0.5) & throat] = X2
    for jaw in (-1, 1):
        gum = C + jaw * gap
        rag = np.vectorize(lambda c: hash01(90, c, jaw))(column)
        depth = (8.5 + 5.5 * rag - side ** 3 * 6) * (1 - hold * 0.5)
        into = (Y - gum) * jaw
        flesh = (side < 1) & (into >= 0) & (into < depth) & worn
        img[flesh] = fade(hold, (M, M, D, D, K))
        img[flesh & (into > depth - 2.4)] = fade(hold, (D, D, K, K, K))
        img[flesh & (into < 2.0)] = fade(hold, (D, D, K, K, K))
        if jaw < 0:
            img[flesh & (into > 2) & (into < depth - 2.4) & (X < C - 2) & (rag > 0.4)] = fade(hold, (L, M, M, D, K))
    for jaw in (-1, 1):
        gum = C + jaw * gap
        for i in range(7):
            x = C - 21 + i * 7 + (3.5 if jaw > 0 else 0)
            if abs(x - C) > half - 3:
                continue
            long = (9.5 if i in (1, 5) else 7.5) * (1 - hold * 0.55)
            tooth = poly(X, Y, [(x - 3.1, gum), (x + 3.1, gum), (x, gum - jaw * long)]) & worn
            img[tooth] = fade(hold, (X1, X1, L, M, D))
            img[tooth & (X > x + 0.6)] = fade(hold, (W, L, M, D, D))
    if 0.26 <= t < 0.46:
        img[(np.abs(Y - C) < 1.6) & (np.abs(X - C) < 29)] = X1
        for i in range(8):
            x, y, a = fling(91, i, 8, (t - 0.26) / 0.2, 14, spread=1.0, aim=0 if i % 2 else math.pi,
                            center=(C + (22 if i % 2 else -22), C))
            img[np.abs(X - x) + np.abs(Y - y) <= 2.2] = L
    return clean(img, 2)


def echo_impact(t, X, Y):
    """A struck note: the center pings twice, and each ping sends out a ring followed by its own fainter
    echo, cut into arcs that turn against each other as they thin."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    for k, start in enumerate((0.0, 0.2, 0.4)):
        if t < start:
            continue
        age = (t - start) / (1 - start)
        r = 30 * ease_out(age, 1.8)
        turn = (age * 0.25 + k * 0.13) * (1 if k % 2 else -1)
        arcs = dashes(X, Y, C, C, 4 + k, 1.05 - 0.7 * age, turn)
        img[ring(X, Y, C, C, r - 4.5, 1.6) & arcs & (r > 7)] = fade(age, (M, D, D, K))
        img[ring(X, Y, C, C, r, max(1.4, 3.6 * (1 - age))) & arcs] = fade(age, ((W, L, M, D), (L, L, M, D), (L, M, D, D))[k])
    for start in (0.0, 0.2):
        if start <= t < start + 0.22:
            age = (t - start) / 0.22
            size = 7.5 * (1 - age) + 1.5
            img[np.abs(X - C) + np.abs(Y - C) <= size] = L
            img[np.abs(X - C) + np.abs(Y - C) <= size * 0.6] = W
    return clean(img, 2)


def metal_impact(t, X, Y):
    """Shards fan up and out, turning lit face and dark face, and fall; the strike rings: two thin circles
    snap out and bracket arcs shiver to either side, with a few hot sparks."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    cx, cy = C, 38.0
    for k, start in enumerate((0.0, 0.08)):
        if start <= t < 0.5:
            age = (t - start) / (0.5 - start)
            img[ring(X, Y, cx, cy, 5 + 23 * ease_out(age), 1.5)] = fade(age, (W, L, M, D)) if k == 0 else fade(age, (L, M, D, D))
    for k in range(3):
        start = 0.14 + k * 0.1
        if start <= t < start + 0.34:
            age = (t - start) / 0.34
            arc = ring(X, Y, cx, cy, 15 + k * 5.5, 1.5) & (np.abs(Y - cy) < 7 + k * 2)
            img[arc] = fade(age, (W, L, M, D))
    for i in range(7):
        age = min(1.0, t / 0.6)
        x, y, a = fling(92, i, 7, age, 26, spread=2.6, aim=-TAU / 4, center=(cx, cy))
        if age > 0.95:
            continue
        img[seg(X, Y, x, y, x - math.cos(a) * 4 * (1 - age), y - math.sin(a) * 4 * (1 - age)) < 0.8] = X1 if age < 0.5 else X2
    for i in range(9):
        age = min(1.0, t / 0.92)
        x, y, a = fling(93, i, 9, age, 30, gravity=16, spread=3.9, aim=-TAU / 4, center=(cx, cy))
        size = (3.0 + 1.6 * hash01(94, i)) * (1 - age) ** 0.35
        if size < 1.0:
            continue
        turn = a + age * (5 + 5 * hash01(95, i)) * (1 if i % 2 else -1)
        lit = math.sin(turn * 2 + i) > 0
        blade = rot([(-3.4, 0), (-0.5, -0.9), (3.8, 0), (-0.5, 0.9)], x, y, turn, size)
        img[poly(X, Y, blade)] = M
        img[poly(X, Y, [blade[0], blade[1], blade[2]])] = W if lit else L
        img[poly(X, Y, [blade[0], blade[3], blade[2]])] = D if lit else K
        img[seg(X, Y, *blade[0], *blade[2]) < 0.5] = K
    if t < 0.12:
        plus(img, X, Y, cx, cy, 7 - t * 30, W)
    return clean(img, 2)


def soul_impact(t, X, Y):
    """The spirit comes apart: its face lifts and thins inside a ring of its own light that opens to the frame's
    edge, and five wisps wind up and away from it on their own curling tails until each is a sparkle that opens into
    a ring. Drawn big and outlined dark, so it still reads at a distance."""
    img = blank(SIZE)
    if t >= 0.999:
        return img
    if 0.06 < t < 0.62:
        age = (t - 0.06) / 0.56
        r = 8 + 21 * ease_out(age, 1.6)
        img[ring(X, Y, C, C, r + 1.6, 1.2)] = D
        img[ring(X, Y, C, C, r, 2.6 * (1 - age) + 0.9)] = M if age > 0.5 else L
    if t < 0.42:
        age = t / 0.42
        y = C - age * 9
        size = 15 * (1 - age * 0.55)
        img[disc(X, Y, C, y, size + 1.4, 1 + age * 0.5)] = D
        img[disc(X, Y, C, y, size, 1 + age * 0.5)] = M
        img[disc(X, Y, C, y, size - 1.6, 1 + age * 0.5)] = L if age < 0.6 else M
        img[disc(X, Y, C - 2, y - 2, size * 0.45)] = W if age < 0.4 else L
        for ex in (-3.4, 3.2):
            img[(np.abs(X - C - ex) < 1.5) & (np.abs(Y - y - 0.5) < 2.2 + age * 2)] = INK
    for i in range(5):
        start = 0.08 + 0.05 * i
        if t < start:
            continue
        age = (t - start) / (1 - start)
        way = -TAU / 4 + (i - 2) * 0.62
        trail = []
        for j in range(9):
            u = max(0.0, age - j * 0.035)
            far = 30 * ease_out(u, 1.7)
            sway = math.sin(u * 7 + i * 1.9) * 5 * u
            trail.append((C + math.cos(way) * far - math.sin(way) * sway, C + math.sin(way) * far + math.cos(way) * sway - 4 * u))
        if age > 0.9:
            img[ring(X, Y, trail[0][0], trail[0][1], 2.5 + 3 * (age - 0.9) / 0.1, 0.9)] = L
            continue
        if age > 0.78:
            plus(img, X, Y, trail[0][0], trail[0][1], 3.0, L)
            continue
        tail = path(X, Y, trail)
        img[tail < 2.6 * (1 - age) + 1.0] = D
        img[tail < 2.0 * (1 - age) + 0.7] = M
        img[path(X, Y, trail[:4]) < 1.3 * (1 - age) + 0.6] = L
        head = 4.8 * (1 - age) + 1.8
        img[disc(X, Y, *trail[0], head + 1.1)] = D
        img[disc(X, Y, *trail[0], head)] = L
        img[disc(X, Y, trail[0][0] - 0.5, trail[0][1] - 0.5, head * 0.55)] = W
    return clean(img, 2)


IMPACTS = {"fire": fire_impact, "frost": frost_impact, "water": water_impact, "earth": earth_impact,
           "air": air_impact, "growth": growth_impact, "storm": storm_impact, "void": void_impact,
           "light": light_impact, "blood": blood_impact, "time": time_impact, "gravity": gravity_impact,
           "mirror": mirror_impact, "hunger": hunger_impact, "echo": echo_impact, "metal": metal_impact,
           "soul": soul_impact}
PER_FRAME = {storm_impact}  # struck anew as it plays: these also take the frame number
FRAMES = {"fire": 14, "water": 14, "earth": 14, "growth": 14, "gravity": 16, "blood": 14, "soul": 14}
