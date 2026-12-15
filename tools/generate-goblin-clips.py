"""Generate the two goblin rigs, pixel skins and animation clips. Use --check to verify them.

Both share the original six pivots and hand anchors. Keep throw release at 0.42 s and
melee impact at 0.30 s for Goblin.ValidateContent and the attack simulation.
"""
import importlib.util
import json
import os

_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(os.path.dirname(__file__),
                                                                        "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)
Clip, v, cycle, pair = hell.Clip, hell.v, hell.cycle, hell.pair
TORSO, HEAD, ARM_R, ARM_L, LEG_R, LEG_L = hell.BONES

MOSS = hell.palette("17372e 285339 47743a 71a340 a6cd54 d6e982")
HIDE = hell.palette("241821 46252a 743c2d a85f37 d99655")
LEATHER = hell.carved(HIDE[1:])
DARK = hell.carved(HIDE[:4])
BONE = hell.carved(hell.palette("81614a c79e6b e7ce98 fff2c8"))
BRASS = hell.carved(hell.palette("8a4219 c77b1d f3b833 ffe375"))
RED = hell.carved(hell.palette("571630 952039 ca3a32 f86a3e"))
TEAL = hell.carved(hell.palette("113948 125967 198889 58cbb1"))


def eyes(face, x, y, w, h, ax, ay):
    return (255, 213, 65) if face == "north" else HIDE[0]


def rig(chief):
    skin = hell.carved(MOSS[1:5] if chief else MOSS[2:])
    shade = hell.carved(MOSS[:4] if chief else MOSS[1:5])
    cloth = RED if chief else TEAL
    shapes = {
        "tunic": (0.79, 1), "skirt": (1.18, 0.94), "chin": (0.82, 1),
        "ear": (1, 0.42, -67.5, 0, 0), "ear_fold": (1, 0.46, -67.5, 0, 0),
        "brow": (1, 0.85, 22.5), "nose": (1, 0.58, 0, 22.5),
        "tusk": (1, 0.45, -22.5, 0, 0), "scarf": (0.88, 1),
        "sash": (1, 1, -45), "bracer": (0.85, 1), "boot": (1, 0.84),
        "cape": (1.22, 1), "pauldron": (1.14, 0.68, -22.5),
        "rim": (1, 1, -22.5), "crest": (1, 0.78, 0, 22.5, 0),
        "badge": (1, 1, 45), "pouch": (0.85, 1), "knot": (1, 1, 22.5),
    }
    parts = [
        ("tunic", TORSO, (-4, 6, -2.2), (4, 14, 2.2), DARK),
        ("skirt", TORSO, (-3.6, 5, -2.4), (3.6, 8, 2.4), cloth),
        ("sash", TORSO, (-1, 6, -3), (1, 15, -2), LEATHER),
        ("belt", TORSO, (-4, 7, -2.85), (4, 9, 2.85), DARK),
        ("clasp", TORSO, (-1, 7, -3.4), (1, 9, -2.8), BRASS),
        ("scarf", TORSO, (-4.25, 12, -3), (4.25, 14.3, 3), cloth),
        ("skull", HEAD, (-4, 14.5, -4), (4, 21, 3), skin),
        ("chin", HEAD, (-3.6, 13.6, -5), (3.6, 16.4, 0), shade),
        ("grin", HEAD, (-2.7, 15, -5.1), (2.7, 15.8, -4), DARK),
        *pair("tusk", HEAD, (1.6, 14.7, -5.6), (2.6, 16.5 if chief else 16, -4.6), BONE),
        *pair("eye", HEAD, (0.6, 16.6, -4.3), (3.45, 18.5, -4), DARK),
        *pair("iris", HEAD, (1, 16.9, -4.45), (2.5, 18.1, -4.25), eyes),
        *pair("brow", HEAD, (0.2, 18, -4.85), (4.1, 19.35, -3.4), shade),
        ("nose", HEAD, (-1.1, 15.6, -6), (1.1, 18.5, -3.7), skin),
        *pair("ear", HEAD, (1.75, 17, -1.6), (5.25, 22, 0.6), skin),
        *pair("ear_fold", HEAD, (2.7, 17, -1.85), (4.7, 20.7, -1.35), shade),
        *pair("arm", "Arm", (4.1, 5, -1.4), (6.9, 13.5, 1.4), skin),
        *pair("bracer", "Arm", (3.85, 6.6, -1.65), (7.15, 9.6, 1.65), LEATHER),
        *pair("leg", "Leg", (0.6, 1, -1.4), (3.4, 6, 1.4), shade),
        *pair("boot", "Leg", (0.35, 0, -2.25), (3.65, 2.75, 1.6), DARK),
    ]
    if chief:
        parts += [
            ("cape", TORSO, (-4, 4, 2.6), (4, 14, 4), RED),
            *pair("pauldron", "Arm", (3.5, 11.5, -2.6), (8, 14.8, 2.6), BONE),
            *pair("rim", "Arm", (3.6, 11, -2.8), (8.5, 12, 2.8), BRASS),
            *pair("cuff", "Arm", (3.8, 7, -1.7), (7.2, 8, 1.7), BRASS),
            ("headband", HEAD, (-4.3, 19.4, -4.3), (4.3, 21.4, 3.3), RED),
            ("badge", HEAD, (-1, 19.4, -4.8), (1, 21.4, -4.2), BRASS),
            ("crest", HEAD, (-1.35, 20, -2), (1.35, 24, 3), RED),
            *pair("ring", HEAD, (5.3, 16.5, -1.8), (6.3, 18.5, -0.7), BRASS),
        ]
    else:
        parts += [
            ("pouch", TORSO, (-4.4, 5.6, -3.7), (-1.5, 8.6, -1.6), LEATHER),
            ("flap", TORSO, (-4.5, 7.2, -4), (-1.4, 8.6, -3.5), DARK),
            ("knot", TORSO, (2, 11, -3.4), (4, 13, -2.5), TEAL),
            ("satchel", TORSO, (-3, 8, 2), (3, 12, 4), LEATHER),
        ]
    return {"name": "goblin_chieftain" if chief else "goblin", "uuid": 0xb1 if chief else 0xb0,
            "skin": 96, "cubes": parts, "shapes": shapes,
            "origins": {TORSO: (0, 6, 0), HEAD: (0, 14, 0), ARM_R: (5.5, 13, 0), ARM_L: (-5.5, 13, 0),
                        LEG_R: (2, 6, 0), LEG_L: (-2, 6, 0)}}


def idle(chief):
    c = Clip("idle", 2.4, "loop", 1)
    # The scout checks both flanks in quick glances. The chief watches over the shield.
    lift = 0.35 if chief else 0.72
    c.pos(TORSO, [(0, v()), (0.95, v(0, lift)), (1.45, v(0, lift * 0.8)), (2.4, v())])
    c.rot(TORSO, [(0, v(4)), (1.1, v(0, -3, 2)), (2.4, v(4))])
    if chief:
        c.rot(HEAD, [(0, v(-3)), (0.9, v(-6, 10)), (1.6, v(-4, 9)), (2.4, v(-3))])
        c.rot(ARM_L, [(0, v(-15, 0, -8)), (1.1, v(-20, 0, -6)), (2.4, v(-15, 0, -8))])
        c.rot(ARM_R, [(0, v(5, 0, 10)), (1.2, v(0, 0, 13)), (2.4, v(5, 0, 10))])
    else:
        c.rot(HEAD, [(0, v(-3)), (0.4, v(-2)), (0.58, v(-8, 23, -6)), (0.94, v(-7, 21, -4)),
                     (1.17, v(-2)), (1.65, v()), (1.87, v(-5, -17, 5)), (2.15, v(-4, -15, 3)), (2.4, v(-3))])
        c.rot(ARM_R, [(0, v(-8, 0, 7)), (1, v(-23, 0, 12)), (2.4, v(-8, 0, 7))])
        c.rot(ARM_L, [(0, v(4, 0, -7)), (1, v(-5, 0, -11)), (2.4, v(4, 0, -7))])
    return c


def walk(chief):
    c = Clip("walk", 0.8, "loop", 2)
    t = [0, 0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8]
    # Compress just after contact and lift the passing foot. Both hips are independent roots.
    bounce = 0.6 if chief else 1.0
    c.pos(TORSO, cycle(t, [0, -0.45, 0.52, 0.36, 0, -0.45, 0.52, 0.36, 0], lambda y: v(0, y * bounce)))
    lean = 4 if chief else 10
    c.rot(TORSO, cycle(t, [9, 7, 0, -6, -9, -7, 0, 6, 9], lambda a: v(lean, a, a / 3)))
    c.rot(HEAD, cycle(t, [7, 6, 1, -4, -7, -6, -1, 4, 7], lambda a: v(-lean, -a, -a / 3)))
    for leg, arm, phase, roll in [(LEG_R, ARM_R, 0, 9), (LEG_L, ARM_L, 4, -9)]:
        angles = [32, 20, 0, -21, -32, -27, -7, 21]
        lift = [0, 0, 0, 0, 0, 0.76, 1.3, 0.68]
        stride = [angles[(i + phase) % 8] for i in range(9)]
        c.rot(leg, cycle(t, stride, lambda a: v(a)))
        c.pos(leg, [(time, v(0, lift[(i + phase) % 8] * bounce)) for i, time in enumerate(t)])
        swing = 0.28 if chief and arm == ARM_L else 0.85 if chief else 1.25
        rest = -17 if chief and arm == ARM_L else -5
        c.rot(arm, cycle(t, stride, lambda a: v(rest - a * swing, 0, roll)))
    return c


def throw():
    c = Clip("throw", 0.7, "once", 3)
    # Coil, hold the stone outside the ear, then lead the release with the chest.
    c.pos(TORSO, [(0, v()), (0.12, v(0, -1)), (0.3, v(0, 0.45)), (0.42, v(0, 0, -0.8)),
                  (0.51, v(0, -0.6, -0.6)), (0.7, v())])
    c.rot(TORSO, [(0, v()), (0.12, v(9, -12)), (0.28, v(-14, -28, -7)), (0.34, v(-8, -24, -4)),
                  (0.42, v(15, 18, 6)), (0.51, v(21, 24, 8)), (0.7, v())])
    c.rot(HEAD, [(0, v()), (0.28, v(9, 23, 5)), (0.42, v(-10, -15)), (0.51, v(-12, -20)), (0.7, v())])
    c.rot(ARM_R, [(0, v()), (0.12, v(32, 0, 28)), (0.22, v(-85, -38, 55)), (0.28, v(-159, -12, -35)),
                  (0.34, v(-162, -12, -34)), (0.42, v(-81, 0, 8)), (0.52, v(-20, 0, -15)), (0.7, v())])
    c.rot(ARM_L, [(0, v()), (0.28, v(-75, 0, -18)), (0.42, v(14, 0, -18)), (0.52, v(32)), (0.7, v())])
    c.rot(LEG_L, [(0, v()), (0.28, v(-24)), (0.42, v(-16)), (0.7, v())])
    c.pos(LEG_L, [(0, v()), (0.28, v(0, 1.4)), (0.39, v()), (0.7, v())])
    c.rot(LEG_R, [(0, v()), (0.28, v(6)), (0.48, v(22)), (0.7, v())])
    c.event(0.42, "release")
    return c


def melee(chief):
    c = Clip("melee", 0.5, "once", 4)
    # A compact jab for the scout and a wider, shield-led slash for the chief.
    twist = 34 if chief else 18
    c.pos(TORSO, [(0, v()), (0.13, v(0, -0.65, 0.5)), (0.22, v(0, -0.4)),
                  (0.3, v(0, 0, -1.2)), (0.37, v(0, -0.45, -0.8)), (0.5, v())])
    c.rot(TORSO, [(0, v()), (0.13, v(-9, -twist)), (0.22, v(-6, -twist)),
                  (0.3, v(15, twist)), (0.37, v(18, twist)), (0.5, v())])
    c.rot(HEAD, [(0, v()), (0.18, v(8, twist * 0.7)), (0.32, v(-8, -twist * 0.75)), (0.5, v())])
    wind = v(-112, -45, 12) if chief else v(28, 0, 28)
    c.rot(ARM_R, [(0, v()), (0.14, wind), (0.22, wind), (0.3, v(-86, 8)),
                  (0.37, v(-50, 28, -16)), (0.5, v())])
    c.rot(ARM_L, [(0, v()), (0.18, v(-25, 0, 14)), (0.32, v(14, 0, -16)), (0.5, v())])
    c.rot(LEG_L, [(0, v()), (0.18, v(8)), (0.3, v(-22)), (0.5, v())])
    c.rot(LEG_R, [(0, v()), (0.18, v(-8)), (0.3, v(16)), (0.5, v())])
    c.event(0.3, "impact")
    return c


def hurt():
    c = Clip("hurt", 0.4, "once", 5)
    # Additive flinch: snap back, arms flung out, then settle past rest once.
    c.rot(TORSO, [(0, v()), (0.06, v(-16, 0, 5)), (0.16, v(-5, 0, 2)), (0.28, v(2, 0, 0)), (0.4, v())])
    c.rot(HEAD, [(0, v()), (0.06, v(-20, 10, 0)), (0.18, v(-6, 3, 0)), (0.4, v())])
    c.rot(ARM_R, [(0, v()), (0.06, v(-20, 0, 28)), (0.2, v(-6, 0, 8)), (0.4, v())])
    c.rot(ARM_L, [(0, v()), (0.06, v(-20, 0, -28)), (0.2, v(-6, 0, -8)), (0.4, v())])
    return c


def death():
    c = Clip("death", 0.8, "once", 6)
    # Limbs flail up as the body topples (the fall itself is drawn by Goblin.BodyEffect).
    c.rot(HEAD, [(0, v()), (0.2, v(-28, 14, 0)), (0.8, v(-34, 14, 0))])
    c.rot(ARM_R, [(0, v()), (0.18, v(-95, 0, 24)), (0.5, v(-130, 0, 38)), (0.8, v(-120, 0, 34))])
    c.rot(ARM_L, [(0, v()), (0.18, v(-80, 0, -24)), (0.5, v(-120, 0, -38)), (0.8, v(-110, 0, -34))])
    c.rot(LEG_R, [(0, v()), (0.25, v(25)), (0.8, v(32))])
    c.rot(LEG_L, [(0, v()), (0.25, v(-20)), (0.8, v(-26))])
    return c


def spawn():
    c = Clip("spawn", 0.45, "once", 7)
    # Pops up from a crouch with the arms thrown up, then lands loose.
    c.pos(TORSO, [(0, v(0, -2.2)), (0.18, v(0, 1.2)), (0.32, v(0, -0.4)), (0.45, v())])
    c.rot(ARM_R, [(0, v(-100, 0, 20)), (0.18, v(-110, 0, 30)), (0.45, v())])
    c.rot(ARM_L, [(0, v(-100, 0, -20)), (0.18, v(-110, 0, -30)), (0.45, v())])
    c.rot(HEAD, [(0, v(-12)), (0.18, v(-10)), (0.45, v())])
    return c


def guard():
    c = Clip("guard", 2.0, "once", 8)
    # The chieftain's guard (CB-12): the shield arm swung in across the chest, the dagger drawn back,
    # the body set back behind the board; up within 0.15 s and held for the rest of the clip, which outlasts the
    # longest guard (the mob cuts it when it lowers the guard).
    c.rot(TORSO, [(0, v()), (0.15, v(4, 10, 0)), (2.0, v(3, 10, 0))])
    c.rot(HEAD, [(0, v()), (0.15, v(10, -8, 0)), (2.0, v(10, -8, 0))])
    c.rot(ARM_L, [(0, v()), (0.15, v(-26, 0, 44)), (2.0, v(-24, 0, 43))])
    c.rot(ARM_R, [(0, v()), (0.15, v(-20, 0, 10)), (2.0, v(-20, 0, 10))])
    c.rot(LEG_R, [(0, v()), (0.15, v(10)), (2.0, v(10))])
    c.rot(LEG_L, [(0, v()), (0.15, v(-12)), (2.0, v(-12))])
    return c


def guard_break():
    c = Clip("guard_break", 1.0, "once", 9)
    # A heavy blow smashed the guard: the shield arm flung out wide, the body rocked back and staggering, then a slow
    # recovery to the stance.
    c.rot(TORSO, [(0, v(-6, 10, 0)), (0.12, v(-22, -6, 0)), (0.5, v(-12, 0, 3)), (1.0, v())])
    c.rot(HEAD, [(0, v(10, -8, 0)), (0.12, v(-22, 0, 0)), (0.5, v(-8, 0, 0)), (1.0, v())])
    c.rot(ARM_L, [(0, v(-60, 0, 40)), (0.12, v(-50, 0, -55)), (0.5, v(-20, 0, -30)), (1.0, v())])
    c.rot(ARM_R, [(0, v(-20, 0, 10)), (0.12, v(-40, 0, 45)), (0.5, v(-15, 0, 20)), (1.0, v())])
    c.rot(LEG_R, [(0, v(10)), (0.12, v(-16)), (0.5, v(-6)), (1.0, v())])
    c.rot(LEG_L, [(0, v(-12)), (0.12, v(18)), (0.5, v(8)), (1.0, v())])
    return c


def sleep():
    c = Clip("sleep", 3.2, "loop", 10)
    # A dungeon sleeper (RiggedMob.Doze) lying on its back on a bedroll: the torso leant back flat and the legs raised
    # flat, both lowered so the body rests on the ground, the head lolled to one side, an arm flopped across the chest,
    # breathing slowly. Torso and legs are separate roots, so they share the drop to stay joined at the hip.
    breath = [(0, v(0, -4.6)), (1.6, v(0, -4.25)), (3.2, v(0, -4.6))]
    c.rot(TORSO, [(0, v(-90)), (3.2, v(-90))])
    c.pos(TORSO, breath)
    c.rot(LEG_R, [(0, v(-90, 0, 4)), (3.2, v(-90, 0, 4))])
    c.rot(LEG_L, [(0, v(-88, 0, -6)), (3.2, v(-88, 0, -6))])
    c.pos(LEG_R, [(0, v(0, -4.6)), (3.2, v(0, -4.6))])
    c.pos(LEG_L, [(0, v(0, -4.6)), (3.2, v(0, -4.6))])
    c.rot(HEAD, [(0, v(0, 28, 6)), (1.6, v(-4, 30, 6)), (3.2, v(0, 28, 6))])
    c.rot(ARM_R, [(0, v(-20, 0, 30)), (1.6, v(-24, 0, 32)), (3.2, v(-20, 0, 30))])
    c.rot(ARM_L, [(0, v(0, 0, -12)), (3.2, v(0, 0, -12))])
    return c


def outputs():
    files = []
    for chief in (False, True):
        body = rig(chief)
        clips = [idle(chief), walk(chief), throw(), melee(chief), hurt(), death(), spawn(), sleep()]
        if chief:
            clips.extend([guard(), guard_break()])
        text = hell.inline_number_arrays(json.dumps(hell.project(body, clips), indent=4)) + "\n"
        base = os.path.join(hell.ENTITY_DIR, body["name"])
        files.append((base + ".bbmodel", text.encode("utf-8"), True))
        files.append((base + ".png", hell.skin(body), False))
    return files


if __name__ == "__main__":
    hell.main(outputs)
