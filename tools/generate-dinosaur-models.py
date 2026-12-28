"""Deterministic generator of the underground jungle's dinosaurs. Writes, under OpenGLTest/assets/models/entity:

    raptor.bbmodel         two blocks tall and three and a half long, striped, with a feather crest it raises (Crest)
    pterodactyl.bbmodel    five blocks from wing tip to wing tip, modeled in flight
    triceratops.bbmodel    three blocks tall and six long; the groups saddle, saddle2 and chests are its gear

All three have Torso > Neck > Head > Jaw (the triceratops no Neck), a pupil and a lid of their own on each eye, and
embedded skins of a few swatches. The raptor and the pterodactyl walk on LegR > ShinR > FootR, the triceratops has the
humanoid groups of a four-legged animal. The game hides the triceratops' gear while it wears none.

The clips are in dinosaur_clips.py. Run from the repo root: python -I tools/generate-dinosaur-models.py
"""
import importlib.util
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
barrel, muzzle, lit, scales = dino.barrel, dino.muzzle, dino.lit, dino.scales

CLAW = ramp("17130f 332a22 5a4b3a 8a765a")
TOOTH = ramp("8f8468 c9bd9a ece3c6")
MOUTH = ramp("3d1a22 6b2f38 97505a")
SIDE = (1, 0, 0)


def claw(t):
    return pick(CLAW, 1 + lit(t) + (t.y == 0))


def fangs(t):
    """A row of teeth on a thin strip: triangles two texels wide, the gaps between them left out."""
    if t.w < 3:
        return None
    return TOOTH[1 if t.y else 2] if t.y == 0 or t.x % 2 == 0 else None


# ==== the raptor =====================================================================================

OCHRE = ramp("4a2f22 6b4529 8c6034 a97c43 c2985a d6b67c")
STRIPE = ramp("1f1624 33233a 4a3450 634a66")
CREAM = ramp("8d7c66 b3a084 d3c3a2 e8dcc0")
CREST = ramp("12303a 1d4b55 2f6c72 4d8f8d 86b8a8")
AMBER = ramp("120c0c e8a83a b9702a")


def striped(t, top=22.0, belly=16.2):
    """Ochre over a cream belly, dark bars across the back that thin out down the flanks and lean to the rear."""
    a, b = grid(t)
    tone = scales(t, 5)
    if t.py < belly + (hash2(a // 2, 3) % 3) * 0.3 and t.ny < 0.3:
        return pick(CREAM, 2 + tone + min(0, lit(t)))
    along = t.pz - (t.py - 18) * 0.35 + (hash2(math.floor(t.py), 1) % 3 - 1) * 0.3
    bar = along % 4.4
    width = max(0.0, (t.py - belly - 0.8) / (top - belly)) * 2.5
    if bar < width:
        return pick(STRIPE, 1 + (t.ny > 0.55) + (bar > width - 0.5 and width > 1) + min(0, tone))
    return pick(OCHRE, 3 + lit(t) + tone)


def raptor_neck(t):
    front = t.nz < -0.45 or t.ny < -0.4
    return pick(CREAM, 2 + scales(t, 7)) if front else striped(t, 27, 15)


def raptor_head(t):
    """A dark mask through the eye, a cream lip, nostrils at the tip."""
    if t.ny < -0.6:
        return MOUTH[1]
    if t.pz < -21.4 and abs(t.nx) > 0.4 and 28.6 < t.py < 29.2:
        return STRIPE[0]
    if t.py < 28.0 and t.ny < 0.5:
        return pick(CREAM, 2 + scales(t, 3))
    if 28.9 < t.py < 30.9 and t.pz > -18.6 and abs(t.nx) > 0.4:
        return STRIPE[1 if t.py < 30.2 else 2]
    if t.ny > 0.5 and abs(t.px) < 0.6:
        return STRIPE[2]
    return pick(OCHRE, 3 + lit(t) + scales(t, 9))


def raptor_jaw(t):
    return MOUTH[1 if (t.x + t.y) % 5 else 2] if t.ny > 0.6 else pick(CREAM, 2 + min(0, lit(t)) + scales(t, 11))


def raptor_leg(t):
    a, b = grid(t)
    if t.py < 5.4:
        return pick(OCHRE, 1 + (b % 3 != 0) + (t.nz < -0.5))
    return striped(t, 24, 9)


def feather(base, along, length, colors=CREST, dark=CREST[0]):
    """A long feather: a lit shaft, barbs that slant off it, a dark tip."""
    along = kit.unit(along)

    def paint(t):
        rel = kit.sub([t.px, t.py, t.pz], base)
        s = kit.dot(rel, along)
        across = math.sqrt(max(0.0, kit.dot(rel, rel) - s * s))
        if s > length * 0.8:
            return dark
        if across < 0.3:
            return colors[4]
        return colors[3 if math.floor(s * 2 + across * 2) % 4 == 0 else 2 if s > length * 0.3 else 1]
    return paint


def plume(rig, name, bone, base, along, length, width, axis, colors=CREST):
    """One feather as a thin leaf: narrow at its root, widest past the middle."""
    along = kit.unit(along)
    normal = [1 if i == axis else 0 for i in range(3)]
    side = kit.unit(kit.cross(along, normal))

    def at(s, w):
        return [base[i] + along[i] * s + side[i] * w for i in range(3)]
    rig.plate(name, bone, [at(0, -width * 0.25), at(length * 0.62, -width * 0.5), at(length, 0), at(length * 0.55, width * 0.5)], 0.16,
              feather(base, along, length, colors), axis)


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

    rig.loft("body", "Torso", [barrel(-8.2, 20.4, 2.0, 2.7), barrel(-5.0, 19.0, 3.2, 4.1), barrel(0.0, 18.4, 3.6, 4.5),
                               barrel(4.6, 18.4, 3.3, 4.0), barrel(8.4, 18.8, 2.4, 2.9), barrel(10.0, 19.0, 1.8, 2.2)], striped)
    rig.loft("tail", "Tail", [barrel(8.0, 18.9, 2.3, 2.7), barrel(13.0, 19.2, 1.7, 1.9), barrel(18.6, 19.6, 1.3, 1.4)], striped)
    rig.loft("tail_mid", "TailMid", [barrel(17.6, 19.6, 1.35, 1.45), barrel(27.6, 20.0, 0.8, 0.85)],
             lambda t: striped(t, 21, 18.4))
    rig.loft("tail_tip", "TailTip", [barrel(26.6, 20.0, 0.85, 0.9), barrel(35.0, 20.3, 0.35, 0.35)], lambda t: striped(t, 20.4, 19.0))
    for n, (z, spread) in enumerate(((28.0, 34), (30.6, 26), (33.0, 16))):
        lean = math.radians(spread)
        for s in (1, -1):
            plume(rig, "tail_plume%d" % n, "TailTip", (0.3 * s, 20.2, z), (math.sin(lean) * s, 0, math.cos(lean)), 6.4, 2.4, 1)

    rig.loft("neck", "Neck", [frame((0, 19.8, -5.4), (0, 0.7, -1), SIDE, 2.4, 3.2), frame((0, 23.6, -9.6), (0, 1, -0.75), SIDE, 1.8, 2.2),
                              frame((0, 28.4, -12.4), (0, 1, -0.4), SIDE, 1.6, 1.8)], raptor_neck)
    rig.loft("skull", "Head", [muzzle(-10.8, 30.6, 27.6, 1.0, 1.7), muzzle(-13.4, 31.6, 27.2, 1.5, 2.4), muzzle(-16.2, 31.3, 27.2, 1.4, 2.3),
                               muzzle(-18.4, 30.0, 27.2, 1.0, 1.7), muzzle(-21.6, 29.4, 27.2, 0.8, 1.3), muzzle(-23.0, 28.7, 27.2, 0.5, 0.9)],
             raptor_head)
    mob.plate_pair(rig, "teeth", "Head", [(1.45, 27.3, -22.4), (1.75, 27.3, -16.4), (1.75, 26.4, -16.4), (1.45, 26.4, -22.4)], 0.06, fangs)
    rig.loft("jaw", "Jaw", [muzzle(-12.6, 27.2, 25.8, 1.6, 1.7), muzzle(-17.0, 27.1, 25.9, 1.4, 1.5), muzzle(-22.0, 27.1, 26.3, 0.7, 0.8)],
             raptor_jaw)
    dino.eyes(rig, "Head", (2.45, 28.9, -17.0), AMBER, lambda t: STRIPE[2 if t.ny > 0.5 else 1])
    for n, (y, z, up, length) in enumerate(((31.2, -14.4, 1.0, 5.2), (31.2, -13.2, 0.62, 6.4), (30.8, -12.0, 0.3, 6.6), (30.0, -11.2, 0.0, 5.6))):
        plume(rig, "crest%d" % n, "Crest", (0, y, z), (0, up, 1), length, 2.2, 0)

    mob.loft_pair(rig, "arm", "Arm*", [frame((2.7, 18.4, -5.0), (0.2, -1, 0.4), (0, 0, 1), 1.5, 1.1),
                                       frame((3.7, 13.6, -2.9), (0.2, -1, 0.4), (0, 0, 1), 0.8, 0.8)], lambda t: striped(t, 24, 11))
    mob.loft_pair(rig, "forearm", "ArmLower*", [frame((3.7, 13.9, -2.6), (0, -0.2, -1), SIDE, 0.75, 0.8),
                                                frame((3.4, 12.8, -8.0), (0, -0.2, -1), SIDE, 0.6, 0.6)], raptor_leg)
    for n, (z, length) in enumerate(((-6.6, 4.6), (-4.8, 5.4), (-3.2, 5.0))):
        for side, s in (("R", 1), ("L", -1)):
            plume(rig, "arm_plume%d" % n, "ArmLower" + side, (4.2 * s, 13.2, z), (0, -0.75, 1), length, 2.0, 0)
    for n, x in enumerate((2.8, 3.5, 4.2)):
        mob.loft_pair(rig, "talon%d" % n, "ArmLower*", [frame((x, 12.8, -7.6), (0, 0, -1), SIDE, 0.32, 0.4),
                                                        frame((x, 12.2, -9.8), (0, -1, -1), SIDE, 0.26, 0.3),
                                                        frame((x, 10.9, -10.2), (0, -1, 0), SIDE, 0.08, 0.08)], claw)

    mob.loft_pair(rig, "thigh", "Leg*", [frame((2.7, 19.8, 3.2), (0, -1, -0.5), SIDE, 1.3, 3.0), frame((3.4, 15.4, 1.2), (0, -1, -0.6), SIDE, 1.8, 2.7),
                                         frame((3.4, 10.2, -2.0), (0, -1, -0.5), SIDE, 1.1, 1.3)], lambda t: striped(t, 23, 9.6))
    mob.loft_pair(rig, "shin", "Shin*", [frame((3.4, 11.2, -2.2), (0, -1, 0.9), SIDE, 1.1, 1.3), frame((3.4, 8.6, 0.2), (0, -1, 0.9), SIDE, 1.1, 1.2),
                                         frame((3.4, 4.6, 3.8), (0, -1, 0.9), SIDE, 0.7, 0.8)], raptor_leg)
    mob.loft_pair(rig, "metatarsus", "Foot*", [frame((3.4, 5.2, 3.9), (0, -1, -0.6), SIDE, 0.8, 0.9),
                                               frame((3.4, 0.9, 0.6), (0, -1, -0.6), SIDE, 0.8, 0.7)], raptor_leg)
    for n, turn in enumerate((-10, 14)):
        mob.box_pair(rig, "toe%d" % n, "Foot*", (2.95, 0.0, -3.4), (3.95, 1.1, 1.4), raptor_leg, turn=(0, turn, 0), about=(3.4, 0.5, 1.2))
        mob.box_pair(rig, "nail%d" % n, "Foot*", (3.1, 0.0, -4.8), (3.8, 0.7, -3.3), claw, turn=(0, turn, 0), about=(3.4, 0.5, 1.2))
    mob.loft_pair(rig, "sickle", "Foot*", [frame((2.4, 1.6, -0.2), (0, 1, -1), SIDE, 0.35, 0.5), frame((2.3, 3.0, -1.6), (0, 0.3, -1), SIDE, 0.35, 0.45),
                                           frame((2.3, 2.0, -3.2), (0, -1, -0.5), SIDE, 0.1, 0.1)], claw)
    return rig


# ==== the pterodactyl ================================================================================

SLATE = ramp("161b2a 232c40 344158 4a5970 66778a 8b9aa6")
SAIL = ramp("4a2128 6d343a 8f4f4c ab6e62 c4917e")
CHEST = ramp("7f7a78 a8a29a cbc4b6 e4dece")
BLADE = ramp("5a2a1c 95482a c9762f e3a653")
BILL = ramp("4c3b30 80654a b59468 d9bf8e")
GOLD = ramp("0f0c10 e6c24a a8752f")


def ptero_coat(t):
    """Slate above with paler flecks down the back, a pale chest."""
    a, b = grid(t)
    if t.ny < -0.3 or t.py < 8.6:
        return pick(CHEST, 2 + scales(t, 4) + min(0, lit(t)))
    fleck = hash2(a // 2, b // 3, 6) % 9 == 0
    return pick(SLATE, 2 + lit(t) + scales(t, 2) + (2 if fleck and t.ny > 0.2 else 0))


def membrane(lead, trail, root):
    """The sail: veins that fan out from the leading edge, thin and warm between them, a dark scalloped hem."""
    def paint(t):
        x, z = abs(t.px), t.pz
        if abs(t.ny) < 0.7:
            return SAIL[0]
        share = (z - lead) / max(0.1, trail - lead)
        vein = (x - root - share * 5.0) % 5.0
        if vein < 0.5:
            return SAIL[1]
        band = math.floor(share * 6 + (hash2(math.floor(x), 3) % 3) * 0.3)
        tone = 3 if band in (1, 2) else 2
        if vein > 4.4:
            tone += 1
        if share > 0.86:
            tone = 1
        return pick(SAIL, tone if t.ny > 0 else tone + 1 - (share > 0.86))
    return paint


def wing_arm(t):
    return pick(SLATE, 2 + lit(t) + scales(t, 8))


def bill(t):
    """A long bill of pale horn, darker toward its tip and along the bite."""
    if t.ny < -0.6:
        return MOUTH[1]
    if t.pz < -25.5:
        return BILL[1 if t.ny > 0.3 else 0]
    a, b = grid(t)
    return pick(BILL, 2 + (t.ny > 0.3) - (hash2(a // 4, b, 2) % 4 == 0))


def ptero_head(t):
    if t.pz < -16.6:
        return bill(t)
    if t.ny < -0.6:
        return MOUTH[1]
    return pick(SLATE, 2 + lit(t) + scales(t, 12))


def crest_blade(t):
    """The tall crest, burnt orange with dark bars that follow its edge."""
    if abs(t.nx) < 0.5:
        return BLADE[1]
    rise = (t.py - 14.0) - (t.pz + 14.0) * 0.45
    bar = math.floor(rise * 1.1) % 3
    return BLADE[0 if bar == 0 else 2 if rise < 3.4 else 3]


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

    rig.loft("body", "Torso", [barrel(-7.0, 10.6, 1.9, 1.9), barrel(-3.6, 10.0, 3.4, 3.2), barrel(1.0, 9.6, 3.2, 3.0),
                               barrel(5.8, 9.4, 2.3, 2.2), barrel(9.0, 9.6, 1.1, 1.2)], ptero_coat)
    rig.plate("tail_vane", "Tail", [(-0.5, 9.7, 8.2), (0.5, 9.7, 8.2), (1.5, 9.7, 13.6), (-1.5, 9.7, 13.6)], 0.22, wing_arm, axis=1)
    rig.loft("neck", "Neck", [frame((0, 10.6, -4.8), (0, 0.2, -1), SIDE, 1.7, 1.8), frame((0, 11.6, -9.0), (0, 0.25, -1), SIDE, 1.25, 1.35),
                              frame((0, 12.4, -13.0), (0, 0.1, -1), SIDE, 1.3, 1.4)], ptero_coat)
    rig.loft("skull", "Head", [muzzle(-10.8, 13.4, 11.4, 0.8, 1.2), muzzle(-13.4, 14.6, 11.3, 1.1, 1.8), muzzle(-16.4, 14.0, 11.3, 0.9, 1.6),
                               muzzle(-20.0, 12.9, 11.3, 0.55, 1.0), muzzle(-29.0, 11.9, 11.3, 0.12, 0.3)], ptero_head)
    rig.loft("jaw", "Jaw", [muzzle(-13.0, 11.3, 10.2, 1.1, 1.3), muzzle(-17.0, 11.3, 10.3, 0.9, 1.0), muzzle(-27.6, 11.3, 11.0, 0.12, 0.22)],
             lambda t: MOUTH[1] if t.ny > 0.6 else pick(CHEST if t.pz > -16.6 else BILL, 1 + (t.ny > -0.4)))
    rig.plate("crest", "Head", [(0, 13.0, -17.4), (0, 14.0, -11.8), (0, 19.6, -4.4), (0, 18.0, -12.4)], 0.3, crest_blade)
    dino.eyes(rig, "Head", (1.75, 12.3, -15.6), GOLD, lambda t: SLATE[3 if t.ny > 0.5 else 1])

    def panel(x0, x1, lead0, lead1, trail0, trail1, y=11.0):
        return [(x0, y, lead0), (x1, y, lead1), (x1, y, trail1), (x0, y, trail0)]

    mob.plate_pair(rig, "sail_inner", "Arm*", panel(2.2, 13.0, -3.4, -5.6, 9.4, 5.6), 0.14, membrane(-5.6, 9.0, 2.2), axis=1)
    mob.plate_pair(rig, "sail_mid", "WingMid*", panel(13.0, 23.0, -5.6, -8.6, 5.6, 3.2), 0.14, membrane(-8.6, 5.6, 13.0), axis=1)
    mob.plate_pair(rig, "sail_hand", "WingTip*", [(23.0, 11.0, -8.6), (40.0, 11.0, 1.4), (31.0, 11.0, 0.6), (23.0, 11.0, 3.2)], 0.14,
                   membrane(-8.6, 3.2, 23.0), axis=1)
    mob.loft_pair(rig, "humerus", "Arm*", [frame((2.4, 11.0, -3.0), (1, 0, -0.2), (0, 0, 1), 1.5, 1.2), frame((13.2, 11.0, -5.6), (1, 0, -0.2), (0, 0, 1), 0.8, 0.8)], wing_arm)
    mob.loft_pair(rig, "forearm", "WingMid*", [frame((12.8, 11.0, -5.5), (1, 0, -0.3), (0, 0, 1), 0.8, 0.8), frame((23.4, 11.0, -8.7), (1, 0, -0.3), (0, 0, 1), 0.65, 0.65)], wing_arm)
    mob.loft_pair(rig, "finger", "WingTip*", [frame((22.8, 11.0, -8.5), (1, 0, 0.6), (0, 0, 1), 0.7, 0.6), frame((40.4, 11.0, 1.7), (1, 0, 0.6), (0, 0, 1), 0.15, 0.15)], wing_arm)
    for n, z in enumerate((-9.6, -9.9, -9.4)):
        mob.loft_pair(rig, "hook%d" % n, "WingTip*", [frame((22.2 + n * 0.8, 11.0, z + 0.8), (0, 0, -1), SIDE, 0.3, 0.35),
                                                      frame((22.0 + n * 0.8, 10.2, z - 1.6), (0, -1, -1), SIDE, 0.08, 0.08)], claw)

    mob.loft_pair(rig, "thigh", "Leg*", [frame((1.8, 9.4, 6.2), (0, -1, -0.4), SIDE, 1.0, 1.5), frame((2.1, 4.6, 4.5), (0, -1, -0.4), SIDE, 0.6, 0.7)], ptero_coat)
    mob.loft_pair(rig, "shin", "Shin*", [frame((2.1, 5.2, 4.4), (0, -1, 0.4), SIDE, 0.6, 0.65), frame((2.1, 0.8, 6.3), (0, -1, 0.4), SIDE, 0.45, 0.45)], wing_arm)
    for n, turn in enumerate((-16, 0, 16)):
        mob.box_pair(rig, "toe%d" % n, "Foot*", (1.75, 0.0, 2.6), (2.45, 0.7, 6.4), claw, turn=(0, turn, 0), about=(2.1, 0.4, 6.2))
    return rig


# ==== the triceratops ================================================================================

MAUVE = ramp("2d2530 443a48 5e5160 786a78 928490 ada0a8")
SAND = ramp("75665a 978675 b7a68f d0c2a9")
RUST = ramp("4d1f1c 7a3325 a4502f c47744")
IVORY = ramp("5b4c40 8c7a62 bba986 ddd0ad f0e8cf")
DARK = ramp("100c10 d08a3c 7e4a26")
WOOD = ramp("352116 4f3320 6d482b 8a5f38 a5794a")
LEATHER = ramp("301c19 49291f 633626 80492e 995f3c b07a4e")
CLOTH = ramp("1b2b33 28434b 3a6066 5b8483")
BRASS = ramp("4b2a0f 7f541e b37b2f d9a550")


def folds(t, belly=17.5):
    """Thick mauve hide: pebbles, a crease every hand's width, a darker back with a row of sand rosettes along the flank."""
    a, b = grid(t)
    tone = scales(t, 6, 4)
    if t.py < belly + (hash2(a // 3, 2) % 3) * 0.5 and t.ny < 0.3:
        return pick(SAND, 2 + tone + min(0, lit(t)))
    if abs(t.nx) > 0.45:
        z, y = (t.pz + 60) % 7.0 - 3.5, t.py - 30.5 - math.sin(t.pz * 0.25) * 0.8
        ring = z * z + y * y * 1.3
        if ring < 1.6:
            return MAUVE[1]
        if ring < 5.0:
            return pick(SAND, 2 + (z + y < 0) + min(0, tone))
    if t.py > 34:
        return pick(MAUVE, 1 + (t.ny > 0.55) + tone)
    crease = (t.pz * 0.9 + math.sin(t.py * 0.5) * 1.2 + 90) % 9.0
    return pick(MAUVE, (2 if crease < 0.6 else 3) + min(1, lit(t)) + tone)


def pillar(t):
    """The legs: wrinkled rings, darker at the knee, pale nails on a wide foot."""
    a, b = grid(t)
    if t.py < 2.0 and t.nz < -0.35 and a % 4 != 0:
        return IVORY[2 if t.py > 1.0 else 1]
    ring = (b + hash2(a // 3, 5) % 2) % 5 == 0
    return pick(MAUVE, 3 - ring - (t.py < 3) + min(1, lit(t)) + min(0, scales(t, 3, 4)))


def brow(t):
    """The face: mauve, sand along the lip, a rust streak from the eye to the frill."""
    if t.pz < -38.2:
        return IVORY[pick([0, 1, 2], 1 + (t.ny > 0.4) - (t.ny < -0.4))]
    if t.ny < -0.6:
        return MOUTH[1]
    if t.py < 22.6:
        return pick(SAND, 2 + scales(t, 9, 4))
    if abs(t.nx) > 0.35 and 26.4 < t.py < 28.4 and t.pz > -27.4:
        return pick(RUST, 2 + scales(t, 5))
    return pick(MAUVE, 3 + min(1, lit(t)) + scales(t, 9, 4))


def tusk(t):
    """Ivory with growth rings, dark at the root and at the tip."""
    a, b = grid(t)
    far = -t.pz
    if far > 43.4:
        return IVORY[1]
    return pick(IVORY, 3 + (t.ny > 0.4) - (abs(b) % 4 == 0) - (far < 29.5))


def frill(t):
    """Sand with a ring of rust eyes, each round a dark pupil, and a dark edge line."""
    x, y = t.px, t.py - 29.0
    r, turn = math.hypot(x, y), math.degrees(math.atan2(x, y))
    if t.nz > 0.3:
        return pick(MAUVE, 2 + scales(t, 13, 4))
    if r > 16.0:
        return MAUVE[1]
    spoke = (turn + 180) % 36 - 18
    across, out = math.radians(spoke) * r, r - 12.4
    ring = across * across + out * out * 0.8
    if ring < 1.4:
        return MAUVE[0]
    if ring < 6.0:
        return RUST[2 if ring < 4.2 else 1]
    if ring < 8.0:
        return SAND[3]
    return pick(RUST if r < 8.6 else SAND, (1 if r < 8.6 else 2) + scales(t, 13, 4))


def planks(t):
    a, b = grid(t)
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
    for bone, at in (("saddle", (0, 37, -5)), ("saddle2", (0, 38, 5)), ("chests", (0, 34, 14))):
        rig.bone(bone, at, "Torso")

    rig.loft("body", "Torso", [barrel(-21.0, 25.6, 5.8, 7.6), barrel(-15.0, 25.4, 9.4, 10.8), barrel(-5.0, 25.8, 11.0, 12.0),
                               barrel(6.0, 26.2, 11.2, 12.2), barrel(15.0, 26.2, 9.6, 10.8), barrel(22.0, 26.6, 6.4, 7.6),
                               barrel(25.0, 26.8, 4.6, 5.4)], folds)
    rig.loft("tail", "Tail", [barrel(22.4, 26.8, 5.4, 6.2), barrel(29.0, 25.0, 3.6, 4.2), barrel(36.0, 23.2, 2.4, 2.7)], folds)
    rig.loft("tail_tip", "TailTip", [barrel(34.6, 23.4, 2.5, 2.8), barrel(41.0, 21.4, 1.4, 1.5), barrel(47.0, 20.0, 0.4, 0.4)],
             lambda t: folds(t, 0))

    def leg(limb, z, hip, knee, back, thick):
        x = 7.8
        mob.loft_pair(rig, limb.lower() + "_upper", limb + "*", [
            octagon((x - 2.2, hip + 6.0, z + back), thick * 0.8, thick * 1.35), octagon((x - 0.6, hip - 1.0, z + back * 0.6), thick * 1.08, thick * 1.4),
            octagon((x, knee - 0.6, z + back), thick * 0.8, thick * 0.86)], pillar)
        mob.loft_pair(rig, limb.lower() + "_lower", limb + "Lower*", [
            octagon((x, knee + 0.6, z + back), thick * 0.84, thick * 0.9), octagon((x, 3.4, z), thick * 0.78, thick * 0.84),
            octagon((x, 0, z - 0.4), thick * 1.0, thick * 1.1)], pillar)
    leg("Arm", -12.2, 20.5, 10.0, 0.9, 3.5)
    leg("Leg", 13.4, 22.0, 10.6, -1.4, 4.0)

    rig.loft("skull", "Head", [muzzle(-18.0, 33.0, 21.4, 5.0, 6.6), muzzle(-24.0, 32.4, 21.2, 4.2, 6.2), muzzle(-30.0, 29.6, 21.0, 2.8, 4.6),
                               muzzle(-36.0, 27.4, 20.4, 1.9, 3.0), muzzle(-39.0, 26.0, 19.0, 1.3, 1.9), muzzle(-41.6, 22.4, 17.8, 0.5, 0.7)], brow)
    rig.loft("jaw", "Jaw", [muzzle(-24.0, 21.4, 17.8, 4.4, 4.6), muzzle(-31.0, 21.0, 17.6, 3.0, 3.2), muzzle(-38.4, 19.8, 17.4, 1.2, 1.4)],
             lambda t: MOUTH[1] if t.ny > 0.6 else pick(SAND, 2 + scales(t, 15, 4) + min(0, lit(t))))
    dino.eyes(rig, "Head", (6.1, 25.6, -27.4), DARK, lambda t: MAUVE[4 if t.ny > 0.5 else 2])
    mob.loft_pair(rig, "horn", "Head", [frame((3.2, 31.0, -25.6), (0.2, 0.7, -1), SIDE, 1.9, 1.9), frame((4.4, 34.2, -32.0), (0.15, 0.4, -1), SIDE, 1.45, 1.45),
                                        frame((5.0, 36.4, -40.0), (0, 0.35, -1), SIDE, 0.85, 0.85), frame((4.8, 39.0, -47.0), (0, 0.5, -1), SIDE, 0.12, 0.12)], tusk)
    rig.loft("nose_horn", "Head", [frame((0, 26.6, -35.4), (0, 1, -0.4), SIDE, 1.3, 1.6), frame((0, 31.0, -38.2), (0, 1, -0.2), SIDE, 0.12, 0.12)],
             lambda t: pick(IVORY, 2 + (t.py > 28)))

    # The frill: nine wedges round the back of the skull, leaning back as they rise, a blunt knob on every seam
    def rim(turn, r):
        a = math.radians(turn)
        return math.sin(a) * r, 29.0 + math.cos(a) * r, -21.5 + max(0.0, math.cos(a)) * r * 0.32
    turns = [-130 + 260 * n / 9 for n in range(10)]
    for n in range(9):
        a, b = turns[n], turns[n + 1]
        rig.plate("frill%d" % n, "Head", [rim(a, 4.0), rim(a, 16.8), rim(b, 16.8), rim(b, 4.0)], 0.65, frill, axis=2)
    for n, a in enumerate(turns):
        x, y, z = rim(a, 16.6)
        ux, uy = math.sin(math.radians(a)), math.cos(math.radians(a))
        rig.loft("knob%d" % n, "Head", [frame((x, y, z), (ux, uy, 0.2), (uy, -ux, 0), 1.5, 0.8), frame((x + ux * 1.9, y + uy * 1.9, z + 0.3), (ux, uy, 0.2), (uy, -ux, 0), 0.5, 0.4)],
                 lambda t: pick(IVORY, 2 + (t.ny > 0.3)))

    gear(rig)
    return rig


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


if __name__ == "__main__":
    mob.save(raptor(), clips.raptor(RAPTOR_LEG))
    mob.save(pterodactyl(), clips.pterodactyl(PTERO_LEG))
    mob.save(triceratops(), clips.triceratops(FORE_LEG, HIND_LEG))
