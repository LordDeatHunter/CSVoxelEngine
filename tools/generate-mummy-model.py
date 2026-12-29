"""Deterministic generator of the mummy, the desert's man-sized undead. Writes:

    OpenGLTest/assets/models/entity/mummy.bbmodel             the model with its embedded skin and clips
    OpenGLTest/assets/textures/entities_emissive/mummy.png    the mask of the one eye that glows through the wraps

Rig: the humanoid contract (Torso > Head, ArmL, ArmR, and the top-level LegL, LegR) with a joint more in each limb
(ArmR > ForearmR, LegR > ShinR and their left twins), Head > Jaw, and five loose linen strips that hang and sway:
StripHead (under Head), StripBack and StripChest (under Torso), StripArmR (under ForearmR) and StripArmL (under ArmL).
It stands 30 px tall on y = 0 and faces -Z. Locators hand_r and hand_l sit in the palms (ForearmR, ForearmL).
Clips: idle, walk (a shamble that drags the left leg), melee (a raking right claw: impact), lunge (leap as it
throws itself forward, impact as the hands close), spawn (clawing up out of the sand: burst as the head breaks the
surface), rise (lying in a sarcophagus, then sitting up and climbing out: sit, stand), hurt and death (it falls in
on itself into a heap of wraps: dust, settle). Run from the repo root: python -I tools/generate-mummy-model.py
"""
import importlib.util
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit = mob.kit
Clip, swing, planted, quad = mob.Clip, mob.swing, mob.planted, mob.quad

art = mob.load("desert_undead_art")
LINEN, HUSK, EYE, GLOW = art.LINEN, art.HUSK, art.EYE, art.GLOW
wraps, cloth, husk, gold = art.wraps, art.cloth, art.husk, art.gold

THIGH, SHIN = 5.8, 6.2
STRIPS = ("StripHead", "StripBack", "StripChest", "StripArmR", "StripArmL")


# ---- painters -------------------------------------------------------------------------------------

def face(t):
    if t.nz < -0.5:
        if t.y >= t.h - 2 and abs(t.px) < 1.75:
            return LINEN[4 if t.y == t.h - 2 else 2] if t.x % 3 else HUSK[0]
        if abs(t.px) < 0.55 and t.py < 25.7:
            return HUSK[0]
    return HUSK[1 if t.y % 4 else 2]


def teeth(t):
    if t.nz < -0.5 and t.y == 0:
        return LINEN[5 if t.x % 2 else 1]
    return husk(7)(t)


def eye(t):
    if t.nz > -0.5 or t.x == 0 and t.y == t.h - 1:
        return EYE[0]
    return EYE[2 if t.y == 0 or t.x == 1 else 1]


def socket(t):
    return HUSK[0]


# ---- the rig --------------------------------------------------------------------------------------

def strip(rig, bone, top, length, seed, lean=(0, 0)):
    """A hanging strip in two lengths, the lower kinked away, from its bone's pivot."""
    x, y, z = top
    half = length / 2
    rig.box(bone.lower() + "_a", bone, (x - 1.0, y - half, z - 0.4), (x + 1.0, y + 0.3, z + 0.4), cloth(seed))
    rig.box(bone.lower() + "_b", bone, (x - 0.9, y - length, z - 0.4), (x + 0.9, y - half + 0.2, z + 0.4), cloth(seed + 1),
            bottom=0.55, turn=(lean[0], 0, lean[1]), about=(x, y - half, z))


def build():
    rig = kit.Rig("mummy", 192, mob.DENSITY)
    rig.bone("Torso", (0, 12, 0))
    rig.bone("Head", (0, 22.6, 0), "Torso")
    rig.bone("Jaw", (0, 23.9, -0.6), "Head")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Arm" + side, (5.3 * s, 21.2, 0), "Torso")
        rig.bone("Forearm" + side, (5.5 * s, 15.6, 0), "Arm" + side)
        rig.bone("Leg" + side, (2.1 * s, 12, 0))
        rig.bone("Shin" + side, (2.1 * s, 6.2, 0), "Leg" + side)
    rig.bone("StripHead", (2.2, 27.8, 3.3), "Head")
    rig.bone("StripBack", (1.6, 20.6, 2.5), "Torso")
    rig.bone("StripChest", (-1.4, 13.4, -2.3), "Torso")
    rig.bone("StripArmR", (6.9, 13.6, 0.4), "ForearmR")
    rig.bone("StripArmL", (-6.9, 17.4, 0.6), "ArmL")

    # A gaunt trunk: narrow hips and waist under a broad, caved ribcage
    rig.box("hips", "Torso", (-3.5, 11, -2), (3.5, 14.4, 2.1), wraps(1, 1), bottom=0.9)
    rig.loft("waist", "Torso", [quad((0, 14, 0), 2.5, 1.6), quad((0, 17.6, -0.2), 3.0, 1.9)], wraps(2, -1, rot=2))
    rig.loft("ribs", "Torso", [quad((0, 17.3, -0.2), 3.5, 2.2), quad((0, 22.5, 0.3), 4.4, 2.5)], wraps(3, 1, rot=1))
    rig.box("neck", "Torso", (-1.2, 22, -1), (1.2, 23.6, 1.2), husk(4))
    mob.box_pair(rig, "shoulder", "Torso", (3.5, 20.3, -2.1), (7.1, 22.8, 2.1), wraps(5, -1), top=0.8)
    # What is left of the jewelry: half a broad collar, its other end hanging, and a scarab on the breast
    rig.box("collar", "Torso", (0.2, 20.2, -3.0), (4.6, 22.3, -2.2), gold(1), turn=(0, 0, -22.5))
    rig.box("collar_end", "Torso", (-3.2, 18.4, -2.9), (-1.6, 21.6, -2.3), gold(2), turn=(0, 0, 22.5), bottom=0.6)
    rig.box("scarab", "Torso", (-1.38, 17.42, -3.22), (1.38, 19.8, -2.25), gold(3), bottom=0.72)
    rig.box("inlay", "Torso", (-0.83, 17.88, -3.51), (0.83, 19.38, -3.15), art.turquoise)
    rig.box("rib_wrap", "Torso", (-3.5, 16.25, -2.52), (3.5, 17.85, -1.58), wraps(2, -1), turn=(0, 0, -22.5))
    rig.box("sash", "Torso", (-3.7, 12.32, -2.24), (3.7, 13.97, 2.2), wraps(4, -1))

    # A wrapped skull with one exposed socket. The split lower lip follows the original Jaw.
    rig.box("skull", "Head", (-3.45, 23.7, -3.25), (3.45, 29.7, 3.25), wraps(6), top=0.97)
    rig.box("face", "Head", (-2.95, 23.75, -3.48), (2.94, 27.8, -3.12), face)
    rig.box("socket", "Head", (0.16, 25.55, -3.58), (2.9, 27.75, -3.3), socket)
    rig.box("eye", "Head", (0.66, 25.97, -3.74), (2.34, 27.25, -3.45), eye)
    rig.box("blindfold", "Head", (-3.62, 25.35, -3.91), (0.18, 27.65, -3.26), wraps(7, -1),
            turn=(0, 0, 22.5))
    rig.box("brow_wrap", "Head", (-3.62, 27.52, -3.74), (3.62, 29.15, 3.4), wraps(8, 1))
    rig.box("cheek_wrap", "Head", (-3.57, 24.05, -3.65), (-1.62, 25.63, 3.4), wraps(4))
    rig.box("cheekbone", "Head", (1.65, 24.27, -3.65), (3.6, 25.6, 2.8), wraps(5, -1))
    rig.box("knot", "Head", (1.2, 27.2, 3.1), (3.4, 28.8, 4.1), wraps(9))
    rig.box("jaw", "Jaw", (-2.5, 22.23, -3.32), (2.5, 23.97, 0.55), teeth, bottom=0.9)
    rig.box("chin_wrap", "Jaw", (-2.6, 22.12, -3.46), (2.6, 22.95, 0.63), wraps(13))

    # Thin arms: the right still wound and banded in gold, the left forearm bare to the dried skin, cuffed
    mob.loft_pair(rig, "upper_arm", "Arm*", [quad((5.4, 15.4, 0), 1.4, 1.4), quad((5.3, 21.5, 0), 1.7, 1.7)],
                  wraps(10, -1, rot=1))
    mob.box_pair(rig, "elbow_band", "Arm*", (3.75, 15.62, -1.66), (7.05, 17.04, 1.66), wraps(6))
    rig.box("armband", "ArmR", (3.5, 18.0, -1.9), (7.2, 19.3, 1.9), gold(4, gem=True))
    rig.loft("forearm", "ForearmR", [quad((5.6, 9.6, 0), 1.25, 1.25), quad((5.5, 15.8, 0), 1.5, 1.5)], wraps(11, 1, rot=2))
    rig.loft("forearm", "ForearmL", [quad((-5.6, 9.6, 0), 1.0, 1.0), quad((-5.5, 15.8, 0), 1.3, 1.3)], husk(12))
    rig.box("cuff", "ForearmL", (-6.9, 10.4, -1.5), (-4.3, 12.1, 1.5), gold(5))
    mob.box_pair(rig, "hand", "Forearm*", (4.5, 7.4, -1.3), (6.7, 9.8, 1.1), husk(13), bottom=0.85)
    rig.box("wrist_wrap", "ForearmR", (4.08, 9.0, -1.53), (7.1, 10.6, 1.52), wraps(26, -1))
    mob.box_pair(rig, "thumb", "Forearm*", (3.93, 7.28, -1.5), (4.84, 9.04, -0.31), husk(11),
                 turn=(22.5, 0, 0))
    for n, x in enumerate((4.5, 5.3, 6.1)):
        mob.box_pair(rig, "finger%d" % n, "Forearm*", (x, 5.13 + 0.43 * abs(n - 1), -1.43), (x + 0.7, 7.6, -0.5),
                     husk(14 + n), bottom=0.8)

    mob.loft_pair(rig, "thigh", "Leg*", [quad((2.1, 6.0, 0), 1.5, 1.5), quad((2.1, 12.2, 0), 1.9, 1.9)], wraps(17, 1))
    mob.loft_pair(rig, "shin", "Shin*", [quad((2.1, 1.2, 0.1), 1.3, 1.4), quad((2.1, 6.4, 0), 1.5, 1.5)],
                  wraps(18, -1, rot=2))
    mob.box_pair(rig, "foot", "Shin*", (0.8, 0, -3.3), (3.4, 1.6, 1.5), wraps(19, 1), top=0.85)

    mob.box_pair(rig, "ankle", "Shin*", (0.5, 1.65, -1.61), (3.7, 3.12, 1.8), wraps(20))
    rig.box("knee_wrap", "LegL", (-3.93, 6.5, -1.8), (-0.33, 8.01, 1.8), wraps(22, -1))

    strip(rig, "StripHead", (2.2, 27.8, 3.7), 9, 30, lean=(22.5, 0))
    strip(rig, "StripBack", (1.6, 20.6, 2.9), 8, 32, lean=(22.5, 0))
    strip(rig, "StripChest", (-1.4, 13.4, -2.6), 7, 34, lean=(-22.5, 0))
    strip(rig, "StripArmR", (7.2, 13.6, 0.4), 7, 36, lean=(0, 22.5))
    strip(rig, "StripArmL", (-7.2, 17.4, 0.6), 8, 38, lean=(0, -22.5))

    rig.locator("hand_r", "ForearmR", (5.6, 7.6, -0.6))
    rig.locator("hand_l", "ForearmL", (-5.6, 7.6, -0.6))
    return rig


# ---- clips ----------------------------------------------------------------------------------------

# The stance: hunched and crooked, the head lolling, the right arm half raised, the left hanging
REST = {"Torso": (-15, 0, -3), "Head": (-6, 0, 9), "Jaw": (-8, 0, 0), "ArmR": (22, 0, 4), "ForearmR": (26, 0, 0),
        "ArmL": (6, 0, -5), "ForearmL": (10, 0, 0)}
BODY = ("Torso", "Head", "Jaw", "ArmR", "ForearmR", "ArmL", "ForearmL", "LegR", "LegL", "ShinR", "ShinL")


def rest(bone):
    return REST.get(bone, (0, 0, 0))


def stand(clip, bones=BODY + STRIPS, start=True):
    for bone in bones:
        if start:
            clip.rot(bone, (0, *rest(bone)))
        clip.rot(bone, (clip.length, *rest(bone)))


def flutter(clip, times, amount, strips=STRIPS):
    """The strips thrown about at the given times, each a beat behind the last and to its own side."""
    for n, bone in enumerate(strips):
        side = 1 if n % 2 else -1
        for k, time in enumerate(times):
            swing_out = amount * (1 if k % 2 == 0 else -0.6)
            clip.rot(bone, (min(clip.length - 0.01, time + 0.04 * n), swing_out, 0, side * swing_out * 0.6))


def squat(clip, time, drop, slide=0.0):
    hip, knee = planted(THIGH, SHIN, drop, slide)
    clip.pos("Torso", (time, 0, -drop, slide))
    for side in "RL":
        clip.pos("Leg" + side, (time, 0, -drop, slide))
        clip.rot("Leg" + side, (time, hip, 0, 0))
        clip.rot("Shin" + side, (time, knee, 0, 0))


def level(clip, *times):
    for name in ("Torso", "LegR", "LegL"):
        clip.pos(name, *[(time, 0, 0, 0) for time in times])


def clips():
    out = {}

    idle = out["idle"] = Clip(3.6, loop=True)
    idle.rot("Torso", (0, -15, 0, -3), (0.9, -16, 4, -1), (1.8, -17, 0, 2), (2.7, -16, -4, 0), (3.6, -15, 0, -3))
    idle.rot("Head", (0, -6, 0, 9), (1.2, -3, 8, 6), (1.8, -8, 0, 3), (2.5, -4, -10, 10), (3.6, -6, 0, 9))
    idle.rot("Jaw", (0, -8, 0, 0), (1.8, -14, 0, 0), (3.6, -8, 0, 0))
    idle.rot("ArmR", (0, 22, 0, 4), (1.8, 28, 0, 6), (3.6, 22, 0, 4))
    idle.rot("ForearmR", (0, 26, 0, 0), (1.0, 34, 0, 0), (1.3, 26, 0, 0), (1.5, 36, 0, 0), (2.4, 30, 0, 0), (3.6, 26, 0, 0))
    idle.rot("ArmL", (0, 6, 0, -5), (1.8, 2, 0, -3), (3.6, 6, 0, -5))
    idle.rot("ForearmL", (0, 10, 0, 0), (1.8, 6, 0, 0), (3.6, 10, 0, 0))
    for side in "RL":
        idle.rot("Leg" + side, (0, 0, 0, 0), (3.6, 0, 0, 0))
        idle.rot("Shin" + side, (0, 0, 0, 0), (3.6, 0, 0, 0))
    for n, bone in enumerate(STRIPS):
        side = 1 if n % 2 else -1
        idle.rot(bone, *swing(3.6, [(5, 0, 6 * side), (-3, 0, 2 * side), (-7, 0, -6 * side), (2, 0, -1 * side)],
                              lambda v: v, shift=n / 5))

    # The shamble: the right leg steps, the left is dragged up stiff behind it, and the body lurches over each
    walk = out["walk"] = Clip(1.3, loop=True)
    walk.rot("LegR", *swing(1.3, [26, 16, 4, -8, -18, -6, 12, 24], lambda v: (v, 0, 0)))
    walk.rot("ShinR", *swing(1.3, [-4, 0, 0, -4, -14, -46, -40, -14], lambda v: (v, 0, 0)))
    walk.rot("LegL", *swing(1.3, [-22, -24, -14, 0, 8, 10, 2, -10], lambda v: (v, -14, -5)))
    walk.rot("ShinL", *swing(1.3, [-4, -8, -16, -12, -4, 0, 0, -2], lambda v: (v, 0, 0)))
    walk.pos("Torso", *swing(1.3, [-0.2, 0.3, 0.1, -0.5, -1.0, -0.6, 0.2, 0.4], lambda v: (0, v, 0)))
    walk.rot("Torso", *swing(1.3, [(-14, 6, -6), (-12, 2, -3), (-13, -6, 5), (-16, -2, 3)], lambda v: v))
    walk.rot("Head", *swing(1.3, [(-4, -4, 12), (-8, 0, 8), (-3, 6, 4), (-9, 2, 9)], lambda v: v))
    walk.rot("Jaw", *swing(1.3, [-10, -16], lambda v: (v, 0, 0)))
    walk.rot("ArmR", *swing(1.3, [66, 72, 64, 58], lambda v: (v, 0, -4)))
    walk.rot("ForearmR", *swing(1.3, [18, 30, 14, 26], lambda v: (v, 0, 0)))
    walk.rot("ArmL", *swing(1.3, [14, 2, -12, 2], lambda v: (v, 0, -6)))
    walk.rot("ForearmL", *swing(1.3, [18, 8, 4, 12], lambda v: (v, 0, 0)))
    for n, bone in enumerate(STRIPS):
        side = 1 if n % 2 else -1
        walk.rot(bone, *swing(1.3, [(-14, 0, 5 * side), (-22, 0, 0), (-10, 0, -5 * side), (-18, 0, 2 * side)],
                              lambda v: v, shift=n / 5))

    # The claw: the right arm hauled up and back over the shoulder, then raked down across the front
    melee = out["melee"] = Clip(0.95)
    stand(melee)
    level(melee, 0, 0.95)
    squat(melee, 0.28, 0.5)
    squat(melee, 0.4, 0.4)
    squat(melee, 0.48, 1.8, 0.6)
    squat(melee, 0.66, 1.6, 0.6)
    melee.rot("Torso", (0.28, 6, -28, 0), (0.34, 7, -30, 2), (0.4, 6, -28, 0), (0.48, -30, 26, -4), (0.66, -27, 30, -4))
    melee.rot("Head", (0.28, -10, 22, 6), (0.4, -10, 24, 6), (0.48, 16, -16, 4), (0.66, 12, -18, 4))
    melee.rot("Jaw", (0.28, -22, 0, 0), (0.48, -30, 0, 0), (0.66, -16, 0, 0))
    melee.rot("ArmR", (0.28, 158, 0, 30), (0.34, 162, 0, 32), (0.4, 158, 0, 30), (0.48, 46, 0, -22), (0.66, 36, 0, -28))
    melee.rot("ForearmR", (0.28, 46, 0, 0), (0.4, 50, 0, 0), (0.48, 8, 0, 0), (0.66, 14, 0, 0))
    melee.rot("ArmL", (0.28, -16, 0, -14), (0.48, 28, 0, -10), (0.66, 24, 0, -10))
    flutter(melee, (0.3, 0.52, 0.74), 26)
    melee.event(0.48, "impact")

    # The lunge: a coil back onto its heels with both arms drawn in, then the whole body thrown forward to grab
    lunge = out["lunge"] = Clip(1.3)
    stand(lunge)
    level(lunge, 0, 1.3)
    squat(lunge, 0.34, 2.6, -1.0)
    squat(lunge, 0.5, 2.9, -1.2)
    squat(lunge, 0.62, 1.4, 2.6)
    squat(lunge, 0.72, 1.6, 3.0)
    squat(lunge, 0.96, 1.4, 2.6)
    lunge.rot("Torso", (0.34, 4, 0, 0), (0.42, 5, 0, 2), (0.5, 4, 0, -2), (0.62, -40, 0, 0), (0.72, -44, 0, 0),
              (0.96, -40, 0, 0))
    lunge.rot("Head", (0.34, -14, 0, 0), (0.5, -16, 0, 4), (0.62, 30, 0, 0), (0.72, 34, 0, 0), (0.96, 30, 0, 6))
    lunge.rot("Jaw", (0.34, -10, 0, 0), (0.62, -34, 0, 0), (0.72, -36, 0, 0), (0.96, -14, 0, 0))
    for arm, fore, s in (("ArmR", "ForearmR", 1), ("ArmL", "ForearmL", -1)):
        lunge.rot(arm, (0.34, -24, 0, 16 * s), (0.5, -28, 0, 18 * s), (0.62, 118, 0, 8 * s), (0.72, 128, 0, -10 * s),
                  (0.96, 122, 0, -12 * s))
        lunge.rot(fore, (0.34, 84, 0, 0), (0.5, 90, 0, 0), (0.62, 6, 0, 0), (0.72, 22, 0, 0), (0.96, 30, 0, 0))
    flutter(lunge, (0.36, 0.64, 0.84, 1.04), 34)
    lunge.event(0.5, "leap", hard=False)
    lunge.event(0.72, "impact")

    # Out of the sand: a hand first, then the head and shoulders hauled up after it, then the stagger upright
    spawn = out["spawn"] = Clip(1.9)
    stand(spawn, start=False)
    for name in ("Torso", "LegR", "LegL"):
        spawn.pos(name, (0, 0, -30, 0), (0.45, 0, -22, 0), (0.9, 0, -21, 0), (1.35, 0, -6, 0), (1.62, 0, 0.4, 0),
                  (1.9, 0, 0, 0))
    spawn.rot("Torso", (0, -4, 0, 0), (0.45, -16, 8, 0), (0.9, -22, -8, 0), (1.35, -30, 6, 0), (1.62, 2, 0, 4))
    spawn.rot("Head", (0, -20, 0, 0), (0.45, -24, 0, 0), (0.9, 20, 10, 0), (1.35, 24, -8, 0), (1.62, 4, 0, 6))
    spawn.rot("Jaw", (0, -4, 0, 0), (0.9, -30, 0, 0), (1.35, -26, 0, 0))
    spawn.rot("ArmR", (0, 176, 0, 4), (0.2, 172, 0, 10), (0.45, 168, 0, -6), (0.7, 150, 0, 8), (0.9, 108, 0, 10),
              (1.35, 44, 0, 14), (1.62, 14, 0, 10))
    spawn.rot("ForearmR", (0, 6, 0, 0), (0.2, 40, 0, 0), (0.33, 8, 0, 0), (0.45, 44, 0, 0), (0.9, 60, 0, 0),
              (1.35, 30, 0, 0))
    spawn.rot("ArmL", (0, 60, 0, -10), (0.45, 100, 0, -14), (0.9, 150, 0, -18), (1.35, 60, 0, -16), (1.62, 4, 0, -10))
    spawn.rot("ForearmL", (0, 30, 0, 0), (0.9, 50, 0, 0), (1.35, 40, 0, 0))
    flutter(spawn, (1.0, 1.3, 1.56, 1.76), 30)
    spawn.event(0.9, "burst", hard=False)

    # From the sarcophagus: flat on its back with the arms crossed, sitting bolt upright, then climbing to its feet
    rise = out["rise"] = Clip(2.3)
    stand(rise, start=False)
    flat = 9.6
    for name in ("Torso", "LegR", "LegL"):
        rise.pos(name, (0, 0, -flat, 0), (0.5, 0, -flat, 0), (1.15, 0, -flat, 0), (1.8, 0, -0.6, 0), (2.3, 0, 0, 0))
    rise.rot("Torso", (0, 90, 0, 0), (0.5, 90, 0, 0), (0.62, 86, 0, 0), (1.0, -4, 0, 0), (1.15, 4, 0, 0),
             (1.5, -34, 0, 4), (1.8, -18, 0, 0))
    rise.rot("Head", (0, 0, 0, 0), (0.5, 0, 0, 0), (0.62, -20, 0, 0), (1.0, 12, 0, 0), (1.15, 0, 26, 0), (1.5, 20, -10, 6),
             (1.8, 6, 0, 8))
    rise.rot("Jaw", (0, 0, 0, 0), (0.5, 0, 0, 0), (1.0, -26, 0, 0), (1.8, -12, 0, 0))
    for arm, fore, s in (("ArmR", "ForearmR", 1), ("ArmL", "ForearmL", -1)):
        rise.rot(arm, (0, 12, 62 * s, 0), (0.5, 12, 62 * s, 0), (1.0, 62, 0, 4 * s), (1.15, 58, 0, 6 * s),
                 (1.5, 40, 0, 12 * s), (1.8, 20, 0, 6 * s))
        rise.rot(fore, (0, 128, 0, 0), (0.5, 128, 0, 0), (1.0, 24, 0, 0), (1.5, 30, 0, 0), (1.8, 22, 0, 0))
    for side in "RL":
        rise.rot("Leg" + side, (0, 90, 0, 0), (1.15, 90, 0, 0), (1.5, 74, 0, 0), (1.8, 14, 0, 0))
        rise.rot("Shin" + side, (0, 0, 0, 0), (1.15, 0, 0, 0), (1.5, -96, 0, 0), (1.8, -24, 0, 0))
    for bone in STRIPS:
        rise.rot(bone, (0, 0, 0, 0), (0.5, 0, 0, 0))
    flutter(rise, (0.9, 1.2, 1.5, 1.8, 2.05), 28)
    rise.event(0.5, "sit", hard=False)
    rise.event(1.15, "stand", hard=False)

    hurt = out["hurt"] = Clip(0.36)
    stand(hurt, ("Torso", "Head", "Jaw", "ArmR", "ForearmR", "ArmL", "ForearmL") + STRIPS)
    hurt.rot("Torso", (0.08, 8, 12, 4), (0.2, -2, 6, 0))
    hurt.rot("Head", (0.08, 18, -16, -8), (0.2, 4, -6, 4))
    hurt.rot("Jaw", (0.08, -32, 0, 0), (0.22, -14, 0, 0))
    hurt.rot("ArmR", (0.08, -10, 0, 30), (0.22, 10, 0, 12))
    hurt.rot("ArmL", (0.08, -16, 0, -28), (0.22, 0, 0, -10))
    flutter(hurt, (0.1, 0.22), 36)

    # Death: whatever held it up lets go. The head drops, the body sinks into its own wraps and the limbs fold
    # flat on the heap, the loose strips last to settle
    death = out["death"] = Clip(1.5)
    death.rot("Torso", (0, *REST["Torso"]), (0.25, 8, 6, 4), (0.5, -30, -6, -4), (0.9, -76, 8, 0), (1.0, -72, 8, 0),
              (1.5, -78, 8, 0))
    death.pos("Torso", (0, 0, 0, 0), (0.25, 0, 0.6, 0), (0.5, 0, -5, 0), (0.9, 0, -9.4, -1), (1.5, 0, -9.8, -1))
    death.scale("Torso", (0, 1, 1, 1), (0.5, 0.94, 0.94, 0.94), (0.9, 0.74, 0.74, 0.74), (1.5, 0.62, 0.62, 0.62))
    death.rot("Head", (0, *REST["Head"]), (0.25, 26, 0, -10), (0.5, -30, 20, 20), (0.9, -64, 40, 34), (1.5, -70, 46, 40))
    death.pos("Head", (0, 0, 0, 0), (0.5, 0, 0, 0), (0.9, 2.5, -1.5, -2), (1.5, 3, -2, -2.5))
    death.rot("Jaw", (0, -8, 0, 0), (0.25, -40, 0, 0), (1.5, -30, 0, 0))
    death.rot("ArmR", (0, *REST["ArmR"]), (0.25, -30, 0, 50), (0.5, 30, 0, 44), (0.9, 60, 0, 36), (1.5, 66, 0, 40))
    death.rot("ArmL", (0, *REST["ArmL"]), (0.25, -20, 0, -60), (0.5, 20, 0, -40), (0.9, 30, 0, -52), (1.5, 34, 0, -58))
    death.rot("ForearmR", (0, *REST["ForearmR"]), (0.5, 60, 0, 0), (0.9, 30, 0, 0), (1.5, 24, 0, 0))
    death.rot("ForearmL", (0, *REST["ForearmL"]), (0.5, 40, 0, 0), (0.9, 70, 0, 0), (1.5, 76, 0, 0))
    for side, splay in (("R", 1), ("L", -1)):
        death.pos("Leg" + side, (0, 0, 0, 0), (0.25, 0, 0, 0), (0.5, 0, -5, 0), (0.9, 0, -10.2, -1), (1.5, 0, -10.4, -1))
        death.rot("Leg" + side, (0, 0, 0, 0), (0.25, -6, 0, 0), (0.5, 44, 0, 6 * splay), (0.9, 94, 0, 14 * splay),
                  (1.5, 96, 0, 16 * splay))
        death.rot("Shin" + side, (0, 0, 0, 0), (0.5, -84, 0, 0), (0.9, -164, 0, 0), (1.5, -168, 0, 0))
        death.scale("Leg" + side, (0, 1, 1, 1), (0.5, 1, 1, 1), (0.9, 0.86, 0.86, 0.86), (1.5, 0.76, 0.76, 0.76))
    flutter(death, (0.28, 0.56, 0.86, 1.12), 40)
    for bone in STRIPS:
        death.rot(bone, (1.45, -30, 0, 0))
    death.event(0.5, "dust", hard=False)
    death.event(0.9, "settle", hard=False)
    return out


if __name__ == "__main__":
    mob.save(build(), clips(), GLOW)
