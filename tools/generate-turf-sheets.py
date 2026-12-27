"""Makes the 3x3 edge sheets and the hanging blades of the turfs that are not biome-tinted.

For the garden turf, the petrified turf and the frosted turf it writes, in textures/blocks:
  <turf>_top.png        96x96 (TopSpread): the 32x32 top itself, untouched, in the middle; around it the grass sheet's blades
                        (grass_top_textureless.png), its four grays swapped for four of the turf's own colors
  <turf>_side_long.png  32x32 (GrassSkirt): grass_side_long_textureless.png in the same colors

It takes a top that is 32x32 or already a sheet, so it can run again. The tops come from tools/generate-garden-blocks-art.py
and tools/generate-garden-falls-art.py, which write them 32x32: run this after either.

Run: python -I tools/generate-turf-sheets.py
"""
from pathlib import Path

from PIL import Image

BLOCKS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "blocks"
SIZE = 32
GRAYS = [0x57, 0x60, 0x6C, 0x7A]
BLADE_GRAYS = [0x4E, 0x60, 0x6C, 0x7A]
# Dark to light, all of them colors the turf's own top or side has
RAMPS = {
    "garden_turf": ["3a723b", "458041", "508d48", "5c9b51"],
    "petrified_turf": ["2a3d54", "2a3d54", "4d6886", "7a99b9"],
    "frost_grass": ["608ea4", "84aec6", "9ec4d8", "c0deee"],
}


def load(name):
    return Image.open(BLOCKS / f"{name}.png").convert("RGBA")


def swap(image, ramp):
    """Each gray step in the ramp's color, clear texels left clear."""
    colors = [tuple(bytes.fromhex(c)) + (255,) for c in ramp]
    out = Image.new("RGBA", image.size, (0, 0, 0, 0))
    for y in range(image.height):
        for x in range(image.width):
            r, _, _, a = image.getpixel((x, y))
            if a:
                step = min(range(len(GRAYS)), key=lambda i: min(abs(GRAYS[i] - r), abs(BLADE_GRAYS[i] - r)))
                out.putpixel((x, y), colors[step])
    return out


def main():
    grass, blades = load("grass_top_textureless"), load("grass_side_long_textureless")
    middle = (SIZE, SIZE, 2 * SIZE, 2 * SIZE)
    for turf, ramp in RAMPS.items():
        top = load(f"{turf}_top")
        if top.width != SIZE:
            top = top.crop(middle)
        sheet = swap(grass, ramp)
        sheet.paste(top, middle)
        sheet.save(BLOCKS / f"{turf}_top.png")
        swap(blades, ramp).save(BLOCKS / f"{turf}_side_long.png")
        print("wrote", f"{turf}_top,", f"{turf}_side_long")


if __name__ == "__main__":
    main()
