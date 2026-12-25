"""What the two garden bosses' models share (generate-garden-boss-models.py): the palettes and painters of bark, moss,
leaves and stone, cupped petals, parts copied without painting their skin again, the props their attacks raise from the
floor or drop from the ceiling (Entities/GardenMobs/GardenProps.cs), and pose-to-pose clips. Writes nothing by itself.
"""
import importlib.util
import json
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, hash2, grid, pick, frame = mob.kit, mob.ramp, mob.hash2, mob.grid, mob.pick, mob.frame

BARK = ramp("2e1d1a 523425 855a35 b98a50")
LEAF = ramp("263f32 426939 719844 b1c568")  # the bush of garden_greens.py
STONE = ramp("3c4048 666c70 98a096")
GLOW = ramp("ff6a2a ffae3c ffe98c")


# ---- painters -------------------------------------------------------------------------------------

def cells(a, b, wide, tall, seed=0):
    """Splits a texel lattice into uneven cells: (the cell's hash, how far to its edge, how far below its middle)."""
    cx, cy = a // wide, b // tall
    found = []
    for x in range(cx - 1, cx + 2):
        for y in range(cy - 1, cy + 2):
            h = hash2(x, y, seed)
            dx = (a + 0.5 - (x + 0.2 + (h % 7) / 10) * wide) / wide
            dy = (b + 0.5 - (y + 0.2 + (h // 7 % 7) / 10) * tall) / tall
            found.append((dx * dx + dy * dy, h // 49, dy))
    found.sort()
    return found[0][1], math.sqrt(found[1][0]) - math.sqrt(found[0][0]), found[0][2]


def run_of(t):
    """A texel's place across and along the part it is on: a loft's texels run along it, a box's across."""
    return (t.y, t.x) if t.face.startswith("side") else (t.x, t.y)


def bark(seed=0, moss=0.0, lift=0):
    """Split plates running down the part, dark between them and lit on one edge; moss (0..1) grows on what looks up."""
    def paint(t):
        a, b = grid(t)
        if moss and t.ny > 1.0 - moss:
            clump, edge, _ = cells(a, b, 6, 6, seed + 40)
            if clump % 6:
                return LEAF[0 if edge < 0.07 else 2 if clump % 3 == 0 else 1]
        if t.ny < -0.8:
            return BARK[0]
        across, along = run_of(t)
        plate, edge, _ = cells(across, along, 4, 13, seed)
        if edge < 0.14:
            return BARK[0]
        tone = 2 if plate % 3 else 1
        if edge > 0.55 and plate % 2:
            tone += 1
        return pick(BARK, tone + lift)
    return paint


def moss(seed=0, lift=0):
    """Hanging moss: long uneven locks, a lit crown on each and a dark seam round it."""
    def paint(t):
        a, b = grid(t)
        if t.ny < -0.7:
            return LEAF[0]
        lock, edge, below = cells(a, b, 5, 9 if abs(t.ny) < 0.7 else 5, seed)
        if edge < 0.12:
            return LEAF[0]
        tone = 1 + (lock % 5 < 2)
        if below < -0.12 and edge > 0.3:
            tone += 1
        return pick(LEAF, tone + lift)
    return paint


def foliage(seed=0):
    """A clump of leaves: uneven leaves of three greens, light at the top of each, and holes eaten along the edges."""
    def paint(t):
        a, b = grid(t)
        leaf, edge, below = cells(a, b, 6, 5, seed)
        rim = min(t.x, t.y, t.w - 1 - t.x, t.h - 1 - t.y)
        if rim < 3 and leaf % 3 == 0 and t.ny < 0.5:
            return None
        if edge < 0.09:
            return LEAF[0]
        tone = 1 + leaf % 2 + (below < -0.15 and leaf % 4 != 1)
        return pick(LEAF, tone if t.ny > -0.5 else tone - 1)
    return paint


def stone(seed=0, mossy=False):
    """Field stone: broad worn facets of three grays with a dark crack here and there."""
    def paint(t):
        a, b = grid(t)
        facet, edge, below = cells(a, b, 11, 9, seed)
        if mossy and t.ny > 0.35 and facet % 4:
            return LEAF[1 + (cells(a, b, 4, 4, seed + 1)[0] % 3 == 0)]
        if t.ny < -0.6:
            return STONE[0]
        if edge < 0.07 and facet % 2:
            return STONE[0]
        return STONE[2 if below < -0.1 and facet % 3 else 1]
    return paint


def ember(seed=0, wide=8, tall=10):
    """Glowing sap: hot cells of uneven size, cooler toward the seams between them."""
    def paint(t):
        a, b = grid(t)
        _, edge, _ = cells(a, b, wide, tall, seed)
        return GLOW[0 if edge < 0.16 else 1 if edge < 0.5 else 2]
    return paint


# ---- shapes ---------------------------------------------------------------------------------------

def ring(center, along, side, half_side, half_other, cut=0.45):
    """Eight points across a direction of travel, the corners cut: a limb that runs anywhere in space."""
    along = kit.unit(along)
    side = kit.unit(kit.sub(side, [kit.dot(side, along) * c for c in along]))
    other = kit.cross(along, side)
    k = 1 - cut
    corners = ((-k, -1), (k, -1), (1, -k), (1, k), (k, 1), (-k, 1), (-1, k), (-1, -k))
    return [[center[i] + side[i] * a * half_side + other[i] * b * half_other for i in range(3)] for a, b in corners]


def limb(rig, name, bone, path, paint, side=(1, 0, 0), square=False, caps=(True, True)):
    """A tapering run through path's points, each (x, y, z, half width) or (x, y, z, half width, half depth)."""
    rings = []
    for n, point in enumerate(path):
        before, after = path[max(0, n - 1)], path[min(len(path) - 1, n + 1)]
        along = [after[i] - before[i] for i in range(3)]
        deep = point[4] if len(point) > 4 else point[3]
        rings.append((frame if square else ring)(point[:3], along, side, point[3], deep))
    rig.loft(name, bone, rings, paint, caps)


def heading(angle):
    """The unit ground direction of an angle in degrees: 0 looks to -Z, 90 to +X."""
    return math.sin(math.radians(angle)), -math.cos(math.radians(angle))


def out(angle, radius, y, aside=0.0):
    """A point radius out along an angle, aside of it to its right."""
    x, z = heading(angle)
    return [x * radius - z * aside, y, z * radius + x * aside]


def petal(rig, name, bone, angle, spine, paint, thick=1.2, cup=0.25):
    """A cupped petal along a spine of (radius, y, half width) in the plane of an angle: two halves that fold up from
    the middle vein by cup times their width. paint is a function of (texel, u along, v across, whether inner side)."""
    rows = []
    for n, (radius, y, half) in enumerate(spine):
        before, after = spine[max(0, n - 1)], spine[min(len(spine) - 1, n + 1)]
        dr, dy = after[0] - before[0], after[1] - before[1]
        size = math.hypot(dr, dy)
        # The petal's inner side: a quarter turn from its run, toward the flower's middle and up
        nr, ny = -dy / size, dr / size
        lift = half * cup
        rows.append([out(angle, radius + nr * (lift * abs(s) + h), y + ny * (lift * abs(s) + h), s * half)
                     for h in (thick / 2, -thick / 2) for s in (-1, 0, 1)])
    points = [p for row in rows for p in row]
    faces = []
    run = [0.0]
    for a, b in zip(spine, spine[1:]):
        run.append(run[-1] + math.dist(a[:2], b[:2]))
    for n in range(len(spine) - 1):
        for half in (0, 1):
            here, there = n * 6 + half, n * 6 + 6 + half
            slab = [points[i] for i in (here, here + 1, here + 3, here + 4, there, there + 1, there + 3, there + 4)]
            inside = kit.center(slab)
            across = kit.sub(points[here + 1], points[here])
            for label, low in (("in", 0), ("out", 3)):
                ids = kit.distinct([here + low, here + 1 + low, there + 1 + low, there + low], points)
                if len(ids) >= 3:
                    faces.append(("%s%d%d" % (label, n, half), ids, across, inside))
            edge = half * 2
            rim = kit.distinct([n * 6 + edge, n * 6 + edge + 3, n * 6 + 9 + edge, n * 6 + 6 + edge], points)
            if len(rim) >= 3:
                faces.append(("rim%d" % n, rim, kit.sub(points[n * 6 + 6 + edge], points[n * 6 + edge]), inside))
    for end in (0, len(spine) - 1):
        for half in (0, 1):
            ids = kit.distinct([end * 6 + half, end * 6 + half + 1, end * 6 + half + 4, end * 6 + half + 3], points)
            if len(ids) >= 3:
                other = 1 if end == 0 else len(spine) - 2
                faces.append(("end", ids, kit.sub(points[ids[1]], points[ids[0]]), kit.center(points[other * 6:other * 6 + 6])))

    ax, az = heading(angle)

    def ink(t):
        if t.face.startswith(("rim", "end")):
            return paint(t, 1.0, 1.0, False)
        n = int(t.face[-2])
        (r0, y0, w0), (r1, y1, w1) = spine[n], spine[n + 1]
        radius, aside = t.px * ax + t.pz * az, -t.px * az + t.pz * ax
        dr, dy = r1 - r0, y1 - y0
        k = max(0.0, min(1.0, ((radius - r0) * dr + (t.py - y0) * dy) / (dr * dr + dy * dy)))
        width = max(0.4, w0 + (w1 - w0) * k)
        return paint(t, (run[n] + (run[n + 1] - run[n]) * k) / run[-1], aside / width, t.face.startswith("in"))

    rig.mesh(name, bone, points, faces, ink)


class Rig(kit.Rig):
    """The kit's rig, with bones that repeat another bone's parts on the same texels."""

    def __init__(self, name, skin):
        super().__init__(name, skin, mob.DENSITY)
        self.copies = []

    def repeat(self, bone, names):
        """Bones shaped exactly like bone, for a rig that shows many of a kind."""
        for name in names:
            self.bone(name, next(origin for known, origin, _ in self.bones if known == bone))
            self.copies.append((bone, name))

    def build(self, clips):
        project = json.loads(super().build(clips))
        elements = {e["uuid"]: e for e in project["elements"]}
        nodes = {node["uuid"]: node for node in project["outliner"]}
        for source, name in self.copies:
            for uuid in nodes[self.id("bone", source)]["children"]:
                twin = dict(elements[uuid], uuid=self.id(name, uuid))
                project["elements"].append(twin)
                nodes[self.id("bone", name)]["children"].append(twin["uuid"])
        return json.dumps(project, separators=(",", ":")) + "\n"


# ---- props: each stands on its pivot at the origin; the game places it --------------------------------

def add_root(rig, count):
    """A root that claws up out of the floor, a little over two blocks tall."""
    rig.bone("Root_1", (0, 0, 0))
    limb(rig, "root", "Root_1", [(0, -4, 1, 6.5), (1.5, 9, 0, 5.4), (-1.5, 21, -2, 4.0), (0.5, 31, -7, 2.4), (1, 37, -14, 0.3)],
         bark(71, moss=0.5), caps=(False, True))
    for n, (at, tip) in enumerate((((4.5, 10, 0), (13, 17, 2)), ((-4, 19, -2), (-11, 25, 1)), ((2, 25, -3), (7, 32, 2)))):
        limb(rig, "root_thorn%d" % n, "Root_1", [(*at, 2.0), (*tip, 0.2)], bark(74 + n, lift=1), square=True)
    # The floor it broke through
    for n, (x, z, turn) in enumerate(((7, 4, 20), (-7, 5, -35), (-4, -7, 60), (6, -6, -15))):
        rig.box("root_clod%d" % n, "Root_1", (x - 3, -1, z - 2.4), (x + 3, 3.4, z + 2.4), bark(78 + n, moss=0.4),
                turn=(12, turn, 8), top=0.7)
    rig.repeat("Root_1", ["Root_%d" % n for n in range(2, count + 1)])


def add_boulder(rig, count):
    """A lump of the ceiling a little under two blocks across, moss on one side, about its own middle."""
    rig.bone("Boulder_1", (0, 0, 0))
    rig.loft("boulder", "Boulder_1", [mob.octagon((1, -13, 0), 6, 7), mob.octagon((0, -5, 1), 13.5, 12.5),
                                      mob.octagon((-1, 5, 0), 12.5, 14), mob.octagon((1, 12.5, -1), 6.5, 7.5)], stone(81, mossy=True))
    rig.box("boulder_chip", "Boulder_1", (6, -4, -11), (15, 6, -2), stone(82), turn=(0, 22.5, 22.5), top=0.7)
    limb(rig, "boulder_root", "Boulder_1", [(-3, 10, -6, 2.0), (-6, 15, -9, 1.5), (-12, 17, -8, 0.3)], bark(83), square=True)
    rig.repeat("Boulder_1", ["Boulder_%d" % n for n in range(2, count + 1)])


# ---- clips ----------------------------------------------------------------------------------------

def euler(matrix):
    """The x, y, z turns (in that order, in degrees) of a rotation given by its columns."""
    y = math.asin(max(-1.0, min(1.0, -matrix[0][2])))
    if math.cos(y) < 1e-4:
        return [0.0, math.degrees(y), math.degrees(math.atan2(-matrix[1][0], matrix[1][1]))]
    return [math.degrees(math.atan2(matrix[1][2], matrix[2][2])), math.degrees(y),
            math.degrees(math.atan2(matrix[0][1], matrix[0][0]))]


def leaning(angle, degrees):
    """The turns that lean a part standing up by degrees outward along a ground angle (inward when negative)."""
    x, z = heading(angle)
    axis, turn = (z, 0.0, -x), math.radians(degrees)
    c, s = math.cos(turn), math.sin(turn)
    columns = []
    for unit in ((1, 0, 0), (0, 1, 0), (0, 0, 1)):
        across = kit.cross(axis, unit)
        along = kit.dot(axis, unit)
        columns.append([unit[i] * c + across[i] * s + axis[i] * along * (1 - c) for i in range(3)])
    return euler(columns)


def near(value, last):
    """The same turn written with the angles closest to the last ones."""
    x, y, z = value
    options = [(x, y, z), (x + 180, 180 - y, z + 180)]
    best = None
    for option in options:
        close = [v - 360 * round((v - w) / 360) for v, w in zip(option, last)]
        size = sum(abs(v - w) for v, w in zip(close, last))
        if best is None or size < best[0]:
            best = (size, close)
    return best[1]


def lean_keys(clip, bone, angle, stops, step=0.12):
    """Leans a radial part through (time, degrees) stops, eased between them, keyed often enough that the turn stays in
    its own plane."""
    last = (0.0, 0.0, 0.0)
    keys = []
    for n, (time, degrees) in enumerate(stops):
        if n:
            before, was = stops[n - 1]
            pieces = max(1, math.ceil((time - before) / step)) if degrees != was else 1
            for piece in range(1, pieces):
                k = piece / pieces
                last = near(leaning(angle, was + (degrees - was) * k * k * (3 - 2 * k)), last)
                keys.append((before + (time - before) * k, *last))
        last = near(leaning(angle, degrees), last)
        keys.append((time, *last))
    clip.rot(bone, *keys)


def act(clip, base, *poses):
    """Keys a clip from whole poses: base is {bone: turns or (turns, shift)}, each pose (time, {the bones that differ}).
    Every bone any of them names is keyed at every time, so none drifts."""
    bones = dict.fromkeys([*base, *(bone for _, pose in poses for bone in pose)])
    rest = ((0, 0, 0), (0, 0, 0))

    def split(value):
        if value is None:
            return rest
        return value if isinstance(value[0], tuple) else (value, (0, 0, 0))

    for bone in bones:
        keyed = [(time, *split(pose.get(bone, base.get(bone)))) for time, pose in poses]
        clip.rot(bone, *((time, *turn) for time, turn, _ in keyed))
        if any(any(shift) for _, _, shift in keyed):
            clip.pos(bone, *((time, *shift) for time, _, shift in keyed))
    return clip
