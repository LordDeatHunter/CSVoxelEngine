"""Deterministic generator of the spell effect strips of the magic system.

Writes OpenGLTest/assets/textures/arcana/fx/<name>.png and <name>.json:
  <aspect>_body.png    the flying or held body of the aspect's form, a loop (17)
  <aspect>_impact.png  its hit, a one-shot whose last frame is empty (17)
  gas.png              the alembic gas: a seamless tile that rolls slowly, in grays (the game tints it)
  scan.png             the research scan: ink lines that draw themselves in and fade, a one-shot
  tip_glow.png         the staff tip glow, a loop in grays (the game tints it)

A strip is equal square frames side by side. The JSON beside it is what a reader needs:
  {"frameSize": 32, "frames": 8, "secondsPerFrame": 0.08, "loop": true, "blend": "additive"}

Every frame is drawn as shapes on the texel grid in the aspect's five swatches (arcana_art_common.ramp) plus ink:
hard alpha, no blending, lone texels removed. Motion that must close is driven by a phase t in [0, 1) through
periodic noise and whole turns, so frame N would equal frame 0. No randomness: all variation is an integer hash.

Run from the repo root:
    python -I tools/generate-arcana-fx.py           (writes every strip and JSON)
    python -I tools/generate-arcana-fx.py --check   (exit 1 if any file differs)
"""
import json
import math
import os
import sys

import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import arcana_art_common as art  # noqa: E402

OUT_DIR = os.path.join(art.TEXTURES, "arcana", "fx")
K, D, M, L, W, INK = 1, 2, 3, 4, 5, 6  # palette indices; 0 is empty
TAU = math.tau


# ---- helpers --------------------------------------------------------------------------------------------------

def grid(n):
    y, x = np.mgrid[0:n, 0:n]
    return x + 0.5, y + 0.5


def hash01(*keys):
    """An integer hash of the keys as a float in [0, 1)."""
    h = 2166136261
    for key in keys:
        h = ((h ^ (int(key) & 0xFFFFFFFF)) * 16777619) & 0xFFFFFFFF
        h ^= h >> 15
        h = (h * 2246822519) & 0xFFFFFFFF
        h ^= h >> 13
    return h / 4294967296.0


def _lattice(ix, iy, seed):
    h = (ix.astype(np.uint64) * np.uint64(374761393) + iy.astype(np.uint64) * np.uint64(668265263)
         + np.uint64(seed * 2246822519 + 3266489917)) & np.uint64(0xFFFFFFFF)
    h = ((h ^ (h >> np.uint64(13))) * np.uint64(1274126177)) & np.uint64(0xFFFFFFFF)
    h ^= h >> np.uint64(16)
    return h.astype(np.float64) / 4294967296.0


def pnoise(x, y, px, py, seed):
    """Value noise in lattice units, periodic every px cells in x and py cells in y."""
    x0, y0 = np.floor(x), np.floor(y)
    fx, fy = x - x0, y - y0
    fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
    ix0, iy0 = np.mod(x0, px).astype(np.int64), np.mod(y0, py).astype(np.int64)
    ix1, iy1 = np.mod(ix0 + 1, px), np.mod(iy0 + 1, py)
    top = _lattice(ix0, iy0, seed) * (1 - fx) + _lattice(ix1, iy0, seed) * fx
    bottom = _lattice(ix0, iy1, seed) * (1 - fx) + _lattice(ix1, iy1, seed) * fx
    return top * (1 - fy) + bottom * fy


def seg(X, Y, x0, y0, x1, y1):
    """Distance of every texel to a segment."""
    dx, dy = x1 - x0, y1 - y0
    length2 = dx * dx + dy * dy or 1e-9
    u = np.clip(((X - x0) * dx + (Y - y0) * dy) / length2, 0, 1)
    return np.hypot(X - (x0 + u * dx), Y - (y0 + u * dy))


def poly(X, Y, points):
    """Mask of a convex polygon given in either winding."""
    inside_a = np.ones(X.shape, bool)
    inside_b = np.ones(X.shape, bool)
    count = len(points)
    for i in range(count):
        x0, y0 = points[i]
        x1, y1 = points[(i + 1) % count]
        cross = (x1 - x0) * (Y - y0) - (y1 - y0) * (X - x0)
        inside_a &= cross >= 0
        inside_b &= cross <= 0
    return inside_a | inside_b


def rot(points, cx, cy, angle, scale=1.0):
    c, s = math.cos(angle), math.sin(angle)
    return [(cx + (x * c - y * s) * scale, cy + (x * s + y * c) * scale) for x, y in points]


def disc(X, Y, cx, cy, r):
    return (X - cx) ** 2 + (Y - cy) ** 2 <= r * r


def ring(X, Y, cx, cy, r, width, squash=1.0):
    d = np.hypot(X - cx, (Y - cy) / squash)
    return np.abs(d - r) <= width / 2


def angle_of(X, Y, cx, cy):
    return np.arctan2(Y - cy, X - cx)


def dashes(X, Y, cx, cy, count, fill, turn=0.0):
    """Angular mask: count dashes around the center, each covering fill (0..1) of its sector."""
    a = (angle_of(X, Y, cx, cy) / TAU + turn) % 1.0
    return (a * count) % 1.0 < fill


def clean(img):
    """Removes texels with no painted neighbor (8-connected), so no frame holds a lone speck."""
    solid = np.pad(img > 0, 1)
    neighbors = sum(np.roll(np.roll(solid, dy, 0), dx, 1) for dy in (-1, 0, 1) for dx in (-1, 0, 1)
                    if dx or dy)[1:-1, 1:-1]
    out = img.copy()
    out[(img > 0) & (neighbors == 0)] = 0
    return out


def blank(n):
    return np.zeros((n, n), np.int64)


def fade(age, steps=(W, L, M, D)):
    """A swatch that steps down as age goes 0 -> 1."""
    return steps[min(len(steps) - 1, int(age * len(steps)))]


def burst(img, X, Y, t, seed, count, reach, size, shape="dot", gravity=0.0, steps=(W, L, M, D), spread=TAU,
          aim=0.0, spin=0.0, center=None, lift=0.0, start=0.0):
    """Flings count particles from the center: each eases out to its reach, shrinks and steps down its swatch."""
    n = img.shape[0]
    cx, cy = center or (n / 2, n / 2)
    if t < start:
        return
    age = (t - start) / (1 - start)
    for i in range(count):
        a = aim + (hash01(seed, i, 1) - 0.5) * spread if spread < TAU else TAU * (i + hash01(seed, i, 1) * 0.8) / count
        far = reach * (0.55 + 0.45 * hash01(seed, i, 2))
        travel = far * (1 - (1 - age) ** 2)
        x = cx + math.cos(a) * travel
        y = cy + math.sin(a) * travel + gravity * age * age - lift * age
        s = size * (0.6 + 0.4 * hash01(seed, i, 3)) * (1 - age) ** 0.8
        if s < 0.45:
            continue
        color = fade(age * 0.999, steps)
        if shape == "dot":
            img[np.maximum(np.abs(X - x), np.abs(Y - y)) <= s] = color
        elif shape == "diamond":
            img[np.abs(X - x) + np.abs(Y - y) <= s * 1.4] = color
        elif shape == "shard":
            turn = a + spin * age * (1 if i % 2 else -1) + hash01(seed, i, 4) * TAU
            img[poly(X, Y, rot([(-s * 1.8, 0), (0, -s * 0.7), (s * 2.2, 0), (0, s * 0.7)], x, y, turn))] = color
        elif shape == "streak":
            tail = max(1.5, s * 2.5)
            img[seg(X, Y, x, y, x - math.cos(a) * tail, y - math.sin(a) * tail) <= 0.75] = color
        elif shape == "drop":
            img[disc(X, Y, x, y, s)] = color
            img[seg(X, Y, x, y, x - math.cos(a) * s * 2, y - math.sin(a) * s * 2 - gravity * 0.1) <= 0.6] = color
        elif shape == "leaf":
            turn = a + spin * age + hash01(seed, i, 4) * TAU
            img[poly(X, Y, rot([(-s * 1.6, 0), (0, -s * 0.9), (s * 1.6, 0), (0, s * 0.9)], x, y, turn))] = color
            img[seg(X, Y, *rot([(-s * 1.6, 0)], x, y, turn)[0], *rot([(s * 1.6, 0)], x, y, turn)[0]) <= 0.5] = \
                steps[min(len(steps) - 1, steps.index(color) + 1)]


def shock(img, X, Y, t, reach, color_steps=(W, L, M, D), width=3.0, squash=1.0, gaps=0, start=0.0, center=None):
    """A ring that runs out to its reach, thins, steps down its swatch and breaks into dashes before it is gone."""
    n = img.shape[0]
    cx, cy = center or (n / 2, n / 2)
    if t < start or t >= 0.999:
        return
    age = (t - start) / (1 - start)
    r = reach * (1 - (1 - age) ** 2.2)
    mask = ring(X, Y, cx, cy, r, max(1.0, width * (1 - age)), squash)
    if gaps:
        mask &= dashes(X, Y, cx, cy, gaps, 1.0 - 0.75 * age, 0.03)
    elif age > 0.5:  # a whole ring never just blinks out: it breaks up first
        mask &= dashes(X, Y, cx, cy, 9, 1.0 - 1.5 * (age - 0.5), 0.03)
    img[mask] = fade(age * 0.999, color_steps)


# ---- bodies (loops, 32x32) --------------------------------------------------------------------------------------

def fire_body(t, X, Y):
    img = blank(32)
    up = (29 - Y) / 26.0
    n1 = pnoise(X / 5, Y / 5 + t * 4, 8, 4, 1)
    n2 = pnoise(X / 9, Y / 9 + t * 2, 4, 2, 2)
    width = 9.5 * np.clip(1 - up, 0, 1) ** 0.55 + 0.5
    sway = (n2 - 0.5) * 9 * np.clip(up, 0, 1)
    v = 1 - np.abs(X - 16 - sway) / width - np.clip(up, 0, 1) * 0.25 + (n1 - 0.5) * 0.95 * np.clip(up + 0.15, 0, 1)
    v[(up < -0.04) | (up > 1)] = -1
    v -= np.clip(-up * 14, 0, 1) * 0.6
    for level, color in ((0.06, D), (0.24, M), (0.5, L), (0.74, W)):
        img[v > level] = color
    return img


def frost_body(t, X, Y):
    img = blank(32)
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
    img = blank(32)
    top = 10.5 + (pnoise(X / 4 - t * 8, Y * 0 + 0.5, 8, 1, 3) - 0.5) * 5
    bottom = 22.5 + (pnoise(X / 4 - t * 8, Y * 0 + 0.5, 8, 1, 4) - 0.5) * 5
    body = (Y >= top) & (Y <= bottom)
    img[body] = M
    img[body & (Y > bottom - 2.2)] = D
    img[body & (Y < top + 1.6)] = W
    streak = pnoise(X / 6 - t * 16 / 3, Y / 2.2, 16, 16, 5)
    img[body & (streak > 0.66) & (Y > top + 2) & (Y < bottom - 2)] = L
    img[body & (streak < 0.2) & (Y > top + 3) & (Y < bottom - 2)] = D
    spray = pnoise(X / 3 - t * 16, Y / 3, 16, 16, 6)
    img[(~body) & (spray > 0.8) & ((np.abs(Y - top) < 3) | (np.abs(Y - bottom) < 2))] = L
    return img


def earth_body(t, X, Y):
    img = blank(32)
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
    img = blank(32)
    for i, (y0, amp, length, lead) in enumerate(((8, 2.0, 0.7, 0.0), (16, 2.6, 0.85, 0.45), (24, 2.0, 0.6, 0.2))):
        path = y0 + amp * np.sin((X / 32 + i * 0.3) * TAU)
        phase = (X / 32 - t - lead) % 1.0  # 0 at the tail of the streak, length at its head
        on = phase < length
        thick = np.where(phase > length * 0.4, 1.7, 0.9)
        band = (np.abs(Y - path) < thick) & on
        img[band] = L
        img[band & (Y > path + 0.4)] = D
        img[(np.abs(Y - path + 0.6) < 0.6) & on & (phase > length * 0.55)] = W
    return img


def growth_body(t, X, Y):
    img = blank(32)
    path = 16 + 5.5 * np.sin(X / 32 * TAU)
    img[np.abs(Y - path) < 2.0] = D
    img[np.abs(Y - path + 0.6) < 0.8] = M
    for i, x in enumerate((4, 12, 20, 28)):
        y = 16 + 5.5 * math.sin(x / 32 * TAU)
        side = -1 if i % 2 == 0 else 1
        sway = 0.35 * math.sin(t * TAU + i * 1.7)
        angle = side * (1.15 + sway)
        tip = rot([(7.5, 0)], x, y, angle)[0]
        leaf = rot([(0, 0), (3.6, -2.6), (7.5, 0), (3.6, 2.6)], x, y, angle)
        img[poly(X, Y, leaf)] = M
        img[poly(X, Y, rot([(0, 0), (3.6, -2.6), (7.5, 0)], x, y, angle)) if side < 0
            else poly(X, Y, rot([(0, 0), (3.6, 2.6), (7.5, 0)], x, y, angle))] = L
        img[seg(X, Y, x, y, tip[0], tip[1]) < 0.55] = D
        bud = rot([(5.2, -1.2 * side)], x, y, angle)[0]
        img[disc(X, Y, bud[0], bud[1], 1.0)] = W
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
    img = blank(32)
    points = bolt_points(frame, 21, 0, 16, 32, 16, 6, 8.5)
    near = np.full(X.shape, 99.0)
    for a, b in zip(points, points[1:]):
        near = np.minimum(near, seg(X, Y, *a, *b))
    fork_from = points[2 + frame % 3]
    fork_to = (fork_from[0] + 6 + hash01(22, frame) * 3, fork_from[1] + (9 if hash01(23, frame) > 0.5 else -9))
    fork = seg(X, Y, *fork_from, *fork_to)
    img[near < 2.3] = D
    img[fork < 1.2] = D
    img[near < 1.5] = M
    img[fork < 0.6] = L
    img[near < 0.75] = W
    return img


def void_body(t, X, Y):
    img = blank(32)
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
    img = blank(32)
    edge = (pnoise(X / 4 - t * 8, Y * 0 + 0.5, 8, 1, 31) - 0.5) * 3.2
    off = np.abs(Y - 16)
    img[off < 7.2 + edge] = M
    img[off < 5.0 + edge * 0.5] = L
    img[off < 2.6] = W
    return img


def blood_body(t, X, Y):
    img = blank(32)
    img[poly(X, Y, [(31, 14), (17, 8.5), (2, 12.5), (2, 15.5), (17, 19.5)])] = M
    img[poly(X, Y, [(31, 14), (17, 8.5), (2, 12.5), (9, 14)])] = L
    img[poly(X, Y, [(31, 14), (17, 19.5), (8, 16.5)])] = D
    img[seg(X, Y, 13, 12, 27, 13.6) < 0.8] = W
    for i in range(4):
        phase = (t + i / 4) % 1.0
        x = 20 - i * 4.5 - phase * 5
        y = 20 + phase * 10
        size = 1.9 * (1 - phase) + 0.5
        img[disc(X, Y, x, y, size)] = D if phase > 0.55 else M
        img[seg(X, Y, x, y, x + 1.2, y - size * 2.2) < 0.6] = M if phase < 0.55 else D
    return img


def time_body(t, X, Y):
    img = blank(32)
    cx = cy = 16.0
    img[ring(X, Y, cx, cy, 14, 1.4)] = M
    img[ring(X, Y, cx, cy, 14, 1.4) & dashes(X, Y, cx, cy, 4, 0.5, -t)] = L
    img[ring(X, Y, cx, cy, 10.6, 2.2) & dashes(X, Y, cx, cy, 12, 0.34, 0.5 / 12 + 0.17 / 12)] = D
    angle = t * TAU - TAU / 4
    ghost = angle - 0.55
    img[seg(X, Y, cx, cy, cx + math.cos(ghost) * 8.5, cy + math.sin(ghost) * 8.5) < 0.7] = D
    img[seg(X, Y, cx, cy, cx + math.cos(angle) * 9.5, cy + math.sin(angle) * 9.5) < 1.1] = W
    slow = t * TAU / 12 * 12 / 12 + 2.2
    img[seg(X, Y, cx, cy, cx + math.cos(slow) * 5.5, cy + math.sin(slow) * 5.5) < 1.1] = L
    img[disc(X, Y, cx, cy, 1.8)] = W
    return img


def gravity_body(t, X, Y):
    img = blank(32)
    for i in range(4):
        y = -6 + ((i + t) % 4) * 10.0
        depth = np.clip(y / 30, 0, 1)
        chevron = (np.abs((Y - y) - (7 - np.abs(X - 16)) * 0.75) < 1.5) & (np.abs(X - 16) < 8.5 - depth * 2)
        img[chevron] = (L, W, W, M)[min(3, int(depth * 4))] if y < 22 else D
    img[(Y > 27)] = 0
    img[ring(X, Y, 16, 28, 11.5 + 2 * math.sin(t * TAU), 3.6, 0.3)] = M
    img[ring(X, Y, 16, 28, 5.5 + 2 * math.sin(t * TAU), 3.2, 0.3)] = L
    return img


def mirror_body(t, X, Y):
    img = blank(32)
    frame = poly(X, Y, [(9, 1), (23, 1), (27, 5), (27, 27), (23, 31), (9, 31), (5, 27), (5, 5)])
    glass = poly(X, Y, [(10, 3), (22, 3), (25, 6), (25, 26), (22, 29), (10, 29), (7, 26), (7, 6)])
    img[frame] = D
    img[frame & (X + Y > 34)] = K
    img[glass] = M
    img[glass & (X + Y < 26)] = L
    sweep = -6 + t * 80
    band = (X + Y) - sweep
    img[glass & (np.abs(band) < 3)] = W
    img[glass & (np.abs(band + 7) < 1.2)] = W
    img[glass & (np.abs(band - 6) < 1.0) & (img == M)] = L
    return img


def hunger_body(t, X, Y):
    img = blank(32)
    cx, cy = 15.0, 16.0
    gape = 0.12 + 0.5 * (0.5 - 0.5 * math.cos(t * TAU)) ** 1.5
    r = np.hypot(X - cx, Y - cy)
    a = angle_of(X, Y, cx, cy)
    head = (r <= 13) & (np.abs(a) > gape)
    img[head] = M
    img[head & (-(X - cx) - (Y - cy) > 7)] = L
    img[head & ((X - cx) + (Y - cy) > 9)] = D
    img[head & (r > 12)] = D
    for jaw in (-1, 1):
        for i in range(4):
            along = 4.5 + i * 2.6
            base_a = jaw * gape
            bx, by = cx + math.cos(base_a) * along, cy + math.sin(base_a) * along
            tip_a = jaw * (gape - 0.3)
            tooth = [(bx - math.cos(base_a) * 1.3, by - math.sin(base_a) * 1.3),
                     (bx + math.cos(base_a) * 1.3, by + math.sin(base_a) * 1.3),
                     (cx + math.cos(tip_a) * along, cy + math.sin(tip_a) * along - jaw * 0.2)]
            if gape > 0.2:
                img[poly(X, Y, tooth)] = W
    img[disc(X, Y, cx - 1, cy - 7.5, 1.6)] = INK
    img[disc(X, Y, cx - 1.6, cy - 8.2, 0.7)] = W
    return img


def echo_body(t, X, Y):
    img = blank(32)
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
    img = blank(32)
    angle = t * TAU
    blade = [(-13, 0), (-2, -3.2), (13, 0), (-2, 3.2)]
    img[poly(X, Y, rot(blade, 16, 16, angle))] = M
    lit = rot([(-13, 0), (-2, -3.2), (13, 0)], 16, 16, angle)
    dark = rot([(-13, 0), (-2, 3.2), (13, 0)], 16, 16, angle)
    upper, lower = (lit, dark) if math.sin(angle + 0.9) > 0 else (dark, lit)
    img[poly(X, Y, upper)] = L
    img[poly(X, Y, lower)] = D
    tip, tail = rot([(13, 0), (-13, 0)], 16, 16, angle)
    img[seg(X, Y, tip[0], tip[1], tail[0], tail[1]) < 0.6] = K
    near_tip = rot([(7, -0.9)], 16, 16, angle)[0]
    img[seg(X, Y, tip[0], tip[1], near_tip[0], near_tip[1]) < 0.7] = W
    return img


def soul_body(t, X, Y):
    img = blank(32)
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


# ---- impacts (one-shots, 48x48, the last frame empty) -----------------------------------------------------------

def flash(img, X, Y, t, radius, until=0.2, color=W, shape="disc"):
    if t >= until:
        return
    r = radius * (0.6 + 0.4 * t / until)
    if shape == "disc":
        img[disc(X, Y, 24, 24, r)] = color
    else:  # a four-point star
        img[(np.abs(X - 24) * np.abs(Y - 24) < r * 1.1) & (np.abs(X - 24) < r * 1.9) & (np.abs(Y - 24) < r * 1.9)] = color


def fire_impact(t, X, Y):
    img = blank(48)
    shock(img, X, Y, t, 20, (L, M, D, D), width=5)
    burst(img, X, Y, t, 51, 9, 20, 4.2, "dot", lift=9, steps=(W, L, M, D))
    burst(img, X, Y, t, 52, 7, 13, 3.0, "diamond", lift=14, steps=(W, L, M, D), start=0.1)
    flash(img, X, Y, t, 9)
    return img


def frost_impact(t, X, Y):
    img = blank(48)
    shock(img, X, Y, t, 19, (W, L, M, D), width=2.5, gaps=10)
    burst(img, X, Y, t, 53, 9, 21, 3.4, "shard", spin=1.5, steps=(W, L, M, D))
    flash(img, X, Y, t, 8, shape="star")
    return img


def water_impact(t, X, Y):
    img = blank(48)
    shock(img, X, Y, t, 20, (W, L, M, D), width=3.5, squash=0.45, center=(24, 30))
    shock(img, X, Y, t, 12, (L, M, D, D), width=2.5, squash=0.45, center=(24, 30), start=0.2)
    burst(img, X, Y, t, 54, 9, 19, 2.4, "drop", gravity=20, steps=(W, L, M, D), spread=2.6, aim=-TAU / 4,
          center=(24, 30))
    return img


def earth_impact(t, X, Y):
    img = blank(48)
    burst(img, X, Y, t, 56, 8, 14, 3.6, "dot", lift=3, steps=(L, M, D, K), start=0.05)
    burst(img, X, Y, t, 55, 8, 20, 3.4, "shard", gravity=22, spin=2.5, steps=(L, M, D, K), spread=3.4,
          aim=-TAU / 4, center=(24, 28))
    flash(img, X, Y, t, 7, until=0.13, color=W)
    return img


def air_impact(t, X, Y):
    img = blank(48)
    shock(img, X, Y, t, 21, (W, L, M, D), width=4.5, gaps=6)
    shock(img, X, Y, t, 13, (L, L, M, D), width=3, gaps=5, start=0.15)
    burst(img, X, Y, t, 57, 6, 20, 2.2, "streak", steps=(W, L, M, D))
    return img


def growth_impact(t, X, Y):
    img = blank(48)
    burst(img, X, Y, t, 58, 7, 20, 4.6, "leaf", gravity=6, spin=3.0, steps=(L, M, M, D))
    burst(img, X, Y, t, 59, 5, 12, 2.0, "diamond", steps=(W, L, M, D), start=0.1)
    flash(img, X, Y, t, 6, until=0.14, color=W, shape="star")
    return img


def storm_impact(t, X, Y, frame=0):
    img = blank(48)
    if t < 0.75:
        age = t / 0.75
        for i in range(6):
            a = TAU * (i + hash01(61, i) * 0.6) / 6
            far = (8 + 14 * (1 - (1 - age) ** 2)) * (0.7 + 0.3 * hash01(62, i))
            near_r = far * (0.15 + 0.55 * age)
            points = bolt_points(frame * 7 + i, 63, 24 + math.cos(a) * near_r, 24 + math.sin(a) * near_r,
                                 24 + math.cos(a) * far, 24 + math.sin(a) * far, 3, 2.6)
            dist = np.full(X.shape, 99.0)
            for p, q in zip(points, points[1:]):
                dist = np.minimum(dist, seg(X, Y, *p, *q))
            if age < 0.6:
                img[dist < 1.5] = M
            img[dist < 0.75] = fade(age * 0.999, (W, W, L, M))
    flash(img, X, Y, t, 7, shape="star")
    return img


def void_impact(t, X, Y):
    img = blank(48)
    if t < 0.999:
        pull = 1 - t
        r = 21 * pull ** 1.6
        img[ring(X, Y, 24, 24, r, 1.5 + 3 * pull)] = fade(t * 0.999, (D, M, L, W))
        if r > 4:
            img[ring(X, Y, 24, 24, r * 0.55, 2) & dashes(X, Y, 24, 24, 5, 0.5, t * 0.6)] = L
        img[disc(X, Y, 24, 24, min(5.5, r * 0.5 + 2.2 * pull))] = INK
        for i in range(8):
            a = TAU * (i + hash01(64, i) * 0.7) / 8 + t * 1.5
            far, near_r = r + 7 * pull, r + 2 * pull
            if pull > 0.25:
                img[seg(X, Y, 24 + math.cos(a) * near_r, 24 + math.sin(a) * near_r,
                        24 + math.cos(a) * far, 24 + math.sin(a) * far) < 0.7] = M
    return img


def light_impact(t, X, Y):
    img = blank(48)
    shock(img, X, Y, t, 19, (W, L, M, D), width=2.5)
    if t < 0.8:
        size = 20 * (1 - t / 0.8) ** 0.7
        star = (np.abs(X - 24) * np.abs(Y - 24) < size * 0.9) & (np.abs(X - 24) < size) & (np.abs(Y - 24) < size)
        img[star] = L if t > 0.4 else W
        img[disc(X, Y, 24, 24, size * 0.3)] = W
    burst(img, X, Y, t, 65, 7, 20, 2.0, "diamond", lift=4, steps=(W, L, M, D), start=0.12)
    return img


def blood_impact(t, X, Y):
    img = blank(48)
    burst(img, X, Y, t, 66, 10, 20, 3.0, "drop", gravity=10, steps=(L, M, D, K))
    burst(img, X, Y, t, 67, 6, 11, 3.6, "dot", gravity=5, steps=(M, M, D, K))
    flash(img, X, Y, t, 7, until=0.16, color=L)
    return img


def time_impact(t, X, Y):
    img = blank(48)
    shock(img, X, Y, t, 21, (W, L, M, D), width=2.2, gaps=12)
    shock(img, X, Y, t, 14, (L, M, D, D), width=2.2, gaps=4, start=0.12)
    if t < 0.7:
        angle = -TAU / 4 + t / 0.7 * TAU * 1.5
        length = 15 * (1 - t / 0.7) + 3
        img[seg(X, Y, 24, 24, 24 + math.cos(angle) * length, 24 + math.sin(angle) * length) < 1.1] = W
        img[seg(X, Y, 24, 24, 24 + math.cos(angle - 0.7) * length * 0.8,
                24 + math.sin(angle - 0.7) * length * 0.8) < 0.7] = M
        img[disc(X, Y, 24, 24, 2)] = W
    return img


def gravity_impact(t, X, Y):
    img = blank(48)
    shock(img, X, Y, t, 22, (W, L, M, D), width=4.5, squash=0.36, center=(24, 34))
    shock(img, X, Y, t, 14, (L, M, D, D), width=3, squash=0.36, center=(24, 34), start=0.18)
    if t < 0.45:
        drop = t / 0.45
        y = 4 + 26 * drop ** 2
        img[poly(X, Y, [(17, y - 9), (31, y - 9), (24, y)])] = W if drop < 0.6 else L
        img[(np.abs(X - 24) < 3) & (Y < y - 8) & (Y > y - 22 * (1 - drop) - 9)] = M
    burst(img, X, Y, t, 68, 7, 16, 2.4, "dot", lift=16, gravity=20, steps=(L, M, D, D), spread=2.8,
          aim=-TAU / 4, center=(24, 34), start=0.3)
    return img


def mirror_impact(t, X, Y):
    img = blank(48)
    burst(img, X, Y, t, 69, 10, 21, 4.2, "shard", spin=2.5, gravity=8, steps=(W, L, M, D))
    burst(img, X, Y, t, 70, 6, 14, 2.0, "diamond", steps=(W, W, L, M), start=0.08)
    if t < 0.3:
        for i in range(5):
            a = TAU * (i + hash01(71, i) * 0.7) / 5
            reach = 6 + 16 * t / 0.3
            img[seg(X, Y, 24, 24, 24 + math.cos(a) * reach, 24 + math.sin(a) * reach) < 0.7] = W
    return img


def hunger_impact(t, X, Y):
    img = blank(48)
    if t < 0.999:
        close = min(1.0, t / 0.3)
        hold = max(0.0, (t - 0.3) / 0.7)
        gap = 15 * (1 - close) ** 2
        color = fade(hold * 0.999, (W, L, M, D))
        gum = fade(hold * 0.999, (M, M, D, D))
        for jaw in (-1, 1):
            y_edge = 24 + jaw * gap
            band = (np.abs(X - 24) < 17 - hold * 5) & ((Y - y_edge) * jaw > 4.5) & ((Y - y_edge) * jaw < 8.5 - hold * 3)
            arch = ((Y - y_edge) * jaw > 4.5 - ((X - 24) / 9) ** 2)
            img[band & arch] = gum
            for i in range(-3, 4):
                x = 24 + i * 4.6 + (2.3 if jaw > 0 else 0)
                if abs(x - 24) > 15 - hold * 6:
                    continue
                size = 5.0 * (1 - hold * 0.7)
                img[poly(X, Y, [(x - 2.1, y_edge + jaw * 5), (x + 2.1, y_edge + jaw * 5),
                                (x, y_edge + jaw * (5 - size))])] = color
        if 0.28 <= t < 0.5:
            img[(np.abs(Y - 24) < 1.2) & (np.abs(X - 24) < 21)] = W
    return clean(img)


def echo_impact(t, X, Y):
    img = blank(48)
    shock(img, X, Y, t, 22, (W, L, M, D), width=3, gaps=14)
    shock(img, X, Y, t, 22, (L, M, D, D), width=2.2, start=0.18)
    shock(img, X, Y, t, 22, (M, D, D, D), width=1.6, start=0.36)
    flash(img, X, Y, t, 4, until=0.2)
    return img


def metal_impact(t, X, Y):
    img = blank(48)
    burst(img, X, Y, t, 72, 8, 21, 3.2, "streak", steps=(W, W, L, M))
    burst(img, X, Y, t, 73, 6, 18, 4.4, "shard", gravity=16, spin=3.0, steps=(L, L, M, D), start=0.05)
    flash(img, X, Y, t, 6, until=0.15, shape="star")
    return img


def soul_impact(t, X, Y):
    img = blank(48)
    shock(img, X, Y, t, 16, (W, L, M, D), width=3, gaps=7)
    burst(img, X, Y, t, 74, 9, 15, 3.0, "diamond", lift=14, steps=(W, L, M, D))
    if t < 0.4:
        size = 7 * (1 - t / 0.4) + 2
        img[disc(X, Y, 24, 24 - t * 10, size)] = L
        img[disc(X, Y, 24, 24 - t * 10, size * 0.6)] = W
    return img


# ---- the tinted grays and the scan ------------------------------------------------------------------------------

def gas(t, X, Y):
    img = blank(32)
    a = pnoise(X / 8 + t * 4, Y / 8, 4, 4, 81)
    b = pnoise(X / 5.3333333 - 0.37, Y / 5.3333333 + t * 6, 6, 6, 82)
    v = a * 0.6 + b * 0.4
    img[:] = 1
    img[v > 0.38] = 2
    img[v > 0.52] = 3
    img[v > 0.66] = 4
    for _ in range(2):  # a wrapped majority pass: no specks, the tile stays seamless
        stack = np.stack([np.roll(np.roll(img, dy, 0), dx, 1) for dy in (-1, 0, 1) for dx in (-1, 0, 1)])
        counts = np.stack([(stack == level).sum(0) for level in (1, 2, 3, 4)])
        keep = np.take_along_axis(counts, (img - 1)[None], 0)[0] >= 3
        img = np.where(keep, img, counts.argmax(0) + 1)
    return img


def tip_glow(t, X, Y):
    img = blank(32)
    pulse = 0.5 - 0.5 * math.cos(t * TAU)
    cx = cy = 16.0
    ax, ay = np.abs(X - cx), np.abs(Y - cy)
    reach = 9 + 5 * pulse
    img[ring(X, Y, cx, cy, 8.5 + 3 * pulse, 1.5) & dashes(X, Y, cx, cy, 8, 0.55, t / 8 + 0.03)] = 1
    img[(ax * ay < 3.2) & (ax < reach) & (ay < reach)] = 2
    img[(ax + ay) < 6.5 + pulse * 1.5] = 2
    img[(ax * ay < 1.4) & (ax < reach - 3) & (ay < reach - 3)] = 3
    img[disc(X, Y, cx, cy, 3.4 + pulse)] = 3
    img[disc(X, Y, cx, cy, 2.0 + pulse * 0.6)] = 4
    return img


def scan(t, X, Y):
    """Corner brackets stroke themselves in, a line sweeps down leaving hatch marks, then it all breaks up."""
    img = blank(48)
    if t >= 0.999:
        return img
    draw = min(1.0, t / 0.3)
    sweep = (t - 0.2) / 0.45
    gone = max(0.0, (t - 0.68) / 0.32)
    ink = 1 if gone < 0.5 else 2
    length = 11 * draw
    for sx, sy in ((1, 1), (-1, 1), (1, -1), (-1, -1)):
        x0, y0 = 24 - sx * 19, 24 - sy * 19
        img[seg(X, Y, x0, y0, x0 + sx * length, y0) < 0.8] = ink
        img[seg(X, Y, x0, y0, x0, y0 + sy * length) < 0.8] = ink
    if draw >= 1:
        for sx, sy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            img[seg(X, Y, 24 + sx * 21, 24 + sy * 21, 24 + sx * 23, 24 + sy * 23) < 0.8] = ink
    if 0 <= sweep:
        edge = 8 + 32 * min(1.0, sweep)
        if sweep < 1:
            img[(np.abs(Y - edge) < 0.8) & (np.abs(X - 24) < 17)] = 1
        for row in range(6):
            y = 11 + row * 5
            if y > edge - 1:
                continue
            start = 9 + hash01(91, row) * 6
            width = 10 + hash01(92, row) * 18
            grown = min(1.0, (edge - y) / 9)
            img[(np.abs(Y - y) < 0.8) & (X > start) & (X < start + width * grown)] = 2 if row % 2 else ink
    if gone > 0:
        holes = pnoise(X / 6, Y / 6, 8, 8, 93)
        img[holes < gone * 1.05] = 0
    return clean(img)


# ---- sheets -----------------------------------------------------------------------------------------------------

def sheet_palette(name):
    swatches = art.ramp(name)
    return [(0, 0, 0, 0)] + [swatches[key] for key in "kdmlw"] + [art.INK]


GRAYS = [(0, 0, 0, 0), (96, 96, 96, 255), (150, 150, 150, 255), (205, 205, 205, 255), (255, 255, 255, 255)]
SCAN_INK = [(0, 0, 0, 0), (42, 26, 16, 255), (122, 92, 60, 255)]

BODIES = {"fire": fire_body, "frost": frost_body, "water": water_body, "earth": earth_body, "air": air_body,
          "growth": growth_body, "storm": storm_body, "void": void_body, "light": light_body, "blood": blood_body,
          "time": time_body, "gravity": gravity_body, "mirror": mirror_body, "hunger": hunger_body,
          "echo": echo_body, "metal": metal_body, "soul": soul_body}
IMPACTS = {"fire": fire_impact, "frost": frost_impact, "water": water_impact, "earth": earth_impact,
           "air": air_impact, "growth": growth_impact, "storm": storm_impact, "void": void_impact,
           "light": light_impact, "blood": blood_impact, "time": time_impact, "gravity": gravity_impact,
           "mirror": mirror_impact, "hunger": hunger_impact, "echo": echo_impact, "metal": metal_impact,
           "soul": soul_impact}
# Light that adds to the scene; the rest are solid things and cover it. Ink never shows in an additive strip.
ADDITIVE = {"fire", "storm", "light", "echo", "time", "gravity"}
BODY_FRAMES = {"storm": 6, "time": 12, "metal": 12, "earth": 12, "void": 8}
BODY_SECONDS = {"storm": 0.05, "time": 0.1, "earth": 0.07, "metal": 0.05, "mirror": 0.1, "frost": 0.1, "soul": 0.1,
                "hunger": 0.07, "growth": 0.12}
PER_FRAME = {storm_body, storm_impact}


def render(draw, size, frames, palette, loop, tidy=True):
    X, Y = grid(size)
    strip = Image.new("RGBA", (size * frames, size), (0, 0, 0, 0))
    lut = np.array(palette, np.uint8)
    for frame in range(frames):
        t = frame / frames if loop else frame / (frames - 1)
        img = draw(t, X, Y, frame) if draw in PER_FRAME else draw(t, X, Y)
        if tidy:
            img = clean(img)
        if not loop and frame == frames - 1 and img.any():
            raise ValueError("a one-shot must end on an empty frame")
        strip.paste(Image.fromarray(lut[img], "RGBA"), (frame * size, 0))
    return strip


def jobs():
    for name, draw in BODIES.items():
        frames = BODY_FRAMES.get(name, 8)
        blend = "additive" if name in ADDITIVE else "alpha"
        yield (name + "_body", render(draw, 32, frames, sheet_palette(name), True),
               {"frameSize": 32, "frames": frames, "secondsPerFrame": BODY_SECONDS.get(name, 0.08), "loop": True,
                "blend": blend})
    for name, draw in IMPACTS.items():
        blend = "additive" if name in ADDITIVE else "alpha"
        yield (name + "_impact", render(draw, 48, 9, sheet_palette(name), False),
               {"frameSize": 48, "frames": 9, "secondsPerFrame": 0.06, "loop": False, "blend": blend})
    yield ("gas", render(gas, 32, 16, GRAYS, True, tidy=False),
           {"frameSize": 32, "frames": 16, "secondsPerFrame": 0.25, "loop": True, "blend": "alpha"})
    yield ("tip_glow", render(tip_glow, 32, 8, GRAYS, True),
           {"frameSize": 32, "frames": 8, "secondsPerFrame": 0.1, "loop": True, "blend": "additive"})
    yield ("scan", render(scan, 48, 14, SCAN_INK, False),
           {"frameSize": 48, "frames": 14, "secondsPerFrame": 0.07, "loop": False, "blend": "alpha"})


def main():
    check = "--check" in sys.argv
    stale, count = [], 0
    for name, strip, meta in jobs():
        count += 1
        if not art.save(strip, os.path.join(OUT_DIR, name + ".png"), check):
            stale.append(name + ".png")
        text = json.dumps(meta, indent=2) + "\n"
        path = os.path.join(OUT_DIR, name + ".json")
        if check:
            if not os.path.exists(path) or json.load(open(path, encoding="utf-8")) != meta:
                stale.append(name + ".json")
        else:
            with open(path, "w", encoding="utf-8", newline="\r\n") as handle:
                handle.write(text)
    if stale:
        print("differs: " + ", ".join(stale))
        sys.exit(1)
    print(("checked" if check else "wrote") + " %d strips in %s" % (count, OUT_DIR))


if __name__ == "__main__":
    main()
