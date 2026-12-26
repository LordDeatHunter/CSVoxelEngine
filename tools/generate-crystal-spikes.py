"""The faces of the crystals that grow out of a crystal block (FaceCluster, ClusterShape.Spikes): one tile and glow mask per gem.

Writes, for every gem in GEMS, under OpenGLTest/assets/textures:
  blocks/<gem>_crystal_spikes.png           32x32, opaque, seven shades
  blocks_emissive/<gem>_crystal_spikes.png  its glow, for the gems whose block has a mask (ember glows all over)

The tile holds four strips of 8 texels, one per facing of a facet: turned to the light, half lit, half dark, in shadow.
Row 0 is the point of a spike and the rows run down to its root, one texel per texel of the world, so a facet shows the
middle texels of its strip from the top as far down as it is long. Each strip steps down its own four shades of the gem's ramp
with slanted breaks, like the cleavage planes of the block's own crystals, and has a brighter ridge on its left.

The palettes are the block tiles' own (generate-gem-crystals.py, and the ember tile). A new gem is a palette here and a
"crystals" line in its block JSON. Needs Pillow; run from anywhere: python tools/generate-crystal-spikes.py
"""
from pathlib import Path

from PIL import Image

TEXTURES = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures"
SIZE = 32
STRIP = 8

# Seven shades each, darkest first
GEMS = {
    "sapphire": "0a1440 14246e 1c3aa0 2a5cd6 4c8cf2 8cc2ff d8f0ff",
    "amethyst": "1e0c3c 38186a 56289a 7a40c8 a066e4 c89af8 f0dcff",
    "jade": "062a20 0e4634 18684a 2a8e62 54b484 92d8a8 dcf6dc",
    "ember": "5c140f 7d1d15 9a3717 be5627 e37637 f1b478 f8d6af",
}
# How much of its color each shade gives off in the dark, the block masks' own steps
MASK = [0x00, 0x0A, 0x14, 0x26, 0x3C, 0x70, 0xD0]
MASKED = ("sapphire", "amethyst", "jade")

# Per strip: the shades from the point down, and the row each of the later ones starts at in the strip's middle
STRIPS = [
    ([6, 5, 4, 3], [2, 6, 16]),
    ([5, 4, 3, 2], [2, 7, 15]),
    ([4, 3, 2, 1], [2, 8, 17]),
    ([3, 2, 1, 0], [2, 7, 19]),
]
# How far a break climbs per texel across the strip, one per break, so no two planes run parallel
SLANT = [0.5, -0.6, 0.45]
# A sliver of a neighboring plane on each strip: (strip, column, first row, rows, shade step)
SLIVERS = [(0, 4, 9, 4, 1), (0, 5, 10, 4, -1), (1, 3, 11, 4, 1), (1, 5, 8, 4, -1),
           (2, 4, 13, 5, 1), (2, 3, 5, 3, -1), (3, 4, 14, 6, 1), (3, 5, 6, 4, -1)]


def shade_index(x, y):
    strip, column = divmod(x, STRIP)
    shades, breaks = STRIPS[strip]
    step = sum(y >= row + (column - 3.5) * slant for row, slant in zip(breaks, SLANT))
    shade = shades[step]
    # The ridge a facet shares with its brighter neighbor catches the light
    if column == 2 and 1 < y < 26:
        shade += 1
    for sliver_strip, sliver_column, first, rows, change in SLIVERS:
        if strip == sliver_strip and column == sliver_column and first <= y < first + rows:
            shade += change
    return min(max(shade, 0), 6)


def main():
    index = [[shade_index(x, y) for x in range(SIZE)] for y in range(SIZE)]
    for gem, ramp in GEMS.items():
        colors = [tuple(bytes.fromhex(color)) + (255,) for color in ramp.split()]
        tile = Image.new("RGBA", (SIZE, SIZE))
        tile.putdata([colors[shade] for row in index for shade in row])
        tile.save(TEXTURES / "blocks" / f"{gem}_crystal_spikes.png")
        if gem in MASKED:
            mask = Image.new("RGBA", (SIZE, SIZE))
            mask.putdata([(MASK[shade],) * 3 + (255,) for row in index for shade in row])
            mask.save(TEXTURES / "blocks_emissive" / f"{gem}_crystal_spikes.png")


if __name__ == "__main__":
    main()
