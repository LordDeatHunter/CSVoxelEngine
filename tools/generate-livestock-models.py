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
Clip, swing = mob.Clip, mob.swing

HOOF = ramp("1d1518 30262a 473a3c")
HORN = ramp("6b5c4b 938268 b8a785 d8ccad")
EYE = ramp("0e0b10 2a1c1c f1e9dc")
UDDER = ramp("9c5c62 bd7a80 d79a9c e9b8b3")
LEGS = ("ArmR", "ArmL", "LegR", "LegL")


def lower(leg):
    return leg[:3] + "Lower" + leg[3]


def lit(t):
    """The step the body's own form gives: the back catches the light, the belly loses it."""
    return 1 if t.ny > 0.55 else -1 if t.ny < -0.25 else 0


def udder(t):
    a, b = grid(t)
    return pick(UDDER, (1 if t.ny < -0.5 else 2) + (1 if hash2(a // 2, b // 3, 4) % 5 == 0 else 0))


def teat(t):
    return UDDER[1 if t.y == t.h - 1 else 2]


def cloven_hoof(center):
    def paint(t):
        cleft = t.nz < -.5 and center - .25 < abs(t.px) < center + .3
        return HOOF[0 if cleft or t.py < .55 else 1 + (t.py > 1.5)]
    return paint


def horn(t):
    """Growth rings toward the root, a pale tip."""
    a, b = grid(t)
    return pick(HORN, 3 if t.ny > 0.6 else 1 + (abs(b) % 3 != 0))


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

BROWN = ramp("271922 40232a 5b302a 78402d 995939 b77549 d89961")
CREAM = ramp("847064 a18d7b bda995 d7c5a9 e9dbc2 f4ead5")
NOSE = ramp("4b2832 834049 a95c60 c97d77 e99f8b f4c2a3")
COW_EYE = ramp("16121b 372129 684033 fff1d6")


def cow_hair(t, white):
    """Small locks sit inside broad blocks of color. Darken the lower edges and the underside."""
    a, b = grid(t)
    patch = hash2((a + b // 4) // 4, b // 3, 16) % 9
    shade = lit(t) - (t.py < t.low + 1) + (patch == 0) - (patch == 1)
    return pick(CREAM if white else BROWN, 3 + shade)


def cow_coat(t):
    # Map stepped patches in model space so their corners wrap over the spine and around the rump.
    x, y, z = int(t.px), int(t.py), int(t.pz)
    if x < 0:
        z += 2
    shoulder = -9 <= z <= -4 and y >= 15 or -7 <= z <= -2 and 13 <= y <= 19
    saddle = 2 <= z <= 7 and y >= 16 or 5 <= z <= 10 and 14 <= y <= 20
    flank = -1 <= z <= 2 and 12 <= y <= 14
    back = abs(x) < 3 and -6 <= z <= 1 and y >= 21
    rump = z >= 10 and (abs(x) < 3 or y < 15)
    return cow_hair(t, not (shoulder or saddle or flank or back or rump))


def cow_leg(t):
    if t.py > 11:
        return cow_coat(t)
    cuff = 7 + (t.pz > 0) - (t.px < 0) + (int(abs(t.pz)) % 3 == 0)
    return cow_hair(t, t.py < cuff)


def cow_face(t):
    x = abs(t.px)
    blaze = x < (1.5 if t.py > 24 else 1 if t.py > 22 else 1.5)
    return cow_hair(t, blaze and (t.nz < -.5 or t.ny > .5) or t.py < 19)


def cow_muzzle(t):
    x = abs(t.px)
    if t.nz < -.5:
        if 1.5 < x < 2.5 and 19.5 < t.py < 21:
            return NOSE[0]
        if 18 < t.py < 18.5 and x < 2:
            return NOSE[0]
        if 19 < t.py < 19.5 and 1 < x < 2.5:
            return NOSE[4]
    return pick(NOSE, 3 + lit(t) - (t.py < 19) - (t.pz > -20.5) + (x < 1 and t.py > 21))


def cow_eye(t):
    if t.py > 23 and (t.nz < -.5 and 3 < abs(t.px) < 3.5 or abs(t.nx) > .5 and t.pz < -18.7):
        return COW_EYE[3]
    return COW_EYE[1 if t.py < 22 else 0]


def cow_ear(t):
    inner = t.nz < -.5 and 4.8 < abs(t.px) < 7.4 and 21.5 < t.py < 23
    return NOSE[3 if t.py > 22 else 2] if inner else cow_hair(t, False)


def cow():
    rig = kit.Rig("cow", 256, mob.DENSITY)
    bones(rig, torso=(0, 14, 0), head=(0, 18.6, -9.6), ear=(2.5, 23.2, -14.6), x=3.7, fore=-7.6, hind=8.0, hip=10.6, knee=5.4,
          tail=(0, 20.4, 11.4), tip=(0, 13.0, 13.0))
    rig.box("body", "Torso", (-6, 10, -10.5), (6, 22, 11.5), cow_coat)
    rig.box("brisket", "Torso", (-4.5, 10.5, -11.5), (4.5, 19.5, -9), cow_coat)
    for limb, z in (("Arm", -7.6), ("Leg", 8)):
        shin = limb + "Lower*"
        mob.box_pair(rig, "thigh", limb + "*", (1.7, 5.1, z - 2.15), (5.7, 13, z + 2.15), cow_leg)
        mob.box_pair(rig, "shin", shin, (2.1, 1.6, z - 1.6), (5.3, 5.7, z + 1.6), cow_leg)
        mob.box_pair(rig, "hoof", shin, (1.95, 0, z - 2.1), (5.45, 2, z + 1.65), cloven_hoof(3.7))

    rig.box("udder", "Torso", (-2.6, 8, 1.6), (2.6, 10.5, 7.6), udder)
    for z in (3.4, 5.8):
        mob.box_pair(rig, "teat", "Torso", (.7, 6.9, z - .5), (1.7, 8.2, z + .5), teat)

    rig.box("neck", "Head", (-3.25, 15, -14), (3.25, 21.5, -7.5), cow_face, turn=(22.5, 0, 0))
    rig.box("skull", "Head", (-4, 17.6, -19), (4, 25, -12), cow_face)
    rig.box("muzzle", "Head", (-3.5, 17.5, -22.5), (3.5, 21.5, -18.5), cow_muzzle)
    # Wrap the eyes over the two front corners so they read from either direction.
    mob.box_pair(rig, "eye", "Head", (2.5, 21.5, -19.2), (4.2, 23.5, -17.5), cow_eye)
    mob.box_pair(rig, "ear", "Ear*", (3.4, 21.6, -15.8), (7.9, 24.1, -14.3), cow_ear,
                 turn=(0, 0, -22.5), about=(3.4, 23, -15))
    mob.box_pair(rig, "horn base", "Head", (2.45, 24.3, -16.5), (5.45, 26, -14.5), horn)
    mob.box_pair(rig, "horn tip", "Head", (4, 25.9, -16.25), (5.45, 28, -14.75), horn, top=.74)
    rig.box("tail", "Tail", (-.7, 12.7, 11.7), (.7, 21, 13.2), cow_coat)
    rig.box("root", "Tail", (-.8, 19.5, 10.9), (.8, 21.1, 12.8), cow_coat)
    rig.box("switch", "TailTip", (-1.25, 8.5, 11.8), (1.25, 13.1, 14.3), lambda t: cow_hair(t, False))
    return rig


# ==== the buffalo ====================================================================================

HIDE = ramp("342024 50302b 714432 8c573a ab7047 c48a58")
SHAG = ramp("190f19 2b1920 412526 5b3329 744530 925a38 b47b4e d69b62")
MUZZLE = ramp("120f17 2b2128 433439 60494a 896554")
IVORY = ramp("624437 967251 c39d70 e4c28b f8e0ad")


def buffalo_wool(t):
    """Stagger broad locks down the shoulders, with sun-bleached tips on the hump."""
    a, b = grid(t)
    column = a // 5
    row, v = divmod(b + hash2(column, 0, 7) % 7, 9)
    tuft = hash2(column, row, 12)
    shade = 2 + (t.py > 13) + (t.py > 22) + (t.py > 26)
    if t.ny > .6:
        return pick(SHAG, shade + 1 + (tuft % 5 == 0))
    edge = v >= 7 - (a % 5 in (0, 4))
    return pick(SHAG, shade + lit(t) - edge + (tuft % 4 == 0 and v < 4) - (tuft % 7 == 0))


def buffalo_hide(t):
    a, b = grid(t)
    patch = hash2(a // 5, (b + a // 5) // 4, 20) % 13
    return pick(HIDE, 3 + lit(t) + (t.py > 21) - (t.py < 14) + (patch == 0) - (patch < 4))


def buffalo_face(t):
    if t.py > 21 or t.py < 13 or t.pz > -17:
        return buffalo_wool(t)
    return SHAG[1 + (abs(t.px) < 2) + (t.py > 17 and t.pz < -20)]


def buffalo_nose(t):
    x = abs(t.px)
    if t.nz < -.5:
        if 1.5 < x < 3 and 14 < t.py < 15.5:
            return MUZZLE[0]
        if t.py < 13.5 and x < 2.5:
            return MUZZLE[0 if t.py > 13 else 1]
    return pick(MUZZLE, 2 + lit(t) + (t.py > 15.5) - (t.py < 14))


def buffalo_eye(t):
    x = abs(t.px)
    if t.py > 19 and (t.nz < -.5 and x > 5 or abs(t.nx) > .5 and t.pz < -20):
        return EYE[2]
    return IVORY[1] if t.py < 18 and x < 5 and t.nz < -.5 else EYE[0]


def buffalo_horn(t):
    return pick(IVORY, 1 + (abs(t.px) > 6.5) + (t.py > 23) + (t.py > 25) + lit(t))


def buffalo():
    rig = kit.Rig("buffalo", 256, mob.DENSITY)
    bones(rig, torso=(0, 17, 0), head=(0, 19.5, -11.5), ear=(4.4, 19.8, -15.4), x=4.2, fore=-7.4, hind=9.6, hip=11.4, knee=5.6,
          tail=(0, 20.6, 13.6), tip=(0, 13.6, 15.0))

    rig.box("hindquarters", "Torso", (-6.5, 10.5, -1), (6.5, 23, 13.75), buffalo_hide)
    rig.box("mantle", "Torso", (-8, 9.5, -12), (8, 26.5, 2.5), buffalo_wool)
    rig.box("hump", "Torso", (-7, 26, -10.5), (7, 30, 0), buffalo_wool)
    rig.box("brisket", "Torso", (-5.5, 7.5, -13.5), (5.5, 24, -9), buffalo_wool)
    mob.box_pair(rig, "shoulder", "Torso", (6.5, 11, -11), (8.75, 23.5, -3), buffalo_wool)
    mob.box_pair(rig, "fringe", "Torso", (5.5, 13, 2), (7.5, 24, 5), buffalo_wool)
    for limb, z in (("Arm", -7.4), ("Leg", 9.6)):
        width = 2.8 if limb == "Arm" else 2.2
        paint = buffalo_wool if limb == "Arm" else buffalo_hide
        mob.box_pair(rig, "thigh", limb + "*", (4.2 - width, 5.2, z - 2.8), (4.2 + width, 13.5, z + 2.8), paint)
        mob.box_pair(rig, "shin", limb + "Lower*", (2.5, 1.5, z - 1.75), (5.9, 6, z + 1.75), paint)
        mob.box_pair(rig, "hoof", limb + "Lower*", (2.2, 0, z - 2.5), (6.2, 2, z + 1.9), cloven_hoof(4.2))

    rig.box("udder", "Torso", (-2.75, 8.8, 3), (2.75, 11.8, 8.6), udder)
    for z in (4.7, 6.9):
        mob.box_pair(rig, "teat", "Torso", (.8, 7.7, z - .4), (1.6, 9.3, z + .4), teat)

    rig.box("skull", "Head", (-5.5, 12.5, -20.5), (5.5, 23, -10.5), buffalo_face)
    rig.box("forelock", "Head", (-5, 20, -21.5), (5, 25.5, -13), buffalo_wool)
    rig.box("curl", "Head", (-2, 19.5, -22), (1, 24, -21), buffalo_wool)
    rig.box("muzzle", "Head", (-4, 12, -25), (4, 17, -20), buffalo_nose)
    rig.box("beard", "Head", (-3, 8, -21), (3, 13, -16), buffalo_wool)
    rig.box("chin", "Head", (-1.75, 6, -20.5), (1.75, 8.5, -17), buffalo_wool)
    mob.box_pair(rig, "eye", "Head", (3.5, 17.5, -20.65), (5.65, 19.5, -18.5), buffalo_eye)
    mob.box_pair(rig, "ear", "Ear*", (4.5, 18.5, -16.5), (9, 21, -14.5), buffalo_face,
                 turn=(0, 0, -22.5), about=(4.5, 19.8, -15.4))
    mob.box_pair(rig, "horn", "Head", (4.5, 20.5, -19.5), (10.5, 23.5, -16.5), buffalo_horn)
    mob.loft_pair(rig, "hook", "Head", [mob.quad((9.25, 23.4, -18), 1.25, 1.25),
                                         mob.quad((10, 26, -18.5), 1.15, 1.15),
                                         mob.quad((8.75, 29, -19.5), .55, .55)], buffalo_horn)
    rig.box("tail base", "Tail", (-1, 19.5, 13), (1, 21.5, 15.5), buffalo_hide)
    rig.box("tail", "Tail", (-.75, 13.4, 14.25), (.75, 20, 15.75), buffalo_hide)
    rig.box("tassel", "TailTip", (-1.4, 9, 13.6), (1.4, 14, 16.4), buffalo_wool)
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
    mob.save(cow(), cow_clips(),
             lids=dict(lo=(2.5, 21.5, -19.2), hi=(4.2, 23.5, -17.5), colors="2b1514 5b302a 78402d 995939"))
    mob.save(buffalo(), buffalo_clips(),
             lids=dict(lo=(3.5, 17.5, -20.65), hi=(5.65, 19.5, -18.5), colors="160c12 412526 5b3329 7a4630"))
