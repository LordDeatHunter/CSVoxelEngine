"""Deterministic generator of the Lost Garden's room mobs and the seeds they shoot. Writes, under OpenGLTest/assets:

    models/entity/garden_statue.bbmodel     the garden's mossy stone person, with the player's proportions and joints
                                            (the woken_statue mob, and any statue that only stands there)
    models/entity/thornling.bbmodel         a walking seedpod with thorny arms and a tuft of grass for a crown
    models/entity/spitter_bloom.bbmodel     a rooted flower whose head aims and whose petals shut
    models/entity/moss_boar.bbmodel         an overgrown boar with root tusks
    models/entity/drift_spore.bbmodel       a glowing seedling under a fluffy parachute
    textures/entities_emissive/<name>.png   the mask of the swatches that glow, one per model
    textures/items/bloom_seed.png           the barbed seed a spitter bloom spits
    textures/items/drift_seed.png           the lit seed a drift spore shoots (its glow in textures/items_emissive)

Every model faces -Z with its feet on y = 0, 16 units to a block, its skin embedded. The palettes and painters are in
garden_mob_art.py, the rig, clip and output machinery in mob_rig_kit.py and lowpoly_kit.py. Run from the repo root:
    python -I tools/generate-garden-mob-models.py [name ...]
Look at the result with tools/render-model-preview.py.
"""
import importlib.util
import math
import sys
from pathlib import Path

from PIL import Image
import os

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("garden_mob_art", HERE / "garden_mob_art.py")
art = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(art)
mob, kit = art.mob, art.kit
Clip, swing, planted, quad = mob.Clip, mob.swing, mob.planted, mob.quad
STONE, MOSS, LEAF, BARK, HUSK, POD, THORN, PETAL, FLUFF, GLOW, INK = (
    art.STONE, art.MOSS, art.LEAF, art.BARK, art.HUSK, art.POD, art.THORN, art.PETAL, art.FLUFF, art.GLOW, art.INK)
carved, leaf, grass, petal, furry, bark, spike, glow, flat = (
    art.carved, art.leaf, art.grass, art.petal, art.furry, art.bark, art.spike, art.glow, art.flat)
ring, tube, thorn, blade, euler = art.ring, art.tube, art.thorn, art.blade, art.euler
folds, chart, octagon = art.folds, art.chart, mob.octagon


def hold(clip, bones, rest, start=True):
    """Keys the bones at their rest at the end of a clip, and at its start."""
    for bone in bones:
        if start:
            clip.rot(bone, (0, *rest.get(bone, (0, 0, 0))))
        clip.rot(bone, (clip.length, *rest.get(bone, (0, 0, 0))))


def shut(clip, bone, *times):
    """A part hidden by shrinking it to nothing about its pivot."""
    return clip.scale(bone, *[(time, 0.001, 0.001, 0.001) for time in times])


def shown(clip, bone, *times):
    return clip.scale(bone, *[(time, 1, 1, 1) for time in times])


# ---- the garden statue ----------------------------------------------------------------------------

def statue():
    """The player's joints and sizes in stone: Torso > Head > Eyes, Torso > Arm > Forearm, and Leg > Shin."""
    rig = kit.Rig("garden_statue", 192, mob.DENSITY)
    rig.bone("Torso", (0, 12, 0))
    rig.bone("Head", (0, 22, 0), "Torso")
    rig.bone("Eyes", (0, 25.4, -3), "Head")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Arm" + side, (5.6 * s, 21.2, 0), "Torso")
        rig.bone("Forearm" + side, (5.6 * s, 15.2, 0), "Arm" + side)
        rig.bone("Leg" + side, (1.7 * s, 12, 0))
        rig.bone("Shin" + side, (1.7 * s, 6, 0), "Leg" + side)

    # A warden of the garden: a breastplate with a blossom on it over a fluted tunic
    rig.loft("cuirass", "Torso", [octagon((0, 14.2, 0), 3.3, 2.1), octagon((0, 16.4, 0), 3.7, 2.4), octagon((0, 19.4, 0), 4.5, 2.8),
                                  octagon((0, 21.4, 0), 4.3, 2.4), octagon((0, 22.6, 0), 2.7, 1.9)], carved(1))
    rig.box("breast", "Torso", (-2.5, 15.4, -3.3), (2.5, 20.8, -2.2), carved(2, light=0.3, wear=0.7, shape=chart(BLOSSOM, 2.5, 20.8)),
            bottom=0.8)
    rig.loft("tunic", "Torso", [octagon((0, 7.6, 0), 4.7, 3.3), octagon((0, 10.4, 0), 4.2, 2.9), octagon((0, 13.6, 0), 3.4, 2.3)],
             carved(3, shape=folds(1.7)))
    rig.box("tabard", "Torso", (-1.6, 6.9, -3.9), (1.6, 13.4, -2.9), carved(4, light=0.4, wear=0.6, shape=chart(TABARD, 1.6, 13.4)),
            turn=(5, 0, 0), about=(0, 13.4, -2.9))
    rig.loft("belt", "Torso", [octagon((0, 12.9, 0), 3.9, 2.8), octagon((0, 14.5, 0), 3.8, 2.7)],
             carved(5, light=-1.0, shape=lambda t: 1.6 if 13.5 <= t.py < 14 and math.floor(2 * (t.px + t.pz)) % 3 == 0 else 0))
    rig.box("buckle", "Torso", (-1.25, 12.4, -3.8), (1.25, 14.9, -2.6), carved(6, light=0.6, wear=0, shape=chart(BUCKLE, 1.25, 14.9)))
    rig.loft("gorget", "Torso", [octagon((0, 21.2, 0), 3.7, 2.7), octagon((0, 22.9, 0), 2.7, 2.3)], carved(7, 0.3, light=0.4))
    rig.box("moss_shoulder", "Torso", (2.2, 21.9, -1.9), (6.0, 23.3, 1.9), carved(8, 1.0), top=0.7, turn=(0, 0, -10))

    # The head: a bearded face under heavy locks and a carved band, a wreath of living leaves round it
    rig.box("skull", "Head", (-3.25, 22, -3.2), (3.25, 28, 3.0), carved(9, light=0.5, wear=0.5, shape=chart(FACE, 3.25, 28)))
    rig.loft("crown", "Head", [octagon((0, 27.0, 0.1), 3.8, 3.7), octagon((0, 28.6, 0.1), 3.5, 3.4), octagon((0, 29.5, 0.2), 2.0, 2.0)],
             carved(10, 0.45, shape=folds(1.5, 1.0)))
    rig.loft("band", "Head", [octagon((0, 26.5, 0), 3.9, 3.8), octagon((0, 27.5, 0), 3.9, 3.8)],
             carved(11, light=0.5, wear=0.4, shape=lambda t: -1.8 if abs(t.ny) < 0.7 and math.floor(2 * (t.px + t.pz)) % 4 == 0 else 0))
    rig.loft("locks", "Head", [octagon((0, 21.8, 2.5), 2.7, 1.2), octagon((0, 24.0, 2.7), 3.7, 1.5), octagon((0, 27.0, 2.2), 3.7, 1.8)],
             carved(12, 0.35, shape=folds(1.5)))
    for s in (1, -1):
        rig.box("lock", "Head", (min(3.0 * s, 3.9 * s), 22.6, -2.2), (max(3.0 * s, 3.9 * s), 27.0, 1.6), carved(13, shape=folds(1.4)),
                bottom=0.75)
        rig.box("brow", "Head", (min(0.5 * s, 3.0 * s), 25.9, -3.8), (max(0.5 * s, 3.0 * s), 26.7, -3.1), carved(14, light=1.0, wear=0),
                turn=(0, 0, 7 * s))
        rig.box("eye", "Eyes", (min(0.9 * s, 2.1 * s), 24.9, -3.55), (max(0.9 * s, 2.1 * s), 25.6, -3.1), ember)
    rig.loft("nose", "Head", [mob.quad((0, 23.7, -3.5), 0.75, 0.75), mob.quad((0, 24.4, -3.6), 0.7, 0.6), mob.quad((0, 26.2, -3.2), 0.45, 0.4)],
             carved(15, light=0.9, wear=0))
    for s in (1, -1):
        rig.box("mustache", "Head", (min(0.1 * s, 2.3 * s), 23.1, -3.9), (max(0.1 * s, 2.3 * s), 23.9, -3.1), carved(16, light=0.9, wear=0),
                turn=(0, 0, 14 * s), about=(0, 23.5, -3.5))
    rig.loft("beard", "Head", [mob.quad((0, 20.0, -3.6), 0.6, 0.35), mob.quad((0, 21.4, -3.4), 1.7, 0.7), mob.quad((0, 22.6, -3.2), 2.7, 0.55),
                               mob.quad((0, 23.3, -3.1), 2.5, 0.35)], carved(28, light=0.3, wear=0, shape=folds(1.3, 1.1)))
    for n in range(9):
        a = math.tau * (n + 0.5) / 9
        x, z = 3.7 * math.sin(a), -3.6 * math.cos(a)
        blade(rig, "wreath%d" % n, "Head", (x, 27.2, z), (x * 1.28 + 1.1 * math.cos(a), 28.8 + n % 2 * 0.7,
              z * 1.28 + 1.1 * math.sin(a)), 1.8, leaf(n), half=0.2, flat_to=(-x, 1, -z))

    # Two scalloped plates on each shoulder, a bracer, a fist with its fingers cut in
    mob.loft_pair(rig, "arm", "Arm*", [octagon((5.6, 14.8, 0), 1.35, 1.35), octagon((5.6, 18.0, 0), 1.6, 1.6), octagon((5.6, 21.0, 0), 1.5, 1.5)],
                  carved(17, light=-0.5))
    mob.loft_pair(rig, "plate_low", "Arm*", [octagon((6.0, 17.6, 0), 2.35, 2.45), octagon((5.8, 20.2, 0), 1.9, 2.1)],
                  carved(18, shape=scallops))
    mob.loft_pair(rig, "plate_top", "Arm*", [octagon((6.0, 19.4, 0), 2.7, 2.8), octagon((5.7, 21.6, 0), 2.3, 2.4), octagon((5.2, 22.7, 0), 1.2, 1.4)],
                  carved(19, 0.3, light=0.4, shape=scallops))
    mob.loft_pair(rig, "bracer", "Forearm*", [octagon((5.6, 10.9, 0), 1.35, 1.35), octagon((5.6, 14.6, 0), 1.85, 1.85), octagon((5.6, 15.6, 0), 1.5, 1.5)],
                  carved(20, shape=lambda t: -1.7 if 0 <= t.py - 14.2 < 0.5 or 0 <= t.py - 12.0 < 0.5 else 0))
    mob.loft_pair(rig, "cuff", "Forearm*", [octagon((5.6, 10.6, 0), 1.75, 1.75), octagon((5.6, 11.7, 0), 1.75, 1.75)], carved(21, light=0.8))
    mob.box_pair(rig, "fist", "Forearm*", (4.0, 8.0, -1.9), (7.2, 10.9, 1.8), carved(22, light=0.3, wear=0.5, shape=fingers), bottom=0.88)
    mob.box_pair(rig, "thumb", "Forearm*", (3.7, 8.9, -2.4), (4.9, 10.9, -1.0), carved(23, light=0.6, wear=0))

    # Greaves over the shins, a round guard on each knee, heavy boots
    mob.loft_pair(rig, "thigh", "Leg*", [octagon((1.75, 5.6, 0), 1.45, 1.5), octagon((1.75, 9.0, 0), 1.65, 1.75), octagon((1.75, 12, 0), 1.65, 1.75)],
                  carved(24, light=-0.8, shape=folds(1.7, 0.8)))
    mob.loft_pair(rig, "greave", "Shin*", [octagon((1.75, 1.4, 0), 1.35, 1.4), octagon((1.75, 4.4, 0), 1.75, 1.85), octagon((1.75, 6.2, 0), 1.55, 1.6)],
                  carved(25, 0.15, shape=lambda t: 1.4 if t.nz < -0.7 and abs(abs(t.px) - 1.75) < 0.5 else 0))
    mob.box_pair(rig, "knee", "Shin*", (0.7, 4.9, -2.4), (2.8, 7.1, -1.2), carved(26, light=0.7, wear=0, shape=chart(KNEE, 2.8, 7.1)), top=0.75)
    mob.loft_pair(rig, "boot", "Shin*", [quad((1.75, 0, -0.7), 1.7, 2.5), quad((1.75, 1.1, -0.6), 1.7, 2.3), quad((1.75, 2.3, 0.1), 1.45, 1.5)],
                  carved(27, 0.22))

    # Ivy climbs the left leg, crosses the chest and hangs off the right arm
    vine(rig, "ivy_leg", "LegL", [(-3.7, 6.4, -1.4), (-3.7, 9.4, 0.2), (-3.3, 11.8, 1.6)], 20)
    vine(rig, "ivy_chest", "Torso", [(-4.6, 9.6, 1.6), (-4.4, 12.4, -1.6), (-3.3, 14.7, -3.1), (-3.0, 16.6, -3.5), (-3.5, 18.8, -3.4),
                                     (-3.0, 21.4, -3.0), (-2.6, 23.2, -0.6)], 21)
    vine(rig, "ivy_arm", "ArmR", [(8.3, 21.2, 0.6), (8.6, 18.8, -0.9), (7.4, 15.8, 0.9)], 23)
    rig.locator("hand_r", "ForearmR", (5.6, 9.0, -1.0))
    rig.locator("hand_l", "ForearmL", (-5.6, 9.0, -1.0))
    return rig


# Reliefs of the statue, seen from its front (art.chart). The face looks out from under its band; its lids are shut, and
# the lit eyes stand before them once it is awake
FACE = ("2222222222222",
        "2222222222222",
        "2222222222222",
        "3355555555542",
        "2222135311122",
        "2111125211112",
        "3244424244331",
        "4555533455531",
        "4566532455620",
        "3455431345302",
        "3445443444531",
        "2344444444421")
BLOSSOM = ("2222662222",
           "2622662262",
           "2262552622",
           "2225445222",
           "6654774566",
           "6654774566",
           "2225445222",
           "2262552622",
           "2622662262",
           "2222662222",
           "2222222222")
TABARD = ("566663",
          "522223",
          "524623",
          "526423",
          "524623",
          "526423",
          "524623",
          "526423",
          "524623",
          "522223",
          "544443",
          "424242",
          "313131")
BUCKLE = ("56666",
          "61125",
          "61615",
          "52113",
          "55333")
KNEE = ("4664",
        "6765",
        "5653",
        "3531")


def scallops(t):
    """The lower rim of a shoulder plate cut into leaves, each with a midrib."""
    if abs(t.ny) > 0.85 or t.py > t.high - 1:
        return 0
    at = (t.pz if abs(t.nx) > abs(t.nz) else t.px) * mob.DENSITY % 4
    return -2.2 if at < 1 and t.py < t.low + 1.6 else 1.2 if 2 <= at < 3 else 0


def fingers(t):
    """Four fingers cut into the front and the sides of a fist."""
    if t.ny > 0.7:
        return 0
    return -2.4 if t.py < t.high - 1 and math.floor((t.pz if abs(t.nx) > 0.7 else t.px) * mob.DENSITY) % 2 == 0 else 0.5


def ember(t):
    """A small eye: warm at its rim, pale in its middle."""
    return GLOW[2 if t.nz < -0.5 and t.x == t.w // 2 else 1]


def flat_band(ink, edge):
    """A band: its first row a step lighter or darker than the rest, nicked now and then."""
    return lambda t: edge if t.y == 0 or art.hash2(t.x, t.y, 3) % 7 == 0 else ink


def vine(rig, name, bone, path, seed):
    """A stem with a leaf at every joint, turned to alternate sides."""
    tube(rig, name, bone, path, [0.42] * len(path), bark(seed, LEAF[:5]))
    for n, (x, y, z) in enumerate(path):
        out = kit.unit([x if abs(x) > 3 else 0.2, 0.25, z if abs(z) > 1.5 or abs(x) <= 3 else 0.01])
        side = 1 if n % 2 else -1
        blade(rig, "%s_leaf%d" % (name, n), bone, (x, y, z),
              (x + out[0] * 0.9, y - 1.5, z + out[2] * 0.9 + side * 1.5), 1.8, leaf(seed + n), half=0.15,
              flat_to=out)


STATUE_BODY = ("Torso", "Head", "ArmR", "ForearmR", "ArmL", "ForearmL", "LegR", "ShinR", "LegL", "ShinL")
STATUE_REST = {"Torso": (-4, 0, 0), "Head": (2, 0, 0), "ArmR": (6, 0, 6), "ForearmR": (22, 0, 0), "ArmL": (6, 0, -6),
               "ForearmL": (22, 0, 0)}
# Standing on its spot for a hundred years: a hand on its heart, the head bowed
STATUE_POSE = {"Torso": (0, 0, 0), "Head": (-9, 0, 0), "ArmR": (34, 24, 6), "ForearmR": (88, 38, 0), "ArmL": (0, 0, -3),
               "ForearmL": (8, 0, 0)}


def statue_squat(clip, time, drop, slide=0.0):
    hip, knee = planted(6, 6, drop, slide)
    clip.pos("Torso", (time, 0, -drop, slide))
    for side in "RL":
        clip.pos("Leg" + side, (time, 0, -drop, slide))
        clip.rot("Leg" + side, (time, hip, 0, 0))
        clip.rot("Shin" + side, (time, knee, 0, 0))


def statue_level(clip, *times):
    for name in ("Torso", "LegR", "LegL"):
        clip.pos(name, *[(time, 0, 0, 0) for time in times])


def statue_clips():
    out = {}
    asleep = out["sleep"] = Clip(2.0, loop=True)
    for bone in STATUE_BODY:
        asleep.rot(bone, *[(time, *STATUE_POSE.get(bone, (0, 0, 0))) for time in (0, 2.0)])
    shut(asleep, "Eyes", 0, 2.0)

    idle = out["idle"] = Clip(4.0, loop=True)
    idle.rot("Torso", *swing(4.0, [(-4, 0, 0), (-6, 3, 1), (-7, 0, 0), (-5, -3, -1)], lambda v: v))
    idle.rot("Head", *swing(4.0, [(2, 0, 0), (4, -8, 0), (5, 0, 0), (3, 10, 0)], lambda v: v))
    for side, s in (("R", 1), ("L", -1)):
        idle.rot("Arm" + side, *swing(4.0, [(6, 0, 6 * s), (3, 0, 8 * s)], lambda v: v))
        idle.rot("Forearm" + side, *swing(4.0, [22, 28], lambda v: (v, 0, 0)))
        idle.rot("Leg" + side, (0, 0, 0, 0), (4.0, 0, 0, 0))
        idle.rot("Shin" + side, (0, 0, 0, 0), (4.0, 0, 0, 0))

    # A stomp: each foot is lifted high and set down hard, the whole weight tipping over it
    walk = out["walk"] = Clip(1.5, loop=True)
    for side, shift in (("R", 0.0), ("L", 0.5)):
        walk.rot("Leg" + side, *swing(1.5, [18, 6, -4, -14, -18, 10, 34, 30], lambda v: (v, 0, 0), shift))
        walk.rot("Shin" + side, *swing(1.5, [0, 0, 0, -4, -20, -46, -40, -10], lambda v: (v, 0, 0), shift))
    walk.pos("Torso", *swing(1.5, [-0.7, 0.1, 0.4, 0.2], lambda v: (0, v, 0)))
    walk.rot("Torso", *swing(1.5, [(-9, 6, -4), (-6, 3, -5), (-9, -6, 4), (-6, -3, 5)], lambda v: v))
    walk.rot("Head", *swing(1.5, [(5, -5, 3), (3, 0, 3), (5, 5, -3), (3, 0, -3)], lambda v: v))
    walk.rot("ArmR", *swing(1.5, [(-14, 0, 9), (4, 0, 8), (22, 0, 9), (6, 0, 8)], lambda v: v))
    walk.rot("ArmL", *swing(1.5, [(22, 0, -9), (6, 0, -8), (-14, 0, -9), (4, 0, -8)], lambda v: v))
    walk.rot("ForearmR", *swing(1.5, [18, 26, 38, 26], lambda v: (v, 0, 0)))
    walk.rot("ForearmL", *swing(1.5, [38, 26, 18, 26], lambda v: (v, 0, 0)))

    # Coming to life: a shiver in the stone, the eyes catch, the head comes up, and it steps down off its spot
    wake = out["wake"] = Clip(1.6)
    for bone in STATUE_BODY:
        pose = STATUE_POSE.get(bone, (0, 0, 0))
        wake.rot(bone, (0, *pose))
        if not bone.startswith(("Leg", "Shin")):
            wake.rot(bone, *[(0.12 * n, pose[0], pose[1] + (3 if n % 2 else -3), pose[2] + (2 if n % 2 else -2))
                             for n in range(1, 5)])
        wake.rot(bone, (1.6, *STATUE_REST.get(bone, (0, 0, 0))))
    shut(wake, "Eyes", 0, 0.45)
    shown(wake, "Eyes", 0.55, 1.6)
    wake.rot("Head", (0.75, 14, 0, 0), (1.05, 8, 16, 0), (1.3, 4, -10, 0))
    wake.rot("ArmR", (0.8, 40, -10, 30), (1.1, -20, 0, 26))
    wake.rot("ForearmR", (0.8, 60, 0, 0), (1.1, 50, 0, 0))
    wake.rot("ArmL", (0.8, -10, 0, -24), (1.1, 26, 0, -22))
    wake.rot("ForearmL", (1.1, 60, 0, 0))
    wake.rot("LegR", (0.6, 0, 0, 0), (0.85, 46, 0, 0), (1.05, 12, 0, 0))
    wake.rot("ShinR", (0.6, 0, 0, 0), (0.85, -50, 0, 0), (1.05, -12, 0, 0))
    wake.rot("Torso", (0.85, 4, -8, -4), (1.05, -14, 6, 2))
    wake.event(0.5, "crack", hard=False)
    wake.event(1.05, "step")

    # The hook: the right fist drawn far back with the whole trunk, then thrown round across the front
    melee = out["melee"] = Clip(1.5)
    hold(melee, STATUE_BODY, STATUE_REST)
    statue_level(melee, 0, 1.5)
    statue_squat(melee, 0.5, 0.9, 0.5)
    statue_squat(melee, 0.68, 1.0, 0.6)
    statue_squat(melee, 0.82, 1.3, -1.0)
    statue_squat(melee, 1.1, 1.2, -1.0)
    melee.rot("Torso", (0.5, 2, -40, 4), (0.6, 2, -44, 4), (0.68, 2, -42, 4), (0.82, -18, 42, -4), (1.1, -16, 46, -4))
    melee.rot("Head", (0.5, 0, 34, 0), (0.68, 0, 36, 0), (0.82, 6, -26, 0), (1.1, 6, -30, 0))
    melee.rot("ArmR", (0.5, 20, -10, 78), (0.68, 16, -14, 84), (0.82, 84, 30, 10), (1.1, 72, 44, 6))
    melee.rot("ForearmR", (0.5, 74, 0, 0), (0.68, 78, 0, 0), (0.82, 18, 0, 0), (1.1, 26, 0, 0))
    melee.rot("ArmL", (0.5, 44, 0, -14), (0.68, 46, 0, -14), (0.82, -24, 0, -18), (1.1, -20, 0, -16))
    melee.rot("ForearmL", (0.5, 50, 0, 0), (0.82, 34, 0, 0))
    melee.event(0.82, "impact")

    # The slam: both fists up over the head, a long hang, then the floor
    slam = out["slam"] = Clip(1.9)
    hold(slam, STATUE_BODY, STATUE_REST)
    statue_level(slam, 0, 0.55, 0.82, 1.9)
    for side in "RL":
        slam.rot("Leg" + side, (0.55, -4, 0, 0), (0.82, -4, 0, 0))
        slam.rot("Shin" + side, (0.55, 0, 0, 0), (0.82, 0, 0, 0))
    statue_squat(slam, 1.0, 3.4, 0.8)
    statue_squat(slam, 1.35, 3.2, 0.8)
    slam.rot("Torso", (0.55, 14, 0, 0), (0.7, 16, 0, 0), (0.82, 15, 0, 0), (1.0, -52, 0, 0), (1.35, -50, 0, 0))
    slam.rot("Head", (0.55, 8, 0, 0), (0.82, 8, 0, 0), (1.0, 28, 0, 0), (1.35, 26, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        slam.rot("Arm" + side, (0.55, 168, 0, -10 * s), (0.7, 174, 0, -10 * s), (0.82, 172, 0, -10 * s),
                 (1.0, 62, 0, -10 * s), (1.35, 60, 0, -10 * s))
        slam.rot("Forearm" + side, (0.55, 26, 0, 0), (0.82, 30, 0, 0), (1.0, 4, 0, 0), (1.35, 6, 0, 0))
    slam.event(1.0, "impact")

    hurt = out["hurt"] = Clip(0.4)
    hold(hurt, ("Torso", "Head", "ArmR", "ArmL"), {})
    hurt.rot("Torso", (0.1, 5, 7, 2), (0.24, -1, -3, 0))
    hurt.rot("Head", (0.1, 8, -10, 4), (0.24, -2, 4, 0))
    hurt.rot("ArmR", (0.1, -8, 0, 8))
    hurt.rot("ArmL", (0.1, -8, 0, -8))

    # Rubble: the light goes, the knees give, the trunk drops between them and every piece rolls its own way
    death = out["death"] = Clip(1.3)
    for bone in STATUE_BODY:
        death.rot(bone, (0, *STATUE_REST.get(bone, (0, 0, 0))))
        death.pos(bone, (0, 0, 0, 0))
    shown(death, "Eyes", 0, 0.1)
    shut(death, "Eyes", 0.25, 1.3)
    death.rot("Torso", (0.25, 4, 0, 6), (0.65, -24, 10, 10), (0.8, -78, 14, 4), (1.3, -80, 14, 4))
    death.pos("Torso", (0.25, 0, 0, 0), (0.65, 0, -7.0, 0), (0.8, 0.6, -8.8, 3), (1.3, 0.6, -9.0, 3))
    death.rot("Head", (0.3, 16, 0, -10), (0.65, 20, 30, 30), (0.95, -20, 60, 70), (1.3, -24, 70, 84))
    death.pos("Head", (0.3, 0, 0, 0), (0.65, 1.5, 0, 0), (0.95, 5.0, 2.0, 1.6), (1.3, 6.0, 2.4, 1.2))
    for side, s in (("R", 1), ("L", -1)):
        death.rot("Arm" + side, (0.3, 10, 0, 18 * s), (0.65, 40, 0, 50 * s), (0.9, 6, 30 * s, 78 * s), (1.3, 4, 34 * s, 82 * s))
        death.pos("Arm" + side, (0.3, 0, 0, 0), (0.65, 2.0 * s, 1.0, 0), (0.9, 2.4 * s, 0.5, 0.6), (1.3, 2.8 * s, 0.5, 0.4))
        death.rot("Forearm" + side, (0.65, 10, 0, 0), (0.95, 14, 20 * s, 0), (1.3, 14, 24 * s, 0))
        death.rot("Leg" + side, (0.25, 0, 0, 0), (0.65, 60, 0, 10 * s), (0.85, 88, 0, 26 * s), (1.3, 90, 0, 28 * s))
        death.pos("Leg" + side, (0.25, 0, 0, 0), (0.65, 0.8 * s, -7, 1), (0.85, 2 * s, -10.0, 4), (1.3, 2 * s, -10.2, 4))
        death.rot("Shin" + side, (0.65, -110, 0, 0), (0.85, -14, 0, 20 * s), (1.3, -6, 0, 22 * s))
    death.event(0.3, "crack", hard=False)
    death.event(0.8, "settle", hard=False)
    spawn = out["spawn"] = Clip(0.35)
    hold(spawn, ("Torso",), STATUE_REST)
    return out


# ---- the thornling --------------------------------------------------------------------------------

def thornling():
    """A pod on two root feet: Torso > Crown (the grass tuft it hides under), ArmR, ArmL; LegR, LegL."""
    rig = kit.Rig("thornling", 128, mob.DENSITY)
    rig.bone("Torso", (0, 3, 0))
    rig.bone("Crown", (0, 9.6, 0), "Torso")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Arm" + side, (3.1 * s, 6.4, 0), "Torso")
        rig.bone("Leg" + side, (1.6 * s, 3.2, 0.2))

    # The pod: a fat husk split along its front into a row of thorn teeth
    rig.loft("pod", "Torso", [ring((0, 2.2, 0), 1.6, 1.5), ring((0, 3.8, 0), 3.4, 3.2), ring((0, 6.6, 0), 3.9, 3.6),
                              ring((0, 8.8, 0), 2.7, 2.6), ring((0, 10.0, 0), 1.0, 1.0)], bark(1, POD))
    rig.box("maw", "Torso", (-2.6, 4.2, -3.75), (2.6, 5.5, -3.0), flat(INK))
    for n, x in enumerate((-2.0, -0.7, 0.7, 2.0)):
        thorn(rig, "tooth%d" % n, "Torso", (x, 5.6, -3.75), (x * 0.92, 4.1, -4.1), 0.5, spike(FLUFF))
    for s in (1, -1):
        rig.box("eye", "Torso", (min(0.8 * s, 2.3 * s), 6.5, -4.1), (max(0.8 * s, 2.3 * s), 8.0, -3.3), glow(1),
                turn=(0, 0, 18 * s))
        rig.box("lid", "Torso", (min(0.6 * s, 2.7 * s), 7.8, -4.3), (max(0.6 * s, 2.7 * s), 8.6, -3.0),
                flat_band(POD[1], POD[4]), turn=(0, 0, 18 * s))
    # Leaves clasp it from below, thorns stand off its back
    for n in range(6):
        a = math.tau * (n + 0.5) / 6
        x, z = math.sin(a), -math.cos(a)
        blade(rig, "sepal%d" % n, "Torso", (1.5 * x, 2.2, 1.5 * z), (4.4 * x, 5.6, 4.2 * z), 2.6, leaf(n),
              flat_to=(x, 0, z))
    for n, (x, y, z) in enumerate(((0, 8.4, 2.4), (-1.9, 6.4, 3.0), (1.9, 6.4, 3.0), (0, 4.8, 3.3), (3.4, 7.8, 1.2),
                                   (-3.4, 7.8, 1.2))):
        out = kit.unit((x, 0.9, z))
        thorn(rig, "back%d" % n, "Torso", (x, y, z), (x + out[0] * 2.3, y + 1.2, z + out[2] * 2.3), 0.7)

    # The tuft: blades of tall grass round a middle, which is all it shows when it hides
    for n in range(11):
        a = math.tau * n / 11 + 0.3
        far = 2.0 + n % 3 * 1.9
        tall = 6.8 - n % 3 * 1.5 + n % 2 * 0.8
        x, z = math.sin(a), math.cos(a)
        blade(rig, "blade%d" % n, "Crown", (0.5 * x, 9.0, 0.5 * z), (far * x, 9.0 + tall, far * z), 1.9, grass(n),
              half=0.15, bulge=0.3, flat_to=(x, 0.01, z))

    # Arms: two thorny shoots hooked forward, three claws each
    for side, s in (("R", 1), ("L", -1)):
        arm = "Arm" + side
        tube(rig, "shoot", arm, [(3.0 * s, 6.6, 0), (5.0 * s, 6.0, -0.4), (5.9 * s, 4.4, -1.8), (5.4 * s, 3.2, -3.4)],
             [0.7, 0.75, 0.7, 0.6], bark(2, LEAF[:5]), side=(0, 0, 1))
        for n, (dx, dy) in enumerate(((-0.9, 0.1), (0.1, -0.6), (0.9, 0.3))):
            thorn(rig, "claw%d" % n, arm, ((5.4 + dx * 0.4) * s, 3.3 + dy * 0.4, -3.2),
                  ((5.2 + dx * 1.5) * s, 2.6 + dy, -5.8), 0.5)
        thorn(rig, "elbow", arm, (5.5 * s, 5.4, -0.9), (7.6 * s, 6.6, -0.6), 0.6)
        leg = "Leg" + side
        tube(rig, "root", leg, [(1.6 * s, 3.4, 0.2), (2.0 * s, 1.8, 0.2), (2.1 * s, 0.7, -0.2)], [0.8, 0.7, 0.8], bark(3))
        for n, (dx, dz) in enumerate(((0, -1.9), (1.4, -1.0), (-1.1, -1.2), (0.3, 1.5))):
            thorn(rig, "toe%d" % n, leg, (2.1 * s, 0.5, -0.1), ((2.1 + dx) * s, 0.15, dz - 0.2), 0.55, spike(BARK))
    return rig


THORN_BODY = ("Torso", "Crown", "ArmR", "ArmL", "LegR", "LegL")
SUNK = -10.6  # a hidden thornling's pod lies under the floor, its tuft standing on it


def thornling_clips():
    out = {}
    hidden = out["sleep"] = Clip(3.0, loop=True)
    hidden.pos("Torso", (0, 0, SUNK, 0), (3.0, 0, SUNK, 0))
    hidden.scale("Crown", (0, 1.7, 1.7, 1.7), (3.0, 1.7, 1.7, 1.7))
    hidden.rot("Crown", *swing(3.0, [(2, 0, 2), (-2, 0, 3), (-2, 0, -2), (2, 0, -3)], lambda v: v))
    for side in "RL":
        hidden.pos("Leg" + side, (0, 0, SUNK, 0), (3.0, 0, SUNK, 0))
        hidden.rot("Arm" + side, (0, -60, 0, 0), (3.0, -60, 0, 0))

    # Never still: it bobs on its roots, clicks its claws and looks about
    idle = out["idle"] = Clip(1.6, loop=True)
    idle.pos("Torso", *swing(1.6, [0, -0.5, 0, -0.5], lambda v: (0, v, 0)))
    idle.rot("Torso", *swing(1.6, [(0, -10, 0), (-3, 0, 4), (0, 10, 0), (-3, 0, -4)], lambda v: v))
    idle.rot("Crown", *swing(1.6, [(4, 0, 6), (-4, 0, 0), (4, 0, -6), (-4, 0, 0)], lambda v: v))
    idle.rot("ArmR", *swing(1.6, [(10, 0, 4), (24, 0, 10)], lambda v: v))
    idle.rot("ArmL", *swing(1.6, [(24, 0, -10), (10, 0, -4)], lambda v: v))
    for side in "RL":
        idle.rot("Leg" + side, (0, 0, 0, 0), (1.6, 0, 0, 0))

    walk = out["walk"] = Clip(0.42, loop=True)
    walk.pos("Torso", *swing(0.42, [0.2, 0.9, 0.2, 0.9], lambda v: (0, v, 0)))
    walk.rot("Torso", *swing(0.42, [(-14, 0, 9), (-12, 0, 0), (-14, 0, -9), (-12, 0, 0)], lambda v: v))
    walk.rot("Crown", *swing(0.42, [(-22, 0, -8), (-30, 0, 0), (-22, 0, 8), (-30, 0, 0)], lambda v: v))
    walk.rot("ArmR", *swing(0.42, [(66, 0, 16), (48, 0, 20)], lambda v: v))
    walk.rot("ArmL", *swing(0.42, [(48, 0, -20), (66, 0, -16)], lambda v: v))
    walk.rot("LegR", *swing(0.42, [46, 0, -46, 0], lambda v: (v, 0, 0)))
    walk.rot("LegL", *swing(0.42, [-46, 0, 46, 0], lambda v: (v, 0, 0)))
    walk.pos("LegR", *swing(0.42, [0, 0, 0.4, 1.3], lambda v: (0, v, 0)))
    walk.pos("LegL", *swing(0.42, [0.4, 1.3, 0, 0], lambda v: (0, v, 0)))

    wake = out["wake"] = Clip(0.6)
    wake.pos("Torso", (0, 0, SUNK, 0), (0.14, 0, SUNK + 1.2, 0), (0.3, 0, 4.2, 0), (0.45, 0, 0, 0), (0.52, 0, -0.8, 0), (0.6, 0, 0, 0))
    wake.rot("Torso", (0, 0, 0, 0), (0.3, 14, 0, 0), (0.45, -10, 0, 0), (0.6, 0, -10, 0))
    wake.scale("Crown", (0, 1.7, 1.7, 1.7), (0.14, 1.8, 1.3, 1.8), (0.3, 0.9, 1.2, 0.9), (0.6, 1, 1, 1))
    wake.rot("Crown", (0, 0, 0, 0), (0.14, 0, 0, 12), (0.3, -20, 0, 0), (0.6, 4, 0, 6))
    for side, s in (("R", 1), ("L", -1)):
        wake.pos("Leg" + side, (0, 0, SUNK, 0), (0.14, 0, SUNK + 1.2, 0), (0.3, 0, 4.2, 0), (0.45, 0, 0, 0), (0.6, 0, 0, 0))
        wake.rot("Leg" + side, (0, 0, 0, 0), (0.3, -10, 0, 34 * s), (0.45, 0, 0, 0), (0.6, 0, 0, 0))
        wake.rot("Arm" + side, (0, -60, 0, 0), (0.3, 120, 0, 40 * s), (0.45, 60, 0, 30 * s), (0.6, 16, 0, 6 * s))
    wake.event(0.2, "burst", hard=False)

    # The swipe: both shoots thrown up and out, then crossed down in front
    melee = out["melee"] = Clip(0.62)
    hold(melee, ("Torso", "Crown", "ArmR", "ArmL"), {"ArmR": (10, 0, 4), "ArmL": (24, 0, -10)})
    melee.pos("Torso", (0, 0, 0, 0), (0.24, 0, 1.0, 0.8), (0.32, 0, -0.6, -1.4), (0.44, 0, -0.5, -1.2), (0.62, 0, 0, 0))
    melee.rot("Torso", (0.24, 20, 0, 0), (0.32, -26, 0, 0), (0.44, -20, 0, 0))
    melee.rot("Crown", (0.24, 26, 0, 0), (0.32, -34, 0, 0), (0.44, -20, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        melee.rot("Arm" + side, (0.24, 130, 0, 34 * s), (0.32, 34, 0, -30 * s), (0.44, 26, 0, -34 * s))
    melee.event(0.32, "impact")

    # The leap: squashed flat for a beat, then a dart with the claws first; the flight itself is the game's
    leap = out["leap"] = Clip(0.95)
    hold(leap, THORN_BODY, {"ArmR": (10, 0, 4), "ArmL": (24, 0, -10)})
    leap.pos("Torso", (0, 0, 0, 0), (0.2, 0, -1.8, 0.8), (0.34, 0, -2.0, 1.0), (0.44, 0, 0.6, -0.8), (0.8, 0, 0, 0), (0.95, 0, 0, 0))
    leap.rot("Torso", (0.2, 12, 0, 0), (0.27, 13, 0, 4), (0.34, 12, 0, -4), (0.44, -50, 0, 0), (0.7, -34, 0, 0))
    leap.rot("Crown", (0.2, 18, 0, 0), (0.34, 22, 0, 0), (0.44, -46, 0, 0), (0.7, 10, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        leap.rot("Arm" + side, (0.2, -34, 0, 30 * s), (0.34, -40, 0, 34 * s), (0.44, 118, 0, 12 * s), (0.7, 96, 0, -10 * s))
        leap.rot("Leg" + side, (0.2, 24, 0, 14 * s), (0.34, 26, 0, 16 * s), (0.44, -60, 0, 0), (0.7, -30, 0, 0))
    leap.event(0.34, "leap", hard=False)

    hurt = out["hurt"] = Clip(0.3)
    hold(hurt, ("Torso", "Crown", "ArmR", "ArmL"), {})
    hurt.rot("Torso", (0.07, 20, 14, 8), (0.18, -6, -4, 0))
    hurt.rot("Crown", (0.07, -26, 0, 20), (0.18, 10, 0, -8))
    hurt.rot("ArmR", (0.07, 30, 0, 40))
    hurt.rot("ArmL", (0.07, 30, 0, -40))

    # Dried out: it spins off its feet, the pod flops over and the tuft goes limp on the floor
    death = out["death"] = Clip(0.7)
    death.pos("Torso", (0, 0, 0, 0), (0.16, 0, 3.0, 0), (0.42, 0, -0.4, 0), (0.7, 0, -0.6, 0))
    death.rot("Torso", (0, 0, 0, 0), (0.16, 30, 60, 0), (0.42, 84, 130, 0), (0.7, 88, 134, 0))
    death.scale("Torso", (0, 1, 1, 1), (0.16, 1.12, 1.12, 1.12), (0.42, 1.1, 0.8, 0.9), (0.7, 1.05, 0.7, 0.8))
    death.rot("Crown", (0, 0, 0, 0), (0.42, 40, 0, 10), (0.7, 56, 0, 14))
    for side, s in (("R", 1), ("L", -1)):
        death.rot("Arm" + side, (0, 16, 0, 6 * s), (0.16, 90, 0, 70 * s), (0.42, 20, 0, 50 * s), (0.7, 0, 0, 30 * s))
        death.rot("Leg" + side, (0, 0, 0, 0), (0.16, 0, 0, 40 * s), (0.42, 0, 0, 88 * s), (0.7, 0, 0, 96 * s))
    spawn = out["spawn"] = Clip(0.35)
    hold(spawn, ("Crown",), {})
    return out


# ---- the spitter bloom ----------------------------------------------------------------------------

PETALS = 6


def spitter():
    """Rooted at y = 0: Stem > Neck > Head > Petal0..5, with the head looking along -Z. The game turns Head to aim."""
    rig = kit.Rig("spitter_bloom", 160, mob.DENSITY)
    rig.bone("Stem", (0, 0, 0))
    rig.bone("Neck", (0, 8, 1.6), "Stem")
    rig.bone("Head", (0, 14, 0), "Neck")
    rig.bone("Throat", (0, 14, -2.6), "Head")
    for n in range(PETALS):
        x, y = petal_way(n)
        rig.bone("Petal%d" % n, (x * 2.6, 14 + y * 2.6, -2.4), "Head")

    # Broad ground leaves and a knot of roots that grip whatever it grows from
    for n in range(7):
        a = math.tau * n / 7 + 0.2
        x, z = math.sin(a), math.cos(a)
        long = 7.2 if n % 2 else 5.8
        blade(rig, "leaf%d" % n, "Stem", (0.9 * x, 0.5, 0.9 * z), (long * x, 1.0 + 1.6 * (n % 2), long * z), 3.6, leaf(n),
              half=0.25)
    for n in range(5):
        a = math.tau * n / 5 + 0.7
        thorn(rig, "root%d" % n, "Stem", (0.8 * math.sin(a), 0.8, 0.8 * math.cos(a)),
              (4.0 * math.sin(a), 0.1, 4.0 * math.cos(a)), 0.9, spike(BARK))
    # A stem that leans back and bows its head forward, thorned
    tube(rig, "stem", "Stem", [(0, 0, 0), (0, 3.4, 1.4), (0, 8.4, 1.6)], [1.7, 1.3, 1.1], bark(4, LEAF))
    tube(rig, "neck", "Neck", [(0, 7.8, 1.6), (0, 11.4, 1.8), (0, 14, 0.8)], [1.1, 1.0, 1.2], bark(5, LEAF))
    for n, (bone, root, tip) in enumerate((("Stem", (1.2, 3.6, 1.4), (3.2, 4.6, 1.2)), ("Stem", (-1.1, 6.0, 1.6), (-3.0, 7.2, 1.8)),
                                           ("Neck", (0, 10.0, 2.6), (0.3, 11.2, 4.4)))):
        thorn(rig, "thorn%d" % n, bone, root, tip, 0.55)

    # The head: a swollen seed sac behind, sepals round it, and a throat full of light
    sac = [[p[0], p[2] + 14, z] for r, z in ((1.4, 4.6), (3.3, 3.2), (4.0, 0.6), (3.0, -2.2)) for p in ring((0, 0, 0), r, r)]
    rig.loft("sac", "Head", [sac[i:i + 8] for i in range(0, 32, 8)], furry(LEAF, 6))
    for n in range(5):
        a = math.tau * n / 5
        x, y = math.sin(a), math.cos(a)
        blade(rig, "sepal%d" % n, "Head", (1.6 * x, 14 + 1.6 * y, 4.2), (5.0 * x, 14 + 5.0 * y, -0.8), 2.6, leaf(n + 9),
              flat_to=(x, y, 0.3))
    rim = [[p[0], p[2] + 14, z] for r, z in ((2.7, -2.0), (2.4, -3.3)) for p in ring((0, 0, 0), r, r)]
    rig.loft("lip", "Head", [rim[:8], rim[8:]], flat_band(PETAL[2], PETAL[4]))
    rig.box("throat", "Throat", (-1.4, 12.6, -3.7), (1.4, 15.4, -3.0), glow(1))
    for n in range(PETALS):
        x, y = petal_way(n)
        blade(rig, "petal%d" % n, "Petal%d" % n, (x * 2.2, 14 + y * 2.2, -2.2), (x * 8.2, 14 + y * 8.2, -3.8), 5.2, petal(n),
              half=0.3, bulge=0.6, flat_to=(0, 0, 1))
    rig.locator("mouth", "Head", (0, 14, -4.4))
    return rig


def petal_way(n):
    a = math.tau * (n + 0.5) / PETALS
    return math.sin(a), math.cos(a)


def petals(clip, time, degrees, wave=0.0):
    """Every petal folded forward over the throat by that many degrees (negative: bent back), wave varying them."""
    for n in range(PETALS):
        x, y = petal_way(n)
        clip.rot("Petal%d" % n, (time, *euler((y, -x, 0), -(degrees + wave * (1 if n % 2 else -1)))))


def spitter_clips():
    out = {}
    idle = out["idle"] = Clip(3.2, loop=True)
    idle.rot("Stem", *swing(3.2, [(3, 0, 4), (-2, 0, 0), (3, 0, -4), (-2, 0, 0)], lambda v: v))
    idle.rot("Neck", *swing(3.2, [(-3, 0, 3), (3, 0, 0), (-3, 0, -3), (3, 0, 0)], lambda v: v))
    idle.scale("Throat", *swing(3.2, [0.8, 1.0], lambda v: (v, v, 1)))
    for n in range(5):
        petals(idle, 0.8 * n, 4 if n % 2 else -4, 5 if n % 2 else -5)

    # Shut: the petals wrapped over the throat into a bud, the neck drawn in
    closed = out["closed"] = Clip(2.0, loop=True)
    closed.rot("Stem", *swing(2.0, [(8, 0, 1), (8, 0, -1)], lambda v: v))
    closed.rot("Neck", *swing(2.0, [(16, 0, 0), (18, 0, 0)], lambda v: v))
    closed.pos("Neck", (0, 0, -1.6, 0.4), (2.0, 0, -1.6, 0.4))
    shut(closed, "Throat", 0, 2.0)
    for n in range(3):
        petals(closed, 1.0 * n, 108 if n % 2 else 104)

    # The spit: petals flung back and the throat swelling with light, the neck coiled, then the whole head thrown forward
    spit = out["spit"] = Clip(1.25)
    hold(spit, ("Stem", "Neck", "Head"), {})
    spit.rot("Stem", (0.35, 14, 0, 0), (0.65, 18, 0, 0), (0.76, -12, 0, 0), (0.95, -6, 0, 0))
    spit.rot("Neck", (0.35, 20, 0, 0), (0.65, 26, 0, 0), (0.76, -26, 0, 0), (0.95, -12, 0, 0))
    spit.rot("Head", (0.65, -14, 0, 0), (0.76, 12, 0, 0))
    spit.scale("Throat", (0, 0.9, 0.9, 1), (0.35, 1.3, 1.3, 1.4), (0.5, 1.1, 1.1, 1.2), (0.65, 1.75, 1.75, 2.2),
               (0.76, 0.6, 0.6, 1), (1.25, 0.9, 0.9, 1))
    for time, fold in ((0, 0), (0.35, 20), (0.65, 38), (0.76, -30), (0.95, -14), (1.25, 0)):
        petals(spit, time, fold)
    spit.event(0.76, "release")

    snap = out["snap"] = Clip(0.8)
    hold(snap, ("Stem", "Neck", "Head"), {})
    snap.rot("Stem", (0.3, 12, 0, 0), (0.4, -26, 0, 0), (0.55, -20, 0, 0))
    snap.rot("Neck", (0.3, 22, 0, 0), (0.4, -30, 0, 0), (0.55, -22, 0, 0))
    for time, fold in ((0, 0), (0.3, -24), (0.4, 64), (0.55, 60), (0.8, 0)):
        petals(snap, time, fold)
    snap.event(0.4, "impact")

    hurt = out["hurt"] = Clip(0.4)
    hold(hurt, ("Stem", "Neck"), {})
    hurt.rot("Stem", (0.08, 12, 0, 8), (0.22, -5, 0, -4))
    hurt.rot("Neck", (0.08, 10, 0, 10), (0.22, -4, 0, -6))

    # Wilting: the light goes, the neck folds and the petals hang
    death = out["death"] = Clip(0.9)
    death.rot("Stem", (0, 0, 0, 0), (0.2, 14, 0, 6), (0.6, -14, 0, 12), (0.9, -20, 0, 14))
    death.rot("Neck", (0, 0, 0, 0), (0.2, 16, 0, 0), (0.6, -58, 0, 0), (0.9, -70, 0, 0))
    death.rot("Head", (0, 0, 0, 0), (0.6, -20, 0, 0), (0.9, -26, 0, 0))
    death.scale("Throat", (0, 0.9, 0.9, 1), (0.2, 1.4, 1.4, 1.2), (0.4, 0.001, 0.001, 0.001), (0.9, 0.001, 0.001, 0.001))
    for time, fold in ((0, 0), (0.2, -34), (0.6, 50), (0.9, 66)):
        petals(death, time, fold, 12 if time else 0)

    spawn = out["spawn"] = Clip(0.35)
    for time, fold in ((0, 80), (0.35, 0)):
        petals(spawn, time, fold)
    return out


# ---- the moss boar --------------------------------------------------------------------------------

def boar():
    """A humpbacked boar gone to seed: Torso > Head > Jaw, EarR, EarL; Torso > Tail; Arm* > ArmLower* before, Leg* >
    LegLower* behind."""
    rig = kit.Rig("moss_boar", 224, mob.DENSITY)
    rig.bone("Torso", (0, 11, 0))
    rig.bone("Head", (0, 12, -9.5), "Torso")
    rig.bone("Jaw", (0, 8.4, -14.5), "Head")
    rig.bone("Tail", (0, 13, 11.4), "Torso")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Ear" + side, (3.6 * s, 15.4, -11), "Head")
        rig.bone("Arm" + side, (3.7 * s, 8.6, -6.4))
        rig.bone("ArmLower" + side, (3.7 * s, 4.2, -6.4), "Arm" + side)
        rig.bone("Leg" + side, (3.4 * s, 8.6, 7.6))
        rig.bone("LegLower" + side, (3.4 * s, 4.2, 8.0), "Leg" + side)

    def hoop(z, low, high, half, shoulder=0.62):
        """A slice across the body: flat under, steep-sided, round over the back."""
        return [[-half * 0.6, low, z], [half * 0.6, low, z], [half, low + (high - low) * 0.35, z],
                [half * 0.94, low + (high - low) * shoulder, z], [half * 0.45, high, z], [-half * 0.45, high, z],
                [-half * 0.94, low + (high - low) * shoulder, z], [-half, low + (high - low) * 0.35, z]]

    rig.loft("body", "Torso", [hoop(-10.4, 7.4, 15.6, 3.8), hoop(-6.6, 5.8, 19.2, 5.7), hoop(-1.0, 5.8, 18.6, 6.0),
                               hoop(6.0, 6.4, 15.8, 5.4), hoop(11.2, 8.2, 13.8, 3.4)], furry(BARK, 1, 5, 8))
    # The moss that has grown over it, thick on the hump and hanging in tatters down its flanks
    rig.loft("moss", "Torso", [saddle(-9.8, 14.4, 17.2, 4.2), saddle(-6.4, 13.6, 20.6, 6.2), saddle(-0.8, 13.0, 19.9, 6.5),
                               saddle(6.0, 11.8, 16.8, 5.9), saddle(10.6, 11.8, 14.8, 3.9)], furry(MOSS, 2, 5, 8))
    for n, (s, z, y, long) in enumerate(((1, -7.6, 14.0, 4.6), (1, -3.2, 13.4, 5.8), (1, 1.4, 13.0, 4.2), (1, 5.4, 12.2, 5.0),
                                         (-1, -6.0, 14.0, 5.6), (-1, -1.4, 13.4, 4.4), (-1, 3.0, 12.8, 5.6), (-1, 7.0, 12.0, 3.8))):
        blade(rig, "tatter%d" % n, "Torso", (6.1 * s, y, z), (5.9 * s, y - long, z + 0.6), 3.2, leaf(n, MOSS), half=0.3,
              bulge=0.25, flat_to=(1, 0, 0))

    # A small garden on its back: a fern, three honey mushrooms and a loose stone
    for n in range(8):
        a = math.tau * n / 8 + 0.2
        x, z = math.sin(a), math.cos(a)
        blade(rig, "fern%d" % n, "Torso", (0.4 * x, 19.0, -4.6 + 0.4 * z), (5.2 * x, 23.6 - n % 2 * 1.4, -4.6 + 5.2 * z), 1.9,
              leaf(n), flat_to=(x * 0.4, 1, z * 0.4))
    for n, (x, y, z, r, tall) in enumerate(((2.4, 18.6, 1.6, 1.7, 2.6), (-0.4, 18.4, 3.0, 1.3, 1.8), (3.6, 17.0, 4.4, 1.1, 1.6))):
        rig.box("stalk%d" % n, "Torso", (x - 0.5, y - 1.0, z - 0.5), (x + 0.5, y + tall, z + 0.5), flat_band(FLUFF[2], FLUFF[1]))
        rig.loft("cap%d" % n, "Torso", [ring((x, y + tall - 0.4, z), r, r), ring((x, y + tall + 0.5, z), r * 0.85, r * 0.85),
                                        ring((x, y + tall + 1.2, z), r * 0.35, r * 0.35)], honey(n))
    rig.box("rock", "Torso", (-4.6, 16.6, -1.6), (-1.2, 19.8, 1.8), carved(4, 0.4), top=0.7, turn=(0, 24, 12))

    # The head: a long wedge, small burning eyes under a moss brow, and roots for tusks
    rig.loft("skull", "Head", [hoop(-9.0, 7.6, 16.4, 4.2), hoop(-13.0, 7.4, 15.4, 3.7), hoop(-17.4, 7.6, 12.2, 2.4),
                               hoop(-19.4, 7.8, 11.6, 2.1)], furry(BARK, 7, 5, 8))
    rig.box("snout", "Head", (-2.1, 7.7, -20.4), (2.1, 11.5, -19.2), snout)
    rig.box("brow", "Head", (-3.9, 13.8, -14.6), (3.9, 16.6, -9.6), furry(MOSS, 8, 5, 8), top=0.8, turn=(14, 0, 0))
    rig.box("jaw", "Jaw", (-1.9, 6.2, -18.6), (1.9, 8.2, -10.6), furry(BARK[:5], 9, 5, 8), bottom=0.8)
    for s in (1, -1):
        rig.box("eye", "Head", (min(2.5 * s, 3.6 * s), 12.2, -15.2), (max(2.5 * s, 3.6 * s), 13.5, -13.8), glow(1))
        path = [(2.0 * s, 8.4, -16.4), (4.6 * s, 7.4, -17.6), (6.0 * s, 9.4, -19.2), (5.4 * s, 12.6, -20.4)]
        tube(rig, "tusk", "Head", path[:3], [1.1, 1.05, 0.8], bark(10, [BARK[1], BARK[3], BARK[4], FLUFF[1]]))
        thorn(rig, "tusk_tip", "Head", path[2], path[3], 0.85, spike([BARK[4], FLUFF[1], FLUFF[2], FLUFF[3]]))
        thorn(rig, "tusk_twig", "Head", (5.4 * s, 8.3, -18.5), (7.8 * s, 9.6, -18.2), 0.5, spike(BARK))
        blade(rig, "ear", "EarR" if s > 0 else "EarL", (3.2 * s, 15.0, -11), (6.6 * s, 18.2, -10.2), 3.0, leaf(5, BARK),
              half=0.3, flat_to=(0, 0, 1))
    for n, z in enumerate((-10.6, -8.0, -5.6)):
        thorn(rig, "bristle%d" % n, "Head" if n == 0 else "Torso", (0, 16.0 + n * 1.6, z), (0, 19.6 + n * 1.3, z + 2.4), 0.8, spike(MOSS))

    for name, lower, z, back in (("Arm*", "ArmLower*", -6.4, 0), ("Leg*", "LegLower*", 7.6, 0.4)):
        mob.box_pair(rig, "ham", name, (1.9, 3.8, z - 2.3), (5.5, 10.4, z + 2.3), furry(BARK, 11, 5, 8), bottom=0.68)
        mob.box_pair(rig, "shank", lower, (2.5, 1.2, z + back - 1.2), (4.9, 4.6, z + back + 1.2), furry(BARK[:5], 12, 5, 8))
        mob.box_pair(rig, "hoof", lower, (2.3, 0, z + back - 1.6), (5.1, 1.6, z + back + 1.2), carved(13, light=0.6))
    tube(rig, "tail", "Tail", [(0, 13.0, 11.0), (0, 12.6, 13.6), (0, 10.4, 15.0)], [0.6, 0.45, 0.4], bark(14))
    blade(rig, "tail_leaf", "Tail", (0, 10.8, 14.8), (0, 7.2, 16.0), 2.6, leaf(15), flat_to=(1, 0, 0))
    return rig


def saddle(z, low, high, half):
    """A slice of a blanket over the back: from one flank over the spine to the other and back underneath."""
    return [[-half, low, z], [half, low, z], [half * 0.96, low + (high - low) * 0.55, z], [half * 0.5, high, z],
            [-half * 0.5, high, z], [-half * 0.96, low + (high - low) * 0.55, z]]


def honey(seed):
    """A honey mushroom's cap: glowing, with pale spots."""
    def paint(t):
        if t.ny < -0.5:
            return FLUFF[2]
        return GLOW[2 if art.hash2(t.x, t.y, seed) % 5 == 0 else 1 if t.ny > 0.4 or t.y % 3 else 0]
    return paint


def snout(t):
    if t.nz < -0.5 and t.y in (3, 4) and t.x in (2, 3, t.w - 3, t.w - 4):
        return INK
    return POD[4 if t.y == 0 else 2 if t.y == t.h - 1 or t.x in (0, t.w - 1) else 3]


BOAR_LEGS = ("ArmR", "ArmL", "LegR", "LegL")


def gait(clip, length, order, upper, lower, lift):
    """A four-legged gait: each leg swings through the same cycle, started part-way by its place in the order."""
    for leg, shift in order.items():
        below = leg[:3] + "Lower" + leg[3]
        clip.rot(leg, *swing(length, upper, lambda v: (v, 0, 0), shift))
        clip.rot(below, *swing(length, lower, lambda v: (v, 0, 0), shift))
        clip.pos(leg, *swing(length, lift, lambda v: (0, v, 0), shift))


def boar_clips():
    out = {}
    idle = out["idle"] = Clip(3.2, loop=True)
    idle.pos("Torso", *swing(3.2, [0, 0.4], lambda v: (0, v, 0)))
    idle.rot("Head", *swing(3.2, [(-6, 0, 0), (-12, 8, 0), (-8, 0, 2), (-14, -10, 0)], lambda v: v))
    idle.rot("Jaw", *swing(3.2, [0, -6, 0, -8], lambda v: (v, 0, 0)))
    idle.rot("Tail", *swing(3.2, [(0, 0, 14), (6, 0, -14), (0, 0, 14), (6, 0, -14)], lambda v: v))
    idle.rot("EarR", (0, 0, 0, 0), (1.9, 0, 0, 0), (2.0, 0, 0, -24), (2.15, 0, 0, 6), (2.3, 0, 0, 0), (3.2, 0, 0, 0))
    idle.rot("EarL", (0, 0, 0, 0), (0.7, 0, 0, 0), (0.8, 0, 0, 24), (0.95, 0, 0, -6), (1.1, 0, 0, 0), (3.2, 0, 0, 0))
    for leg in BOAR_LEGS:
        idle.rot(leg, (0, 0, 0, 0), (3.2, 0, 0, 0))

    walk = out["walk"] = Clip(1.0, loop=True)
    gait(walk, 1.0, {"ArmR": 0.0, "LegL": 0.0, "ArmL": 0.5, "LegR": 0.5}, [22, 8, -8, -22, -6, 16], [0, 0, 0, -8, -42, -26],
         [0, 0, 0, 0, 0.8, 0.6])
    walk.pos("Torso", *swing(1.0, [0, 0.6, 0, 0.6], lambda v: (0, v, 0)))
    walk.rot("Torso", *swing(1.0, [(0, 0, 2.5), (1, 0, 0), (0, 0, -2.5), (1, 0, 0)], lambda v: v))
    walk.rot("Head", *swing(1.0, [-8, -13, -8, -13], lambda v: (v, 0, 0)))
    walk.rot("Tail", *swing(1.0, [(10, 0, 12), (10, 0, -12)], lambda v: v))

    # The charge: a gallop with the head down and the tusks leading
    run = out["run"] = Clip(0.42, loop=True)
    gait(run, 0.42, {"ArmR": 0.0, "ArmL": 0.12, "LegR": 0.5, "LegL": 0.62}, [48, 18, -20, -50, -18, 26], [0, 0, 0, -20, -70, -46],
         [0, 0, 0, 0, 1.4, 1.0])
    run.pos("Torso", *swing(0.42, [0.2, 1.6, 0.6, -0.6], lambda v: (0, v, 0)))
    run.rot("Torso", *swing(0.42, [-7, 1, 6, -1], lambda v: (v, 0, 0)))
    run.rot("Head", *swing(0.42, [-30, -36, -40, -34], lambda v: (v, 0, 0)))
    run.rot("Tail", (0, 60, 0, 0), (0.21, 70, 0, 0), (0.42, 60, 0, 0))
    run.rot("EarR", (0, 0, 40, 0), (0.42, 0, 40, 0))
    run.rot("EarL", (0, 0, -40, 0), (0.42, 0, -40, 0))

    # The tell: the head dropped, the right forefoot raked back through the ground three times, then a coil on the haunches
    paw = out["paw"] = Clip(1.25)
    hold(paw, ("Torso", "Head", "Jaw", "ArmR", "ArmLowerR", "EarR", "EarL", "Tail"), {"Head": (-8, 0, 0)})
    paw.rot("Torso", (0.18, -7, 0, 0), (0.95, -8, 0, 0), (1.15, 7, 0, 0))
    paw.pos("Torso", (0, 0, 0, 0), (0.18, 0, -0.8, 0), (0.95, 0, -0.8, 0), (1.15, 0, -1.2, 2.6), (1.25, 0, 0, 0))
    paw.rot("Head", (0.18, -26, 0, 0), (0.42, -30, 6, 0), (0.7, -28, -6, 0), (0.95, -32, 0, 0), (1.15, -40, 0, 0))
    paw.rot("Jaw", (0.18, -16, 0, 0), (0.95, -20, 0, 0))
    for n in range(3):
        start = 0.12 + 0.28 * n
        paw.rot("ArmR", (start, 40, 0, 0), (start + 0.12, 14, 0, 0), (start + 0.2, -34, 0, 0))
        paw.rot("ArmLowerR", (start, -56, 0, 0), (start + 0.12, -4, 0, 0), (start + 0.2, -16, 0, 0))
        paw.event(start + 0.14, "paw", hard=False)
    paw.rot("ArmR", (1.1, 0, 0, 0))
    paw.rot("ArmLowerR", (1.1, 0, 0, 0))
    paw.rot("Tail", (0.4, 60, 0, 0), (1.1, 66, 0, 0))
    paw.rot("EarR", (0.2, 0, 40, 0), (1.1, 0, 40, 0))
    paw.rot("EarL", (0.2, 0, -40, 0), (1.1, 0, -40, 0))

    # Run into a wall: it stands splay-legged with its head going round
    stun = out["stun"] = Clip(1.2, loop=True)
    stun.pos("Torso", *swing(1.2, [-1.6, -2.0], lambda v: (0, v, 0)))
    stun.rot("Torso", *swing(1.2, [(-3, 0, 5), (-5, 0, 0), (-3, 0, -5), (-5, 0, 0)], lambda v: v))
    stun.rot("Head", *swing(1.2, [(-34, 16, 10), (-22, 0, 16), (-14, -16, -4), (-26, 0, -16)], lambda v: v))
    stun.rot("Jaw", *swing(1.2, [-20, -26], lambda v: (v, 0, 0)))
    stun.rot("EarR", (0, 0, 0, -50), (1.2, 0, 0, -50))
    stun.rot("EarL", (0, 0, 0, 50), (1.2, 0, 0, 50))
    for leg in BOAR_LEGS:
        s = 1 if leg.endswith("R") else -1
        tilt = 14 if leg.startswith("Arm") else -14
        stun.rot(leg, (0, tilt, 0, 16 * s), (1.2, tilt, 0, 16 * s))
        stun.pos(leg, (0, 0, -0.5, 0), (1.2, 0, -0.5, 0))

    # Up close it only tosses its head
    gore = out["gore"] = Clip(0.8)
    hold(gore, ("Torso", "Head", "Jaw"), {"Head": (-8, 0, 0)})
    gore.pos("Torso", (0, 0, 0, 0), (0.3, 0, -0.8, 1.6), (0.42, 0, 0.8, -2.2), (0.8, 0, 0, 0))
    gore.rot("Torso", (0.3, -8, 0, 0), (0.42, 9, 0, 0), (0.55, 6, 0, 0))
    gore.rot("Head", (0.3, -42, 8, 6), (0.42, 30, -8, -6), (0.55, 24, -6, -4))
    gore.rot("Jaw", (0.42, -22, 0, 0))
    gore.event(0.42, "impact")

    hurt = out["hurt"] = Clip(0.4)
    hold(hurt, ("Torso", "Head", "EarR", "EarL"), {})
    hurt.rot("Torso", (0.09, 3, 5, 5), (0.24, -1, -2, -2))
    hurt.rot("Head", (0.09, 22, -14, 6), (0.24, -4, 6, 0))
    hurt.rot("EarR", (0.09, 0, 30, -20))
    hurt.rot("EarL", (0.09, 0, -30, 20))

    # It ploughs forward onto its chest and rolls over on its side
    death = out["death"] = Clip(1.0)
    death.rot("Torso", (0, 0, 0, 0), (0.25, -16, 0, 0), (0.6, -4, 0, 60), (0.75, 0, 0, 86), (1.0, 0, 0, 84))
    death.pos("Torso", (0, 0, 0, 0), (0.25, 0, -4, -2), (0.6, -2, -4.4, -3), (0.75, -3, -5.2, -3), (1.0, -3, -5.2, -3))
    death.rot("Head", (0, -8, 0, 0), (0.25, 20, 0, 0), (0.75, -14, 0, 0), (1.0, -18, 0, 0))
    death.rot("Jaw", (0, 0, 0, 0), (0.75, -24, 0, 0), (1.0, -24, 0, 0))
    for leg in BOAR_LEGS:
        s = 1 if leg.endswith("R") else -1
        fore = leg.startswith("Arm")
        death.rot(leg, (0, 0, 0, 0), (0.25, 50 if fore else -20, 0, 0), (0.75, 24 if fore else -24, 0, 84), (1.0, 14 if fore else -14, 0, 86))
        # A leg keeps its place on the rolling flank: the low side ends under the body, the high side on top of it
        death.pos(leg, (0, 0, 0, 0), (0.25, 0, -4, -2), (0.75, -3 - 3.4 * s + 2.4, -5.0 + 3.6 * s, -3),
                  (1.0, -3 - 3.4 * s + 2.4, -5.0 + 3.6 * s, -3))
    spawn = out["spawn"] = Clip(0.35)
    hold(spawn, ("Head",), {"Head": (-6, 0, 0)})
    return out


# ---- the drift spore ------------------------------------------------------------------------------

FLUFFS = 9


def spore():
    """A lit seed hanging from a parachute: Torso (the seed) > LeafR, LeafL, RootA, RootB; Crown > Stalk,
    Fluff0..8."""
    rig = kit.Rig("drift_spore", 128, mob.DENSITY)
    rig.bone("Torso", (0, 9, 0))
    rig.bone("Crown", (0, 9.4, 0))
    rig.bone("Stalk", (0, 9.4, 0), "Crown")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Leaf" + side, (1.2 * s, 8.6, 0), "Torso")
    rig.bone("RootA", (0.4, 2.4, 0), "Torso")
    rig.bone("RootB", (-0.5, 2.6, 0.3), "Torso")
    for n in range(FLUFFS):
        rig.bone("Fluff%d" % n, (0, 13.0, 0), "Crown")

    rig.loft("seed", "Torso", [ring((0, 2.0, 0), 1.0, 1.0), ring((0, 3.6, 0), 2.7, 2.6), ring((0, 6.0, 0), 3.1, 3.0),
                               ring((0, 8.0, 0), 2.0, 2.0), ring((0, 9.4, 0), 0.8, 0.8)], lantern)
    # A husk cap over its brow, two dark eyes and the hole it shoots from
    rig.loft("cap", "Torso", [ring((0, 7.0, 0), 3.0, 2.9), ring((0, 8.4, 0), 2.1, 2.1), ring((0, 9.8, 0), 0.7, 0.7)], bark(1, HUSK))
    for s in (1, -1):
        rig.box("eye", "Torso", (min(0.7 * s, 1.9 * s), 5.2, -3.15), (max(0.7 * s, 1.9 * s), 6.8, -2.4), flat(INK))
        blade(rig, "leaf", "Leaf" + ("R" if s > 0 else "L"), (1.0 * s, 8.8, 0), (6.4 * s, 10.4, -0.4), 3.4, leaf(3), half=0.25)
    rig.box("mouth", "Torso", (-0.6, 3.6, -3.0), (0.6, 4.6, -2.3), flat(INK))
    for bone, x, z, lean in (("RootA", 0.4, 0, 0.8), ("RootB", -0.5, 0.3, -1.0)):
        tube(rig, bone.lower(), bone, [(x, 2.6, z), (x + lean * 0.6, 0.6, z + 0.4), (x + lean * 1.4, -2.4, z)], [0.45, 0.35, 0.18],
             bark(4, HUSK))

    # The parachute: a stalk and a ring of plumes, each a rib with a soft tuft at its end
    tube(rig, "stalk", "Stalk", [(0, 9.2, 0), (0, 13.2, 0)], [0.4, 0.35], bark(5, LEAF))
    rig.loft("knot", "Stalk", [ring((0, 12.4, 0), 0.9, 0.9), ring((0, 13.6, 0), 0.7, 0.7)], bark(6, HUSK))
    for n in range(FLUFFS):
        a = math.tau * n / FLUFFS
        out, rise = (7.4, 3.4) if n % 2 else (6.0, 5.2)
        x, z = math.sin(a), math.cos(a)
        bone = "Fluff%d" % n
        tip = (out * x, 13.0 + rise, out * z)
        tube(rig, "rib%d" % n, bone, [(0.4 * x, 13.0, 0.4 * z), (tip[0] * 0.6, 13.0 + rise * 0.8, tip[2] * 0.6), tip],
             [0.2, 0.2, 0.16], flat(FLUFF[2]))
        for m, (turn_by, up) in enumerate(((-0.42, 0.6), (0.42, 0.6), (0, 1.9), (-0.2, -0.9), (0.2, -0.9))):
            b = a + turn_by
            blade(rig, "tuft%d_%d" % (n, m), bone, (tip[0] * 0.72, 13.0 + rise * 0.86, tip[2] * 0.72),
                  ((out + 1.3) * math.sin(b), tip[1] + up, (out + 1.3) * math.cos(b)), 1.5, plume(n + m), half=0.12,
                  flat_to=(0, 1, 0) if m != 2 else (x, 0, z))
    rig.locator("mouth", "Torso", (0, 4.1, -3.6))
    return rig


def lantern(t):
    """The seed: lit from inside, brightest at its middle, with dark ribs."""
    around = math.floor(16 * (math.atan2(t.px, -t.pz) / math.tau + 0.5) + 0.5)
    if around % 4 == 0:
        return HUSK[2 if t.py < 4.5 else 3]
    if t.py < 2.8 + around % 2 * 0.8:
        return GLOW[0]
    return GLOW[1 if around % 4 == 2 or t.py < 3.6 + around % 3 or t.py > 7.4 else 2]


def plume(seed):
    return lambda t, along, across: FLUFF[3 if along > 0.55 or (t.x + seed) % 3 == 0 else 2 if along > 0.3 else 1 if across > 0 else 0]


def fluffs(clip, time, degrees, twist=0.0):
    """The parachute folded up (positive) or spread flat (negative) by that many degrees, twisted about its stalk."""
    for n in range(FLUFFS):
        a = math.tau * n / FLUFFS
        clip.rot("Fluff%d" % n, (time, *euler((math.cos(a), 0, -math.sin(a)), -(degrees + (4 if n % 2 else -4) * (degrees != 0)))))
    clip.rot("Crown", (time, 0, twist, 0))


def spore_clips():
    out = {}
    idle = out["idle"] = Clip(2.8, loop=True)
    for n, fold in enumerate((-6, 8, -6, 8, -6)):
        fluffs(idle, 0.7 * n, fold, (0, 10, 0, -10, 0)[n])
    idle.pos("Torso", *swing(2.8, [0, 0.5, 0, -0.5], lambda v: (0, v, 0)))
    idle.pos("Crown", *swing(2.8, [0, 0.5, 0, -0.5], lambda v: (0, v, 0)))
    idle.rot("Torso", *swing(2.8, [(5, 0, 6), (-4, 0, 0), (5, 0, -6), (-4, 0, 0)], lambda v: v))
    for side, s in (("R", 1), ("L", -1)):
        idle.rot("Leaf" + side, *swing(2.8, [(0, 0, 8 * s), (0, 0, -10 * s), (0, 0, 8 * s), (0, 0, -10 * s)], lambda v: v))
    idle.rot("RootA", *swing(2.8, [(10, 0, 6), (-8, 0, -6)], lambda v: v))
    idle.rot("RootB", *swing(2.8, [(-8, 0, 6), (10, 0, -6)], lambda v: v))

    # Under way: the seed trails its parachute, legs streaming behind
    fly = out["fly"] = Clip(1.4, loop=True)
    for n, fold in enumerate((14, 24, 14, 24, 14)):
        fluffs(fly, 0.35 * n, fold, (0, 14, 0, -14, 0)[n])
    fly.rot("Torso", *swing(1.4, [(-20, 0, 7), (-26, 0, 0), (-20, 0, -7), (-26, 0, 0)], lambda v: v))
    for side, s in (("R", 1), ("L", -1)):
        fly.rot("Leaf" + side, *swing(1.4, [(0, 20 * s, 14 * s), (0, 26 * s, -16 * s)], lambda v: v))
    fly.rot("RootA", *swing(1.4, [(-34, 0, 6), (-48, 0, -6)], lambda v: v))
    fly.rot("RootB", *swing(1.4, [(-48, 0, 6), (-34, 0, -6)], lambda v: v))

    # The shot: the seed swells with light under a folding parachute, and the recoil throws it open again
    spit = out["spit"] = Clip(1.05)
    hold(spit, ("Torso", "LeafR", "LeafL", "RootA", "RootB"), {})
    spit.scale("Torso", (0, 1, 1, 1), (0.25, 1.16, 1.12, 1.16), (0.35, 1.1, 1.08, 1.1), (0.55, 1.42, 1.32, 1.42), (0.63, 0.8, 0.86, 0.72),
               (0.78, 1.06, 1.04, 1.06), (1.05, 1, 1, 1))
    spit.rot("Torso", (0.25, 10, 0, 0), (0.55, 18, 0, 0), (0.63, -14, 0, 0), (0.78, 6, 0, 0))
    spit.pos("Torso", (0, 0, 0, 0), (0.55, 0, 0, 0.8), (0.63, 0, 0, 1.8), (1.05, 0, 0, 0))
    for time, fold in ((0, 0), (0.25, 20), (0.55, 40), (0.63, -22), (0.78, 10), (1.05, 0)):
        fluffs(spit, time, fold)
    for side, s in (("R", 1), ("L", -1)):
        spit.rot("Leaf" + side, (0.55, 0, 0, -34 * s), (0.63, 0, 0, 30 * s), (0.78, 0, 0, 0))
    spit.event(0.63, "release")

    hurt = out["hurt"] = Clip(0.35)
    hold(hurt, ("Torso", "LeafR", "LeafL"), {})
    hurt.rot("Torso", (0.08, 26, 0, 16), (0.2, -10, 0, -8))
    hurt.rot("LeafR", (0.08, 0, 0, 40))
    hurt.rot("LeafL", (0.08, 0, 0, -40))

    # Pop: the seed bursts and the plumes sail off on their own
    death = out["death"] = Clip(0.8)
    death.scale("Torso", (0, 1, 1, 1), (0.1, 1.5, 1.5, 1.5), (0.16, 0.001, 0.001, 0.001), (0.8, 0.001, 0.001, 0.001))
    death.scale("Stalk", (0, 1, 1, 1), (0.1, 1, 1, 1), (0.16, 0.001, 0.001, 0.001), (0.8, 0.001, 0.001, 0.001))
    for n in range(FLUFFS):
        a = math.tau * n / FLUFFS
        x, z = math.sin(a), math.cos(a)
        far = 9 + n % 3 * 3
        high = 3 + n % 4 * 2
        bone = "Fluff%d" % n
        death.pos(bone, (0, 0, 0, 0), (0.1, 0, 0, 0), (0.3, x * far * 0.6, high, z * far * 0.6), (0.8, x * far, high - 3, z * far))
        death.rot(bone, (0, 0, 0, 0), (0.1, 0, 0, 0), (0.8, 50 * z, 120 * (1 if n % 2 else -1), -50 * x))
        death.scale(bone, (0, 1, 1, 1), (0.4, 0.9, 0.9, 0.9), (0.8, 0.3, 0.3, 0.3))
    spawn = out["spawn"] = Clip(0.35)
    for time, fold in ((0, 60), (0.35, 0)):
        fluffs(spawn, time, fold)
    return out


# ---- the seeds ------------------------------------------------------------------------------------

SPRITE = 32


def outlined(texels):
    """Rings a drawing: every empty texel beside a filled one takes a darker variant of the darkest color it touches."""
    ringed = dict(texels)
    for x in range(SPRITE):
        for y in range(SPRITE):
            near = [texels[at][:3] for at in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)) if at in texels]
            if near and (x, y) not in texels:
                ringed[x, y] = tuple(int(c * 0.5) for c in min(near, key=sum)) + (255,)
    return ringed


def seed_shape(x, y, long, wide):
    """How deep a texel lies in a seed pointing up and to the right (1 its middle, 0 its rim) and where along it it is,
    -1 the blunt end to 1 the point."""
    dx, dy = x + 0.5 - 16, 16 - (y + 0.5)
    along, across = (dx + dy) * math.sqrt(0.5) / long, (dx - dy) * math.sqrt(0.5) / wide
    if abs(along) >= 1:
        return 0, along, across
    girth = math.sqrt(1 - along * along) * (1 - 0.45 * max(0, along))
    return max(0, 1 - abs(across) / girth), along, across


def bloom_seed():
    """A pod-skinned seed with a husk cap at its blunt end and three barbs."""
    texels = {}
    for y in range(SPRITE):
        for x in range(SPRITE):
            deep, along, across = seed_shape(x, y, 10.5, 6.4)
            if deep <= 0:
                continue
            tone = 1 + (deep > 0.3) + (deep > 0.55 and across < 0.12) - (across > 0.5)
            ink = HUSK if along < -0.42 + 0.1 * (art.hash2(x - y, 0, 4) % 3) else POD
            if ink is POD and round(across * 6) in (-3, 0, 3) and art.hash2((x + y) // 2, 0, 9) % 4:
                tone -= 1
            texels[x, y] = art.pick(ink, tone)
    # Two broad barbs a side, swept back like an arrow's
    for along in (3.5, -2.5):
        for side in (1, -1):
            for y in range(SPRITE):
                for x in range(SPRITE):
                    dx, dy = x + 0.5 - 16, 16 - (y + 0.5)
                    out = side * (dx - dy) * math.sqrt(0.5) - 3.6
                    back = along - (dx + dy) * math.sqrt(0.5)
                    if 0 <= out < 6 and 0.75 * out <= back + 0.6 and back <= 3 + 0.3 * out:
                        texels[x, y] = THORN[min(4, 1 + int(out / 2))]
    return outlined(texels)


def drift_seed():
    """A lit seed trailing the last plumes of its parachute."""
    texels = {}
    for turn, long in ((-38, 9), (-14, 12), (14, 12), (38, 9)):
        a = math.radians(225 + turn)
        for n in range(long * 2):
            far = 5 + n / 2
            x, y = math.floor(16 + far * math.cos(a)), math.floor(16 - far * math.sin(a))
            texels[x, y] = FLUFF[3 if n % 5 < 3 else 2]
            if n > long and n % 3 == 0:
                texels[x + (1 if turn < 0 else 0), y - (0 if turn < 0 else 1)] = FLUFF[1]
    for y in range(SPRITE):
        for x in range(SPRITE):
            deep, along, across = seed_shape(x - 2, y + 2, 8.5, 6.0)
            if deep > 0:
                texels[x, y] = GLOW[(deep > 0.22) + (deep > 0.5 and along < 0.55)]
    return outlined(texels)


def save_sprite(name, texels, lit=()):
    """Writes the item sprite and, for one with glowing swatches, its emissive mask."""
    sprite = Image.new("RGBA", (SPRITE, SPRITE), (0, 0, 0, 0))
    mask = Image.new("RGB", (SPRITE, SPRITE), (0, 0, 0))
    for at, ink in texels.items():
        sprite.putpixel(at, ink)
        if ink in lit:
            mask.putpixel(at, (255, 255, 255))
    textures = HERE.parent / "OpenGLTest" / "assets" / "textures"
    sprite.save(textures / "items" / (name + ".png"), "PNG", optimize=False)
    if lit:
        mask.save(textures / "items_emissive" / (name + ".png"), "PNG", optimize=False)


# ---- output ---------------------------------------------------------------------------------------

MODELS = {"garden_statue": (statue, statue_clips), "thornling": (thornling, thornling_clips),
          "spitter_bloom": (spitter, spitter_clips), "moss_boar": (boar, boar_clips), "drift_spore": (spore, spore_clips)}
SPRITES = {"bloom_seed": (bloom_seed, ()), "drift_seed": (drift_seed, GLOW)}

if __name__ == "__main__":
    for name in sys.argv[1:] or [*MODELS, *SPRITES]:
        if name in SPRITES:
            draw, lit = SPRITES[name]
            save_sprite(name, draw(), lit)
            continue
        build, clips = MODELS[name]
        mob.save(build(), clips(), GLOW)
