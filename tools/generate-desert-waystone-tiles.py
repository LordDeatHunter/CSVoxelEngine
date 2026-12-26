"""Generates the Desert Waystone's placeholder tiles (the waystone of the desert's surface shrine) from the committed
Mossy Waystone art.

Writes OpenGLTest/assets/textures/blocks/waystone_desert_stone.png, waystone_desert_runes.png and
waystone_desert_runes_upper.png: the shared waystone model's three tiles with the surface waystone's stone swapped, shade
for shade, onto a terracotta ramp (so it reads against the pale sandstone of its shrine and apart from the pyramid's ochre
one), a deep lagoon blue for the crystal chamber, turquoise for the glow, and a sign of its own on the rune face: the sun
over the dunes. Only the fixed palette below; no blends, no white pixels. The emissive masks come from
tools/generate-emissive-masks.py. Run from the repo root:
  python tools/generate-desert-waystone-tiles.py
"""
from pathlib import Path

from PIL import Image

BLOCKS = Path("OpenGLTest/assets/textures/blocks")

# Terracotta, darkest to lightest
CLAY = [(92, 46, 36, 255), (128, 66, 46, 255), (160, 88, 58, 255), (188, 112, 74, 255), (212, 144, 100, 255)]
# The upper half's crystal chamber
LAGOON = [(24, 58, 78, 255), (36, 104, 122, 255)]
# The runes' glow, dim and bright
TURQUOISE = [(58, 188, 194, 255), (148, 234, 224, 255)]

# Each source tile's colors (from the surface waystone's art) to the desert's; the rune face's glyph is wiped to its plate
SWAPS = {
    "stone": {
        (71, 77, 64, 255): CLAY[0],
        (93, 101, 82, 255): CLAY[1],
        (116, 124, 97, 255): CLAY[2],
        (144, 148, 117, 255): CLAY[3],
        (170, 168, 138, 255): CLAY[4],
    },
    "runes": {
        (51, 57, 49, 255): CLAY[0],
        (71, 77, 64, 255): CLAY[1],
        (86, 198, 165, 255): CLAY[1],
        (145, 239, 205, 255): CLAY[1],
    },
    "runes_upper": {
        (34, 76, 73, 255): LAGOON[0],
        (49, 132, 120, 255): LAGOON[1],
        (86, 198, 165, 255): TURQUOISE[0],
        (145, 239, 205, 255): TURQUOISE[1],
    },
}

# The sun over the dunes, at GLYPH_AT on the rune face: o the dim glow, O the bright one
GLYPH_AT = (11, 5)
GLYPH = [
    "....oo....",
    ".o......o.",
    "...oOOo...",
    "..oOOOOo..",
    "o.OOOOOO.o",
    "..oOOOOo..",
    "...oOOo...",
    ".o......o.",
    "..........",
    "..........",
    "...oO.....",
    "..oooO.oO.",
    ".oo..oooOo",
    "oo......oo",
]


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
        if part == "runes":
            for y, row in enumerate(GLYPH):
                for x, mark in enumerate(row):
                    if mark != ".":
                        out.putpixel((GLYPH_AT[0] + x, GLYPH_AT[1] + y), TURQUOISE[mark == "O"])
        out.save(BLOCKS / f"waystone_desert_{part}.png")
        print(f"wrote waystone_desert_{part}.png")


if __name__ == "__main__":
    main()
