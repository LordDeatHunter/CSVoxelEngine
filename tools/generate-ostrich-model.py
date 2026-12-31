"""Deterministic generator of the savanna's ostrich. Writes, under OpenGLTest/assets/models:

    entity/ostrich.bbmodel     the bird with its embedded skin, clips and saddle
    item/ostrich_egg.bbmodel   the egg as it lies on the ground and in a hand

The rig: Torso > Neck > NeckUpper > Head, ArmR and ArmL (the stubby wings), Tail, and two legs of LegR > LegLowerR > ToesR.
The joint one sees half-way down a bird's leg is its ankle, so it bends backward: every step is solved from where the
foot goes (stride), never keyed by hand. The group "saddle" is drawn only while the bird wears one; its seat (the entity
file's mount.seat) is (0, 29.8, -1).
Clips: idle, walk, run, graze, alert, sleep, ridden (it stands with its neck out of its rider's view), hurt, death, spawn.

Run from the repo root: python -I tools/generate-ostrich-model.py
"""
import importlib.util
import math
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, hash2, grid, pick = mob.kit, mob.ramp, mob.hash2, mob.grid, mob.pick
Clip, swing = mob.Clip, mob.swing
tack = mob.load("generate-saddle-art")

BLACK = ramp("14121b 211e2a 312d3b 464253 615d6e 807c8a")
PLUME = ramp("87808c aaa3a8 c9c2c0 e3ddd5 f7f3ea")
SKIN = ramp("5f4244 80595a a0766f bd958a d6b5a5")
DOWN = ramp("50474a 6d6162 8b7d7b a99a95 c6b9b0")
BEAK = ramp("5d4a3c 86694b ad8a5f cfb083")
EYE = ramp("0f0b10 3a2418 f4ecdd")
SHELL = ramp("875346 ae7856 ca985f dbb584 eaca9c f5dfba fbf0d3")


# The leg at rest: the shank slants back to the ankle, the foot bone forward again to the toes
LEG_X, HIP_Y, HIP_Z, ANKLE_Y, TOE_Y, SLANT = 3.0, 21.0, 0.5, 11.0, 1.2, 22.5
_TAN = math.tan(math.radians(SLANT))
ANKLE_Z = HIP_Z + (HIP_Y - ANKLE_Y) * _TAN
TOE_Z = ANKLE_Z - (ANKLE_Y - TOE_Y) * _TAN
SHANK, FOOT = (HIP_Y - ANKLE_Y) / math.cos(math.radians(SLANT)), (ANKLE_Y - TOE_Y) / math.cos(math.radians(SLANT))


# ==== the skin =======================================================================================

def lit(t):
    return 1 if t.ny > .55 else -1 if t.ny < -.25 else 0


def feathers(t):
    """Loose, shaggy tufts in staggered rows, each lit at its shoulder and dark under its ragged end."""
    a, b = grid(t)
    column = a // 4
    row, v = divmod(b + hash2(column, 2, 5) % 6, 6)
    tuft, u = hash2(column, row, 9), a % 4
    shade = 2 + (t.py > 23) + lit(t)
    if v == 5 or v == 4 and u in (0, 3):
        return pick(BLACK, shade - 2)
    return pick(BLACK, shade + (v < 2 and u in (1, 2)) - (tuft % 5 == 0) + (tuft % 7 == 0))


def plume(t):
    """White ostrich plumes: long soft barbs, gray where one lies over the next."""
    a, b = grid(t)
    lane = hash2(a // 3, 0, 4) % 3
    edge = t.y >= t.h - 1 - (hash2(a, 1, 8) % 2)
    if edge and t.h > 3:
        return PLUME[1]
    return pick(PLUME, 3 + (lit(t) > 0) - (a % 3 == 0) - ((b + lane * 2) % 7 == 0) - (lit(t) < 0))


def wing(t):
    return plume(t) if t.py < 19.4 + hash2(grid(t)[0] // 2, 0, 6) % 3 * .5 else feathers(t)


def thigh(t):
    a, b = grid(t)
    muscle = hash2(a // 3, b // 5, 12) % 5
    return pick(SKIN, 2 + lit(t) + (t.nx * (1 if t.px > 0 else -1) > .5) - (muscle == 0) + (muscle == 1))


def shin(t):
    """Broad scales down the front."""
    a, b = grid(t)
    return pick(SKIN, (1 if b % 3 == 0 else 3) + lit(t) - (t.nz > .5) - (t.py < 2.5))


def toe(t):
    return SKIN[0] if t.pz < -3.4 else pick(SKIN, 2 + lit(t) - (grid(t)[1] % 3 == 0))


def neck(t):
    """Short down over the skin, ringed by its folds, with a white ruff where the black begins."""
    a, b = grid(t)
    if t.py < 25.6 + hash2(a // 2, 0, 3) % 2 * .5:
        return pick(PLUME, 3 - (a % 3 == 0))
    speck = hash2(a // 2, b // 2, 17) % 6
    return pick(DOWN, 2 + lit(t) + (t.nz < -.4) - (b % 5 == 0) + (speck == 0) - (speck == 1))


def head(t):
    a, b = grid(t)
    return pick(DOWN, 3 + lit(t) - (hash2(a // 2, b // 2, 21) % 5 == 0))


def beak(t):
    if abs(t.nx) > .5 and 39.4 < t.py < 39.9:
        return BEAK[0]
    return pick(BEAK, 2 + lit(t) + (t.pz < -18.8) - (t.py < 39.4))


def eye(t):
    """Huge, dark and lashed, with one glint."""
    if t.y == 0:
        return DOWN[0]
    return EYE[2] if t.y == 1 and t.x == 1 else EYE[1] if t.y == t.h - 1 else EYE[0]


def crest(t):
    return DOWN[0 if t.y % 2 else 1]


# ==== the rig ========================================================================================

def ring(x, y, z, hx, hz):
    return mob.quad((x, y, z), hx, hz)


def ostrich():
    rig = kit.Rig("ostrich", 256, mob.DENSITY)
    rig.bone("Torso", (0, 22, 0))
    rig.bone("Neck", (0, 24, -8), "Torso")
    rig.bone("NeckUpper", (0, 30.8, -13.2), "Neck")
    rig.bone("Head", (0, 39.6, -12.4), "NeckUpper")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Arm" + side, (5.4 * s, 25, 1), "Torso")
        rig.bone("Leg" + side, (LEG_X * s, HIP_Y, HIP_Z), "Torso")
        rig.bone("LegLower" + side, (LEG_X * s, ANKLE_Y, ANKLE_Z), "Leg" + side)
        rig.bone("Toes" + side, (LEG_X * s, TOE_Y, TOE_Z), "LegLower" + side)
    rig.bone("Tail", (0, 25, 10.5), "Torso")
    rig.bone("saddle", (0, 26, -1.5), "Torso")

    rig.box("barrel", "Torso", (-5.5, 17, -7), (5.5, 27, 8.5), feathers)
    rig.box("breast", "Torso", (-4.5, 17.75, -10), (4.5, 26, -6.5), feathers)
    rig.box("belly", "Torso", (-4.5, 15.5, -5), (4.5, 17.5, 7), feathers)
    rig.box("back", "Torso", (-4.25, 26.5, -6), (4.25, 28, 7.5), feathers)
    rig.box("rump", "Torso", (-4.5, 18.5, 8), (4.5, 26.75, 12), feathers)

    mob.box_pair(rig, "wing", "Arm*", (5, 18.5, 2.5), (7, 26, 10), wing)
    mob.box_pair(rig, "wing plume", "Arm*", (5.4, 16.25, 6), (6.8, 20.5, 11.5), plume)
    mob.box_pair(rig, "wing tip", "Arm*", (5.6, 18, 9.5), (6.6, 22.5, 13.25), plume)

    rig.box("tail", "Tail", (-3, 23.5, 10.5), (3, 26.5, 17), plume, turn=(22.5, 0, 0), about=(0, 25, 11))
    rig.box("tail top", "Tail", (-1.75, 25.5, 10.5), (1.75, 28, 15.5), plume, turn=(45, 0, 0), about=(0, 25.5, 11))
    mob.box_pair(rig, "tail side", "Tail", (1.5, 22.5, 11), (4, 25.5, 15.5), plume, turn=(0, 22.5, 0), about=(2, 24, 11))

    hip, ankle = (LEG_X, HIP_Y, HIP_Z), (LEG_X, ANKLE_Y, ANKLE_Z)
    along = lambda a, b, k: [a[i] + (b[i] - a[i]) * k for i in range(3)]
    mob.loft_pair(rig, "shank", "Leg*", [ring(*along(hip, ankle, k), wide, deep) for k, wide, deep in
                                        ((-.1, 2.2, 3.1), (.3, 2.1, 2.9), (.7, 1.3, 1.7), (1.05, .95, 1.05))], thigh)
    foot = (LEG_X, TOE_Y, TOE_Z)
    mob.loft_pair(rig, "ankle", "LegLower*", [ring(*along(ankle, foot, k), wide, deep) for k, wide, deep in
                                            ((-.1, 1.15, 1.2), (.08, 1.15, 1.25), (.2, .8, .85), (1.02, .8, .85))], shin)
    # Two toes: the great one with its nail, and the little outer one
    mob.box_pair(rig, "great toe", "Toes*", (2, 0, -4.2), (3.7, 1.5, 1.7), toe)
    mob.box_pair(rig, "small toe", "Toes*", (3.6, 0, -1.9), (4.8, 1.1, 1.2), toe)

    rig.loft("lower neck", "Neck", [ring(0, 22.5, -7.6, 2.6, 3.0), ring(0, 26.4, -10.2, 1.85, 2.1),
                                    ring(0, 31.6, -13.6, 1.45, 1.55)], neck)
    rig.loft("upper neck", "NeckUpper", [ring(0, 30.4, -13.2, 1.4, 1.5), ring(0, 35, -13.2, 1.2, 1.3),
                                         ring(0, 40, -12.4, 1.2, 1.3)], neck)
    rig.box("skull", "Head", (-1.9, 38.9, -15), (1.9, 42, -10.4), head)
    rig.box("beak", "Head", (-1.4, 38.9, -19.6), (1.4, 40.5, -14.6), beak)
    mob.box_pair(rig, "eye", "Head", (1.7, 39.9, -14.4), (2.3, 41.7, -12.4), eye)
    for x, z, high in ((-1.1, -12.4, .5), (.9, -12, .6), (-.4, -11.3, .9), (.6, -10.9, .5), (-1.2, -10.8, .6)):
        rig.box("crest", "Head", (x - .25, 41.8, z - .25), (x + .25, 42 + high, z + .25), crest)
    saddle(rig)
    return rig


def saddle(rig):
    """The shared saddle's leather, woven cloth and bronze, cut for a short back ahead of the wings."""
    rig.box("saddle_cloth", "saddle", (-4.75, 27.9, -5.4), (4.75, 28.6, 2.2), tack.weave(20.5))
    tack.seat_loft(rig, [(-4.6, 2.3, 28.4, 1.2, 31.2), (-3.2, 2.7, 28.4, 1.5, 30.1), (-1, 2.9, 28.4, 1.9, 29.8),
                         (1.0, 2.9, 28.4, 1.9, 30.2), (2.1, 2.5, 28.4, 1.7, 31.1)])
    rig.box("saddle_cantle", "saddle", (-2.4, 29.4, 1.3), (2.4, 32, 2.4), tack.leather(3), turn=(22.5, 0, 0), top=.72)
    rig.box("saddle_horn", "saddle", (-.9, 30.2, -5.2), (.9, 32.4, -4), tack.leather(3), turn=(-22.5, 0, 0), top=.8)
    rig.box("saddle_horn_cap", "saddle", (-1, 32.1, -6), (1, 32.9, -4.3), tack.bronze, turn=(-22.5, 0, 0), top=.7)
    for side in (1, -1):
        where = "right" if side > 0 else "left"
        tack.panel(rig, "saddle_blanket", side, [(4.75, 28.6, 4.3, 28.05, -5.4, 2.2), (5.95, 27.2, 5.55, 27.05, -5.4, 2.2),
                                                 (5.95, 20.5, 5.55, 20.5, -5.4, 2.2)], tack.weave(20.5))
        rig.box("saddle_fringe_" + where, "saddle", (side * 5.75 - .1, 19.3, -5.4), (side * 5.75 + .1, 20.5, 2.2), tack.fringe)
        tack.panel(rig, "saddle_flap", side, [(2.95, 29.3, 2.5, 28.7, -3.6, .8), (5.1, 28.8, 4.75, 28.5, -3.6, .8),
                                              (6.25, 27.3, 5.95, 27.2, -3.4, .6), (6.25, 23.5, 5.95, 23.5, -2.8, 0)],
                   tack.flap(23.5))
        tack.panel(rig, "saddle_strap", side, [(6.5, 27.2, 6.25, 27.2, -2, -.8), (6.5, 21.4, 6.2, 21.4, -2, -.8)],
                   tack.leather(2))
        for end, lean in ((-2.6, 22.5), (-.2, -22.5)):
            rig.box("saddle_stirrup_%s_%s" % (where, "front" if end < -1 else "back"), "saddle",
                    (side * 6.5 - .3, 18.7, end - .3), (side * 6.5 + .3, 21.7, end + .3), tack.bronze, turn=(lean, 0, 0))
        rig.box("saddle_tread_" + where, "saddle", (side * 6.6 - .75, 18.3, -3.5), (side * 6.6 + .75, 18.9, .7), tack.bronze)
        tack.panel(rig, "saddle_girth", side, [(5.8, 20.6, 5.5, 20.6, -4.6, -3.4), (5.8, 16.9, 5.5, 17, -4.6, -3.4),
                                               (4.8, 15.2, 4.5, 15.5, -4.6, -3.4)], tack.leather(2))
    rig.box("saddle_girth_belly", "saddle", (-4.8, 15.2, -4.6), (4.8, 15.5, -3.4), tack.leather(2))


# ==== the clips ======================================================================================

def leg_angles(forward, lift, bob=0.0, pitch=0.0, droop=0.0):
    """The three x angles that put a foot forward of its hip and lift over the ground, the hip bob over its rest height
    and the torso pitched: the ankle always points back."""
    down = HIP_Y + bob - TOE_Y - lift
    reach = min(math.hypot(down, forward), SHANK + FOOT - .05)
    line = math.atan2(forward, down)
    at_hip = math.acos((SHANK ** 2 + reach ** 2 - FOOT ** 2) / (2 * SHANK * reach))
    at_foot = math.acos((FOOT ** 2 + reach ** 2 - SHANK ** 2) / (2 * FOOT * reach))
    upper = math.degrees(line - at_hip) + SLANT
    under = math.degrees(line + at_foot) - SLANT
    return upper - pitch, under - upper, droop - under


def pose_leg(clip, side, time, angles):
    for bone, angle in zip(("Leg", "LegLower", "Toes"), angles):
        clip.rot(bone + side, (time, angle, 0, 0))


def stride(clip, reach, stance, lift, bobs, droop, pitch=0.0, steps=16):
    """Both feet round one loop: planted and drawn back at an even pace for the stance share of it, then folded up under
    the body and thrown forward. bobs: the hips' height over the loop, twice per step cycle."""
    bob = lambda p: bobs[0] + bobs[1] * math.cos(2 * math.tau * (p - stance / 2))
    clip.pos("Torso", *[(clip.length * i / steps, 0, bob(i / steps), 0) for i in range(steps + 1)])
    for side, shift in (("R", 0.0), ("L", 0.5)):
        for i in range(steps + 1):
            p = (i / steps + shift) % 1.0
            if p <= stance:
                forward, up, hang = reach * (1 - 2 * p / stance), 0.0, 0.0
            else:
                s = (p - stance) / (1 - stance)
                forward = -reach * math.cos(math.pi * s)
                up, hang = lift * math.sin(math.pi * s) ** 1.2, -droop * math.sin(math.pi * min(1, s * 1.35)) if s < .74 else 0.0
            pose_leg(clip, side, clip.length * i / steps, leg_angles(forward, up, bob(i / steps), pitch, hang))


def stand(clip, times, bob=0.0, pitch=0.0):
    """Both feet flat where they stand while the hips move: times gives (time, share of the bob and pitch)."""
    for side in "RL":
        for time, k in times:
            pose_leg(clip, side, time, leg_angles(0, 0, bob * k, pitch * k))


def clips():
    out = {}
    idle = out["idle"] = Clip(5.0, loop=True)
    idle.rot("Neck", (0, 0, 0, 0), (1.2, 3, 0, 0), (2.6, -2, 0, 0), (5.0, 0, 0, 0))
    idle.rot("NeckUpper", (0, 0, 0, 0), (1.2, -4, 6, 0), (2.6, 3, -5, 0), (5.0, 0, 0, 0))
    # A bird's head turns in jerks and holds
    idle.rot("Head", (0, 0, 0, 0), (0.9, 0, 0, 0), (1.05, 2, 38, 0), (2.1, 2, 38, 0), (2.25, -4, -30, 6), (3.5, -4, -30, 6),
             (3.65, 0, 0, 0), (5.0, 0, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        idle.rot("Arm" + side, (0, 0, 0, 0), (3.8, 0, 0, 0), (4.0, 0, 0, 16 * s), (4.15, 0, 0, 4 * s), (4.3, 0, 0, 13 * s), (4.6, 0, 0, 0),
                 (5.0, 0, 0, 0))
    idle.rot("Tail", (0, 0, 0, 0), (1.6, 0, 0, 0), (1.75, 6, 10, 0), (1.9, 0, -10, 0), (2.1, 0, 0, 0), (5.0, 0, 0, 0))

    # Under a rider the neck is carried low and forward, out of their view
    ridden = out["ridden"] = Clip(3.6, loop=True)
    ridden.rot("Neck", (0, -34, 0, 0), (1.8, -31, 0, 0), (3.6, -34, 0, 0))
    ridden.rot("NeckUpper", (0, -22, 0, 0), (1.8, -25, 0, 0), (3.6, -22, 0, 0))
    ridden.rot("Head", (0, 52, 0, 0), (1.0, 52, 0, 0), (1.15, 50, 18, 0), (2.0, 50, 18, 0), (2.15, 50, -16, 0), (3.0, 50, -16, 0),
               (3.15, 52, 0, 0), (3.6, 52, 0, 0))

    walk = out["walk"] = Clip(0.92, loop=True)
    stride(walk, reach=9.4, stance=0.58, lift=4.6, bobs=(-0.9, 0.45), droop=34)
    walk.rot("Torso", *swing(walk.length, [(0, 2, 2), (0, 0, 0), (0, -2, -2), (0, 0, 0)], lambda v: v))
    # The head is thrust ahead and held there while the body catches up, once for each step
    walk.rot("Neck", *swing(walk.length, [(-9, 0, 0), (3, 0, 0), (-9, 0, 0), (3, 0, 0)], lambda v: v))
    walk.rot("NeckUpper", *swing(walk.length, [(-3, 0, 0), (-9, 0, 0), (-3, 0, 0), (-9, 0, 0)], lambda v: v))
    walk.rot("Head", *swing(walk.length, [(12, 0, 0), (6, 0, 0), (12, 0, 0), (6, 0, 0)], lambda v: v))
    walk.rot("Tail", *swing(walk.length, [(0, 7, 0), (0, -7, 0)], lambda v: v))

    run = out["run"] = Clip(0.42, loop=True)
    pitch = -6
    stride(run, reach=11.0, stance=0.2, lift=8.5, bobs=(0.2, -1.4), droop=48, pitch=pitch)
    run.rot("Torso", *swing(run.length, [(pitch, 3, 2), (pitch, 0, 0), (pitch, -3, -2), (pitch, 0, 0)], lambda v: v))
    run.rot("Neck", *swing(run.length, [(-31, 0, 0), (-26, 0, 0)] * 2, lambda v: v))
    run.rot("NeckUpper", *swing(run.length, [(-12, 0, 0), (-17, 0, 0)] * 2, lambda v: v))
    run.rot("Head", *swing(run.length, [(47, 0, 0), (49, 0, 0)] * 2, lambda v: v))
    # The wings are held off the body for balance
    for side, s in (("R", 1), ("L", -1)):
        run.rot("Arm" + side, *swing(run.length, [(0, 14 * s, 30 * s), (0, 10 * s, 20 * s)] * 2, lambda v: v))
    run.rot("Tail", *swing(run.length, [(16, 0, 0), (8, 0, 0)] * 2, lambda v: v))

    # Bent down over spread knees, it pecks here and there and lifts its beak to swallow
    graze = out["graze"] = Clip(4.0)
    down, lean = -5.0, -18
    graze.pos("Torso", (0, 0, 0, 0), (0.6, 0, down, 0), (3.4, 0, down, 0), (4.0, 0, 0, 0))
    graze.rot("Torso", (0, 0, 0, 0), (0.6, lean, 0, 0), (3.4, lean, 0, 0), (4.0, 0, 0, 0))
    stand(graze, [(0, 0), (0.15, .16), (0.3, .5), (0.45, .84), (0.6, 1), (3.4, 1), (3.55, .84), (3.7, .5), (3.85, .16), (4.0, 0)], down, lean)
    pecks = [(0.6, -78, 0), (0.75, -88, 0), (1.0, -74, 0), (1.15, -88, 6), (1.45, -72, 12), (1.6, -88, 12), (1.85, -74, 4), (2.0, -88, -6),
             (2.3, -70, -12), (2.45, -88, -12), (2.75, -74, -4), (2.9, -88, 0), (3.2, -76, 0)]
    graze.rot("Neck", (0, 0, 0, 0), *[(t, x, y, 0) for t, x, y in pecks], (4.0, 0, 0, 0))
    graze.rot("NeckUpper", (0, 0, 0, 0), (0.6, -50, 0, 0), (3.2, -50, 0, 0), (4.0, 0, 0, 0))
    graze.rot("Head", (0, 0, 0, 0), (0.6, 82, 0, 0), (3.2, 82, 0, 0), (4.0, 0, 0, 0))
    graze.rot("Tail", (0, 0, 0, 0), (0.6, 14, 0, 0), (3.4, 14, 0, 0), (4.0, 0, 0, 0))

    # Up to its full height at once, and a look to each side
    alert = out["alert"] = Clip(1.4)
    alert.rot("Neck", (0, 0, 0, 0), (0.16, 27, 0, 0), (1.05, 27, 0, 0), (1.4, 0, 0, 0))
    alert.rot("NeckUpper", (0, 0, 0, 0), (0.16, -22, 0, 0), (1.05, -22, 0, 0), (1.4, 0, 0, 0))
    alert.rot("Head", (0, 0, 0, 0), (0.16, -5, 0, 0), (0.4, -5, 0, 0), (0.5, -5, 28, 0), (0.75, -5, 28, 0), (0.85, -5, -28, 0), (1.1, -5, -28, 0),
              (1.4, 0, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        alert.rot("Arm" + side, (0, 0, 0, 0), (0.16, 0, 6 * s, 14 * s), (1.0, 0, 4 * s, 9 * s), (1.4, 0, 0, 0))

    # Down on folded legs, the feet out in front of the ankles, the neck sunk and the head nodding
    sleep = out["sleep"] = Clip(4.6, loop=True)
    sleep.pos("Torso", (0, 0, -15.1, 0), (2.3, 0, -14.85, 0), (4.6, 0, -15.1, 0))
    for side in "RL":
        for bone, angle in (("Leg", -40.5), ("LegLower", 108), ("Toes", -67.5)):
            sleep.rot(bone + side, (0, angle, 0, 0), (4.6, angle, 0, 0))
    sleep.rot("Neck", (0, 30, 0, 0), (2.3, 32, 0, 0), (4.6, 30, 0, 0))
    sleep.rot("NeckUpper", (0, -62, 0, 0), (2.3, -57, 0, 0), (4.6, -62, 0, 0))
    sleep.rot("Head", (0, -8, 0, 0), (2.3, -4, 0, 0), (4.6, -8, 0, 0))

    hurt = out["hurt"] = Clip(0.4)
    hurt.rot("Neck", (0, 0, 0, 0), (0.09, 18, 0, 10), (0.4, 0, 0, 0))
    hurt.rot("Head", (0, 0, 0, 0), (0.09, 16, 0, -12), (0.4, 0, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        hurt.rot("Arm" + side, (0, 0, 0, 0), (0.09, 0, 12 * s, 46 * s), (0.22, 0, 6 * s, 18 * s), (0.4, 0, 0, 0))

    # The legs fold, it goes over on its side, and the long neck comes down last, all
    # within the 0.8 s a body lies there (RealmMob.DeathSeconds)
    death = out["death"] = Clip(0.8)
    death.pos("Torso", (0, 0, 0, 0), (0.18, 0, -5, 0), (0.5, 0, -16.2, 0), (0.57, 0, -15.4, 0), (0.64, 0, -16.2, 0), (0.8, 0, -16.2, 0))
    death.rot("Torso", (0, 0, 0, 0), (0.18, -6, 0, 12), (0.5, 0, 0, 88), (0.8, 0, 0, 88))
    death.rot("Neck", (0, 0, 0, 0), (0.18, 22, 0, 0), (0.5, -10, 0, 22), (0.64, -28, 0, -6), (0.8, -28, 0, -4))
    death.rot("NeckUpper", (0, 0, 0, 0), (0.18, 14, 0, 0), (0.5, -8, 0, 18), (0.64, -14, 0, -8), (0.8, -14, 0, -6))
    death.rot("Head", (0, 0, 0, 0), (0.18, -20, 0, 0), (0.64, 22, 0, -4), (0.8, 20, 0, -4))
    for side, s in (("R", 1), ("L", -1)):
        far = 16 if s > 0 else -4
        for bone, mid, end in (("Leg", -26, -12 + far), ("LegLower", 58, 34 - far), ("Toes", -20, -34)):
            death.rot(bone + side, (0, 0, 0, 0), (0.18, mid, 0, 0), (0.54, end, 0, 0), (0.8, end, 0, 0))
        death.rot("Arm" + side, (0, 0, 0, 0), (0.18, 0, 14 * s, 50 * s), (0.54, 0, 0, 10 * s), (0.8, 0, 0, 4 * s))

    spawn = out["spawn"] = Clip(0.5)
    spawn.pos("Torso", (0, 0, 2.5, 0), (0.3, 0, -0.8, 0), (0.5, 0, 0, 0))
    spawn.rot("Neck", (0, -16, 0, 0), (0.3, 6, 0, 0), (0.5, 0, 0, 0))
    return out


# ==== the egg ========================================================================================

def shell(t):
    """Sparse ocher pores on an ivory shell, clustered like the food icon."""
    a, b = grid(t)
    pit = hash2(a // 4, b // 4, 31) % 4 == 0 and (a % 4, b % 4) in ((1, 1), (2, 1), (1, 2), (3, 3))
    tone = 4 + (t.py > 3) - (t.py < -2) - (t.py < -4) + (t.ny > .5) - (t.ny < -.5)
    return pick(SHELL, tone - 2 * pit)


def egg():
    # The held-item transform undoes this turn when the egg stands on the ground.
    rig = kit.Rig("ostrich_egg", 128, mob.DENSITY)
    rig.bone("egg", (0, 0, 0))
    # Each tier is a wide middle strip with successively narrower strips at the front and back.
    for y, height, r in ((-7, 1, 3), (-6, 2, 4), (-4, 6, 5), (2, 2.5, 4), (4.5, 1.5, 3), (6, 1, 2)):
        core = min(3, r - 1)
        for i in range(core - r, r - core + 1):
            z = core + abs(i)
            z0, z1 = (-z, 1 - z) if i < 0 else (z - 1, z) if i else (-core, core)
            width = r - abs(i)
            rig.box("shell", "egg", (-width, y, z0), (width, y + height, z1), upright(shell),
                    turn=(0, 0, 45), about=(0, 0, 0))
    return rig


def upright(paint):
    """The painter seeing a part turned by 45 degrees as if it still stood upright."""
    def painted(t):
        p, n = kit.rotate((t.px, t.py, t.pz), (0, 0, -45)), kit.rotate((t.nx, t.ny, t.nz), (0, 0, -45))
        return paint(t._replace(px=p[0], py=p[1], pz=p[2], nx=n[0], ny=n[1], nz=n[2]))
    return painted


if __name__ == "__main__":
    mob.save(ostrich(), clips(),
             lids=dict(lo=(0.9, 39.9, -14.4), hi=(2.3, 41.7, -12.4), colors="2c2428 6d6162 8b7d7b a99a95"))
    egg().save(mob.ASSETS / "models" / "item" / "ostrich_egg.bbmodel", {})
