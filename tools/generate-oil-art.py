"""Placeholder art for the desert oil pools and the first plastic (USER_TODO.md, "Oil and plastic").

Writes one 32x32 tile with a small fixed palette and a separated ramp:
  blocks/oil_still.png  - the oil fluid's tile: slow near-black swirls with a brown edge shade

blocks/tar_sand.png and items/plastic_bar.png were redrawn and are no longer written here.

Run from the repo root: python tools/generate-oil-art.py
"""
import math
from PIL import Image

BLOCKS = "OpenGLTest/assets/textures/blocks/"


def tileable_noise(x, y, waves):
    """A sum of sines whose periods divide 32, so the tile wraps."""
    v = 0.0
    for (fx, fy, phase, amp) in waves:
        v += amp * math.sin(2 * math.pi * (fx * x + fy * y) / 32 + phase)
    return v


def oil_still():
    # Darkest to lightest: deep body, body, brown edge, a muted violet sheen band (never white). The steps are
    # close and the swirls small, so under a torch the tile reads as one dark body rather than a blob per block
    ramp = [(16, 11, 8), (21, 15, 10), (27, 19, 13), (33, 25, 27)]
    waves = [(2, 1, 0.3, 1.0), (1, 3, 1.7, 0.9), (3, -2, 2.9, 0.6), (4, 1, 0.8, 0.35)]
    img = Image.new("RGBA", (32, 32))
    for y in range(32):
        for x in range(32):
            v = tileable_noise(x, y, waves)
            # Mostly body; the brown edge and the sheen are thin bands on the swirl's crests
            if v > 2.0:
                i = 3
            elif v > 1.1:
                i = 2
            elif v > -1.2:
                i = 1
            else:
                i = 0
            img.putpixel((x, y), ramp[i] + (246,))
    img.save(BLOCKS + "oil_still.png")


if __name__ == "__main__":
    oil_still()
