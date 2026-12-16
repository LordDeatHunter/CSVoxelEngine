"""Deterministic generator of the two jungle mobs' models: rig, clips and skin.

Writes, under OpenGLTest/assets/models/entity:
  jungle_stalker.bbmodel + jungle_stalker.png    a big dark jungle cat that stalks, crouches and pounces
  venom_spitter.bbmodel + venom_spitter.png      a squat poison toad that hops and spits venom

The UV, PNG, JSON and clip machinery is the critter generator's (tools/generate-critter-models.py, itself on the hell
mobs' generator), loaded from that file: no randomness and no image library, so re-running reproduces every file byte
for byte. Run from the repo root:
    python -I tools/generate-jungle-mob-models.py           (writes the four files)
    python -I tools/generate-jungle-mob-models.py --check   (exit 1 if any file differs)

Rigs. Both face -Z, stand with their feet on y = 0 (16 px = 1 block), and keep the six groups
EntityContract.HumanoidParts asks for (ArmR/ArmL the forelegs, LegR/LegL the hind legs), everything under Torso.
  jungle_stalker  Neck > Head with EarR/EarL; Tail > TailTip; ArmLowerR/L and LegLowerR/L under the legs.
  venom_spitter   Head with Jaw under it; LegLowerR/L (the long hind feet) under the hind legs.

Clips. Both have idle, walk, hurt, death and spawn.
  jungle_stalker  run, crouch (the telegraph before a pounce, held low), pounce ("impact" where the paws land)
  venom_spitter   spit ("release" as the glob leaves the mouth)
"""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("critters", os.path.join(HERE, "generate-critter-models.py"))
critters = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(critters)
hell = critters.hell

Clip, v, hash2 = hell.Clip, hell.v, hell.hash2
pair, sides, both_parents = critters.pair, critters.sides, critters.both_parents
both, hold = critters.both, critters.hold
front_dist = critters.front_dist


# ---- the jungle stalker --------------------------------------------------------------------------

CAT_COAT = hell.palette("090b18 141928 252c40 39415a 535f76")
CAT_FUR = hell.surface(CAT_COAT)
CAT_EYE = hell.surface(hell.palette("130e19 9b541d f09623 ffce39 fff7a8"),
                       hell.sides(("00000", "43033", "32022", "11111")))
CAT_PAW = hell.surface(CAT_COAT, {"north": ("232322", "332332", "110110", "440440")})


def rosettes(face, x, y, w, h, ax, ay):
    if face in ("east", "west", "up"):
        u = front_dist(face, x, y, w, h) if face != "up" else x
        row = y // 6
        col, dx = divmod(u + 4 * row, 9)
        mark = ("..00..", ".0..1.", "01..0.", ".000..")
        dy = y % 6
        if dy < len(mark) and dx < 6 and hash2(row, col, 41) % 5:
            tone = mark[dy][dx]
            if tone != ".":
                return CAT_COAT[int(tone) + (face == "up")]
    return CAT_FUR(face, x, y, w, h, ax, ay)


STALKER = {
    "name": "jungle_stalker",
    "uuid": 0x8C,
    "skin": 256, "texels_per_unit": 2,
    "bones": ("Torso", "Neck", "Head", "EarR", "EarL", "Tail", "TailTip", "ArmR", "ArmL", "ArmLowerR", "ArmLowerL",
              "LegR", "LegL", "LegLowerR", "LegLowerL"),
    "parents": {"Neck": "Torso", "Head": "Neck", "Tail": "Torso", "TailTip": "Tail", **both_parents("Ear", "Head"),
                **both_parents("Arm", "Torso"), **both_parents("ArmLower", "Arm", paired_parent=True),
                **both_parents("Leg", "Torso"), **both_parents("LegLower", "Leg", paired_parent=True)},
    "origins": {"Torso": (0, 12, 0), "Neck": (0, 14, -11), "Head": (0, 16, -14), "Tail": (0, 14, 12),
                "TailTip": (0, 14, 22),
                **sides({"Ear": (2.5, 19, -16.5), "Arm": (3, 10, -9), "ArmLower": (3, 5, -9),
                         "Leg": (3, 10, 9), "LegLower": (3, 5, 9.25)})},
    "shapes": {
        "body": (.84, 1), "neck": (1.2, .98), "head": (.83, 1), "ear": (1, .65, -22.5, 0, 0),
        "muzzle": (.87, 1), "foreleg": (.76, 1.26), "hind_leg": (.8, 1.42),
        "forepaw": (1, .8), "hind_paw": (1, .8), "ruff": (.48, 1, -22.5, 0, 1),
    },
    "cubes": [
        ("body", "Torso", (-4, 9, -12), (4, 16, 12), rosettes),
        ("neck", "Neck", (-3.1, 11, -15), (3.1, 17, -9), CAT_FUR),
        ("head", "Head", (-3.5, 13, -21), (3.5, 19, -14), CAT_FUR),
        ("muzzle", "Head", (-2.6, 12.9, -23), (2.6, 15.8, -20),
         hell.surface(CAT_COAT, {"north": ("33300333", "42400424", "34300343", "00011000", "12222221")})),
        ("nose", "Head", (-1.35, 15, -23.55), (1.35, 16.1, -22.5), hell.surface(CAT_COAT[:2] + CAT_COAT[:3])),
        *pair("eye", "Head", (.94, 15.8, -21.3), (3.13, 17.6, -20), CAT_EYE, shared=True),
        *pair("ruff", "Head", (2.6, 12.8, -19), (4.1, 16.4, -15.4), CAT_FUR, shared=True),
        *pair("ear", "Ear", (1.2, 18.6, -17.5), (3.5, 21.3, -16),
              hell.surface(CAT_COAT, {"north": ("0110", "0440", "0330", "1221")})),
        ("tail", "Tail", (-1, 13, 11.6), (1, 15, 22.3), CAT_FUR),
        ("tail_tip", "TailTip", (-.85, 13.1, 21.6), (.85, 14.9, 30),
         hell.surface(CAT_COAT, hell.sides(("221100221100", "332211332211", "110000110000")))),
        *pair("foreleg", "Arm", (1.5, 4.6, -10.8), (4.5, 14, -7.4), rosettes),
        *pair("hind_leg", "Leg", (1.5, 4.6, 7.1), (4.5, 14, 10.9), rosettes),
        *pair("foreleg_lower", "ArmLower", (1.75, .7, -10.25), (4.25, 5.3, -7.75), CAT_FUR),
        *pair("hind_leg_lower", "LegLower", (1.75, .7, 7.75), (4.25, 5.3, 10.25), CAT_FUR),
        *pair("forepaw", "ArmLower", (1.35, 0, -11.9), (4.65, 1.9, -7.55), CAT_PAW),
        *pair("hind_paw", "LegLower", (1.35, 0, 6.1), (4.65, 1.9, 10.45), CAT_PAW),
    ],
}


def stalker_clips():
    idle = Clip("idle", 3.0, "loop", 1)
    # Watching from cover: slow breaths, the head turning to listen, the tail tip curling and flicking.
    idle.pos("Torso", [(0, v()), (1.5, v(0, 0.2)), (3.0, v())])
    idle.rot("Head", [(0, v()), (0.8, v()), (1.1, v(0, 24, 0)), (1.8, v(0, 24, 0)), (2.1, v()), (3.0, v())])
    idle.rot("Tail", [(0, v(-10)), (1.5, v(-14, 10, 0)), (3.0, v(-10))])
    idle.rot("TailTip", [(0, v(-20)), (0.75, v(-30, 0, 12)), (1.5, v(-20)), (2.25, v(-30, 0, -12)), (3.0, v(-20))])
    both(idle, "Ear", [(0, v()), (2.2, v()), (2.28, v(0, 30, 0)), (2.38, v()), (3.0, v())])
    walk = Clip("walk", 1.0, "loop", 2)
    # A low prowl on diagonal pairs, the shoulders rolling, the head held level and still.
    t = [0, 0.25, 0.5, 0.75, 1.0]
    lead, trail = [-22, 0, 22, 4, -22], [22, 4, -22, 0, 22]
    lead_fold, trail_fold = [0, 0, 6, 40, 0], [6, 40, 0, 0, 6]
    for upper, lower, swing, fold in (("ArmR", "ArmLowerR", lead, lead_fold), ("LegL", "LegLowerL", lead, lead_fold),
                                      ("ArmL", "ArmLowerL", trail, trail_fold), ("LegR", "LegLowerR", trail, trail_fold)):
        walk.rot(upper, [(s, v(x)) for s, x in zip(t, swing)])
        walk.rot(lower, [(s, v(x)) for s, x in zip(t, fold)])
    walk.pos("Torso", [(0, v(0, -0.6)), (0.25, v(0, -0.2)), (0.5, v(0, -0.6)), (0.75, v(0, -0.2)), (1.0, v(0, -0.6))])
    walk.rot("Torso", [(0, v(0, 0, 3)), (0.5, v(0, 0, -3)), (1.0, v(0, 0, 3))])
    walk.rot("Neck", hold(walk, v(8)))
    walk.rot("Head", hold(walk, v(-8)))
    walk.rot("Tail", [(0, v(-6, 8, 0)), (0.5, v(-6, -8, 0)), (1.0, v(-6, 8, 0))])
    run = Clip("run", 0.45, "loop", 3)
    # A full gallop: stretched out, then gathered with the hind legs reaching past the forelegs.
    run.pos("Torso", [(0, v(0, 1.6)), (0.225, v(0, -0.8)), (0.45, v(0, 1.6))])
    run.rot("Torso", [(0, v(-6)), (0.225, v(8)), (0.45, v(-6))])
    both(run, "Arm", [(0, v(-60)), (0.225, v(38)), (0.45, v(-60))])
    both(run, "ArmLower", [(0, v(6)), (0.11, v(46)), (0.225, v(30)), (0.34, v(64)), (0.45, v(6))])
    both(run, "Leg", [(0, v(52)), (0.225, v(-50)), (0.45, v(52))])
    both(run, "LegLower", [(0, v(10)), (0.11, v(54)), (0.225, v(24)), (0.34, v(8)), (0.45, v(10))])
    run.rot("Neck", hold(run, v(14)))
    run.rot("Head", hold(run, v(-14)))
    both(run, "Ear", hold(run, v(0, 40, 0)))
    run.rot("Tail", [(0, v(-24)), (0.225, v(-10)), (0.45, v(-24))])
    crouch = Clip("crouch", 0.6, "once", 4)
    # The tell before a pounce: it sinks flat to the ground, the haunches gathered under it, the head low and
    # dead still, the ears flat and the tail lashing.
    crouch.pos("Torso", [(0, v()), (0.25, v(0, -4)), (0.6, v(0, -4))])
    crouch.rot("Torso", [(0, v()), (0.25, v(-6)), (0.6, v(-6))])
    both(crouch, "Arm", [(0, v()), (0.25, v(-34)), (0.6, v(-34))])
    both(crouch, "ArmLower", [(0, v()), (0.25, v(64)), (0.6, v(64))])
    both(crouch, "Leg", [(0, v()), (0.25, v(48)), (0.6, v(48))])
    both(crouch, "LegLower", [(0, v()), (0.25, v(-80)), (0.6, v(-80))])
    crouch.rot("Neck", [(0, v()), (0.25, v(16)), (0.6, v(16))])
    crouch.rot("Head", [(0, v()), (0.25, v(-16)), (0.6, v(-16))])
    both(crouch, "Ear", [(0, v()), (0.2, v(0, 50, -20)), (0.6, v(0, 50, -20))])
    crouch.rot("Tail", [(0, v(-6)), (0.15, v(-10, 24, 0)), (0.3, v(-10, -24, 0)), (0.45, v(-10, 24, 0)), (0.6, v(-10, -24, 0))])
    pounce = Clip("pounce", 0.7, "once", 5)
    # The spring: uncoils from the crouch, flies with the forelegs thrown forward and the claws out, and lands on
    # its prey at the impact (0.35 s), then gathers itself.
    pounce.pos("Torso", [(0, v(0, -4)), (0.12, v(0, 1, -2)), (0.35, v(0, 0, -4)), (0.5, v(0, -1, -2)), (0.7, v())])
    pounce.rot("Torso", [(0, v(-6)), (0.12, v(-16)), (0.35, v(10)), (0.5, v(4)), (0.7, v())])
    both(pounce, "Arm", [(0, v(-34)), (0.12, v(-80)), (0.35, v(-30)), (0.5, v(-10)), (0.7, v())])
    both(pounce, "ArmLower", [(0, v(64)), (0.12, v(-10)), (0.35, v(20)), (0.7, v())])
    both(pounce, "Leg", [(0, v(48)), (0.12, v(70)), (0.35, v(20)), (0.7, v())])
    both(pounce, "LegLower", [(0, v(-80)), (0.12, v(10)), (0.35, v(-20)), (0.7, v())])
    pounce.rot("Head", [(0, v(-16)), (0.12, v(-22)), (0.35, v(12)), (0.7, v())])
    pounce.rot("Tail", [(0, v(-10)), (0.12, v(10)), (0.35, v(-20)), (0.7, v(-6))])
    pounce.event(0.35, "impact")
    hurt = Clip("hurt", 0.4, "once", 6)
    hurt.rot("Torso", [(0, v()), (0.06, v(-6, 0, 6)), (0.2, v(-2, 0, 2)), (0.4, v())])
    hurt.rot("Head", [(0, v()), (0.06, v(-16, 14, 0)), (0.2, v(-4, 4, 0)), (0.4, v())])
    both(hurt, "Ear", [(0, v()), (0.06, v(0, 44, 0)), (0.25, v(0, 20, 0)), (0.4, v())])
    hurt.rot("Tail", [(0, v()), (0.06, v(-40)), (0.25, v(-14)), (0.4, v())])
    death = Clip("death", 0.9, "once", 7)
    # It rolls onto its side as the legs fold, the head sinking and the tail going limp.
    death.pos("Torso", [(0, v()), (0.4, v(0, -4)), (0.9, v(0, -7))])
    death.rot("Torso", [(0, v()), (0.4, v(0, 0, 30)), (0.9, v(0, 0, 76))])
    both(death, "Arm", [(0, v()), (0.4, v(20)), (0.9, v(34))])
    both(death, "ArmLower", [(0, v()), (0.9, v(50))])
    both(death, "Leg", [(0, v()), (0.4, v(-14)), (0.9, v(-30))])
    both(death, "LegLower", [(0, v()), (0.9, v(40))])
    death.rot("Neck", [(0, v()), (0.9, v(30))])
    death.rot("Tail", [(0, v()), (0.9, v(16))])
    spawn = Clip("spawn", 0.45, "once", 8)
    spawn.pos("Torso", [(0, v(0, -3)), (0.2, v(0, 0.8)), (0.45, v())])
    spawn.rot("Head", [(0, v(20)), (0.2, v(-6)), (0.45, v())])
    return [idle, walk, run, crouch, pounce, hurt, death, spawn]


# ---- the venom spitter ---------------------------------------------------------------------------

TOAD_SKIN = hell.palette("081e2b 0d3744 105560 208384 5ab4a1")
VENOM = hell.palette("80511a bd811c eab931 ffde55 fff3a0")
TOAD_HIDE = hell.surface(TOAD_SKIN)
TOAD_EYE = critters.amphibian_eye(TOAD_SKIN)
TOAD_PAD = hell.surface(TOAD_SKIN, {"up": ("44144144", "33133133", "23233232", "22333322", "12222221"),
                                    "north": ("33133133", "11011011")})
TOAD_FACE = hell.surface(TOAD_SKIN, {"north": ("3322333333332233", "2343333443333432", "23..11....11..32",
                                              "32..00....00..23", "3333223333223333", "2yy2333333332yy2",
                                              "1111111111111111", "mmmmmmmmmmmmmmmm")},
                         accents={"y": VENOM[3], "m": (100, 32, 52)})


def poison_marks(face, x, y, w, h, ax, ay):
    """Yellow ocelli on the back and hindquarters, with a dark border and a bright center."""
    if face in ("up", "east", "west"):
        u = x if face == "up" else front_dist(face, x, y, w, h)
        dx, dy = (u + 5 * (y // 9)) % 11 - 5, y % 9 - 4
        radius = dx * dx + dy * dy
        if radius <= 10:
            return TOAD_SKIN[0] if radius > 5 else VENOM[3 if dy <= 0 else 2]
    return TOAD_HIDE(face, x, y, w, h, ax, ay)


SPITTER = {
    "name": "venom_spitter",
    "uuid": 0x90,
    "skin": 192, "texels_per_unit": 2,
    "bones": ("Torso", "Head", "Jaw", "ArmR", "ArmL", "LegR", "LegL", "LegLowerR", "LegLowerL"),
    "parents": {"Head": "Torso", "Jaw": "Head", **both_parents("Arm", "Torso"), **both_parents("Leg", "Torso"),
                **both_parents("LegLower", "Leg", paired_parent=True)},
    "origins": {"Torso": (0, 5, 0), "Head": (0, 8, -5), "Jaw": (0, 6, -6),
                **sides({"Arm": (4, 4, -4), "Leg": (5, 4, 4), "LegLower": (6, 1.5, 7)})},
    "shapes": {
        "body": (1, .83), "head": (1, .88), "jaw": (.83, 1), "sac": (.66, 1),
        "eye": (1, .82), "brow": (.97, .74, 0, 22.5), "gland": (1, .68),
        "foreleg": (.69, 1, 22.5, 0, 1), "palm": (1, .74), "thigh": (.94, .79), "foot": (1, .75),
    },
    "cubes": [
        ("body", "Torso", (-6.1, 2, -5.8), (6.1, 10.5, 7), poison_marks),
        ("head", "Head", (-5.74, 6.86, -12.28), (5.74, 11.17, -4.48), TOAD_FACE),
        *pair("eye", "Head", (2.1, 10.1, -11.58), (5.27, 13.22, -8.74), TOAD_EYE, shared=True),
        *pair("brow", "Head", (2.22, 11.63, -10.14), (5.54, 13.51, -6.12), TOAD_HIDE, shared=True),
        *pair("gland", "Head", (4.59, 7.44, -8.85), (6.33, 10.75, -5.1), hell.surface(VENOM), shared=True),
        ("jaw", "Jaw", (-5.48, 4.8, -12.17), (5.48, 7, -5.53),
         hell.surface(critters.CREAM, {"up": ("1111", "1221", "1221", "1111")})),
        ("sac", "Jaw", (-3.81, 2.62, -11.23), (3.81, 5.71, -5.67),
         hell.surface(VENOM, hell.sides(("22233222", "33344333", "23333332", "11222211")))),
        *pair("foreleg", "Arm", (2.73, .52, -6.32), (5.47, 6.28, -2.39), TOAD_HIDE),
        *pair("palm", "Arm", (4.15, 0, -8.32), (7.94, 1.24, -3.32), TOAD_PAD),
        *pair("thigh", "Leg", (3.47, .9, .54), (8.64, 7.27, 8.24), poison_marks),
        *pair("foot", "LegLower", (4.34, 0, 5.13), (8.58, 1.86, 11.2), TOAD_PAD),
    ],
}


def spitter_clips():
    idle = Clip("idle", 2.4, "loop", 1)
    # Squatting: the throat pumps (the jaw dropping a hair), the body breathes and the head turns.
    idle.pos("Torso", [(0, v()), (1.2, v(0, 0.3)), (2.4, v())])
    idle.rot("Jaw", [(0, v()), (0.3, v(6)), (0.6, v()), (0.9, v(6)), (1.2, v()), (2.4, v())])
    idle.rot("Head", [(0, v()), (1.4, v()), (1.6, v(0, 18, 0)), (2.2, v(0, 18, 0)), (2.4, v()),])
    walk = Clip("walk", 0.6, "loop", 2)
    # A hop: the hind legs kick out straight and the body flies a block, landing on the forelegs.
    walk.pos("Torso", [(0, v()), (0.15, v(0, 3)), (0.3, v(0, 2)), (0.45, v(0, 0.3)), (0.6, v())])
    walk.rot("Torso", [(0, v()), (0.15, v(-12)), (0.45, v(8)), (0.6, v())])
    both(walk, "Leg", [(0, v()), (0.12, v(50)), (0.35, v(20)), (0.6, v())])
    both(walk, "LegLower", [(0, v()), (0.12, v(-30)), (0.35, v(-10)), (0.6, v())])
    both(walk, "Arm", [(0, v()), (0.3, v(-40)), (0.5, v(10)), (0.6, v())])
    spit = Clip("spit", 0.8, "once", 3)
    # Rears up with the throat swelling, then snaps the head forward with the jaw thrown open as the glob leaves
    # the mouth (release, 0.45 s).
    spit.pos("Torso", [(0, v()), (0.3, v(0, 1.2, 1)), (0.45, v(0, 0.4, -1.5)), (0.8, v())])
    spit.rot("Torso", [(0, v()), (0.3, v(-18)), (0.45, v(10)), (0.8, v())])
    spit.rot("Head", [(0, v()), (0.3, v(-14)), (0.45, v(12)), (0.8, v())])
    spit.rot("Jaw", [(0, v()), (0.3, v(10)), (0.4, v(4)), (0.45, v(44)), (0.6, v(30)), (0.8, v())])
    spit.tracks["Jaw"]["scale"] = [(0, v(1, 1, 1)), (.32, v(1.1, 1.28, 1.04)), (.45, v(1, .91, 1)),
                                    (.61, v(1, 1, 1)), (.8, v(1, 1, 1))]
    spit.event(0.45, "release")
    hurt = Clip("hurt", 0.35, "once", 4)
    hurt.pos("Torso", [(0, v()), (0.06, v(0, 1)), (0.35, v())])
    hurt.rot("Torso", [(0, v()), (0.06, v(-8, 0, 6)), (0.35, v())])
    hurt.rot("Jaw", [(0, v()), (0.06, v(24)), (0.35, v())])
    death = Clip("death", 0.8, "once", 5)
    # It flips onto its back, the legs curled up.
    death.pos("Torso", [(0, v()), (0.3, v(0, 3)), (0.8, v(0, 5))])
    death.rot("Torso", [(0, v()), (0.3, v(0, 0, 90)), (0.8, v(0, 0, 178))])
    both(death, "Leg", [(0, v()), (0.8, v(-40))])
    both(death, "Arm", [(0, v()), (0.8, v(-50))])
    death.rot("Jaw", [(0, v()), (0.8, v(20))])
    spawn = Clip("spawn", 0.4, "once", 6)
    spawn.pos("Torso", [(0, v(0, -2)), (0.2, v(0, 1)), (0.4, v())])
    return [idle, walk, spit, hurt, death, spawn]


def outputs():
    files = []
    for rig, clips in ((STALKER, stalker_clips()), (SPITTER, spitter_clips())):
        files.append((os.path.join(hell.ENTITY_DIR, rig["name"] + ".bbmodel"),
                      critters.project_text(rig, clips).encode("utf-8"), True))
        files.append((os.path.join(hell.ENTITY_DIR, rig["name"] + ".png"), hell.skin(rig), False))
    return files


if __name__ == "__main__":
    hell.main(outputs)
