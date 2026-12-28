"""Placeholder art of the wide beaches (docs/agents/biomes.md, "Wide beaches"), all 32x32: the coconut palm's tiles
(coconut_log_side, coconut_log_top, coconut_leaves), its hanging nuts (coconut_husk), the props on the sand
(beach_shells, starfish, driftwood, dried_seaweed, palm_frond, beach_grass, sea_oats) and the two items
(coconut, coconut_half).

Small fixed palettes with separated ramps, no blends, light from the upper left, every outline the darkest shade of its
own color. Deterministic. Run from the repo root: python tools/generate-beach-art.py. Replace with hand-drawn art, then
delete this script (USER_TODO.md).
"""
import math
import random
from PIL import Image

TEX = "OpenGLTest/assets/textures/"
N = 32


def ramp(*hexes):
    return [tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) + (255,) for h in hexes]


BARK = ramp("4a4038", "675a4d", "857664", "a3937c", "bfb096")
HEART = ramp("7d6a50", "a08a67", "bba680", "d2c09b")
FROND = ramp("2c4a30", "3d6636", "55823c", "739c46", "95b456", "b8cb74")
HUSK = ramp("4b3a26", "6a5230", "8a6c3b", "a8894a", "c2a660", "7c8242")
SHELL = ramp("8d5a50", "b57a69", "d39c86", "e6bda4", "f3dcc8")
CREAM = ramp("8a7259", "ad9474", "cbb592", "e2d1b2", "f1e6cf")
STAR = ramp("86402c", "ad5735", "cc7443", "e09459", "edb67e")
DRIFT = ramp("5f564c", "7f7466", "9c9080", "b8ad9b", "d1c8b7")
WEED = ramp("3a3322", "53492c", "6e6138", "8b7d49", "a5985f")
STRAW = ramp("6f6238", "938349", "b5a35c", "d0c07c", "e5d9a3")
GRASS = ramp("48603c", "647d46", "839a54", "a5b56a", "c5cd8a")
SHELL_BROWN = ramp("38241a", "573a26", "775235", "966d47", "b38c60")
FLESH = ramp("b9b7a6", "d9d8c8", "eeeee2", "fbfbf4")


def tile(fill=(0, 0, 0, 0)):
    return Image.new("RGBA", (N, N), fill)


def put(im, x, y, c, wrap=False):
    if wrap:
        x, y = x % N, y % N
    if 0 <= x < N and 0 <= y < N:
        im.putpixel((int(x), int(y)), c)


def line(im, x0, y0, x1, y1, c, wrap=False):
    steps = max(abs(x1 - x0), abs(y1 - y0), 1)
    for i in range(int(steps) + 1):
        t = i / steps
        put(im, round(x0 + (x1 - x0) * t), round(y0 + (y1 - y0) * t), c, wrap)


def save(im, name, folder="blocks"):
    im.save(f"{TEX}{folder}/{name}.png")
    print(name, len({p for p in im.get_flattened_data() if p[3]}), "colors")


# ---- Coconut palm ----
def log_side():
    """A gray trunk ringed with uneven leaf scars over a faint vertical fiber."""
    rnd = random.Random(11)
    im = tile()
    fiber = [rnd.choice((2, 2, 3, 3, 2, 1)) for _ in range(N)]
    for y in range(N):
        for x in range(N):
            s = fiber[x]
            if rnd.random() < 0.12:
                s = min(3, s + 1)
            im.putpixel((x, y), BARK[s])
    for y0 in (2, 8, 13, 19, 24, 29):
        phase = rnd.random() * math.tau
        for x in range(N):
            y = y0 + round(0.9 * math.sin(x / N * math.tau + phase))
            put(im, x, y, BARK[0] if (x * 7 + y0) % 11 else BARK[1], True)
            put(im, x, y + 1, BARK[4] if (x + y0) % 5 < 3 else BARK[3], True)
            put(im, x, y - 1, BARK[1] if (x * 3 + y0) % 7 < 4 else BARK[2], True)
    return im


def log_top():
    rnd = random.Random(12)
    im = tile()
    for y in range(N):
        for x in range(N):
            r = math.hypot(x - 15.5, y - 15.5)
            if r > 14.2 or x in (0, 31) or y in (0, 31):
                c = BARK[0] if (x + y) % 3 == 0 else BARK[1]
            elif r > 12.9:
                c = BARK[2]
            else:
                c = HEART[2] if int(r / 2.2) % 2 else HEART[3]
                if rnd.random() < 0.12 + r * 0.012:
                    c = HEART[0] if rnd.random() < 0.4 else HEART[1]
            im.putpixel((x, y), c)
    return im


def leaves():
    """Feathered fronds crossing at slants: a midrib with a comb of narrow leaflets swept back off both sides, over a
    shadowed layer with small gaps of sky."""
    im = tile()

    def frond(x0, y0, angle, length, width, light):
        dx, dy = math.cos(angle), math.sin(angle)
        for i in range(0, length, 2):
            rx, ry = x0 + dx * i, y0 + dy * i
            reach = min(width, 2 + (length - i) * 0.6)
            for side in (-1, 1):
                a = angle + side * 1.05
                lx, ly = math.cos(a), math.sin(a)
                lit = 1 if ly < 0 else 0
                k = 1.0
                while k < reach:
                    s = light + lit - (k > reach - 2)
                    put(im, round(rx + lx * k), round(ry + ly * k + k * k * 0.04), FROND[max(0, min(5, s))], True)
                    k += 0.7
        for i in range(length + 1):
            put(im, round(x0 + dx * i), round(y0 + dy * i), FROND[min(5, light + 2)], True)

    for x, y, a in ((0, 4, 0.5), (16, 0, 2.5), (8, 20, -0.4), (30, 24, 2.8), (20, 12, 1.2), (4, 12, 1.9),
                    (26, 4, 1.0), (12, 28, 0.2)):
        frond(x, y, a, 22, 7, 0)
    for x, y, a in ((2, 9, -0.55), (30, 13, 2.55), (14, 31, -0.75), (22, 21, 0.45)):
        frond(x, y, a, 19, 8, 1)
    for x, y, a in ((6, 3, 0.6), (27, 25, 3.75), (3, 27, -0.5)):
        frond(x, y, a, 17, 7, 2)
    return im


def husk():
    """Fibrous husk: lengthwise streaks from a green crown to a brown foot."""
    rnd = random.Random(14)
    im = tile()
    streak = [rnd.choice((2, 3, 3, 4, 2, 1)) for _ in range(N)]
    for y in range(N):
        for x in range(N):
            s = streak[x]
            if rnd.random() < 0.18:
                s = max(1, s - 1)
            c = HUSK[s]
            if (y % 16) < 4 + (x * 5) % 4 and s >= 3:
                c = HUSK[5]
            im.putpixel((x, y), c)
    return im


# ---- Props ----
def shells():
    """Four 16-texel fields the shell models crop: ribbed pink (top left), banded cream (top right), a smooth pink lip
    (bottom left), brown-spotted cream (bottom right)."""
    im = tile()
    for y in range(16):
        for x in range(16):
            s = [1, 3, 4, 3][x % 4]
            if y % 5 == 4:
                s = max(0, s - 1)
            im.putpixel((x, y), SHELL[s])
            s = [3, 4, 3, 2][(y + x // 5) % 4]
            im.putpixel((16 + x, y), CREAM[s] if (y + x // 5) % 8 != 3 else SHELL[1])
            im.putpixel((x, 16 + y), SHELL[2 + (y // 5 + (x > 9)) % 3])
            s = 3 + ((x + y) % 5 == 0) - ((x * 3 + y) % 7 == 0)
            im.putpixel((16 + x, 16 + y), CREAM[s])
    for x, y in ((18, 18), (24, 17), (29, 20), (21, 23), (27, 25), (17, 27), (23, 29), (30, 30)):
        put(im, x, y, CREAM[0])
        put(im, x + 1, y, CREAM[1])
        put(im, x, y + 1, CREAM[1])
    return im


def starfish():
    """Warm hide lit along the middle column of each 8-texel field, dotted with pale tubercles."""
    im = tile()
    for y in range(N):
        for x in range(N):
            u = x % 8
            s = [0, 1, 2, 3, 3, 2, 1, 1][u]
            if (y * 5 + x) % 9 == 0:
                s = max(0, s - 1)
            im.putpixel((x, y), STAR[s])
    for y in range(1, N, 4):
        for x0 in range(0, N, 8):
            put(im, x0 + 3 + (y // 4) % 2, y, STAR[4])
            if y % 8 == 5:
                put(im, x0 + 6, y, STAR[3])
    return im


def driftwood():
    """Bleached grain running along u, with a few checks and knots."""
    rnd = random.Random(16)
    im = tile()
    rows = [rnd.choice((2, 3, 3, 4, 2, 1, 3)) for _ in range(N)]
    for y in range(N):
        for x in range(N):
            s = rows[(y + round(1.2 * math.sin(x / N * math.tau * 2))) % N]
            if rnd.random() < 0.07:
                s = max(1, s - 1)
            im.putpixel((x, y), DRIFT[s])
    for _ in range(9):
        x, y, n = rnd.randrange(N), rnd.randrange(N), rnd.randrange(4, 9)
        for i in range(n):
            put(im, x + i, y, DRIFT[0], True)
            put(im, x + i, y + 1, DRIFT[4], True)
    for x, y in ((8, 7), (23, 20)):
        for dx, dy, s in ((0, 0, 0), (1, 0, 1), (-1, 0, 1), (0, 1, 1), (0, -1, 1), (2, 0, 3), (-2, 0, 3)):
            put(im, x + dx, y + dy, DRIFT[s], True)
    return im


def seaweed():
    """A tangle of dried kelp ribbons seen from above."""
    rnd = random.Random(17)
    im = tile()
    for layer, count in ((0, 9), (1, 8), (2, 7)):
        for _ in range(count):
            a = rnd.random() * math.tau
            r = rnd.random() * 7
            x, y = 15.5 + math.cos(a) * r, 15.5 + math.sin(a) * r
            h = rnd.random() * math.tau
            for i in range(rnd.randrange(9, 16)):
                if math.hypot(x - 15.5, y - 15.5) > 14.5:
                    break
                put(im, x, y, WEED[layer + 1])
                put(im, x, y + 1, WEED[layer])
                if i % 4 == 1 and layer == 2:
                    put(im, x, y, WEED[4])
                x, y = x + math.cos(h), y + math.sin(h)
                h += rnd.uniform(-0.5, 0.5)
    return im


def frond():
    """A fallen frond from above: the rib up the middle, dry leaflets swept toward the tip (the top edge)."""
    im = tile()
    for y in range(3, 30):
        reach = min(13, 2 + (y - 2) * 0.75, 2 + (31 - y) * 1.6)
        if y % 3 == 2:
            continue
        for side in (-1, 1):
            for k in range(1, int(reach) - (y % 6 == 0)):
                if k > 5 and y % 3 == 1:
                    continue
                s = (3 if side < 0 else 2) - (y % 3) - (1 if k > reach - 3 else 0) + (k < 4)
                put(im, 15.5 + side * (k + 0.5), y - k * 0.55, STRAW[max(0, min(4, s))])
    for y in range(1, 32):
        put(im, 15, y, STRAW[4])
        put(im, 16, y, STRAW[1])
    return im


def blade(im, x, lean, height, pal, shade):
    for i in range(height):
        t = i / height
        px = x + lean * t * t
        put(im, px, N - 1 - i, pal[min(4, shade + (t > 0.45) + (t > 0.8))])
        if t < 0.45:
            put(im, px + 1, N - 1 - i, pal[max(0, shade - 1)])


def beach_grass():
    rnd = random.Random(18)
    im = tile()
    for i in range(17):
        x = 7 + rnd.random() * 18
        blade(im, x, (x - 16) * 0.75 + rnd.uniform(-3, 3), rnd.randrange(11, 23), GRASS, i % 3)
    return im


def sea_oats():
    rnd = random.Random(19)
    im = tile()
    for i in range(10):
        x = 9 + rnd.random() * 13
        blade(im, x, (x - 16) * 0.9 + rnd.uniform(-3, 3), rnd.randrange(9, 16), GRASS, i % 3)
    for x, lean, height in ((13, -6, 27), (16, 1, 30), (19, 7, 26), (17, 4, 22)):
        blade(im, x, lean, height, STRAW, 1)
        for k in range(9):
            t = 1 - k / height
            px = x + lean * t * t
            y = N - height + k
            side = -1 if k % 2 else 1
            put(im, px, y, STRAW[4 if k % 2 else 3])
            put(im, px + side, y + 1, STRAW[3])
            put(im, px + side * 2, y + 2, STRAW[1])
    return im


# ---- Items ----
def disc(cx, cy, rx, ry):
    for y in range(N):
        for x in range(N):
            u, v = (x - cx) / rx, (y - cy) / ry
            if u * u + v * v <= 1:
                yield x, y, u, v


def coconut():
    """A round husked nut, its fiber following the form to the three eyes near the top."""
    rnd = random.Random(20)
    im = tile()
    body = {(x, y) for x, y, _, _ in disc(15.5, 16.5, 11.6, 12)}
    for x, y, u, v in disc(15.5, 16.5, 11.6, 12):
        z = math.sqrt(max(0, 1 - u * u - v * v))
        light = -0.5 * u - 0.6 * v + 0.62 * z
        s = 1 + (light > 0.12) + (light > 0.52) + (light > 0.86)
        # Fibers fan out from the eyes
        angle = math.atan2(y - 7, x - 13)
        if int(angle * 9 + 20) % 3 == 0 and rnd.random() < 0.75:
            s -= 1
        if any((x + dx, y + dy) not in body for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
            s = 0
        im.putpixel((x, y), SHELL_BROWN[max(0, s)])
    for x, y in ((11, 9), (16, 8), (14, 12)):
        for dx, dy in ((0, 0), (1, 0), (0, 1), (1, 1)):
            put(im, x + dx, y + dy, SHELL_BROWN[0])
        put(im, x + 1, y + 2, SHELL_BROWN[4])
    for x, y in ((5, 24), (26, 22), (22, 27)):
        put(im, x, y, SHELL_BROWN[1])
    return im


def coconut_half():
    """The nut split open: white flesh round a hollow in shadow, the shell's bowl under it."""
    im = tile()
    bowl = {}
    for x, y, u, v in disc(15.5, 15, 12.4, 12):
        if y >= 13:
            bowl[x, y] = 1 + (-0.6 * u - 0.4 * v > -0.1) + (-0.6 * u - 0.4 * v > 0.18) - ((x * 3 + y) % 7 == 0)
    for (x, y), s in bowl.items():
        edge = any((x + dx, y + dy) not in bowl for dx, dy in ((1, 0), (-1, 0), (0, 1)))
        im.putpixel((x, y), SHELL_BROWN[0 if edge else max(1, s)])
    for x, y, u, v in disc(15.5, 13, 12.4, 6.6):
        im.putpixel((x, y), SHELL_BROWN[3 if v < 0 and u < 0.3 else 1])
    for x, y, u, v in disc(15.5, 13, 11, 5.4):
        im.putpixel((x, y), FLESH[3 if u + v < 0.4 else 2])
    for x, y, u, v in disc(15.5, 13.4, 7.8, 3.4):
        im.putpixel((x, y), FLESH[0 if v < -0.2 else 1])
    for x in range(11, 17):
        put(im, x, 15, FLESH[2])
    return im


if __name__ == "__main__":
    for name, draw in (("coconut_log_side", log_side), ("coconut_log_top", log_top), ("coconut_leaves", leaves),
                       ("coconut_husk", husk), ("beach_shells", shells), ("starfish", starfish),
                       ("driftwood", driftwood), ("dried_seaweed", seaweed), ("palm_frond", frond),
                       ("beach_grass", beach_grass), ("sea_oats", sea_oats)):
        save(draw(), name)
    save(coconut(), "coconut", "items")
    save(coconut_half(), "coconut_half", "items")
