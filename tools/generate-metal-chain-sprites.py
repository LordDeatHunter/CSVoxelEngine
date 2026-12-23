"""Deterministic generator of the metal chain sprites.

Two interlocked links share one pixel map across eight metal palettes. The lower
link turns out toward the viewer. The crossing alternates which rim is in front.

Run from the repo root:
    python -I tools/generate-metal-chain-sprites.py           (writes the sprites)
    python -I tools/generate-metal-chain-sprites.py --check   (exit 1 if any file differs)
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

# o (outline), d (shade), m (body), l (light), w (glint)
METALS = {
    "hot_steel": "78140a be320f eb6e1e faaf3c ffeb96",
    "lead": "2c303c 464c5c 646c7e 848c9e a8b0c0",
    "bronze": "311309 5f3c15 906023 cf9c49 f0c468",
    "silver": "5a606c 8c94a0 bac0ca dce0e8 f8faff",
    "iron": "202020 4c4c4c 7d7d7d a1a1a1 eaeaea",
    "steel": "151c27 344456 647d90 88a0ae d9e3de",
    "rimesteel": "1c2236 3a475e 5c6e86 86e4fa e4fcff",
    "magmasteel": "181014 4e221e 802e1c c45424 faa048",
}




LINKS = (
    "................................",
    ".....................oooooo.....",
    "....................olwwwlmo....",
    "...................owwllllmdo...",
    "..................owllmddmmddo..",
    ".................ollmdoooomddo..",
    ".................olmdo....olmo..",
    "................ollmo.....olmo..",
    "................olmdo....owlmo..",
    "...............owlmo.....olmdo..",
    "...............olldo....ollmo...",
    "..............olmddo....olmdo...",
    "..............omddo....olldo....",
    "............ooooooo....omddo....",
    "..........oowwwllmmo..omddo.....",
    "........oowwlllmmmdmoooldo......",
    "......oolllmmdddommdooolmo......",
    "....oolmmddooowllmdooolmdo......",
    "...ollmmddoo..ollmmooolmo.......",
    "..owwlmdoo....olmmlllmddo.......",
    ".owwlmdo......odmmmmdddo........",
    ".ollmdo........odddddoo.........",
    ".olmdo........omddooo...........",
    ".olmdo......oollmddo............",
    ".olmmdo...oowwlmmdo.............",
    ".omlmdooowwllmddoo..............",
    "..ommllllmmdddoo................",
    "..oddmmmmdddoo..................",
    "...oddddddoo....................",
    "....oooooo......................",
    "................................",
    "................................",
)


def outputs():
    return [(os.path.join(art.ITEMS, metal + "_chain.png"), art.paint(LINKS, art.keyed("odmlw", colors)))
            for metal, colors in METALS.items()]


if __name__ == "__main__":
    sys.exit(art.run(outputs(), sys.argv))
