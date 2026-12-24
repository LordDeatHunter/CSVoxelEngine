"""Drawing kit of the spell effect strips: the texel grid, hashes and periodic noise, shape masks, the Pixel
Composer noise fields and the cleanup passes. Used by arcana_fx_bodies.py, arcana_fx_impacts.py and
generate-arcana-fx.py; nothing here writes a file.

A frame is a square array of palette indices: 0 empty, K D M L W the aspect's ramp from deep shade to glint,
INK the shared outline color, X1 and X2 two extra swatches a strip may name (smoke, dust, bone).
"""
import math
import os

import numpy as np
from PIL import Image

K, D, M, L, W, INK, X1, X2 = 1, 2, 3, 4, 5, 6, 7, 8
TAU = math.tau
FIELD_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "arcana-fx-src")
FIELD_SIZE, FIELD_FRAMES = 64, 32
_fields = {}


def grid(n):
    y, x = np.mgrid[0:n, 0:n]
    return x + 0.5, y + 0.5


def blank(n):
    return np.zeros((n, n), np.int64)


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


# ---- shape masks ------------------------------------------------------------------------------------------------

def seg(X, Y, x0, y0, x1, y1):
    """Distance of every texel to a segment."""
    dx, dy = x1 - x0, y1 - y0
    length2 = dx * dx + dy * dy or 1e-9
    u = np.clip(((X - x0) * dx + (Y - y0) * dy) / length2, 0, 1)
    return np.hypot(X - (x0 + u * dx), Y - (y0 + u * dy))


def path(X, Y, points):
    """Distance of every texel to a polyline."""
    near = np.full(X.shape, 999.0)
    for a, b in zip(points, points[1:]):
        near = np.minimum(near, seg(X, Y, *a, *b))
    return near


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


def rot(points, cx, cy, angle, scale=1.0, squash=1.0):
    """Turns points round the origin, then scales (squash narrows the turned x axis) and moves them to (cx, cy)."""
    c, s = math.cos(angle), math.sin(angle)
    return [(cx + (x * squash * c - y * s) * scale, cy + (x * squash * s + y * c) * scale) for x, y in points]


def disc(X, Y, cx, cy, r, squash=1.0):
    return (X - cx) ** 2 + ((Y - cy) / squash) ** 2 <= r * r


def ring(X, Y, cx, cy, r, width, squash=1.0):
    d = np.hypot(X - cx, (Y - cy) / squash)
    return np.abs(d - r) <= width / 2


def angle_of(X, Y, cx, cy):
    return np.arctan2(Y - cy, X - cx)


def dashes(X, Y, cx, cy, count, fill, turn=0.0):
    """Angular mask: count dashes around the center, each covering fill (0..1) of its sector."""
    a = (angle_of(X, Y, cx, cy) / TAU + turn) % 1.0
    return (a * count) % 1.0 < fill


def spiral(cx, cy, r0, r1, a0, turns, steps=14):
    """Points of a spiral from radius r0 at angle a0 to radius r1 after the given turns."""
    return [(cx + math.cos(a0 + turns * TAU * u) * (r0 + (r1 - r0) * u),
             cy + math.sin(a0 + turns * TAU * u) * (r0 + (r1 - r0) * u)) for u in (i / steps for i in range(steps + 1))]


def fade(age, steps=(W, L, M, D)):
    """A swatch that steps down as age goes 0 -> 1."""
    return steps[max(0, min(len(steps) - 1, int(age * len(steps))))]


def ease_out(u, power=2.0):
    return 1 - (1 - min(1.0, max(0.0, u))) ** power


def shade(img, mask, value, levels):
    """Paints mask in steps: levels is ((threshold, swatch), ...) rising; the highest threshold under value wins."""
    for level, color in levels:
        img[mask & (value > level)] = color


def outline(img, color=INK):
    """Rims every drawn shape with a one-texel edge of color (the ink) on the empty texels beside it (4-connected),
    so it keeps its silhouette against sky and grass alike."""
    solid = img > 0
    near = np.zeros_like(solid)
    near[1:, :] |= solid[:-1, :]
    near[:-1, :] |= solid[1:, :]
    near[:, 1:] |= solid[:, :-1]
    near[:, :-1] |= solid[:, 1:]
    img[near & ~solid] = color
    return img


# ---- cleanup ----------------------------------------------------------------------------------------------------

def _neighbors(solid, wrap):
    if wrap:
        return sum(np.roll(np.roll(solid, dy, 0), dx, 1) for dy in (-1, 0, 1) for dx in (-1, 0, 1) if dx or dy)
    padded = np.pad(solid, 1)
    return sum(np.roll(np.roll(padded, dy, 0), dx, 1) for dy in (-1, 0, 1) for dx in (-1, 0, 1)
               if dx or dy)[1:-1, 1:-1]


def clean(img, least=1, wrap=False):
    """Removes painted texels with fewer than `least` painted neighbors (8-connected): no frame holds a lone
    speck. With wrap the strip's frame edges count as joined, for tiles."""
    out = img.copy()
    out[(img > 0) & (_neighbors(img > 0, wrap) < least)] = 0
    return out


def settle(img, rounds=2, wrap=True):
    """A majority pass over the eight neighbors: a texel that fewer than three neighbors agree with takes the
    commonest swatch around it. Turns thresholded noise into clean stepped shapes."""
    levels = [int(v) for v in np.unique(img)]
    for _ in range(rounds):
        pad = img if wrap else np.pad(img, 1, mode="edge")
        stack = np.stack([np.roll(np.roll(pad, dy, 0), dx, 1) for dy in (-1, 0, 1) for dx in (-1, 0, 1) if dx or dy])
        if not wrap:
            stack = stack[:, 1:-1, 1:-1]
        counts = np.stack([(stack == level).sum(0) for level in levels])
        same = (stack == img[None]).sum(0)
        img = np.where(same >= 3, img, np.array(levels)[counts.argmax(0)])
    return img


# ---- the Pixel Composer fields ----------------------------------------------------------------------------------

def field(name):
    """The frames of tools/arcana-fx-src/<name>.png as floats in 0..1, shaped (frames, 64, 64)."""
    if name not in _fields:
        strip = np.asarray(Image.open(os.path.join(FIELD_DIR, name + ".png")).convert("L"), np.float64)
        frames = np.stack([strip[:, i * FIELD_SIZE:(i + 1) * FIELD_SIZE] for i in range(FIELD_FRAMES)])
        low, high = np.percentile(frames, 2), np.percentile(frames, 98)
        _fields[name] = np.clip((frames - low) / (high - low), 0, 1)
    return _fields[name]


def _at(frames, position):
    position = min(max(position, 0.0), FIELD_FRAMES - 1.0)
    first = int(position)
    second = min(first + 1, FIELD_FRAMES - 1)
    return frames[first] * (1 - (position - first)) + frames[second] * (position - first)


def _crossfade(a, b, weight):
    """Blends b in over a by weight, keeping the contrast a plain mix would lose in the middle."""
    mixed = a * (1 - weight) + b * weight
    return 0.5 + (mixed - 0.5) / np.sqrt((1 - weight) ** 2 + weight ** 2)


def looped(name, t, span=16.0):
    """The field at loop phase t in [0, 1): `span` source frames per lap, the lap's end faded into its start,
    so frame t = 1 would equal frame t = 0."""
    frames = field(name)
    return np.clip(_crossfade(_at(frames, span + t * span), _at(frames, t * span), t), 0, 1)


def tiled(canvas, axis):
    """Halves a canvas along an axis into a seamless tile: its far half faded into its near half."""
    half = canvas.shape[axis] // 2
    weight = (np.arange(half) + 0.5) / half
    weight = weight[:, None] if axis == 0 else weight[None, :]
    far = canvas[half:] if axis == 0 else canvas[:, half:]
    near = canvas[:half] if axis == 0 else canvas[:, :half]
    return np.clip(_crossfade(far, near, weight), 0, 1)


def wrapped(tile, X, Y):
    """Reads a tile at the grid's texels, repeating it both ways: a tiling strip stays a function of position."""
    return tile[np.floor(Y).astype(np.int64) % tile.shape[0], np.floor(X).astype(np.int64) % tile.shape[1]]


def soften(values, radius=1, wrap=True):
    """A box average over (2 radius + 1) squared texels."""
    pad = values if wrap else np.pad(values, radius, mode="edge")
    total = sum(np.roll(np.roll(pad, dy, 0), dx, 1) for dy in range(-radius, radius + 1)
                for dx in range(-radius, radius + 1))
    total = total if wrap else total[radius:-radius, radius:-radius]
    return total / (2 * radius + 1) ** 2
