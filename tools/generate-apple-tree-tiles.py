"""Placeholder tiles of the floating orchard's apple tree, built from the user's apple sprite (items/apple.png):
blocks/apple_leaves.png (the sky oak's leaf tile with whole apples set into it, like fruit among the leaves) and
blocks/hanging_apple.png (a cross tile: the apple at half size hanging from a stem at the top of the cell).

The hanging apple is taken at half size (every other texel of the 32x32 sprite, so no 2x2 mixels); the apples among the
leaves at 11 texels, sampled nearest, at fixed spots apart and clear of the tile's edges, so the faces tile without cut
fruit. Deterministic. Run from the repo
root: python tools/generate-apple-tree-tiles.py. Replace with hand-drawn art, then delete this script (USER_TODO.md).
"""
from PIL import Image

TEX = "OpenGLTest/assets/textures/"
apple = Image.open(TEX + "items/apple.png").convert("RGBA")
small = apple.resize((16, 16), Image.NEAREST)
# The apples among the leaves are smaller still: 11 texels across, sampled nearest so no color is blended
tiny = apple.resize((11, 11), Image.NEAREST)

# The apple leaves: the sky oak's leaf tile with three small apples set in apart, clear of the edges
leaves = Image.open(TEX + "blocks/sky_oak_leaves.png").convert("RGBA")
for x, y in ((3, 4), (18, 10), (8, 19)):
    leaves.alpha_composite(tiny, (x, y))
leaves.save(TEX + "blocks/apple_leaves.png")
print(f"apple_leaves.png: {len(set(leaves.get_flattened_data()))} colors")

# The hanging apple: half-size apple low in the cell's top half, a stem up to the cell's top edge
hanging = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
hanging.alpha_composite(small, (8, 6))
stem = (92, 60, 32, 255)
stem_dark = (60, 38, 20, 255)
for y in range(0, 7):
    hanging.putpixel((16, y), stem if y % 2 else stem_dark)
hanging.save(TEX + "blocks/hanging_apple.png")
print(f"hanging_apple.png: {len(set(hanging.get_flattened_data()))} colors")
