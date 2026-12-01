"""Placeholder sprite of the catacombs' relic: items/saints_knucklebone.png (32x32, transparent).

A knucklebone (an astragalus, a chunky waisted bone) bound with a gold band, hung on a red cord; single-texel detail,
small separated ramps (ivory 4, gold 3, red 2, plus the outline). Deterministic. Run from the repo root:
python tools/generate-catacomb-relic-sprite.py. Replace with hand-drawn art, then delete this script (USER_TODO.md).
"""
from PIL import Image

SIZE = 32
OUTLINE = (52, 38, 30, 255)
IVORY = [(150, 132, 100, 255), (198, 182, 146, 255), (228, 218, 190, 255), (248, 242, 224, 255)]
GOLD = [(150, 98, 30, 255), (214, 162, 54, 255), (250, 214, 110, 255)]
RED = [(120, 28, 30, 255), (186, 52, 46, 255)]

img = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))


def inside(x, y):
    """The bone: two knuckle lobes joined by a waist, tilted a little."""
    u = x - 16 + (y - 18) * 0.25
    v = y - 18
    lobe_a = (u + 6) ** 2 / 30 + v ** 2 / 34 < 1
    lobe_b = (u - 6) ** 2 / 30 + v ** 2 / 34 < 1
    waist = abs(u) < 6 and abs(v) < 3.6
    return lobe_a or lobe_b or waist


body = {(x, y) for x in range(SIZE) for y in range(SIZE) if inside(x, y)}
for x, y in body:
    # Lit from the top left: shade by the offset from the light, stepped into the ramp
    u = x - 16 + (y - 18) * 0.25
    lobe = -6 if u < 0 else 6
    d = (u - lobe - (-2)) * 0.5 + (y - 18 - (-3)) * 0.7
    shade = 3 if d < -2.5 else 2 if d < 1.5 else 1 if d < 4.5 else 0
    img.putpixel((x, y), IVORY[shade])
# Outline every body texel that touches empty space
for x, y in body:
    for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        if (x + dx, y + dy) not in body and 0 <= x + dx < SIZE and 0 <= y + dy < SIZE:
            img.putpixel((x + dx, y + dy), OUTLINE)
# A crack and two pits
for x, y in ((11, 16), (12, 17), (12, 18), (21, 21), (20, 15)):
    if (x, y) in body:
        img.putpixel((x, y), IVORY[0])
# The gold band round the waist
for y in range(14, 23):
    for x in (15, 16, 17):
        if (x, y) in body or img.getpixel((x, y))[3] == 0 and 14 <= y <= 22:
            img.putpixel((x, y), GOLD[2] if x == 15 else GOLD[1] if x == 16 else GOLD[0])
for x in (14, 18):
    for y in range(14, 23):
        if img.getpixel((x, y)) != (0, 0, 0, 0):
            img.putpixel((x, y), OUTLINE)
# The cord: from the band up to a loop at the top
cord = [(16, 13), (16, 12), (15, 11), (15, 10), (14, 9), (14, 8), (14, 7), (15, 6), (16, 5), (17, 5), (18, 6), (18, 7),
        (18, 8), (17, 9), (17, 10), (17, 11), (17, 12)]
for i, (x, y) in enumerate(cord):
    img.putpixel((x, y), RED[1] if i % 3 else RED[0])

img.save("OpenGLTest/assets/textures/items/saints_knucklebone.png")
print(f"saints_knucklebone.png: {len(set(img.get_flattened_data()))} colors")
