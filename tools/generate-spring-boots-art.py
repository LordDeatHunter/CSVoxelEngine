"""Deterministic placeholder art of the spring boots (leather boots on steel springs).

Writes exactly two files:
  OpenGLTest/assets/textures/items/spring_boots.png    the 32x32 inventory icon: leather_boots.png with a shorter shaft,
                                                       standing on a steel coil under each sole
  OpenGLTest/assets/models/armor/spring_boots.bbmodel  the worn model: leather_boots.bbmodel with a steel coil (three
                                                       plates on a post) behind each heel, its skin embedded

Every added texel comes from the steel_spring.png palette, so there are no blends. Recorded in USER_TODO.md; replace with
hand-made art (keep the group names and pivots, see "Worn armor (I-3)" in docs/agents/player-systems.md) and delete this
script. Run: python tools/generate-spring-boots-art.py
"""
import base64
import io
import json
import uuid
from pathlib import Path

from PIL import Image
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"
ITEMS = ASSETS / "textures" / "items"
ARMOR = ASSETS / "models" / "armor"
NAME = "spring_boots"

STEEL = {
    "L": (196, 206, 220, 255),
    "M": (146, 158, 174, 255),
    "S": (104, 116, 132, 255),
    "D": (68, 78, 92, 255),
    "K": (40, 46, 56, 255),
}

# Rows of the shaft taken out of the leather boots' icon to make room for the springs
CUT_FROM, CUT_ROWS = 14, 5
# The coil under the front boot's sole and under the back one's, at their left end
FRONT_COIL = (2, 26, [
    "KLLLLLLMMSK...",
    "..KDDSSSSDDK..",
    ".KLLLLLMMMSK..",
    "...KDDSSSDDDK.",
    "KLLLLLLLMMMSSK",
    ".KKKKKKKKKKKK.",
])
BACK_COIL = (17, 21, [
    "KMMMSSSK.",
    "..KDDDDK.",
    ".KMMSSSK.",
    "..KDDDDDK",
    ".KMMMSSSK",
    "..KKKKKK.",
])


def icon():
    boots = Image.open(ITEMS / "leather_boots.png").convert("RGBA")
    image = Image.new("RGBA", boots.size)
    below = CUT_FROM + CUT_ROWS
    image.paste(boots.crop((0, 0, 32, CUT_FROM)), (0, 0))
    image.paste(boots.crop((0, below, 32, 32)), (0, CUT_FROM))
    for left, top, rows in (BACK_COIL, FRONT_COIL):
        for y, row in enumerate(rows):
            for x, key in enumerate(row):
                if key != ".":
                    image.putpixel((left + x, top + y), STEEL[key])
    image.save(ITEMS / f"{NAME}.png")


def cube(name, side, low, high, uv):
    # The right boot is the left one mirrored in x
    x0, x1 = (low[0], high[0]) if side < 0 else (-high[0], -low[0])
    a, b = [x0, low[1], low[2]], [x1, high[1], high[2]]
    return {
        "name": name, "type": "cube", "box_uv": False, "autouv": 0,
        "uuid": str(uuid.uuid5(uuid.NAMESPACE_URL, f"{NAME}/{name}/{side}/{low[1]}")),
        "origin": [round((p + q) / 2, 3) for p, q in zip(a, b)], "rotation": [0, 0, 0],
        "faces": {face: {"uv": uv, "texture": 0} for face in ("north", "south", "east", "west", "up", "down")},
        "from": a, "to": b,
    }


def model():
    doc = json.loads((ARMOR / "leather_boots.bbmodel").read_text(encoding="utf-8"))
    texture = doc["textures"][0]
    skin = Image.open(io.BytesIO(base64.b64decode(texture["source"].split(",", 1)[1]))).convert("RGBA")
    # Under the leather's own crops: a lit plate (5x1 texels) and the dark post (2x5)
    for x, key in enumerate("MLLMS"):
        skin.putpixel((x, 24), STEEL[key])
    for y in range(5):
        skin.putpixel((0, 26 + y), STEEL["D"])
        skin.putpixel((1, 26 + y), STEEL["K"])
    plate, post = [0, 24, 5, 25], [0, 26, 2, 31]
    groups = {group["name"]: group for group in doc["outliner"]}
    for group, side in (("ShinL", -1), ("ShinR", 1)):
        parts = [cube("Spring post", side, [-2.3, 0.4, 1.9], [-1.3, 2.9, 2.9], post)]
        for low, shift in ((0.2, 0.0), (1.3, 0.25), (2.4, 0.0)):
            parts.append(cube("Spring coil", side, [-3.05 + shift, low, 1.8], [-0.8 + shift, low + 0.5, 3.4], plate))
        doc["elements"] += parts
        groups[group]["children"] += [part["uuid"] for part in parts]
    buffer = io.BytesIO()
    skin.save(buffer, "PNG")
    texture["source"] = "data:image/png;base64," + base64.b64encode(buffer.getvalue()).decode()
    texture["name"] = f"{NAME}.png"
    texture["uuid"] = str(uuid.uuid5(uuid.NAMESPACE_URL, f"{NAME}/skin"))
    doc["name"] = NAME
    (ARMOR / f"{NAME}.bbmodel").write_text(json.dumps(doc), encoding="utf-8")


if __name__ == "__main__":
    icon()
    model()
