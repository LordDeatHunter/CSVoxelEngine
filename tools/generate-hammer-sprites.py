"""Placeholder 32x32 hammer sprites for the metal tiers above bronze (iron, steel, vulcanite, magmasteel).

Writes OpenGLTest/assets/textures/items/{iron,steel,magmasteel}_hammer.png, {iron,steel,vulcanite,magmasteel}_hammer_head.png
and hot_steel_hammer_head.png (the vulcanite hammer is a drawing of its own) as palette swaps of the bronze hammer: each of the head's seven bronze shades is repainted by
luminance rank with the matching seven-shade ramp (no blends), the haft kept. Logged in USER_TODO.md; once hand-drawn art
replaces them, delete the entry here so a re-run cannot put the placeholders back. `--check` compares instead of writing.
"""
import os
import sys

from PIL import Image

ITEMS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures", "items")

# Darkest to lightest, the same ramps the pickaxe heads of each metal use
BRONZE = [(46, 23, 15), (59, 32, 15), (95, 60, 21), (127, 84, 30), (179, 123, 47), (207, 156, 73), (240, 196, 104)]
RAMPS = {
    "iron": [(24, 28, 36), (40, 44, 52), (57, 62, 72), (85, 91, 103), (132, 140, 154), (169, 177, 189), (196, 204, 215)],
    "steel": [(28, 32, 40), (40, 46, 56), (68, 78, 92), (104, 116, 132), (146, 158, 174), (196, 206, 220), (222, 230, 240)],
    "vulcanite": [(21, 11, 15), (41, 15, 34), (80, 24, 56), (118, 36, 56), (160, 42, 63), (201, 65, 73), (237, 107, 94)],
    "magmasteel": [(24, 16, 20), (46, 26, 28), (78, 34, 30), (128, 46, 28), (196, 84, 36), (250, 160, 72), (255, 205, 120)],
    "hot_steel": [(60, 8, 5), (120, 20, 10), (190, 50, 15), (235, 110, 30), (250, 175, 60), (255, 235, 150), (255, 246, 205)],
}
# (output name, source sprite, ramp)
SPRITES = [(f"{m}_hammer", "bronze_hammer", m) for m in ("iron", "steel", "magmasteel")]
SPRITES += [(f"{m}_hammer_head", "bronze_hammer_head", m) for m in ("iron", "steel", "vulcanite", "magmasteel")]
SPRITES += [("hot_steel_hammer_head", "bronze_hammer_head", "hot_steel")]


def recolor(source, ramp):
    im = Image.open(os.path.join(ITEMS, source + ".png")).convert("RGBA")
    swap = {BRONZE[i] + (255,): RAMPS[ramp][i] + (255,) for i in range(len(BRONZE))}
    px = im.load()
    for y in range(im.height):
        for x in range(im.width):
            if px[x, y] in swap:
                px[x, y] = swap[px[x, y]]
    return im


def main():
    check = "--check" in sys.argv
    bad = 0
    for name, source, ramp in SPRITES:
        im = recolor(source, ramp)
        path = os.path.join(ITEMS, name + ".png")
        if check:
            same = os.path.exists(path) and list(Image.open(path).convert("RGBA").getdata()) == list(im.getdata())
            bad += 0 if same else 1
            print(("ok   " if same else "DIFF ") + name)
        else:
            im.save(path)
    sys.exit(1 if bad else 0)


main()
