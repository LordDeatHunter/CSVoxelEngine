"""Recolor the ice block tile for the translucent pass (placeholder art, see USER_TODO.md).

Keeps the tile's existing 32x32 pattern and swaps its four opaque shades for a deeper blue ramp
with partial alpha: the clear body lets the scene behind show through dimly, the frost streaks
are paler and more opaque. Already-recolored texels are left alone, so a rerun changes nothing.
Usage: python -I tools/generate-ice-translucent-tile.py <repo root>
"""
import sys
from pathlib import Path

from PIL import Image

# old opaque shade -> (r, g, b, a); darkest first
RAMP = {
    (178, 214, 235, 255): (112, 170, 216, 96),
    (191, 227, 245, 255): (134, 190, 230, 108),
    (204, 240, 255, 255): (168, 214, 242, 132),
    (219, 248, 255, 255): (212, 238, 252, 176),
}


def main(root: Path) -> None:
    path = root / "OpenGLTest/assets/textures/blocks/ice.png"
    image = Image.open(path).convert("RGBA")
    for y in range(image.height):
        for x in range(image.width):
            texel = image.getpixel((x, y))
            if texel in RAMP:
                image.putpixel((x, y), RAMP[texel])
    image.save(path)


if __name__ == "__main__":
    main(Path(sys.argv[1]))
