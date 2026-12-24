"""Placeholder art for the magnifying glass (USER_TODO.md, "Magnifying glass").

Writes one 32x32 item sprite, a copper-rimmed lens on a wooden handle that points down and left:
  items/magnifying_glass.png

Run from the repo root: python tools/generate-magnifying-glass-art.py (--check compares instead of writing)
"""
import math
import sys
from PIL import Image, ImageChops

TARGET = "OpenGLTest/assets/textures/items/magnifying_glass.png"
SIZE = 32

OUTLINE = (52, 30, 24)
# Copper, dark to light
RIM = [(119, 62, 41), (158, 84, 52), (194, 112, 70), (224, 152, 104)]
# Glass, dark to light
GLASS = [(81, 150, 169), (107, 171, 186), (131, 190, 202), (185, 224, 223)]
GLINT = (244, 249, 237)
# Wood, dark to light
WOOD = [(88, 62, 39), (105, 76, 48), (139, 104, 64), (158, 121, 76)]

CENTER = (19.5, 11.5)
LENS = 7.4
RING = 9.2


def lens_color(x, y):
    dx, dy = x - CENTER[0], y - CENTER[1]
    # A stepped glint near the top left, its echo at the bottom right
    if (x, y) in ((15, 10), (15, 9), (16, 8), (17, 7), (18, 7)):
        return GLINT
    if (x, y) in ((23, 14), (22, 15), (21, 16)):
        return GLASS[3]
    lit = -(dx + dy)
    return GLASS[2] if lit > 3.5 else GLASS[1] if lit > -4.5 else GLASS[0]


def rim_color(dx, dy):
    lit = -(dx + dy) / math.hypot(dx, dy)
    return RIM[3] if lit > 1.1 else RIM[2] if lit > 0.2 else RIM[1] if lit > -0.9 else RIM[0]


def draw():
    img = Image.new("RGBA", (SIZE, SIZE))
    # The handle first, three texels across, so the ring lies over its end
    for step in range(11):
        x, y = 12 - step, 19 + step
        # A copper collar where it meets the ring
        ramp = RIM if step < 3 else WOOD
        for (ox, oy), shade in {(0, 0): 2, (0, -1): 3, (-1, 0): 2, (1, 0): 1, (0, 1): 1, (-1, -1): 3}.items():
            img.putpixel((x + ox, y + oy), ramp[shade] + (255,))
    for y in range(SIZE):
        for x in range(SIZE):
            dx, dy = x - CENTER[0], y - CENTER[1]
            far = math.hypot(dx, dy)
            if far <= LENS:
                img.putpixel((x, y), lens_color(x, y) + (255,))
            elif far <= RING:
                img.putpixel((x, y), rim_color(dx, dy) + (255,))
    # One texel of outline around the silhouette
    solid = [[img.getpixel((x, y))[3] > 0 for x in range(SIZE)] for y in range(SIZE)]
    for y in range(SIZE):
        for x in range(SIZE):
            if solid[y][x]:
                continue
            if any(0 <= x + ox < SIZE and 0 <= y + oy < SIZE and solid[y + oy][x + ox]
                   for ox, oy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                img.putpixel((x, y), OUTLINE + (255,))
    return img


def main():
    img = draw()
    if "--check" not in sys.argv:
        img.save(TARGET)
        return
    if ImageChops.difference(img, Image.open(TARGET).convert("RGBA")).getbbox():
        print("differs:", TARGET)
        sys.exit(1)


if __name__ == "__main__":
    main()
