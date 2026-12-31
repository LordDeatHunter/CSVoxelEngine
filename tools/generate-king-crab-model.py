"""Deterministic generator of the king crab, a miniboss about three blocks across and 1.6 high. Writes one file:

    OpenGLTest/assets/models/entity/king_crab.bbmodel    the model with its embedded skin and clips

The rig is the small crab's (Crab.cs): Body > EyeL/R and ArmL/R > ClawL/R > PincerL/R (the upper, moving finger), and the
top-level legs LegR1..4 (+X) and LegL1..4 with their Lower halves, which lie along X at rest and which the clips fold.
Clips: idle, walk, scuttle (toward +X), pinch, threaten, hurt and death as the crab has them, plus slam (the wind-up
peaks at 0.7 s, event impact at 0.86 s) and guard (a loop, claws crossed before the face). idle, walk, scuttle, slam and
death key the legs; the others leave them to whatever plays below.
Run from the repo root: python -I tools/generate-king-crab-model.py
"""
import importlib.util
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("lowpoly_kit", HERE / "lowpoly_kit.py")
kit = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(kit)
ramp, hash2, wave = kit.ramp, kit.hash2, kit.wave

TARGET = HERE.parent / "OpenGLTest" / "assets" / "models" / "entity" / "king_crab.bbmodel"
DENSITY = 2  # the small crab's: two texels to a model unit, 32 to a block

SHELL = ramp("4e1c28 67232a 8a2d2b ac3e2b cb542e e47941")
SPINE = ramp("953b2e b6663c d49556 e9bd7c")
UNDER = ramp("815049 a87154 c99468 e5bd8b")
CHITIN = ramp("1c1522 3b2733 63434a")
SHELLFISH = ramp("4d4c5c 858690 bcbba9 e8e2c8")
EYES = ramp("14111c a3461c f6b52f fff2ae")

HIPS = [(9.0, 9.5, -5.6), (9.6, 9.5, -1.9), (9.6, 9.5, 1.9), (9.0, 9.5, 5.6)]
FEET = [(19.5, 0.0, -13.5), (23.5, 0.0, -4.8), (23.5, 0.0, 4.8), (19.5, 0.0, 13.5)]
THIGH, SHIN = 9.5, 17.0


# ---- painters -------------------------------------------------------------------------------------

def knob(a, b, cell, percent, seed):
    """A tubercle in some cells of a lattice: "lit" on its texel, "shade" on the one below it."""
    ca, cb = a // cell, b // cell
    pick = hash2(ca, cb, seed)
    if pick % 100 >= percent:
        return None
    da, db = a - ca * cell - (pick >> 8) % (cell - 1), b - cb * cell - (pick >> 14) % (cell - 1)
    return "lit" if (da, db) == (0, 0) else "shade" if (da, db) == (0, 1) else None


def groove(x, z):
    """The carapace's furrows seen from above: a heart in the middle and a gill chamber on each side."""
    heart = math.hypot(x / 4.6, (z + 1.6) / 4.4)
    gill = math.hypot((abs(x) - 8.2) / 4.0, (z - 1.8) / 5.6)
    return abs(heart - 1) < 0.075 or abs(gill - 1) < 0.075 and heart > 1


SCARS = [((-8.6, -4.6), (-3.4, 1.4)), ((-7.2, -5.6), (-4.2, -1.8))]


def scar(x, z):
    """Distance side of the nearest claw mark: 0 in the cut, 1 on its lit lip, None away from both."""
    for (ax, az), (bx, bz) in SCARS:
        dx, dz = bx - ax, bz - az
        length = math.hypot(dx, dz)
        along = ((x - ax) * dx + (z - az) * dz) / length
        off = ((x - ax) * dz - (z - az) * dx) / length
        if 0 <= along <= length:
            if abs(off) < 0.3:
                return 0
            if 0.3 <= off < 0.8:
                return 1
    return None


def carapace(t):
    u, v = math.floor(t.px * 2), math.floor(t.pz * 2)
    if t.ny < -0.7:  # the flat belly: plates across it
        return UNDER[0 if v % 5 == 0 else 1]
    if t.py < 11.2:  # the pale underside, plated
        tone = 2 if t.py > 9.6 else 1
        if t.y % 4 == 3:
            tone -= 1
        elif hash2(t.x // 3, t.y // 4, 5) % 4 == 0:
            tone += 1
        return UNDER[tone]
    if t.py < 11.9:
        return SHELL[1]
    mark = scar(t.px, t.pz)
    if mark is not None and t.ny > 0.3:
        return SHELL[0] if mark == 0 else UNDER[1]
    if groove(t.px, t.pz) and t.ny > 0.3:
        return SHELL[1]
    bump = knob(u, v if t.ny > 0.3 else t.y, 4, 70, 3)
    tone = 4 if t.ny > 0.9 else 3 if t.py > 13 else 2
    if bump == "lit":
        return SHELL[min(tone + 1, 5)]
    if bump == "shade":
        return SHELL[tone - 1]
    patch = hash2((t.x + t.y // 3 * 2) // 5, t.y // 3, 19) % 6
    return SHELL[tone - 1 if patch == 0 and tone > 2 else tone]


def armor(top=4, seed=0, belly=True):
    """Limb shell: lit on top, a pale band below, knobs along it, dark rings at both ends."""
    def paint(t):
        if t.ny < -0.6 and belly:
            return UNDER[1 if t.x % 5 == 4 else 2]
        tone = top if t.ny > 0.5 else top - 1
        if t.x == 0 or t.x == t.w - 1:
            return SHELL[1]
        if t.ny <= 0.5 and t.y >= t.h - 1:
            return SHELL[1]
        bump = knob(t.x, t.y, 4, 60, 23 + seed)
        if bump == "lit":
            return SHELL[5 if t.ny > 0.5 else 4]
        if bump == "shade" or hash2(t.x // 3, t.y // 2, 31 + seed) % 7 == 0:
            return SHELL[tone - 1]
        return SHELL[tone]
    return paint


def spine_paint(root, tip):
    """Horn: red at the root, ivory at the tip, a dark flank away from the light."""
    def paint(t):
        p = (t.px, t.py, t.pz)
        axis = kit.sub(tip, root)
        s = kit.dot(kit.sub(p, root), axis) / kit.dot(axis, axis)
        tone = 0 if s < 0.3 else 1 if s < 0.52 else 2 if s < 0.76 else 3
        if t.nx * (1 if t.pz < 0 else -1) < -0.6 and tone:
            tone -= 1
        return SPINE[tone]
    return paint


def finger(t):
    """A claw's finger: shell that darkens to black chitin at the tip, with pale teeth on the biting side."""
    reach = t.pz
    if t.face == "bite":
        return UNDER[3] if t.x % 3 == 0 else CHITIN[1]
    if reach < -25.5:
        return CHITIN[2 if t.ny > 0.5 else 1]
    if reach < -24.3:
        return SHELL[1]
    if reach < -23.4:
        return SHELL[2]
    bump = knob(t.x, t.y, 4, 50, 47)
    tone = 4 if t.ny > 0.5 else 3 if t.ny > -0.5 else 2
    return SHELL[tone + 1 if bump == "lit" and tone < 5 else tone - 1 if bump == "shade" else tone]


def barnacle(rig, bone, foot, out, size):
    """A six-sided cone of ridged plates with a sunken mouth, standing out from the shell."""
    out = kit.unit(out)
    side = kit.unit(kit.cross(out, (0.3, 0.2, 1)))
    rise = kit.cross(side, out)

    def around(height, radius):
        return [[foot[i] + out[i] * height + (side[i] * math.cos(a) + rise[i] * math.sin(a)) * radius for i in range(3)]
                for a in (math.pi / 3 * k + 0.4 for k in range(6))]

    def paint(t):
        if t.face.startswith("cap"):
            return SHELLFISH[0]
        k = int(t.face[4:])
        return SHELLFISH[3 if t.y == 0 else (2, 1, 2, 3, 2, 1)[k]]
    rig.loft("barnacle", bone, [around(-0.6, size * 0.62), around(size * 0.5, size * 0.44), around(size * 0.72, size * 0.27)], paint, caps=(False, True))


def eyeball(t):
    """Half-lidded: a dark red lid over an amber eye with a level slit."""
    if t.ny > 0.8 or t.face == "south":
        return SHELL[1]
    if t.y < 2:
        return SHELL[2 if t.y == 0 else 0]
    if t.y == 3:
        return EYES[0 if 0 < t.x < t.w - 1 else 2]
    return EYES[3 if t.y == 2 and t.x == 1 else 2 if t.y == 2 else 1]


# ---- the model ------------------------------------------------------------------------------------

def octagon(y, half, front, back, cut=0.42):
    """A level ring with cut corners, front at -Z."""
    c, f, b = half * (1 - cut), front * (1 - cut), back * (1 - cut)
    return [[-c, y, -front], [c, y, -front], [half, y, -f], [half, y, b], [c, y, back], [-c, y, back], [-half, y, b], [-half, y, -f]]


def ring(center, along, wide, high, up=(0, 1, 0)):
    """A rectangular ring about a center, square to a direction."""
    along = kit.unit(along)
    side = kit.unit(kit.cross(along, up))
    rise = kit.cross(side, along)
    return [[center[i] + side[i] * a * wide / 2 + rise[i] * b * high / 2 for i in range(3)]
            for a, b in ((-1, 1), (1, 1), (1, -1), (-1, -1))]


def spine(rig, bone, root, tip, width, depth=None, up=(0, 0, 1)):
    axis = kit.sub(tip, root)
    middle = [root[i] + axis[i] * 0.5 for i in range(3)]
    rig.loft("spine", bone, [ring(root, axis, width, depth or width, up), ring(middle, axis, width * 0.66, (depth or width) * 0.66, up),
                             [list(tip)] * 4], spine_paint(root, tip), caps=(False, False))


def claw(rig, side, scale, high, long):
    """One arm, hand and pair of fingers. side: 1 right, -1 left."""
    letter = "R" if side > 0 else "L"
    x = side * 9.4
    rig.bone("Arm" + letter, (side * 8.4, 9.6, -6.0), "Body")
    rig.bone("Claw" + letter, (x, 9.6, -12.0), "Arm" + letter)
    hinge = -12.0 - long
    rig.bone("Pincer" + letter, (x, 9.6 + high * 0.16, hinge + 1.0), "Claw" + letter)
    w = 7.0 * scale
    arm, hand, pincer = "Arm" + letter, "Claw" + letter, "Pincer" + letter
    rig.loft("arm", arm, [ring((side * 8.2, 9.4, -4.8), (0, 0, -1), 4.0 * scale + 0.6, 4.4), ring((x, 9.6, -12.6), (side * 0.15, 0, -1), 4.8 * scale + 0.4, 5.6 * scale + 0.6)],
             armor(3, 1))
    spine(rig, arm, (x + side * 1.6 * scale, 9.8, -9.6), (x + side * 5.4 * scale, 12.4, -10.6), 2.2 * scale)

    def slab(z, wide, top, bottom):
        """An eight-sided section of the hand: flat flanks, beveled edges."""
        hw, mid = wide / 2, (top + bottom) / 2
        reach = (top - bottom) * 0.24
        return [[x - hw * 0.5, top, z], [x + hw * 0.5, top, z], [x + hw, mid + reach, z], [x + hw, mid - reach, z],
                [x + hw * 0.5, bottom, z], [x - hw * 0.5, bottom, z], [x - hw, mid - reach, z], [x - hw, mid + reach, z]]

    rig.loft("hand", hand, [slab(-11.4, w * 0.58, 9.6 + high * 0.3, 9.6 - high * 0.3), slab(-11.8 - long * 0.5, w, 9.6 + high * 0.55, 9.6 - high * 0.5),
                            slab(hinge, w * 0.82, 9.6 + high * 0.42, 9.6 - high * 0.42)], armor(4, 2 + side))

    def talon(root_y, root_h, tip_y, bow, group, name):
        """A curved finger in two sections that ends in an edge."""
        length = 9.6 * (0.55 + 0.45 * scale)
        sections = [(hinge + 1.6, root_y, root_h, w * 0.62), (hinge - length * 0.5, root_y + bow, root_h * 0.74, w * 0.46),
                    (hinge - length, tip_y, root_h * 0.16, w * 0.12)]
        rings = [[[x - wide / 2, y + h / 2, z], [x + wide / 2, y + h / 2, z], [x + wide / 2, y - h / 2, z], [x - wide / 2, y - h / 2, z]]
                 for z, y, h, wide in sections]
        rig.loft(name, group, rings, finger)
        return length

    length = talon(9.6 + high * 0.27, high * 0.4, 9.6 + high * 0.02, high * 0.1, pincer, "pincer")
    talon(9.6 - high * 0.22, high * 0.38, 9.6 - high * 0.04, -high * 0.06, hand, "finger")
    # Blunt teeth on both fingers
    for k, z in enumerate((0.12, 0.34, 0.54)):
        size = (1.5 - 0.3 * k) * scale + 0.25
        at = hinge - length * z
        rig.box("tooth", hand, (x - size / 2, 9.6 - high * 0.13 - size * 0.4, at - size / 2), (x + size / 2, 9.6 - high * 0.08 + size * 0.5, at + size / 2),
                lambda t: UNDER[3 if t.ny > 0 else 2], top=0.45)
        rig.box("tooth", pincer, (x - size / 2, 9.6 + high * 0.14 - size * 0.55, at - size * 1.3), (x + size / 2, 9.6 + high * 0.2, at - size * 0.3),
                lambda t: UNDER[3 if t.ny < 0 else 2], bottom=0.45)
    # Thorns along the hand's upper outer edge
    for k in range(3 if scale > 0.8 else 2):
        z = -13.4 - k * long * 0.3
        spine(rig, hand, (x + side * w * 0.26, 9.6 + high * (0.4 + 0.04 * k), z), (x + side * w * 0.52, 9.6 + high * (0.78 + 0.05 * (k == 1)), z - 0.6), 2.5 * scale)
    return x, w, hinge


def king_crab():
    rig = kit.Rig("king_crab", 256, DENSITY)
    rig.bone("Body", (0, 9.5, 0))
    rig.bone("EyeR", (3.4, 13.0, -7.2), "Body")
    rig.bone("EyeL", (-3.4, 13.0, -7.2), "Body")

    rig.loft("carapace", "Body", [octagon(6.6, 7.0, 6.0, 6.6), octagon(11.6, 12.0, 8.8, 9.0), octagon(14.8, 10.0, 7.0, 7.8), octagon(17.2, 5.6, 4.0, 4.6)],
             carapace)
    # The crown: a raised brow across the back's crest that carries five spines; the outer left one broke off long ago
    rig.loft("crown_ridge", "Body", [ring((px, py, 1.0), (1, slope, 0), 3.6, 3.0, (0, 0, 1)) for px, py, slope in
                                     ((-8.6, 14.4, 0.5), (-4.4, 16.8, 0.35), (0, 17.8, 0), (4.4, 16.8, -0.35), (8.6, 14.4, -0.5))],
             lambda t: SHELL[5 if t.ny > 0.75 and t.x % 4 == 1 else 4 if t.ny > 0.4 else 2])
    spine(rig, "Body", (0, 17.8, 1.0), (0, 26.0, 2.2), 3.4, 3.0)
    for side in (1, -1):
        spine(rig, "Body", (side * 4.2, 16.8, 1.0), (side * 6.2, 24.0, 2.2), 3.1, 2.8)
    spine(rig, "Body", (8.0, 14.8, 1.0), (12.2, 20.4, 2.0), 2.8, 2.6)
    stump = [ring((-8.0 - 1.5 * k, 14.8 + 2.0 * k, 1.0 + 0.3 * k), (-0.6, 0.8, 0.1), 2.8 - 0.8 * k, 2.6 - 0.8 * k, (0, 0, 1)) for k in (0, 1)]
    rig.loft("broken_spine", "Body", stump, lambda t: UNDER[2] if t.face == "cap1" else SPINE[0 if t.py < 15.8 else 1], caps=(False, True))
    # A thorned margin: four to a side, swept back
    for side in (1, -1):
        for (ax, az), (bx, bz), size in (((8.6, -6.4), (12.6, -10.2), 2.6), ((11.4, -2.8), (16.0, -4.6), 2.6),
                                         ((11.6, 1.4), (15.8, 2.2), 2.4), ((9.8, 5.6), (13.0, 8.6), 2.2)):
            spine(rig, "Body", (side * ax, 12.0, az), (side * bx, 13.2, bz), size, size, (0, 1, 0))
        # Horns over the eyes, and the eyes on short thick stalks
        spine(rig, "Body", (side * 1.5, 13.6, -6.6), (side * 1.9, 15.2, -11.6), 2.0, 1.9, (0, 1, 0))
        eye = "EyeR" if side > 0 else "EyeL"
        rig.box("stalk", eye, (side * 3.8 - 0.8, 12.4, -9.0), (side * 3.8 + 0.8, 15.4, -7.4), lambda t: SHELL[2 if t.ny > -0.5 and t.x % 3 else 1], top=0.8)
        rig.box("eyeball", eye, (side * 3.8 - 1.25, 15.0, -9.5), (side * 3.8 + 1.25, 17.4, -7.0), eyeball, bottom=0.8, top=0.8)
        # The jaw's two shutters
        rig.box("shutter", "Body", (side * 1.75 - 1.6, 7.2, -9.4), (side * 1.75 + 1.6, 12.2, -7.4),
                lambda t: SHELL[1] if t.x in (0, t.w - 1) else UNDER[(2, 3, 2, 1)[t.y % 4]], bottom=0.75)
        rig.box("feeler", "Body", (side * 3.9 - 0.45, 8.2, -9.6), (side * 3.9 + 0.45, 11.6, -8.0), armor(4, 4), bottom=0.6)
    rig.box("tail_flap", "Body", (-4.2, 7.2, 7.4), (4.2, 11.8, 9.4),
            lambda t: SHELL[1] if t.y % 3 == 2 else SHELL[3 if t.y % 3 else 4], bottom=0.7)
    # Old barnacles
    for bx, by, bz, size in ((6.4, 15.7, 4.4, 3.2), (3.4, 16.8, 4.6, 2.2), (8.0, 14.9, 2.4, 1.9), (-6.6, 15.5, 4.8, 2.7),
                             (-9.8, 14.0, -2.6, 2.2), (4.6, 16.4, -3.2, 2.0)):
        barnacle(rig, "Body", (bx, by - 0.5, bz), (bx * 0.07, 1, bz * 0.09), size)

    # The crusher on the right, the slimmer cutter on the left
    x, w, hinge = claw(rig, 1, 1.0, 9.6, 9.4)
    for by, bz, size in ((2.0, -15.4, 2.6), (-0.9, -17.4, 1.9)):
        barnacle(rig, "ClawR", (x + w * 0.5 - 0.3, 9.6 + by, bz), (1, 0.15, 0), size)
    claw(rig, -1, 0.7, 6.6, 8.4)

    for side, letter in ((1, "R"), (-1, "L")):
        for n, (hx, hy, hz) in enumerate(HIPS):
            upper, lower = "Leg%s%d" % (letter, n + 1), "Leg%s%dLower" % (letter, n + 1)
            rig.bone(upper, (side * hx, hy, hz))
            rig.bone(lower, (side * (hx + THIGH), hy, hz), upper)

            def section(along, high, wide, drop=0.0):
                sx, y = side * (hx + along), hy + drop
                return [[sx, y + high / 2, hz - wide / 2], [sx, y + high / 2, hz + wide / 2], [sx, y - high / 2, hz + wide / 2], [sx, y - high / 2, hz - wide / 2]]
            # The socket rides on the body, so a hip stays covered when the shell rears off its legs
            rig.box("socket", "Body", (side * (hx - 0.9) - 2.0, hy - 2.1, hz - 1.7), (side * (hx - 0.9) + 2.0, hy + 1.7, hz + 1.7),
                    lambda t: SHELL[1 if t.y >= t.h - 2 or t.x in (0, t.w - 1) else 2], bottom=0.6)
            rig.loft("femur", upper, [section(-1.6, 1.5, 1.4), section(1.2, 3.4, 2.7), section(3.6, 4.0, 3.0), section(THIGH + 0.8, 3.0, 2.5)], armor(4, 5 + n))
            rig.loft("tibia", lower, [section(THIGH - 1.3, 3.0, 2.7), section(THIGH + 4.4, 3.4, 2.6), section(THIGH + 9.2, 2.2, 1.9)], armor(4, 9 + n))
            rig.loft("dactyl", lower, [section(THIGH + 8.8, 1.9, 1.6), section(THIGH + 13.0, 1.4, 1.1, -0.1), section(THIGH + SHIN, 0.3, 0.3, -0.2)],
                     lambda t, s=side, h=hx: CHITIN[1 if abs(t.px) > h + THIGH + 13.6 else 2] if abs(t.px) > h + THIGH + 11.4 else SHELL[1 if t.x % 3 == 0 else 2])
            spine(rig, upper, (side * (hx + 6.4), hy + 1.4, hz), (side * (hx + 8.6), hy + 4.2, hz), 1.9)
            spine(rig, lower, (side * (hx + THIGH + 3.6), hy + 1.3, hz), (side * (hx + THIGH + 6.6), hy + 3.6, hz), 1.7)
    return rig


# ---- clips ----------------------------------------------------------------------------------------

def leg_pose(n, foot, sink=0.0):
    """The right leg's two rotations that put its tip on a point, knee up, with its hip lowered by sink."""
    dx, dy, dz = (foot[i] - HIPS[n][i] + (sink if i == 1 else 0) for i in range(3))
    flat = math.hypot(dx, dz)
    reach = min(math.hypot(flat, dy), THIGH + SHIN - 0.05)
    yaw = -math.atan2(dz, dx)
    lift = math.atan2(dy, flat) + math.acos(max(-1, min(1, (THIGH ** 2 + reach ** 2 - SHIN ** 2) / (2 * THIGH * reach))))
    fold = math.pi - math.acos(max(-1, min(1, (THIGH ** 2 + SHIN ** 2 - reach ** 2) / (2 * THIGH * SHIN))))
    # Lift about Z, then yaw about Y, read back as the engine's X, Y, Z order
    cy, sy, cl, sl = math.cos(yaw), math.sin(yaw), math.cos(lift), math.sin(lift)
    m = [[cy * cl, -cy * sl, sy], [sl, cl, 0], [-sy * cl, sy * sl, cy]]
    angles = (math.atan2(m[2][1], m[2][2]), math.asin(-m[2][0]), math.atan2(m[1][0], m[0][0]))
    return [math.degrees(a) for a in angles], [0, 0, -math.degrees(fold)]


def legs(times, foot, sink=None):
    """Leg tracks from foot(side, n, time) -> an offset from the leg's standing place, x outward, sampled at times.
    sink(time) lowers every hip."""
    tracks = {}
    for side, letter in ((1, "R"), (-1, "L")):
        for n in range(4):
            upper, lower = [], []
            for time in times:
                offset = foot(side, n, time)
                a, b = leg_pose(n, [FEET[n][i] + offset[i] for i in range(3)], sink(time) if sink else 0.0)
                upper.append((time, a[0], a[1] * side, a[2] * side))
                lower.append((time, 0, 0, b[2] * side))
            tracks["Leg%s%d" % (letter, n + 1)] = {"rotation": upper}
            if sink:
                tracks["Leg%s%d" % (letter, n + 1)]["position"] = [(time, 0, -sink(time), 0) for time in times]
            tracks["Leg%s%dLower" % (letter, n + 1)] = {"rotation": lower}
    return tracks


def gait(length, travel, lift, sideways):
    """An eight-legged trot: neighbors and opposites half a cycle apart, each foot on the ground for 60% of it."""
    down = 0.6

    def foot(side, n, time):
        phase = (time / length + (0.5 if (n + (side < 0)) % 2 else 0) + 0.04 * n) % 1.0
        if phase < down:
            swing, rise = 0.5 - phase / down, 0.0
        else:
            s = (phase - down) / (1 - down)
            swing, rise = -0.5 + s * s * (3 - 2 * s), math.sin(math.pi * s) * lift
        move = swing * travel
        return (move * side, rise, 0) if sideways else (0, rise, -move)
    return legs([length * i / 16 for i in range(17)], foot)


def rot(*frames):
    return {"rotation": list(frames)}


def pair(name, frames):
    """Both sides of a bone from the right side's keys: the left's yaw and roll are mirrored."""
    return {name + "R": rot(*frames), name + "L": rot(*((t, x, -y, -z) for t, x, y, z in frames))}


REST = {"Arm": (-2, 0, 0), "Claw": (3, 26, 0), "Pincer": (4, 0, 0)}


def rest(name, time):
    return (time, *REST[name])


def clips():
    out = {}
    out["idle"] = (3.6, True, {
        **legs([0], lambda side, n, time: (0, 0, 0)),
        "Body": {"position": [(0, 0, 0, 0), (0.9, 0, -0.35, 0), (1.8, 0, -0.7, 0), (2.7, 0, -0.35, 0), (3.6, 0, 0, 0)],
                 "rotation": [(0, 0, 0, 0), (1.8, 1.2, 0, 0.8), (3.6, 0, 0, 0)]},
        "ArmR": rot(rest("Arm", 0), (1.2, 1, 1, 0), (2.4, -3, -1, 0), rest("Arm", 3.6)),
        "ClawR": rot(rest("Claw", 0), (1.4, 6, 27, 0), (2.6, 2, 25, 0), rest("Claw", 3.6)),
        "PincerR": rot(rest("Pincer", 0), (1.2, 4, 0, 0), (1.7, 17, 0, 0), (2.0, 1, 0, 0), (2.2, 5, 0, 0), rest("Pincer", 3.6)),
        "ArmL": rot((0, -2, 0, 0), (1.5, -4, 1, 0), (2.7, 1, -2, 0), (3.6, -2, 0, 0)),
        "ClawL": rot((0, 3, -26, 0), (1.6, 1, -25, 0), (2.8, 7, -29, 0), (3.6, 3, -26, 0)),
        "PincerL": rot((0, 4, 0, 0), (0.5, 16, 0, 0), (0.75, 1, 0, 0), (1.0, 13, 0, 0), (1.25, 2, 0, 0), (2.6, 4, 0, 0), (3.6, 4, 0, 0)),
        "EyeR": rot((0, 0, 0, 0), (0.8, -8, 0, -9), (1.7, 5, 0, 5), (2.8, -4, 0, -4), (3.6, 0, 0, 0)),
        "EyeL": rot((0, 0, 0, 0), (1.0, 4, 0, -5), (2.1, -8, 0, 9), (3.0, 3, 0, 4), (3.6, 0, 0, 0)),
    })

    def carried(length, roll, bob, lean):
        """Body and claws while it travels: it rolls onto each set of legs and the claws lag behind."""
        tracks = {
            "Body": {"position": wave(length, 16, lambda s: (0, bob * s, 0), cycles=2, phase=0.1),
                     "rotation": wave(length, 8, lambda s: (lean, 1.2 * s, roll * s), phase=0.05)},
            "EyeR": {"rotation": wave(length, 8, lambda s: (0, 0, -4 * s), phase=-0.1)},
            "EyeL": {"rotation": wave(length, 8, lambda s: (0, 0, -4 * s), phase=-0.1)},
        }
        for letter, sign in (("R", 1), ("L", -1)):
            tracks["Arm" + letter] = {"rotation": wave(length, 8, lambda s, k=sign: (3 + 2.5 * s * k, k * 1, 0), phase=-0.12)}
            tracks["Claw" + letter] = {"rotation": wave(length, 8, lambda s, k=sign: (5 + 3 * s * k, k * 26, 0), phase=-0.2)}
            tracks["Pincer" + letter] = {"rotation": [(0, *REST["Pincer"]), (length, *REST["Pincer"])]}
        return tracks

    out["walk"] = (1.0, True, {**gait(1.0, 12.0, 4.5, False), **carried(1.0, 2.6, 0.45, -1)})
    out["scuttle"] = (0.8, True, {**gait(0.8, 11.0, 4.0, True), **carried(0.8, 3.4, 0.4, 0)})

    # The crusher draws back and to the side, then drives forward with the whole body behind it; the cutter covers
    out["pinch"] = (0.85, False, {
        "Body": {"position": [(0, 0, 0, 0), (0.28, 0, 0.6, 1.8), (0.42, 0, -0.6, -3.0), (0.55, 0, -0.4, -2.4), (0.85, 0, 0, 0)],
                 "rotation": [(0, 0, 0, 0), (0.28, 3, -9, 2), (0.42, -4, 10, -2), (0.55, -3, 8, -1), (0.85, 0, 0, 0)]},
        "ArmR": rot(rest("Arm", 0), (0.28, 16, -26, 0), (0.42, 0, 16, 0), (0.55, 0, 14, 0), rest("Arm", 0.85)),
        "ClawR": rot(rest("Claw", 0), (0.28, 6, 6, 0), (0.42, 0, 18, 0), (0.55, 2, 20, 0), rest("Claw", 0.85)),
        "PincerR": rot(rest("Pincer", 0), (0.26, 36, 0, 0), (0.38, 38, 0, 0), (0.43, -5, 0, 0), (0.55, 0, 0, 0), rest("Pincer", 0.85)),
        "ArmL": rot((0, -2, 0, 0), (0.28, 8, -14, 0), (0.42, 14, -22, 0), (0.85, -2, 0, 0)),
        "ClawL": rot((0, 3, -26, 0), (0.28, 10, -44, 0), (0.42, 12, -50, 0), (0.85, 3, -26, 0)),
        "PincerL": rot((0, 4, 0, 0), (0.3, 14, 0, 0), (0.85, 4, 0, 0)),
    }, [(0.42, "impact")], (0.42, 0.55))

    # Reared back, claws spread wide and high, snapping one after the other
    out["threaten"] = (1.8, True, {
        "Body": {"position": [(0, 0, 1.4, 1.0), (0.9, 0, 1.9, 1.2), (1.8, 0, 1.4, 1.0)],
                 "rotation": [(0, 13, 0, 0), (0.45, 14, 0, 2), (0.9, 15, 0, 0), (1.35, 14, 0, -2), (1.8, 13, 0, 0)]},
        "ArmR": rot((0, 40, -30, 0), (0.45, 45, -34, 0), (0.9, 41, -31, 0), (1.35, 38, -28, 0), (1.8, 40, -30, 0)),
        "ArmL": rot((0, 40, 30, 0), (0.45, 38, 28, 0), (0.9, 41, 31, 0), (1.35, 45, 34, 0), (1.8, 40, 30, 0)),
        "ClawR": rot((0, 14, 12, 0), (0.45, 18, 8, 0), (0.9, 14, 12, 0), (1.8, 14, 12, 0)),
        "ClawL": rot((0, 14, -12, 0), (0.9, 14, -12, 0), (1.35, 18, -8, 0), (1.8, 14, -12, 0)),
        "PincerR": rot((0, 34, 0, 0), (0.4, 36, 0, 0), (0.48, 0, 0, 0), (0.75, 32, 0, 0), (1.8, 34, 0, 0)),
        "PincerL": rot((0, 32, 0, 0), (0.6, 34, 0, 0), (1.3, 36, 0, 0), (1.38, 0, 0, 0), (1.65, 32, 0, 0), (1.8, 32, 0, 0)),
        **pair("Eye", [(0, 8, 0, -8), (0.9, 12, 0, -10), (1.8, 8, 0, -8)]),
    })

    # Both claws climb overhead and hang there, then the whole front comes down with them
    beats = [0, 0.3, 0.7, 0.86, 1.0, 1.2, 1.6]
    squat = [0, 0.5, 1.6, -1.8, -1.4, -0.7, 0]

    def brace(side, n, time):
        weight = squat[beats.index(time)]
        return (0.5 * max(0, -weight), 0, 0)
    out["slam"] = (1.6, False, {
        **legs(beats, brace),
        "Body": {"position": [(t, 0, y, z) for t, y, z in zip(beats, squat, (0, 0.6, 1.6, -2.0, -1.6, -0.8, 0))],
                 "rotation": [(0, 0, 0, 0), (0.3, 8, 0, 0), (0.7, 17, 0, 0), (0.86, -8, 0, 0), (1.0, -6, 0, 0), (1.2, -3, 0, 0), (1.6, 0, 0, 0)]},
        **pair("Arm", [rest("Arm", 0), (0.3, 42, -10, 0), (0.6, 74, -14, 0), (0.7, 78, -14, 0), (0.86, -7, 2, 0), (1.0, -8, 2, 0), (1.2, -6, 5, 0), rest("Arm", 1.6)]),
        **pair("Claw", [rest("Claw", 0), (0.3, 14, 16, 0), (0.6, 26, 12, 0), (0.7, 30, 12, 0), (0.86, 3, 10, 0), (1.0, 4, 11, 0), (1.2, 4, 18, 0), rest("Claw", 1.6)]),
        **pair("Pincer", [rest("Pincer", 0), (0.4, 30, 0, 0), (0.7, 36, 0, 0), (0.8, 10, 0, 0), (0.86, 0, 0, 0), (0.95, 9, 0, 0), (1.05, 0, 0, 0), rest("Pincer", 1.6)]),
        **pair("Eye", [(0, 0, 0, 0), (0.7, 14, 0, -8), (0.86, -26, 0, 0), (1.0, 8, 0, 0), (1.2, 0, 0, 0), (1.6, 0, 0, 0)]),
    }, [(0.86, "impact")], (0.86, 1.0))

    # Hunkered down, the crusher across the face and the cutter braced behind it
    out["guard"] = (2.0, True, {
        "Body": {"position": [(0, 0, -1.4, 0.8), (1.0, 0, -1.8, 0.8), (2.0, 0, -1.4, 0.8)],
                 "rotation": [(0, 4, 0, 0), (1.0, 5, 0, 0), (2.0, 4, 0, 0)]},
        "ArmR": rot((0, 26, 20, 0), (1.0, 28, 21, 0), (2.0, 26, 20, 0)),
        "ClawR": rot((0, 14, 52, 14), (1.0, 16, 53, 14), (2.0, 14, 52, 14)),
        "PincerR": rot((0, 2, 0, 0), (0.7, 2, 0, 0), (0.85, 10, 0, 0), (1.0, 0, 0, 0), (2.0, 2, 0, 0)),
        "ArmL": rot((0, 10, -4, 0), (1.0, 11, -5, 0), (2.0, 10, -4, 0)),
        "ClawL": rot((0, 30, -58, -10), (1.0, 32, -59, -10), (2.0, 30, -58, -10)),
        "PincerL": rot((0, 2, 0, 0), (1.5, 2, 0, 0), (1.62, 9, 0, 0), (1.75, 0, 0, 0), (2.0, 2, 0, 0)),
        **pair("Eye", [(0, 10, 0, -4), (1.0, 6, 0, -6), (2.0, 10, 0, -4)]),
    })

    out["hurt"] = (0.4, False, {
        "Body": {"position": [(0, 0, 0, 0), (0.1, 0, -1.0, 1.4), (0.22, 0, -0.3, 0.6), (0.4, 0, 0, 0)],
                 "rotation": [(0, 0, 0, 0), (0.1, 5, 0, 3), (0.22, 1, 0, -1), (0.4, 0, 0, 0)]},
        **pair("Eye", [(0, 0, 0, 0), (0.1, -34, 0, 0), (0.4, 0, 0, 0)]),
        **pair("Arm", [rest("Arm", 0), (0.1, 6, 20, 0), rest("Arm", 0.4)]),
        **pair("Claw", [rest("Claw", 0), (0.1, 10, 40, 0), rest("Claw", 0.4)]),
        **pair("Pincer", [rest("Pincer", 0), (0.1, 0, 0, 0), (0.2, 14, 0, 0), rest("Pincer", 0.4)]),
    })

    # It rears with flailing claws, its legs give way one side first, and the shell comes down hard and settles
    fall = [0, 0.3, 0.6, 0.85, 1.0, 1.15, 1.7]
    drop = [0, 1.6, 1.8, -5.6, -5.0, -5.8, -5.8]

    def splay(side, n, time):
        k = fall.index(time)
        slip = (0, 0, 0.12 if side > 0 else 0.5, 1, 0.94, 1, 1)[k]
        # Most legs slide out flat; two fold in under the shell
        out = {(1, 1): -4.5, (-1, 2): -6.0}.get((side, n), (3.2, 2.6, 2.0, 3.6)[n])
        return (out * slip, 0, (-2.4, -0.8, 1.0, 2.0)[n] * slip)
    out["death"] = (1.7, False, {
        **legs(fall, splay, lambda time: max(0.0, -drop[fall.index(time)]) * 0.8),
        "Body": {"position": [(t, 0, y, 0) for t, y in zip(fall, drop)],
                 "rotation": [(0, 0, 0, 0), (0.3, 14, 0, 0), (0.6, 12, 0, 7), (0.85, -3, 0, 2), (1.0, 0, 0, 5), (1.15, 0, 0, 4), (1.7, 0, 0, 4)]},
        "ArmR": rot(rest("Arm", 0), (0.3, 46, -16, 0), (0.6, 38, -26, 0), (0.85, 12, 4, 0), (1.0, 17, 6, 0), (1.15, 13, 6, 0), (1.7, 13, 6, 0)),
        "ArmL": rot((0, -2, 0, 0), (0.3, 36, 22, 0), (0.6, 50, 10, 0), (0.85, 12, -4, 0), (1.0, 19, -8, 0), (1.15, 14, -8, 0), (1.7, 14, -8, 0)),
        **pair("Claw", [rest("Claw", 0), (0.3, 20, 0, 0), (0.6, 10, 10, 0), (0.85, -2, 26, 0), (1.15, 0, 26, 0), (1.7, 0, 26, 0)]),
        **pair("Pincer", [rest("Pincer", 0), (0.3, 38, 0, 0), (0.45, 5, 0, 0), (0.6, 36, 0, 0), (0.85, 6, 0, 0), (1.15, 14, 0, 0), (1.7, 10, 0, 0)]),
        **pair("Eye", [(0, 0, 0, 0), (0.3, 18, 0, -10), (0.85, -10, 0, -10), (1.15, -46, 0, -20), (1.7, -52, 0, -22)]),
    }, (), (0.85, 1.0, 1.15))
    return out


def main():
    king_crab().save(TARGET, clips())


if __name__ == "__main__":
    main()
