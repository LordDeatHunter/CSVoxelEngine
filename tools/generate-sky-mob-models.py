"""Deterministic generator of the sky mobs' models.

Writes, under OpenGLTest/assets:
  models/entity/galeraptor.bbmodel    the dueling flyer (L-15)
  models/entity/cloudgolem.bbmodel    the slamming ground bruiser

It first drew their skins (galeraptor.png, cloudgolem.png) and the cloud shard sprite too. Those three were repainted
by hand since, so they are the artist's now and this script no longer writes them: it only lays out the UVs the skins
are painted on, which must stay as they are.

The rig, UV, PNG, JSON and clip machinery is the hell mobs' generator's (tools/generate-hell-mob-models.py),
loaded from that file, so both scripts write their projects the same way: no randomness and no image
library, every shade from a small integer hash of the texel, so re-running reproduces every file byte for
byte. Run from the repo root:
    python -I tools/generate-sky-mob-models.py           (writes the two projects)
    python -I tools/generate-sky-mob-models.py --check   (exit 1 if any file differs)

Rig contract (EntityContract): both models carry the humanoid groups Torso, Head, ArmL, ArmR, LegL and LegR
(Head and the arms nested under Torso). The galeraptor's arms are its wings and its legs its talons; it is a
flyer, so its moving clip is "fly" (EntityAnimator.FlyClip). Its duel clips (Galeraptor.ValidateContent): "dive" is
the swoop's tell with the "lock" event, "rake" the gait of the folded stoop, "skid" and "grounded" the opening after
a miss, "takeoff" the way back up, "volley" carries "release", "gust" carries "blow" and "carry" is its gait while
it hauls a rock. The tells are authored at an enraged raptor's pace; a calm one plays them stretched
(GaleraptorConfig.CalmTellStretch). The golem walks ("walk") and its "slam" carries "impact"
(Cloudgolem.ValidateContent). Both have idle, hurt, death and spawn.

Sign convention (BbmodelLoader.ReadAnimations): a rotation (x, y, z) in degrees maps to engine Euler
(-x, -y, z). For limbs a NEGATIVE x raises a hanging limb forward; for the torso and head a positive x leans
forward. About z a positive angle lifts the right wing (+X) and lowers the left one.
"""
import importlib.util
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

Clip, v, cycle = hell.Clip, hell.v, hell.cycle


# ---- the two rigs: cubes as (name, bone, from, to, material) --------------------------------------

SKY = hell.palette("243651 3c5678 587ca0 79a0c0 9fc3dc c2dded e0effa ffffff")
BRASS = hell.palette("793721 b96924 e99a2a ffcd45 fff1a2")
PLUME = hell.surface(SKY, hell.sides(("33444334", "23433323", "22322212", "11211101")))
DOWN = hell.surface(SKY[3:])
BEAK = hell.surface(BRASS, hell.sides(("344443", "233332", "122221", "011110")))
MASK = hell.surface(SKY, {"north": ("2222332222", "3100110013", "0ygy00ygy0", "00oo00oo00", "5115555115",
                                     "6555665556", "6666666666")},
                    accents={"y": BRASS[3], "g": (9, 16, 32), "o": BRASS[1]})


def primaries(right):
    """Stagger the ends of the long flight feathers and carry the white bar across both wings."""
    def paint(face, x, y, w, h, ax, ay):
        if face not in ("up", "down"):
            return SKY[1] if face == "north" and (x if (not right) else w - x - 1) < w - 1 else (0, 0, 0, 0)
        u = x if right else w - x - 1
        d = h - y - 1 if face == "up" else y
        row = d // 4
        if u >= w - (row - 1) ** 2 - (d % 4 == 3) or u > w * .64 and d % 4 == 3:
            return (0, 0, 0, 0)
        band = (u + abs(d % 4 - 2) + row) / w
        base = 5 if .33 < band < .5 or band > .92 else 1 if band > .5 else 2
        return SKY[base + (1, 2, 1, 0)[d % 4]]
    return paint


RAPTOR = {
    "name": "galeraptor", "uuid": 0xd0, "skin": 256, "texels_per_unit": 3,
    "origins": {"Torso": (0, 6, 0), "Head": (0, 9, -4), "ArmR": (3, 8, -1), "ArmL": (-3, 8, -1),
                "LegR": (1.5, 4, 0), "LegL": (-1.5, 4, 0)},
    "shapes": {
        "body": (.74, 1), "belly": (.73, 1), "head": (.88, 1), "beak": (.82, 1),
        "hook": (.45, 1, 0, -22.5, 1), "crest": (1, .56, 0, 45, 0),
        "cheek": (.56, 1, 0, -45, 1), "wing": (.99, 1), "mantle": (.98, 1),
        "leg": (.74, 1), "talon": (.64, 1, 0, 22.5, 1), "fan": (1, .83, 0, -22.5),
    },
    "cubes": [
        ("body", "Torso", (-3.1, 4, -5), (3.1, 9.5, 4.7), PLUME),
        ("belly", "Torso", (-2.7, 3.3, -5.5), (2.7, 7.1, 3.2), DOWN),
        ("fan", "Torso", (-2.3, 6.3, 3), (2.3, 7.5, 11), PLUME),
        ("head", "Head", (-2.7, 7.72, -9.4), (2.7, 12.42, -3.85), MASK),
        ("beak", "Head", (-1.49, 8.43, -12.4), (1.49, 10.16, -9), BEAK),
        ("hook", "Head", (-.93, 7.03, -12.91), (.93, 9.32, -11.34), hell.surface(SKY)),
        *hell.pair("cheek", "Head", (1.94, 6.22, -7.24), (3.18, 10.4, -4), DOWN),
        *hell.pair("crest", "Head", (.42, 11.7, -8.39), (1.88, 16.71, -5.96), DOWN),
        ("wing_right", "ArmR", (2.47, 7.47, -4.1), (21.3, 8.41, 3.38), primaries(True)),
        ("wing_left", "ArmL", (-21.3, 7.47, -4.1), (-2.47, 8.41, 3.38), primaries(False)),
        *hell.pair("mantle", "Arm", (2.45, 7.32, -4.46), (9, 9.05, 2.6), PLUME),
        *hell.pair("leg", "Leg", (.75, .85, -1), (2.28, 4.87, 1), BEAK),
        *hell.pair("foot", "Leg", (.47, .55, -2), (2.48, 1.55, 1), BEAK),
        *hell.pair("talon", "Leg", (.73, 0, -2.69), (2.2, 1.2, -1.21), hell.surface(SKY)),
    ],
}


def sweep_raptor(project):
    """Narrow the outboard ends and sweep each wing back from the shoulder."""
    for part in project["elements"]:
        if not part["name"].startswith(("wing_", "mantle_")):
            continue
        wing = part["name"].startswith("wing_")
        for vertex in part["vertices"].values():
            if vertex[0] * part["origin"][0] > 0:
                vertex[2] = round(vertex[2] * (.62 if wing else .8) + (4.5 if wing else 1.6), 4)


SLATE = hell.carved(SKY[:4])
STONE = hell.carved(SKY[2:6])
MIST = hell.carved(SKY[3:7])
CLOUD = hell.carved(SKY[4:])
GOLD = hell.carved(hell.palette("95602d d89b3d f4c45a ffe795"))
AETHER = hell.carved(hell.palette("00b9db 13ddee 51faff adffff"))
GOLEM = {
    "shapes": {
        "socket": (1, 1, 45), "dial": (1, 1, 45), "core": (1, 1, 45),
        "wing": (1, 0.7, -22.5, 0, 0), "feather": (1, 0, -45, 0, 0),
        "wisp": (1, 0.12, -67.5, 0, 0), "billow": (1.2, 0.65), "collar": (0.7, 1),
        "pinion": (1, 1, 22.5), "quill": (1, 1, 22.5), "bridge": (0.25, 1),
        "bracer": (1, 0.82), "greave": (0.75, 1), "sigil": (0.45, 1),
        "inlay": (0.3, 1), "crown": (1, 0.78), "fist": (0.86, 1),
    },
    "name": "cloudgolem",
    "uuid": 0xe0,
    "skin": 256,
    "origins": {"Torso": (0, 16, 0), "Head": (0, 33, -1), "ArmR": (13, 31, 0), "ArmL": (-13, 31, 0),
                "LegR": (5, 16, 0), "LegL": (-5, 16, 0)},
    "cubes": [
        ("waist", "Torso", (-6, 15, -4), (6, 24, 4), SLATE),
        ("belt", "Torso", (-7, 17, -4.5), (7, 19, 4.5), GOLD),
        ("vault", "Torso", (-9, 21, -5), (9, 32, 5), STONE),
        ("mantle", "Torso", (-8, 30, -6), (8, 34, 6), MIST),
        ("socket", "Torso", (-3.6, 22.4, -6), (3.6, 29.6, -5), SLATE),
        ("dial", "Torso", (-3, 23, -6.5), (3, 29, -6), GOLD),
        ("core", "Torso", (-2, 24, -7), (2, 28, -6.5), AETHER),
        ("keystone", "Torso", (-1, 21, -6.6), (1, 24, -5.8), GOLD),
        ("mask", "Head", (-4, 32, -8), (4, 39, 0), SLATE),
        ("crown", "Head", (-4.5, 38, -8.5), (4.5, 40, 0.5), CLOUD),
        *hell.pair("eye", "Head", (0.8, 35, -8.4), (3.2, 36.5, -8), AETHER),
        ("bridge", "Head", (-0.6, 34, -8.7), (0.6, 39, -8), GOLD),
        *hell.pair("wing", "Head", (3.2, 35.5, -4), (6, 39, 2), GOLD),
        *hell.pair("feather", "Head", (4.5, 37, -4), (7, 43, 2), CLOUD),
        *hell.pair("collar", "Torso", (4, 29, -7), (10, 34.6, 4), CLOUD),
        *hell.pair("arm", "Arm", (10.5, 14, -3.5), (15.5, 31, 3.5), SLATE),
        *hell.pair("cloud", "Arm", (9, 27, -5), (18, 34, 5), CLOUD),
        *hell.pair("billow", "Arm", (11, 34, -4), (16, 37, 4), CLOUD),
        *hell.pair("wisp", "Arm", (14.5, 29, -4), (20, 38, 4), MIST),
        *hell.pair("coil", "Arm", (10, 23, -4), (16, 25, 4), GOLD),
        *hell.pair("current", "Arm", (10.3, 21, -3.7), (15.7, 22, 3.7), AETHER),
        *hell.pair("bracer", "Arm", (9, 12, -5), (17, 20, 5), STONE),
        *hell.pair("cuff", "Arm", (8.7, 13, -5.3), (17.3, 15, 5.3), GOLD),
        *hell.pair("fist", "Arm", (9, 5, -4.5), (17, 12, 4.5), SLATE),
        *hell.pair("thumb", "Arm", (8.5, 8, -5.5), (11, 11.8, -3.5), STONE),
        *hell.pair("knuckle", "Arm", (11, 6, -5), (16, 10, -4.5), STONE),
        *hell.pair("leg", "Leg", (2, 3.2, -3), (8, 16, 3), SLATE),
        *hell.pair("greave", "Leg", (1, 3, -4), (9, 10, 4), STONE),
        *hell.pair("trim", "Leg", (0.8, 9, -4.2), (9.2, 10.2, 4.2), GOLD),
        *hell.pair("foot", "Leg", (1, 0, -6), (9, 3, 4), SLATE),
        *hell.pair("heel", "Leg", (1.5, 2, 4), (8.5, 5, 6), MIST),
        *hell.pair("pinion", "Torso", (4, 26, -5.7), (8, 28, -5), MIST),
        *hell.pair("quill", "Torso", (4, 24, -5.5), (6, 26, -5), MIST),
        *hell.pair("sigil", "Arm", (11.5, 15.8, -5.3), (14.5, 18.8, -3.8), AETHER),
        *hell.pair("inlay", "Leg", (4, 5, -4.3), (6, 8, -3), MIST),
    ],
}


# ---- clips ---------------------------------------------------------------------------------------

def flap(clip, times, angles, droop=0):
    """Both wings beat together: the right wing lifts at a positive z, the left mirrors it."""
    clip.rot("ArmR", cycle(times, angles, lambda a: v(0, droop, a)))
    clip.rot("ArmL", cycle(times, angles, lambda a: v(0, -droop, -a)))
    return clip


def raptor_clips():
    idle = Clip("idle", 0.8, "loop", 1)
    # Hovering in place: slow, deep beats, the body rising on each downstroke, the talons hanging.
    flap(idle, [0, .13, .35, .53, .8], [34, 21, -28, -12, 34])
    idle.pos("Torso", [(0, v(0, -0.4)), (0.4, v(0, 0.6)), (0.8, v(0, -0.4))])
    idle.rot("Head", [(0, v(-4, 0, 0)), (0.4, v(2, 0, 0)), (0.8, v(-4, 0, 0))])
    idle.rot("LegR", [(0, v(12)), (0.4, v(6)), (0.8, v(12))])
    idle.rot("LegL", [(0, v(12)), (0.4, v(6)), (0.8, v(12))])
    fly = Clip("fly", 0.45, "loop", 2)
    # Cruising: quick, shallower beats swept a little back, the talons tucked under the tail.
    flap(fly, [0, .08, .19, .31, .45], [28, 14, -24, -7, 28], droop=8)
    fly.pos("Torso", [(0, v(0, -0.3)), (0.225, v(0, 0.3)), (0.45, v(0, -0.3))])
    fly.rot("Head", [(0, v(-10)), (0.45, v(-10))])
    fly.rot("LegR", [(0, v(70)), (0.45, v(70))])
    fly.rot("LegL", [(0, v(70)), (0.45, v(70))])
    carry = Clip("carry", 0.36, "loop", 8)
    # Hauling a rock: hard, quick beats held high over the back, the head bent down at the load and the talons
    # hanging straight down, splayed to clamp either side of what they grip (Galeraptor.CarryClip).
    flap(carry, [0, .07, .16, .25, .36], [46, 30, -18, -2, 46], droop=-6)
    carry.pos("Torso", [(0, v(0, 0.3)), (0.16, v(0, -0.3)), (0.36, v(0, 0.3))])
    carry.rot("Head", [(0, v(16)), (0.36, v(16))])
    carry.rot("LegR", [(0, v(-6, 0, 24)), (0.16, v(-6, 0, 20)), (0.36, v(-6, 0, 24))])
    carry.rot("LegL", [(0, v(-6, 0, -24)), (0.16, v(-6, 0, -20)), (0.36, v(-6, 0, -24))])
    # Reaching down out of the hips so the talons hang below the body's usual feet, onto the rock
    carry.pos("LegR", [(0, v(0, -1.5)), (0.36, v(0, -1.5))])
    carry.pos("LegL", [(0, v(0, -1.5)), (0.36, v(0, -1.5))])
    dive = Clip("dive", 0.75, "once", 3)
    # The swoop's tell: it rears upright with the wings thrown wide and high and the head back in a screech, the
    # wings shaking, then folds them back along the body and tips nose down by the lock (0.55 s), where the line of
    # the swoop is fixed; the rest holds the folded stoop the "rake" gait carries on.
    dive.rot("Torso", [(0, v()), (0.14, v(-34, 0, 0)), (0.36, v(-30, 0, 0)), (0.55, v(24, 0, 0)), (0.75, v(22, 0, 0))])
    dive.pos("Torso", [(0, v()), (0.14, v(0, 1.6)), (0.36, v(0, 1.2)), (0.55, v(0, -0.6)), (0.75, v(0, -0.4))])
    dive.rot("Head", [(0, v()), (0.14, v(-34)), (0.2, v(-40, 8, 0)), (0.28, v(-40, -8, 0)), (0.36, v(-36)),
                      (0.55, v(10)), (0.75, v(8))])
    dive.rot("ArmR", [(0, v(0, 0, 20)), (0.14, v(0, -14, 62)), (0.2, v(0, -14, 52)), (0.26, v(0, -14, 64)),
                      (0.32, v(0, -14, 54)), (0.38, v(0, -10, 60)), (0.55, v(0, 60, -8)), (0.75, v(0, 58, -6))])
    dive.rot("ArmL", [(0, v(0, 0, -20)), (0.14, v(0, 14, -62)), (0.2, v(0, 14, -52)), (0.26, v(0, 14, -64)),
                      (0.32, v(0, 14, -54)), (0.38, v(0, 10, -60)), (0.55, v(0, -60, 8)), (0.75, v(0, -58, 6))])
    dive.rot("LegR", [(0, v(12)), (0.14, v(-30)), (0.36, v(-24)), (0.55, v(60)), (0.75, v(56))])
    dive.rot("LegL", [(0, v(12)), (0.14, v(-30)), (0.36, v(-24)), (0.55, v(60)), (0.75, v(56))])
    dive.event(0.55, "lock")
    rake = Clip("rake", 0.4, "loop", 9)
    # The folded stoop and the rake along the line: nose down, the wings swept back and fluttering in the rush, the
    # talons thrown forward and open.
    rake.rot("Torso", [(0, v(22)), (0.2, v(24)), (0.4, v(22))])
    rake.pos("Torso", [(0, v(0, -0.4)), (0.4, v(0, -0.4))])
    rake.rot("Head", [(0, v(8)), (0.4, v(8))])
    rake.rot("ArmR", cycle([0, .1, .2, .3, .4], [-6, -2, -8, -3, -6], lambda a: v(0, 58, a)))
    rake.rot("ArmL", cycle([0, .1, .2, .3, .4], [-6, -2, -8, -3, -6], lambda a: v(0, -58, -a)))
    rake.rot("LegR", [(0, v(-78, 0, 8)), (0.2, v(-84, 0, 10)), (0.4, v(-78, 0, 8))])
    rake.rot("LegL", [(0, v(-78, 0, -8)), (0.2, v(-84, 0, -10)), (0.4, v(-78, 0, -8))])
    rake.pos("LegR", [(0, v(0, -0.8)), (0.4, v(0, -0.8))])
    rake.pos("LegL", [(0, v(0, -0.8)), (0.4, v(0, -0.8))])
    skid = Clip("skid", 0.55, "once", 10)
    # Coming down after a miss: it pitches onto its chest, the wings thrown wide to brake, bounces once and settles
    # into the "grounded" sprawl.
    skid.rot("Torso", [(0, v(22)), (0.1, v(44, 0, 10)), (0.24, v(26, 0, -8)), (0.4, v(34, 0, 4)), (0.55, v(30))])
    skid.pos("Torso", [(0, v(0, -0.4)), (0.1, v(0, -3.2)), (0.24, v(0, -1.2)), (0.4, v(0, -3.0)), (0.55, v(0, -2.8))])
    skid.rot("Head", [(0, v(8)), (0.1, v(-26, 14, 0)), (0.24, v(-6, -16, 0)), (0.4, v(-22, 8, 0)), (0.55, v(-18))])
    skid.rot("ArmR", [(0, v(0, 58, -6)), (0.1, v(0, -8, 30)), (0.24, v(0, 6, 4)), (0.4, v(0, 14, -12)), (0.55, v(0, 16, -10))])
    skid.rot("ArmL", [(0, v(0, -58, 6)), (0.1, v(0, 8, -30)), (0.24, v(0, -6, -4)), (0.4, v(0, -14, 12)), (0.55, v(0, -16, 10))])
    skid.rot("LegR", [(0, v(-78)), (0.1, v(30, 0, 20)), (0.4, v(54, 0, 26)), (0.55, v(50, 0, 24))])
    skid.rot("LegL", [(0, v(-78)), (0.1, v(30, 0, -20)), (0.4, v(54, 0, -26)), (0.55, v(50, 0, -24))])
    grounded = Clip("grounded", 1.2, "loop", 11)
    # The opening: sprawled on its chest, the wings spread over the ground and heaving with each breath, the head
    # lolling from side to side.
    grounded.rot("Torso", [(0, v(30)), (0.6, v(26)), (1.2, v(30))])
    grounded.pos("Torso", [(0, v(0, -2.8)), (0.6, v(0, -2.3)), (1.2, v(0, -2.8))])
    grounded.rot("Head", [(0, v(-18, 16, 6)), (0.3, v(-10, 4, 0)), (0.6, v(-18, -16, -6)), (0.9, v(-10, -4, 0)),
                          (1.2, v(-18, 16, 6))])
    grounded.rot("ArmR", [(0, v(0, 16, -10)), (0.6, v(0, 12, -2)), (1.2, v(0, 16, -10))])
    grounded.rot("ArmL", [(0, v(0, -16, 10)), (0.6, v(0, -12, 2)), (1.2, v(0, -16, 10))])
    grounded.rot("LegR", [(0, v(50, 0, 24)), (1.2, v(50, 0, 24))])
    grounded.rot("LegL", [(0, v(50, 0, -24)), (1.2, v(50, 0, -24))])
    takeoff = Clip("takeoff", 0.6, "once", 12)
    # Back into the air: it gathers itself with the wings raised, drives down hard, and beats again as it rises.
    takeoff.rot("Torso", [(0, v(30)), (0.14, v(8)), (0.3, v(-16)), (0.46, v(-6)), (0.6, v())])
    takeoff.pos("Torso", [(0, v(0, -2.8)), (0.14, v(0, -3.2)), (0.3, v(0, 1.4)), (0.46, v(0, -0.2)), (0.6, v(0, -0.4))])
    takeoff.rot("Head", [(0, v(-18)), (0.14, v(-8)), (0.3, v(12)), (0.6, v(-4))])
    takeoff.rot("ArmR", [(0, v(0, 16, -10)), (0.14, v(0, 4, 62)), (0.3, v(0, -4, -46)), (0.42, v(0, 0, 50)),
                         (0.52, v(0, 0, -22)), (0.6, v(0, 0, 34))])
    takeoff.rot("ArmL", [(0, v(0, -16, 10)), (0.14, v(0, -4, -62)), (0.3, v(0, 4, 46)), (0.42, v(0, 0, -50)),
                         (0.52, v(0, 0, 22)), (0.6, v(0, 0, -34))])
    takeoff.rot("LegR", [(0, v(50, 0, 24)), (0.14, v(-20)), (0.3, v(34)), (0.6, v(12))])
    takeoff.rot("LegL", [(0, v(50, 0, -24)), (0.14, v(-20)), (0.3, v(34)), (0.6, v(12))])
    volley = Clip("volley", 0.85, "once", 13)
    # The feather volley: both wings drawn far back and low behind the shoulders like a bent bow and held, quivering,
    # the head sighting down the beak, then whipped forward together at the release (0.5 s) and back to the hover.
    volley.rot("Torso", [(0, v()), (0.24, v(-10)), (0.44, v(-12)), (0.5, v(20)), (0.64, v(12)), (0.85, v())])
    volley.rot("Head", [(0, v(-4)), (0.24, v(20)), (0.44, v(24)), (0.5, v(-14)), (0.85, v(-4))])
    volley.rot("ArmR", [(0, v(0, 0, 34)), (0.24, v(0, 62, -8)), (0.3, v(0, 66, -14)), (0.36, v(0, 62, -6)),
                        (0.44, v(0, 68, -12)), (0.5, v(0, -58, 4)), (0.64, v(0, -40, -8)), (0.85, v(0, 0, 34))])
    volley.rot("ArmL", [(0, v(0, 0, -34)), (0.24, v(0, -62, 8)), (0.3, v(0, -66, 14)), (0.36, v(0, -62, 6)),
                        (0.44, v(0, -68, 12)), (0.5, v(0, 58, -4)), (0.64, v(0, 40, 8)), (0.85, v(0, 0, -34))])
    volley.rot("LegR", [(0, v(12)), (0.24, v(-24)), (0.5, v(40)), (0.85, v(12))])
    volley.rot("LegL", [(0, v(12)), (0.24, v(-24)), (0.5, v(40)), (0.85, v(12))])
    volley.event(0.5, "release")
    gust = Clip("gust", 0.95, "once", 14)
    # The wing gust: it stands upright in the air, the wings stretched out wide and level to either side and trembling
    # there, then slams them forward and down at the blow (0.56 s), beats once more and settles.
    gust.rot("Torso", [(0, v()), (0.26, v(-42)), (0.5, v(-46)), (0.56, v(14)), (0.72, v(-12)), (0.95, v())])
    gust.pos("Torso", [(0, v()), (0.26, v(0, 1.2, 1.0)), (0.5, v(0, 1.6, 1.4)), (0.56, v(0, -1.0, -1.6)), (0.72, v(0, 0.4)),
                       (0.95, v())])
    gust.rot("Head", [(0, v(-4)), (0.26, v(34)), (0.5, v(38)), (0.56, v(-16)), (0.95, v(-4))])
    gust.rot("ArmR", [(0, v(0, 0, 34)), (0.26, v(0, 14, 10)), (0.32, v(0, 16, 2)), (0.38, v(0, 14, 12)),
                      (0.44, v(0, 16, 4)), (0.5, v(0, 20, 12)), (0.56, v(0, -62, -26)), (0.72, v(0, 10, 44)),
                      (0.82, v(0, -20, -14)), (0.95, v(0, 0, 34))])
    gust.rot("ArmL", [(0, v(0, 0, -34)), (0.26, v(0, -14, -10)), (0.32, v(0, -16, -2)), (0.38, v(0, -14, -12)),
                      (0.44, v(0, -16, -4)), (0.5, v(0, -20, -12)), (0.56, v(0, 62, 26)), (0.72, v(0, -10, -44)),
                      (0.82, v(0, 20, 14)), (0.95, v(0, 0, -34))])
    gust.rot("LegR", [(0, v(12)), (0.26, v(-46)), (0.5, v(-50)), (0.56, v(30)), (0.95, v(12))])
    gust.rot("LegL", [(0, v(12)), (0.26, v(-46)), (0.5, v(-50)), (0.56, v(30)), (0.95, v(12))])
    gust.event(0.56, "blow")
    hurt = Clip("hurt", 0.4, "once", 5)
    hurt.rot("Torso", [(0, v()), (0.06, v(-14, 0, 6)), (0.2, v(-4, 0, 2)), (0.4, v())])
    hurt.rot("Head", [(0, v()), (0.06, v(-20, 10, 0)), (0.2, v(-5, 2, 0)), (0.4, v())])
    flap(hurt, [0, 0.06, 0.2, 0.4], [0, 50, 12, 0])
    death = Clip("death", 0.8, "once", 6)
    # The wings crumple and hang as it drops out of the sky.
    death.rot("Head", [(0, v()), (0.2, v(-30, 14, 0)), (0.8, v(-40, 14, 0))])
    flap(death, [0, 0.2, 0.8], [0, -60, -80], droop=-20)
    death.rot("LegR", [(0, v()), (0.3, v(-40)), (0.8, v(-30))])
    death.rot("LegL", [(0, v()), (0.3, v(-30)), (0.8, v(-20))])
    spawn = Clip("spawn", 0.45, "once", 7)
    # Unfurls from a ball of folded wings with one strong beat.
    spawn.pos("Torso", [(0, v(0, -1.5)), (0.18, v(0, 1.0)), (0.45, v())])
    flap(spawn, [0, 0.18, 0.32, 0.45], [-70, 60, -10, 0])
    spawn.rot("Head", [(0, v(20)), (0.18, v(-10)), (0.45, v())])
    return [idle, fly, dive, hurt, death, spawn, carry, rake, skid, grounded, takeoff, volley, gust]


def golem_clips():
    idle = Clip("idle", 3.2, "loop", 1)
    # Slow, grinding breaths: the shoulders heave, the clouds on them drift with the arms, the head turns.
    idle.pos("Torso", [(0, v()), (1.6, v(0, 0.8)), (3.2, v())])
    idle.rot("Torso", [(0, v(6, 0, 0)), (0.8, v(8, 0, 1)), (1.6, v(6, 0, 0)), (2.4, v(8, 0, -1)), (3.2, v(6, 0, 0))])
    idle.rot("Head", [(0, v(-6)), (1.1, v(-4, 14, 0)), (1.6, v(-6)), (2.4, v(-4, -10, 0)), (3.2, v(-6))])
    idle.rot("ArmR", [(0, v(-4, 0, 4)), (1.6, v(3, 0, 7)), (3.2, v(-4, 0, 4))])
    idle.rot("ArmL", [(0, v(-4, 0, -4)), (1.6, v(3, 0, -7)), (3.2, v(-4, 0, -4))])
    t = [0, 0.4, 0.8, 1.2, 1.6]
    walk = Clip("walk", 1.6, "loop", 2)
    # Earth-shaking strides: a deep drop on each footfall, the fists dragging low and swinging slowly.
    walk.pos("Torso", [(0, v(0, -1.2)), (0.4, v(0, 0.6)), (0.8, v(0, -1.2)), (1.2, v(0, 0.6)), (1.6, v(0, -1.2))])
    walk.rot("Torso", [(0, v(10, 10, 0)), (0.4, v(8, 0, 3)), (0.8, v(10, -10, 0)), (1.2, v(8, 0, -3)), (1.6, v(10, 10, 0))])
    walk.rot("Head", [(0, v(-8, -8, 0)), (0.4, v(-6)), (0.8, v(-8, 8, 0)), (1.2, v(-6)), (1.6, v(-8, -8, 0))])
    walk.rot("ArmR", cycle(t, [-22, -2, 22, 2, -22], lambda x: v(x, 0, 6)))
    walk.rot("ArmL", cycle(t, [22, 2, -22, -2, 22], lambda x: v(x, 0, -6)))
    walk.rot("LegR", cycle(t, [22, 2, -22, -2, 22], lambda x: v(x)))
    walk.rot("LegL", cycle(t, [-22, -2, 22, 2, -22], lambda x: v(x)))
    walk.pos("LegR", [(0, v()), (0.8, v()), (1.2, v(0, 1.8)), (1.6, v())])
    walk.pos("LegL", [(0, v()), (0.4, v(0, 1.8)), (0.8, v()), (1.6, v())])
    slam = Clip("slam", 1.2, "once", 4)
    # Both fists heaved high overhead, a long held beat, then driven into the ground at the impact
    # (0.65 s) with the whole body crashing after them, the shockwave's moment, then a slow rise.
    slam.pos("Torso", [(0, v()), (0.35, v(0, 1.6)), (0.55, v(0, 2.0)), (0.65, v(0, -3.4)), (0.85, v(0, -2.6)), (1.2, v())])
    slam.rot("Torso", [(0, v(6, 0, 0)), (0.35, v(-18, 0, 0)), (0.55, v(-22, 0, 0)), (0.65, v(34, 0, 0)), (0.85, v(30, 0, 0)), (1.2, v(6, 0, 0))])
    slam.rot("Head", [(0, v(-6)), (0.35, v(-2)), (0.65, v(-24)), (0.85, v(-20)), (1.2, v(-6))])
    slam.rot("ArmR", [(0, v()), (0.35, v(-170, 0, -12)), (0.55, v(-176, 0, -14)), (0.65, v(-38, 0, -4)), (0.85, v(-30, 0, -4)), (1.2, v())])
    slam.rot("ArmL", [(0, v()), (0.35, v(-170, 0, 12)), (0.55, v(-176, 0, 14)), (0.65, v(-38, 0, 4)), (0.85, v(-30, 0, 4)), (1.2, v())])
    slam.rot("LegR", [(0, v()), (0.35, v(-8)), (0.65, v(18)), (0.85, v(14)), (1.2, v())])
    slam.rot("LegL", [(0, v()), (0.35, v(-8)), (0.65, v(18)), (0.85, v(14)), (1.2, v())])
    slam.event(0.65, "impact")
    return [idle, walk, slam] + hell.guard_clips() + hell.common_clips(heavy=True)


# ---- outputs -------------------------------------------------------------------------------------

def outputs():
    """The two projects only: the skins beside them were repainted by hand and are never written from here."""
    files = []
    for rig, clips in ((RAPTOR, raptor_clips()), (GOLEM, golem_clips())):
        project = hell.project(rig, clips)
        if rig is RAPTOR:
            sweep_raptor(project)
        text = hell.inline_number_arrays(json.dumps(project, indent=4)) + "\n"
        files.append((os.path.join(hell.ENTITY_DIR, rig["name"] + ".bbmodel"), text.encode("utf-8"), True))
    return files


if __name__ == "__main__":
    hell.main(outputs)
