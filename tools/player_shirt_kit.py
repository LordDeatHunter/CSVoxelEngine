"""What the player's shirts are built with (generate-player-shirts.py): closed boxes, tapered blocks and cut-out plates in
the body's own units, a cloth painter that shades folds from the upper left, and the two files a style is made of (the
paint in the body's UV layout and the .bbmodel with its skin embedded). Writes nothing by itself.

Units: 16 to a block, y up, the player faces -Z, +X is its right. Every face is painted at four texels a unit on its own
patch of the skin, from its real place on the body, so a fold runs on from the paint over the model.
"""
import base64
import io
import json
import math
import uuid

import numpy as np
from PIL import Image

DENSITY = 4
PIVOTS = {
    "Torso": (0, 12, 0), "UpperArmL": (-5.6, 21.2, 0), "UpperArmR": (5.6, 21.2, 0),
    "ForearmL": (-5.6, 15.2, 0), "ForearmR": (5.6, 15.2, 0), "ThighL": (-1.6, 12, 0), "ThighR": (1.6, 12, 0),
    "Skirt": (0, 12, 0),
}
# The body's boxes and where player.bbmodel keeps their faces: north, east, south, west, up, down as (u, v, w, h)
BODY = {
    "Torso": ((-4, 12, -2), (4, 22, 2)),
    "UpperArmL": ((-7.2, 15.2, -1.6), (-4, 21.2, 1.6)), "UpperArmR": ((4, 15.2, -1.6), (7.2, 21.2, 1.6)),
    "ForearmL": ((-7.2, 9.2, -1.6), (-4, 15.2, 1.6)), "ForearmR": ((4, 9.2, -1.6), (7.2, 15.2, 1.6)),
}
SKIN_SIZE = (224, 176)
# Where the front of the torso can bend: the axis and the places on it
BENDS = ((1, (15, 17, 19, 21)), (0, (-2, 0, 2)))


def _limb(u, v):
    return {"E": (u, v, 12, 24), "N": (u + 12, v, 12, 24), "W": (u + 24, v, 12, 24), "S": (u + 36, v, 12, 24),
            "U": (u, v + 24, 12, 12), "D": (u + 12, v + 24, 12, 12)}


BODY_UV = {
    "Torso": {"E": (0, 64, 16, 40), "N": (16, 64, 32, 40), "W": (48, 64, 16, 40), "S": (64, 64, 32, 40),
              "U": (64, 48, 32, 16), "D": (96, 48, 32, 16)},
    "UpperArmL": _limb(0, 104), "UpperArmR": _limb(48, 104), "ForearmL": _limb(0, 140), "ForearmR": _limb(48, 140),
}


# ---- materials: eight shades each, 4 the middle one ------------------------------------------------

def ramp(text):
    return np.array([[int(c[i:i + 2], 16) for i in (0, 2, 4)] for c in text.split()], dtype=np.uint8)


TINT = np.array([[g, g, g] for g in (72, 94, 116, 138, 160, 182, 204, 228)], dtype=np.uint8)
# The player's second color: pure blue, on the same scale
ACCENT = np.array([[0, 0, g] for g in (72, 94, 116, 138, 160, 182, 204, 228)], dtype=np.uint8)
LINEN = ramp("6f665e 8b8175 a69b8b bfb4a0 d3c9b4 e2d9c6 ede6d6 f6f1e6")
LEATHER = ramp("2c1c16 3f291d 553826 6e4a30 87603d a0774d b78f62 cba97c")
BRASS = ramp("4a3518 664a20 86652c a5823a c09c4c d6b766 e8d088 f5e6b0")
HORN = ramp("5a4a3e 786453 97816b b39c82 c8b498 d9c8ae e6d9c3 f1e8d6")


# ---- faces ---------------------------------------------------------------------------------------

class Face:
    """A flat patch seen from outside: its corners top left, top right, bottom right, bottom left, an optional outline
    inside them (for a plate cut to a shape), and its paint."""

    def __init__(self, corners, paint, outline=None):
        self.corners = [np.array(c, dtype=float) for c in corners]
        self.paint = paint
        self.outline = None if outline is None else [np.array(p, dtype=float) for p in outline]

    @property
    def normal(self):
        tl, tr, br, bl = self.corners
        n = np.cross(bl - tl, br - tl) + np.cross(br - tl, tr - tl)
        return n / max(np.linalg.norm(n), 1e-9)

    def size(self):
        tl, tr, br, bl = self.corners
        wide = max(np.linalg.norm(tr - tl), np.linalg.norm(br - bl))
        tall = max(np.linalg.norm(bl - tl), np.linalg.norm(br - tr))
        return max(1, round(wide * DENSITY)), max(1, round(tall * DENSITY))

    def moved(self, move, flip=False):
        order = (1, 0, 3, 2) if flip else (0, 1, 2, 3)
        outline = self.outline and [move(p) for p in (reversed(self.outline) if flip else self.outline)]
        return Face([move(self.corners[i]) for i in order], self.paint, outline)


SIDES = {"N": (0, 0, -1), "S": (0, 0, 1), "E": (1, 0, 0), "W": (-1, 0, 0), "U": (0, 1, 0), "D": (0, -1, 0)}


def block(top, bottom, y0, y1, paint, skip=""):
    """A closed block whose top and bottom are level rectangles (x0, z0, x1, z1): a sleeve, a flared hem."""
    (tx0, tz0, tx1, tz1), (bx0, bz0, bx1, bz1) = top, bottom
    t = {"nw": (tx0, y1, tz0), "ne": (tx1, y1, tz0), "sw": (tx0, y1, tz1), "se": (tx1, y1, tz1)}
    b = {"nw": (bx0, y0, bz0), "ne": (bx1, y0, bz0), "sw": (bx0, y0, bz1), "se": (bx1, y0, bz1)}
    faces = {
        "N": (t["ne"], t["nw"], b["nw"], b["ne"]), "S": (t["sw"], t["se"], b["se"], b["sw"]),
        "E": (t["se"], t["ne"], b["ne"], b["se"]), "W": (t["nw"], t["sw"], b["sw"], b["nw"]),
        "U": (t["se"], t["sw"], t["nw"], t["ne"]), "D": (b["ne"], b["nw"], b["sw"], b["se"]),
    }
    return [Face(c, paint) for side, c in faces.items() if side not in skip]


def box(x0, y0, z0, x1, y1, z1, paint, skip=""):
    return block((x0, z0, x1, z1), (x0, z0, x1, z1), y0, y1, paint, skip)


def around(x, z, y0, y1, paint, flare=(0, 0), skip=""):
    """A band round the torso, x and z its half widths at the top; flare is what the bottom adds to them."""
    return block((-x, -z, x, z), (-x - flare[0], -z - flare[1], x + flare[0], z + flare[1]), y0, y1, paint, skip)


def sleeve(out, y0, y1, paint, flare=0.0, skip=""):
    """A tube round the right arm, out its distance from the arm's faces; flare is what the opening adds."""
    top = (4 - out, -1.6 - out, 7.2 + out, 1.6 + out)
    bottom = (4 - out - flare * 0.5, -1.6 - out - flare, 7.2 + out + flare, 1.6 + out + flare)
    return block(top, bottom, y0, y1, paint, skip)


def flap(top, bottom, y0, y1, paint):
    """Cloth over the right thigh, top and bottom its (inner x, outer x, half depth, corner x, corner z): the two outer
    corners are cut off, as a skirt's are."""
    def ring(inner, outer, z, cx, cz, y):
        return [np.array(p, dtype=float) for p in ((inner, y, -z), (outer - cx, y, -z), (outer, y, cz - z), (outer, y, z - cz),
                                                   (outer - cx, y, z), (inner, y, z))]
    high, low = ring(*top, y1), ring(*bottom, y0)
    faces = [Face([high[(i + 1) % 6], high[i], low[i], low[(i + 1) % 6]], paint) for i in range(6)]
    inner, outer, z = bottom[:3]
    faces.append(Face([(outer, y0, -z), (inner, y0, -z), (inner, y0, z), (outer, y0, z)], paint, low))
    return faces


def slanted(outline, degrees, z0, z1, paint):
    """A plate whose cloth, and so its texture, runs at an angle to the upright."""
    angle = math.radians(degrees)
    c, s = math.cos(angle), math.sin(angle)
    return turned(plate([(x * c + y * s, y * c - x * s) for x, y in outline], z0, z1, paint), degrees, "z", (0, 0, 0))


def plate(outline, z0, z1, paint, skip=""):
    """A flat piece cut to an outline of (x, y) points, z0 its front and z1 its back."""
    points = [(float(x), float(y)) for x, y in outline]
    area = sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(points, points[1:] + points[:1]))
    if area < 0:
        points.reverse()
    xs, ys = [p[0] for p in points], [p[1] for p in points]
    x0, x1, y0, y1 = min(xs), max(xs), min(ys), max(ys)
    faces = []
    if "N" not in skip:
        faces.append(Face([(x1, y1, z0), (x0, y1, z0), (x0, y0, z0), (x1, y0, z0)], paint,
                          [(x, y, z0) for x, y in reversed(points)]))
    if "S" not in skip:
        faces.append(Face([(x0, y1, z1), (x1, y1, z1), (x1, y0, z1), (x0, y0, z1)], paint, [(x, y, z1) for x, y in points]))
    if "R" in skip:
        return faces
    for (ax, ay), (bx, by) in zip(points, points[1:] + points[:1]):
        # Counterclockwise seen from behind: the rim face of an edge looks out to the edge's right
        faces.append(Face([(bx, by, z0), (ax, ay, z0), (ax, ay, z1), (bx, by, z1)], paint))
    return faces


def turned(faces, degrees, axis, at):
    """The faces turned about an axis (x, y or z) through a point."""
    angle, at = math.radians(degrees), np.array(at, dtype=float)
    c, s = math.cos(angle), math.sin(angle)
    turn = {"x": [[1, 0, 0], [0, c, -s], [0, s, c]], "y": [[c, 0, s], [0, 1, 0], [-s, 0, c]],
            "z": [[c, -s, 0], [s, c, 0], [0, 0, 1]]}[axis]
    turn = np.array(turn)
    return [f.moved(lambda p: turn @ (p - at) + at) for f in faces]


def mirrored(faces):
    """The faces on the body's other side."""
    return [f.moved(lambda p: p * np.array([-1.0, 1.0, 1.0]), flip=True) for f in faces]


# ---- paint ---------------------------------------------------------------------------------------

class Patch:
    """The texels of one face: x, y, z their places on the body, side the way they look, h the coordinate across, left how
    it grows toward the viewer's left, u and v the shares across and down, ring the angle round the part."""

    def __init__(self, corners, wide, tall, axis):
        tl, tr, br, bl = [np.array(c, dtype=float) for c in corners]
        u, v = np.meshgrid((np.arange(wide) + 0.5) / wide, (np.arange(tall) + 0.5) / tall)
        u3, v3 = u[..., None], v[..., None]
        at = (tl * (1 - u3) + tr * u3) * (1 - v3) + (bl * (1 - u3) + br * u3) * v3
        self.x, self.y, self.z = at[..., 0], at[..., 1], at[..., 2]
        n = np.cross(bl - tl, br - tl) + np.cross(br - tl, tr - tl)
        n = n / max(np.linalg.norm(n), 1e-9)
        self.side = max(SIDES, key=lambda s: float(np.dot(n, SIDES[s])))
        self.u, self.v = u, v
        self.w, self.h_units = np.linalg.norm(tr - tl), np.linalg.norm(bl - tl)
        self.h = self.z if self.side in "EW" else self.x
        self.left = {"N": 1, "S": -1, "E": 1, "W": -1, "U": 1, "D": 1}[self.side]
        self.cx, self.cz = axis
        self.ring = np.arctan2(self.z - self.cz, self.x - self.cx)
        self.shape = u.shape

    def shifted(self, across, up):
        """The same texels moved toward the viewer's left and up, for reading a slope."""
        other = object.__new__(Patch)
        other.__dict__.update(self.__dict__)
        move = across * self.left
        other.h = self.h + move
        if self.side in "EW":
            other.z = self.z + move
        else:
            other.x = self.x + move
        other.y = self.y + up
        other.ring = np.arctan2(other.z - self.cz, other.x - self.cx)
        return other


def _hash(ix, iy, seed):
    n = (ix * 374761393 + iy * 668265263 + seed * 1274126177) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((n ^ (n >> 16)) & 0xFFFF) / 65535.0


def noise(a, b, seed):
    """Smooth noise from -1 to 1, one bump a unit of a and b."""
    ia, ib = np.floor(a).astype(np.int64), np.floor(b).astype(np.int64)
    fa, fb = a - ia, b - ib
    fa, fb = fa * fa * (3 - 2 * fa), fb * fb * (3 - 2 * fb)
    top = _hash(ia, ib, seed) * (1 - fa) + _hash(ia + 1, ib, seed) * fa
    low = _hash(ia, ib + 1, seed) * (1 - fa) + _hash(ia + 1, ib + 1, seed) * fa
    return (top * (1 - fb) + low * fb) * 2 - 1


def bump(distance, width):
    share = np.clip(1 - (distance / width) ** 2, 0, 1)
    return share * share


def crease(sides, a, b, width=0.9, depth=1.0):
    """A fold that stands up along the line from a to b, points of (across, y), on the named sides of the body."""
    def height(t):
        if t.side not in sides:
            return 0.0
        ax, ay = a
        dx, dy = b[0] - ax, b[1] - ay
        along = np.clip(((t.h - ax) * dx + (t.y - ay) * dy) / (dx * dx + dy * dy), 0, 1)
        away = np.hypot(t.h - ax - along * dx, t.y - ay - along * dy)
        # It thins out toward its far end
        return depth * (1 - 0.55 * along) * bump(away, width * (1 - 0.35 * along))
    return height


def gather(y, width=0.8, depth=1.0, slope=0.5, phase=0.0, turns=1):
    """A fold that goes round a sleeve or a hem at height y, higher on one side, fuller on the other."""
    def height(t):
        line = y + slope * np.sin(t.ring * turns + phase)
        return depth * (0.65 + 0.35 * np.cos(t.ring + phase * 1.7)) * bump(np.abs(t.y - line), width)
    return height


def tidy(level):
    """Gives a texel that no neighbor shares its shade with the shade most of them have."""
    padded = np.pad(level, 1, mode="edge")
    near = np.stack([padded[:-2, 1:-1], padded[2:, 1:-1], padded[1:-1, :-2], padded[1:-1, 2:]])
    alone = (near != level).all(axis=0)
    return np.where(alone, np.sort(near, axis=0)[1], level)


def cloth(base=4.2, folds=(), seed=0, material=TINT, patchy=0.55, grain=(1.5, 2.2), relief=3.6, weave=None, over=(), shade=None):
    """Matte cloth: a broad light from the upper left, folds shaded by their slope, uneven patches that lie along the cloth.
    weave adds a pattern in shades, over lays trims (see trim) on top, shade adds shadows cast on it."""
    def paint(t):
        level = np.full(t.shape, float(base))
        if t.side in "NSEW":
            level += 0.45 * bump(np.abs(t.u - 0.3), 0.45) - 0.7 * np.clip((t.u - 0.72) / 0.28, 0, 1)
            level += {"N": 0.15, "S": -0.1, "E": -0.25, "W": 0.05}[t.side]
        elif t.side == "U":
            level += 0.6
        else:
            level -= 1.8
        level += patchy * noise(t.h / grain[0] + 7.3, t.y / grain[1] + 3.1 + 11 * "NSEWUD".index(t.side), seed)
        if t.side in "NSEW" and folds:
            here = sum(f(t) for f in folds)
            there = t.shifted(0.32, 0.32)
            level += relief * (here - sum(f(there) for f in folds))
        if shade is not None:
            level += shade(t)
        level = tidy(np.clip(np.rint(level), 0, 7).astype(int))
        if weave is not None:
            level = np.clip(level + np.rint(weave(t)).astype(int), 0, 7)
        colors = np.zeros(t.shape + (4,), dtype=np.uint8)
        colors[..., :3] = material[level]
        colors[..., 3] = 255
        for lay in over:
            lay(t, level, colors)
        return colors
    return paint


def trim(where, material=TINT, tone=None, step=0):
    """Paints the texels where(t) names: at one shade, or the cloth's own moved by step."""
    def lay(t, level, colors):
        mask = np.broadcast_to(where(t), t.shape)
        shades = np.full(t.shape, tone) if tone is not None else np.clip(level + step, 0, 7)
        colors[mask, :3] = material[shades][mask]
        colors[mask, 3] = 255
    return lay


def bare(where):
    """Leaves the texels where(t) names to the skin under the paint."""
    def lay(t, level, colors):
        colors[np.broadcast_to(where(t), t.shape)] = 0
    return lay


def ribs(period=3, lit=1):
    """Knit ribs down the cloth: a dark gap and a lit cord, whole texels wide."""
    def weave(t):
        texel = np.floor(t.h * DENSITY + 400).astype(int) % period
        return np.where(texel == 0, -1, 0) + np.where(texel == period - 1, lit, 0)
    return weave


def cables(period=10):
    """Aran wool: plaits running down between plain panels, each with a dark groove on both sides."""
    def weave(t):
        if t.side not in "NSEW":
            return np.zeros(t.shape)
        a = np.floor(t.h * DENSITY + 400 + period // 2).astype(int) % period
        b = np.floor(t.y * DENSITY).astype(int)
        plait = (a >= 1) & (a <= 4)
        strand = (b + np.where((b // 4) % 2 == 0, a, -a)) % 4
        return np.where((a == 0) | (a == 5), -2, 0) + np.where(plait & (strand == 0), -1, 0)
    return weave


# ---- files ---------------------------------------------------------------------------------------

def body_paint(paints):
    """The paint over the body's skin: paints is a painter per body part. The engine shows a cube's texture mirrored, so
    each side is laid out from the viewer's right to left."""
    skin = np.zeros((SKIN_SIZE[1], SKIN_SIZE[0], 4), dtype=np.uint8)
    for part, paint in paints.items():
        (x0, y0, z0), (x1, y1, z1) = BODY[part]
        for face, side in zip(box(x0, y0, z0, x1, y1, z1, paint), "NSEWUD"):
            u, v, wide, tall = BODY_UV[part][side]
            patch = Patch(face.corners, wide, tall, ((x0 + x1) / 2, 0))
            skin[v:v + tall, u:u + wide] = paint(patch)[:, ::-1]
    return Image.fromarray(skin, "RGBA")


def _triangles(points, normal):
    """Splits a simple outline into triangles, clipping ears."""
    drop = int(np.argmax(np.abs(normal)))
    axes = [a for a in range(3) if a != drop]
    flat = [(p[axes[0]], p[axes[1]]) for p in points]

    def cross(a, b, c):
        return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])

    turn = sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(flat, flat[1:] + flat[:1]))
    left, found = list(range(len(flat))), []
    while len(left) > 3:
        for k in range(len(left)):
            i, j, m = left[k - 1], left[k], left[(k + 1) % len(left)]
            bend = cross(flat[i], flat[j], flat[m]) * turn
            if abs(bend) <= 1e-9:
                left.pop(k)  # a point on a straight edge
                break
            if bend < 0:
                continue
            # A point on the rim of the ear counts too: the outline comes back to it from the other side
            inside = any(all(cross(flat[p], flat[q], flat[o]) * turn > -1e-9 for p, q in ((i, j), (j, m), (m, i)))
                         for o in left if o not in (i, j, m))
            if not inside:
                found.append((i, j, m))
                left.pop(k)
                break
        else:
            raise ValueError("an outline crosses itself")
    return found + [tuple(left)]


def _cut(polygon, axis, at):
    """The parts of a polygon of (place, uv) to either side of the plane where an axis is at."""
    low, high = [], []
    for (p, puv), (q, quv) in zip(polygon, polygon[1:] + polygon[:1]):
        a, b = p[axis] - at, q[axis] - at
        if a <= 1e-6:
            low.append((p, puv))
        if a >= -1e-6:
            high.append((p, puv))
        if min(a, b) < -1e-6 and max(a, b) > 1e-6:
            share = a / (a - b)
            middle = (p + (q - p) * share, tuple(s + (e - s) * share for s, e in zip(puv, quv)))
            low.append(middle)
            high.append(middle)
    return [part for part in (low, high) if len(part) > 2 and any(abs(p[axis] - at) > 1e-6 for p, _ in part)]


def bendable(polygon):
    """A polygon of the torso's front cut along the rows and columns where the cloth bends over a bust (BENDS), so that every
    face beside it has the same points on their shared edge. Rows first: a flared face's texture runs level."""
    if min(p[2] for p, _ in polygon) >= 0:
        return [polygon]
    pieces = [polygon]
    for axis, places in BENDS:
        for at in places:
            pieces = [part for piece in pieces for part in _cut(piece, axis, at)]
    fans = [[[piece[0], piece[i - 1], piece[i]] for i in range(2, len(piece))] if len(piece) > 4 else [piece] for piece in pieces]
    return [face for fan in fans for face in fan]


def _pack(sizes):
    """Shelves of patches with a texel of space round each, in the smallest square they fit."""
    order = sorted(range(len(sizes)), key=lambda i: (-sizes[i][1], -sizes[i][0], i))
    for side in (32, 64, 96, 128, 160, 192, 224, 256, 320, 384):
        places, x, y, shelf = {}, 0, 0, 0
        for i in order:
            wide, tall = sizes[i][0] + 2, sizes[i][1] + 2
            if x + wide > side:
                x, y, shelf = 0, y + shelf, 0
            if wide > side or y + tall > side:
                break
            places[i] = (x + 1, y + 1)
            x, shelf = x + wide, max(shelf, tall)
        else:
            return side, places
    raise ValueError("the skin is too large")


def model(name, parts):
    """The .bbmodel text of a style: parts maps a body part to its faces."""
    def new_id(*key):
        return str(uuid.uuid5(uuid.NAMESPACE_URL, "/".join(("player-shirt", name) + tuple(map(str, key)))))

    every = [(part, face) for part, faces in parts.items() for face in faces]
    sizes = [face.size() for _, face in every]
    side, places = _pack(sizes)
    skin = np.zeros((side, side, 4), dtype=np.uint8)
    elements, groups = [], []
    for part, faces in parts.items():
        pivot = np.array(PIVOTS[part], dtype=float)
        vertices, polygons = {}, {}
        for index, (owner, face) in enumerate(every):
            if owner != part:
                continue
            (wide, tall), (u, v) = sizes[index], places[index]
            patch = Patch(face.corners, wide, tall, (pivot[0], 0))
            pixels = face.paint(patch)
            pixels[..., 3] = 255
            skin[v - 1:v + tall + 1, u - 1:u + wide + 1] = np.pad(pixels, ((1, 1), (1, 1), (0, 0)), mode="edge")
            corners = [(face.corners[i], (u + a * wide, v + b * tall)) for i, a, b in ((0, 0, 0), (3, 0, 1), (2, 1, 1), (1, 1, 0))]
            pieces = [corners]
            if face.outline is not None:
                tl, tr, _, bl = face.corners
                across, down = tr - tl, bl - tl
                points = [(p, (u + wide * np.dot(p - tl, across) / np.dot(across, across),
                               v + tall * np.dot(p - tl, down) / np.dot(down, down))) for p in face.outline]
                pieces = [[points[i] for i in three] for three in _triangles(face.outline, face.normal)]
            if part == "Torso":
                pieces = [bent for piece in pieces for bent in bendable(piece)]
            for k, piece in enumerate(pieces):
                ids = []
                for at, uv in piece:
                    ids.append(f"v{len(vertices)}")
                    vertices[ids[-1]] = [round(float(c), 4) for c in at - pivot]
                polygons[f"f{index}_{k}"] = {"uv": {i: [round(float(c), 4) for c in uv] for i, (_, uv) in zip(ids, piece)},
                                             "vertices": ids, "texture": 0}
        element = new_id(part, "mesh")
        elements.append({"name": part, "type": "mesh", "uuid": element, "origin": list(PIVOTS[part]), "rotation": [0, 0, 0],
                         "vertices": vertices, "faces": polygons})
        groups.append({"name": part, "origin": list(PIVOTS[part]), "rotation": [0, 0, 0], "uuid": new_id(part), "children": [element]})
    source = "data:image/png;base64," + base64.b64encode(png(Image.fromarray(skin, "RGBA"))).decode("ascii")
    return json.dumps({
        "meta": {"format_version": "4.10", "model_format": "free", "box_uv": False}, "name": name,
        "resolution": {"width": side, "height": side}, "elements": elements, "outliner": groups,
        "textures": [{"name": name + "_model.png", "id": "0", "uuid": new_id("texture"), "source": source}],
    }, separators=(",", ":"))


def png(image):
    out = io.BytesIO()
    image.save(out, "PNG", optimize=True)
    return out.getvalue()


# ---- checks --------------------------------------------------------------------------------------

NEAR = 0.035  # units: closer than this two faces on one plane flicker


def _covers(face, points):
    """Which of the points, on the face's plane, lie on it."""
    shape = face.outline if face.outline is not None else [face.corners[i] for i in (0, 3, 2, 1)]
    normal = face.normal
    found = np.zeros(len(points), dtype=bool)
    if (np.max(points, axis=0) < np.min(shape, axis=0) - 0.1).any() or (np.min(points, axis=0) > np.max(shape, axis=0) + 0.1).any():
        return found
    for three in _triangles(shape, normal) if len(shape) > 3 else [(0, 1, 2)]:
        a, b, c = (shape[i] for i in three)
        sides = [np.dot(np.cross(q - p, points - p), normal) for p, q in ((a, b), (b, c), (c, a))]
        found |= np.all([s > 1e-6 for s in sides], axis=0) | np.all([s < -1e-6 for s in sides], axis=0)
    return found


def _grid(face):
    patch = Patch(face.corners, 9, 9, (0, 0))
    return np.stack([patch.x, patch.y, patch.z], axis=-1).reshape(-1, 3)


def flickers(parts):
    """Pairs of faces that share a plane and overlap: within a part and its body box, and round the elbow and the shoulder,
    whose side faces turn in their own planes."""
    problems = []
    for part, faces in parts.items():
        solid = [("cloth", f) for f in faces]
        if part in BODY:
            (x0, y0, z0), (x1, y1, z1) = BODY[part]
            solid += [("body", f) for f in box(x0, y0, z0, x1, y1, z1, None)]
        for i, (_, a) in enumerate(solid):
            for kind, b in solid[i + 1:]:
                if abs(np.dot(a.normal, b.normal)) < 0.9995 or abs(np.dot(b.corners[0] - a.corners[0], a.normal)) > NEAR:
                    continue
                on_a, on_b = _grid(a), _grid(b)
                both = (_covers(a, on_a) & _covers(b, on_a)).any() or (_covers(b, on_b) & _covers(a, on_b)).any()
                if both:
                    problems.append(f"{part}: a face at {np.round(a.corners[0], 2)} and a {kind} face at {np.round(b.corners[0], 2)}")
    planes = {part: {round(float(f.corners[0][0]), 3) for f in faces if abs(f.normal[0]) > 0.9995}
              for part, faces in parts.items()}
    for upper, lower in (("UpperArmR", "ForearmR"), ("UpperArmL", "ForearmL")):
        for a in planes.get(upper, set()) | {BODY[upper][0][0], BODY[upper][1][0]}:
            for b in planes.get(lower, set()):
                if abs(a - b) <= NEAR:
                    problems.append(f"{upper} and {lower} both have a side at x {a}")
    return problems
