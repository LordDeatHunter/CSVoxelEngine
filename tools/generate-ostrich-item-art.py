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
SHELL = ramp("493034 76504a 9f7157 bf926a dbb786 ebd0a2 f9e7c3 fff7dd")
WHITE = ramp("a07157 d5af81 efd6a5 fff5d9")
YOLK = ramp("9f391d d75c1d f68b20 ffbb35 ffe577")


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


def egg(baked):
    """A broad base, narrowing shoulders and a full pixel of air outside the outline."""
    image = Image.new("RGBA", (SIZE, SIZE))
    widths = [4] * 3 + [7] * 4 + [9] * 4 + [11] * 10 + [9] * 4 + [6] * 3
    freckles = {(7, 18), (8, 18), (8, 19), (9, 16), (12, 22), (13, 22), (14, 20),
                (20, 6), (21, 7), (18, 8), (22, 14), (22, 15), (24, 16), (18, 24), (9, 23)}
    # The broken shell has separate back and front edges with the white pooled between them.
    front = (10, 11, 12, 11, 12, 13, 14, 13, 12, 12, 13, 14, 13, 12, 11, 12, 11, 10)
    back = (9, 8, 7, 5, 6, 7, 6, 5, 6, 7, 7, 6, 5, 4, 5, 6, 8, 9)
    for y, width in enumerate(widths, 2):
        for x in range(16 - width, 16 + width):
            edge = x - 16 + width
            right = 15 + width - x
            ledge = y in (2, 5, 9, 13) and (edge < 3 or right < 3)
            tone = 6 if x < 12 else 5 if x < 19 else 4 if right >= 2 else 3
            tone += ledge or y == 2
            tone -= (y >= 21) + (y >= 23) + (y >= 27)
            if (x, y) in freckles:
                tone -= 2
            if (x in (10, 11) and 9 <= y <= 12) or (x in (8, 9) and 14 <= y <= 16):
                tone = 7
            ink = SHELL[max(1, tone)]
            if baked and y <= 14 and 7 <= x <= 24:
                i = x - 7
                if y < back[i]:
                    continue
                if y == front[i]:
                    ink = SHELL[7]
                elif y == front[i] - 1:
                    ink = SHELL[2]
                elif y < front[i]:
                    ink = WHITE[1 if y <= back[i] else 3 if x < 18 else 2]
                    if 12 <= x <= 20 and 7 <= y <= 11 and (y > 7 or 14 <= x <= 18):
                        ink = YOLK[0 if y == 11 else 1 if y == 10 or x > 19 else 2 if x > 16 else 3]
                        if (x, y) in ((13, 8), (14, 7), (15, 7)):
                            ink = YOLK[4]
            image.putpixel((x, y), ink)
    return outlined(image, SHELL[0])


if __name__ == "__main__":
    for name, picture in (("raw_ostrich", steak(RAW, MARROW["raw"], False)), ("cooked_ostrich", steak(GRILLED, MARROW["cooked"], True)),
                          ("ostrich_egg", egg(False)), ("baked_ostrich_egg", egg(True))):
        picture.save(OUT / (name + ".png"), "PNG", optimize=False)
        print(name, len({c for _, c in picture.getcolors(4096) if c[3]}), "swatches")
