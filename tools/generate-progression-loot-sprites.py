"""Deterministic generator of the progression overhaul's found items (placeholder art, listed in USER_TODO.md).

Writes, under OpenGLTest/assets/textures/items:
  alloy_crucible, masters_tuyere, sealed_retort   the three station parts found in ruins. One look: aged bronze with
                                                  verdigris in the low places and the same maker's mark (a spoked
                                                  wheel) on each;
  yeti_fur, yeti_claw                             the fur is the hide icon repainted pale, the claw the sandworm fang
                                                  mirrored and repainted slate with an icy tip;
  mummy_wrap                                      a coil of stained linen with a loose tail;
  pharaohs_khopesh, pharaohs_mask                 gold and lapis; the khopesh's blade is bronze with a gold edge.
Shapes are capsules, discs and polygons shaded from fixed ramps by the surface direction; nothing is blended.

Run from the repo root:
    python -I tools/generate-progression-loot-sprites.py           (writes the sprites)
    python -I tools/generate-progression-loot-sprites.py --check   (exit 1 if any file differs)
"""
import math
import os
import sys

from PIL import Image, ImageDraw

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

RELIC = art.ramp("1c1410 3a2a18 5c4420 80622c a88638 d0ac50 f0d888")
VERDIGRIS = art.ramp("1e5a50 3a9080 78c8ac")
WAX = art.ramp("5a0c14 a01c20 d84434 f8846c")
FUR = art.ramp("2c3650 5a6a8c 8a9cb8 b4c4d8 d8e4ee f4fafc")
CLAW = art.ramp("10141e 242c3c 3c4860 5c6c88 8c9cb4 c4e4f4")
LINEN = art.ramp("3a2c1c 7a6644 a8946a ccb88c e6d8b0 f6eed2")
STAIN = art.ramp("5c5a2c 8a8448")
BRONZE = art.ramp("311309 5f3c15 906023 b37b2f cf9c49")
GOLD = art.ramp("3c2408 6e460a 8e5e10 aa7814 dcaa28 f6d250 fff096")
LAPIS = art.ramp("101a54 1c3aa0 2c6ee0 62b0f8")
KOHL = art.rgba("1a1020")

# The maker's mark: a spoked wheel, five texels across.
MARK = (
    ".###.",
    "#.#.#",
    "#####",
    "#.#.#",
    ".###.",
)
LIGHT = (-0.7071, -0.7071)


def blank():
    return Image.new("RGBA", (32, 32), art.CLEAR)


def mark(image, at, color):
    art.stamp(image, MARK, {"#": color}, at)


def patina(image, discs, ink):
    """Turns the painted texels inside each (x, y, radius) disc to verdigris, by the brightness they had."""
    px = image.load()
    for cx, cy, radius in discs:
        for y in range(32):
            for x in range(32):
                if px[x, y][3] == 0 or px[x, y] == ink or (x - cx) ** 2 + (y - cy) ** 2 > radius * radius:
                    continue
                light = art.luma(px[x, y])
                px[x, y] = VERDIGRIS[2 if light > 150 else 1 if light > 90 else 0]


def lit(nx, ny, colors):
    """The ramp swatch of a surface facing (nx, ny): the top-left faces the light."""
    amount = (nx * LIGHT[0] + ny * LIGHT[1] + 1) / 2
    return colors[1 + min(len(colors) - 2, int(amount * (len(colors) - 1)))]


def cone(image, a, b, radius_a, radius_b, colors, bands=()):
    """A tapered tube from a to b, shaded across its width; bands are (from, to, extra radius) collars along it."""
    px = image.load()
    ax, ay, length = b[0] - a[0], b[1] - a[1], ((b[0] - a[0]) ** 2 + (b[1] - a[1]) ** 2) ** 0.5
    ux, uy = ax / length, ay / length
    for y in range(32):
        for x in range(32):
            t = ((x - a[0]) * ux + (y - a[1]) * uy) / length
            if not 0 <= t <= 1:
                continue
            across = (x - a[0]) * -uy + (y - a[1]) * ux
            radius = radius_a + (radius_b - radius_a) * t
            collar = any(start <= t <= end for start, end, _ in bands)
            radius += sum(extra for start, end, extra in bands if start <= t <= end)
            if abs(across) > radius:
                continue
            side = across / radius
            shade = lit(-uy * side, ux * side, colors)
            px[x, y] = colors[min(len(colors) - 1, colors.index(shade) + 1)] if collar else shade


def ball(image, center, radius, colors):
    px = image.load()
    for y in range(32):
        for x in range(32):
            dx, dy = x - center[0], y - center[1]
            distance = (dx * dx + dy * dy) ** 0.5
            if distance <= radius:
                px[x, y] = lit(dx / radius, dy / radius, colors)


def alloy_crucible():
    image = art.recolor(art.load(art.ITEMS, "crucible"), RELIC)
    patina(image, ((8, 24, 3.2), (23, 20, 2.4), (19, 27, 1.8)), RELIC[0])
    mark(image, (13, 17), RELIC[1])
    return image


def masters_tuyere():
    image = blank()
    cone(image, (6, 25), (26, 6), 6.5, 2.4, RELIC, bands=((0.0, 0.1, 1.2), (0.5, 0.58, 1.0), (0.9, 1.0, 0.8)))
    ball(image, (26, 6), 1.3, [RELIC[0]] * 3)   # the bore
    art.outline(image, RELIC[0])
    patina(image, ((14, 22, 2.6), (21, 14, 1.9)), RELIC[0])
    mark(image, (8, 18), RELIC[1])
    return image


def sealed_retort():
    image = blank()
    cone(image, (13, 11), (28, 19), 3.2, 1.4, RELIC, bands=((0.0, 0.12, 0.8),))
    ball(image, (11, 19), 8.2, RELIC)
    ball(image, (28, 19), 2.4, WAX[:3])             # the wax seal on the spout
    ball(image, (16, 10), 2.0, RELIC)            # the stopper of the filling hole
    art.outline(image, RELIC[0])
    patina(image, ((7, 24, 2.8), (15, 25, 2.0)), RELIC[0])
    mark(image, (8, 15), RELIC[1])
    return image


def yeti_claw():
    return art.recolor(art.load(art.ITEMS, "sandworm_fang").transpose(Image.FLIP_LEFT_RIGHT), CLAW)


def mummy_wrap():
    image = blank()
    px = image.load()
    draw = ImageDraw.Draw(image)
    draw.polygon([(11, 21), (29, 23), (29, 28), (11, 26)], fill=LINEN[3])      # the unrolled end, lying flat
    draw.line([(11, 21), (29, 23)], fill=LINEN[5])
    draw.line([(11, 26), (29, 28)], fill=LINEN[1])
    for x in (20, 23, 26):                                                      # its weave
        draw.line([(x, 24), (x, 26)], fill=LINEN[2])
    for x, y in ((29, 24), (29, 26), (28, 28), (29, 28)):                       # its frayed end
        px[x, y] = art.CLEAR
    center, radius = (12, 13), 9.6
    for y in range(32):
        for x in range(32):
            dx, dy = x - center[0], y - center[1]
            distance = (dx * dx + dy * dy) ** 0.5
            if distance > radius:
                continue
            turn = int(distance + 0.5 * dx / max(distance, 1)) % 3   # the coil's turns, slightly off-center
            shade = lit(dx / radius, dy / radius, LINEN)
            px[x, y] = LINEN[1] if turn == 2 and distance > 1.5 else shade
    for cx, cy, r in ((9, 19, 2.4), (17, 10, 1.8)):                             # old stains
        for y in range(32):
            for x in range(32):
                if (x - cx) ** 2 + (y - cy) ** 2 <= r * r and px[x, y][3] > 0:
                    px[x, y] = STAIN[1] if art.luma(px[x, y]) > 150 else STAIN[0]
    return art.outline(image, LINEN[0])


def pharaohs_khopesh():
    """Grip at the bottom left, point at the top right. Measured along that diagonal: a lapis grip, a straight bronze
    shaft, then a broad blade that swings out to the upper left in a shallow curve and hooks back at the tip. The
    outside of the curve is the cutting edge, in gold; the body and the spine are bronze."""
    image = blank()
    px = image.load()
    origin, ux, uy = (4.5, 27.5), 0.7071, -0.7071             # along the weapon; the edge side is (-0.7071, -0.7071)
    grip_end, shaft_end, tip = 7.0, 15.0, 33.0
    for y in range(32):
        for x in range(32):
            rx, ry = x - origin[0], y - origin[1]
            along, out = rx * ux + ry * uy, rx * -0.7071 + ry * -0.7071
            if grip_end <= along < shaft_end:
                if abs(out) <= 1.3:
                    px[x, y] = BRONZE[3] if out > 0.3 else BRONZE[2] if out > -0.6 else BRONZE[1]
                continue
            if not shaft_end <= along <= tip:
                continue
            s = (along - shaft_end) / (tip - shaft_end)
            swing = 3.6 * math.sin(math.pi * s ** 1.25)       # peaks past the middle, then drops faster: the hook
            half = 1.3 + 3.2 * math.sin(math.pi * min(1.0, s * 1.2)) if s < 0.8 else 1.6 * (1 - s) / 0.2 + 0.6
            depth = out - swing                               # positive toward the cutting edge
            if abs(depth) > half:
                continue
            if half - depth < 1.0:
                px[x, y] = GOLD[6]
            elif half - depth < 2.0:
                px[x, y] = GOLD[4]
            elif depth + half < 1.0:
                px[x, y] = BRONZE[1]
            else:
                px[x, y] = BRONZE[3] if depth > -0.3 else BRONZE[2]
    cone(image, (5, 27), (10, 22), 1.7, 1.7, LAPIS)
    for x, y in ((6, 25), (8, 23)):                           # gold bands on the grip
        px[x, y] = GOLD[5]
        px[x + 1, y] = GOLD[3]
    ball(image, (4, 28), 2.0, GOLD)
    cone(image, (8, 19), (12, 23), 1.2, 1.2, GOLD)            # the guard
    return art.outline(image, GOLD[0])


def pharaohs_mask():
    image = blank()
    px = image.load()
    draw = ImageDraw.Draw(image)
    half = [(16, 1), (10, 2), (6, 5), (4, 10), (3, 18), (1, 27), (9, 27), (10, 21), (16, 21)]
    draw.polygon(half + [(31 - x, y) for x, y in reversed(half)], fill=GOLD[4])
    for y in range(32):                                                          # the headcloth's stripes
        for x in range(32):
            if px[x, y][3] == 0:
                continue
            stripe = (y + int(abs(x - 15.5) * 0.5)) % 4
            px[x, y] = (LAPIS[1], LAPIS[2], GOLD[5], GOLD[3])[stripe]
    for y in range(32):                                                          # the face
        for x in range(32):
            dx, dy = (x - 15.5) / 6.6, (y - 13.0) / (8.4 if y < 13 else 9.6)
            if dx * dx + dy * dy > 1:
                continue
            px[x, y] = GOLD[6] if dx < -0.15 and dy < -0.45 else GOLD[5] if dx + dy < 0.35 else GOLD[4] if dx + dy < 1.0 else GOLD[3]
    draw.rectangle([14, 23, 17, 29], fill=LAPIS[1])                              # the beard
    for y in (24, 26, 28):
        draw.line([(14, y), (17, y)], fill=GOLD[4])
    draw.rectangle([15, 30, 16, 30], fill=GOLD[3])
    for side in (0, 1):                                                          # brows, eyes with kohl lines, cheeks
        def mx(x):
            return 31 - x if side else x
        for x in (11, 12, 13, 14):
            px[mx(x), 10] = GOLD[2]
        for x in (11, 12, 13):
            px[mx(x), 12] = KOHL
        px[mx(12), 12] = LAPIS[3]
        px[mx(10), 12] = LAPIS[1]
        px[mx(9), 13] = LAPIS[1]
        px[mx(15), 15] = GOLD[3 if side else 6]
        px[mx(15), 16] = GOLD[3 if side else 6]
        px[mx(14), 17] = GOLD[2]
        px[mx(14), 19] = GOLD[2]
        px[mx(15), 19] = GOLD[1]
    draw.rectangle([15, 2, 16, 5], fill=GOLD[6])                                 # the brow serpent
    px[15, 3] = px[16, 3] = WAX[2]
    return art.outline(image, GOLD[0])


def outputs():
    images = {
        "alloy_crucible": alloy_crucible(),
        "masters_tuyere": masters_tuyere(),
        "sealed_retort": sealed_retort(),
        "yeti_fur": art.recolor(art.load(art.ITEMS, "hide"), FUR),
        "yeti_claw": yeti_claw(),
        "mummy_wrap": mummy_wrap(),
        "pharaohs_khopesh": pharaohs_khopesh(),
        "pharaohs_mask": pharaohs_mask(),
    }
    return [(os.path.join(art.ITEMS, name + ".png"), image) for name, image in images.items()]


if __name__ == "__main__":
    sys.exit(art.run(outputs(), sys.argv))
