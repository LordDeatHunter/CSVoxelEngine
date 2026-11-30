"""Placeholder sprite for the worm item: a curled earthworm, 32x32, four pinks and an outline.

Writes OpenGLTest/assets/textures/items/worm.png. Run from the repository root: python tools/generate-worm-sprite.py
"""
import math
import os

from PIL import Image

OUT = os.path.join('OpenGLTest', 'assets', 'textures', 'items', 'worm.png')
OUTLINE = (74, 34, 40, 255)
DARK = (150, 74, 80, 255)
MID = (198, 110, 112, 255)
LIGHT = (232, 156, 150, 255)
BAND = (224, 132, 120, 255)


def spine():
    """The worm's center line: an S through the tile, as points with a running length."""
    points = []
    for i in range(200):
        t = i / 199
        x = 5 + 22 * t
        y = 16 + 8 * math.sin(t * math.tau * 1.1 + 0.6)
        points.append((x, y, t))
    return points


def main():
    image = Image.new('RGBA', (32, 32), (0, 0, 0, 0))
    pixels = image.load()
    line = spine()
    for py in range(32):
        for px in range(32):
            best = min(line, key=lambda p: (p[0] - px) ** 2 + (p[1] - py) ** 2)
            distance = math.hypot(best[0] - px, best[1] - py)
            taper = 2.6 if 0.06 < best[2] < 0.94 else 1.8
            if distance > taper + 1:
                continue
            if distance > taper:
                pixels[px, py] = OUTLINE
            elif 0.28 < best[2] < 0.4:
                pixels[px, py] = BAND
            elif py < best[1] - 0.8:
                pixels[px, py] = LIGHT
            elif py > best[1] + 0.8:
                pixels[px, py] = DARK
            else:
                pixels[px, py] = MID if int(best[2] * 40) % 3 else DARK
    image.save(OUT)
    print(OUT, 'colors:', len([c for c in image.getcolors(4096) if c[1][3] > 0]))


if __name__ == '__main__':
    main()
