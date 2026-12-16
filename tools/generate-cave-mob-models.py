"""Deterministic generator of the cave mobs' models and skins.

Writes, under OpenGLTest/assets:
  models/entity/shardling.bbmodel + shardling.png    the crystal caves' shard caster (CB-4)
  models/entity/sporeling.bbmodel + sporeling.png    the fungal caves' spore walker
  models/entity/magmaborn.bbmodel + magmaborn.png    the magma-touched deep's burning brute

The rig, UV, PNG, JSON and clip machinery is the hell mobs' generator's (tools/generate-hell-mob-models.py),
loaded from that file like the sky mobs' generator loads it, so every script writes its projects the same
way: no randomness and no image library, every shade picked from a small hand-picked palette by an integer
hash of the texel, so re-running reproduces every file byte for byte. Run from the repo root:
    python -I tools/generate-cave-mob-models.py           (writes the six files)
    python -I tools/generate-cave-mob-models.py --check   (exit 1 if any file differs)

Rig contract (EntityContract.RequireHumanoid): all three carry the groups Torso, Head, ArmL, ArmR, LegL and
LegR, with Head and the arms nested under Torso and the legs at the top level; the model faces -Z, units are
pixels (16 px = 1 block) with the feet on y = 0. Group origins are absolute pivots.

Clip contract: every model has idle, walk and the shared hurt, death and spawn. The shardling's "throw" (its
cast) carries the "release" event; the sporeling's "melee" (its spore burst) and the magmaborn's "melee" (its
haymaker) carry "impact" (Shardling, Sporeling and Magmaborn ValidateContent). The event times pace the
attacks.

Sign convention (BbmodelLoader.ReadAnimations): a rotation (x, y, z) in degrees maps to engine Euler
(-x, -y, z). For limbs a NEGATIVE x raises a hanging limb forward and a positive x swings it back; for the
torso and head a positive x leans forward. About z a positive angle lifts the right arm (+X) out to the side
and swings the left one in. Position keys are in pixels, y up.

Carved edges and split basalt use the shared hell painters alongside the sporeling palette.
"""
import importlib.util
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

Clip, v, cycle = hell.Clip, hell.v, hell.cycle


# ---- painters: (face, x, y, w, h, ax, ay) -> rgb, every shade from a small palette ------------------

def cracked(rock, crack, glow, seed):
    """Cooled rock split by glowing cracks: dashed diagonal lines, the crack's hot core every few texels."""
    def paint(face, x, y, w, h, ax, ay):
        if (ax + ay) % 6 == 0 and hell.hash2(ax // 3, ay // 3, seed) % 3 == 0:
            return glow if hell.hash2(ax, ay, seed + 1) % 3 == 0 else crack
        return rock(face, x, y, w, h, ax, ay)
    return paint


# ---- the three rigs: cubes as (name, bone, from, to, painter) -------------------------------------

VIOLET = hell.palette("24183f 432866 643e99 8855c1 af7aea d5abff")
DEEP = hell.carved(VIOLET[:4])
AMETHYST = hell.carved(VIOLET[1:5])
LILAC = hell.carved(VIOLET[2:])
CRYSTAL = hell.palette("85a0ea a5c5ff c8e1ff e5f6ff ffffff")
ICE = hell.carved(CRYSTAL[:4])
LIGHT = hell.carved(CRYSTAL[1:])
SHARDLING = {
    "shapes": {
        "breast": (0.58, 1.16), "prism": (1, 1, 45), "spire": (1, 0.6),
        "tip": (1, 0), "fan": (1, 0.65, -22.5, 0, 0), "cap": (1, 0, -22.5, 0, 0),
        "prong": (1, 0, -45, 0, 0), "shardlet": (1, 0, -22.5, 0, 0),
        "thorn": (1, 0, -45, 0, 0), "pauldron": (0.65, 1.1),
        "shard": (0.55, 1), "claw": (0, 1), "knee": (1, 1, 45),
        "shin": (0.54, 1), "cheek": (0.25, 1), "wrist": (1, 0.65),
    },
    "name": "shardling",
    "uuid": 0xa0,
    "skin": 128,
    "origins": {"Torso": (0, 12, 0), "Head": (0, 22, 0), "ArmR": (5, 21, 0), "ArmL": (-5, 21, 0),
                "LegR": (1.75, 12, 0), "LegL": (-1.75, 12, 0)},
    "cubes": [
        ("stem", "Torso", (-2, 12, -1.5), (2, 20, 1.5), DEEP),
        ("breast", "Torso", (-3.5, 17, -2), (3.5, 22, 2), AMETHYST),
        ("prism", "Torso", (-1.5, 17, -2.6), (1.5, 21, -1.1), ICE),
        ("point", "Torso", (-0.6, 15, -2.4), (0.6, 17, -1.5), LILAC),
        ("mask", "Head", (-3, 22, -3), (3, 28, 2), DEEP),
        *hell.pair("eye", "Head", (0.6, 24.5, -3.3), (2.3, 26, -3), LIGHT),
        *hell.pair("cheek", "Head", (2.5, 23, -3.5), (3.5, 27, 1), AMETHYST),
        ("crown", "Head", (-3.2, 27, -3.5), (3.2, 29, 2.5), LILAC),
        ("spire", "Head", (-1, 28, -3.8), (1, 31, -0.5), ICE),
        ("tip", "Head", (-0.5, 31, -3), (0.5, 32, -1), LIGHT),
        *hell.pair("fan", "Torso", (2, 20, 2), (4, 27, 4), LILAC),
        *hell.pair("cap", "Torso", (4.8, 26.2, 2.2), (6.4, 30, 3.8), ICE),
        *hell.pair("arm", "Arm", (4, 13, -1), (6, 21, 1), DEEP),
        *hell.pair("pauldron", "Arm", (2.9, 19, -2), (7, 23, 2), LILAC),
        *hell.pair("thorn", "Arm", (4.5, 22, -1.5), (7, 27, 1.5), ICE),
        *hell.pair("wrist", "Arm", (3.5, 12, -2), (6.5, 16, 2), AMETHYST),
        *hell.pair("shard", "Arm", (4, 9, -1.5), (6, 12, 1.5), ICE),
        *hell.pair("claw", "Arm", (4.5, 8, -1), (5.5, 9, 1), LIGHT),
        *hell.pair("leg", "Leg", (0.7, 2.2, -1), (2.8, 12, 1), DEEP),
        *hell.pair("shin", "Leg", (0.4, 2, -1.6), (3.1, 7, 1.6), AMETHYST),
        *hell.pair("knee", "Leg", (1, 6, -2), (2.5, 8, -1), LILAC),
        *hell.pair("foot", "Leg", (0.5, 0, -2.5), (3, 2, 1.5), LILAC),
        *hell.pair("prong", "Torso", (3.5, 23, 2.3), (5, 29, 3.7), AMETHYST),
        *hell.pair("facet", "Arm", (4, 13, -2.2), (5, 16, -1), LILAC),
        *hell.pair("shardlet", "Head", (1.5, 28, -2), (3.3, 31.5, 1), ICE),
    ],
}

JADE = hell.palette("102933 174649 1b6964 259678 56c998 90f8bd daffdc")
BARK = hell.palette("2d1a28 513034 85503a af764d d79e6c edc998 ffe9c2")
STEM = hell.surface(BARK[1:6], grain=2)
ROOT = hell.surface(BARK[:5], grain=2)
GILLS = hell.surface(BARK[2:], hell.sides(["2323323223233232", "1212312112122121", "0101201001011010"]))
VEIL = hell.surface(JADE, hell.sides(["444343443434", "323232323232", "213122132212", "102011021101"]))
FACE = hell.surface(BARK[:5] + JADE[3:], {"north": [
    "00000000000000", "11111100111111", "21000111100012", "11077011077011",
    "11086011086011", "21066011066012", "32100122100123", "32221111112223",
    "23322100122332", "12222222222221", "01111111111110",
]})


BARK_GRAIN = hell.surface(BARK[1:6], hell.sides([
    "1011120112111101", "1111121122111211", "1221222132122211", "1321222331223321",
    "1321332331223321", "1221332322123321", "1212332322123221", "1312332322133211",
    "1312322232132121", "2312312233122122", "2322312333221222", "2322212333321232",
    "2322112333221232", "2322122332221232", "1221122322211121", "1110111211101011",
]))
FRECKLES = hell.surface(JADE, hell.sides([
    "3333333433333333333333333334333", "3334433333333555333333333333333",
    "3356653333335666533334433345533", "2356653322335666533256522356653",
    "2235522355233555222256522355522", "1222222255222222222222222222221",
    "1111111111111111111111111111111",
]))


def cap(face, x, y, w, h, ax, ay):
    """Mint freckles on a dark lip, with larger, irregular rings of spots on the crown."""
    if face == "down":
        return GILLS(face, x, y, w, h, ax, ay)
    if face != "up" and w > 20:
        return FRECKLES(face, x, y, w, h, ax, ay)
    band = y // 6
    cell, u = divmod(x + 3 * (band % 2), 8)
    seed = hell.hash2(cell, band, w)
    dx, dy = abs(u - 3 - seed % 3), abs(y % 6 - 2 - seed // 3 % 2)
    if dx + dy <= 1 + (seed // 5) % 2 and dx < 3 and dy < 2:
        return JADE[6 if dx + dy <= 1 else 5]
    if face != "up" and y >= h - 2:
        return JADE[1 if y == h - 1 else 2]
    return JADE[3 + (face == "up") - (hell.hash2(x // 3, y // 2) % 4 == 0)]


SPORELING = {
    "name": "sporeling", "uuid": 0xa4, "skin": 224, "texels_per_unit": 2,
    "origins": {"Torso": (0, 7, 0), "Head": (0, 15, 0), "ArmR": (5, 14, 0), "ArmL": (-5, 14, 0),
                "LegR": (2, 7, 0), "LegL": (-2, 7, 0)},
    "shapes": {
        "stalk": (1.12, 0.76), "ruff": (1.17, 0.68), "head": (0.83, 1),
        "gills": (0.62, 1), "cap": (1, 0.75), "crown": (1, 0.56),
        "arm": (1.18, 0.7, 22.5, 0, 1), "hand": (0.76, 1.05),
        "root": (1.1, 0.72), "toe": (1, 0.7), "bud": (1, 0.63, -22.5),
        "sprout": (1, 0.65, -22.5), "button": (1, 0.56, 22.5), "frill": (0.52, 1, 22.5, 0, 1),
    },
    "cubes": [
        ("stalk", "Torso", (-4, 5.6, -3.2), (4, 15, 3.2), BARK_GRAIN),
        ("ruff", "Torso", (-4.6, 12, -3.8), (4.6, 15.4, 3.8), VEIL),
        *hell.pair("frill", "Torso", (1, 10, -4.1), (3, 13, -2.5), VEIL),
        ("head", "Head", (-3.5, 14.5, -3.8), (3.5, 20, 3.2), FACE),
        ("gills", "Head", (-7, 19, -6.7), (7, 20.6, 6.7), GILLS),
        ("cap", "Head", (-7.75, 20.5, -7.25), (7.75, 23.6, 7.25), cap),
        ("crown", "Head", (-5.85, 23.52, -5.5), (5.85, 26, 5.5), cap),
        ("shoot", "Torso", (-5.4, 12.8, 0), (-3.9, 16.5, 1.4), STEM),
        ("button", "Torso", (-6.75, 15.7, -1.4), (-2.7, 17.6, 2.6), cap),
        ("sprout", "Head", (3.4, 23.4, 0), (4.8, 26.5, 1.4), STEM),
        ("bud", "Head", (3, 25.6, -1), (6.5, 27.25, 2.5), cap),
        *hell.pair("arm", "Arm", (3.65, 8, -1.5), (6.65, 14, 1.5), BARK_GRAIN),
        *hell.pair("hand", "Arm", (5.5, 5, -2), (9, 9, 2), ROOT),
        *hell.pair("root", "Leg", (0.35, 0, -2), (3.65, 7, 2), ROOT),
        *hell.pair("toe", "Leg", (0.15, 0, -3), (3.9, 2.6, -0.5), STEM),
    ],
}

ROCK = hell.palette("161320 2d242e 483942 655454 87716a ad9080")
MOLTEN = hell.palette("c93e13 f36a14 ff981a ffc636 fff184")
COAL = hell.carved(ROCK[:4])
BASALT = cracked(hell.carved(ROCK[1:5]), MOLTEN[0], MOLTEN[2], 22)
ASH = hell.carved(ROCK[2:])
LAVA = hell.carved(MOLTEN[:4])
HEAT = hell.carved(MOLTEN[1:])
MAGMABORN = {
    "shapes": {
        "heart": (0.22, 1), "furnace": (0.65, 1), "rib": (1, 1, 22.5), "chin": (0.7, 1),
        "tooth": (0, 1), "cap": (1, 0.74), "shoulder": (0.83, 1.12),
        "crag": (1, 0.35, -22.5, 0, 0), "stack": (1, 0.6, -22.5, 0, 0),
        "vent": (1, 0.83, 22.5, 0, 0), "caldera": (1, 1, 22.5),
        "forearm": (1, 0.7), "knuckle": (0.6, 1), "digit": (0.6, 1),
        "knee": (0.7, 1), "foot": (1, 0.77), "ledge": (1, 1, -22.5),
    },
    "name": "magmaborn",
    "uuid": 0xa8,
    "skin": 128,
    "origins": {"Torso": (0, 12, 0), "Head": (0, 26, -1), "ArmR": (10.5, 25, 0), "ArmL": (-10.5, 25, 0),
                "LegR": (4, 12, 0), "LegL": (-4, 12, 0)},
    "cubes": [
        ("waist", "Torso", (-6, 11, -3), (6, 19, 3), COAL),
        ("flow", "Torso", (-6.3, 15, -3.3), (6.3, 17, 3.3), LAVA),
        ("chest", "Torso", (-8, 17, -4), (8, 26, 4), BASALT),
        ("furnace", "Torso", (-4, 18, -5), (4, 25, -4), LAVA),
        ("heart", "Torso", (-2.3, 17.8, -5.6), (2.3, 23.8, -4.4), HEAT),
        *hell.pair("rib", "Torso", (2, 19, -5.6), (7, 21, -3.8), COAL),
        *hell.pair("ledge", "Torso", (3, 22, -5.4), (8, 26, -4), ASH),
        ("chin", "Head", (-3, 23, -8), (3, 25, -5.4), BASALT),
        ("maw", "Head", (-2.5, 24.9, -7.6), (2.5, 26, -6), LAVA),
        ("skull", "Head", (-4, 25, -7), (4, 30, 0), COAL),
        *hell.pair("eye", "Head", (0.5, 27, -7.5), (3.5, 28, -7), HEAT),
        ("cap", "Head", (-4.5, 28, -8), (4.5, 31, 0.5), BASALT),
        ("vent", "Torso", (-6, 25, 1), (-2, 34, 5), COAL),
        ("caldera", "Torso", (-8.95, 33.1, 1.5), (-5.95, 33.65, 4.5), LAVA),
        ("stack", "Torso", (1, 25, 2), (5, 33, 6), BASALT),
        *hell.pair("arm", "Arm", (8.5, 10.2, -2.5), (12.5, 25, 2.5), LAVA),
        *hell.pair("shoulder", "Arm", (8, 20, -4), (15, 27, 4), COAL),
        *hell.pair("crag", "Arm", (9, 25.5, -3), (14, 30.5, 2), ASH),
        *hell.pair("tricep", "Arm", (8, 16, -3), (13, 19, 3), BASALT),
        *hell.pair("forearm", "Arm", (7.5, 10, -4), (14.5, 15, 4), ASH),
        *hell.pair("palm", "Arm", (7.5, 5.2, -3.5), (14.5, 9.8, 3.5), LAVA),
        *hell.pair("knuckle", "Arm", (10, 4, -4.5), (12, 10, -3), COAL),
        *hell.pair("digit", "Arm", (12.5, 5, -4.3), (15, 11, -3), BASALT),
        *hell.pair("thumb", "Arm", (7, 6, -4.2), (9.5, 11, -2), COAL),
        *hell.pair("heel", "Arm", (7, 5, 0), (15, 10, 4), COAL),
        *hell.pair("leg", "Leg", (1.5, 2, -2.5), (6.5, 12, 2.5), COAL),
        *hell.pair("seam", "Leg", (1, 4, -3), (7, 6, 3), LAVA),
        *hell.pair("knee", "Leg", (1, 6, -3.5), (7, 10, 3), BASALT),
        *hell.pair("foot", "Leg", (0.7, 0, -4.5), (7.3, 5, 3.5), BASALT),
        *hell.pair("tooth", "Head", (1.5, 25.5, -7.8), (2.4, 26.5, -7), BASALT),
        *hell.pair("split", "Arm", (11, 21, -4.6), (12, 24, -3), LAVA),
        *hell.pair("vein", "Arm", (12, 23, -4.6), (14, 24, -3), LAVA),
    ],
}


# ---- clips ---------------------------------------------------------------------------------------

def shardling_clips(windup_roll=20):
    idle = Clip("idle", 2.2, "loop", 1)
    # A brittle hover of a stance: the body sways, the shard hands drift, the head tilts to listen.
    idle.pos("Torso", [(0, v()), (1.1, v(0, 0.4)), (2.2, v())])
    idle.rot("Torso", [(0, v()), (0.55, v(0, 5, 2)), (1.1, v()), (1.65, v(0, -5, -2)), (2.2, v())])
    idle.rot("Head", [(0, v()), (0.7, v(4, 10, 6)), (1.1, v()), (1.6, v(2, -10, -6)), (2.2, v())])
    idle.rot("ArmR", [(0, v(-20, 0, 8)), (1.1, v(-28, 0, 12)), (2.2, v(-20, 0, 8))])
    idle.rot("ArmL", [(0, v(-20, 0, -8)), (1.1, v(-28, 0, -12)), (2.2, v(-20, 0, -8))])
    t = [0, 0.25, 0.5, 0.75, 1.0]
    walk = Clip("walk", 1.0, "loop", 2)
    # Quick, stiff strides: the arms swing short and the spikes on the back rock with the shoulders.
    walk.pos("Torso", [(0, v(0, 0.2)), (0.25, v(0, 0.7)), (0.5, v(0, 0.2)), (0.75, v(0, 0.7)), (1.0, v(0, 0.2))])
    walk.rot("Torso", [(0, v(4, 6, 0)), (0.25, v(3, 0, 2)), (0.5, v(4, -6, 0)), (0.75, v(3, 0, -2)), (1.0, v(4, 6, 0))])
    walk.rot("ArmR", cycle(t, [-26, -8, 14, -8, -26], lambda x: v(x, 0, 8)))
    walk.rot("ArmL", cycle(t, [14, -8, -26, -8, 14], lambda x: v(x, 0, -8)))
    walk.rot("LegR", cycle(t, [24, 3, -24, -3, 24], lambda x: v(x)))
    walk.rot("LegL", cycle(t, [-24, -3, 24, 3, -24], lambda x: v(x)))
    cast = Clip("throw", 0.7, "once", 3)
    # Raises the right shard hand high behind the head, the body arching back, then flings it forward at
    # the release (0.4 s) with the body snapping into the throw, and settles.
    cast.rot("Torso", [(0, v()), (0.22, v(-12, 18, 0)), (0.34, v(-14, 16, 0)), (0.4, v(14, -12, 0)), (0.55, v(8, -6, 0)), (0.7, v())])
    cast.rot("Head", [(0, v()), (0.22, v(-6, -14, 0)), (0.4, v(6, 10, 0)), (0.7, v())])
    cast.rot("ArmR", [(0, v(-20, 0, 8)), (0.22, v(-160, 0, windup_roll)), (0.34, v(-172, 0, windup_roll + 4)), (0.4, v(-80, 0, 2)), (0.55, v(-60, 0, 4)), (0.7, v(-20, 0, 8))])
    cast.rot("ArmL", [(0, v(-20, 0, -8)), (0.22, v(-70, 0, -14)), (0.4, v(-40, 0, -18)), (0.7, v(-20, 0, -8))])
    cast.rot("LegR", [(0, v()), (0.22, v(8)), (0.4, v(-10)), (0.7, v())])
    cast.rot("LegL", [(0, v()), (0.22, v(-8)), (0.4, v(12)), (0.7, v())])
    cast.event(0.4, "release")
    return [idle, walk, cast] + hell.common_clips(heavy=False)


def sporeling_clips():
    idle = Clip("idle", 2.0, "loop", 1)
    # A sleepy bob: the whole body sinks and swells like breathing, the cap rocking a little behind it.
    idle.pos("Torso", [(0, v()), (1.0, v(0, -0.6)), (2.0, v())])
    idle.rot("Head", [(0, v()), (0.5, v(4, 0, 4)), (1.0, v()), (1.5, v(4, 0, -4)), (2.0, v())])
    idle.rot("ArmR", [(0, v(0, 0, 6)), (1.0, v(-6, 0, 10)), (2.0, v(0, 0, 6))])
    idle.rot("ArmL", [(0, v(0, 0, -6)), (1.0, v(-6, 0, -10)), (2.0, v(0, 0, -6))])
    t = [0, 0.3, 0.6, 0.9, 1.2]
    walk = Clip("walk", 1.2, "loop", 2)
    # A waddle: short legs, the body rolling side to side and the cap rocking against it.
    walk.pos("Torso", [(0, v(0, -0.3)), (0.3, v(0, 0.4)), (0.6, v(0, -0.3)), (0.9, v(0, 0.4)), (1.2, v(0, -0.3))])
    walk.rot("Torso", [(0, v(0, 0, 6)), (0.3, v(2)), (0.6, v(0, 0, -6)), (0.9, v(2)), (1.2, v(0, 0, 6))])
    walk.rot("Head", [(0, v(0, 0, -5)), (0.3, v()), (0.6, v(0, 0, 5)), (0.9, v()), (1.2, v(0, 0, -5))])
    walk.rot("ArmR", cycle(t, [-18, -4, 18, 4, -18], lambda x: v(x, 0, 10)))
    walk.rot("ArmL", cycle(t, [18, 4, -18, -4, 18], lambda x: v(x, 0, -10)))
    walk.rot("LegR", cycle(t, [26, 3, -26, -3, 26], lambda x: v(x)))
    walk.rot("LegL", cycle(t, [-26, -3, 26, 3, -26], lambda x: v(x)))
    burst = Clip("melee", 0.8, "once", 4)
    # Squats down and hugs itself, the cap pulled low, then springs up and throws the arms wide as the cap
    # puffs its spores at the impact (0.42 s), and settles.
    burst.pos("Torso", [(0, v()), (0.28, v(0, -2.2)), (0.38, v(0, -2.4)), (0.42, v(0, 1.6)), (0.55, v(0, 0.8)), (0.8, v())])
    burst.rot("Torso", [(0, v()), (0.28, v(14, 0, 0)), (0.38, v(16, 0, 0)), (0.42, v(-10, 0, 0)), (0.55, v(-6, 0, 0)), (0.8, v())])
    burst.rot("Head", [(0, v()), (0.28, v(16)), (0.42, v(-18)), (0.55, v(-10)), (0.8, v())])
    burst.rot("ArmR", [(0, v()), (0.28, v(-60, -30, -10)), (0.38, v(-64, -34, -12)), (0.42, v(-20, 0, 80)), (0.55, v(-14, 0, 60)), (0.8, v())])
    burst.rot("ArmL", [(0, v()), (0.28, v(-60, 30, 10)), (0.38, v(-64, 34, 12)), (0.42, v(-20, 0, -80)), (0.55, v(-14, 0, -60)), (0.8, v())])
    burst.rot("LegR", [(0, v()), (0.28, v(-20)), (0.42, v(6)), (0.8, v())])
    burst.rot("LegL", [(0, v()), (0.28, v(-20)), (0.42, v(6)), (0.8, v())])
    burst.event(0.42, "impact")
    return [idle, walk, burst] + hell.common_clips(heavy=False)


def magmaborn_clips():
    idle = Clip("idle", 3.0, "loop", 1)
    # A smoldering hulk: slow heaving breaths, the heavy fists swaying, the head swinging low.
    idle.pos("Torso", [(0, v()), (1.5, v(0, 0.8)), (3.0, v())])
    idle.rot("Torso", [(0, v(10, 0, 0)), (0.75, v(12, 0, 1.5)), (1.5, v(10, 0, 0)), (2.25, v(12, 0, -1.5)), (3.0, v(10, 0, 0))])
    idle.rot("Head", [(0, v(-10)), (1.0, v(-8, 14, 0)), (1.5, v(-10)), (2.2, v(-8, -12, 0)), (3.0, v(-10))])
    idle.rot("ArmR", [(0, v(-6, 0, 5)), (1.5, v(2, 0, 8)), (3.0, v(-6, 0, 5))])
    idle.rot("ArmL", [(0, v(-6, 0, -5)), (1.5, v(2, 0, -8)), (3.0, v(-6, 0, -5))])
    t = [0, 0.35, 0.7, 1.05, 1.4]
    walk = Clip("walk", 1.4, "loop", 2)
    # A grinding stomp: a deep drop on each footfall, the shoulders rolling and the fists dragging.
    walk.pos("Torso", [(0, v(0, -1.0)), (0.35, v(0, 0.6)), (0.7, v(0, -1.0)), (1.05, v(0, 0.6)), (1.4, v(0, -1.0))])
    walk.rot("Torso", [(0, v(12, 9, 0)), (0.35, v(10, 0, 3)), (0.7, v(12, -9, 0)), (1.05, v(10, 0, -3)), (1.4, v(12, 9, 0))])
    walk.rot("Head", [(0, v(-10, -7, 0)), (0.35, v(-8)), (0.7, v(-10, 7, 0)), (1.05, v(-8)), (1.4, v(-10, -7, 0))])
    walk.rot("ArmR", cycle(t, [-26, -3, 26, 3, -26], lambda x: v(x, 0, 7)))
    walk.rot("ArmL", cycle(t, [26, 3, -26, -3, 26], lambda x: v(x, 0, -7)))
    walk.rot("LegR", cycle(t, [24, 3, -24, -3, 24], lambda x: v(x)))
    walk.rot("LegL", cycle(t, [-24, -3, 24, 3, -24], lambda x: v(x)))
    walk.pos("LegR", [(0, v()), (0.7, v()), (1.05, v(0, 1.6)), (1.4, v())])
    walk.pos("LegL", [(0, v()), (0.35, v(0, 1.6)), (0.7, v()), (1.4, v())])
    punch = Clip("melee", 0.9, "once", 4)
    # A haymaker: the right fist wound far back with the shoulders twisted away, a held beat, then the fist
    # hurled across the front at the impact (0.48 s), the body turning through after it, then a slow recoil.
    punch.rot("Torso", [(0, v(10, 0, 0)), (0.3, v(4, 34, 0)), (0.42, v(4, 38, 0)), (0.48, v(18, -30, 0)), (0.62, v(16, -24, 0)), (0.9, v(10, 0, 0))])
    punch.rot("Head", [(0, v(-10)), (0.3, v(-8, -24, 0)), (0.48, v(-12, 20, 0)), (0.9, v(-10))])
    punch.rot("ArmR", [(0, v()), (0.3, v(-40, 0, 70)), (0.42, v(-44, 0, 76)), (0.48, v(-96, 30, 6)), (0.62, v(-84, 24, 4)), (0.9, v())])
    punch.rot("ArmL", [(0, v()), (0.3, v(-30, 0, -20)), (0.48, v(10, 0, -12)), (0.9, v())])
    punch.rot("LegR", [(0, v()), (0.3, v(10)), (0.48, v(-12)), (0.9, v())])
    punch.rot("LegL", [(0, v()), (0.3, v(-8)), (0.48, v(14)), (0.9, v())])
    punch.event(0.48, "impact")
    return [idle, walk, punch] + hell.guard_clips() + hell.common_clips(heavy=True)


# ---- outputs -------------------------------------------------------------------------------------

def outputs():
    files = []
    for rig, clips in ((SHARDLING, shardling_clips()), (SPORELING, sporeling_clips()), (MAGMABORN, magmaborn_clips())):
        text = hell.inline_number_arrays(json.dumps(hell.project(rig, clips), indent=4)) + "\n"
        files.append((os.path.join(hell.ENTITY_DIR, rig["name"] + ".bbmodel"), text.encode("utf-8"), True))
        files.append((os.path.join(hell.ENTITY_DIR, rig["name"] + ".png"), hell.skin(rig), False))
    return files


if __name__ == "__main__":
    hell.main(outputs)
