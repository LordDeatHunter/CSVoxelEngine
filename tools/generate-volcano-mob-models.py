"""Deterministic generator of the volcano dungeon's mob models and skins.

Writes, under OpenGLTest/assets:
  models/entity/cinder_knight.bbmodel + cinder_knight.png    the shaft's armored brute (a burning haymaker)
  models/entity/ashcaller.bbmodel + ashcaller.png            the shaft's caster (lobs magma bolts)

Only these four files: the cave mobs' generator (tools/generate-cave-mob-models.py) is loaded for its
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

CINDER = hell.palette("110e19 26202c 423646 63535b 897477 b39a8d")
SCARLET = hell.palette("360f20 621627 92252a bf3728 e46030")
ASH = hell.surface(CINDER[1:], grain=2)
SOOT = hell.surface(CINDER[:5], grain=2)
ROBE = hell.surface(SCARLET, grain=2)
MASK = hell.surface(CINDER + hell.FIRE[1:], {"north": [
    "110000000011", "100000000001", "000001100000", "100001100001",
    "176001100671", "078901109870", "007801108700", "006001100600",
    "000011110000", "001011110100", "001001100100", "000000000000",
]})
HEM = hell.surface(SCARLET + hell.FIRE, hell.sides([
    "1122211221122211", "1233221221223321", "1233221221223321", "1233221221223321",
    "12.3221221223.21", "1233221221223321", "1233221221223321", "1233221221223321",
    "1223221221223221", "1223221331223221", "1221223443221221", "1242124664212421",
    "1464246776424641", "1676667887666761", "0111111001111110", "1001000110001001",
]))
STOLE = hell.surface(CINDER + hell.FIRE[1:], hell.sides([
    "13221", "12321", "12321", "13221", "13621", "16761", "17271", "16761",
    "13621", "12321", "12231", "13621", "16761", "17871", "16661", "01110",
]))
ASHCALLER = {
    "name": "ashcaller", "uuid": 0xb4, "skin": 224, "texels_per_unit": 2,
    "origins": {"Torso": (0, 12, 0), "Head": (0, 23, 0), "ArmR": (5, 22, 0), "ArmL": (-5, 22, 0),
                "LegR": (1.75, 12, 0), "LegL": (-1.75, 12, 0)},
    "shapes": {
        "robe": (1.28, 0.85), "chest": (0.79, 1), "mantle": (1.12, 0.81),
        "hood": (1, 0.85), "cowl": (1, 0.52, 0, 22.5, 0),
        "jowl": (1.08, 0.76), "arch": (1, 1, -22.5),
        "censer": (1, 1, 45), "heart": (1, 1, 45),
        "stole": (0.86, 1, 0, 0, 1), "pauldron": (1.12, 0.65, -22.5),
        "sleeve": (1.2, 0.78), "ember": (0.66, 1), "greave": (1, 0.82),
    },
    "cubes": [
        ("robe", "Torso", (-4, 4, -3), (4, 14, 3), HEM),
        ("chest", "Torso", (-4, 12, -2.5), (4, 23, 2.5), ROBE),
        ("belt", "Torso", (-3.7, 12.8, -2.85), (3.7, 14.8, 2.85), SOOT),
        ("mantle", "Torso", (-5, 18, -3.6), (5, 23.5, 3.6), ASH),
        *hell.pair("stole", "Torso", (0.45, 7, -3.75), (2.95, 19.5, -2.65), STOLE),
        ("censer", "Torso", (-1.9, 17.5, -4.15), (1.9, 21.3, -3.3), SOOT),
        ("heart", "Torso", (-1, 18.4, -4.6), (1, 20.4, -4), hell.GLOVE),
        ("hood", "Head", (-4.3, 22.5, -3.45), (4.3, 29, 4), SOOT),
        ("cowl", "Head", (-3.8, 28, -3.3), (3.8, 32, 4), ASH),
        ("mask", "Head", (-3, 22.6, -3.8), (3, 28.6, -3), MASK),
        *hell.pair("jowl", "Head", (2.8, 21.5, -4.3), (4.7, 28.3, 1.5), ASH),
        *hell.pair("arch", "Head", (-0.35, 27.5, -4.8), (4.5, 29.1, -2.1), ASH),
        *hell.pair("pauldron", "Arm", (3.3, 19.8, -2.8), (8.2, 24, 2.8), SOOT),
        *hell.pair("sleeve", "Arm", (3.3, 13, -1.85), (6.7, 22, 1.85), ROBE),
        *hell.pair("cuff", "Arm", (2.9, 12, -2.2), (7.1, 14.5, 2.2), STOLE),
        *hell.pair("ember", "Arm", (3.5, 9.5, -1.8), (6.5, 12.4, 1.8), hell.GLOVE),
        *hell.pair("greave", "Leg", (0.4, 0, -1.9), (3.1, 12, 1.5), SOOT),
    ],
}


def outputs():
    files = []
    # Keep the raised hand outside the hood without shifting the release key.
    cast = cave.shardling_clips(windup_roll=-22)
    for rig, clips in ((CINDER_KNIGHT, cave.magmaborn_clips()), (ASHCALLER, cast)):
        text = hell.inline_number_arrays(json.dumps(hell.project(rig, clips), indent=4)) + "\n"
        files.append((os.path.join(hell.ENTITY_DIR, rig["name"] + ".bbmodel"), text.encode("utf-8"), True))
        files.append((os.path.join(hell.ENTITY_DIR, rig["name"] + ".png"), hell.skin(rig), False))
    return files


if __name__ == "__main__":
    hell.main(outputs)
