"""Placeholder flight models of the two items mobs hurl (an item's `throwModel`, drawn only while it flies):
models/item/ember_shard.bbmodel, a jagged splinter with a hot core under a dark crust that flies point first, and
models/item/bone.bbmodel, a shaft with two knobbed ends that tumbles end over end.

Both are authored like a held model: the tip toward +Y, centered on the origin, 16 units to the flying sprite's side
(two texels a unit, the sprite's own density), skin embedded. The swatches are the item sprites' own
(textures/items/ember_shard.png, bone.png), so the model in the air and the icon read as one thing.

Deterministic. Run from the repo root: python tools/generate-projectile-models.py
"""
from pathlib import Path

from lowpoly_kit import Rig, hash2, ramp, rotate
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

MODELS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "models" / "item"

# Dark to light, each the opaque swatches of the item's sprite
EMBER = ramp("3b1725 73172d b4202a df3e23 fa6a0a f9a31b ffd541")
BONE = ramp("594535 846b52 a88e6c c6b18b dccaac efe2c6 fff5dc")


def pick(shades, level):
    return shades[max(0, min(len(shades) - 1, level))]


def edge(t):
    return min(t.x, t.w - 1 - t.x, t.y, t.h - 1 - t.y)


# ---- the ember shard ----

SHARD_TAIL, SHARD_TIP = -8.0, 10.0


def molten(t):
    """A cold crust over the tail, breaking into plates along the middle, and the bare hot core at the point."""
    along = (t.py - SHARD_TAIL) / (SHARD_TIP - SHARD_TAIL)
    if along > 0.86:
        return EMBER[6]
    plate = hash2(int(t.px * 0.5 + 40), int(t.py * 0.5 + 40), 7) % 5
    ridge = edge(t) == 0 and t.w > 2 and t.h > 2
    if along < 0.3:
        # The tail: crust, with the core glowing through a crack here and there
        return EMBER[0 if ridge or plate == 0 else 3 if plate == 1 else 1]
    if along < 0.6:
        if ridge:
            return EMBER[1]
        return EMBER[1 if plate < 2 else 5 if plate == 2 else 4]
    if ridge:
        return EMBER[3]
    return EMBER[4 if plate == 0 else 6 if plate == 3 else 5]


def splinter(t):
    """The splinter is all crust but for its glowing point."""
    reach = t.py + 0.45 * t.px
    if reach > 1.4:
        return EMBER[5 if reach < 2.6 else 6]
    return EMBER[0 if edge(t) == 0 and t.w > 2 and t.h > 2 else 1]


def diamond(cx, y, hx, hz, lean=0.0):
    """Four points around the long axis, the ring leaning along X so the breaks are not square."""
    return [[cx - hx, y - lean * hx, 0], [cx, y, -hz], [cx + hx, y + lean * hx, 0], [cx, y, hz]]


def ember_shard():
    rig = Rig("ember_shard", 64, 2)
    rig.bone("shard", (0, 0, 0))
    tip = [0.3, SHARD_TIP, 0]
    rig.loft("body", "shard", [
        diamond(0.7, SHARD_TAIL, 1.3, 0.9, lean=0.6),
        diamond(-0.5, -4.0, 3.3, 2.1, lean=-0.15),
        diamond(0.6, 1.0, 2.6, 1.7, lean=0.25),
        diamond(-0.3, 5.5, 1.5, 1.1),
        [tip, tip, tip, tip],
    ], molten)
    # One splinter breaking off the wide flank, so the outline is jagged from the side it is mostly seen from
    base = [2.2, -3.5, 0]
    spike = [rotate(p, (0, 0, -22.5), base) for p in
             diamond(base[0], base[1], 1.3, 0.9) + diamond(base[0] + 0.3, base[1] + 3.0, 0.8, 0.6)
             + [[base[0], base[1] + 6.5, 0]] * 4]
    rig.loft("splinter", "shard", [spike[0:4], spike[4:8], spike[8:12]], splinter, caps=(False, False))
    return rig


# ---- the bone ----

BONE_HALF = 9.5


def shaft(t):
    """The shaft: a pale run with a lit line down each face and shade where it meets the knobs."""
    reach = abs(t.py)
    if reach > 4.6:
        return BONE[2 if reach > 5.4 else 3]
    if t.w > 2 and t.x == t.w // 2:
        return BONE[5]
    return BONE[3 if t.x == 0 else 4]


def knob(t):
    """A knob: bright on its crown, dark in the notch between the pair and around its neck."""
    reach = abs(t.py)
    if abs(t.px) < 0.55 and abs(t.nx) > 0.5:
        return BONE[1 if reach < 8.2 else 2]
    if reach < 5.9:
        return BONE[2]
    if abs(t.ny) > 0.6:
        return BONE[6 if edge(t) > 0 else 5]
    if edge(t) == 0 and t.w > 2 and t.h > 2:
        return BONE[4]
    return BONE[6 if reach > 7.6 and edge(t) > 1 else 5]


def ring(cx, y, hx, hz):
    return [[cx - hx, y, -hz], [cx + hx, y, -hz], [cx + hx, y, hz], [cx - hx, y, hz]]


def bone():
    rig = Rig("bone", 64, 2)
    rig.bone("bone", (0, 0, 0))
    rig.loft("shaft", "bone", [ring(0, -6.2, 1.15, 0.95), ring(0, 0, 0.8, 0.7), ring(0, 6.2, 1.15, 0.95)], shaft,
             caps=(False, False))
    for end in (-1, 1):
        for side in (-1, 1):
            foot = [side * 1.0, end * 5.2, 0]
            rings = [ring(side * 1.35, end * 5.2, 0.95, 0.9), ring(side * 1.45, end * 6.7, 1.55, 1.35),
                     ring(side * 1.45, end * 8.3, 1.55, 1.35), ring(side * 1.4, end * BONE_HALF, 0.95, 0.85)]
            # Each knob leans away from its twin, which opens the notch between them
            rings = [[rotate(p, (0, 0, -22.5 * side * end), foot) for p in r] for r in rings]
            rig.loft("knob_%s_%s" % ("tip" if end > 0 else "butt", "r" if side > 0 else "l"), "bone", rings, knob)
    return rig


def main():
    ember_shard().save(MODELS / "ember_shard.bbmodel", {})
    bone().save(MODELS / "bone.bbmodel", {})


if __name__ == "__main__":
    main()
