"""Deterministic generator of the skeletons the museum pedestals show. Writes, under OpenGLTest/assets/models/entity:

    raptor_skeleton, pterodactyl_skeleton, triceratops_skeleton, trex_skeleton (.bbmodel)

Bones only, life-size, on the living animals' own joints (generate-dinosaur-models.py, trex.bbmodel), standing still as a
museum mounts them. One group for each fossil part, named as its item (data/fossils), so each shows by itself. What stands on
no feet brings a thin iron stand, but for what hangs from another part (a jaw, horns, arms). The feet are at height 0, the front is north, 16 units a block.

Run from the repo root: python -I tools/generate-fossil-models.py
"""
import importlib.util
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("dinosaur_kit", HERE / "dinosaur_kit.py")
dino = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(dino)
mob, kit = dino.mob, dino.kit
ramp, hash2, grid, pick, frame, barrel, muzzle, lit = kit.ramp, kit.hash2, dino.grid, dino.pick, dino.frame, dino.barrel, dino.muzzle, dino.lit

# Old bone, browned by the rock it lay in; the iron of the stands
BONE = ramp("35261b 543f2c 775d41 98795a b79a74 cfb68f e2cfab")
IRON = ramp("1b1d20 2e3236 454b50 636b71")
SIDE, UP, BACK = (1, 0, 0), (0, 1, 0), (0, 0, 1)


def drift(a, b, size, seed):
    """Smooth noise, 0 to 1: patches about size texels wide."""
    x, y = a / size, b / size
    i, j = math.floor(x), math.floor(y)
    u, v = (w * w * (3 - 2 * w) for w in (x - i, y - j))
    at = [[hash2(i + k, j + n, seed) % 1000 / 999 for k in (0, 1)] for n in (0, 1)]
    return (at[0][0] * (1 - u) + at[0][1] * u) * (1 - v) + (at[1][0] * (1 - u) + at[1][1] * u) * v


def bone(t):
    """Matte bone: lit from above, one wide stain here and there and a few short cracks along it."""
    a, b = grid(t)
    stain = drift(a, b * 2, 13, 21)
    crack = hash2(a // 7, b, 22) % 23 == 0 and a % 7 > 1
    return pick(BONE, 4 + lit(t) - (stain < 0.2) - crack)


def worn(t):
    """The knuckles and the spines of the back, a shade paler where hands and water wore them."""
    a, b = grid(t)
    return pick(BONE, 4 + (t.ny > 0.2) - (t.ny < -0.3) + (hash2(a // 2, b // 2, 24) % 5 == 0))


def tooth(t):
    return pick(BONE, 6 - (t.y % 3 == 2) - (t.nz > 0.4))


def iron(t):
    a, b = grid(t)
    return pick(IRON, 2 + (t.ny > 0.5) - (t.nx < -0.3) - (hash2(a, b // 3, 25) % 6 == 0))


def holed(paint, *holes):
    """The same surface with holes through it: each (z, y, half length, half height) on the sides of a skull."""
    def painted(t):
        if abs(t.nx) > 0.3:
            for z, y, long, high in holes:
                away = ((t.pz - z) / long) ** 2 + ((t.py - y) / high) ** 2
                if away < 1:
                    return None
                if away < 1.55:
                    return BONE[1 if t.py > y else 2]
        return paint(t)
    return painted


def lerp(a, b, t):
    return [a[i] + (b[i] - a[i]) * t for i in range(3)]


class Skeleton:
    """A rig of bones, a group for each part."""

    def __init__(self, name, skin, parts):
        self.name = name
        self.rig = kit.Rig(name + "_skeleton", skin, mob.DENSITY)
        for part in parts:
            self.rig.bone(self.of(part), (0, 0, 0))

    def of(self, part):
        return self.name + "_" + part

    def long(self, part, label, a, b, thick, side=SIDE, ends=1.5, waist=0.72):
        """A limb bone: two knuckles and a slender shaft."""
        along = kit.sub(b, a)
        rings = [frame(lerp(a, b, at), along, side, thick * wide, thick * wide)
                 for at, wide in ((0, ends * 0.8), (0.09, ends), (0.24, waist * 1.1), (0.55, waist), (0.8, waist * 1.1), (0.92, ends * 0.95), (1, ends * 0.75))]
        self.rig.loft(label, self.of(part), rings, bone)

    def curve(self, part, label, points, thick, side, paint=bone, flat=1.0):
        """A bent rod through its points; thick is one number for each, flat how deep it is to its width."""
        rings = []
        for i, point in enumerate(points):
            along = kit.sub(points[min(i + 1, len(points) - 1)], points[max(i - 1, 0)])
            rings.append(frame(point, along, side, thick[i], thick[i] * flat))
        self.rig.loft(label, self.of(part), rings, paint)

    def vertebrae(self, part, label, path, count, thick, spine=0.0, below=0.0, wings=0.0):
        """Beads along a path of points, thick (first, last) half their width; spine is how tall the blade on each stands,
        below how long the one under it, wings how far its sides reach: each of its thickness."""
        spots = along(path, count)
        for i, (at, way) in enumerate(spots):
            share = i / max(1, count - 1)
            size = thick[0] + (thick[1] - thick[0]) * share
            gap = self.gap(path, count) * 0.4
            ends = [[at[k] + way[k] * gap * s for k in range(3)] for s in (-1, 1)]
            over = kit.unit(kit.cross(way, SIDE))
            over = over if over[1] > 0 else [-c for c in over]
            self.rig.loft("%s%d" % (label, i), self.of(part), [frame(ends[0], way, SIDE, size * 0.86, size * 0.86), frame(at, way, SIDE, size * 0.68, size * 0.7),
                                                             frame(ends[1], way, SIDE, size * 0.86, size * 0.86)], bone)
            for reach, sign in ((spine, 1), (below, -1)):
                if reach <= 0:
                    continue
                root = [at[k] + over[k] * size * 0.6 * sign for k in range(3)]
                tip = [root[k] + over[k] * size * reach * sign + way[k] * size * reach * 0.35 for k in range(3)]
                self.rig.plate("%s_blade%d%d" % (label, i, sign), self.of(part), [[root[k] - way[k] * gap * 0.7 for k in range(3)], [root[k] + way[k] * gap * 0.7 for k in range(3)],
                                                                             [tip[k] + way[k] * gap * 0.55 for k in range(3)], [tip[k] - way[k] * gap * 0.35 for k in range(3)]],
                               max(0.22, size * 0.2), worn)
            if wings > 0:
                self.rig.loft("%s_wing%d" % (label, i), self.of(part), [frame([at[0] + s * size * wings, at[1] + size * 0.35, at[2]], SIDE, BACK, gap * (0.4 if s else 0.7), size * (0.14 if s else 0.3)) for s in (-1, 0, 1)], worn)

    @staticmethod
    def gap(path, count):
        return sum(math.dist(path[i], path[i + 1]) for i in range(len(path) - 1)) / max(1, count - 1)

    def ribs(self, part, rings, count, thick, close=0.84, slant=0.18):
        """Pairs of ribs hung round the body's own rings (z, y, half width, half height) from the spine, each leaning back as
        it falls and the last ones shorter."""
        for i in range(count):
            share = i / (count - 1)
            z, y, hw, hh = ring_at(rings, share)
            reach = close * (1 - 0.42 * max(0.0, share - 0.55) / 0.45)
            points = []
            for step in range(6):
                turn = math.pi * (0.06 + (reach - 0.06) * step / 5)
                points.append((math.sin(turn) * hw * 0.93, y + math.cos(turn) * hh * 0.9, z + slant * hh * (step / 5) ** 1.4 * 2))
            sizes = [thick * w for w in (1.1, 1.0, 0.95, 0.9, 0.8, 0.55)]
            for s, name in ((1, "R"), (-1, "L")):
                own = [(p[0] * s, p[1], p[2]) for p in points]
                self.curve(part, "rib%s%d" % (name, i), own, sizes, BACK, flat=0.62)

    def teeth(self, part, label, a, b, count, length, half, down=True):
        """A row of pointed teeth between two points of a jaw's edge, on both sides."""
        for i in range(count):
            root = lerp(a, b, (i + 0.5) / count)
            tall = length * (0.72 + 0.28 * math.cos(i * 1.9))
            tip = (root[0] * 0.96, root[1] + (-tall if down else tall), root[2] + half * 0.9)
            mob.loft_pair(self.rig, "%s%d" % (label, i), self.of(part), [frame(root, UP, SIDE, half * 0.7, half), frame(tip, UP, SIDE, half * 0.12, half * 0.14)], tooth)

    def stand(self, part, label, at, top, wide=1.2, thick=0.36, fork=True):
        """An iron rod from the plinth to under a bone, on a round foot, with a fork that holds it."""
        x, z = at
        self.rig.box(label + "_foot", self.of(part), (x - thick * 3.4, 0, z - thick * 3.4), (x + thick * 3.4, 0.45, z + thick * 3.4), iron, top=0.7)
        self.rig.box(label, self.of(part), (x - thick, 0.4, z - thick), (x + thick, top, z + thick), iron)
        if not fork:
            return
        self.rig.box(label + "_yoke", self.of(part), (x - wide, top - thick, z - thick), (x + wide, top + thick, z + thick), iron)
        for s in (-1, 1):
            self.rig.box(label + "_tine%d" % s, self.of(part), (x + s * wide - thick * 0.8, top, z - thick), (x + s * wide + thick * 0.8, top + wide * 1.1, z + thick), iron)

    def pair(self, make):
        """Runs make(side name, sign) for the right and the left."""
        for name, s in (("R", 1), ("L", -1)):
            make(name, s)

    def foot(self, part, label, ankle, reach, spread, thick, toes=(-1, 0, 1), claw=1.0):
        """Toes fanned out from under an ankle: two short bones each and a claw."""
        x, y, z = ankle
        for n in toes:
            a = math.radians(n * spread)
            way = (math.sin(a), 0, -math.cos(a))
            root = (x + way[0] * thick, thick * 1.3 + 0.2, z + way[2] * thick)
            mid = (x + way[0] * reach * 0.55, thick * 1.05, z + way[2] * reach * 0.55)
            end = (x + way[0] * reach, thick * 0.8, z + way[2] * reach)
            self.long(part, "%s_toeA%d" % (label, n), root, mid, thick, ends=1.15)
            self.long(part, "%s_toeB%d" % (label, n), mid, end, thick * 0.86, ends=1.12)
            tip = (x + way[0] * (reach + thick * 3.2 * claw), 0.12, z + way[2] * (reach + thick * 3.2 * claw))
            self.curve(part, "%s_claw%d" % (label, n), [end, lerp(end, tip, 0.5)[:1] + [thick * 0.95] + lerp(end, tip, 0.5)[2:], tip], [thick * 0.8, thick * 0.6, thick * 0.1], SIDE, tooth)

    def save(self):
        mob.save(self.rig, {})


def along(path, count):
    """Evenly spaced points of a polyline, each with the direction it runs in there."""
    lengths = [math.dist(path[i], path[i + 1]) for i in range(len(path) - 1)]
    total, spots = sum(lengths), []
    for n in range(count):
        left = total * n / max(1, count - 1)
        i = 0
        while i < len(lengths) - 1 and left > lengths[i]:
            left -= lengths[i]
            i += 1
        way = kit.unit(kit.sub(path[i + 1], path[i]))
        # Between two runs the bead leans half-way
        share = left / lengths[i]
        other = path[i + 2] if share > 0.5 and i + 2 < len(path) else None
        if other:
            way = kit.unit([way[k] + kit.unit(kit.sub(other, path[i + 1]))[k] * (share - 0.5) for k in range(3)])
        spots.append((lerp(path[i], path[i + 1], share), way))
    return spots


def ring_at(rings, share):
    at = share * (len(rings) - 1)
    i = min(len(rings) - 2, int(at))
    return [rings[i][k] + (rings[i + 1][k] - rings[i][k]) * (at - i) for k in range(4)]


# ==== the raptor =====================================================================================

def raptor():
    s = Skeleton("raptor", 256, ("skull", "jaw", "spine", "ribs", "tail", "arms", "left_leg", "right_leg"))
    s.vertebrae("spine", "neck", [(0, 27.6, -11.4), (0, 24.6, -10.4), (0, 21.8, -7.6)], 5, (0.95, 1.2), spine=0.9)
    s.vertebrae("spine", "back", [(0, 21.8, -5.4), (0, 22.2, 0.0), (0, 21.0, 7.4)], 8, (1.2, 1.3), spine=1.7, wings=1.5)
    # The hips: a blade over the socket on each side, and the two bones that run down from it
    mob.plate_pair(s.rig, "hip", s.of("spine"), [(1.7, 21.8, -1.4), (1.7, 22.0, 7.2), (2.1, 18.2, 5.0), (2.1, 17.6, 1.0)], 0.45, bone)
    s.pair(lambda n, i: (s.curve("spine", "pubis" + n, [(1.9 * i, 18.0, 1.8), (1.2 * i, 13.6, 0.2), (0.4 * i, 11.4, -0.6)], [0.6, 0.45, 0.6], SIDE),
                         s.curve("spine", "ischium" + n, [(1.9 * i, 18.0, 4.0), (0.6 * i, 13.6, 7.2)], [0.6, 0.35], SIDE)))
    s.stand("spine", "stand", (0, 3.0), 19.4)
    s.ribs("ribs", [(-6.6, 18.4, 2.9, 4.0), (-3.0, 18.2, 3.7, 4.7), (1.0, 18.8, 3.4, 4.2)], 7, 0.42)
    s.curve("ribs", "breast", [(0, 15.4, -7.4), (0, 14.0, -4.6), (0, 14.4, -1.2)], [0.7, 0.8, 0.4], SIDE, flat=0.6)
    s.stand("ribs", "stand", (0, -4.4), 13.2, wide=0.9)
    s.vertebrae("tail", "tail", [(0, 20.2, 9.4), (0, 20.0, 18.0), (0, 20.6, 27.0), (0, 21.6, 35.0)], 14, (1.15, 0.45), spine=1.0, below=1.1)
    s.stand("tail", "stand", (0, 22.0), 19.0, wide=0.9)

    skull = holed(bone, (-16.4, 29.6, 1.6, 1.25), (-19.2, 28.6, 1.15, 0.7), (-21.7, 28.5, 0.55, 0.4), (-12.6, 29.4, 1.0, 1.3))
    s.rig.loft("skull", s.of("skull"), [muzzle(-10.9, 30.6, 27.8, 0.8, 1.4), muzzle(-13.4, 31.2, 27.4, 1.2, 2.0), muzzle(-16.2, 30.9, 27.4, 1.2, 1.9),
                                        muzzle(-18.6, 29.8, 27.3, 0.8, 1.4), muzzle(-21.6, 29.2, 27.3, 0.65, 1.1), muzzle(-23.0, 28.6, 27.3, 0.4, 0.7)], skull)
    s.teeth("skull", "tooth", (0.8, 27.5, -22.4), (1.5, 27.5, -16.4), 7, 1.3, 0.34)
    s.stand("skull", "stand", (0, -13.0), 26.6, wide=1.0, thick=0.3)
    # Two halves that meet at the chin
    mob.loft_pair(s.rig, "jaw", s.of("jaw"), [frame((1.6, 26.6, -12.2), BACK, SIDE, 0.32, 0.9), frame((1.5, 26.0, -15.6), BACK, SIDE, 0.34, 0.85),
                                              frame((1.0, 25.9, -19.6), BACK, SIDE, 0.32, 0.6), frame((0.25, 26.1, -22.4), BACK, SIDE, 0.34, 0.5)], bone)
    s.teeth("jaw", "tooth", (0.6, 26.4, -21.8), (1.4, 26.7, -16.6), 6, 0.9, 0.3, down=False)

    def arm(n, i):
        s.curve("arms", "blade" + n, [(2.6 * i, 21.0, -2.6), (3.0 * i, 19.0, -5.4), (1.6 * i, 16.6, -7.6)], [0.55, 0.6, 0.5], BACK, flat=0.5)
        s.long("arms", "humerus" + n, (3.0 * i, 18.2, -5.2), (3.7 * i, 13.9, -3.0), 0.5)
        s.long("arms", "ulna" + n, (3.9 * i, 13.9, -3.0), (3.7 * i, 12.8, -7.4), 0.3)
        s.long("arms", "radius" + n, (3.3 * i, 14.2, -3.4), (3.3 * i, 13.2, -7.4), 0.24)
        for k, x in enumerate((2.9, 3.5, 4.1)):
            s.long("arms", "finger%s%d" % (n, k), (x * i, 12.9, -7.6), (x * i, 12.3, -9.9), 0.22)
            s.curve("arms", "claw%s%d" % (n, k), [(x * i, 12.3, -9.9), (x * i, 11.9, -11.0), (x * i, 10.8, -11.2)], [0.26, 0.22, 0.05], SIDE, tooth)
    s.pair(arm)

    def leg(n, i):
        part = "right_leg" if i > 0 else "left_leg"
        s.long(part, "femur", (2.7 * i, 18.2, 2.8), (3.4 * i, 10.8, -1.7), 0.85)
        s.long(part, "tibia", (3.4 * i, 10.4, -1.8), (3.4 * i, 4.9, 3.5), 0.7)
        s.long(part, "fibula", (4.2 * i, 9.9, -1.3), (4.0 * i, 5.4, 3.0), 0.28)
        s.long(part, "metatarsus", (3.4 * i, 4.7, 3.7), (3.4 * i, 1.0, 0.9), 0.62)
        s.foot(part, "foot", (3.4 * i, 0.9, 0.7), 4.4, 13, 0.42, toes=(-1, 1))
        s.curve(part, "sickle", [(2.4 * i, 1.4, 0.0), (2.3 * i, 2.8, -1.4), (2.3 * i, 2.5, -2.9), (2.3 * i, 1.2, -3.4)], [0.4, 0.42, 0.32, 0.06], SIDE, tooth)
    s.pair(leg)
    return s


# ==== the pterodactyl ================================================================================

def pterodactyl():
    s = Skeleton("pterodactyl", 256, ("skull", "jaw", "spine", "ribs", "left_wing", "right_wing", "legs"))
    # It hangs in the air as in flight, its wings raised
    h = 23.0
    s.vertebrae("spine", "neck", [(0, h + 13.0, -12.6), (0, h + 11.8, -9.0), (0, h + 11.0, -5.6)], 5, (1.0, 1.15), spine=0.6)
    s.vertebrae("spine", "back", [(0, h + 11.2, -3.6), (0, h + 11.4, 2.0), (0, h + 10.2, 8.4)], 8, (1.05, 0.8), spine=0.8, wings=1.2)
    s.vertebrae("spine", "tail", [(0, h + 9.9, 9.8), (0, h + 9.4, 13.8)], 4, (0.6, 0.3))
    mob.plate_pair(s.rig, "hip", s.of("spine"), [(1.2, h + 11.0, 3.8), (1.2, h + 10.8, 8.6), (1.6, h + 8.0, 7.4), (1.6, h + 8.0, 5.2)], 0.36, bone)
    s.stand("spine", "stand", (0, 3.0), h + 9.8, wide=1.1, thick=0.5)
    s.ribs("ribs", [(-4.4, h + 9.6, 3.2, 3.0), (-1.0, h + 9.4, 3.4, 3.2), (3.4, h + 9.4, 2.5, 2.6)], 6, 0.34)
    # The great keeled breastbone the wings pull on
    s.rig.plate("keel", s.of("ribs"), [(0, h + 7.4, -6.4), (0, h + 7.2, 0.8), (0, h + 5.4, -2.0), (0, h + 5.0, -5.4)], 0.3, bone)
    mob.plate_pair(s.rig, "breast", s.of("ribs"), [(0.1, h + 7.2, -6.0), (2.3, h + 7.6, -4.0), (1.8, h + 7.6, 0.2), (0.1, h + 7.2, 0.8)], 0.25, bone, axis=1)
    s.stand("ribs", "stand", (0, -3.4), h + 5.0, wide=0.8)

    skull = holed(bone, (-15.6, h + 13.0, 0.95, 0.8), (-18.8, h + 12.4, 1.7, 0.45))
    s.rig.loft("skull", s.of("skull"), [muzzle(-11.0, h + 13.3, h + 11.6, 0.6, 1.0), muzzle(-13.4, h + 14.2, h + 11.5, 0.9, 1.5), muzzle(-16.4, h + 13.7, h + 11.5, 0.7, 1.3),
                                        muzzle(-20.0, h + 12.8, h + 11.5, 0.45, 0.8), muzzle(-29.0, h + 11.9, h + 11.5, 0.1, 0.25)], skull)
    s.rig.plate("crest", s.of("skull"), [(0, h + 13.2, -17.0), (0, h + 13.9, -11.8), (0, h + 19.4, -4.6), (0, h + 17.6, -11.8)], 0.28, bone)
    s.stand("skull", "stand", (0, -13.6), h + 10.6, wide=1.0, thick=0.3)
    mob.loft_pair(s.rig, "jaw", s.of("jaw"), [frame((1.2, h + 10.9, -12.8), BACK, SIDE, 0.25, 0.6), frame((0.9, h + 10.7, -17.0), BACK, SIDE, 0.25, 0.45),
                                              frame((0.12, h + 10.9, -27.4), BACK, SIDE, 0.14, 0.2)], bone)

    def wing(n, i):
        part = "right_wing" if i > 0 else "left_wing"
        shoulder, elbow, wrist = (2.7 * i, h + 11.0, -3.4), (13.0 * i, h + 13.4, -4.2), (23.0 * i, h + 17.6, -8.0)
        s.curve(part, "blade", [(1.6 * i, h + 11.4, 0.6), (3.0 * i, h + 11.0, -3.0), (1.5 * i, h + 8.2, -5.2)], [0.45, 0.55, 0.45], BACK, flat=0.6)
        s.long(part, "humerus", shoulder, elbow, 0.72, side=BACK)
        s.long(part, "ulna", elbow, wrist, 0.5, side=BACK)
        s.long(part, "radius", (13.2 * i, h + 14.3, -4.9), (22.8 * i, h + 18.3, -8.4), 0.3, side=BACK)
        # The one great finger the sail hung on, in four long bones
        joints = [wrist, (28.6 * i, h + 18.4, -5.2), (33.2 * i, h + 17.8, -1.6), (37.0 * i, h + 16.6, 1.6), (39.8 * i, h + 15.0, 4.4)]
        for k in range(4):
            s.long(part, "finger%d" % k, joints[k], joints[k + 1], 0.44 - 0.09 * k, side=BACK, ends=1.35)
        for k in range(3):
            root = (22.6 * i + k * 0.7 * i, h + 17.6, -8.6)
            tip = (root[0], h + 16.4, -11.2)
            s.long(part, "small%d" % k, root, tip, 0.18)
            s.curve(part, "hook%d" % k, [tip, (tip[0], h + 15.8, -12.0), (tip[0], h + 14.9, -11.9)], [0.22, 0.18, 0.05], SIDE, tooth)
        s.stand(part, "stand", (18.0 * i, -6.2), h + 14.6, wide=0.8, thick=0.3)
    s.pair(wing)

    def leg(n, i):
        # Trailing behind it, as it flew
        s.long("legs", "femur" + n, (1.7 * i, h + 8.6, 6.2), (2.4 * i, h + 5.6, 8.6), 0.5)
        s.long("legs", "tibia" + n, (2.4 * i, h + 5.4, 8.8), (2.4 * i, h + 4.0, 14.2), 0.4)
        for k, turn in enumerate((-0.6, 0.0, 0.6)):
            root, tip = (2.4 * i + turn * 0.5, h + 3.9, 14.6), (2.4 * i + turn * 1.6, h + 3.0, 17.4)
            s.long("legs", "toe%s%d" % (n, k), root, tip, 0.2)
    s.pair(leg)
    s.stand("legs", "stand", (0, 11.0), h + 4.0, wide=2.6, thick=0.3)
    return s


# ==== the triceratops ================================================================================

def triceratops():
    s = Skeleton("triceratops", 512, ("skull", "jaw", "horns", "frill", "spine", "ribs", "tail", "front_legs", "hind_legs"))
    s.vertebrae("spine", "neck", [(0, 29.0, -18.6), (0, 30.4, -14.0)], 3, (2.0, 2.1), spine=0.9)
    s.vertebrae("spine", "back", [(0, 31.4, -11.0), (0, 34.0, 0.0), (0, 33.4, 11.0), (0, 30.8, 20.4)], 11, (2.1, 2.0), spine=1.6, wings=1.6)
    mob.plate_pair(s.rig, "hip", s.of("spine"), [(3.4, 33.0, 3.4), (3.4, 32.0, 21.4), (6.2, 26.0, 17.0), (6.2, 26.0, 9.4)], 0.7, bone)
    s.pair(lambda n, i: (s.curve("spine", "pubis" + n, [(6.0 * i, 26.0, 10.6), (5.0 * i, 22.4, 6.4), (4.0 * i, 21.0, 2.6)], [1.1, 0.8, 0.9], SIDE),
                         s.curve("spine", "ischium" + n, [(6.0 * i, 26.0, 15.6), (3.6 * i, 19.6, 21.0), (2.2 * i, 17.4, 26.0)], [1.1, 0.8, 0.6], SIDE)))
    s.stand("spine", "stand_hips", (0, 14.0), 29.4, wide=2.0, thick=0.55)
    s.stand("spine", "stand_neck", (0, -13.0), 27.6, wide=2.0, thick=0.5)
    s.ribs("ribs", [(-12.4, 25.0, 8.2, 8.6), (-4.0, 25.8, 10.4, 10.6), (5.4, 27.0, 9.6, 9.8)], 9, 0.8)
    s.curve("ribs", "breast", [(0, 17.6, -14.6), (0, 15.8, -10.0), (0, 15.6, -4.0)], [1.6, 1.9, 1.0], SIDE, flat=0.5)
    s.stand("ribs", "stand", (0, -8.4), 14.6, wide=1.7, thick=0.5)
    s.vertebrae("tail", "tail", [(0, 29.4, 24.0), (0, 26.6, 31.0), (0, 23.0, 39.0), (0, 20.6, 46.0)], 11, (2.0, 0.6), spine=1.1, below=1.2)
    s.stand("tail", "stand", (0, 32.4), 24.0, wide=1.6, thick=0.45)

    skull = holed(bone, (-27.0, 27.6, 1.8, 1.7), (-35.4, 24.4, 1.9, 1.7), (-22.4, 24.0, 1.3, 1.6))
    s.rig.loft("skull", s.of("skull"), [muzzle(-18.6, 32.4, 22.4, 4.0, 5.2), muzzle(-24.0, 31.8, 22.2, 3.4, 5.0), muzzle(-30.0, 29.0, 22.0, 2.2, 3.6),
                                        muzzle(-36.0, 27.0, 21.2, 1.4, 2.3), muzzle(-39.0, 25.6, 19.8, 1.0, 1.5), muzzle(-41.4, 22.4, 18.4, 0.4, 0.6)], skull)
    mob.loft_pair(s.rig, "cheek", s.of("skull"), [frame((5.0, 24.6, -23.0), (0.5, -1, 0), BACK, 1.6, 0.9), frame((6.6, 20.4, -22.0), (0.5, -1, 0), BACK, 0.4, 0.3)], bone)
    s.stand("skull", "stand", (0, -21.6), 20.8, wide=2.6, thick=0.5)
    mob.loft_pair(s.rig, "jaw", s.of("jaw"), [frame((4.0, 20.2, -21.6), BACK, SIDE, 0.8, 2.4), frame((3.4, 19.2, -26.4), BACK, SIDE, 0.9, 1.6),
                                              frame((2.0, 18.8, -32.6), BACK, SIDE, 0.8, 1.4), frame((0.7, 18.4, -38.2), BACK, SIDE, 0.6, 1.0)], bone)
    mob.loft_pair(s.rig, "horn", s.of("horns"), [frame((3.0, 30.8, -25.8), (0.2, 0.7, -1), SIDE, 1.7, 1.7), frame((4.4, 34.2, -32.0), (0.15, 0.4, -1), SIDE, 1.35, 1.35),
                                                 frame((5.0, 36.4, -40.0), (0, 0.35, -1), SIDE, 0.8, 0.8), frame((4.8, 39.0, -47.0), (0, 0.5, -1), SIDE, 0.12, 0.12)], tooth)
    s.rig.loft("nose_horn", s.of("horns"), [frame((0, 26.4, -35.4), (0, 1, -0.4), SIDE, 1.1, 1.4), frame((0, 30.8, -38.2), (0, 1, -0.2), SIDE, 0.12, 0.12)], tooth)

    # The frill: the living one's nine wedges, with a window through each side of it
    def rim(turn, r):
        a = math.radians(turn)
        return math.sin(a) * r, 29.0 + math.cos(a) * r, -20.5 + max(0.0, math.cos(a)) * r * 0.32

    def frill(t):
        x, y = abs(t.px), t.py - 29.0
        window = ((x - 7.0) / 2.6) ** 2 + ((y - 8.0) / 3.2) ** 2
        if window < 1:
            return None
        r = math.hypot(x, y)
        return pick(BONE, 4 - (window < 1.5) - (r > 15.4) - (hash2(math.floor(math.atan2(x, y) * 14), 1, 27) % 5 == 0 and r > 8))
    turns = [-124 + 248 * k / 9 for k in range(10)]
    for k in range(9):
        a, b = turns[k], turns[k + 1]
        s.rig.plate("frill%d" % k, s.of("frill"), [rim(a, 4.4), rim(a, 16.0), rim(b, 16.0), rim(b, 4.4)], 0.6, frill, axis=2)
    for k, a in enumerate(turns):
        x, y, z = rim(a, 15.8)
        ux, uy = math.sin(math.radians(a)), math.cos(math.radians(a))
        s.rig.loft("knob%d" % k, s.of("frill"), [frame((x, y, z), (ux, uy, 0.2), (uy, -ux, 0), 1.4, 0.8), frame((x + ux * 1.8, y + uy * 1.8, z + 0.3), (ux, uy, 0.2), (uy, -ux, 0), 0.5, 0.4)], worn)
    s.stand("frill", "stand", (0, -17.8), 32.6, wide=3.0, thick=0.45)

    def limb(part, label, i, hip, knee, ankle, toe, thick):
        s.long(part, label + "_upper", (hip[0] * i, hip[1], hip[2]), (knee[0] * i, knee[1], knee[2]), thick, ends=1.4, waist=0.8)
        s.long(part, label + "_lower", (knee[0] * i - 0.5 * i, knee[1] - 0.6, knee[2]), (ankle[0] * i, ankle[1], ankle[2]), thick * 0.72, ends=1.4)
        s.long(part, label + "_thin", (knee[0] * i + 1.7 * i, knee[1] - 0.2, knee[2] + 0.6), (ankle[0] * i + 1.2 * i, ankle[1], ankle[2] + 0.4), thick * 0.42, ends=1.4)
        s.foot(part, label + "_foot", (ankle[0] * i, 1.6, ankle[2] + 0.4), toe, 24, thick * 0.42, claw=0.55)

    def legs(n, i):
        s.curve("front_legs", "blade" + n, [(5.6 * i, 31.6, -2.6), (8.2 * i, 27.0, -7.0), (7.6 * i, 20.8, -12.4)], [1.5, 1.7, 1.4], BACK, flat=0.4)
        limb("front_legs", "arm" + n, i, (7.8, 21.0, -11.8), (8.6, 11.2, -9.6), (7.8, 1.7, -12.2), 3.6, 1.5)
        limb("hind_legs", "leg" + n, i, (6.8, 26.0, 13.0), (8.0, 12.6, 9.4), (7.8, 1.9, 13.4), 4.0, 1.8)
    s.pair(legs)
    return s


# ==== the T-rex ======================================================================================

def trex():
    s = Skeleton("trex", 512, ("skull", "jaw", "neck", "spine", "ribs", "hips", "tail", "arms", "left_leg", "right_leg"))
    s.vertebrae("neck", "neck", [(0, 84.0, -53.0), (0, 78.0, -45.0), (0, 72.6, -36.0)], 7, (3.2, 3.7), spine=1.1, wings=1.3)
    s.stand("neck", "stand", (0, -45.0), 72.4, wide=3.4, thick=0.7)
    s.vertebrae("spine", "back", [(0, 71.0, -31.0), (0, 71.6, -14.0), (0, 70.2, -1.0)], 9, (3.6, 3.7), spine=1.7, wings=1.6)
    s.stand("spine", "stand", (0, -13.0), 67.0, wide=3.6, thick=0.8)
    s.vertebrae("hips", "sacrum", [(0, 69.8, 4.0), (0, 68.6, 24.0)], 6, (3.6, 3.3), spine=1.5, wings=1.5)
    mob.plate_pair(s.rig, "hip", s.of("hips"), [(5.0, 72.6, -4.0), (5.0, 72.0, 26.0), (7.4, 59.0, 17.0), (7.4, 59.0, 2.0)], 1.1, bone)
    s.pair(lambda n, i: (s.curve("hips", "pubis" + n, [(7.4 * i, 59.6, 4.0), (4.4 * i, 46.0, -2.0), (1.4 * i, 37.0, -5.0)], [2.0, 1.4, 1.5], SIDE),
                         s.curve("hips", "ischium" + n, [(7.4 * i, 59.6, 14.0), (3.4 * i, 48.0, 22.0), (1.2 * i, 41.0, 27.0)], [1.9, 1.2, 1.0], SIDE)))
    s.rig.loft("boot", s.of("hips"), [frame((0, 36.4, -9.0), BACK, SIDE, 1.6, 0.8), frame((0, 35.6, -4.0), BACK, SIDE, 2.2, 1.5), frame((0, 36.6, 4.0), BACK, SIDE, 1.2, 0.7)], worn)
    s.stand("hips", "stand", (0, 17.0), 64.6, wide=3.4, thick=0.8)
    s.ribs("ribs", [(-31.0, 57.6, 11.4, 14.4), (-18.0, 56.8, 13.8, 15.6), (-4.0, 58.4, 12.4, 13.4)], 10, 1.2)
    # The belly's own thin ribs
    for k in range(6):
        z = -23.0 + k * 4.0
        s.curve("ribs", "gastral%d" % k, [(-6.0, 45.6 - 0.2 * k, z), (0, 42.0 - 0.5 * k, z - 1.6), (6.0, 45.6 - 0.2 * k, z)], [0.4, 0.55, 0.4], BACK, flat=0.7)
    s.stand("ribs", "stand", (0, -24.4), 41.2, wide=2.4, thick=0.7)
    s.vertebrae("tail", "tail", [(0, 67.0, 29.0), (0, 63.0, 50.0), (0, 60.4, 76.0), (0, 60.0, 101.0)], 20, (3.3, 0.9), spine=1.2, below=1.5)
    s.stand("tail", "stand_near", (0, 40.0), 59.4, wide=2.8, thick=0.7)
    s.stand("tail", "stand_far", (0, 60.0), 57.8, wide=2.2, thick=0.6)

    skull = holed(bone, (-69.4, 89.6, 2.7, 3.3), (-78.4, 85.0, 4.4, 3.4), (-91.6, 85.6, 2.0, 1.4), (-59.8, 86.0, 2.6, 4.2), (-85.2, 83.6, 1.2, 1.0))
    s.rig.loft("skull", s.of("skull"), [muzzle(-53.0, 94.0, 79.4, 4.4, 7.4), muzzle(-60.0, 96.2, 77.6, 6.0, 10.0), muzzle(-68.0, 95.4, 77.2, 5.6, 9.2), muzzle(-74.0, 92.4, 77.0, 4.2, 7.2),
                                        muzzle(-84.0, 90.4, 77.0, 3.4, 5.8), muzzle(-93.0, 88.0, 77.2, 2.4, 4.4), muzzle(-97.0, 84.0, 77.6, 1.4, 2.6)], skull)
    mob.loft_pair(s.rig, "brow", s.of("skull"), [frame((6.4, 94.0, -64.0), BACK, SIDE, 1.5, 1.2), frame((7.0, 94.0, -69.0), BACK, SIDE, 1.7, 1.4), frame((5.6, 92.4, -74.0), BACK, SIDE, 0.8, 0.7)], worn)
    s.teeth("skull", "tooth", (3.0, 77.6, -95.4), (7.4, 77.6, -70.0), 11, 5.4, 0.95)
    s.stand("skull", "stand", (0, -58.0), 76.0, wide=4.4, thick=0.7)
    mob.loft_pair(s.rig, "jaw", s.of("jaw"), [frame((7.4, 75.6, -56.0), BACK, SIDE, 1.1, 2.8), frame((7.2, 72.0, -63.0), BACK, SIDE, 1.3, 3.8), frame((5.8, 71.0, -74.0), BACK, SIDE, 1.2, 3.0),
                                              frame((3.8, 71.0, -86.0), BACK, SIDE, 1.1, 2.4), frame((1.2, 71.6, -94.6), BACK, SIDE, 1.2, 2.2)], bone)
    s.teeth("jaw", "tooth", (2.2, 73.0, -92.6), (5.8, 73.6, -71.4), 9, 3.8, 0.85, down=False)

    def arm(n, i):
        s.curve("arms", "blade" + n, [(10.6 * i, 68.0, -21.0), (11.8 * i, 61.0, -26.0), (9.0 * i, 53.6, -32.6)], [1.3, 1.5, 1.7], BACK, flat=0.45)
        s.long("arms", "humerus" + n, (10.4 * i, 55.4, -31.4), (11.0 * i, 48.4, -29.2), 0.95)
        s.long("arms", "ulna" + n, (11.4 * i, 48.4, -29.2), (10.9 * i, 45.0, -34.6), 0.6)
        s.long("arms", "radius" + n, (10.4 * i, 49.0, -29.8), (10.3 * i, 45.8, -34.8), 0.45)
        for k, x in enumerate((9.9, 11.3)):
            s.long("arms", "finger%s%d" % (n, k), (x * i, 45.2, -35.0), (x * i, 43.0, -37.4), 0.5)
            s.curve("arms", "claw%s%d" % (n, k), [(x * i, 43.0, -37.4), (x * i, 41.4, -38.6), (x * i, 39.6, -38.2)], [0.55, 0.45, 0.08], SIDE, tooth)
    s.pair(arm)

    def leg(n, i):
        part = "right_leg" if i > 0 else "left_leg"
        s.long(part, "femur", (9.0 * i, 60.6, 8.6), (12.0 * i, 36.4, -4.0), 2.9, ends=1.45, waist=0.82)
        s.long(part, "tibia", (12.0 * i, 35.2, -4.2), (12.0 * i, 17.0, 11.0), 2.2, ends=1.45)
        s.long(part, "fibula", (14.8 * i, 34.0, -2.8), (14.0 * i, 18.2, 10.2), 0.9)
        for k, x in enumerate((10.6, 12.0, 13.4)):
            s.long(part, "metatarsal%d" % k, (x * i, 16.4, 11.4), ((12.0 + (x - 12.0) * 1.4) * i, 1.9, 2.8), 0.95, ends=1.3, waist=0.85)
        s.foot(part, "foot", (12.0 * i, 2.6, 3.6), 9.4, 24, 1.15)
        s.curve(part, "dewclaw", [(9.6 * i, 6.6, 8.0), (9.0 * i, 5.0, 10.0), (8.8 * i, 3.6, 11.4)], [0.7, 0.55, 0.1], SIDE, tooth)
    s.pair(leg)
    return s


if __name__ == "__main__":
    for make in (raptor, pterodactyl, triceratops, trex):
        make().save()
