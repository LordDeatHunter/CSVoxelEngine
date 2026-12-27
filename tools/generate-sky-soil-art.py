"""Placeholder art for the sky islands' own ground (USER_TODO.md, "Sky ground tiles").

Every tile is a palette swap of a regular tile, texel for texel, one new color per old color:

  blocks/skysoil.png                      dirt.png in a dull gray taupe, its pebbles in skystone's cool gray
  blocks/skystone.png                     stone.png in a cool blue-green gray
  blocks/sky_grass_top_textureless.png    grass_top_textureless.png's 3x3 sheet, gray with a brighter top step
  blocks/sky_grass_side_long_textureless.png  grass_side_long_textureless.png (the hanging skirt), the same gray steps
  blocks/sky_grass_top.png                the gray top at the meadow end's sea green (icons, drops, held block)
  blocks/sky_grass_side.png               skysoil under the fringe at the same green

The gray tiles average sRGB 98 (SurfaceShadingConfig.BiomeTintTextureGray, BiomeTintTextureTests) and the
colored ones are what the chunk shader makes of them at the meadow end (SurfaceShadingConfig.SkyGrassColorMeadow),
so an icon matches the grass it was mined from on a green island.

Run from the repo root: python tools/generate-sky-soil-art.py
"""

import sys
from pathlib import Path

from PIL import Image

BLOCKS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "blocks"

# dirt.png: five browns, then the four grays of its pebbles
SKYSOIL = {
    0x513C26: 0x4C4944, 0x5B462C: 0x56534D, 0x644D31: 0x5F5C56, 0x705838: 0x6A675F, 0x7A613E: 0x747169,
    0x444444: 0x3F4A4A, 0x545454: 0x4C5959, 0x636363: 0x596868, 0x6F6F6F: 0x657676,
}

# stone.png: five grays, darkest first
SKYSTONE = {
    0x565656: 0x4B5D5C, 0x656565: 0x586B6B, 0x797979: 0x687C7C, 0x909090: 0x7A8F8F, 0x9C9C9C: 0x86999A,
}

# grass_top_textureless.png / grass_side_long_textureless.png: four grays each; the top step lifted so the frost end glints
SKY_GRASS_TOP = {0x575757: 0x535353, 0x606060: 0x5E5E5E, 0x6C6C6C: 0x6C6C6C, 0x7A7A7A: 0x848484}
SKY_GRASS_SIDE = {0x4E4E4E: 0x4C4C4C, 0x606060: 0x5E5E5E, 0x6C6C6C: 0x6C6C6C, 0x7A7A7A: 0x848484}

# SurfaceShadingConfig.SkyGrassColorMeadow and BiomeTintTextureGray: keep in step with the C# constants
MEADOW = (70, 118, 88)
TINT_GRAY = 98


def to_linear(c):
    c /= 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def to_srgb(c):
    c = min(max(c, 0.0), 1.0)
    s = c * 12.92 if c <= 0.0031308 else 1.055 * c ** (1 / 2.4) - 0.055
    return int(round(s * 255))


def tinted(rgb, target):
    """A gray texel as the world shader draws it under a flat, fully lit tint landing the mean gray on target."""
    gray = to_linear(TINT_GRAY)
    return tuple(to_srgb(to_linear(c) * min(to_linear(t) / gray, 4.0)) for c, t in zip(rgb, target))


def load(name):
    return Image.open(BLOCKS / f"{name}.png").convert("RGBA")


def swap(image, mapping, source):
    out = image.copy()
    pixels = out.load()
    for y in range(out.height):
        for x in range(out.width):
            r, g, b, a = pixels[x, y]
            if a == 0:
                continue
            key = (r << 16) | (g << 8) | b
            if key not in mapping:
                sys.exit(f"{source}.png holds #{key:06x}, which the palette does not map: was the tile redrawn?")
            new = mapping[key]
            pixels[x, y] = ((new >> 16) & 255, (new >> 8) & 255, new & 255, a)
    return out


def recolor(image, fn):
    out = image.copy()
    pixels = out.load()
    for y in range(out.height):
        for x in range(out.width):
            r, g, b, a = pixels[x, y]
            if a:
                pixels[x, y] = fn((r, g, b)) + (a,)
    return out


def main():
    skysoil = swap(load("dirt"), SKYSOIL, "dirt")
    skystone = swap(load("stone"), SKYSTONE, "stone")
    top_gray = swap(load("grass_top_textureless"), SKY_GRASS_TOP, "grass_top_textureless")
    long_gray = swap(load("grass_side_long_textureless"), SKY_GRASS_SIDE, "grass_side_long_textureless")

    # The sheet's middle tile is the top, the one below it the fringe the block's sides wear
    size = top_gray.width // 3
    top = recolor(top_gray.crop((size, size, 2 * size, 2 * size)), lambda rgb: tinted(rgb, MEADOW))
    side_gray = top_gray.crop((size, 2 * size, 2 * size, 3 * size))
    side = skysoil.copy()
    side.alpha_composite(recolor(side_gray, lambda rgb: tinted(rgb, MEADOW)))

    for name, image in [("skysoil", skysoil), ("skystone", skystone), ("sky_grass_top_textureless", top_gray),
                        ("sky_grass_side_long_textureless", long_gray),
                        ("sky_grass_top", top), ("sky_grass_side", side)]:
        image.save(BLOCKS / f"{name}.png")
        print("wrote", name)


if __name__ == "__main__":
    main()
