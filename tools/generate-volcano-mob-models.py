"""Deterministic generator of the volcano dungeon's mob models and skins (placeholder art, listed in USER_TODO.md).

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

paletted, faced, cracked = cave.paletted, cave.faced, cave.cracked

# ---- the palettes: obsidian plate and black ash, each lit by one ember ramp -----------------------

PLATE, PLATE_DARK, PLATE_DEEP = (58, 46, 72), (38, 30, 50), (22, 18, 30)
ASH, ASH_DARK, ASH_DEEP = (70, 64, 62), (48, 44, 42), (30, 28, 26)
EMBER, EMBER_HOT = (226, 92, 28), (255, 176, 70)
ROBE, ROBE_DARK = (120, 34, 22), (82, 22, 16)

CINDER_KNIGHT = {
    "name": "cinder_knight",
    "uuid": 0xb0,
    "skin": 128,
    "origins": {"Torso": (0, 12, 0), "Head": (0, 24, 0), "ArmR": (7, 23, 0), "ArmL": (-7, 23, 0),
                "LegR": (2.5, 12, 0), "LegL": (-2.5, 12, 0)},
    "cubes": [
        ("torso", "Torso", (-5, 12, -3), (5, 24, 3),
         cracked(paletted((PLATE, PLATE, PLATE_DARK), 41), EMBER, EMBER_HOT, 42)),
        ("pauldrons", "Torso", (-7.5, 21, -3.5), (7.5, 25, 3.5), paletted((PLATE_DARK, PLATE_DEEP), 43)),
        ("helm", "Head", (-3.5, 24, -3.5), (3.5, 31, 3.5),
         faced(paletted((PLATE, PLATE_DARK), 44), EMBER_HOT, 3, (1, 2, 4, 5), mouth=PLATE_DEEP)),
        ("crest", "Head", (-0.5, 31, -3), (0.5, 34, 3), paletted((EMBER, EMBER_HOT), 45)),
        ("arm_right", "ArmR", (5, 11, -2), (9, 23, 2), cracked(paletted((PLATE, PLATE_DARK), 46), EMBER, EMBER_HOT, 47)),
        ("gauntlet_right", "ArmR", (4.5, 6, -2.5), (9.5, 11, 2.5), paletted((PLATE_DARK, PLATE_DEEP), 48)),
        ("arm_left", "ArmL", (-9, 11, -2), (-5, 23, 2), cracked(paletted((PLATE, PLATE_DARK), 46), EMBER, EMBER_HOT, 47)),
        ("gauntlet_left", "ArmL", (-9.5, 6, -2.5), (-4.5, 11, 2.5), paletted((PLATE_DARK, PLATE_DEEP), 48)),
        ("leg_right", "LegR", (0.5, 0, -2.5), (4.5, 12, 2.5), paletted((PLATE_DARK, PLATE_DEEP), 49)),
        ("leg_left", "LegL", (-4.5, 0, -2.5), (-0.5, 12, 2.5), paletted((PLATE_DARK, PLATE_DEEP), 49)),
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
