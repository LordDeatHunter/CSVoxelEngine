"""Placeholder sprite of the sky citadel's relic: items/windwalkers_pendant.png (32x32, transparent).

A pale crystal teardrop in a silver setting, hung on a fine silver chain that loops round the top; single-texel detail,
small separated ramps (crystal 4, silver 3, plus the outline). Deterministic. Run from the repo root:
python tools/generate-citadel-relic-sprite.py. Replace with hand-drawn art, then delete this script (USER_TODO.md).
"""
import math

from PIL import Image

SIZE = 32
OUTLINE = (24, 30, 48, 255)
CRYSTAL = [(56, 118, 178, 255), (96, 176, 224, 255), (164, 224, 246, 255), (236, 252, 255, 255)]
SILVER = [(108, 116, 132, 255), (168, 176, 192, 255), (224, 230, 240, 255)]

img = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))

# The chain: a loop rising from the cap's two ends and round over the top
for i in range(80):
    a = math.pi * i / 79
    x = int(round(15.5 + 4.0 * math.cos(a)))
    y = int(round(12.0 - 10.0 * math.sin(a)))
    img.putpixel((x, y), SILVER[2] if i % 3 == 0 else SILVER[1])

# The crystal: a teardrop pointing down
drop = set()
for y in range(SIZE):
    for x in range(SIZE):
        u, v = x - 15.5, y - 19.0
        if v < -6 or v > 10:
            continue
        width = 5.5 * math.sqrt(max(0.0, (v + 6) / 7.0)) if v < 1 else 5.5 * (1 - (v - 1) / 9.0)
        if abs(u) <= width:
            drop.add((x, y))
for x, y in drop:
    u, v = x - 15.5, y - 19.0
    d = u * 0.55 + v * 0.35
    shade = 3 if d < -3.5 else 2 if d < -0.5 else 1 if d < 2.5 else 0
    img.putpixel((x, y), CRYSTAL[shade])
# A facet line down the middle
for y in range(14, 28):
    if (16, y) in drop:
        img.putpixel((16, y), CRYSTAL[2] if y < 20 else CRYSTAL[1])
# The silver cap over the crystal's top
for x in range(12, 20):
    for y in (12, 13):
        img.putpixel((x, y), SILVER[2] if y == 12 else SILVER[1])
img.putpixel((15, 11), SILVER[1])
img.putpixel((16, 11), SILVER[0])

drawn = {(x, y) for y in range(SIZE) for x in range(SIZE) if img.getpixel((x, y))[3]}
for x, y in drawn:
    for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        n = (x + dx, y + dy)
        if n not in drawn and 0 <= n[0] < SIZE and 0 <= n[1] < SIZE:
            img.putpixel(n, OUTLINE)

img.save("OpenGLTest/assets/textures/items/windwalkers_pendant.png")
print(f"windwalkers_pendant.png: {len(set(img.get_flattened_data()))} colors")
