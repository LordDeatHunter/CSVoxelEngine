"""Placeholder cobweb tile: blocks/cobweb.png (32x32, cutout).

A spider's orb web drawn with 1 px threads in a 3-color palette: eight spokes from a slightly
off-center hub and four polygonal rings sagging between them, the outer threads dimmer. Deterministic.
Run from the repo root: python tools/generate-cobweb-texture.py. Replace with hand-drawn art, then delete
this script (USER_TODO.md).
"""
import math
from PIL import Image

SIZE = 32
BRIGHT = (236, 236, 230, 255)
MID = (198, 200, 204, 235)
DIM = (156, 158, 166, 205)

img = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))


def plot(x, y, color):
    if 0 <= x < SIZE and 0 <= y < SIZE:
        # A brighter thread wins where two cross
        old = img.getpixel((x, y))
        if old[3] == 0 or old[3] < color[3]:
            img.putpixel((x, y), color)


def line(x0, y0, x1, y1, color):
    x0, y0, x1, y1 = round(x0), round(y0), round(x1), round(y1)
    dx, dy = abs(x1 - x0), -abs(y1 - y0)
    sx, sy = (1 if x0 < x1 else -1), (1 if y0 < y1 else -1)
    err = dx + dy
    while True:
        plot(x0, y0, color)
        if x0 == x1 and y0 == y1:
            return
        e2 = 2 * err
        if e2 >= dy:
            err += dy
            x0 += sx
        if e2 <= dx:
            err += dx
            y0 += sy


hub = (15.0, 14.0)
spokes = 8
angles = [i * 2 * math.pi / spokes + 0.2 for i in range(spokes)]
# Spokes run to the tile's edge, so neighboring web cells read as one sheet
for a in angles:
    line(hub[0], hub[1], hub[0] + math.cos(a) * 22, hub[1] + math.sin(a) * 22, MID)
# Rings: each segment between two spokes sags a little toward the hub
for ring, (radius, color) in enumerate([(4.0, BRIGHT), (7.5, BRIGHT), (11.5, MID), (15.5, DIM)]):
    for i in range(spokes):
        a0, a1 = angles[i], angles[(i + 1) % spokes]
        p0 = (hub[0] + math.cos(a0) * radius, hub[1] + math.sin(a0) * radius)
        p1 = (hub[0] + math.cos(a1) * radius, hub[1] + math.sin(a1) * radius)
        mid_a = (a0 + a1) / 2 if i < spokes - 1 else a0 + math.pi / spokes
        sag = radius * 0.86
        pm = (hub[0] + math.cos(mid_a) * sag, hub[1] + math.sin(mid_a) * sag)
        line(*p0, *pm, color)
        line(*pm, *p1, color)
plot(round(hub[0]), round(hub[1]), BRIGHT)

img.save("OpenGLTest/assets/textures/blocks/cobweb.png")
colors = {px for px in img.get_flattened_data() if px[3] > 0}
print(f"cobweb.png: {len(colors)} colors")
