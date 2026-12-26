"""Generates the player's short and medium hairstyles: assets/models/player/hair/<id>.bbmodel, its skin embedded.

    python -I tools/generate-player-hair.py                     (writes the files and their assets/data/look/hair entries)
    python -I tools/generate-player-hair.py --check             (exit 1 if any file differs)

Everything is in the player's own space: 16 units a block, the face looks to -Z, +X is its right side. Hair is made of
locks, tapered bars along a path with a bevel to each side, laid over a shell that hugs the skull. The paint runs along the
lock: light where it bends over the skull, dark at the root and the tip, in strands that break off. A model with two faces
lying on each other (they would flicker) is refused.
"""
import json
import math
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))

from lowpoly_kit import Rig, center, cross, dot, hash2, rotate, sub, unit  # noqa: E402

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"

# LookTint: 160 is the chosen color itself, darker its shadows, lighter its highlights
SHADES = (66, 86, 108, 133, 160, 184, 208)
BODY = 3.35
DENSITY = 4
# Hair wholly below this height still shows under a cap (HairUnderCap)
CAP_EDGE = 24.5
LIGHT = unit([0.3, 0.9, -0.25])
# The middle of the skull: hair above it lies round this point, hair below it round the neck
SKULL_Y = 25.4


def shade(value):
    """The swatch of a tone, 0 (darkest) to 6."""
    gray = SHADES[max(0, min(len(SHADES) - 1, int(math.floor(value + 0.5))))]
    return gray, gray, gray, 255


def lit(t):
    return 1.15 * (t.nx * LIGHT[0] + t.ny * LIGHT[1] + t.nz * LIGHT[2])


def broken(strand, along, seed, run=7):
    """How far a strand's tone is off, at a texel along it: strands change tone where they break, not per texel."""
    start = hash2(strand, 17, seed) % run
    pick = hash2(strand, (along + start) // run, seed) % 9
    return (-1, -1, 0, 0, 0, 0, 0.6, 0.6, 1)[pick]


def strands(seed, tone=0.0, run=7):
    """Paint for a face whose texel rows run along the hair."""
    def paint(t):
        side = hash2(int(round(t.nx * 4)) * 31 + int(round(t.nz * 4)), int(round(t.ny * 4)), seed)
        fall = 0.5 - 1.1 * t.x / max(1, t.w - 1)
        return shade(BODY + tone + lit(t) + fall * 0.8 + broken(t.y + side % 64, t.x, seed, run))
    return paint


def wool(seed, tone=0.0):
    """Paint for tight curls: short commas that lean over each other, in patches."""
    def paint(t):
        patch = hash2(t.x // 5, t.y // 4, seed) % 4
        comma = (t.x + (2 if patch % 2 else -2) * t.y + patch) % 5
        return shade(BODY + tone + lit(t) * 1.2 + (0.8, 0.3, 0.0, -0.3, -0.9)[comma])
    return paint


def stubble(seed, tone=0.0):
    """Paint for hair cut to the skin: short flecks in a sparse, even spread."""
    def paint(t):
        fleck = hash2(t.x // 2 + (t.y % 2) * 7, t.y, seed) % 6
        return shade(BODY + tone + lit(t) * 0.8 + (-0.9, -0.9, 0, 0, 0, 0.7)[fleck])
    return paint


def skull(angle, power=5.0):
    """The head's outline seen from above, its corners a little rounded: how far it reaches at an angle (0 the face, 90 the
    right side, 180 the back)."""
    s, c = abs(math.sin(math.radians(angle))), abs(math.cos(math.radians(angle)))
    return 3.4 * (s ** power + c ** power) ** (-1 / power)


def corner(angle, reach, y):
    """The point at a height on a square shell that stands off the head's sides by a distance."""
    s, c = math.sin(math.radians(angle)), -math.cos(math.radians(angle))
    r = (3.4 + reach) / max(abs(s), abs(c))
    return [s * r, y, c * r]


def around(angle, reach, y, middle=(0, 0)):
    """The point at a height that lies a distance outside the skull at an angle."""
    r = skull(angle) + reach
    return [middle[0] + math.sin(math.radians(angle)) * r, y, middle[1] - math.cos(math.radians(angle)) * r]


class Hair(Rig):
    def __init__(self, name, skin):
        super().__init__(name, skin, DENSITY)
        self.bone("Head", (0, 22, 0))
        self.count = 0

    def seed(self):
        self.count += 1
        return self.count * 7 + len(self.name) * 131

    # ---- locks ----

    def lock(self, path, width, thick, taper=(1, 1, 0.8, 0.35), paint=strands, tone=0.0, bevel=0.6, facing=None):
        """A bar along a path, wide across the head and thick away from it, its outer side beveled. taper: its size at each
        point of the path."""
        # No two neighbors are equally thick, so their faces never lie in one plane
        thick += self.uneven()
        rings, last = [], len(path) - 1
        for i, p in enumerate(path):
            ahead = unit(sub(path[min(i + 1, last)], path[max(i - 1, 0)]))
            out = facing or sub(p, (0, min(p[1], SKULL_Y), 0))
            out = unit(sub(out, [dot(out, ahead) * c for c in ahead]))
            across = cross(ahead, out)
            size = taper[i] if len(taper) == len(path) else taper[0] + (taper[-1] - taper[0]) * i / last
            w, d = width * size / 2, thick * (0.45 + 0.55 * size) / 2
            rings.append([[p[k] + across[k] * a + out[k] * b for k in range(3)]
                          for a, b in ((-w, -d), (-w * bevel, d), (w * bevel, d), (w, -d))])
        seed = self.seed()
        self.loft("lock", "Head", rings, paint(seed, tone + (-0.35, 0, 0.35)[seed % 3]))

    def uneven(self):
        """What the next lock is thicker than asked for."""
        return 0.07 * (self.count % 4)

    def both(self, make):
        """Runs a builder for the right side and mirrored for the left: make(side) with side 1 or -1."""
        for side in (1, -1):
            make(side)

    def crown(self, ends, top=(0.0, 0.7), rise=29.75, width=2.0, thick=0.9, swirl=0.0, paint=strands, tone=0.0,
              taper=(0.7, 1, 1, 0.4)):
        """Locks that part at the crown and fall over the edge of the skull. ends: (angle, lowest y, reach beyond the skull),
        optionally with a width and a turn of its own."""
        for n, (angle, low, reach, *more) in enumerate(ends):
            own = more[0] if more else width
            turn = more[1] if len(more) > 1 else swirl
            lift = 0.16 * (n % 3)
            start = around(angle, -skull(angle) + 0.7, rise - 0.3 + lift, top)
            over = around(angle, -1.1, rise + lift)
            edge = around(angle + turn * 0.5, reach * 0.6 + 0.12, 28.65 + lift)
            self.lock([start, over, edge, around(angle + turn, reach, low)], own, thick, taper, paint=paint, tone=tone)

    # ---- the shell on the skull ----

    def dome(self, low=27.9, high=29.45, reach=0.42, paint=strands, tone=-0.6):
        """A rounded lid over the top of the head."""
        def ring(y, r, cut):
            return [[-r + cut, y, -r], [r - cut, y, -r], [r, y, -r + cut], [r, y, r - cut],
                    [r - cut, y, r], [-r + cut, y, r], [-r, y, r - cut], [-r, y, -r + cut]]
        # The corners are cut as far as the head under them allows
        r, cut = 3.4 + reach, 2 * reach - 0.1
        self.loft("dome", "Head", [ring(low, r, cut), ring(max(28.95, high - 0.5), r, cut), ring(high, r - 0.6, cut)],
                  paint(self.seed(), tone))

    def band(self, hem, top=28.3, reach=0.3, flare=0.0, paint=strands, tone=-0.3):
        """The hair round the sides and the back, over the skull. hem: (angle, lowest y) from the right temple by the
        corner at 135 to the middle of the back; the left side mirrors it."""
        line = list(hem) + [(360 - angle, y) for angle, y in reversed(hem) if angle < 180]
        outer = [corner(angle, reach, top) for angle, _ in line]
        lower = [corner(angle, reach + flare, y) for angle, y in line]
        inner = [corner(angle, -0.5, y + 0.15) for angle, y in line]
        points, n = outer + lower + inner, len(line)
        faces = []
        for i in range(n - 1):
            inside = center([outer[i], outer[i + 1], inner[i], inner[i + 1]])
            faces.append(("out%d" % i, [i, i + 1, n + i + 1, n + i], [0, -1, 0], inside))
            faces.append(("hem%d" % i, [n + i, n + i + 1, 2 * n + i + 1, 2 * n + i], sub(inner[i], lower[i]),
                          [inside[0], inside[1] + 3, inside[2]]))
        for i, k in ((0, 1), (n - 1, n - 2)):
            faces.append(("end%d" % i, [i, n + i, 2 * n + i], [0, -1, 0], center([outer[k], lower[k], inner[k]])))
        self.mesh("band", "Head", points, faces, paint(self.seed(), tone))

    def puff(self, at, size, paint=wool, tone=0.0):
        """A round tuft: a box with its edges cut off, turned a little."""
        turn = math.radians(hash2(self.count, 3) % 60 - 30)
        lean = [hash2(self.count, axis) % 40 - 20 for axis in (5, 6)]
        rings = []
        for up, wide in ((-1, 0.55), (-0.45, 1), (0.45, 1), (1, 0.55)):
            ring = []
            for k in range(6):
                a = turn + math.tau * k / 6
                ring.append(rotate([at[0] + math.cos(a) * size * wide, at[1] + up * size, at[2] + math.sin(a) * size * wide],
                                   (lean[0], 0, lean[1]), at))
            rings.append(ring)
        self.loft("puff", "Head", rings, paint(self.seed(), tone))

    def nape(self, low=21.8, wide=2.7, reach=0.0, sides=False):
        """The tips on the neck: they start inside a cap's shell and come out below its edge. sides:
        also behind the ears."""
        for n in range(5):
            x = (n - 2) * wide / 2
            tip, out = low + (0.4, 0, 0.3, -0.15, 0.45)[n], 0.14 * (n % 2) + reach
            # Between the skull and the outside of a cap's neck plate, all equally thick, no two neighbors in one plane
            z = 3.4 - 0.07 * (n % 2)
            self.lock([[x * 0.95, 24.3, z - 0.04], [x, 22.25, z], [x * 1.05, tip, 3.8 + out]], 1.75, 0.55 - self.uneven(), (1, 1, 0.5),
                      facing=(0, 0, 1))
        if sides:
            self.both(lambda side: [self.lock(
                [[side * 3.2, 24.3, z], [side * 3.4, 22.45, z], [side * (3.8 + 0.1 * n), low + 0.45 - 0.2 * n, z + 0.1]],
                1.8, 0.55, (1, 1, 0.5), facing=(side, 0, 0)) for n, z in enumerate((0.7, 2.3))])


def coplanar(rig, near=0.03, turned=0.9995, overlap=0.03):
    """The pairs of faces of a rig that lie on each other and would flicker, as (part, part, shared area, place)."""
    flat = []
    for index, (name, _, points, faces, _) in enumerate(rig.parts):
        for _, ids, _ in faces:
            corners = [points[i] for i in ids]
            flat.append((index, name, corners, unit(cross(sub(corners[1], corners[0]), sub(corners[2], corners[0])))))
    flat += [(-1, "head", box, normal) for box, normal in head_faces()]
    parts = np.array([part for part, _, _, _ in flat])
    normals = np.array([normal for _, _, _, normal in flat])
    firsts = np.array([corners[0] for _, _, corners, _ in flat])
    middles = np.array([center(corners) for _, _, corners, _ in flat])
    away = np.abs(middles @ normals.T - np.sum(firsts * normals, axis=1))
    close = (np.abs(normals @ normals.T) >= turned) & (away.T <= near) & (parts[:, None] != parts)
    found = []
    for i, k in np.argwhere(np.triu(close, 1)):
        (_, name, corners, normal), (_, label, facing, _) = flat[i], flat[k]
        right = unit(sub(corners[1], corners[0]))
        up = cross(normal, right)
        area = shared([(dot(c, right), dot(c, up)) for c in corners], [(dot(c, right), dot(c, up)) for c in facing])
        if area > overlap:
            found.append((name, label, area, [round(c, 2) for c in center(corners)]))
    return found


def piercing(rig):
    """The locks under a cap that come out through its neck or cheek plates instead of below them."""
    found = []
    for name, _, points, faces, _ in rig.parts:
        if name != "lock" or max(p[1] for p in points) > CAP_EDGE:
            continue
        for _, ids, _ in faces:
            for a, b in zip(ids, ids[1:] + ids[:1]):
                for k in range(9):
                    x, y, z = (points[a][i] + (points[b][i] - points[a][i]) * k / 8 for i in range(3))
                    if y > 22.55 and (z > 3.85 or abs(x) > 3.88):
                        found.append((round(x, 2), round(y, 2), round(z, 2)))
    return found


def head_faces():
    lo, hi = (-3.4, 22, -3.4), (3.4, 28.8, 3.4)
    for axis in range(3):
        a, b = (axis + 1) % 3, (axis + 2) % 3
        for at in (lo, hi):
            box = []
            for u, v in ((lo, lo), (hi, lo), (hi, hi), (lo, hi)):
                p = [0, 0, 0]
                p[axis], p[a], p[b] = at[axis], u[a], v[b]
                box.append(p)
            normal = [0, 0, 0]
            normal[axis] = 1
            yield box, normal


def shared(one, two):
    """The area two convex polygons share."""
    def signed(p):
        return sum(p[i][0] * p[(i + 1) % len(p)][1] - p[(i + 1) % len(p)][0] * p[i][1] for i in range(len(p))) / 2
    one = one if signed(one) > 0 else one[::-1]
    for i in range(len(one)):
        (ax, ay), (bx, by) = one[i], one[(i + 1) % len(one)]
        kept = []
        for k in range(len(two)):
            p, q = two[k], two[(k + 1) % len(two)]
            dp = (bx - ax) * (p[1] - ay) - (by - ay) * (p[0] - ax)
            dq = (bx - ax) * (q[1] - ay) - (by - ay) * (q[0] - ax)
            if dp >= 0:
                kept.append(p)
            if dp * dq < 0:
                share = dp / (dp - dq)
                kept.append((p[0] + (q[0] - p[0]) * share, p[1] + (q[1] - p[1]) * share))
        two = kept
        if len(two) < 3:
            return 0.0
    return abs(signed(two))


# ---- the styles ----

# Where the hair ends: before the ear, over it, behind it, at the nape
CROPPED = [(55, 25.4), (72, 25.6), (80, 26.75), (104, 26.7), (116, 24.7), (135, 23.9), (180, 23.5)]
# Clipped close: high round the ear, a clean nape
CLIPPED = [(52, 26.1), (72, 26.0), (80, 26.8), (104, 26.75), (118, 25.3), (135, 24.5), (180, 24.1)]
# Over the ears
LONGER = [(52, 25.0), (70, 24.5), (90, 24.2), (115, 23.8), (135, 23.5), (180, 23.2)]


def clipped(h, tone=-0.5):
    """The skin-close hair under a cut that is long on top."""
    h.dome(low=27.5, high=29.0, reach=0.27, paint=stubble, tone=tone)
    h.band(CLIPPED, reach=0.15, paint=stubble, tone=tone)


def spike(h, foot, tip, width, thick, tone=0.0):
    mid = [(foot[k] * 0.45 + tip[k] * 0.55) + (0.25 if k == 1 else 0) for k in range(3)]
    h.lock([foot, mid, tip], width, thick, (1, 0.66, 0.08), tone=tone)


def short(h):
    h.dome(low=27.7)
    h.band(CROPPED)
    h.crown([(-41, 26.9, 0.3), (-24, 27.25, 0.55), (-5, 26.95, 0.35), (14, 27.35, 0.6), (33, 27.0, 0.35)], width=2.0, swirl=12)
    h.crown([(60, 26.4, 0.35), (88, 26.9, 0.5), (114, 25.6, 0.35), (139, 24.8, 0.4), (163, 24.3, 0.5), (185, 24.0, 0.35),
             (208, 24.4, 0.5), (233, 25.0, 0.4), (257, 26.3, 0.5), (281, 26.95, 0.35), (302, 26.5, 0.5)], width=2.4, swirl=10)
    h.nape()


def messy(h):
    h.dome(low=27.7, high=29.33, reach=0.55)
    h.band(CROPPED, reach=0.4)
    h.crown([(-46, 25.9, 0.5), (-28, 26.95, 0.95, 1.9, 14), (-9, 26.8, 0.5), (11, 27.2, 1.05, 1.9, 10), (29, 26.95, 0.6),
             (47, 25.8, 0.9)], width=1.9, thick=1.0, swirl=-16, taper=(0.7, 1, 0.95, 0.15))
    h.crown([(68, 26.4, 1.0), (93, 25.6, 0.5, 2.4, -14), (117, 25.1, 1.25), (141, 24.1, 0.55), (163, 23.9, 1.2, 2.4, -12),
             (185, 23.3, 0.6), (208, 24.3, 1.25), (231, 23.7, 0.6), (255, 25.5, 1.2, 2.4, -14), (278, 25.7, 0.5),
             (300, 26.5, 1.0)], width=2.4, thick=1.0, swirl=15,
            taper=(0.7, 1, 0.95, 0.15))
    for angle, out, up in ((20, 2.6, 31.3), (95, 2.9, 31.0), (165, 2.8, 31.5), (235, 2.6, 30.9), (310, 2.9, 31.2)):
        s, c = math.sin(math.radians(angle)), -math.cos(math.radians(angle))
        spike(h, [s * 0.6, 29.3, 0.6 + c * 0.6], [s * out, up, 0.6 + c * out], 1.9, 0.9)
    h.nape(21.35, reach=0.15)


def side_part(h):
    h.dome(low=27.7, high=29.3)
    h.band(CROPPED)
    # From the part over the top to the far side, the front one a wave over the brow
    for n, z in enumerate((-2.7, -1.2, 0.4, 1.9, 3.1)):
        up, low = 0.16 * (n % 2), (26.7, 26.95, 26.8, 25.9, 25.2)[n]
        h.lock([[1.7, 29.25, z], [-0.4, 30.25 + up, z - 0.1], [-3.1, 29.5 + up, z], [-4.1 - up, low, z + 0.35]], 2.1, 0.95,
               (0.7, 1, 1, 0.45))
    h.lock([[1.6, 28.9, -3.1], [-0.3, 29.75, -3.95], [-2.6, 28.75, -4.05], [-4.05, 26.75, -3.1]], 1.9, 0.95, (0.6, 1, 1, 0.4))
    h.lock([[1.5, 28.4, -3.35], [0.0, 28.65, -3.85], [-1.8, 27.95, -3.8], [-3.3, 26.9, -3.7]], 1.3, 0.6, (0.6, 1, 0.9, 0.3),
           tone=-0.4)
    for n, z in enumerate((-2.6, -0.9, 0.9, 2.6)):
        up = 0.15 * (n % 2)
        h.lock([[1.95, 29.2, z], [3.15, 29.35 + up, z], [4.0 + up, 27.1 - 0.5 * (n == 3), z + 0.2]], 2.0, 0.75, (0.8, 1, 0.6))
    h.crown([(150, 24.7, 0.6), (180, 24.2, 0.95), (210, 24.6, 0.6)], width=2.6, top=(0, 2.0))
    h.nape()


def slicked_back(h):
    h.dome(low=28.1, high=29.2)
    h.band(CROPPED)
    for n, x in enumerate((-2.9, -1.75, -0.6, 0.6, 1.75, 2.9)):
        up, side = 0.13 * (n % 2), abs(x) / 2.9
        h.lock([[x, 27.55 + 0.1 * (n % 2), -3.42], [x * 1.02, 29.4 - 0.3 * side + up, -3.3], [x * 1.05, 30.0 - 0.45 * side + up, -0.6],
                [x * 1.05, 29.2 - 0.3 * side + up, 3.1], [x * 0.95, 26.6, 4.3 + up], [x * 0.8, 24.0 + up, 4.15 + up]],
               1.75, 0.85, (0.85, 1, 1, 1, 0.95, 0.4))

    def temple(side):
        for low, up in ((0, 0), (1.1, 0.16)):
            h.lock([[side * 3.55, 27.6 - low, -2.7 + low], [side * (3.95 + up), 27.5 - low, -0.2 + low * 0.3],
                    [side * (3.85 + up), 26.6 - low, 2.6], [side * 2.6, 25.2 - low, 4.15 + up]], 1.7, 0.6, (0.5, 1, 1, 0.4))
    h.both(temple)
    h.nape(21.6, reach=0.1)


def spiky(h):
    h.dome(low=27.7)
    h.band(CROPPED)
    h.crown([(-42, 26.9, 0.5), (42, 26.9, 0.5), (92, 26.9, 0.6), (150, 24.7, 0.65), (180, 24.2, 0.9), (210, 24.7, 0.65),
             (268, 26.9, 0.7)], width=2.4)
    rings = (((10, 0.8, 1.0), (130, 1.1, 1.1), (250, 0.95, 1.0)), 2.9, 32.8), \
            (tuple((a, 2.2, 3.4) for a in range(36, 396, 60)), 2.8, 32.0), \
            (tuple((a, 2.9, 5.3) for a in (0, 38, 80, 122, 162, 200, 240, 282, 322)), 2.6, 30.4)
    for row, (spots, width, top) in enumerate(rings):
        for n, (angle, foot, out) in enumerate(spots):
            s, c = math.sin(math.radians(angle)), -math.cos(math.radians(angle))
            up = top + 0.5 * (n % 2)
            spike(h, [s * foot, 28.6 - 0.3 * row + 0.07 * (n % 3), 0.3 + c * foot], [s * out, up, 0.4 + c * out], width, 1.8, 0.2 * (n % 2))
    h.nape(21.45, reach=0.25)


def mop(h):
    h.dome(low=27.6, high=29.6, reach=0.5)
    h.band(LONGER, reach=0.38, flare=0.1)
    h.crown([(-48, 25.6, 0.85, 1.7), (-32, 26.75, 0.6), (-16, 26.9, 0.9), (0, 26.7, 0.6), (16, 26.95, 0.9), (32, 26.7, 0.6),
             (48, 25.5, 0.85, 1.7)], width=1.8, rise=30.2, taper=(0.7, 1, 1, 0.65))
    h.crown([(66, 24.4, 1.15), (90, 23.9, 0.9), (113, 23.6, 1.2), (136, 23.2, 0.9), (159, 23.0, 1.2), (181, 22.8, 0.9),
             (203, 23.1, 1.2), (226, 23.2, 0.9), (248, 23.7, 1.2), (271, 23.9, 0.9), (294, 24.3, 1.15)], width=2.3, thick=1.0,
            rise=30.34, taper=(0.7, 1, 1, 0.6))
    h.nape(21.4, wide=3.0, reach=0.25, sides=True)


def crew_cut(h):
    clipped(h)
    # Bristles brushed up from the brow, lower toward the back
    for row, z in enumerate((-3.05, -1.85, -0.6, 0.65, 1.9, 3.05)):
        for n in range(5):
            x = (n - 2) * 1.35 + (0.3 if row % 2 else -0.05)
            top = 30.35 - 0.24 * row - 0.12 * abs(n - 2) + 0.16 * ((n + row) % 2)
            h.lock([[x, 28.4, z], [x * 1.02, 29.42, z - 0.12 - 0.1 * (n % 2)], [x * 1.04, top, z + 0.3 + 0.12 * (n % 2)]], 1.4, 1.35, (1, 1, 0.6),
                   tone=0.35 - 0.12 * row, facing=[0, 0, -1])


def buzz_cut(h):
    h.dome(low=27.65, high=29.02, reach=0.2, paint=stubble)
    h.band(CLIPPED, reach=0.12, paint=stubble)


def flat_top(h):
    clipped(h)

    def ring(y, r, cut):
        return [[-r + cut, y, -r], [r - cut, y, -r], [r, y, -r + cut], [r, y, r - cut], [r - cut, y, r], [-r + cut, y, r],
                [-r, y, r - cut], [-r, y, -r + cut]]
    h.loft("block", "Head", [ring(27.95, 3.5, 0.6), ring(29.3, 3.85, 0.6), ring(31.7, 3.95, 0.7)], strands(h.seed(), 0.0, 5))
    # Bristles that break the edge of the block
    for n, angle in enumerate(range(0, 360, 24)):
        r = 3.35 + 0.35 * (abs(math.sin(math.radians(angle * 2))) ** 2)
        s, c = math.sin(math.radians(angle)) * r, -math.cos(math.radians(angle)) * r
        h.lock([[s, 29.0, c], [s * 1.09, 30.4, c * 1.09], [s * 1.08, 31.42 + 0.17 * (n % 3), c * 1.08]], 1.7, 0.9, (0.6, 1, 0.9),
               tone=0.2, bevel=0.75)


def undercut(h):
    clipped(h)
    # Long on top: from the right side over to the left, falling past the temple
    for n, z in enumerate((-2.5, -1.0, 0.6, 2.1)):
        up, low = 0.18 * (n % 2), (25.7, 26.2, 26.5, 26.4)[n]
        h.lock([[2.7, 28.5, z + 0.1], [1.4, 30.35 + up, z], [-1.6, 30.45 + up, z - 0.1], [-4.0, 28.9 + up, z],
                [-4.55 - up, low, z + 0.1]], 2.0, 1.1, (0.6, 1, 1, 1, 0.35), tone=0.15)
    h.lock([[2.8, 28.2, -3.0], [1.6, 29.9, -3.95], [-1.0, 29.95, -4.35], [-3.4, 28.3, -4.2], [-4.4, 25.6, -3.3]], 2.0, 1.1,
           (0.6, 1, 1, 0.95, 0.3), tone=0.2)
    h.lock([[2.4, 28.0, -3.4], [0.9, 28.75, -4.0], [-1.0, 28.3, -4.0], [-2.9, 26.9, -3.95]], 1.4, 0.7, (0.5, 1, 0.9, 0.25), tone=-0.4)
    h.lock([[2.2, 28.5, 3.1], [0.8, 29.9, 3.5], [-1.8, 29.6, 3.6], [-3.9, 27.0, 3.1]], 1.7, 1.0, (0.6, 1, 1, 0.4))


def mohawk(h):
    h.dome(low=27.5, high=29.0, reach=0.27, paint=stubble, tone=-1.1)
    h.band(CLIPPED, reach=0.15, paint=stubble, tone=-1.1)
    # A fan of blades from the brow over the top down to the nape
    fan = [(-46, 2.6), (-30, 3.7), (-13, 4.2), (4, 4.3), (21, 4.1), (38, 3.7), (55, 3.2), (72, 2.7), (89, 2.2), (106, 1.8), (121, 1.4)]
    for n, (angle, high) in enumerate(fan):
        s, c = math.sin(math.radians(angle)), math.cos(math.radians(angle))
        r = 3.2 + 0.55 * abs(math.sin(math.radians(angle * 2)))
        x = 0.09 * (n % 3 - 1)
        at = [[x, 25.6 + c * d, 0.1 + s * d + lean] for d, lean in ((r - 0.7, 0), (r + high * 0.55, 0.15), (r + high, 0.8))]
        h.lock(at, 2.9, 1.7, (1, 0.85, 0.3), tone=0.2 * (n % 2), bevel=0.8,
               facing=[1, -s * 0.1 * (n % 3 - 1), c * 0.1 * (n % 3 - 1)])


def curly(h):
    h.dome(low=27.6, high=30.1, tone=-0.7)
    h.band(LONGER, reach=0.35, tone=-0.7)
    # Ringlets: each springs from the skull, bows out and curls back under itself
    rows = ((29.9, 2, 40, -2.7, 1.5), (29.5, 7, 20, -1.3, 1.45), (28.6, 11, 5, 0.3, 1.4), (27.1, 14, 18, 0.5, 1.35),
            (25.2, 10, 78, 0.5, 1.3))
    for row, (y, count, turn, reach, size) in enumerate(rows):
        span = 360 if row < 4 else 230
        for n in range(count):
            angle = turn + span * n / count
            face = min(angle % 360, 360 - angle % 360)
            low = y + 0.32 * (n * 3 % 4 - 1.5) * 0.6 + (1.55 if row == 3 and face < 48 else 0)
            lean, s = (9 if n % 2 else -9), size * (1 + 0.1 * (n * 2 % 3 - 1))
            h.lock([around(angle, reach - 0.35, low + 0.95 * s), around(angle + lean, reach + 0.55 * s, low + 0.75 * s),
                    around(angle + lean * 1.6, reach + 0.75 * s, low - 0.1 * s), around(angle + lean, reach + 0.3 * s, low - 0.75 * s),
                    around(angle - lean * 0.2, reach - 0.15 * s, low - 0.45 * s)],
                   1.6 * s, 0.75 * s, (0.7, 1, 1, 0.9, 0.5), tone=0.25 * (n % 3 - 1), bevel=0.55)
    h.nape(21.5, reach=0.2, sides=True)


def afro(h):
    middle, r = (0, 28.1, 1.5), 5.35
    rings = []
    for up in (-80, -48, -16, 16, 48, 80):
        y, wide = middle[1] + math.sin(math.radians(up)) * r, math.cos(math.radians(up)) * r
        rings.append([[math.cos(math.tau * k / 10 + 0.3) * wide, y, middle[2] + math.sin(math.tau * k / 10 + 0.3) * wide]
                      for k in range(10)])
    # Clear of the face
    rings = [[[x, y, max(z, -3.2) if y < 28 else z] for x, y, z in ring] for ring in rings]
    h.loft("core", "Head", rings, wool(h.seed(), -0.2))
    # Tufts that break the round outline
    count = 46
    for n in range(count):
        up = 1 - 2 * (n + 0.5) / count
        flat, a, out = math.sqrt(1 - up * up), n * 2.39996, r - 1.0 + 0.25 * (n % 3)
        p = [middle[0] + math.cos(a) * flat * out, middle[1] + up * out, middle[2] + math.sin(a) * flat * out]
        if p[1] < 28.9 and p[2] < -0.6:
            continue
        # Inside the head it would only come out under the chin
        if p[1] < 24.6 and abs(p[0]) < 3.4 and p[2] < 3.4:
            continue
        h.puff(p, 1.9 + 0.2 * (n * 5 % 3 - 1), tone=0.15 * (n % 3 - 1))
    h.both(lambda side: h.puff([side * 3.6, 26.4, -1.7], 1.0))
    # The hairline, rising into the round without a ledge
    for x, y, z, size in ((-3.0, 27.7, -2.9, 1.2), (-1.7, 28.35, -3.0, 1.35), (-0.2, 28.2, -2.9, 1.2), (1.3, 28.5, -3.0, 1.45),
                          (2.9, 27.8, -2.9, 1.25), (-3.1, 29.9, -2.8, 1.8), (-0.9, 30.2, -3.1, 1.95), (1.4, 30.5, -3.0, 1.8),
                          (3.3, 29.9, -2.6, 1.85)):
        h.puff([x, y, z], size)
    for n, x in enumerate((-2.9, -1.1, 0.7, 2.6)):
        h.puff([x, 21.75 + 0.12 * (n * 3 % 4), 3.55], 0.95 + 0.08 * (n % 3))
        h.puff([x * 0.93 + 0.2, 23.65 + 0.1 * (n % 2), 3.6], 1.25 + 0.07 * (n % 3))
    h.both(lambda side: h.puff([side * 3.5, 22.25, 1.5], 0.85))


STYLES = [
    ("short", "Short", 10, short),
    ("messy", "Messy", 20, messy),
    ("side_part", "Side Part", 30, side_part),
    ("slicked_back", "Slicked Back", 40, slicked_back),
    ("spiky", "Spiky", 50, spiky),
    ("mop", "Mop", 60, mop),
    ("crew_cut", "Crew Cut", 70, crew_cut),
    ("buzz_cut", "Buzz Cut", 80, buzz_cut),
    ("flat_top", "Flat Top", 90, flat_top),
    ("undercut", "Undercut", 100, undercut),
    ("mohawk", "Mohawk", 110, mohawk),
    ("curly", "Curly", 120, curly),
    ("afro", "Afro", 130, afro),
]


def length(a):
    return math.sqrt(dot(a, a))


def styled(name, make):
    """The style's rig and its project text, on the smallest skin it fits."""
    hair = Hair(name, 0)
    make(hair)
    texels = sum(length(cross(sub(points[ids[k]], points[ids[0]]), sub(points[ids[k + 1]], points[ids[0]]))) / 2
                 for _, _, points, faces, _ in hair.parts for _, ids, _ in faces for k in range(1, len(ids) - 1)) * DENSITY ** 2
    for skin in (64, 96, 128, 160, 192, 256):
        if skin * skin < texels:
            continue
        hair.skin = skin
        try:
            return hair, hair.build({})
        except AssertionError:
            continue
    raise SystemExit("%s does not fit any skin" % name)


def main():
    check, stale, flickers = "--check" in sys.argv, [], []
    wanted = [arg for arg in sys.argv[1:] if not arg.startswith("-")]
    for name, title, order, make in STYLES:
        if wanted and name not in wanted:
            continue
        hair, text = styled(name, make)
        flickers += ["%s: %s and %s share %.2f of a plane at %s" % (name, *found) for found in coplanar(hair)]
        flickers += ["%s: a lock comes through a cap at %s" % (name, found) for found in piercing(hair)[:3]]
        entry = json.dumps({"name": title, "order": order, "model": True}, indent=2) + "\n"
        for path, content in ((ASSETS / "models" / "player" / "hair" / (name + ".bbmodel"), text),
                              (ASSETS / "data" / "look" / "hair" / (name + ".json"), entry)):
            content = content.replace("\n", "\r\n").encode("utf-8")
            if not check:
                path.write_bytes(content)
            elif not path.exists() or path.read_bytes().replace(b"\r\n", b"\n") != content.replace(b"\r\n", b"\n"):
                stale.append(path.name)
        low = sum(max(p[1] for p in part[2]) <= CAP_EDGE for part in hair.parts)
        print("%s: %d parts (%d show under a cap), %d faces, skin %d" % (
            name, len(hair.parts), low, sum(len(part[3]) for part in hair.parts), hair.skin))
    if flickers:
        raise SystemExit("\n".join(flickers))
    if stale:
        raise SystemExit("differs: " + ", ".join(stale))


if __name__ == "__main__":
    main()
