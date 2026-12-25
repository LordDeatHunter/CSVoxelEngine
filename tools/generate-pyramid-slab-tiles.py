"""The slab that seals a pyramid's burial chamber for the pharaoh's fight: a winged scarab under the sun, cut in relief over
three by three blocks. Draws the whole 96x96 picture once (its left half mirrored onto its right, lit from straight above so
the mirrored half is lit alike) and cuts it into the middle column's and the right column's tiles; the left column shows the
right one's tiles mirrored (assets/models/block/pyramid_slab_near.json and pyramid_slab_far.json).

    python -I tools/generate-pyramid-slab-tiles.py

Writes assets/textures/blocks/pyramid_slab_{middle,edge}{_low,,_high}.png."""
import math
import os
import random

from PIL import Image

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures", "blocks")
SIZE = 96
# The pyramid's own colors (pyramid_bricks_carved, pyramid_tiles, pyramid_seal), dark to light
STONE = [(118, 98, 62), (150, 128, 88), (176, 158, 114), (193, 180, 140), (206, 194, 154), (217, 204, 164), (230, 217, 179)]
LAPIS = [(30, 46, 92), (30, 46, 92), (42, 66, 118), (42, 66, 118), (63, 95, 150), (92, 126, 174), (92, 126, 174)]
GOLD = [(120, 82, 16), (150, 106, 26), (170, 120, 20), (198, 150, 44), (198, 150, 44), (232, 194, 84), (232, 194, 84)]
RED = [(96, 46, 34), (96, 46, 34), (126, 60, 42), (126, 60, 42), (156, 74, 52), (178, 98, 72), (178, 98, 72)]

height = [[0.0] * SIZE for _ in range(SIZE)]
paint = [[STONE] * SIZE for _ in range(SIZE)]


def put(x, y, h, ramp=None):
    if 0 <= x < SIZE // 2 and 0 <= y < SIZE:
        height[y][x] = h
        if ramp:
            paint[y][x] = ramp


def shape(test, h, ramp=None, x0=0, y0=0, x1=SIZE // 2, y1=SIZE):
    for y in range(y0, y1):
        for x in range(x0, x1):
            value = test(x + 0.5, y + 0.5)
            if value is not None and value is not False:
                put(x, y, h if value is True else h + value, ramp)


def ellipse(cx, cy, rx, ry, dome):
    def test(x, y):
        d = ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2
        return dome * math.sqrt(1 - d) if d <= 1 else None
    return test


C = SIZE / 2  # the axis
# The slab's face: a raised rim, then a sunk field
shape(lambda x, y: True, 3)
shape(lambda x, y: 4 <= x and 4 <= y <= 92, 1.2)
shape(lambda x, y: (6 <= x and 6 <= y <= 90) and not (8 <= x and 8 <= y <= 88), 2.2)

# The wing: three tiers of feathers fanning from the shoulder, each feather a ridge
SHOULDER = (C - 7, 41)
for tier, (r0, r1, ramp, feathers) in enumerate([(24, 36.5, LAPIS, 10), (15, 26, RED, 8), (0, 17, GOLD, 5)]):
    a0, a1 = math.radians(158), math.radians(229)  # from below the horizontal round to over it (y runs down)

    def feather(x, y, r0=r0, r1=r1, feathers=feathers):
        # Wings are wider than they are tall
        dx, dy = (x - SHOULDER[0]), (y - SHOULDER[1]) * 1.22
        r = math.hypot(dx, dy)
        a = math.atan2(-dy, dx) % (2 * math.pi)
        a = 2 * math.pi - a
        if not a0 <= a <= a1:
            return None
        t = (a - a0) / (a1 - a0) * feathers
        f = t - math.floor(t)
        tip = r1 - 3.2 * (2 * f - 1) ** 2
        if not r0 <= r <= tip:
            return None
        return 1.5 * (1 - (2 * f - 1) ** 2) if 0.1 < f < 0.94 else -1.4
    shape(feather, 3.2 + tier * 0.5, ramp)

# Legs: the front pair up to the sun, the hind pair down to the ring
def limb(points, width, h, ramp=None):
    for (ax, ay), (bx, by) in zip(points, points[1:]):
        length = math.hypot(bx - ax, by - ay)

        def test(x, y):
            t = max(0, min(1, ((x - ax) * (bx - ax) + (y - ay) * (by - ay)) / length ** 2))
            return math.hypot(x - ax - t * (bx - ax), y - ay - t * (by - ay)) <= width
        shape(test, h, ramp)


limb([(C - 7, 35), (C - 13, 30), (C - 10, 21)], 1.3, 4, GOLD)
limb([(C - 8, 57), (C - 14, 62), (C - 9, 70)], 1.3, 4, GOLD)
# The sun, a disc in a sunk ring
shape(ellipse(C, 18, 11, 11, 0), 0.4)
shape(ellipse(C, 18, 9, 9, 2.4), 3.4, GOLD)
shape(lambda x, y: 5 <= math.hypot(x - C, y - 18) <= 6.1, 3.4, GOLD)
# The scarab: wing cases, breast, head
shape(ellipse(C, 51, 12, 15, 0), 0.6)
shape(ellipse(C, 51, 10.6, 13.6, 3), 4, LAPIS)
shape(lambda x, y: x > C - 1.2 and 42 < y < 65, 2.4, LAPIS)
for ridge in (4.2, 7.4):
    shape(lambda x, y: abs(x - (C - ridge)) < 0.6 and abs(y - 53) < 10 - ridge * 0.4, 5.2, LAPIS)
shape(ellipse(C, 38.5, 9.4, 5.6, 2), 5, GOLD)
shape(lambda x, y: 37 < y < 38.2 and x > C - 7, 4.6, GOLD)
shape(ellipse(C, 32.5, 5.4, 4, 1.6), 5, LAPIS)
# The ring of eternity it stands on
shape(ellipse(C, 74, 7, 6, 0), 4.4, GOLD)
shape(ellipse(C, 74, 3.6, 2.8, 0), 0.8)
shape(lambda x, y: x > C - 9 and 80 <= y < 82.5, 4.4, GOLD)
# Papyrus reeds in the corners below the wings
for stem, top in ((17, 70), (24, 66), (31, 72)):
    shape(lambda x, y: abs(x - stem) < 1.05 and top + 5 < y < 86, 3.6, RED)
    shape(lambda x, y: top <= y <= top + 6 and abs(x - stem) <= 3.4 - (y - top) * 0.45, 3.6, LAPIS if stem != 24 else RED)
shape(lambda x, y: 11 < x < C - 11 and 85.4 < y < 87.4, 4, GOLD)
# Stars over the wings
for sx, sy in ((14, 14), (24, 19), (31, 12)):
    shape(lambda x, y: abs(x - sx - 0.5) + abs(y - sy - 0.5) <= 1.6, 3.4, GOLD)

random.seed(0x51AB)
# Where the paint has flaked off the stone: small patches, more of them toward the feet
flakes = set()
for _ in range(64):
    fx, fy = random.randrange(8, SIZE // 2), int(SIZE * random.random() ** 0.7)
    for _ in range(random.randrange(3, 9)):
        flakes.add((fx, fy))
        fx, fy = fx + random.choice((-1, 0, 1)), fy + random.choice((-1, 0, 1))
image = Image.new("RGBA", (SIZE, SIZE))
pixels = image.load()
for y in range(SIZE):
    for x in range(SIZE // 2):
        here = height[y][x]
        above = height[y - 1][x] if y > 0 else here
        below = height[y + 1][x] if y < SIZE - 1 else here
        ramp = STONE if (x, y) in flakes else paint[y][x]
        # Lit from above: an edge facing up is bright, one facing down dark, the cell under a tall edge in its shade
        slope = (here - above) * 0.55 + (here - below) * -0.5
        beside = height[y][x - 1] if x > 0 else here
        level = 3.1 + slope + min(0, here - beside) * 0.35 + (0.7 if here > 2.8 else 0)
        if ramp is STONE:
            level += random.choice((-0.6, 0, 0, 0, 0, 0, 0, 0, 0.5))
        color = ramp[max(0, min(len(ramp) - 1, round(level)))]
        pixels[x, y] = pixels[SIZE - 1 - x, y] = (*color, 255)

# Its lower edge is worn
for x in range(SIZE // 2):
    if random.random() < 0.3:
        pixels[x, SIZE - 1] = pixels[SIZE - 1 - x, SIZE - 1] = (*STONE[0], 255)

for column, x in (("middle", 32), ("edge", 64)):
    for row, y in (("_high", 0), ("", 32), ("_low", 64)):
        image.crop((x, y, x + 32, y + 32)).save(os.path.join(OUT, f"pyramid_slab_{column}{row}.png"))
if os.environ.get("PREVIEW"):
    image.resize((768, 768), 0).save(os.environ["PREVIEW"])
