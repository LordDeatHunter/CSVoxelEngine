"""The pictures of the Lost Garden's murals, dials and plinths, and the blossoms the puzzles' plants wear, painted for
generate-garden-puzzle-art.py (a library: running it writes nothing).

A picture is a Relief of 32x32 texels: shapes laid over each other, each with its own height. Every texel takes one shade of
its shape's ramp from how its surface faces a light at the upper left, a shape drops a hard shadow on what lies under its
lower right edge, and each gets an outline of its own darkest shade. No blends: the ramps are all the colors there are.
"""
import importlib.util
import math
from pathlib import Path

import numpy as np
from PIL import Image

_spec = importlib.util.spec_from_file_location("garden_greens", Path(__file__).resolve().parent / "garden_greens.py")
greens = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(greens)

N = 32
LIGHT = np.array([-0.50, -0.62, 0.60])
YY, XX = np.mgrid[0:N, 0:N] + 0.5


ramp = greens.ramp


# Every ramp runs dark to light, its hue leaning cold in the shadow and warm in the light
RED = ramp("4f1a28 702133 a32b37 c63937 e3513c ff9970")
YELLOW = ramp("8a4316 bd7119 db9420 efb829 f8d542 fff3a2")
BLUE = ramp("2c2c62 383f8c 4054aa 496ed1 83b1f6 b3d5ff")
WHITE = ramp("555c78 828aa6 abb4c8 cfd7e2 ebeff2 ffffff")
VIOLET = ramp("33214e 522c77 783fa0 995bc2 be8be2 eac6fa")
ORANGE = ramp("7a3218 a94a1c d0661f ea8c30 f6b44e ffdf94")
PINK = ramp("5f2348 91395f bd5b80 dc85a0 f2b0bd ffdcdc")
GREEN = greens.bush(0, 1, 2, 3, 4, 5)
CLOVER = ramp("29462e 396037 4d7a3d 6a9648 8cb45a b6d079")
GOLD = ramp("6b3812 9b5a1c c98a2a e9b53e f8d868 fff3b4")
BROWN = ramp("3a2016 5a3320 7a4a2b 9a6539 ba844c dcab6c")
CREAM = ramp("5c4630 8a6e4a b69a6c dcc496 f2e2bc fffaea")
STONE = ramp("262e34 3e4a4e 5c6a6a 7e8c86 a4b0a4 ccd4c4")
STEEL = ramp("28323e 465464 6c7e8e 9aaab6 c8d4da f4fafa")
CYAN = ramp("0c3a58 145c80 2088ac 3cb4d0 7cdcea ccfaff")
EARTH = ramp("2e1f16 4a3323 6b4c31 8a6641 ab8455 cda874")
SEED = ramp("22100c 3a1e12 58301a 7c4822 a4682c d49440")


class Relief:
    def __init__(self):
        self.ramps = [[None] * N for _ in range(N)]
        self.shade = np.zeros((N, N), int)

    def lay(self, mask, height, colors, lift=0.0, shadow=1):
        """Lays a shape: where mask holds, its height map lit; lift brightens it all, shadow is how many shades the texels
        under its lower right edge lose."""
        gy, gx = np.gradient(height)
        length = np.sqrt(gx ** 2 + gy ** 2 + 1)
        lit = (-gx * LIGHT[0] - gy * LIGHT[1] + LIGHT[2]) / length
        steps = np.clip(np.floor((lit + 0.42 + lift) / 1.42 * len(colors)), 0, len(colors) - 1).astype(int)
        if shadow:
            under = np.zeros_like(mask)
            under[1:, 1:] |= mask[:-1, :-1]
            under[:, 1:] |= mask[:, :-1]
            under[1:, :] |= mask[:-1, :]
            under &= ~mask
            self.shade[under] = np.maximum(0, self.shade[under] - shadow)
        for y, x in zip(*np.nonzero(mask)):
            self.ramps[y][x] = colors
            self.shade[y, x] = steps[y, x]

    def dot(self, x, y, colors, shade):
        x, y = int(math.floor(x)), int(math.floor(y))
        if 0 <= x < N and 0 <= y < N:
            self.ramps[y][x] = colors
            self.shade[y, x] = shade

    # ---- shapes ----

    def ball(self, cx, cy, rx, ry=None, colors=GOLD, bulge=1.0, angle=0.0, lift=0.0, shadow=1, clip=None):
        ry = ry or rx
        dx, dy = XX - cx, YY - cy
        u = (dx * math.cos(angle) + dy * math.sin(angle)) / rx
        v = (-dx * math.sin(angle) + dy * math.cos(angle)) / ry
        r2 = u * u + v * v
        mask = r2 <= 1
        if clip is not None:
            mask &= clip
        self.lay(mask, np.sqrt(np.maximum(0.04, 1.04 - r2)) * min(rx, ry) * bulge, colors, lift, shadow)

    def petal(self, cx, cy, angle, length, width, colors, start=0.0, tip=0.5, crease=0.5, curl=0.0, lift=0.0, shadow=1, belly=0.6):
        """A petal from (cx, cy) out along angle: belly is where along it is widest, tip how blunt its end (0 a point),
        crease how deep the groove down its middle, curl how far its end turns up toward the eye."""
        dx, dy = XX - cx, YY - cy
        along = (dx * math.cos(angle) + dy * math.sin(angle) - start) / length
        across = -dx * math.sin(angle) + dy * math.cos(angle)
        t = np.clip(along, 0.001, 0.999)
        rise = np.where(t < belly, np.sin(np.minimum(1, t / belly) * math.pi / 2) ** 0.8, 1 - (np.maximum(0, t - belly) / (1 - belly)) ** (1.2 + 4 * tip))
        half = np.maximum(width * rise, 0.01)
        s = across / half
        mask = (along > 0) & (along < 1) & (np.abs(across) <= half)
        height = np.sqrt(np.maximum(0.03, 1.03 - np.clip(s, -1, 1) ** 2)) * width * 0.75
        height -= crease * width * 0.5 * np.exp(-(across / max(0.7, width * 0.22)) ** 2)
        height += curl * length * t ** 2
        self.lay(mask, height, colors, lift + (t - 0.55) * 0.42, shadow)

    def rod(self, x0, y0, x1, y1, r0, r1=None, colors=GREEN, lift=0.0, shadow=1):
        r1 = r0 if r1 is None else r1
        vx, vy = x1 - x0, y1 - y0
        t = np.clip(((XX - x0) * vx + (YY - y0) * vy) / max(1e-6, vx * vx + vy * vy), 0, 1)
        d = np.hypot(XX - x0 - vx * t, YY - y0 - vy * t)
        r = r0 + (r1 - r0) * t
        self.lay(d <= r, np.sqrt(np.maximum(0.05, r * r - d * d + 0.05)), colors, lift, shadow)

    def plate(self, points, colors, bevel=2.0, steep=0.9, lift=0.0, shadow=1):
        """A flat cut plate with a beveled rim."""
        inside = np.zeros((N, N), bool)
        edge = np.full((N, N), 99.0)
        for (ax, ay), (bx, by) in zip(points, points[1:] + points[:1]):
            crosses = ((ay > YY) != (by > YY)) & (XX < (bx - ax) * (YY - ay) / ((by - ay) or 1e-9) + ax)
            inside ^= crosses
            t = np.clip(((XX - ax) * (bx - ax) + (YY - ay) * (by - ay)) / max(1e-9, (bx - ax) ** 2 + (by - ay) ** 2), 0, 1)
            edge = np.minimum(edge, np.hypot(XX - ax - (bx - ax) * t, YY - ay - (by - ay) * t))
        self.lay(inside, np.where(inside, np.minimum(edge, bevel), 0) * steep, colors, lift, shadow)

    def carve(self, mask, bevel, colors, steep=0.9, lift=0.0):
        """A plate of any outline: its rim is found by eating the mask away."""
        depth, left = np.zeros((N, N)), mask.copy()
        for _ in range(int(math.ceil(bevel))):
            depth += left
            inner = left.copy()
            inner[1:] &= left[:-1]
            inner[:-1] &= left[1:]
            inner[:, 1:] &= left[:, :-1]
            inner[:, :-1] &= left[:, 1:]
            inner[0] = inner[-1] = False
            inner[:, 0] = inner[:, -1] = False
            left = inner
        self.lay(mask, depth * steep, colors, lift)

    def filled(self):
        return np.array([[self.ramps[y][x] is not None for x in range(N)] for y in range(N)])

    def image(self, outline=True):
        img = Image.new("RGBA", (N, N))
        for y, x in zip(*np.nonzero(self.filled())):
            img.putpixel((int(x), int(y)), self.ramps[y][x][self.shade[y, x]])
        return edged(img, lambda x, y: self.ramps[y][x][0], 0.95) if outline else img


def edged(img, base=None, dim=0.42):
    """The picture with a line round it, each texel a darker variant of the color it borders: base(x, y) names that color, or
    the texel's own does. Never black."""
    out = img.copy()
    for y in range(N):
        for x in range(N):
            if img.getpixel((x, y))[3]:
                continue
            near = [(x + dx, y + dy) for dx, dy in ((0, -1), (-1, 0), (1, 0), (0, 1))
                    if 0 <= x + dx < N and 0 <= y + dy < N and img.getpixel((x + dx, y + dy))[3]]
            if near:
                color = base(*near[0]) if base else min((img.getpixel(at) for at in near), key=lambda c: sum(c[:3]))
                out.putpixel((x, y), tuple(int(c * dim) for c in color[:3]) + (255,))
    return out


def ring(count, turn=0.0):
    """Angles round a circle, the back ones (top) first, so that the front ones lie over them."""
    return sorted((turn + i * math.tau / count for i in range(count)), key=math.sin)


# ---- blossoms: (relief, middle x, middle y, reach) --------------------------------------------------------------------

def bloom_red(p, cx, cy, r):
    """A rose from the front: petals wound in a spiral, each with a bright lip over the dark fold of the next."""
    dx, dy = XX - cx, YY - cy
    d, a = np.hypot(dx, dy) / r, np.arctan2(dy, dx)
    # Stagger the scallops of the outer petals and the folded inner whorl.
    rim = 0.91 + 0.065 * np.sin(6 * a + 0.5) + 0.02 * np.cos(3 * a)
    turn = (np.sqrt(d) * 3.25 - a / math.tau + 0.14 * np.sin(5 * a + 5 * d)) % 1
    for y, x in zip(*np.nonzero(d < rim)):
        fold = turn[y, x]
        edge = 1.55 if fold > 0.78 else -1.65 if fold < 0.16 else 0.5 if fold > 0.54 else -0.35
        light = -(dx[y, x] + dy[y, x]) / r
        shade = 2.3 + light + edge - (d[y, x] < 0.19) * 0.9
        p.dot(x, y, RED, int(max(0, min(5, round(shade)))))


def bloom_yellow(p, cx, cy, r, colors=YELLOW, seeds=SEED):
    """The meadow's sunflower grown large: one scalloped ring of ray florets, dark at the root, round a seed head."""
    for y in range(N):
        for x in range(N):
            dx, dy = (x + 0.5 - cx) / r, (y + 0.5 - cy) / r
            d, ridge = math.hypot(dx, dy), math.cos(14 * math.atan2(dy, dx) + 0.45)
            if d <= 0.87 + 0.14 * ridge:
                shade = (d > 0.52) + (d > 0.66) + (ridge > 0) + (ridge > 0.72) + (dx + dy < 0.1)
                p.dot(x, y, colors, int(shade))
    p.ball(cx, cy, r * 0.42, None, seeds, 0.6, 0, 0.0, 1)
    for k in range(22):
        a, d = k * 2.39996, r * 0.38 * math.sqrt((k + 0.5) / 22)
        p.dot(cx + math.cos(a) * d, cy + math.sin(a) * d, seeds, 4 if k % 3 == 0 else 1)


def bloom_blue(p, cx, cy, r):
    """A star flower: five long folded points, five short ones behind them, a gold eye."""
    for a in ring(5, math.pi / 2):
        p.petal(cx, cy, a, r * 0.62, r * 0.2, BLUE, 0, 0.0, 0.6, 0, -0.26, belly=0.45)
    for a in ring(5, -math.pi / 2):
        p.petal(cx, cy, a, r * 1.02, r * 0.31, BLUE, 0, 0.0, 0.9, 0.12, 0.02, belly=0.36)
    p.ball(cx, cy, r * 0.2, None, YELLOW, 1.0, 0, 0.05, 2)


def bloom_white(p, cx, cy, r):
    """A daisy: many slim round ended rays, a grained gold button."""
    for a in ring(11, 0.2):
        p.petal(cx, cy, a, r * 0.8, r * 0.17, WHITE, r * 0.18, 0.9, 0.35, 0, -0.2, belly=0.7)
    for a in ring(8, 0.4):
        p.petal(cx, cy, a, r * 0.8, r * 0.2, WHITE, r * 0.2, 0.9, 0.35, 0.05, 0.02, belly=0.7)
    p.ball(cx, cy, r * 0.32, None, GOLD, 1.0, 0, 0.0, 2)
    for k in range(9):
        a, d = k * 2.39996, r * 0.28 * math.sqrt((k + 0.5) / 9)
        p.dot(cx + math.cos(a) * d, cy + math.sin(a) * d, GOLD, 5 if k % 2 else 2)


def bloom_violet(p, cx, cy, r):
    """An allium: a globe of round florets, bright where it turns to the light."""
    p.ball(cx, cy, r * 0.9, None, VIOLET, 0.9, 0, -0.75)
    spots = [(0, 0)] + [(math.cos(a) * d, math.sin(a) * d) for count, d in ((7, 0.4), (14, 0.8)) for a in
                        (0.26 + i * math.tau / count for i in range(count))]
    for x, y in spots:
        shade = 3.0 - (x * 0.5 + y * 0.62) * 2.0
        mx, my = int(cx + x * r), int(cy + y * r)
        for dx in (-1, 0, 1, 2):
            for dy in (-1, 0, 1, 2):
                if (dx in (-1, 2)) and (dy in (-1, 2)):
                    continue
                step = 1.2 if dx + dy <= 0 else 0 if dx + dy < 3 else -1.4
                p.dot(mx + dx, my + dy, VIOLET, int(max(1, min(5, round(shade + step)))))


def bloom_orange(p, cx, cy, r):
    """A flame lily from the side: tongues of petals standing up, their ends turned out, long stamens."""
    foot = cy + r * 0.82
    for spread, length in ((-1.0, 1.35), (1.0, 1.35), (-0.5, 1.6), (0.5, 1.6)):
        p.petal(cx, foot, -math.pi / 2 + spread, r * length, r * 0.27, ORANGE, 0, 0.05, 0.6, 0, -0.18, belly=0.5)
    for spread, length in ((-0.74, 1.3), (0.74, 1.3), (0, 1.78)):
        p.petal(cx, foot, -math.pi / 2 + spread, r * length, r * 0.3, ORANGE, 0, 0.05, 0.75, 0.08, 0.04, belly=0.48)
    for spread, length in ((-0.3, 0.98), (0.3, 0.98)):
        p.petal(cx, foot, -math.pi / 2 + spread, r * length, r * 0.24, ORANGE, 0, 0.05, 0.6, 0.1, 0.16, belly=0.5)
    p.ball(cx, foot - r * 0.06, r * 0.26, r * 0.2, YELLOW, 0.8, 0, 0.0)


def bloom_clover(p, cx, cy, r):
    """Four hearts, each of two round halves meeting at a fold, a pale arrow across them."""
    for a in ring(4, -math.pi / 2):
        ux, uy = math.cos(a), math.sin(a)
        dx, dy = XX - cx, YY - cy
        along, across = (dx * ux + dy * uy) / r, (-dx * uy + dy * ux) / r
        side = np.abs(across)
        lobe = np.hypot(along - 0.68, side - 0.2) < 0.29
        taper = (along > 0.08) & (along < 0.68) & (side < 0.05 + along * 0.66)
        mask = (lobe | taper) & ~((along > 0.86) & (side < 0.06))
        height = r * (0.34 * np.sqrt(np.maximum(0.02, 1 - np.clip((side - 0.22) / 0.34, -1, 1) ** 2)) - 0.16 * np.maximum(0, along - 0.72))
        p.lay(mask, height, CLOVER, 0.0, 2)
        for y, x in zip(*np.nonzero(mask & (np.abs(along + side * 0.9 - 0.66) < 0.05) & (side > 0.05))):
            p.shade[y, x] = min(5, p.shade[y, x] + 2)
        p.shade[mask & (along < 0.38)] = np.maximum(0, p.shade[mask & (along < 0.38)] - 1)
    p.ball(cx, cy, r * 0.09, None, CLOVER, 1, 0, 0.3)


def bloom_lily(p, cx, cy, r):
    """A water lily from the side: three rows of pointed petals cupped round gold."""
    foot = cy + r * 0.72
    row = lambda spreads, length, width, lift: [
        p.petal(cx, foot, -math.pi / 2 + s, r * length * (1 - 0.1 * abs(s)), r * width, PINK, 0, 0.1, 0.55, 0.05, lift, belly=0.55) for s in spreads]
    row((-0.32, 0.32, 0), 1.62, 0.25, -0.24)
    row((-1.18, 1.18, -0.66, 0.66), 1.42, 0.26, -0.1)
    for k, dx in enumerate((-0.2, 0.2, 0)):
        p.rod(cx + dx * r, foot - r * 0.4, cx + dx * r * 1.4, foot - r * 0.86, 0.7, 0.7, GOLD, 0.1)
    row((-1.42, 1.42, -0.9, 0.9), 1.12, 0.24, 0.06)
    row((-0.42, 0.42, 0), 0.92, 0.27, 0.12)


PETALS = {"red": RED, "yellow": YELLOW, "blue": BLUE, "white": WHITE, "violet": VIOLET, "orange": ORANGE}
BLOOMS = {"red": bloom_red, "yellow": bloom_yellow, "blue": bloom_blue, "white": bloom_white, "violet": bloom_violet, "orange": bloom_orange}
# What glows of an open blossom at night, only its lit edges, so that its shades still show
LIT = {"red": RED[4:], "yellow": YELLOW[4:], "blue": BLUE[4:] + YELLOW[4:], "white": WHITE[4:] + GOLD[4:], "violet": VIOLET[4:],
       "orange": ORANGE[4:] + YELLOW[4:]}


# ---- the icons --------------------------------------------------------------------------------------------------------

def blossom(color):
    p = Relief()
    if color == "orange":
        BLOOMS[color](p, 16, 16, 14.5)
    else:
        BLOOMS[color](p, 16, 16, 15)
    return p


def stalk(p, top, leaves=True, cx=16):
    p.rod(cx, top, cx, 31, 1.2, 1.4, GREEN)
    if leaves:
        for x, y, right in ((8, 24, False), (17, 23, True)):
            greens.lay(lambda a, b, step: p.dot(a, b, GREEN, step), greens.SPRIG, x, y, range(6), right)


def pip():
    p = Relief()
    p.ball(16, 16, 11, None, GOLD, 0.8)
    p.ball(16, 16, 6.5, None, GOLD, 0.45, 0, 0.08, 2)
    return p


def arrow(turns):
    """A leaf shoot pointing the way: a gold head on a ribbed shaft."""
    p = Relief()
    points = [(30, 16), (18, 4), (18, 11), (2, 11), (5, 16), (2, 21), (18, 21), (18, 28)]
    for _ in range(turns):
        points = [(32 - y, x) for x, y in points]
    p.plate(points, GOLD, 2.6, 0.85)
    return p


def toadstool(p, cx, cy, r, cap, spots=(), stem=CREAM, foot=31, thick=0.28):
    p.rod(cx, cy, cx, foot, r * thick, r * (thick + 0.06), stem, shadow=2)
    dx, dy = (XX - cx) / r, (YY - cy) / r
    gills = (dx * dx + (dy * 3.4) ** 2 <= 0.94) & (dy > -0.06)
    p.lay(gills, np.sin(XX * 2.2) * 0.7, stem, -0.32, 2)
    dome = (dx * dx + (dy / 0.86) ** 2 <= 1) & (dy <= 0.12 - 0.1 * np.cos(dx * 3))
    p.lay(dome, np.sqrt(np.maximum(0.04, 1.04 - dx ** 2 - (dy / 0.95) ** 2)) * r * 0.95, cap, 0.0, 2)
    for sx, sy, sr in spots:
        p.ball(cx + sx * r, cy + sy * r, sr * r * 1.1, sr * r, CREAM, 0.6, 0, 0.12, 1, dome)


def mushroom():
    p = Relief()
    toadstool(p, 16, 18, 14.6, ORANGE, ((-0.5, -0.34, 0.17), (0.08, -0.6, 0.2), (0.55, -0.32, 0.15), (-0.08, -0.12, 0.11), (0.8, -0.06, 0.08)))
    for x, a, h in ((6, -1.9, 6), (9, -1.4, 5), (24, -1.7, 5), (27, -1.2, 7)):
        p.petal(x, 32, a, h, 1.3, GREEN, 0, 0.0, 0.2)
    return p


def clover():
    p = Relief()
    p.rod(16, 16, 19, 31, 1.0, 1.3, CLOVER)
    bloom_clover(p, 16, 14.5, 14.5)
    return p


def lily():
    p = Relief()
    p.ball(16, 27, 14.5, 4.2, GREEN, 0.8, 0, -0.1)
    bloom_lily(p, 16, 16.5, 13.2)
    return p


def statue():
    """The garden's stone man to the waist: helm, brow, beard, pauldrons."""
    p = Relief()
    p.plate([(5, 31), (6, 23), (10, 19.5), (22, 19.5), (26, 23), (27, 31)], STONE, 2, 0.6, -0.08)
    p.ball(6.5, 24, 5, 4.4, STONE, 0.9)
    p.ball(25.5, 24, 5, 4.4, STONE, 0.9)
    p.plate([(9, 5), (12, 2), (20, 2), (23, 5), (23, 17), (9, 17)], STONE, 2.4, 0.7)
    p.plate([(8, 8), (24, 8), (24, 11), (8, 11)], STONE, 1.2, 1.1, 0.12, 2)
    p.plate([(14.6, 9), (17.4, 9), (18, 16), (14, 16)], STONE, 1.4, 1.0, 0.1, 2)
    for x in (10, 11, 12, 20, 21, 22):
        p.dot(x, 12, STONE, 0)
        p.dot(x, 13, STONE, 1)
    p.plate([(10, 16), (22, 16), (21, 23), (16, 28), (11, 23)], STONE, 1.6, 0.8, 0.04, 2)
    for x in (12, 14, 16, 18, 20):
        for y in range(18, 26 - abs(x - 16)):
            p.dot(x, y, STONE, 1)
    for x, y in ((9, 2), (10, 2), (11, 1), (12, 1), (13, 2), (10, 3), (21, 3), (22, 4), (4, 20), (5, 19), (6, 20), (7, 20), (25, 20), (26, 20)):
        p.dot(x, y, CLOVER, 3 if (x + y) % 2 else 2)
    return p


def button():
    """The puzzle's button from a little above: a stone plate, its knob standing out of a groove, the amber let into it."""
    p = Relief()
    p.plate([(1.5, 24), (30.5, 24), (30.5, 28.5), (1.5, 28.5)], STONE, 1.2, 0.5, -0.34)
    p.plate([(5, 9), (27, 9), (30.5, 24.5), (1.5, 24.5)], STONE, 1.6, 0.8, 0.04)
    p.plate([(8.5, 11), (23.5, 11), (25.5, 22), (6.5, 22)], STONE, 1.0, 0.0, -0.75, 0)
    p.plate([(8.5, 15.5), (23.5, 15.5), (23.5, 20.5), (8.5, 20.5)], STONE, 1.0, 0.4, -0.3)
    p.plate([(10, 6), (22, 6), (23.5, 16), (8.5, 16)], STONE, 1.4, 0.8, 0.14)
    p.ball(16, 11, 4.3, 3.3, GOLD, 0.8)
    return p


def cracked_wall():
    """A block of loose earth seen from its corner, split from the top down through its front edge, a corner already gone."""
    p = Relief()
    # Each face: its three corners round the block's near top corner, how bright it stands and its clods (u, v, size)
    near, left, right, back = (16, 14), (2.5, 7.5), (29.5, 7.5), (16, 1)
    drop = 15.5
    clods = ((0.2, 0.22, 0.3), (0.72, 0.16, 0.28), (0.5, 0.52, 0.27), (0.12, 0.66, 0.24), (0.86, 0.6, 0.26), (0.32, 0.92, 0.28), (0.74, 0.95, 0.24))
    for (ox, oy), (ux, uy), (vx, vy), tone, flip in (
            (back, (right[0] - back[0], right[1] - back[1]), (left[0] - back[0], left[1] - back[1]), 4.1, 0),
            (left, (near[0] - left[0], near[1] - left[1]), (0, drop), 2.9, 0),
            (near, (right[0] - near[0], right[1] - near[1]), (0, drop), 1.7, 1)):
        det = ux * vy - uy * vx
        for y in range(N):
            for x in range(N):
                dx, dy = x + 0.5 - ox, y + 0.5 - oy
                u, v = (dx * vy - dy * vx) / det, (ux * dy - uy * dx) / det
                if not (0 <= u <= 1 and 0 <= v <= 1):
                    continue
                u, v = (1 - u, v) if flip else (u, v)
                gaps = sorted((math.hypot(u - cu, (v - cv)) / size, k) for k, (cu, cv, size) in enumerate(clods))
                seam = gaps[1][0] - gaps[0][0] < 0.14
                cu, cv, _ = clods[gaps[0][1]]
                lit = (cu - u) + (cv - v) > 0.1
                p.dot(x, y, EARTH, max(0, min(5, int(tone - 1.2 * seam + 0.9 * lit))))
    # The corner that broke out, its bed in the dark
    for x, y in ((28, 24), (29, 23), (29, 22), (28, 23), (27, 24), (27, 25), (26, 25), (28, 22), (29, 24)):
        if p.ramps[y][x] is not None:
            p.ramps[y][x] = None
    crack = [(12, 4), (16, 7), (13, 10), (16, 14), (14, 18), (17.5, 21), (15, 25), (16.5, 29)]
    arms = [[(16, 7), (21, 6)], [(13, 10), (8, 10)], [(14, 18), (9, 17), (6, 20)], [(17.5, 21), (22, 19), (25, 21)], [(15, 25), (11, 26)]]
    for line, wide in [(crack, 2)] + [(arm, 1) for arm in arms]:
        for (ax, ay), (bx, by) in zip(line, line[1:]):
            for i in range(30):
                x, y = ax + (bx - ax) * i / 30, ay + (by - ay) * i / 30
                for k in range(wide):
                    p.dot(x + k, y, EARTH, 0)
                # The far lip of the split catches the light
                lip = int(x + wide), int(y)
                if p.ramps[lip[1]][lip[0]] is EARTH and p.shade[lip[1], lip[0]] > 0:
                    p.shade[lip[1], lip[0]] = min(5, 4 if lip[1] < 14 else 3 + (lip[0] < 16))
    for x, y in ((27, 28), (28, 28), (27, 29), (28, 29), (24, 30), (30, 26), (5, 29), (6, 29), (6, 30)):
        p.dot(x, y, EARTH, 4 if (x + y) % 2 else 2)
    return p


def chest():
    """The garden's chest from the front and a little above: a boarded lid, green posts, moss over the lid's edge and a big
    padlock."""
    p = Relief()
    # The lid's top, narrowing to the back, in three boards
    for y in range(5, 12):
        inset = (11 - y) * 0.6
        for x in range(N):
            if 2 + inset <= x + 0.5 <= 30 - inset:
                p.dot(x, y, BROWN, 3 if y in (7, 9) else 5 if y in (5, 8) and (x * 7 + y) % 6 else 4)
    # The lid's front and the box under it, boards with a lit upper edge and a dark joint
    for top, bottom, joints, tone in ((12, 16, (), 3), (17, 29, (21, 25), 2)):
        for y in range(top, bottom + 1):
            for x in range(2, 30):
                first = y == top or y - 1 in joints
                shade = tone - 1 if y in joints or y == bottom else tone + 1 if first else tone
                grain = (x * 5 + y * 11) % 19 == 0
                p.dot(x, y, BROWN, 0 if y in (16, 17) else max(0, shade - grain - (x > 27)))
    # A green post at either side, lit on its left, bent over the lid with it
    for left in (4, 24):
        for y in range(5, 30):
            shift = round((11 - y) * 0.6 * (1 if left < 16 else -1)) if y < 11 else 0
            for k in range(4):
                shade = (4, 3, 3, 1)[k] + (y < 12) - (y in (16, 17)) * 2 + (k == 0 and y % 6 == 1) - (k == 2 and y % 6 == 4)
                p.dot(left + k + shift, y, GREEN, max(0, min(5, shade)))
    # Moss creeping over the lid's edge in uneven tongues
    for x in range(2, 30):
        hang = (2, 3, 1, 1, 2, 4, 3, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 2, 1, 3, 4, 2, 1)[x - 2]
        for y in range(11 - (hang > 1), 11 + hang):
            p.dot(x, y, GREEN, 5 if y < 11 else 2 if y == 10 + hang else 4)
    # The padlock: a steel bow over the seam, a gold body with a keyhole
    p.rod(13.6, 17, 13.6, 14.4, 1.0, 1.0, STEEL, 0.1)
    p.rod(18.4, 17, 18.4, 14.4, 1.0, 1.0, STEEL, -0.1)
    p.rod(14.2, 13.2, 17.8, 13.2, 1.1, 1.1, STEEL, 0.15)
    p.plate([(11, 17), (21, 17), (21, 24), (19, 26), (13, 26), (11, 24)], GOLD, 1.8, 0.8, 0.06, 2)
    for x, y in ((15, 19), (16, 19), (15, 20), (16, 20), (15, 21), (16, 21), (15, 22), (16, 22), (15, 23), (16, 23)):
        p.dot(x, y, SEED, 1)
    for x in (14, 17):
        p.dot(x, 20, SEED, 1)
    return p


def pickaxe():
    p = Relief()
    p.rod(5, 28, 22, 10, 1.8, 1.8, BROWN)
    outer = np.hypot(XX - 9, YY - 23)
    a = np.arctan2(YY - 23, XX - 9)
    half = 3.3 * np.cos(np.clip((a + math.pi / 4) * 1.28, -math.pi / 2, math.pi / 2)) ** 0.7
    d = outer - 18.6
    mask = (np.abs(d) < half) & (np.abs(a + math.pi / 4) < 1.2)
    p.lay(mask, np.sqrt(np.maximum(0.05, 1.05 - (d / np.maximum(half, 0.1)) ** 2)) * 3, STEEL, 0.05, 2)
    p.plate([(20, 6), (26, 12), (23.5, 14.5), (17.5, 8.5)], GOLD, 1.4, 0.9, 0, 1)
    return p


def torch():
    p = Relief()
    p.rod(16, 17, 16, 31, 2.1, 1.7, BROWN)
    p.plate([(11.5, 15), (20.5, 15), (19, 20), (13, 20)], SEED, 1.4, 0.9, 0.05, 2)
    p.petal(16, 18, -math.pi / 2, 17.5, 6.4, ORANGE, 0, 0.0, 0.0, 0, 0.1, belly=0.36)
    p.petal(12.6, 17, -1.95, 9, 2.4, ORANGE, 0, 0.0, 0.0, 0, 0.1, belly=0.4)
    p.petal(19.6, 17, -1.15, 10, 2.4, ORANGE, 0, 0.0, 0.0, 0, 0.1, belly=0.4)
    p.petal(16, 17.4, -math.pi / 2, 12, 4.0, YELLOW, 0, 0.0, 0.0, 0, 0.2, 0, belly=0.36)
    p.petal(16, 17, -math.pi / 2, 7, 2.1, CREAM, 0, 0.0, 0.0, 0, 0.45, 0, belly=0.4)
    return p


def eye():
    """A carved eye: stone lids, a white ball, an amber iris with a slit of light."""
    p = Relief()
    lens = lambda grow: np.maximum(np.hypot(XX - 16, YY - 26 + 1), np.hypot(XX - 16, YY - 6 - 1)) < 17.6 + grow
    p.carve(lens(2.0), 2, STONE, 0.9, 0.05)
    r2 = ((XX - 16) / 15) ** 2 + ((YY - 16) / 11) ** 2
    p.lay(lens(-1.2), np.sqrt(np.maximum(0.04, 1.04 - r2)) * 7, WHITE, 0.08, 0)
    p.ball(16, 16, 5.8, None, GOLD, 0.45, 0, -0.06, 1, lens(-1.2))
    p.ball(16, 16, 2.7, None, SEED, 0.3, 0, -0.5, 0)
    p.dot(14, 13, CREAM, 5)
    p.dot(15, 13, CREAM, 5)
    p.dot(14, 14, CREAM, 5)
    return p


def any_flower():
    p = Relief()
    stalk(p, 16)
    for a in ring(6, math.pi / 6):
        p.petal(16, 11.5, a, 9.5, 3.7, STONE, 1.5, 0.9, 0.4, 0.05, 0.16, belly=0.62)
    p.ball(16, 11.5, 3.3, None, GOLD, 1.0, 0, 0.0, 2)
    return p


# Strokes of the figures on a grid 10 wide and 14 high; a pair of angles bends one into an arc
FIGURES = {
    0: ["arc 5 4.5 4 0 -180", "arc 5 9.5 4 0 180", "1 4.5 1 9.5", "9 4.5 9 9.5"],
    1: ["5.4 0.6 5.4 13", "5.4 0.6 2.4 3.4", "2.4 13 8.4 13"],
    2: ["arc 5 4.4 3.9 -190 30", "8.4 6.4 1.2 13", "1.2 13 9 13"],
    3: ["arc 4.7 3.9 3.4 -170 88", "arc 4.7 9.8 3.9 -88 165"],
    4: ["7 13 7 0.8", "7 0.8 0.8 9", "0.8 9 9.4 9"],
    5: ["8.4 0.8 2 0.8", "2 0.8 1.6 6", "arc 4.7 9.1 4.2 -140 150"],
    6: ["arc 5 9 4 0 360", "1.1 8.4 6.6 0.8"],
    7: ["1 0.8 9 0.8", "9 0.8 4 13"],
    8: ["arc 5 3.7 3.1 0 360", "arc 5 9.7 3.8 0 360"],
    9: ["arc 5 4.8 4 0 360", "8.9 5.4 3.6 13"],
}


def digit(number):
    p = Relief()
    scale, left, top, half = 1.8, 7.0, 3.8, 2.6
    d = np.full((N, N), 99.0)
    for stroke in FIGURES[number]:
        words = stroke.split()
        if words[0] == "arc":
            cx, cy, r, a0, a1 = map(float, words[1:])
            sweep = np.radians(np.linspace(a0, a1, 60))
            points = [(cx + r * math.cos(a), cy + r * math.sin(a)) for a in sweep]
        else:
            x0, y0, x1, y1 = map(float, words)
            points = [(x0 + (x1 - x0) * i / 40, y0 + (y1 - y0) * i / 40) for i in range(41)]
        for x, y in points:
            d = np.minimum(d, np.hypot(XX - left - x * scale, YY - top - y * scale))
    p.lay(d <= half + 0.35, np.sqrt(np.maximum(0.05, (half + 0.4) ** 2 - d ** 2)) * 0.9, GOLD, 0.04)
    return p


def moon():
    p = Relief()
    r1, r2 = np.hypot(XX - 15, YY - 16), np.hypot(XX - 21.5, YY - 12.5)
    mask = (r1 < 13.4) & (r2 > 10.6)
    p.lay(mask, np.minimum(13.4 - r1, r2 - 10.6).clip(0, 5) ** 0.7 * 1.9, STEEL, 0.05)
    for x, y in ((6, 15), (7, 19), (11, 24), (9, 10)):
        p.dot(x, y, STEEL, 2)
        p.dot(x + 1, y + 1, STEEL, 5)
    return p


def sun():
    p = Relief()
    for a in ring(8, math.pi / 8):
        p.petal(16, 16, a, 7.5, 2.2, ORANGE, 5.5, 0.0, 0.0, 0, 0.0, belly=0.1)
    for a in ring(8):
        p.petal(16, 16, a, 10.5, 2.9, GOLD, 5, 0.0, 0.0, 0, 0.0, belly=0.1)
    p.ball(16, 16, 7.6, None, GOLD, 0.9, 0, 0.04, 2)
    p.ball(16, 16, 4.6, None, YELLOW, 0.5, 0, 0.08, 1)
    return p


def star():
    p = Relief()
    tips = [(16 + math.cos(a) * 15.2, 17.2 + math.sin(a) * 15.2) for a in (-math.pi / 2 + i * math.tau / 5 for i in range(5))]
    dips = [(16 + math.cos(a) * 6.4, 17.2 + math.sin(a) * 6.4) for a in (-math.pi / 2 + (i + 0.5) * math.tau / 5 for i in range(5))]
    # Ten facets, each tilted its own way, like a cut stone
    for i in range(5):
        for tip, dip in ((tips[i], dips[i]), (tips[i], dips[i - 1])):
            mx, my = (tip[0] + dip[0]) / 2 - 16, (tip[1] + dip[1]) / 2 - 17.2
            nx, ny = dip[0] - 16, dip[1] - 17.2
            length = math.hypot(nx, ny)
            slope = 0.8
            area = Relief()
            area.plate([(16, 17.2), tip, dip], STEEL, 0.1)
            mask = area.filled()
            p.lay(mask, -(XX * nx + YY * ny) / length * slope, STEEL, 0.02, 0)
    return p


def honey_mushrooms():
    p = Relief()
    toadstool(p, 24, 15, 7.2, GOLD, foot=30, thick=0.24)
    toadstool(p, 13, 13, 11.6, GOLD, ((-0.4, -0.4, 0.13), (0.2, -0.58, 0.13), (0.5, -0.2, 0.1)), foot=31, thick=0.24)
    toadstool(p, 6, 24, 5.4, GOLD, foot=31, thick=0.26)
    return p


def glow_mushroom():
    p = Relief()
    toadstool(p, 16, 18, 14, CYAN, ((-0.45, -0.38, 0.14), (0.15, -0.6, 0.15), (0.55, -0.25, 0.12), (-0.05, -0.18, 0.09)), WHITE, thick=0.24)
    for x, y in ((3, 25), (28, 24), (6, 29), (25, 28)):
        p.dot(x, y, CYAN, 5)
        p.dot(x, y + 1, CYAN, 3)
    return p


def footprints():
    p = Relief()
    for cx, cy, lean in ((9.5, 20, -0.12), (22.5, 12, 0.12)):
        p.ball(cx + lean * 14, cy - 3, 4.9, 7, GOLD, 0.5, lean)
        p.ball(cx - lean * 14, cy + 7.6, 3.8, 3.4, GOLD, 0.5, lean)
        for k in range(3):
            for x in range(-3, 4):
                p.dot(cx + lean * 14 + x, cy - 7 + k * 3, GOLD, 2)
    return p
