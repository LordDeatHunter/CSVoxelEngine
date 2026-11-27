"""Placeholder sprites of the broodmother's drops and what they make (32x32, small palettes):

- items/broodmother_fang.png: a curved black fang with a crimson tip
- items/royal_silk.png: a skein of pale violet silk with a sheen
- items/brood_dagger.png: the fang set as a blade on a silk-wrapped grip, tip to the top-right like every blade
- items/webshot_bow.png: bow.png (string already cut out; the code draws it) recolored near-black with crimson and
  silk-white accents, so its limb tips stay where the item's bow.string names them

Deterministic. Run from the repo root: python tools/generate-brood-item-sprites.py. Replace with hand-drawn art and
delete this script (USER_TODO.md).
"""
import math
from PIL import Image

OUT = "OpenGLTest/assets/textures/items/"
CLEAR = (0, 0, 0, 0)


def blank():
    return Image.new("RGBA", (32, 32), CLEAR)


def put(img, x, y, c):
    if 0 <= x < 32 and 0 <= y < 32:
        img.putpixel((x, y), c)


def colors(img):
    return len({p for p in img.get_flattened_data() if p[3] > 0})


# --- Broodmother fang: a curve from the base (bottom-left) to the tip (top-right), tapering ---
FANG = [(28, 24, 30, 255), (52, 44, 56, 255), (86, 74, 90, 255), (138, 20, 34, 255), (196, 44, 52, 255)]


def fang_curve(img, x0, y0, length, base_width, palette, tip_steps):
    for i in range(length):
        t = i / (length - 1)
        # A gentle hook: the curve bends as it rises
        x = x0 + t * length * 0.85
        y = y0 - t * length * 0.85 + math.sin(t * math.pi) * 3.5
        w = max(1.0, base_width * (1 - t) + 0.6)
        for dx in range(-int(w), int(w) + 1):
            for dy in range(-int(w), int(w) + 1):
                if dx * dx + dy * dy > w * w:
                    continue
                shade = palette[1] if dx + dy < 0 else palette[0]
                if dx + dy <= -int(w) + 1:
                    shade = palette[2]
                if i >= length - tip_steps:
                    shade = palette[4] if dx + dy < 0 else palette[3]
                put(img, round(x + dx), round(y + dy), shade)


fang = blank()
fang_curve(fang, 5, 27, 26, 3.2, FANG, 6)
fang.save(OUT + "broodmother_fang.png")

# --- Royal silk: an oval skein wound in bands ---
SILK = [(112, 92, 138, 255), (162, 140, 190, 255), (206, 190, 226, 255), (240, 232, 248, 255)]
silk = blank()
cx, cy, rx, ry = 15.5, 16.5, 11.5, 8.0
for y in range(32):
    for x in range(32):
        u, v = (x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry
        d = u * u + v * v
        if d > 1:
            continue
        band = int((x + y * 0.6) / 2.5) % 3
        shade = SILK[1 + band % 2] if d < 0.75 else SILK[0]
        if band == 0 and d < 0.5:
            shade = SILK[3]
        put(silk, x, y, shade)
silk.save(OUT + "royal_silk.png")

# --- Brood dagger: the fang as a straight-ish blade, tip top-right, on a wrapped grip bottom-left ---
dagger = blank()
GRIP = [(70, 56, 86, 255), (162, 140, 190, 255), (226, 214, 236, 255)]
fang_curve(dagger, 11, 21, 19, 2.4, FANG, 5)
# Guard: a crimson bar across the blade's base
for i in range(-3, 4):
    put(dagger, 10 + i, 21 + i, FANG[3])
    put(dagger, 11 + i, 21 + i, FANG[4] if i < 0 else FANG[3])
# Grip: silk wrapped, banded, to the bottom-left
for i in range(9):
    x, y = 9 - i, 23 + i
    for w in (-1, 0, 1):
        put(dagger, x + w, y, GRIP[(i + w) % 2 + (1 if w == -1 else 0)])
put(dagger, 0, 31, GRIP[0])
put(dagger, 1, 31, GRIP[0])
dagger.save(OUT + "brood_dagger.png")

# --- Webshot bow: bow.png's wood mapped by brightness onto near-black limbs with crimson and silk accents ---
bow = Image.open(OUT + "bow.png").convert("RGBA")
DARK = [(26, 22, 30, 255), (44, 36, 50, 255), (70, 58, 78, 255), (138, 20, 34, 255), (226, 214, 236, 255)]
web = blank()
for y in range(32):
    for x in range(32):
        p = bow.getpixel((x, y))
        if p[3] < 128:
            continue
        lum = (p[0] * 3 + p[1] * 6 + p[2]) / 10
        shade = DARK[0] if lum < 60 else DARK[1] if lum < 110 else DARK[2] if lum < 150 else DARK[3]
        # Silk wrapping round the grip (the middle of the limbs' run) and crimson banding near the tips
        if 13 <= x + y <= 17:
            shade = DARK[4]
        put(web, x, y, shade)
web.save(OUT + "webshot_bow.png")

for name, img in (("broodmother_fang", fang), ("royal_silk", silk), ("brood_dagger", dagger), ("webshot_bow", web)):
    print(f"{name}.png: {colors(img)} colors")
