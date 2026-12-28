"""Deterministic generator of the ostrich's item icons (32x32, one-texel outline, light from the upper left). Writes, under
OpenGLTest/assets/textures/items/food: raw_ostrich.png and cooked_ostrich.png (a thick cut of the thigh round its bone),
ostrich_egg.png and baked_ostrich_egg.png (its top cut off over the set white and the yolk).

Run from the repo root: python tools/generate-ostrich-item-art.py
"""
import math
from pathlib import Path

from PIL import Image

from lowpoly_kit import hash2, ramp

OUT = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "items" / "food"
SIZE = 32

RAW = ramp("3a0f1f 5e1629 84203a a83145 c74a54 dd7270")
GRILLED = ramp("2a1512 47241a 6a3821 8f532d b4753f d49c5c")
BONE = ramp("6f5648 a88f75 d9c6a3 f4ead0")
MARROW = {"raw": ramp("8a4550 c98a80")[0:2], "cooked": ramp("5a3a22 8f653a")[0:2]}
SHELL = ramp("6b5542 9a8064 c0a683 dcc7a3 eeddbf faf3e0")
WHITE = ramp("c4b394 e4d9bd f6f0de fffdf4")
YOLK = ramp("9c4a12 cf7420 eda233 f9cb5c")


def pick(shades, level):
    return shades[max(0, min(len(shades) - 1, int(level)))]


def outlined(image, color):
    """Every empty texel that touches the drawing by a side becomes its outline."""
    solid = {(x, y) for x in range(SIZE) for y in range(SIZE) if image.getpixel((x, y))[3]}
    for x in range(SIZE):
        for y in range(SIZE):
            if (x, y) not in solid and {(x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)} & solid:
                image.putpixel((x, y), color)
    return image


def tilted(x, y, cx, cy, degrees):
    a = math.radians(degrees)
    dx, dy = x + .5 - cx, y + .5 - cy
    return dx * math.cos(a) + dy * math.sin(a), -dx * math.sin(a) + dy * math.cos(a)


def steak(meat, marrow, seared):
    image = Image.new("RGBA", (SIZE, SIZE))
    # The cut lies tipped toward us: its face is an ellipse, its rim the same ellipse a few texels lower
    cx, cy, rx, ry, tilt, thick = 16, 13.4, 14, 9.6, -24, 6

    def inside(x, y):
        u, v = tilted(x, y, cx, cy, tilt)
        bulge = 1 + .05 * math.sin(3 * math.atan2(v, u) + .6)
        return math.hypot(u / rx, v / ry) / bulge

    for x in range(1, SIZE - 1):
        for y in range(1, SIZE - 1):
            r = inside(x, y)
            u, v = tilted(x, y, cx, cy, tilt)
            if r > 1:
                depth = next((d for d in range(1, thick + 1) if inside(x, y - d) <= 1), None)
                if depth:
                    fiber = hash2(x // 2, 0, 3) % 4 == 0
                    image.putpixel((x, y), pick(meat, (2 if depth <= 2 else 1) + (x < 11 and depth < 4) - (fiber and depth > 2)))
                continue
            bone = math.hypot((u + 2.2) / 3.9, (v + .4) / 3.1)
            if bone < 1:
                ink = marrow[1 if v < 0 else 0] if bone < .5 else pick(BONE, 3 if u + v < -3 else 2 if v < 1 else 1)
            elif bone < 1.32:
                ink = meat[1]
            elif r > .87:
                ink = pick(meat, 5 if u * .5 + v < -2 else 4 if v < 5 else 3)
            else:
                # The muscles run round the bone, parted by darker seams
                turn = math.atan2(v / ry, u / rx)
                seam = abs(math.sin(turn * 2.5 + r * 1.5)) < .16
                grain = (int(r * 11 + math.sin(turn * 5)) % 3 == 0)
                ink = pick(meat, 3 + (v < -2) - (v > 4) - grain - seam)
                if seared and int(u + 40) % 6 in (0, 1):
                    ink = meat[0 if int(u + 40) % 6 == 0 else 1]
            image.putpixel((x, y), ink)
    return outlined(image, meat[0])


def egg_radius(y, top=1.0, bottom=30.4):
    """Half the width of an upright egg at a height: blunt below, narrower on top."""
    t = (y + .5 - top) / (bottom - top)
    return 0 if not 0 < t < 1 else 12.6 * math.sqrt(1 - (2 * t - 1) ** 2) * (.86 + .2 * t)


def egg(baked):
    image = Image.new("RGBA", (SIZE, SIZE))
    cut = lambda x: 11.5 + [0, -1, -2, -1, 0, 1, 0, -1, -1, 0, 1, 1][x % 12] * 1.0
    for y in range(1, SIZE - 1):
        for x in range(1, SIZE - 1):
            half, dx = egg_radius(y), x + .5 - 16
            if abs(dx) > half - .2:
                continue
            nx, ny = dx / 13, (y - 16.5) / 15.5
            nz = math.sqrt(max(0, 1 - nx * nx - ny * ny))
            light = -nx * .5 - ny * .55 + nz * .67
            level = 1 + 4.4 * max(0, light)
            pit = hash2(x, y, 41) % 13 == 0 and .25 < light < .93
            shades = SHELL
            ink = pick(shades, level - pit)
            if baked:
                # Scorched from below by the fire
                if y > 25 + hash2(x // 2, 0, 5) % 3:
                    ink = pick(SHELL, max(1, level - 2))
                rim = cut(x)
                if y < rim - 5.5:
                    continue
                if y < rim:
                    # The open top, seen from a little above: set white round a mound of yolk
                    yolk = math.hypot(dx / 6.2, (y - 8.6) / 3.4)
                    if yolk < 1:
                        ink = pick(YOLK, 3 if dx + (y - 8) * 2 < -4 else 2 if yolk < .75 else 1)
                    else:
                        ink = pick(WHITE, 3 if dx < -4 else 2 if dx < 6 else 1)
                elif y < rim + 1:
                    ink = SHELL[5]
                elif y < rim + 2:
                    ink = SHELL[2]
            image.putpixel((x, y), ink)
    if baked:
        for x, y in ((12, 7), (13, 7), (12, 8)):
            image.putpixel((x, y), WHITE[3])
    return outlined(image, SHELL[0])


if __name__ == "__main__":
    for name, picture in (("raw_ostrich", steak(RAW, MARROW["raw"], False)), ("cooked_ostrich", steak(GRILLED, MARROW["cooked"], True)),
                          ("ostrich_egg", egg(False)), ("baked_ostrich_egg", egg(True))):
        picture.save(OUT / (name + ".png"), "PNG", optimize=False)
        print(name, len({c for _, c in picture.getcolors(4096) if c[3]}), "swatches")
