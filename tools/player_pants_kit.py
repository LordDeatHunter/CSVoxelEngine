"""Drawing kit of generate-player-pants.py: shaded cloth in a fixed ramp, the unrolled faces of the player's
body, and .bbmodel files whose faces are painted at four texels a unit. Deterministic: the same call always draws the same
pixels."""

import base64
import functools
import hashlib
import io
import json
import math
import uuid

from PIL import Image

# Shades of the color a player picks: gray 160 is the color itself (LookTint)
RAMP = (70, 92, 114, 137, 160, 182, 206, 230)
TEXELS = 4

# The body's texture and where its strips lie: each is east, north, west, south, read left to right as seen from outside
BODY = (224, 176)
TORSO_X, TORSO_Y, TORSO_W, TORSO_H = 0, 64, 96, 40
LEG_X = {"R": 176, "L": 128}
LEG_W, THIGH_H, LEG_H = 48, 24, 48
FACE = 12


@functools.lru_cache(maxsize=None)
def rand(*key):
    digest = hashlib.blake2b(repr(key).encode(), digest_size=4).digest()
    return int.from_bytes(digest, "big") / 0xFFFFFFFF


def noise(x, y, step_x, step_y, seed, wrap=None):
    """Smooth noise in -1..1 over a lattice of step_x by step_y texels, closing on itself after wrap texels across."""
    cells = max(1, round(wrap / step_x)) if wrap else None
    fx, fy = x / step_x if not wrap else x * cells / wrap, y / step_y
    x0, y0 = math.floor(fx), math.floor(fy)
    tx, ty = (smooth(fx - x0), smooth(fy - y0))

    def at(i, j):
        return rand(seed, i % cells if cells else i, j) * 2 - 1
    top = at(x0, y0) * (1 - tx) + at(x0 + 1, y0) * tx
    low = at(x0, y0 + 1) * (1 - tx) + at(x0 + 1, y0 + 1) * tx
    return top * (1 - ty) + low * ty


def smooth(t):
    t = min(1.0, max(0.0, t))
    return t * t * (3 - 2 * t)


def bump(x, center, width):
    """1 at center, easing to 0 at width to either side."""
    return smooth(1 - abs(x - center) / width)


def tone(level):
    """A brightness, in steps of the ramp, as a texel. A tuple is a color of its own and stays."""
    if level is None or isinstance(level, tuple):
        return level
    gray = RAMP[min(len(RAMP) - 1, max(0, math.floor(level + 0.5)))]
    return gray, gray, gray


def accent(level):
    """The same brightness in the piece's second color: a pure blue texel."""
    return 0, 0, tone(level)[2]


def paint(image, left, top, width, height, texel):
    for y in range(height):
        for x in range(width):
            color = tone(texel(x, y))
            if color is not None:
                image.putpixel((left + x, top + y), (*color, 255))


def body_sheet():
    return Image.new("RGBA", BODY, (0, 0, 0, 0))


def paint_leg(image, side, texel, rows=LEG_H):
    """texel(x, y) over the leg unrolled: 48 texels round, rows down from the hip, the front face at 12..23."""
    left = LEG_X[side]
    paint(image, left, 0, LEG_W, min(rows, THIGH_H), texel)
    paint(image, left, THIGH_H, FACE, FACE, lambda x, y: texel(x, 0))
    if rows >= THIGH_H:
        paint(image, left + FACE, THIGH_H, FACE, FACE, lambda x, y: texel(x, THIGH_H - 1))
    if rows > THIGH_H:
        paint(image, left, 36, LEG_W, rows - THIGH_H, lambda x, y: texel(x, y + THIGH_H))
        paint(image, left, 60, FACE, FACE, lambda x, y: texel(x, THIGH_H))
    if rows == LEG_H:
        paint(image, left + FACE, 60, FACE, FACE, lambda x, y: texel(x, rows - 1))


def paint_hips(image, texel, rows):
    """texel(x, y) over the lowest rows of the torso unrolled: 96 texels round, the front face at 16..47."""
    paint(image, TORSO_X, TORSO_Y + TORSO_H - rows, TORSO_W, rows, texel)
    paint(image, 96, 48, 32, 16, lambda x, y: texel(16 + x, rows - 1))


class Model:
    """A .bbmodel of flat quads in named groups. Every face is painted on a patch of its own or on one of a shared sheet."""

    def __init__(self, name, width, height):
        self.name = name
        self.sheet = Image.new("RGBA", (width, height), (0, 0, 0, 0))
        self.parts = {}
        self.pivots = {}
        self.shelf = [0, 0, 0]

    def part(self, name, pivot):
        self.pivots[name] = pivot
        self.parts.setdefault(name, [])

    def patch(self, width, height, texel):
        """Room for width x height texels, painted: its left and top."""
        x, y, tall = self.shelf
        if x + width > self.sheet.width:
            x, y, tall = 0, y + tall, 0
        if y + height > self.sheet.height:
            raise ValueError(f"{self.name}: the {self.sheet.size} sheet is full")
        paint(self.sheet, x, y, width, height, texel)
        self.shelf = [x + width, y, max(tall, height)]
        return x, y

    def quad(self, part, corners, uvs):
        """A face from its corners as seen from outside: top left, bottom left, bottom right, top right."""
        self.parts[part].append((corners, uvs))

    def face(self, part, corners, texel):
        """A quad with a patch of its own, painted by texel(x, y, width, height)."""
        across = max(math.dist(corners[0], corners[3]), math.dist(corners[1], corners[2]))
        along = max(math.dist(corners[0], corners[1]), math.dist(corners[3], corners[2]))
        width, height = max(1, round(across * TEXELS)), max(1, round(along * TEXELS))
        x, y = self.patch(width, height, lambda i, j: texel(i, j, width, height))
        self.quad(part, corners, ((x, y), (x, y + height), (x + width, y + height), (x + width, y)))

    def box(self, part, low, high, texels, skip=()):
        """An upright box; texels maps a side (or "side" for the four walls, or "all") to its texel function."""
        (x0, y0, z0), (x1, y1, z1) = low, high
        sides = {
            "north": ((x1, y1, z0), (x1, y0, z0), (x0, y0, z0), (x0, y1, z0)),
            "south": ((x0, y1, z1), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1)),
            "east": ((x1, y1, z1), (x1, y0, z1), (x1, y0, z0), (x1, y1, z0)),
            "west": ((x0, y1, z0), (x0, y0, z0), (x0, y0, z1), (x0, y1, z1)),
            "up": ((x1, y1, z1), (x1, y1, z0), (x0, y1, z0), (x0, y1, z1)),
            "down": ((x1, y0, z0), (x1, y0, z1), (x0, y0, z1), (x0, y0, z0)),
        }
        for side, corners in sides.items():
            texel = texels.get(side) or (texels.get("side") if side not in ("up", "down") else None) or texels.get("all")
            if side not in skip and texel:
                self.face(part, corners, texel)

    def rounds(self, part, rings, spans, sheet_xy, sheet_size, across=None):
        """The walls between rings of equally many points, each running over the east, north, west and south side. The
        texture is one sheet wrapped round them: its rows at the rings' spans, its columns at the points' across (0..1)."""
        left, top = sheet_xy
        width, height = sheet_size
        count = len(rings[0])
        across = across or [i / count for i in range(count + 1)]
        for upper, lower, a, b in zip(rings, rings[1:], spans, spans[1:]):
            for i in range(count):
                k = (i + 1) % count
                u0, u1 = left + width * across[i], left + width * across[i + 1]
                v0, v1 = top + height * a, top + height * b
                self.quad(part, (upper[i], lower[i], lower[k], upper[k]), ((u0, v0), (u0, v1), (u1, v1), (u1, v0)))

    def build(self):
        def ident(*key):
            return str(uuid.uuid5(uuid.NAMESPACE_URL, "/".join(map(str, ("voxel-pants", self.name, *key)))))

        def number(value):
            return round(value, 4) + 0.0
        elements, outliner = [], []
        for part, faces in self.parts.items():
            pivot = self.pivots[part]
            vertices, sides = {}, {}
            names = {}
            for index, (corners, uvs) in enumerate(faces):
                ids = []
                for corner in corners:
                    place = tuple(number(corner[i] - pivot[i]) for i in range(3))
                    if place not in names:
                        names[place] = f"v{len(names)}"
                        vertices[names[place]] = list(place)
                    ids.append(names[place])
                if len(set(ids)) < 3:
                    continue
                kept = [i for n, i in enumerate(ids) if i not in ids[:n]]
                sides[f"f{index}"] = {
                    "uv": {i: [number(uvs[ids.index(i)][0]), number(uvs[ids.index(i)][1])] for i in kept},
                    "vertices": kept, "texture": 0}
            key = ident(part, "mesh")
            elements.append({"name": part, "type": "mesh", "uuid": key, "origin": list(pivot), "rotation": [0, 0, 0],
                             "vertices": vertices, "faces": sides})
            outliner.append({"name": part, "uuid": ident(part, "group"), "origin": list(pivot), "rotation": [0, 0, 0],
                             "children": [key]})
        source = "data:image/png;base64," + base64.b64encode(png(self.sheet)).decode()
        return json.dumps({
            "meta": {"format_version": "4.10", "model_format": "free", "box_uv": False}, "name": self.name,
            "resolution": {"width": self.sheet.width, "height": self.sheet.height}, "elements": elements,
            "outliner": outliner,
            "textures": [{"name": f"{self.name}.png", "id": "0", "uuid": ident("texture"), "width": self.sheet.width,
                          "height": self.sheet.height, "source": source}]}, separators=(",", ":")) + "\n"


def png(image):
    out = io.BytesIO()
    image.save(out, "PNG", optimize=False)
    return out.getvalue()
