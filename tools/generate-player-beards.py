"""Generates the player's facial hair: assets/models/player/beard/<id>.bbmodel with its skin embedded (stubble.png, a paint
over the head) and the assets/data/look/beard entries.

    python -I tools/generate-player-beards.py              (writes the files)
    python -I tools/generate-player-beards.py --check      (exit 1 if any file differs)

Everything is in the player's own space: 16 units a block, the face looks to -Z, +X is its right side. A beard is a shell
that hugs the jaw, thin where it meets the cheek, with rows of tapered locks over it. The mouth (x -1.15..1.15, y 23.3..24)
stays free, a nose may stand above y 24.6, and what hangs far below the chin is in the "Beard" group, which the game turns
back against the head's pitch (BeardPose). A model with two faces lying on each other (they would flicker) is refused.
"""
import io
import json
import math
import sys
from pathlib import Path

from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))

from lowpoly_kit import Rig, center, cross, dot, hash2, sub, unit  # noqa: E402

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"
MODELS = ASSETS / "models" / "player" / "beard"
DATA = ASSETS / "data" / "look" / "beard"

# LookTint: 160 is the chosen color itself, darker its shadows, lighter its highlights
SHADES = (66, 86, 108, 133, 160, 184, 208)
BRONZE = ((92, 62, 40), (140, 98, 56), (186, 140, 82), (222, 184, 122))
DENSITY = 4
# The sizes a skin may have; a style takes the smallest that holds it
SHEETS = (32, 48, 64, 96, 128)
BODY = 3.3
LIGHT = unit([0.35, 0.85, -0.4])
HALF = 3.4
HINGE = (0, 22.6, -3.6)


def shade(value):
    """The swatch of a tone, 0 (darkest) to 6."""
    gray = SHADES[max(0, min(len(SHADES) - 1, int(math.floor(value + 0.5))))]
    return gray, gray, gray, 255


def lit(t):
    return 1.1 * (t.nx * LIGHT[0] + t.ny * LIGHT[1] + t.nz * LIGHT[2])


def broken(strand, along, seed, run=6):
    """How far a strand's tone is off, at a texel along it: strands change tone where they break, not per texel."""
    start = hash2(strand, 17, seed) % run
    return (-1, -0.7, 0, 0, 0, 0, 0.5, 0.8)[hash2(strand, (along + start) // run, seed) % 8]


def strands(seed, tone):
    """Paint for a lock, whose texel rows run along the hair: dark at the root, lightest where it swells, darker again at the
    tip, and dark along both edges, so locks stay apart in a black beard too."""
    def paint(t):
        along = t.x / max(1, t.w - 1)
        swell = 0.75 * math.sin(math.pi * min(1, along * 1.15)) - 0.45
        edge = -0.9 if t.h > 3 and t.y in (0, t.h - 1) else 0
        return shade(BODY + tone + lit(t) + swell + edge + broken(t.y + int(t.nx * 9) * 5, t.x, seed))
    return paint


def fuzz(seed, tone, drop=0.0):
    """Paint for the shell under the locks: short strands that run down the cheek, darker by drop toward the bottom."""
    def paint(t):
        down = (t.high - t.py) / max(0.1, t.high - t.low)
        column = int(math.floor((t.px + t.pz) * DENSITY))
        row = int(math.floor(-t.py * DENSITY))
        return shade(BODY + tone + lit(t) - drop * down + broken(column, row + 400, seed, 4))
    return paint


def bronze(t):
    return BRONZE[max(0, min(3, int(1.6 + 1.6 * lit(t) + (0.5 if t.y == 0 else 0))))] + (255,)


def jaw(u, reach, y):
    """The point a distance outside the head at a height: u is 0 in the middle of the face, 1 at its right edge, and goes on
    along the cheek to 2 at the ear; negative on the left."""
    side, u = (1 if u >= 0 else -1), abs(u)
    if u < 0.95:
        return [side * u * HALF, y, -HALF - reach]
    if u < 1.05:
        return [side * (HALF + reach * 0.75), y, -HALF - reach * 0.75]
    return [side * (HALF + reach), y, -HALF + (u - 1) * HALF]


def outward_at(u):
    side, u = (1 if u >= 0 else -1), abs(u)
    turn = min(1, max(0, (u - 0.7) / 0.6)) * math.pi / 2
    return [side * math.sin(turn), 0, -math.cos(turn)]


class Beard(Rig):
    def __init__(self, name):
        super().__init__(name, SHEETS[0], DENSITY)
        self.bone("Head", (0, 22, 0))
        self.count = 0

    def project(self):
        """The model's text, on the smallest skin its faces fit."""
        for size in SHEETS:
            self.skin = size
            try:
                return self.build({})
            except AssertionError:
                continue
        sys.exit("%s fits no skin" % self.name)

    def seed(self):
        self.count += 1
        return self.count * 7 + len(self.name) * 131

    def lock(self, path, width, thick, taper, tone=0.0, facing=None, bone="Head", bevel=0.55):
        """A bar along a path, wide across the face and thick away from it, its outer side beveled. taper: its size at each
        point of the path."""
        assert len(taper) == len(path)
        rings, last = [], len(path) - 1
        for i, p in enumerate(path):
            ahead = unit(sub(path[min(i + 1, last)], path[max(i - 1, 0)]))
            out = facing or [p[0] * 0.5, 0, p[2]]
            out = unit(sub(out, [dot(out, ahead) * c for c in ahead]))
            across = cross(ahead, out)
            w, d = width * taper[i] / 2, thick * (0.4 + 0.6 * taper[i]) / 2
            rings.append([[p[k] + across[k] * a + out[k] * b for k in range(3)]
                          for a, b in ((-w, -d), (-w * bevel, d), (w * bevel, d), (w, -d))])
        seed = self.seed()
        self.loft("lock", bone, rings, strands(seed, tone + (-0.3, 0, 0.3)[seed % 3]))

    def shell(self, stations, tone=-0.7, drop=0.6):
        """The hair on the jaw itself. stations: (u, top y, bottom y, reach) from one end to the other. Its top edge sinks into
        the cheek, its underside runs back below the chin."""
        rows, n = [], len(stations)
        for u, top, low, reach in stations:
            tall = top - low
            rows.append([jaw(u, -0.15, top), jaw(u, reach * 0.75, top - min(0.3, tall * 0.25)),
                         jaw(u, reach, low + tall * 0.3), jaw(u, reach * 0.6, low),
                         jaw(u, -0.9 if abs(u) < 1.2 else -0.3, max(low + 0.25, 22.12))])
        points = [p for row in rows for p in row]
        faces, m = [], len(rows[0])
        for i in range(n - 1):
            inside = center(rows[i] + rows[i + 1])
            inside = [inside[0] * 0.8, inside[1], inside[2] * 0.8]
            for k in range(m - 1):
                a, b = i * m + k, (i + 1) * m + k
                faces.append(("shell%d" % k, [a, b, b + 1, a + 1], sub(points[b], points[a]), inside))
        for i, k in ((0, 1), (n - 1, n - 2)):
            o, inside = i * m, center(rows[k])
            faces.append(("end", [o, o + 1, o + 2, o + 3], [0, -1, 0], inside))
            faces.append(("end", [o, o + 3, o + 4], [0, -1, 0], inside))
        self.mesh("shell", "Head", points, faces, fuzz(self.seed(), tone, drop))

    def row(self, tufts, width, thick, root=0.05, tone=0.0, taper=(0.75, 1, 0.75, 0.3), curl=0.0):
        """Locks side by side on the jaw. tufts: (u, top y, tip y, reach at the tip), optionally with a slide of the tip
        along the jaw."""
        for n, (u, top, tip, reach, *slide) in enumerate(tufts):
            slide = slide[0] if slide else 0
            lift = 0.1 * (n % 2)
            tall = top - tip
            path = [jaw(u, root + lift, top), jaw(u + slide * 0.25, reach * 0.8 + lift, top - tall * 0.3),
                    jaw(u + slide * 0.7, reach + lift, top - tall * 0.7), jaw(u + slide, reach * (1 - curl) + lift, tip)]
            for p in path:
                # Below the chin the hair gathers toward the middle instead of following the box of the head
                if p[1] < 22:
                    p[0] *= 1 - 0.09 * (22 - p[1])
            self.lock(path, width, thick, taper, tone, facing=outward_at(u))

    def whiskers(self, path, width, thick, taper, tone=0.0):
        """A half of a mustache and its mirror image."""
        for side in (1, -1):
            self.lock([[side * x, y, z] for x, y, z in path], width, thick, taper, tone, facing=[side * 0.25, 0.25, -1])


def mirrored(stations):
    """The whole run of a shell from its right half, listed from the middle outward."""
    return [(-u, *rest) for u, *rest in reversed(stations) if u > 0] + list(stations)


def both(tufts):
    """Tufts of the right side with those of the left; one in the middle stays single."""
    return [(u, *rest) for u, *rest in tufts] + [(-u, top, tip, reach, *[-s for s in slide])
                                                 for u, top, tip, reach, *slide in tufts if u]


# ---- the styles ----

def goatee(b):
    b.shell(mirrored([(0, 23.0, 21.7, 0.4), (0.2, 22.95, 21.75, 0.38), (0.36, 22.6, 21.95, 0.25)]))
    b.row(both([(0.19, 22.95, 21.0, 0.5, -0.06)]), 0.95, 0.5)
    b.row([(0, 23.15, 20.55, 0.62)], 1.05, 0.6, tone=0.3)


def plain_mustache(b, tone=0.0):
    b.whiskers([(0.02, 24.42, -3.55), (0.75, 24.4, -3.8), (1.45, 24.05, -3.75), (1.95, 23.5, -3.5)], 0.72, 0.62,
               (0.8, 1, 0.85, 0.3), tone)


def full_goatee(b):
    plain_mustache(b, 0.2)
    b.shell(mirrored([(0, 23.1, 21.5, 0.45), (0.33, 23.1, 21.55, 0.45), (0.4, 24.0, 21.7, 0.4), (0.6, 23.9, 22.1, 0.3)]))
    b.row(both([(0.5, 24.0, 21.5, 0.5, -0.1), (0.25, 23.1, 20.7, 0.6, -0.06)]), 0.95, 0.5)
    b.row([(0, 23.15, 20.2, 0.75)], 1.1, 0.6, tone=0.3)


def mustache(b):
    plain_mustache(b)
    b.whiskers([(0.12, 24.62, -3.5), (0.9, 24.68, -3.68), (1.75, 24.35, -3.55)], 0.5, 0.45, (0.7, 1, 0.3), -0.5)


def handlebar(b):
    b.whiskers([(0.02, 24.4, -3.55), (0.8, 24.38, -3.88), (1.65, 23.95, -3.95), (2.45, 23.85, -3.95), (3.05, 24.35, -3.95),
                (3.0, 24.95, -3.95), (2.6, 25.05, -3.95)], 0.74, 0.62, (0.8, 1, 0.9, 0.68, 0.5, 0.36, 0.2), 0.1)
    b.whiskers([(0.12, 24.64, -3.5), (0.85, 24.7, -3.7), (1.7, 24.3, -3.6)], 0.46, 0.45, (0.7, 1, 0.3), -0.5)


def walrus(b):
    b.whiskers([(0.02, 24.4, -3.6), (0.8, 24.42, -3.85), (1.7, 24.0, -3.85), (2.25, 23.1, -3.65), (2.35, 22.4, -3.55)], 1.05, 0.8,
               (0.75, 1, 1, 0.8, 0.35), -0.6)
    # The brush over it, combed out from the middle: longest past the corners of the mouth
    for n, (x, reach, tip) in enumerate(((0.32, 0.85, 23.88), (0.95, 1.6, 23.55), (1.5, 2.15, 22.75))):
        b.whiskers([(x - 0.3, 24.62, -3.8 - 0.06 * n), (x + 0.15, 24.4, -4.3 - 0.06 * n), (reach, tip, -4.15 - 0.06 * n)], 0.95,
                   0.5, (0.7, 1, 0.45), 0.25)


# The run of a beard from the chin round the jaw to the sideburn, before the ear
def full_run(low, reach, cheek=0.0):
    return mirrored([(0, 23.1, low, reach), (0.34, 23.1, low, reach), (0.41, 24.15, low + 0.05, reach),
                     (0.7, 24.05 + cheek, low + 0.15, reach), (1, 24.2 + cheek, low + 0.35, reach),
                     (1.3, 24.6 + cheek, 22.2, min(reach, 0.36)), (1.52, 25.9, 22.7, min(reach, 0.34)),
                     (1.75, 26.3, 23.8, 0.3)])


def boxed(b):
    plain_mustache(b, 0.1)
    b.shell(full_run(21.55, 0.5), tone=0.0, drop=0.9)
    # Clipped short: low, broad tufts that end on one line
    b.row(both([(0.26, 22.95, 21.5, 0.66), (0.68, 23.95, 21.7, 0.6)]), 1.5, 0.46, taper=(0.85, 1, 1, 0.85), tone=0.2, curl=0.45)
    b.row([(0, 22.75, 21.35, 0.82)], 1.05, 0.5, taper=(0.8, 1, 1, 0.8), tone=0.35, curl=0.45)


def bushy(b, low, tip):
    """The full beard the longest ones grow out of."""
    plain_mustache(b, 0.2)
    b.whiskers([(0.12, 24.62, -3.5), (0.9, 24.68, -3.68), (1.75, 24.35, -3.55)], 0.5, 0.45, (0.7, 1, 0.3), -0.4)
    b.shell(full_run(low, 0.55, 0.25), tone=-0.9)
    b.row(both([(1.6, 25.9, 23.3, 0.24, -0.06), (1.33, 24.7, 22.0, 0.3, -0.12)]), 1.05, 0.34, taper=(0.6, 1, 0.9, 0.35))
    b.row(both([(1.04, 24.2, tip + 0.75, 0.62, -0.16), (0.72, 24.15, tip + 0.4, 0.75, -0.12)]), 1.35, 0.6)
    b.row(both([(0.5, 23.7, tip + 0.1, 1.05, -0.12), (0.2, 23.05, tip - 0.2, 1.0, -0.05)]), 1.25, 0.6, tone=0.25)


def full(b):
    bushy(b, 21.4, 20.2)
    b.row([(0, 22.7, 19.7, 1.2)], 1.2, 0.6, tone=0.4)


def hanging(b, points, width, thick, taper, tone=0.0):
    b.lock(points, width, thick, taper, tone, facing=[points[0][0] * 0.12, 0, -1], bone="Beard")


def long(b):
    b.bone("Beard", HINGE)
    bushy(b, 21.4, 20.6)
    for x, tip, out, wide, tone in ((1.35, 18.6, -3.95, 1.25, -0.4), (-1.35, 18.9, -3.95, 1.25, -0.4),
                                    (0.75, 17.4, -4.2, 1.4, 0.0), (-0.75, 17.7, -4.2, 1.4, 0.0), (0, 16.7, -4.5, 1.5, 0.35)):
        hanging(b, [[x * 0.8, 22.7, -3.95], [x * 1.05, 21.2, out - 0.15], [x, 19.6 if tip < 18.5 else 20.0, out - 0.1],
                    [x * 0.6, tip, out + 0.1]], wide, 0.85, (0.7, 1, 0.85, 0.25), tone)


def braided(b):
    b.bone("Beard", HINGE)
    bushy(b, 21.4, 20.9)
    # The plait: lobes crossing from side to side, each lying over the one before
    y, size = 21.7, 1.0
    for n in range(7):
        side = 1 if n % 2 == 0 else -1
        hanging(b, [[side * 0.85 * size, y + 0.55 * size, -4.15], [side * 0.45 * size, y, -4.5],
                    [-side * 0.3 * size, y - 0.75 * size, -4.4], [-side * 0.5 * size, y - 1.15 * size, -4.05]],
                1.15 * size, 0.95 * size, (0.6, 1, 0.9, 0.4), 0.25)
        y -= 0.62 * size
        size *= 0.955
    b.box("ring", "Beard", (-0.55, y - 0.35, -4.75), (0.55, y + 0.25, -3.75), bronze)
    for x, tip in ((-0.3, y - 1.3), (0.3, y - 1.15), (0.02, y - 1.6)):
        out = -4.4 if x == 0.02 else -4.2
        hanging(b, [[x * 0.8, y - 0.1, out], [x * 1.4, y - 0.75, out - 0.05], [x, tip, out + 0.05]], 0.62, 0.55, (0.8, 1, 0.3), 0.1)


def mutton_chops(b):
    b.shell([(1.75, 26.4, 23.6, 0.3), (1.52, 26.0, 22.5, 0.36), (1.3, 25.0, 22.15, 0.4), (1, 24.5, 22.05, 0.5),
             (0.74, 24.0, 22.2, 0.4), (0.62, 23.4, 22.5, 0.25)])
    b.shell([(-u, *rest) for u, *rest in [(1.75, 26.4, 23.6, 0.3), (1.52, 26.0, 22.5, 0.36), (1.3, 25.0, 22.15, 0.4),
                                          (1, 24.5, 22.05, 0.5), (0.74, 24.0, 22.2, 0.4), (0.62, 23.4, 22.5, 0.25)]])
    b.row(both([(1.6, 26.0, 23.2, 0.26, -0.1), (1.34, 25.0, 22.0, 0.32, -0.16)]), 1.1, 0.36, taper=(0.6, 1, 0.9, 0.4))
    b.row(both([(1.1, 24.75, 21.75, 0.52, -0.2), (0.88, 24.3, 21.9, 0.5, -0.24)]), 1.3, 0.45, tone=0.2)


# ---- the paint ----

# The head's faces on the body's skin (player.bbmodel): left, right, top and bottom texel, and what a point on them is
SKIN = (224, 176)
HEAD_RECTS = {"north": (32, 0), "east": (0, 0), "west": (64, 0)}
TEXEL = 6.8 / 32


def stubble():
    """A shadow on the jaw, cut to the skin: a soft tint with short darker hairs in it, thinning out toward the cheek."""
    sheet = Image.new("RGBA", SKIN, (0, 0, 0, 0))
    for face, (left, top) in HEAD_RECTS.items():
        for ty in range(32):
            for tx in range(32):
                a, y = -HALF + (tx + 0.5) * TEXEL, 28.8 - (ty + 0.5) * TEXEL
                # u as in jaw(); the east face runs from the back of the head to the face, the west face away from it
                u = abs(a) / HALF if face == "north" else 1 + (HALF - a if face == "east" else a + HALF) / HALF
                ink = stubble_ink(u, y, hash2(tx + left, ty, 5))
                if ink:
                    sheet.putpixel((left + tx, top + ty), ink)
    png = io.BytesIO()
    sheet.save(png, "PNG", optimize=False)
    return png.getvalue()


def stubble_ink(u, y, noise):
    if u > 1.78 or (u < 0.33 and 23.35 < y < 24.0):
        return None
    # The cheek line, from the mustache down and up again to the sideburn
    line = 24.55 if u < 0.5 else 24.55 - (u - 0.5) * 0.9 if u < 1 else 24.1 + (u - 1) * 3.2
    if u > 1.45 and y < 22.4 + (u - 1.45) * 5:
        return None
    inside = (line - y) / TEXEL
    if inside < 0 or (inside < 1.5 and noise % 5 < 2):
        return None
    if noise % 9 < 2 and inside > 1:
        return 86, 86, 86, 150
    return 108, 108, 108, (70, 95, 110)[min(2, int(inside / 1.5))]


# ---- the check ----

CAPS = ((-3.75, 26.55, -3.75), (3.75, 29.3, 3.75)), ((-3.88, 22.55, -3.15), (-3.38, 26.55, 3.35)), \
    ((3.38, 22.55, -3.15), (3.88, 26.55, 3.35)), ((-3.75, 26.35, -3.97), (3.75, 27.35, -3.47)), \
    ((-3.75, 22.75, -3.84), (-2.25, 26.5, -3.34)), ((2.25, 22.75, -3.84), (3.75, 26.5, -3.34)), \
    ((-3.5, 22.35, -3.7), (3.5, 23.35, -2.7)), ((-0.5, 24.24, -4.19), (0.5, 27.74, -3.69))
HEAD = ((-HALF, 22, -HALF), (HALF, 28.8, HALF))


def box_faces(lo, hi):
    for axis in range(3):
        a, b = (axis + 1) % 3, (axis + 2) % 3
        for at in (lo, hi):
            corners = []
            for u, v in ((lo, lo), (hi, lo), (hi, hi), (lo, hi)):
                p = [0, 0, 0]
                p[axis], p[a], p[b] = at[axis], u[a], v[b]
                corners.append(p)
            yield corners


def coplanar(rig, near=0.025, turned=0.9996, overlap=0.03):
    """The pairs of faces that lie on each other and would flicker, with the head and the caps' plates among them."""
    flat = [(index, name, [points[i] for i in ids]) for index, (name, _, points, faces, _) in enumerate(rig.parts)
            for _, ids, _ in faces]
    flat += [(-1, "head or cap", corners) for box in (HEAD, *CAPS) for corners in box_faces(*box)]
    flat = [(index, name, corners, unit(cross(sub(corners[1], corners[0]), sub(corners[2], corners[0]))))
            for index, name, corners in flat]
    found = []
    for i, (part, name, corners, normal) in enumerate(flat):
        for other, label, facing, turn in flat[i + 1:]:
            if part == other or abs(dot(normal, turn)) < turned or abs(dot(sub(center(facing), corners[0]), normal)) > near:
                continue
            right = unit(sub(corners[1], corners[0]))
            up = cross(normal, right)
            area = shared([(dot(c, right), dot(c, up)) for c in corners], [(dot(c, right), dot(c, up)) for c in facing])
            if area > overlap:
                found.append("%s on %s, %.2f units at %s" % (name, label, area, [round(c, 2) for c in center(corners)]))
    return found


def signed_area(p):
    return sum(p[i - 1][0] * p[i][1] - p[i][0] * p[i - 1][1] for i in range(len(p))) / 2


def shared(one, two):
    """The area two convex polygons share."""
    one = one if signed_area(one) > 0 else one[::-1]
    for i, (bx, by) in enumerate(one):
        ax, ay = one[i - 1]
        kept = []
        for k, q in enumerate(two):
            p = two[k - 1]
            dp, dq = ((bx - ax) * (c[1] - ay) - (by - ay) * (c[0] - ax) for c in (p, q))
            if dp * dq < 0:
                share = dp / (dp - dq)
                kept.append((p[0] + (q[0] - p[0]) * share, p[1] + (q[1] - p[1]) * share))
            if dq >= 0:
                kept.append(q)
        two = kept
        if len(two) < 3:
            return 0.0
    return abs(signed_area(two))


# id: (name in the menu, its builder); stubble is a paint and has none
STYLES = {
    "stubble": ("Stubble", None),
    "goatee": ("Goatee", goatee),
    "full_goatee": ("Full Goatee", full_goatee),
    "mustache": ("Mustache", mustache),
    "handlebar": ("Handlebar Mustache", handlebar),
    "walrus": ("Walrus Mustache", walrus),
    "mutton_chops": ("Mutton Chops", mutton_chops),
    "boxed": ("Boxed Beard", boxed),
    "full": ("Full Beard", full),
    "long": ("Long Beard", long),
    "braided": ("Braided Beard", braided),
}


def files():
    """Every generated file: path and bytes."""
    for n, (style, (name, build)) in enumerate(STYLES.items()):
        entry = {"name": name, "order": 10 * (n + 1), "model" if build else "paint": True}
        yield DATA / (style + ".json"), (json.dumps(entry, indent=2) + "\n").replace("\n", "\r\n").encode("ascii")
        if not build:
            yield MODELS / (style + ".png"), stubble()
            continue
        beard = Beard(style)
        build(beard)
        faults = coplanar(beard)
        if faults:
            sys.exit("%s: faces lie on each other:\n  %s" % (style, "\n  ".join(faults)))
        text = beard.project()
        print("%s: %d parts, %d faces, %d%% of its %d px skin" % (
            style, len(beard.parts), sum(len(p[3]) for p in beard.parts), beard.used * 100, beard.skin))
        yield MODELS / (style + ".bbmodel"), text.encode("utf-8")


def main():
    check = "--check" in sys.argv[1:]
    stale = []
    for path, data in files():
        if check:
            if not path.exists() or path.read_bytes().replace(b"\r\n", b"\n") != data.replace(b"\r\n", b"\n"):
                stale.append(path.name)
            continue
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
    if stale:
        sys.exit("out of date: " + ", ".join(stale))


main()
