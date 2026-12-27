"""Draws the long grass tile a grass block's skirt wears (`grass_side_long_textureless.png`, GrassSkirt).

The skirt hangs off the block's top edge in front of the ordinary side overlay, so its tile is that overlay
(the bottom middle tile of the 3x3 sheet `grass_top_textureless.png`) grown longer: its top rows, a stretch of its own turf rows, then its fringe, the last
two shifted sideways so the long blades never line up with the short ones behind them. It covers the first 18 of 32
rows, a little over half the tile (SurfaceShadingConfig.GrassSkirtLength). The sky grass's twin is a palette swap of
this one (tools/generate-sky-soil-art.py, run it after this).

Run: python -I tools/generate-grass-skirt-texture.py
"""
from pathlib import Path

from PIL import Image

BLOCKS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "blocks"
# (first source row, rows, sideways shift), top to bottom
STRETCHES = [(0, 5, 0), (0, 6, 11), (5, 7, 19)]


def main():
    sheet = Image.open(BLOCKS / "grass_top_textureless.png").convert("RGBA")
    size = sheet.width // 3
    source = sheet.crop((size, 2 * size, 2 * size, 3 * size))
    tile = Image.new("RGBA", source.size, (0, 0, 0, 0))
    row = 0
    for first, rows, shift in STRETCHES:
        for y in range(first, first + rows):
            for x in range(size):
                tile.putpixel((x, row), source.getpixel(((x + shift) % size, y)))
            row += 1
    tile.save(BLOCKS / "grass_side_long_textureless.png")
    print("wrote grass_side_long_textureless,", row, "rows")


if __name__ == "__main__":
    main()
