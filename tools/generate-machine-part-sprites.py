"""Placeholder 32x32 sprites for the machine parts below steel (plans/TODO.md P-19, P-21): the sawn wooden gear that
turns the hand crank, the water wheel and the gearbox, the cast bronze gear that runs the first machines, and the
forged steel saw blade (hot and quenched) that makes the sawmill a steel-tier machine.

Writes OpenGLTest/assets/textures/items/{wooden_gear,bronze_gear,steel_saw_blade,hot_steel_saw_blade}.png with the ramps
of the plank, the bronze ring and the steel parts (five colors each, no blends). Logged in USER_TODO.md; once hand-drawn
art replaces them, delete this script so a re-run cannot put the placeholders back.
"""
import math
import os
import sys

from PIL import Image

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures", "items")

# Darkest to lightest, from plank.png, bronze_ring.png, steel_gear.png and hot_steel_gear.png
WOOD = [(88, 62, 39), (123, 91, 57), (139, 104, 64), (158, 121, 76), (184, 145, 94)]
BRONZE = [(46, 25, 9), (104, 60, 22), (147, 92, 37), (190, 124, 52), (238, 182, 98)]
STEEL = [(40, 46, 56), (68, 78, 92), (104, 116, 132), (146, 158, 174), (196, 206, 220)]
HOT = [(120, 20, 10), (190, 50, 15), (235, 110, 30), (250, 175, 60), (255, 235, 150)]


def shade_of(dx, dy, rim):
    """Lit from the upper left: the rim dark, the body lighter toward the light."""
    if rim:
        return 0 if dx + dy > 0 else 1
    if dx + dy < -6:
        return 4
    return 3 if dx + dy < 0 else 2


def gear(ramp, teeth, tooth_cut, outer_tooth, outer_rim, hole, windows):
    im = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    px = im.load()
    cx = cy = 15.5
    for y in range(32):
        for x in range(32):
            dx, dy = x - cx, y - cy
            r = math.hypot(dx, dy)
            a = math.atan2(dy, dx)
            outer = outer_tooth if math.cos(a * teeth) > tooth_cut else outer_rim
            if r > outer or r < hole:
                continue
            if windows and 5.5 < r < 8.0 and int((a + math.pi) / (math.pi / 3)) % 2 == 0:
                continue
            px[x, y] = ramp[shade_of(dx, dy, r > outer - 1.2 or r < hole + 1.0)] + (255,)
    return im


def wooden_gear(ramp):
    # Fewer, blunter teeth and no spoke windows: a cog sawn out of planks
    return gear(ramp, teeth=6, tooth_cut=0.2, outer_tooth=13.5, outer_rim=10.0, hole=2.5, windows=False)


def bronze_gear(ramp):
    return gear(ramp, teeth=10, tooth_cut=0.4, outer_tooth=13.5, outer_rim=11.0, hole=3.0, windows=True)


def saw_blade(ramp):
    im = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    px = im.load()
    cx = cy = 15.5
    teeth = 16
    for y in range(32):
        for x in range(32):
            dx, dy = x - cx, y - cy
            r = math.hypot(dx, dy)
            a = math.atan2(dy, dx)
            # Raked teeth: each one rises along the turn and drops back sheer
            phase = ((a + math.pi) / math.tau * teeth) % 1.0
            outer = 11.5 + phase * 3.0
            if r > outer or r < 2.5:
                continue
            rim = r > outer - 1.2 or r < 3.5
            ring = 5.0 < r < 6.0
            shade = shade_of(dx, dy, rim)
            if ring and not rim:
                shade = 1
            px[x, y] = ramp[shade] + (255,)
    return im


def main():
    for name, make, ramp in [("wooden_gear", wooden_gear, WOOD), ("bronze_gear", bronze_gear, BRONZE),
                             ("steel_saw_blade", saw_blade, STEEL), ("hot_steel_saw_blade", saw_blade, HOT)]:
        im = make(ramp)
        colors = {c for c in im.getdata() if c[3] > 0}
        im.save(os.path.join(OUT, name + ".png"))
        print(f"{name}.png: {len(colors)} colors")


if __name__ == "__main__":
    sys.exit(main())
