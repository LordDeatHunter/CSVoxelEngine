"""Placeholder tiles of the oasis palm (trees/palm.json): blocks/palm_log_side.png (a tan trunk scaled in rows of
leaf-base scars, the rows offset by half a scale, each scar a downward chevron lit under its edge), blocks/palm_log_top.png
(the fibrous cross-section: pale rings speckled with fiber ends inside a dark bark rim) and blocks/palm_leaves.png (a
cutout frond tile: overlapping fans with small gaps between the blades, untinted green).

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


# Overlapping fans of leaflets, painted back to front and wrapped across the cutout.
GREENS = [(34, 65, 42), (43, 82, 43), (58, 101, 46), (77, 120, 50),
          (98, 140, 57), (123, 158, 68), (148, 176, 84)]


def frond():
    img = Image.new("RGBA", (32, 32))
    # Each blade curls away from the fan. The broken ridge catches the light on one side.
    wide = [
        " 233",
        "124443",
        " 1234543",
        "  1123443",
        "    112343",
        "       1233",
        "         122",
        "           1",
    ]
    narrow = [
        " 234",
        "12354",
        " 12343",
        "  12343",
        "   1234",
        "    1233",
        "     123",
        "      122",
        "        1",
    ]

    def blade(x, y, direction, pattern, light):
        for v, row in enumerate(pattern):
            for u, c in enumerate(row):
                if c == " ":
                    continue
                shade = max(0, int(c) + light)
                img.putpixel(((x + direction * u) % 32, (y + v) % 32), GREENS[shade] + (255,))

    # Short blades peeking through the gaps in the canopy.
    for x, y, side in [(8, 12, 1), (30, 26, -1), (27, 4, -1), (6, 22, -1)]:
        blade(x, y, side, narrow, -2)

    # Shadow between the larger fronds, with skylight left in small irregular gaps.
    for x, y, side in [(1, 0, 1), (12, 2, 1), (21, 1, 1), (4, 10, -1), (11, 10, -1),
                       (13, 14, 1), (24, 10, -1), (16, 22, -1), (28, 23, -1), (2, 21, 1)]:
        blade(x, y, side, wide, -2)
        blade(x + side * 3, y - 3, side, narrow, -1)

    for x, y, side, light in [(12, 4, -1, 0), (26, 15, 1, 0), (7, 20, 1, 0), (26, 28, -1, 1)]:
        blade(x - side * 3, y + 2, side, narrow, -1)
        blade(x, y + 1, side, narrow, light)
        blade(x + side * 2, y - 1, side, wide, light - 1)
        blade(x + side * 6, y - 2, side, wide, light)
    blade(23, 6, 1, narrow, 0)
    blade(10, 15, 1, wide, 1)
    blade(3, 24, -1, narrow, 1)
    return img


for name, image in (("palm_log_side", bark_side()), ("palm_log_top", bark_top()), ("palm_leaves", frond())):
    image.save(TEX + name + ".png")
    colors = {p for p in image.get_flattened_data() if p[3]}
    print(f"{name}.png: {len(colors)} colors")
