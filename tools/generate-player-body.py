"""The player's body: assets/models/player/player.bbmodel and its skin.png.

The joints close at every bend because each lower segment (forearm, shin) and each thigh ends in a rounded head about its own
pivot that turns inside the wider segment above it, so no two parts ever share a plane and no wedge opens between them. The
head's neck is a faceted ball about its pivot for the same reason.
Every face of the original boxes keeps its rectangle in the 224x176 skin (RECTS), because the clothes are painted in the same
layout: a rounded joint folds back over the rows next to it, and only the nose and the ears have texels of their own.
The skin is drawn in grays, which take the character's skin color (160 is the color itself), and pure greens, which take the
eye color; everything else (the underclothes, the whites of the eyes, the lips) is kept slightly off gray.

    python -I tools/generate-player-body.py [--check]
--check writes nothing and fails when a committed file differs.
"""
import json
import math
import sys
import uuid
from pathlib import Path

import numpy as np
from PIL import Image

PLAYER = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "models" / "player"
WIDTH, HEIGHT = 224, 176

# ---- the contract the clothes, the hair, the armor and the poses are made to ----

PIVOTS = {"Torso": (0, 12, 0), "Head": (0, 22, 0)}
BOXES = {"Torso": ((-4, 12, -2), (4, 22, 2)), "Head": ((-3.4, 22, -3.4), (3.4, 28.8, 3.4))}
RECTS = {
    "Torso": {"north": (16, 64, 48, 104), "east": (0, 64, 16, 104), "south": (64, 64, 96, 104), "west": (48, 64, 64, 104),
              "up": (64, 48, 96, 64), "down": (96, 48, 128, 64)},
    "Head": {"north": (32, 0, 64, 32), "east": (32, 0, 0, 32), "south": (96, 0, 128, 32), "west": (96, 0, 64, 32),
             "up": (0, 32, 32, 64), "down": (32, 32, 64, 64)},
}


def limb(name, x, top, left, row):
    """One 3.2 wide, 6 long segment hanging from its pivot, and its strip of rectangles in the skin."""
    PIVOTS[name] = (x, top, 0)
    BOXES[name] = ((x - 1.6, top - 6, -1.6), (x + 1.6, top, 1.6))
    RECTS[name] = {side: (left + 12 * i, row, left + 12 * i + 12, row + 24)
                   for i, side in enumerate(("east", "north", "west", "south"))}
    RECTS[name]["up"] = (left, row + 24, left + 12, row + 36)
    RECTS[name]["down"] = (left + 12, row + 24, left + 24, row + 36)


for side, sign, arm, leg in (("R", 1, 48, 176), ("L", -1, 0, 128)):
    limb("UpperArm" + side, sign * 5.6, 21.2, arm, 104)
    limb("Forearm" + side, sign * 5.6, 15.2, arm, 140)
    limb("Thigh" + side, sign * 1.6, 12, leg, 0)
    limb("Shin" + side, sign * 1.6, 6, leg, 36)

PARTS = ["Torso", "Head", "UpperArmR", "ForearmR", "ThighR", "ShinR", "UpperArmL", "ForearmL", "ThighL", "ShinL"]
# The faces that have no box to belong to, in the free part of the skin
NOSE = {"front": (100, 76, 106, 82), "side": (108, 76, 112, 82), "under": (100, 84, 106, 88)}
EAR = {"out": (116, 76, 124, 86), "rim": (126, 76, 136, 80)}

TEXELS = 4          # rows per unit along a limb
EDGE = 0.06         # texels


# ---- geometry ----

def across(part, side, p):
    """Where a point lies on a face of its part's box, 0..1 along both edges of the face's rectangle."""
    lo, hi = BOXES[part]
    x, y, z = [(p[i] - lo[i]) / (hi[i] - lo[i]) for i in range(3)]
    return {"north": (x, 1 - y), "south": (1 - x, 1 - y), "west": (1 - z, 1 - y), "east": (z, 1 - y),
            "up": (x, 1 - z), "down": (x, z)}[side]


def uv(part, side, p, row=None):
    """The texel of a point; row overrides how far down the rectangle it is, in texels."""
    u0, v0, u1, v1 = RECTS[part][side]
    a, b = across(part, side, p)
    u, v = u0 + (u1 - u0) * a, v0 + ((v1 - v0) * b if row is None else row)
    return within(u, u0, u1), within(v, v0, v1)


def within(t, a, b):
    """Keeps a coordinate a hair inside its rectangle, so an edge never samples the rectangle beside it."""
    return min(max(a, b) - EDGE, max(min(a, b) + EDGE, t))


class Body:
    def __init__(self):
        self.elements = []

    def solid(self, part, name, inside, faces):
        """faces: lists of (point, texel). Wound to face away from the inside point."""
        wound = []
        for face in faces:
            a, b, c = (np.array(face[i][0], float) for i in range(3))
            normal = np.cross(b - a, c - a)
            wound.append(face if normal @ (a - np.array(inside, float)) > 0 else face[::-1])
        self.elements.append((part, name, wound))

    def rings(self, part, name, rings, top=None, bottom=None):
        """A box in several heights: rings of (y, x0, x1, z0, z1) from the bottom up, each side textured straight across."""
        faces = []
        for (y, x0, x1, z0, z1), (Y, X0, X1, Z0, Z1) in zip(rings, rings[1:]):
            for side, points in (("north", ((x0, y, z0), (X0, Y, Z0), (X1, Y, Z0), (x1, y, z0))),
                                 ("south", ((x1, y, z1), (X1, Y, Z1), (X0, Y, Z1), (x0, y, z1))),
                                 ("west", ((x0, y, z1), (X0, Y, Z1), (X0, Y, Z0), (x0, y, z0))),
                                 ("east", ((x1, y, z0), (X1, Y, Z0), (X1, Y, Z1), (x1, y, z1)))):
                faces.append([(p, uv(part, side, p)) for p in points])
        for side, ring in ((top, rings[-1]), (bottom, rings[0])):
            if side:
                y, x0, x1, z0, z1 = ring
                faces.append([(p, uv(part, side, p)) for p in ((x0, y, z0), (x0, y, z1), (x1, y, z1), (x1, y, z0))])
        low, high = rings[0], rings[-1]
        self.solid(part, name, [(low[1] + low[2]) / 2, (low[0] + high[0]) / 2, (low[3] + low[4]) / 2], faces)

    def rounded(self, part, name, x0, x1, half, foot, bottom=None, crown=0.0):
        """A segment whose top is an eight-sided joint head about the pivot; foot: (y, x0, x1, half) of its lower end, crown:
        how much lower the head's top lies than a true circle's."""
        y, a0, a1, tip = foot
        pivot = PIVOTS[part][1]
        k = half * math.tan(math.pi / 8)
        faces = []
        for side, s in (("north", -1), ("south", 1)):
            faces.append([(p, uv(part, side, p)) for p in ((a0, y, s * tip), (x0, pivot, s * half), (x1, pivot, s * half),
                                                           (a1, y, s * tip))])
            # Round the head the rows run back down from the joint, so what is painted there closes over it
            top = half - crown
            arc, run = [(pivot, half), (pivot + k, half), (pivot + top, k), (pivot + top, 0)], 0
            for (h0, z0), (h1, z1) in zip(arc, arc[1:]):
                length = math.hypot(h1 - h0, z1 - z0)
                strip = [((x0, h0, s * z0), run), ((x0, h1, s * z1), run + length), ((x1, h1, s * z1), run + length),
                         ((x1, h0, s * z0), run)]
                faces.append([(p, uv(part, side, p, r * TEXELS)) for p, r in strip])
                run += length
        for side, x, a in (("west", x0, a0), ("east", x1, a1)):
            faces.append([(p, uv(part, side, p)) for p in ((a, y, -tip), (x, pivot, -half), (x, pivot, half), (a, y, tip))])
            for h0, z0, h1, z1 in ((0, half, k, half), (k, half, half - crown, k)):
                strip = ((x, pivot + h0, -z0), (x, pivot + h1, -z1), (x, pivot + h1, z1), (x, pivot + h0, z0))
                faces.append([(p, uv(part, side, p, (p[1] - pivot) * TEXELS)) for p in strip])
        if bottom:
            faces.append([(p, uv(part, bottom, p)) for p in ((a0, y, -tip), (a0, y, tip), (a1, y, tip), (a1, y, -tip))])
        self.solid(part, name, [(x0 + x1) / 2, pivot - 1, 0], faces)


def facing(sign, near, far):
    """The x range of a part of one side, given its distances from the body's middle."""
    return (near, far) if sign > 0 else (-far, -near)


def torso(body):
    body.rings("Torso", "Torso", [
        (12.1, -3.9, 3.9, -1.92, 1.92), (15.5, -3.85, 3.85, -1.88, 1.88), (19, -3.92, 3.92, -2, 2), (21.9, -3.92, 3.92, -1.95, 1.95),
    ], top="up", bottom="down")


def head(body):
    body.rings("Head", "Head", [
        (22, -3.25, 3.25, -3.3, 3.25), (23.6, -3.4, 3.4, -3.4, 3.31), (28.8, -3.4, 3.4, -3.4, 3.31),
    ], top="up", bottom="down")
    # The neck: half a ball about the head's pivot, seen only while the head is tilted
    faces, levels = [], [(22, 1.84), (21.1, 1.7), (20.4, 1.05)]
    ring = [[(r * math.cos((i + 0.5) * math.pi / 4), y, r * math.sin((i + 0.5) * math.pi / 4)) for i in range(8)]
            for y, r in levels]
    for upper, lower in zip(ring, ring[1:]):
        for i in range(8):
            faces.append([(p, uv("Head", "down", p)) for p in (upper[i], upper[(i + 1) % 8], lower[(i + 1) % 8], lower[i])])
    body.solid("Head", "Neck", (0, 21.5, 0), faces)

    def inset(rect):
        return rect[0] + EDGE, rect[1] + EDGE, rect[2] - EDGE, rect[3] - EDGE

    def flat(rect, corners):
        u0, v0, u1, v1 = inset(rect)
        return list(zip(corners, ((u0, v1), (u0, v0), (u1, v0), (u1, v1))))

    # The nose: a wedge that comes out toward its tip
    a, b, c, d = (-0.42, 25.6, -3.52), (0.42, 25.6, -3.52), (0.55, 24.75, -3.95), (-0.55, 24.75, -3.95)
    e, f = (0.55, 24.6, -3.38), (-0.55, 24.6, -3.38)
    g, h = (-0.42, 25.6, -3.38), (0.42, 25.6, -3.38)
    u0, v0, u1, v1 = inset(NOSE["side"])
    body.solid("Head", "Nose", (0, 25, -3.4), [
        flat(NOSE["front"], (d, a, b, c)), flat(NOSE["under"], (f, d, c, e)),
        list(zip((d, f, g, a), ((u1, v1 - 1), (u0, v1), (u0, v0), (u0 + 1, v0)))),
        list(zip((c, e, h, b), ((u1, v1 - 1), (u0, v1), (u0, v0), (u0 + 1, v0)))),
        list(zip((a, g, h, b), ((u0, v0 + 1), (u0, v0), (u1, v0), (u1, v0 + 1))))])

    for sign in (-1, 1):
        root, out = sign * 3.3, sign * 3.84
        # Back edge upright, front edge leaning in toward the lobe, seen from the side
        edge = [(-0.6, 26.2), (-0.15, 26.4), (1.0, 26.4), (1.0, 25.3), (0.35, 24.4), (-0.3, 24.4)]
        u0, v0, u1, v1 = inset(EAR["out"])
        outer = [((out, y, z), (u0 + (z + 0.6) / 1.6 * (u1 - u0), v0 + (26.4 - y) / 2 * (v1 - v0))) for z, y in edge]
        faces = [outer[:4], [outer[0], outer[3], outer[4], outer[5]]]
        u0, v0, u1, v1 = inset(EAR["rim"])
        for i, (z, y) in enumerate(edge):
            Z, Y = edge[(i + 1) % len(edge)]
            faces.append(list(zip(((root, y, z), (out, y, z), (out, Y, Z), (root, Y, Z)),
                                  ((u0 + 2, v1), (u0 + 2, v0), (u1 - 2, v0), (u1 - 2, v1)))))
        body.solid("Head", "Ear", (sign * 3.5, 25.5, 0.3), faces)


def arm(body, side, sign):
    part = "UpperArm" + side
    x0, x1 = facing(sign, 4.0, 7.2)
    s0, s1 = facing(sign, 4.0, 6.75)
    body.rings(part, "Upper arm", [(15.2, x0, x1, -1.6, 1.6), (20.75, x0, x1, -1.6, 1.6), (21.15, s0, s1, -1.5, 1.5)],
               top="up", bottom="down")
    part = "Forearm" + side
    body.rounded(part, "Forearm", *facing(sign, 4.06, 7.14), 1.54, (11.1, *facing(sign, 4.14, 7.06), 1.46))
    x0, x1 = facing(sign, 4.06, 7.14)
    n0, n1 = facing(sign, 4.2, 7.0)
    body.rings(part, "Hand", [(9.2, n0, n1, -1.45, 1.5), (9.7, x0, x1, -1.46, 1.56), (11.0, x0, x1, -1.46, 1.56),
                              (11.3, n0, n1, -1.45, 1.46)], top="up", bottom="down")
    # The thumb lies along the front of the fist, on the body's side
    x0, x1 = facing(sign, 4.3, 5.35)
    t0, t1 = facing(sign, 4.4, 5.15)
    body.rings(part, "Thumb", [(9.85, t0, t1, -1.62, -1.4), (10.15, x0, x1, -1.69, -1.4), (11.2, x0, x1, -1.69, -1.4)],
               top="north", bottom="north")


def leg(body, side, sign):
    part = "Thigh" + side
    # Turned toward each other the legs overlap: the two thighs begin and end at different heights
    low = 0.06 if sign < 0 else 0
    body.rounded(part, "Thigh", *facing(sign, 0.1, 3.14), 1.6, (6.05 + low, *facing(sign, 0.1, 3.14), 1.6), bottom="down",
                 crown=low)
    part = "Shin" + side
    body.rounded(part, "Shin", *facing(sign, 0.15, 3.08), 1.54, (1.0, *facing(sign, 0.15, 3.08), 1.46))
    foot(body, part, sign)


def foot(body, part, sign):
    x0, x1 = facing(sign, 0.08, 3.16)
    t0, t1 = facing(sign, 0.2, 3.04)
    # The sole is a hair off the ground: every boot's lies there
    sole, heel, toe, top, tip = 0.06, 1.58, -2.1, 1.55, 0.95
    lo, hi = BOXES[part]

    def side_uv(face, p):
        # The foot is longer than the leg it is painted on: its sides take the leg's whole width
        squeezed = lo[2] + (p[2] - toe) / (heel - toe) * (hi[2] - lo[2])
        return uv(part, face, (p[0], p[1], squeezed))

    faces = [[(p, uv(part, "north", p)) for p in ((t0, sole, toe), (t0, tip, toe), (t1, tip, toe), (t1, sole, toe))],
             [(p, uv(part, "north", p)) for p in ((t0, tip, toe), (x0, top, -1.35), (x1, top, -1.35), (t1, tip, toe))],
             [(p, uv(part, "south", p)) for p in ((x0, sole, heel), (x0, top, heel), (x1, top, heel), (x1, sole, heel))],
             [(p, uv(part, "north", (p[0], top + 0.2, 0))) for p in ((x0, top, -1.35), (x0, top, heel), (x1, top, heel),
                                                                     (x1, top, -1.35))]]
    down = []
    for x, z in ((t0, toe), (x0, -1.35), (x0, heel), (x1, heel), (x1, -1.35), (t1, toe)):
        squeezed = lo[2] + (z - toe) / (heel - toe) * (hi[2] - lo[2])
        down.append(((x, sole, z), uv(part, "down", (x, 0, squeezed))))
    faces += [[down[0], down[1], down[4], down[5]], [down[1], down[2], down[3], down[4]]]
    for face, x, t in (("west", x0, t0), ("east", x1, t1)):
        faces.append([(p, side_uv(face, p)) for p in ((x, sole, -1.35), (x, top, -1.35), (x, top, heel),
                                                     (x, sole, heel))])
        faces.append([(p, side_uv(face, p)) for p in ((t, sole, toe), (t, tip, toe), (x, top, -1.35), (x, sole, -1.35))])
    body.solid(part, "Foot", ((x0 + x1) / 2, 0.6, 0), faces)


def model():
    body = Body()
    torso(body)
    head(body)
    for side, sign in (("R", 1), ("L", -1)):
        arm(body, side, sign)
        leg(body, side, sign)
    return body


def project(body):
    """The Blockbench 5 project of the body, its skin beside it."""
    def key(*name):
        return str(uuid.uuid5(uuid.NAMESPACE_URL, "voxelengine/player/" + "/".join(map(str, name))))

    elements, members = [], {part: [] for part in PARTS}
    for index, (part, name, faces) in enumerate(body.elements):
        origin, points, drawn = PIVOTS[part], {}, {}
        for number, face in enumerate(faces):
            ids = []
            for p, _ in face:
                spot = tuple(round(p[i] - origin[i], 4) + 0.0 for i in range(3))
                ids.append(points.setdefault(spot, str(len(points))))
            drawn["f%d" % number] = {"vertices": ids, "uv": {i: [round(c, 3) for c in t] for i, (_, t) in zip(ids, face)},
                                     "texture": 0}
        members[part].append(key("element", index))
        elements.append({"name": name, "uuid": key("element", index), "type": "mesh", "origin": list(origin),
                         "rotation": [0, 0, 0], "export": True, "visibility": True, "locked": False,
                         "vertices": {i: list(spot) for spot, i in points.items()}, "faces": drawn})
    groups = [{"name": part, "uuid": key("group", part), "origin": list(PIVOTS[part]), "rotation": [0, 0, 0], "color": 0,
               "export": True, "visibility": True, "locked": False, "shade": True, "mirror_uv": False, "autouv": 0,
               "isOpen": False, "children": []} for part in PARTS]
    outliner = [{"uuid": key("group", part), "name": part, "origin": list(PIVOTS[part]), "rotation": [0, 0, 0],
                 "isOpen": False, "children": members[part]} for part in PARTS]
    texture = {"name": "skin.png", "relative_path": "skin.png", "id": "0", "width": WIDTH, "height": HEIGHT,
               "uv_width": WIDTH, "uv_height": HEIGHT, "visible": True, "internal": False, "saved": True,
               "uuid": key("skin"), "source": "skin.png"}
    return json.dumps({"meta": {"format_version": "5.0", "model_format": "free", "box_uv": False}, "name": "player",
                       "visible_box": [1, 1, 0], "resolution": {"width": WIDTH, "height": HEIGHT}, "elements": elements,
                       "groups": groups, "outliner": outliner, "textures": [texture]}, separators=(",", ":"))


# ---- the skin ----

SKIN = (70, 92, 112, 130, 146, 160, 176, 194, 214)
BASE = SKIN.index(160)
TANK = ((112, 108, 104), (146, 141, 134), (172, 167, 158), (194, 189, 179), (212, 208, 198), (228, 225, 216))
SHORTS = ((62, 66, 76), (80, 85, 97), (97, 103, 116), (114, 120, 133), (132, 138, 150))
WHITE, WHITE_SHADE, GLINT = (232, 236, 240), (186, 194, 206), (250, 252, 255)
LASH = (52, 40, 40)
IRIS_DARK, IRIS, IRIS_LIGHT = (0, 74, 0), (0, 150, 0), (0, 206, 0)

NORMALS = {"north": (0, 0, -1), "south": (0, 0, 1), "west": (-1, 0, 0), "east": (1, 0, 0), "up": (0, 1, 0), "down": (0, -1, 0)}


def patches(x, y, seed, size):
    """Smooth value noise, -1..1, whose blotches are about size texels wide."""
    def at(i, j):
        v = (i * 374761393 + j * 668265263 + seed * 2246822519) & 0xFFFFFFFF
        v = ((v ^ (v >> 13)) * 1274126177) & 0xFFFFFFFF
        return ((v ^ (v >> 16)) & 0xFFFF) / 32767.5 - 1
    x, y = x / size, y / size
    i, j = math.floor(x), math.floor(y)
    a, b = (t * t * (3 - 2 * t) for t in (x - i, y - j))
    return (at(i, j) * (1 - a) + at(i + 1, j) * a) * (1 - b) + (at(i, j + 1) * (1 - a) + at(i + 1, j + 1) * a) * b


def bump(p, center, reach):
    """A soft mound at a point of the body: 1 in its middle, 0 past its reach on any axis."""
    d = sum(((p[i] - center[i]) / reach[i]) ** 2 for i in range(3))
    return max(0.0, 1 - d) ** 2


class Skin:
    def __init__(self):
        self.pixels = np.zeros((HEIGHT, WIDTH, 4), np.uint8)

    def put(self, u, v, color):
        self.pixels[v, u] = (color, color, color, 255) if isinstance(color, int) else (*color, 255)

    def face(self, part, side, ink):
        """Paints one rectangle: ink(point on the box, column, row, columns, rows) gives each texel's color."""
        u0, v0, u1, v1 = RECTS[part][side]
        lo, hi = BOXES[part]
        columns, rows = abs(u1 - u0), v1 - v0
        for row in range(rows):
            for column in range(columns):
                a, b = (column + 0.5) / columns, (row + 0.5) / rows
                f = {"north": (a, 1 - b, 0), "south": (1 - a, 1 - b, 1), "west": (0, 1 - b, 1 - a), "east": (1, 1 - b, a),
                     "up": (a, 1, 1 - b), "down": (a, 0, b)}[side]
                p = [lo[i] + (hi[i] - lo[i]) * f[i] for i in range(3)]
                u = u0 + column if u1 > u0 else u0 - 1 - column
                self.put(u, v0 + row, ink(p, column, row, columns, rows))


def light(part, side, p):
    """How bright the form is at a point, about -1..1: the box as if it were rounded, lit from the viewer's upper left."""
    lo, hi = BOXES[part]
    mid = [(lo[i] + hi[i]) / 2 for i in range(3)]
    normal = np.array(NORMALS[side], float)
    lean = np.array([(p[i] - mid[i]) / (hi[i] - lo[i]) * 2 for i in range(3)])
    lean[1] *= 0.12
    round_ = normal + lean * (1 - np.abs(normal)) * 0.75
    round_ /= np.linalg.norm(round_)
    left = -np.cross((0, 1, 0), normal) if side not in ("up", "down") else np.array((0.0, 0, 0))
    toward = normal * 0.8 + left * 0.32 + np.array((0, 0.45, 0))
    toward /= np.linalg.norm(toward)
    return (float(round_ @ toward) - 0.78) * 2.4


def muscle(part, p):
    """The body under the skin: what stands out (positive) and what sinks (negative)."""
    x, y, z = abs(p[0]), p[1], p[2]
    if part == "Torso":
        front = 0.9 * bump((x, y, z), (2.0, 19.0, -2), (2.0, 1.8, 2)) - 0.9 * bump((x, y, z), (2.0, 17.1, -2), (2.4, 0.5, 2)) \
            - 0.5 * bump((x, y, z), (0, 18, -2), (0.4, 5, 2)) + 0.6 * bump((x, y, z), (1.9, 21.1, -2), (2.2, 0.4, 2)) \
            - 1.0 * bump((x, y, z), (1.9, 20.6, -2), (2.4, 0.4, 2))
        back = 0.7 * bump((x, y, z), (2.1, 19, 2), (1.7, 2, 2)) - 0.9 * bump((x, y, z), (0, 17, 2), (0.45, 6, 2))
        return front + back
    x = abs(x - abs(PIVOTS[part][0]))
    if part.startswith("UpperArm"):
        return 0.7 * bump((x, y, z), (1.6, 19.6, 0), (2.5, 1.8, 2.6)) + 0.5 * bump((x, y, z), (0, 17.4, -1.6), (1.5, 1.7, 1.5))
    if part.startswith("Forearm"):
        return 0.5 * bump((x, y, z), (0.6, 13.6, 0), (2, 1.6, 2.4)) - 0.8 * bump((x, y, z), (1, 11.3, 0), (4, 0.35, 4)) \
            - 0.9 * bump((x, y, z), (0, 15.2, 1.6), (1.2, 0.9, 1)) - 0.5 * bump((x, y, z), (0, 15.1, -1.6), (2, 0.4, 1))
    if part.startswith("Thigh"):
        return 0.5 * bump((x, y, z), (0, 9, -1.6), (1.6, 2.6, 1.6)) - 0.4 * bump((x, y, z), (0, 6, 1.6), (2, 0.8, 1))
    return 0.9 * bump((x, y, z), (0, 5.7, -1.6), (1.2, 1.0, 1)) - 0.7 * bump((x, y, z), (0, 4.4, -1.6), (1.4, 0.5, 1)) \
        + 0.7 * bump((x, y, z), (0, 4.0, 1.6), (1.4, 1.7, 1.2)) - 0.6 * bump((x, y, z), (0, 1.9, 0), (4, 0.4, 4))


def shade(part, side, p, column, row, seed):
    """The step of the form at a texel, in shades away from the material's own."""
    lo, hi = BOXES[part]
    value = light(part, side, p) * 1.15 + muscle(part, p) * 1.3
    if part not in ("Torso", "Head"):
        value -= 0.35 * (hi[1] - p[1]) / 6
    return value + 0.42 * patches(column + 40 * seed, row, seed, 4.5)


def step(ramp, middle, value, spread=2):
    offset = max(-spread, min(spread, math.floor(value + 0.5)))
    return ramp[max(0, min(len(ramp) - 1, middle + offset))]


def body_ink(part, side, seed):
    """Skin, with the tank top and the shorts over it."""
    def ink(p, column, row, columns, rows):
        x, y = abs(p[0]), p[1]
        value = shade(part, side, p, column, row, seed)
        if part == "Torso":
            if side == "down" or y < 12.75:
                return SHORTS[1] if side == "down" else step(SHORTS, 3 if y > 12.5 else 2, value, 1)
            # The tank: straps over the shoulders, a round neck, deep arm holes
            neck = 19.6 + 1.3 * min(1, x / 1.7) ** 3 if side == "north" else 20.6 + 0.6 * min(1, x / 1.7) ** 3
            cut = {"north": x > 3.1 and y > 18.6, "south": x > 3.1 and y > 18.8, "up": not 1.6 < x < 3.1}.get(side, y > 18.4)
            inside = not cut and (side == "up" or side in ("east", "west") or x > 1.7 or y < neck)
            if inside:
                hem = side in ("north", "south") and (abs(x - 1.7) < 0.25 and y > 20.9 or x < 1.7 and neck - y < 0.3) \
                    or side in ("east", "west") and y > 18.1 or side in ("north", "south") and x > 2.85 and y > 18.6
                fold = 0.65 * patches(column + row * 0.3, row * 0.35, seed + 9, 3.6) - (0.8 if y < 13.0 else 0)
                return step(TANK, 2 if hem else 4, value * 0.8 + fold, 2)
        if part.startswith("Thigh") and y > 8.4:
            fold = 0.7 * patches(column + row * 0.4, row * 0.5, seed + 5, 3.4)
            return step(SHORTS, 1 if y < 8.7 else 3, value * 0.8 + fold, 1 if y < 8.7 else 2)
        if part.startswith("Thigh") and y > 8.0:
            value -= 1
        if part.startswith(("UpperArm", "Thigh")) and side == "down":
            # Its rim is all that shows, at a bent joint: in the shade of the limb around it
            return SKIN[BASE]
        return step(SKIN, BASE, value, 3)
    return ink


def hand(skin, part, side, sign):
    """Knuckles and fingers on the last eight rows of the forearm, the fist at rest with its thumb to the front."""
    u0, v0, _, _ = RECTS[part][side]
    outer, inner = ("east", "west") if sign > 0 else ("west", "east")
    if side in (outer, inner):
        for column in range(12):
            finger = column % 3
            knuckle = side == outer and finger == 1
            for row, value in ((17, -1), (18, 1 if knuckle else 0), (19, 0), (20, 0), (21, 0), (22, -1), (23, -2)):
                groove = finger == 2 and column < 11 and row > 18
                skin.put(u0 + column, v0 + row, SKIN[BASE + value - (2 if groove else 0)])
    elif side == "north":
        for column in range(12):
            # Column 0 is at the smaller x: the thumb is on the body's side
            near = column if sign > 0 else 11 - column
            for row in range(16, 24):
                value = -1 if near > 4 else 0
                if near == 5 and row > 15:
                    value = -3
                if near in (1, 2, 3) and row in (17, 18):
                    value = 1
                if near < 5 and row == 21:
                    value = -3
                if near < 5 and row > 21 or row == 23:
                    value = -2
                if near == 2 and row in (19, 20):
                    value = 1
                skin.put(u0 + column, v0 + row, SKIN[BASE + value])


def toes(skin, part, sign):
    u0, v0, _, _ = RECTS[part]["north"]
    for column in range(12):
        near = column if sign > 0 else 11 - column
        groove = near in (4, 6, 8, 10)
        for row in range(18, 24):
            value = 1 if row in (18, 19) else 0
            if row > 20:
                value = -3 if groove else 0
            if row == 21 and not groove:
                value = 1
            if row == 22 and near in (1, 2, 5, 7, 9):
                value = 2
            if row == 23:
                value = -2 if not groove else -3
            skin.put(u0 + column, v0 + row, SKIN[BASE + value])


# One eye, its outer corner to the left: l lash, w white, s shaded white, d i g the iris dark, middle and light, - the
# shadow of the lids
EYE = ("-llll-",
       "lsdddl",
       "wwidiw",
       "wwigiw",
       "-wgggs",
       ".----.")
BROW = ("-bbbb.",
        "b----b")
LETTERS = {"l": LASH, "w": WHITE, "s": WHITE_SHADE, "d": IRIS_DARK, "i": IRIS, "g": IRIS_LIGHT}


def head_ink(side):
    def ink(p, column, row, columns, rows):
        x, y, z = abs(p[0]), p[1], p[2]
        value = light("Head", side, p) * 0.95 + 0.25 * patches(column + 7 * len(side), row, 31 + len(side), 5.5)
        if side == "up":
            value = 0.9 - 1.5 * ((p[0] / 3.4) ** 2 + (z / 3.4) ** 2) + 0.35 * patches(column, row, 37, 6)
        if side == "down":
            value = -1.6 + 0.6 * bump(p, (0, 22, -2.6), (2.5, 3, 1.4))
        if side == "north":
            value += 0.5 * bump((x, y, z), (0, 27.2, -3.4), (2.8, 1.1, 1))
            value -= 0.8 * bump((x, y, z), (1.35, 25.7, -3.4), (1.3, 1.1, 1)) + 0.5 * (y < 22.5)
            value += 0.6 * bump((x, y, z), (0, 22.9, -3.4), (1.0, 0.6, 1))
        if side in ("east", "west"):
            value -= 0.8 * bump(p, (p[0], 24.0, -0.4), (1, 1.6, 1.8)) + 0.6 * (y < 22.6)
            value += 0.5 * bump(p, (p[0], 24.2, -2.4), (1, 1.2, 1.0))
        if side == "south":
            value -= 0.7 * bump((x, y, z), (0, 22.4, 3.4), (2.4, 1.2, 1))
        return step(SKIN, BASE, value, 2)
    return ink


def features(skin):
    """The face: brows, eyes, the mouth, the shadow the nose throws."""
    u0, v0, _, _ = RECTS["Head"]["north"]

    def both(column, row, color):
        skin.put(u0 + column, v0 + row, color)
        skin.put(u0 + 31 - column, v0 + row, color)

    for row, line in enumerate(EYE):
        for column, letter in enumerate(line):
            if letter in LETTERS:
                both(7 + column, 12 + row, LETTERS[letter])
            elif letter == "-":
                both(7 + column, 12 + row, SKIN[BASE - (2 if row == 0 else 1)])
    # The same light in both eyes, so they are not mirrored: from the viewer's left, which is the larger column
    for column in (11, 22):
        skin.put(u0 + column, v0 + 13, GLINT)
    for row, line in enumerate(BROW):
        for column, letter in enumerate(line):
            if letter != ".":
                both(7 + column, 9 + row, SKIN[1 if letter == "b" else 2])
    # Under the nose, then the mouth: a quiet smile in the skin's own shadows, so it suits every color
    for column in range(13, 16):
        both(column, 20, SKIN[BASE - 2 if column > 13 else BASE - 1])
    for column in range(12, 16):
        both(column, 24, SKIN[1])
        both(column, 25, SKIN[BASE - (2 if column > 12 else 1)])
    both(14, 26, SKIN[BASE - 1])
    both(15, 26, SKIN[BASE - 1])
    both(11, 23, SKIN[2])


def extras(skin):
    """The nose and the ears, on texels of their own."""
    u0, v0, u1, v1 = NOSE["front"]
    for v in range(v0, v1):
        for u in range(u0, u1):
            edge = u in (u0, u1 - 1)
            skin.put(u, v, SKIN[BASE + (1 if v >= v1 - 4 and not edge and u < u1 - 2 else 0)])
    for rect, value in ((NOSE["side"], -1), (NOSE["under"], -2)):
        u0, v0, u1, v1 = rect
        for v in range(v0, v1):
            for u in range(u0, u1):
                skin.put(u, v, SKIN[BASE + value])
    u0, v0, _, _ = EAR["out"]
    shape = ("11111110",
             "10000000",
             "0-------",
             "0-==--0-",
             "0-==-00-",
             "00=--00-",
             "00--00--",
             ".00000-.",
             ".1100-..",
             "..00-...")
    values = {"1": 1, "0": 0, "-": -1, "=": -3, ".": -1}
    for row, line in enumerate(shape):
        for column, letter in enumerate(line):
            skin.put(u0 + column, v0 + row, SKIN[BASE + values[letter]])
    u0, v0, u1, v1 = EAR["rim"]
    for v in range(v0, v1):
        for u in range(u0, u1):
            skin.put(u, v, SKIN[BASE - (1 if v > v0 + 1 else 0)])


def paint():
    skin = Skin()
    for seed, part in enumerate(PARTS):
        for side in RECTS[part]:
            skin.face(part, side, head_ink(side) if part == "Head" else body_ink(part, side, seed * 7 + len(side)))
    features(skin)
    extras(skin)
    for side, sign in (("R", 1), ("L", -1)):
        for face in ("north", "south", "east", "west"):
            hand(skin, "Forearm" + side, face, sign)
        toes(skin, "Shin" + side, sign)
    return skin.pixels


def main():
    text, pixels = project(model()), paint()
    path, image = PLAYER / "player.bbmodel", PLAYER / "skin.png"
    if "--check" in sys.argv:
        stale = [p.name for p, same in ((path, path.read_text("utf-8") == text),
                                        (image, np.array_equal(np.array(Image.open(image).convert("RGBA")), pixels))) if not same]
        if stale:
            raise SystemExit("differs from the committed files: " + ", ".join(stale))
        return
    path.write_text(text, "utf-8")
    Image.fromarray(pixels, "RGBA").save(image)
    print("%d elements, %d faces, %d colors" % (len(json.loads(text)["elements"]), sum(
        len(e["faces"]) for e in json.loads(text)["elements"]), len(np.unique(pixels.reshape(-1, 4), axis=0)) - 1))


if __name__ == "__main__":
    main()
