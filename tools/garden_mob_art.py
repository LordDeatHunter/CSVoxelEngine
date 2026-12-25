"""The palettes, painters and shapes the Lost Garden's mobs share (generate-garden-mob-models.py): warm old stone, moss,
leaves, bark, petals, seed husks, pods, fluff and the soft yellow-orange the garden glows in. Writes nothing.
"""
import importlib.util
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, hash2, grid, pick = mob.kit, mob.ramp, mob.hash2, mob.grid, mob.pick

STONE = ramp("3c3a38 625e58 8d877b b5ae9c dcd5bf")
MOSS = ramp("2a4a22 44762b 6ea436 a9d14c")
LEAF = ramp("17472f 26753a 48ab43 93dc56")
BARK = ramp("2e1c18 56331f 855530 b9834a")
HUSK = ramp("5b3b1c 94692a cfa03f f2d57c")
POD = ramp("38233f 5f3a5c 8c5670 bf8186")
THORN = ramp("8a2f3c d3604c ffb184")
PETAL = ramp("7d1d4f c2355f f26d74 ffb7a0")
FLUFF = ramp("a9b39a dfe3c6 fffdf0")
GLOW = ramp("f28a26 ffc24d fff2b0")
INK = ramp("1c1518")[0]


# ---- painters -------------------------------------------------------------------------------------

def furry(ink, seed=0, run=3):
    """Short strokes that run down the part, lit toward its top: moss, hide, a leaf's grain."""
    def paint(t):
        a, b = grid(t)
        if t.ny > 0.7:
            return pick(ink, [3, 2, 3, 1, 2][hash2(a, b, seed) % 5])
        if t.ny < -0.7:
            return ink[hash2(a, b // 3, seed) % 2]
        stroke = (b + hash2(a, 7, seed) % run) // run
        tone = [2, 1, 2, 3, 1, 2][hash2(a, stroke, seed) % 6]
        if t.y == 0:
            tone += 1
        if t.y >= t.h - 1 and t.h > 3:
            tone -= 1
        return pick(ink, tone)
    return paint


def stone(seed=0, moss=0.0, crack=9):
    """Carved stone: a lit upper edge, a dark foot, chisel runs, a crack here and there, and moss that lies on every top
    and hangs down the sides for that share of their height."""
    def paint(t):
        a, b = grid(t)
        if moss > 0:
            if t.ny > 0.7 and hash2(a // 2, b // 3, seed + 5) % 100 < 45 + 55 * moss:
                return pick(MOSS, 1 + hash2(a, b, seed) % 3)
            hang = moss * t.h * (0.35 + 0.65 * (hash2(a, seed, 11) % 8) / 7)
            if abs(t.ny) <= 0.7 and t.y < hang and hash2(a // 3, seed, 13) % 5:
                return MOSS[0] if t.y + 1 >= hang else pick(MOSS, 1 + (hash2(a, b // 2, seed) + (t.y == 0)) % 3)
        if t.ny < -0.7:
            return STONE[1]
        if crack and hash2(a // 5, b // 6, seed) % crack == 0 and (a + b // 2) % 5 == 2:
            return STONE[0]
        if t.ny > 0.7:
            return STONE[4 if hash2(a // 3, b, seed) % 4 else 3]
        if t.y == 0 or t.x == 0 and t.w > 3:
            return STONE[4]
        if t.y >= t.h - 1:
            return STONE[1]
        return STONE[[3, 3, 2, 3, 2, 3, 3, 1][hash2(a // 4, b, seed) % 8]]
    return paint


def leaf(seed=0, ink=LEAF):
    """A leaf (blade): a light midrib along its length, side veins and a darker rim."""
    def paint(t, along, across):
        if abs(across) < 0.2:
            return ink[3]
        if abs(across) > 0.72:
            return ink[1]
        return ink[1 if (math.floor(along * 9) + seed) % 3 == 0 else 2]
    return paint


def grass(seed=0):
    """A grass blade, dark at the foot and pale at the tip."""
    def paint(t, along, across):
        return pick(LEAF, math.floor(along * 3.4 + 0.7 * (hash2(t.x, t.y, seed) % 2)))
    return paint


def petal(seed=0):
    """A petal: pale at its rim, deep at its throat, streaked along its length."""
    def paint(t, along, across):
        streak = 0.5 if (math.floor(across * 4) + seed) % 2 else -0.2
        return pick(PETAL, round(along * 3 + streak + (0.6 if abs(across) > 0.75 else 0)))
    return paint


def spike(ink=THORN):
    """A thorn or a tusk (thorn): dark at the root, pale at the point."""
    def paint(t, along, across):
        return pick(ink, round((len(ink) - 1) * along + (0.3 if t.ny > 0 else -0.2)))
    return paint


def bark(seed=0, ink=BARK):
    """Wood grain that runs down the part."""
    def paint(t):
        a, b = grid(t)
        if t.ny > 0.7:
            return ink[3 if (a + b) % 3 else 2]
        if t.ny < -0.7:
            return ink[0]
        return ink[[2, 1, 2, 3, 0, 2][hash2(a, b // 4, seed) % 6]]
    return paint


def glow(core=1):
    """A light: a pale middle in a warm rim."""
    def paint(t):
        edge = min(t.x, t.y, t.w - 1 - t.x, t.h - 1 - t.y)
        return GLOW[min(2, core + (1 if edge >= 1 else 0)) if edge or t.w < 3 else 0]
    return paint


def flat(ink):
    return lambda t: ink


# ---- shapes ---------------------------------------------------------------------------------------

def ring(center, rx, rz, sides=8, start=0.5):
    """A level ring of points round a center, for a pod, a bulb or a stem."""
    x, y, z = center
    return [[x + rx * math.sin(math.tau * (i + start) / sides), y, z - rz * math.cos(math.tau * (i + start) / sides)]
            for i in range(sides)]


def tube(rig, name, bone, path, widths, paint, side=(1, 0, 0)):
    """A limb through the points of a path, as thick at each as its width."""
    rings = []
    for i, point in enumerate(path):
        along = kit.sub(path[min(i + 1, len(path) - 1)], path[max(i - 1, 0)])
        rings.append(mob.frame(point, along, side, widths[i], widths[i]))
    rig.loft(name, bone, rings, paint)


def lengthwise(root, tip, across, half_width, paint):
    """A painter of (texel, 0..1 from root to tip, -1..1 across) as one of a texel, so a gradient runs unbroken over
    every face of the part."""
    axis = kit.sub(tip, root)
    size = kit.dot(axis, axis)

    def inked(t):
        reach = kit.sub((t.px, t.py, t.pz), root)
        along = kit.dot(reach, axis) / size
        return paint(t, max(0.0, min(1.0, along)), max(-1.0, min(1.0, kit.dot(reach, across) / half_width)))
    return inked


def thorn(rig, name, bone, root, tip, width, paint=None):
    """A spike from its root to its tip."""
    along = kit.sub(tip, root)
    side = (1, 0, 0) if abs(along[0]) < 0.8 * math.hypot(*along) else (0, 0, 1)
    rig.loft(name, bone, [mob.frame(tip, along, side, width * 0.12, width * 0.12),
                          mob.frame(root, along, side, width, width)],
             lengthwise(root, tip, side, width, paint or spike()))


def blade(rig, name, bone, root, tip, width, paint, half=0.2, bulge=0.45, flat_to=(0, 1, 0)):
    """A leaf from its root to its tip, widest part-way along, its flat face turned toward flat_to."""
    along = kit.unit(kit.sub(tip, root))
    across = kit.unit(kit.cross(along, flat_to))
    middle = [root[i] + (tip[i] - root[i]) * bulge for i in range(3)]
    rings = [mob.frame(point, along, across, reach, half)
             for point, reach in ((tip, width * 0.12), (middle, width / 2), (root, width * 0.2))]
    rig.loft(name, bone, rings, lengthwise(root, tip, across, width / 2, paint))


def euler(axis, degrees):
    """The kit's x, y, z degrees of a turn about any axis."""
    x, y, z = kit.unit(axis)
    s, c = math.sin(math.radians(degrees)), math.cos(math.radians(degrees))
    k = 1 - c
    r00, r10, r20 = c + x * x * k, y * x * k + z * s, z * x * k - y * s
    r21, r22 = z * y * k + x * s, c + z * z * k
    return tuple(math.degrees(v) for v in (math.atan2(r21, r22), math.asin(max(-1, min(1, -r20))), math.atan2(r10, r00)))
