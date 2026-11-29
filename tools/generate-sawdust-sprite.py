"""Placeholder 32x32 sprite for sawdust, the sawmill's byproduct (plans/TODO.md P-21).

Writes OpenGLTest/assets/textures/items/sawdust.png: a low heap of pale wood dust in a four-step ramp, no blends. Logged in
USER_TODO.md; once hand-drawn art replaces it, delete this script so a re-run cannot put the placeholder back.
"""
import os
import random

from PIL import Image

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures", "items")

# Darkest to lightest pale wood
RAMP = [(122, 88, 52), (170, 126, 78), (210, 168, 112), (236, 206, 152)]


def heap():
    im = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    px = im.load()
    rng = random.Random(21)
    for y in range(12, 27):
        # A mound: wide at the foot, a rounded top
        half = int(13 * ((y - 11) / 15.0) ** 0.5)
        for x in range(16 - half, 16 + half):
            light = (x - 16) / max(half, 1) - (y - 12) / 15.0
            shade = 3 if light < -0.6 else 2 if light < 0.0 else 1 if light < 0.6 else 0
            # A speck here and there one step darker, so it reads as grains
            if rng.random() < 0.12 and shade > 0:
                shade -= 1
            px[x, y] = RAMP[shade] + (255,)
    return im


if __name__ == "__main__":
    heap().save(os.path.join(OUT, "sawdust.png"))
    print("wrote sawdust.png (4 colors)")
