"""Deterministic writer of the coke oven's model (assets/models/block/coke_oven.json): 2x4x2 cells, 0..32 by 0..64 by
0..32 model units, its firebox arch on north (-Z). CokeOvenLayout.cs mirrors the numbers its fire, load and creosote
stand at, so change the two together.

From the ground up: a stone brick firebox with an arched mouth, a fire brick shaft that steps in halfway, strapped in
bronze, a bronze cap with the charging hatch on it and a vent at its back corner, and down the west side the pipe that
drips creosote into an open trough.

Run from the repo root:
    python -I tools/generate-coke-oven-model.py           (writes the model)
    python -I tools/generate-coke-oven-model.py --check   (exit 1 if the file differs)
"""
import json
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TARGET = os.path.join(ROOT, "OpenGLTest", "assets", "models", "block", "coke_oven.json")

TEXTURES = {
    "particle": "fire_bricks",
    "stone": "stone_bricks",
    "fire": "fire_bricks",
    "plate": "coke_oven_sheet",
    "band": "coke_oven_band",
    "soot": "kiln_soot",
}
SIDES = ("north", "south", "west", "east", "up", "down")

elements = []


def box(low, high, texture, skip="", **other):
    """One cuboid. skip names sides nobody sees by their first letter; other gives a side a texture of its own."""
    faces = {}
    for side in SIDES:
        if side[0] in skip:
            continue
        name = other.get(side, texture)
        face = {"texture": "#" + name}
        if name == "band" and side in ("north", "south", "west", "east"):
            # One strap of the tile (its rows repeat every 4 units), laid level round every side
            run = (high[0] - low[0]) if side in ("north", "south") else (high[2] - low[2])
            face["uv"] = [0, 0, min(16, run), min(4, high[1] - low[1])] if run <= 16 else [0, 0, 16, min(4, high[1] - low[1])]
        faces[side] = face
    elements.append({"from": low, "to": high, "faces": faces})


def octagon(x0, z0, x1, z1, y0, y1, cut, texture, skip=""):
    """A shaft with its corners cut: a core with a side slab on its west and east."""
    box([x0 + cut, y0, z0], [x1 - cut, y1, z1], texture, skip)
    box([x0, y0, z0 + cut], [x0 + cut, y1, z1 - cut], texture, skip + "e")
    box([x1 - cut, y0, z0 + cut], [x1, y1, z1 - cut], texture, skip + "w")


def strap(x0, z0, x1, z1, y0, y1, cut):
    octagon(x0, z0, x1, z1, y0, y1, cut, "band")


def tube(x0, z0, x1, z1, y0, y1, wall, texture, inside, floor=None):
    """An open box: four walls, dark on the inside, and a floor at the height floor when one is given."""
    box([x0, y0, z0], [x1, y1, z0 + wall], texture, south=inside)
    box([x0, y0, z1 - wall], [x1, y1, z1], texture, north=inside)
    box([x0, y0, z0 + wall], [x0 + wall, y1, z1 - wall], texture, "ns", east=inside)
    box([x1 - wall, y0, z0 + wall], [x1, y1, z1 - wall], texture, "ns", west=inside)
    if floor is not None:
        box([x0 + wall, y0, z0 + wall], [x1 - wall, floor, z1 - wall], inside, "nsew")


def build():
    # Firebox: a plinth, two piers, a back wall and a lintel round the arch, whose corners step in at its top
    box([0, 0, 0], [32, 3, 32], "stone")
    box([5, 3, 2], [10, 15, 30], "stone", "d", east="soot")
    box([22, 3, 2], [31, 15, 30], "stone", "d", west="soot")
    box([10, 3, 17], [22, 15, 30], "stone", "dew", north="soot")
    box([10, 12, 2], [22, 15, 17], "stone", "ews", down="soot")
    box([10, 10, 2], [12, 12, 17], "stone", "wsu", down="soot", east="soot")
    box([20, 10, 2], [22, 12, 17], "stone", "esu", down="soot", west="soot")
    box([10, 3, 2], [22, 4, 17], "soot", "dews")
    # The arch's fire brick surround and its keystone
    box([7, 3, 0.5], [10, 12, 2], "fire", "ds")
    box([22, 3, 0.5], [25, 12, 2], "fire", "ds")
    box([8, 12, 0.5], [24, 14, 2], "fire", "s")
    box([14, 11, 0], [18, 15, 2], "plate", "s")
    box([4, 15, 1], [32, 17, 31], "stone")

    # The shaft and its straps
    octagon(3, 3, 29, 29, 17, 33, 3, "fire", "d")
    strap(2.5, 2.5, 29.5, 29.5, 20, 22, 3)
    octagon(5, 5, 27, 27, 33, 48, 3, "fire", "d")
    strap(2.5, 2.5, 29.5, 29.5, 32, 34, 3)
    strap(4.5, 4.5, 27.5, 27.5, 40, 42, 3)
    # The door the charcoal is drawn from
    box([10, 23, 2], [22, 31, 3], "band", "s")
    box([11, 24, 1.25], [21, 30, 2], "plate", "s")
    box([12.5, 26.5, 0.5], [19.5, 27.5, 1.25], "band", "s")

    # The bronze cap
    strap(3.5, 3.5, 28.5, 28.5, 47, 49, 3)
    octagon(5, 5, 27, 27, 49, 53, 3, "plate", "d")
    octagon(7, 7, 25, 25, 53, 56, 3, "plate", "d")
    # The hatch it is charged through, with its handle
    box([10, 56, 8], [20, 57, 18], "band", "d")
    box([11, 57, 9], [19, 59, 17], "plate", "d")
    box([12, 59, 12], [13, 61, 14], "band", "d")
    box([17, 59, 12], [18, 61, 14], "band", "d")
    box([12, 61, 12], [18, 62, 14], "band")
    # The vent at the back corner
    tube(20, 20, 26, 26, 52, 62, 1.5, "plate", "soot", 60)
    tube(19, 19, 27, 27, 62, 64, 2, "band", "soot")

    # The creosote's pipe, out of the cap and down the west side into its trough
    box([1, 49.5, 14], [6, 52.5, 18], "plate", "e")
    box([1, 13, 14], [4, 49.5, 18], "plate", "u")
    for low in (18, 30, 43):
        box([0.5, low, 13.5], [4.5, low + 1.5, 18.5], "band")
    tube(0, 8, 5, 24, 3, 11, 1, "plate", "soot", 4)
    tube(0, 8, 5, 24, 11, 13, 1, "band", "soot")
    return {"textures": TEXTURES, "elements": elements}


def text():
    model = build()
    lines = ["{", "  // The coke oven, 2x4x2 cells, written by tools/generate-coke-oven-model.py (change it there, with CokeOvenLayout.cs).",
             '  "textures": ' + json.dumps(model["textures"]) + ",", '  "elements": [']
    rows = ["    " + json.dumps(element) for element in model["elements"]]
    lines.append(",\n".join(rows))
    lines += ["  ]", "}", ""]
    return "\n".join(lines).replace("\n", "\r\n")


if __name__ == "__main__":
    wanted = text().encode("utf-8")
    if "--check" in sys.argv:
        with open(TARGET, "rb") as file:
            sys.exit(0 if file.read() == wanted else 1)
    with open(TARGET, "wb") as file:
        file.write(wanted)
    print("wrote", os.path.relpath(TARGET, ROOT), len(elements), "elements")
