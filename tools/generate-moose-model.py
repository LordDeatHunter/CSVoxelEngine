"""Deterministic generator of the taiga's moose. Writes OpenGLTest/assets/models/entity/moose.bbmodel with its embedded skin
and clips.

The rig has the groups of the livestock (generate-livestock-models.py), whose shared clips it starts from: Torso > Head >
EarR, EarL, Torso > Tail > TailTip, and four legs of two segments. The neck, the dewlap and the antlers hang on the Head
group. Head > Lids are its closed eyes: every clip keeps them scaled away but the ones that shut or blink them. Torso > saddle
is drawn only while it wears one: it sits on the withers behind the hump, over the feet, where the rider is drawn, and its
seat is the entity file's mount.seat. Clips: idle, walk, run, sleep, ridden (it stands with its antlers under its rider's
view), hurt, death, spawn, root (it strips a low shrub), threat and gore (impact event).

Run from the repo root: python -I tools/generate-moose-model.py
"""
import importlib.util
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, hash2, grid, pick = mob.kit, mob.ramp, mob.hash2, mob.grid, mob.pick
Clip, swing = mob.Clip, mob.swing
herd = mob.load("generate-livestock-models")
sys.path.insert(0, str(HERE))  # the saddle's module imports its kit by name
tack = mob.load("generate-saddle-art")
LEGS, lower, lit = herd.LEGS, herd.lower, herd.lit

COAT = ramp("17120f 261b17 382820 4d382b 67503d 846a52 a38a6d")
STOCKING = ramp("463b36 5f5249 7a6b5e 958574 b0a18d")
NOSE = ramp("1c1417 35282a 544340 705b53 8a7468")
ANTLER = ramp("463024 654835 846449 a2835f bca078 d0b78f")
EYE = ramp("0e0b10 f1e9dc")

FORE, HIND, HIP, KNEE = -8.0, 9.5, 20.0, 9.8
HIDDEN = 0.001


# ==== the skin =======================================================================================

def coat(t):
    """Coarse hair in long hanging locks, sun-bleached on the hump and near black along the belly."""
    a, b = grid(t)
    column = a // 4
    row, v = divmod(b + hash2(column, 1, 5) % 6, 8)
    tuft = hash2(column, row, 9)
    shade = 2 + (t.py > 21) + (t.py > 29)
    if t.ny > .6:
        return pick(COAT, shade + 1 + (tuft % 5 == 0))
    ragged = v >= 6 + (a % 4 in (0, 3))
    return pick(COAT, shade + lit(t) - ragged + (tuft % 5 == 0 and v < 4) - (tuft % 7 == 0))


def mane(t):
    a, b = grid(t)
    lock = hash2(a // 2, b // 7, 14) % 3
    return pick(COAT, 1 + lock + (t.ny > .6))


def leg(t):
    """The coat ends in a ragged cuff; under it the leg is pale gray."""
    a, b = grid(t)
    cuff = 13.5 + hash2(a // 2, 0, 3) % 4 * .75
    if t.py > cuff:
        return coat(t)
    streak = hash2(a // 2, b // 6, 8) % 5
    return pick(STOCKING, 3 + lit(t) - (t.py > cuff - 1) - (t.py < 4) + (streak == 0) - (streak == 1))


def face(t):
    a, b = grid(t)
    lock = hash2(a // 3, b // 4, 21) % 5
    return pick(COAT, 3 + lit(t) + (t.pz < -27) + (lock == 0) - (lock == 1))


def nose(t):
    x = abs(t.px)
    if abs(t.nx) > .5 and 26 < t.py < 27.5 and -34 < t.pz < -32.5 or t.nz < -.5 and 1.5 < x < 2.6 and 26 < t.py < 27.5:
        return NOSE[0]
    if 24 < t.py < 24.5 and t.pz < -30.5:
        return NOSE[0]
    a, b = grid(t)
    return pick(NOSE, 2 + lit(t) + (t.py > 27.5) - (t.py < 24) + (hash2(a // 3, b // 3, 2) % 6 == 0))


def eye(t):
    return EYE[1 if t.py > 32 and t.pz < -22.4 else 0]


def lid(t):
    """Pale hide, the lashes a dark line along its lower edge."""
    return COAT[0 if t.py < 31.5 else 4 if t.py > 32.5 else 3]


def ear(t):
    inner = t.nz < -.5 and 4.5 < abs(t.px) < 8 and 0 < t.y < t.h - 1
    return STOCKING[1] if inner else coat(t)


def antler(t):
    """Grain runs outward from the beam; the rim and the points are rubbed pale."""
    x, z = abs(t.px), t.pz
    vein = hash2(int(z * 2) // 2, 0, 6) % 3
    tone = 1 + vein + (x > 10) + (x > 16) - (t.ny < -.3) + (t.ny > .3)
    return pick(ANTLER, tone)


# ==== the rig ========================================================================================

def moose():
    rig = kit.Rig("moose", 256, mob.DENSITY)
    herd.bones(rig, torso=(0, 25, 0), head=(0, 27.5, -10.5), ear=(3.2, 33.5, -18.5), x=3.6, fore=FORE, hind=HIND, hip=HIP, knee=KNEE,
               tail=(0, 28, 14.5), tip=(0, 25.5, 15.5))
    rig.bone("Lids", (0, 32, -22), "Head")
    rig.bone("saddle", (0, 32, 0), "Torso")

    rig.box("barrel", "Torso", (-5.5, 18, -4), (5.5, 30, 12), coat)
    rig.box("chest", "Torso", (-6, 16.5, -12), (6, 32, -2), coat)
    rig.box("hump", "Torso", (-4.5, 31, -11), (4.5, 35.5, -3), coat)
    rig.box("withers", "Torso", (-3.5, 29, -4), (3.5, 33, 3), coat)
    rig.box("rump", "Torso", (-5, 19.5, 11), (5, 28.5, 15), coat)
    for limb, z, wide in (("Arm", FORE, 0), ("Leg", HIND, .6)):
        shin = limb + "Lower*"
        mob.box_pair(rig, "haunch", limb + "*", (1.4, 15, z - 3 - wide), (6.6, 24, z + 3 + wide), leg)
        mob.box_pair(rig, "thigh", limb + "*", (1.9, 9, z - 2), (5.4, 16, z + 2), leg)
        mob.box_pair(rig, "knee", shin, (1.9, 7.9, z - 1.85), (5.3, 10.6, z + 1.75), leg)
        mob.box_pair(rig, "shin", shin, (2.2, 1.8, z - 1.4), (5, 8.4, z + 1.4), leg)
        mob.box_pair(rig, "hoof", shin, (1.8, 0, z - 2.5), (5.4, 2.2, z + 1.7), herd.cloven_hoof(3.6))

    rig.box("neck", "Head", (-3.75, 22.5, -20), (3.75, 32.5, -8), coat)
    rig.box("mane", "Head", (-1.75, 31.5, -18), (1.75, 34.75, -8), mane)
    rig.box("skull", "Head", (-3.5, 27.5, -25), (3.5, 35, -17), face)
    rig.box("bridge", "Head", (-2.75, 26.5, -33), (2.75, 32.5, -24), face, turn=(-22.5, 0, 0), about=(0, 32, -24))
    rig.box("muzzle", "Head", (-3.25, 23.5, -35.5), (3.25, 29, -29), nose)
    rig.box("lip", "Head", (-2.5, 22.25, -34.5), (2.5, 24, -30), nose)
    rig.box("jaw", "Head", (-2.25, 25, -30), (2.25, 28.5, -20), face)
    rig.box("dewlap", "Head", (-1.25, 18.5, -22.5), (1.25, 25.5, -18.5), mane)
    rig.box("bell", "Head", (-.75, 15.5, -21.75), (.75, 19, -19.25), mane)
    mob.box_pair(rig, "eye", "Head", (3, 31, -23), (3.85, 33, -21), eye)
    mob.box_pair(rig, "lid", "Lids", (2.9, 30.8, -23.2), (4.05, 33.2, -20.8), lid)
    mob.box_pair(rig, "ear", "Ear*", (3, 32.5, -19.25), (9, 35, -17.75), ear, turn=(0, 0, 22.5), about=(3.2, 33.5, -18.5))

    # A short beam, the broad palm rising outward from it with its points along the rim, and the small brow palm ahead
    mob.box_pair(rig, "beam", "Head", (1.5, 34, -21.5), (9.5, 36, -19.5), antler, turn=(0, 0, 22.5), about=(2, 35, -20.5))
    mob.box_pair(rig, "palm", "Head", (8, 36.75, -23), (19.5, 38.25, -11.5), antler, turn=(0, 0, 45), about=(8.5, 37.5, -17))
    mob.box_pair(rig, "palm rim", "Head", (19, 36.9, -21.5), (21.5, 38.1, -13.5), antler, turn=(0, 0, 45), about=(8.5, 37.5, -17))
    # The points fan out along the rim, the longest in the middle, and one hooks back from the heel of the palm
    for x, y, z, long, fan in ((16.2, 45.2, -21.8, 4.5, 22.5), (17.4, 46.4, -19.2, 5.5, 22.5), (17.6, 46.6, -16.2, 4.75, 0),
                               (16.2, 45.2, -12.8, 4, -22.5), (12.6, 41.6, -12.6, 3.5, -45)):
        mob.box_pair(rig, "point", "Head", (x - .75, y - .6, z - .8), (x + long, y + .6, z + .8), antler,
                     turn=(0, fan, 45 if fan == -45 else 67.5), about=(x, y, z))
    mob.box_pair(rig, "brow palm", "Head", (7.5, 36.5, -28), (12.5, 37.9, -21.5), antler, turn=(0, 0, 22.5), about=(8, 37, -22))
    for x in (8.4, 11.6):
        mob.box_pair(rig, "brow point", "Head", (x - .7, 37 + (x - 8) * .4, -32), (x + .7, 38.4 + (x - 8) * .4, -27.5), antler,
                     turn=(22.5, 0, 0), about=(x, 37.5, -27.5))

    rig.box("tail", "Tail", (-1.1, 24.75, 14.5), (1.1, 28.5, 16.2), coat)
    rig.box("tail tip", "TailTip", (-.8, 23.25, 14.8), (.8, 25.5, 16), mane)
    saddle(rig)
    return rig


def saddle(rig):
    """The shared saddle's leather, woven cloth and bronze on the withers: the hump is its pommel, with a grip on top, and a
    rolled blanket behind fills the step down to the back."""
    rig.box("saddle_cloth", "saddle", (-4, 32.8, -2.8), (4, 33.5, 3.5), tack.weave(21.5))
    tack.seat_loft(rig, [(-2.7, 2.6, 33.4, 1.4, 35.9), (-1.3, 3, 33.4, 1.7, 34.8), (.4, 3.2, 33.4, 2.1, 34.5),
                         (2, 3.1, 33.4, 2.1, 34.9), (3.2, 2.7, 33.4, 1.8, 35.7)])
    rig.box("saddle_cantle", "saddle", (-2.5, 34, 2.5), (2.5, 36.7, 3.6), tack.leather(3), turn=(22.5, 0, 0), top=.72)
    rig.loft("saddle_roll", "saddle", [[[x, 32.2 + dy, 5.1 + dz] for dy, dz in
                                        ((-1.8, -.75), (-.75, -1.8), (.75, -1.8), (1.8, -.75), (1.8, .75), (.75, 1.8), (-.75, 1.8), (-1.8, .75))]
                                       for x in (-5.4, 5.4)], roll)
    for x in (-3, 3):
        rig.box("saddle_roll_strap_%s" % ("right" if x > 0 else "left"), "saddle", (x - .5, 30.2, 3.1), (x + .5, 34.2, 7.1), tack.leather(2))
    rig.box("saddle_yoke", "saddle", (-1.7, 35.3, -6.2), (1.7, 35.9, -2.6), tack.leather(2))
    mob.box_pair(rig, "saddle_grip_post", "saddle", (.9, 35.7, -5.5), (1.5, 37.6, -4.8), tack.bronze)
    rig.box("saddle_grip", "saddle", (-1.8, 37.2, -5.7), (1.8, 38, -4.6), tack.leather(3))
    for side in (1, -1):
        where = "right" if side > 0 else "left"
        tack.panel(rig, "saddle_blanket", side, [(4, 33.5, 3.6, 32.9, -2.8, 3.5), (6.85, 31.7, 6.45, 31.5, -2.8, 3.5),
                                                 (6.85, 21.5, 6.45, 21.5, -2.8, 3.5)], tack.weave(21.5))
        rig.box("saddle_fringe_" + where, "saddle", (side * 6.65 - .1, 20.3, -2.8), (side * 6.65 + .1, 21.5, 3.5), tack.fringe)
        tack.panel(rig, "saddle_flap", side, [(3.2, 34.3, 2.8, 33.7, -2, 2.4), (5.4, 33.1, 5, 32.7, -2, 2.4),
                                              (7.15, 31.7, 6.8, 31.6, -1.8, 2.2), (7.15, 28, 6.8, 28, -1.2, 1.6)], tack.flap(28))
        tack.panel(rig, "saddle_strap", side, [(7.4, 31.4, 7.1, 31.4, -.4, .8), (7.4, 26, 7.1, 26, -.4, .8)], tack.leather(2))
        for end, lean in ((-1, 22.5), (1.4, -22.5)):
            rig.box("saddle_stirrup_%s_%s" % (where, "front" if end < 0 else "back"), "saddle",
                    (side * 7.4 - .3, 23.4, end - .3), (side * 7.4 + .3, 26.4, end + .3), tack.bronze, turn=(lean, 0, 0))
        rig.box("saddle_tread_" + where, "saddle", (side * 7.5 - .75, 23, -1.9), (side * 7.5 + .75, 23.6, 2.3), tack.bronze)
        tack.panel(rig, "saddle_girth", side, [(6.6, 21.7, 6.25, 21.7, -.6, .6), (5.85, 19.2, 5.5, 19.2, -.6, .6),
                                               (5.85, 17.65, 5.5, 18, -.6, .6)], tack.leather(2))
        rig.box("saddle_breast_" + where, "saddle", (min(side * 5.9, side * 6.3), 24.6, -12.3), (max(side * 5.9, side * 6.3), 26, -2.7),
                tack.leather(2))
    rig.box("saddle_girth_belly", "saddle", (-5.85, 17.65, -.6), (5.85, 18, .6), tack.leather(2))
    rig.box("saddle_breast", "saddle", (-6.3, 24.6, -12.35), (6.3, 26, -11.95), tack.leather(2))


def roll(t):
    """The rolled blanket: its woven stripes run round it, its ends show the turns."""
    if abs(t.nx) > .7:
        turn = int(max(abs(t.py - 32.2), abs(t.pz - 5.1)) * 2)
        return tack.CLOTH[1 if turn % 2 else 3]
    stripe = int(abs(t.px) * 2)
    if stripe in (3, 8):
        return tack.TRIM[1]
    return tack.pick(tack.CLOTH, 2 + (t.ny > .4) - (t.ny < -.4) - (stripe in (2, 4, 7, 9)))


# ==== the clips ======================================================================================

# When the eyes blink in the clips long enough for it
BLINKS = {"idle": (1.4, 4.2), "ridden": (1.2, 3.1), "root": (2.7,)}


def lids(clip, *blinks, shut=False):
    rest = 1 if shut else HIDDEN
    keys = [(0, rest)]
    for at in blinks:
        keys += [(at, HIDDEN), (at + .04, 1), (at + .14, 1), (at + .18, HIDDEN)]
    clip.scale("Lids", *((time, k, k, k) for time, k in keys + [(clip.length, rest)]))


def clips():
    out = herd.shared_clips(legs_folded=13.6, weight=1.35)
    out["idle"] = herd.shared_clips(legs_folded=0, weight=1)["idle"]
    # It carries its rack level: a long, slow nod in the walk, low and steady in the charge
    run = out["run"]
    run.rot("Head", *swing(run.length, [(-30, 0, 0), (-25, 0, 0), (-21, 0, 0), (-25, 0, 0)], lambda v: v))
    sleep = out["sleep"]
    sleep.rot("Head", (0, -9, 14, 0), (2.3, -6, 14, 0), (4.6, -9, 14, 0))

    # Under a rider it stands with its rack forward and down, clear of their view, looking about from there
    ridden = out["ridden"] = Clip(4.4, loop=True)
    ridden.pos("Torso", (0, 0, 0, 0), (2.2, 0, -.25, 0), (4.4, 0, 0, 0))
    ridden.rot("Head", (0, -34, 0, 0), (1.0, -35, 7, 0), (2.0, -35, 7, 0), (2.8, -33, -6, 0), (3.7, -33, -6, 0), (4.4, -34, 0, 0))
    for side, s, at in (("R", 1, 1.5), ("L", -1, 3.2)):
        ridden.rot("Ear" + side, (0, 0, 0, 0), (at, 0, 0, 0), (at + .1, 0, 0, 24 * s), (at + .25, 0, 0, -8 * s), (at + .4, 0, 0, 0),
                   (4.4, 0, 0, 0))
    ridden.rot("Tail", (0, 4, 0, 0), (2.4, 4, 0, 0), (2.65, 12, 0, 22), (3.0, 8, 0, -22), (3.4, 4, 0, 0), (4.4, 4, 0, 0))

    # The rack keeps the fallen head off the ground, tipped up on one palm
    death = out["death"]
    del death.tracks["Head"], death.tracks["Torso"]
    death.pos("Torso", (0, 0, 0, 0), (0.3, 0, -4, 0), (0.75, 0, -18.6, 0), (0.85, 0, -17.6, 0), (0.95, 0, -18.6, 0), (1.2, 0, -18.6, 0))
    death.rot("Torso", (0, 0, 0, 0), (0.3, -8, 0, 10), (0.75, 0, 0, 88), (1.2, 0, 0, 88))
    death.rot("Head", (0, 0, 0, 0), (0.3, 18, 0, 0), (0.8, -6, 0, -52), (0.95, -2, 0, -46), (1.2, -4, 0, -50))

    # Too tall to graze: with the forelegs spread it reaches down to a shrub and strips it, tug by tug
    root = out["root"] = Clip(5.0)
    root.rot("Torso", (0, 0, 0, 0), (0.8, -9, 0, 0), (4.2, -9, 0, 0), (5.0, 0, 0, 0))
    root.pos("Torso", (0, 0, 0, 0), (0.8, 0, -2.0, 0), (4.2, 0, -2.0, 0), (5.0, 0, 0, 0))
    root.rot("Head", (0, 0, 0, 0), (0.8, -46, 8, 0), (1.15, -50, 10, 4), (1.4, -40, 4, -6), (1.9, -48, -8, 0), (2.25, -51, -10, -4),
             (2.5, -40, -4, 6), (3.0, -47, 0, 0), (3.35, -51, 2, 4), (3.6, -41, 0, -5), (4.1, -42, 0, 0), (5.0, 0, 0, 0))
    for limb in LEGS:
        fore, s = limb[0] == "A", 1 if limb[-1] == "R" else -1
        bend = (15, 0, 7 * s) if fore else (9, 0, 0)
        root.rot(limb, (0, 0, 0, 0), (0.8, *bend), (4.2, *bend), (5.0, 0, 0, 0))
        if fore:
            root.rot(lower(limb), (0, 0, 0, 0), (0.8, -12, 0, 0), (4.2, -12, 0, 0), (5.0, 0, 0, 0))

    # The warning: the rack comes down and swings, ears flat, while a forefoot tears at the ground
    threat = out["threat"] = Clip(1.6)
    threat.rot("Head", (0, 0, 0, 0), (0.3, -34, 0, 0), (0.65, -37, 12, 8), (1.0, -37, -12, -8), (1.3, -34, 6, 4), (1.6, -26, 0, 0))
    threat.rot("Torso", (0, 0, 0, 0), (0.3, -5, 0, 0), (1.3, -5, 0, 0), (1.6, 0, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        threat.rot("Ear" + side, (0, 0, 0, 0), (0.2, 0, 34 * s, -14 * s), (1.4, 0, 34 * s, -14 * s), (1.6, 0, 0, 0))
    threat.rot("ArmR", (0, 0, 0, 0), (0.3, 32, 0, 0), (0.52, -22, 0, 0), (0.76, 32, 0, 0), (0.98, -22, 0, 0), (1.2, 22, 0, 0), (1.6, 0, 0, 0))
    threat.rot("ArmLowerR", (0, 0, 0, 0), (0.3, -58, 0, 0), (0.52, -6, 0, 0), (0.76, -58, 0, 0), (0.98, -6, 0, 0), (1.2, -36, 0, 0),
               (1.6, 0, 0, 0))

    # Down, then up through whoever is there with the hump behind it
    gore = out["gore"] = Clip(0.85)
    gore.rot("Head", (0, -24, 0, 0), (0.22, -46, 0, 0), (0.36, 14, 0, 8), (0.52, 18, 0, 10), (0.85, 0, 0, 0))
    gore.rot("Torso", (0, 0, 0, 0), (0.22, -8, 0, 0), (0.36, 7, 0, 0), (0.52, 5, 0, 0), (0.85, 0, 0, 0))
    gore.pos("Torso", (0, 0, 0, 0), (0.22, 0, -1.2, 1.6), (0.36, 0, 0.4, -3.2), (0.85, 0, 0, 0))
    for limb in LEGS:
        back, push = (13, -10) if limb[0] == "A" else (9, -14)
        gore.rot(limb, (0, 0, 0, 0), (0.22, back, 0, 0), (0.36, push, 0, 0), (0.85, 0, 0, 0))
    gore.event(0.36, "impact")
    for name, clip in out.items():
        lids(clip, *BLINKS.get(name, ()), shut=name in ("sleep", "death"))
    return out


if __name__ == "__main__":
    mob.save(moose(), clips())
