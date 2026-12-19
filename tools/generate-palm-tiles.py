"""Placeholder tiles of the oasis palm (trees/palm.json): blocks/palm_log_side.png (a tan trunk scaled in rows of
leaf-base scars, the rows offset by half a scale, each scar a downward chevron lit under its edge), blocks/palm_log_top.png
(the fibrous cross-section: pale rings speckled with fiber ends inside a dark bark rim) and blocks/palm_leaves.png (a
cutout frond tile: two rachises with slanted leaflets in a herringbone, about half the tile open, untinted green).

Small fixed palettes with separated ramps, no blends; the patterns wrap so the faces tile. Deterministic. Run from the
repo root: python tools/generate-palm-tiles.py. Replace with hand-drawn art, then delete this script (USER_TODO.md).
"""
import random
from PIL import Image

TEX = "OpenGLTest/assets/textures/blocks/"
random.seed(0xA51)

# Bark ramp: crevice, dark, mid, light, highlight
CREVICE, DARK, MID, LIGHT, HIGH = (62, 45, 31), (94, 70, 48), (126, 98, 67), (158, 128, 88), (191, 163, 119)


def bark_side():
    img = Image.new("RGBA", (32, 32))
    for y in range(32):
        row = y // 4
        for x in range(32):
            u = (x + (row % 2) * 4) % 8
            # The scar's lower edge is a V across the 8-texel scale, dropping a texel a column toward its middle
            edge = 3 - int(abs(u - 3.5))
            ly = (y % 4 - edge) % 4
            c = (CREVICE, HIGH, LIGHT, DARK)[ly]
            if ly == 2 and (u + row) % 3 == 0:
                c = MID
            # A sparse grain one step along the ramp
            if c in (MID, LIGHT) and random.random() < 0.15:
                c = LIGHT if c == MID else MID
            img.putpixel((x, y), c + (255,))
    return img


# Cross-section ramp: core, ring light, ring mid, fiber dot, bark
CORE, RING_A, RING_B, FIBER = (198, 170, 122), (172, 142, 98), (146, 118, 80), (108, 84, 56)


def bark_top():
    img = Image.new("RGBA", (32, 32))
    for y in range(32):
        for x in range(32):
            r = ((x - 15.5) ** 2 + (y - 15.5) ** 2) ** 0.5
            if r > 14.2 or x in (0, 31) or y in (0, 31):
                c = DARK if (x + y) % 3 else CREVICE
            elif r > 13:
                c = MID
            elif r < 3:
                c = CORE
            else:
                c = RING_A if int(r / 2.5) % 2 == 0 else RING_B
                if random.random() < 0.14:
                    c = FIBER
            img.putpixel((x, y), c + (255,))
    return img


# Frond ramp: shadow, body, lit, tip; and the rachis
SHADE, BODY, LIT, TIP, RACHIS = (46, 92, 31), (72, 128, 42), (112, 168, 58), (158, 198, 84), (176, 170, 86)


def frond():
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))

    def put(x, y, c):
        img.putpixel((x % 32, y % 32), c + (255,))

    for rachis_x, phase in ((7, 0), (23, 8)):
        for y in range(32):
            put(rachis_x, y, RACHIS)
        for start in range(phase, phase + 32, 4):
            for side in (-1, 1):
                # A leaflet: out from the rachis and down, its upper edge lit, its lower edge shaded, a pale tip
                for k in range(1, 8):
                    x = rachis_x + side * k
                    y = start + k // 2
                    put(x, y, TIP if k == 7 else LIT if k < 3 else BODY)
                    if k < 7:
                        put(x, y + 1, SHADE if k > 2 else BODY)
    return img


for name, image in (("palm_log_side", bark_side()), ("palm_log_top", bark_top()), ("palm_leaves", frond())):
    image.save(TEX + name + ".png")
    colors = {p for p in image.get_flattened_data() if p[3]}
    print(f"{name}.png: {len(colors)} colors")
