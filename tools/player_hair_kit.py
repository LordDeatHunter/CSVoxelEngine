"""Shared machinery of the player's hair generators: locks along a path, the shell on the skull, the strand paint and the
check for faces that would flicker. Writes nothing.

Everything is in the player's own space: 16 units a block, the face looks to -Z, +X is its right side. A lock is a tapered,
beveled bar along a path. Its paint is laid along the whole path, so a strand runs on where the lock bends: strands two or
three texels wide that change tone where they break off, a sheen where the hair turns over the skull, dark roots and tips.
"""
import math
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))

from lowpoly_kit import Rig, center, cross, dot, hash2, outward, sub, unit  # noqa: E402

# LookTint: 160 is the chosen color itself, darker its shadows, lighter its highlights
SHADES = (72, 92, 114, 136, 157, 178, 200)
BODY = 3.3
DENSITY = 4
LIGHT = unit([0.35, 0.85, -0.2])
# The middle of the skull: hair above it lies round this point, hair below it round the neck
SKULL_Y = 25.4

# The joints of the hanging parts (HairSwing.Chains): a root on the head and the bend below it
JOINTS = {"Head": (0, 22, 0), "HairBack": (0, 24, 4.1), "HairBackEnd": (0, 19.4, 4.1),
          "HairL": (-2.8, 24.2, -3.6), "HairLEnd": (-2.8, 20.4, -3.6),
          "HairR": (2.8, 24.2, -3.6), "HairREnd": (2.8, 20.4, -3.6)}


def shade(value):
    """The swatch of a tone, 0 (darkest) to 6."""
    gray = SHADES[max(0, min(len(SHADES) - 1, int(math.floor(value + 0.5))))]
    return gray, gray, gray, 255


def lit(t):
    return 1.1 * (t.nx * LIGHT[0] + t.ny * LIGHT[1] + t.nz * LIGHT[2])


def strand_of(across, seed):
    """Which strand a texel row belongs to, strands two or three rows wide."""
    run = (3, 2, 2, 3, 2)
    at = across + 60 + seed % 12
    whole, rest = divmod(at, sum(run))
    for n, wide in enumerate(run):
        if rest < wide:
            return whole * len(run) + n
        rest -= wide


def sheen(y, strand, seed):
    """The light where hair turns over the skull, its edge ragged from strand to strand, and a faint one down its length."""
    edge = 0.25 * (hash2(strand, 5, seed) % 5 - 2)
    if 27.0 + edge < y < 28.6 + edge:
        return 0.75
    return 0.4 if 17.2 + 2 * edge < y < 19.0 + 2 * edge else 0.0


def strands(path, seed, tone=0.0):
    """The paint of a lock: its strands run along the path from end to end."""
    pieces, whole = [], 0.0
    for a, b in zip(path, path[1:]):
        way, length = sub(b, a), math.dist(a, b)
        pieces.append((*a, *(c / length for c in way), length, whole))
        whole += length

    def along(x, y, z):
        nearest, at = 1e9, 0.0
        for ax, ay, az, wx, wy, wz, length, before in pieces:
            dx, dy, dz = x - ax, y - ay, z - az
            u = min(length, max(0.0, dx * wx + dy * wy + dz * wz))
            off = (dx - wx * u) ** 2 + (dy - wy * u) ** 2 + (dz - wz * u) ** 2
            if off < nearest:
                nearest, at = off, before + u
        return at

    def paint(t):
        s = along(t.px, t.py, t.pz)
        side = hash2(len(t.face), ord(t.face[-1]), seed) % 40
        strand = strand_of(int(math.floor(t.y - t.h / 2)) + side, seed)
        # A strand keeps its tone for a while, then breaks to a neighboring one
        part = int(s * DENSITY + hash2(strand, 17, seed) % 14) // 14
        own = (-1, -0.45, 0, 0, 0.35, 0.6)[hash2(strand, part, seed) % 6]
        root = -0.7 * max(0.0, 1 - s / 0.9)
        frayed = 1.0 + 0.25 * (hash2(strand, 3, seed) % 5)
        tip = -0.9 if whole - s < frayed * min(1.0, whole / 5) else 0.0
        return shade(BODY + tone + lit(t) + own + root + tip + sheen(t.py, strand, seed) * max(0.0, 0.4 + lit(t)))
    return paint


def flat_strands(seed, tone=0.0):
    """The paint of the shell: strands along each face's own rows."""
    def paint(t):
        strand = strand_of(t.y, seed + int(t.nx * 3) * 5 + int(t.nz * 3))
        own = (-1, -0.45, 0, 0, 0.45)[hash2(strand, (t.x + strand * 5) // 13, seed) % 5]
        return shade(BODY + tone + lit(t) + own)
    return paint


def skull(angle, power=5.0):
    """The head's outline seen from above, its corners a little rounded: how far it reaches at an angle (0 the face, 90 the
    right side, 180 the back)."""
    s, c = abs(math.sin(math.radians(angle))), abs(math.cos(math.radians(angle)))
    return 3.4 * (s ** power + c ** power) ** (-1 / power)


def around(angle, reach, y, middle=(0, 0)):
    """The point at a height that lies a distance outside the skull at an angle."""
    r = skull(angle) + reach
    return [middle[0] + math.sin(math.radians(angle)) * r, y, middle[1] - math.cos(math.radians(angle)) * r]


def corner(angle, reach, y):
    """The point at a height on a square shell that stands off the head's sides by a distance."""
    s, c = math.sin(math.radians(angle)), -math.cos(math.radians(angle))
    r = (3.4 + reach) / max(abs(s), abs(c))
    return [s * r, y, c * r]


class Hair(Rig):
    def __init__(self, name):
        super().__init__(name, 0, DENSITY)
        self.count = 0

    def seed(self):
        self.count += 1
        return self.count * 7 + len(self.name) * 131

    def needed(self):
        """The smallest skin, in steps of 32, that holds every face (packed as Rig.build does)."""
        sizes = []
        for _, _, points, faces, _ in self.parts:
            for _, ids, along in faces:
                corners = [points[i] for i in ids]
                normal = unit(outward(corners))
                right = unit(sub(along, [dot(along, normal) * c for c in normal]))
                down = cross(normal, right)
                flat = [(dot(c, right), dot(c, down)) for c in corners]
                sizes.append([max(1, math.ceil((max(p[k] for p in flat) - min(p[k] for p in flat)) * self.density - 1e-6))
                              for k in (0, 1)])
        sizes.sort(key=lambda size: -size[1])
        for skin in range(96, 513, 32):
            x = y = shelf = 0
            for w, h in sizes:
                if x + w > skin:
                    x, y, shelf = 0, y + shelf, 0
                shelf = max(shelf, h)
                x += w
            if y + shelf <= skin - 2 and max(w for w, _ in sizes) <= skin:
                return skin
        raise ValueError("%s needs too large a skin" % self.name)

    def mesh(self, name, bone, points, faces, paint):
        if all(bone != known for known, _, _ in self.bones):
            self.bone(bone, JOINTS[bone])
        super().mesh(name, bone, points, faces, paint)

    # ---- locks ----

    def lock(self, path, width, thick, taper=(1, 1, 0.8, 0.35), bone="Head", tone=0.0, bevel=0.6, facing=None, paint=None):
        """A bar along a path, wide across the head and thick away from it, its outer side beveled. taper: its size at each
        point of the path."""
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
        self.loft("lock", bone, rings, paint or strands(path, seed, tone + (-0.35, 0, 0.3)[seed % 3]))

    def tube(self, path, sizes, bone="Head", paint=None, tone=0.0, sides=6, squash=1.0):
        """A round bar along a path, its radius given at each point. squash: its depth as a share of its width."""
        rings, last, seed = [], len(path) - 1, self.seed()
        # Turned a little about itself, each its own way, so the sides of neighbors never lie in one plane
        turn = 0.3 + 0.08 * (seed // 7 % 6)
        for i, p in enumerate(path):
            ahead = unit(sub(path[min(i + 1, last)], path[max(i - 1, 0)]))
            guide = (0, 0, 1) if abs(ahead[2]) < 0.9 else (0, 1, 0)
            out = unit(sub(guide, [dot(guide, ahead) * c for c in ahead]))
            across = cross(ahead, out)
            rings.append([[p[k] + (across[k] * math.cos(a) + out[k] * math.sin(a) * squash) * sizes[i] for k in range(3)]
                          for a in (math.tau * (n + turn) / sides for n in range(sides))])
        self.loft("tube", bone, rings, paint or strands(path, seed, tone))

    def both(self, make):
        """Runs a builder for the right side and mirrored for the left: make(side) with side 1 or -1."""
        for side in (1, -1):
            make(side)

    # ---- the shell on the skull ----

    def dome(self, low=27.7, high=29.45, reach=0.42, tone=-0.6):
        """A rounded lid over the top of the head."""
        def ring(y, r, cut):
            return [[-r + cut, y, -r], [r - cut, y, -r], [r, y, -r + cut], [r, y, r - cut],
                    [r - cut, y, r], [-r + cut, y, r], [-r, y, r - cut], [-r, y, -r + cut]]
        # The corners are cut as far as the head under them allows
        r, cut = 3.4 + reach, 2 * reach - 0.1
        self.loft("dome", "Head", [ring(low, r, cut), ring(max(28.95, high - 0.5), r, cut), ring(high, r - 0.6, cut)],
                  flat_strands(self.seed(), tone))

    def band(self, hem, top=28.6, reach=0.3, tone=-0.3):
        """The hair round the sides and the back, over the skull and up past the dome's lower edge, so no skull shows in
        the seam. hem: (angle, lowest y) from the right temple by the corner at 135 to the middle of the back; the left
        side mirrors it."""
        line = list(hem) + [(360 - angle, y) for angle, y in reversed(hem) if angle < 180]
        outer = [corner(angle, reach, top) for angle, _ in line]
        lower = [corner(angle, reach, y) for angle, y in line]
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
        self.mesh("band", "Head", points, faces, flat_strands(self.seed(), tone))


# ---- the check ----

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
            found.append((name, label, round(area, 2), [round(c, 2) for c in center(corners)]))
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
