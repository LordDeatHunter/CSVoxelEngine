"""Placeholder sprite of the deep forge hall's relic: items/forgefathers_signet.png (32x32, transparent).

A heavy gold signet ring seen from the front-top, its flat bezel set with a black stone bearing a small orange anvil;
single-texel detail, small separated ramps (gold 4, stone 2, ember 2, plus the outline). Deterministic. Run from the repo
root: python tools/generate-forge-relic-sprite.py. Replace with hand-drawn art, then delete this script (USER_TODO.md).
"""
from PIL import Image

SIZE = 32
OUTLINE = (46, 30, 18, 255)
GOLD = [(132, 86, 26, 255), (196, 142, 44, 255), (238, 196, 82, 255), (254, 236, 150, 255)]
STONE = [(26, 24, 30, 255), (58, 54, 66, 255)]
EMBER = [(214, 92, 30, 255), (252, 168, 62, 255)]

img = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
band = set()
cx, cy = 15.5, 19.0
for y in range(SIZE):
    for x in range(SIZE):
        d = ((x - cx) / 11.5) ** 2 + ((y - cy) / 9.0) ** 2
        inner = ((x - cx) / 7.0) ** 2 + ((y - cy) / 5.0) ** 2
        if d <= 1.0 and inner > 1.0:
            band.add((x, y))
for x, y in band:
    # Lit from the top left: the upper band bright, the lower dim
    u = (y - cy) * 0.8 + (x - cx) * 0.3
    shade = 3 if u < -6 else 2 if u < -1 else 1 if u < 5 else 0
    img.putpixel((x, y), GOLD[shade])
# The bezel: a flat oval plate on top of the band, the stone set in it
bezel = {(x, y) for y in range(SIZE) for x in range(SIZE) if ((x - cx) / 7.5) ** 2 + ((y - 9.0) / 5.5) ** 2 <= 1.0}
for x, y in bezel:
    img.putpixel((x, y), GOLD[2] if y < 8 else GOLD[1])
stone = {(x, y) for x, y in bezel if ((x - cx) / 5.2) ** 2 + ((y - 9.0) / 3.6) ** 2 <= 1.0}
for x, y in stone:
    img.putpixel((x, y), STONE[1] if (x + y) % 5 == 0 or y < 7 else STONE[0])
# A tiny anvil on the stone: a top bar, a waist, a foot
for x, y in ((13, 8), (14, 8), (15, 8), (16, 8), (17, 8), (18, 8), (15, 9), (16, 9), (14, 10), (15, 10), (16, 10), (17, 10)):
    img.putpixel((x, y), EMBER[1] if y == 8 else EMBER[0])
# The dark outline round everything drawn
drawn = band | bezel
for x, y in drawn:
    for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        n = (x + dx, y + dy)
        if n not in drawn and 0 <= n[0] < SIZE and 0 <= n[1] < SIZE:
            img.putpixel(n, OUTLINE)

img.save("OpenGLTest/assets/textures/items/forgefathers_signet.png")
print(f"forgefathers_signet.png: {len(set(img.get_flattened_data()))} colors")
