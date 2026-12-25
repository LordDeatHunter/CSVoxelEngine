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
rock = mob.load("garden_stone")

STONE, MOSS = rock.STONE, rock.MOSS
LEAF = ramp("263f32 31553a 57803d 719844 91ae54 b1c568")  # the bush of garden_greens.py
BARK = ramp("1c1114 341d1c 55321f 7d4d2c a87440 cf9f5f")
HUSK = ramp("4a2c17 75461f a8752c d3a443 f0cf72 fdeeb0")
POD = ramp("271630 432750 6a4068 96597c c28394 e3b3ac")
THORN = ramp("5a1c2e 8a2f3c c04a48 e87a58 ffc794")
PETAL = ramp("4f1238 861b4c c2355f ec5f70 ffa08c ffd3b4")
FLUFF = ramp("7f907c b3bfa0 dfe3c6 fffdf0")
GLOW = ramp("f28a26 ffc24d fff2b0")
INK = ramp("1c1518")[0]


# ---- painters -------------------------------------------------------------------------------------

def level(ink, share):
    """The swatch a share of the way up a ramp."""
    return pick(ink, math.floor(share * len(ink)))


def form(t):
    """How far a texel's place on its part lightens it: what looks up is lit, the foot of a part and what looks down dark."""
    fall = (t.high - t.py) / max(0.5, t.high - t.low)
    return 0.22 * max(-1.0, min(1.0, t.ny)) + (0.1 - 0.26 * fall if t.high - t.low > 1.5 else 0)


def furry(ink, seed=0, wide=4, long=6):
    """Shaggy locks wide texels across that hang over each other in uneven rows, lit at the root, narrowing to a tip with
    the dark between them: moss, hide."""
    def paint(t):
        a, b = grid(t)
        column = a // wide
        b += hash2(column, 0, seed) % long
        u, v = (a % wide + 0.5) / wide, (b % long) / (long - 1)
        tint = 0.06 * (hash2(column, b // long, seed) % 3 - 1)
        if abs(u - 0.5) * 2 > 1.15 - 0.75 * max(0.0, v - 0.45) / 0.55:
            return level(ink, 0.2 + tint + form(t))
        return level(ink, 0.7 - 0.28 * v + 0.09 * (0.5 - u) + tint + form(t))
    return paint


def carved(seed=0, moss=0.0, shape=None, light=0.0, wear=1.0):
    """Carved stone, shaded by its form: pale where it looks up, sinking into dark toward the foot of every piece, a lit
    edge along its top, worn hollows, cracks that run on from piece to piece, and cushions of moss on what looks up that
    hang down the sides for that share of their height. shape(texel) adds relief of its own to a texel's shade."""
    def vein(x, y, z):
        return rock.noise((x * 0.3, y * 0.3, z * 0.3), 77) > 0.5

    def paint(t):
        x, y, z = t.px, t.py, t.pz
        side = abs(t.ny) <= 0.7
        tall = max(0.5, t.high - t.low)
        fall = (t.high - y) / tall
        row = math.floor((t.high - y) * mob.DENSITY)
        if moss > 0:
            tuft = rock.noise((x * 0.8, y * 0.8, z * 0.8), seed + 5)
            hang = moss * (0.35 + 1.1 * rock.noise((x * 0.7, z * 0.7), seed + 6)) + 0.35 * (tuft - 0.5)
            if fall < hang if side else t.ny > 0.7 and tuft < 0.3 + 0.6 * moss:
                fringe = side and fall + 0.6 / (mob.DENSITY * tall) * 2 >= hang
                bead = rock.noise((x * 1.7, y * 1.7, z * 1.7), seed + 7)
                return rock.shade(MOSS, 0.2 if fringe else 0.6 + 3.6 * bead + (0.2 if side else 0.5))
            if side and fall - 1.2 / (mob.DENSITY * tall) < hang:
                return STONE[1]
        if t.ny > 0.7:
            tone = 4.6
        elif t.ny < -0.7:
            tone = 1.6
        else:
            tone = 4.0 + 1.2 * t.ny + 0.35 * t.nx - (1.9 * fall if tall > 1.5 else 0.6)
            tone += 1.0 if row == 0 else -0.6 if tall > 1.5 and t.low + 0.5 > y else 0
        tone += light + wear * 1.7 * (rock.noise((x * 0.7, y * 0.7, z * 0.7), seed + 1) - 0.5)
        if wear and rock.noise((x * 0.17, y * 0.17, z * 0.17), 78) > 0.47:
            here, over, by = vein(x, y, z), vein(x, y + 0.5, z), vein(x + 0.35, y, z + 0.35)
            if here and not (over and by):
                return STONE[0]
            if not here and over is False and vein(x, y - 0.5, z):
                tone += 1.2
        return rock.shade(STONE, tone + (shape(t) if shape else 0))
    return paint


def folds(gap=2.0, depth=1.5, across=None):
    """Relief of hanging cloth or locks of hair: flutes gap units apart, lit on one flank and black in the groove."""
    def shape(t):
        run = across(t) if across else t.pz if abs(t.nx) > abs(t.nz) else -t.px
        at = (run / gap) % 1.0
        return depth * (-1.35 if at < 0.25 else 0.75 if at < 0.55 else 0.1 if at < 0.8 else -0.5)
    return shape


def chart(rows, left, top, front=(0, 0, -1)):
    """Relief drawn texel by texel on the part of a piece that looks to the front, seen from there: rows of digits, 4 as the
    stone is, less for a hollow, more for what stands out, a dot where nothing is drawn. left is the X of its left edge."""
    def shape(t):
        if t.nx * front[0] + t.nz * front[2] < 0.7:
            return 0
        x, y = math.floor((left - t.px) * mob.DENSITY), math.floor((top - t.py) * mob.DENSITY)
        mark = rows[y][x] if 0 <= y < len(rows) and 0 <= x < len(rows[y]) else "."
        return 0 if mark == "." else int(mark) - 4
    return shape


def leaf(seed=0, ink=LEAF):
    """A leaf (blade): a pale midrib, side veins that run forward from it, one half in shade and a dark rim."""
    def paint(t, along, across):
        out = abs(across)
        if out < 0.16:
            return level(ink, 0.92 - 0.25 * (1 - along))
        if out > 0.8:
            return level(ink, 0.2)
        vein = (along * 6 - out * 1.8 + seed * 0.37) % 1 < 0.28
        return level(ink, (0.58 if across > 0 else 0.4) + (0.16 if vein else 0) - 0.22 * (1 - along))
    return paint


def grass(seed=0):
    """A grass blade, dark at the foot and pale at the tip, one half of it in shade."""
    def paint(t, along, across):
        return level(LEAF, 0.1 + 0.8 * along + (0.08 if across > 0 else -0.08) + 0.06 * (hash2(t.x, t.y, seed) % 2))
    return paint


def petal(seed=0):
    """A petal: deep at its throat and pale toward its rim, a dark midrib with veins branching off it, a bright edge."""
    def paint(t, along, across):
        out = abs(across)
        share = 0.2 + 0.62 * along + (0.05 if across > 0 else -0.07)
        if out < 0.13 and along < 0.85:
            share -= 0.26
        elif (along * 5 - out * 1.7 + seed * 0.21) % 1 < 0.24 and along < 0.9:
            share -= 0.17
        elif out > 0.8 or along > 0.93:
            share += 0.17
        return level(PETAL, share)
    return paint


def spike(ink=THORN):
    """A thorn or a tusk (thorn): dark at the root, pale at the point."""
    def paint(t, along, across):
        return pick(ink, round((len(ink) - 1) * along + (0.3 if t.ny > 0 else -0.2)))
    return paint


def bark(seed=0, ink=BARK):
    """Wood: wandering ridges that run down the part, lit on one flank, split across here and there."""
    def paint(t):
        a, b = grid(t)
        a += math.floor(2.5 * rock.noise((b / 5, a / 9), seed))
        ridge = (0.14, 0.62, 0.8, 0.48)[a % 4] + 0.08 * (hash2(a // 4, b // 6, seed) % 3 - 1)
        if (b + hash2(a // 4, 3, seed) % 7) % 7 == 0 and a % 4 != 2:
            ridge = 0.14
        return level(ink, ridge + form(t))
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
