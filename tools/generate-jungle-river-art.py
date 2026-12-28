"""Placeholder art of the jungle's river country (docs/agents/biomes.md, "River country"), all 32x32: the drifts' flowers
(fire_lily, river_orchid, blue_ginger), the large-leaved plants (taro, fan_palm_bottom, fan_palm_top), the floating
water_hyacinth with its leaf raft (water_hyacinth_leaves), the fallen log's bark and cut end (mossy_mahogany_log_side over
mahogany_log_side, hollow_mahogany_log_end after hollow_oak_log_end) and the items (taro_root, roasted_taro, orchid_tea
after cloud_tea).

Small fixed palettes with separated ramps, no blends, light from the upper left, every outline the darkest shade of its
own color. Deterministic. Run from the repo root: python tools/generate-jungle-river-art.py. Replace with hand-drawn art,
then delete this script (USER_TODO.md).
"""
import math
import random
from PIL import Image

TEX = "OpenGLTest/assets/textures/"
N = 32


def ramp(*hexes):
    return [tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) + (255,) for h in hexes]


LEAF = ramp("21452b", "2f6135", "447d3c", "629a47", "86b557", "aecb74")
DEEP = ramp("173a30", "22543d", "31704a", "468a55", "66a565", "8fbf80")
STEM = ramp("34552f", "4c7638", "6b9544")
FIRE = ramp("8c2f1f", "b94a22", "dc6b28", "ee8f3b", "f7b75c", "fbdc92")
ORCHID = ramp("6b2450", "93356c", "b94d87", "d673a0", "eaa0bd", "f7ced8")
GINGER = ramp("33306b", "474a93", "6168b5", "838ed0", "abb7e4", "d5dcf3")
HYAC = ramp("4d3a78", "6b52a0", "8d74c0", "b09ad8", "d2c3ec")
GOLD = ramp("c98a2b", "eec250")
MOSS = ramp("2b4224", "3e5c2b", "567835", "749342", "93ab56")
ROOT = ramp("3f2a20", "5d4030", "7d5a40", "9d7753", "bb966b")
FLESH = ramp("a98f86", "cdb7a8", "e6d6c5", "f5ebdd")
CRUST = ramp("4a2817", "6e3d1f", "96592a", "bc7d3c", "daa65a", "f0cd8a")


def tile():
    return Image.new("RGBA", (N, N), (0, 0, 0, 0))


def put(im, x, y, c):
    x, y = int(round(x)), int(round(y))
    if 0 <= x < N and 0 <= y < N:
        im.putpixel((x, y), c)


def curve(im, p0, p1, p2, colors):
    """A stem along a quadratic curve; two colors make it two pixels wide, lit on the left."""
    for i in range(65):
        t = i / 64
        x = (1 - t) ** 2 * p0[0] + 2 * t * (1 - t) * p1[0] + t * t * p2[0]
        y = (1 - t) ** 2 * p0[1] + 2 * t * (1 - t) * p1[1] + t * t * p2[1]
        for k, c in enumerate(colors):
            put(im, x + k, y, c)


def leaf(im, base, tip, width, pal, light=0, full=0.45, rib=True):
    """A blade from base to tip, widest at the share `full` of its length: rimmed in the darkest shade, its upper half lit,
    with side veins and a pale midrib."""
    dx, dy = tip[0] - base[0], tip[1] - base[1]
    length = math.hypot(dx, dy)
    ux, uy = dx / length, dy / length
    # The normal that points up is the lit side
    nx, ny = (-uy, ux) if ux <= 0 else (uy, -ux)
    if ny > 0:
        nx, ny = -nx, -ny
    inside = {}
    for y in range(N):
        for x in range(N):
            rx, ry = x - base[0], y - base[1]
            a = (rx * ux + ry * uy) / length
            if not 0 <= a <= 1:
                continue
            w = width * (math.sin(math.pi * 0.5 * a / full) if a < full
                         else math.cos(math.pi * 0.5 * (a - full) / (1 - full)) ** 0.8)
            s = rx * nx + ry * ny
            if abs(s) <= w:
                inside[x, y] = (a, s, w)
    for (x, y), (a, s, w) in inside.items():
        edge = any((x + i, y + j) not in inside for i, j in ((1, 0), (-1, 0), (0, 1), (0, -1)))
        if edge and width > 1.6:
            c = 0 if s < 0 else 1
        elif rib and abs(s) < 0.6 and a < 0.9:
            c = 4
        else:
            c = 3 if s > 0 else 2
            if int(a * length + abs(s) * 0.9) % 4 == 0:
                c -= 1
            elif s > w * 0.45 and a > 0.3:
                c += 1
        put(im, x, y, pal[max(0, min(len(pal) - 1, c + (light if c else 0)))])


def save(im, name, folder="blocks"):
    im.save(f"{TEX}{folder}/{name}.png")
    print(name, len({p for p in im.get_flattened_data() if p[3]}), "colors")


def rows(im, x, y, art, pal):
    """Pixels from text, one digit a palette index."""
    for j, row in enumerate(art):
        for i, ch in enumerate(row):
            if ch != ".":
                put(im, x + i, y + j, pal[int(ch)])


# ---- Flowers ----
def fire_lily():
    im = tile()
    for base, tip, w in (((14, 31), (5, 19), 1.7), ((17, 31), (27, 20), 1.7), ((15, 31), (10, 15), 1.5),
                         ((17, 31), (21, 17), 1.5), ((14, 31), (2, 26), 1.5), ((18, 31), (30, 27), 1.5)):
        leaf(im, base, tip, w, LEAF, rib=False)
    curve(im, (15, 31), (15, 20), (15, 11), STEM[1:])
    curve(im, (14, 31), (10, 24), (7, 17), STEM[:1] + STEM[1:2])
    curve(im, (17, 31), (22, 25), (24, 16), STEM[:1] + STEM[1:2])
    big = ["..1..2..1..", ".14.153.21.", "1431543132.", "1443553232.", "1443543221.", ".144443221.", ".013433210.",
           "..0133210..", "...01210..."]
    small = [".1..2.1.", "143.5231", "14354321", "14443321", ".144321.", ".013210.", "..0110.."]
    rows(im, 10, 3, big, FIRE)
    rows(im, 3, 11, small, FIRE)
    rows(im, 21, 9, small, FIRE)
    return im


def river_orchid():
    im = tile()
    for base, tip, w in (((15, 31), (4, 25), 2.4), ((16, 31), (28, 26), 2.4), ((15, 31), (8, 20), 2.2),
                         ((17, 31), (24, 21), 2.2)):
        leaf(im, base, tip, w, DEEP)
    curve(im, (15, 30), (11, 12), (22, 5), STEM[:2])
    curve(im, (16, 30), (19, 20), (7, 11), STEM[:1])
    bloom = ["..23..", ".1443.", "245542", "14..31", ".2332.", "..12.."]
    for x, y in ((18, 1), (12, 5), (24, 5), (10, 12), (3, 7), (17, 10)):
        rows(im, x, y, bloom, ORCHID)
        put(im, x + 2, y + 3, GOLD[1])
        put(im, x + 3, y + 3, GOLD[0])
    return im


def blue_ginger():
    im = tile()
    curve(im, (15, 31), (16, 22), (15, 10), STEM[1:])
    for base, tip, w in (((15, 30), (3, 25), 2.6), ((16, 28), (29, 23), 2.6), ((15, 25), (4, 17), 2.4),
                         ((16, 22), (27, 15), 2.4), ((15, 19), (8, 12), 1.8)):
        leaf(im, base, tip, w, LEAF)
    rnd = random.Random(5)
    for j in range(16):
        y = 1 + j
        half = 1.2 + 3.4 * math.sin(math.pi * min(1, (j + 1) / 17) ** 0.8)
        for x in range(N):
            d = x - 15.5
            if abs(d) > half:
                continue
            c = 3 if d < 0 else 2
            petal = (x + 2 * j) % 4
            if petal == 0:
                c -= 1
            elif petal == 2 and j % 3 != 2:
                c += 1 + (rnd.random() < 0.35)
            if abs(d) > half - 1:
                c = 0 if d > 0 else 1
            put(im, x, y, GINGER[min(5, c)])
    return im


# ---- Large leaves ----
def heart(im, cx, cy, r, tilt, light):
    """A broad heart-shaped leaf seen at a slant, its stem joining at the notch and its tip hanging down."""
    cells = {}
    for y in range(N):
        for x in range(N):
            dx, dy = (x - cx) / r, (y - cy) / (r * 1.15)
            dx -= tilt * dy
            top = -0.55 + 0.42 * max(0, 1 - abs(dx) / 0.34)
            wide = 1.0 if dy < 0 else math.cos(min(1, dy) * math.pi / 2) ** 0.75
            if top <= dy <= 1 and abs(dx) <= wide * (1 if dy > -0.3 else math.sqrt(max(0, 1 - ((dy + 0.3) / 0.33) ** 2))):
                cells[x, y] = (dx, dy)
    for (x, y), (dx, dy) in cells.items():
        edge = any((x + i, y + j) not in cells for i, j in ((1, 0), (-1, 0), (0, 1), (0, -1)))
        if edge:
            c = 0 if dx > 0 or dy > 0.3 else 1
        elif abs(dx) < 0.09:
            c = 4
        elif abs((dy + 0.12) - abs(dx) * 0.55) % 0.42 < 0.09:
            c = 4 if dx < 0 else 3
        else:
            c = 3 if dx < 0 else 2
        put(im, x, y, DEEP[max(0, min(5, c + (light if c > 1 else 0)))])


def taro():
    im = tile()
    for x, y, bend in ((7, 14, 9), (25, 13, 23), (16, 7, 16), (4, 24, 8), (27, 24, 23)):
        curve(im, (15 + (x > 16), 31), (bend, 22), (x, y), STEM[:2])
    heart(im, 16, 7, 7, 0, 1)
    heart(im, 7, 15, 6.2, 0.25, 0)
    heart(im, 25, 15, 6.2, -0.25, 0)
    heart(im, 5, 25, 4.4, 0.2, -1)
    heart(im, 27, 25, 4.4, -0.2, -1)
    return im


def fan(im, cx, cy, r, a0, a1, count, light):
    """A pleated fan: narrow blades out of one point, alternately lit, each with a free tip."""
    for k in range(count):
        a = math.radians(a0 + (a1 - a0) * k / (count - 1))
        reach = r * (0.86 + 0.14 * math.sin(math.pi * k / (count - 1)))
        tip = (cx + math.cos(a) * reach, cy - math.sin(a) * reach)
        leaf(im, (cx, cy), tip, 1.5, LEAF, light + (0 if k % 2 else -1), full=0.6, rib=False)
        curve(im, (cx, cy), (cx, cy), (cx + math.cos(a) * reach * 0.8, cy - math.sin(a) * reach * 0.8),
              [LEAF[min(5, 3 + light + k % 2)]])


def fan_palm_bottom():
    im = tile()
    for x, top in ((11, 0), (15, 0), (20, 0)):
        curve(im, (15 + (x - 15) * 0.4, 31), (x, 18), (x, top), STEM[:2])
    curve(im, (14, 31), (8, 26), (7, 20), STEM[:2])
    curve(im, (17, 31), (23, 27), (25, 22), STEM[:2])
    fan(im, 7, 19, 10, 205, 20, 9, -1)
    fan(im, 25, 21, 9, 165, -25, 9, 0)
    for x in range(12, 21):
        for y in range(28 + abs(x - 16) // 2, 32):
            put(im, x, y, ROOT[1 + (x + y) % 3])
    return im


def fan_palm_top():
    im = tile()
    curve(im, (15, 31), (15, 22), (16, 16), STEM[:2])
    curve(im, (11, 31), (10, 27), (8, 23), STEM[:2])
    curve(im, (20, 31), (22, 27), (24, 23), STEM[:2])
    fan(im, 8, 23, 11, 200, 35, 9, -1)
    fan(im, 24, 23, 11, 145, -20, 9, -1)
    fan(im, 16, 16, 15, 185, -5, 13, 0)
    return im


# ---- On the water ----
def water_hyacinth_leaves():
    """The raft from above: round leaves lying over each other, over a gap or two of water."""
    im = tile()
    spots = [(8, 7, 5.6), (22, 6, 5.2), (25, 18, 5.4), (6, 20, 5.2), (13, 27, 4.8), (23, 28, 3.8), (15, 16, 6.2)]
    for n, (cx, cy, r) in enumerate(spots):
        for y in range(N):
            for x in range(N):
                d = math.hypot(x - cx, y - cy)
                if d > r:
                    continue
                # The rib runs from the raft's middle out
                a = math.atan2(cy - 13, cx - 17)
                rib = abs(math.sin(math.atan2(y - cy, x - cx) - a)) * d < 0.7
                c = 0 if d > r - 1 else 4 if rib else 3 if (x - cx) + (y - cy) < -1 else 2
                if c in (2, 3) and int(d * 1.2 + math.atan2(y - cy, x - cx) * 3) % 5 == 0:
                    c -= 1
                put(im, x, y, LEAF[min(5, c + (n == 6 and c > 1))])
    return im


def water_hyacinth():
    im = tile()
    curve(im, (15, 31), (15, 24), (15, 14), STEM[1:])
    for base, tip, w in (((15, 31), (5, 21), 3.0), ((16, 31), (27, 22), 3.0)):
        leaf(im, base, tip, w, LEAF, full=0.7)
    bloom = [".12.21.", "1343431", "2344432", ".23432.", "1322231", ".1...1."]
    for x, y in ((12, 1), (8, 6), (16, 6), (12, 10), (8, 15), (16, 15)):
        rows(im, x, y, bloom, HYAC)
        put(im, x + 3, y + 1, GOLD[1])
        put(im, x + 3, y + 2, GOLD[0])
    return im


# ---- Fallen log ----
def mossy_log_side():
    im = Image.open(TEX + "blocks/mahogany_log_side.png").convert("RGBA")
    rnd = random.Random(21)
    phase = [rnd.random() * math.tau for _ in range(6)]

    def moss(x, y):
        u, v = x / N * math.tau, y / N * math.tau
        return (math.sin(u + phase[0]) * math.cos(v + phase[1]) + 0.7 * math.sin(2 * u + v + phase[2])
                + 0.5 * math.cos(3 * v - u + phase[3]) + 0.35 * math.sin(4 * u + 3 * v + phase[4]))

    for y in range(N):
        for x in range(N):
            m = moss(x, y)
            if m <= 0.15:
                continue
            if moss(x, y + 1) <= 0.15 or moss(x + 1, y) <= 0.15:
                c = 0
            else:
                c = 2 + (m > 0.8) - ((x * 5 + y * 3) % 7 < 2) + (moss(x, y - 1) <= 0.15) + (m > 1.3)
            im.putpixel((x, y), MOSS[max(0, min(4, c))])
    return im


def log_end():
    """hollow_oak_log_end in the mahogany's reds, shade for shade."""
    im = Image.open(TEX + "blocks/hollow_oak_log_end.png").convert("RGBA")
    red = sorted({p for p in Image.open(TEX + "blocks/hollow_mahogany_log_inner.png").convert("RGBA").get_flattened_data()}, key=sum)
    oak = sorted({p for p in im.get_flattened_data() if p[3]}, key=sum)
    for y in range(N):
        for x in range(N):
            p = im.getpixel((x, y))
            if p[3]:
                im.putpixel((x, y), red[round(oak.index(p) * (len(red) - 1) / max(1, len(oak) - 1))])
    return im


# ---- Items ----
def corm(im, pal, cut):
    """A plump tapering corm ringed with leaf scars, a slice off its lower right showing the flesh."""
    cells = {}
    for y in range(N):
        for x in range(N):
            # Along the corm's axis, from the crown at the upper right down to the lower left
            u, v = ((x - 16) - (y - 16)) * 0.7071, ((x - 16) + (y - 16)) * 0.7071
            half = 8.2 * math.sqrt(max(0, 1 - ((u - 1) / 12.5) ** 2)) * (0.86 + 0.14 * u / 12)
            if half > 1.5 and abs(v) <= half:
                cells[x, y] = (u, v, half)
    for (x, y), (u, v, half) in cells.items():
        edge = any((x + i, y + j) not in cells for i, j in ((1, 0), (-1, 0), (0, 1), (0, -1)))
        c = 3 if v < -half * 0.3 else 2 if v < half * 0.45 else 1
        ring = (u + v * v * 0.045 + 20) % 4.2
        if ring < 1:
            c -= 1
        elif ring < 2 and v < 0:
            c += 1
        if edge:
            c = 0
        put(im, x, y, pal[max(0, min(len(pal) - 1, c))])
    for (x, y), (u, v, half) in cells.items():
        d = math.hypot((u - 3) / 5.2, (v - 3.2) / 3.4)
        if cut and d <= 1:
            put(im, x, y, cut[0] if d > 0.8 else cut[2] if (x * 3 + y * 5) % 11 else cut[1] if d > 0.4 else cut[3])


def taro_root():
    im = tile()
    corm(im, ROOT, None)
    for tip in ((26, 1), (30, 5), (22, 2)):
        curve(im, (24, 8), (25, 5), tip, STEM[:2])
    for x, y in ((6, 27), (4, 25), (8, 28)):
        curve(im, (9, 23), (x + 1, y - 2), (x, y), ROOT[1:2])
    return im


def roasted_taro():
    im = tile()
    corm(im, CRUST, FLESH)
    return im


def orchid_tea():
    """The tea cup with a rosy brew, an orchid petal afloat in it."""
    im = Image.open(TEX + "items/cloud_tea.png").convert("RGBA")
    brew = {}
    for y in range(N):
        for x in range(N):
            r, g, b, a = im.getpixel((x, y))
            if a and g > r + 4 and g > b + 12:
                brew[x, y] = r + g + b
    shades = sorted(set(brew.values()))
    for (x, y), v in brew.items():
        k = shades.index(v) / max(1, len(shades) - 1)
        im.putpixel((x, y), (FIRE[1], FIRE[2], FIRE[3], FIRE[4])[round(k * 3)])
    cx = sum(x for x, _ in brew) // len(brew)
    cy = sum(y for _, y in brew) // len(brew)
    rows(im, cx - 2, cy - 1, [".343.", "24542", ".232."], ORCHID)
    return im


for fn in (fire_lily, river_orchid, blue_ginger, taro, fan_palm_bottom, fan_palm_top, water_hyacinth_leaves,
           water_hyacinth):
    save(fn(), fn.__name__)
save(mossy_log_side(), "mossy_mahogany_log_side")
save(log_end(), "hollow_mahogany_log_end")
for fn in (taro_root, roasted_taro, orchid_tea):
    save(fn(), fn.__name__, "items")
