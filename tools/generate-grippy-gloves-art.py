"""Deterministic placeholder art of the grippy gloves (leather gloves coated with slime and stitched with spider silk).

Writes exactly two files:
  OpenGLTest/assets/textures/items/grippy_gloves.png   the 32x32 inventory icon, in the pose, outline and light of the
                                                       other glove icons: brown leather, a silk-stitched cuff, a silk
                                                       wrist wrap and green slime on the palm, thumb and fingertips
  OpenGLTest/assets/models/armor/grippy_gloves.bbmodel the worn model: leather_gloves.bbmodel's groups (ForearmL,
                                                       ForearmR), pivots and five cubes per arm, plus a raised slime cap
                                                       over the fingertips and a raised palm pad on the hand's inner
                                                       face, with its own embedded 64x64 skin

Every texel is authored below as a character grid over one fixed palette (leather, slime and silk ramps taken from
leather_gloves.png, slime.png and spider_silk.png), so there are no blends and no noise. The right arm is the left one
mirrored, with mirrored copies of its faces in the skin. Recorded in USER_TODO.md; replace with hand-made art (keep the
group names and pivots, see "Worn armor (I-3)" in docs/agents/player-systems.md) and delete this script.
Run: python tools/generate-grippy-gloves-art.py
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
ICON_PATH = ASSETS / "textures" / "items" / "grippy_gloves.png"
MODEL_PATH = ASSETS / "models" / "armor" / "grippy_gloves.bbmodel"
NAME = "grippy_gloves"
SKIN_SIZE = 64

PALETTE = {
    ".": (0, 0, 0, 0),
    # leather (leather_gloves.png): outline, then dark to light
    "o": (0x30, 0x1C, 0x19, 255),
    "1": (0x49, 0x29, 0x1F, 255),
    "2": (0x63, 0x36, 0x26, 255),
    "3": (0x80, 0x49, 0x2E, 255),
    "4": (0x99, 0x5F, 0x3C, 255),
    "5": (0xB0, 0x7A, 0x4E, 255),
    "6": (0xC9, 0x95, 0x65, 255),
    # slime (slime.png), dark to light
    "A": (0x19, 0x33, 0x2D, 255),
    "B": (0x25, 0x56, 0x2E, 255),
    "C": (0x46, 0x82, 0x32, 255),
    "D": (0x75, 0xA7, 0x43, 255),
    "E": (0xA8, 0xCA, 0x58, 255),
    # spider silk (spider_silk.png), dark to light
    "s": (0x76, 0x78, 0x8E, 255),
    "t": (0xB3, 0xBA, 0xCA, 255),
    "u": (0xE5, 0xE8, 0xEB, 255),
}

ICON = [
    "................................",
    ".................oooooooooo.....",
    "................o4555555555o....",
    "...............o34443333333o....",
    "...............o1tt1tt1ss11o....",
    "...............o11o1oo111o1o....",
    "........oooooooooooooooooooo....",
    ".......o5666666666o4433322o.....",
    "......o34443333333o3333221o.....",
    "......o1uu1uu1tt11o3332221o.....",
    "......o11o1oo111o1o3332221o.....",
    "......ooooooooooooo2222211o.....",
    ".......o655544433outuuttsto.....",
    ".......o654444332otsttsssso.....",
    ".......o544443332o11111111o.....",
    ".......o454443332o55554443o.....",
    ".......o333333322o43333332o.....",
    "....oo.outuutuutto33332221o.....",
    "...oEDootsttsttsso33222211o.....",
    "..oDEDCo111111111o33433431o.....",
    "..oDC3445CDEDDC54o21431421o.....",
    "..o45445CDDDCCCB3oBADCACBAo.....",
    "...o34444BCCCBB32oBACBABBAo.....",
    "....o334444333322oAoBBoBBo......",
    ".....o22444544542oo.oo.oo.......",
    "......oBEDAEDAEDBo..............",
    ".......oEDADDADCBo..............",
    ".......oDCACCACBBo..............",
    ".......oCBoCBoBBo...............",
    "........oo.oo.oo................",
    "................................",
    "................................",
]

# The left arm's cubes: (name, from, to, faces). A face is a texel grid; "side" paints every side face that has no grid
# of its own. "outer" is the face away from the body, "inner" the one toward it (the palm), "front" is north (-Z).
LEATHER_7X7 = ["4444443", "4333332", "4333332", "4333332", "4333332", "4333332", "3222221"]
LEATHER_8X8 = ["44444443", "43333332", "43333332", "43333332", "43333332", "43333332", "43333332", "32222221"]
DARK_7X7 = ["2222221"] * 6 + ["1111111"]
DARK_8X8 = ["22222221"] * 7 + ["11111111"]
SILK_8X8 = ["tttttttt"] + ["tssssssss"[:8]] * 6 + ["ssssssss"]
GLOVE_SIDE = [
    "5444443", "4444433", "4443333", "4433333", "4333332", "3333322", "2222221",
    "5444443",
    "4443433",
    "4D333C2",
    "CCCCCCB",
    "BBBBBBA",
]
CUBES = [
    ("Elbow", (-7.4, 14.7, -1.8), (-3.8, 15.7, 1.8), {
        "side": ["5544443", "2222221"], "up": LEATHER_7X7, "down": DARK_7X7}),
    ("Glove", (-7.35, 8.98, -1.75), (-3.85, 14.73, 1.75), {
        "side": GLOVE_SIDE, "up": LEATHER_7X7, "down": DARK_7X7}),
    ("Wrist", (-7.475, 11.36, -1.875), (-3.725, 12.36, 1.875), {
        "side": ["uutuutut", "ttsttsts"], "up": SILK_8X8, "down": SILK_8X8}),
    ("Vambrace", (-7.6, 12.16, -2.0), (-3.6, 14.66, 2.0), {
        "side": ["55544444", "54443344", "44433334", "44333343", "22222221"],
        "outer": ["555tt444", "54422344", "444tt334", "44322343", "22222221"],
        "up": LEATHER_8X8, "down": DARK_8X8}),
    ("Cuff", (-7.725, 14.05, -2.125), (-3.475, 15.15, 2.125), {
        "side": ["5t555t54", "2s222s21"], "up": LEATHER_8X8, "down": DARK_8X8}),
    # The slime-dipped fingertips: a cap a little wider than the glove, its finger slits on the outer and inner faces
    ("FingerPad", (-7.45, 8.88, -1.85), (-3.75, 9.88, 1.85), {
        "side": ["EDDDDDC", "CCCCCBB"],
        "outer": ["EDADADC", "DCACABB"],
        "inner": ["EDADADC", "DCACABB"],
        "up": ["CCCCCCC"] * 7,
        "down": ["CDDDDCB", "CCCCCCB", "AAAAAAA", "CDDDDCB", "AAAAAAA", "CDDDDCB", "BBBBBBA"]}),
    # The grip pad raised off the palm
    ("PalmPad", (-3.85, 9.88, -1.25), (-3.65, 11.36, 1.25), {
        "side": ["B", "B", "B"], "inner": ["CDEDC", "DEDDC", "CCCCB"], "outer": ["BBBBB"] * 3,
        "up": ["B"] * 5, "down": ["A"] * 5}),
]
PIVOT = (-5.6, 15.2, 0.0)
# The origin each of leather_gloves.bbmodel's cubes carries; the two new cubes use their own center
ORIGINS = {"Elbow": (-5.6, 15.2, 0), "Glove": (-5.6, 11.855, 0), "Wrist": (-5.6, 11.86, 0),
           "Vambrace": (-5.6, 13.41, 0), "Cuff": (-5.6, 14.6, 0), "FingerPad": (-5.6, 9.38, 0),
           "PalmPad": (-3.75, 10.62, 0)}


def paint(grid):
    width = len(grid[0])
    if any(len(row) != width for row in grid):
        raise ValueError(f"ragged grid: {grid}")
    img = Image.new("RGBA", (width, len(grid)))
    img.putdata([PALETTE[c] for row in grid for c in row])
    return img


class Skin:
    """A shelf packer: identical grids share one rect."""

    def __init__(self):
        self.image = Image.new("RGBA", (SKIN_SIZE, SKIN_SIZE))
        self.rects = {}
        self.x = self.y = self.shelf = 0

    def place(self, grid):
        key = tuple(grid)
        if key in self.rects:
            return self.rects[key]
        img = paint(grid)
        if self.x + img.width > SKIN_SIZE:
            self.x, self.y, self.shelf = 0, self.y + self.shelf, 0
        if self.y + img.height > SKIN_SIZE:
            raise ValueError("the skin is full")
        self.image.paste(img, (self.x, self.y))
        rect = [self.x, self.y, self.x + img.width, self.y + img.height]
        self.x += img.width
        self.shelf = max(self.shelf, img.height)
        self.rects[key] = rect
        return rect


def mirrored(grid):
    return [row[::-1] for row in grid]


def arm_elements(skin, right):
    """One arm's cubes. The right arm mirrors the left in X: its inner face is west, and every grid is flipped."""
    elements = []
    for name, lo, hi, faces in CUBES:
        def face(key):
            grid = faces.get(key, faces["side"])
            return {"uv": skin.place(mirrored(grid) if right else grid), "texture": 0}

        box_from, box_to, origin = list(lo), list(hi), list(ORIGINS[name])
        if right:
            box_from[0], box_to[0], origin[0] = -hi[0], -lo[0], -origin[0]
        inner, outer = ("west", "east") if right else ("east", "west")
        elements.append({
            "name": name, "type": "cube", "box_uv": False, "autouv": 0,
            "uuid": str(uuid.uuid5(uuid.NAMESPACE_URL, f"{NAME}/{'R' if right else 'L'}/{name}")),
            "origin": origin, "rotation": [0, 0, 0],
            "faces": {"north": face("front"), "south": face("back"), inner: face("inner"), outer: face("outer"),
                      "up": face("up"), "down": face("down")},
            "from": box_from, "to": box_to})
    return elements


def build_model():
    skin = Skin()
    elements, groups, outliner = [], [], []
    for right in (False, True):
        cubes = arm_elements(skin, right)
        elements += cubes
        group = {"name": "ForearmR" if right else "ForearmL",
                 "origin": [-PIVOT[0] if right else PIVOT[0], PIVOT[1], PIVOT[2]],
                 "uuid": str(uuid.uuid5(uuid.NAMESPACE_URL, f"{NAME}/group/{right}")),
                 "rotation": [0, 0, 0], "export": True}
        groups.append(group)
        outliner.append({**group, "children": [c["uuid"] for c in cubes]})

    png = io.BytesIO()
    skin.image.save(png, "PNG")
    texture = {"name": f"{NAME}.png", "id": "0", "uuid": str(uuid.uuid5(uuid.NAMESPACE_URL, f"{NAME}/skin")),
               "width": SKIN_SIZE, "height": SKIN_SIZE, "uv_width": SKIN_SIZE, "uv_height": SKIN_SIZE,
               "internal": True, "source": "data:image/png;base64," + base64.b64encode(png.getvalue()).decode("ascii")}
    return {"name": NAME, "meta": {"format_version": "5.0", "model_format": "free", "box_uv": False},
            "resolution": {"width": SKIN_SIZE, "height": SKIN_SIZE},
            "elements": elements, "groups": groups, "outliner": outliner, "textures": [texture]}, skin.image


def colors(img):
    return len({p for p in img.get_flattened_data() if p[3] > 0})


def main():
    icon = paint(ICON)
    if icon.size != (32, 32):
        raise ValueError(f"the icon is {icon.size}, not 32x32")
    icon.save(ICON_PATH)
    model, skin = build_model()
    MODEL_PATH.write_text(json.dumps(model, separators=(", ", ": ")), encoding="utf-8", newline="")
    print(f"{ICON_PATH.name}: {colors(icon)} colors; {MODEL_PATH.name}: {len(model['elements'])} cubes, "
          f"skin {colors(skin)} colors")


if __name__ == "__main__":
    main()
