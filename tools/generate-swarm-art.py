"""Deterministic generator of the art of the swarms weapons call (placeholder art, listed in USER_TODO.md). Writes:

    Voxelite/assets/models/swarm/locust.bbmodel             a locust in flight: Body, and WingR and WingL hinged at the back
    Voxelite/assets/models/swarm/scarab.bbmodel             a small running scarab: Body, its feet at the origin
    Voxelite/assets/textures/items/plague_bow.png           the Bow of the Eighth Plague

Both insects face -Z and are about a block long; the game draws them at SwarmConfig.LocustSize and ScarabSize and beats the
wings itself. The scarab is a sibling of the pharaoh's (pharaoh_props.py): the same lapis shell and horn-colored legs.
The bow is a recurve of dark acacia: gold bands along the limbs like the rings of a locust's belly, a gold grip plate and
caps, and the barbs of its hind leg along the outer edge.

Run from the repo root: python -I tools/generate-swarm-art.py
"""
import importlib.util
import math
from pathlib import Path

from PIL import Image
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, octagon, frame = mob.kit, mob.ramp, mob.octagon, mob.frame
SWARM_MODELS = mob.ASSETS / "models" / "swarm"
ITEMS = mob.ASSETS / "textures" / "items"

# ==== the insects ====================================================================================

HUSK = ramp("33200f 573717 7f5524 a87a35 cb9f4f e4c37c")
WING = ramp("6e5531 9a7d4c c1a670 ddc898")
EYE = ramp("2a120c 6b2a17 a9512b")
SHELL = ramp("0d1530 16264f 234077 3560a3 5d8ccb")
HORN = ramp("2b1d10 4f3719 7c5a29 ab8340")


def husk(t):
    """The locust's hide: rings across the belly, a dark stripe down each side, the back lit."""
    ring = math.floor(t.pz * 2) % 4 == 0
    if t.ny > 0.6:
        return HUSK[3 if ring else 5 if abs(t.px) < 0.6 else 4]
    if t.ny < -0.6:
        return HUSK[2 if ring else 3]
    return HUSK[1 if t.py > 0.4 and t.pz > -2 else 2 if ring else 3]


def face(t):
    return HUSK[4 if t.ny > 0.5 else 2 if t.nz < -0.5 and t.py < -0.6 else 3]


def shank(t):
    return HUSK[4 if t.ny > 0.4 else 1 if math.floor(t.pz * 2) % 3 == 0 else 2]


def wing(t):
    """A veined wing, dark along its leading edge and spotted toward the tip."""
    if abs(t.ny) < 0.7:
        return WING[0]
    out, back = math.floor(abs(t.px) * 2), math.floor(t.pz * 2)
    if t.pz < -2.2:
        return HUSK[2]
    if out > 9 and (out + back * 2) % 7 == 0:
        return HUSK[3]
    return WING[1 if out % 4 == 0 or back % 5 == 0 else 3 if t.pz > 0.6 else 2]


def eye(t):
    return EYE[2 if t.ny > 0.5 else 1 if t.nz < 0.3 else 0]


def locust():
    rig = kit.Rig("locust", 128, mob.DENSITY)
    rig.bone("Body", (0, 0, 0))
    rig.bone("WingR", (1.1, 1.7, -2.4))
    rig.bone("WingL", (-1.1, 1.7, -2.4))
    along = (0, 0, 1)
    rig.loft("belly", "Body", [frame((0, 0.0, -2.0), along, (1, 0, 0), 1.7, 1.7), frame((0, -0.1, 2.0), along, (1, 0, 0), 1.5, 1.4),
                               frame((0, 0.2, 7.6), along, (1, 0, 0), 0.6, 0.6)], husk)
    rig.loft("saddle", "Body", [frame((0, 0.2, -5.4), along, (1, 0, 0), 1.6, 1.7), frame((0, 0.4, -3.2), along, (1, 0, 0), 2.0, 2.1),
                                frame((0, 0.3, -1.2), along, (1, 0, 0), 1.8, 1.8)], husk)
    rig.box("head", "Body", (-1.4, -1.9, -7.4), (1.4, 1.6, -5.2), face, bottom=0.8)
    mob.box_pair(rig, "eye", "Body", (1.1, 0.1, -7.1), (1.8, 1.4, -5.8), eye)
    mob.loft_pair(rig, "feeler", "Body", [frame((0.7, 1.4, -6.8), (0.3, 0.6, -1), (1, 0, 0), 0.25, 0.25),
                                          frame((1.8, 3.0, -10.0), (0.3, 0.6, -1), (1, 0, 0), 0.15, 0.15)], shank)
    # The big hind legs, folded up beside the belly with the knees behind it
    mob.loft_pair(rig, "thigh", "Body", [frame((1.7, -0.4, -0.6), (0.2, 0.5, 1), (1, 0, 0), 0.7, 1.1),
                                         frame((2.5, 2.4, 5.2), (0.2, 0.5, 1), (1, 0, 0), 0.4, 0.5)], shank)
    mob.loft_pair(rig, "shin", "Body", [frame((2.5, 2.4, 5.2), (0, -1, 0.5), (1, 0, 0), 0.35, 0.4),
                                        frame((2.3, -2.2, 7.4), (0, -1, 0.5), (1, 0, 0), 0.25, 0.25)], shank)
    for side, bone in ((1, "WingR"), (-1, "WingL")):
        rig.plate("wing", bone, [(x * side, 1.8, z) for x, z in ((0.9, -2.9), (8.6, -3.6), (11.2, -1.8), (9.6, 1.4), (4.6, 2.8),
                                                                 (1.0, 1.2))], 0.12, wing, axis=1)
    return rig


def shell(t):
    """Glossy lapis wing cases: a dark seam, one broken glint a side."""
    if t.ny > 0.45:
        if abs(t.px) < 0.3 and t.pz > -1:
            return SHELL[0]
        glint = 1.1 < abs(t.px) < 2.1 and -0.6 < t.pz < 3.4
        return SHELL[4 if glint and math.floor(t.pz * 2) % 4 != 0 else 3 if abs(t.px) < 2.6 else 2]
    return SHELL[0 if t.ny < -0.5 else 1]


def horn(t):
    return HORN[3 if t.ny > 0.5 else 1 if t.ny < -0.5 else 2]


def scarab():
    rig = kit.Rig("scarab", 128, mob.DENSITY)
    rig.bone("Body", (0, 0, 0))
    rig.loft("cases", "Body", [octagon((0, 1.2, 1.4), 3.6, 4.4), octagon((0, 3.4, 1.5), 3.8, 4.5), octagon((0, 5.3, 1.7), 1.9, 2.6)], shell)
    rig.loft("shield", "Body", [octagon((0, 1.2, -3.8), 3.0, 1.8), octagon((0, 3.2, -3.8), 3.1, 1.9), octagon((0, 4.4, -3.5), 1.7, 1.1)],
             shell)
    rig.box("head", "Body", (-1.7, 1.2, -7.0), (1.7, 2.9, -5.2), horn, top=0.75)
    for side in (1, -1):
        rig.plate("jaw", "Body", [(0.5 * side, 1.7, -6.8), (1.9 * side, 1.7, -7.4), (0.8 * side, 1.7, -9.0)], 0.25, horn, axis=1)
        for n, (z, reach) in enumerate(((-3.4, -2.0), (0.4, 0.2), (3.6, 2.2))):
            hip, knee, foot = (3.0 * side, 1.7, z), (5.4 * side, 2.7, z + reach * 0.6), (6.8 * side, 0.1, z + reach)
            rig.loft("thigh%d" % n, "Body", [frame(hip, kit.sub(knee, hip), (0, 0, 1), 0.55, 0.45),
                                             frame(knee, kit.sub(knee, hip), (0, 0, 1), 0.45, 0.4)], horn)
            rig.loft("shin%d" % n, "Body", [frame(knee, kit.sub(foot, knee), (0, 0, 1), 0.45, 0.4),
                                            frame(foot, kit.sub(foot, knee), (0, 0, 1), 0.25, 0.25)], horn)
    return rig


# ==== the bow ========================================================================================

SIZE = 32
WOOD = ramp("20120c 38200f 543317 74491f 96642d")
GOLD = ramp("5c3a0c 8f6114 c08a22 e0b443 f4d98a")
# One limb from the grip to its tip, with its half-width at each point; the other is its mirror over the sprite's diagonal
LIMB = [((8.6, 8.6), 1.9), ((11.6, 6.4), 1.9), ((15.4, 5.2), 1.75), ((19.4, 5.4), 1.6), ((23.2, 6.6), 1.35), ((26.2, 6.6), 1.15),
        ((28.2, 5.0), 1.0), ((29.0, 2.6), 0.75)]
# Where along the limb the gold sits, in pixels from the grip: (from, to)
BANDS = ((0.0, 3.2), (6.4, 7.5), (10.4, 11.5), (14.4, 15.5), (22.4, 40.0))
# The barbs along the outer edge: how far along, how long
BARBS = ((8.9, 2.0), (12.9, 1.8), (16.9, 1.5))


def nearest(x, y):
    """The nearest point of the limb: how far off it (positive on the outer side), how far along, its half-width."""
    best, run = (1e9, 0.0, 0.0, 0.0), 0.0
    for (a, wide_a), (b, wide_b) in zip(LIMB, LIMB[1:]):
        dx, dy = b[0] - a[0], b[1] - a[1]
        length = math.hypot(dx, dy)
        t = max(0.0, min(1.0, ((x - a[0]) * dx + (y - a[1]) * dy) / (length * length)))
        off = math.hypot(x - a[0] - t * dx, y - a[1] - t * dy)
        if off < best[0]:
            outer = dx * (y - a[1]) - dy * (x - a[0]) < 0
            best = (off, off if outer else -off, run + t * length, wide_a + (wide_b - wide_a) * t)
        run += length
    return best


def limb_texel(x, y):
    off, side, along, half = nearest(x + 0.5, y + 0.5)
    if off <= half:
        gold = next(((a, b) for a, b in BANDS if a <= along <= b), None)
        lit = side / half
        if gold:
            tone = 4 if lit > 0.45 else 3 if lit > -0.05 else 2 if lit > -0.6 else 1
            # Each band's far edge falls into shade, so it stands proud of the wood
            return GOLD[max(1, tone - 1) if along - gold[0] > 1.0 and gold[1] - along < 0.6 else tone]
        tone = 4 if lit > 0.55 else 3 if lit > 0.05 else 2 if lit > -0.55 else 1
        grain = (int(along * 1.7) + (1 if lit > 0 else 0)) % 5 == 0
        return WOOD[max(1, tone - 1) if grain else tone]
    for at, tall in BARBS:
        lean = along - at - (side - half) * 0.5
        if 0 < side - half <= tall and abs(lean) <= 0.75 - 0.25 * (side - half):
            return GOLD[3 if side - half < 1.0 else 2]
    return None


def bow():
    image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    for y in range(SIZE):
        for x in range(SIZE):
            # The lower limb is the upper one turned over the diagonal, lit from the same side
            color = limb_texel(x, y) if x >= y else limb_texel(y, x)
            if color:
                image.putpixel((x, y), tuple(color[:3]) + (255,))
    solid = image.copy()
    for y in range(SIZE):
        for x in range(SIZE):
            if solid.getpixel((x, y))[3]:
                continue
            near = [solid.getpixel((x + dx, y + dy)) for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))
                    if 0 <= x + dx < SIZE and 0 <= y + dy < SIZE]
            near = [c for c in near if c[3]]
            if near:
                golden = sum(tuple(c[:3]) in {tuple(g[:3]) for g in GOLD} for c in near) * 2 > len(near)
                image.putpixel((x, y), tuple((GOLD if golden else WOOD)[0][:3]) + (255,))
    return image


if __name__ == "__main__":
    SWARM_MODELS.mkdir(parents=True, exist_ok=True)
    for insect in (locust(), scarab()):
        insect.save(SWARM_MODELS / (insect.name + ".bbmodel"), {})
    bow().save(ITEMS / "plague_bow.png", "PNG", optimize=False)
