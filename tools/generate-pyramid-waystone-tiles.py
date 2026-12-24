"""Generates the Sandstone Waystone's placeholder tiles (the desert pyramid's waystone) from the committed Mossy Waystone art.

Writes OpenGLTest/assets/textures/blocks/waystone_pyramid_stone.png, waystone_pyramid_runes.png and
waystone_pyramid_runes_upper.png: the shared waystone model's three tiles with every color of the surface waystone's tiles
swapped, shade for shade, onto an ochre sandstone ramp a step darker than the pyramid's cream bricks (so the stone reads
against the wall behind it), lapis for the upper half's crystal chamber, and gold for the glowing runes. Only the fixed
palette below; no blends, no single white pixels. The emissive masks come from tools/generate-emissive-masks.py. Run from
the repo root:
  python tools/generate-pyramid-waystone-tiles.py
"""
from pathlib import Path

from PIL import Image

BLOCKS = Path("OpenGLTest/assets/textures/blocks")

# Ochre sandstone, darkest to lightest
SAND = [(104, 78, 48, 255), (128, 98, 60, 255), (156, 122, 76, 255), (184, 150, 98, 255), (210, 180, 124, 255)]
# The upper half's crystal chamber, in the carved bricks' lapis
LAPIS = [(36, 54, 96, 255), (63, 95, 150, 255)]
# The runes' glow, dim and bright
GOLD = [(222, 158, 50, 255), (255, 214, 110, 255)]

# Each source tile's colors (from the surface waystone's art) to the pyramid's
SWAPS = {
    "stone": {
        (71, 77, 64, 255): SAND[0],
        (93, 101, 82, 255): SAND[1],
        (116, 124, 97, 255): SAND[2],
        (144, 148, 117, 255): SAND[3],
        (170, 168, 138, 255): SAND[4],
    },
    "runes": {
        (51, 57, 49, 255): SAND[0],
        (71, 77, 64, 255): SAND[1],
        (86, 198, 165, 255): GOLD[0],
        (145, 239, 205, 255): GOLD[1],
    },
    "runes_upper": {
        (34, 76, 73, 255): LAPIS[0],
        (49, 132, 120, 255): LAPIS[1],
        (86, 198, 165, 255): GOLD[0],
        (145, 239, 205, 255): GOLD[1],
    },
}


def main():
    for part, swap in SWAPS.items():
        source = Image.open(BLOCKS / f"waystone_surface_{part}.png").convert("RGBA")
        out = Image.new("RGBA", source.size)
        for y in range(source.height):
            for x in range(source.width):
                color = source.getpixel((x, y))
                if color not in swap:
                    raise SystemExit(f"waystone_surface_{part}.png has an unmapped color {color} at {x},{y}")
                out.putpixel((x, y), swap[color])
        out.save(BLOCKS / f"waystone_pyramid_{part}.png")
        print(f"wrote waystone_pyramid_{part}.png")


if __name__ == "__main__":
    main()
