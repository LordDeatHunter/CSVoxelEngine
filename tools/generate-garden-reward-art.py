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

import numpy as np
from PIL import Image
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
ASSETS = os.path.join(ROOT, "OpenGLTest", "assets")
ICONS = os.path.join(ASSETS, "textures", "items")
MASKS = os.path.join(ASSETS, "textures", "items_emissive")
MODELS = os.path.join(ASSETS, "models", "item")

BARK_LINE = (45, 30, 22)
BARK = [(58, 38, 28), (92, 62, 38), (132, 92, 54), (172, 128, 78)]
# The glider's leaf: the whole ramp of the bush, and its sun-dried rim
BLADE = [(30, 51, 42), (38, 63, 50), (49, 85, 58), (66, 105, 57), (87, 128, 61), (113, 152, 68), (145, 174, 84), (177, 197, 104), (212, 222, 146)]
DRIED = [(92, 54, 30), (138, 84, 38), (184, 124, 50), (222, 170, 82)]
LEAF_LINE = (30, 49, 39)
LEAF = [(38, 63, 50), (66, 105, 57), (87, 128, 61), (113, 152, 68), (177, 197, 104)]  # the bush of garden_greens.py
ANTLER_LINE = (67, 46, 34)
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
    # A great leaf spread on its side over a trapeze: two vines down from its ribs to a wrapped wooden bar
    root, tip = (4.5, 17.5), (31.0, 4.5)
    for points in ([(10, 17), (9.5, 22), (10.5, 28)], [(20.5, 14), (22, 20), (21.5, 26)]):
        i.tube(curve(points), 0.75, 0.75, LEAF[1:], LEAF_LINE)
    i.tube([(7.5, 29.3), (24.5, 26.2)], 1.3, 1.3, BARK, BARK_LINE)
    for x, y in ((10, 27), (21, 25)):
        i.stamp(x - 1, y, ["43", "32", "32", "21"], GREEN)
    i.tube(curve([(6, 16.8), (3.4, 18), (1.8, 20.6), (3, 23), (5.2, 22)]), 1.15, 0.8, BARK, BARK_LINE)
    ax, ay = tip[0] - root[0], tip[1] - root[1]
    length = math.hypot(ax, ay)
    ax, ay = ax / length, ay / length
    y, x = np.mgrid[0:32, 0:32] + 0.5
    along, side = (x - root[0]) * ax + (y - root[1]) * ay, -(x - root[0]) * ay + (y - root[1]) * ax
    inside = {}
    for py, px in zip(*np.nonzero((along >= 0) & (along <= length))):
        a, d = float(along[py, px]), float(side[py, px])
        edge = leaf_edge(a, 1 if d > 0 else -1, length, 9.6, 6.4)
        if abs(d) <= edge:
            inside[(int(px), int(py))] = (a, d, edge)
    i.ring(inside, LEAF_LINE)
    for (px, py), (a, d, edge) in inside.items():
        # Each lobe a cushion: lit where it turns to the upper left, dark in the fold behind the vein before it
        _, across = lobe(a, d, 6.4)
        rise = 1 - across if d < 0 else across
        shade = (6.4 if d < 0 else 4.6) - 3.6 * abs(rise - 0.42) - 0.9 * (abs(d) > edge - 1)
        color = BLADE[8 if a > length * 0.3 else 7] if abs(d) < 0.62 else BLADE[max(1, min(7, int(shade)))]
        if abs(d) > edge - 1.1 and 0.3 < across < 0.75 and int(a / 6.4) % 2 == (d > 0):
            color = DRIED[2 if d < 0 else 1]
        i.put(px, py, color)
    return i.image()


def leaf_width(t):
    """The leaf's half width at t (root 0, tip 1) as a share of its widest, before its lobes."""
    return min(1.0, (math.sin(math.pi * min(1.0, max(0.0, t) ** 0.72)) ** 0.7) * 1.02)


def lobe(along, side, spacing):
    """Which lobe a point lies in, counted along the side veins that sweep toward the tip, and how far across it (0 to 1).
    The two halves alternate, as a leaf's do."""
    at = along / spacing - abs(side) * 0.62 / spacing + (0.45 if side > 0 else 0.0)
    return math.floor(at), at - math.floor(at)


def leaf_edge(along, sign, length, half, spacing):
    """The half width at a point along the leaf: rounded lobes with a cut at every side vein's end, a few torn deep."""
    base = leaf_width(along / length) * half
    number, across = lobe(along, sign * base, spacing)
    torn = (number * 7 + (3 if sign > 0 else 0)) % 5 == 1
    cut = max(0.0, 1 - min(across, 1 - across) / 0.24) ** 1.2
    middle = max(0.0, math.sin(math.pi * min(1.0, max(0.0, along / length)))) ** 0.5
    return base * (1 - (0.52 if torn else 0.3) * cut * middle)


def great_leaf(along, side, length, half, spacing):
    """The glider's leaf over a grid of texels, each at along (0 the root, length the tip) and side of the midrib: whether it
    is leaf, its shade, whether it is the dried rim (a shade of DRIED) and whether it is a vein. The skin bulges between the side veins and is lit
    from the grid's upper left like every sprite; the veins stand out of it pale and branch toward the rim."""
    rows, columns = along.shape
    inside, height = np.zeros((rows, columns), bool), np.zeros((rows, columns))
    extra, dried, vein = np.zeros((rows, columns)), np.zeros((rows, columns), bool), np.zeros((rows, columns), bool)
    texel = spacing / 13  # how fine the drawing is, 1 for the model's skin
    for r in range(rows):
        for c in range(columns):
            a, d = float(along[r, c]), float(side[r, c])
            if not 0 <= a <= length:
                continue
            s, edge = abs(d), leaf_edge(a, 1 if d > 0 else -1, length, half, spacing)
            if s > edge:
                continue
            inside[r, c] = True
            number, across = lobe(a, d, spacing)
            near = min(across, 1 - across) * spacing
            out = s / max(edge, 0.1)
            bulge = math.sin(math.pi * across) ** 0.75
            height[r, c] = spacing * 0.2 * bulge * min(1.0, s / (spacing * 0.45)) - spacing * 0.16 * out ** 5
            patch = (int(a / (2.2 * max(texel, 0.45))) * 7 + int(d / (2.2 * max(texel, 0.45))) * 13 + number * 5) % 11
            extra[r, c] = (0.35 if patch < 2 else -0.35 if patch > 8 else 0) + 0.5 * out - 0.5 * (near < spacing * 0.16) - 0.6 * (s < spacing * 0.2)
            # Fine veins leave each side vein in turn, half way across to the next
            if texel > 0.8 and (s + across * spacing * 0.5) % 6.5 < 1 and 0.1 < across < 0.62 and s > 5:
                extra[r, c] += 1.0
            thick = 1.5 * (1 - 0.65 * a / length) if texel > 0.8 else 0.8
            if s < thick or (near < (0.85 if texel > 0.8 else 0.5) * (1.15 - 0.6 * out) and out < 0.93):
                vein[r, c] = True
                extra[r, c] = 7.6 - 1.6 * out if s < thick else 6.4 - 1.8 * out
            rim = edge - s
            if (number * 11 + (5 if d > 0 else 0)) % 4 != 2 and 0.2 < across < 0.86 and rim < (2.6 if texel > 0.8 else 1.1) * math.sin(math.pi * across):
                dried[r, c] = True
    gy, gx = np.gradient(height)
    lit = (gx * 0.5 + gy * 0.62 + 0.62) / np.sqrt(gx ** 2 + gy ** 2 + 1)
    # The raised side turns to the light where the skin climbs away from it
    shades = np.where(vein, extra, 3.4 + (0.62 - lit) * -5.2 * -1 + extra)
    shades = np.where(dried, 1.2 + (0.62 - lit) * 3 + extra, shades)
    shades = np.clip(np.floor(shades), 0, np.where(dried, len(DRIED) - 1, len(BLADE) - 1)).astype(int)
    return inside, shades, dried, vein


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

    def __init__(self, name, width, height, density=1):
        """density is how many texels a model unit takes on the boxes' faces."""
        self.name, self.density = name, density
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
            faces[key] = {"uv": self.patch(w * self.density, h * self.density, lambda x, y, pw, ph, key=key: paint(key, x, y, pw, ph)), "texture": 0}
        self.add({"name": name, "box_uv": False, "rescale": False, "locked": False, "from": list(low), "to": list(high),
                  "autouv": 0, "color": 0, "origin": list(origin), "rotation": list(rotation), "type": "cube", "faces": faces})

    def beam(self, name, start, end, r, paint):
        """A box of half width r from one point to another."""
        d = [end[k] - start[k] for k in range(3)]
        long = math.sqrt(sum(c * c for c in d))
        self.cube(name, [start[0] - r, start[1], start[2] - r], [start[0] + r, start[1] + long, start[2] + r], paint, start,
                  euler(math.degrees(math.atan2(d[0], d[2])), math.degrees(math.acos(d[1] / long))))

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


def berry(face, x, y, w, h):
    """A glowfruit: amber, pale where the light falls."""
    level = 2 if face in ("up", "west", "north") else 1
    return AMBER[min(4, level + (x + y < w * 0.7) - (x + y > w * 1.4))]


def leaf_glider_model():
    m = Model("leaf_glider", 256, 256, density=2)
    length, half, spacing = 54, 20, 6.5

    def skin(under):
        y, x = np.mgrid[0:length * 2, 0:half * 4] + 0.5
        inside, shades, dried, vein = great_leaf(y, x - half * 2, length * 2, half * 2, spacing * 2)

        def paint(px, py, w, h):
            shade = shades[py, px]
            if not inside[py, px]:
                return DRIED[1]
            if dried[py, px]:
                return DRIED[max(0, shade - under)]
            # Light comes through the underside: paler skin, its veins the dark lines
            if under:
                return BLADE[2 if vein[py, px] else 4 if shade < 3 else 5 if shade < 5 else 6]
            return BLADE[shade]
        return paint

    top, bottom = m.patch(half * 4, length * 2, skin(0)), m.patch(half * 4, length * 2, skin(1))
    rim = m.patch(4, 4, lambda x, y, w, h: DRIED[1 if (x + y) % 2 else 2])

    def surface(along, x):
        """How high the leaf stands: arched across and along, every lobe a cushion that hangs at its end, the tip turned up."""
        t = along / length
        _, across = lobe(along, x, spacing)
        edge = max(0.1, leaf_edge(along, 1 if x > 0 else -1, length, half, spacing))
        out = min(1.0, abs(x) / edge)
        return (7.8 - 6.0 * abs(x / half) ** 1.7 - 9 * (t - 0.42) ** 2 * (2.0 if t > 0.42 else 1.2) + 60 * max(0, t - 0.86) ** 1.5
                + 1.1 * math.sin(math.pi * across) * min(1, abs(x) / 4) - 1.5 * out ** 4 * leaf_width(t))

    # The blade: a fine grid from the root (+Z, behind) to the tip (-Z, ahead), its outline that of the lobes
    rows, shares = 54, (-1.0, -0.8, -0.55, -0.28, 0.0, 0.28, 0.55, 0.8, 1.0)
    vertices, uv = {}, {}
    for r in range(rows + 1):
        along = length * (0.012 + 0.976 * r / rows)
        for c, share in enumerate(shares):
            x = share * leaf_edge(along, 1 if share > 0 else -1, length, half, spacing)
            y, z = surface(along, x), length * 0.46 - along
            vertices[f"t{r}_{c}"], vertices[f"b{r}_{c}"] = (x, y + 0.2, z), (x, y - 0.2, z)
            inner = x - math.copysign(min(0.4, abs(x)), x)
            uv[(r, c)] = ((inner + half) * 2, along * 2)
    faces = []

    def quad(keys, rect=None):
        corners = [(0, 0), (0, 3), (3, 3), (3, 0)]
        face = []
        for n, (layer, r, c) in enumerate(keys):
            patch = top if layer == "t" else bottom
            u, v = (rect[0] + corners[n][0], rect[1] + corners[n][1]) if rect else (patch[0] + uv[(r, c)][0], patch[1] + uv[(r, c)][1])
            face.append((f"{layer}{r}_{c}", round(u, 3), round(v, 3)))
        faces.append(face)

    last = len(shares) - 1
    for r in range(rows):
        for c in range(last):
            quad([("t", r, c), ("t", r, c + 1), ("t", r + 1, c + 1), ("t", r + 1, c)])
            quad([("b", r, c + 1), ("b", r, c), ("b", r + 1, c), ("b", r + 1, c + 1)])
        quad([("b", r, 0), ("t", r, 0), ("t", r + 1, 0), ("b", r + 1, 0)], rim)
        quad([("t", r, last), ("b", r, last), ("b", r + 1, last), ("t", r + 1, last)], rim)
    m.group("leaf")
    m.mesh("blade", vertices, faces)

    # The frame under it: a grown branch down its middle, thinner toward the tip, and a rib out along every other vein
    def under(along, x, drop):
        return x, surface(along, x) - drop, length * 0.46 - along
    m.group("frame")
    stops = (-1, 7, 15, 23, 31, 39, 46)
    middle = [under(max(1, a), 0.35 * (-1) ** n, 1.0) for n, a in enumerate(stops)]
    for n, (a, b) in enumerate(zip(middle, middle[1:])):
        m.beam(f"branch_{n}", a, b, 1.15 - 0.13 * n, bark)
    for n, along in enumerate((9, 19, 29)):
        x, y, z = under(along, 0, 1.0)
        m.cube(f"lashing_{n}", [x - 1.45 + n * 0.12, y - 1.4 + n * 0.12, z - 1], [x + 1.45 - n * 0.12, y + 0.9, z + 1], vine, (x, y, z), (0, 0, 8 - 9 * n))
        for sign, name in ((-1, "left"), (1, "right")):
            reach = 0.78 * leaf_edge(along + 6, sign, length, half, spacing)
            bend = under(along + reach * 0.31, sign * reach * 0.5, 0.75)
            m.beam(f"rib_{name}_{n}", under(along, 0, 0.9), bend, 0.55, bark)
            m.beam(f"rib_{name}_{n}_end", bend, under(along + reach * 0.62, sign * reach, 0.6), 0.38, bark)
    # The stalk behind, a short one curled up like a fern's
    stalk = [middle[0], (0.3, 6.6, 28.4), (0.1, 8.2, 30.4), (-0.2, 10.2, 30.2), (-0.1, 10.8, 28.6), (0.1, 9.7, 27.8)]
    for n, (a, b) in enumerate(zip(stalk, stalk[1:])):
        m.beam(f"stalk_{n}", a, b, 0.95 - 0.13 * n, bark)
    # Two wrapped wooden grips on vines (the model's origin lies between the fists, so the grips lie at height 0)
    for sign, name in ((-1, "left"), (1, "right")):
        x = sign * 5.2
        m.cube(f"grip_{name}", [x - 0.6, -0.6, -3.4], [x + 0.6, 0.6, 3.4], bark)
        for z, end in ((-2.6, "front"), (2.6, "back")):
            m.cube(f"wrap_{name}_{end}", [x - 0.85, -0.85, z - 0.55], [x + 0.85, 0.85, z + 0.55], vine)
            high = under(length * 0.46 - z * 2.1, sign * 6.6, 0.7)
            knee = (x + sign * 1.1, high[1] * 0.5, z * 1.35)
            m.beam(f"rope_{name}_{end}_low", (x, 0, z), knee, 0.42, vine)
            m.beam(f"rope_{name}_{end}_high", knee, high, 0.42, vine)
        # A sprig of glowfruit left growing where the ropes are tied
        fx, fy, fz = under(length * 0.46 - 5.4, sign * 6.6, 0.7)
        for k, (dx, dy, dz) in enumerate(((0.9, -1.9, 0.6), (-0.5, -2.7, 1.4), (0.3, -1.6, 2.2))):
            m.cube(f"fruit_{name}_{k}", [fx + dx * sign - 0.7, fy + dy - 0.7, fz + dz - 0.7], [fx + dx * sign + 0.7, fy + dy + 0.7, fz + dz + 0.7], berry)
        m.cube(f"leaflet_{name}", [fx - 1.4, fy - 0.7, fz - 3.4], [fx + 1.4, fy - 0.4, fz], leaflet, (fx, fy, fz), (22, sign * 30, 0))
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
