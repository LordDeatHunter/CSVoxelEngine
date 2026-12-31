"""Deterministic generator of the bears' models. Writes, under OpenGLTest/assets/models/entity:

    brown_bear.bbmodel   the forest's bear: a shoulder hump, a broad dished face, a shaggy coat, long pale claws
    polar_bear.bbmodel   the cold lands': no hump, the rump its highest point, a long neck, a small flat head, longer legs

Both have the humanoid groups of a four-legged animal (ArmR > ArmLowerR and so on), Torso > Head > Jaw, EarR, EarL, and
Torso > Tail. Torso turns about the hips, so a bear that rears up stands on its hind feet. Clips: idle, walk, run, sleep,
forage, warn (it rears up and roars), swipe and slam (event impact), hurt, death (1.6 s, BearConfig.DeathSeconds) and spawn.

Run from the repo root: python -I tools/generate-bear-models.py
"""
import importlib.util
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, hash2, grid, pick = mob.kit, mob.ramp, mob.hash2, mob.grid, mob.pick
Clip, swing, quad = mob.Clip, mob.swing, mob.quad

LEGS = ("ArmR", "ArmL", "LegR", "LegL")
NOSE = ramp("120e14 2a222b 4d424c")
EYE = ramp("0d0a0e 3a2218 f0e4d2")
MOUTH = ramp("431a26 7d3540 b8606a")
TOOTH = ramp("a8977c e6dabd")


def lower(leg):
    return leg[:3] + "Lower" + leg[3]


def lit(t):
    """The step the body's own form gives: the back catches the light, the belly loses it."""
    return 1 if t.ny > 0.55 else -2 if t.ny < -0.55 else 0


def nose(t):
    return NOSE[2 if t.ny > .55 else 0 if t.nz < -.5 and .4 < abs(t.px) < 1.3 and t.py < t.high - .8 else 1]


def eye(glint):
    def paint(t):
        return EYE[2 if t.py > glint and (t.nz < -.5 or abs(t.nx) > .5) and t.x == t.w // 2 else 0]
    return paint


def mouth(t):
    return MOUTH[2 if abs(t.px) < .8 else 1 if t.ny > .5 else 0]


def tooth(t):
    return TOOTH[0 if t.py < t.low + .5 else 1]


def bones(rig, hips, head, jaw, ear, x, fore, hind, shoulder, elbow, knee, tail):
    rig.bone("Torso", hips)
    rig.bone("Head", head, "Torso")
    rig.bone("Jaw", jaw, "Head")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Ear" + side, (ear[0] * s, ear[1], ear[2]), "Head")
        rig.bone("Arm" + side, (x * s, shoulder, fore), "Torso")
        rig.bone("ArmLower" + side, (x * s, elbow, fore), "Arm" + side)
        rig.bone("Leg" + side, (x * s, hips[1], hind), "Torso")
        rig.bone("LegLower" + side, (x * s, knee, hind), "Leg" + side)
    rig.bone("Tail", tail, "Torso")


def paws(rig, x, z, half, paint, claw, reach):
    """A broad flat paw with a toe line and four claws."""
    fore = z < 0
    bone = ("ArmLower*" if fore else "LegLower*")
    mob.box_pair(rig, "paw", bone, (x - half, 0, z - 5), (x + half, 3, z + 3), paint, top=.88)
    for n in range(4):
        cx = x - half + (n + .5) * half / 2
        mob.box_pair(rig, "claw%d" % n, bone, (cx - .4, 0, z - 5 - reach), (cx + .4, 1.3, z - 4.6), claw)


# ==== the brown bear =================================================================================

BROWN = ramp("20131a 35221f 4e3127 6a4531 876044 a9835c cbab80")
TAN = ramp("6a452f 936743 b98d5f d8b485")
HORN = ramp("5a4a40 94816c c9b898")


def shaggy(base):
    """Broad staggered locks, dark at their roots and frosted at the tips; the hump and back paler, the legs nearly black."""
    def paint(t):
        a, b = grid(t)
        column = a // 4
        row, v = divmod(b + hash2(column, 0, 7) % 8, 8)
        tuft = hash2(column, row, 12)
        shade = base + (t.py > 15) - (t.py < 5)
        if t.ny > .6:
            return pick(BROWN, shade + (tuft % 3 == 0) - (tuft % 5 == 1))
        edge = v >= 6 + (a % 4 in (1, 2))
        return pick(BROWN, shade + lit(t) - edge + (v < 2 and tuft % 3 == 0) - (tuft % 6 == 1))
    return paint


def brown_face(t):
    """A dark mask round the eyes, a pale bridge down to the muzzle."""
    x = abs(t.px)
    if t.nz < -.5 and x < 1.6 and t.py < 23:
        return TAN[1 if t.py > 21 else 2]
    if t.nz < -.5 and 1.6 < x < 4.2 and 18.5 < t.py < 21.5:
        return BROWN[2]
    return shaggy(3)(t)


def tan_muzzle(t):
    a, b = grid(t)
    tone = 2 + (t.ny > .55) - (t.py < 15.6) - (t.pz > -24) + (hash2(a // 2, b // 2, 9) % 6 == 0)
    if abs(t.nx) > .5 and 15.4 < t.py < 16:
        return BROWN[1]
    return pick(TAN, tone)


def brown_ear(t):
    if t.nz < -.5 and 3.8 < abs(t.px) < 5.7 and t.py < 26.4:
        return BROWN[1 if t.py < 25 else 2]
    return BROWN[5 if t.ny > .5 else 4 if t.py > 26 else 3]


def claw_of(swatches):
    return lambda t: swatches[2 if t.ny > .5 else 0 if t.ny < -.5 else 1]


def brown():
    rig = kit.Rig("brown_bear", 256, mob.DENSITY)
    bones(rig, hips=(0, 13.5, 10), head=(0, 19.5, -12), jaw=(0, 15, -19), ear=(4.6, 24, -16.4), x=5.2, fore=-7.6, hind=10,
          shoulder=14, elbow=7, knee=6.6, tail=(0, 20, 15.5))
    coat, dark = shaggy(3), shaggy(2)
    rig.box("rump", "Torso", (-7.5, 9, 3), (7.5, 23.5, 16), coat, top=.86)
    rig.box("barrel", "Torso", (-8.5, 7.5, -7), (8.5, 23.5, 7), coat, top=.9)
    rig.box("shoulders", "Torso", (-8.75, 8.5, -13.5), (8.75, 25.5, -2.5), coat, top=.84)
    rig.box("hump", "Torso", (-7, 24.5, -13), (7, 27.5, 0), coat, top=.82)
    rig.box("crest", "Torso", (-5, 27, -11.5), (5, 29.5, -3.5), coat, top=.78)
    rig.box("back", "Torso", (-6, 22, -6), (6, 25, 10), coat, top=.84)
    rig.box("chest", "Torso", (-5.5, 7, -14.5), (5.5, 16, -9), dark, bottom=.75)
    mob.box_pair(rig, "flank", "Torso", (7.4, 6.5, -4), (9, 13, 5), dark, bottom=.6)
    for limb, z, hip in (("Arm", -7.6, 17.5), ("Leg", 10, 17)):
        mob.box_pair(rig, "thigh", limb + "*", (2, 6, z - 4), (8.9, hip, z + 4), dark, bottom=.82)
        mob.box_pair(rig, "shin", limb + "Lower*", (2.6, 1.5, z - 2.9), (8, 8, z + 2.9), dark, bottom=.94)
        paws(rig, 5.2, z, 3.2, shaggy(2), claw_of(HORN), 1.9 if limb == "Arm" else 1)
    rig.box("tail", "Tail", (-1.7, 17.6, 15.4), (1.7, 21, 18), coat, bottom=.7)

    rig.box("neck", "Head", (-6, 12.5, -17.5), (6, 23.5, -10), coat, turn=(-22.5, 0, 0))
    rig.box("skull", "Head", (-5.75, 14.5, -22.5), (5.75, 24, -14), brown_face, top=.86)
    mob.box_pair(rig, "cheek", "Head", (4.6, 13, -20), (7.2, 21, -14), coat, bottom=.7, top=.8)
    rig.box("muzzle", "Head", (-3, 15, -27.5), (3, 19, -22), tan_muzzle, top=.8)
    rig.box("nose", "Head", (-1.6, 17.4, -28.3), (1.6, 19.4, -26.4), nose)
    rig.box("palate", "Head", (-2.3, 14.7, -26.8), (2.3, 15.1, -20), mouth)
    mob.box_pair(rig, "fang", "Head", (1.5, 13.6, -26.8), (2.3, 15.1, -26), tooth, bottom=.5)
    rig.box("jaw", "Jaw", (-2.5, 12.9, -26.2), (2.5, 14.5, -18), tan_muzzle, bottom=.8)
    rig.box("tongue", "Jaw", (-1.5, 14.3, -25), (1.5, 14.8, -19), mouth)
    mob.box_pair(rig, "eye", "Head", (2.3, 19.3, -22.9), (3.8, 20.8, -22), eye(20))
    mob.box_pair(rig, "ear", "Ear*", (2.9, 23, -17.2), (6.5, 27, -15.4), brown_ear, top=.7)
    return rig


# ==== the polar bear =================================================================================

SNOW = ramp("4f5c78 7688a0 9dabb6 c0c4bd d9d3bd ebe3cd")
SKIN = ramp("1b1920 38343f 5e5862")


def sleek(base):
    """A smooth dense coat: long soft strands that run back along the body, cold in the shade and cream in the light."""
    def paint(t):
        a, b = grid(t)
        row = b // 3
        strand, u = divmod(a + hash2(row, 1, 5) % 9, 9)
        fleck = hash2(strand, row, 23)
        shade = max(2, base + lit(t) - (t.py < 6) - (t.py < 1.5))
        return pick(SNOW, shade - (fleck % 7 == 0 and u < 6) + (fleck % 5 == 1 and u > 3) - (u == 8 and b % 3 == 2))
    return paint


def polar_face(t):
    x = abs(t.px)
    if t.nz < -.5 and x < 1:
        return SNOW[5]
    if t.nz < -.5 and 1 < x < 3 and t.py < 23.4:
        return SNOW[3]
    return sleek(4)(t)


def polar_muzzle(t):
    if abs(t.nx) > .5 and 19.6 < t.py < 20.2:
        return SKIN[1]
    return pick(SNOW, 4 + (t.ny > .55) - (t.py < 20.4) - (t.pz < -33.2) * 2)


def polar_ear(t):
    if t.nz < -.5 and 2.6 < abs(t.px) < 4.1 and t.py < 27.4:
        return SNOW[1]
    return SNOW[5 if t.ny > .5 else 3]


def polar():
    rig = kit.Rig("polar_bear", 256, mob.DENSITY)
    bones(rig, hips=(0, 15.5, 11), head=(0, 20.5, -12), jaw=(0, 19.6, -27), ear=(3.4, 26, -23.4), x=4.7, fore=-8.4, hind=11,
          shoulder=15.5, elbow=7.8, knee=7.4, tail=(0, 22.5, 17.5))
    coat = sleek(4)
    # The back climbs from the shoulders to the rump
    rig.box("rump", "Torso", (-7.25, 10.5, 5), (7.25, 26.5, 18), coat, top=.8)
    rig.box("croup", "Torso", (-5.5, 15, 0), (5.5, 26.2, 9), coat, top=.86)
    rig.box("loin", "Torso", (-6.75, 10, -4), (6.75, 25.5, 6), coat, top=.84)
    rig.box("shoulders", "Torso", (-7, 10, -14), (7, 24, -2), coat, top=.8)
    rig.box("chest", "Torso", (-4.5, 9.5, -15.5), (4.5, 19, -11), sleek(3), bottom=.8)
    for limb, z, hip in (("Arm", -8.4, 19), ("Leg", 11, 19.5)):
        mob.box_pair(rig, "thigh", limb + "*", (1.7, 6.8, z - 3.6), (7.7, hip, z + 3.6), coat, bottom=.86)
        mob.box_pair(rig, "shin", limb + "Lower*", (2.1, 1.5, z - 2.7), (7.3, 9, z + 2.7), coat, bottom=1.1)
        paws(rig, 4.7, z, 3.5, coat, claw_of(SKIN), .8)
    rig.box("tail", "Tail", (-1.4, 19.8, 17.4), (1.4, 23, 19.4), coat, bottom=.7)

    # The long neck reaches forward and a little up to a small, narrow head
    rig.loft("neck", "Head", [[[-5.5, 24, -10], [5.5, 24, -10], [5.5, 11.5, -11], [-5.5, 11.5, -11]],
                              [[-4.3, 25, -17.5], [4.3, 25, -17.5], [4.3, 15.5, -18.5], [-4.3, 15.5, -18.5]],
                              [[-3.5, 26, -24], [3.5, 26, -24], [3.5, 18.5, -24.5], [-3.5, 18.5, -24.5]]], coat)
    rig.box("skull", "Head", (-3.9, 19.2, -29), (3.9, 26.3, -21.5), polar_face, top=.84)
    rig.box("muzzle", "Head", (-2.4, 19.8, -34.5), (2.4, 23.4, -28.5), polar_muzzle, top=.78)
    rig.box("nose", "Head", (-1.5, 21.7, -35.3), (1.5, 23.7, -33.5), nose)
    rig.box("palate", "Head", (-1.9, 19.5, -33.8), (1.9, 19.9, -27.5), mouth)
    mob.box_pair(rig, "fang", "Head", (1.1, 18.5, -33.8), (1.8, 19.9, -33.1), tooth, bottom=.5)
    rig.box("jaw", "Jaw", (-2, 17.9, -33.2), (2, 19.3, -26), polar_muzzle, bottom=.8)
    rig.box("tongue", "Jaw", (-1.2, 19.1, -32), (1.2, 19.6, -27), mouth)
    mob.box_pair(rig, "eye", "Head", (1.9, 22.9, -29.4), (3.2, 24.3, -28.5), eye(23.5))
    mob.box_pair(rig, "ear", "Ear*", (2.2, 25.4, -24.2), (4.7, 28, -22.8), polar_ear, top=.66)
    return rig


# ==== clips ==========================================================================================

def rear(clip, degrees, *times, sink=0.0, step=0.0):
    """Stands the bear up on its hind feet at the times given: the body turns about the hips, the hind legs stay upright."""
    for time in times:
        clip.rot("Torso", (time, degrees, 0, 0))
        clip.pos("Torso", (time, 0, -sink, step))
        bend = sink * 7
        for leg in ("LegR", "LegL"):
            clip.rot(leg, (time, -degrees + bend, 0, 0))
            clip.rot(lower(leg), (time, -bend * 2, 0, 0))


def rest(clip, *bones):
    """Keys the stance at both ends of a one-shot."""
    for bone in bones:
        clip.rot(bone, (0, 0, 0, 0), (clip.length, 0, 0, 0))


def tidy(clip):
    """Puts every track in time order (the helpers above key the ends first)."""
    for channels in clip.tracks.values():
        for frames in channels.values():
            frames.sort(key=lambda key: key[0])
    return clip


def clips(belly, girth, reach, quick):
    """belly: how high the body hangs over the ground; girth: half its width; reach: how far the head drops to the ground,
    in degrees; quick: under 1 shortens a stride."""
    out = {}

    idle = out["idle"] = Clip(5.2, loop=True)
    idle.scale("Torso", (0, 1, 1, 1), (2.6, 1.015, 1.015, 1), (5.2, 1, 1, 1))
    idle.rot("Head", (0, 0, 0, 0), (1.0, -4, 11, 0), (2.1, -4, 11, 0), (2.9, 3, -8, 0), (3.5, 6, -10, 3), (4.3, 2, -6, 0), (5.2, 0, 0, 0))
    idle.rot("Jaw", (0, 0, 0, 0), (2.9, 0, 0, 0), (3.4, -7, 0, 0), (4.0, 0, 0, 0), (5.2, 0, 0, 0))
    for side, s, at in (("R", 1, 1.5), ("L", -1, 3.7)):
        idle.rot("Ear" + side, (0, 0, 0, 0), (at, 0, 0, 0), (at + .1, 0, 0, 22 * s), (at + .3, 0, 0, 0), (5.2, 0, 0, 0))

    # Heavy and pigeon-toed: the shoulders roll over each forepaw, the head swings low
    length = 1.15 * quick
    walk = out["walk"] = Clip(length, loop=True)
    stride = [(25, 0), (13, 0), (0, 0), (-13, 0), (-24, -5), (-8, -38), (12, -36), (25, -12)]
    for leg, shift in (("ArmR", 0.0), ("LegR", 0.75), ("ArmL", 0.5), ("LegL", 0.25)):
        s = 1 if leg[3] == "R" else -1
        walk.rot(leg, *swing(length, stride, lambda v: (v[0], 5 * s if leg[0] == "A" else 0, 0), shift))
        walk.rot(lower(leg), *swing(length, stride, lambda v: (v[1], 0, 0), shift))
    walk.pos("Torso", *swing(length, [0, .5, 0, .5], lambda v: (0, v, 0)))
    walk.rot("Torso", *swing(length, [(0, 2, 2.5), (0, 0, 0), (0, -2, -2.5), (0, 0, 0)], lambda v: v))
    walk.rot("Head", *swing(length, [(-6, -5, -2), (-10, 0, 0), (-6, 5, 2), (-10, 0, 0)], lambda v: v))

    # A bounding gallop: the forelegs reach together, then the hind feet swing in under the belly
    length = .62 * quick
    run = out["run"] = Clip(length, loop=True)
    bound = [(46, -20), (22, -4), (-10, 0), (-40, -8), (-30, -56), (12, -72)]
    for leg, shift in (("ArmR", 0.0), ("ArmL", 0.17), ("LegR", 0.5), ("LegL", 0.67)):
        run.rot(leg, *swing(length, bound, lambda v: (v[0], 0, 0), shift))
        run.rot(lower(leg), *swing(length, bound, lambda v: (v[1], 0, 0), shift))
    run.pos("Torso", *swing(length, [0, 1.6, 2.4, 1.0], lambda v: (0, v, 0)))
    run.rot("Torso", *swing(length, [(-6, 0, 0), (0, 0, 0), (8, 0, 0), (2, 0, 0)], lambda v: v))
    run.rot("Head", *swing(length, [(2, 0, 0), (-4, 0, 0), (-12, 0, 0), (-6, 0, 0)], lambda v: v))
    run.rot("Jaw", (0, -10, 0, 0), (length / 2, -16, 0, 0), (length, -10, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        run.rot("Ear" + side, (0, 24, 0, -14 * s), (length, 24, 0, -14 * s))

    # Down on its belly, the chin on its forepaws
    sleep = out["sleep"] = Clip(5.0, loop=True)
    down = belly - .4
    sleep.pos("Torso", (0, 0, -down, 0), (2.5, 0, -down + .25, 0), (5.0, 0, -down, 0))
    sleep.scale("Torso", (0, 1, 1, 1), (2.5, 1.02, 1.03, 1), (5.0, 1, 1, 1))
    sleep.rot("Head", (0, -reach * .42, 9, 5), (2.5, -reach * .42 + 2, 9, 5), (5.0, -reach * .42, 9, 5))
    for leg in LEGS:
        s = 1 if leg[3] == "R" else -1
        upper, under = ((74, 8 * s, 0), 12) if leg[0] == "A" else ((78, 0, 14 * s), -150)
        sleep.rot(leg, (0, *upper), (5.0, *upper))
        sleep.rot(lower(leg), (0, under, 0, 0), (5.0, under, 0, 0))
    sleep.rot("EarR", (0, 0, 0, -10), (3.4, 0, 0, -10), (3.5, 0, 0, 14), (3.7, 0, 0, -10), (5.0, 0, 0, -10))

    # Nosing about: the muzzle to the ground, a paw turning something over
    forage = out["forage"] = Clip(4.6)
    rest(forage, "Torso", "Head", "Jaw", "ArmR", "ArmL", "ArmLowerR", "ArmLowerL")
    forage.rot("Torso", (.6, -6, 0, 0), (4.0, -6, 0, 0))
    forage.rot("Head", (.6, -reach * .8, 0, 0), (1.0, -reach * .86, 14, 0), (1.5, -reach * .8, 16, 4), (2.0, -reach * .88, -6, 0),
               (2.5, -reach * .8, -16, -4), (3.0, -reach * .88, -4, 0), (3.5, -reach * .78, 4, 0), (4.0, -reach * .8, 0, 0))
    forage.rot("Jaw", (3.0, 0, 0, 0), (3.2, -14, 0, 0), (3.4, 0, 0, 0), (3.6, -14, 0, 0), (3.8, 0, 0, 0))
    forage.rot("ArmL", (.6, 14, 0, 0), (4.0, 14, 0, 0))
    forage.rot("ArmLowerL", (.6, -10, 0, 0), (4.0, -10, 0, 0))
    forage.rot("ArmR", (.6, 14, 0, 0), (1.9, 14, 0, 0), (2.1, 46, 0, 0), (2.35, 8, 0, 0), (2.55, 46, 0, 0), (2.8, 8, 0, 0), (3.1, 14, 0, 0), (4.0, 14, 0, 0))
    forage.rot("ArmLowerR", (.6, -10, 0, 0), (1.9, -10, 0, 0), (2.1, -48, 0, 0), (2.35, -4, 0, 0), (2.55, -48, 0, 0), (2.8, -4, 0, 0), (3.1, -10, 0, 0),
                  (4.0, -10, 0, 0))

    # The warning as it turns on somebody: up on its hind legs, forepaws hanging, and one roar shaken out
    warn = out["warn"] = Clip(1.6)
    rest(warn, "Torso", "Head", "Jaw", *LEGS, *map(lower, LEGS))
    warn.pos("Torso", (0, 0, 0, 0), (1.6, 0, 0, 0))
    rear(warn, -5, .1, sink=1)
    rear(warn, 64, .4, .75, 1.1)
    rear(warn, 6, 1.4, sink=1)
    warn.rot("Head", (.1, -8, 0, 0), (.36, -44, 0, 0), (.52, -36, 14, 0), (.74, -34, -14, 0), (.96, -36, 10, 0), (1.12, -46, 0, 0), (1.4, -10, 0, 0))
    warn.rot("Jaw", (.24, 0, 0, 0), (.38, -32, 0, 0), (.7, -36, 0, 0), (.98, -30, 0, 0), (1.15, 0, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        warn.rot("Arm" + side, (.1, 6, 0, 0), (.4, -14, 0, 22 * s), (.75, -8, 0, 26 * s), (1.1, -10, 0, 16 * s), (1.4, 16, 0, 0))
        warn.rot("ArmLower" + side, (.1, -10, 0, 0), (.4, 34, 0, 0), (.75, 38, 0, 0), (1.1, 26, 0, 0), (1.4, -18, 0, 0))

    # The swipe: the weight goes back over the hips, the right paw out wide, then the whole forehand thrown across
    swipe = out["swipe"] = Clip(.95)
    rest(swipe, "Torso", "Head", "Jaw", *LEGS, *map(lower, LEGS))
    swipe.pos("Torso", (0, 0, 0, 0), (.95, 0, 0, 0))
    rear(swipe, 20, .3, .4, sink=1.4, step=2)
    rear(swipe, 6, .5, step=-3)
    rear(swipe, 2, .68, step=-3)
    swipe.rot("Head", (.3, -10, -16, 0), (.4, -10, -18, 0), (.5, -6, 20, 0), (.68, -4, 22, 0))
    swipe.rot("Jaw", (.3, -20, 0, 0), (.5, -30, 0, 0), (.7, -12, 0, 0))
    swipe.rot("ArmR", (.3, 34, 0, 74), (.4, 36, 0, 78), (.5, 84, 0, 4), (.68, 58, 0, -34))
    swipe.rot("ArmLowerR", (.3, 26, 0, 0), (.4, 30, 0, 0), (.5, 4, 0, 0), (.68, -10, 0, 0))
    swipe.rot("ArmL", (.3, -18, 0, 0), (.4, -18, 0, 0), (.5, -8, 0, -6), (.68, -4, 0, -6))
    swipe.event(.5, "impact")

    # The slam: up over its prey, held there, then both forepaws and all its weight into the ground
    slam = out["slam"] = Clip(1.4)
    rest(slam, "Torso", "Head", "Jaw", *LEGS, *map(lower, LEGS))
    slam.pos("Torso", (0, 0, 0, 0), (1.4, 0, 0, 0))
    rear(slam, -6, .1, sink=1.2)
    rear(slam, 62, .42, step=1)
    rear(slam, 66, .72, step=1)
    rear(slam, -7, .86, sink=1.6, step=-3)
    rear(slam, -5, 1.06, sink=1.4, step=-3)
    slam.rot("Head", (.1, -4, 0, 0), (.42, -44, 0, 0), (.72, -48, 0, 0), (.86, -14, 0, 0), (1.06, -10, 0, 0))
    slam.rot("Jaw", (.3, 0, 0, 0), (.5, -28, 0, 0), (.86, -34, 0, 0), (1.1, -6, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        slam.rot("Arm" + side, (.1, 4, 0, 0), (.42, 40, 0, 16 * s), (.72, 58, 0, 20 * s), (.86, 24, 0, 3 * s), (1.06, 20, 0, 3 * s))
        slam.rot("ArmLower" + side, (.1, -8, 0, 0), (.42, 20, 0, 0), (.72, 30, 0, 0), (.86, -14, 0, 0), (1.06, -14, 0, 0))
    slam.event(.86, "impact")

    hurt = out["hurt"] = Clip(.4)
    rest(hurt, "Torso", "Head", "Jaw")
    hurt.rot("Head", (.09, 10, 14, 6))
    hurt.rot("Torso", (.09, 4, 0, -4))
    hurt.rot("Jaw", (.09, -24, 0, 0))

    # It sways up once more, the legs give way and it goes over on its side
    death = out["death"] = Clip(1.6)
    drop = 14.6 - girth
    death.rot("Torso", (0, 0, 0, 0), (.35, 16, 0, -6), (.7, -4, 0, 14), (1.1, 0, 0, 88), (1.2, 0, 0, 84), (1.3, 0, 0, 88), (1.6, 0, 0, 88))
    death.pos("Torso", (0, 0, 0, 0), (.35, 0, 0, 0), (.7, 0, -drop * .6, 0), (1.1, 0, -drop, 0), (1.6, 0, -drop, 0))
    death.rot("Head", (0, 0, 0, 0), (.35, -20, 12, 0), (.7, 14, 0, 0), (1.1, -14, 0, 8), (1.25, -4, 0, 0), (1.6, -10, 0, 4))
    death.rot("Jaw", (0, 0, 0, 0), (.35, -30, 0, 0), (1.1, -20, 0, 0), (1.6, -10, 0, 0))
    for leg in LEGS:
        fore = leg[0] == "A"
        death.rot(leg, (0, 0, 0, 0), (.35, 6 if fore else -16, 0, 0), (.7, 50 if fore else 34, 0, 0), (1.1, 26 if fore else -20, 0, 0), (1.6, 22 if fore else -18, 0, 0))
        death.rot(lower(leg), (0, 0, 0, 0), (.35, -20 if fore else 0, 0, 0), (.7, -96 if fore else -80, 0, 0), (1.1, -16, 0, 0), (1.6, -20, 0, 0))

    spawn = out["spawn"] = Clip(.5)
    spawn.pos("Torso", (0, 0, 2.5, 0), (.3, 0, -.8, 0), (.5, 0, 0, 0))
    spawn.rot("Head", (0, -16, 0, 0), (.3, 6, 0, 0), (.5, 0, 0, 0))
    return {name: tidy(clip) for name, clip in out.items()}


if __name__ == "__main__":
    mob.save(brown(), clips(belly=7.5, girth=8.5, reach=52, quick=1.0),
             lids=dict(lo=(2.3, 19.3, -22.9), hi=(3.8, 20.8, -20.9), colors="1f1210 4e3127 6a4531 876044"))
    mob.save(polar(), clips(belly=10, girth=7.2, reach=58, quick=1.05),
             lids=dict(lo=(1.9, 22.9, -29.4), hi=(3.2, 24.3, -27.4), colors="3a3844 a9b0b2 c0c4bd ebe3cd"))
