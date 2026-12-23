"""Placeholder map icon for the desert pyramid (assets/textures/ui/map/pyramid.png), 32x32 like the other map icons:
a stepped pyramid seen from the front, its left face lit and its right face in shade, a dark doorway at the foot, a dark
outline round it. A small fixed palette with separated ramps, no blends. Listed in USER_TODO.md."""
from PIL import Image

OUT = "OpenGLTest/assets/textures/ui/map/pyramid.png"
OUTLINE = (52, 34, 20, 255)
LIT = [(236, 204, 140, 255), (214, 178, 112, 255)]
SHADE = [(178, 136, 80, 255), (150, 110, 62, 255)]
DOOR = (40, 26, 16, 255)

img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
px = img.load()
steps = 6
base_y = 27
for k in range(steps):
    half = 13 - 2 * k
    y1 = base_y - k * 4
    y0 = y1 - 3
    for y in range(y0, y1 + 1):
        for x in range(16 - half, 16 + half):
            left = x < 16
            ramp = LIT if left else SHADE
            # the step's top row is the lighter tread, the rest its riser
            px[x, y] = ramp[0] if y == y0 else ramp[1]
# the summit cap
for x in range(14, 18):
    px[x, base_y - steps * 4] = LIT[0] if x < 16 else SHADE[0]
# the doorway
for y in range(base_y - 4, base_y + 1):
    for x in range(15, 17):
        px[x, y] = DOOR
# the outline round every opaque pixel
mask = [[px[x, y][3] > 0 for x in range(32)] for y in range(32)]
for y in range(32):
    for x in range(32):
        if mask[y][x]:
            continue
        near = any(0 <= x + dx < 32 and 0 <= y + dy < 32 and mask[y + dy][x + dx]
                   for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)))
        if near:
            px[x, y] = OUTLINE
img.save(OUT)
print("wrote", OUT)
