"""Placeholder sprites for the hare's, the goat's, the duck's and the camel's meat: the venison sprites with every color remapped.

  raw_hare.png, cooked_hare.png      a paler cut
  raw_goat.png, cooked_goat.png      a darker one
  raw_duck.png, cooked_duck.png      a rosier one
  raw_camel.png, cooked_camel.png    a deeper, browner one

Reads OpenGLTest/assets/textures/items/raw_venison.png and cooked_venison.png and writes the files beside
them. A palette swap only: each source color maps to exactly one new color, so the color count never grows.
Run from the repository root: python tools/generate-game-meat-sprites.py [name ...]
(with names, only those animals' sprites are written, so a hand-edited one is left alone).
"""
import os
import sys

from PIL import Image

ITEMS = os.path.join('OpenGLTest', 'assets', 'textures', 'items')

# Per-channel gains and a lift toward white, applied to every opaque color of the source
VARIANTS = {
    'hare': ((1.0, 0.95, 0.95), 0.22),
    'goat': ((0.82, 0.74, 0.78), 0.0),
    'duck': ((1.0, 0.8, 0.86), 0.1),
    'camel': ((0.9, 0.72, 0.6), 0.0),
}


def remap(color, gains, lift):
    r, g, b, a = color
    if a == 0:
        return color
    out = []
    for value, gain in zip((r, g, b), gains):
        value = value * gain
        out.append(int(round(value + (255 - value) * lift)))
    return (out[0], out[1], out[2], a)


def main():
    for state in ('raw', 'cooked'):
        source = Image.open(os.path.join(ITEMS, f'{state}_venison.png')).convert('RGBA')
        for name, (gains, lift) in VARIANTS.items():
            if len(sys.argv) > 1 and name not in sys.argv[1:]:
                continue
            image = source.copy()
            pixels = image.load()
            for y in range(image.height):
                for x in range(image.width):
                    pixels[x, y] = remap(pixels[x, y], gains, lift)
            path = os.path.join(ITEMS, f'{state}_{name}.png')
            image.save(path)
            print(path, 'colors:', len([c for c in image.getcolors(4096) if c[1][3] > 0]))


if __name__ == '__main__':
    main()
