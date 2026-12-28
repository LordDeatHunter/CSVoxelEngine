"""Deterministic generator of the panda's model. Writes OpenGLTest/assets/models/entity/panda.bbmodel with its embedded
skin and clips.

It has the humanoid groups of a four-legged animal (ArmR > ArmLowerR and so on), Torso > Head > EarR, EarL, Torso > Tail,
ArmLowerR > Bamboo, the length of culm it eats, and Head > Lids, its closed eyes: a clip keeps either scaled away while it
does not show. Clips: idle, walk (a
waddle), run, graze (it sits down, eats its bamboo and gets up again), alert, sleep, hurt, death and spawn.

Run from the repo root: python tools/generate-panda-model.py
"""
import importlib.util
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, hash2, grid, pick = mob.kit, mob.ramp, mob.hash2, mob.grid, mob.pick
Clip, swing = mob.Clip, mob.swing

WHITE = ramp("8f8a86 b1aaa1 cdc5b8 e2dbcd f1ece0 fbf8f0")
BLACK = ramp("0f0e14 1b1a23 292833 3a3945 4e4d5a 676672")
SKIN = ramp("241a20 43313a 6b4d56")
EYE = ramp("0b0a0f 3a2a22 fff6e6")
CULM = ramp("23572f 45873a 65a445 8fc257 c3dd84")
LEAF = ramp("23572f 357835 529a3b 7fba48 b3d766")
LEGS = ("ArmR", "ArmL", "LegR", "LegL")
HIDDEN = 0.001


def lower(leg):
    return leg[:3] + "Lower" + leg[3]


# ==== the coat =======================================================================================

def fur(t, dark):
    """Short thick fur in broad locks: a lit back, a shaded belly, and the lower edge of each part in shadow."""
    a, b = grid(t)
    column = a // 3
    lock = hash2(column, (b + hash2(column, 0, 5) % 5) // 4, 9) % 8
    shade = (1 if t.ny > .55 else -1 if t.ny < -.25 else 0) - (t.py < t.low + 1) + (lock == 0) - (lock == 1)
    return pick(BLACK if dark else WHITE, (2 if dark else 4) + shade)


def coat(t):
    # The black band runs over the shoulders and down into the arms, its edge ragged like fur
    a, b = grid(t)
    ragged = hash2((a if abs(t.nz) < .5 else b) // 2, 3, 2) % 2 * .5
    edge = -1.5 + ragged - (abs(t.px) < 2) * .5
    return fur(t, t.pz < edge and t.nz < .5)


def limb(t):
    return fur(t, True)


def paw(t):
    # Dark pads under the feet, pale claws at the front
    if t.ny < -.5:
        x, z = abs(t.px) - 4.3, t.pz % 5
        return SKIN[2] if abs(x) < 1.3 and 1.4 < z < 3.6 else BLACK[1]
    if t.nz < -.5 and t.py < 1 and int(abs(t.px) * 2) % 3 == 1:
        return BLACK[5]
    return fur(t, True)


def face(t):
    x, y = abs(t.px), t.py
    if t.nz < -.5:
        # The patches hang down and outward from the eyes
        lean = (y - 14.5) * .45
        if ((x + lean * .5 - 3.4) / 1.7) ** 2 + ((y - 14.9) / 2.3) ** 2 < 1:
            if 2.5 <= x < 3.5 and 15 <= y < 16:
                return EYE[2] if t.px > 0 and x < 3 and y >= 15.5 or t.px < 0 and x >= 3 and y >= 15.5 else EYE[0]
            rim = ((x + lean * .5 - 3.4) / 1.2) ** 2 + ((y - 14.9) / 1.7) ** 2 > 1
            return BLACK[2 if rim else 1]
    return fur(t, False)


def muzzle(t):
    x = abs(t.px)
    if t.nz < -.5:
        if x < .5 and 11.5 < t.py < 13:
            return SKIN[1]
        if 11 < t.py < 11.5 and x < 1.5 or 11.5 < t.py < 12 and 1.5 <= x < 2:
            return SKIN[1]
    return pick(WHITE, 4 + (t.ny > .5) - (t.py < 11) - (abs(t.nx) > .5))


def nose(t):
    return SKIN[2 if t.ny > .5 or t.py > 14 and x_near(t) else 0 if t.nz < -.5 and abs(t.px) > .5 and t.py < 13.5 else 1]


def x_near(t):
    return abs(t.px) < .6


def ear(t):
    inner = t.nz < -.5 and 4 < abs(t.px) < 6 and 19.5 < t.py < 21.5
    return BLACK[1] if inner else fur(t, True)


def stick(t):
    """A length of culm with its joints, cut pale at the ends."""
    if abs(t.nx) > .7:
        return CULM[4]
    if int((t.px + 40) * 2) % 8 == 0:
        return CULM[0]
    return pick(CULM, 2 + (t.ny > .5) - (t.ny < -.5) + (int((t.px + 40) * 2) % 8 == 1))


def blade(t):
    return pick(LEAF, 2 + (t.ny > 0) + (int(t.px * 2) % 3 == 0))


def panda():
    rig = kit.Rig("panda", 256, mob.DENSITY)
    rig.bone("Torso", (0, 11, 2))
    rig.bone("Head", (0, 13, -7.5), "Torso")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Ear" + side, (4.8 * s, 19, -11.2), "Head")
        for part, z, hip in (("Arm", -5.2, 9.5), ("Leg", 6.8, 8.5)):
            rig.bone(part + side, (4.2 * s, hip, z), "Torso")
            rig.bone(part + "Lower" + side, (4.2 * s, 4, z), part + side)
    rig.bone("Tail", (0, 12, 11.5), "Torso")
    rig.bone("Lids", (0, 15.5, -15.5), "Head")
    rig.bone("Bamboo", (4.2, 1, -8), "ArmLowerR")

    rig.box("rump", "Torso", (-6.5, 4.5, -2), (6.5, 17, 10.5), coat)
    rig.box("shoulders", "Torso", (-5.75, 5, -8), (5.75, 16.5, -1), coat)
    rig.box("back", "Torso", (-5, 16.5, -6), (5, 18, 8.5), coat)
    rig.box("belly", "Torso", (-5, 3.5, -.5), (5, 5.5, 9), coat)
    rig.box("seat", "Torso", (-5, 5.5, 9.5), (5, 15.5, 12), coat)
    mob.box_pair(rig, "flank", "Torso", (6, 6.5, .5), (7.25, 15, 8.5), coat)
    rig.box("tail", "Tail", (-1.75, 10, 11), (1.75, 13.5, 13.75), lambda t: fur(t, False))

    for part, z in (("Arm", -5.2), ("Leg", 6.8)):
        mob.box_pair(rig, "thigh", part + "*", (1.8, 3, z - 2.6), (6.9, 10.5 if part == "Arm" else 9.5, z + 2.6), limb)
        mob.box_pair(rig, "shin", part + "Lower*", (2, .75, z - 2.4), (6.6, 4, z + 2.3), limb)
        mob.box_pair(rig, "paw", part + "Lower*", (1.9, 0, z - 3.3), (6.7, 2.25, z + 1.8), paw)

    rig.box("skull", "Head", (-6, 9.75, -15.5), (6, 19.5, -7), face)
    rig.box("crown", "Head", (-4.5, 19.5, -14.5), (4.5, 20.75, -8), face)
    mob.box_pair(rig, "cheek", "Head", (5.5, 10.25, -14.25), (7.25, 15.75, -8), face)
    rig.box("muzzle", "Head", (-3, 10.25, -18), (3, 13.75, -15), muzzle)
    rig.box("nose", "Head", (-1.5, 13, -18.5), (1.5, 14.5, -16.5), nose)
    mob.box_pair(rig, "lid", "Lids", (2.4, 14.9, -15.7), (3.6, 16.1, -15.4), lambda t: BLACK[0 if t.py < 15.5 else 3])
    mob.box_pair(rig, "ear", "Ear*", (3.25, 18.5, -12.25), (6.75, 22, -10.25), ear, turn=(0, 0, -22.5), about=(5, 19, -11.2))

    # Held across the paw, its leafy end past the far side of the mouth
    rig.box("culm", "Bamboo", (-6, .4, -9), (7.5, 1.9, -7.5), stick)
    for n, (x, turn) in enumerate(((-5.5, 22.5), (-4, -22.5), (-7, 0))):
        rig.box("leaf%d" % n, "Bamboo", (x - 4, 1, -8.75 + .4 * n), (x, 1.4, -7.25 + .4 * n), blade, turn=(0, turn, 22.5), about=(x, 1.2, -8.2))
    return rig


# ==== clips ==========================================================================================

def ears(clip, *beats):
    """A quick flick of one ear at each (time, side)."""
    for side, s in (("R", 1), ("L", -1)):
        keys = [(0, 0, 0, 0)]
        for at, which in beats:
            if which == side:
                keys += [(at, 0, 0, 0), (at + .1, 0, 0, 22 * s), (at + .25, 0, 0, -6 * s), (at + .4, 0, 0, 0)]
        clip.rot("Ear" + side, *keys, (clip.length, 0, 0, 0))


# When the eyes blink in the clips long enough for it
BLINKS = {"idle": (.9, 3.9), "graze": (1.6, 3.6, 5.9, 7.7)}


def lids(clip, *blinks, shut=False):
    rest = 1 if shut else HIDDEN
    keys = [(0, rest)]
    for at in blinks:
        keys += [(at, HIDDEN), (at + .04, 1), (at + .14, 1), (at + .18, HIDDEN)]
    clip.scale("Lids", *((time, k, k, k) for time, k in keys + [(clip.length, rest)]))


# Sitting: the rump on the ground, the back upright, the hind legs stretched out in front
SIT = 56


def sit(clip, down, up):
    end = clip.length
    clip.rot("Torso", (0, 0, 0, 0), (down * .5, 20, 0, 0), (down, SIT + 4, 0, 0), (down + .25, SIT, 0, 0), (up, SIT, 0, 0),
             (up + (end - up) * .55, 14, 0, 0), (end, 0, 0, 0))
    clip.pos("Torso", (0, 0, 0, 0), (down * .5, 0, -.2, 1), (down, 0, -.6, 2), (up, 0, -.6, 2), (up + (end - up) * .5, 0, -.2, 1), (end, 0, 0, 0))
    for leg, s in (("LegR", 1), ("LegL", -1)):
        clip.rot(leg, (0, 0, 0, 0), (down * .5, 6, 0, 0), (down, 16, 0, 16 * s), (up, 16, 0, 16 * s), (up + (end - up) * .6, 4, 0, 0), (end, 0, 0, 0))
        clip.rot(lower(leg), (0, 0, 0, 0), (down, 12, 0, 0), (up, 12, 0, 0), (end, 0, 0, 0))


def clips():
    out = {}

    idle = out["idle"] = Clip(5.2, loop=True)
    idle.pos("Torso", (0, 0, 0, 0), (2.6, 0, -.3, 0), (5.2, 0, 0, 0))
    idle.rot("Head", (0, 0, 0, 0), (1.2, 2, 11, 3), (2.4, 2, 11, 3), (3.2, -4, -7, -2), (4.3, -3, -7, -3), (5.2, 0, 0, 0))
    ears(idle, (1.7, "R"), (3.6, "L"))
    idle.rot("Tail", (0, 0, 0, 0), (2.9, 0, 0, 0), (3.05, 0, 14, 0), (3.2, 0, -14, 0), (3.4, 0, 0, 0), (5.2, 0, 0, 0))

    # The waddle: short pigeon-toed steps, the weight rolling from side to side and the head swinging against it
    walk = out["walk"] = Clip(1.15, loop=True)
    stride = [(17, 0), (8, 0), (0, 0), (-9, 0), (-17, -4), (-6, -26), (9, -26), (17, -8)]
    for leg, shift in (("ArmR", 0.0), ("LegL", 0.125), ("ArmL", 0.5), ("LegR", 0.625)):
        inward = 5 if leg[3] == "R" else -5
        walk.rot(leg, *swing(1.15, stride, lambda v, i=inward: (v[0], i, 0), shift))
        walk.rot(lower(leg), *swing(1.15, stride, lambda v: (v[1], 0, 0), shift))
    walk.pos("Torso", *swing(1.15, [(.5, 0), (0, .45), (-.5, 0), (0, .45)], lambda v: (v[0], v[1], 0)))
    walk.rot("Torso", *swing(1.15, [(0, 2.5, 5), (0, 0, 0), (0, -2.5, -5), (0, 0, 0)], lambda v: v))
    walk.rot("Head", *swing(1.15, [(-3, -3, -4), (-6, 0, 0), (-3, 3, 4), (-6, 0, 0)], lambda v: v))
    walk.rot("Tail", *swing(1.15, [(0, 8, 0), (0, -8, 0)], lambda v: v))

    run = out["run"] = Clip(.6, loop=True)
    gather = [(34, -24), (16, -4), (-10, 0), (-32, -6), (-24, -44), (8, -58)]
    for leg, shift in (("ArmR", 0.0), ("ArmL", 0.12), ("LegR", 0.5), ("LegL", 0.62)):
        run.rot(leg, *swing(.6, gather, lambda v: (v[0], 0, 0), shift))
        run.rot(lower(leg), *swing(.6, gather, lambda v: (v[1], 0, 0), shift))
    run.pos("Torso", *swing(.6, [0, 1.2, 1.7, .6], lambda v: (0, v, 0)))
    run.rot("Torso", *swing(.6, [(8, 0, 2), (0, 0, 0), (-8, 0, -2), (0, 0, 0)], lambda v: v))
    run.rot("Head", *swing(.6, [(-8, 0, 0), (2, 0, 0), (8, 0, 0), (0, 0, 0)], lambda v: v))
    run.rot("EarR", (0, 0, 0, 14), (.6, 0, 0, 14))
    run.rot("EarL", (0, 0, 0, -14), (.6, 0, 0, -14))

    # It plumps down, takes up its bamboo and eats: a bite, a while of chewing, the next bite
    graze = out["graze"] = Clip(11.0)
    down, up = .9, 10.0
    sit(graze, down, up)
    bites = [2.0, 4.1, 6.2, 8.2]
    head = [(0, 0, 0, 0), (down * .5, -8, 0, 0), (down, -SIT + 8, 0, 0)]
    arm = [(0, 0, 0, 0), (down, 6, 0, 0), (1.4, 12, 0, 0)]
    fore = [(0, 0, 0, 0), (down, 0, 0, 0), (1.4, 14, 0, 0)]
    for n, at in enumerate(bites):
        side = 5 if n % 2 else -5
        head += [(at, -SIT - 2, 0, 0), (at + .16, -SIT + 8, side, 6), (at + .3, -SIT + 5, side, 0)]
        for chew in range(4):
            head += [(at + .55 + chew * .28, -SIT + 9, side * .6, 0), (at + .69 + chew * .28, -SIT + 6, side * .6, 2)]
        arm += [(at, 38, 0, -14), (at + .16, 36, 0, -12), (at + .7, 20, 0, -8), (at + 1.5, 20, 0, -8)]
        fore += [(at, 44, 0, 0), (at + .16, 42, 0, 0), (at + .7, 32, 0, 0), (at + 1.5, 32, 0, 0)]
    graze.rot("Head", *head, (up, -SIT + 8, 0, 0), (11.0, 0, 0, 0))
    graze.rot("ArmR", *arm, (up, 6, 0, 0), (11.0, 0, 0, 0))
    graze.rot("ArmLowerR", *fore, (up, 0, 0, 0), (11.0, 0, 0, 0))
    # The other paw rests on its belly and lifts now and then to steady the stalk
    graze.rot("ArmL", (0, 0, 0, 0), (down, 6, 0, 0), (1.5, 8, 0, 12), (4.0, 24, 0, 16), (4.7, 24, 0, 16), (5.4, 8, 0, 12), (up, 6, 0, 0), (11.0, 0, 0, 0))
    graze.rot("ArmLowerL", (0, 0, 0, 0), (down, 0, 0, 0), (1.5, 24, 0, 0), (4.0, 38, 0, 0), (5.4, 24, 0, 0), (up, 0, 0, 0), (11.0, 0, 0, 0))
    graze.scale("Bamboo", *((time, k, k, k) for time, k in ((0, HIDDEN), (1.0, HIDDEN), (1.3, 1), (9.5, 1), (9.8, HIDDEN), (11.0, HIDDEN))))
    ears(graze, (3.2, "L"), (5.6, "R"), (7.4, "L"))

    alert = out["alert"] = Clip(1.4)
    alert.rot("Head", (0, 0, 0, 0), (.25, 12, 0, 8), (.7, 10, 0, 8), (1.0, 10, 0, -6), (1.4, 0, 0, 0))
    ears(alert, (.2, "R"), (.6, "L"))

    # Flat on its belly, the chin on the ground and the legs out
    sleep = out["sleep"] = Clip(5.0, loop=True)
    sleep.pos("Torso", (0, 0, -3.4, 0), (2.5, 0, -3.2, 0), (5.0, 0, -3.4, 0))
    sleep.scale("Torso", (0, 1, 1, 1), (2.5, 1.02, 1.025, 1.0), (5.0, 1, 1, 1))
    for leg in LEGS:
        s = 1 if leg[3] == "R" else -1
        ahead, bend = (66, 14) if leg[0] == "A" else (-60, -14)
        sleep.rot(leg, (0, ahead, 0, 18 * s), (5.0, ahead, 0, 18 * s))
        sleep.rot(lower(leg), (0, bend, 0, 0), (5.0, bend, 0, 0))
    sleep.rot("Head", (0, -8, 14, 6), (2.5, -6, 14, 6), (5.0, -8, 14, 6))
    sleep.pos("Head", (0, 0, -4.6, 0), (2.5, 0, -4.7, 0), (5.0, 0, -4.6, 0))
    ears(sleep, (3.4, "R"))

    hurt = out["hurt"] = Clip(.4)
    hurt.rot("Head", (0, 0, 0, 0), (.09, 14, 0, 10), (.4, 0, 0, 0))
    hurt.rot("Torso", (0, 0, 0, 0), (.09, 4, 0, -5), (.4, 0, 0, 0))

    # The legs give, then it rolls over on its side
    death = out["death"] = Clip(1.2)
    death.pos("Torso", (0, 0, 0, 0), (.3, 0, -2.4, 0), (.75, 0, -4.2, 0), (.85, 0, -3.4, 0), (.95, 0, -4.2, 0), (1.2, 0, -4.2, 0))
    death.rot("Torso", (0, 0, 0, 0), (.3, -6, 0, 12), (.75, 0, 0, 90), (1.2, 0, 0, 90))
    death.rot("Head", (0, 0, 0, 0), (.3, 16, 0, 0), (.8, -12, 0, 8), (1.2, -8, 0, 4))
    for leg in LEGS:
        ahead = 24 if leg[0] == "A" else -18
        death.rot(leg, (0, 0, 0, 0), (.3, ahead, 0, 0), (1.2, ahead, 0, 0))
        death.rot(lower(leg), (0, 0, 0, 0), (.3, -30, 0, 0), (.8, -8, 0, 0), (1.2, -8, 0, 0))

    spawn = out["spawn"] = Clip(.5)
    spawn.pos("Torso", (0, 0, 2.5, 0), (.3, 0, -.8, 0), (.5, 0, 0, 0))
    spawn.rot("Head", (0, -14, 0, 0), (.3, 6, 0, 0), (.5, 0, 0, 0))

    for name, clip in out.items():
        if name != "graze":
            clip.scale("Bamboo", (0, HIDDEN, HIDDEN, HIDDEN), (clip.length, HIDDEN, HIDDEN, HIDDEN))
        lids(clip, *BLINKS.get(name, ()), shut=name in ("sleep", "death"))
    return out


if __name__ == "__main__":
    mob.save(panda(), clips())
