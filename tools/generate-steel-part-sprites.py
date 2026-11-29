"""Placeholder 32x32 sprites for the steel gear and spring (plans/TODO.md P-43, the Arc B material) and their hot forms.

Writes OpenGLTest/assets/textures/items/{steel_gear,hot_steel_gear,steel_spring,hot_steel_spring}.png with the steel and
hot-steel ramps the other steel parts use (five colors each, no blends). Logged in USER_TODO.md; once hand-drawn art
replaces them, delete this script so a re-run cannot put the placeholders back.
"""
import math
import os
import sys

from PIL import Image

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures", "items")

# Darkest to lightest, as in steel_axe_head.png and hot_steel_axe_head.png
STEEL = [(40, 46, 56), (68, 78, 92), (104, 116, 132), (146, 158, 174), (196, 206, 220)]
HOT = [(120, 20, 10), (190, 50, 15), (235, 110, 30), (250, 175, 60), (255, 235, 150)]


def gear(ramp):
    im = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    px = im.load()
    cx = cy = 15.5
    for y in range(32):
        for x in range(32):
            dx, dy = x - cx, y - cy
            r = math.hypot(dx, dy)
            a = math.atan2(dy, dx)
            # Eight teeth round a rim, a hub with an axle hole
            tooth = (math.cos(a * 8) > 0.35)
            outer = 13.5 if tooth else 10.5
            if r > outer or r < 3.0:
                continue
            if 5.5 < r < 8.0 and int((a + math.pi) / (math.pi / 3)) % 2 == 0:
                continue  # spoke windows
            shade = 2
            if r > outer - 1.2 or r < 4.0:
                shade = 0 if dx + dy > 0 else 1
            elif dx + dy < -6:
                shade = 4
            elif dx + dy < 0:
                shade = 3
            px[x, y] = ramp[shade] + (255,)
    return im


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
    for name, make, ramp in [("steel_gear", gear, STEEL), ("hot_steel_gear", gear, HOT),
                             ("steel_spring", spring, STEEL), ("hot_steel_spring", spring, HOT)]:
        im = make(ramp)
        colors = {c for c in im.getdata() if c[3] > 0}
        im.save(os.path.join(OUT, name + ".png"))
        print(f"{name}.png: {len(colors)} colors")


if __name__ == "__main__":
    sys.exit(main())
