"""Underground jungle rigs, in model units (16 per block). Run with Pillow from the repository root.
The three small species use dinosaur_clips. The tyrant retains its Blockbench skeleton and animation tracks.
"""
import importlib.util
import json
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent


def load(name):
    spec = importlib.util.spec_from_file_location(name, HERE / (name + ".py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


dino, clips = load("dinosaur_kit"), load("dinosaur_clips")
mob, kit = dino.mob, dino.kit
ramp, hash2, grid, pick, frame, octagon = kit.ramp, kit.hash2, dino.grid, dino.pick, dino.frame, dino.octagon
barrel, muzzle, lit = dino.barrel, dino.muzzle, dino.lit
SIDE = (1, 0, 0)
INK = ramp("15131e 252331 383746 554e56 766968")
IVORY = ramp("675047 94745a b99b74 ddc69c f6e6bd")
MOUTH = ramp("291623 502031 863345 b75159 e18072")
AMBER = ramp("170f17 fed260 e4792f fff2bc")
RUST = ramp("53222a 87332d b95133 e37d3f f6b958")
JADE = ramp("10202f 133645 195262 287575 43988a 7cbaa0 aed2ac")


def paint(colors, tone=2, size=2):
    """A few connected flecks per facet. Keep the main markings continuous across the UV islands."""
    def sample(t):
        a, b = grid(t)
        col, row = (a + b // size) // (2 * size), b // size
        fleck = hash2(col, row, 49) % 7
        cut = hash2(a // size, b // size, 7) % 8 == 0
        return pick(colors, tone + lit(t) + (fleck == 0) - (fleck == 1) - cut)
    return sample


claw = paint(INK, 1)
bone = paint(IVORY, 3)
charcoal = paint(INK)
jade = paint(JADE, 3)


def blade(rig, name, parent, path, skin, paired=True):
    """A square-section sweep with shared joints, from root to tip. Each station gives center and two radii."""
    rings = []
    for i, (x, y, z, w, h) in enumerate(path):
        tangent = kit.sub(path[min(i + 1, len(path) - 1)][:3], path[max(0, i - 1)][:3])
        rings.append(frame((x, y, z), tangent, SIDE, w, h))
    if paired:
        mob.loft_pair(rig, name, parent, rings, skin)
    else:
        rig.loft(name, parent, rings, skin)


def teeth(rig, bone_name, row):
    for x, y, z, w, length in row:
        blade(rig, "fang", bone_name, [(x, y, z, w * .62, w), (x, y - length, z + w * .45, w * .26, w * .32)], bone)


def raptor_hide(t):
    # Broken ivory racing stripe, with deep blue chevrons down the back.
    y, z = t.py, t.pz
    mid = 19 + max(0, z - 8) * .055
    depth = max(1, 4.4 - max(0, z - 4) * .14)
    band = (y - mid) / depth
    if band < -.43:
        return bone(t)
    if -.15 < band < .08 and z < 19:
        return JADE[6]
    if band > .08 and (z + .7 * y) % 5.5 < 1.25 + band:
        return JADE[1 + lit(t)]
    return jade(t)


def raptor_face(t):
    if t.ny < -.6:
        return MOUTH[1]
    if -22.8 < t.pz < -21.35 and 28.35 < t.py < 29.23 and abs(t.px) > 1.35:
        return INK[0]
    if t.py < 27.85:
        return bone(t)
    if 28.4 < t.py < 30.9 and t.pz > -19.4:
        return INK[1]
    return jade(t)


def quill(t):
    if t.pz > -8 or t.py > 35:
        return IVORY[4]
    return pick(RUST, 1 + lit(t) + (t.py > 32) + (t.pz > -11))


RAPTOR_LEG = dino.Leg((17.5, 2.6), (10.6, -1.8), (4.8, 3.6), -1, "Leg", "Shin", "Foot")


def raptor():
    rig = kit.Rig("raptor", 256, mob.DENSITY)
    rig.bone("Torso", (0, 17.5, 2.6))
    rig.bone("Neck", (0, 20.6, -6.4), "Torso")
    rig.bone("Head", (0, 28.2, -12.6), "Neck")
    rig.bone("Jaw", (0, 27.3, -13.4), "Head")
    rig.bone("Crest", (0, 30.4, -13.4), "Head")
    rig.bone("Tail", (0, 18.9, 9.0), "Torso")
    rig.bone("TailMid", (0, 19.6, 18.0), "Tail")
    rig.bone("TailTip", (0, 20.0, 27.0), "TailMid")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Arm" + side, (2.9 * s, 18.0, -4.8), "Torso")
        rig.bone("ArmLower" + side, (3.7 * s, 13.8, -3.0), "Arm" + side)
        rig.bone("Leg" + side, (2.9 * s, 17.5, 2.6), "Torso")
        rig.bone("Shin" + side, (3.4 * s, 10.6, -1.8), "Leg" + side)
        rig.bone("Foot" + side, (3.4 * s, 4.8, 3.6), "Shin" + side)

    rig.loft("mantle", "Torso", [barrel(-8, 20, 3, 3.6), barrel(-4, 19, 4.4, 5.2),
                                 barrel(4, 18.6, 4.1, 4.5), barrel(10, 19, 2.5, 2.7)], raptor_hide)
    for parent, a, b in (("Tail", (8, 19, 3, 3.3), (19, 19.6, 2, 2)),
                         ("TailMid", (17, 19.6, 2.1, 2), (28, 20, 1.3, 1.35)),
                         ("TailTip", (26, 20, 1.45, 1.4), (38, 20.5, .55, .5))):
        rig.loft("tail", parent, [barrel(*a), barrel(*b)], raptor_hide)
    for x, end in ((1.2, 39), (2.6, 36)):
        blade(rig, "tail fan", "TailTip", [(.55, 20.4, 27, .6, .55), (x, 20.6, 33, 1.2, .4),
                                            (x * 1.65, 20.8, end, .4, .2)], lambda t: RUST[3] if t.pz > 34 else charcoal(t))
    blade(rig, "throat", "Neck", [(0, 19.7, -5.4, 3.2, 4.4), (0, 23.6, -9, 2.4, 3),
                                  (0, 28.8, -12.8, 2.2, 2.6)], lambda t: bone(t) if t.nz < -.4 else jade(t), False)
    rig.loft("skull", "Head", [muzzle(-10.4, 31, 27, 1.8, 2.3), muzzle(-14, 32.4, 27, 2.6, 3.2),
                               muzzle(-18, 31.6, 27, 2.5, 3), muzzle(-19, 30.1, 27, 1.9, 2.4),
                               muzzle(-23.4, 29.7, 27, 1.5, 1.95)], raptor_face)
    rig.loft("jaw", "Jaw", [muzzle(-12, 27.3, 25, 2, 2.3), muzzle(-18, 26.85, 25, 2.3, 2.4),
                             muzzle(-23, 26.85, 25.5, 1.4, 1.6)], lambda t: MOUTH[2] if t.ny > .4 else bone(t))
    teeth(rig, "Head", [(2.23, 27.25, -19, .48, .95), (2, 27.25, -21.5, .55, 1.2)])
    dino.eyes(rig, "Head", (3.22, 28.65, -17.8), AMBER, charcoal)
    blade(rig, "cheek", "Head", [(2.6, 28.5, -15.4, .58, .85), (3.6, 28.3, -10.8, .24, .45)], bone)
    for x, y, z, end in ((.6, 35.7, -7.7, 32), (1.6, 34, -5.5, 31.5), (2.1, 31.3, -6.5, 30)):
        blade(rig, "swept crest", "Crest", [(x, end, -15, .75, .95), (x * 1.3, y - .4, z - 3, .78, 1.15),
                                             (x * 1.75, y, z, .35, .28)], quill)

    blade(rig, "upper arm", "Arm*", [(3.2, 19.5, -5, 1.5, 2), (4.6, 13.1, -2.8, 1, 1.15)], jade)
    blade(rig, "wrist", "ArmLower*", [(4.35, 13.7, -2.4, 1.2, 1.35), (4.2, 12.4, -8.9, 1, 1)], charcoal)
    for z in (-7, -4.5):
        blade(rig, "cuff", "ArmLower*", [(5, 13, z, .65, 1.3), (5.9, 10.5, z + 4, .35, .7)], paint(RUST, 2))
    for x in (3.65, 4.85):
        blade(rig, "hook", "ArmLower*", [(x, 12.6, -8, .5, .55), (x, 12, -10.4, .43, .56),
                                          (x, 10.2, -11, .15, .15)], claw)
    blade(rig, "haunch", "Leg*", [(3, 20.6, 3, 2.2, 3.4), (3.65, 15.8, 1, 2.5, 3.55),
                                   (3.5, 10, -2, 1.4, 1.7)], lambda t: JADE[1] if 13 < t.py + .7*t.pz < 15 else jade(t))
    blade(rig, "shin", "Shin*", [(3.5, 11.1, -2.3, 1.46, 1.7), (3.5, 8, .4, 1.4, 1.6),
                                  (3.5, 4.4, 4, 1, 1.1)], lambda t: jade(t) if t.py > 8 else charcoal(t))
    blade(rig, "ankle", "Foot*", [(3.5, 5.5, 4, 1.1, 1.25), (3.5, 1, .45, 1.45, 1.3)], charcoal)
    for x in (3, 4.45):
        blade(rig, "toe", "Foot*", [(x, .8, 1.8, .77, .8), (x, .8, -3.2, .65, .8)], charcoal)
        blade(rig, "claw", "Foot*", [(x, .68, -3, .62, .65), (x, .34, -5, .18, .2)], claw)
    blade(rig, "sickle", "Foot*", [(2.45, 1.4, .25, .7, .75), (1.95, 3.25, -1.7, .6, .65),
                                    (1.85, 3, -3.4, .48, .5), (1.85, 1.65, -4.6, .14, .14)], bone)
    return rig


def sail(t):
    # A dark trailing border, a sun spot at the wrist and pale bars near the tip.
    x, z = abs(t.px), t.pz
    edge = max(7.8 - .25 * x, 1 + .13 * (x - 27)) - z
    radius = math.hypot((x - 19) * .82, z + 1.9)
    if radius < 3.7:
        return INK[1] if radius < 1.95 else IVORY[3] if radius < 2.75 else RUST[0]
    if edge < .65 or x > 35 or x < 5:
        return charcoal(t)
    if edge < 1.55 or 29 < x - .45 * z < 31.5:
        return bone(t)
    shadow = (x + .36 * z) % 6 < .85
    return pick(RUST, 3 - shadow - (z > 1) - (t.ny < 0))


sail_crest = paint(RUST, 3)


def bill(t):
    if t.py < 11.7 or t.pz < -26 or (-20 < t.pz < -18 and 12.4 < t.py < 13.3):
        return claw(t)
    if t.pz < -16.8:
        return RUST[3 + (t.ny > .3)]
    return bone(t) if t.py < 12.3 else charcoal(t)


PTERO_LEG = dino.Leg((8.6, 6.0), (4.8, 4.6), (1.0, 6.2), -1, "Leg", "Shin", "Foot")


def pterodactyl():
    rig = kit.Rig("pterodactyl", 256, mob.DENSITY)
    rig.bone("Torso", (0, 8.6, 6.0))
    rig.bone("Neck", (0, 10.8, -5.6), "Torso")
    rig.bone("Head", (0, 12.2, -12.2), "Neck")
    rig.bone("Jaw", (0, 11.5, -14.0), "Head")
    rig.bone("Tail", (0, 9.6, 8.6), "Torso")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Arm" + side, (2.8 * s, 11.0, -3.4), "Torso")
        rig.bone("WingMid" + side, (13.0 * s, 11.0, -5.6), "Arm" + side)
        rig.bone("WingTip" + side, (23.0 * s, 11.0, -8.6), "WingMid" + side)
        rig.bone("Leg" + side, (1.9 * s, 8.6, 6.0), "Torso")
        rig.bone("Shin" + side, (2.1 * s, 4.8, 4.6), "Leg" + side)
        rig.bone("Foot" + side, (2.1 * s, 1.0, 6.2), "Shin" + side)

    rig.loft("chest", "Torso", [barrel(-7, 10.6, 2.5, 2.5), barrel(-3, 10, 4.3, 4),
                                barrel(3, 9.6, 3.6, 3.5), barrel(9, 9.6, 1.4, 1.7)],
             lambda t: bone(t) if t.py < 10.2 else charcoal(t))
    blade(rig, "tail", "Tail", [(0, 9.6, 8, 1.25, 1.25), (0, 9.6, 12.5, 2.25, .45),
                                (0, 9.6, 16, .45, .2)], paint(RUST), False)
    rig.loft("neck", "Neck", [barrel(-5, 10.5, 2.3, 2.6), barrel(-9, 11.4, 1.9, 2), barrel(-13, 12, 2, 2)],
             lambda t: bone(t) if t.py < 12 else charcoal(t))
    rig.loft("mask", "Head", [muzzle(-10, 14, 11, 1.6, 1.9), muzzle(-13, 16.2, 11.4, 2.25, 2.8),
                              muzzle(-17, 15.1, 11.4, 1.9, 2.4), muzzle(-21, 13.7, 11.4, 1.15, 1.6),
                              muzzle(-29, 11.9, 11.2, .25, .45)], bill)
    rig.loft("pouch", "Jaw", [muzzle(-12, 11.35, 9, 1.9, 2), muzzle(-17, 11.35, 8.8, 2, 2.1),
                              muzzle(-28.6, 11.25, 10.6, .25, .4)], lambda t: MOUTH[1] if t.ny > .4 else bone(t))
    blade(rig, "sail crest", "Head", [(0, 14, -15, 1.35, 2.2), (0, 17.6, -10, 1, 3.3),
                                      (0, 21, -3.5, .4, 1.2)], lambda t: bone(t) if t.pz > -7 else sail_crest(t), False)
    dino.eyes(rig, "Head", (2.78, 12.6, -16.3), AMBER, charcoal)

    # Convex panels meet along the full chord at each hinge. Split the outer hand before the swept tip.
    stations = [(2, -3.4, 9.8), (13, -5.6, 5.4), (23, -8.6, 4), (31, -4.8, 2.7), (41, 3.6, 4.35)]
    radii = (1.65, 1.05, 1.15, .78, .38)

    def wrist(pos, z, r):
        return frame((pos, 11, z), SIDE, (0, 0, 1), r * 1.25, r)

    for i, owner in enumerate(("Arm*", "WingMid*", "WingTip*", "WingTip*")):
        x, lead, rear = stations[i]
        end, front, trail = stations[i + 1]
        mob.plate_pair(rig, "membrane", owner, [(x, 11, lead), (end, 11, front), (end, 11, trail),
                                                (x, 11, rear)], .21, sail, axis=1)
        mob.loft_pair(rig, "spar", owner, [wrist(x, lead, radii[i]), wrist(end, front, radii[i+1])],
                      lambda t: bone(t) if 21.5 < abs(t.px) < 24.5 else charcoal(t))
    for x in (22.4, 23.75):
        blade(rig, "thumb", "WingTip*", [(x, 11, -8.8, .55, .75), (x, 11.4, -11, .45, .48),
                                         (x, 10.4, -12.3, .12, .12)], bone)
    blade(rig, "leg", "Leg*", [(1.8, 9, 6, 1.5, 2), (2.1, 4.2, 4.45, .88, 1)], charcoal)
    blade(rig, "heel", "Shin*", [(2.1, 5, 4.4, .92, 1), (2.1, .5, 6.45, .7, .7)], paint(RUST))
    for angle in (-22.5, 0, 22.5):
        mob.box_pair(rig, "toe", "Foot*", (1.6, 0, 2.4), (2.6, 1, 6.6), claw, turn=(0, angle, 0), about=(2.1, .4, 6.2))
    return rig


FERN = ramp("1c2c32 304449 425f5c 5b7a6b 82966d a8b87a cfd394")
moss = paint(FERN, 3, 4)
WOOD = ramp("352116 4f3320 6d482b 8a5f38 a5794a")
LEATHER = ramp("301c19 49291f 633626 80492e 995f3c b07a4e")
CLOTH = ramp("1b2b33 28434b 3a6066 5b8483")
BRASS = ramp("4b2a0f 7f541e b37b2f d9a550")


def planks(t):
    a, _ = grid(t)
    if t.y in (0, t.h - 1) or t.x in (0, t.w - 1):
        return WOOD[1 if t.y else 2]
    return pick(WOOD, 3 + (t.ny > 0.5) - (t.y % 5 == 4) * 2 - (hash2(a // 5, t.y // 5, 3) % 3 == 0))


def hide_strap(t):
    return pick(LEATHER, 2 + lit(t) + (t.x % 4 == 1) - (t.x in (0, t.w - 1)))


def seat(t):
    return pick(LEATHER, 3 + (abs(t.px) < 1.2 and t.ny > 0.5) + lit(t) - (t.y in (0, t.h - 1)))


def rug(t):
    """A teal blanket with a rust hem and a row of lozenges."""
    edge = min(t.y, t.h - 1 - t.y, t.x, t.w - 1 - t.x)
    if edge == 0:
        return RUST[2]
    if edge == 1:
        return RUST[1]
    lozenge = abs(t.x % 8 - 4) + abs(t.y % 8 - 4)
    return CLOTH[3 if lozenge < 2 else 1 if lozenge == 4 else 2]


def brass(t):
    return pick(BRASS, 2 + lit(t))


FORE_LEG = dino.Leg((20.5, -12.0), (10.0, -11.2), (0.0, -12.4), 1, "Arm", "ArmLower")
HIND_LEG = dino.Leg((22.0, 13.0), (10.6, 11.8), (0.0, 13.6), -1, "Leg", "LegLower")


def triceratops():
    rig = kit.Rig("triceratops", 512, mob.DENSITY)
    rig.bone("Torso", (0, 22.0, 13.0))
    rig.bone("Head", (0, 27.0, -19.0), "Torso")
    rig.bone("Jaw", (0, 21.4, -26.0), "Head")
    rig.bone("Tail", (0, 27.0, 23.0), "Torso")
    rig.bone("TailTip", (0, 23.4, 35.0), "Tail")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Arm" + side, (7.2 * s, 20.5, -12.0), "Torso")
        rig.bone("ArmLower" + side, (7.8 * s, 10.0, -11.2), "Arm" + side)
        rig.bone("Leg" + side, (7.2 * s, 22.0, 13.0), "Torso")
        rig.bone("LegLower" + side, (7.8 * s, 10.6, 11.8), "Leg" + side)
    for group, at in (("saddle", (0, 37, -5)), ("saddle2", (0, 38, 5)), ("chests", (0, 34, 14))):
        rig.bone(group, at, "Torso")

    rig.loft("body", "Torso", [barrel(-22, 25, 7, 9), barrel(-14, 25, 11.3, 12),
                               barrel(-4, 25, 11.4, 13), barrel(7, 25.5, 11.5, 13),
                               barrel(16, 25, 10.2, 12), barrel(25, 26.8, 6, 6.6)], trike_hide)
    rig.loft("tail", "Tail", [barrel(21, 27, 7, 7), barrel(30, 25, 5, 4.6), barrel(36, 23.4, 3, 3)], trike_hide)
    rig.loft("tail tip", "TailTip", [barrel(34, 24, 3.5, 3.5), barrel(47, 20, .86, .9)], moss)
    for z, y, x in ((-14, 32, 10), (-7, 33, 10), (1, 33, 10), (9, 33, 10), (17, 32, 9), (23, 30, 6)):
        mob.box_pair(rig, "scute", "Torso", (x - 3, y - 2, z - 2.6), (x + 1.1, y + 1.35, z + 2.6),
                     paint(FERN, 4, 3), top=.68)
    for limb, z, knee, offset, w in (("Arm", -12, 10, 1, 4.5), ("Leg", 13, 10.6, -1.4, 5)):
        lower = limb + "Lower*"
        mob.loft_pair(rig, "shoulder", limb + "*", [octagon((7, 29, z), w, w * 1.25),
                      octagon((8.3, 21, z), w, w * 1.35), octagon((8, knee - 1, z + offset), 3.6, 4)], moss)
        mob.loft_pair(rig, "foot", lower, [octagon((8, knee + 1, z + offset), 3.8, 4.25),
                      octagon((8, 4, z), 3.4, 3.6), octagon((8, 0, z - .5), 4.2, 4.6)],
                      lambda t: charcoal(t) if t.py < 2.5 else moss(t))
        for dx in (-2.3, 0, 2.3):
            toe = z - (5.6 if dx == 0 else 4.8)
            mob.box_pair(rig, "hoof", lower, (6.9 + dx, 0, toe), (9.1 + dx, 2.6, toe + 2.6), bone, top=.7)

    rig.loft("skull", "Head", [muzzle(-17, 33, 21, 6, 8), muzzle(-25, 34, 21, 6.2, 7.8),
                               muzzle(-31, 30, 20, 4.3, 6), muzzle(-37.2, 26.5, 19.8, 3.1, 4.2)], trike_face)
    rig.loft("beak", "Head", [muzzle(-36.8, 27.5, 19.4, 3.6, 4.8), muzzle(-40, 25, 17, 2.7, 3.6),
                              muzzle(-41.6, 22, 16.5, 1.9, 2.4)], charcoal)
    rig.loft("jaw", "Jaw", [muzzle(-21, 21, 16, 5.4, 6), muzzle(-32, 20, 16.2, 4.3, 4.5),
                             muzzle(-39, 19, 16.6, 2.4, 2.9)], lambda t: MOUTH[1] if t.ny > .6 else bone(t))
    dino.eyes(rig, "Head", (7.68, 25.4, -29.25), AMBER, charcoal, 1.55)
    blade(rig, "cheek shield", "Head", [(6, 22.3, -28, 1.5, 2.25), (8.6, 22, -23, 2, 3.4),
                                         (11.8, 20, -21, .6, 1.3)], moss)
    blade(rig, "horn", "Head", [(4.75, 31, -25, 3.1, 3.3), (6.2, 34.5, -31, 2.5, 2.5),
                                (7.5, 37, -40, 1.4, 1.35), (7.7, 41.5, -47, .27, .27)], horn)
    blade(rig, "nose horn", "Head", [(0, 26, -35, 2, 2.4), (0, 30, -37, 1.5, 1.6),
                                     (0, 34, -38, .3, .35)], bone, False)
    # A notched, swept shield. Separate rim plates follow the contour of each lobe.
    arc = [(0, 46), (6, 48), (12, 46), (17, 40), (19, 32), (17, 25), (13, 20), (7, 18)]
    def point(x, y, inset):
        return x * inset, 29 + (y - 29) * inset, -22 + (y - 29) * inset * .34
    for a, b in zip(arc, arc[1:]):
        mob.plate_pair(rig, "frill", "Head", [point(*a, .18), point(*a, 1), point(*b, 1), point(*b, .18)],
                       1.45, shield, axis=2)
        mob.plate_pair(rig, "rim", "Head", [point(*a, .88), point(*a, 1), point(*b, 1), point(*b, .88)],
                       1.8, charcoal, axis=2)
    for x, y in arc[1:-1]:
        blade(rig, "boss", "Head", [(*point(x, y, .94), 2, 1.7), (*point(x, y, 1.07), 1.55, 1.1),
                                     (*point(x, y, 1.16), .6, .6)], bone)
    gear(rig)
    return rig


def trike_hide(t):
    if t.py < 19:
        return bone(t)
    if t.py > 26 + 2.5 * math.sin(t.pz * .65):
        return pick(FERN, 2 + lit(t) + (t.py > 34) + dino.scales(t, 17, 5))
    return moss(t)


def trike_face(t):
    if -36 < t.pz < -34 and 23 < t.py < 25:
        return INK[1]
    if t.py < 22:
        return bone(t)
    return charcoal(t) if t.py < 28 and t.pz > -31 else moss(t)


def horn(t):
    return pick(IVORY, 1 + (t.pz < -29) + (t.pz < -31) + (t.pz < -39) + lit(t) - (-34 < t.pz < -33))


def shield(t):
    x, y = abs(t.px), t.py - 29
    # Paired amber diamonds with a dark core and a lighter broken border on both sides.
    d = min(abs(x - 9) + abs(y - 10) * .85, abs(x - 14) + abs(y - 2) * 1.35 + 2)
    if d < 2.6:
        return INK[1]
    if d < 5.6:
        return RUST[4 if d > 4.3 else 2]
    if d < 6.6:
        return IVORY[3]
    return moss(t) if math.hypot(x, y) < 10 else pick(FERN, 1 + (d < 8) + dino.scales(t, 3, 4))


def gear(rig):
    """A blanket and a seat for each rider, and two chests slung over the rump. Each hugs the back at its place."""
    for bone, z in (("saddle", -5.0), ("saddle2", 5.0)):
        top = 38.0 if bone == "saddle" else 38.5
        rig.box(bone + "_blanket", bone, (-6.6, top - 0.4, z - 4.6), (6.6, top + 0.4, z + 4.6), rug)
        mob.plate_pair(rig, bone + "_drape", bone, [(6.4, top + 0.2, z - 4.6), (6.4, top + 0.2, z + 4.6), (11.7, 31.6, z + 4.2), (11.7, 31.6, z - 4.2)], 0.35, rug)
        rig.loft(bone + "_seat", bone, [[[-w, top, a], [w, top, a], [w * 0.75, h, a], [-w * 0.75, h, a]]
                                        for a, w, h in ((z - 3.6, 2.6, top + 3.0), (z - 2.2, 3.0, top + 1.6), (z + 1.8, 3.4, top + 1.5), (z + 3.6, 2.9, top + 3.6))], seat)
        mob.plate_pair(rig, bone + "_strap", bone, [(11.9, 32.0, z - 0.8), (11.9, 32.0, z + 0.8), (11.5, 21.0, z + 0.8), (11.5, 21.0, z - 0.8)], 0.2, hide_strap)
        for x in (1, -1):
            rig.box(bone + "_stirrup", bone, (x * 12.3 - 0.5, 19.0, z - 1.5), (x * 12.3 + 0.5, 21.2, z + 1.5), brass)
    for z in (12.4, 17.6):
        rig.box("chests_strap", "chests", (-6.0, 36.4, z - 0.6), (6.0, 38.0, z + 0.6), hide_strap)
        mob.plate_pair(rig, "chests_sling", "chests", [(5.8, 37.8, z - 0.6), (5.8, 37.8, z + 0.6), (12.0, 33.4, z + 0.6), (12.0, 33.4, z - 0.6)], 0.3, hide_strap)
    mob.box_pair(rig, "chests_body", "chests", (10.2, 23.4, 9.8), (15.6, 30.4, 20.2), planks)
    mob.box_pair(rig, "chests_lid", "chests", (10.0, 30.4, 9.6), (15.8, 33.4, 20.4), planks, top=0.86)
    mob.box_pair(rig, "chests_lock", "chests", (15.5, 28.8, 14.2), (16.2, 31.6, 15.8), brass)
    for z in (11.0, 18.2):
        mob.box_pair(rig, "chests_band", "chests", (10.0, 23.2, z), (15.9, 30.6, z + 0.9), brass)


CINDER = ramp("2b1d29 48232b 6d3030 904037 b05a40 d47c4b eca65e")
ash = paint(INK, 2, 5)
red = paint(CINDER, 3, 5)
throat = paint(IVORY, 2, 5)


def tyrant_hide(t):
    # Black saddle with slashes of copper on the flanks and dark bands around the tail.
    y, z = t.py, t.pz
    if y < 47 + max(z, 0) * .115:
        return throat(t)
    bar = (z + abs(y - 57) * .54) % 18
    if z > 32:
        return ash(t) if bar < 7 else red(t)
    if y > 70 or (y > 51 and bar < (y - 50) * .48):
        return ash(t)
    if y > 58 and bar < (y - 50) * .48 + 1.75:
        return CINDER[5]
    return red(t)


def tyrant_face(t):
    y, z = t.py, t.pz
    if y < 78.5:
        return MOUTH[1] if t.ny < -.5 else INK[0]
    if y < 80:
        return ash(t)
    if -94 < z < -89 and 84 < y < 87 and abs(t.px) > 5.8:
        return INK[0]
    if -79 < z < -59 and y > 84 + (z + 70) * .28:
        # Three old pale scars crossing one eye.
        if t.px > 0 and 84 < y < 97 and (z - .42 * y) % 4.4 < 1.35 and z < -65:
            return IVORY[2]
        return ash(t)
    return red(t)


def tyrant(rig):
    rig.loft("rib cage", "Torso", [barrel(-37, 63, 11, 14), barrel(-25, 60, 15, 18),
                                  barrel(-7, 58, 17, 20), barrel(12, 59, 16, 18),
                                  barrel(31, 61, 10, 11)], tyrant_hide)
    for parent, a, b in (("Tail", (25, 61, 12, 13), (56, 60.5, 8, 8)),
                         ("TailMid", (51, 60.5, 8.5, 8.5), (80, 59.5, 4.5, 5)),
                         ("TailTip", (75, 59.5, 5, 5), (104, 58, 1.2, 1.4))):
        rig.loft("tail", parent, [barrel(*a), barrel(*b)], tyrant_hide)
    rig.loft("neck", "Neck", [barrel(-27, 63, 13, 16), barrel(-43, 71, 12, 17),
                              barrel(-58, 83, 10, 13)], lambda t: throat(t) if t.py < 48 - .44*t.pz else red(t))
    # Thick overlapping scutes form a low ridge from the nape to the tail root.
    for owner, z, y, w in (("Mane", -41, 86, 7), ("Mane", -32, 82, 8), ("Torso", -21, 77, 9),
                           ("Torso", -10, 77, 8), ("Torso", 1, 77, 7), ("Torso", 12, 76, 6),
                           ("Torso", 23, 73, 5), ("Tail", 34, 71, 4), ("Tail", 45, 69, 3)):
        rig.box("scute", owner, (-w, y - 5, z - 6), (w, y + 5, z + 6), ash, turn=(-22.5, 0, 0), top=.58)

    rig.loft("skull", "Head", [muzzle(-52, 94, 77, 8, 11), muzzle(-63, 99, 77, 11, 13),
                               muzzle(-74, 97, 77, 10, 12), muzzle(-81, 92, 77, 8, 10.5),
                               muzzle(-93, 91, 77, 8, 9.5), muzzle(-97, 88, 77, 6, 8)], tyrant_face)
    rig.loft("jaw", "Jaw", [muzzle(-54, 79, 65, 10.5, 10), muzzle(-69, 76.5, 64, 11, 10),
                             muzzle(-90, 76.6, 67, 8.3, 7.6), muzzle(-96, 76, 70, 6.8, 6.4)],
             lambda t: MOUTH[1] if t.ny > .6 else ash(t) if t.py > 74 else throat(t))
    rig.box("tongue", "Jaw", (-6, 75, -92), (6, 77.3, -59), paint(MOUTH), top=.75)
    teeth(rig, "Head", [(11, 78, -71, 1.8, 5), (10.7, 78, -75.5, 1.65, 7),
                          (10, 78, -80, 1.65, 4.8), (9.7, 78, -84.5, 1.7, 6),
                          (9.35, 78, -89, 1.7, 8), (8.85, 78, -93.5, 1.55, 5),
                          (6.1, 78, -96.6, 1.75, 6), (2.2, 78, -96.6, 1.6, 4.5)])
    for x, z in ((9.5, -77.7), (8.8, -82.2), (8.4, -86.75), (7.8, -91.3)):
        blade(rig, "lower tooth", "Jaw", [(x, 75, z, .95, 1.25), (x, 79, z + .3, .42, .48)], bone)
    dino.eyes(rig, "Head", (12.8, 87.5, -74), AMBER, ash, 3, keyed=True)
    blade(rig, "brow crest", "Crest", [(10, 92, -77, 2.65, 2.6), (11.6, 96, -69, 3, 3.6),
                                        (12, 99, -59, 1.7, 1.65)], paint(CINDER, 4, 4))
    blade(rig, "cheek", "Head", [(10, 82, -69, 1.85, 3), (12, 83, -62, 3, 6),
                                  (12, 87, -53, 2.5, 4)], red)
    blade(rig, "upper arm", "Arm*", [(10, 57, -32, 4, 5), (13, 47, -28, 2.5, 3)], red)
    blade(rig, "forearm", "ArmLower*", [(13, 49, -28, 2.6, 3), (12, 44, -37, 2.4, 2.5)], ash)
    for x in (10.7, 13.5):
        blade(rig, "hook", "ArmLower*", [(x, 44, -36, 1.15, 1.4), (x, 43.5, -40, 1, 1.1),
                                          (x, 40, -41, .45, .4)], bone)
    mob.loft_pair(rig, "haunch", "Leg*", [octagon((12, 68, 9), 7, 11), octagon((14, 55, 5), 9, 14),
                  octagon((13, 34, -4), 5.8, 7)], lambda t: tyrant_hide(t) if t.py > 50 else red(t))
    blade(rig, "calf", "Shin*", [(13, 37, -5, 6, 6.5), (13, 29, 3, 6, 7),
                                  (12, 14, 12, 4, 4.5)], lambda t: ash(t) if t.py < 23 else red(t))
    blade(rig, "ankle", "Foot*", [(12, 18, 12.5, 4.3, 4.6), (12, 3, 3, 5, 5)], ash)
    for dx in (-4, 0, 4):
        x = 12 + dx
        z = -9 if dx == 0 else -6
        blade(rig, "toe", "Toes*", [(12 + dx * .72, 2.8, 6, 2.5, 2.8), (x, 2.5, z, 2, 2.5)], ash)
        blade(rig, "claw", "Toes*", [(x, 2.3, z + 1, 1.95, 2.3), (x + dx * .32, .9, z - 5, .55, .6)], bone)


def reskin_tyrant():
    """Replace only meshes and texture in the hand-animated Blockbench project. Keep the original UUIDs for clips."""
    path = mob.ENTITY_MODELS / "trex.bbmodel"
    model = json.loads(path.read_bytes())
    groups = {g["uuid"]: g for g in model["groups"]}
    rig = kit.Rig("trex", 1024, mob.DENSITY)

    tyrant(rig)
    built = json.loads(rig.build({}))
    members = {g["name"]: [] for g in model["groups"]}
    for part, element in zip(rig.parts, built["elements"], strict=True):
        members[part[1]].append(element["uuid"])

    def attach(node):
        children = [c for c in node["children"] if isinstance(c, dict)]
        for child in children:
            attach(child)
        node["children"] = children + members[groups[node["uuid"]]["name"]]

    for root in model["outliner"]:
        attach(root)
    for field in ("elements", "textures", "resolution"):
        model[field] = built[field]
    path.write_bytes(json.dumps(model, separators=(",", ":")).encode())


if __name__ == "__main__":
    mob.save(raptor(), clips.raptor(RAPTOR_LEG))
    mob.save(pterodactyl(), clips.pterodactyl(PTERO_LEG))
    mob.save(triceratops(), clips.triceratops(FORE_LEG, HIND_LEG))
    # The shared exporter emits LF. Keep the checked-in Blockbench projects CRLF on Windows.
    for name in ("raptor", "pterodactyl", "triceratops"):
        path = mob.ENTITY_MODELS / (name + ".bbmodel")
        path.write_bytes(path.read_bytes().rstrip() + b"\r\n")
    reskin_tyrant()
