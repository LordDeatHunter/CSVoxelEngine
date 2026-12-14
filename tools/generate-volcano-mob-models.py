"""Deterministic generator of the volcano dungeon's mob models and skins.

Writes, under OpenGLTest/assets:
  models/entity/cinder_knight.bbmodel + cinder_knight.png    the shaft's armored brute (a burning haymaker)
  models/entity/ashcaller.bbmodel + ashcaller.png            the shaft's caster (lobs magma bolts)

Only these four files: the cave mobs' generator (tools/generate-cave-mob-models.py) is loaded for its painters and
clips and is never run here, since some of its committed skins were edited by hand. The rig, UV, PNG, JSON and clip
machinery is the hell mobs' generator's underneath. No randomness and no image library: every shade comes from a
small hand-picked palette by an integer hash of the texel, so re-running reproduces every file byte for byte.
Run from the repo root:
    python -I tools/generate-volcano-mob-models.py           (writes the four files)
    python -I tools/generate-volcano-mob-models.py --check   (exit 1 if any file differs)

Rig contract (EntityContract.RequireHumanoid): both carry Torso, Head, ArmL, ArmR, LegL and LegR, Head and the arms
nested under Torso and the legs at the top level, facing -Z, 16 px = 1 block, feet on y = 0. The cinder knight
wears the magmaborn's clips (its "melee" carries "impact") and the ashcaller the shardling's (its "throw" carries
"release").
The clips turn the limbs about their pivots, so they fit any rig of the same groups.
"""
import importlib.util
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("cave_mobs", os.path.join(HERE, "generate-cave-mob-models.py"))
cave = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(cave)
hell = cave.hell

paletted, faced = cave.paletted, cave.faced

# ---- the palettes: obsidian plate and black ash, each lit by one ember ramp -----------------------

ASH, ASH_DARK, ASH_DEEP = (70, 64, 62), (48, 44, 42), (30, 28, 26)
EMBER, EMBER_HOT = (226, 92, 28), (255, 176, 70)
ROBE, ROBE_DARK = (120, 34, 22), (82, 22, 16)

ARMOR = hell.palette("161321 30273e 48405b 655b79 897f98 b3acbf")
DARK = hell.carved(ARMOR[:4])
PLATE = hell.carved(ARMOR[1:5])
STEEL = hell.carved(ARMOR[2:])
COPPER = hell.carved(hell.palette("673820 a25b32 c77d46 edaa6c"))
CLOTH = hell.carved(hell.palette("57162a 941e31 c5393b ed6050"))
HOT = hell.carved(hell.palette("f47a12 ff9e19 ffc737 fff087"))
CINDER_KNIGHT = {
    "shapes": {
        "cuirass": (0.75, 1), "boss": (0.35, 1), "gem": (0.22, 1),
        "pauldron": (1.15, 0.79), "ridge": (1, 0.25, -22.5, 0, 0),
        "tasset": (1.15, 0.9, 22.5, 0, 0.9), "brace": (0.74, 1.12),
        "knee": (0.44, 1), "cheek": (0.5, 1), "cape": (1.36, 1, 0, -22.5, 1),
        "greave": (0.76, 1), "plume": (1, 0.73, 0, -22.5), "tail": (0.2, 1, 0, -45, 1),
    },
    "name": "cinder_knight",
    "uuid": 0xb0,
    "skin": 128,
    "origins": {"Torso": (0, 12, 0), "Head": (0, 24, 0), "ArmR": (7, 23, 0), "ArmL": (-7, 23, 0),
                "LegR": (2.5, 12, 0), "LegL": (-2.5, 12, 0)},
    "cubes": [
        ("body", "Torso", (-4, 12, -2.5), (4, 23.8, 2.5), DARK),
        ("cuirass", "Torso", (-5, 17, -3), (5, 23, 3), PLATE),
        ("gorget", "Torso", (-4.5, 22, -3.5), (4.5, 24, 3.5), STEEL),
        ("boss", "Torso", (-2.5, 16.5, -3.7), (2.5, 22, -2.2), COPPER),
        ("gem", "Torso", (-1.4, 18, -4), (1.4, 21.5, -3), HOT),
        ("belt", "Torso", (-4.5, 13, -3), (4.5, 15, 3), COPPER),
        ("tabard", "Torso", (-2, 7, -3.5), (2, 16, -3), CLOTH),
        ("cape", "Torso", (-4, 8.9, 3), (4, 23, 4), CLOTH),
        ("helm", "Head", (-3.5, 24.1, -3.5), (3.5, 30.8, 3.5), DARK),
        ("brow", "Head", (-4, 28.5, -4.5), (4, 31, 4), PLATE),
        ("visor", "Head", (-3, 27, -4), (3, 28, -3.5), HOT),
        ("nose", "Head", (-0.5, 25, -4.7), (0.5, 30, -4), COPPER),
        *hell.pair("cheek", "Head", (1, 24, -4.2), (3.7, 26.5, -3), PLATE),
        *hell.pair("hinge", "Head", (3.5, 26, -1), (4, 28, 1), COPPER),
        ("comb", "Head", (-1, 31, -3), (1, 32, 3), COPPER),
        ("plume", "Head", (-1, 31.5, -3), (1, 35, 6), CLOTH),
        ("tail", "Head", (-0.8, 26, 2.5), (0.8, 32.8, 6.5), CLOTH),
        *hell.pair("arm", "Arm", (5.5, 10.2, -1.8), (8.5, 23, 1.8), DARK),
        *hell.pair("pauldron", "Arm", (4.8, 20, -3.5), (10.5, 25, 3.5), PLATE),
        *hell.pair("rim", "Arm", (4.6, 19.9, -3.7), (10.7, 21, 3.7), COPPER),
        *hell.pair("ridge", "Arm", (6, 24, -2.5), (10, 28.5, 2.5), STEEL),
        *hell.pair("elbow", "Arm", (5, 15, -2), (9, 17, 2), COPPER),
        *hell.pair("brace", "Arm", (4.7, 10, -2.5), (9.3, 15, 2.5), PLATE),
        *hell.pair("fist", "Arm", (4.5, 6, -2.4), (9.5, 10, 2.4), DARK),
        *hell.pair("knuckle", "Arm", (5, 7, -3), (9, 9, -2.4), STEEL),
        *hell.pair("leg", "Leg", (0.6, 2.2, -2), (4.4, 12, 2), DARK),
        *hell.pair("tasset", "Leg", (2.2, 9, -3.2), (5, 14, 3.2), PLATE),
        *hell.pair("greave", "Leg", (0.4, 2, -2.7), (4.6, 7, 2.5), PLATE),
        *hell.pair("knee", "Leg", (1, 5, -3.2), (4, 8, -2.7), STEEL),
        *hell.pair("boot", "Leg", (0.3, 0, -4), (4.7, 2, 2.6), DARK),
        *hell.pair("grille", "Head", (1.6, 24.6, -4.4), (2.1, 26, -3.45), DARK),
        *hell.pair("stud", "Arm", (8, 22, -3.9), (9, 23, -3), COPPER),
        *hell.pair("border", "Torso", (1.5, 7, -3.7), (2, 15, -3.5), COPPER),
        *hell.pair("clasp", "Torso", (2.5, 20, -3.4), (4, 21, -2.4), STEEL),
    ],
}

ASHCALLER = {
    "name": "ashcaller",
    "uuid": 0xb4,
    "skin": 64,
    "origins": {"Torso": (0, 12, 0), "Head": (0, 23, 0), "ArmR": (5, 22, 0), "ArmL": (-5, 22, 0),
                "LegR": (1.75, 12, 0), "LegL": (-1.75, 12, 0)},
    "cubes": [
        ("robe", "Torso", (-3.5, 6, -2.5), (3.5, 23, 2.5), paletted((ROBE, ROBE, ROBE_DARK), 51)),
        ("mantle", "Torso", (-4.5, 19, -3), (4.5, 23, 3), paletted((ASH, ASH_DARK), 52)),
        ("hood", "Head", (-3, 23, -3), (3, 29, 3), faced(paletted((ASH_DARK, ASH_DEEP), 53), EMBER_HOT, 2, (1, 4))),
        ("hood_tip", "Head", (-1, 29, 0), (1, 31, 3), paletted((ASH_DARK, ASH_DEEP), 54)),
        ("arm_right", "ArmR", (3.5, 13, -1.5), (6.5, 22, 1.5), paletted((ROBE, ROBE_DARK), 55)),
        ("ember_right", "ArmR", (4, 10, -1.5), (6, 13, 1.5), paletted((EMBER, EMBER_HOT), 56)),
        ("arm_left", "ArmL", (-6.5, 13, -1.5), (-3.5, 22, 1.5), paletted((ROBE, ROBE_DARK), 55)),
        ("ember_left", "ArmL", (-6, 10, -1.5), (-4, 13, 1.5), paletted((EMBER, EMBER_HOT), 56)),
        ("leg_right", "LegR", (0.5, 0, -1.5), (3, 12, 1.5), paletted((ASH_DARK, ASH_DEEP), 57)),
        ("leg_left", "LegL", (-3, 0, -1.5), (-0.5, 12, 1.5), paletted((ASH_DARK, ASH_DEEP), 57)),
    ],
}


def outputs():
    files = []
    for rig, clips in ((CINDER_KNIGHT, cave.magmaborn_clips()), (ASHCALLER, cave.shardling_clips())):
        text = hell.inline_number_arrays(json.dumps(hell.project(rig, clips), indent=4)) + "\n"
        files.append((os.path.join(hell.ENTITY_DIR, rig["name"] + ".bbmodel"), text.encode("utf-8"), True))
        files.append((os.path.join(hell.ENTITY_DIR, rig["name"] + ".png"), hell.skin(rig), False))
    return files


if __name__ == "__main__":
    hell.main(outputs)
