"""Draws the Pharaoh's Khopesh item sprite (42x42, the swords' size) after the khopesh in the pharaoh model's hand: a
blue-wrapped grip with a gold pommel and guard, a slim straight blade, then a long sickle that curves outward and hooks
its tip back toward the cutting side. Limited palette: a bronze ramp for the blade with its sharpened inner edge lit,
the grip's two blues, a gold ramp for the fittings, one dark outline. No blends, no lone white pixels.

Writes OpenGLTest/assets/textures/items/pharaohs_khopesh.png. Run from the repo root:
  python tools/generate-pharaohs-khopesh.py
"""
import math
from pathlib import Path

from PIL import Image

OUT = Path("OpenGLTest/assets/textures/items/pharaohs_khopesh.png")
SIZE = 42

OUTLINE = (44, 28, 14, 255)
BRONZE_DARK = (122, 76, 30, 255)
BRONZE = (178, 118, 48, 255)
BRONZE_LIGHT = (222, 166, 78, 255)
EDGE = (246, 214, 138, 255)
GOLD_DARK = (170, 120, 20, 255)
GOLD = (220, 170, 40, 255)
GOLD_LIGHT = (246, 210, 80, 255)
BLUE = (28, 58, 160, 255)
BLUE_LIGHT = (44, 110, 224, 255)

# The blade's spine from the guard out to the tip, with its half-width at each point: straight and slim along the
# diagonal, then widening into the sickle that bends clockwise until the tip points back down
SPINE = [
    ((13.0, 29.0), 1.0),
    ((17.0, 25.0), 1.0),
    ((21.0, 21.0), 1.1),
    ((24.5, 17.0), 1.6),
    ((28.0, 13.0), 2.1),
    ((31.5, 10.0), 2.3),
    ((35.0, 8.5), 2.3),
    ((38.0, 9.5), 2.0),
    ((39.5, 12.5), 1.6),
    ((39.5, 16.0), 1.0),
    ((38.5, 18.5), 0.5),
]


def nearest_on_spine(px, py):
    """The nearest point on the spine polyline to (px, py): distance, half-width there, and the side (+1 inner, the
    sharpened concave side toward the lower right, -1 the outer back)."""
    best = (1e9, 0.0, 0)
    for (a, wa), (b, wb) in zip(SPINE, SPINE[1:]):
        ax, ay = a
        bx, by = b
        dx, dy = bx - ax, by - ay
        length2 = dx * dx + dy * dy
        t = max(0.0, min(1.0, ((px - ax) * dx + (py - ay) * dy) / length2))
        qx, qy = ax + t * dx, ay + t * dy
        d = math.hypot(px - qx, py - qy)
        if d < best[0]:
            # The cross product's sign says which side of the spine's direction the pixel lies on
            side = 1 if dx * (py - ay) - dy * (px - ax) > 0 else -1
            best = (d, wa + t * (wb - wa), side)
    return best


def draw_blade(im):
    for y in range(SIZE):
        for x in range(SIZE):
            d, w, side = nearest_on_spine(x + 0.5, y + 0.5)
            if d > w + 0.5:
                continue
            if side > 0 and d > w - 0.6:
                color = EDGE
            elif side > 0:
                color = BRONZE_LIGHT
            elif d > w - 0.6:
                color = BRONZE_DARK
            else:
                color = BRONZE
            im.putpixel((x, y), color)


def draw_hilt(im):
    # The grip along the diagonal under the guard, wrapped in alternating blues
    for i in range(7):
        x, y = 5 + i, 35 - i
        im.putpixel((x, y), BLUE_LIGHT if i % 2 == 0 else BLUE)
        im.putpixel((x + 1, y), BLUE)
    # The guard across the blade's root, a short gold bar
    for i in range(-2, 3):
        im.putpixel((12 + i, 29 + i), GOLD if i else GOLD_LIGHT)
    for i in range(-2, 2):
        im.putpixel((13 + i, 29 + i), GOLD_DARK)
    # The pommel, a gold knob
    for x, y, c in ((3, 37, GOLD_DARK), (4, 37, GOLD), (3, 36, GOLD), (4, 36, GOLD_LIGHT), (5, 37, GOLD_DARK), (4, 38, GOLD_DARK)):
        im.putpixel((x, y), c)


def outline(im):
    out = im.copy()
    for y in range(SIZE):
        for x in range(SIZE):
            if im.getpixel((x, y))[3] != 0:
                continue
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nx, ny = x + dx, y + dy
                if 0 <= nx < SIZE and 0 <= ny < SIZE and im.getpixel((nx, ny))[3] != 0:
                    out.putpixel((x, y), OUTLINE)
                    break
    return out


def main():
    im = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    draw_blade(im)
    draw_hilt(im)
    im = outline(im)
    im.save(OUT)
    print("wrote", OUT)


if __name__ == "__main__":
    main()
