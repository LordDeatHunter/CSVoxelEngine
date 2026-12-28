"""Placeholder art of the whips (USER_TODO.md "Whips").

Writes, under OpenGLTest/assets, for each of hide_whip, bone_whip, barbed_whip, rimesteel_whip, magmasteel_whip, stormlash:
  textures/items/<whip>.png            the 32x32 icon: the lash coiled up, its handle to the lower left
  models/item/<whip>.bbmodel + .png    the handle, drawn in the hand; the lash leaves its "tip" locator
  models/item/<whip>_segment.bbmodel   one piece of the lash: a block along +Y, a block wide, squeezed to size in the game
  models/item/<whip>_knot.bbmodel      what sits on every so many pieces (not every whip has one)
  models/item/<whip>_tip.bbmodel       the end of the lash, base at the origin, point toward +Y

Each material is one ramp, dark to light with its hue shifted; a lash is lit from the upper left across its round and
patterned along its length (plait, vertebrae, links, plates, bells). No noise and no blends. Deterministic. Run from the
repo root:
    python -I tools/generate-whip-art.py
Delete it once the art is redrawn by hand; never run it again over hand-edited files.
"""
import json
import math
import os

from PIL import Image
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

ASSETS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets")
ICONS = os.path.join(ASSETS, "textures", "items")
MODELS = os.path.join(ASSETS, "models", "item")

HIDE = [(52, 32, 29), (84, 51, 41), (115, 69, 46), (144, 87, 55), (169, 110, 67), (196, 143, 91), (219, 179, 130)]
LEATHER = [(38, 24, 28), (60, 35, 34), (82, 47, 40), (107, 62, 46), (134, 82, 57), (163, 108, 74)]
BONE = [(89, 69, 53), (132, 107, 82), (168, 142, 108), (198, 177, 139), (220, 202, 172), (239, 226, 198), (255, 245, 220)]
BRONZE = [(46, 25, 9), (75, 42, 15), (104, 60, 22), (147, 92, 37), (190, 124, 52), (238, 182, 98), (255, 236, 178)]
FROST = [(29, 49, 64), (40, 70, 88), (62, 105, 126), (88, 141, 163), (118, 172, 190), (156, 204, 216), (213, 242, 246)]
CRUST = [(24, 16, 20), (44, 24, 26), (70, 33, 31), (99, 43, 33), (128, 56, 36)]
EMBER = [(128, 46, 28), (196, 84, 36), (232, 122, 48), (250, 164, 78), (255, 210, 134)]
GEL = [(56, 38, 66), (84, 58, 92), (116, 82, 122), (148, 108, 150), (178, 138, 176), (206, 172, 200)]
SPARK = [(52, 96, 130), (84, 146, 178), (134, 196, 214), (196, 234, 236)]
WOOD = [(45, 30, 22), (72, 48, 32), (104, 70, 43), (138, 97, 58), (172, 128, 78)]


# --- Icons ---------------------------------------------------------------------------------------------------------

def curve(points, steps=10):
    """A Catmull-Rom curve through the points."""
    ext, out = [points[0]] + list(points) + [points[-1]], []
    for a, b, c, d in zip(ext, ext[1:], ext[2:], ext[3:]):
        for s in range(steps):
            t = s / steps
            out.append(tuple(0.5 * (2 * b[k] + (c[k] - a[k]) * t + (2 * a[k] - 5 * b[k] + 4 * c[k] - d[k]) * t * t
                                    + (3 * b[k] - a[k] - 3 * c[k] + d[k]) * t ** 3) for k in (0, 1)))
    return out + [points[-1]]


def loop(cx, cy, rx, ry, start, sweep, tilt=0.0):
    """An arc of a tilted ellipse as a polyline, in degrees, y down."""
    out = []
    for n in range(int(abs(sweep) / 8) + 1):
        a = math.radians(start + sweep * n / int(abs(sweep) / 8))
        x, y, t = rx * math.cos(a), ry * math.sin(a), math.radians(tilt)
        out.append((cx + x * math.cos(t) - y * math.sin(t), cy + x * math.sin(t) + y * math.cos(t)))
    return out


class Icon:
    def __init__(self):
        self.px = {}

    def tube(self, points, r0, r1, skin, line):
        """A round strand along a polyline; skin(lit, along, side) gives a texel's color from how much it faces the
        light (-1 to 1), how many texels along it lies and which side of the middle (-1 to 1)."""
        total = sum(math.dist(a, b) for a, b in zip(points, points[1:]))
        inside = {}
        for y in range(32):
            for x in range(32):
                px, py, best, before = x + 0.5, y + 0.5, None, 0.0
                for a, b in zip(points, points[1:]):
                    dx, dy = b[0] - a[0], b[1] - a[1]
                    long = math.hypot(dx, dy) or 1e-6
                    t = max(0.0, min(1.0, ((px - a[0]) * dx + (py - a[1]) * dy) / long ** 2))
                    ox, oy = px - a[0] - dx * t, py - a[1] - dy * t
                    d = math.hypot(ox, oy)
                    if best is None or d < best[0]:
                        best = (d, ox, oy, before + long * t, (dx * oy - dy * ox) / long)
                    before += long
                d, ox, oy, along, side = best
                r = r0 + (r1 - r0) * along / total
                if d <= r:
                    inside[(x, y)] = skin(-(ox + oy) * 0.7071 / r, along, side / r)
        self.paint(inside, line)

    def stamp(self, x, y, rows, ramp, line):
        """Text rows at (x, y): a digit is a shade of the ramp, '.' nothing."""
        self.paint({(x + dx, y + dy): ramp[int(ch)] for dy, row in enumerate(rows) for dx, ch in enumerate(row) if ch != "."}, line)

    def paint(self, cells, line):
        for (x, y) in cells:
            for q in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                if q not in cells and 0 <= q[0] < 32 and 0 <= q[1] < 32:
                    self.px[q] = line
        self.px.update({p: c for p, c in cells.items() if 0 <= p[0] < 32 and 0 <= p[1] < 32})

    def save(self, name):
        img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
        for p, c in self.px.items():
            img.putpixel(p, c + (255,))
        img.save(os.path.join(ICONS, name + ".png"))


def shade(ramp, lit, shift=0.0):
    """The shade of a round thing: the ramp from its second color up, by how much it faces the light."""
    level = 1 + (lit + 1) / 2 * (len(ramp) - 1.4) + shift
    return ramp[max(1, min(len(ramp) - 1, int(level)))]


def plait(ramp):
    """Leather strips crossing over each other: a notch runs slantwise across the strand every few texels."""
    return lambda lit, along, side: shade(ramp, lit, -1.6 if (along + side * 1.7) % 4 < 1.15 else 0.3)


def wrap(ramp, dark):
    """A grip bound with a cord."""
    return lambda lit, along, side: shade(ramp, lit) if (along - side * 0.8) % 3 >= 1 else shade(dark, lit, -0.5)


def grip_line(end=(13.4, 18.6)):
    return [(3.4, 28.6), end]


def hide_whip():
    i, skin = Icon(), plait(HIDE)
    i.tube(curve([(22, 20), (26, 23.5), (25, 27.5), (29, 29.4)]), 1.25, 0.7, skin, HIDE[0])
    i.tube(loop(18, 11.5, 10.6, 8.2, 150, 360, -12), 1.7, 1.7, skin, HIDE[0])
    i.tube(loop(18.4, 11.6, 6.4, 4.4, 120, 400, -12), 1.45, 1.45, skin, HIDE[0])
    i.tube(grip_line(), 1.9, 1.6, wrap(WOOD, HIDE), WOOD[0])
    i.tube([(3, 29), (4, 28)], 2.2, 2.2, lambda lit, along, side: shade(HIDE, lit), HIDE[0])
    i.stamp(28, 28, ["4.", "34", ".3"], HIDE, HIDE[0])
    i.save("hide_whip")


def vertebrae(lit, along, side):
    at = along % 4.2
    return shade(BONE, lit, 0.4) if at > 1.3 else shade(BONE, lit, -2.6)


def bone_whip():
    i = Icon()
    # The spine lies in one wide open coil, its vertebrae's ridge on the outside, the tail curled in
    ring = loop(18.5, 12, 9.4, 8.4, 140, 330, 18)
    for n in range(3, len(ring) - 2, 5):
        x, y = ring[n]
        out = math.hypot(x - 18.5, y - 12)
        i.tube([(x, y), (x + (x - 18.5) / out * 2.9, y + (y - 12) / out * 2.9)], 1.0, 0.55, lambda lit, a, s: shade(BONE, lit), BONE[0])
    i.tube(ring, 1.9, 1.5, vertebrae, BONE[0])
    i.tube(curve([ring[-1], (15, 17), (13.5, 12), (17, 9), (21, 11.5), (19.6, 14.4)]), 1.4, 0.7, vertebrae, BONE[0])
    i.tube(grip_line((12, 20)), 1.7, 1.7, wrap(BONE, LEATHER), BONE[0])
    i.stamp(1, 26, [".454.", "45432", "34321", ".2323", "...2."], BONE, BONE[0])
    i.save("bone_whip")


def barbed_whip():
    i, skin = Icon(), plait(LEATHER)
    rings = [loop(17, 11.4, 9.4, 6.8, 160, 360, -28), loop(17.4, 13, 5.6, 4.4, 200, 330, -28)]
    for ring, first, gap in ((rings[0], 2, 6), (rings[1], 4, 8)):
        for n in range(first, len(ring), gap):
            x, y = ring[n]
            dx, dy = x - 18.2, y - 11.8
            far = math.hypot(dx, dy)
            i.tube([(x, y), (x + dx / far * 4.2 + 0.4, y + dy / far * 4.2)], 1.5, 0.85, lambda lit, a, s: shade(BRONZE, lit, 1.4), BRONZE[0])
    for ring in rings:
        i.tube(ring, 1.6, 1.5, skin, LEATHER[0])
    i.tube(curve([(22, 18), (24.6, 21.5), (24, 25)]), 1.3, 1.0, skin, LEATHER[0])
    i.stamp(22, 24, [".55.", "5543", "4432", ".432", ".32.", "..2."], BRONZE, BRONZE[0])
    i.tube(grip_line(), 1.8, 1.7, wrap(LEATHER, BRONZE), LEATHER[0])
    for at in ((3.4, 28.6), (12.6, 19.4)):
        i.tube([(at[0] - 0.9, at[1] - 0.9), (at[0] + 0.9, at[1] + 0.9)], 1.5, 1.5, lambda lit, a, s: shade(BRONZE, lit), BRONZE[0])
    i.save("barbed_whip")


def rimesteel_whip():
    i = Icon()
    # A chain: every other link lies flat, open in the middle, the ones between stand on edge
    path = loop(17.6, 11.5, 10.2, 8.0, 52, -372, 8)[::-1]
    path += curve([path[-1], (25, 19), (24.4, 22)], 6)[1:]
    spaced, walked = [path[0]], 0.0
    for a, b in zip(path, path[1:]):
        walked += math.dist(a, b)
        if walked >= 3.6:
            spaced.append(b)
            walked = 0.0
    for n, (a, b) in enumerate(zip(spaced, spaced[1:])):
        flat = n % 2 == 0
        i.tube([a, b], 1.75 if flat else 0.9, 1.75 if flat else 0.9,
               (lambda lit, along, side: FROST[1] if abs(side) < 0.32 and 0.7 < along < 3 else shade(FROST, lit, 0.4)) if flat
               else (lambda lit, along, side: shade(FROST, lit, -0.6)), FROST[0])
    i.stamp(21, 20, ["..56", ".565", "5654", "5543", ".543", ".43.", "..3."], FROST, FROST[0])
    i.tube(grip_line(), 1.8, 1.6, wrap(FROST[:5], LEATHER), FROST[0])
    i.tube([(2.6, 27.8), (4.4, 29.6)], 1.2, 1.2, lambda lit, a, s: shade(FROST, lit, 0.6), FROST[0])
    i.save("rimesteel_whip")


def plates(lit, along, side):
    at = along % 4.6
    if at < 1.15:
        return EMBER[2 if abs(side) < 0.45 else 0]
    return shade(CRUST, lit, 0.5 if at > 3.4 else 0)


def magmasteel_whip():
    i = Icon()
    outer = loop(18.6, 12, 9.8, 8.8, 135, 360, -40)
    for n in (6, 17, 28, 39):
        x, y = outer[n]
        i.tube(curve([(x, y), (x + (x - 18.6) * 0.3, y + (y - 12) * 0.3), (x + (x - 18.6) * 0.32 - (y - 12) * 0.22, y + (y - 12) * 0.32 + (x - 18.6) * 0.22)], 5),
               1.1, 0.6, lambda lit, a, s: shade(EMBER, lit), CRUST[0])
    i.tube(outer, 2.1, 1.9, plates, CRUST[0])
    i.tube(curve([(12, 17.6), (13, 10), (19, 7), (23.5, 11), (20.5, 15.5), (17, 13)]), 1.7, 0.9, plates, CRUST[0])
    i.tube(grip_line((11.8, 20.2)), 1.9, 1.9, wrap(CRUST, EMBER), CRUST[0])
    i.stamp(1, 26, [".21..", "2321.", "12321", ".1232", "..12."], EMBER, CRUST[0])
    i.save("magmasteel_whip")


def tendril(lit, along, side):
    return shade(SPARK, lit, 0.6) if abs(side + 0.1) < 0.3 and along % 6 > 1.6 else shade(GEL, lit, 0.3 if along % 6 > 1.6 else 1.6)


def stormlash():
    i = Icon()
    # Two trailing arms and the long one: a jellyfish's, with a live thread down its middle and stinging bells
    i.tube(curve([(22, 19), (27, 20), (27, 25), (30, 27.6)]), 1.1, 0.5, tendril, GEL[0])
    i.tube(curve([(18, 20), (21, 23), (19.4, 27), (22.4, 30)]), 0.9, 0.5, tendril, GEL[0])
    ring = loop(18, 11.4, 9.8, 7.6, 150, 372, 24)
    i.tube(ring, 1.8, 1.5, tendril, GEL[0])
    i.tube(loop(17.8, 11.6, 5.4, 3.6, 60, 372, 24), 1.35, 1.1, tendril, GEL[0])
    for n in (8, 20, 32, 43):
        x, y = ring[n]
        i.stamp(int(x) - 1, int(y) - 1, [".45.", "4553", "3432", ".22."], GEL, GEL[0])
    i.tube(grip_line((12.4, 19.6)), 1.7, 1.9, wrap(GEL[:5], SPARK), GEL[0])
    i.stamp(0, 25, [".332.", "33322", "33221", "22211", ".211."], [SPARK[0], SPARK[1], SPARK[2], SPARK[3]], SPARK[0])
    i.save("stormlash")


# --- Models --------------------------------------------------------------------------------------------------------

DIM = {"up": 1, "north": 0, "west": 0, "south": -1, "east": -1, "down": -2}


class Model:
    """A Blockbench project whose boxes' faces each own a patch of the skin, painted as they are added."""

    def __init__(self, name, texels=(1, 1), size=32):
        """texels is how many a model unit takes across a box and along it."""
        self.name, self.texels = name, texels
        self.skin = Image.new("RGBA", (size, size), (0, 0, 0, 0))
        self.elements, self.x, self.y, self.row = [], 0, 0, 0

    def uuid(self, n):
        return "77686970-%04x-4000-8000-%012d" % (sum(map(ord, self.name)), n)

    def patch(self, w, h, paint):
        w, h = max(1, round(w)), max(1, round(h))
        if self.x + w > self.skin.width:
            self.x, self.y, self.row = 0, self.y + self.row, 0
        if self.y + h > self.skin.height:
            raise SystemExit(f"{self.name}: the skin is full")
        for y in range(h):
            for x in range(w):
                self.skin.putpixel((self.x + x, self.y + y), paint(x, y, w, h) + (255,))
        uv = [self.x, self.y, self.x + w, self.y + h]
        self.x, self.row = self.x + w, max(self.row, h)
        return uv

    def box(self, low, high, paint, origin=(0, 0, 0), turn=(0, 0, 0)):
        """A box; paint(face, x, y, w, h) colors a texel of a face, y down the box."""
        (sx, sy, sz), (across, along), faces = (high[k] - low[k] for k in range(3)), self.texels, {}
        for face, w, h in (("north", sx * across, sy * along), ("east", sz * across, sy * along), ("south", sx * across, sy * along),
                           ("west", sz * across, sy * along), ("up", sx * across, sz * across), ("down", sx * across, sz * across)):
            faces[face] = {"uv": self.patch(w, h, lambda x, y, pw, ph, face=face: paint(face, x, y, pw, ph)), "texture": 0}
        n = len(self.elements) + 1
        self.elements.append({"name": f"box_{n}", "box_uv": False, "rescale": False, "locked": False, "from": list(low), "to": list(high),
                              "autouv": 0, "color": 0, "origin": list(origin), "rotation": list(turn), "type": "cube", "faces": faces,
                              "uuid": self.uuid(n)})

    def tip(self, y):
        self.elements.append({"name": "tip", "type": "locator", "position": [0, y, 0], "rotation": [0, 0, 0],
                              "ignore_inherited_scale": False, "visibility": True, "locked": False, "uuid": self.uuid(900)})

    def save(self):
        w, h = self.skin.size
        base = os.path.join(MODELS, self.name)
        project = {
            "meta": {"format_version": "4.0", "model_format": "free", "box_uv": False},
            "name": self.name, "resolution": {"width": w, "height": h},
            "textures": [{"id": "0", "name": self.name + ".png", "source": self.name + ".png", "width": w, "height": h,
                          "uv_width": w, "uv_height": h, "particle": False, "use_as_default": False, "render_mode": "default"}],
            "elements": self.elements,
            "outliner": [{"name": "whip", "origin": [0, 0, 0], "uuid": self.uuid(901), "export": True, "isOpen": True, "visibility": True,
                          "rotation": [0, 0, 0], "children": [e["uuid"] for e in self.elements]}],
        }
        self.skin.save(base + ".png")
        with open(base + ".bbmodel", "w", newline="\r\n") as f:
            json.dump(project, f, indent=1)
            f.write("\n")


def level(ramp, base, face, more=0):
    return ramp[max(0, min(len(ramp) - 1, base + DIM[face] + more))]


def solid(ramp, base):
    """A worked piece: a lit upper left edge, a dark lower right one."""
    return lambda f, x, y, w, h: level(ramp, base, f, (x == 0 or y == 0) - (w > 1 and x == w - 1 or h > 1 and y == h - 1))


def bound(ramp, cord, base=3):
    """A grip wound with a cord every third row, slanting round."""
    return lambda f, x, y, w, h: level(cord, len(cord) // 2, f) if (y + (x if f in ("north", "south") else 2 - x)) % 3 == 0 else level(ramp, base, f, x == 0)


def braid(ramp, base=3):
    return lambda f, x, y, w, h: level(ramp, base, f, (-2 if (x + y) % 4 == 0 else 1 if (x + y) % 4 == 2 else 0))


def handle(name, grip, ends, grip_paint, extra):
    """The handle: a grip, a pommel and a collar, 16 units or so long, the lash leaving its upper end."""
    m = Model(name)
    r = grip
    m.box([-r, -9, -r], [r, 6, r], grip_paint)
    extra(m)
    m.tip(ends)
    m.save()


def segment(name, build, texels=(0.25, 0.625)):
    m = Model(name, texels, 64)
    build(m)
    m.save()


def part(name, build, size=32):
    m = Model(name, (1, 1), size)
    build(m)
    m.save()


def turned(quarter):
    return (0, quarter * 90, 0)


def models():
    diag = (0, 45, 0)

    # Hide: a plait of three strips about a stick, ending in a frayed popper
    def hide_ends(m):
        m.box([-1.9, -11, -1.9], [1.9, -8.6, 1.9], solid(HIDE, 4), turn=diag)
        m.box([-1.7, 5, -1.7], [1.7, 8, 1.7], braid(HIDE))
        m.box([-1.2, 7.5, -1.2], [1.2, 10, 1.2], braid(HIDE), turn=diag)
    handle("hide_whip", 1.3, 9.6, bound(WOOD, HIDE, 3), hide_ends)
    segment("hide_whip_segment", lambda m: (m.box([-7, 0, -4.5], [7, 16, 4.5], braid(HIDE)), m.box([-4.5, 0, -7], [4.5, 16, 7], braid(HIDE, 2))))

    def hide_tip(m):
        m.box([-0.8, -0.5, -0.8], [0.8, 1.5, 0.8], solid(HIDE, 3))
        for x, z, tall, lean in ((-0.5, 0.2, 5, 9), (0.5, -0.2, 4, -14), (0.1, 0.5, 6, -3)):
            m.box([x - 0.35, 1, z - 0.35], [x + 0.35, 1 + tall, z + 0.35], solid(HIDE, 5), (x, 1, z), (lean / 2, 0, lean))
    part("hide_whip_tip", hide_tip)

    # Bone: vertebrae threaded on sinew, a ridge along one side, a knuckle for a pommel and a fang at the end
    def bone_ends(m):
        m.box([-2.3, -11.4, -1.5], [0.2, -8.6, 1.5], solid(BONE, 5), turn=(0, 0, 0))
        m.box([-0.2, -11, -1.7], [2.3, -8.4, 1.7], solid(BONE, 4))
        m.box([-1.9, 5, -1.9], [1.9, 7.4, 1.9], solid(BONE, 5), turn=diag)
        m.box([-1.1, 7, -1.1], [1.1, 9.6, 1.1], solid(BONE, 4))
    handle("bone_whip", 1.25, 9.2, bound(BONE, LEATHER, 4), bone_ends)

    def vertebra(m):
        m.box([-3, 0, -3], [3, 16, 3], solid(LEATHER, 2))
        m.box([-8, 3, -6.5], [8, 12.5, 6.5], solid(BONE, 5))
        m.box([-5, 5, -10.5], [5, 11, -6], solid(BONE, 4))
        m.box([-12, 5.5, -2], [12, 10, 2.5], solid(BONE, 3))
        m.box([-1.8, 4, 6], [1.8, 11, 14], solid(BONE, 5), (0, 7, 6), (-22.5, 0, 0))
    segment("bone_whip_segment", vertebra)

    def fang(m):
        m.box([-1.1, -0.8, -1.1], [1.1, 1.8, 1.1], solid(BONE, 4))
        m.box([-0.85, 1.4, -0.85], [0.85, 4.4, 0.85], solid(BONE, 5), (0, 1.4, 0), (11, 0, 0))
        m.box([-0.5, 3.9, 0], [0.5, 7, 1.0], solid(BONE, 6), (0, 3.9, 0.5), (33, 0, 0))
    part("bone_whip_tip", fang)

    # Bronze-barbed: dark leather with collars of bronze thorns and a bronze weight
    def barbed_ends(m):
        m.box([-1.8, -11.2, -1.8], [1.8, -8.6, 1.8], solid(BRONZE, 4), turn=diag)
        m.box([-1.75, 4.6, -1.75], [1.75, 6.8, 1.75], solid(BRONZE, 4))
        m.box([-1.2, 6.4, -1.2], [1.2, 9.6, 1.2], braid(LEATHER))
    handle("barbed_whip", 1.35, 9.2, bound(LEATHER, BRONZE, 3), barbed_ends)
    segment("barbed_whip_segment", lambda m: (m.box([-7.5, 0, -5], [7.5, 16, 5], braid(LEATHER)), m.box([-5, 0, -7.5], [5, 16, 7.5], braid(LEATHER, 2))))

    def barbs(m):
        m.box([-1.75, -0.9, -1.75], [1.75, 0.9, 1.75], solid(BRONZE, 4))
        for quarter in range(4):
            m.box([1.2, -0.5, -0.5], [4.0, 0.5, 0.5], solid(BRONZE, 5), (0, 0, 0), (0, quarter * 90 + 45, 22.5))
    part("barbed_whip_knot", barbs)

    def weight(m):
        m.box([-1.0, -0.6, -1.0], [1.0, 1.2, 1.0], solid(BRONZE, 3))
        m.box([-1.5, 1, -1.5], [1.5, 3.6, 1.5], solid(BRONZE, 4), turn=diag)
        m.box([-0.8, 3.4, -0.8], [0.8, 6.6, 0.8], solid(BRONZE, 5))
    part("barbed_whip_tip", weight)

    # Rimesteel: a chain, a flat link and one on edge to a piece, frost grown on it and an ice blade at its end
    def frost_ends(m):
        m.box([-2, -11.4, -0.9], [2, -8.6, 0.9], solid(FROST, 4), (0, -10, 0), (0, 0, 45))
        m.box([-2.6, 4.8, -1.8], [2.6, 6.4, 1.8], solid(FROST, 4))
        m.box([-1.3, 6, -1.3], [1.3, 9.8, 1.3], solid(FROST, 5), turn=diag)
    handle("rimesteel_whip", 1.3, 9.4, bound(LEATHER, FROST, 3), frost_ends)

    def links(m):
        for y, flat in ((-1, True), (7, False)):
            for side in (-1, 1):
                a, b = (side * 6.8 - 2.2, side * 6.8 + 2.2)
                low, high = ([a, y, -2.4], [b, y + 10, 2.4]) if flat else ([-2.4, y, a], [2.4, y + 10, b])
                m.box(low, high, solid(FROST, 4 if side < 0 else 3))
                end = y - 0.4 if side < 0 else y + 8.4
                # Between the side bars: run through them, its faces would lie in theirs and flicker
                low, high = ([-4.6, end, -2.4], [4.6, end + 2, 2.4]) if flat else ([-2.4, end, -4.6], [2.4, end + 2, 4.6])
                m.box(low, high, solid(FROST, 5))
    segment("rimesteel_whip_segment", links, (0.3, 0.6))

    def rime(m):
        m.box([-1.5, -1.4, -1.2], [1.5, 1.4, 1.2], solid(FROST, 5), turn=diag)
        m.box([0.6, -0.6, -0.6], [3.6, 0.6, 0.6], solid(FROST, 6), (0, 0, 0), (0, 22.5, 45))
        m.box([-3.0, -0.5, -0.5], [-0.6, 0.6, 0.6], solid(FROST, 5), (0, 0, 0), (0, 22.5, -22.5))
    part("rimesteel_whip_knot", rime)

    def ice_blade(m):
        m.box([-1.2, -0.8, -1.2], [1.2, 1, 1.2], solid(FROST, 3))
        m.box([-1.9, 0.8, -0.5], [1.9, 5.4, 0.5], solid(FROST, 5))
        m.box([-1.3, 3.8, -0.42], [1.3, 6.4, 0.42], solid(FROST, 6), (0, 5.1, 0), (0, 0, 45))
        m.box([-0.55, 5.8, -0.35], [0.55, 9.4, 0.35], solid(FROST, 6))
    part("rimesteel_whip_tip", ice_blade)

    # Magmasteel: crusted plates over a glowing core, hooks along it, a barbed ember head
    def magma_ends(m):
        m.box([-2.1, -11.6, -2.1], [2.1, -8.8, 2.1], solid(CRUST, 3), turn=diag)
        m.box([-1.1, -12.4, -1.1], [1.1, -11.4, 1.1], solid(EMBER, 3))
        m.box([-2.2, 4.4, -2.2], [2.2, 6, 2.2], solid(CRUST, 3))
        m.box([-1.4, 5.8, -1.4], [1.4, 7, 1.4], solid(EMBER, 3))
        m.box([-1.8, 6.8, -1.8], [1.8, 9.8, 1.8], solid(CRUST, 3), turn=diag)
    handle("magmasteel_whip", 1.4, 9.4, bound(CRUST, EMBER, 3), magma_ends)

    def plate(m):
        m.box([-4.5, 0, -4.5], [4.5, 16, 4.5], solid(EMBER, 3))
        m.box([-8, 2.5, -8], [8, 9, 8], solid(CRUST, 3))
        m.box([-6.2, 8.5, -6.2], [6.2, 13.5, 6.2], solid(CRUST, 4))
    segment("magmasteel_whip_segment", plate)

    def hooks(m):
        m.box([-2.0, -1, -2.0], [2.0, 1, 2.0], solid(CRUST, 3), turn=diag)
        for quarter in (0, 2):
            m.box([1.2, -0.6, -0.6], [3.7, 0.6, 0.6], solid(EMBER, 1), (0, 0, 0), turned(quarter))
            m.box([3.2, -2.8, -0.45], [4.1, 0.4, 0.45], solid(EMBER, 3), (0, 0, 0), turned(quarter))
    part("magmasteel_whip_knot", hooks)

    def ember_head(m):
        m.box([-1.6, -1, -1.6], [1.6, 1.4, 1.6], solid(CRUST, 3))
        m.box([-1.9, 1.2, -1.0], [1.9, 4.2, 1.0], solid(EMBER, 2))
        m.box([-0.9, 3.8, -0.7], [0.9, 8.4, 0.7], solid(EMBER, 3))
        for side in (-1, 1):
            m.box([side * 2.2 - 0.5, -0.6, -0.5], [side * 2.2 + 0.5, 3.4, 0.5], solid(CRUST, 4), (side * 2.0, 3.2, 0), (0, 0, side * 22.5))
    part("magmasteel_whip_tip", ember_head)

    # Stormlash: a sky jellyfish's arm on a cloud-shard pommel, bells along it, two stinging threads at the end
    def storm_ends(m):
        m.box([-2.0, -11.8, -2.0], [2.0, -8.6, 2.0], solid(SPARK, 2), (0, -10, 0), (22.5, 45, 0))
        m.box([-1.9, 4.6, -1.9], [1.9, 7, 1.9], solid(GEL, 4), turn=diag)
        m.box([-1.4, 6.6, -1.4], [1.4, 9.8, 1.4], solid(GEL, 3))
    handle("stormlash", 1.25, 9.4, bound(GEL, SPARK, 3), storm_ends)

    def arm(m):
        thread = lambda f, x, y, w, h: SPARK[3 if y % 5 else 2] if w > 2 and x == w // 2 and f not in ("up", "down") else level(GEL, 4, f, -(x == w - 1))
        m.box([-7.5, 0, -4], [7.5, 16, 4], thread)
        m.box([-4, 0, -7.5], [4, 16, 7.5], thread)
    segment("stormlash_segment", arm)

    def bell(m):
        m.box([-2.5, 0.2, -2.5], [2.5, 1.8, 2.5], solid(GEL, 5))
        m.box([-3.1, -1.2, -3.1], [3.1, 0.4, 3.1], solid(GEL, 4))
        for x, z in ((-2.2, 1.6), (2.0, -2.0), (1.8, 2.2)):
            m.box([x - 0.35, -3.2, z - 0.35], [x + 0.35, -1, z + 0.35], solid(SPARK, 2))
    part("stormlash_knot", bell, 64)

    def stingers(m):
        m.box([-1.5, -0.8, -1.5], [1.5, 1.6, 1.5], solid(GEL, 5), turn=diag)
        for x, z, tall, lean in ((-0.7, 0.3, 7, 11), (0.8, -0.3, 5.5, -11)):
            m.box([x - 0.45, 1, z - 0.45], [x + 0.45, 1 + tall, z + 0.45], solid(SPARK, 2), (x, 1, z), (0, 0, lean))
    part("stormlash_tip", stingers)


if __name__ == "__main__":
    for draw in (hide_whip, bone_whip, barbed_whip, rimesteel_whip, magmasteel_whip, stormlash, models):
        draw()
