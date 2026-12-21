"""Placeholder tiles for the Dynamic ground cover (USER_TODO.md "Ground cover"): the poppy, buttercup and
cornflower clumps, the two-tall sunflower and the gray (grass-tinted) cliff vine. 32x32, a small fixed
palette per tile with separated ramps and no blends. Deterministic: rerunning rewrites the same pixels.

Run from the repo root:  python tools/generate-ground-cover-art.py
"""
import random
from PIL import Image

OUT = "OpenGLTest/assets/textures/blocks/"
SIZE = 32

STEM = [(34, 84, 46), (58, 128, 52), (104, 178, 66), (160, 214, 92)]


def new():
    return Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))


def put(im, x, y, c):
    if 0 <= x < SIZE and 0 <= y < SIZE:
        im.putpixel((x, y), c + (255,) if len(c) == 3 else c)


def stem(im, x, y0, y1, lean=0):
    """A two-pixel stem from y0 (top) down to y1, its lit side right, drifting by lean pixels."""
    n = max(1, y1 - y0)
    for y in range(y0, y1 + 1):
        dx = round(lean * (y1 - y) / n)
        put(im, x + dx, y, STEM[1])
        put(im, x + dx + 1, y, STEM[2])


def leaf(im, x, y, direction, length=4):
    """A small leaf leaving a stem at (x, y) toward direction (-1 left, 1 right), rising as it goes."""
    for i in range(length):
        lx = x + direction * (i + 1)
        ly = y - i // 2
        put(im, lx, ly, STEM[2] if i < length - 1 else STEM[3])
        put(im, lx, ly + 1, STEM[0] if i < length - 1 else STEM[1])


def blossom(im, cx, cy, ramp, center):
    """A five-pixel-wide round head: dark rim, mid body, a light upper-left, a dark center pip."""
    dark, mid, light, high = ramp
    shape = [
        "..ddd..",
        ".dmmmd.",
        "dmlhmmd",
        "dmhcmmd",
        "dmmmmmd",
        ".dmmmd.",
        "..ddd..",
    ]
    for j, row in enumerate(shape):
        for i, ch in enumerate(row):
            if ch == ".":
                continue
            c = {"d": dark, "m": mid, "l": light, "h": high, "c": center}[ch]
            put(im, cx - 3 + i, cy - 3 + j, c)


def flower_clump(ramp, center, seed):
    """Three to four heads on leaning stems over a tuft of leaves: a little clump, not a lone flower."""
    rng = random.Random(seed)
    im = new()
    heads = [(9, 11, -1), (17, 6, 0), (24, 13, 1)]
    for hx, hy, lean in heads:
        stem(im, hx, hy + 3, 31, lean=-lean * 2)
    for hx, hy, lean in heads:
        leaf(im, hx - lean * 2 + (1 if lean >= 0 else 0), rng.randint(20, 25), 1 if lean >= 0 else -1, 3 + rng.randint(0, 2))
    for hx, hy, _ in heads:
        blossom(im, hx, hy, ramp, center)
    # A few base leaves
    for x, y, d in [(7, 29, -1), (15, 30, 1), (21, 29, -1), (26, 30, 1)]:
        leaf(im, x, y, d, 3)
    return im


def sunflower_top():
    im = new()
    petal = [(196, 128, 16), (240, 182, 28), (255, 222, 70), (255, 244, 150)]
    disc = [(64, 36, 18), (104, 62, 26), (146, 94, 38)]
    stem(im, 15, 22, 31)
    leaf(im, 16, 28, 1, 5)
    cx, cy = 16, 13
    for y in range(SIZE):
        for x in range(SIZE):
            d2 = (x - cx + 0.5) ** 2 + (y - cy + 0.5) ** 2
            if d2 <= 8.5 ** 2 and d2 > 4.5 ** 2:
                # Petal ring: a petal every 30 degrees reads as a ragged rim
                import math
                a = math.atan2(y - cy + 0.5, x - cx + 0.5)
                tip = 6.6 + 1.9 * abs(math.cos(a * 6))
                if d2 > tip ** 2:
                    continue
                shade = 1 if (x + y) % 5 == 0 else 2
                if y < cy - 3 and x < cx:
                    shade = 3
                if d2 > (tip - 1.2) ** 2 or y > cy + 6:
                    shade = 0 if y > cy else 1
                put(im, x, y, petal[shade])
            elif d2 <= 4.5 ** 2:
                shade = 1
                if (x * 3 + y * 5) % 4 == 0:
                    shade = 0
                if d2 <= 1.8 ** 2 and (x + y) % 2 == 0:
                    shade = 2
                if d2 > 3.8 ** 2:
                    shade = 0
                put(im, x, y, disc[shade])
    return im


def sunflower_bottom():
    im = new()
    stem(im, 15, 0, 31)
    # Broad pointed leaves: a lens shape, dark underside, lit upper edge
    for y, d, n in [(9, -1, 8), (17, 1, 8), (25, -1, 7)]:
        x0 = 15 if d < 0 else 16
        for i in range(n):
            lx = x0 + d * (i + 1)
            half = min(i + 1, n - i) // 2
            rise = i // 3
            for j in range(-half, half + 1):
                c = STEM[1]
                if j == -half:
                    c = STEM[3] if i > n // 2 else STEM[2]
                elif j == half:
                    c = STEM[0]
                put(im, lx, y - rise + j, c)
    return im


def cliff_vine():
    """A curtain of hanging strands, each a dark stem with offset leaf clusters, in four grays (mean near 98,
    the tint tiles' convention)."""
    rng = random.Random(7)
    grays = [(56, 56, 56), (88, 88, 88), (124, 124, 124), (164, 164, 164)]
    im = new()
    for sx in [1, 6, 11, 16, 21, 26, 30]:
        bottom = rng.randint(14, 31)
        x = sx + rng.randint(-1, 1)
        for y in range(0, bottom + 1):
            if rng.random() < 0.2:
                x += rng.choice([-1, 1])
            put(im, x, y, grays[0])
            if (y + sx) % 4 == 0:
                side = 1 if (y // 3 + sx) % 2 == 0 else -1
                lx = x + side
                put(im, lx, y, grays[2])
                put(im, lx + side, y, grays[1])
                put(im, lx, y + 1, grays[1])
                put(im, lx + side, y - 1, grays[3])
                put(im, lx + side, y + 1, grays[2])
                put(im, lx + 2 * side, y, grays[1])
                put(im, lx + 2 * side, y + 1, grays[0])
                put(im, lx + 2 * side, y + 2, grays[1])
    return im


def main():
    poppy = [(150, 30, 28), (214, 62, 40), (246, 112, 66), (255, 168, 112)]
    buttercup = [(184, 128, 18), (236, 192, 36), (255, 228, 88), (255, 246, 168)]
    cornflower = [(42, 58, 150), (72, 108, 222), (124, 162, 252), (196, 214, 255)]
    flower_clump(poppy, (64, 24, 20), 1).save(OUT + "poppy.png")
    flower_clump(buttercup, (196, 104, 16), 2).save(OUT + "buttercup.png")
    flower_clump(cornflower, (40, 24, 70), 3).save(OUT + "cornflower.png")
    sunflower_top().save(OUT + "sunflower_top.png")
    sunflower_bottom().save(OUT + "sunflower_bottom.png")
    cliff_vine().save(OUT + "cliff_vine.png")


if __name__ == "__main__":
    main()
