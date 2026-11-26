"""Deterministic generator of the Skeleton King's model and skin (placeholder art).

Writes, under OpenGLTest/assets:
  models/entity/skeleton_king.bbmodel + skeleton_king.png   the battle tower's roof boss (plans/BATTLE_TOWER.md BT-6)

The rig, UV, PNG, JSON and clip machinery is the hell mobs' generator's (tools/generate-hell-mob-models.py), and the
bone palette and painters are the skeleton's (tools/generate-skeleton-model.py), both loaded from their files like
the skeleton's generator loads the hell one, so every script writes its projects the same way: no randomness and
no image library, every shade picked from a small hand-picked palette by an integer hash of the texel, so
re-running reproduces both files byte for byte. Run from the repo root:
    python -I tools/generate-skeleton-king-model.py           (writes the two files)
    python -I tools/generate-skeleton-king-model.py --check   (exit 1 if any file differs)

Rig contract (EntityContract.RequireHumanoid): the groups Torso, Head, ArmL, ArmR, LegL and LegR, with Head and
the arms nested under Torso and the legs at the top level; the model faces -Z, units are pixels (16 px = 1 block)
with the feet on y = 0, 48 px tall (3 blocks, MobConfig.SkeletonKingHeight) with broad gold pauldrons. The head
wears a gold crown, the torso a dark purple loin robe and cape, and a big bone club hangs from the right hand
along the arm, so raised overhead it stands up behind the head and swung down it reaches the ground in front.
Clips: idle, walk, "slam" (the club raised two-handed straight over the crown, then smashed down) carrying the
"impact" event, "volley" (the free arm wound back round the side, then swept out to fling the bones) carrying
"release", "summon" (the club held out in front in both hands, then thrust up) carrying "summon", "invoke" (both arms
raised and spread, for the rain, cage and roar) carrying "summon", "rise" (the club raised behind the shoulder, the free
arm pointing the lines out, then driven down) carrying "release", "charge" carrying "release" and "whirl" (the club
wound back round the side in a crouch) carrying "impact" (SkeletonKing.ValidateContent), plus the shared heavy hurt and
death and a "spawn" that rises out of the floor (every top-level group starts 24 px down). Every attack holds its
wind-up pose for a readable beat with a small shiver before its event: the event times pace the attacks and the
ground telegraphs (SkeletonKing.Telegraph) last until them.

Sign convention (BbmodelLoader.ReadAnimations): a rotation (x, y, z) in degrees maps to engine Euler (-x, -y, z).
For limbs a NEGATIVE x raises a hanging limb forward; for the torso and head a positive x leans forward. About z a
positive angle lifts the right arm (+X) out to the side and swings the left one in. Position keys are in pixels,
y up, +z backward.

Pixel art: every surface picks among two or three shades of one hand-picked palette (paletted), the skeleton's
bone shades recolored with gold and purple, never a noisy speckle.
"""
import importlib.util
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))


def _load(name, file):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, file))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


hell = _load("hell_mobs", "generate-hell-mob-models.py")
bones = _load("skeleton_model", "generate-skeleton-model.py")

Clip, v, cycle = hell.Clip, hell.v, hell.cycle
paletted, ribcage, spine, limb = bones.paletted, bones.ribcage, bones.spine, bones.limb

# ---- the palette: the skeleton's bone shades, its socket and red eye, gold and purple ------------

BONE, BONE_SHADE, BONE_DARK = bones.BONE, bones.BONE_SHADE, bones.BONE_DARK
SOCKET, EYE = bones.SOCKET, bones.EYE
GOLD = (222, 176, 58)
GOLD_DARK = (156, 112, 34)
PURPLE = (78, 36, 102)
PURPLE_DARK = (48, 22, 64)


def king_skull(seed):
    """The face: two dark sockets each holding a red glint, a nose hole and two rows of teeth."""
    bone = paletted((BONE, BONE, BONE_SHADE), seed)

    def paint(face, x, y, w, h, ax, ay):
        if face == "north":
            if y in (3, 4) and x in (2, 3, w - 4, w - 3):
                return EYE if y == 3 and x in (3, w - 4) else SOCKET
            if y == 5 and x in (w // 2 - 1, w // 2):
                return SOCKET
            if y >= h - 2 and 2 <= x <= w - 3:
                return SOCKET if (x + y) % 2 == 0 else BONE
        return bone(face, x, y, w, h, ax, ay)
    return paint


def crown_band(seed):
    """The crown's band: gold over a dark gold rim row, a red gem in the middle of the front."""
    gold = paletted((GOLD, GOLD, GOLD_DARK), seed)

    def paint(face, x, y, w, h, ax, ay):
        if face == "north" and y == 0 and x in (w // 2 - 1, w // 2):
            return EYE
        if face not in ("up", "down") and y == h - 1:
            return GOLD_DARK
        return gold(face, x, y, w, h, ax, ay)
    return paint


def robe(seed, hem_rows):
    """Deep purple cloth with a gold trim along its hem (the bottom rows of every side)."""
    cloth = paletted((PURPLE, PURPLE, PURPLE_DARK), seed)
    trim = paletted((GOLD, GOLD_DARK), seed + 1)

    def paint(face, x, y, w, h, ax, ay):
        if face not in ("up", "down") and y >= h - hem_rows:
            return trim(face, x, y, w, h, ax, ay)
        return cloth(face, x, y, w, h, ax, ay)
    return paint


# ---- the rig: cubes as (name, bone, from, to, material) -----------------------------------------

KING = {
    "name": "skeleton_king",
    "uuid": 0x9a,
    "skin": 128,
    "origins": {"Torso": (0, 17, 0), "Head": (0, 36, 0), "ArmR": (9.5, 34, 0), "ArmL": (-9.5, 34, 0),
                "LegR": (3, 17, 0), "LegL": (-3, 17, 0)},
    "cubes": [
        ("robe", "Torso", (-5.5, 11, -2.5), (5.5, 20, 2.5), robe(101, 2)),
        ("spine", "Torso", (-1.5, 20, -1.5), (1.5, 25, 1.5), spine(102)),
        ("ribcage", "Torso", (-7, 25, -3.5), (7, 36, 3.5), ribcage(103)),
        ("cape", "Torso", (-7, 13, 3.5), (7, 35, 4.5), robe(104, 2)),
        ("skull", "Head", (-5, 36, -5), (5, 45, 5), king_skull(105)),
        ("crown", "Head", (-5.5, 44, -5.5), (5.5, 46, 5.5), crown_band(106)),
        ("crown_spike_nw", "Head", (-5.5, 46, -5.5), (-3.5, 48, -3.5), paletted((GOLD, GOLD_DARK), 107)),
        ("crown_spike_ne", "Head", (3.5, 46, -5.5), (5.5, 48, -3.5), paletted((GOLD, GOLD_DARK), 107)),
        ("crown_spike_sw", "Head", (-5.5, 46, 3.5), (-3.5, 48, 5.5), paletted((GOLD, GOLD_DARK), 107)),
        ("crown_spike_se", "Head", (3.5, 46, 3.5), (5.5, 48, 5.5), paletted((GOLD, GOLD_DARK), 107)),
        ("crown_spike_front", "Head", (-1, 46, -5.5), (1, 49, -4.5), paletted((GOLD, GOLD_DARK), 108)),
        ("pauldron_right", "ArmR", (7.5, 32, -3), (12, 36, 3), paletted((GOLD, GOLD, GOLD_DARK), 109)),
        ("arm_right", "ArmR", (8, 19, -1.5), (11, 33, 1.5), limb(110)),
        ("club_shaft", "ArmR", (8.5, 7, -1), (10.5, 19, 1), limb(111)),
        ("club_head", "ArmR", (7.5, 1, -2), (11.5, 7, 2), paletted((BONE, BONE_SHADE, BONE_DARK), 112)),
        ("pauldron_left", "ArmL", (-12, 32, -3), (-7.5, 36, 3), paletted((GOLD, GOLD, GOLD_DARK), 109)),
        ("arm_left", "ArmL", (-11, 19, -1.5), (-8, 33, 1.5), limb(110)),
        ("leg_right", "LegR", (1.5, 2, -1.5), (4.5, 17, 1.5), limb(113)),
        ("foot_right", "LegR", (1, 0, -3), (5, 2, 1.5), paletted((BONE_SHADE, BONE_DARK), 114)),
        ("leg_left", "LegL", (-4.5, 2, -1.5), (-1.5, 17, 1.5), limb(113)),
        ("foot_left", "LegL", (-5, 0, -3), (-1, 2, 1.5), paletted((BONE_SHADE, BONE_DARK), 114)),
    ],
}


# ---- clips ---------------------------------------------------------------------------------------

def king_clips():
    idle = Clip("idle", 3.0, "loop", 1)
    # A heavy, regal stand: the chest heaves slowly, the crowned skull turns to survey, the club hangs.
    idle.pos("Torso", [(0, v()), (1.5, v(0, 0.6)), (3.0, v())])
    idle.rot("Torso", [(0, v(3, 0, 0)), (0.75, v(4, 0, 1)), (1.5, v(3, 0, 0)), (2.25, v(4, 0, -1)), (3.0, v(3, 0, 0))])
    idle.rot("Head", [(0, v()), (0.9, v(-3, 16, 0)), (1.5, v()), (2.2, v(3, -14, 0)), (3.0, v())])
    idle.rot("ArmR", [(0, v(-6, 0, 4)), (1.5, v(0, 0, 6)), (3.0, v(-6, 0, 4))])
    idle.rot("ArmL", [(0, v(-4, 0, -4)), (1.5, v(2, 0, -6)), (3.0, v(-4, 0, -4))])
    t = [0, 0.35, 0.7, 1.05, 1.4]
    walk = Clip("walk", 1.4, "loop", 2)
    # A slow, stomping stride: the legs swing, the left arm swings against them, the club arm barely
    # moves under its weight, the body bobs deep at each footfall.
    walk.pos("Torso", [(0, v(0, -0.8)), (0.35, v(0, 0.5)), (0.7, v(0, -0.8)), (1.05, v(0, 0.5)), (1.4, v(0, -0.8))])
    walk.rot("Torso", [(0, v(4, 7, 0)), (0.35, v(3, 0, 2)), (0.7, v(4, -7, 0)), (1.05, v(3, 0, -2)), (1.4, v(4, 7, 0))])
    walk.rot("Head", [(0, v(0, -5, 0)), (0.7, v(0, 5, 0)), (1.4, v(0, -5, 0))])
    walk.rot("ArmR", cycle(t, [-12, -2, 10, 2, -12], lambda x: v(x, 0, 6)))
    walk.rot("ArmL", cycle(t, [24, 2, -24, -2, 24], lambda x: v(x, 0, -5)))
    walk.rot("LegR", cycle(t, [22, 2, -22, -2, 22], lambda x: v(x)))
    walk.rot("LegL", cycle(t, [-22, -2, 22, 2, -22], lambda x: v(x)))
    slam = Clip("slam", 1.55, "once", 3)
    # The ground strike: the club heaved up in both hands straight over the crown (centered, the free hand on the
    # haft), the body rising onto its toes and shivering through a long held beat, then smashed down in front at the
    # impact (1.05 s) with the whole body folding after it, a rest at the bottom and a slow heave back.
    slam.pos("Torso", [(0, v()), (0.4, v(0, 1.4)), (0.62, v(0, 1.8)), (0.75, v(0, 1.6)), (0.88, v(0, 1.9)),
                       (0.97, v(0, 2.0)), (1.05, v(0, -2.8)), (1.22, v(0, -2.4)), (1.55, v())])
    slam.rot("Torso", [(0, v(3, 0, 0)), (0.4, v(-16, 0, 0)), (0.62, v(-19, 0, 1.5)), (0.75, v(-18, 0, -1.5)),
                       (0.88, v(-20, 0, 1.5)), (0.97, v(-21, 0, 0)), (1.05, v(30, 0, 0)), (1.22, v(27, 0, 0)),
                       (1.55, v(3, 0, 0))])
    slam.rot("Head", [(0, v()), (0.4, v(-14, 0, 0)), (0.97, v(-20, 0, 0)), (1.05, v(-18, 0, 0)), (1.22, v(-14, 0, 0)),
                      (1.55, v())])
    slam.rot("ArmR", [(0, v(-6, 0, 4)), (0.4, v(-172, 0, 8)), (0.62, v(-176, 0, 8)), (0.75, v(-172, 0, 8)),
                      (0.88, v(-177, 0, 8)), (0.97, v(-180, 0, 8)), (1.05, v(-58, 0, 6)), (1.22, v(-50, 0, 6)),
                      (1.55, v(-6, 0, 4))])
    slam.rot("ArmL", [(0, v(-4, 0, -4)), (0.4, v(-172, 0, -8)), (0.62, v(-176, 0, -8)), (0.75, v(-172, 0, -8)),
                      (0.88, v(-177, 0, -8)), (0.97, v(-180, 0, -8)), (1.05, v(-58, 0, -6)), (1.22, v(-50, 0, -6)),
                      (1.55, v(-4, 0, -4))])
    slam.rot("LegR", [(0, v()), (0.4, v(-4)), (1.05, v(20)), (1.22, v(16)), (1.55, v())])
    slam.rot("LegL", [(0, v()), (0.4, v(6)), (1.05, v(-12)), (1.22, v(-10)), (1.55, v())])
    slam.event(1.05, "impact")
    volley = Clip("volley", 1.15, "once", 4)
    # The bone throw, the whirlwind's wind-up mirrored onto the free arm: a half crouch twisted away, the left arm
    # wound far back round the side with a handful of bones, held with a shiver, then swept out wide and forward,
    # flinging them at the release (0.8 s), the body untwisting into the throw, then a settle. The club arm stays low.
    volley.pos("Torso", [(0, v()), (0.35, v(0, -1.4)), (0.7, v(0, -1.6)), (0.8, v(0, -0.6)), (1.15, v())])
    volley.rot("Torso", [(0, v(3, 0, 0)), (0.35, v(12, -60, 0)), (0.5, v(12, -63, 0)), (0.6, v(12, -59, 0)),
                         (0.7, v(13, -64, 0)), (0.8, v(8, 30, 0)), (0.95, v(6, 22, 0)), (1.15, v(3, 0, 0))])
    volley.rot("Head", [(0, v()), (0.35, v(-8, 40, 0)), (0.7, v(-8, 44, 0)), (0.8, v(2, -14, 0)), (1.15, v())])
    volley.rot("ArmL", [(0, v(-4, 0, -4)), (0.35, v(-20, -40, -80)), (0.5, v(-22, -42, -84)), (0.6, v(-19, -40, -80)),
                        (0.7, v(-23, -43, -86)), (0.8, v(-88, 30, -40)), (0.95, v(-80, 24, -36)), (1.15, v(-4, 0, -4))])
    volley.rot("ArmR", [(0, v(-6, 0, 4)), (0.35, v(10, 0, 14)), (0.8, v(-10, 0, 8)), (1.15, v(-6, 0, 4))])
    volley.rot("LegR", [(0, v()), (0.35, v(20)), (0.7, v(22)), (0.8, v(-10)), (1.15, v())])
    volley.rot("LegL", [(0, v()), (0.35, v(-26)), (0.7, v(-28)), (0.8, v(10)), (1.15, v())])
    volley.event(0.8, "release")
    summon = Clip("summon", 1.6, "once", 8)
    # The summon: the club held out in front in both hands, head bowed over it, the whole body trembling as the
    # call builds, then thrust up high at the summons (1.0 s) as the minions answer, and lowered again.
    summon.pos("Torso", [(0, v()), (0.4, v(0, -0.6)), (0.55, v(0, -0.4)), (0.7, v(0, -0.7)), (0.85, v(0, -0.4)),
                         (0.95, v(0, -0.8)), (1.0, v(0, 1.4)), (1.2, v(0, 1.0)), (1.6, v())])
    summon.rot("Torso", [(0, v(3, 0, 0)), (0.4, v(12, 0, 0)), (0.55, v(13, 0, 2)), (0.7, v(12, 0, -2)),
                         (0.85, v(14, 0, 2)), (0.95, v(13, 0, 0)), (1.0, v(-12, 0, 0)), (1.2, v(-10, 0, 0)),
                         (1.6, v(3, 0, 0))])
    summon.rot("Head", [(0, v()), (0.4, v(22, 0, 0)), (0.95, v(26, 0, 0)), (1.0, v(-24, 0, 0)), (1.2, v(-20, 0, 0)),
                        (1.6, v())])
    summon.rot("ArmR", [(0, v(-6, 0, 4)), (0.4, v(-76, 0, 18)), (0.55, v(-78, 0, 18)), (0.7, v(-75, 0, 18)),
                        (0.85, v(-79, 0, 18)), (0.95, v(-77, 0, 18)), (1.0, v(-150, 0, 8)), (1.2, v(-146, 0, 8)),
                        (1.6, v(-6, 0, 4))])
    summon.rot("ArmL", [(0, v(-4, 0, -4)), (0.4, v(-76, 0, 12)), (0.55, v(-78, 0, 12)), (0.7, v(-75, 0, 12)),
                        (0.85, v(-79, 0, 12)), (0.95, v(-77, 0, 12)), (1.0, v(-140, 0, 6)), (1.2, v(-136, 0, 6)),
                        (1.6, v(-4, 0, -4))])
    summon.rot("LegR", [(0, v()), (0.4, v(0, 0, 6)), (1.6, v())])
    summon.rot("LegL", [(0, v()), (0.4, v(0, 0, -6)), (1.6, v())])
    summon.event(1.0, "summon")
    invoke = Clip("invoke", 1.2, "once", 11)
    # The invocation (the rain, the cage, the roar): both arms raised high and spread wide, the skull thrown back to
    # the sky, a shudder at the call (0.7 s), then the arms come down.
    invoke.pos("Torso", [(0, v()), (0.4, v(0, 0.8)), (0.7, v(0, 1.2)), (0.76, v(0, 0.4)), (1.2, v())])
    invoke.rot("Torso", [(0, v(3, 0, 0)), (0.4, v(-10, 0, 0)), (0.7, v(-14, 0, 0)), (0.76, v(-8, 0, 2)), (1.2, v(3, 0, 0))])
    invoke.rot("Head", [(0, v()), (0.4, v(-20, 0, 0)), (0.7, v(-26, 0, 0)), (0.76, v(-18, 0, 0)), (1.2, v())])
    invoke.rot("ArmR", [(0, v(-6, 0, 4)), (0.4, v(-140, 0, 40)), (0.7, v(-150, 0, 48)), (0.76, v(-136, 0, 40)),
                        (1.2, v(-6, 0, 4))])
    invoke.rot("ArmL", [(0, v(-4, 0, -4)), (0.4, v(-140, 0, -40)), (0.7, v(-150, 0, -48)), (0.76, v(-136, 0, -40)),
                        (1.2, v(-4, 0, -4))])
    invoke.rot("LegR", [(0, v()), (0.4, v(0, 0, 6)), (1.2, v())])
    invoke.rot("LegL", [(0, v()), (0.4, v(0, 0, -6)), (1.2, v())])
    invoke.event(0.7, "summon")
    block_rise = Clip("rise", 1.5, "once", 12)
    # The block rise: the club hauled up behind the right shoulder, the body leaning back, the free arm thrust out
    # straight at the target to point the lines, held with a shiver, then the club driven down point first at the
    # feet at the release (0.95 s), the body folding over it as the ground rises in front, and a slow straighten.
    block_rise.pos("Torso", [(0, v()), (0.4, v(0, 0.8)), (0.85, v(0, 1.0)), (0.95, v(0, -2.4)), (1.15, v(0, -2.0)), (1.5, v())])
    block_rise.rot("Torso", [(0, v(3, 0, 0)), (0.4, v(-12, 18, 0)), (0.55, v(-13, 20, 1.5)), (0.7, v(-12, 18, -1.5)),
                       (0.85, v(-14, 21, 0)), (0.95, v(32, -6, 0)), (1.15, v(28, -4, 0)), (1.5, v(3, 0, 0))])
    block_rise.rot("Head", [(0, v()), (0.4, v(6, -18, 0)), (0.85, v(8, -20, 0)), (0.95, v(-10, 0, 0)), (1.5, v())])
    block_rise.rot("ArmR", [(0, v(-6, 0, 4)), (0.4, v(-200, 0, 22)), (0.55, v(-203, 0, 24)), (0.7, v(-199, 0, 21)),
                      (0.85, v(-204, 0, 24)), (0.95, v(-34, 0, -10)), (1.15, v(-28, 0, -8)), (1.5, v(-6, 0, 4))])
    block_rise.rot("ArmL", [(0, v(-4, 0, -4)), (0.4, v(-88, -10, 10)), (0.85, v(-92, -10, 12)), (0.95, v(-40, 0, -20)),
                      (1.5, v(-4, 0, -4))])
    block_rise.rot("LegR", [(0, v()), (0.4, v(10)), (0.95, v(-14)), (1.15, v(-10)), (1.5, v())])
    block_rise.rot("LegL", [(0, v()), (0.4, v(-14)), (0.95, v(20)), (1.15, v(16)), (1.5, v())])
    block_rise.event(0.95, "release")
    charge = Clip("charge", 0.8, "once", 9)
    # The grave charge's wind-up (plans/COMBAT.md CB-8): the body drops low and leans in, the club drawn back
    # behind the hip and the free arm thrust forward, a shudder, then the rush begins at the release (0.7 s).
    charge.pos("Torso", [(0, v()), (0.35, v(0, -1.6)), (0.7, v(0, -2.0)), (0.8, v(0, -1.2))])
    charge.rot("Torso", [(0, v(3, 0, 0)), (0.35, v(22, 0, 0)), (0.6, v(26, 0, 2)), (0.66, v(26, 0, -2)), (0.8, v(18, 0, 0))])
    charge.rot("Head", [(0, v()), (0.35, v(-20, 0, 0)), (0.8, v(-14, 0, 0))])
    charge.rot("ArmR", [(0, v(-6, 0, 4)), (0.35, v(40, 0, 16)), (0.8, v(30, 0, 12))])
    charge.rot("ArmL", [(0, v(-4, 0, -4)), (0.35, v(-70, 0, -8)), (0.8, v(-60, 0, -8))])
    charge.rot("LegR", [(0, v()), (0.35, v(-24)), (0.8, v(-18))])
    charge.rot("LegL", [(0, v()), (0.35, v(18)), (0.8, v(12))])
    charge.event(0.7, "release")
    whirl = Clip("whirl", 1.45, "once", 10)
    # The whirlwind: a deep crouch with the club wound far back round the side (the tell), held with a coiled shiver,
    # then the whole body spins the club round low at the impact (0.95 s), and a slow rise.
    whirl.pos("Torso", [(0, v()), (0.4, v(0, -2.6)), (0.6, v(0, -2.9)), (0.75, v(0, -2.6)), (0.85, v(0, -3.0)),
                        (0.95, v(0, -2.2)), (1.15, v(0, -1.6)), (1.45, v())])
    whirl.rot("Torso", [(0, v(3, 0, 0)), (0.4, v(18, 70, 0)), (0.6, v(19, 74, 0)), (0.75, v(18, 70, 0)),
                        (0.85, v(20, 76, 0)), (0.9, v(16, -40, 0)), (0.95, v(14, -150, 0)), (1.15, v(10, -180, 0)),
                        (1.45, v(3, -360, 0))])
    whirl.rot("Head", [(0, v()), (0.4, v(-10, -30, 0)), (0.85, v(-12, -34, 0)), (0.95, v(-8, 20, 0)), (1.45, v())])
    whirl.rot("ArmR", [(0, v(-6, 0, 4)), (0.4, v(-20, 40, 80)), (0.6, v(-22, 42, 84)), (0.75, v(-19, 40, 80)),
                       (0.85, v(-23, 43, 86)), (0.95, v(-30, -20, 90)), (1.15, v(-24, 0, 70)), (1.45, v(-6, 0, 4))])
    whirl.rot("ArmL", [(0, v(-4, 0, -4)), (0.4, v(-10, 0, -50)), (0.95, v(-10, 0, -60)), (1.45, v(-4, 0, -4))])
    whirl.rot("LegR", [(0, v()), (0.4, v(-30)), (0.85, v(-32)), (1.15, v(-20)), (1.45, v())])
    whirl.rot("LegL", [(0, v()), (0.4, v(24)), (0.85, v(26)), (1.15, v(16)), (1.45, v())])
    whirl.event(0.95, "impact")
    spawn = Clip("spawn", 1.4, "once", 7)
    # Rises out of the altar floor: every top-level group starts 24 px down and climbs, arms reaching up
    # out of the ground, a stagger once it stands, then the regal stance.
    rise = [(0, v(0, -24)), (0.8, v(0, -4)), (1.05, v(0, 0.8)), (1.2, v(0, -0.3)), (1.4, v())]
    spawn.pos("Torso", rise)
    spawn.pos("LegR", rise)
    spawn.pos("LegL", rise)
    spawn.rot("Torso", [(0, v(-14, 0, 0)), (0.8, v(-8, 0, 0)), (1.05, v(6, 0, 0)), (1.4, v(3, 0, 0))])
    spawn.rot("Head", [(0, v(-24, 0, 0)), (0.8, v(-16, 0, 0)), (1.2, v(4, 0, 0)), (1.4, v())])
    spawn.rot("ArmR", [(0, v(-160, 0, 20)), (0.8, v(-120, 0, 24)), (1.2, v(-20, 0, 8)), (1.4, v(-6, 0, 4))])
    spawn.rot("ArmL", [(0, v(-160, 0, -20)), (0.8, v(-120, 0, -24)), (1.2, v(-20, 0, -8)), (1.4, v(-4, 0, -4))])
    hurt, death = hell.common_clips(heavy=True)[:2]
    return [idle, walk, slam, volley, summon, invoke, block_rise, charge, whirl, hurt, death, spawn]


# ---- outputs -------------------------------------------------------------------------------------

def outputs():
    text = hell.inline_number_arrays(json.dumps(hell.project(KING, king_clips()), indent=4)) + "\n"
    return [
        (os.path.join(hell.ENTITY_DIR, "skeleton_king.bbmodel"), text.encode("utf-8"), True),
        (os.path.join(hell.ENTITY_DIR, "skeleton_king.png"), hell.skin(KING), False),
    ]


if __name__ == "__main__":
    hell.main(outputs)
