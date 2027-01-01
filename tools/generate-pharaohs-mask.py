"""Deterministic generator of the Pharaoh's Mask. Writes:

    Voxelite/assets/models/armor/pharaohs_mask.bbmodel      as it is worn, with its embedded skin
    Voxelite/assets/textures/items/armor/pharaohs_mask.png        its icon, 32x32, from the same ramps

The trophy of the pharaoh (generate-pharaoh-model.py) on the player's head: a gold face in relief with painted eyes, a
nemes of gold and lapis pleats that flares over the shoulders, two lappets, a tied queue, a cobra on the brow and a
plaited beard. One group, Head, pivoted like the player's own, with its skin embedded, four texels to a model unit.

The hood is closed round the whole head and the face stands well before it, so no hair, ear, mustache or whisker shows
through. A long beard hangs out below the chin. Only the lappets, the beard and the queue reach below the neck: the rest
ends above the shoulders, so a turning head sweeps over them.

Run from the repo root: python -I tools/generate-pharaohs-mask.py
    --check   exit 1 if either differs from the file
"""
import importlib.util
import math
import sys
from pathlib import Path

from PIL import Image
import os

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, quad = mob.kit, mob.quad
art = mob.load("desert_undead_art")
GOLD, LAPIS, JADE = art.GOLD, art.LAPIS, art.TURQUOISE
RUBY = kit.ramp("641b20 a52d26 e65a2c ffb658")

OUT = mob.ASSETS / "models" / "armor" / "pharaohs_mask.bbmodel"
ICON = mob.ASSETS / "textures" / "items" / "armor" / "pharaohs_mask.png"
DENSITY = 4
SKIN = 192


def nemes(t):
    """Match the boss's pleat spacing across the stepped folds, even as their depth changes."""
    if t.ny < -0.7:
        return LAPIS[0]
    if t.ny > 0.7:
        rim = min(t.x, t.w - t.x - 1, t.y, t.h - t.y - 1)
        return LAPIS[1 if rim == 0 else 3 if rim == 1 else 2]
    across = t.pz if abs(t.nx) > 0.5 else abs(t.px)
    glint = math.floor(across * DENSITY) % 11 in (3, 4)
    row = math.floor((27.25 - t.py) * DENSITY) % 9
    if row < 3:
        return GOLD[(3, 2, 1)[row] + glint]
    return LAPIS[0 if row == 3 else 1 if row >= 7 else 2 + glint]


def diadem(t):
    if t.ny > 0.7:
        return GOLD[4]
    if t.ny < -0.7 or t.y == t.h - 1:
        return GOLD[0]
    if t.y == 0:
        return GOLD[4]
    if abs(t.nz) > 0.7 and 2.5 < abs(t.px) < 3.5:
        return JADE[2 if t.y == 1 else 1]
    return GOLD[3 if (t.x + t.y) % 12 < 6 else 2]


# Each row runs from the bridge to the temple. Use the same eye colors as the boss.
FEATURES = (
    "2222222222222",
    "3333333333332",
    "4333bbbb33332",
    "43bbBBBBbb321",
    "43b333333bbb1",
    "433kkkkkk3321",
    "43kwwiiwwkk21",
    "43kwwiiww2kk1",
    "433llllll3221",
    "4333333333221",
    "4333333333221",
    "4333333333221",
    "4334444433221",
    "3333433332221",
    "2223333322221",
    "3333333222111",
    "0000033222111",
    "4444322222111",
    "3333322221111",
    "3222222211111",
    "2111111111111",
    "1111111111111",
)
INK = {**{str(i): color for i, color in enumerate(GOLD)},
       "k": LAPIS[0], "b": LAPIS[1], "B": LAPIS[2], "l": LAPIS[1],
       "i": art.KOHL, "w": art.IVORY}


def face(t):
    if t.nz > -0.5:
        return GOLD[1 if t.ny < 0.5 else 3]
    return INK[FEATURES[t.y][math.floor(abs(t.px) * DENSITY)]]


def cobra(t):
    if t.nz < -0.5 and 1 <= t.y <= 2 and 0.5 < abs(t.px) < 1.15:
        return RUBY[2 if t.y == 1 else 0]
    if t.ny > 0.7 or t.y == 0:
        return GOLD[4]
    return GOLD[3 if t.nz < -0.5 else 1]


def mask(rig):
    # The cowl and visor enclose the head under the face, including facial hair.
    rig.box("cowl", "Head", (-3.8, 21.76, -3.7), (3.8, 27.7, 3.82), nemes)
    rig.box("frame", "Head", (-4.32, 21.6, -4.6), (4.32, 27.5, -2.2), nemes)
    rig.box("crown", "Head", (-4.21, 27.5, -4.26), (4.21, 29.65, 3.8), nemes)
    rig.box("crest", "Head", (-3.53, 29.6, -3.63), (3.53, 30.26, 3.3), nemes)
    rig.box("back", "Head", (-4.27, 22.08, 3.45), (4.27, 27.82, 4.4), nemes)
    rig.box("queue", "Head", (-1.14, 20.3, 4.05), (1.14, 23.7, 5.02), nemes, bottom=0.8)
    rig.box("queue_tie", "Head", (-1.26, 21.55, 3.95), (1.26, 22.2, 5.18), art.gold(3))

    mob.box_pair(rig, "fold", "Head", (3.84, 22.12, -4.32), (5.04, 28.96, 3.53), nemes)
    mob.box_pair(rig, "wing", "Head", (4.94, 22.21, -3.72), (6.05, 27.08, 3.18), nemes)
    mob.box_pair(rig, "flare", "Head", (5.98, 22.28, -3.14), (6.92, 25.13, 2.86), nemes)
    mob.box_pair(rig, "lappet", "Head", (3.03, 21.03, -4.8), (4.85, 24.88, -3.7), nemes)
    mob.box_pair(rig, "lappet_cuff", "Head", (2.96, 20.85, -4.92), (4.94, 21.65, -3.68), art.gold(4))

    rig.box("face", "Head", (-3.25, 21.75, -5.07), (3.25, 27.25, -4.51), face)
    rig.box("nose", "Head", (-0.48, 23.68, -5.67), (0.48, 25.92, -4.96), art.gold(2), top=0.8)
    rig.loft("beard", "Head", [quad((0, 19.68, -5.85), 0.54, 0.42),
                               quad((0, 22.36, -5.03), 0.78, 0.55)], nemes)
    rig.box("beard_tip", "Head", (-0.59, 19.56, -6.3), (0.59, 20.13, -5.35), art.gold(2))
    rig.box("brow_band", "Head", (-5.12, 27.0, -5.16), (5.12, 28.0, -3.75), diadem)
    rig.box("cobra", "Head", (-0.78, 27.19, -5.53), (0.78, 29.36, -4.23), art.gold(8))
    rig.box("turquoise", "Head", (-0.56, 27.45, -5.7), (0.56, 28.61, -5.4), art.turquoise)
    rig.box("cobra_hood", "Head", (-1.33, 28.77, -5.4), (1.33, 30.75, -4.03), cobra, top=0.76)
    rig.box("cobra_snout", "Head", (-0.55, 29.17, -6.03), (0.55, 30.03, -5.25), art.gold(6))


# Half of the 32 px icon from the center outward. The near edge catches a little more light.
ICON_HALF = (
    "................",
    "kkk.............",
    "44kk............",
    "3r2kkkkkkkk.....",
    "332cbbbbbbbk....",
    "32kccccbaaakk...",
    "22k444433332k...",
    "JJk3333222221k..",
    "TJk1111111111k..",
    "11111111cbbbak..",
    "3333332kbbbbaak.",
    "33aaaaa3baaaakk.",
    "3a33333a444332k.",
    "33kkkkk2322221k.",
    "33wiiwwkk11111kk",
    "43allla2ccbbbbbk",
    "43333322bbbbbaak",
    "4344432kaaaaaaak",
    "3333322k4444332k",
    "1133321k3322221k",
    "3333221k1111111k",
    "0003221kccbbbaak",
    "443221kbbbbbaakk",
    "33221kkbaaaakkk.",
    "111kkk43332k....",
    "bbk..k32221k....",
    "aak..k11111k....",
    "32k..kkkkkkk....",
    "11k.............",
    "bck.............",
    "32k.............",
    "kk..............",
)
ICON_INK = {**INK, "a": LAPIS[1], "c": LAPIS[3], "b": LAPIS[2], "r": RUBY[1],
            "J": JADE[2], "T": JADE[3]}


def icon():
    image = Image.new("RGBA", (32, 32))
    for y, row in enumerate(ICON_HALF):
        for u, key in enumerate(row):
            if key == ".":
                continue
            light = key
            if key in "23" and (u + y) % 9 < 4:
                light = str(int(key) + 1)
            image.putpixel((15 - u, y), ICON_INK[light])
            image.putpixel((16 + u, y), ICON_INK[key])
    return image


def same(path, image):
    path = Path(texture_folders.grouped(path))
    if not path.exists():
        return False
    with Image.open(path) as existing:
        return existing.size == image.size and existing.convert("RGBA").tobytes() == image.tobytes()


def main(check):
    rig = kit.Rig("pharaohs_mask", SKIN, DENSITY)
    rig.bone("Head", (0, 22, 0))
    mask(rig)
    if check:
        return OUT.exists() and OUT.read_text("utf-8") == rig.build({}) and same(ICON, icon())
    rig.save(OUT, {})
    icon().save(ICON, optimize=True)
    return True


if __name__ == "__main__":
    if not main("--check" in sys.argv):
        sys.exit("stale: %s or %s" % (OUT, ICON))
