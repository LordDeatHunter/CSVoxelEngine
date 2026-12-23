"""Tiles for the places of interest: blocks/bone_block.png, tattered_canvas.png, goblin_bedroll.png and
chieftain_bedroll.png (32x32, opaque).

Single-texel detail, a few well-separated shades per hue (the oak planks / tower altar top style). Deterministic.
Run from the repo root: python tools/generate-poi-ruin-tiles.py. Replace with hand-drawn art, then delete this
script (USER_TODO.md).
"""
import random
from PIL import Image

SIZE = 32
OUT = "OpenGLTest/assets/textures/blocks/"

# Old bone: shadow to highlight, five steps
BONE = [(139, 115, 91), (174, 151, 123), (201, 184, 157), (224, 212, 187), (240, 231, 209)]
# Weathered canvas: five steps of tan, plus a faded rust patch (three steps)
CANVAS = [(92, 70, 44), (138, 108, 70), (176, 146, 102), (206, 180, 132), (230, 210, 164)]
RUST = [(104, 50, 36), (148, 74, 52), (182, 104, 74)]


def save(img, name):
    img.save(OUT + name)
    print(f"{name}: {len(set(img.get_flattened_data()))} colors")


def bone():
    """Continuous ivory cortex with worn recesses, small exposed pores and branching checks."""
    img = Image.new("RGB", (SIZE, SIZE), BONE[3])

    def paint(x, y, rows):
        for v, row in enumerate(rows):
            for u, c in enumerate(row):
                if c != ".":
                    img.putpixel(((x + u) % SIZE, (y + v) % SIZE), BONE[int(c)])

    # Clouded ivory and shallow, slightly curved grooves in the outer shell.
    for x, y, direction in [(1, 3, 1), (7, 26, -1), (13, 9, 1), (23, 2, -1),
                            (29, 19, 1), (17, 22, -1), (5, 14, -1), (24, 13, 1)]:
        for v, (shift, width) in enumerate([(2, 1), (1, 3), (1, 4), (0, 5), (0, 4), (0, 3), (1, 1)]):
            paint(x + direction * shift, y + v, ["4" * width])
        paint(x + 1, y + 7, ["44", ".4"])
    paint(28, 28, ["..22", ".2222", "2221222", "22111222", ".21222122", "..222122", "...222", "...44"])
    paint(6, 9, ["...2", "..22", "22222", "221222", "21112222", ".2221122", "44.222", "...44"])
    paint(19, 19, ["....22", "..22222", ".2222122", "2210..212", "221422.22", ".2442212", ".44..22", "....44"])
    paint(9, 20, ["...4", "..44", ".444", "44", "4"])
    paint(24, 24, ["...2", "...2", "..22", "..2", ".22", ".2", "2", "2"])
    paint(8, 3, ["..22", "..2", ".22", "22", "2"])
    paint(18, 10, ["..2", ".212", ".122", "224", "24", "2"])
    # Pores have a dark inner wall and a lip facing the light.
    for x, y in [(1, 6), (4, 11), (12, 16), (19, 4), (22, 6), (29, 26), (6, 25), (15, 29), (18, 24), (26, 8), (12, 12), (30, 18)]:
        paint(x, y, ["12", "24"])
    paint(15, 0, ["..2", "..2", ".12", ".1", "21", "2.2", "...2", "...2"])
    paint(27, 12, ["...2", "..2", ".12", ".2", "2"])
    paint(1, 18, ["..2", ".22", ".2", "21", "2", "2"])
    save(img, "bone_block.png")


def canvas():
    """Woven canvas: weft rows of two separated shades, warp ticks, a water stain and a stitched rust patch."""
    rng = random.Random(0xCA57)
    img = Image.new("RGB", (SIZE, SIZE))
    for y in range(SIZE):
        for x in range(SIZE):
            shade = 3 if y % 2 == 0 else 2
            if y % 2 == 1 and x % 4 == (y // 2) % 4:
                shade = 1
            if y % 2 == 0 and (x * 7 + y * 3) % 11 == 0:
                shade = 4
            img.putpixel((x, y), CANVAS[shade])
    # A water stain: a blob shifted one shade down, darker at its rim
    cx, cy = 22, 9
    for y in range(SIZE):
        for x in range(SIZE):
            d = ((x - cx) ** 2 + ((y - cy) * 1.3) ** 2) ** 0.5 + rng.random() * 1.2
            r, g, b = img.getpixel((x, y))
            i = CANVAS.index((r, g, b))
            if d < 5.5:
                img.putpixel((x, y), CANVAS[max(1, i - 1)])
            elif d < 6.6:
                img.putpixel((x, y), CANVAS[1])
    # The patch: rust cloth with a dark stitched border
    x0, y0, w, h = 4, 17, 11, 10
    for y in range(y0, y0 + h):
        for x in range(x0, x0 + w):
            edge = x in (x0, x0 + w - 1) or y in (y0, y0 + h - 1)
            if edge:
                img.putpixel((x, y), CANVAS[0] if (x + y) % 2 == 0 else RUST[0])
            else:
                img.putpixel((x, y), RUST[2] if y % 2 == 0 else RUST[1])
    # Frayed holes in the weave
    for _ in range(6):
        x, y = rng.randrange(SIZE), rng.randrange(SIZE)
        img.putpixel((x, y), CANVAS[0])
    save(img, "tattered_canvas.png")


bone()
canvas()

# The two mats share a pelt border, a stuffed bolster and a woven blanket.
def bedroll(name, ground, wool, seed):
    rng = random.Random(seed)
    img = Image.new("RGB", (SIZE, SIZE))
    ivory = ["#85634a", "#b29168", "#d1b381", "#ead4a4"]
    for y in range(SIZE):
        for x in range(SIZE):
            u = min(x, 31 - x)
            v = abs(y - 19)
            color = ground[2 + (rng.randrange(6) == 0)]
            if y < 10:
                # A stitched pillow with pinched ends.
                color = ivory[1 + (2 <= y <= 6) + (y == 3 and u > 8)]
                if u in (5, 6, 7) or y in (0, 8, 9):
                    color = ground[1 if u == 6 else 0]
                if u == 8 or u == 4:
                    color = wool[3]
            elif u < 5 or y >= 29:
                color = ground[1 if (x + y // 3) % 4 else 3]
                if y == 30 and x % 3:
                    color = ivory[1]
            elif y <= 12 or y >= 26:
                color = wool[1 if y in (10, 28) else 3]
                if y in (11, 27) and x % 4 < 2:
                    color = ivory[2]
            elif u in (5, 6):
                color = wool[1 if u == 5 else 3]
            else:
                radius = 15 - u + v
                if radius <= 6:
                    color = ivory[2] if radius == 6 else wool[2 if radius > 2 else 0]
                    if radius <= 1:
                        color = ivory[3]
                elif abs(u - 8) + v == 2:
                    color = wool[3]
            img.putpixel((x, y), tuple(bytes.fromhex(color[1:])))
    save(img, name)


bedroll("goblin_bedroll.png", ["#493329", "#664633", "#895e3e", "#a2764a"],
        ["#263c3a", "#355651", "#4d7970", "#79a190"], 0xBED1)
bedroll("chieftain_bedroll.png", ["#26222a", "#3b3032", "#514244", "#695956"],
        ["#542736", "#79333a", "#a34a43", "#c66a50"], 0xBED2)
