"""Deterministic generator of the Lost Garden's two bosses. Writes, under OpenGLTest/assets:

    models/entity/old_bloom.bbmodel         + textures/entities_emissive/old_bloom.png
    models/entity/antlered_one.bbmodel      + textures/entities_emissive/antlered_one.png

each model with its embedded skin and clips, and the mask of what glows on it. Contracts: OldBloom.ValidateContent and
AntleredOne.ValidateContent. The numbered groups (Root_n, Boulder_n, Thorn_n, Seed_n, Vine_n) are the props the attacks
raise and drop: each is modeled at the origin and placed by GardenProps. The old bloom's heart n looks out of the side
120 degrees times n - 1 round from the front, as OldBloom.HeartSide has it. Each skin uses fixed palettes and deterministic texel patterns.
Run from the repo root:
    python -I tools/generate-garden-boss-models.py [old_bloom] [antlered_one]
Each takes some seconds; with no name it writes both.
"""
import importlib.util
import math
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("garden_boss_kit", HERE / "garden_boss_kit.py")
garden = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(garden)
mob, ramp, hash2, grid, pick = garden.mob, garden.ramp, garden.hash2, garden.grid, garden.pick
bark, moss = garden.bark, garden.moss
limb, petal, out, act, lean_keys = garden.limb, garden.petal, garden.out, garden.act, garden.lean_keys
Clip, octagon = mob.Clip, mob.octagon
BARK, LEAF, GLOW = garden.BARK, garden.LEAF, garden.GLOW

BLOSSOM = ramp("4a1238 86204f c43863 ee7a80 ffc3a0")

# ---- the old bloom --------------------------------------------------------------------------------

HEARTS = (0, 120, 240)
SEPALS = (60, 180, 300)
CROWN = [n * 360 / 7 + 12 for n in range(7)]
CUP = [n * 72 + 30 for n in range(5)]
TENDRILS = (38, 158, 278)


def blossom(seed, shift=0):
    """An old petal: dark at the root, paler to the tip in ragged tongues, a dark vein with side veins, a rim eaten
    away in places."""
    def paint(t, u, v, inner):
        side = abs(v)
        if side > 0.72 and u > 0.35 and hash2(int(u * 13), int(v > 0), seed) % 4 == 0 and side > 0.72 + (hash2(int(u * 40), 1, seed) % 3) * 0.09:
            return None
        tongue = (hash2(int(v * 7 + 20), seed, 2) % 5) * 0.045
        tone = 1 + int(max(0.0, min(0.999, u + tongue - 0.12)) * 3.4)
        if side < 0.07:
            tone -= 1
        elif abs((u * 9 - side * 2.2) % 1.0) < 0.17 and u < 0.92:
            tone -= 1
        elif side > 0.8 and inner:
            tone += 1
        return pick(BLOSSOM, tone + shift - (0 if inner else 1))
    return paint


def guard(seed):
    """The leathery outer leaf over a heart: ribbed green, a pale spine, blossom-dark on its inner side."""
    def paint(t, u, v, inner):
        side = abs(v)
        if inner:
            return pick(BLOSSOM, 1 if (u * 12 + side * 3) % 1.0 < 0.8 else 0)
        if side < 0.09:
            return LEAF[3]
        rib = (u * 10 - side * 3.0) % 1.0
        tone = 2 if rib > 0.55 else 1
        if rib < 0.14:
            tone = 0
        if side > 0.86:
            tone = 3 if hash2(int(u * 24), seed) % 3 else 2
        return LEAF[tone]
    return paint


def leaf(seed):
    """A plain ground leaf, green on both sides."""
    ribs = guard(seed)
    return lambda t, u, v, inner: ribs(t, u, v, False)


def stem(t):
    """The stalk: twisted green ribs that go over into bark at the foot."""
    a, b = grid(t)
    if t.py < 13 + hash2(a // 3, 4) % 5:
        return bark(31)(t)
    rib = (a + b // 3) % 5
    return LEAF[0 if rib == 0 else 2 if rib == 2 else 1]


def flesh(t):
    fold, edge, _ = garden.cells(*grid(t), 6, 12, 9)
    return BLOSSOM[0 if edge < 0.2 or fold % 5 == 0 else 1]


def heart(t):
    """A living heart: hot cells between dark veins."""
    _, edge, _ = garden.cells(*grid(t), 9, 12, 5)
    return BLOSSOM[2] if edge < 0.1 else GLOW[0 if edge < 0.24 else 1 if edge < 0.55 else 2]


def dead_heart(t):
    fold, edge, _ = garden.cells(*grid(t), 5, 9, 5)
    return BARK[0] if edge < 0.2 else BLOSSOM[0] if fold % 3 else BARK[1]


def pollen(t):
    _, edge, _ = garden.cells(*grid(t), 4, 4, 12)
    return GLOW[2 if edge > 0.45 or t.ny > 0.6 else 1 if edge > 0.14 else 0]


def build_bloom():
    rig = garden.Rig("old_bloom", 1024)
    rig.bone("Base", (0, 0, 0))
    rig.bone("Stalk", (0, 6, 0))
    rig.bone("Neck", (0, 46, 0), "Stalk")
    rig.bone("Crown", (0, 61, 0), "Neck")

    # The foot: a mossy mound and eight great roots gripping the floor
    rig.loft("mound", "Base", [octagon((0, -2, 0), 25, 25), octagon((0, 3, 0), 21, 21), octagon((0, 8, 0), 13, 13)],
             moss(1), caps=(False, True))
    for n in range(8):
        angle, reach = n * 45 + 20 + (n % 3) * 6, 1.0 + (n * 5 % 4) * 0.09
        bend = 7 if n % 2 else -8
        limb(rig, "root%d" % n, "Base",
             [(*out(angle, 9, 11), 5.5, 7.5), (*out(angle, 23 * reach, 8, bend * 0.3), 5.0, 5.6),
              (*out(angle, 37 * reach, 4.5, bend), 3.9, 4.6), (*out(angle, 49 * reach, 1.5, bend * 0.6), 2.6, 3.0),
              (*out(angle, 60 * reach, -2.5, -bend * 0.5), 0.5)], bark(11 + n, moss=0.35), side=(0, 1, 0))
    for n, angle in enumerate((4, 78, 141, 212, 263, 330)):
        petal(rig, "leaf%d" % n, "Base", angle, [(17, 5, 3), (29, 13, 8), (41, 12, 7), (50, 5, 0.5)], leaf(40 + n), thick=1.0)

    # The stalk swells into the chamber the hearts sit in
    rig.loft("stalk", "Stalk", [octagon((0, 3, 0), 13, 13), octagon((0, 12, 0), 10.5, 10.5), octagon((0, 19, 0), 14, 14)],
             stem, caps=(False, False))
    rig.loft("chamber", "Stalk", [octagon((0, 19, 0), 14, 14), octagon((0, 30, 0), 16, 16), octagon((0, 41, 0), 13, 13),
                                  octagon((0, 48, 0), 8.5, 8.5)], flesh, caps=(True, True))
    for n, angle in enumerate(HEARTS):
        for name, paint, size, sag in (("Heart_%d" % (n + 1), heart, 1.0, 0), ("HeartDead_%d" % (n + 1), dead_heart, 0.72, -1.5)):
            x, y, z = out(angle, 20.8, 30.4)
            rig.bone(name, (x, y, z), "Stalk")
            rig.loft("heart", name, [octagon((x, y + sag + dy * size, z), r * size, r * size)
                                     for dy, r in ((-11, 1.5), (-6.5, 7), (0, 9.8), (6, 8), (10, 3))], paint)
        # Two fleshy lips hold each heart
        for side in (-1, 1):
            limb(rig, "lip%d" % n, "Stalk", [(*out(angle, 13, 19, side * 5), 2.4), (*out(angle, 21, 25, side * 11.5), 2.6),
                                            (*out(angle, 21, 36, side * 11), 2.2), (*out(angle, 12, 44, side * 4), 1.5)],
                 bark(50 + n, lift=1), square=True)
        guard_name = "Guard_%d" % (n + 1)
        rig.bone(guard_name, out(angle, 14, 14), "Stalk")
        rig.bone("GuardTip_%d" % (n + 1), out(angle, 34.5, 34), guard_name)
        petal(rig, "guard%d" % n, guard_name, angle, [(13, 13, 9), (27, 19, 17), (33.5, 27, 20), (34.5, 35, 20)], guard(20 + n),
              thick=2.2, cup=0.42)
        petal(rig, "guard_tip%d" % n, "GuardTip_%d" % (n + 1), angle, [(34.5, 34, 20), (31, 45, 17.5), (22, 55, 10), (12, 62, 0.6)],
              guard(24 + n), thick=2.0, cup=0.42)
        # Thorns down the guard's spine
        for k, (r, y) in enumerate(((31.5, 24), (35.5, 31))):
            limb(rig, "guard_thorn%d%d" % (n, k), guard_name, [(*out(angle, r - 1, y), 2.2), (*out(angle, r + 7, y + 3), 0.2)],
                 bark(60 + n, lift=1), square=True)
    for n, angle in enumerate(SEPALS):
        name = "Sepal_%d" % (n + 1)
        rig.bone(name, out(angle, 12, 13), "Stalk")
        petal(rig, "sepal%d" % n, name, angle, [(11, 12, 7), (26, 18, 16), (31, 32, 18), (25, 46, 11), (14, 56, 0.6)],
              guard(30 + n), thick=1.8, cup=0.3)

    # The neck and the great flower
    limb(rig, "neck", "Neck", [(0, 45, 0, 8), (1.5, 53, 1, 6.4), (0, 62, 0, 7.5)], stem, caps=(False, False))
    rig.loft("calyx", "Crown", [octagon((0, 58, 0), 6.5, 6.5), octagon((0, 64, 0), 13.5, 13.5), octagon((0, 67, 0), 12, 12)], moss(3))
    for n, angle in enumerate(CROWN):
        name = "Petal_%d" % (n + 1)
        rig.bone(name, out(angle, 10, 64), "Crown")
        longer = 1.0 + (n * 3 % 4) * 0.06
        petal(rig, "petal%d" % n, name, angle, [(9, 63.5, 6), (23 * longer, 74, 14), (37 * longer, 75, 15.5), (49 * longer, 66, 9.5),
                                               (55 * longer, 57, 0.6)], blossom(100 + n), thick=1.6, cup=0.24)
    for n, angle in enumerate(CUP):
        name = "Cup_%d" % (n + 1)
        rig.bone(name, out(angle, 7, 66), "Crown")
        petal(rig, "cup%d" % n, name, angle, [(7, 65, 5), (15, 75, 10.5), (15.5, 85, 9.5), (9, 95, 0.6)], blossom(120 + n, shift=1),
              thick=1.4, cup=0.34)
    rig.bone("Pistil", (0, 66, 0), "Crown")
    rig.loft("pistil", "Pistil", [octagon((0, 65, 0), 6, 6), octagon((0, 76, 0), 4, 4), octagon((0, 82, 0), 5.5, 5.5),
                                  octagon((0, 87, 0), 2.5, 2.5)], pollen)
    for n in range(5):
        x, y, z = out(n * 72, 8, 88 - n % 2 * 3)
        limb(rig, "stamen%d" % n, "Pistil", [(*out(n * 72, 4, 70), 0.8), (x, y, z, 0.7)], bark(66, lift=1), square=True)
        rig.box("anther%d" % n, "Pistil", (x - 1.9, y - 1, z - 1.9), (x + 1.9, y + 3, z + 1.9), pollen, turn=(0, 45, 0))

    # Tendrils that stand up between the hearts, a lantern bud on each
    for n, angle in enumerate(TENDRILS):
        low, high = "Tendril_%d" % (n + 1), "TendrilTip_%d" % (n + 1)
        rig.bone(low, out(angle, 24, 3))
        rig.bone(high, out(angle, 41, 28), low)
        limb(rig, "tendril%d" % n, low, [(*out(angle, 22, 1), 3.4), (*out(angle, 36, 13, 4), 3.0), (*out(angle, 41, 29), 2.4)],
             bark(90 + n, moss=0.3), square=True)
        limb(rig, "tendril_tip%d" % n, high, [(*out(angle, 41, 28), 2.4), (*out(angle, 37, 43, -3), 1.9), (*out(angle, 46, 52), 1.4),
                                              (*out(angle, 53, 46), 0.9)], bark(94 + n), square=True)
        x, y, z = out(angle, 53, 41)
        rig.loft("lantern%d" % n, high, [octagon((x, y - 6, z), 1, 1), octagon((x, y - 1, z), 4.2, 4.2), octagon((x, y + 4, z), 2.4, 2.4)], pollen)
        petal(rig, "tendril_leaf%d" % n, high, angle, [(40, 33, 2), (47, 36, 5), (55, 31, 0.5)], leaf(70 + n), thick=0.8)

    garden.add_root(rig, 20)
    garden.add_boulder(rig, 14)
    add_thorns(rig, 8)
    add_seed(rig, 8)
    add_vine(rig, 24)
    return rig


def add_thorns(rig, count):
    """A bramble patch three blocks across: arched canes and spikes that stand out of them."""
    rig.bone("Thorn_1", (0, 0, 0))
    for n in range(5):
        angle = n * 72
        limb(rig, "cane%d" % n, "Thorn_1", [(*out(angle, 22, -2), 2.4), (*out(angle + 14, 17, 8), 2.2), (*out(angle + 40, 11, 12), 2.0),
                                           (*out(angle + 95, 14, -2), 1.6)], cane_bark(n), square=True)
        limb(rig, "spike%d" % n, "Thorn_1", [(*out(angle + 20, 13, -1), 2.6), (*out(angle + 24, 17, 17 + n % 2 * 5), 0.2)],
             thorn, square=True)
    limb(rig, "spike_mid", "Thorn_1", [(0, -1, 0, 3.2), (1, 24, -1, 0.2)], thorn, square=True)
    for n, angle in enumerate((50, 170, 290)):
        petal(rig, "thorn_leaf%d" % n, "Thorn_1", angle, [(6, 1, 3), (14, 7, 6), (22, 3, 0.5)], leaf(75 + n), thick=0.8)
    rig.repeat("Thorn_1", ["Thorn_%d" % n for n in range(2, count + 1)])


def cane_bark(seed):
    def paint(t):
        a, b = grid(t)
        return LEAF[0 if t.ny < -0.5 or hash2(a // 2, b // 2, seed) % 4 == 0 else 1 + (t.x == 1)]
    return paint


def thorn(t):
    """A spike: green at the foot, blossom red to its pale tip."""
    if t.py > 15:
        return BLOSSOM[4]
    if t.py > 5 + hash2(int(t.px * 2), int(t.pz * 2), 3) % 3:
        return BLOSSOM[3 if t.x == 0 else 2]
    return LEAF[1]


def add_seed(rig, count):
    rig.bone("Seed_1", (0, 0, 0))
    rig.loft("seed", "Seed_1", [octagon((0, -5, 0), 1.5, 1.5), octagon((0, 0, 0), 5, 5), octagon((0, 5, 0), 2, 2)], pollen)
    for n in range(4):
        limb(rig, "seed_hook%d" % n, "Seed_1", [(*out(n * 90, 3, 2), 1.6), (*out(n * 90, 9, 6), 0.2)], thorn, square=True)
    rig.repeat("Seed_1", ["Seed_%d" % n for n in range(2, count + 1)])


def add_vine(rig, count):
    """One link of the sweeping vines, a block long along -Z from its pivot; the game stretches it to its share. Three arms
    of eight at the most (GardenBossConfig.SweepLinks)."""
    rig.bone("Vine_1", (0, 0, 0))
    rig.loft("vine", "Vine_1", [garden.ring((0, 6, 1), (0, 0, -1), (1, 0, 0), 5.0, 5.0), garden.ring((0, 7, -8), (0, 0, -1), (1, 0, 0), 5.6, 5.6),
                                garden.ring((0, 6, -17), (0, 0, -1), (1, 0, 0), 5.0, 5.0)], bark(88, moss=0.5))
    for n, (x, y, z) in enumerate(((1, 0.9, -4), (-1, 0.4, -10), (0.2, 1.2, -13))):
        limb(rig, "vine_thorn%d" % n, "Vine_1", [(x * 4, 6 + y * 4, z, 1.8), (x * 10, 6 + y * 10, z - 1, 0.2)], bark(89, lift=1), square=True)
    rig.repeat("Vine_1", ["Vine_%d" % n for n in range(2, count + 1)])


# Its two states as leans, outward positive: (guard, guard tip, sepal, petal, cup, tendril, tendril tip)
SHUT = dict(guard=0, tip=0, sepal=0, petal=0, cup=0, tendril=0, tendril_tip=0)
BARE = dict(guard=76, tip=62, sepal=62, petal=-13, cup=22, tendril=26, tendril_tip=14)
SLEEP = dict(guard=-4, tip=-8, sepal=-4, petal=-86, cup=-24, tendril=-16, tendril_tip=38)
PARTS = (("guard", "Guard_%d", HEARTS), ("tip", "GuardTip_%d", HEARTS), ("sepal", "Sepal_%d", SEPALS), ("petal", "Petal_%d", CROWN),
         ("cup", "Cup_%d", CUP), ("tendril", "Tendril_%d", TENDRILS), ("tendril_tip", "TendrilTip_%d", TENDRILS))


def flower(clip, *stops, stagger=0.0, breathe=0.0):
    """Leans every radial part through (time, state) stops; a stagger lets each of a kind start that much later than
    the one before, and breathe sways them a little against each other in a loop."""
    for kind, name, angles in PARTS:
        for n, angle in enumerate(angles):
            late = stagger * n if len(stops) > 1 else 0.0
            keys = []
            for at, (time, state) in enumerate(stops):
                # A stop holds until the stagger is over, and the last one of a move comes as late as its part started
                if at and late and stops[at - 1][1] is not state:
                    keys.append((stops[at - 1][0] + late * (time - stops[at - 1][0]), stops[at - 1][1][kind]))
                keys.append((time, state[kind]))
            if breathe:
                size = breathe * (1.0 if kind in ("petal", "cup", "tendril", "tendril_tip") else 0.35)
                steps, value = 6, keys[0][1]
                keys = [(clip.length * k / steps, value + size * math.sin(math.tau * (k / steps + n * 0.37))) for k in range(steps + 1)]
            lean_keys(clip, name % (n + 1), angle, keys)
    return clip


def bloom_clips():
    clips = {}

    idle = clips["idle"] = Clip(3.6, loop=True)
    flower(idle, (0, SHUT), breathe=4)
    act(idle, {}, *((3.6 * k / 4, {"Crown": (4 * math.sin(math.tau * k / 4), 0, 4 * math.cos(math.tau * k / 4)),
                                    "Neck": (-2 * math.cos(math.tau * k / 4), 0, 3 * math.sin(math.tau * k / 4))}) for k in range(5)))

    asleep = clips["dormant"] = Clip(5, loop=True)
    flower(asleep, (0, SLEEP), breathe=1.5)
    act(asleep, {"Neck": (-34, 0, 8), "Crown": (-62, 0, 10)}, (0, {}), (2.5, {"Neck": (-36, 0, 8), "Crown": (-66, 0, 10)}), (5, {}))

    bare = clips["open"] = Clip(2.4, loop=True)
    flower(bare, (0, BARE), breathe=2)
    act(bare, {"Neck": (8, 0, 0), "Crown": (10, 0, 0)}, (0, {}), (1.2, {"Neck": (6, 0, 2), "Crown": (13, 0, -3)}), (2.4, {}))
    beat = (1, 1, 1)
    for n in range(3):
        keys = [(0, *beat)]
        for pulse in range(3):
            start = pulse * 0.8 + n * 0.08
            keys += [(start + 0.12, 1.13, 1.1, 1.13), (start + 0.24, 0.98, 1, 0.98), (start + 0.34, 1.07, 1.05, 1.07), (start + 0.5, *beat)]
        bare.scale("Heart_%d" % (n + 1), *keys, (2.4, *beat))

    # Getting over a dead heart: wrapped tight, the flower hung low over its hearts, shuddering between slow breaths
    cower = clips["recover"] = Clip(1.6, loop=True)
    flower(cower, (0, dict(SHUT, guard=-7, tip=-9, sepal=-9, petal=-46, cup=-20, tendril=-26, tendril_tip=30)), breathe=3)
    bowed = {"Neck": (-24, 0, 5), "Crown": (-40, 0, 7), "Stalk": ((0, 0, 0), (0, -3, 0))}
    act(cower, bowed, (0, {}), *((0.1 * k, {"Neck": (-26, 0, 5 + 3 * (-1) ** k), "Crown": (-43, 4 * (-1) ** k, 7), "Stalk": ((0, 0, 1.2 * (-1) ** k), (0, -4, 0))})
                                for k in range(1, 8)),
        (1.15, {"Neck": (-19, 0, 5), "Crown": (-33, 0, 7), "Stalk": ((0, 0, 0), (0, -1, 0))}), (1.6, {}))

    rise = clips["rise"] = Clip(2.6).event(1.35, "roar")
    wide = dict(SHUT, guard=9, sepal=10, petal=26, cup=34, tendril=22)
    flower(rise, (0, SLEEP), (0.5, SLEEP), (1.35, wide), (1.9, wide), (2.6, SHUT))
    act(rise, {}, (0, {"Neck": (-34, 0, 8), "Crown": (-62, 0, 10)}), (0.5, {"Neck": (-38, 0, 8), "Crown": (-70, 0, 10), "Stalk": ((0, 0, 0), (0, -3, 0))}),
        (1.35, {"Neck": (10, 0, 0), "Crown": (20, 0, 0), "Stalk": ((0, 0, 0), (0, 3, 0))}), (1.6, {"Neck": (12, 0, 5), "Crown": (18, 14, 4)}),
        (1.85, {"Neck": (10, 0, -5), "Crown": (18, -14, -4)}), (2.6, {}))

    whip = clips["whip"] = Clip(0.85)
    flower(whip, (0, SHUT), (0.3, dict(SHUT, tendril=-24, tendril_tip=-20, petal=-10)), (0.45, dict(SHUT, tendril=34, tendril_tip=46, petal=8)), (0.85, SHUT))
    act(whip, {}, (0, {}), (0.3, {"Stalk": ((0, 0, 0), (0, 2.5, 0)), "Crown": (8, 0, 0)}), (0.45, {"Stalk": ((0, 0, 0), (0, -3, 0)), "Crown": (-14, 0, 0)}), (0.85, {}))

    sweep = clips["sweep"] = Clip(2.2).event(1.25, "lash", hard=False)
    flower(sweep, (0, SHUT), (1.05, dict(SHUT, petal=-14, tendril=-14)), (1.4, dict(SHUT, petal=14, tendril=24)), (2.2, SHUT))
    act(sweep, {}, (0, {}), (1.05, {"Stalk": (0, 34, 0), "Crown": (-8, 26, 0)}), (1.45, {"Stalk": (0, -30, 0), "Crown": (-4, -34, 0)}),
        (1.8, {"Stalk": (0, -10, 0), "Crown": (0, -8, 0)}), (2.2, {}))

    quake = clips["quake"] = Clip(2.0).event(1.25, "impact")
    clench = dict(SHUT, guard=-5, sepal=-8, petal=-34, cup=-14, tendril=-20)
    burst = dict(SHUT, guard=7, sepal=12, petal=20, cup=26, tendril=32, tendril_tip=24)
    flower(quake, (0, SHUT), (0.95, clench), (1.1, clench), (1.25, burst), (1.5, burst), (2.0, SHUT))
    act(quake, {}, (0, {}), (0.95, {"Stalk": ((0, 0, 0), (0, 9, 0)), "Neck": (10, 0, 0), "Crown": (14, 0, 0)}),
        (1.1, {"Stalk": ((0, 0, 0), (0, 10, 0)), "Neck": (10, 0, 0), "Crown": (14, 0, 0)}),
        (1.25, {"Stalk": ((0, 0, 0), (0, -6, 0)), "Neck": (-14, 0, 0), "Crown": (-22, 0, 0)}),
        (1.5, {"Stalk": ((0, 0, 0), (0, -4, 0)), "Neck": (-9, 0, 0), "Crown": (-14, 0, 0)}), (2.0, {}))

    seeds = clips["seeds"] = Clip(1.6).event(0.85, "release")
    flower(seeds, (0, SHUT), (0.7, dict(SHUT, petal=-44, cup=-22)), (0.85, dict(SHUT, petal=22, cup=40)), (1.1, dict(SHUT, petal=18, cup=30)), (1.6, SHUT))
    act(seeds, {}, (0, {}), (0.7, {"Stalk": ((0, 0, 0), (0, -4, 0)), "Pistil": ((0, 0, 0), (0, -6, 0))}),
        (0.85, {"Stalk": ((0, 0, 0), (0, 4, 0)), "Pistil": ((0, 0, 0), (0, 6, 0))}), (1.6, {}))

    spokes = clips["spokes"] = Clip(1.5)
    flower(spokes, (0, SHUT), (0.6, dict(SHUT, tendril=-30, tendril_tip=-30, petal=12)), (0.85, dict(SHUT, tendril=48, tendril_tip=60, petal=-16)),
           (1.15, dict(SHUT, tendril=46, tendril_tip=56, petal=-12)), (1.5, SHUT))
    act(spokes, {}, (0, {}), (0.6, {"Stalk": ((0, 18, 0), (0, 4, 0)), "Crown": (6, 0, 0)}), (0.85, {"Stalk": ((0, -10, 0), (0, -5, 0)), "Crown": (-18, 0, 0)}),
        (1.15, {"Stalk": ((0, -8, 0), (0, -4, 0)), "Crown": (-14, 0, 0)}), (1.5, {}))

    peel = clips["peel"] = Clip(2.7).event(0.15, "peel", hard=False).event(2.2, "bare", hard=False)
    flower(peel, (0, SHUT), (0.15, SHUT), (2.2, BARE), (2.7, BARE), stagger=0.09)
    act(peel, {}, (0, {}), (0.6, {"Neck": (-6, 0, 3), "Crown": (-10, 0, 4)}), (1.4, {"Neck": (3, 0, -4), "Crown": (2, 0, -6)}),
        (2.2, {"Neck": (8, 0, 0), "Crown": (10, 0, 0)}), (2.7, {"Neck": (8, 0, 0), "Crown": (10, 0, 0)}))

    close = clips["close"] = Clip(0.9)
    tight = dict(SHUT, guard=-6, tip=-6, sepal=-6, petal=-16)
    flower(close, (0, BARE), (0.4, tight), (0.9, SHUT))
    act(close, {}, (0, {"Neck": (8, 0, 0), "Crown": (10, 0, 0)}), (0.4, {"Neck": (-8, 0, 0), "Crown": (-12, 0, 0)}), (0.9, {}))

    shriek = clips["shriek"] = Clip(1.9).event(0.55, "roar")
    flower(shriek, (0, BARE), (0.4, tight), (0.55, dict(tight, petal=34, cup=44, tendril=40)), (1.35, dict(SHUT, petal=28, cup=38, tendril=30)), (1.9, SHUT))
    act(shriek, {}, (0, {"Neck": (8, 0, 0), "Crown": (10, 0, 0)}), (0.4, {"Neck": (-16, 0, 0), "Crown": (-24, 0, 0)}), (0.55, {"Neck": (14, 0, 0), "Crown": (22, 0, 0)}),
        (0.75, {"Neck": (12, 0, 9), "Crown": (18, 16, 8)}), (0.95, {"Neck": (12, 0, -9), "Crown": (18, -16, -8)}),
        (1.15, {"Neck": (10, 0, 6), "Crown": (14, 10, 5)}), (1.35, {"Neck": (8, 0, -3), "Crown": (10, -5, -3)}), (1.9, {}))

    hurt = clips["hurt"] = Clip(0.3)
    act(hurt, {}, (0, {}), (0.08, {"Neck": (4, 0, -5), "Crown": (6, 0, -6)}), (0.18, {"Neck": (-2, 0, 3), "Crown": (-3, 0, 3)}), (0.3, {}))

    # Petal by petal: every crown petal droops and lets go in turn, then the stalk gives way
    death = clips["death"] = Clip(5)
    act(death, {}, (0, {"Neck": (8, 0, 0), "Crown": (10, 0, 0)}), (0.35, {"Neck": (20, 0, 6), "Crown": (26, 0, 8)}), (0.7, {"Neck": (4, 0, -6), "Crown": (4, 0, -8)}),
        (2.2, {"Neck": (-14, 0, 6), "Crown": (-18, 0, 8)}), (3.6, {"Neck": (-26, 0, 9), "Crown": (-36, 0, 12), "Stalk": (-6, 0, 3)}),
        (4.25, {"Neck": (-58, 0, 12), "Crown": (-52, 0, 14), "Stalk": ((-24, 0, 8), (0, -4, 0))}),
        (4.5, {"Neck": (-52, 0, 12), "Crown": (-48, 0, 14), "Stalk": ((-21, 0, 8), (0, -4, 0))}),
        (5, {"Neck": (-56, 0, 12), "Crown": (-52, 0, 14), "Stalk": ((-24, 0, 8), (0, -7, 0))}))
    death.event(4.25, "fall")
    for n, angle in enumerate(CROWN):
        go = 0.6 + (n * 3 % 7) * 0.42
        death.event(round(go + 0.3, 2), "wilt", hard=False)
        name = "Petal_%d" % (n + 1)
        lean_keys(death, name, angle, [(0, BARE["petal"]), (go, 34), (go + 0.5, 104), (go + 0.9, 120), (5, 120)])
        x, y, z = out(angle, 16, -14)
        death.pos(name, (0, 0, 0, 0), (go + 0.3, 0, 0, 0), (go + 0.9, x, y, z), (5, x, y, z))
        death.scale(name, (0, 1, 1, 1), (go + 0.35, 1, 1, 1), (go + 1.0, 0.002, 0.002, 0.002), (5, 0.002, 0.002, 0.002))
    for n, angle in enumerate(CUP):
        lean_keys(death, "Cup_%d" % (n + 1), angle, [(0, BARE["cup"]), (2.4 + n * 0.2, 48), (3.6 + n * 0.12, 116), (5, 124)])
    for kind, name, angles in PARTS:
        if kind in ("petal", "cup"):
            continue
        droop = dict(guard=90, tip=70, sepal=96, tendril=74, tendril_tip=52)[kind]
        for n, angle in enumerate(angles):
            lean_keys(death, name % (n + 1), angle, [(0, BARE[kind]), (1 + n * 0.4, BARE[kind] + 4), (2.6 + n * 0.5, droop), (5, droop)])
    return clips


# ---- the antlered one -----------------------------------------------------------------------------

UPPER_F, LOWER_F, UPPER_B, LOWER_B = "ThighF%s", "ShinF%s", "ThighB%s", "ShinB%s"


TIMBER = ramp("1b1521 2e2026 45292b 60372c 805035 a97141 ce9252 edbd78")
LICHEN = ramp("10252b 183b37 23513c 376d40 5b9044 87b248 c3d460 e0e981")
SHALE = ramp("161626 292635 3e3a48 595462 807877 aaa08c")
BONE = ramp("674539 976640 be8b54 d9ae6b eac787 f8e0aa fff2cf")


def old_wood(t):
    a, b = grid(t)
    groove = a // 4
    strip, v = divmod(b + hash2(groove, 0, 4) % 17, 20)
    knot = hash2(groove, strip, 34)
    cut = a % 4 == 0 and v > 9 and knot % 3 == 0
    tone = 3 + (t.ny > .55) - (t.ny < -.3) + (knot % 5 == 0) - (knot % 4 == 1 or cut)
    return pick(TIMBER, tone - (t.py < 17) - cut)


def canopy(t):
    """Stepped leaf clusters, bright across the crown and cool under the eaves."""
    a, b = grid(t)
    col = a // 6
    row, v = divmod(b + hash2(col, 1, 25) % 5, 6)
    leaf = hash2(col, row, 81)
    shade = 3 + (t.py > 110) + 2 * (t.ny > .6) - 2 * (t.ny < -.5)
    tip = v < 2 and 0 < a % 6 < 5
    return pick(LICHEN, shade + (leaf % 4 == 1) - (leaf % 6 == 0) + tip - (v == 5))


def mask(t):
    a, b = grid(t)
    chip = hash2(a // 4, b // 7, 73)
    return pick(BONE, 4 + (t.ny > .5) - (t.ny < -.2) - (chip % 8 == 1) + (chip % 9 == 2))


def antler(t):
    if t.py > 124 or t.pz < -44 or abs(t.px) > 39:
        return mask(t)
    tone = 3 + (t.py > 96) + (t.py > 107) + (t.ny > .4) - (t.ny < -.35)
    return pick(TIMBER, tone - (hash2(t.x // 3, t.y // 13, 7) % 4 == 1))


def shale(t):
    a, b = grid(t)
    vein = hash2((a + b // 3) // 8, b // 7, 12)
    return pick(SHALE, 2 + (t.ny > .5) - (t.ny < -.4) + (vein % 5 == 1) - (vein % 7 == 0))


def guard_stone(t):
    """A worn gold lozenge on the outward face of each shoulder guard."""
    if abs(t.nx) > .7:
        radius = abs(int(t.pz) + 12) + abs(int(t.py) - 53)
        if radius < 2 or 4 <= radius <= 5:
            return BONE[4 if t.py > 52 else 2]
    if t.py < 47:
        return TIMBER[5 if t.py > 45.5 else 1]
    return shale(t)


def lantern(t):
    if t.ny > .6 or t.py > t.high - 1.5:
        return LICHEN[2]
    if t.ny < -.6 or t.py < t.low + 1:
        return TIMBER[4]
    return GLOW[2 if abs(t.x - t.w // 2) < 2 else 1 if 1 < t.x < t.w - 2 else 0]


def stag_head(rig):
    limb(rig, "neck", "Neck", [(0, 50, -14, 11, 13), (0, 66, -25, 8, 10), (0, 82, -33, 6, 7)], old_wood, square=True)
    # A tiered mantle that follows the neck when the stag lowers its rack.
    for i, (y, z, width) in enumerate(((54, -23, 12), (63, -28, 10), (72, -32, 8.5))):
        rig.box("ruff", "Neck", (-width, y - 6, z - 10), (width, y + 5, z + 8), canopy, turn=(-22.5, 0, 0))
        mob.box_pair(rig, "tress", "Neck", (width - 3, y - 12 + i, z - 10.5), (width + 1, y + 2, z - 5), canopy)
    rig.box("throat", "Neck", (-4, 51, -35), (4, 74, -29), old_wood, turn=(-22.5, 0, 0))

    # Ivory plates over a dark core. Leave the mouth seam open so the roar reads in silhouette.
    rig.box("skull", "Head", (-8, 76, -42), (8, 89, -25), old_wood)
    rig.box("face", "Head", (-5.5, 76, -54), (5.5, 84, -38), mask, turn=(-22.5, 0, 0))
    rig.box("nose", "Head", (-4.5, 74, -56), (4.5, 79.5, -52), shale)
    mob.box_pair(rig, "nostril", "Head", (1.5, 76, -56.25), (3.5, 78.5, -55), lambda t: SHALE[0])
    mob.box_pair(rig, "socket", "Head", (4.5, 79, -44), (8.6, 86, -35), lambda t: SHALE[0])
    mob.box_pair(rig, "eye", "Head", (5.5, 81, -44.3), (8.9, 84, -38), lambda t: GLOW[2 if t.py > 82 else 1])
    mob.box_pair(rig, "brow", "Head", (3, 84, -45), (10, 88, -34), mask, turn=(0, 0, 22.5))
    mob.box_pair(rig, "cheek", "Head", (5, 76, -43), (9, 80, -32), mask, turn=(-22.5, 0, 0))
    rig.box("crown", "Head", (-5, 84, -43), (5, 91, -30), mask)
    rig.box("seal", "Head", (-3, 84, -45.25), (3, 90, -42), shale, turn=(0, 0, 45))
    rig.box("brow light", "Head", (-1.5, 85.5, -45.75), (1.5, 88.5, -44), lambda t: GLOW[1], turn=(0, 0, 45))
    mob.box_pair(rig, "ear", "Head", (6, 82, -31), (19, 88, -26), old_wood, turn=(0, -22.5, 22.5))
    mob.box_pair(rig, "inner ear", "Head", (9, 83.5, -31.5), (17, 86.5, -30), lambda t: TIMBER[5],
                 turn=(0, -22.5, 22.5), about=(12.5, 85, -28.5))
    rig.box("jaw", "Jaw", (-4.5, 72.5, -54), (4.5, 76, -34), old_wood, turn=(-22.5, 0, 0))
    rig.box("chin", "Jaw", (-4, 70, -54.25), (4, 73, -49), mask)
    rig.box("beard", "Jaw", (-3.5, 61, -49), (3.5, 74, -42), canopy)
    rig.box("beard tip", "Jaw", (-2, 56, -48), (2, 62, -44), canopy)


def stag_antler(rig, side, name):
    """Keep the whole tree on its antler bone. The death effect lights these two groups separately."""
    rig.bone(name, (4 * side, 87, -31), "Head")

    def grow(part, path):
        limb(rig, part, name, [(x * side, y, z, r) for x, y, z, r in path], antler, square=True)

    grow("beam", [(4, 86, -31, 4), (13, 98, -28, 3.8), (25, 106, -27, 3.4),
                  (28, 118, -31, 2.8), (24, 133, -34, 1.5)])
    grow("brow tine", [(7, 91, -32, 2.6), (10, 95, -44, 2.2), (9, 104, -51, .6)])
    grow("inner tine", [(16, 100, -28, 2.8), (14, 112, -31, 2.4), (8, 121, -33, .7)])
    grow("outer tine", [(24, 106, -27, 3), (39, 111, -20, 2.5), (44, 125, -17, .9)])
    grow("fork", [(28, 116, -31, 2.5), (36, 121, -39, 2), (38, 130, -43, .6)])
    grow("spur", [(34, 109, -23, 2), (44, 109, -29, 1.6), (48, 116, -32, .5)])

    # The stepped crowns leave daylight between forks. One lost bough breaks the symmetry.
    for n, (x, y, z, w) in enumerate(((24, 128, -33, 10), (43, 119, -17, 8), (36, 125, -43, 7))):
        if side < 0 and n == 1:
            continue
        x *= side
        rig.box("leaves", name, (x - w, y - 4, z - w), (x + w, y + 4, z + w), canopy)
        rig.box("crown", name, (x - w + 3, y + 3, z - w + 2), (x + w - 2, y + 9, z + w - 3), canopy)
        if n == 2:
            continue
        x += side * (4 if n else -6)
        z -= 4
        rig.box("vine", name, (x - .6, y - 12, z - .6), (x + .6, y - 3, z + .6), lambda t: LICHEN[1])
        rig.box("lantern", name, (x - 2.5, y - 19, z - 2.5), (x + 2.5, y - 11, z + 2.5), lantern, bottom=.75)


def stag_body(rig):
    rig.box("chest", "Body", (-16.25, 33, -24), (16.25, 63, 2), old_wood)
    rig.box("flanks", "Body", (-13, 37, 0), (13, 59, 29), old_wood)
    rig.box("saddle", "Body", (-14, 54, -2), (14, 62, 25), canopy)
    rig.box("withers", "Body", (-13, 61, -18), (13, 68, 4), canopy)
    for z, low, top, width in ((-3, 43, 58.8, 17), (5, 39, 58.3, 15), (13, 48, 58.8, 14.5), (20.5, 51, 58.3, 15)):
        mob.box_pair(rig, "hanging moss", "Body", (width - 4, low, z - 4.1), (width, top, z + 4.1), canopy)
    rig.box("breast", "Body", (-11, 36, -31), (11, 57, -21), shale, bottom=.7)
    rig.box("keel", "Body", (-4, 34, -32), (4, 52, -27), mask, bottom=.55)
    mob.box_pair(rig, "guard", "Body", (13, 44, -22), (22, 61, -3), guard_stone)
    mob.box_pair(rig, "epaulet", "Body", (12, 59, -23), (23, 64, -2), canopy)
    mob.box_pair(rig, "lower guard", "Body", (14, 38, -20), (20, 45, -5), shale, bottom=.8)

    # A rounded growth of hot sap pushes out between the split bark under the swinging tail.
    limb(rig, "sap", "Body", [(0, 48, 27, 9.5, 10), (0, 48, 33.5, 8.5, 9), (0, 48, 37, 4.5, 5)],
         garden.ember(7), caps=(False, True))
    mob.box_pair(rig, "split", "Body", (8, 40, 25), (13.5, 56, 34), old_wood, top=.75)
    mob.box_pair(rig, "upper bark", "Body", (3.5, 51.5, 25), (8, 62.5, 33), old_wood, turn=(0, 0, 45), top=.65)
    mob.box_pair(rig, "lower bark", "Body", (3.5, 33.5, 25), (8, 44.5, 33), old_wood, turn=(0, 0, -45), bottom=.65)
    rig.box("tail", "Tail", (-3.5, 55, 26), (3.5, 61, 39), canopy, turn=(-22.5, 0, 0))
    for x, z, h in ((-8, 20, 5), (7, 17, 7), (3, 22, 4)):
        rig.box("stem", "Body", (x - 1, 61, z - 1), (x + 1, 62 + h, z + 1), mask)
        rig.box("cap", "Body", (x - 3, 61 + h, z - 3), (x + 3, 64 + h, z + 3), lambda t: GLOW[0] if t.ny < 0 else TIMBER[6])


def stag_hoof(t):
    if t.py < 1 or t.nz < -.5 and abs(abs(t.px) - 12) < .6:
        return SHALE[0]
    return shale(t)


def stag_legs(rig):
    for tag, s in (("R", 1), ("L", -1)):
        rig.bone(UPPER_F % tag, (11 * s, 45, -13), "Body")
        rig.bone(LOWER_F % tag, (12 * s, 24, -14), UPPER_F % tag)
        rig.bone(UPPER_B % tag, (10 * s, 47, 20), "Body")
        rig.bone(LOWER_B % tag, (12 * s, 23, 27), UPPER_B % tag)

    mob.box_pair(rig, "foreleg", UPPER_F % "*", (6, 23, -20), (17, 47, -7), old_wood, bottom=.76)
    mob.box_pair(rig, "cannon", LOWER_F % "*", (8.5, 4, -17.5), (15.5, 26, -10.5), old_wood)
    mob.box_pair(rig, "knee", LOWER_F % "*", (7.5, 20, -20), (16.5, 29, -14), shale, bottom=.7)
    mob.box_pair(rig, "haunch", UPPER_B % "*", (5, 32, 11), (17, 54, 28), old_wood, bottom=.8)
    mob.loft_pair(rig, "stifle", UPPER_B % "*", [mob.quad((12, 22, 27), 4, 5), mob.quad((11, 38, 19), 5, 7)], old_wood)
    mob.loft_pair(rig, "hock", LOWER_B % "*", [mob.quad((12, 4, 22), 3.5, 4), mob.quad((12, 26, 27), 3.5, 4)], old_wood)
    for bone, z in ((LOWER_F % "*", -14), (LOWER_B % "*", 22)):
        mob.box_pair(rig, "hoof", bone, (7, 0, z - 7), (17, 5, z + 4), stag_hoof)
        mob.box_pair(rig, "fetlock", bone, (7.5, 4.5, z - 4), (16.5, 11, z + 5), canopy)
        mob.box_pair(rig, "band", bone, (8, 10, z - 4.5), (16, 12, z + 5.5), mask)


def build_stag():
    rig = garden.Rig("antlered_one", 1024)
    rig.bone("Body", (0, 44, 2))
    rig.bone("Neck", (0, 53, -17), "Body")
    rig.bone("Head", (0, 79, -32), "Neck")
    rig.bone("Jaw", (0, 76, -36), "Head")
    rig.bone("Tail", (0, 52, 30), "Body")
    stag_body(rig)
    stag_head(rig)
    stag_antler(rig, 1, "AntlerR")
    stag_antler(rig, -1, "AntlerL")
    stag_legs(rig)
    garden.add_root(rig, 15)
    garden.add_boulder(rig, 14)
    return rig


def legs(fr=(0, 0), fl=(0, 0), br=(0, 0), bl=(0, 0)):
    """Each leg's thigh and shin turns about x: positive swings it forward."""
    pose = {}
    for tag, upper, lower, (thigh, shin) in (("R", UPPER_F, LOWER_F, fr), ("L", UPPER_F, LOWER_F, fl), ("R", UPPER_B, LOWER_B, br), ("L", UPPER_B, LOWER_B, bl)):
        pose[upper % tag] = (thigh, 0, 0)
        pose[lower % tag] = (shin, 0, 0)
    return pose


def body(tilt=(0, 0, 0), shift=(0, 0, 0), neck=(0, 0, 0), head=(0, 0, 0), jaw=0, tail=0, **leg):
    pose = {"Body": (tilt, shift), "Neck": neck, "Head": head, "Jaw": (jaw, 0, 0), "Tail": (tail, 0, 0)}
    pose.update(legs(**leg))
    return pose


# A foreleg's and a hind leg's hip, knee and sole (y, z), as build_stag's bones stand
FORELEG, HINDLEG = ((45, -13), (24, -14), (0, -13.5)), ((47, 20), (23, 27), (0, 21.5))


def footed(tilt=0, drop=0, back=0):
    """The legs that keep all four hooves where they stand while the body sinks by drop, moves back and tilts nose up:
    the knees go forward."""
    def turns(hip, knee, sole):
        lean = lambda dy, dz: math.atan2(-dz, -dy)
        t = math.radians(tilt)
        y, z = hip[0] - 44, hip[1] - 2
        y, z = 44 - drop + y * math.cos(t) - z * math.sin(t), 2 + back + y * math.sin(t) + z * math.cos(t)
        dy, dz = sole[0] - y, sole[1] - z
        upper, lower = math.dist(hip, knee), math.dist(knee, sole)
        reach = min(math.hypot(dy, dz), upper + lower - 1e-6)
        way = lean(dy, dz) - t
        thigh = way + math.acos((upper ** 2 + reach ** 2 - lower ** 2) / (2 * upper * reach)) - lean(knee[0] - hip[0], knee[1] - hip[1])
        shin = way - math.acos((lower ** 2 + reach ** 2 - upper ** 2) / (2 * lower * reach)) - lean(sole[0] - knee[0], sole[1] - knee[1])
        return round(math.degrees(thigh), 2), round(math.degrees(shin - thigh), 2)
    fore, hind = turns(*FORELEG), turns(*HINDLEG)
    return dict(tilt=(tilt, 0, 0), shift=(0, -drop, back), fr=fore, fl=fore, br=hind, bl=hind)


# The antlers leveled at what stands before it
LOWERED = dict(neck=(-52, 0, 0), head=(-22, 0, 0))


def stag_clips():
    clips = {}
    at_ease = body()

    idle = clips["idle"] = Clip(3.4, loop=True)
    act(idle, {}, (0, at_ease), (0.9, body(neck=(3, 7, 0), head=(-2, 9, 0), tail=8)), (1.7, body(shift=(0, -1.1, 0), tilt=(0.6, 0, 0), neck=(1, 0, 0), head=(3, 0, 3), fr=(2, -4), fl=(2, -4), br=(-2, 4), bl=(-2, 4))),
        (2.6, body(neck=(3, -8, 0), head=(-2, -9, 0), tail=-6)), (3.4, at_ease))

    def stride(length, count, reach, bend, bob, gait, **extra):
        """A loop of a gait: gait gives each leg's place in the cycle; a leg swings back planted, then folds forward."""
        clip = Clip(length, loop=True)
        poses = []
        for k in range(count + 1):
            pose = {}
            for tag, where in gait.items():
                phase = (k / count + where) % 1.0
                swing = reach * math.cos(math.tau * phase)
                fold = bend * max(0.0, math.sin(math.tau * (phase - 0.5)))
                rear = tag[0] == "b"
                pose[tag] = (swing + (fold * 0.35), -fold if not rear else -fold * 0.7)
            lift = bob * math.sin(math.tau * 2 * k / count)
            poses.append((length * k / count, body(shift=(0, lift, 0), **pose, **extra)))
        return act(clip, {}, *poses)

    # A leg swings at reach degrees over a 45 px leg: a stride of 3.4 blocks a second
    clips["walk"] = stride(1.3, 12, 24, 42, 0.8, dict(fr=0, bl=0.25, fl=0.5, br=0.75), neck=(-6, 0, 0), head=(4, 0, 0))

    gallop = clips["gallop"] = Clip(0.5, loop=True)
    act(gallop, {}, (0, body(tilt=(-7, 0, 0), shift=(0, 1, 0), fr=(48, -14), fl=(38, -30), br=(-46, -8), bl=(-38, -14), **LOWERED)),
        (0.125, body(tilt=(-11, 0, 0), shift=(0, -3, 0), fr=(8, -4), fl=(20, -6), br=(-14, -46), bl=(-26, -36), **LOWERED)),
        (0.25, body(tilt=(-4, 0, 0), shift=(0, 0, 0), fr=(-36, -30), fl=(-24, -14), br=(34, -24), bl=(24, -36), **LOWERED)),
        (0.375, body(tilt=(-1, 0, 0), shift=(0, 4, 0), fr=(-8, -72), fl=(-20, -60), br=(12, 4), bl=(22, -4), **LOWERED)),
        (0.5, body(tilt=(-7, 0, 0), shift=(0, 1, 0), fr=(48, -14), fl=(38, -30), br=(-46, -8), bl=(-38, -14), **LOWERED)))

    # Lying down like a cow, its legs folded under it, the head on the ground before it
    folded = dict(fr=(62, -138), fl=(66, -142), br=(74, -118), bl=(70, -114))
    asleep = clips["dormant"] = Clip(5, loop=True)
    lying = body(shift=(0, -29, 0), neck=(-62, 14, 0), head=(38, 8, 6), tail=-10, **folded)
    act(asleep, {}, (0, lying), (2.5, body(shift=(0, -28, 0), tilt=(0.8, 0, 0), neck=(-61, 14, 0), head=(37, 8, 6), tail=-10, **folded)), (5, lying))

    # Its antlers sit in the stone: head down, it heaves back and forth on spread legs
    braced = dict(fr=(26, -8), fl=(20, -4), br=(-14, 6), bl=(-20, 10))
    stuck = clips["stuck"] = Clip(1.2, loop=True)
    jammed = body(tilt=(-6, 0, 0), shift=(0, -4, 0), jaw=-8, **LOWERED, **braced)
    act(stuck, {}, (0, jammed), (0.3, body(tilt=(-2, 3, 2), shift=(0, -5, 3), neck=(-46, -5, 5), head=(-26, -6, 6), jaw=-16, tail=20, fr=(32, -12), fl=(26, -8), br=(-8, -4), bl=(-14, 0))),
        (0.6, jammed), (0.9, body(tilt=(-2, -3, -2), shift=(0, -5, 3), neck=(-46, 5, -5), head=(-26, 6, -6), jaw=-16, tail=-14, fr=(32, -12), fl=(26, -8), br=(-8, -4), bl=(-14, 0))), (1.2, jammed))

    # It gets up and bellows
    roar = clips["roar"] = Clip(2.6).event(1.35, "roar")
    act(roar, {}, (0, lying), (0.45, body(tilt=(-10, 0, 0), shift=(0, -16, 0), neck=(-30, 0, 0), head=(6, 0, 0), fr=(40, -96), fl=(52, -110), br=(18, -34), bl=(14, -28))),
        (0.9, body(tilt=(-3, 0, 0), shift=(0, -3, 0), neck=(-34, 0, 0), head=(-14, 0, 0), fr=(6, -8), fl=(4, -6), br=(-4, 6), bl=(-4, 6))),
        (1.35, body(tilt=(8, 0, 0), shift=(0, 1, 0), neck=(24, 0, 0), head=(30, 0, 0), jaw=-26, tail=24)),
        (1.6, body(tilt=(8, 0, 0), shift=(0, 1, 0), neck=(26, 5, 0), head=(32, 8, 4), jaw=-28, tail=24)),
        (1.95, body(tilt=(7, 0, 0), shift=(0, 1, 0), neck=(24, -5, 0), head=(30, -8, -4), jaw=-26, tail=20)), (2.6, at_ease))

    # Two scrapes of a hoof with the antlers coming down, a last breath back, and it goes
    paw = clips["paw"] = Clip(1.5).event(0.42, "hoof").event(0.85, "hoof").event(1.3, "go", hard=False)
    low = dict(neck=(-44, 0, 0), head=(-18, 0, 0))
    act(paw, {}, (0, at_ease), (0.26, body(tilt=(-2, 0, 0), shift=(0, -1, 2), neck=(-28, 0, 0), head=(-10, 0, 0), fr=(42, -74), tail=12)),
        (0.42, body(tilt=(-4, 0, 0), shift=(0, -2, 2), neck=(-36, 0, 0), head=(-14, 0, 0), fr=(-26, -10), tail=12)),
        (0.68, body(tilt=(-4, 0, 0), shift=(0, -2, 3), fr=(42, -74), tail=16, **low)), (0.85, body(tilt=(-6, 0, 0), shift=(0, -3, 3), fr=(-26, -10), tail=16, **low)),
        (1.15, body(tilt=(-3, 0, 0), shift=(0, -7, 9), fr=(24, -36), fl=(30, -44), br=(30, -40), bl=(24, -34), tail=24, **LOWERED)),
        (1.3, body(tilt=(-5, 0, 0), shift=(0, -6, 7), fr=(24, -34), fl=(30, -40), br=(22, -34), bl=(16, -28), tail=24, **LOWERED)),
        (1.5, body(tilt=(-7, 0, 0), shift=(0, 1, 0), fr=(48, -14), fl=(38, -30), br=(-46, -8), bl=(-38, -14), **LOWERED)))

    crash = clips["crash"] = Clip(0.9).event(0.07, "ram")
    act(crash, {}, (0, body(tilt=(-7, 0, 0), shift=(0, 1, 0), fr=(48, -14), fl=(38, -30), br=(-46, -8), bl=(-38, -14), **LOWERED)),
        (0.07, body(tilt=(-11, 0, 0), shift=(0, 2, -7), neck=(-54, 0, 0), head=(-14, 0, 0), jaw=-20, tail=40, fr=(36, -44), fl=(28, -40), br=(-30, -20), bl=(-24, -30))),
        (0.3, body(tilt=(-1, 0, 0), shift=(0, -7, 1), neck=(-50, 4, 5), head=(-24, 4, 5), jaw=-22, tail=-20, fr=(34, -24), fl=(28, -18), br=(6, -20), bl=(-2, -12))),
        (0.55, body(tilt=(-4, 0, 0), shift=(0, -5, 0), neck=(-52, -3, -3), head=(-22, -3, -3), jaw=-12, tail=10, **braced)), (0.9, jammed))

    free = clips["free"] = Clip(1.2)
    act(free, {}, (0, jammed), (0.35, body(tilt=(-10, 0, 0), shift=(0, -6, -2), jaw=-10, fr=(30, -20), fl=(24, -16), br=(-8, -8), bl=(-14, -4), **LOWERED)),
        (0.55, body(tilt=(9, 0, 0), shift=(0, 1, 6), neck=(18, 0, 0), head=(12, 0, 0), jaw=-18, fr=(24, -40), fl=(16, -28), br=(6, -6), bl=(2, -2))),
        (0.75, body(tilt=(3, 0, 0), shift=(0, -2, 4), neck=(2, 12, 8), head=(-4, 14, 10), fr=(4, -8), fl=(2, -6))),
        (0.92, body(shift=(0, -1, 2), neck=(-2, -10, -7), head=(-4, -12, -9))), (1.2, at_ease))

    skid = clips["skid"] = Clip(0.9)
    act(skid, {}, (0, body(tilt=(-7, 0, 0), shift=(0, 1, 0), fr=(48, -14), fl=(38, -30), br=(-46, -8), bl=(-38, -14), **LOWERED)),
        (0.25, body(tilt=(10, 0, 0), shift=(0, -8, 4), neck=(4, 0, 0), head=(6, 0, 0), fr=(44, -10), fl=(38, -6), br=(46, -52), bl=(40, -46))),
        (0.5, body(tilt=(7, 0, 0), shift=(0, -6, 2), neck=(-4, 0, 0), head=(4, 0, 0), fr=(34, -12), fl=(28, -8), br=(34, -40), bl=(28, -36))), (0.9, at_ease))

    # The antlers swing low from its right to its left through everything before it
    antlers = clips["antlers"] = Clip(1.6).event(0.85, "impact")
    act(antlers, {}, (0, at_ease), (0.55, body(tilt=(-3, -9, 0), shift=(0, -3, 3), neck=(-30, -38, 0), head=(-20, -26, -10), fr=(14, -20), fl=(-6, 0))),
        (0.7, body(tilt=(-3, -10, 0), shift=(0, -3, 4), neck=(-32, -42, 0), head=(-20, -28, -12), fr=(16, -24), fl=(-6, 0))),
        (0.85, body(tilt=(-8, 3, 0), shift=(0, -4, -5), neck=(-50, 6, 0), head=(-24, 4, 0), fr=(24, -8), fl=(4, -8))),
        (1.0, body(tilt=(-7, 11, 0), shift=(0, -4, -4), neck=(-42, 40, 0), head=(-20, 28, 10), fr=(20, -6), fl=(12, -14))),
        (1.2, body(tilt=(-4, 8, 0), shift=(0, -2, -2), neck=(-26, 30, 0), head=(-10, 18, 6), fr=(10, -4), fl=(6, -8))), (1.6, at_ease))

    # Up on its haunches, then both forehooves into the floor
    stomp = clips["stomp"] = Clip(1.8).event(1.0, "impact")
    reared = dict(fr=(58, -84), fl=(44, -70), br=(-28, -12), bl=(-32, -8))
    act(stomp, {}, (0, at_ease), (0.3, body(tilt=(-5, 0, 0), shift=(0, -5, 3), neck=(-14, 0, 0), fr=(18, -34), fl=(18, -34), br=(16, -26), bl=(16, -26))),
        (0.75, body(tilt=(34, 0, 0), shift=(0, 9, 6), neck=(2, 0, 0), head=(-14, 0, 0), jaw=-14, tail=-20, **reared)),
        (0.86, body(tilt=(35, 0, 0), shift=(0, 9.5, 6), neck=(4, 0, 0), head=(-14, 0, 0), jaw=-16, tail=-20, **reared)),
        (1.0, body(tilt=(-7, 0, 0), shift=(0, -5, -2), neck=(-26, 0, 0), head=(-8, 0, 0), jaw=-6, tail=20, fr=(16, -12), fl=(20, -16), br=(4, -10), bl=(4, -10))),
        (1.25, body(tilt=(-5, 0, 0), shift=(0, -4, -1), neck=(-20, 0, 0), head=(-6, 0, 0), fr=(12, -8), fl=(16, -12), br=(2, -6), bl=(2, -6))), (1.8, at_ease))

    # It looks back over its shoulder, tucks, and both hind legs shoot out
    kick = clips["kick"] = Clip(1.35).event(0.8, "impact")
    act(kick, {}, (0, at_ease), (0.35, body(tilt=(3, 0, 0), shift=(0, -2, 0), neck=(4, 40, 0), head=(0, 36, 0), tail=20)),
        (0.65, body(tilt=(-14, 0, 0), shift=(0, 1, -3), neck=(-14, 16, 0), head=(-4, 14, 0), tail=30, fr=(20, -10), fl=(18, -8), br=(52, -96), bl=(48, -92))),
        (0.8, body(tilt=(-22, 0, 0), shift=(0, 4, -6), neck=(-6, 0, 0), head=(8, 0, 0), jaw=-10, tail=50, fr=(30, -8), fl=(28, -6), br=(-62, 6), bl=(-56, 4))),
        (0.95, body(tilt=(-19, 0, 0), shift=(0, 3, -5), neck=(-6, 0, 0), head=(6, 0, 0), tail=40, fr=(26, -8), fl=(24, -6), br=(-50, -4), bl=(-44, -6))), (1.35, at_ease))

    # It sinks low over all four legs and holds, looking up at where it goes; springs, tucks up over the top, reaches down
    # with every hoof and comes in with its whole weight. Its fight carries it through the air: this only moves the limbs
    leap = clips["leap"] = Clip(2.7).event(0.8, "leave", hard=False).event(1.85, "impact")
    act(leap, {}, (0, at_ease), (0.35, body(neck=(-16, 0, 0), head=(6, 0, 0), tail=10, **footed(1, 12, 3))),
        (0.65, body(neck=(-30, 0, 0), head=(18, 0, 0), jaw=-8, tail=20, **footed(3, 17, 5))),
        (0.8, body(tilt=(16, 0, 0), shift=(0, 2, -3), neck=(-8, 0, 0), head=(4, 0, 0), jaw=-12, tail=-10, fr=(46, -84), fl=(38, -74), br=(-34, 4), bl=(-38, 2))),
        (1.05, body(tilt=(13, 0, 0), shift=(0, 0, 0), neck=(-14, 0, 0), head=(2, 0, 0), jaw=-10, tail=-24, fr=(64, -112), fl=(56, -102), br=(-52, -26), bl=(-46, -34))),
        (1.35, body(tilt=(-2, 0, 0), shift=(0, 0, 0), neck=(-22, 0, 0), head=(-6, 0, 0), tail=-10, fr=(54, -78), fl=(48, -70), br=(6, -78), bl=(0, -70))),
        (1.7, body(tilt=(-12, 0, 0), shift=(0, 0, 0), neck=(-12, 0, 0), head=(-4, 0, 0), jaw=-10, tail=30, fr=(34, -20), fl=(28, -14), br=(38, -46), bl=(32, -40))),
        (1.85, body(neck=(-34, 0, 0), head=(-14, 0, 0), jaw=-14, tail=34, **footed(-3, 14))),
        (2.0, body(neck=(-40, 0, 0), head=(-18, 0, 0), jaw=-8, tail=10, **footed(-4, 18))),
        (2.3, body(neck=(-18, 0, 0), head=(-6, 0, 0), **footed(-1, 7))), (2.7, at_ease))

    enrage = clips["enrage"] = Clip(2.1).event(0.75, "roar").event(1.45, "hoof")
    act(enrage, {}, (0, at_ease), (0.4, body(tilt=(-4, 0, 0), shift=(0, -5, 3), neck=(-40, 0, 0), head=(-20, 0, 0), fr=(10, -16), fl=(10, -16), br=(8, -14), bl=(8, -14))),
        (0.75, body(tilt=(24, 0, 0), shift=(0, 6, 4), neck=(20, 0, 0), head=(26, 0, 0), jaw=-30, tail=30, fr=(50, -70), fl=(34, -50), br=(-18, -8), bl=(-22, -4))),
        (0.95, body(tilt=(26, 0, 0), shift=(0, 7, 4), neck=(22, 9, 0), head=(28, 12, 5), jaw=-32, tail=30, fr=(34, -50), fl=(52, -74), br=(-20, -8), bl=(-24, -4))),
        (1.2, body(tilt=(25, 0, 0), shift=(0, 7, 4), neck=(20, -9, 0), head=(26, -12, -5), jaw=-30, tail=30, fr=(54, -76), fl=(36, -52), br=(-20, -8), bl=(-24, -4))),
        (1.45, body(tilt=(-6, 0, 0), shift=(0, -5, -1), neck=(-30, 0, 0), head=(-12, 0, 0), jaw=-8, fr=(14, -10), fl=(18, -14), br=(4, -10), bl=(4, -10))), (2.1, at_ease))

    hurt = clips["hurt"] = Clip(0.3)
    act(hurt, {}, (0, {"Neck": (0, 0, 0), "Head": (0, 0, 0)}), (0.08, {"Neck": (5, 4, 0), "Head": (7, 6, 0)}), (0.18, {"Neck": (-2, -1, 0), "Head": (-3, -2, 0)}), (0.3, {}))

    # The forelegs go first, then the hindquarters; it rolls onto its side and the light in it goes out
    death = clips["death"] = Clip(4).event(0.95, "wilt").event(1.75, "wilt").event(2.55, "fall")
    fallen = body(tilt=(0, 0, -78), shift=(4, -27, 0), neck=(-18, 0, 14), head=(-4, 0, 30), jaw=-12, tail=-16, fr=(26, -30), fl=(10, -16), br=(-18, -10), bl=(8, -30))
    act(death, {}, (0, at_ease), (0.4, body(tilt=(10, 0, 0), shift=(0, 1, 2), neck=(26, 0, 0), head=(26, 0, 0), jaw=-28, fr=(18, -24), fl=(6, -8))),
        (0.95, body(tilt=(-24, 0, 0), shift=(0, -14, -4), neck=(-12, 0, 6), head=(-8, 0, 6), jaw=-14, fr=(66, -120), fl=(60, -112), br=(16, -18), bl=(12, -14))),
        (1.3, body(tilt=(-22, 0, 2), shift=(0, -14, -4), neck=(8, 0, -8), head=(10, 0, -8), jaw=-20, fr=(66, -120), fl=(60, -112), br=(18, -20), bl=(14, -16))),
        (1.75, body(tilt=(-4, 0, -4), shift=(0, -27, -2), neck=(-20, 0, -4), head=(-10, 0, -6), jaw=-10, **folded)),
        (2.1, body(tilt=(-3, 0, -10), shift=(0, -27, -2), neck=(-6, 0, -10), head=(4, 0, -12), jaw=-16, **folded)), (2.55, fallen),
        (2.75, body(tilt=(0, 0, -74), shift=(4, -26, 0), neck=(-14, 0, 17), head=(0, 0, 33), jaw=-12, tail=-16, fr=(32, -36), fl=(16, -22), br=(-12, -14), bl=(14, -34))),
        (3.0, fallen), (4, fallen))
    return clips


if __name__ == "__main__":
    wanted = sys.argv[1:] or ["old_bloom", "antlered_one"]
    if "old_bloom" in wanted:
        mob.save(build_bloom(), bloom_clips(), GLOW)
    if "antlered_one" in wanted:
        mob.save(build_stag(), stag_clips(), GLOW,
                 lids=dict(lo=(5.5, 81, -44.3), hi=(8.9, 84, -38), colors="161626 9a6a45 d9ae6b f8e0aa", clip='dormant', margin=0.15))
