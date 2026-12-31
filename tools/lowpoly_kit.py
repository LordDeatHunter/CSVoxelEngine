"""Shared machinery of the low-poly model generators (generate-fish-art.py, generate-king-crab-model.py,
generate-saddle-art.py). Writes nothing.

A Rig collects bones and mesh parts and lays every face out flat: a face's UVs are its own plane at a fixed number of
texels per unit, so no texel is ever stretched, however tapered the part. A painter is a function of one Texel (its
place on the face, its point in the model, the face's normal and the lowest and highest Y of its part) that returns an
RGBA swatch, or None for a hole.
Models are written in Blockbench's 5.0 format with the skin embedded: +X is the model's right, -Z its front, 16 units
are a block, and keyframes carry the engine's own signs (a positive x rotation lifts what points forward).
"""
import base64
import io
import json
import math
import uuid
from collections import namedtuple

from PIL import Image

Texel = namedtuple("Texel", "x y w h px py pz nx ny nz face low high")
CLEAR = (0, 0, 0, 0)


def ramp(swatches):
    """Reads a dark-to-light row of hex colors."""
    return [tuple(bytes.fromhex(s)) + (255,) for s in swatches.split()]


def hash2(a, b, seed=0):
    """A small integer hash of two ints, stable across Python versions."""
    v = (a * 374761393 + b * 668265263 + seed * 2246822519) & 0xFFFFFFFF
    v = ((v ^ (v >> 13)) * 1274126177) & 0xFFFFFFFF
    return v ^ (v >> 16)


def sub(a, b):
    return [a[i] - b[i] for i in range(3)]


def dot(a, b):
    return sum(a[i] * b[i] for i in range(3))


def cross(a, b):
    return [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]


def unit(a):
    length = math.sqrt(dot(a, a))
    return [c / length for c in a]


def rotate(p, degrees, origin=(0, 0, 0)):
    """Turns a point about an origin, X first, then Y, then Z, as the engine does."""
    x, y, z = sub(p, origin)
    a, b, c = (math.radians(d) for d in degrees)
    y, z = y * math.cos(a) - z * math.sin(a), y * math.sin(a) + z * math.cos(a)
    x, z = x * math.cos(b) + z * math.sin(b), -x * math.sin(b) + z * math.cos(b)
    x, y = x * math.cos(c) - y * math.sin(c), x * math.sin(c) + y * math.cos(c)
    return [x + origin[0], y + origin[1], z + origin[2]]


def quads(key, corners):
    """A convex face as the triangles and quads the game's loader reads, each under a key of its own."""
    if len(corners) <= 4:
        return [(key, corners)]
    return [("%s_%d" % (key, i // 2), corners[:1] + corners[i:i + 3]) for i in range(1, len(corners) - 1, 2)]


class Rig:
    def __init__(self, name, skin, density, top=0):
        """top: the first skin row the rig may paint, for parts that share another model's skin."""
        self.name, self.skin, self.density, self.top = name, skin, density, top
        self.bones, self.parts, self.locators = [], [], []

    def bone(self, name, origin, parent=None):
        self.bones.append((name, list(origin), parent))

    def locator(self, name, bone, point):
        """A named point in model space that rides a bone and adds no geometry (a hand a thrown thing leaves from)."""
        self.locators.append((name, bone, list(point)))

    def id(self, *key):
        return str(uuid.uuid5(uuid.NAMESPACE_URL, "voxelengine/%s/%s" % (self.name, "/".join(map(str, key)))))

    # ---- parts: every point is in model space ----

    def mesh(self, name, bone, points, faces, paint):
        """faces: (label, point indices, the direction texels run along, a point inside the part), wound either way."""
        faces = [(label, faced(ids, points, inside), along) for label, ids, along, inside in faces]
        self.parts.append((name, bone, [list(p) for p in points], faces, paint))

    def loft(self, name, bone, rings, paint, caps=(True, True)):
        """Skins a run of rings with the same number of points each, listed in the same order around."""
        n = len(rings[0])
        points = [p for ring in rings for p in ring]
        faces = []
        for r in range(len(rings) - 1):
            along = sub(center(rings[r + 1]), center(rings[r]))
            inside = center(rings[r] + rings[r + 1])
            for i in range(n):
                j = (i + 1) % n
                quad = [r * n + i, r * n + n + i, r * n + n + j, r * n + j]
                faces.append(("side%d" % i, distinct(quad, points), along, inside))
        for end, wanted in enumerate(caps):
            ring = distinct([(len(rings) - 1) * n * end + i for i in range(n)], points)
            inside = center(rings[1] if end == 0 else rings[-2])
            if not wanted or len(ring) < 3:
                continue
            # A cap of more than four corners is a strip of quads between its two sides
            while len(ring) > 4:
                faces.append(("cap%d" % end, ring[:4], sub(points[ring[1]], points[ring[0]]), inside))
                ring = [ring[0]] + ring[3:]
            faces.append(("cap%d" % end, ring, sub(points[ring[1]], points[ring[0]]), inside))
        self.mesh(name, bone, points, faces, paint)

    def box(self, name, bone, lo, hi, paint, turn=None, bottom=1.0, top=1.0, about=None):
        """A box, optionally tapered to a fraction of its width at either end of its height, then turned."""
        cx, cz = (lo[0] + hi[0]) / 2, (lo[2] + hi[2]) / 2
        points = []
        for y, k in ((lo[1], bottom), (hi[1], top)):
            for x, z in ((lo[0], lo[2]), (hi[0], lo[2]), (hi[0], hi[2]), (lo[0], hi[2])):
                points.append([cx + (x - cx) * k, y, cz + (z - cz) * k])
        if turn:
            origin = about or [(lo[i] + hi[i]) / 2 for i in range(3)]
            points = [rotate(p, turn, origin) for p in points]
        faces = []
        for label, ids, along in (("north", (0, 4, 5, 1), (0, 1)), ("south", (2, 6, 7, 3), (2, 3)),
                                  ("west", (3, 7, 4, 0), (3, 0)), ("east", (1, 5, 6, 2), (1, 2)),
                                  ("up", (4, 7, 6, 5), (4, 5)), ("down", (3, 0, 1, 2), (3, 2))):
            ids = distinct(list(ids), points)
            if len(ids) >= 3:
                a, b = along if points[along[0]] != points[along[1]] else (along[0] ^ 4, along[1] ^ 4)
                faces.append((label, ids, sub(points[b], points[a]), center(points)))
        self.mesh(name, bone, points, faces, paint)

    def plate(self, name, bone, outline, half, paint, axis=0):
        """A thin fin: three or four points in a plane, thickened by half to each side along an axis."""
        points = []
        for side in (-1, 1):
            for p in outline:
                q = list(p)
                q[axis] += side * half
                points.append(q)
        n = len(outline)
        along, inside = sub(outline[-1], outline[0]), center(points)
        faces = [("side", list(range(n)), along, inside), ("side", list(range(n, 2 * n)), along, inside)]
        for i in range(n):
            j = (i + 1) % n
            faces.append(("rim", [i, j, n + j, n + i], sub(outline[j], outline[i]), inside))
        self.mesh(name, bone, points, faces, paint)

    # ---- output ----

    def build(self, clips):
        """Packs and paints the skin and returns the project's JSON text."""
        placed, elements, members = [], [], {}
        for index, (name, bone, points, faces, paint) in enumerate(self.parts):
            for f, (label, ids, along) in enumerate(faces):
                corners = [points[i] for i in ids]
                normal = unit(outward(corners))
                right = sub(along, [dot(along, normal) * c for c in normal])
                right = unit(right)
                down = cross(normal, right)
                if down[1] > 1e-6 or abs(down[1]) <= 1e-6 and down[2] > 0:
                    down = [-c for c in down]
                flat = [(dot(c, right), dot(c, down)) for c in corners]
                left, up = min(p[0] for p in flat), min(p[1] for p in flat)
                size = [max(1, math.ceil((max(p[k] for p in flat) - (left, up)[k]) * self.density - 1e-6)) for k in (0, 1)]
                placed.append((index, f, label, corners, normal, right, down, flat, left, up, size))

        sheet = Image.new("RGBA", (self.skin, self.skin), CLEAR)
        uvs = {}
        shelf = x = 0
        y = self.top
        for item in sorted(placed, key=lambda i: (-i[10][1], i[0], i[1])):
            index, f, label, corners, normal, right, down, flat, left, up, (w, h) = item
            heights = [point[1] for point in self.parts[index][2]]
            span = min(heights), max(heights)
            if x + w > self.skin:
                x, y, shelf = 0, y + shelf, 0
            assert y + h <= self.skin and w <= self.skin, "%s does not fit a skin of %d" % (self.name, self.skin)
            shelf = max(shelf, h)
            base = dot(corners[0], normal)
            for ty in range(h):
                for tx in range(w):
                    a, b = left + (tx + 0.5) / self.density, up + (ty + 0.5) / self.density
                    p = [right[k] * a + down[k] * b + normal[k] * base for k in range(3)]
                    ink = self.parts[index][4](Texel(tx, ty, w, h, *p, *normal, label, *span))
                    sheet.putpixel((x + tx, y + ty), ink or CLEAR)
            uvs[index, f] = [[x + min(w, max(0, (p[0] - left) * self.density)),
                              y + min(h, max(0, (p[1] - up) * self.density))] for p in flat]
            x += w
        self.used = (y + shelf) / self.skin
        self.sheet = sheet

        for index, (name, bone, points, faces, paint) in enumerate(self.parts):
            origin = [round((min(p[i] for p in points) + max(p[i] for p in points)) / 2, 4) for i in range(3)]
            members.setdefault(bone, []).append(self.id("element", index))
            elements.append({
                "name": name, "uuid": self.id("element", index), "type": "mesh", "origin": origin, "rotation": [0, 0, 0],
                "vertices": {str(i): [round(c, 5) for c in sub(p, origin)] for i, p in enumerate(points)},
                "faces": {key: {"vertices": [str(i) for i, _ in piece],
                                "uv": {str(i): [round(c, 4) for c in uv] for i, uv in piece},
                                "texture": 0} for f, (_, ids, _) in enumerate(faces)
                          for key, piece in quads("f%d" % f, list(zip(ids, uvs[index, f])))}})

        for name, bone, point in self.locators:
            members.setdefault(bone, []).append(self.id("locator", name))
            elements.append({"name": name, "uuid": self.id("locator", name), "type": "locator",
                             "position": [round(c, 4) for c in point], "rotation": [0, 0, 0]})

        def outline(parent):
            return [{"uuid": self.id("bone", name), "isOpen": False,
                     "children": outline(name) + members.get(name, [])} for name, _, above in self.bones if above == parent]

        png = io.BytesIO()
        sheet.save(png, "PNG", optimize=False)
        project = {
            "meta": {"format_version": "5.0", "model_format": "free", "box_uv": False},
            "name": self.name, "resolution": {"width": self.skin, "height": self.skin},
            "elements": elements,
            "groups": [{"name": name, "uuid": self.id("bone", name), "export": True, "visibility": True,
                        "origin": origin, "rotation": [0, 0, 0], "color": 0} for name, origin, _ in self.bones],
            "outliner": outline(None),
            "textures": [{"name": self.name + ".png", "id": "0", "width": self.skin, "height": self.skin,
                          "uv_width": self.skin, "uv_height": self.skin, "internal": True, "visible": True,
                          "uuid": self.id("texture"),
                          "source": "data:image/png;base64," + base64.b64encode(png.getvalue()).decode("ascii")}],
            "animations": [self.clip(name, *spec) for name, spec in clips.items()],
        }
        return json.dumps(project, separators=(",", ":")) + "\n"

    def clip(self, name, length, loop, tracks, events=(), hard=()):
        """tracks: {bone: {channel: [(time, x, y, z)]}}, channel "rotation" or "position". Between two neighboring keys
        at hard times the motion is linear, so a blow stops where it lands instead of swinging past."""
        known = {bone for bone, _, _ in self.bones}
        animators = {}
        for bone, channels in tracks.items():
            assert bone in known, "%s: %s keys an unknown bone %s" % (self.name, name, bone)
            keys = []
            for channel, frames in channels.items():
                for n, (time, *value) in enumerate(frames):
                    keys.append({"channel": channel, "uuid": self.id(name, bone, channel, n), "time": round(time, 4),
                                 "color": -1, "interpolation": "linear" if time in hard else "catmullrom",
                                 "data_points": [{a: str(round(v, 3) + 0.0) for a, v in zip("xyz", value)}]})
            animators[self.id("bone", bone)] = {"name": bone, "type": "bone", "keyframes": keys}
        if events:
            animators["effects"] = {"name": "Effects", "type": "effect", "keyframes": [
                {"channel": "timeline", "uuid": self.id(name, "event", n), "time": time, "color": -1,
                 "interpolation": "linear", "data_points": [{"script": script}]} for n, (time, script) in enumerate(events)]}
        return {"uuid": self.id("clip", name), "name": name, "loop": "loop" if loop else "once", "override": False,
                "length": length, "snapping": 24, "animators": animators}

    def save(self, path, clips, finish=None):
        """finish: takes the project's JSON text and returns the text to write, for what is added to a built model."""
        text = self.build(clips)
        text = finish(text) if finish else text
        path.write_bytes(text.encode("utf-8"))
        swatches = {c for _, c in self.sheet.getcolors(1 << 20) if c[3]}
        print("%s: %d parts, %d faces, %d swatches, %d%% of its %d px skin" % (
            path.name, len(self.parts), sum(len(p[3]) for p in self.parts), len(swatches), self.used * 100, self.skin))


def center(ring):
    return [sum(p[i] for p in ring) / len(ring) for i in range(3)]


def distinct(ids, points):
    """Drops corners that share their place with the one before, so a ring may close to a point or an edge."""
    kept = []
    for i in ids:
        if all(points[i] != points[k] for k in kept):
            kept.append(i)
    return kept


def outward(corners):
    """The direction a face's winding looks in."""
    total = [0, 0, 0]
    for i in range(1, len(corners) - 1):
        turn = cross(sub(corners[i], corners[0]), sub(corners[i + 1], corners[0]))
        total = [total[k] + turn[k] for k in range(3)]
    return total


def faced(ids, points, inside):
    """The corners wound so that the face looks away from a point inside its part."""
    corners = [points[i] for i in ids]
    return ids if dot(outward(corners), sub(center(corners), inside)) >= 0 else ids[::-1]


def wave(length, steps, make, cycles=1.0, phase=0.0):
    """Keys of a loop: make(sine) at even steps of a sine that closes on itself."""
    return [(length * i / steps, *make(math.sin(math.tau * (cycles * i / steps + phase)))) for i in range(steps + 1)]
