"""Placeholder art of the Lost Garden's four unique rewards (USER_TODO.md "Lost Garden rewards").

Writes, under OpenGLTest/assets:
  textures/items/{antler_bow,vine_whip,leaf_glider,living_staff}.png   the 32x32 icons
  textures/items_emissive/living_staff.png                            what glows of the staff's flat copy
  models/item/living_staff.bbmodel + .png + .glow.png                 the held staff; its petal_* groups open (HeldModel)
  models/item/leaf_glider.bbmodel + .png                              the open leaf over a gliding player
  models/item/vine_whip.bbmodel + .png, vine_whip_rope.bbmodel + .png the whip's thorny tip and one block of its vine

Every piece draws from the same few ramps: bark, leaf, antler and amber. Tubes are shaded by where a texel sits across
its stroke against a light from the top left; no blends and no noise. Deterministic. Run from the repo root:
    python -I tools/generate-garden-reward-art.py
Delete it once the art is redrawn by hand; never run it again over hand-edited files.
"""
import json
import math
import os

from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
ASSETS = os.path.join(ROOT, "OpenGLTest", "assets")
ICONS = os.path.join(ASSETS, "textures", "items")
MASKS = os.path.join(ASSETS, "textures", "items_emissive")
MODELS = os.path.join(ASSETS, "models", "item")

BARK_LINE = (34, 22, 20)
BARK = [(58, 38, 28), (92, 62, 38), (132, 92, 54), (172, 128, 78)]
LEAF_LINE = (16, 34, 28)
LEAF = [(28, 62, 38), (48, 98, 44), (86, 146, 54), (140, 190, 74), (200, 226, 118)]
ANTLER_LINE = (44, 28, 26)
ANTLER = [(104, 72, 52), (152, 114, 78), (198, 164, 116), (230, 206, 160), (250, 238, 208)]
AMBER = [(150, 62, 22), (214, 112, 30), (246, 164, 52), (255, 204, 136), (255, 240, 196)]
THORN = [(96, 40, 44), (158, 66, 52), (222, 140, 96)]


# --- Icons ---------------------------------------------------------------------------------------------------------

def nearest(p, a, b):
    """The closest point of segment ab to p, and how far along it lies in texels."""
    dx, dy = b[0] - a[0], b[1] - a[1]
    length2 = dx * dx + dy * dy
    t = 0.0 if length2 == 0 else max(0.0, min(1.0, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / length2))
    return (a[0] + dx * t, a[1] + dy * t), t * math.sqrt(length2)


def curve(points, steps=8):
    """A Catmull-Rom curve through the points."""
    out = []
    ext = [points[0]] + list(points) + [points[-1]]
    for i in range(1, len(ext) - 2):
        a, b, c, d = ext[i - 1:i + 3]
        for s in range(steps):
            t = s / steps
            out.append(tuple(0.5 * (2 * b[k] + (c[k] - a[k]) * t + (2 * a[k] - 5 * b[k] + 4 * c[k] - d[k]) * t * t
                                    + (3 * b[k] - a[k] - 3 * c[k] + d[k]) * t ** 3) for k in (0, 1)))
    return out + [points[-1]]


class Icon:
    def __init__(self):
        self.px = {}

    def put(self, x, y, color):
        if 0 <= x < 32 and 0 <= y < 32:
            self.px[(x, y)] = color

    def tube(self, points, r0, r1, ramp, line, grain=0):
        """A tube along a polyline, its radius running from r0 to r1, outlined over what is already there."""
        total = sum(math.dist(a, b) for a, b in zip(points, points[1:]))
        inside = {}
        for y in range(32):
            for x in range(32):
                p = (x + 0.5, y + 0.5)
                best, before = None, 0.0
                for a, b in zip(points, points[1:]):
                    c, along = nearest(p, a, b)
                    d = math.dist(p, c)
                    if best is None or d < best[0]:
                        best = (d, c, before + along)
                    before += math.dist(a, b)
                d, c, along = best
                r = r0 + (r1 - r0) * along / total
                if d <= r:
                    inside[(x, y)] = ((p[0] - c[0]) / r, (p[1] - c[1]) / r, along)
        self.ring(inside, line)
        top = len(ramp) - 1
        for (x, y), (ox, oy, along) in inside.items():
            lit = -(ox + oy) * 0.7071
            index = 0 if lit < -0.62 else top if lit > 0.72 else 1 + round((lit + 0.62) / 1.34 * (top - 2))
            if grain and index > 0 and int(along + (ox - oy) * 1.2) % grain == 0:
                index -= 1
            self.put(x, y, ramp[index])

    def ring(self, inside, line):
        for (x, y) in inside:
            for q in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                if q not in inside:
                    self.put(*q, line)

    def stamp(self, x, y, rows, key, line=None):
        """Text rows at (x, y), each character a color of the key and '.' nothing, ringed by line when given."""
        cells = {(x + dx, y + dy): key[ch] for dy, row in enumerate(rows) for dx, ch in enumerate(row) if ch != "."}
        if line:
            self.ring(cells, line)
        for p, color in cells.items():
            self.put(*p, color)

    def image(self):
        img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
        for p, color in self.px.items():
            img.putpixel(p, color + (255,))
        return img


GREEN = {str(i): c for i, c in enumerate(LEAF)}
GOLD = {str(i): c for i, c in enumerate(AMBER)}

LEAF_UP_LEFT = ["44...", "4332.", ".3321", ".2210", "..100"]
LEAF_DOWN_RIGHT = ["433..", "3321.", ".2321", "..210"]
LEAF_RIGHT = [".4443.", "333322", ".2110."]
LEAF_UP = ["..4.", ".43.", "4332", "3321", ".21."]


def antler_bow():
    i = Icon()
    # The tines first, so the beam lies over their roots
    for points in ([(12, 11.5), (10, 8.5), (10.5, 4)], [(18.5, 8.5), (17.5, 5.5), (19, 1.8)],
                   [(9.5, 14.5), (6.5, 12.5), (3, 13)], [(7.5, 20.5), (4.5, 19), (1.8, 20)],
                   [(24, 7), (24, 4.5), (25.5, 2.2)]):
        i.tube(curve(points), 1.45, 0.75, ANTLER, ANTLER_LINE)
    beam = curve([(5.6, 30), (6, 22), (8.6, 14.8), (14.6, 9), (22, 6.4), (30, 5.6)])
    middle = len(beam) // 2
    i.tube(beam[middle::-1], 2.1, 0.95, ANTLER, ANTLER_LINE, grain=6)
    i.tube(beam[middle:], 2.1, 0.95, ANTLER, ANTLER_LINE, grain=6)
    # The grip: a vine wound round the beam where it is held, a leaf and an amber bud at its ends
    for a, b in (((8.2, 15.8), (11.4, 17)), ((9.6, 13.4), (12.8, 15)), ((11.6, 11.2), (14.2, 13.4)), ((13.8, 9.4), (15.8, 11.8))):
        i.tube([(a[0], a[1]), (b[0] - 1.2, b[1] - 1.2)], 0.95, 0.95, LEAF[:4], LEAF_LINE)
    i.stamp(13, 13, LEAF_DOWN_RIGHT, GREEN, LEAF_LINE)
    i.stamp(16, 10, ["34", "23"], GOLD, BARK_LINE)
    return i.image()


def vine_whip():
    i = Icon()
    coil = [(12 + 8.2 * math.cos(math.radians(a)), 12 + 6.4 * math.sin(math.radians(a))) for a in range(0, 361, 12)]
    i.tube(coil, 1.7, 1.7, LEAF, LEAF_LINE, grain=4)
    inner = [(12 + 4.4 * math.cos(math.radians(a)), 12.2 + 2.9 * math.sin(math.radians(a))) for a in range(150, 391, 12)]
    i.tube(inner, 1.3, 1.3, LEAF, LEAF_LINE, grain=4)
    i.tube(curve([(18, 16.5), (20.5, 19), (22.5, 21.5)]), 1.6, 1.4, LEAF, LEAF_LINE, grain=4)
    # The thorny tip: a barbed seed pod with three hooked thorns
    for points in ([(23, 24), (20, 25.5), (18, 29)], [(25, 21.5), (28, 20), (30.5, 21.5)], [(25.5, 25), (28.5, 27), (29, 30.5)]):
        i.tube(curve(points), 1.5, 0.7, THORN, BARK_LINE)
    i.tube([(22.6, 21.8), (26, 25.4)], 2.7, 2.2, LEAF, LEAF_LINE, grain=3)
    i.stamp(1, 4, LEAF_UP_LEFT, GREEN, LEAF_LINE)
    i.stamp(13, 17, LEAF_DOWN_RIGHT, GREEN, LEAF_LINE)
    return i.image()


def leaf_glider():
    i = Icon()
    # A broad leaf on the diagonal, its tip to the top right, over a stem bent into a handle
    i.tube(curve([(9, 21), (6, 24.5), (4, 27.5), (6.5, 30), (9.5, 28), (11.5, 24)]), 1.25, 1.0, BARK, BARK_LINE)
    root, tip = (6.5, 23.5), (30.5, 1.5)
    ax, ay = tip[0] - root[0], tip[1] - root[1]
    length = math.hypot(ax, ay)
    ax, ay = ax / length, ay / length
    inside = {}
    for y in range(32):
        for x in range(32):
            dx, dy = x + 0.5 - root[0], y + 0.5 - root[1]
            t, side = (dx * ax + dy * ay) / length, dx * -ay + dy * ax
            if 0 <= t <= 1 and abs(side) <= leaf_width(t) * 10.4:
                inside[(x, y)] = (t * length, side)
    i.ring(inside, LEAF_LINE)
    for (x, y), (along, side) in inside.items():
        width = leaf_width(along / length) * 10.4
        i.put(x, y, LEAF[leaf_shade(along, side, width, 5.5)])
    return i.image()


def leaf_width(t):
    """The leaf's half width at t (root 0, tip 1) as a share of its widest."""
    return min(1.0, (math.sin(math.pi * min(1.0, t ** 0.72)) ** 0.8) * 1.04)


def leaf_shade(along, side, width, spacing):
    """One leaf texel's ramp index: a pale midrib, side veins running forward, a lit left half and a dark rim."""
    if abs(side) < 0.75:
        return 4
    vein = (along - abs(side) * 0.8) % spacing
    if vein < 1.0 and abs(side) < width - 1.2:
        return 3
    if abs(side) > width - 1.1:
        return 1 if side < 0 else 0
    return 2 if side < 0 else 1


BLOSSOM = [
    "....33.....",
    "...3443.33.",
    ".333323344.",
    "34432212343",
    "34321101233",
    ".3221..0123",
    ".332....122",
    "3432....1221",
    "3432....0112",
    ".331....011.",
]


def living_staff():
    i = Icon()
    # A twig off the shaft, then the grown shaft itself, twisting a little on the diagonal
    i.tube(curve([(12, 19), (12, 15.5), (10, 13)]), 0.95, 0.7, BARK, BARK_LINE)
    i.tube(curve([(3, 29), (6, 25.2), (9.5, 22.6), (12.6, 18.4), (17, 15), (19.5, 12)]), 1.6, 1.8, BARK, BARK_LINE, grain=4)
    # A thin vine wound round the grip
    for x, y in ((7, 25), (10, 22), (13, 19)):
        i.stamp(x - 1, y - 2, ["3..", "23.", ".21"], GREEN)
    i.stamp(6, 9, LEAF_UP_LEFT, GREEN, LEAF_LINE)
    i.stamp(16, 17, LEAF_DOWN_RIGHT, GREEN, LEAF_LINE)
    # The blossom: five amber petals round a white-gold heart, on two sepals
    i.stamp(16, 11, ["22..", "1322", ".122"], GREEN, LEAF_LINE)
    petals = {}
    for y in range(32):
        for x in range(32):
            dx, dy = x + 0.5 - 24, y + 0.5 - 7.6
            r, a = math.hypot(dx, dy), math.degrees(math.atan2(dy, dx))
            near = ((a - 126) % 72) - 36
            reach = 7.4 - abs(near) * 0.075
            if r <= reach:
                petals[(x, y)] = (r, near)
    i.ring(petals, (92, 34, 22))
    for (x, y), (r, near) in petals.items():
        shade = 4 if r < 1.9 else 0 if abs(near) > 30 and r > 2.4 else 1 if r < 3.4 else 3 if near < 4 and r > 4.6 else 2
        i.put(x, y, AMBER[shade])
    return i.image()


def glow_of(icon):
    """The mask of an icon's glow: its amber texels, white where the blossom is palest."""
    mask = Image.new("RGBA", icon.size, (0, 0, 0, 255))
    levels = dict(zip(AMBER, (70, 130, 190, 230, 255)))
    for y in range(icon.height):
        for x in range(icon.width):
            r, g, b, a = icon.getpixel((x, y))
            if a and (r, g, b) in levels:
                level = levels[(r, g, b)]
                mask.putpixel((x, y), (level, level, level, 255))
    return mask


# --- Models --------------------------------------------------------------------------------------------------------

class Model:
    """A Blockbench project whose faces each own a patch of the skin, painted as they are added."""

    def __init__(self, name, width, height):
        self.name = name
        self.skin = Image.new("RGBA", (width, height), (0, 0, 0, 0))
        self.elements, self.groups = [], []
        self.ids = 0
        self.x = self.y = self.row = 0

    def uuid(self):
        self.ids += 1
        return "6a7e0001-%04x-4000-8000-%012d" % (sum(map(ord, self.name)), self.ids)

    def patch(self, w, h, paint):
        """Paints a w by h patch with paint(x, y) and returns its uv rect."""
        w, h = max(1, math.ceil(w - 1e-6)), max(1, math.ceil(h - 1e-6))
        if self.x + w > self.skin.width:
            self.x, self.y, self.row = 0, self.y + self.row, 0
        if self.y + h > self.skin.height:
            raise SystemExit(f"{self.name}: the skin is full")
        left, top = self.x, self.y
        for y in range(h):
            for x in range(w):
                self.skin.putpixel((left + x, top + y), paint(x, y, w, h) + (255,))
        self.x, self.row = self.x + w, max(self.row, h)
        return [left, top, left + w, top + h]

    def group(self, name, origin=(0, 0, 0)):
        self.groups.append({"name": name, "origin": list(origin), "uuid": self.uuid(), "export": True, "isOpen": True,
                            "visibility": True, "rotation": [0, 0, 0], "children": []})

    def add(self, element):
        element["uuid"] = self.uuid()
        self.elements.append(element)
        self.groups[-1]["children"].append(element["uuid"])

    def cube(self, name, low, high, paint, origin=(0, 0, 0), rotation=(0, 0, 0)):
        """A box; paint(face, x, y, w, h) colors a face's texel, y down the box."""
        sx, sy, sz = (high[k] - low[k] for k in range(3))
        faces = {}
        for key, w, h in (("north", sx, sy), ("east", sz, sy), ("south", sx, sy), ("west", sz, sy), ("up", sx, sz), ("down", sx, sz)):
            faces[key] = {"uv": self.patch(w, h, lambda x, y, pw, ph, key=key: paint(key, x, y, pw, ph)), "texture": 0}
        self.add({"name": name, "box_uv": False, "rescale": False, "locked": False, "from": list(low), "to": list(high),
                  "autouv": 0, "color": 0, "origin": list(origin), "rotation": list(rotation), "type": "cube", "faces": faces})

    def mesh(self, name, vertices, faces):
        """A free mesh: vertices by key, faces as lists of (key, u, v)."""
        self.add({"name": name, "type": "mesh", "color": 0, "origin": [0, 0, 0], "rotation": [0, 0, 0],
                  "export": True, "visibility": True, "locked": False, "render_order": "default", "allow_mirror_modeling": True,
                  "vertices": {k: [round(c, 4) for c in v] for k, v in vertices.items()},
                  "faces": {"f%03d" % n: {"uv": {k: [u, v] for k, u, v in face}, "vertices": [k for k, _, _ in face], "texture": 0}
                            for n, face in enumerate(faces)}})

    def locator(self, name, position):
        self.add({"name": name, "type": "locator", "position": list(position), "rotation": [0, 0, 0],
                  "ignore_inherited_scale": False, "visibility": True, "locked": False})

    def save(self, glow=None):
        w, h = self.skin.size
        base = os.path.join(MODELS, self.name)
        project = {
            "meta": {"format_version": "4.0", "model_format": "free", "box_uv": False},
            "name": self.name, "resolution": {"width": w, "height": h},
            "textures": [{"id": "0", "name": self.name + ".png", "source": self.name + ".png", "width": w, "height": h,
                          "uv_width": w, "uv_height": h, "particle": False, "use_as_default": False,
                          "render_mode": "default"}],
            "elements": self.elements, "outliner": self.groups,
        }
        self.skin.save(base + ".png")
        if glow:
            glow_of(self.skin).save(base + ".glow.png")
        with open(base + ".bbmodel", "w", newline="\r\n") as f:
            json.dump(project, f, indent=1)
            f.write("\n")


SIDE_LIGHT = {"up": 1, "north": 0, "west": 0, "south": -1, "east": -1, "down": -2}


def bark(face, x, y, w, h, lift=0):
    """Bark: long grain down the box, broken into plates, darker on the sides away from the light."""
    column = (x * 7 + (y // 3) * 5 + (y // 7) * 3) % 11
    level = 2 if column < 6 else 1 if column < 9 else 3
    if face in ("up", "down"):
        level = 2 if 0 < x < w - 1 and 0 < y < h - 1 else 1
    return BARK[max(0, min(3, level + min(0, SIDE_LIGHT[face]) + lift))]


def vine(face, x, y, w, h):
    level = 2 + (1 if (x + y) % 4 == 0 else 0) - (1 if (x + y) % 4 == 2 else 0) + min(0, SIDE_LIGHT[face])
    return LEAF[max(0, level)]


def leaflet(face, x, y, w, h):
    if face in ("up", "down", "north", "south") and x == w // 2:
        return LEAF[3 if SIDE_LIGHT[face] >= 0 else 2]
    level = 2 if (x + y) % 3 else 1
    return LEAF[max(0, level + min(0, SIDE_LIGHT[face]))]


def petal(face, x, y, w, h):
    """A petal: deep orange at its root to a pale rim, a pale vein up its middle."""
    if face in ("up", "down"):
        return AMBER[3 if face == "up" else 1]
    t = 1 - (y + 0.5) / h
    level = 0 if t < 0.16 else 1 if t < 0.42 else 2 if t < 0.8 else 3
    if w >= 3 and x == w // 2 and 0.16 <= t < 0.8:
        level += 1
    return AMBER[level]


def petal_tip(face, x, y, w, h):
    return AMBER[1 if face == "down" else 4 if y == 0 or face == "up" else 3 if x != w // 2 else 2]


def heart(face, x, y, w, h):
    return AMBER[4 if (x + y) % 2 == 0 or face == "up" else 3]


def living_staff_model():
    m = Model("living_staff", 64, 64)
    m.group("staff")
    # The shaft grows in pieces that lean a little against each other, thick at the root and the crook
    for name, y0, y1, r, shift, lean in (("root", -26, -20, 1.0, (0.3, -0.2), (4, 0, 5)), ("shaft_low", -20.5, -11, 1.25, (0, 0), (0, 0, -3)),
                                         ("knot", -12, -9.5, 1.75, (0.2, 0.1), (0, 20, 0)), ("shaft_mid", -10, 0, 1.2, (0.1, 0), (-2, 0, 3)),
                                         ("shaft_high", -0.5, 8.5, 1.15, (-0.2, 0), (2, 0, -3)), ("crook", 8, 11, 1.6, (0, 0), (0, 30, 0))):
        low, high = [shift[0] - r, y0, shift[1] - r], [shift[0] + r, y1, shift[1] + r]
        m.cube(name, low, high, bark, (shift[0], (y0 + y1) / 2, shift[1]), lean)
    for name, low, high, origin, rotation in (("root_toe_east", [0.4, -28, -0.5], [1.4, -24.5, 0.5], [0.9, -24.5, 0], (0, 0, 24)),
                                              ("root_toe_west", [-1.2, -27.4, -0.4], [-0.3, -24.5, 0.6], [-0.8, -24.5, 0], (18, 0, -26))):
        m.cube(name, low, high, bark, origin, rotation)
    # A vine wound round the grip: four short slanted wraps, a side each
    for n, y in enumerate((-7.4, -5.2, -3.0, -0.8)):
        side = n % 2
        low, high = ([-1.75, y, -1.7], [1.75, y + 0.9, 1.7])
        m.cube(f"wrap_{n}", low, high, vine, (0, y, 0), (0, 0, 16 if side else -16))
    # A side twig with three leaves, and one leaf low on the shaft
    m.cube("twig", [0.8, 3, -0.4], [1.6, 7.5, 0.4], bark, (1.2, 3, 0), (0, 0, -42))
    for name, low, high, origin, rotation in (("leaf_twig_tip", [3, 5.6, -1.5], [7, 6, 1.5], [3.6, 5.8, 0], (0, 0, 28)),
                                              ("leaf_twig_side", [2.2, 4.4, 0], [4.8, 4.8, 3.6], [2.6, 4.6, 0], (-24, 18, 0)),
                                              ("leaf_low", [-5.2, -10.6, -1.3], [-1.4, -10.2, 1.3], [-1.6, -10.4, 0], (0, 0, -30))):
        m.cube(name, low, high, leaflet, origin, rotation)
    # Two shoots cradle the blossom from below, each bent up at its end
    for side, name, reach in ((1, "east", 4.6), (-1, "west", 3.6)):
        x = side * 1.2
        m.cube(f"shoot_{name}", [x - 0.6, 9.4, -0.6], [x + 0.6, 9.4 + reach, 0.6], bark, (x, 9.4, 0), (0, 0, -side * 48))
        ex, ey = x + side * math.sin(math.radians(48)) * reach, 9.4 + math.cos(math.radians(48)) * reach
        m.cube(f"shoot_{name}_end", [ex - 0.45, ey - 0.5, -0.45], [ex + 0.45, ey + 3.4, 0.45], bark, (ex, ey, 0), (0, 0, side * 6))
    m.cube("calyx", [-1.7, 10.4, -1.7], [1.7, 12.4, 1.7], leaflet, (0, 11, 0), (0, 45, 0))
    m.cube("heart", [-1.4, 12, -1.4], [1.4, 15.2, 1.4], heart, (0, 13, 0), (0, 45, 0))
    for n, (x, z, top) in enumerate(((0.7, 0.2, 17.6), (-0.6, 0.6, 18.4), (0, -0.7, 17))):
        m.cube(f"stamen_{n}", [x - 0.3, 15, z - 0.3], [x + 0.3, top, z + 0.3], heart)
    m.locator("tip", (0, 18.5, 0))
    # Six petals about the heart, cupped like a half-open bud: each its own group, hinged at its root, so code can open
    # them
    for n in range(6):
        turn = math.radians(n * 60 + 15)
        px, pz = math.cos(turn), math.sin(turn)
        root = (px * 1.6, 12, pz * 1.6)
        m.group(f"petal_{n}", [round(c, 4) for c in root])
        yaw, tall = 90 - math.degrees(turn), 4.6 if n % 2 else 5.2
        m.cube(f"petal_{n}_low", [root[0] - 1.9, 12, root[2] - 0.3], [root[0] + 1.9, 12 + tall, root[2] + 0.3], petal, root,
               euler(yaw, 26))
        out = rotated((0, tall - 0.2, 0), yaw, 26)
        top = [round(root[k] + out[k], 4) for k in range(3)]
        m.cube(f"petal_{n}_high", [top[0] - 1.4, top[1], top[2] - 0.25], [top[0] + 1.4, top[1] + 2.6, top[2] + 0.25], petal_tip,
               top, euler(yaw, 4))
    m.save(glow=True)


def rotated(v, yaw, pitch):
    """v tipped by pitch toward +Z, then turned by yaw about +Y (degrees)."""
    p, w = math.radians(pitch), math.radians(yaw)
    x, y, z = v[0], v[1] * math.cos(p) - v[2] * math.sin(p), v[1] * math.sin(p) + v[2] * math.cos(p)
    return x * math.cos(w) + z * math.sin(w), y, -x * math.sin(w) + z * math.cos(w)


def euler(yaw, pitch):
    """The project's Euler angles (x first, then y, then z) of that same turn."""
    return [round(pitch, 4), round(yaw, 4), 0]


def leaf_glider_model():
    m = Model("leaf_glider", 128, 128)
    length, half = 54, 19

    def shade(under):
        def paint(x, y, w, h):
            along, side = y + 0.5, x + 0.5 - half
            t = along / length
            index = leaf_shade(along, side, leaf_width(t) * half, 7)
            # The underside is a step darker but for its ribs, which stand out as the light comes through
            return LEAF[index if not under else max(0, index - 1) if index < 3 else 3]
        return paint

    top = m.patch(half * 2, length, shade(False))
    bottom = m.patch(half * 2, length, shade(True))
    rim = m.patch(4, 4, lambda x, y, w, h: LEAF[1 if (x + y) % 2 else 2])

    # The blade: a grid from the root (+Z, behind) to the tip (-Z, ahead), arched across and along, a texel to the unit
    rows, columns = 12, (-1.0, -0.72, -0.38, 0.0, 0.38, 0.72, 1.0)
    vertices, uv = {}, {}
    for r in range(rows + 1):
        t = 0.015 + 0.97 * r / rows
        for c, share in enumerate(columns):
            x = share * leaf_width(t) * half
            y = 7.5 - 6.5 * abs(x / half) ** 1.7 - 9 * (t - 0.42) ** 2 * (2.2 if t > 0.42 else 1.2) + (0.9 if share == 0 else 0)
            z = length * (0.46 - t)
            vertices[f"t{r}_{c}"] = (x, y + 0.35, z)
            vertices[f"b{r}_{c}"] = (x, y - 0.35, z)
            uv[(r, c)] = (min(max(x + half, 0.05), 2 * half - 0.05), t * length)
    faces = []

    def quad(keys, rect=None):
        corners = [(0, 0), (0, 3), (3, 3), (3, 0)]
        face = []
        for n, (layer, r, c) in enumerate(keys):
            if rect:
                u, v = rect[0] + corners[n][0], rect[1] + corners[n][1]
            else:
                patch = top if layer == "t" else bottom
                u, v = patch[0] + uv[(r, c)][0], patch[1] + uv[(r, c)][1]
            face.append((f"{layer}{r}_{c}", round(u, 3), round(v, 3)))
        faces.append(face)

    last = len(columns) - 1
    for r in range(rows):
        for c in range(last):
            quad([("t", r, c), ("t", r, c + 1), ("t", r + 1, c + 1), ("t", r + 1, c)])
            quad([("b", r, c + 1), ("b", r, c), ("b", r + 1, c), ("b", r + 1, c + 1)])
        quad([("b", r, 0), ("t", r, 0), ("t", r + 1, 0), ("b", r + 1, 0)], rim)
        quad([("t", r, last), ("b", r, last), ("b", r + 1, last), ("t", r + 1, last)], rim)
    m.group("leaf")
    m.mesh("blade", vertices, faces)
    # The midrib under the blade, the stem behind it, and a vine loop down to each fist (the model's origin lies between
    # the fists, so the loops end at height 0)
    m.cube("rib_front", [-0.7, 5.2, -17], [0.7, 6.6, 0], bark, (0, 6, 0), (-5, 0, 0))
    m.cube("rib_back", [-0.8, 5.4, 0], [0.8, 7, 20], bark, (0, 6, 0), (5, 0, 0))
    m.cube("stem", [-0.7, 3.8, 19], [0.7, 5.2, 29], bark, (0, 4.6, 19), (26, 0, 0))
    for side, name in ((-1, "left"), (1, "right")):
        x = side * 5.2
        m.cube(f"grip_{name}", [x - 0.55, -0.55, -2.6], [x + 0.55, 0.55, 2.6], vine)
        for z, end in ((-2.3, "front"), (2.3, "back")):
            m.cube(f"loop_{name}_{end}", [x - 0.45, -0.3, z - 0.45], [x + 0.45, 7.2, z + 0.45], vine, (x, 0, z), (0, 0, side * 14))
    m.save()


def vine_whip_model():
    m = Model("vine_whip", 32, 32)
    m.group("vine_whip")
    # Authored like the grappling hook: the vine's end toward +Y, the thorns at -Y curling back up

    def thorn(face, x, y, w, h):
        return THORN[max(0, (2 if y < h / 2 else 1) + min(0, SIDE_LIGHT[face]))]

    m.cube("neck", [-0.8, 2.6, -0.8], [0.8, 5.6, 0.8], vine)
    def pod(face, x, y, w, h):
        level = 3 if x == w // 2 else 1 if x == 0 or y == h - 1 else 2
        return LEAF[max(0, level + min(0, SIDE_LIGHT[face]))]

    m.cube("pod", [-1.6, -3, -1.6], [1.6, 3, 1.6], pod, (0, 0, 0), (0, 45, 0))
    m.cube("pod_end", [-1, -4.2, -1], [1, -3, 1], leaflet)
    m.cube("spike", [-0.45, -6.8, -0.45], [0.45, -4, 0.45], thorn)
    for n in range(4):
        yaw = n * 90
        a = rotated((0, 0, 1.4), yaw, 0)
        b = rotated((0, 0, 4.2), yaw, 0)
        m.cube(f"thorn_{n}", [a[0] - 0.55, -2.9, a[2] - 0.55], [a[0] + 0.55, 0.4, a[2] + 0.55], thorn, (a[0], -2.6, a[2]), euler(yaw, 62))
        m.cube(f"barb_{n}", [b[0] - 0.4, -1.4, b[2] - 0.4], [b[0] + 0.4, 1.6, b[2] + 0.4], thorn, (b[0], -1.4, b[2]), euler(yaw, -12))
    m.cube("leaf_a", [0.4, 3.4, -1.1], [3.4, 3.8, 1.1], leaflet, (0.4, 3.6, 0), (0, 25, 30))
    m.cube("leaf_b", [-3.4, 4.2, -1], [-0.4, 4.6, 1], leaflet, (-0.4, 4.4, 0), (0, 40, -34))
    m.save()

    r = Model("vine_whip_rope", 16, 32)
    r.group("vine_whip_rope")
    # One block of vine along +Y from its base, a leaf on one side and a thorn on the other

    def stalk(face, x, y, w, h):
        return LEAF[1 + (1 if (y + x) % 4 in (0, 1) else 0) + (1 if (y + x) % 8 == 0 else 0)]

    r.cube("vine", [-0.9, 0, -0.9], [0.9, 16, 0.9], stalk)
    r.cube("thorn", [-2.1, 11, -0.35], [-0.8, 11.7, 0.35], lambda face, x, y, w, h: THORN[1 + (x == 0)], (-0.8, 11, 0), (0, 0, -24))
    r.cube("leaf", [0.8, 4, -0.9], [3.6, 4.35, 0.9], leaflet, (0.8, 4, 0), (0, 0, 32))
    r.save()


def main():
    for draw in (antler_bow, vine_whip, leaf_glider, living_staff):
        icon = draw()
        icon.save(os.path.join(ICONS, draw.__name__ + ".png"))
        if draw is living_staff:
            glow_of(icon).save(os.path.join(MASKS, "living_staff.png"))
        print(draw.__name__, len({p for p in icon.get_flattened_data() if p[3]}), "colors")
    living_staff_model()
    leaf_glider_model()
    vine_whip_model()


if __name__ == "__main__":
    main()
