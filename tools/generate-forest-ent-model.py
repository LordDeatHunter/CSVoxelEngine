"""Deterministic generator of the forest ent, the surface boss that sleeps as an oak. Writes, under OpenGLTest/assets:

    models/entity/forest_ent.bbmodel        + textures/entities_emissive/forest_ent.png

the model with its embedded skin and clips, and the mask of what glows on it (its eyes). Contract:
ForestEnt.ValidateContent. Asleep the game draws a real grown oak in its place (EntOak) and of this model only the
groups TellFace and TellRoot, which lie on that oak's trunk: the lowest TELL_TOP pixels of it are a full log. The rest
pose is the same oak without its leaves, for the moments it wakes and settles: an upright trunk on the block grid, its
bark and its leaves the texels of the shipped tiles (blocks/oak_log_side.png, oak_log_top.png,
oak_leaves_textureless.png) at the tiles' own density. The leaves are painted in FOLIAGE, which the entity file names
(forest_ent.json, foliage.paint) for the game to turn into the tint of the forest it stands in; nothing but leaves and
moss goes into the groups listed there. Awake, every clip starts from AWAKE: the trunk's lower part comes apart into four legs whose roots were under the ground, two boughs swing down
into arms, and the bark over the face opens. Repainting one of those tiles means running this again. The groups Root_n
and Boulder_n are the roots and the giant acorns of its attacks, placed by GardenProps. Run from the repo root:
    python -I tools/generate-forest-ent-model.py
"""
import importlib.util
import json
import math
from pathlib import Path

from PIL import Image
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("garden_boss_kit", HERE / "garden_boss_kit.py")
garden = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(garden)
mob, ramp, hash2, grid, pick, limb = garden.mob, garden.ramp, garden.hash2, garden.grid, garden.pick, garden.limb
Clip, octagon = mob.Clip, mob.octagon

TILES = mob.ASSETS / "textures" / "blocks"
WOOD = ramp("2f1e1a 3f281e 4f3322 5e3f2b 6d4c34")  # oak_log_side.png and oak_log_top.png
FOLIAGE = (84, 138, 66)  # the foliage palette in the middle of the forest's climate: forest_ent.json's foliage.paint
TELL_TOP = 48  # ForestEntConfig.TellBlocks: no leaf of the oak hangs lower
GLOW = ramp("e8862a ffc24a fff0a8")
NUT = ramp("5f3f1c 85602a ab8238 cda654")
BLOCK = 16


def tile(name):
    image = Image.open(TILES / (name + ".png")).convert("RGBA")
    assert image.size == (32, 32), name
    return image.load()


def linear(c):
    c /= 255
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def gamma(c):
    return round(255 * max(0.0, min(1.0, 12.92 * c if c <= 0.0031308 else 1.055 * c ** (1 / 2.4) - 0.055)))


def tinted(gray):
    """A textureless texel in the forest's tint, as test-vertex.glsl's biome tint shows it."""
    k = linear(gray) / linear(98)
    return tuple(gamma(linear(c) * k) for c in FOLIAGE) + (255,)


SIDE, TOP, LEAF_TILE = tile("oak_log_side"), tile("oak_log_top"), tile("oak_leaves_textureless")
LEAVES = [tinted(g) for g in (69, 91, 109, 135)]
# The shared painters of bark, roots and moss in this tree's own colors
garden.BARK = WOOD[:4]
garden.LEAF = LEAVES


# ---- painters -------------------------------------------------------------------------------------

def on_blocks(t):
    """A texel's place on its block's tile: the model stands on the middle of a block."""
    if abs(t.ny) > 0.7:
        return math.floor((t.px + 8) * 2) % 32, math.floor((t.pz + 8) * 2) % 32
    across = t.pz if abs(t.nx) > abs(t.nz) else t.px
    return math.floor((across + 8) * 2) % 32, math.floor(-t.py * 2) % 32


def log(t):
    x, y = on_blocks(t)
    return (TOP if abs(t.ny) > 0.7 else SIDE)[x, y]


def wound(t):
    """The wood inside: dark, with the grain running down it."""
    a, b = grid(t)
    return WOOD[1 if (a + hash2(a, b // 9, 3) % 2) % 5 == 0 and abs(t.ny) < 0.7 else 0]


def quarter(sx, sz):
    """One quarter of the trunk: the log's bark on its two outer sides, raw wood on the others."""
    def paint(t):
        return log(t) if t.nx * sx > 0.7 or t.nz * sz > 0.7 else wound(t)
    return paint


def leaves(t):
    """The leaf tile. A hole shows the dark of the leaves behind it, and is open only along the edges of a clump."""
    x, y = on_blocks(t)
    gray = LEAF_TILE[x, y]
    if gray[3]:
        return tinted(gray[0])
    rim = min(t.x, t.y, t.w - 1 - t.x, t.h - 1 - t.y)
    return None if rim < 5 else LEAVES[0]


def shut_face(t):
    """The bark over the face: the log's own, with two knots side by side and a crooked split under them."""
    if t.nz > -0.7:
        return log(t) if abs(t.nx) > 0.7 else wound(t)
    return knots(t, 67.5, 56) or log(t)


def tell_face(t):
    """The one thing that gives the sleeping oak away, laid over its trunk below the leaves: the same knots and split."""
    return knots(t, 41, 31) if t.nz < -0.7 else None


def knots(t, eyes, mouth):
    """Two knots side by side at one height and a crooked split at another; None where there is only bark."""
    ring = math.hypot((abs(t.px) - 4.2) / 2.0, (t.py - eyes) / 1.5)
    if ring < 0.45:
        return WOOD[0]
    if ring < 0.85:
        return WOOD[1]
    if ring < 1.25:
        return WOOD[3]
    split = mouth + 0.8 * math.sin(t.px * 1.3) + (hash2(int(t.px + 20), 5) % 2) * 0.5
    if abs(t.px) < 5.5 and abs(t.py - split) < 0.5:
        return WOOD[0]
    return None


def face(t):
    """What the bark hides: sunk sockets and a torn mouth in raw wood."""
    if t.nz > -0.7:
        return log(t)
    a, b = grid(t)
    socket = math.hypot((abs(t.px) - 4.0) / 3.1, (t.py - 67.5 - (abs(t.px) - 4) * 0.25) / 2.7)
    if socket < 1:
        return WOOD[0]
    tooth = 1.4 if (a // 3) % 2 else 0.0
    if abs(t.px) < 6 and 53 < t.py < 58.5 - tooth - abs(t.px) * 0.25:
        return (26, 15, 13, 255)
    grain = (a + hash2(a, b // 7, 9) % 2) % 4
    return WOOD[3 if grain == 0 else 1 if grain == 2 else 2]


def eye(t):
    edge = min(t.x, t.w - 1 - t.x, t.y, t.h - 1 - t.y)
    return GLOW[0 if edge == 0 else 2 if edge > 1 else 1]


def nut(t):
    facet, edge, below = garden.cells(*garden.run_of(t), 5, 16, 4)
    if t.py < -12:
        return NUT[0]
    return NUT[0 if edge < 0.08 else 3 if facet % 4 == 0 and below < 0 else 2 if facet % 2 else 1]


def cap(t):
    a, b = grid(t)
    if (a + b) % 5 == 0 or (a - b) % 5 == 0:
        return WOOD[1]
    return WOOD[4 if (a // 5 + b // 5) % 2 else 3]


# ---- the body ---------------------------------------------------------------------------------------

class Rig(garden.Rig):
    """The kit's rig, with whole parts laid down again some blocks further on the same texels."""

    def __init__(self, name, skin):
        super().__init__(name, skin)
        self.echoes = []

    def echo(self, parts, bone, blocks):
        """Lays the parts of these names down again in another bone, moved by whole blocks so their tiles line up."""
        self.echoes.append((parts, bone, [b * BLOCK for b in blocks]))

    def build(self, clips):
        project = json.loads(super().build(clips))
        nodes = {}

        def index(children):
            for node in children:
                if isinstance(node, dict):
                    nodes[node["uuid"]] = node
                    index(node["children"])
        index(project["outliner"])
        named = {e["name"]: e for e in project["elements"]}
        for number, (parts, bone, shift) in enumerate(self.echoes):
            for part in parts:
                source = named[part]
                twin = dict(source, uuid=self.id("echo", number, part), name="%s_%d" % (part, number),
                            origin=[round(o + s, 4) for o, s in zip(source["origin"], shift)])
                project["elements"].append(twin)
                nodes[self.id("bone", bone)]["children"].append(twin["uuid"])
        return json.dumps(project, separators=(",", ":")) + "\n"


CLUMP = ("clump_x", "clump_y", "clump_z")
TUFT = ("tuft_x", "tuft_y", "tuft_z")
SIDES = (("R", 1), ("L", -1))
LEGS = (("FR", 1, -1), ("FL", -1, -1), ("BR", 1, 1), ("BL", -1, 1))


def add_clump(rig, names, bone, middle, long, thick):
    """A clump of leaves about a point, in three boxes. No clip ever scales one: its texels stay the size of the blocks'."""
    for name, half in zip(names, ((long, thick, thick), (thick, long, thick), (thick, thick, long))):
        rig.box(name, bone, [c - h for c, h in zip(middle, half)], [c + h for c, h in zip(middle, half)], leaves)


def build():
    rig = Rig("forest_ent", 1024)
    rig.bone("Frame", (0, 0, 0))
    rig.bone("Hips", (0, 28, 0), "Frame")
    rig.bone("Body", (0, 34, 0), "Hips")

    # The trunk from the hips up, the face sunk into its front, and a stump of raw wood the legs hide while it sleeps
    rig.box("trunk", "Body", (-8, 28, -8), (8, 46, 8), log)
    rig.box("trunk_face", "Body", (-8, 46, -6), (8, 80, 8), face)
    rig.box("trunk_top", "Body", (-8, 80, -8), (8, 96, 8), log)
    rig.box("pelvis", "Body", (-6.5, 15, -6.5), (6.5, 28.5, 6.5), wound, bottom=0.55)
    for side, s in SIDES:
        bone = "Face" + side
        rig.bone(bone, (8 * s, 63, -7), "Body")
        rig.box("face_bark" + side, bone, (min(0, 8 * s), 46, -8), (max(0, 8 * s), 80, -6), shut_face)

    rig.bone("TellFace", (0, 38, -4), "Body")
    rig.box("tell_face", "TellFace", (-8, 28, -8.3), (8, TELL_TOP - 2, -7.8), tell_face)

    rig.bone("Eyes", (0, 67, -4), "Body")
    mob.box_pair(rig, "eye", "Eyes", (2.6, 66.2, -7), (6.0, 68.8, -5), eye, turn=(0, 0, 22.5))
    rig.bone("Brow", (0, 72, 2), "Body")
    mob.box_pair(rig, "brow", "Brow", (-0.5, 69.5, -11.5), (9.8, 74.5, -4), log, turn=(0, 0, 11.25), about=(0, 71, -8), top=0.8)
    rig.box("brow_mid", "Brow", (-3, 69, -12.4), (3, 78, -5), log, top=0.6)
    limb(rig, "nose", "Brow", [(0, 69, -7, 1.6), (0, 63.5, -11.5, 2.4), (0.5, 60.5, -15.5, 1.5), (0.8, 60.8, -17, 0.8)],
         garden.bark(7, lift=1), square=True)
    rig.bone("Jaw", (0, 54, -3), "Body")
    rig.box("jaw", "Jaw", (-6.8, 46.5, -11), (6.8, 53.2, -3), log, bottom=0.72)
    for n, (x, y) in enumerate(((-4.6, 55.2), (-1.4, 54.4), (2.0, 55.0), (4.8, 54.6))):
        rig.box("tooth%d" % n, "Jaw", (x - 0.9, 52, -10.4), (x + 0.9, y, -8.4), lambda t: WOOD[4], top=0.4)
    rig.bone("Beard", (0, 48, -9), "Jaw")
    for n, (x, drop) in enumerate(((-4.5, 13), (-1.2, 19), (2.2, 16), (5, 10))):
        limb(rig, "beard%d" % n, "Beard", [(x, 48, -9, 1.7), (x * 1.1, 48 - drop * 0.5, -11, 1.3), (x * 0.9, 48 - drop, -9.5, 0.3)],
             garden.moss(30 + n), square=True)

    # A quarter of the trunk each, on a root that was under the ground
    for tag, sx, sz in LEGS:
        thigh, shin = "Leg" + tag, "Shin" + tag
        rig.bone(thigh, (4 * sx, 27, 4 * sz), "Hips")
        rig.bone(shin, (4.5 * sx, 1, 4.5 * sz), thigh)
        rig.box("thigh" + tag, thigh, (min(0, 8 * sx), 0, min(0, 8 * sz)), (max(0, 8 * sx), 28, max(0, 8 * sz)), quarter(sx, sz))
        n = LEGS.index((tag, sx, sz))
        limb(rig, "shin" + tag, shin, [(4.2 * sx, -0.4, 4.2 * sz, 3.7), (4.6 * sx, -8, 4.6 * sz, 4.3), (4.4 * sx, -19, 4.4 * sz, 3.0),
                                       (5.0 * sx, -26, 5.0 * sz, 2.4), (4.6 * sx, -28.4, 4.6 * sz, 1.6)], garden.bark(11 + n))
        for toe, (ax, az, long) in enumerate(((1.0, 0.25, 11), (0.25, 1.0, 11), (-0.7, 0.75, 7))):
            limb(rig, "toe%s%d" % (tag, toe), shin, [(4.6 * sx, -24, 4.6 * sz, 2.2),
                                                     ((4.6 + ax * long * 0.6) * sx, -25.8, (4.6 + az * long * 0.6) * sz, 1.8),
                                                     ((4.6 + ax * long) * sx, -28.6, (4.6 + az * long) * sz, 0.4)],
                 garden.bark(20 + n * 3 + toe), square=True)
    # The other thing that gives it away: an oak keeps its roots under the ground
    rig.bone("TellRoot", (-4, 27, -4), "LegFL")
    limb(rig, "odd_root", "TellRoot", [(-6, 5, -6.5, 2.4), (-10.5, 2.6, -10, 2.0), (-15, 0.8, -12, 1.4), (-18, -1.6, -12.5, 0.4)],
         garden.bark(41), square=True)

    # Two boughs up into the crown: awake they hang as arms
    for side, s in SIDES:
        upper, fore, hand = "Arm" + side, "Fore" + side, "Hand" + side
        rig.bone(upper, (7 * s, 76, 0), "Body")
        rig.bone(fore, (28 * s, 100, 0), upper)
        rig.bone(hand, (25 * s, 132, 0), fore)
        limb(rig, "bough" + side, upper, [(4 * s, 73, 0, 5.4), (15 * s, 85, 0.5, 4.9), (28 * s, 100, 0, 4.4)], garden.bark(51))
        limb(rig, "shoulder" + side, upper, [(6 * s, 72, 0, 6.6), (12 * s, 79, 0, 7.0), (18 * s, 87, 0, 5.2)], garden.bark(53, moss=0.4))
        limb(rig, "stub" + side, upper, [(18 * s, 90, 0, 2.2), (15 * s, 99, 4, 1.5), (16 * s, 104, 6, 0.3)], garden.bark(54), square=True)
        limb(rig, "forebough" + side, fore, [(28 * s, 97, 0, 4.5), (28.5 * s, 108, 0, 5.4), (27 * s, 121, 0, 5.0), (25 * s, 133, 0, 4.2)],
             garden.bark(55))
        limb(rig, "elbow_spur" + side, fore, [(30 * s, 101, 1, 2.4), (36 * s, 96, 3, 1.6), (39 * s, 90, 4, 0.3)], garden.bark(57), square=True)
        limb(rig, "palm" + side, hand, [(25 * s, 130, 0, 4.6), (24.5 * s, 137, 0, 5.6), (24 * s, 141, 0, 4.0)], garden.bark(58))
        for n, (dx, dz, long, curl) in enumerate(((4.4, -1.5, 14, 4), (1.2, -3.8, 16, 5), (-3.0, -3.0, 15, 4), (-3.6, 2.8, 10, -2))):
            limb(rig, "finger%s%d" % (side, n), hand,
                 [((24.5 + dx * 0.8) * s, 137, dz * 0.8, 1.9), ((24.5 + dx * 1.6) * s, 137 + long * 0.55, dz * 1.5, 1.5),
                  ((24.5 + dx * 1.5) * s, 137 + long, dz * 1.4 - curl, 0.3)], garden.bark(60 + n, lift=1), square=True)

    # The crown it has awake: one clump and one tuft painted, the rest laid down again. Asleep the oak's own crown closes over
    # them, and none of their faces lies on a block's
    rig.bone("Crown", (0, 92, 0), "Body")
    add_clump(rig, CLUMP, "Crown", (0, 114, 0), 20, 12)
    rig.echo(CLUMP, "Crown", (0, -0.5, 1))
    rig.echo(CLUMP, "Crown", (0.5, -0.5, -1))
    rig.echo(CLUMP, "Crown", (-0.875, -0.6875, 0.125))
    for side, s in SIDES:
        rig.bone("LeavesArm" + side, (28 * s, 100, 0), "Arm" + side)
    # The shoulders' hang behind them: the arms down, one farther ahead lies over its eyes
    add_clump(rig, TUFT, "LeavesArmR", (28, 102, 3), 11, 7)
    rig.echo(TUFT, "LeavesArmR", (-0.6875, -1.0625, 0.5625))
    rig.echo(TUFT, "LeavesArmL", (-3.5, -0.125, 0.125))
    rig.echo(TUFT, "LeavesArmL", (-2.9375, -1.0, 0.6875))

    garden.add_root(rig, 16)
    add_acorns(rig, 12)
    return rig


def add_acorns(rig, count):
    """An acorn a little under two blocks tall, about its own middle, its cap up."""
    rig.bone("Boulder_1", (0, 0, 0))
    rig.loft("acorn", "Boulder_1", [octagon((0, -14, 0), 1.2, 1.2), octagon((0, -11, 0), 5.5, 5.5), octagon((0, -3, 0), 9.6, 9.6),
                                    octagon((0, 5, 0), 9.8, 9.8)], nut)
    rig.loft("acorn_cap", "Boulder_1", [octagon((0, 3, 0), 11.2, 11.2), octagon((0, 8, 0), 10.4, 10.4), octagon((0, 12, 0), 5.2, 5.2)], cap)
    limb(rig, "acorn_stem", "Boulder_1", [(0, 11, 0, 1.5), (1, 15.5, 0, 1.1), (3, 18, 0, 0.9)], garden.bark(90), square=True)
    rig.repeat("Boulder_1", ["Boulder_%d" % n for n in range(2, count + 1)])


# ---- clips ----------------------------------------------------------------------------------------

def arm(side, down=118, forward=14, bend=34, fold=52, twist=0):
    """An arm from its bough: down swings it out and down out of the crown (0 as it grows), forward to the front; bend and
    fold do the same to the forearm."""
    s = dict(SIDES)[side]
    return {"Arm" + side: (-forward, 0, -down * s), "Fore" + side: (-bend, 0, -fold * s), "Hand" + side: (-twist, 0, 0)}


def arms(**turns):
    return {**arm("R", **turns), **arm("L", **turns)}


def leg(tag, out=27, knee=-19, lift=0.0, ahead=0.0):
    """A leg stood out from the hip by out degrees each way, its root back in by knee; lift raises the thigh and ahead
    swings the whole of it to the front."""
    _, sx, sz = next(each for each in LEGS if each[0] == tag)
    return {"Leg" + tag: (-(out + lift) * sz + ahead, 0, (out + lift) * sx), "Shin" + tag: (-(knee - lift) * sz, 0, (knee - lift) * sx)}


def legs(**turns):
    return {bone: pose for tag, _, _ in LEGS for bone, pose in leg(tag, **turns).items()}


RISE = 19  # how far the hips come up when it stands on its roots
STILL = ((0, 0, 0), (0, 0, 0))


def hips(up=0.0, x=0.0, z=0.0, turn=(0, 0, 0)):
    return {"Hips": (turn, (x, RISE + up, z))}


AWAKE = {**hips(), **legs(), **arms(), "Body": (-3, 0, 0), "FaceR": (0, -118, 0), "FaceL": (0, 118, 0), "Crown": ((0, 0, 0), (0, -9, 3)),
         "Jaw": (0, 0, 0)}
ASLEEP = {bone: STILL for bone in AWAKE}
# What grows and what falls as it wakes: (asleep, awake). Its leaves are not among them: they hang in the real oak's crown,
# which comes off round them block by block (ForestEnt.ShedStage)
SIZES = {"Eyes": (0.02, 1), "Brow": (0.02, 1), "Jaw": (0.02, 1), "FaceR": (1, 0.86), "FaceL": (1, 0.86), "TellFace": (1, 0.02)}


def pose(clip, *stops, base=AWAKE):
    """Keys a clip from whole poses over a base. A turn alone takes the base's shift, so no part slides back."""
    def whole(changes):
        filled = dict(base)
        for bone, value in changes.items():
            under = base.get(bone, STILL)
            shift = under[1] if isinstance(under[0], tuple) else (0, 0, 0)
            filled[bone] = value if isinstance(value[0], tuple) else (value, shift)
        return filled
    return garden.act(clip, base, *((time, whole(changes)) for time, changes in stops))


def sizes(clip, *stops):
    """Keys what grows and falls through (time, how far awake 0..1) stops; awake throughout without any."""
    for bone, (asleep, awake) in SIZES.items():
        clip.scale(bone, *((time, *([asleep + (awake - asleep) * k] * 3)) for time, k in (stops or ((0, 1), (clip.length, 1)))))
    return clip


def grown(clip, waking=True):
    """The order in which it wakes, or the other way round falls asleep: the bark opens, the face grows."""
    spans = {"TellFace": (0.02, 0.08), "FaceR": (0.05, 0.16), "FaceL": (0.05, 0.16), "Eyes": (0.12, 0.2), "Brow": (0.12, 0.27), "Jaw": (0.14, 0.3)}
    for bone, (asleep, awake) in SIZES.items():
        start, end = (s * clip.length for s in spans[bone])
        keys = [(0, asleep), (start, asleep), (end, awake), (clip.length, awake)]
        if not waking:
            keys = [(clip.length - time, size) for time, size in reversed(keys)]
        clip.scale(bone, *((time, size, size, size) for time, size in keys))
    return clip


def loop(clip, steps, make):
    return pose(clip, *((clip.length * k / steps, make(math.tau * k / steps)) for k in range(steps + 1)))


def clips():
    made = {}

    # Asleep it is a tree in a light wind, no more
    asleep = made["dormant"] = Clip(6, loop=True)
    pose(asleep, *((6 * k / 6, {"Crown": (0.5 * math.sin(math.tau * k / 6), 0, 0.7 * math.cos(math.tau * k / 6)),
                                "ArmR": (0, 0, 0.6 * math.sin(math.tau * k / 6 + 1)), "ArmL": (0, 0, 0.6 * math.sin(math.tau * k / 6))})
                   for k in range(7)), base=ASLEEP)
    sizes(asleep, (0, 0), (6, 0))

    # The bark splits over its eyes, the boughs come down, it braces them on the ground and tears its roots out
    wake = made["rise"] = Clip(4.0).event(0.3, "split", hard=False).event(1.95, "tear").event(3.0, "roar", hard=False)
    opened = {"FaceR": (0, -118, 0), "FaceL": (0, 118, 0)}
    down = arms(down=140, forward=34, bend=12, fold=18)
    pose(wake, (0, {}), (0.25, {"Body": (0, 0, 1.2)}), (0.45, {"Body": (0, 0, -1.2), "FaceR": (0, -40, 0), "FaceL": (0, 40, 0)}),
         (0.8, {**opened, "Body": (1, 0, 0)}),
         (1.35, {**opened, **arms(down=70, forward=10, bend=10, fold=20), "Body": (3, 0, 0), "Crown": ((0, 0, 0), (0, -3, 1))}),
         (1.7, {**opened, **down, "Body": (-9, 0, 0), "Hips": ((0, 0, 0), (0, -2, 0)), "Crown": ((0, 0, 0), (0, -7, 2))}),
         (1.95, {**opened, **down, "Body": (-12, 0, 2), "Hips": ((0, 0, 0), (0, 4, 0)), "Crown": ((-4, 0, 0), (0, -9, 3)), **leg("FR", 10, -4), **leg("BL", 8, -3)}),
         (2.35, {**AWAKE, **down, "Body": (-10, 0, -3), **hips(up=-4), **leg("FR", 34, -14, lift=16), **leg("BL", 20, -12)}),
         (2.65, {**AWAKE, "Body": (-6, 0, 2), **hips(up=-2), **leg("FL", 30, -16, lift=10)}),
         (3.0, {**AWAKE, **arms(down=84, forward=2, bend=24, fold=40), "Body": (13, 0, 0), "Jaw": (-26, 0, 0), "Crown": ((8, 0, 0), (0, -9, 3))}),
         (3.45, {**AWAKE, **arms(down=88, forward=0, bend=26, fold=40), "Body": (10, 0, 3), "Jaw": (-24, 0, 0), "Crown": ((5, 0, -4), (0, -9, 3))}),
         (4.0, AWAKE), base=ASLEEP)
    grown(wake)

    settle = made["settle"] = Clip(3.2).event(1.9, "wilt", hard=False)
    pose(settle, (0, AWAKE), (0.8, {**AWAKE, **arms(down=90, forward=8, bend=20, fold=30), "Body": (4, 0, 0), **hips(up=3)}),
         (1.7, {**arms(down=20, forward=0, bend=4, fold=6), **opened, **hips(up=-7), **legs(out=9, knee=-6), "Crown": ((0, 0, 0), (0, -4, 1))}),
         (2.4, {"Hips": ((0, 0, 0), (0, 1, 0)), **opened}), (2.9, {}), (3.2, {}), base=ASLEEP)
    grown(settle, waking=False)

    idle = made["idle"] = Clip(4, loop=True)
    loop(idle, 8, lambda a: {"Body": (-3 + 1.6 * math.sin(a), 2 * math.sin(a), 1.2 * math.cos(a)), **hips(up=0.8 * math.sin(a)),
                            "Crown": ((2 * math.cos(a), 0, 1.6 * math.sin(a)), (0, -9, 3)), "Jaw": (-3 - 2 * math.sin(a), 0, 0),
                            **arm("R", forward=14 + 4 * math.sin(a), bend=34 + 5 * math.cos(a), twist=6 * math.sin(a)),
                            **arm("L", forward=16 - 4 * math.cos(a), bend=32 + 5 * math.sin(a), twist=6 * math.cos(a))})
    sizes(idle)

    # Two roots at a time, corner by corner, the arms swinging against them
    walk = made["walk"] = Clip(1.6, loop=True)

    def stride(a):
        placed = {}
        for tag, phase in (("FR", 0), ("BL", 0.35), ("FL", math.pi), ("BR", math.pi + 0.35)):
            up = max(0.0, math.cos(a + phase))
            placed.update(leg(tag, lift=15 * up, ahead=17 * math.sin(a + phase)))
        return {**placed, **hips(up=-1.6 + 1.8 * math.cos(2 * a), x=1.8 * math.sin(a)), "Body": (-7 + 2 * math.cos(2 * a), 5 * math.sin(a), 3 * math.cos(a)),
                "Crown": ((3 * math.sin(2 * a), 0, -3 * math.cos(a)), (0, -9, 3)),
                **arm("R", forward=14 - 24 * math.sin(a), bend=36), **arm("L", forward=14 + 24 * math.sin(a), bend=36)}
    loop(walk, 8, stride)
    sizes(walk)

    # One arm high, then down before it with all its weight
    slam = made["slam"] = Clip(2.1).event(1.15, "impact")
    high = arm("R", down=24, forward=-24, bend=-6, fold=8)
    pose(slam, (0, {}), (0.6, {**high, "Body": (12, -20, -7), **hips(up=2), **arm("L", forward=30)}),
         (0.98, {**arm("R", down=18, forward=-30, bend=-8, fold=4), "Body": (15, -24, -8), **hips(up=3), **arm("L", forward=36), "Jaw": (-18, 0, 0)}),
         (1.15, {**arm("R", down=138, forward=50, bend=0, fold=16), "Body": (-36, 14, 5), **hips(up=-12), **arm("L", forward=-20), "Jaw": (-6, 0, 0)}),
         (1.5, {**arm("R", down=138, forward=49, bend=2, fold=16), "Body": (-34, 13, 5), **hips(up=-11), **arm("L", forward=-16)}), (2.1, {}))
    sizes(slam)

    # Turned right away, then all the way round with the arm held out
    sweep = made["sweep"] = Clip(1.9).event(0.95, "lash", hard=False).event(1.1, "impact", hard=False)
    pose(sweep, (0, {}), (0.8, {**arm("R", down=66, forward=-14, bend=4, fold=14), "Body": (-4, -58, -4), **hips(up=-3, turn=(0, -12, 0)), **arm("L", forward=40)}),
         (0.92, {**arm("R", down=66, forward=-18, bend=4, fold=14), "Body": (-4, -62, -5), **hips(up=-3, turn=(0, -14, 0)), **arm("L", forward=42)}),
         (1.1, {**arm("R", down=76, forward=34, bend=4, fold=14), "Body": (-10, 6, 3), **hips(up=-5), **arm("L", forward=10)}),
         (1.28, {**arm("R", down=78, forward=52, bend=8, fold=16), "Body": (-8, 58, 5), **hips(up=-4, turn=(0, 12, 0)), **arm("L", forward=-24)}),
         (1.9, {}))
    sizes(sweep)

    # Both hands into the ground: roots come up under whoever it looks at
    grasp = made["grasp"] = Clip(2.6).event(0.7, "impact")
    dug = {**arms(down=128, forward=58, bend=-4, fold=22), "Body": (-31, 0, 0), **hips(up=-10), **legs(out=36, knee=-26), "Crown": ((-6, 0, 0), (0, -9, 3))}
    pose(grasp, (0, {}), (0.45, {**arms(down=60, forward=16, bend=20, fold=30), "Body": (9, 0, 0), **hips(up=4), "Jaw": (-14, 0, 0)}), (0.7, dug),
         *((0.95 + 0.25 * n, {**dug, "Body": (-31 + (-1) ** n, 0, 2 * (-1) ** n)}) for n in range(5)), (2.6, {}))
    sizes(grasp)

    # It shakes its crown: acorns come down
    shake = made["shake"] = Clip(2.2).event(0.6, "rustle", hard=False)
    up = arms(down=52, forward=-6, bend=14, fold=18)
    pose(shake, (0, {}), (0.45, {**arms(forward=36, bend=50), "Body": (-14, 0, 0), **hips(up=-6)}),
         *((0.7 + 0.16 * n, {**up, "Body": (8, 10 * (-1) ** n, 7 * (-1) ** n), **hips(up=2), "Crown": ((0, 0, -13 * (-1) ** n), (0, -9, 3)), "Jaw": (-20, 0, 0)})
           for n in range(7)), (2.2, {}))
    sizes(shake)

    # It rears off its front roots and comes down
    stomp = made["stomp"] = Clip(2.0).event(1.05, "impact")
    reared = {**leg("FR", lift=42, ahead=22), **leg("FL", lift=42, ahead=22), **leg("BR", 20, -30), **leg("BL", 20, -30),
              **hips(up=6, z=7, turn=(9, 0, 0)), "Body": (14, 0, 0), **arms(down=72, forward=-8, bend=16, fold=30), "Jaw": (-22, 0, 0)}
    landed = {**legs(out=38, knee=-30), **hips(up=-9, z=-2, turn=(-4, 0, 0)), "Body": (-20, 0, 0), **arms(down=112, forward=26, bend=44, fold=40)}
    pose(stomp, (0, {}), (0.7, reared), (0.9, reared), (1.05, landed), (1.35, landed), (2.0, {}))
    sizes(stomp)

    # It rears up, tips over its front roots and comes down full length, lies there open to every axe, and pushes itself up
    topple = made["topple"] = Clip(3.5).event(1.35, "impact")
    reach = arms(down=22, forward=-8, bend=4, fold=6)
    down = {**arms(down=30, forward=16, bend=10, fold=12), **legs(out=14, knee=-8), **hips(up=-15), "Body": (3, 0, 0), "Jaw": (-14, 0, 0)}
    pose(topple, (0, {}), (0.55, {**reach, "Body": (18, 0, 4), **hips(up=5, z=5), "Frame": (7, 0, 0), "Jaw": (-26, 0, 0)}),
         (0.95, {**reach, "Body": (15, 0, -4), **hips(up=6, z=3), "Frame": (3, 0, -2), "Jaw": (-30, 0, 0)}),
         (1.18, {**reach, "Body": (3, 0, 0), **hips(up=0), "Frame": ((-34, 0, 0), (0, 3, 0))}),
         (1.35, {**down, "Frame": ((-88, 0, 0), (0, 10, 0))}), (1.47, {**down, "Frame": ((-82, 0, 1), (0, 11, 0))}),
         (1.6, {**down, "Frame": ((-88, 0, 0), (0, 10, 0))}), (2.35, {**down, "Body": (1, 0, 2), "Frame": ((-88, 0, 0), (0, 10, 0))}),
         (2.75, {**arms(down=96, forward=60, bend=30, fold=20), **legs(out=30, knee=-24), **hips(up=-10), "Body": (12, 0, -4), "Frame": ((-58, 0, 0), (0, 8, 0))}),
         (3.15, {**arms(down=118, forward=44, bend=26, fold=30), **legs(out=34, knee=-26), **hips(up=-8), "Body": (-18, 0, 3), "Frame": ((-12, 0, 0), (0, 2, 0))}),
         (3.5, {}), base={**AWAKE, "Frame": STILL})
    sizes(topple)

    # Both fists over its head and into the ground, and once more
    quake = made["quake"] = Clip(2.9).event(1.1, "impact").event(1.95, "pound")
    raised = {**arms(down=16, forward=-22, bend=-6, fold=6), "Body": (17, 0, 0), **hips(up=5), "Jaw": (-24, 0, 0), "Crown": ((8, 0, 0), (0, -9, 3))}
    struck = {**arms(down=136, forward=54, bend=0, fold=20), "Body": (-37, 0, 0), **hips(up=-13), **legs(out=36, knee=-28), "Crown": ((-10, 0, 0), (0, -9, 3))}
    pose(quake, (0, {}), (0.6, raised), (0.95, {**raised, "Body": (20, 0, 0)}), (1.1, struck), (1.3, struck),
         (1.65, {**raised, "Body": (13, 0, 4)}), (1.8, {**raised, "Body": (16, 0, 4)}), (1.95, struck), (2.3, struck), (2.9, {}))
    sizes(quake)

    # The left arm back round, the way the sweep came
    back = made["backhand"] = Clip(1.6).event(0.76, "lash", hard=False).event(0.9, "impact", hard=False)
    pose(back, (0, {}), (0.55, {**arm("L", down=66, forward=-14, bend=4, fold=14), "Body": (-4, 54, 4), **hips(up=-3, turn=(0, 12, 0)), **arm("R", forward=40)}),
         (0.74, {**arm("L", down=66, forward=-18, bend=4, fold=14), "Body": (-4, 60, 5), **hips(up=-3, turn=(0, 14, 0)), **arm("R", forward=42)}),
         (0.9, {**arm("L", down=76, forward=34, bend=4, fold=14), "Body": (-10, -6, -3), **hips(up=-5), **arm("R", forward=10)}),
         (1.07, {**arm("L", down=78, forward=52, bend=8, fold=16), "Body": (-8, -58, -5), **hips(up=-4, turn=(0, -12, 0)), **arm("R", forward=-24)}),
         (1.6, {}))
    sizes(back)

    rage = made["rage"] = Clip(2.4).event(0.8, "roar")
    wide = {**arms(down=62, forward=-14, bend=22, fold=28), "Body": (17, 0, 0), **hips(up=4), "Jaw": (-32, 0, 0), "Crown": ((10, 0, 0), (0, -9, 3))}
    pose(rage, (0, {}), (0.55, {**arms(down=122, forward=48, bend=60), "Body": (-24, 0, 0), **hips(up=-8), "Jaw": (0, 0, 0)}), (0.8, wide),
         *((0.95 + 0.15 * n, {**wide, "Body": (16, 5 * (-1) ** n, 4 * (-1) ** n)}) for n in range(6)), (2.4, {}))
    sizes(rage)

    hurt = made["hurt"] = Clip(0.3)
    garden.act(hurt, {}, (0, {}), (0.08, {"Body": (2.5, 0, -3), "Crown": (4, 0, -5)}), (0.18, {"Body": (-1, 0, 2), "Crown": (-2, 0, 3)}), (0.3, {}))

    # The blow goes through it; a root gives and it catches itself on a hand; it gets up once more and stands swaying, its
    # arms hanging; then the whole tree goes over on its back, slowly and all at once, and settles. What becomes of the body
    # after that is EntDecay's
    death = made["death"] = (Clip(5.6).event(0.35, "wilt", hard=False).event(1.0, "knee").event(2.3, "wilt", hard=False).event(4.1, "fall"))
    kneel = {**hips(up=-10), **leg("FR", 44, -46), **arm("R", down=128, forward=54, bend=4, fold=20), **arm("L", down=108, forward=-6, bend=16, fold=24)}
    hang = arms(down=126, forward=-4, bend=8, fold=22)
    limp = {**arms(down=100, forward=-20, bend=10, fold=20), **legs(out=16, knee=-10), "Jaw": (-28, 0, 0)}
    lying = {**limp, **hips(up=-16), "Body": (4, 0, 3), "Crown": ((12, 0, 0), (0, -9, 3))}
    pose(death, (0, {}), (0.22, {"Body": (19, 6, 9), "Jaw": (-32, 0, 0), **hips(up=2), **arms(down=74, forward=-10), "Crown": ((12, 0, 6), (0, -9, 3))}),
         (0.6, {"Body": (4, -4, -4), "Jaw": (-24, 0, 0), **hips(up=-1), **arms(down=100, forward=20)}),
         (1.0, {**kneel, "Body": (-26, 0, -12), "Jaw": (-14, 0, 0), "Crown": ((-10, 0, -6), (0, -9, 3))}),
         (1.2, {**kneel, "Body": (-21, 0, -9), "Jaw": (-18, 0, 0)}), (1.75, {**kneel, "Body": (-24, 0, -10), "Jaw": (-10, 0, 0)}),
         (2.35, {**hang, "Body": (6, 0, 5), **hips(up=0), "Jaw": (-30, 0, 0), "Frame": (2, 0, 1)}),
         (2.8, {**hang, "Body": (10, 0, -6), **hips(up=-1), "Jaw": (-24, 0, 0), "Frame": (4, 0, -3)}),
         (3.2, {**hang, "Body": (12, 0, 3), **hips(up=-2), "Jaw": (-26, 0, 0), "Frame": (11, 0, 1)}),
         (3.65, {**arms(down=84, forward=16, bend=14, fold=20), "Body": (10, 0, 4), **hips(up=-5), "Jaw": (-28, 0, 0), "Frame": ((33, 0, 3), (0, 2, 0))}),
         (4.1, {**lying, "Frame": ((88, 0, 4), (0, 7, 0))}), (4.28, {**lying, "Frame": ((81, 0, 4), (0, 9, 0))}),
         (4.46, {**lying, "Frame": ((88, 0, 4), (0, 7, 0))}), (4.6, {**lying, "Frame": ((86, 0, 4), (0, 7, 0))}),
         (5.6, {**lying, **arms(down=106, forward=-24, bend=4, fold=12), "Jaw": (-20, 0, 0), "Frame": ((87, 0, 4), (0, 5, 0))}), base={**AWAKE, "Frame": STILL})
    sizes(death)
    return made


if __name__ == "__main__":
    mob.save(build(), clips(), glow=GLOW)
