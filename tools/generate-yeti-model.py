"""Deterministic generator of the yeti, the frost lands' three-meter brute. Writes:

    OpenGLTest/assets/models/entity/yeti.bbmodel             the model with its embedded skin and clips
    OpenGLTest/assets/textures/entities_emissive/yeti.png    the mask of its glowing eyes

Rig: the humanoid contract (Torso > Head, ArmL, ArmR, and the top-level LegL, LegR) with a joint more in each limb
and a jaw: Head > Jaw, ArmR > ForearmR, LegR > ShinR and their left twins. It stands 49 px to the horn tips on y = 0
and faces -Z. Locators hand_r and hand_l sit in the palms (groups ForearmR, ForearmL), and boulder between them.
Clips: idle, walk, run, melee (both fists overhead, then down: impact), swipe (a wide right-handed sweep: impact),
roar (roar), throw (grab as the hands close on the snow, release as the boulder leaves), hurt, death (thud as it
lands) and spawn. Run from the repo root: python -I tools/generate-yeti-model.py
"""
import importlib.util
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, hash2, grid, pick = mob.kit, mob.ramp, mob.hash2, mob.grid, mob.pick
Clip, swing, planted = mob.Clip, mob.swing, mob.planted
quad, frame = mob.quad, mob.frame

# A gray-blue coat whose lightest tone stays well under white, so full daylight still shows every lock
FUR = ramp("2f3f5a 465c7c 627c9c 829bb8 a5bad0 c9d7e4")
HIDE = ramp("171c2a 262f42 3a465c 53627b")
HORN = ramp("3b3443 5f5562 8a7e82 b8ac9f ddd3bf")
MAW = ramp("3b1522 6e2233 a5424b")
EYE = ramp("1f74b8 55c6f2 cdf5ff")
GLOW = EYE[1:]

THIGH, SHIN = 8.5, 9.5


# ---- painters -------------------------------------------------------------------------------------

def fur(seed=0, roof=None, lift=0):
    """Hanging locks in staggered rows: a lit crown under each gap, a pointed tip over it. roof is the height of a
    slab that overhangs the part, which shades the rows right under it."""
    def paint(t):
        a, b = grid(t)
        lock = a // 4
        if t.ny > 0.7:
            row = (b + hash2(lock, seed, 3) % 5) % 6
            fleck = hash2(lock, (b + hash2(lock, seed, 3) % 5) // 6, seed)
            # Up-facing fur is lit hardest by the sun already: it is painted a step under the sides' crowns, so a
            # slab's top never shows as a white rim over the fur below it
            tone = 4 if row < 3 and fleck % 3 == 0 else 2 if row == 5 and a % 4 else 3
            return pick(FUR, tone + lift)
        if t.ny < -0.7:
            return FUR[1]
        row = (b + hash2(lock, seed, 5) % 9) % 11
        tone = 3
        if row == 10 or row >= 8 and a % 4 == 0:
            tone = 2
        elif row < 2:
            tone = 4
        # The shade under an overhang: one step down and ragged lock by lock, never a ruled dark band
        if roof is not None and roof - 0.6 - hash2(lock, seed, 9) % 3 * 0.5 < t.py <= roof + 0.5:
            tone = min(tone, 2)
        return pick(FUR, tone + lift)
    return paint


def hide(seed=0, crease=4):
    """Bare dark skin: lit from above, with broken creases across it."""
    def paint(t):
        a, b = grid(t)
        if t.ny > 0.7:
            return HIDE[3 if hash2(a // 2, b // 2, seed) % 4 else 2]
        if t.ny < -0.7:
            return HIDE[0]
        if b % crease == 0 and hash2(a // 3, b, seed) % 3:
            return HIDE[1]
        return HIDE[2]
    return paint


def face(t):
    """The bare face: a creased brow, hollow cheeks and a lit bridge down the middle."""
    a, b = grid(t)
    if t.nz > -0.5:
        return hide(3)(t)
    if abs(t.px) < 0.6:
        return HIDE[3]
    if t.py > 41.6 or abs(t.px) > 2.9:
        return HIDE[1]
    return HIDE[2 if (a + b) % 5 else 1]


def horn(t):
    """Ringed horn, darker at the root."""
    a, b = grid(t)
    ring = math.floor((t.py - 43.5) * 1.3)
    tone = min(4, 1 + ring)
    if (math.floor(t.py * 2) + (1 if t.nx > 0 else 0)) % 3 == 0:
        tone -= 1
    if t.nz > 0.5 or t.ny < -0.5:
        tone -= 1
    return pick(HORN, tone)


def claw(t):
    return HORN[4 if t.nz < -0.5 or t.ny > 0.5 else 3 if t.ny > -0.5 else 2]


def eye(t):
    return EYE[2 if t.nz < -0.5 and t.x == t.w // 2 else 1] if t.nz < -0.5 else EYE[0]


def maw(t):
    a, b = grid(t)
    return MAW[2 if t.ny > 0.7 and abs(t.px) < 1.6 and t.pz > -12 else 1 if t.ny > 0.7 else 0]


# ---- the rig --------------------------------------------------------------------------------------

def build():
    rig = kit.Rig("yeti", 384, mob.DENSITY)
    rig.bone("Torso", (0, 18, 0))
    rig.bone("Head", (0, 37, -5), "Torso")
    rig.bone("Jaw", (0, 38.4, -7.5), "Head")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Arm" + side, (13.5 * s, 37.5, -1), "Torso")
        rig.bone("Forearm" + side, (16.2 * s, 24.5, -1), "Arm" + side)
        rig.bone("Leg" + side, (5.4 * s, 18, 0))
        rig.bone("Shin" + side, (5.6 * s, 9.5, -0.3), "Leg" + side)

    # The trunk: slabs of fur, each hanging over the one below
    rig.box("pelvis", "Torso", (-7.5, 14.5, -5), (7.5, 22, 5.5), fur(1, roof=20.5), bottom=0.86)
    rig.box("belly", "Torso", (-9.5, 20.5, -6.8), (9.5, 30, 6.2), fur(2, roof=28.5), bottom=0.9, top=0.94)
    rig.box("chest", "Torso", (-12.5, 28.5, -8.4), (12.5, 39, 6.8), fur(3), bottom=0.84)
    rig.loft("yoke", "Torso", [quad((0, 37, -0.6), 13.6, 7.8), quad((0, 41, -0.2), 11.5, 7.0),
                               quad((0, 44.5, 2.2), 6.5, 5.0)], fur(4, lift=1))
    rig.loft("hump", "Torso", [quad((0, 33, 5.5), 8, 3.4), quad((0, 40, 6.6), 7, 4.2), quad((0, 45.5, 4.8), 4, 3.0)],
             fur(5))
    # Tufts that break the slabs' lower edges, front and back
    for n, (x, drop, z) in enumerate(((-7.5, 4.5, -8.0), (0, 6.5, -8.6), (7.5, 4.5, -8.0), (-5, 5, 6.6), (5, 5, 6.6))):
        rig.plate("chest_tuft%d" % n, "Torso", [(x - 3, 29.5, z), (x + 3, 29.5, z), (x + 0.6, 29.5 - drop - 1, z)],
                  1.1, fur(10 + n, roof=28.6), axis=2)
    for n, (x, z) in enumerate(((-5.5, -6.6), (5.5, -6.6), (0, 6.0))):
        rig.plate("belly_tuft%d" % n, "Torso", [(x - 2.6, 21.5, z), (x + 2.6, 21.5, z), (x - 0.4, 16, z)],
                  1.0, fur(20 + n, roof=20.6), axis=2)

    # The head, low between the shoulders: fur skull, bare face under a heavy brow, small ringed horns
    rig.box("skull", "Head", (-5.2, 36.4, -13), (5.2, 45.4, -3), fur(6, lift=1), top=0.82)
    rig.box("face", "Head", (-3.7, 38.2, -14), (3.7, 43.2, -12.4), face, bottom=0.86)
    rig.box("brow", "Head", (-5.4, 42, -15), (5.4, 44.8, -11.4), fur(7, lift=1), turn=(22.5, 0, 0))
    rig.box("muzzle", "Head", (-2.7, 38.1, -14.9), (2.7, 40.0, -13.2), hide(8, crease=9), top=0.8)
    rig.box("nose", "Head", (-1.2, 39.6, -15.5), (1.2, 41.0, -14.2), hide(8, crease=9), top=0.6)
    rig.box("maw", "Head", (-3.1, 36.9, -13.1), (3.1, 38.5, -7.6), maw)
    mob.box_pair(rig, "eye", "Head", (1.1, 40.9, -14.25), (3.0, 41.9, -13.8), eye)
    mob.box_pair(rig, "cheek", "Head", (4.2, 33.6, -11.5), (7, 41.5, -4.5), fur(9), bottom=0.45)
    mob.loft_pair(rig, "horn", "Head", [
        frame((4.4, 44.2, -8), (1, 0.45, -0.1), (0, 0, 1), 1.6, 1.6),
        frame((7.0, 45.3, -8.5), (0.8, 0.8, -0.3), (0, 0, 1), 1.3, 1.3),
        frame((8.5, 47.2, -9.6), (0.3, 1, -0.5), (0, 0, 1), 0.8, 0.8),
        frame((8.9, 49.0, -10.9), (0.2, 1, -0.6), (0, 0, 1), 0.0, 0.0)], horn, caps=(False, False))
    rig.box("jaw", "Jaw", (-3.9, 35.4, -13.7), (3.9, 38.1, -7), hide(11), bottom=0.8)
    rig.box("tongue", "Jaw", (-2.6, 38.0, -13.0), (2.6, 38.4, -7.6), maw)
    rig.box("beard", "Jaw", (-3.3, 32.4, -12.6), (3.3, 35.8, -8), fur(12, roof=35.6), bottom=0.4)
    mob.box_pair(rig, "tusk", "Jaw", (1.9, 38.0, -14.0), (3.3, 40.5, -12.9), claw, top=0.35)

    # Arms to the shins: a slab of a shoulder, a shaggy bell of a forearm, bare clawed hands
    mob.box_pair(rig, "shoulder", "Arm*", (10.6, 32.5, -6.4), (20.6, 42, 5.2), fur(13, lift=1), top=0.72, bottom=0.88)
    mob.loft_pair(rig, "upper_arm", "Arm*", [quad((16.2, 23.8, -1), 3.2, 3.4), quad((16, 34, -1), 4.0, 4.2)],
                  fur(14, roof=33))
    mob.plate_pair(rig, "elbow_tuft", "Arm*", [(16.4, 28, 2.0), (16.4, 28, 5.2), (16.4, 21.5, 3.0)], 1.2, fur(15))
    mob.loft_pair(rig, "forearm", "Forearm*", [quad((16.3, 11.5, -1), 3.5, 3.7), quad((16.3, 14.5, -1), 4.6, 4.8),
                                                quad((16.2, 25, -1), 3.2, 3.4)], fur(16))
    mob.box_pair(rig, "palm", "Forearm*", (12.9, 6.6, -4.2), (19.6, 12, 2.4), hide(17), bottom=0.9)
    mob.box_pair(rig, "thumb", "Forearm*", (11.5, 6.4, -3.4), (13.4, 10.2, -0.8), hide(18, crease=3), bottom=0.7)
    for n, x in enumerate((13.2, 15.4, 17.6)):
        mob.box_pair(rig, "finger%d" % n, "Forearm*", (x, 3.8, -4.4), (x + 1.9, 7.2, -1.2), hide(19 + n, crease=3),
                     bottom=0.8)
        mob.box_pair(rig, "claw%d" % n, "Forearm*", (x + 0.3, 2.0, -4.9), (x + 1.6, 4.2, -3.0), claw, bottom=0.25)

    # Short bowed legs with shaggy cuffs over broad bare feet
    mob.loft_pair(rig, "thigh", "Leg*", [quad((5.6, 9.2, -0.4), 3.7, 3.9), quad((5.4, 19.5, 0), 4.6, 4.9)],
                  fur(23, roof=16))
    mob.loft_pair(rig, "shin", "Shin*", [quad((5.7, 2.6, 0), 4.7, 4.9), quad((5.6, 10, -0.3), 3.5, 3.7)], fur(24))
    mob.box_pair(rig, "foot", "Shin*", (2.3, 0, -6.6), (9.1, 3, 3.3), hide(25), top=0.86)
    for n, x in enumerate((2.5, 4.8, 7.1)):
        mob.box_pair(rig, "toe%d" % n, "Shin*", (x, 0, -8.6), (x + 1.9, 1.9, -6.4), hide(26 + n, crease=3), top=0.7)

    rig.locator("hand_r", "ForearmR", (16.2, 6.2, -1.6))
    rig.locator("hand_l", "ForearmL", (-16.2, 6.2, -1.6))
    rig.locator("boulder", "Torso", (0, 6.2, -1.6))
    return rig


# ---- clips ----------------------------------------------------------------------------------------

# The stance every clip starts from and returns to: hunched, head up, the arms hanging a little out and bent
TORSO, HEAD = (-8, 0, 0), (7, 0, 0)
ARM_R, ARM_L, FORE = (4, 0, 7), (4, 0, -7), (14, 0, 0)


def stand(clip, *bones, start=True):
    """Keys the stance at both ends of a one-shot for the bones it moves, or only at its end."""
    rest = {"Torso": TORSO, "Head": HEAD, "ArmR": ARM_R, "ArmL": ARM_L, "ForearmR": FORE, "ForearmL": FORE}
    for bone in bones:
        value = rest.get(bone, (0, 0, 0))
        if start:
            clip.rot(bone, (0, *value))
        clip.rot(bone, (clip.length, *value))


def squat(clip, time, drop, slide=0.0):
    """Sinks the hips at a time, both knees going forward over planted feet."""
    hip, knee = planted(THIGH, SHIN, drop, slide)
    clip.pos("Torso", (time, 0, -drop, slide))
    for side in "RL":
        clip.pos("Leg" + side, (time, 0, -drop, slide))
        clip.rot("Leg" + side, (time, hip, 0, 0))
        clip.rot("Shin" + side, (time, knee, 0, 0))


def clips():
    out = {}

    idle = out["idle"] = Clip(3.2, loop=True)
    idle.pos("Torso", (0, 0, 0, 0), (1.6, 0, 0.5, 0), (3.2, 0, 0, 0))
    idle.rot("Torso", (0, *TORSO), (1.6, -10.5, 0, 0), (3.2, *TORSO))
    idle.rot("Head", (0, *HEAD), (0.9, 9, 7, 0), (1.6, 10, 0, 0), (2.4, 8, -7, 0), (3.2, *HEAD))
    idle.rot("Jaw", (0, 0, 0, 0), (1.6, -5, 0, 0), (3.2, 0, 0, 0))
    idle.rot("ArmR", (0, *ARM_R), (1.6, 6, 0, 10), (3.2, *ARM_R))
    idle.rot("ArmL", (0, *ARM_L), (1.6, 6, 0, -10), (3.2, *ARM_L))
    idle.rot("ForearmR", (0, *FORE), (1.9, 19, 0, 0), (3.2, *FORE))
    idle.rot("ForearmL", (0, *FORE), (1.9, 19, 0, 0), (3.2, *FORE))
    for side in "RL":
        idle.rot("Leg" + side, (0, 0, 0, 0), (3.2, 0, 0, 0))
        idle.rot("Shin" + side, (0, 0, 0, 0), (3.2, 0, 0, 0))

    # A heavy stride: the body sinks onto each footfall and rolls over the planted leg
    walk = out["walk"] = Clip(1.3, loop=True)
    stride = [26, 15, 0, -15, -26, -12, 8, 24]
    knee = [-4, 0, 0, -4, -18, -52, -44, -14]
    walk.rot("LegR", *swing(1.3, stride, lambda v: (v, 0, 0)))
    walk.rot("LegL", *swing(1.3, stride, lambda v: (v, 0, 0), 0.5))
    walk.rot("ShinR", *swing(1.3, knee, lambda v: (v, 0, 0)))
    walk.rot("ShinL", *swing(1.3, knee, lambda v: (v, 0, 0), 0.5))
    walk.pos("Torso", *swing(1.3, [-1.4, -0.4, 0.5, -0.2], lambda v: (0, v, 0)))
    walk.rot("Torso", *swing(1.3, [(-12, 7, 3), (-10, 0, 0), (-12, -7, -3), (-10, 0, 0)], lambda v: v))
    walk.rot("Head", *swing(1.3, [(9, -6, -2), (7, 0, 0), (9, 6, 2), (7, 0, 0)], lambda v: v))
    walk.rot("ArmR", *swing(1.3, [-20, -6, 16, 4], lambda v: (v, 0, 8)))
    walk.rot("ArmL", *swing(1.3, [16, 4, -20, -6], lambda v: (v, 0, -8)))
    walk.rot("ForearmR", *swing(1.3, [10, 16, 30, 20], lambda v: (v, 0, 0)))
    walk.rot("ForearmL", *swing(1.3, [30, 20, 10, 16], lambda v: (v, 0, 0)))

    # A loping charge: bent far over, the long arms reaching ahead in turn
    run = out["run"] = Clip(0.72, loop=True)
    stride = [40, 20, -6, -30, -42, -20, 14, 36]
    knee = [-10, -4, -6, -16, -40, -78, -66, -30]
    run.rot("LegR", *swing(0.72, stride, lambda v: (v, 0, 0)))
    run.rot("LegL", *swing(0.72, stride, lambda v: (v, 0, 0), 0.5))
    run.rot("ShinR", *swing(0.72, knee, lambda v: (v, 0, 0)))
    run.rot("ShinL", *swing(0.72, knee, lambda v: (v, 0, 0), 0.5))
    run.pos("Torso", *swing(0.72, [-2.2, 0.2, 1.2, -0.4], lambda v: (0, v, -2)))
    run.rot("Torso", *swing(0.72, [(-34, 9, 3), (-30, 0, 0), (-34, -9, -3), (-30, 0, 0)], lambda v: v))
    run.rot("Head", *swing(0.72, [(26, -7, 0), (24, 0, 0), (26, 7, 0), (24, 0, 0)], lambda v: v))
    run.rot("Jaw", (0, -14, 0, 0), (0.72, -14, 0, 0))
    run.rot("ArmR", *swing(0.72, [-34, 0, 62, 30], lambda v: (v, 0, 10)))
    run.rot("ArmL", *swing(0.72, [62, 30, -34, 0], lambda v: (v, 0, -10)))
    run.rot("ForearmR", *swing(0.72, [30, 20, 8, 26], lambda v: (v, 0, 0)))
    run.rot("ForearmL", *swing(0.72, [8, 26, 30, 20], lambda v: (v, 0, 0)))

    # Both fists hauled up over the horns, held with a shiver, then driven into the ground in front
    melee = out["melee"] = Clip(1.3)
    stand(melee, "Torso", "Head", "ArmR", "ArmL", "ForearmR", "ForearmL", "LegR", "LegL", "ShinR", "ShinL", "Jaw")
    for name in ("Torso", "LegR", "LegL"):
        melee.pos(name, (0, 0, 0, 0), (1.3, 0, 0, 0))
    squat(melee, 0.36, 0.6)
    squat(melee, 0.66, 0.4)
    squat(melee, 0.74, 5.0, 1.5)
    squat(melee, 0.94, 4.6, 1.5)
    melee.rot("Torso", (0.36, 12, 0, 0), (0.46, 14, 0, 1.5), (0.56, 13, 0, -1.5), (0.66, 15, 0, 0), (0.74, -46, 0, 0),
              (0.94, -42, 0, 0))
    melee.rot("Head", (0.36, -6, 0, 0), (0.66, -10, 0, 0), (0.74, 30, 0, 0), (0.94, 26, 0, 0))
    melee.rot("Jaw", (0.36, -20, 0, 0), (0.66, -26, 0, 0), (0.74, -8, 0, 0), (0.94, -4, 0, 0))
    for arm, fore, out_z in (("ArmR", "ForearmR", 1), ("ArmL", "ForearmL", -1)):
        melee.rot(arm, (0.36, 168, 0, -16 * out_z), (0.46, 172, 0, -16 * out_z), (0.56, 168, 0, -16 * out_z),
                  (0.66, 174, 0, -16 * out_z), (0.74, 44, 0, -10 * out_z), (0.94, 40, 0, -8 * out_z))
        melee.rot(fore, (0.36, 34, 0, 0), (0.66, 40, 0, 0), (0.74, 6, 0, 0), (0.94, 8, 0, 0))
    melee.event(0.74, "impact")

    # A wide sweep: the body wound right with the arm flung back, then thrown round across the front
    swipe = out["swipe"] = Clip(1.05)
    stand(swipe, "Torso", "Head", "ArmR", "ArmL", "ForearmR", "ForearmL", "LegR", "LegL", "ShinR", "ShinL")
    for name in ("Torso", "LegR", "LegL"):
        swipe.pos(name, (0, 0, 0, 0), (1.05, 0, 0, 0))
    squat(swipe, 0.3, 2.4)
    squat(swipe, 0.46, 2.6)
    squat(swipe, 0.56, 1.6)
    squat(swipe, 0.76, 1.2)
    swipe.rot("Torso", (0.3, -10, -52, 0), (0.38, -10, -55, 0), (0.46, -10, -53, 0), (0.56, -16, 46, 0),
              (0.76, -14, 58, 0))
    swipe.rot("Head", (0.3, 8, 40, 0), (0.46, 8, 42, 0), (0.56, 12, -30, 0), (0.76, 10, -36, 0))
    swipe.rot("ArmR", (0.3, -30, 0, 78), (0.38, -33, 0, 80), (0.46, -30, 0, 78), (0.56, 78, 0, 24),
              (0.76, 84, 0, -18))
    swipe.rot("ForearmR", (0.3, 40, 0, 0), (0.46, 44, 0, 0), (0.56, 4, 0, 0), (0.76, 16, 0, 0))
    swipe.rot("ArmL", (0.3, 30, 0, -22), (0.46, 32, 0, -22), (0.56, -24, 0, -30), (0.76, -30, 0, -34))
    swipe.rot("ForearmL", (0.3, 44, 0, 0), (0.56, 30, 0, 0), (0.76, 26, 0, 0))
    swipe.event(0.56, "impact")

    # The roar: a crouch, then the chest thrown open, the head back and the jaw wide, shaking
    roar = out["roar"] = Clip(2.0)
    stand(roar, "Torso", "Head", "Jaw", "ArmR", "ArmL", "ForearmR", "ForearmL", "LegR", "LegL", "ShinR", "ShinL")
    for name in ("Torso", "LegR", "LegL"):
        roar.pos(name, (0, 0, 0, 0), (2.0, 0, 0, 0))
    squat(roar, 0.32, 3.2)
    squat(roar, 0.55, 1.0)
    squat(roar, 1.5, 1.2)
    roar.rot("Torso", (0.32, -24, 0, 0), (0.55, 12, 0, 0), (0.8, 13, 3, 0), (1.05, 12, -3, 0), (1.3, 13, 3, 0),
             (1.5, 11, 0, 0))
    roar.rot("Head", (0.32, 22, 0, 0), (0.55, -26, 0, 0), (0.7, -28, 6, 0), (0.85, -27, -6, 0), (1.0, -28, 6, 0),
             (1.15, -27, -6, 0), (1.3, -28, 5, 0), (1.5, -24, 0, 0))
    roar.rot("Jaw", (0.32, 0, 0, 0), (0.55, -40, 0, 0), (0.8, -44, 0, 0), (1.05, -40, 0, 0), (1.3, -44, 0, 0),
             (1.5, -36, 0, 0), (1.75, -4, 0, 0))
    for arm, fore, out_z in (("ArmR", "ForearmR", 1), ("ArmL", "ForearmL", -1)):
        roar.rot(arm, (0.32, 30, 0, 14 * out_z), (0.55, -34, 0, 52 * out_z), (1.0, -38, 0, 56 * out_z),
                 (1.5, -32, 0, 50 * out_z))
        roar.rot(fore, (0.32, 50, 0, 0), (0.55, 36, 0, 0), (1.5, 40, 0, 0))
    roar.event(0.55, "roar", hard=False)

    # The boulder: both hands dug into the snow, the block heaved overhead, then hurled
    throw = out["throw"] = Clip(1.7)
    stand(throw, "Torso", "Head", "ArmR", "ArmL", "ForearmR", "ForearmL", "LegR", "LegL", "ShinR", "ShinL", "Jaw")
    for name in ("Torso", "LegR", "LegL"):
        throw.pos(name, (0, 0, 0, 0), (1.7, 0, 0, 0))
    squat(throw, 0.34, 6.0, 2.0)
    squat(throw, 0.48, 6.2, 2.0)
    squat(throw, 0.86, 0.6)
    squat(throw, 1.0, 0.4)
    squat(throw, 1.1, 3.0, 1.0)
    squat(throw, 1.3, 2.6, 1.0)
    throw.rot("Torso", (0.34, -52, 0, 0), (0.48, -54, 0, 0), (0.86, 14, 0, 0), (1.0, 17, 0, 0), (1.1, -34, 0, 0),
              (1.3, -30, 0, 0))
    throw.rot("Head", (0.34, 30, 0, 0), (0.48, 30, 0, 0), (0.86, -8, 0, 0), (1.0, -10, 0, 0), (1.1, 26, 0, 0),
              (1.3, 22, 0, 0))
    throw.rot("Jaw", (0.86, -8, 0, 0), (1.0, -28, 0, 0), (1.1, -30, 0, 0), (1.3, -10, 0, 0))
    for arm, fore, out_z in (("ArmR", "ForearmR", 1), ("ArmL", "ForearmL", -1)):
        throw.rot(arm, (0.34, 52, 0, -20 * out_z), (0.48, 54, 0, -22 * out_z), (0.86, 166, 0, -22 * out_z),
                  (1.0, 172, 0, -22 * out_z), (1.1, 62, 0, -12 * out_z), (1.3, 50, 0, -6 * out_z))
        throw.rot(fore, (0.34, 10, 0, 0), (0.48, 14, 0, 0), (0.86, 30, 0, 0), (1.0, 34, 0, 0), (1.1, 4, 0, 0),
                  (1.3, 10, 0, 0))
    throw.event(0.48, "grab", hard=False)
    throw.event(1.1, "release")

    hurt = out["hurt"] = Clip(0.4)
    stand(hurt, "Torso", "Head", "Jaw", "ArmR", "ArmL", "ForearmR", "ForearmL")
    hurt.rot("Torso", (0.1, 8, 12, 4), (0.22, 4, 6, 2))
    hurt.rot("Head", (0.1, -16, -14, 0), (0.22, -6, -6, 0))
    hurt.rot("Jaw", (0.1, -24, 0, 0), (0.24, -10, 0, 0))
    hurt.rot("ArmR", (0.1, -14, 0, 26), (0.24, -4, 0, 14))
    hurt.rot("ArmL", (0.1, 20, 0, -18), (0.24, 10, 0, -12))
    hurt.rot("ForearmR", (0.1, 38, 0, 0))
    hurt.rot("ForearmL", (0.1, 34, 0, 0))

    # Death: a stagger back, the knees go, and the whole bulk comes down on its face
    death = out["death"] = Clip(1.5)
    death.rot("Torso", (0, *TORSO), (0.3, 14, 8, 4), (0.6, 2, 4, 0), (1.0, -84, 0, 0), (1.1, -80, 0, 0), (1.5, -84, 0, 0))
    death.pos("Torso", (0, 0, 0, 0), (0.3, 0, 0, 2), (0.6, 0, -6, 1), (1.0, 0, -9.5, -2), (1.5, 0, -9.5, -2))
    death.rot("Head", (0, *HEAD), (0.3, -22, -10, 0), (0.6, 10, 0, 0), (1.0, 34, 18, 0), (1.1, 22, 18, 0), (1.5, 28, 18, 0))
    death.rot("Jaw", (0, 0, 0, 0), (0.3, -30, 0, 0), (1.0, -26, 0, 0), (1.5, -12, 0, 0))
    death.rot("ArmR", (0, *ARM_R), (0.3, -30, 0, 40), (0.6, 20, 0, 30), (1.0, 150, 0, 26), (1.5, 156, 0, 28))
    death.rot("ArmL", (0, *ARM_L), (0.3, -20, 0, -46), (0.6, 30, 0, -24), (1.0, 96, 0, -40), (1.5, 100, 0, -44))
    death.rot("ForearmR", (0, *FORE), (0.6, 50, 0, 0), (1.0, 20, 0, 0), (1.5, 12, 0, 0))
    death.rot("ForearmL", (0, *FORE), (0.6, 60, 0, 0), (1.0, 70, 0, 0), (1.5, 76, 0, 0))
    for side, splay in (("R", 8), ("L", -10)):
        death.pos("Leg" + side, (0, 0, 0, 0), (0.3, 0, 0, 2), (0.6, 0, -6, 1), (1.0, 0, -13, -2), (1.5, 0, -13, -2))
        death.rot("Leg" + side, (0, 0, 0, 0), (0.3, -8, 0, 0), (0.6, 62, 0, 0), (1.0, -84, 0, splay), (1.5, -86, 0, splay))
        death.rot("Shin" + side, (0, 0, 0, 0), (0.3, -6, 0, 0), (0.6, -118, 0, 0), (1.0, -12, 0, 0), (1.5, -4, 0, 0))
    death.event(1.0, "thud")

    # Spawn: up out of a crouch in the drift, then a shake that throws the snow off
    spawn = out["spawn"] = Clip(1.2)
    stand(spawn, "Torso", "Head", "ArmR", "ArmL", "ForearmR", "ForearmL", "LegR", "LegL", "ShinR", "ShinL", start=False)
    for name in ("Torso", "LegR", "LegL"):
        spawn.pos(name, (1.2, 0, 0, 0))
    squat(spawn, 0, 7.0, 2.0)
    squat(spawn, 0.25, 6.6, 2.0)
    squat(spawn, 0.7, 0.4)
    spawn.rot("Torso", (0, -58, 0, 0), (0.25, -54, 0, 0), (0.7, 4, 0, 0), (0.82, -4, 14, 0), (0.94, -6, -14, 0),
              (1.06, -8, 8, 0))
    spawn.rot("Head", (0, 34, 0, 0), (0.25, 30, 0, 0), (0.7, -4, 0, 0), (0.82, 4, -16, 0), (0.94, 6, 16, 0),
              (1.06, 7, -8, 0))
    for arm, fore, out_z in (("ArmR", "ForearmR", 1), ("ArmL", "ForearmL", -1)):
        spawn.rot(arm, (0, 58, 0, -10 * out_z), (0.25, 56, 0, -10 * out_z), (0.7, -10, 0, 22 * out_z),
                  (0.94, 0, 0, 18 * out_z))
        spawn.rot(fore, (0, 20, 0, 0), (0.7, 30, 0, 0))
    return out


if __name__ == "__main__":
    mob.save(build(), clips(), GLOW)
