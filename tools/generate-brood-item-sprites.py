"""Placeholder sprite of the broodmother's royal silk (items/royal_silk.png, 32x32): a skein of pale violet silk with a
sheen. The fang, the brood dagger and the webshot bow are hand-drawn and no longer made here.

Deterministic. Run from the repo root: python tools/generate-brood-item-sprites.py. Replace with hand-drawn art and
delete this script (USER_TODO.md).
"""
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

print(f"royal_silk.png: {colors(silk)} colors")
