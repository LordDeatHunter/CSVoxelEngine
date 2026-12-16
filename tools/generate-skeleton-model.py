"""Deterministic generator of the skeletons' models and skins and the bone sprite (placeholder art).

Writes, under OpenGLTest/assets:
  models/entity/skeleton.bbmodel + skeleton.png   the battle tower's archer (BT-3): lanky and
                                                  tall, a bow under the left arm
  models/entity/skeleton_warrior.bbmodel + .png   its melee kin: the same bones a little shorter and bulkier and carrying
                                                  a shield (its copper dagger is the real item, drawn at ArmR from the
                                                  entity file's "held")
  textures/items/bone.png                         the bone it drops

The rig, UV, PNG, JSON and clip machinery is the hell mobs' generator's (tools/generate-hell-mob-models.py),
loaded from that file like the sky mobs' generator does, so every script writes its projects the same way:
no randomness and no image library, every shade picked from a small hand-picked palette by an integer hash of
the texel, so re-running reproduces every file byte for byte. Run from the repo root:
    python -I tools/generate-skeleton-model.py           (writes the five files)
    python -I tools/generate-skeleton-model.py --check   (exit 1 if any file differs)

Rig contract (EntityContract.RequireHumanoid): the groups Torso, Head, ArmL, ArmR, LegL and LegR, with Head
and the arms nested under Torso and the legs at the top level; the model faces -Z, units are pixels (16 px =
1 block) with the feet on y = 0, the archer 32 px tall and the warrior 28. The bow hangs under ArmL,
front to back at rest beside the leg, and with the arm raised forward it stands upright with its string
toward the body. The warrior's dagger is separate. The renderer draws the copper_dagger item's sprite at the
bottom of ArmR (assets/data/entities/skeleton_warrior.json "held"), so ArmR's lowest cube must stay the arm's own.
Both share every clip: idle, walk, "melee" (an overhand rake of the right arm) carrying the "impact" event and "shoot"
(the bow raised, the string drawn back to the cheek, a snap at the shot) carrying "release"
(Skeleton.ValidateContent), "guard" (the warrior's shield swung across the chest and held) and "guard_break" (the guard
smashed open), plus the shared hurt, death and spawn. The warrior also carries a wooden, iron-rimmed shield strapped to
the front of its left forearm (pieces under ArmL, CB-7). The event times pace the attacks.

Sign convention (BbmodelLoader.ReadAnimations): a rotation (x, y, z) in degrees maps to engine Euler
(-x, -y, z). For limbs a NEGATIVE x raises a hanging limb forward; for the torso and head a positive x leans
forward. About z a positive angle lifts the right arm (+X) out to the side and swings the left one in.
Position keys are in pixels, y up, +z backward.

The skeletons use two texels per model unit and shared material ramps.
"""
import importlib.util
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

Clip, v, cycle = hell.Clip, hell.v, hell.cycle

# ---- shared tower materials ----------------------------------------------------------------------

BONE = (226, 220, 198)
BONE_DARK = (146, 138, 116)
OUTLINE = (46, 38, 32)

pair, surface, sides = hell.pair, hell.surface, hell.sides
IVORY = hell.palette("69504a a68469 d2b38a ead7ae fff2cf")
STEEL = hell.palette("1c1927 343041 565268 838499 bdc2cb")
OAK = hell.palette("341e24 613627 90512c c78040 f1b766")
MOSS = hell.palette("102830 174645 22706a 409b84 86cfaa")
WINE = hell.palette("3e1427 691d35 922841 c04148 f17752")
FIRE = hell.palette("a61922 dd2921 f43718 ff504b")
BONE_SKIN = surface(IVORY)
METAL = surface(STEEL)
WOOD = surface(OAK)
STRAP = surface(OAK, sides(("33323", "1...1", "12.21", "00100")))
JOINT = surface(IVORY, sides(("12321", "2.3.2", "11211", "00100")))
SHAFT = surface(IVORY, sides(("12221", "23332", "1.3.2", "1.3.1", "1.3.1", "1.2.1", "12321", "00100")))
SKULL = surface(IVORY, {"north": (
    "23333443332332",
    "3..3.....31..3",
    "2...33333.21.2",
    "10012333321001",
    "0kkkk1001kkkk0",
    "0kkfrk11krfkk0",
    "0kkrrk22krrkk0",
    "10kkk2kk2kkk01",
    "231123kk321132",
    "1123.k00k.3211",
)}, accents={"k": STEEL[0], "f": FIRE[3], "r": FIRE[2]})
JAW = surface(IVORY, {"north": ("1323223231", "0303003030", "kkkkkkkkkk", "0212112120", "1223333221")},
              accents={"k": STEEL[0]})


def bones(warrior):
    """Preserve the six gameplay pivots and the right fist's held-item anchor."""
    leg, hip, top, x, width, hand = (11, 3.5, 22, 5.75, 1.25, 9) if warrior else (13, 2.5, 26, 4.75, .75, 12)
    cloth = WINE if warrior else MOSS
    scarf = surface(cloth, sides(("2333333223", "1...223331", "12332...21", "0011122100")))
    origins = {"Torso": (0, leg, 0), "Head": (0, top, 0), "ArmR": (x, top - 1, 0),
               "ArmL": (-x, top - 1, 0), "LegR": (2, leg, 0), "LegL": (-2, leg, 0)}
    shapes = {"jaw": (.78, 1), "pelvis": (.93, 1), "scarf": (.89, 1.05), "femur": (.78, 1),
              "forearm": (.85, 1), "tail": (.66, 1, -22.5), "quiver": (.82, 1, -22.5),
              "shoulder": (1.12, .74, -22.5), "guard": (.83, 1), "badge": (1, 1, 45), "shield_boss": (1, 1, 45)}
    cubes = [
        ("skull", "Head", (-3.5, top + 1, -3.5), (3.5, top + 6, 3), SKULL),
        ("jaw", "Head", (-2.55, top - .55, -3.8), (2.55, top + 1.65, 1), JAW),
        ("pelvis", "Torso", (-hip, leg - .45, -1.6), (hip, leg + 2, 1.6), JOINT),
        ("spine", "Torso", (-.9, leg + 2, .2), (.9, top, 2), surface(IVORY, sides(("232", "121", "010") * 5))),
        ("sternum", "Torso", (-.65, top - 7, -2.35), (.65, top, -.9), SHAFT),
        ("scarf", "Torso", (-hip - .8, top - 1.7, -2.8), (hip + .8, top + .45, 2.7), scarf),
        ("belt", "Torso", (-hip - .25, leg + 1, -1.85), (hip + .25, leg + 2.4, 1.85), STRAP),
        ("badge", "Torso", (-.8, leg + .9, -2.2), (.8, leg + 2.5, -1.8), METAL),
        *pair("upper_arm", "Arm", (x - width, hand + 6, -width), (x + width, top, width), SHAFT),
        *pair("forearm", "Arm", (x - width, hand + 1, -width), (x + width, hand + 7, width), SHAFT),
        *pair("guard", "Arm", (x - width - .32, hand + 1, -width - .32),
              (x + width + .32, hand + 4.5, width + .32), STRAP if not warrior else METAL),
        *pair("fist", "Arm", (x - width - .15, hand, -width - .15), (x + width + .15, hand + 1.7, width + .15), JOINT),
        *pair("femur", "Leg", (2 - width, 6, -width), (2 + width, leg, width), SHAFT),
        *pair("knee", "Leg", (1.7 - width, 5, -width - .5), (2.3 + width, 7, width), JOINT),
        *pair("shin", "Leg", (2 - width, 1, -width), (2 + width, 5.5, width), SHAFT),
        *pair("foot", "Leg", (1.65 - width, 0, -2.7), (2.35 + width, 1.5, width), JOINT),
    ]
    for i in range(3):
        y = top - 7 + i * 2
        span = hip + .25 + i * .38
        cubes.append((f"rib_{i}", "Torso", (-span, y, -2), (span, y + 1.2, 1.85), BONE_SKIN))
    if warrior:
        cubes.extend([
            ("shoulder", "ArmR", (3.6, 20, -2.6), (8.6, 23.6, 2.6),
             surface(STEEL, sides(("3344433", "1.....1", "13...31", "1222221", "0000000")))),
            ("tail", "Torso", (-.2, 7, -2.1), (3.3, 12.3, -1.6), scarf),
            ("band", "Head", (-3.7, 26.7, -3.7), (3.7, 28.15, 3.2), METAL),
        ])
        cubes.extend(shield())
    else:
        cubes.extend([
            ("tail", "Torso", (-5, 18, 2), (-2, 26, 2.7), scarf),
            ("quiver", "Torso", (1.5, 15, 1.6), (5, 27.5, 5.2), STRAP),
        ])
        for i in range(2):
            shapes[f"flight_{i}"] = (1, .7, -22.5)
            cubes.append((f"flight_{i}", "Torso", (4.3+i, 26, 3), (5.1+i, 29+i, 4), scarf))
        cubes.extend(bow(shapes))
    return {"name": "skeleton_warrior" if warrior else "skeleton", "uuid": 0x94 if warrior else 0x90,
            "skin": 224, "texels_per_unit": 2, "origins": origins, "shapes": shapes, "cubes": cubes}


def bow(shapes):
    parts = [("grip", "ArmL", (-5.4, 9, -1.4), (-4.1, 12, 1.4), STRAP),
             ("string", "ArmL", (-4.85, 11.45, -7), (-4.65, 11.65, 7), BONE_SKIN)]
    for sign in (-1, 1):
        name = "arc_front" if sign < 0 else "arc_back"
        shapes[name] = (.8, 1, 0, sign * 67.5)
        z = sign * 4
        parts.append((name, "ArmL", (-5.3, 7.2, z - .6), (-4.2, 13.9, z + .6), WOOD))
    return parts


def shield():
    board = surface(OAK, {"north": (
        "ssssssssssssssss", "s43312331233134s", "s2..1..gg..1..2s", "s2..1.gggg.1..2s",
        "s1..1gg..gg1..1s", "s2..gg....gg..2s", "s2.gg......gg.2s", "s1gg........gg1s",
        "s2.gg......gg.2s", "s2..gg....gg..2s", "s1..1gg..gg1..1s", "s2..1.gggg.1..2s",
        "s2..1..gg..1..2s", "s43312331233134s", "ssssssssssssssss",
    )}, accents={"s": STEEL[2], "g": WINE[4]})
    return [
        ("shield_board", "ArmL", (-9.75, 10, -3), (-1.75, 20, -1.8), board),
        ("upper_rim", "ArmL", (-9.9, 19, -3.25), (-1.6, 20, -1.65), METAL),
        ("lower_rim", "ArmL", (-9.9, 10, -3.25), (-1.6, 11, -1.65), METAL),
        ("shield_boss", "ArmL", (-7.35, 13.4, -3.75), (-4.15, 16.6, -3), METAL),
        ("stud", "ArmL", (-6.35, 14.4, -4.1), (-5.15, 15.6, -3.7), BONE_SKIN),
    ]


# ---- clips ---------------------------------------------------------------------------------------

def skeleton_clips():
    idle = Clip("idle", 2.0, "loop", 1)
    # A loose, rattling stand: the ribcage sways, the skull turns and nods, the arms hang and drift.
    idle.pos("Torso", [(0, v()), (1.0, v(0, 0.3)), (2.0, v())])
    idle.rot("Torso", [(0, v(2, 0, 0)), (0.5, v(3, 0, 1.5)), (1.0, v(2, 0, 0)), (1.5, v(3, 0, -1.5)), (2.0, v(2, 0, 0))])
    idle.rot("Head", [(0, v()), (0.6, v(-4, 14, 0)), (1.0, v()), (1.5, v(4, -12, 0)), (2.0, v())])
    idle.rot("ArmR", [(0, v(-4, 0, 3)), (1.0, v(4, 0, 5)), (2.0, v(-4, 0, 3))])
    idle.rot("ArmL", [(0, v(-8, 0, -3)), (1.0, v(-2, 0, -5)), (2.0, v(-8, 0, -3))])
    t = [0, 0.25, 0.5, 0.75, 1.0]
    walk = Clip("walk", 1.0, "loop", 2)
    # A light, stiff stride: the legs swing wide, the arms swing against them, the skull bobs.
    walk.pos("Torso", [(0, v(0, -0.3)), (0.25, v(0, 0.4)), (0.5, v(0, -0.3)), (0.75, v(0, 0.4)), (1.0, v(0, -0.3))])
    walk.rot("Torso", [(0, v(2, 6, 0)), (0.25, v(1, 0, 2)), (0.5, v(2, -6, 0)), (0.75, v(1, 0, -2)), (1.0, v(2, 6, 0))])
    walk.rot("Head", [(0, v(0, -5, 0)), (0.5, v(0, 5, 0)), (1.0, v(0, -5, 0))])
    walk.rot("ArmR", cycle(t, [-24, -2, 24, 2, -24], lambda x: v(x, 0, 4)))
    walk.rot("ArmL", cycle(t, [24, 2, -24, -2, 24], lambda x: v(x, 0, -4)))
    walk.rot("LegR", cycle(t, [24, 2, -24, -2, 24], lambda x: v(x)))
    walk.rot("LegL", cycle(t, [-24, -2, 24, 2, -24], lambda x: v(x)))
    melee = Clip("melee", 0.7, "once", 4)
    # The right arm swung up over the shoulder, a short hold, then raked down across the front at the
    # impact (0.4 s) with the body lunging after it, then a settle.
    melee.rot("Torso", [(0, v()), (0.25, v(-8, 14, 0)), (0.33, v(-10, 16, 0)), (0.4, v(14, -12, 0)), (0.52, v(10, -8, 0)), (0.7, v())])
    melee.rot("Head", [(0, v()), (0.25, v(-4, -10, 0)), (0.4, v(6, 8, 0)), (0.7, v())])
    melee.rot("ArmR", [(0, v()), (0.25, v(-160, 0, 18)), (0.33, v(-168, 0, 20)), (0.4, v(-40, 0, -16)),
                       (0.52, v(-28, 0, -12)), (0.7, v())])
    melee.rot("ArmL", [(0, v(-8, 0, -3)), (0.25, v(-20, 0, -12)), (0.4, v(10, 0, -6)), (0.7, v(-8, 0, -3))])
    melee.rot("LegR", [(0, v()), (0.25, v(8)), (0.4, v(-12)), (0.7, v())])
    melee.rot("LegL", [(0, v()), (0.25, v(-8)), (0.4, v(14)), (0.7, v())])
    melee.event(0.4, "impact")
    shoot = Clip("shoot", 0.9, "once", 3)
    # The bow arm raised straight out in front (the bow then stands upright), the right hand pulling the
    # string back to the cheek as the body leans back into the draw, a snap forward at the release
    # (0.6 s), then both arms come down.
    shoot.rot("Torso", [(0, v()), (0.25, v(-3, 0, 0)), (0.6, v(-6, 0, 0)), (0.65, v(4, 0, 0)), (0.9, v())])
    shoot.rot("Head", [(0, v()), (0.25, v(4, 0, 0)), (0.6, v(4, 0, 0)), (0.65, v(-2, 0, 0)), (0.9, v())])
    shoot.rot("ArmL", [(0, v(-8, 0, -3)), (0.25, v(-90, 0, 0)), (0.6, v(-92, 0, 0)), (0.65, v(-84, 0, 0)),
                       (0.78, v(-80, 0, 0)), (0.9, v(-8, 0, -3))])
    shoot.rot("ArmR", [(0, v()), (0.25, v(-90, 0, 0)), (0.55, v(-84, 0, -18)), (0.6, v(-84, 0, -18)),
                       (0.65, v(-96, 0, 14)), (0.9, v())])
    shoot.pos("ArmR", [(0, v()), (0.25, v()), (0.55, v(0, 0, 4)), (0.6, v(0, 0, 4)), (0.65, v(0, 0, 1)), (0.9, v())])
    shoot.rot("LegR", [(0, v()), (0.25, v(-6)), (0.65, v(-4)), (0.9, v())])
    shoot.rot("LegL", [(0, v()), (0.25, v(8)), (0.65, v(6)), (0.9, v())])
    shoot.event(0.6, "release")
    guard = Clip("guard", 2.0, "once", 5)
    # The guard (CB-7): the shield arm swung in across the chest, the board facing forward over the
    # ribcage, the body set back a little behind it and the skull ducked; up within 0.15 s and held for the rest of the
    # clip, which outlasts the longest guard (the mob cuts it when it lowers the guard).
    guard.rot("Torso", [(0, v()), (0.15, v(-6, 10, 0)), (2.0, v(-6, 10, 0))])
    guard.rot("Head", [(0, v()), (0.15, v(10, -8, 0)), (2.0, v(10, -8, 0))])
    guard.rot("ArmL", [(0, v(-8, 0, -3)), (0.15, v(-60, 0, 40)), (2.0, v(-60, 0, 40))])
    guard.rot("ArmR", [(0, v()), (0.15, v(-20, 0, 10)), (2.0, v(-20, 0, 10))])
    guard.rot("LegR", [(0, v()), (0.15, v(10)), (2.0, v(10))])
    guard.rot("LegL", [(0, v()), (0.15, v(-12)), (2.0, v(-12))])
    guard_break = Clip("guard_break", 1.0, "once", 6)
    # A heavy blow smashed the guard: the shield arm flung out wide, the body rocked back and staggering, then a slow
    # recovery (the mob is open for the whole of it).
    guard_break.rot("Torso", [(0, v(-6, 10, 0)), (0.12, v(-22, -6, 0)), (0.5, v(-14, -4, 4)), (1.0, v())])
    guard_break.rot("Head", [(0, v(10, -8, 0)), (0.12, v(-24, 10, 0)), (0.5, v(-10, 4, 0)), (1.0, v())])
    guard_break.rot("ArmL", [(0, v(-60, 0, 40)), (0.12, v(-50, 0, -45)), (0.5, v(-25, 0, -22)), (1.0, v(-8, 0, -3))])
    guard_break.rot("ArmR", [(0, v(-20, 0, 10)), (0.12, v(-40, 0, 40)), (0.5, v(-10, 0, 20)), (1.0, v())])
    guard_break.rot("LegR", [(0, v(10)), (0.12, v(-16)), (0.5, v(-6)), (1.0, v())])
    guard_break.rot("LegL", [(0, v(-12)), (0.12, v(18)), (0.5, v(8)), (1.0, v())])
    return [idle, walk, melee, shoot, guard, guard_break] + hell.common_clips(heavy=False)


# ---- the sprites -------------------------------------------------------------------------------

SPRITE_SIZE = 32
# Half-resolution char maps (each character covers 2x2 texels of the 32x32 sprite); a blank cell beside a
# filled one becomes the dark outline. (The arrow it shoots is hand-drawn now: flint_arrow.png.)
BONE_SPRITE = [
    "                ",
    "                ",
    "           ++   ",
    "          +..s  ",
    "          ...ss ",
    "         +.ss.s ",
    "        +.s  s  ",
    "       +.s      ",
    "      +.s       ",
    "     +.s        ",
    "  + +.s         ",
    " +..+s          ",
    " +..s           ",
    "  ss.s          ",
    "   s            ",
    "                ",
]
BONE_COLORS = {"+": (246, 242, 226), ".": BONE, "s": BONE_DARK}


def sprite(rows, colors):
    def texel(x, y):
        cx, cy = x // 2, y // 2
        c = rows[cy][cx]
        if c != " ":
            return colors[c] + (255,)
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            nx, ny = cx + dx, cy + dy
            if 0 <= nx < 16 and 0 <= ny < 16 and rows[ny][nx] != " ":
                return OUTLINE + (255,)
        return (0, 0, 0, 0)
    return texel


# ---- outputs -------------------------------------------------------------------------------------

def model_outputs(rig):
    text = hell.inline_number_arrays(json.dumps(hell.project(rig, skeleton_clips()), indent=4)) + "\n"
    return [
        (os.path.join(hell.ENTITY_DIR, rig["name"] + ".bbmodel"), text.encode("utf-8"), True),
        (os.path.join(hell.ENTITY_DIR, rig["name"] + ".png"), hell.skin(rig), False),
    ]


def outputs():
    return model_outputs(bones(False)) + model_outputs(bones(True)) + [
        (os.path.join(hell.ITEM_DIR, "bone.png"), hell.png_bytes(SPRITE_SIZE, sprite(BONE_SPRITE, BONE_COLORS)), False),
    ]


if __name__ == "__main__":
    hell.main(outputs)
