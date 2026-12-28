"""Deterministic generator of the Night Vision Goggles' sprite and of the mask its eyes glow through.

A closed near-black visor seen from the front, two green eyes standing out of it, and its strap: what
tools/generate-player-eyewear.py ("night_vision") puts on the head.

Run from the repo root:
    python -I tools/generate-night-vision-goggles-sprite.py           (writes the files)
    python -I tools/generate-night-vision-goggles-sprite.py --check   (exit 1 if a file differs)
"""
import os
import sys

from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

# 0-6 the frame from its outline to the lit edge; a-g the eyes from their rim's shade to the glint
SWATCHES = art.keyed("0123456", "17171d 212229 2c2d36 393b45 4a4d58 60646f 7c818b")
SWATCHES.update(art.keyed("abcdefg", "17402c 22603a 32824a 48a65c 6cc673 9ce094 d2f5c0"))

# The left half; the right one mirrors it
HALF = (
    "......0000000000",
    "....005556666666",
    "...0455555555555",
    "..03444444444444",
    "..02222222222222",
    ".003444444444333",
    "0133256666554232",
    "013354aaaaaa3232",
    "01325abcddcba332",
    "01324acdeedca232",
    "01324adefeedb231",
    "01223adefedca131",
    "00123abcddcba121",
    ".01123aabbaa1121",
    ".001122111111110",
    "..001122211100..",
    "...0000000000...",
)
TOP = 7
# Glints on the upper left of both eyes, and the right end of the frame, turned from the light
GLINTS = ((7, 15), (6, 16), (21, 15), (20, 16))
SHADED_FROM = 27


def goggles():
    rows = [row + row[::-1] for row in HALF]
    rows = [row[:SHADED_FROM] + "".join(str(int(c) - 1) if c in "23456" else c for c in row[SHADED_FROM:]) for row in rows]
    image = art.paint(rows, SWATCHES, at=(0, TOP))
    for at in GLINTS:
        image.putpixel(at, SWATCHES["g"])
    return image


def glow(image):
    """White where an eye is lit, gray toward its rim."""
    levels = {SWATCHES[key]: level for key, level in zip("bcdefg", (70, 130, 190, 235, 255, 255))}
    mask = Image.new("RGBA", image.size, (0, 0, 0, 255))
    for y in range(image.height):
        for x in range(image.width):
            level = levels.get(image.getpixel((x, y)), 0)
            mask.putpixel((x, y), (level, level, level, 255))
    return mask


if __name__ == "__main__":
    sprite = goggles()
    sys.exit(art.run([(os.path.join(art.ITEMS, "night_vision_goggles.png"), sprite),
                      (os.path.join(art.TEXTURES, "items_emissive", "night_vision_goggles.png"), glow(sprite))], sys.argv))
