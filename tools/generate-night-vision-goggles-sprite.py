"""Deterministic generator of the Night Vision Visor's sprite (item night_vision_goggles) and of the mask its eyes glow through.

A slim band of black glass in a thin frame, bent round a face that is not there, two green slits lit inside the glass: what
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

# 0-6 the frame and the glass from the outline to the lit edge; a-f the eyes from their faint edge to the core
SWATCHES = art.keyed("0123456", "15151b 1e1f27 292b35 373a46 4b4f5d 666b79 868b97")
SWATCHES.update(art.keyed("abcdef", "173a2b 215c39 318149 4bab5f 7ccf80 bdeeb0"))

# The left half; the right one mirrors it, but for the light, which comes from the upper left. The ends sweep back to the temples
HALF = (
    "000.............",
    "04500...........",
    "034540000.......",
    "0233455550000000",
    ".022233444555555",
    ".012122222333333",
    "..01211111111111",
    "..0121abccccb111",
    "...012bdeffedb11",
    "....011abccccb11",
    ".....01221111111",
    "......0033333333",
    "........00000000",
)
TOP = 9
# One dim reflection slanting over the glass, and the glint of the frame
SHEEN = ((17, 6), (16, 7), (16, 8), (15, 9), (15, 10))
GLINTS = ((9, 4), (10, 4), (11, 4), (2, 1))
SHADED_FROM = 24


def visor():
    rows = [row + row[::-1] for row in HALF]
    rows = [row[:SHADED_FROM] + "".join(str(int(c) - 1) if c in "3456" else c for c in row[SHADED_FROM:]) for row in rows]
    image = art.paint(rows, SWATCHES, at=(0, TOP))
    for key, spots in (("2", SHEEN), ("6", GLINTS)):
        for x, y in spots:
            image.putpixel((x, y + TOP), SWATCHES[key])
    return image


def glow(image):
    """White where an eye is lit, gray toward its edge."""
    levels = {SWATCHES[key]: level for key, level in zip("abcdef", (40, 95, 150, 205, 240, 255))}
    mask = Image.new("RGBA", image.size, (0, 0, 0, 255))
    for y in range(image.height):
        for x in range(image.width):
            level = levels.get(image.getpixel((x, y)), 0)
            mask.putpixel((x, y), (level, level, level, 255))
    return mask


if __name__ == "__main__":
    sprite = visor()
    sys.exit(art.run([(os.path.join(art.ITEMS, "night_vision_goggles.png"), sprite),
                      (os.path.join(art.TEXTURES, "items_emissive", "night_vision_goggles.png"), glow(sprite))], sys.argv))
