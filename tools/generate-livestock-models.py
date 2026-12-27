"""Deterministic generator of the livestock's models. Writes, under OpenGLTest/assets/models/entity:

    cow.bbmodel        the cow with its embedded skin and clips
    buffalo.bbmodel    the same for the buffalo of the tundra

Both have the humanoid groups of a four-legged animal (ArmR > ArmLowerR and so on), Torso > Head > EarR, EarL, and
Torso > Tail > TailTip. The neck hangs on the Head group, so a lowered head reaches the grass. An udder sits under each
belly where the entity file's milk.udder says. Clips: idle, walk, run, sleep, hurt, death and spawn for both; graze and
alert for the cow; root (it sweeps the snow aside with its head), threat and gore (with the impact event) for the buffalo.

Run from the repo root: python -I tools/generate-livestock-models.py
"""
import importlib.util
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, hash2, grid, pick = mob.kit, mob.ramp, mob.hash2, mob.grid, mob.pick
Clip, swing, frame, octagon = mob.Clip, mob.swing, mob.frame, mob.octagon

HOOF = ramp("1d1518 30262a 473a3c")
HORN = ramp("6b5c4b 938268 b8a785 d8ccad")
EYE = ramp("0e0b10 2a1c1c f1e9dc")
UDDER = ramp("9c5c62 bd7a80 d79a9c e9b8b3")
LEGS = ("ArmR", "ArmL", "LegR", "LegL")


def lower(leg):
    return leg[:3] + "Lower" + leg[3]


def barrel(z, y, hw, hh, cut=0.45):
    """An eight-sided ring across the body, front to back."""
    a, b = hw * (1 - cut), hh * (1 - cut)
    return [[-a, y + hh, z], [a, y + hh, z], [hw, y + b, z], [hw, y - b, z],
            [a, y - hh, z], [-a, y - hh, z], [-hw, y - b, z], [-hw, y + b, z]]


def nap(t, seed):
    """Short hair lying down the body: strokes one texel wide and a few long, a step lighter or darker."""
    a, b = grid(t)
    stroke = hash2(a, (b + hash2(a, 1, seed) % 5) // 5, seed) % 8
    return 1 if stroke == 0 else -1 if stroke < 3 else 0


def lit(t):
    """The step the body's own form gives: the back catches the light, the belly loses it."""
    return 1 if t.ny > 0.55 else -1 if t.ny < -0.25 else 0


def eye(t):
    if abs(t.nx) < 0.5:
        return EYE[1]
    return EYE[2] if (t.x, t.y) == (1, 0) else EYE[0]


def udder(t):
    a, b = grid(t)
    return pick(UDDER, (1 if t.ny < -0.5 else 2) + (1 if hash2(a // 2, b // 3, 4) % 5 == 0 else 0))


def teat(t):
    return UDDER[1 if t.y == t.h - 1 else 2]


def horn(t):
    """Growth rings toward the root, a pale tip."""
    a, b = grid(t)
    return pick(HORN, 3 if t.ny > 0.6 else 1 + (abs(b) % 3 != 0))


def legs(rig, x, fore, hind, hip, knee, paint, thick):
    """Two pairs of legs, each a thigh that thins to the knee over a shin on a wider hoof."""
    for limb, z, root in (("Arm", fore, 1.15), ("Leg", hind, 1.5)):
        mob.loft_pair(rig, limb.lower() + "thigh", limb + "*", [octagon((x, knee - 0.3, z), thick * 0.82, thick * 0.9),
                                                                octagon((x, (hip + knee) / 2, z), thick, thick * 1.15),
                                                                octagon((x - 0.3, hip + 0.4, z), thick * 1.15, thick * 1.35 * root),
                                                                octagon((x - 1.7, hip + 5.0, z), thick * 0.9, thick * 1.2 * root)], paint)
        mob.loft_pair(rig, limb.lower() + "shin", limb + "Lower*", [octagon((x, 0, z), thick * 0.95, thick * 1.05),
                                                                    octagon((x, 1.7, z), thick * 0.8, thick * 0.88),
                                                                    octagon((x, knee + 0.2, z), thick * 0.78, thick * 0.84)], paint)


def bones(rig, torso, head, ear, x, fore, hind, hip, knee, tail, tip):
    rig.bone("Torso", torso)
    rig.bone("Head", head, "Torso")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Ear" + side, (ear[0] * s, ear[1], ear[2]), "Head")
        for limb, z in (("Arm", fore), ("Leg", hind)):
            rig.bone(limb + side, (x * s, hip, z), "Torso")
            rig.bone(limb + "Lower" + side, (x * s, knee, z), limb + side)
    rig.bone("Tail", tail, "Torso")
    rig.bone("TailTip", tip, "Tail")


# ==== the cow ========================================================================================

BROWN = ramp("361c18 4f2b20 6a3c28 865032 a0663f b67d50")
CREAM = ramp("8b7d78 aa9b91 c6b9aa dbd0bf e9e1d2")
NOSE = ramp("6d4144 8f5b5b b07a75 cb9a90")

# Where the brown lies on the cream coat: center and radii of each patch
PATCHES = [((5, 20, -6), (5, 6, 5)), ((-6, 17, -4), (4.5, 7, 6.5)), ((3, 21, 6.5), (7, 4.5, 4)), ((-5.5, 15, 8), (4, 4.5, 4)),
           ((6, 13, 1.5), (3, 3, 3)), ((-2, 22, 1), (3, 2.5, 2.5)), ((5, 11, 9.5), (4, 5, 3)), ((-4, 9, -8.5), (4, 3, 4))]


def patched(t):
    """Whether this texel is brown: inside a patch, whose edge steps in and out by a texel or two."""
    a, b = grid(t)
    ragged = 1 + (hash2(a // 2, b // 3, 2) % 5 - 2) * 0.07
    return any(sum(((p - c) / r) ** 2 for p, c, r in zip((t.px, t.py, t.pz), at, radii)) < ragged for at, radii in PATCHES)


def cow_coat(t):
    tone = lit(t) + nap(t, 3)
    return pick(BROWN, 3 + tone) if patched(t) else pick(CREAM, 3 + tone)


def cow_leg(t):
    a, b = grid(t)
    if t.py < 1.6:
        return HOOF[0 if a % 4 == 0 else 1 if t.py < 1.0 else 2]
    if t.py < 5 + hash2(a // 2, 0, 6) % 3:
        return pick(CREAM, 2 + nap(t, 5) + (1 if t.nz < -0.5 else 0))
    return cow_coat(t)


def cow_head(t):
    """Brown with a cream blaze down the face and a pink nose."""
    a, b = grid(t)
    if t.pz < -21.4:
        if t.nz < -0.7 and abs(abs(t.px) - 1.25) < 0.5 and 19.6 < t.py < 20.6:
            return NOSE[0]
        return pick(NOSE, 2 + (1 if t.ny > 0.4 or t.py > 20.6 else 0) - (1 if t.ny < -0.4 else 0))
    if t.ny > 0.3 and abs(t.px) < 1.1 + (hash2(b // 2, 1, 9) % 3) * 0.4:
        return pick(CREAM, 4 + min(0, nap(t, 7)))
    return pick(BROWN, 3 + lit(t) + nap(t, 7) - (1 if t.pz > -13 else 0))


def cow_ear(t):
    return NOSE[2 if abs(t.px) < 5.6 else 1] if t.nz < -0.5 else BROWN[2 if t.ny < 0.3 else 3]


def cow_tail(t):
    a, b = grid(t)
    return pick(BROWN, 2 + (hash2(a, b // 3, 4) % 3 - 1)) if t.py < 11.2 else pick(CREAM, 2 + nap(t, 8))


def cow():
    rig = kit.Rig("cow", 256, mob.DENSITY)
    bones(rig, torso=(0, 14, 0), head=(0, 18.6, -9.6), ear=(2.5, 23.2, -14.6), x=3.7, fore=-7.6, hind=8.0, hip=10.6, knee=5.4,
          tail=(0, 20.4, 11.4), tip=(0, 13.0, 13.0))
    rig.loft("body", "Torso", [barrel(-11.6, 17.4, 2.8, 3.6), barrel(-9.4, 16.4, 4.9, 5.4), barrel(-4.0, 16.0, 5.7, 6.0),
                               barrel(3.0, 15.8, 6.1, 6.1), barrel(8.6, 16.6, 5.4, 5.2), barrel(11.0, 17.4, 3.9, 3.9),
                               barrel(12.0, 17.8, 2.2, 2.4)], cow_coat)
    legs(rig, 3.7, -7.6, 8.0, 10.6, 5.4, cow_leg, 1.6)
    rig.loft("udder", "Torso", [octagon((0, 8.1, 4.6), 1.9, 2.2), octagon((0, 9.0, 4.6), 2.8, 3.1), octagon((0, 11.4, 4.6), 3.2, 3.6)],
             udder)
    for x, z in ((1.2, 3.4), (-1.2, 3.4), (1.2, 5.8), (-1.2, 5.8)):
        rig.box("teat", "Torso", (x - 0.4, 6.9, z - 0.4), (x + 0.4, 8.6, z + 0.4), teat)

    rig.loft("neck", "Head", [frame((0, 17.6, -8.2), (0, 0.45, -1), (1, 0, 0), 3.3, 4.6),
                              frame((0, 19.6, -11.6), (0, 0.55, -1), (1, 0, 0), 2.5, 3.6),
                              frame((0, 21.4, -14.0), (0, 0.4, -1), (1, 0, 0), 2.2, 2.6)], cow_head)
    rig.loft("skull", "Head", [barrel(-12.6, 22.0, 2.2, 2.2), barrel(-14.4, 22.0, 2.9, 2.9), barrel(-17.6, 21.2, 2.7, 2.9),
                               barrel(-20.6, 19.9, 2.0, 2.2), barrel(-21.5, 19.5, 2.2, 2.1), barrel(-23.0, 19.2, 1.9, 1.7)], cow_head)
    mob.box_pair(rig, "eye", "Head", (2.3, 21.6, -18.0), (2.95, 23.1, -16.5), eye)
    mob.loft_pair(rig, "horn", "Head", [frame((1.6, 24.0, -14.2), (1, 0.35, 0), (0, 0, 1), 0.8, 0.8),
                                        frame((4.0, 24.9, -14.4), (1, 0.9, -0.1), (0, 0, 1), 0.62, 0.62),
                                        frame((5.1, 27.0, -15.0), (0.1, 1, -0.3), (0, 0, 1), 0.2, 0.2)], horn)
    mob.loft_pair(rig, "ear", "Ear*", [frame((2.2, 23.0, -14.5), (1, -0.1, 0), (0, 1, 0), 0.6, 0.4),
                                       frame((4.6, 22.7, -14.4), (1, -0.25, 0), (0, 1, 0), 1.35, 0.4),
                                       frame((7.0, 21.7, -14.2), (1, -0.5, 0), (0, 1, 0), 0.4, 0.2)], cow_ear)

    rig.loft("tail", "Tail", [octagon((0, 12.6, 13.0), 0.45, 0.45), octagon((0, 18.0, 12.9), 0.55, 0.55),
                              octagon((0, 20.8, 11.6), 0.75, 0.8)], cow_tail)
    rig.loft("tassel", "TailTip", [octagon((0, 7.6, 13.0), 0.35, 0.35), octagon((0, 9.6, 13.0), 1.15, 1.1),
                                   octagon((0, 13.0, 13.0), 0.5, 0.5)], cow_tail)
    return rig


# ==== the buffalo ====================================================================================

HIDE = ramp("2c1b1a 422a23 5a3b2c 724d37 8a6246 a07a59")
SHAG = ramp("140e14 211619 312021 432c28 573b32 6d4d3e")
MUZZLE = ramp("100c10 1f181b 332a2c 4a3f3f")


def locks(t, seed, width=3, length=9):
    """Matted wool hanging in locks, each column of them starting at its own height: lit at the root, darker down to the
    point, a dark parting beside its lower half."""
    a, b = grid(t)
    column = a // width
    along = b + hash2(column, 0, seed) % length
    lock, u, v = along // length, a % width, along % length
    tone = 3 if v < 3 else 2 if v < length - 2 else 1
    if u == width - 1 and v > 2:
        tone = 1 if v < length - 1 else 0
    if u == 0 and 1 < v < 5 and hash2(column, lock, seed) % 2:
        tone += 1
    return tone + (1 if hash2(column, lock, seed + 1) % 4 == 0 else 0)


def shaggy(t):
    return pick(SHAG, locks(t, 2) + (1 if t.ny > 0.45 else 0) - (1 if t.ny < -0.3 else 0))


def buffalo_coat(t):
    """The dark mane of the front half falls in locks over the short brown hair of the back."""
    a, b = grid(t)
    around = a if abs(t.ny) > 0.7 else b
    if t.pz < -0.5 + (hash2(around // 3, 0, 5) % 6) * 0.6 + (t.py - 18) * 0.16:
        return shaggy(t)
    return pick(HIDE, 3 + lit(t) + nap(t, 4) - (1 if t.py < 12 else 0))


def buffalo_leg(t):
    a, b = grid(t)
    if t.py < 1.6:
        return HOOF[0 if a % 4 == 0 else 1]
    if t.pz > 0:
        return pick(HIDE, (1 if t.py < 7 else 2) + nap(t, 6) + (1 if t.nz < -0.5 else 0))
    return pick(SHAG, 2 + nap(t, 6))


def buffalo_head(t):
    a, b = grid(t)
    if t.pz < -23.4 or t.pz < -21.8 and t.py < 14:
        if t.nz < -0.7 and abs(abs(t.px) - 1.4) < 0.5 and 13.4 < t.py < 14.5:
            return MUZZLE[0]
        return pick(MUZZLE, 1 + (2 if t.ny > 0.4 else 1 if t.py > 14.4 else 0))
    if t.pz < -18.6:
        return pick(SHAG, 2 + lit(t) + nap(t, 9))
    return pick(SHAG, locks(t, 7, 3, 7) + (1 if t.ny > 0.45 else 0))


def wool(t):
    return pick(SHAG, locks(t, 11, 2, 5) + (1 if t.ny > 0.4 else 0))


def beard(t):
    a, b = grid(t)
    return pick(SHAG, 2 + (hash2(a, b // 4, 3) % 3 - 1) - (1 if t.py < 8 else 0))


def buffalo_tail(t):
    return beard(t) if t.py < 13 else pick(HIDE, 2 + nap(t, 8))


def buffalo_ear(t):
    return SHAG[2 if t.nz < -0.5 else 3]


def buffalo():
    rig = kit.Rig("buffalo", 256, mob.DENSITY)
    bones(rig, torso=(0, 17, 0), head=(0, 19.5, -11.5), ear=(4.4, 19.8, -15.4), x=4.2, fore=-7.4, hind=9.6, hip=11.4, knee=5.6,
          tail=(0, 20.6, 13.6), tip=(0, 13.6, 15.0))
    rig.loft("body", "Torso", [barrel(-14.0, 18.2, 4.2, 5.6), barrel(-11.2, 18.8, 6.8, 8.6), barrel(-6.6, 20.0, 8.2, 11.0),
                               barrel(-2.0, 19.4, 8.2, 10.2), barrel(3.6, 17.6, 7.4, 7.8), barrel(9.0, 16.9, 6.6, 6.6),
                               barrel(13.0, 17.2, 4.6, 4.8), barrel(14.4, 17.6, 2.6, 2.8)], buffalo_coat)
    legs(rig, 4.2, -7.4, 9.6, 11.4, 5.6, buffalo_leg, 1.9)
    # The front legs' long wool, and what hangs from the chest
    mob.loft_pair(rig, "cuff", "Arm*", [octagon((4.2, 5.2, -7.4), 1.5, 1.7), octagon((4.2, 6.6, -7.4), 2.9, 3.0),
                                        octagon((4.2, 12.2, -7.4), 2.6, 3.0)], shaggy)
    for n, (x, z, low, w) in enumerate(((0, -11.6, 6.6, 2.6), (2.6, -9.6, 7.6, 2.0), (-2.6, -9.2, 7.2, 2.0), (0.6, -5.0, 7.8, 2.4))):
        rig.loft("fringe%d" % n, "Torso", [octagon((x, low, z), 0.4, 0.5), octagon((x, low + 2.4, z), w * 0.8, w * 0.8),
                                           octagon((x, 13, z), w, w)], beard)
    rig.loft("udder", "Torso", [octagon((0, 8.8, 5.8), 1.9, 2.0), octagon((0, 9.7, 5.8), 2.8, 2.9), octagon((0, 11.8, 5.8), 3.2, 3.4)],
             udder)
    for x, z in ((1.2, 4.7), (-1.2, 4.7), (1.2, 6.9), (-1.2, 6.9)):
        rig.box("teat", "Torso", (x - 0.4, 7.7, z - 0.4), (x + 0.4, 9.3, z + 0.4), teat)

    # The head hangs low before the hump, a cushion of wool between the horns
    rig.loft("skull", "Head", [barrel(-11.4, 19.4, 4.6, 5.8), barrel(-15.4, 18.8, 4.9, 5.6), barrel(-18.6, 17.4, 4.4, 4.9),
                               barrel(-21.4, 15.4, 3.2, 3.5), barrel(-23.0, 14.3, 3.1, 2.9), barrel(-24.8, 13.6, 2.6, 2.1)], buffalo_head)
    rig.loft("cushion", "Head", [octagon((0, 21.0, -16.2), 3.8, 3.4), octagon((0, 23.4, -16.4), 4.3, 3.7),
                                 octagon((0, 25.4, -16.0), 3.0, 2.6), octagon((0, 26.2, -15.8), 1.4, 1.2)], wool)
    rig.loft("beard", "Head", [octagon((0.2, 6.0, -18.6), 0.4, 0.4), octagon((0, 8.4, -18.8), 1.5, 1.5),
                               octagon((0, 12.4, -19.0), 2.4, 2.6), octagon((0, 14.8, -18.6), 2.2, 2.4)], beard)
    mob.box_pair(rig, "eye", "Head", (3.4, 17.4, -20.6), (4.15, 18.9, -19.1), eye)
    mob.loft_pair(rig, "horn", "Head", [frame((3.8, 21.4, -16.8), (1, 0, 0), (0, 0, 1), 1.35, 1.35),
                                        frame((7.0, 21.6, -17.0), (1, 0.5, 0), (0, 0, 1), 1.1, 1.1),
                                        frame((8.7, 24.0, -17.4), (0.1, 1, -0.1), (0, 0, 1), 0.75, 0.75),
                                        frame((7.9, 26.6, -17.8), (-0.5, 1, -0.1), (0, 0, 1), 0.2, 0.2)], horn)
    mob.loft_pair(rig, "ear", "Ear*", [frame((4.0, 19.8, -15.2), (1, -0.3, 0), (0, 1, 0), 0.8, 0.5),
                                       frame((6.2, 18.9, -14.9), (1, -0.5, 0.1), (0, 1, 0), 1.3, 0.5),
                                       frame((7.8, 17.6, -14.6), (1, -0.9, 0.2), (0, 1, 0), 0.4, 0.2)], buffalo_ear)

    rig.loft("tail", "Tail", [octagon((0, 13.2, 15.0), 0.5, 0.5), octagon((0, 18.4, 15.0), 0.65, 0.65),
                              octagon((0, 20.9, 13.8), 0.9, 0.9)], buffalo_tail)
    rig.loft("tassel", "TailTip", [octagon((0, 9.4, 15.0), 0.3, 0.3), octagon((0, 11.2, 15.0), 1.1, 1.1),
                                   octagon((0, 13.8, 15.0), 0.6, 0.6)], buffalo_tail)
    return rig


# ==== clips ==========================================================================================

def shared_clips(legs_folded, weight):
    """What both do alike. legs_folded is how far the body sinks when it lies down; weight slows and flattens a gait."""
    out = {}

    idle = out["idle"] = Clip(5.0, loop=True)
    idle.pos("Torso", (0, 0, 0, 0), (2.5, 0, -0.25, 0), (5.0, 0, 0, 0))
    idle.rot("Head", (0, 0, 0, 0), (1.1, 2, 9, 0), (2.2, 2, 9, 0), (3.0, -3, -5, 0), (4.0, -2, -5, 2), (5.0, 0, 0, 0))
    for side, s, at in (("R", 1, 1.6), ("L", -1, 3.4)):
        idle.rot("Ear" + side, (0, 0, 0, 0), (at, 0, 0, 0), (at + 0.1, 0, 0, 24 * s), (at + 0.22, 0, 0, -8 * s),
                 (at + 0.36, 0, 0, 0), (5.0, 0, 0, 0))
    # The tail swats at a fly, its tassel a beat behind
    idle.rot("Tail", (0, 4, 0, 0), (0.9, 4, 0, 0), (1.15, 14, 0, 24), (1.5, 10, 0, -26), (1.9, 6, 0, 8), (2.3, 4, 0, 0), (5.0, 4, 0, 0))
    idle.rot("TailTip", (0, 0, 0, 0), (0.95, 0, 0, 0), (1.25, 0, 0, 34), (1.6, 0, 0, -38), (2.0, 0, 0, 14), (2.5, 0, 0, 0), (5.0, 0, 0, 0))

    length = 1.0 * weight
    walk = out["walk"] = Clip(length, loop=True)
    stride = [(21, 0), (10, 0), (0, 0), (-10, 0), (-20, -4), (-8, -34), (10, -32), (21, -10)]
    for leg, shift in (("ArmR", 0.0), ("LegL", 0.25), ("ArmL", 0.5), ("LegR", 0.75)):
        walk.rot(leg, *swing(length, stride, lambda v: (v[0], 0, 0), shift))
        walk.rot(lower(leg), *swing(length, stride, lambda v: (v[1], 0, 0), shift))
    walk.pos("Torso", *swing(length, [0, 0.35, 0, 0.35], lambda v: (0, v, 0)))
    walk.rot("Torso", *swing(length, [(0, 0, 1.6), (0, 0, 0), (0, 0, -1.6), (0, 0, 0)], lambda v: v))
    walk.rot("Head", *swing(length, [(4, 0, -1), (-2, 0, 0), (4, 0, 1), (-2, 0, 0)], lambda v: v))
    walk.rot("Tail", *swing(length, [(6, 0, 10), (6, 0, 0), (6, 0, -10), (6, 0, 0)], lambda v: v))
    walk.rot("TailTip", *swing(length, [(0, 0, 0), (0, 0, 12), (0, 0, 0), (0, 0, -12)], lambda v: v))

    length = 0.52 * weight
    run = out["run"] = Clip(length, loop=True)
    gather = [(38, -28), (18, -4), (-12, 0), (-36, -6), (-28, -50), (8, -66)]
    for leg, shift in (("ArmR", 0.0), ("ArmL", 0.12), ("LegR", 0.5), ("LegL", 0.62)):
        run.rot(leg, *swing(length, gather, lambda v: (v[0], 0, 0), shift))
        run.rot(lower(leg), *swing(length, gather, lambda v: (v[1], 0, 0), shift))
    run.pos("Torso", *swing(length, [0, 1.3, 1.9, 0.8], lambda v: (0, v, 0)))
    run.rot("Torso", *swing(length, [(6, 0, 0), (0, 0, 0), (-6, 0, 0), (0, 0, 0)], lambda v: v))
    for side, s in (("R", 1), ("L", -1)):
        run.rot("Ear" + side, *swing(length, [(0, 0, 20 * s), (0, 0, -10 * s)], lambda v: v))
    run.rot("Tail", *swing(length, [(52, 0, 0), (36, 0, 0)], lambda v: v))
    run.rot("TailTip", *swing(length, [(16, 0, 0), (-18, 0, 0)], lambda v: v))

    sleep = out["sleep"] = Clip(4.6, loop=True)
    sink = legs_folded
    sleep.pos("Torso", (0, 0, -sink, 0), (2.3, 0, -sink + 0.25, 0), (4.6, 0, -sink, 0))
    sleep.scale("Torso", (0, 1, 1, 1), (2.3, 1.015, 1.02, 1.0), (4.6, 1, 1, 1))
    for leg in LEGS:
        upper, under = (82, -158) if leg[0] == "A" else (74, -154)
        sleep.rot(leg, (0, upper, 0, 0), (4.6, upper, 0, 0))
        sleep.rot(lower(leg), (0, under, 0, 0), (4.6, under, 0, 0))
    sleep.rot("Tail", (0, 10, 0, 22), (4.6, 10, 0, 22))
    sleep.rot("EarR", (0, 0, 0, -14), (3.0, 0, 0, -14), (3.1, 0, 0, 10), (3.3, 0, 0, -14), (4.6, 0, 0, -14))
    sleep.rot("EarL", (0, 0, 0, 14), (4.6, 0, 0, 14))

    hurt = out["hurt"] = Clip(0.4)
    hurt.rot("Head", (0, 0, 0, 0), (0.09, 14, 0, 9), (0.4, 0, 0, 0))
    hurt.rot("Torso", (0, 0, 0, 0), (0.09, 4, 0, -4), (0.4, 0, 0, 0))
    hurt.rot("Tail", (0, 0, 0, 0), (0.12, 40, 0, 0), (0.4, 0, 0, 0))

    # The knees go first, then the whole weight over on its side
    death = out["death"] = Clip(1.2)
    death.pos("Torso", (0, 0, 0, 0), (0.3, 0, -3.0, 0), (0.75, 0, -sink - 0.6, 0), (0.85, 0, -sink + 0.4, 0), (0.95, 0, -sink - 0.6, 0),
              (1.2, 0, -sink - 0.6, 0))
    death.rot("Torso", (0, 0, 0, 0), (0.3, -8, 0, 10), (0.75, 0, 0, 88), (1.2, 0, 0, 88))
    death.rot("Head", (0, 0, 0, 0), (0.3, 18, 0, 0), (0.8, -10, 0, 8), (0.95, -4, 0, 0), (1.2, -8, 0, 4))
    for leg in LEGS:
        ahead = 20 if leg[0] == "A" else -16
        death.rot(leg, (0, 0, 0, 0), (0.3, 34 if leg[0] == "A" else 6, 0, 0), (0.8, ahead, 0, 0), (1.2, ahead, 0, 0))
        death.rot(lower(leg), (0, 0, 0, 0), (0.3, -62 if leg[0] == "A" else -10, 0, 0), (0.8, -14, 0, 0), (1.2, -14, 0, 0))
    death.rot("Tail", (0, 0, 0, 0), (0.3, 46, 0, 0), (0.8, 8, 0, 0), (1.2, 8, 0, 0))

    spawn = out["spawn"] = Clip(0.5)
    spawn.pos("Torso", (0, 0, 2.5, 0), (0.3, 0, -0.8, 0), (0.5, 0, 0, 0))
    spawn.rot("Head", (0, -16, 0, 0), (0.3, 6, 0, 0), (0.5, 0, 0, 0))
    return out


def cow_clips():
    out = shared_clips(legs_folded=7.6, weight=1.0)
    out["run"].rot("Head", *swing(out["run"].length, [(-6, 0, 0), (2, 0, 0), (7, 0, 0), (0, 0, 0)], lambda v: v))
    out["sleep"].rot("Head", (0, -26, 30, 8), (2.3, -23, 30, 8), (4.6, -26, 30, 8))
    out["sleep"].pos("Head", (0, 0, -1.4, 1.0), (4.6, 0, -1.4, 1.0))

    graze = out["graze"] = Clip(4.0)
    graze.rot("Torso", (0, 0, 0, 0), (0.6, -7, 0, 0), (3.4, -7, 0, 0), (4.0, 0, 0, 0))
    graze.pos("Torso", (0, 0, 0, 0), (0.6, 0, -0.9, 0), (3.4, 0, -0.9, 0), (4.0, 0, 0, 0))
    graze.rot("Head", (0, 0, 0, 0), (0.6, -60, 0, 0), (0.95, -64, 8, 0), (1.25, -57, 10, 4), (1.6, -64, 4, 0), (1.95, -57, -3, -4),
              (2.3, -64, -8, 0), (2.65, -57, -8, 4), (3.0, -64, -3, 0), (3.35, -58, 0, 0), (4.0, 0, 0, 0))
    graze.pos("Head", (0, 0, 0, 0), (0.6, 0, -2.6, -0.6), (3.35, 0, -2.6, -0.6), (4.0, 0, 0, 0))
    for leg in LEGS:
        fore, s = leg[0] == "A", 1 if leg[3] == "R" else -1
        graze.rot(leg, (0, 0, 0, 0), (0.6, 17 if fore else 7, 0, 3 * s if fore else 0), (3.4, 17 if fore else 7, 0, 3 * s if fore else 0),
                  (4.0, 0, 0, 0))
        if fore:
            graze.rot(lower(leg), (0, 0, 0, 0), (0.6, -20, 0, 0), (3.4, -20, 0, 0), (4.0, 0, 0, 0))
    graze.rot("Tail", (0, 0, 0, 0), (1.3, 6, 0, 0), (1.55, 14, 0, 24), (1.9, 12, 0, -24), (2.3, 6, 0, 8), (2.7, 6, 0, 0), (4.0, 0, 0, 0))
    graze.rot("TailTip", (0, 0, 0, 0), (1.35, 0, 0, 0), (1.65, 0, 0, 34), (2.0, 0, 0, -34), (2.5, 0, 0, 0), (4.0, 0, 0, 0))

    alert = out["alert"] = Clip(1.4)
    alert.rot("Head", (0, 0, 0, 0), (0.2, 14, 0, 0), (0.6, 12, 0, 4), (1.0, 12, 0, -4), (1.4, 0, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        alert.rot("Ear" + side, (0, 0, 0, 0), (0.15, 0, 22 * s, 24 * s), (1.0, 0, 22 * s, 20 * s), (1.4, 0, 0, 0))
    return out


def buffalo_clips():
    out = shared_clips(legs_folded=8.2, weight=1.15)
    run = out["run"]
    # It charges with its horns first, the head low and steady
    run.rot("Head", *swing(run.length, [(-24, 0, 0), (-18, 0, 0), (-14, 0, 0), (-18, 0, 0)], lambda v: v))
    out["sleep"].rot("Head", (0, -8, 16, 5), (2.3, -5, 16, 5), (4.6, -8, 16, 5))
    out["sleep"].pos("Head", (0, 0, 0.6, 0), (4.6, 0, 0.6, 0))

    # Wide sweeps of the lowered head that push the snow off what grows under it, then a mouthful
    root = out["root"] = Clip(4.4)
    root.rot("Torso", (0, 0, 0, 0), (0.6, -6, 0, 0), (3.8, -6, 0, 0), (4.4, 0, 0, 0))
    root.pos("Torso", (0, 0, 0, 0), (0.6, 0, -1.2, 0), (3.8, 0, -1.2, 0), (4.4, 0, 0, 0))
    root.rot("Head", (0, 0, 0, 0), (0.6, -30, 24, 0), (1.05, -34, -28, -8), (1.5, -32, 28, 8), (1.95, -34, -26, -6), (2.4, -36, 0, 0),
             (2.7, -29, 0, 3), (3.0, -36, 0, 0), (3.3, -29, 0, -3), (3.7, -34, 0, 0), (4.4, 0, 0, 0))
    root.pos("Head", (0, 0, 0, 0), (0.6, 0, -3.4, 0), (3.7, 0, -3.4, 0), (4.4, 0, 0, 0))
    for leg in LEGS:
        fore = leg[0] == "A"
        root.rot(leg, (0, 0, 0, 0), (0.6, 18 if fore else 6, 0, 0), (3.8, 18 if fore else 6, 0, 0), (4.4, 0, 0, 0))
        if fore:
            root.rot(lower(leg), (0, 0, 0, 0), (0.6, -24, 0, 0), (3.8, -24, 0, 0), (4.4, 0, 0, 0))

    # Head down, tail up, one forefoot tearing at the ground
    threat = out["threat"] = Clip(1.2)
    threat.rot("Head", (0, 0, 0, 0), (0.2, -26, 0, 0), (0.5, -30, 6, 6), (0.8, -30, -6, -6), (1.2, -20, 0, 0))
    threat.pos("Head", (0, 0, 0, 0), (0.2, 0, -1.6, 0), (1.0, 0, -1.6, 0), (1.2, 0, 0, 0))
    threat.rot("Torso", (0, 0, 0, 0), (0.2, -5, 0, 0), (1.0, -5, 0, 0), (1.2, 0, 0, 0))
    threat.rot("ArmR", (0, 0, 0, 0), (0.2, 34, 0, 0), (0.38, -26, 0, 0), (0.56, 34, 0, 0), (0.74, -26, 0, 0), (0.92, 26, 0, 0), (1.2, 0, 0, 0))
    threat.rot("ArmLowerR", (0, 0, 0, 0), (0.2, -58, 0, 0), (0.38, -6, 0, 0), (0.56, -58, 0, 0), (0.74, -6, 0, 0), (0.92, -40, 0, 0), (1.2, 0, 0, 0))
    threat.rot("Tail", (0, 0, 0, 0), (0.2, 70, 0, 0), (1.0, 76, 0, 0), (1.2, 40, 0, 0))

    # A hook of the horns: down, then thrown up with the whole hump behind it
    gore = out["gore"] = Clip(0.7)
    gore.rot("Head", (0, -18, 0, 0), (0.18, -42, 0, 0), (0.3, 22, 0, 12), (0.44, 26, 0, 14), (0.7, 0, 0, 0))
    gore.rot("Torso", (0, 0, 0, 0), (0.18, -9, 0, 0), (0.3, 9, 0, 0), (0.45, 6, 0, 0), (0.7, 0, 0, 0))
    gore.pos("Torso", (0, 0, 0, 0), (0.18, 0, -1.4, 1.2), (0.3, 0, 0.8, -2.6), (0.7, 0, 0, 0))
    for leg in LEGS:
        if leg[0] == "A":
            gore.rot(leg, (0, 0, 0, 0), (0.18, 16, 0, 0), (0.3, -14, 0, 0), (0.7, 0, 0, 0))
        else:
            gore.rot(leg, (0, 0, 0, 0), (0.18, 10, 0, 0), (0.3, -20, 0, 0), (0.7, 0, 0, 0))
    gore.event(0.3, "impact")
    return out


if __name__ == "__main__":
    mob.save(cow(), cow_clips())
    mob.save(buffalo(), buffalo_clips())
