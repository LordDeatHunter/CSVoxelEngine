"""Shoe and sock making for tools/generate-player-shoes.py and generate-player-socks.py: lofted low-poly pieces, painted texel by texel where they stand.

A shoe is drawn once, as the player's R foot in model units (16 a block, y up, the toe toward -Z, the leg's box at
x 0..3.2), and mirrored for the L foot, so both share one texture. A piece is a loft: a row of rectangular sections along Z
(a sole, a toe) or along Y (a shaft, a cuff), with flat faces between them. Every face gets its own island in the texture at
TEXELS a unit, and a painter is asked for the color of each texel by the point it covers, so seams and stitches run on from
one face to the next.
"""
import json
import math
import uuid
from dataclasses import dataclass, field

from PIL import Image

TEXELS = 4
SHEET_WIDTH = 128
PIVOT = {"ShinR": (1.6, 6, 0), "ShinL": (-1.6, 6, 0), "ThighR": (1.6, 12, 0), "ThighL": (-1.6, 12, 0)}
# Pieces closer than this in one plane flicker (a hundredth of a unit is under a millimeter)
CLEARANCE = 0.03


# ---- small vectors ----

def sub(a, b):
    return tuple(p - q for p, q in zip(a, b))


def dot(a, b):
    return sum(p * q for p, q in zip(a, b))


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def unit(a):
    length = math.sqrt(dot(a, a))
    return tuple(p / length for p in a)


def middle(points):
    return tuple(sum(p[i] for p in points) / len(points) for i in range(3))


# ---- shades ----

class Ramp(tuple):
    """The shades of one material, dark to light; at() clamps, so a painter may step past either end."""

    def at(self, step):
        shade = self[max(0, min(len(self) - 1, round(step)))]
        return shade if isinstance(shade, tuple) else (shade, shade, shade)


def _hash(x, y, z, seed):
    h = (x * 374761393 + y * 668265263 + z * 2147483647 + seed * 1274126177) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1103515245) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFF) / 0xFFFF


def noise(point, size, seed):
    """Smooth value noise 0..1 at a point; size is how far its patches reach along each axis."""
    cell = [p / s for p, s in zip(point, size)]
    base = [math.floor(c) for c in cell]
    ease = [(c - b) ** 2 * (3 - 2 * (c - b)) for c, b in zip(cell, base)]
    total = 0
    for corner in range(8):
        step = [corner >> i & 1 for i in range(3)]
        weight = math.prod(e if s else 1 - e for e, s in zip(ease, step))
        total += weight * _hash(*(b + s for b, s in zip(base, step)), seed)
    return total


# ---- faces ----

@dataclass
class Texel:
    """Where a texel lies: its point on the shoe, the way its face looks and how far it is from the face's edges."""
    x: float
    y: float
    z: float
    side: str       # front, back, in (toward the other foot), out, top or bottom
    slope: float    # the normal's y: 1 on level ground, 0 on a wall
    up: float       # to the face's upper (on a top face: its rear) edge
    down: float
    run: float      # along the face from its first edge, and what is left to its last one
    left: float

    @property
    def point(self):
        return self.x, self.y, self.z

    @property
    def rim(self):
        return min(self.up, self.down, self.run, self.left)


@dataclass
class Face:
    points: list
    paint: object
    normal: tuple = None
    uvs: list = None

    def frame(self):
        """The face's own axes: along it, and down it (on a top face: forward to the toe)."""
        n = self.normal
        if abs(n[0]) > 0.75:
            return (0, 0, 1), unit(sub((0, -1, 0), tuple(-n[1] * c for c in n)))
        across = unit(sub((1, 0, 0), tuple(n[0] * c for c in n)))
        down = cross(n, across)
        if (down[2] if abs(n[1]) > 0.35 else down[1]) > 0:
            down = tuple(-c for c in down)
        return across, down

    @property
    def side(self):
        n = self.normal
        if n[1] > 0.35:
            return "top"
        if n[1] < -0.8:
            return "bottom"
        if abs(n[0]) > abs(n[2]):
            return "out" if n[0] > 0 else "in"
        return "back" if n[2] > 0 else "front"


def _arch(z, x0, x1, y0, y1, cut=0):
    return [(x0, y0, z), (x1, y0, z), (x1, y1 - cut, z), (x1 - cut, y1, z), (x0 + cut, y1, z), (x0, y1 - cut, z)]


def _ring(y, x0, x1, z0, z1, cut):
    if not cut:
        return [(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)]
    return [(x0 + cut, y, z0), (x1 - cut, y, z0), (x1, y, z0 + cut), (x1, y, z1 - cut),
            (x1 - cut, y, z1), (x0 + cut, y, z1), (x0, y, z1 - cut), (x0, y, z0 + cut)]


@dataclass
class Shoe:
    pieces: list = field(default_factory=list)      # (name, faces)

    def _add(self, name, rings, paint, caps, skip):
        faces = []
        for a, b in zip(rings, rings[1:]):
            heart = middle(a + b)
            for i in range(len(a)):
                j = (i + 1) % len(a)
                faces.append(self._face([a[i], a[j], b[j], b[i]], paint, heart))
        heart = middle([p for ring in rings for p in ring])
        faces += [self._face(list(ring), paint, heart) for ring, open_ in zip((rings[0], rings[-1]), caps) if open_]
        self.pieces.append((name, [f for f in faces if f and f.side not in skip]))

    @staticmethod
    def _face(points, paint, heart):
        """The face through the points, turned away from the piece's heart; None where a loft closes to a line."""
        points = [p for i, p in enumerate(points) if math.dist(p, points[i - 1]) > 1e-6]
        if len(points) < 3:
            return None
        # An uncut corner leaves three points of a triangle in one line
        normal = max((cross(sub(points[i], points[0]), sub(points[j], points[0]))
                      for i in range(1, len(points)) for j in range(i + 1, len(points))), key=lambda n: dot(n, n))
        if dot(normal, sub(middle(points), heart)) < 0:
            points = points[::-1]
            normal = tuple(-c for c in normal)
        return Face(points, paint, unit(normal))

    def along(self, name, sections, paint, skip=(), caps=(True, True)):
        """A loft along Z, front to back: (z, x0, x1, y0, y1) each, and how far its upper corners are cut (none)."""
        self._add(name, [_arch(*section) for section in sections], paint, caps, skip)

    def rising(self, name, sections, paint, skip=(), caps=(True, True), cut=0):
        """A loft along Y, bottom to top: (y, x0, x1, z0, z1) each, its four edges cut that far."""
        self._add(name, [_ring(*section, cut) for section in sections], paint, caps, skip)

    def box(self, name, low, high, paint, skip=()):
        self.along(name, [(low[2], low[0], high[0], low[1], high[1]), (high[2], low[0], high[0], low[1], high[1])],
                   paint, skip)


# ---- texture ----

def _span(polygon, u):
    """Where the line at u enters and leaves a polygon of (u, v) corners."""
    hits = []
    for (u0, v0), (u1, v1) in zip(polygon, polygon[1:] + polygon[:1]):
        if min(u0, u1) <= u <= max(u0, u1) and u0 != u1:
            hits.append(v0 + (v1 - v0) * (u - u0) / (u1 - u0))
    return (min(hits), max(hits)) if hits else (min(v for _, v in polygon), max(v for _, v in polygon))


def _draw(face):
    """The face's island, and its corners in it (texels)."""
    along, down = face.frame()
    flat = [(dot(p, along), dot(p, down)) for p in face.points]
    u0, v0 = (math.floor(min(c[i] for c in flat) * TEXELS + 1e-6) / TEXELS for i in (0, 1))
    u1, v1 = (max(c[i] for c in flat) for i in (0, 1))
    width, height = (max(1, math.ceil((b - a) * TEXELS - 1e-6)) for a, b in ((u0, u1), (v0, v1)))
    lift = dot(face.points[0], face.normal)
    low, high = min(c[0] for c in flat), u1
    island = Image.new("RGBA", (width, height))
    for row in range(height):
        for column in range(width):
            u = min(max(u0 + (column + 0.5) / TEXELS, low + 1e-4), high - 1e-4)
            top, bottom = _span(flat, u)
            v = min(max(v0 + (row + 0.5) / TEXELS, top), bottom)
            point = [along[i] * u + down[i] * v + face.normal[i] * lift for i in range(3)]
            texel = Texel(*point, face.side, face.normal[1], v - top, bottom - v, u - low, high - u)
            island.putpixel((column, row), (*face.paint(texel), 255))
    return island, [((u - u0) * TEXELS, (v - v0) * TEXELS) for u, v in flat]


def _pack(islands):
    """Shelves of islands, tallest first, each with a border of its own edge texels against bleeding."""
    order = sorted(range(len(islands)), key=lambda i: (-islands[i].height, -islands[i].width, i))
    places, x, y, shelf = {}, 0, 0, 0
    for i in order:
        width, height = islands[i].width + 2, islands[i].height + 2
        if x + width > SHEET_WIDTH:
            x, y, shelf = 0, y + shelf, 0
        places[i] = (x + 1, y + 1)
        x, shelf = x + width, max(shelf, height)
    sheet = Image.new("RGBA", (SHEET_WIDTH, math.ceil((y + shelf) / 16) * 16))
    for i, (x, y) in places.items():
        for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1), (0, 0)):
            sheet.paste(islands[i], (x + dx, y + dy))
    return sheet, places


def texture(shoe):
    """Paints the shoe and gives every face its place in the sheet."""
    faces = [face for _, piece in shoe.pieces for face in piece]
    islands, corners = zip(*(_draw(face) for face in faces))
    shared = {}     # equal islands lie in the sheet once
    firsts = [shared.setdefault((i.size, i.tobytes()), n) for n, i in enumerate(islands)]
    unique = sorted(shared.values())
    sheet, places = _pack([islands[n] for n in unique])
    for n, face in enumerate(faces):
        x, y = places[unique.index(firsts[n])]
        face.uvs = [(round(x + u, 3), round(y + v, 3)) for u, v in corners[n]]
    return sheet


# ---- file ----

def _id(*names):
    return str(uuid.uuid5(uuid.NAMESPACE_URL, "/".join(("player-shoes", *names))))


def _element(style, group, name, faces, mirror):
    pivot = PIVOT[group]
    vertices, ids, drawn = {}, {}, {}
    for face in faces:
        keys = []
        for point in face.points:
            x, y, z = (round(p - o, 4) + 0.0 for p, o in zip((point[0] * mirror, *point[1:]), pivot))
            key = ids.setdefault((x, y, z), f"v{len(ids)}")
            vertices[key] = [x, y, z]
            keys.append(key)
        uv = {key: list(at) for key, at in zip(keys, face.uvs)}
        # The format knows triangles and quads: a face with cut corners is a fan of them
        for first in range(1, len(keys) - 1, 2):
            corners = [keys[0], *keys[first:first + 3]]
            drawn[f"f{len(drawn)}"] = {"uv": {key: uv[key] for key in corners},
                                       "vertices": corners if mirror > 0 else corners[::-1], "texture": 0}
    return {"name": name, "type": "mesh", "uuid": _id(style, group, name), "origin": list(pivot), "rotation": [0, 0, 0],
            "vertices": vertices, "faces": drawn}


def bbmodel(style, shoe, sheet, limb="Shin"):
    """The model's file, an element a line; what limb of the legs it is on."""
    elements, outliner = [], []
    for group, mirror in ((limb + "L", -1), (limb + "R", 1)):
        made = [_element(style, group, name, faces, mirror) for name, faces in shoe.pieces]
        elements += made
        outliner.append({"name": group, "origin": list(PIVOT[group]), "rotation": [0, 0, 0], "uuid": _id(style, group),
                         "children": [element["uuid"] for element in made]})
    picture = {"name": f"{style}_model.png", "relative_path": f"{style}_model.png", "source": f"{style}_model.png", "id": "0",
               "uuid": _id(style, "texture")}
    head = {"meta": {"format_version": "4.10", "model_format": "free", "box_uv": False}, "name": style,
            "resolution": {"width": sheet.width, "height": sheet.height}}
    lines = [json.dumps(head)[:-1] + ",", '"elements": [', ",\n".join(json.dumps(e) for e in elements), "],",
             f'"outliner": {json.dumps(outliner)},', f'"textures": {json.dumps([picture])}' + "}"]
    return "\n".join(lines) + "\n"


# ---- fit ----

def body_faces():
    """The boxes of the leg and of the foot as tools/generate-player-body.py shapes them."""
    body = Shoe()
    body.box("Body thigh", (0.1, 6.05, -1.6), (3.14, 12, 1.6), None)
    body.box("Body shin", (0, 0, -1.6), (3.2, 6, 1.6), None)
    body.box("Body slim shin", (0.14, 0, -1.5), (3.08, 6, 1.5), None)
    body.along("Body foot", [(-2.1, 0.2, 3.04, 0, 0.95), (-1.35, 0.08, 3.16, 0, 1.55), (1.58, 0.08, 3.16, 0, 1.55)], None)
    return body.pieces


def _clip(polygon, window):
    """The part of a convex polygon inside a convex window, both of (u, v) corners."""
    area = sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(window, window[1:] + window[:1]))
    for a, b in zip(window, window[1:] + window[:1]):
        def inside(p):
            return ((b[0] - a[0]) * (p[1] - a[1]) - (b[1] - a[1]) * (p[0] - a[0])) * area

        kept = []
        for p, q in zip(polygon, polygon[1:] + polygon[:1]):
            i, j = inside(p), inside(q)
            if i >= 0:
                kept.append(p)
            if i * j < 0:
                kept.append(tuple(s + (t - s) * i / (i - j) for s, t in zip(p, q)))
        polygon = kept
        if not polygon:
            return []
    return polygon


def _overlap(a, b):
    along, down = a.frame()
    flat = [[(dot(p, along), dot(p, down)) for p in face.points] for face in (a, b)]
    shared = _clip(*flat)
    return abs(sum(p[0] * q[1] - q[0] * p[1] for p, q in zip(shared, shared[1:] + shared[:1]))) / 2


def flicker(shoe, bodies):
    """The pairs of faces that would fight for the same pixels: in one plane, on two pieces. The ground's plane is let be:
    every sole is one color underneath, the body's painted like it."""
    named = [(name, face) for name, faces in shoe.pieces + bodies for face in faces]
    for i, (one, a) in enumerate(named[:sum(len(faces) for _, faces in shoe.pieces)]):
        for two, b in named[i + 1:]:
            if one == two or abs(dot(a.normal, b.normal)) < 0.9995:
                continue
            if max(abs(dot(sub(p, a.points[0]), a.normal)) for p in b.points) > CLEARANCE:
                continue
            if all(p[1] == 0 for p in a.points + b.points):
                continue
            if _overlap(a, b) > 0.01:
                yield one, two, a.side, tuple(round(c, 2) for c in middle(a.points))
