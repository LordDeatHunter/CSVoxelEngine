"""Placeholder 32x32 sprites for the steel spring (plans/TODO.md P-43, the Arc B material) and its hot form.

Writes OpenGLTest/assets/textures/items/{steel_spring,hot_steel_spring}.png with the steel and hot-steel ramps the other
steel parts use (five colors each, no blends). The steel gears are hand-drawn and no longer made here. Logged in
USER_TODO.md; once hand-drawn art replaces them, delete this script so a re-run cannot put the placeholders back.
"""
import math
import os
import sys

from PIL import Image

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures", "items")

# Darkest to lightest, as in steel_axe_head.png and hot_steel_axe_head.png
STEEL = [(40, 46, 56), (68, 78, 92), (104, 116, 132), (146, 158, 174), (196, 206, 220)]
HOT = [(120, 20, 10), (190, 50, 15), (235, 110, 30), (250, 175, 60), (255, 235, 150)]


def spring(ramp):
    im = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    px = im.load()
    # A coil seen from the side: nine loops down a slanted axis
    for t in range(0, 2000):
        u = t / 2000.0
        y = 4 + u * 24
        x = 16 + math.sin(u * math.tau * 4.5) * 7 + (u - 0.5) * 4
        front = math.cos(u * math.tau * 4.5) > 0
        for ox in (0, 1):
            for oy in (0, 1):
                xi, yi = int(x) + ox, int(y) + oy
                if 0 <= xi < 32 and 0 <= yi < 32:
                    shade = (3 if oy == 0 else 2) if front else (1 if oy == 0 else 0)
                    if front and ox == 0 and oy == 0:
                        shade = 4
                    current = px[xi, yi]
                    if current[3] == 0 or front:
                        px[xi, yi] = ramp[shade] + (255,)
    return im


def main():
    for name, ramp in [("steel_spring", STEEL), ("hot_steel_spring", HOT)]:
        im = spring(ramp)
        colors = {c for c in im.getdata() if c[3] > 0}
        im.save(os.path.join(OUT, name + ".png"))
        print(f"{name}.png: {len(colors)} colors")


if __name__ == "__main__":
    sys.exit(main())
