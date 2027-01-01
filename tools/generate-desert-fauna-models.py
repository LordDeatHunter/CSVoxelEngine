"""Deterministic generator of the desert's vulture and giant scarab. Writes:

    Voxelite/assets/models/entity/vulture.bbmodel           the model with its embedded skin and clips
    Voxelite/assets/models/entity/giant_scarab.bbmodel      the same for the scarab

Vulture: the flyer's contract (Torso > Neck > Head > Jaw, Torso > ArmR > WingMidR > WingTipR and the left twins,
Torso > Tail, and the top-level LegR > FootR, LegL > FootL). It is modeled in flight: the body level, the wings
spread 48 px tip to tip with five separate feather fingers each, the legs hanging; the ground clips stand the torso
up, hunch the neck and fold the wings into a cloak. It faces -Z. Clips: idle, hop, feed (tear twice), peck (impact),
sleep, soar, glide_turn, fly, flap (beat), dive, rake (impact), takeoff, land, hurt, death.

Giant scarab: Torso > Head > JawR, JawL, and Torso > LegFR > ShinFR and the five other legs (F, M, B on R and L). It
is 26 px long from the shovel's teeth to the wing cases' end, 12 px to the top of the shell and 15 to the horn tip.
Clips: idle, walk, run (the charge), windup (release), snap (impact), daze, burrow (gone), spawn, hurt, death.

Run from the repo root: python -I tools/generate-desert-fauna-models.py
"""
import importlib.util
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, hash2, grid, pick = mob.kit, mob.ramp, mob.hash2, mob.grid, mob.pick
Clip, swing, frame = mob.Clip, mob.swing, mob.frame

# ==== the vulture ====================================================================================

FEATHER = ramp("17100d 2a1c15 3f2b1d 57402a 735839 94774e")
RUFF = ramp("6f6654 9a917b c4bca4 e6e0cc")
SKIN = ramp("5e2230 8f3a48 bd5a62 dc8683 f0b3a6")
HORN = ramp("1c1714 453a2e 7d6d52 b5a37c ddd0a8")
IRIS = ramp("0e0b0c e0b040")


def plumage(seed=0, lift=0):
    """Body feathers: staggered scallops, a lit tip at the bottom of each with a dark notch between two."""
    def paint(t):
        a, b = grid(t)
        if t.ny < -0.7:
            return pick(FEATHER, 1 + lift)
        row = b // 4
        col = a + (row % 2) * 3
        tone = 2
        if b % 4 == 3:
            tone = 1 if col % 6 in (0, 5) else 3
        elif b % 4 == 0 and col % 6 in (0, 5):
            tone = 1
        if t.ny > 0.7:
            tone += 1
        return pick(FEATHER, tone + lift)
    return paint


def wing(lead, chord):
    """A wing panel seen from above and below: small coverts behind the leading edge, then the long flight
    feathers with a dark gap between each. Below, the coverts are the pale bar a circling vulture shows."""
    def paint(t):
        u = math.floor(t.px * 2)
        v = math.floor((t.pz - lead) * 2)
        if abs(t.ny) < 0.7:
            return FEATHER[1]
        top = t.ny > 0
        if v < 2:
            return FEATHER[4 if top else 3]
        if v < chord * 0.8:
            row = (v - 2) // 3
            col = (u + row * 2) % 4
            notch = (v - 2) % 3 == 2 and col in (0, 3)
            if top:
                return FEATHER[1 if notch else 3 if (v - 2) % 3 == 1 else 2]
            return FEATHER[3 if notch else 5 if (v - 2) % 3 == 1 else 4]
        if u % 3 == 0:
            return FEATHER[0]
        if v >= chord * 2 - 3:
            return FEATHER[1]
        return FEATHER[2 if top else 1]
    return paint


def quill(base, along, length):
    """One long feather: a lit shaft down the middle, darker toward its tip."""
    along = kit.unit(along)

    def paint(t):
        rel = kit.sub([t.px, t.py, t.pz], base)
        s = kit.dot(rel, along)
        off = kit.sub(rel, [s * c for c in along])
        across = math.sqrt(off[0] ** 2 + off[2] ** 2)
        if abs(t.ny) < 0.7:
            return FEATHER[0]
        tone = 2 if s < length * 0.35 else 1 if s < length * 0.8 else 0
        if across < 0.26 and s < length * 0.8:
            tone += 1
        return FEATHER[tone if t.ny > 0 else max(0, tone - 1)]
    return paint


def ruff(t):
    """The pale collar: ragged tufts hanging over the dark chest."""
    a, b = grid(t)
    if t.ny > 0.7:
        return RUFF[3]
    if t.ny < -0.7:
        return RUFF[0]
    tuft = (b + hash2(a // 2, 7) % 3) % 4
    return RUFF[1 if tuft == 3 else 3 if tuft == 0 else 2]


def bare(seed=0):
    """Bare wrinkled skin: lit along the top, creased across."""
    def paint(t):
        a, b = grid(t)
        if t.ny > 0.7:
            return SKIN[4 if abs(t.px) < 0.5 else 3]
        if t.ny < -0.7:
            return SKIN[1]
        if b % 3 == 0 and hash2(a // 2, b, seed) % 3:
            return SKIN[1]
        return SKIN[2]
    return paint


def beak(t):
    """Pale horn with a dark hooked tip."""
    if t.pz < -15.8 or t.py < 8.8:
        return HORN[0 if t.ny < 0.5 else 1]
    if t.ny > 0.7:
        return HORN[4]
    return HORN[2 if t.ny < -0.5 else 3]


def shank(t):
    """A scaly leg: a dark band every few texels, dark claws at the toe tips."""
    a, b = grid(t)
    if t.py < 0.75 and t.pz < -0.4:
        return HORN[0]
    if t.ny > 0.7:
        return HORN[3]
    return HORN[1 if b % 3 == 0 else 2]


def eye(t):
    return IRIS[1 if abs(t.nx) > 0.5 and t.x == 0 and t.y == 0 else 0]


def vulture():
    rig = kit.Rig("vulture", 256, mob.DENSITY)
    rig.bone("Torso", (0, 7.5, 2.5))
    rig.bone("Neck", (0, 8.6, -6.5), "Torso")
    rig.bone("Head", (0, 9.0, -10.4), "Neck")
    rig.bone("Jaw", (0, 8.9, -13.5), "Head")
    rig.bone("Tail", (0, 8.2, 7.5), "Torso")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Arm" + side, (3.0 * s, 9.8, -1.3), "Torso")
        rig.bone("WingMid" + side, (9.0 * s, 9.8, -1.3), "Arm" + side)
        rig.bone("WingTip" + side, (15.0 * s, 9.8, -1.3), "WingMid" + side)
        rig.bone("Leg" + side, (2.1 * s, 6.4, 2.6))
        rig.bone("Foot" + side, (2.1 * s, 0.8, 2.45), "Leg" + side)

    def ring(z, y, hx, hy):
        return frame((0, y, z), (0, 0, 1), (1, 0, 0), hx, hy)

    # A deep-chested body tapering to the rump, and the pale collar round the root of the neck
    rig.loft("body", "Torso", [ring(-6.5, 8.3, 1.9, 1.8), ring(-3.5, 8.1, 3.3, 2.9), ring(1.5, 7.8, 3.5, 3.0),
                               ring(5.5, 7.9, 2.5, 2.1), ring(8.0, 8.1, 1.3, 1.1)], plumage(1))
    rig.loft("ruff", "Torso", [ring(-8.0, 8.7, 1.5, 1.4), ring(-6.7, 8.4, 3.0, 2.7), ring(-5.2, 8.3, 2.7, 2.4)], ruff)
    # A hump of raised feathers over the shoulders, which makes the standing bird hunched
    rig.loft("mantle", "Torso", [ring(-4.6, 10.6, 2.6, 0.9), ring(-1.8, 11.2, 2.9, 1.1), ring(1.6, 10.6, 2.2, 0.7)],
             plumage(2, lift=1))

    rig.loft("neck", "Neck", [ring(-6.6, 8.6, 1.35, 1.3), ring(-10.7, 9.0, 1.15, 1.1)], bare(3))
    rig.box("skull", "Head", (-1.6, 7.9, -13.6), (1.6, 10.7, -10.0), bare(4), top=0.8)
    rig.box("beak", "Head", (-0.85, 8.9, -16.2), (0.85, 10.2, -13.4), beak, top=0.7)
    rig.box("hook", "Head", (-0.55, 7.9, -16.5), (0.55, 9.1, -15.5), beak, bottom=0.5)
    mob.box_pair(rig, "eye", "Head", (1.45, 9.4, -12.7), (1.67, 10.2, -11.9), eye)
    rig.box("jaw", "Jaw", (-0.6, 8.3, -15.4), (0.6, 8.9, -13.4), beak)

    # Each wing in three panels, the trailing edge broken by loose feathers, and five separate fingers at the tip
    def panel(x0, x1, lead0, lead1, trail0, trail1, y=9.8):
        return [(x0, y, lead0), (x1, y, lead1), (x1, y, trail1), (x0, y, trail0)]

    mob.plate_pair(rig, "wing_inner", "Arm*", panel(2.6, 9, -5.6, -5.9, 2.4, 3.2), 0.25, wing(-5.9, 9), axis=1)
    mob.plate_pair(rig, "wing_mid", "WingMid*", panel(9, 15, -5.9, -5.2, 3.2, 3.6), 0.25, wing(-5.9, 9.4), axis=1)
    mob.plate_pair(rig, "wing_hand", "WingTip*", panel(15, 17.2, -5.2, -4.3, 3.6, 1.6), 0.25, wing(-5.2, 8), axis=1)
    for n, (bone, x, z, reach) in enumerate((("Arm*", 4.4, 2.2, 2.4), ("Arm*", 7.2, 2.9, 1.5),
                                             ("WingMid*", 10.4, 3.1, 2.6), ("WingMid*", 13.4, 3.4, 1.7))):
        tab = [(x - 0.8, 9.8, z), (x + 0.8, 9.8, z), (x + 0.45, 9.8, z + reach), (x - 0.45, 9.8, z + reach)]
        mob.plate_pair(rig, "secondary%d" % n, bone, tab, 0.2, quill((x, 9.8, z), (0, 0, 1), reach), axis=1)
    for n, (z, turn, length) in enumerate(((-4.0, -20, 6.6), (-2.5, -7, 7.4), (-1.0, 5, 7.6), (0.5, 18, 7.0),
                                           (1.8, 33, 5.8))):
        along = (math.cos(math.radians(turn)), 0, math.sin(math.radians(turn)))
        across = (-along[2], 0, along[0])
        base = (16.4, 9.8, z)
        tip = [base[i] + along[i] * length for i in range(3)]
        finger = [[base[i] - across[i] * 0.7 for i in range(3)], [tip[i] - across[i] * 0.35 for i in range(3)],
                  [tip[i] + across[i] * 0.35 for i in range(3)], [base[i] + across[i] * 0.7 for i in range(3)]]
        mob.plate_pair(rig, "finger%d" % n, "WingTip*", finger, 0.2, quill(base, along, length), axis=1)

    # A short fanned tail of three broad feathers
    rig.plate("tail_mid", "Tail", [(-1.2, 8.2, 7.0), (1.2, 8.2, 7.0), (1.4, 8.2, 13.2), (-1.4, 8.2, 13.2)], 0.22,
              quill((0, 8.2, 7.0), (0, 0, 1), 6.2), axis=1)
    mob.plate_pair(rig, "tail_side", "Tail", [(0.8, 8.05, 7.2), (2.3, 8.05, 7.2), (3.9, 8.05, 12.2), (1.9, 8.05, 12.9)],
                   0.22, quill((1.5, 8.05, 7.2), (0.22, 0, 1), 5.6), axis=1)

    # Feathered thighs over bare scaly legs, three toes forward and one back
    mob.box_pair(rig, "thigh", "Leg*", (1.0, 4.4, 1.0), (3.3, 7.6, 4.2), plumage(5), bottom=0.55)
    mob.box_pair(rig, "shank", "Leg*", (1.65, 0.7, 2.0), (2.55, 4.8, 2.9), shank)
    mob.box_pair(rig, "toe_mid", "Foot*", (1.75, 0, -1.0), (2.45, 0.7, 2.5), shank)
    mob.box_pair(rig, "toe_out", "Foot*", (1.75, 0, -0.6), (2.45, 0.7, 2.5), shank, turn=(0, -28, 0),
                 about=(2.1, 0.35, 2.5))
    mob.box_pair(rig, "toe_in", "Foot*", (1.75, 0, -0.6), (2.45, 0.7, 2.5), shank, turn=(0, 28, 0),
                 about=(2.1, 0.35, 2.5))
    mob.box_pair(rig, "toe_back", "Foot*", (1.75, 0, 2.4), (2.45, 0.7, 3.9), shank)
    return rig


# The standing bird: the torso reared up, the neck hunched forward and down, the tail lifted off the ground
STAND, HUNCH, PEER, TAIL_UP = (40, 0, 0), (-55, 0, 0), (-5, 0, 0), (-25, 0, 0)
TUCK, CURL = (-75, 0, 0), (40, 0, 0)


def wings(clip, time, fold=0.0, up=(0, 0, 0), left=None):
    """Keys both wings: fold 0 is spread and 1 folded into the cloak (swept back, rolled leading edge down, the
    outer panels doubled back over the inner); up raises the three panels of the right wing, left the left's."""
    left = up if left is None else left
    for side, s, lift in (("R", 1, up), ("L", -1, left)):
        clip.rot("Arm" + side, (time, 0, -80 * fold * s, (lift[0] - 45 * fold) * s))
        clip.rot("WingMid" + side, (time, 0, 165 * fold * s, lift[1] * s))
        clip.rot("WingTip" + side, (time, 0, -165 * fold * s, lift[2] * s))
        clip.pos("WingMid" + side, (time, 0, 0.6 * fold, 0))
        clip.pos("WingTip" + side, (time, 0, 0.6 * fold, 0))


def legs(clip, time, hip=(0, 0, 0), foot=(0, 0, 0), lift=0.0):
    for side in "RL":
        clip.rot("Leg" + side, (time, *hip))
        clip.rot("Foot" + side, (time, *foot))
        clip.pos("Leg" + side, (time, 0, lift, 0))


def standing(clip, time, torso=STAND, neck=HUNCH, head=PEER, fold=1.0, up=(0, 0, 0), lift=0.0, jaw=0, hip=0):
    clip.rot("Torso", (time, *torso))
    clip.pos("Torso", (time, 0, lift, 0))
    clip.rot("Neck", (time, *neck))
    clip.rot("Head", (time, *head))
    clip.rot("Jaw", (time, jaw, 0, 0))
    clip.rot("Tail", (time, *TAIL_UP))
    wings(clip, time, fold, up)
    legs(clip, time, hip=(hip, 0, 0), lift=lift)


def flying(clip, time, torso=(0, 0, 0), neck=(6, 0, 0), head=(-18, 0, 0), fold=0.0, up=(7, 5, 10), left=None,
           hip=TUCK, foot=CURL, tail=(0, 0, 0), lift=0.0, jaw=0):
    clip.rot("Torso", (time, *torso))
    clip.pos("Torso", (time, 0, lift, 0))
    clip.rot("Neck", (time, *neck))
    clip.rot("Head", (time, *head))
    clip.rot("Jaw", (time, jaw, 0, 0))
    clip.rot("Tail", (time, *tail))
    wings(clip, time, fold, up, left)
    legs(clip, time, hip, foot, lift)


def vulture_clips():
    out = {}

    # Hunched and still, the bare head turning slowly from side to side
    idle = out["idle"] = Clip(4.0, loop=True)
    for time, yaw, breath in ((0, 0, 0), (1, 26, 1), (2, 4, 0), (3, -26, 1), (4, 0, 0)):
        standing(idle, time, torso=(40 + breath, 0, 0), neck=(-55, yaw * 0.4, 0), head=(-5, yaw, 0), up=(breath, 0, 0))

    # Asleep on its feet: the head sunk into the ruff, the wings a touch looser
    sleep = out["sleep"] = Clip(4.0, loop=True)
    for time, breath in ((0, 0), (2, 1.5), (4, 0)):
        standing(sleep, time, torso=(46 + breath, 0, 0), neck=(-96, 0, 0), head=(-28, 0, 0), up=(3 + breath, 0, 0),
                 lift=-0.4)

    # A two-footed hop, wings half out for balance
    hop = out["hop"] = Clip(0.5, loop=True)
    for time, lift, hip, lean, flare in ((0, 0, 0, 40, 0.82), (0.1, 0.8, -26, 32, 0.7), (0.22, 2.4, 14, 30, 0.6),
                                         (0.36, 0.5, 22, 36, 0.7), (0.44, -0.4, 4, 42, 0.82), (0.5, 0, 0, 40, 0.82)):
        standing(hop, time, torso=(lean, 0, 0), neck=(-55 + (40 - lean), 0, 0), fold=flare, up=(16 + lift * 6, 0, 0),
                 lift=lift, hip=hip)

    # Feeding: mantling wings half open, the body tipped down, two hard tugs and a swallow
    feed = out["feed"] = Clip(2.4)
    standing(feed, 0)
    for time, lean, neck, head, jaw in ((0.4, 8, (-72, 0, 0), (-22, 0, 0), -20), (0.8, 6, (-76, 14, 0), (-26, 18, 0), 0),
                                        (0.9, 14, (-58, 22, 0), (-14, 30, 8), 0), (1.2, 6, (-76, -10, 0), (-26, -12, 0), -20),
                                        (1.4, 6, (-76, -14, 0), (-26, -18, 0), 0), (1.5, 14, (-58, -22, 0), (-14, -30, -8), 0),
                                        (1.9, 30, (-40, 0, 0), (12, 0, 0), -18), (2.1, 34, (-44, 0, 0), (8, 0, 0), 0)):
        standing(feed, time, torso=(lean, 0, 0), neck=neck, head=head, fold=0.5, up=(34, 6, 0), jaw=jaw)
    standing(feed, 2.4)
    feed.event(0.9, "tear").event(1.5, "tear")

    # A jab of the hooked beak from the hunch
    peck = out["peck"] = Clip(0.5)
    standing(peck, 0)
    standing(peck, 0.1, torso=(48, 0, 0), neck=(-38, 0, 0), head=(10, 0, 0), fold=0.9, jaw=-22)
    standing(peck, 0.2, torso=(24, 0, 0), neck=(-64, 0, 0), head=(-26, 0, 0), fold=0.8, up=(8, 0, 0), jaw=-6)
    standing(peck, 0.32, torso=(27, 0, 0), neck=(-62, 0, 0), head=(-22, 0, 0), fold=0.85, up=(4, 0, 0))
    standing(peck, 0.5)
    peck.event(0.2, "impact")

    # Soaring on set wings, the fingers upturned, the head down and searching
    soar = out["soar"] = Clip(4.0, loop=True)
    for time, roll, yaw, lift in ((0, 0, 0, 0), (1, 2, 18, 1), (2, 0, 0, 0), (3, -2, -18, 1), (4, 0, 0, 0)):
        flying(soar, time, torso=(0, 0, roll), neck=(6, yaw * 0.5, 0), head=(-22, yaw, 0),
               up=(6 + lift, 5 + lift, 10 + lift * 2), tail=(0, 0, -roll * 2))

    # The banked circle: wings set higher, the tail twisted as a rudder, the head held into the turn
    turn = out["glide_turn"] = Clip(3.0, loop=True)
    for time, give in ((0, 0), (1.5, 1.5), (3, 0)):
        flying(turn, time, torso=(2, 0, 0), neck=(4, 12, 0), head=(-26, 26, 6), up=(10 + give, 8, 17 + give),
               left=(8 + give, 6, 12 + give), tail=(-6, 6, 12))

    # Powered flight: slow, deep beats, the body rising against each one
    fly = out["fly"] = Clip(0.8, loop=True)
    for time, up, lift in ((0, (32, 12, 6), -0.5), (0.2, (8, -4, -12), 0.1), (0.4, (-24, -14, -22), 0.6),
                           (0.6, (2, 10, 14), 0.1), (0.8, (32, 12, 6), -0.5)):
        flying(fly, time, torso=(10, 0, 0), neck=(0, 0, 0), head=(-12, 0, 0), up=up, lift=lift)

    # One heavy beat out of the glide; the downstroke is what lifts it
    flap = out["flap"] = Clip(0.9)
    for time, up, lift in ((0, (7, 5, 10), 0), (0.22, (38, 12, 6), -0.5), (0.42, (-22, -16, -24), 0.5),
                           (0.62, (-6, -4, -8), 0.2), (0.9, (7, 5, 10), 0)):
        wings(flap, time, 0.0, up)
        flap.pos("Torso", (time, 0, lift, 0))
    flap.event(0.42, "beat", hard=False)

    # The stoop: wings half closed and swept back, the talons thrown forward
    dive = out["dive"] = Clip(0.8, loop=True)
    for time, shake in ((0, 0), (0.4, 2), (0.8, 0)):
        flying(dive, time, torso=(-16, 0, shake), neck=(14, 0, 0), head=(-4, 0, 0), fold=0.5, up=(14 + shake, 4, 0),
               hip=(52, 0, 0), foot=(-30, 0, 0), tail=(8, 0, 0))

    # The strike at the end of the stoop: wings thrown wide as a brake, both feet driven in
    rake = out["rake"] = Clip(0.55)
    flying(rake, 0, torso=(-16, 0, 0), fold=0.5, up=(14, 4, 0), hip=(52, 0, 0), foot=(-30, 0, 0), neck=(14, 0, 0),
           head=(-4, 0, 0))
    flying(rake, 0.12, torso=(30, 0, 0), up=(44, 12, 4), hip=(60, 0, 0), foot=(-40, 0, 0), neck=(-14, 0, 0),
           head=(-10, 0, 0), tail=(26, 0, 0), jaw=-20)
    flying(rake, 0.2, torso=(36, 0, 0), up=(20, 0, -10), hip=(86, 0, 0), foot=(10, 0, 0), neck=(-24, 0, 0),
           head=(-14, 0, 0), tail=(30, 0, 0), jaw=-20)
    flying(rake, 0.32, torso=(30, 0, 0), up=(-12, -8, -14), hip=(70, 0, 0), foot=(30, 0, 0), neck=(-16, 0, 0),
           head=(-12, 0, 0), tail=(20, 0, 0))
    flying(rake, 0.55, torso=(10, 0, 0), up=(30, 12, 6), neck=(0, 0, 0), head=(-12, 0, 0))
    rake.event(0.2, "impact")

    # Up from the hunch: a crouch, the wings thrown open and down, and it is flying
    takeoff = out["takeoff"] = Clip(0.7)
    standing(takeoff, 0)
    standing(takeoff, 0.18, torso=(30, 0, 0), neck=(-40, 0, 0), fold=0.45, up=(34, 6, 0), lift=-1.0)
    flying(takeoff, 0.4, torso=(16, 0, 0), up=(-26, -14, -20), hip=(-30, 0, 0), foot=(20, 0, 0), lift=0.6)
    flying(takeoff, 0.7, torso=(10, 0, 0), neck=(0, 0, 0), head=(-12, 0, 0), up=(32, 12, 6))

    # Down out of the glide: a flare with the feet forward, the touch, and the wings folding away
    land = out["land"] = Clip(0.9)
    flying(land, 0)
    flying(land, 0.25, torso=(52, 0, 0), neck=(-40, 0, 0), head=(-10, 0, 0), up=(40, 14, 8), hip=(34, 0, 0),
           foot=(-20, 0, 0), tail=(28, 0, 0))
    standing(land, 0.55, torso=(34, 0, 0), neck=(-48, 0, 0), fold=0.3, up=(14, 4, 0), lift=-0.8)
    standing(land, 0.9)

    # A flinch that works on the ground and in the air: only the head, the neck and the tail
    hurt = out["hurt"] = Clip(0.35)
    hurt.rot("Head", (0, 0, 0, 0), (0.09, 18, 14, 0), (0.2, 6, 5, 0), (0.35, 0, 0, 0))
    hurt.rot("Neck", (0, 0, 0, 0), (0.09, 14, 0, 0), (0.35, 0, 0, 0))
    hurt.rot("Jaw", (0, 0, 0, 0), (0.09, -24, 0, 0), (0.35, 0, 0, 0))
    hurt.rot("Tail", (0, 0, 0, 0), (0.09, -16, 0, 0), (0.35, 0, 0, 0))
    hurt.pos("Torso", (0, 0, 0, 0), (0.09, 0, -0.4, 0.5), (0.35, 0, 0, 0))

    # Death: the wings go slack and uneven, the neck drops
    death = out["death"] = Clip(1.0)
    flying(death, 0.25, torso=(14, 0, 30), neck=(-20, 30, 0), head=(-30, 10, 0), fold=0.2, up=(34, 0, -20),
           left=(-30, -20, -10), hip=(30, 0, 0), foot=(40, 0, 0), jaw=-26)
    flying(death, 0.6, torso=(10, 0, 62), neck=(-44, 40, 0), head=(-40, 16, 0), fold=0.32, up=(52, 14, -30),
           left=(-46, -30, -16), hip=(44, 0, 0), foot=(50, 0, 0), jaw=-26)
    flying(death, 1.0, torso=(10, 0, 66), neck=(-48, 44, 0), head=(-44, 18, 0), fold=0.34, up=(56, 18, -34),
           left=(-50, -34, -18), hip=(48, 0, 0), foot=(50, 0, 0), jaw=-18)
    return out


# ==== the giant scarab ===============================================================================

SHELL = ramp("0d1324 152342 1b3760 235586 3289a5 56c0bf b5ecdb")
UNDER = ramp("100f1d 211c2c 393045 605061")
GOLD = ramp("582923 984422 cf7626 f3b63b ffe58a")
AMBER = ramp("792625 d64e1e ff9223 ffee83")

LEGS = (("F", -5.2, -7.6, -10.6), ("M", 1.0, 1.7, 2.6), ("B", 7.0, 9.4, 12.8))
KNEE_X, KNEE_Y, FOOT_X = 8.0, 5.4, 9.4


def shell(t):
    """Split wing cases with a stepped gold chevron, ribbed blue flanks and broken teal reflections."""
    x, z = math.floor(abs(t.px) * 2), math.floor(t.pz * 2)
    if t.ny < -0.5 or x == 0 and z >= -3:
        return SHELL[0]
    if t.ny > 0.6:
        if z < -3:
            edge = z - x // 3 + 12
            if edge in (0, 1) and x < 7:
                return GOLD[3 if edge == 0 else 1]
            return SHELL[5 if 3 <= x <= 6 and -12 < z < -8 else 3 if x < 8 else 2]
        row = z + x // 2
        if row in (4, 5, 6):
            return GOLD[3 if row == 4 else 2 if row == 5 else 1]
        if row in (8, 9) and 3 <= x < 10:
            return SHELL[5 if row == 8 else 4]
        if 4 <= x < 8 and 11 <= row <= 17:
            return SHELL[6 if x == 4 and row < 15 else 5 if x <= 5 else 4]
        if z >= 18 or x > 10:
            return SHELL[2]
        return SHELL[2 if x in (2, 8) else 3]
    if t.py < 5.2:
        return SHELL[0]
    if t.py < 6.1:
        return SHELL[3]
    if z >= 0 and abs(t.nx) > 0.6 and z % 8 in (2, 3) and 7.35 < t.py < 8.7:
        return GOLD[3 if t.py > 8 else 2]
    if t.ny > 0.25 and 8 <= x <= 11 and 5 < z < 16:
        return SHELL[4 if z < 10 else 3]
    if t.y == 0:
        return SHELL[3 if (x + z) % 7 < 3 else 2]
    return SHELL[1 if t.py < 7.6 or z % 6 == 0 else 2]


def plate(t):
    """Deep lacquer on the head and leg joints."""
    if t.ny > 0.6:
        return SHELL[3 if t.x < 2 else 2]
    if t.ny < -0.6:
        return SHELL[0]
    return SHELL[2 if t.y == 0 else 1]


def under(t):
    """The matt underside: segments across the belly."""
    a, b = grid(t)
    if t.ny < -0.7:
        return UNDER[0 if math.floor(t.pz * 2) % 6 == 0 else 1]
    return UNDER[2 if t.ny > 0.7 else 1]


def gilt(low, high):
    """Golden chitin, lighter up its length and on the faces that catch the light."""
    def paint(t):
        tone = 1 + round(2 * max(0.0, min(1.0, (t.py - low) / (high - low))))
        if t.nz > 0.5 or t.ny < -0.6:
            tone -= 1
        elif t.nz < -0.5 or t.ny > 0.7:
            tone += 1
        return pick(GOLD, tone)
    return paint


def spade(t):
    """The shovel: a worn bright edge on a darker blade."""
    if t.ny < -0.5:
        return GOLD[0]
    if abs(t.ny) < 0.5:
        return GOLD[1]
    if t.pz < -13.45:
        return GOLD[4 if t.pz < -14.2 else 3]
    if abs(t.px) < 0.6 or t.pz < -12.65:
        return GOLD[2]
    return SHELL[3 if abs(t.px) < 2.2 else 1]


def limb(t):
    """A leg: dark chitin with a lit upper face."""
    a, b = grid(t)
    if t.ny > 0.6:
        return UNDER[3]
    return UNDER[1 if t.ny < -0.5 or b % 4 == 0 else 2]


def amber(t):
    if t.ny < -0.5 or t.nz > 0.5:
        return AMBER[0]
    return AMBER[3 if t.y == 0 else 2 if t.y == 1 else 1]


def scarab():
    rig = kit.Rig("giant_scarab", 256, mob.DENSITY)
    rig.bone("Torso", (0, 5, 2))
    rig.bone("Head", (0, 5.2, -7.4), "Torso")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Jaw" + side, (1.6 * s, 3.4, -10.2), "Head")
        for name, attach, knee, _ in LEGS:
            rig.bone("Leg%s%s" % (name, side), (5.0 * s, 4.4, attach), "Torso")
            rig.bone("Shin%s%s" % (name, side), (KNEE_X * s, KNEE_Y, knee), "Leg%s%s" % (name, side))

    rig.box("belly", "Torso", (-5.2, 2.8, -7.6), (5.2, 4.6, 10.8), under, bottom=0.8)
    # A low skirt, segmented shield and separate wing cases. A narrow channel divides the two lids.
    rig.box("carapace", "Torso", (-6.24, 4.08, -7.5), (6.24, 6.5, 11.0), shell, bottom=0.91)
    rig.box("pronotum", "Torso", (-6.4, 5.63, -8.2), (6.4, 8.62, -1.6), shell, top=0.9)
    rig.box("mantle", "Torso", (-5.35, 8.55, -7.48), (5.35, 10.06, -1.8), shell, top=0.83)
    rig.box("scutellum", "Torso", (-1.42, 8.92, -2.8), (1.42, 10.44, 0.25), gilt(8.9, 10.5), top=0.72)

    # Keep the seam straight as the outside edges narrow toward the tail.
    def lid(y, front, back, width):
        return [(0.12, y, front), (width, y, front), (width - 0.95, y, back), (0.12, y, back)]

    mob.loft_pair(rig, "elytron", "Torso", [lid(5.75, -1.7, 11.55, 6.95), lid(8.6, -1.7, 11.35, 6.92),
                                            lid(10.55, -1.4, 10.1, 5.65)], shell)
    mob.loft_pair(rig, "wing_ridge", "Torso", [lid(10.48, -0.84, 9.2, 4.94), lid(11.62, -0.32, 8.15, 4.08)], shell)

    # The head: a low plate, a toothed shovel in front and one horn that curves up and back
    rig.box("head", "Head", (-3.72, 3.3, -11.0), (3.72, 7.2, -7.35), plate)
    rig.box("brow", "Head", (-3.97, 6.53, -11.35), (3.97, 7.6, -7.9), shell)
    rig.box("horn_base", "Head", (-1.62, 5.75, -11.53), (1.62, 7.82, -8.7), gilt(5.75, 7.82))
    rig.plate("shovel", "Head", [(-4.4, 3.9, -10.2), (4.4, 3.9, -10.2), (3.2, 3.9, -14.0), (-3.2, 3.9, -14.0)], 0.3,
              spade, axis=1)
    for n, x in enumerate((-2.4, -0.8, 0.8, 2.4)):
        rig.plate("tooth%d" % n, "Head", [(x - 0.7, 3.9, -14.0), (x + 0.7, 3.9, -14.0), (x, 3.9, -15.3)], 0.3, spade,
                  axis=1)
    rig.loft("horn", "Head", [frame((0, 6.2, -9.0), (0, 1, -0.9), (1, 0, 0), 1.25, 1.25),
                              frame((0, 8.6, -11.4), (0, 1, -0.7), (1, 0, 0), 1.05, 1.0),
                              frame((0, 11.4, -12.9), (0, 1, -0.1), (1, 0, 0), 0.8, 0.8),
                              frame((0, 13.6, -12.5), (0, 1, 0.5), (1, 0, 0), 0.55, 0.55),
                              frame((0, 15.0, -11.3), (0, 0.7, 1), (1, 0, 0), 0.0, 0.0)], gilt(6.2, 15.0),
             caps=(False, False))
    mob.box_pair(rig, "eye", "Head", (2.38, 4.92, -11.16), (3.87, 6.22, -9.65), amber)
    mob.loft_pair(rig, "mandible", "Jaw*", [frame((1.6, 3.3, -10.2), (0, 0, -1), (1, 0, 0), 0.75, 0.45),
                                            frame((1.9, 3.3, -12.3), (-0.2, 0, -1), (1, 0, 0), 0.55, 0.4),
                                            frame((1.0, 3.3, -13.7), (-0.7, 0, -1), (1, 0, 0), 0.0, 0.0)],
                  gilt(2.8, 3.8), caps=(True, False))

    # Six strong legs: a thick thigh up to the knee, a shin down to a hooked foot; the front pair is the digger's
    for name, attach, knee, foot in LEGS:
        hip, joint, toe = (5.0, 4.4, attach), (KNEE_X, KNEE_Y, knee), (FOOT_X, 0.5, foot)
        thigh, shin = kit.sub(joint, hip), kit.sub(toe, joint)
        wide = 1.6 if name == "F" else 1.05
        mob.loft_pair(rig, "thigh" + name, "Leg%s*" % name, [frame(hip, thigh, (0, 0, 1), 1.3, 1.1),
                                                              frame(joint, thigh, (0, 0, 1), 1.0, 0.9)], limb)
        mob.loft_pair(rig, "shin" + name, "Shin%s*" % name, [frame(joint, shin, (0, 0, 1), wide, 0.9),
                                                             frame(toe, shin, (0, 0, 1), wide * 0.55, 0.5)], limb)
        mob.box_pair(rig, "knee" + name, "Shin%s*" % name, (6.93, 4.55, knee - wide - 0.12),
                     (9.19, 6.58, knee + wide + 0.12), plate, top=0.88)
        for n, along in enumerate((0.35, 0.65) if name != "F" else (0.25, 0.5, 0.75)):
            at = [joint[i] + shin[i] * along for i in range(3)]
            spur = [(at[0] + 0.4, at[1] + 0.7, at[2]), (at[0] + 0.5, at[1] - 0.7, at[2]), (at[0] + 1.9, at[1] - 0.6, at[2])]
            mob.plate_pair(rig, "spur%s%d" % (name, n), "Shin%s*" % name, spur, 0.3, gilt(0, 7), axis=2)
        mob.box_pair(rig, "claw" + name, "Shin%s*" % name, (FOOT_X - 0.5, 0, foot - 0.45), (FOOT_X + 1.2, 0.6, foot + 0.45),
                     gilt(0, 1))
    return rig


TRIPOD_A = ("FR", "ML", "BR")
ALL_LEGS = tuple(name + side for name in "FMB" for side in "RL")


def gait(clip, length, sweep, lift):
    """The tripod gait: three legs carry while three swing, each foot down for half the stride."""
    back = [sweep, sweep / 2, 0, -sweep / 2, -sweep, -sweep / 2, 0, sweep / 2]
    raise_ = [0, 0, 0, 0, 0, lift * 0.7, lift, lift * 0.7]
    for leg in ALL_LEGS:
        s = 1 if leg[1] == "R" else -1
        shift = 0.0 if leg in TRIPOD_A else 0.5
        pairs = list(zip(back, raise_))
        clip.rot("Leg" + leg, *swing(length, pairs, lambda v, s=s: (0, v[0] * s, v[1] * s), shift))
        clip.rot("Shin" + leg, *swing(length, raise_, lambda v, s=s: (0, 0, v * 0.6 * s), shift))


def still(clip, *bones):
    """Keys the stance at both ends of a one-shot."""
    for bone in bones:
        clip.rot(bone, (0, 0, 0, 0), (clip.length, 0, 0, 0))


def jaws(clip, *frames):
    """Opens the mandibles by an angle at each time (negative crosses them shut)."""
    clip.rot("JawR", *[(time, 0, -angle, 0) for time, angle in frames])
    clip.rot("JawL", *[(time, 0, angle, 0) for time, angle in frames])


def scarab_clips():
    out = {}

    idle = out["idle"] = Clip(3.2, loop=True)
    idle.pos("Torso", (0, 0, 0, 0), (1.6, 0, -0.35, 0), (3.2, 0, 0, 0))
    idle.rot("Torso", (0, 0, 0, 0), (3.2, 0, 0, 0))
    idle.rot("Head", (0, 0, 0, 0), (0.8, -4, 6, 0), (1.6, -5, 0, 0), (2.4, -4, -6, 0), (3.2, 0, 0, 0))
    jaws(idle, (0, 0), (1.2, 0), (1.5, 14), (1.8, 0), (3.2, 0))
    for leg in ALL_LEGS:
        s = 1 if leg[1] == "R" else -1
        idle.rot("Leg" + leg, (0, 0, 0, 0), (1.6, 0, 0, 2.5 * s), (3.2, 0, 0, 0))
        idle.rot("Shin" + leg, (0, 0, 0, 0), (3.2, 0, 0, 0))

    walk = out["walk"] = Clip(1.0, loop=True)
    gait(walk, 1.0, 16, 14)
    walk.pos("Torso", *swing(1.0, [0, 0.25, 0, 0.25], lambda v: (0, v, 0)))
    walk.rot("Torso", *swing(1.0, [(0, 2, 1.5), (0, 0, 0), (0, -2, -1.5), (0, 0, 0)], lambda v: v))
    walk.rot("Head", *swing(1.0, [(-3, -3, 0), (0, 0, 0), (-3, 3, 0), (0, 0, 0)], lambda v: v))
    jaws(walk, (0, 4), (1.0, 4))

    # The charge: nose down, the horn leveled at its target, the legs a blur
    run = out["run"] = Clip(0.46, loop=True)
    gait(run, 0.46, 26, 20)
    run.pos("Torso", *swing(0.46, [-0.3, 0.3, -0.3, 0.3], lambda v: (0, v, -1.0)))
    run.rot("Torso", *swing(0.46, [(-8, 2, 2), (-7, 0, 0), (-8, -2, -2), (-7, 0, 0)], lambda v: v))
    run.rot("Head", *swing(0.46, [(-24, 0, 0), (-21, 0, 0)], lambda v: v))
    jaws(run, (0, 20), (0.46, 20))

    # The tell: it backs onto its haunches with the horn down, scrapes the ground twice and shivers, then goes
    windup = out["windup"] = Clip(1.1)
    still(windup, *("Leg" + leg for leg in ALL_LEGS), *("Shin" + leg for leg in ALL_LEGS))
    windup.pos("Torso", (0, 0, 0, 0), (0.3, 0, -0.9, 2.2), (0.8, 0, -1.1, 2.4), (0.9, 0, -0.4, -1.4), (1.1, 0, 0, -1.0))
    windup.rot("Torso", (0, 0, 0, 0), (0.3, -9, 0, 0), (0.42, -9, 0, 2.5), (0.54, -9, 0, -2.5), (0.66, -9, 0, 2.5),
               (0.78, -10, 0, -2.5), (0.9, -7, 0, 0), (1.1, -7, 0, 0))
    windup.rot("Head", (0, 0, 0, 0), (0.3, -36, 0, 0), (0.8, -40, 0, 0), (0.9, -26, 0, 0), (1.1, -22, 0, 0))
    jaws(windup, (0, 0), (0.3, 30), (0.8, 34), (1.1, 20))
    for leg, first in (("FR", 0.3), ("FL", 0.42)):
        s = 1 if leg[1] == "R" else -1
        keys = [(0, 0, 0, 0)]
        for n in range(2):
            t0 = first + n * 0.24
            keys += [(t0, 0, 24 * s, 16 * s), (t0 + 0.12, 0, -22 * s, 0)]
        keys += [(0.9, 0, 10 * s, 0), (1.1, 0, 0, 0)]
        windup.tracks["Leg" + leg]["rotation"] = keys
    windup.event(0.9, "release")

    # The snap: the jaws thrown wide, a short lunge, and they cross shut
    snap = out["snap"] = Clip(0.6)
    snap.pos("Torso", (0, 0, 0, 0), (0.14, 0, 0.2, 1.0), (0.26, 0, -0.3, -2.6), (0.36, 0, -0.3, -2.2), (0.6, 0, 0, 0))
    snap.rot("Torso", (0, 0, 0, 0), (0.14, 3, 0, 0), (0.26, -5, 0, 0), (0.6, 0, 0, 0))
    snap.rot("Head", (0, 0, 0, 0), (0.14, 16, 0, 0), (0.26, -10, 0, 0), (0.36, -8, 0, 0), (0.6, 0, 0, 0))
    jaws(snap, (0, 0), (0.14, 50), (0.26, -10), (0.36, -8), (0.6, 0))
    snap.event(0.26, "impact")

    # Winded after a charge that found nothing: slumped on splayed legs, the head hanging and rocking
    daze = out["daze"] = Clip(1.4, loop=True)
    daze.pos("Torso", (0, 0, -1.1, 0), (0.7, 0, -0.8, 0), (1.4, 0, -1.1, 0))
    daze.rot("Torso", (0, -6, 0, -5), (0.7, -5, 0, 5), (1.4, -6, 0, -5))
    daze.rot("Head", (0, -30, -14, -8), (0.7, -26, 14, 8), (1.4, -30, -14, -8))
    jaws(daze, (0, 22), (0.7, 16), (1.4, 22))
    for leg in ALL_LEGS:
        s = 1 if leg[1] == "R" else -1
        daze.rot("Leg" + leg, (0, 0, 0, 9 * s), (0.7, 0, 0, 7 * s), (1.4, 0, 0, 9 * s))
        daze.rot("Shin" + leg, (0, 0, 0, -6 * s), (1.4, 0, 0, -6 * s))

    # Digging in: nose down, the front legs flailing the ground away, the whole body sinking out of sight
    burrow = out["burrow"] = Clip(1.7)
    burrow.pos("Torso", (0, 0, 0, 0), (0.3, 0, -0.6, -0.6), (0.6, 0, -3.5, -2.6), (1.1, 0, -10, -4.4), (1.6, 0, -17, -5),
               (1.7, 0, -17, -5))
    burrow.rot("Torso", (0, 0, 0, 0), (0.3, -24, 0, 4), (0.6, -30, 0, -5), (0.9, -30, 0, 5), (1.2, -28, 0, -5),
               (1.6, -26, 0, 0), (1.7, -26, 0, 0))
    burrow.rot("Head", (0, 0, 0, 0), (0.3, -20, 0, 0), (1.7, -20, 0, 0))
    for leg in ALL_LEGS:
        s = 1 if leg[1] == "R" else -1
        reach = {"F": 28, "M": 18, "B": 10}[leg[0]]
        offset = 0.0 if leg in TRIPOD_A else 0.09
        keys = [(0, 0, 0, 0)]
        t = 0.12 + offset
        while t < 1.5:
            keys += [(round(t, 3), 0, reach * s, 14 * s), (round(t + 0.09, 3), 0, -reach * s, 0)]
            t += 0.18
        keys.append((1.7, 0, 0, 0))
        burrow.rot("Leg" + leg, *keys)
    burrow.event(1.6, "gone", hard=False)

    # Out of the ground, nose first, and a shake that throws the sand off
    spawn = out["spawn"] = Clip(1.3)
    spawn.pos("Torso", (0, 0, -17, 0), (0.4, 0, -9, 0), (0.8, 0, -1.5, 0), (0.95, 0, 0.6, 0), (1.1, 0, 0, 0), (1.3, 0, 0, 0))
    spawn.rot("Torso", (0, 26, 0, 0), (0.4, 24, 0, 0), (0.8, 8, 0, 0), (0.95, 0, 0, 7), (1.05, 0, 0, -7), (1.15, 0, 0, 5),
              (1.3, 0, 0, 0))
    spawn.rot("Head", (0, 14, 0, 0), (0.8, 8, 0, 0), (1.3, 0, 0, 0))
    for leg in ALL_LEGS:
        s = 1 if leg[1] == "R" else -1
        spawn.rot("Leg" + leg, (0, 0, 0, 26 * s), (0.4, 0, 18 * s, 20 * s), (0.6, 0, -18 * s, 14 * s),
                  (0.8, 0, 12 * s, 6 * s), (1.0, 0, 0, 0), (1.3, 0, 0, 0))

    hurt = out["hurt"] = Clip(0.35)
    hurt.pos("Torso", (0, 0, 0, 0), (0.09, 0, -0.5, 0.8), (0.35, 0, 0, 0))
    hurt.rot("Torso", (0, 0, 0, 0), (0.09, 4, 0, 3), (0.35, 0, 0, 0))
    hurt.rot("Head", (0, 0, 0, 0), (0.09, 10, 0, -6), (0.35, 0, 0, 0))
    jaws(hurt, (0, 0), (0.09, 22), (0.35, 0))

    # Death: thrown over onto its back, the legs kicking and then folding in over the belly
    death = out["death"] = Clip(1.3)
    death.pos("Torso", (0, 0, 0, 0), (0.3, 0, 5.5, 0), (0.55, 0, 7.5, 0), (0.75, 0, 2.4, 0), (0.85, 0, 3.2, 0),
              (0.95, 0, 2.4, 0), (1.3, 0, 2.4, 0))
    death.rot("Torso", (0, 0, 0, 0), (0.3, 6, 0, 50), (0.55, 4, 0, 140), (0.75, 0, 0, 180), (0.85, 0, 0, 174),
              (0.95, 0, 0, 180), (1.3, 0, 0, 180))
    death.rot("Head", (0, 0, 0, 0), (0.3, 14, 0, 0), (0.75, -16, 8, 0), (1.3, -22, 10, 0))
    jaws(death, (0, 0), (0.3, 40), (0.75, 26), (1.3, 18))
    for leg in ALL_LEGS:
        s = 1 if leg[1] == "R" else -1
        kick = 0.06 if leg in TRIPOD_A else 0.0
        death.rot("Leg" + leg, (0, 0, 0, 0), (0.3, 0, 0, 30 * s), (0.75, 0, 0, -20 * s), (0.85 + kick, 0, 12 * s, -34 * s),
                  (0.98 + kick, 0, -10 * s, -26 * s), (1.3, 0, 0, -40 * s))
        death.rot("Shin" + leg, (0, 0, 0, 0), (0.75, 0, 0, -20 * s), (1.3, 0, 0, -58 * s))
    return out


if __name__ == "__main__":
    mob.save(vulture(), vulture_clips(),
             lids=dict(lo=(1.45, 9.4, -12.7), hi=(1.67, 10.2, -11.9), colors="4a1626 8f3a48 bd5a62 dc8683", margin=0.08))
    mob.save(scarab(), scarab_clips())
