"""Deterministic generator of the sprite particles' strips (the kinds of OpenGLTest/assets/data/particles/).

Writes OpenGLTest/assets/textures/particles/<name>.png, equal square frames side by side at the world's texel size
(32 texels a block, so a 64 px frame is two blocks across). The frame count and size are read off the image; how a
kind moves, blends and loops is its JSON. Every strip is drawn on the texel grid from a fixed ramp of four to six
swatches: hard alpha, no blending, no lone texels. A one-shot strip changes shape over its frames (a dot, a plus, a
ring) instead of fading a square.

  a full-draw shot   air_*, silk_*, verdant_*: streak, curl, ring (the release) and burst (the end) of each bow;
                     stone_burst and flint_chip in grays the game tints by what a slingshot shot
  the altar ritual   ritual_tablet, ritual_rune (eight signs, a frame each), ritual_halo and ritual_shock (quarters
                     of a ring), ritual_wave, ritual_seal, soul_mote, soul_wisp, soul_column, soul_flare, bone_dust
  a dead garden boss wither_dust and garden_petal, both in grays the game tints
  a waterfall's foot  foam_puff, foam_cluster
  the rest           crystal_mote, fungal_spore, metal_glint, static_arc, drift_fluff

Run from the repo root:
    python -I tools/generate-particle-sprites.py                 (writes every strip)
    python -I tools/generate-particle-sprites.py --check         (exit 1 if any file differs)
    python -I tools/generate-particle-sprites.py --sheet x.png   (writes only a 4x contact sheet to look at)
"""
import math
import os
import sys

import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from arcana_fx_kit import (D, INK, K, L, M, TAU, W, X1, X2, angle_of, blank, clean, dashes, disc, ease_out,  # noqa: E402
                           grid, hash01, outline, path, poly, ring, rot, seg, spiral)

OUT_DIR = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
                       "OpenGLTest", "assets", "textures", "particles")

# Deep shade -> glint, then the outline (a darker shade of the sprite's own color) and up to two accents.
PALETTES = {
    "air": ("6E8C9A", "93B0BA", "B7CFD4", "D6E6E6", "F0F7F4"),
    "silk": ("5B4C68", "87779A", "B0A2C2", "D2C6DE", "EDE6F3"),
    "verdant": ("2F5230", "4A7A38", "74A648", "A9CC68", "DCE8A0", "24402A", "C6A474", "E6CEA0"),
    "stone": ("6A6A6A", "8C8C8C", "ACACAC", "CACACA", "E6E6E6", "4E4E4E"),
    "soul": ("1F5C74", "3C93AC", "79C6D6", "B4E6EC", "E4FAF8"),
    "crown": ("1F5C74", "3C93AC", "79C6D6", "B4E6EC", "E4FAF8", "1F5C74", "A6702A", "E0AE52"),
    "tablet": ("454850", "5A5D64", "72757A", "8E9092", "ACADAA", "2E3038"),
    "bone": ("8A7C68", "B0A288", "CFC3A8", "E6DCC4", "F6F2E2", "62564A"),
    "facet": ("3A7C88", "5AAEB4", "8AD6D2", "BCF0E8", "E8FCF6"),
    "spore": ("1F6A60", "359484", "5CBCA4", "94DCC2", "CCF2DC"),
    "steel": ("5C6674", "8490A0", "AAB6C4", "CED8E2", "EEF3F7"),
    "arc": ("3A5CA8", "5C8CDC", "8CB8F4", "BEDCFC", "EAF6FF"),
    "chaff": ("8E8E8E", "ACACAC", "C8C8C8", "E2E2E2", "F6F6F6", "6E6E6E"),
    "glint": ("C4C4C4", "E0E0E0", "F4F4F4", "FFFFFF", "FFFFFF"),
    "foam": ("9C9C9C", "BEBEBE", "DADADA", "EEEEEE", "FFFFFF"),
    "fluff": ("7F8A6C", "A0AB88", "C2CBA6", "DDE3C4", "F1F3E2", "66705A"),
}


# ---- shared shapes ----------------------------------------------------------------------------------------------

def plus(img, X, Y, cx, cy, arm, color, heart=None):
    """A plus of one-texel strokes, arm texels long each way, with a brighter heart."""
    img[(np.abs(X - cx) < 0.6) & (np.abs(Y - cy) <= arm + 0.1)] = color
    img[(np.abs(Y - cy) < 0.6) & (np.abs(X - cx) <= arm + 0.1)] = color
    if heart:
        img[(np.abs(X - cx) < 0.6) & (np.abs(Y - cy) < 0.6)] = heart


def mote(u, X, Y, count, center=8.5):
    """The shared life of a small light: a dot, a plus, a plus with a faint ring, the ring alone, its last corners."""
    img = blank(X.shape[0])
    step = min(int(u * count), count - 1)
    stage = step / max(1, count - 1)
    if stage < 0.15:
        img[disc(X, Y, center, center, 1.2)] = L
        img[disc(X, Y, center, center, 0.6)] = W
    elif stage < 0.35:
        plus(img, X, Y, center, center, 2, L, W)
    elif stage < 0.55:
        plus(img, X, Y, center, center, 3, M, W)
        plus(img, X, Y, center, center, 1, L, W)
    elif stage < 0.75:
        img[ring(X, Y, center, center, 3.4, 1.1)] = D
        plus(img, X, Y, center, center, 1, L)
    elif stage < 0.9:
        img[ring(X, Y, center, center, 4.4, 1.0)] = D
        img[ring(X, Y, center, center, 4.4, 1.0) & dashes(X, Y, center, center, 4, 0.4, 0.05)] = M
    else:
        img[ring(X, Y, center, center, 5.2, 1.0) & dashes(X, Y, center, center, 4, 0.42, 0.21)] = K
    return img


def streak(u, X, Y, wisps, seed):
    """Air parting behind an arrow, the way it flies up the frame: one long blade of light with thinner wisps at its
    sides, which draws thin, splits into dashes and drifts apart."""
    img = blank(64)
    spread = 1 + 3.4 * u
    for i in range(wisps):
        side = (i - (wisps - 1) / 2)
        x = 32.5 + round(side * 2.2 * spread)
        head = 4 + 9 * abs(side) + 12 * u + 4 * hash01(seed, i)
        tail = 60 - 7 * abs(side) - 6 * hash01(seed, i, 3) - 16 * u
        main = abs(side) < 0.6
        width = (1.5 if u < 0.3 else 0.6) if main else 0.6
        body = (np.abs(X - x) <= width) & (Y >= head) & (Y <= tail)
        if u > 0.35:
            body &= ((Y + 5 * i) % (15 - 6 * u)) < (15 - 6 * u) * (1.12 - u)
        img[body] = (D if u > 0.55 else M) if main else (K if u > 0.55 else D)
        if main and u < 0.6:
            core = body & (np.abs(X - x) < 0.6)
            img[core] = L
            img[core & (Y < head + (tail - head) * (0.45 - 0.5 * u))] = W
    return img


def shock(u, X, Y, cx, cy, reach, breaks, seed, inner=0.62):
    """A ring that runs out from (cx, cy), full at first, then thinned and broken into dashes."""
    img = blank(X.shape[0])
    r = 3 + (reach - 3) * ease_out(u, 2.0)
    width = max(1.1, 3.4 * (1 - u))
    whole = ring(X, Y, cx, cy, r, width)
    if u > 0.3:
        whole &= dashes(X, Y, cx, cy, breaks, 1.05 - 0.75 * u, 0.11 * u + 0.07 * seed)
    img[whole] = M if u < 0.6 else D
    img[whole & (np.hypot(X - cx, Y - cy) > r - 0.1)] = W if u < 0.3 else L if u < 0.65 else M
    if u < 0.55:
        echo = ring(X, Y, cx, cy, r * inner, 1.0) & dashes(X, Y, cx, cy, breaks + 3, 0.5, 0.2 - 0.2 * u)
        img[echo] = D
    return img


def burst(u, X, Y, rays, reach, seed, color=(W, L, M, D)):
    """Streaks thrown out from the middle, each its own length: the whole star first, then only its far ends."""
    img = blank(64)
    out = ease_out(u, 2.2)
    for i in range(rays):
        a = TAU * (i + 0.7 * hash01(seed, i)) / rays
        far = reach * (0.62 + 0.38 * hash01(seed, i, 1)) * (0.25 + 0.75 * out)
        near = far * max(0.0, min(0.92, 1.5 * u - 0.12))
        c, s = math.cos(a), math.sin(a)
        stroke = seg(X, Y, 32 + c * near, 32 + s * near, 32 + c * far, 32 + s * far) < (1.15 if u < 0.35 else 0.75)
        img[stroke] = color[min(3, 1 + int(u * 3))]
        tip = stroke & (np.hypot(X - 32, Y - 32) > near + (far - near) * 0.6)
        img[tip] = color[min(3, int(u * 3.4))]
    if u < 0.3:
        img[disc(X, Y, 32, 32, 5.5 - 12 * u)] = color[1]
        img[disc(X, Y, 32, 32, 3.4 - 9 * u)] = color[0]
    return img


# ---- the shots --------------------------------------------------------------------------------------------------

def air_streak(u, t, X, Y):
    return streak(u, X, Y, 3, 3)


def silk_streak(u, t, X, Y):
    """Two threads wound about each other that slacken and part."""
    img = blank(64)
    for i in range(2):
        swing = (2.2 + 5 * u) * np.sin(Y / (5.5 + 3 * u) + i * math.pi)
        thread = (np.abs(X - 32.5 - swing) < (0.95 if u < 0.4 else 0.7)) & (Y > 4 + 10 * u) & (Y < 60 - 12 * u)
        if u > 0.45:
            thread &= ((Y + 7 * i) % 14) < 14 * (1.25 - u)
        img[thread] = (W, L, M, D)[min(3, int(u * 3.2) + i)]
    if u < 0.5:
        for y in range(10, 58, 12):
            tie = (np.abs(Y - y - 0.5) < 0.6) & (np.abs(X - 32.5) < 3 - 4 * u)
            img[tie & (img == 0)] = D
    return img


def verdant_streak(u, t, X, Y):
    """A shoot of green light that puts out leaf buds to both sides as it thins."""
    img = streak(u, X, Y, 1, 5)
    for i, y in enumerate((14, 24, 34, 44, 54)):
        side = 1 if i % 2 else -1
        grow = min(1.0, 0.5 + 1.4 * u)
        if hash01(9, i) + 0.15 < u * 1.05:
            continue
        cx = 32.5 + side * (2.5 + 5 * u)
        leaf = rot([(-3.2, 0), (0, -1.5), (3.4, 0), (0, 1.5)], cx + side * 1.5, y + 3 * u, side * (0.7 - 0.5 * u),
                   grow)
        img[poly(X, Y, leaf)] = L if u < 0.4 else M
        img[seg(X, Y, cx, y + 3 * u + side * 0.2, cx + side * 3, y + 3 * u + side * 1.6) < 0.5] = X2 if u < 0.6 else D
    return img


def curl(u, X, Y, turns, colors=(W, L, M, D)):
    img = blank(16)
    if u < 0.12:
        img[disc(X, Y, 8, 8, 1.3)] = colors[1]
        return img
    r = 2.0 + 3.8 * u
    a0 = -TAU * 0.6 * u
    stroke = path(X, Y, spiral(8, 8, r * (0.15 + 0.75 * u), r, a0, turns * (1 - 0.55 * u))) < 0.72
    img[stroke] = colors[min(3, 1 + int(u * 2.6))]
    img[stroke & (np.hypot(X - 8, Y - 8) > r * 0.8)] = colors[min(3, int(u * 3))]
    return img


def air_curl(u, t, X, Y):
    return curl(u, X, Y, 0.95)


def silk_curl(u, t, X, Y):
    """A cut end of thread: a loop that opens and straightens."""
    img = blank(16)
    lift = 3.4 * (1 - u)
    points = [(3 + 10 * i / 12, 8 + lift * math.sin(TAU * i / 12 * (1.25 - 0.6 * u)) + 1.5 * u) for i in range(13)]
    img[path(X, Y, points) < 0.7] = (L, M, D)[min(2, int(u * 3))]
    img[disc(X, Y, points[0][0], points[0][1], 1.1)] = W if u < 0.5 else L
    return img


def verdant_leaf(u, t, X, Y):
    """A small leaf turning over as it falls behind."""
    img = blank(16)
    turn = 0.6 + TAU * 0.55 * u
    squash = (0.95, 0.6, 0.3, 0.6, 0.95, 0.6)[t % 6]
    size = 1.0 if u < 0.7 else 0.75
    body = [(0, -4.6), (2.0, -1.4), (1.7, 1.6), (0, 4.2), (-1.7, 1.6), (-2.0, -1.4)]
    img[poly(X, Y, rot(body, 8, 8, turn, size, squash))] = M
    lit = [(0, -4.6), (0, 4.2), (-1.7, 1.6), (-2.0, -1.4)]
    img[poly(X, Y, rot(lit, 8, 8, turn, size, squash))] = L if t % 6 not in (2, 3) else D
    a, b = rot([(0, -3.4), (0, 4.8)], 8, 8, turn, size)
    img[(seg(X, Y, *a, *b) < 0.55) & (img > 0)] = W if t % 6 not in (2, 3) else M
    return outline(img)


def air_ring(u, t, X, Y):
    return shock(u, X, Y, 32, 32, 29, 7, 1)


def silk_ring(u, t, X, Y):
    """A web flung open: spokes and slack rounds between them, that tear from the middle out."""
    img = blank(64)
    r = 5 + 24 * ease_out(u)
    spokes = 8
    tips = [(32 + math.cos(TAU * i / spokes + 0.2) * r, 32 + math.sin(TAU * i / spokes + 0.2) * r) for i in range(spokes)]
    hole = r * max(0.0, u * 1.25 - 0.3)
    far = np.hypot(X - 32, Y - 32) >= hole
    for i, (x, y) in enumerate(tips):
        img[(seg(X, Y, 32, 32, x, y) < 0.7) & far] = M if u < 0.6 else D
        nx, ny = tips[(i + 1) % spokes]
        for k, share in enumerate((0.45, 0.72, 1.0)):
            if share * r < hole or (u > 0.6 and (i + k) % 3 == 0):
                continue
            ax, ay = 32 + (x - 32) * share, 32 + (y - 32) * share
            bx, by = 32 + (nx - 32) * share, 32 + (ny - 32) * share
            mx, my = 32 + ((ax + bx) / 2 - 32) * 0.88, 32 + ((ay + by) / 2 - 32) * 0.88
            img[path(X, Y, [(ax, ay), (mx, my), (bx, by)]) < 0.72] = (W, L, M, D)[min(3, int(u * 3.4) + (k < 2))]
    return img


def verdant_ring(u, t, X, Y):
    """A wreath thrown open: a ring with leaves standing out of it."""
    img = shock(u, X, Y, 32, 32, 26, 9, 2, inner=0.0)
    r = 3 + 23 * ease_out(u)
    for i in range(9):
        if u > 0.6 and i % 3 == 0:
            continue
        a = TAU * i / 9 + 0.5 * u
        size = 0.45 + 0.6 * math.sin(math.pi * min(1, 0.2 + u * 0.8))
        leaf = rot([(0, -4.4), (1.8, 0), (0, 4), (-1.8, 0)], 32 + math.cos(a) * (r + 2), 32 + math.sin(a) * (r + 2),
                   a + 1.1, size)
        img[poly(X, Y, leaf)] = M if u < 0.7 else D
        half = rot([(0, -4.4), (0, 4), (-1.8, 0)], 32 + math.cos(a) * (r + 2), 32 + math.sin(a) * (r + 2), a + 1.1, size)
        img[poly(X, Y, half)] = X2 if i % 3 == 1 and u < 0.7 else L if u < 0.7 else M
    return img


def air_burst(u, t, X, Y):
    img = burst(u, X, Y, 11, 28, 11)
    if 0.15 < u < 0.8:
        edge = ring(X, Y, 32, 32, 8 + 16 * u, 1.1) & dashes(X, Y, 32, 32, 6, 0.55 - 0.4 * u, 0.3)
        img[edge & (img == 0)] = D
    return img


def silk_burst(u, t, X, Y):
    """Threads whipping out from the hit and curling at their ends."""
    img = blank(64)
    out = ease_out(u, 2.4)
    for i in range(9):
        a = TAU * (i + 0.6 * hash01(21, i)) / 9
        far = (14 + 13 * hash01(21, i, 1)) * (0.3 + 0.7 * out)
        near = far * max(0.0, 1.35 * u - 0.25)
        bend = (1 if i % 2 else -1) * (0.25 + 0.7 * u)
        points = []
        for k in range(9):
            s = k / 8
            r = near + (far - near) * s
            points.append((32 + math.cos(a + bend * s * s) * r, 32 + math.sin(a + bend * s * s) * r))
        img[path(X, Y, points) < 0.78] = (L, M, D)[min(2, int(u * 3))]
        img[disc(X, Y, *points[-1], 1.25)] = (W, L, M)[min(2, int(u * 3))]
    if u < 0.3:
        img[disc(X, Y, 32, 32, 4.5 - 9 * u)] = W
    return img


def verdant_burst(u, t, X, Y):
    img = burst(u, X, Y, 7, 22, 31, (W, L, M, D)) if u < 0.55 else blank(64)
    out = ease_out(u, 2.2)
    for i in range(10):
        a = TAU * (i + 0.5 * hash01(33, i)) / 10
        r = (12 + 16 * hash01(33, i, 1)) * (0.2 + 0.8 * out)
        if u > 0.62 and i % 3 == 0:
            continue
        cx, cy = 32 + math.cos(a) * r, 32 + math.sin(a) * r + 5 * u * u
        turn = a + 1.57 + (2.4 * u) * (1 if i % 2 else -1)
        size = 0.9 if u < 0.7 else 0.65
        img[poly(X, Y, rot([(0, -4), (1.8, 0), (0, 3.8), (-1.8, 0)], cx, cy, turn, size))] = M if i % 2 else D
        img[poly(X, Y, rot([(0, -4), (0, 3.8), (-1.8, 0)], cx, cy, turn, size))] = X2 if i % 5 == 0 else L if i % 2 else M
    return img


def stone_burst(u, t, X, Y):
    """A pebble's hit: grit thrown out of a low crown of dust that opens into a ragged ring."""
    img = blank(64)
    out = ease_out(u, 2.0)
    for i in range(12):
        a = TAU * (i + 0.6 * hash01(41, i)) / 12
        r = (8 + 9 * hash01(41, i, 1)) * (0.25 + 0.75 * out)
        size = (4.6 + 2.6 * hash01(41, i, 2)) * (1 - 0.72 * u)
        if size < 1.5:
            continue
        cx, cy = 32 + math.cos(a) * r, 32 + math.sin(a) * r
        img[disc(X, Y, cx, cy, size)] = D if u < 0.7 else K
        img[disc(X, Y, cx - 0.8, cy - 0.8, size * 0.6)] = M if u < 0.6 else D
    img[disc(X, Y, 32, 32, 13 * u)] = 0
    for i in range(9):
        a = TAU * (i + 0.8 * hash01(43, i)) / 9
        r = (16 + 12 * hash01(43, i, 1)) * (0.2 + 0.8 * out)
        cx, cy = 32 + math.cos(a) * r, 32 + math.sin(a) * r + 6 * u * u
        img[poly(X, Y, rot([(-1.8, -1.1), (1.3, -1.6), (1.8, 1.3), (-1.1, 1.6)], cx, cy, a + 4 * u))] = L if i % 2 else W
    if u < 0.2:
        img[disc(X, Y, 32, 32, 5)] = W
    return img


def flint_chip(u, t, X, Y):
    """A knapped chip tumbling: broad, on edge, broad again."""
    img = blank(16)
    turn = 0.4 + TAU * 0.5 * u
    squash = (1.0, 0.7, 0.35, 0.7, 1.0, 0.7)[t % 6]
    size = 1.0 if u < 0.5 else 0.8 if u < 0.8 else 0.6
    whole = [(-0.6, -3.9), (2.5, -1.0), (1.4, 3.0), (-2.4, 2.0)]
    img[poly(X, Y, rot(whole, 8, 8, turn, size, squash))] = M
    img[poly(X, Y, rot([whole[0], whole[1], (0.2, 0.3)], 8, 8, turn, size, squash))] = W if t % 2 == 0 else L
    img[poly(X, Y, rot([whole[2], whole[3], (0.2, 0.3)], 8, 8, turn, size, squash))] = D
    return outline(img)


# ---- the altar's ritual -----------------------------------------------------------------------------------------

# Eight signs of the old kings, as strokes on a grid 6 wide and 8 high.
RUNES = (
    (((3, 0), (3, 8)), ((3, 1), (6, 3), (3, 5)),),
    (((0, 0), (6, 0)), ((3, 0), (3, 8)), ((0, 5), (3, 8), (6, 5))),
    (((0, 8), (0, 2), (3, 0), (6, 2), (6, 8)), ((3, 4), (3, 6))),
    (((0, 0), (6, 4), (0, 8)), ((0, 2), (0, 6))),
    (((3, 0), (6, 4), (3, 8), (0, 4), (3, 0)), ((3, 3), (3, 5))),
    (((0, 0), (3, 3), (6, 0)), ((3, 3), (3, 8)), ((1, 6), (5, 6))),
    (((6, 0), (0, 3), (6, 5), (0, 8)),),
    (((0, 0), (0, 8)), ((6, 0), (6, 8)), ((0, 2), (6, 6))),
)


def ritual_rune(u, t, X, Y):
    img = blank(32)
    near = np.full(X.shape, 99.0)
    for stroke in RUNES[t]:
        near = np.minimum(near, path(X, Y, [(11.5 + x * 1.6, 9.5 + y * 1.6) for x, y in stroke]))
    img[near < 1.6] = K
    img[near < 1.1] = M
    img[near < 0.62] = W
    return img


def ritual_tablet(u, t, X, Y):
    """A shard of the altar's own stone, its face smoothed for a sign, each broken off a little differently."""
    img = blank(32)
    def j(k, span=1.6):
        return (hash01(51, t, k) - 0.5) * 2 * span
    top = 3.5 + abs(j(0))
    points = [(8.5 + j(1), top + 2.5), (12 + j(2), top), (20 + j(3), top + abs(j(4))), (23.5 + j(5), top + 3),
              (24 + j(6, 0.8), 22), (20.5 + j(7), 26.5), (16 + j(8), 29), (10.5 + j(9), 26), (8 + j(10, 0.8), 21)]
    body = poly(X, Y, points)
    img[body] = M
    grain = np.vectorize(lambda x, y: hash01(52, t, int(x) // 2, int(y) // 3))(X, Y)
    img[body & (grain > 0.72)] = D
    img[body & (grain < 0.16)] = L
    face = (X > 10.4) & (X < 21.8) & (Y > 7.4) & (Y < 24.6)
    img[body & face] = D
    img[body & face & (grain > 0.8)] = K
    edge = body & ~np.roll(body, 1, 0)
    img[edge | (body & ~np.roll(body, 1, 1))] = W
    img[body & (~np.roll(body, -1, 0) | ~np.roll(body, -1, 1))] = K
    crack = path(X, Y, [(22 + j(11), 12 + 3 * j(12)), (19 + j(13), 15 + 3 * j(12)), (20 + j(14), 19 + 3 * j(12))])
    img[body & (crack < 0.55)] = K
    return outline(img)


def quarter(X, Y):
    """Distance from the frame's lower left corner, the middle of a ring four quads make."""
    return np.hypot(X, 64 - Y), np.degrees(np.arctan2(64 - Y, X))


def ritual_halo(u, t, X, Y):
    """A quarter of the circle that joins the hovering tablets: frames 0 to 3 draw it in as they light, 4 to 8 are a
    loop of beads running round it."""
    img = blank(64)
    r, a = quarter(X, Y)
    drawn = a <= 90 * min(1.0, (t + 1) / 5)
    img[(np.abs(r - 60) < 0.8) & drawn] = M
    img[(np.abs(r - 55) < 0.6) & drawn & (((a + 3 * t) % 15) < 8)] = D
    phase = (a - 9 * t) % 45
    bead = (np.abs(r - 60) < 2.2) & (phase < 4.2) & drawn
    img[bead] = L
    img[(np.abs(r - 60) < 1.1) & (phase < 2.6) & drawn] = W
    for k in range(6):
        mid = 7.5 + 15 * k
        tick = (np.abs(a - mid) < 1.0) & (r > 48) & (r < 53)
        img[tick & drawn] = D if (k + t) % 5 else L
    return img


def ritual_shock(u, t, X, Y):
    """A quarter of the ring the King's arrival drives over the roof, gold running behind the cold front."""
    img = blank(64)
    r, a = quarter(X, Y)
    front = 8 + 54 * ease_out(u, 1.7)
    width = 6.5 * (1 - u) + 1.4
    lump = 1.6 * np.sin(np.radians(a * 8)) * u
    band = np.abs(r - front - lump) < width / 2
    if u > 0.45:
        band &= ((a + 14 * u) % 18) < 18 * (1.4 - u)
    img[band] = M if u < 0.7 else D
    img[band & (r > front + lump + width * 0.1)] = W if u < 0.5 else L
    gold = (np.abs(r - front * 0.8 - lump) < (1.7 - u)) & (((a - 20 * u) % 22.5) < 15 - 10 * u)
    img[gold] = X2 if u < 0.6 else X1
    if u < 0.75:
        trail = ((a % 11.25) < 2.2) & (r < front * 0.72) & (r > front * (0.42 + 0.3 * u))
        img[trail] = D
    return img


def ritual_wave(u, t, X, Y):
    """A block of the wave that runs out over the roof behind the ring, up the frame: a crest with spray at its back."""
    img = blank(32)
    crest = 8 + 5 * np.cos((X - 16) / 32 * math.pi) * -1 + 6
    depth = 5.2 * (1 - u) + 1.0
    half = 15.5 - 9 * u
    inside = np.abs(X - 16) < half
    img[inside & (np.abs(Y - crest) < depth / 2)] = M if u < 0.6 else D
    img[inside & (Y - crest < -depth / 2 + 1.2) & (Y - crest > -depth / 2 - 0.2)] = W if u < 0.4 else L if u < 0.75 else M
    for k in range(6):
        x = 3 + 5.2 * k + 1.5 * hash01(81, k)
        length = (6 + 9 * hash01(81, k, 1)) * (1 - 0.75 * u)
        start = 14 - 3 * math.cos((x - 16) / 32 * math.pi) + 2 + 4 * u
        spray = (np.abs(X - x) < 0.8) & (Y > start) & (Y < start + length) & (np.abs(X - 16) < half)
        img[spray] = X2 if k % 3 == 1 and u < 0.7 else D
    return img


def ritual_seal(u, t, X, Y):
    """The seal on the altar's top, drawn in from its rim: a ring, the crown's three points, the eye that opens."""
    img = blank(32)
    share = (t + 1) / 8
    a = (np.degrees(angle_of(X, Y, 16, 16)) + 90) % 360
    img[ring(X, Y, 16, 16, 13.6, 1.3) & (a <= 360 * min(1, share * 2.4))] = M
    img[ring(X, Y, 16, 16, 11, 1.0) & (a <= 360 * min(1, share * 2.0 - 0.2)) & ((a % 30) < 17)] = D
    if share > 0.4:
        up = min(1.0, (share - 0.4) / 0.3)
        crown = [(8.5, 20), (8.5, 20 - 8 * up), (12.5, 20 - 4 * up), (16, 20 - 11 * up), (19.5, 20 - 4 * up),
                 (23.5, 20 - 8 * up), (23.5, 20), (8.5, 20)]
        img[path(X, Y, crown) < 0.75] = L
        for x, y in (crown[1], crown[3], crown[5]):
            img[disc(X, Y, x, y, 1.3)] = X2
    if share > 0.75:
        img[disc(X, Y, 16, 16.5, 2.4)] = L
        img[disc(X, Y, 16, 16.5, 1.3)] = W
    return img


def soul_mote(u, t, X, Y):
    return mote(u, X, Y, 7)


def soul_wisp(u, t, X, Y):
    """A soul on its way up the frame: a small hollow-eyed head and a tail that wavers behind it."""
    img = blank(32)
    phase = TAU * t / 8
    for k in range(15):
        s = k / 14
        x = 16 + (0.4 + 3.4 * s) * math.sin(phase - s * 4.6)
        y = 9 + 19 * s
        r = 3.4 * (1 - s) ** 0.8 + 0.5
        img[disc(X, Y, x, y, r + 0.6) & (img == 0)] = K if s > 0.55 else D
    for k in range(9):
        s = k / 14
        x = 16 + (0.4 + 3.4 * s) * math.sin(phase - s * 4.6)
        img[disc(X, Y, x, 9 + 19 * s, 2.9 * (1 - s) ** 0.8)] = M if s > 0.2 else L
    img[disc(X, Y, 16, 8, 1.8)] = W
    for side in (-1, 1):
        img[(np.abs(X - 16 - side * 1.6) < 0.8) & (np.abs(Y - 9.4) < 1.0)] = K
    return img


def soul_column(u, t, X, Y):
    """One block of the rising column, tiling upward: soft edges of slow strands about a bright core."""
    img = blank(32)
    Yt = (Y + 4 * t) % 32
    for i, (x, amp, phase, tone) in enumerate(((16, 7.5, 0.0, D), (16, 7.5, math.pi, D), (16, 4.4, 1.3, M),
                                               (16, 4.4, 1.3 + math.pi, M))):
        strand = np.abs(X - x - amp * np.sin(TAU * Yt / 32 + phase)) < (1.4 if tone == D else 1.0)
        img[strand] = tone
        img[strand & (((Yt + 9 * i) % 16) < 4)] = L if tone == M else M
    core = np.abs(X - 16) < 1.6 + 0.8 * np.sin(TAU * Yt / 16)
    img[core] = L
    img[np.abs(X - 16) < 0.8 + 0.7 * np.sin(TAU * Yt / 16)] = W
    for k in range(5):
        x, y = 4 + 24 * hash01(61, k), 32 * hash01(61, k, 1)
        dash = (np.abs(X - x) < 0.7) & (((Yt - y) % 32) < 6)
        img[dash & (img == 0)] = K
    return img


def soul_flare(u, t, X, Y):
    """The flash of the arrival: a dot, a tall four-pointed star, a hollow one, its far tips."""
    img = blank(64)
    size = 30 * (0.35 + 0.65 * ease_out(u * 1.6))
    waist = 5.4 * max(0.12, 1 - 1.1 * u)
    tone = min(3, int(u * 3.6))
    for long, wide, colors in ((size, waist, (L, L, M, D)), (size * 0.55, waist * 0.72, (W, W, L, M))):
        for turn in (0.0, math.pi / 2):
            reach = long if turn == 0 else long * 0.7
            img[poly(X, Y, rot([(0, -reach), (wide, 0), (0, reach), (-wide, 0)], 32, 32, turn))] = colors[tone]
    diagonal = size * 0.42
    for turn in (math.pi / 4, 3 * math.pi / 4):
        img[(poly(X, Y, rot([(0, -diagonal), (1.6, 0), (0, diagonal), (-1.6, 0)], 32, 32, turn))) & (img == 0)] = M
    if u > 0.4:
        img[disc(X, Y, 32, 32, 26 * (u - 0.25))] = 0
        edge = ring(X, Y, 32, 32, 26 * (u - 0.25) + 1, 1.2) & dashes(X, Y, 32, 32, 8, 1.1 - 0.7 * u, 0.06)
        img[edge] = D
    return img


def bone_dust(u, t, X, Y):
    """A splinter of bone turning over, whittled to a crumb."""
    img = blank(16)
    turn = 0.3 + TAU * 0.6 * u
    length = 4.4 * (1 - 0.55 * u)
    squash = (1, 0.8, 0.5, 0.8)[t % 4]
    a, b = rot([(0, -length), (0, length)], 8, 8, turn, 1, squash)
    img[seg(X, Y, *a, *b) < 1.15] = M
    img[seg(X, Y, a[0] - 0.7, a[1] - 0.7, b[0] - 0.7, b[1] - 0.7) < 0.6] = L
    if u < 0.65:
        for (x, y), color in ((a, W), (b, D)):
            img[disc(X, Y, x, y, 1.7)] = color
    return outline(img)


# ---- the rest ---------------------------------------------------------------------------------------------------

def crystal_mote(u, t, X, Y):
    """A cut facet catching light: a chip, a kite, a kite with a lit half, its outline, its four points."""
    img = blank(16)
    if t == 0:
        img[disc(X, Y, 8.5, 8.5, 1.2)] = L
        return img
    half = (0, 2.8, 4.2, 5.2, 5.6, 6.0)[t]
    kite = np.abs(X - 8.5) * 1.5 + np.abs(Y - 8.5) <= half
    inner = np.abs(X - 8.5) * 1.5 + np.abs(Y - 8.5) <= half - 1.6
    if t <= 3:
        img[kite] = M
        img[kite & (X < 8.5 + 0.1)] = L
        img[kite & (Y > 8.6) & (X > 8.6)] = D
    if t == 2:
        img[inner & (X < 8.6)] = W
    if t == 3:
        img[inner] = 0
        img[inner & (np.abs(X - 8.5) < 0.6) & (np.abs(Y - 8.5) < 1.6)] = W
    if t == 4:
        img[kite & ~inner] = D
    if t == 5:
        img[(kite & ~inner) & ((np.abs(X - 8.5) < 1.2) | (np.abs(Y - 8.5) < 1.2))] = K
    return img


# A four-pointed twinkle, white so the crystal's tint colors it: a dot, a plus, a hollow plus, its points, a dot
SPARKLE = [
    ("........", "........", "........", "...W....", "........", "........", "........", "........"),
    ("........", "........", "...M....", "..MWM...", "...M....", "........", "........", "........"),
    ("........", "...M....", "...W....", ".MW.WM..", "...W....", "...M....", "........", "........"),
    ("...D....", "...L....", "........", "DL.W.LD.", "........", "...L....", "...D....", "........"),
    ("........", "........", "...L....", "..L.L...", "...L....", "........", "........", "........"),
    ("........", "........", "........", "...M....", "........", "........", "........", "........"),
]


def crystal_sparkle(u, t, X, Y):
    """Drawn texel by texel (no cleaning pass: its single dots are meant)."""
    swatch = {".": 0, "K": K, "D": D, "M": M, "L": L, "W": W}
    return np.array([[swatch[c] for c in row] for row in SPARKLE[t]], np.uint8)


def fungal_spore(u, t, X, Y):
    """A spore swelling: a grain, a downy ball, the ball ringed by its own seed, the shell, seeds apart."""
    img = blank(16)
    if t <= 1:
        img[disc(X, Y, 8, 8, 1.5 + 0.9 * t)] = M
        img[disc(X, Y, 7.5, 7.5, 1.0)] = L
        return img
    if t <= 3:
        img[disc(X, Y, 8, 8, 3.2)] = D
        img[disc(X, Y, 7.5, 7.5, 2.0)] = M if t == 3 else L
        img[ring(X, Y, 8, 8, 4.9, 1.0) & dashes(X, Y, 8, 8, 6, 0.45, 0.07 * t)] = M
        return img
    r = (5.0, 5.8)[t - 4]
    img[ring(X, Y, 8, 8, r, 1.4) & dashes(X, Y, 8, 8, 6, 0.42, 0.07 * t)] = D if t == 4 else K
    if t == 4:
        img[ring(X, Y, 8, 8, 2.6, 1.0)] = K
    return img


def metal_glint(u, t, X, Y):
    """Light running along a polished edge: a slanted stroke that lengthens, crosses into a star and slips off."""
    img = blank(16)
    lines = (((7, 9), (9, 7)), ((5, 11), (11, 5)), ((3.5, 12.5), (12.5, 3.5)), ((7, 9), (13, 3)), ((10.5, 5.5), (13.5, 2.5)))
    a, b = lines[t]
    img[seg(X, Y, *a, *b) < 0.8] = M if t in (1, 2) else D
    mid = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2)
    third = ((b[0] - a[0]) / 4, (b[1] - a[1]) / 4)
    img[seg(X, Y, mid[0] - third[0], mid[1] - third[1], mid[0] + third[0], mid[1] + third[1]) < 0.8] = L
    if t == 2:
        img[seg(X, Y, 6, 6, 10, 10) < 0.8] = M
        img[disc(X, Y, 8, 8, 1.4)] = W
    return img


def static_arc(u, t, X, Y):
    """A crackle: a new crooked path every frame, thinning out to its broken ends."""
    img = blank(16)
    points = []
    for k in range(6):
        points.append((2.5 + 11 * k / 5, 8 + (hash01(71, t, k) - 0.5) * (9 if 0 < k < 5 else 5)))
    near = path(X, Y, points)
    img[near < 1.1] = D if t < 3 else K
    img[near < 0.6] = (W, W, L, M, D)[t]
    if t >= 3:
        img[np.abs(X - 8) < (1.8, 3.4)[t - 3]] = 0
    if t in (1, 2):
        x, y = points[3]
        img[seg(X, Y, x, y, x + 1.5, y + (5 if y < 8 else -5)) < 0.6] = M
    return img


# Small on purpose: a seed sheds a string of them across the fight. Open, leaning, closed; then the same the other way.
FLUFF = [
    ("..L.L..",
     "W..M..W",
     ".M.M.M.",
     "..MLM..",
     "...K...",
     "...K...",
     "...D..."),
    ("...W.L.",
     ".L.M..W",
     "..M.MM.",
     "...LM..",
     "...K...",
     "..K....",
     "..D...."),
    ("..W.L..",
     "..M.M..",
     "..MMM..",
     "...L...",
     "...K...",
     "...K...",
     "...D..."),
]


def drift_fluff(u, t, X, Y):
    """A tuft of the drift seed's down: fine hairs about a stalk, that close as it turns."""
    img = blank(16)
    step = int(round(t)) % 6
    colors = {"K": K, "D": D, "M": M, "L": L, "W": W}
    for y, row in enumerate(FLUFF[step % 3]):
        for x, texel in enumerate(row if step < 3 else row[::-1]):
            if texel != ".":
                img[y + 4, x + 5] = colors[texel]
    return img


# A crumb of something dry that falls apart in the air: whole, cracked, then grains that part and get fewer.
DUST = [
    ("........",
     "........",
     "..LM....",
     ".LWMD...",
     ".MLMD...",
     "..MD....",
     "........",
     "........"),
    ("........",
     "..L.....",
     "..WM....",
     ".L.MD...",
     ".ML.D...",
     "..MD....",
     "........",
     "........"),
    ("........",
     "..LL....",
     "....MM..",
     ".LM..D..",
     ".M......",
     "...MD...",
     "...D....",
     "........"),
    ("..LM....",
     "........",
     ".....ML.",
     "LM...D..",
     "........",
     "...LM...",
     "....D...",
     "........"),
    (".LM.....",
     "........",
     "......MD",
     "........",
     "MM......",
     "........",
     "....MD..",
     "........"),
    (".MD.....",
     "........",
     "........",
     "......DD",
     "........",
     "........",
     "...DD...",
     "........"),
]


def wither_dust(u, t, X, Y):
    """Dry dust off a withered body."""
    img = blank(16)
    colors = {"K": K, "D": D, "M": M, "L": L, "W": W}
    for y, row in enumerate(DUST[int(round(t)) % len(DUST)]):
        for x, texel in enumerate(row):
            if texel != ".":
                img[y + 4, x + 4] = colors[texel]
    return img


def garden_petal(u, t, X, Y):
    """A cupped petal, notched at its tip, rocking and turning over as it comes down."""
    img = blank(16)
    turn = 0.4 + TAU * 0.4 * u
    squash = (1.0, 0.7, 0.35, 0.7, 1.0, 0.7)[t % 6]
    body = [(-1.0, -3.6), (0, -2.7), (1.0, -3.6), (2.6, -1.6), (2.3, 1.2), (0, 3.6), (-2.3, 1.2), (-2.6, -1.6)]
    img[poly(X, Y, rot(body, 8, 8, turn, 1.0, squash))] = M
    lit = [(-1.0, -3.6), (0, -2.7), (0, 2.0), (-2.0, 0.8), (-2.6, -1.6)]
    img[poly(X, Y, rot(lit, 8, 8, turn, 1.0, squash))] = L if t % 6 != 2 else D
    heart = [(0, 0.6), (1.1, 1.6), (0, 3.6), (-1.1, 1.6)]
    img[poly(X, Y, rot(heart, 8, 8, turn, 1.0, squash)) & (img > 0)] = D
    return outline(img)


def foam_ball(img, X, Y, cx, cy, r):
    """One round puff of foam: bright where the light falls, shaded underneath, in grays the game tints."""
    if r < 0.7:
        return
    body = disc(X, Y, cx, cy, r)
    img[body] = D
    img[body & disc(X, Y, cx - r * 0.12, cy - r * 0.2, r * 0.95)] = M
    img[body & disc(X, Y, cx - r * 0.2, cy - r * 0.34, r * 0.84)] = L
    img[body & disc(X, Y, cx - r * 0.26, cy - r * 0.44, r * 0.62)] = W


def foam_puff(u, t, X, Y):
    """A single puff that swells at once, then shrinks to a fleck."""
    img = blank(16)
    foam_ball(img, X, Y, 8, 8, (4.6, 6.2, 6.6, 6.2, 5.4, 4.4, 3.2, 2.0)[t])
    return img


# The puffs of a clump, back to front: where they sit, how they part, their radius and the share of the life they last
CLUMP = [(-5.0, -3.0, 6.0, 0.85), (5.5, -2.0, 5.4, 1.0), (0.5, -6.0, 5.0, 0.75), (-7.0, 4.0, 4.6, 0.95), (1.0, 3.0, 7.0, 0.9),
         (8.0, 5.0, 4.0, 0.7)]


def foam_cluster(u, t, X, Y):
    """A clump of puffs that swells, comes apart and shrinks, one after another."""
    img = blank(32)
    part = 0.8 + 0.55 * ease_out(u)
    for x, y, r, last in CLUMP:
        swell = min(1.0, 0.7 + u * 3.0) * max(0.0, 1.0 - max(0.0, u - 0.25) / last)
        foam_ball(img, X, Y, 16 + x * part, 17 + y * part, r * swell)
    return img


# name: (draw, frame size, frames, palette)
STRIPS = {
    "air_streak": (air_streak, 64, 6, "air"),
    "air_curl": (air_curl, 16, 7, "air"),
    "air_ring": (air_ring, 64, 8, "air"),
    "air_burst": (air_burst, 64, 8, "air"),
    "silk_streak": (silk_streak, 64, 6, "silk"),
    "silk_curl": (silk_curl, 16, 6, "silk"),
    "silk_ring": (silk_ring, 64, 8, "silk"),
    "silk_burst": (silk_burst, 64, 8, "silk"),
    "verdant_streak": (verdant_streak, 64, 6, "verdant"),
    "verdant_leaf": (verdant_leaf, 16, 6, "verdant"),
    "verdant_ring": (verdant_ring, 64, 8, "verdant"),
    "verdant_burst": (verdant_burst, 64, 8, "verdant"),
    "stone_burst": (stone_burst, 64, 8, "stone"),
    "flint_chip": (flint_chip, 16, 6, "stone"),
    "ritual_rune": (ritual_rune, 32, 8, "soul"),
    "ritual_tablet": (ritual_tablet, 32, 8, "tablet"),
    "ritual_halo": (ritual_halo, 64, 9, "soul"),
    "ritual_shock": (ritual_shock, 64, 8, "crown"),
    "ritual_wave": (ritual_wave, 32, 7, "crown"),
    "ritual_seal": (ritual_seal, 32, 8, "crown"),
    "soul_mote": (soul_mote, 16, 7, "soul"),
    "soul_wisp": (soul_wisp, 32, 8, "soul"),
    "soul_column": (soul_column, 32, 8, "soul"),
    "soul_flare": (soul_flare, 64, 8, "soul"),
    "bone_dust": (bone_dust, 16, 6, "bone"),
    "crystal_mote": (crystal_mote, 16, 6, "facet"),
    "crystal_sparkle": (crystal_sparkle, 8, 6, "glint"),
    "fungal_spore": (fungal_spore, 16, 6, "spore"),
    "metal_glint": (metal_glint, 16, 5, "steel"),
    "static_arc": (static_arc, 16, 5, "arc"),
    "drift_fluff": (drift_fluff, 16, 6, "fluff"),
    "wither_dust": (wither_dust, 16, 6, "chaff"),
    "garden_petal": (garden_petal, 16, 6, "chaff"),
    "foam_puff": (foam_puff, 16, 8, "foam"),
    "foam_cluster": (foam_cluster, 32, 8, "foam"),
}


# Strips whose lone texels are meant
AS_DRAWN = {"crystal_sparkle"}


def render(name):
    draw, size, frames, palette = STRIPS[name]
    swatches = np.zeros((9, 4), np.uint8)
    for i, color in enumerate(PALETTES[palette]):
        swatches[i + 1] = tuple(int(color[k:k + 2], 16) for k in (0, 2, 4)) + (255,)
    X, Y = grid(size)
    strip = np.zeros((size, size * frames, 4), np.uint8)
    for t in range(frames):
        img = draw(t / frames, t, X, Y)
        if name not in AS_DRAWN:
            img = clean(img)
        if img.max() >= 1 + len(PALETTES[palette]):
            raise ValueError(f"{name} uses a swatch its palette {palette} has not got")
        if not img.any():
            raise ValueError(f"{name} frame {t} is empty")
        strip[:, t * size:(t + 1) * size] = swatches[img]
    return Image.fromarray(strip, "RGBA")


def sheet(target):
    strips = {name: render(name) for name in STRIPS}
    scale, pad = 3, 6
    width = max(s.width for s in strips.values()) * scale + 2 * pad
    height = sum(s.height * scale + pad for s in strips.values()) + pad
    out = Image.new("RGBA", (width, height), (58, 62, 70, 255))
    y = pad
    for strip in strips.values():
        big = strip.resize((strip.width * scale, strip.height * scale), Image.NEAREST)
        out.alpha_composite(big, (pad, y))
        y += big.height + pad
    out.save(target)


def main():
    if "--sheet" in sys.argv:
        sheet(sys.argv[sys.argv.index("--sheet") + 1])
        return 0
    check = "--check" in sys.argv
    stale = []
    os.makedirs(OUT_DIR, exist_ok=True)
    for name in STRIPS:
        image = render(name)
        target = os.path.join(OUT_DIR, name + ".png")
        if check:
            if not os.path.exists(target) or np.any(np.asarray(Image.open(target).convert("RGBA")) != np.asarray(image)):
                stale.append(name)
        else:
            image.save(target, optimize=True)
    if stale:
        print("differs: " + ", ".join(stale))
    return 1 if stale else 0


if __name__ == "__main__":
    sys.exit(main())
