"""Placeholder art of the Lost Garden's blocks (logged in USER_TODO.md; replace the PNGs, then delete this script).

Writes 32x32 tiles to OpenGLTest/assets/textures/blocks/ and the glow masks of the luminous ones (white glows, black does
not) to OpenGLTest/assets/textures/blocks_emissive/:
  walls and floor   garden_earth, garden_loose_earth, garden_stony_earth, garden_cobble, garden_turf_{top,side},
                    garden_leaves (cutout) and its fringe, garden_root_{side,end}
  gate cells        garden_gate_leaves (cutout), garden_gate_{lock,bud,thorn,symbol}
  emblems           garden_emblem_{bloom,antler}, garden_carved_stone (their top and bottom)
  lights            amber_bellflower, glowfruit_vine, honey_mushroom, honey_mushroom_{cap,rim,gills,stem}
  thorns            garden_thorns, garden_poison_thorns
  statue            garden_statue_stone, garden_statue_face
The earth is dirt.png's clods in the garden's own ramp, so it sits beside the ground it is
cut from; the carved stone is that of garden_stone.py. The four wall tiles share that earth, reach their edges with it and stay close in brightness, so they mix
cell by cell. Small fixed palettes, separated ramps, hard pixels. Every texel comes from a fixed rule, so re-running
reproduces every file. Run from the repo root:
    python tools/generate-garden-blocks-art.py [--check]     (--check only compares; exit 1 when a file differs)

The turf top is written 32x32: run tools/generate-turf-sheets.py afterwards to make it the 3x3 sheet the block needs.
"""
import importlib.util
import math
import sys
from pathlib import Path

from PIL import Image

_spec = importlib.util.spec_from_file_location("garden_greens", Path(__file__).resolve().parent / "garden_greens.py")
greens = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(greens)
_spec = importlib.util.spec_from_file_location("garden_stone", Path(__file__).resolve().parent / "garden_stone.py")
rock = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(rock)

ROOT = Path(__file__).resolve().parent.parent
TEXTURES = ROOT / "OpenGLTest" / "assets" / "textures"
BLOCKS = TEXTURES / "blocks"
MASKS = TEXTURES / "blocks_emissive"
N = 32
CLEAR = (0, 0, 0, 0)


def ramp(hexes):
    return [tuple(bytes.fromhex(h)) + (255,) for h in hexes.split()]


# Every ramp runs dark to light
EARTH = ramp("3a3022 4e412d 665539 7f6b48 978159")
ROOT_PALE = ramp("5d432b 94734a b8975f")
STONE = ramp("3a3b33 55574b 707363 8e917c acae95")
MOSS = greens.bush(1, 3, 4, 5)
GRASS = greens.SWARD
LEAF = greens.bush(0, 1, 3, 4, 5)
GATE_LEAF = [greens.DEEP[i] for i in (0, 1, 2, 3, 4)]
BARK = ramp("2f2418 48382a 63503a 7f6a4d 9c8663")
BRONZE = ramp("3b2613 6b4520 98682c c5933f ebc46c")
AMBER = ramp("7a3208 b9560d e88a1b ffb83a ffe07e")
GLOW_CORE = ramp("fff4c4")
THORN = ramp("2a1c11 4a331e 6e5030 96744a")
THORN_TIP = ramp("b98f55 e8cf96")
VENOM_STEM = ramp("1e1722 372941 523c5f 74557f")
VENOM_TIP = ramp("b04fd0 e79cf5")
STATUE = rock.STONE[1:6]
CREAM = ramp("8d7650 bfa671 e6d5a0")


def rnd(*key):
    """A fixed 0..1 value per integer key."""
    h = 2166136261
    for k in key:
        h = ((h ^ (k & 0xFFFFFFFF)) * 16777619) & 0xFFFFFFFF
        h ^= h >> 13
    h = (h * 0x5BD1E995) & 0xFFFFFFFF
    return ((h ^ (h >> 15)) & 0xFFFFFF) / 0x1000000


class Tile:
    """A 32x32 canvas that wraps at its edges, so whatever is drawn over one side continues on the other."""

    def __init__(self, fill=CLEAR):
        self.px = [[fill] * N for _ in range(N)]

    def set(self, x, y, color):
        self.px[int(y) % N][int(x) % N] = color

    def get(self, x, y):
        return self.px[int(y) % N][int(x) % N]

    def copy(self):
        tile = Tile()
        tile.px = [row[:] for row in self.px]
        return tile

    def stamp(self, rows, x0, y0, colors, wrap=True):
        for dy, row in enumerate(rows):
            for dx, c in enumerate(row):
                if c in colors and (wrap or (0 <= x0 + dx < N and 0 <= y0 + dy < N)):
                    self.set(x0 + dx, y0 + dy, colors[c])

    def image(self):
        img = Image.new("RGBA", (N, N))
        img.putdata([c for row in self.px for c in row])
        return img


def recolor(name, colors):
    """An existing tile's shapes in another ramp: its shades sorted dark to light take the ramp's in order; a gray
    pebble (dirt.png) takes the darkest."""
    with Image.open(BLOCKS / name) as source:
        img = source.convert("RGBA")
    found = {c for _, c in img.getcolors()}
    shades = sorted({c for c in found if len(set(c[:3])) > 1}, key=lambda c: sum(c[:3]))
    tile = Tile()
    for y in range(N):
        for x in range(N):
            c = img.getpixel((x, y))
            tile.px[y][x] = colors[shades.index(c)] if c in shades else colors[0]
    return tile


# ---- walls and floor --------------------------------------------------------------------------------------------------

def root_line(tile, x, y, heading, length, seed, thick=False):
    """A pale root wandering through the earth, lit above and shaded below."""
    for i in range(length):
        heading += (rnd(seed, i) - 0.5) * 0.9
        x += math.cos(heading)
        y += math.sin(heading)
        tile.set(x, y + 1, EARTH[0])
        tile.set(x, y, ROOT_PALE[1])
        if thick and i < length * 0.7:
            tile.set(x, y - 1, ROOT_PALE[2] if i % 5 else ROOT_PALE[1])
            tile.set(x, y + 1, ROOT_PALE[0])
            tile.set(x, y + 2, EARTH[0])


def earth_base():
    return recolor("dirt.png", EARTH)


def garden_earth():
    tile = earth_base()
    root_line(tile, 4, 3, 1.0, 14, 21)
    root_line(tile, 12, 11, 1.7, 8, 12)
    root_line(tile, 25, 15, 2.4, 13, 13, thick=True)
    root_line(tile, 22, 24, 0.3, 8, 14)
    root_line(tile, 28, 3, 1.2, 6, 15)
    return tile


def garden_loose_earth():
    """garden_earth with its tell: a hairline crack from top to bottom and crumbs that have come loose along it."""
    tile = garden_earth()
    crack = [(17, 0), (17, 1), (16, 2), (16, 3), (15, 4), (15, 5), (16, 6), (17, 7), (17, 8), (18, 9), (18, 10), (17, 11),
             (16, 12), (15, 13), (14, 14), (14, 15), (13, 16), (13, 17), (14, 18), (15, 19), (15, 20), (16, 21), (17, 22),
             (18, 23), (18, 24), (17, 25), (17, 26), (16, 27), (16, 28), (17, 29), (17, 30), (17, 31)]
    branch = [(19, 11), (20, 12), (21, 12), (22, 13), (23, 14), (12, 17), (11, 18), (10, 18), (9, 19)]
    void = (31, 19, 11, 255)
    for x, y in crack + branch:
        tile.set(x, y, void)
        if tile.get(x + 1, y) != void:
            tile.set(x + 1, y, EARTH[4])
    crumb = ("ll.", "lmd", ".dd")
    small = ("lm", "dd")
    shades = {"l": EARTH[4], "m": EARTH[3], "d": EARTH[0]}
    for x, y in ((20, 7), (11, 10), (20, 19), (9, 24), (21, 27)):
        tile.stamp(crumb, x, y, shades)
    for x, y in ((13, 7), (23, 9), (18, 15), (10, 14), (12, 28), (24, 22), (13, 22)):
        tile.stamp(small, x, y, shades)
    return tile


def boulder(tile, cx, cy, rx, ry, seed, colors=STONE):
    """A rounded stone set in the earth: lit from the upper left, a dark seat under it, one chipped facet."""
    for y in range(int(cy - ry) - 1, int(cy + ry) + 3):
        for x in range(int(cx - rx) - 1, int(cx + rx) + 3):
            wob = 1 + (rnd(seed, x % N, y % N) - 0.5) * 0.16
            u, v = (x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry
            d = (abs(u) ** 2.5 + abs(v) ** 2.5) * wob
            if d < 1:
                light = -(u * 0.55 + v * 0.85)
                shade = 2 + (light > 0.3) + (light > 0.72) - (light < -0.35)
                if d > 0.72 and light < 0.1:
                    shade = 0 if light < -0.5 else 1
                if rnd(seed + 7, x % N, y % N) < 0.09 and 0 < shade < 4:
                    shade += 1 if light > 0 else -1
                tile.set(x, y, colors[shade])
            elif d < 1.55 and v > 0.1:
                tile.set(x, y, EARTH[0])


def garden_stony_earth():
    tile = garden_earth()
    for i, (cx, cy, rx, ry) in enumerate(((8, 9, 5.4, 4.2), (22, 6, 3.6, 3.0), (24, 19, 5.0, 4.4), (11, 23, 4.2, 3.4),
                                          (17, 14.5, 2.4, 2.0), (3.5, 17, 2.4, 2.0), (18, 28, 2.8, 2.2))):
        boulder(tile, cx, cy, rx, ry, 40 + i)
    return tile


def moss_patch(tile, cx, cy, r, seed, colors=MOSS, over=None):
    """A cushion of moss, brightest along its upper edge."""
    for y in range(int(cy - r) - 1, int(cy + r) + 2):
        for x in range(int(cx - r) - 1, int(cx + r) + 2):
            d = math.hypot(x + 0.5 - cx, (y + 0.5 - cy) * 1.3) / r + (rnd(seed, x % N, y % N) - 0.5) * 0.55
            if d >= 1 or (over is not None and tile.get(x, y) not in over):
                continue
            light = (cy - y) / r + (rnd(seed + 3, x % N, y % N) - 0.5) * 1.1
            tile.set(x, y, colors[3 if light > 0.62 else 2 if light > 0.0 else 1 if light > -0.65 else 0])


def garden_cobble():
    tile = earth_base()
    # A brickless field wall: staggered stones with earth pressed into the joints, wrapping on every side
    stones = ((5.5, 5, 6.0, 4.4), (17.5, 4.5, 5.0, 4.0), (28, 6, 4.6, 5.0), (0.5, 15.5, 4.6, 4.6), (11, 15, 5.4, 4.4),
              (22, 15.5, 4.8, 4.4), (6, 25.5, 5.4, 4.8), (17, 25.5, 4.8, 5.0), (27, 25.5, 4.6, 4.2))
    for i, stone in enumerate(stones):
        boulder(tile, *stone, 60 + i)
    for i, (cx, cy, r) in enumerate(((11.5, 10, 4.6), (27, 11, 3.4), (3, 20.5, 4.0), (22, 21, 3.8), (14, 30, 3.8), (30, 31, 3.0))):
        moss_patch(tile, cx, cy, r, 80 + i)
    return tile


# The mounds of the sward: middle, half length, half width, lean and height, wrapping round the tile
MOUNDS = ((7, 7, 6.5, 4.6, 1.25, 1.0), (13, 15, 6.5, 3.8, 0.45, 0.98), (27, 5, 5, 5.5, 0.0, 0.8), (24, 22, 5.5, 5.5, 0.0, 0.86),
          (4, 26, 5, 3.4, -0.5, 0.72), (20, 31, 3, 4.5, 0.2, 0.6))


def garden_turf_top():
    """The grass top's sward: broad soft mounds in four close shades, their edges crumbling into the hollows, a few small
    rosettes standing in the dark; no single bright blade."""
    def height(x, y):
        rise = 0.0
        for cx, cy, long, wide, lean, top in MOUNDS:
            dx, dy = (x - cx + N / 2) % N - N / 2, (y - cy + N / 2) % N - N / 2
            along, across = dx * math.cos(lean) + dy * math.sin(lean), -dx * math.sin(lean) + dy * math.cos(lean)
            rise = max(rise, top * math.exp(-((along / long) ** 2 + (across / wide) ** 2) * 0.9))
        return rise
    tile = Tile()
    for y in range(N):
        for x in range(N):
            level = height(x, y) * 3.7 + (rnd(94, x, y) - 0.5) * 0.7 + (rnd(95, x // 2, y // 2) - 0.5) * 0.6 + (rnd(96, x // 5, y // 4) - 0.5) * 0.7
            tile.px[y][x] = GRASS[max(0, min(3, int(level)))]
    for i, (x, y) in enumerate(((21, 13), (2, 18), (12, 2), (30, 15), (11, 24), (22, 27), (1, 1), (17, 9))):
        low = min(2, max(0, int(height(x, y) * 3.5)))
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            tile.set(x + dx, y + dy, GRASS[low + 1])
        tile.set(x, y, GRASS[low])
        if i % 2:
            tile.set(x + 1, y + 1, GRASS[max(0, low - 1)])
    return tile


def garden_turf_side():
    """The turf hanging over its edge: blades in soft vertical strokes, a step darker toward their ragged ends, down to about
    the middle of the cell."""
    tile = garden_earth()
    for x in range(N):
        strand = x // 2
        reach = 12 + int(rnd(100, strand) * 9) - (x % 2) * (1 + int(rnd(101, x) * 3))
        for y in range(reach + 2):
            if y >= reach:
                tile.set(x, y, EARTH[0])
                continue
            tone = 3.3 - 2.6 * y / reach + (rnd(102, x, y // 5) - 0.5) * 1.5
            if y == 0:
                tone = 3 + (rnd(104, strand) > 0.6)
            tile.set(x, y, GRASS[max(0, min(4, int(tone)))])
    return tile


LEAF_SHAPES = {
    # Ivy leaves in four turns: h highlight, l light, m middle, d dark edge
    "down": ("..dd...", ".dllmd.", "dlhlmmd", "dllmmmd", ".dlmmd.", "..dmd..", "...d..."),
    "left": ("...ddd.", "..dlhld", ".dllllm", "dlmmmmm", ".dmmmmd", "..ddmd.", "....d.."),
    "right": (".ddd...", "dlhld..", "dllllm.", "dlmmmmd", "dmmmmd.", ".dmmd..", "..d...."),
    "small": (".dd..", "dlhd.", "dllmd", ".dmmd", "..dd."),
}


def leaf_wall(colors, count, seed, holes, small=0.35):
    """The bush's leaf fans laid over each other back to front, the deep ones dark: a hedge face with a few gaps in it.
    colors is the bush's ramp or the deeper one."""
    tile = Tile(colors[1])
    for i in range(count):
        depth = i / count
        shade = -2 if depth < 0.35 else -1 if depth < 0.7 else 0 if depth < 0.92 else 1
        rows = (greens.CURL if rnd(seed + 4, i) < 0.6 else greens.TIP) if rnd(seed + 3, i) < small else greens.FAN
        greens.lay(tile.set, rows, int(rnd(seed + 1, i) * N), int(rnd(seed + 2, i) * N), colors, rnd(seed + 5, i) < 0.5, shade)
    for cx, cy, r in holes:
        for y in range(N):
            for x in range(N):
                dx, dy = min((x - cx) % N, (cx - x) % N), min((y - cy) % N, (cy - y) % N)
                if math.hypot(dx, dy) < r + rnd(seed, x, y) * 1.2 - 0.6:
                    tile.px[y][x] = CLEAR
    return tile


GARDEN_HOLES = ((6, 9, 2.0), (21, 4, 1.7), (15, 19, 2.2), (28, 24, 1.9), (4, 27, 1.6))


def garden_leaves():
    return leaf_wall(greens.BUSH, 74, 200, GARDEN_HOLES)


def garden_leaves_fringe():
    """The fins that break the hedge's outline: loose sprigs of the same leaves on clear ground."""
    tile = Tile()

    def put(x, y, color):
        if 0 <= x < N and 0 <= y < N:
            tile.set(x, y, color)
    for i, (x, y) in enumerate(((1, 1), (9, 5), (18, 0), (24, 6), (4, 13), (13, 12), (22, 15), (0, 22), (10, 20), (17, 23),
                                (25, 23))):
        greens.lay(put, (greens.FAN, greens.CURL, greens.TIP)[i % 3], x, y, greens.BUSH, i % 2 == 0, -(i % 2))
    return tile


def garden_root_side():
    """Bark of a great root: thick twisting cords running the tile's height, moss in two of the furrows."""
    tile = Tile()
    cords = (0, 6, 11, 18, 24, 32)
    for y in range(N):
        sway = math.sin(y / N * math.tau) * 1.6
        for x in range(N):
            u = (x - sway) % N
            for a, b in zip(cords, cords[1:]):
                if a <= u < b:
                    t = (u - a) / (b - a)
                    break
            shade = 0 if t < 0.12 else 2 if t < 0.28 else 4 if t < 0.42 else 3 if t < 0.66 else 2 if t < 0.85 else 1
            grain = rnd(300 + a, int(u) % N, y // 5)
            if grain < 0.16 and 1 < shade:
                shade -= 1
            tile.px[y][x] = BARK[shade]
    for cx, cy, w in ((14, 9, 3), (28, 22, 3)):
        # A knot: a ring of bark round a dark eye
        for y in range(cy - 4, cy + 5):
            for x in range(cx - w - 1, cx + w + 2):
                d = math.hypot((x - cx) / w, (y - cy) / 4.0)
                if d < 1.05:
                    tile.set(x, y, BARK[0] if d < 0.42 else BARK[4] if d < 0.72 and y < cy else BARK[3] if d < 0.72 else BARK[1])
    furrows = {BARK[0], BARK[1], BARK[2]}
    for i, (cx, cy, r) in enumerate(((6, 26, 5), (19, 17, 4), (31, 6, 4.5))):
        moss_patch(tile, cx, cy, r, 320 + i, over=furrows)
    return tile


def garden_root_end():
    tile = Tile()
    for y in range(N):
        for x in range(N):
            dx, dy = x - 15.5, y - 15.5
            a = math.atan2(dy, dx)
            r = math.hypot(dx, dy) * (1 + 0.05 * math.sin(3 * a + 1))
            edge = max(abs(dx), abs(dy))
            if edge > 13.6:
                shade = 1 if edge > 15 else 2
                shade -= rnd(340, x // 3, y // 3) < 0.35
                tile.px[y][x] = BARK[max(0, shade)]
                continue
            ring = int(r + 0.35 * math.sin(5 * a)) % 4
            tile.px[y][x] = ROOT_PALE[(1, 2, 1, 0)[ring]] if r > 2 else BARK[1]
    # Two checks split the wood from the heart out
    for i in range(3, 13):
        tile.set(16 + i, 16 - i // 2, BARK[1])
        if i < 9:
            tile.set(15 - i // 2, 16 + i, BARK[1])
    return tile


# ---- gate cells -------------------------------------------------------------------------------------------------------

def garden_gate_leaves():
    tile = leaf_wall(greens.DEEP, 66, 400, ((3, 5, 1.6), (26, 13, 1.5), (12, 28, 1.7)), small=0.2)
    # Small amber buds, so the gate's leaves never pass for the walls'
    for x, y in ((8, 11), (21, 22), (28, 3), (16, 2), (4, 21)):
        tile.stamp((".a.", "aba", ".c."), x, y, {"a": AMBER[2], "b": AMBER[4], "c": AMBER[1]})
    return tile


def leaf_frame(seed, inner):
    """A gate cell's rim: the gate's leaves crowding in from the edges round a dark hollow of half width inner."""
    tile = leaf_wall(greens.DEEP, 66, seed, (), small=0.2)
    for y in range(N):
        for x in range(N):
            dx, dy = x - 15.5, y - 15.5
            d = math.hypot(dx, dy) + (rnd(seed, x // 2, y // 2) - 0.5) * 2.4
            if d < inner:
                tile.px[y][x] = greens.ramp("14251f")[0] if d < inner - 1.6 else GATE_LEAF[0]
    return tile


def disc(tile, r, colors, bevel=2.0):
    for y in range(N):
        for x in range(N):
            dx, dy = x - 15.5, y - 15.5
            d = math.hypot(dx, dy)
            if d > r:
                continue
            light = -(dx * 0.6 + dy * 0.8) / max(d, 0.01)
            if d > r - bevel:
                shade = 4 if light > 0.45 else 3 if light > -0.2 else 1
            else:
                shade = 2
            tile.px[y][x] = colors[shade]


def garden_gate_lock():
    """An old bronze plate with a great keyhole, held by the leaves."""
    tile = leaf_frame(410, 15)
    disc(tile, 11.4, BRONZE, 2.2)
    for y in range(N):
        for x in range(N):
            d = math.hypot(x - 15.5, y - 15.5)
            if d < 9.2 and rnd(411, x // 2, y) < 0.14:
                tile.px[y][x] = BRONZE[3]
            if 7.6 < d < 8.6:
                tile.px[y][x] = BRONZE[1]
    for x, y in ((15, 5), (15, 24), (5, 15), (24, 15)):
        tile.stamp(("hl", "ld"), x, y, {"h": GLOW_CORE[0], "l": BRONZE[4], "d": BRONZE[1]})
    # The keyhole, with a lit lower lip
    void = (16, 10, 6, 255)
    for y in range(N):
        for x in range(N):
            dx, dy = x - 15.5, y - 13
            if math.hypot(dx, dy) < 3.4 or (13 <= y <= 22 and abs(dx) < 1.2 + (y - 13) * 0.18):
                tile.px[y][x] = void
    for x in range(N):
        for y in range(N - 1):
            if tile.px[y][x] == void and tile.px[y + 1][x] != void:
                tile.px[y + 1][x] = BRONZE[4]
    # Verdigris and two leaves growing over the plate
    for x, y in ((8, 20), (9, 21), (10, 22), (9, 22), (21, 8), (22, 9), (22, 10), (23, 11)):
        tile.set(x, y, (86, 142, 116, 255))
    tile.stamp(LEAF_SHAPES["left"], 21, 18, {"d": GATE_LEAF[1], "m": GATE_LEAF[2], "l": GATE_LEAF[3], "h": GATE_LEAF[4]})
    tile.stamp(LEAF_SHAPES["down"], 3, 5, {"d": GATE_LEAF[1], "m": GATE_LEAF[2], "l": GATE_LEAF[3], "h": GATE_LEAF[4]})
    return tile


def garden_gate_bud():
    """A big closed amber bud: overlapping petals drawn to a point, cupped by its green sepals."""
    tile = leaf_frame(420, 15)
    for y in range(3, 27):
        t = (y - 3) / 23
        half = 10.2 * math.sin(min(1, t * 1.12) ** 0.8 * math.pi * 0.62) if t < 0.9 else 8
        for x in range(N):
            u = (x - 15.5) / max(half, 0.6)
            if abs(u) > 1:
                continue
            # Three petals: the middle one in front, the outer two folded behind it
            front = abs(x - 15.5) < half * 0.55 * min(1, 0.35 + t)
            if front:
                v = (x - 15.5) / (half * 0.55)
                shade = 4 if v < -0.05 and v > -0.6 and t > 0.2 else 3 if v < 0.45 else 2
                if abs(v) > 0.86:
                    shade = 1
            else:
                shade = 2 if u < 0 else 1
                if abs(u) > 0.88:
                    shade = 0
                elif u < -0.62:
                    shade = 3
            tile.px[y][x] = AMBER[shade]
    for y in range(10, 24, 3):
        tile.set(15, y, GLOW_CORE[0])
        tile.set(14, y + 1, GLOW_CORE[0])
    sepal = {"d": GATE_LEAF[1], "m": GATE_LEAF[2], "l": GATE_LEAF[3], "h": GATE_LEAF[4]}
    tile.stamp(("d.........d.........d", "ld.......dld.......dm", "lmd.....dllmd.....dmm", "hlmd...dhllmmd...dlmd",
                ".hlmdddhlllmmmdddlmd.", "..hllmhlllmmmmdlmmd..", "...dhllllmmmmmmmmd...", ".....ddllmmmmmdd.....",
                "........dmmd........."), 5, 20, sepal)
    return tile


def in_tile(x, y):
    return 0 <= x < N and 0 <= y < N


def bramble(tile, points, stem, tips, seed, gap=9, width=2, spike=3):
    """A woody cane through the given points, lit above and dark below, with a hooked thorn every gap steps on alternating
    sides, each a solid spike two texels broad at the cane and pale at its point."""
    path = []
    for (x0, y0), (x1, y1) in zip(points, points[1:]):
        steps = int(max(abs(x1 - x0), abs(y1 - y0))) + 1
        path += [(x0 + (x1 - x0) * i / steps, y0 + (y1 - y0) * i / steps, x1 - x0, y1 - y0) for i in range(steps)]
    for i, (x, y, dx, dy) in enumerate(path):
        if i % gap != seed % gap:
            continue
        side = 1 if (i // gap) % 2 else -1
        length = math.hypot(dx, dy) or 1
        tx, ty = dx / length, dy / length
        nx, ny = -ty * side, tx * side
        for k in range(1, spike + width):
            px, py = round(x + nx * k), round(y + ny * k)
            color = tips[1] if k == spike + width - 1 else tips[0] if k == spike + width - 2 else stem[3]
            if in_tile(px, py):
                tile.set(px, py, color)
            bx, by = round(x + nx * k + tx), round(y + ny * k + ty)
            if k <= width and in_tile(bx, by):
                tile.set(bx, by, stem[1])
    for i, (x, y, _, _) in enumerate(path):
        x, y = round(x), round(y)
        for oy in range(-1, width):
            for ox in range(width):
                if in_tile(x + ox, y + oy):
                    shade = 3 if oy == -1 and ox == 0 and i % 4 else 0 if oy == width - 1 else 2 if ox == 0 else 1
                    if oy > -1 or shade == 3:
                        tile.set(x + ox, y + oy, stem[shade])


def garden_gate_thorn():
    """A knot of thorns: one heavy briar coiled in on itself in a dark hollow, big red hooks standing out all round it."""
    tile = leaf_frame(430, 16)
    red = ramp("8e2219 d6452f ff9a70")
    for k in range(10):
        # The hooks first, so the cane lies over their feet: three texels broad, drawn to a pale point, all leaning one way
        a = k * math.tau / 10 + 0.2
        for step in range(7):
            r = 9.2 + step * 0.9
            lean = a + step * 0.045
            half = (6 - step) * 0.3
            for side in (-1, 0, 1):
                x = round(15.5 + r * math.cos(lean) - side * half * math.sin(lean))
                y = round(15.5 + r * math.sin(lean) + side * half * math.cos(lean))
                if in_tile(x, y):
                    tile.set(x, y, red[2] if step >= 5 else red[1] if side <= 0 else red[0])
    turns = 2.6
    steps = 260
    for layer in ("shadow", "cane"):
        for i in range(steps):
            t = i / steps
            a, r = t * turns * math.tau + 1.0, 1.4 + 8.2 * t
            cx, cy = 15.5 + r * math.cos(a), 15.5 + r * math.sin(a)
            for oy in range(-2, 3):
                for ox in range(-2, 3):
                    d = math.hypot(ox, oy)
                    x, y = round(cx + ox), round(cy + oy)
                    if layer == "shadow" and d <= 2.0 and oy >= 0:
                        tile.set(x, y, (12, 20, 14, 255))
                    elif layer == "cane" and d <= 1.2:
                        light = -(ox + 1.4 * oy)
                        tile.set(x, y, THORN[3 if light > 0.9 and i % 13 > 2 else 2 if light > -0.5 else 1])
    return tile


SIGIL = (
    "......##......", ".....####.....", "....##..##....", ".##.##..##.##.", ".####.##.####.", "..##..##..##..",
    ".....####.....", "......##......", "..##..##..##..", ".####.##.####.", ".##.######.##.", "....######....",
    "......##......", "......##......")


def garden_gate_symbol():
    """A carved stone disc whose sigil, a sprouting seed, glows amber."""
    tile = leaf_frame(440, 15.5)
    disc(tile, 13.6, STATUE, 2.4)
    for y in range(N):
        for x in range(N):
            d = math.hypot(x - 15.5, y - 15.5)
            if d < 11 and rnd(441, x, y) < 0.10:
                tile.px[y][x] = STATUE[1 if rnd(442, x, y) < 0.5 else 3]
            if 10.0 < d < 11.0:
                tile.px[y][x] = STATUE[0]
    glow = [(9 + dx, 9 + dy) for dy, row in enumerate(SIGIL) for dx, c in enumerate(row) if c == "#"]
    for x, y in glow:
        for ox, oy in ((-1, 0), (1, 0), (0, -1), (0, 1)):
            if (x + ox, y + oy) not in glow:
                tile.set(x + ox, y + oy, STATUE[0])
    for x, y in glow:
        tile.set(x, y, AMBER[4] if y < 17 else AMBER[3])
    moss_patch(tile, 7, 24, 4, 445, over=set(STATUE))
    return tile


# ---- emblems and statue stone -----------------------------------------------------------------------------------------

def carving(relief):
    """A finished relief (garden_stone.py) as a tile."""
    tile = Tile()
    tile.px = relief.texels()
    return tile


def statue_stone():
    """The statues' stone, broken: worn hollows, chips and a long crack, moss creeping over it."""
    relief = rock.Relief(500, 1.7)
    relief.crack([(20, 1), (18, 6), (19, 10), (15, 14), (16, 18)]).crack([(5, 19), (9, 22), (11, 27)])
    return relief.moss(4, 5, 5.0).moss(27, 21, 5.5).moss(14, 31, 4.5)


def garden_statue_stone():
    return carving(statue_stone())


def carved_frame(seed, field=0.0):
    """A block with a raised border round a sunk field: the border's edge is rounded and one corner of it chipped."""
    relief = rock.framed(rock.Relief(seed, 0.9, wraps=False), 4, 1.9 + field, 0.5)
    return relief.carve(lambda x, y: -1.3 if x + y < 4 or x - y > 28 else 0)


def garden_carved_stone():
    relief = carved_frame(520).crack([(19, 4), (17, 9), (18, 13), (13, 18), (14, 22)])
    return carving(relief.moss(7, 8, 4.6).moss(25, 24, 5.6))


def emblem(shape, thin=False):
    """A relief standing out of a deep field: the shape in lit stone with an amber inlay, a hard shadow under it. The bars of
    a thin shape are too narrow for the relief's own light: they are drawn with a lit and a dark edge."""
    cells = {(x + 4, y + 4): c for y, row in enumerate(shape) for x, c in enumerate(row) if c != "."}
    relief = carved_frame(530, 1.0)
    relief.carve(lambda x, y: 2.6 if (x, y) in cells else 0)
    for (x, y), c in cells.items():
        if c == "#":
            relief.extra[x, y] = 0.7
            if thin:
                lit, dark = (x - 1, y) not in cells or (x, y - 1) not in cells, (x + 1, y) not in cells or (x, y + 1) not in cells
                relief.paint(x, y, rock.STONE[6 if lit and not dark else 5 if lit or not dark else 4])
        else:
            relief.paint(x, y, {"o": AMBER[3], "O": AMBER[4], "a": AMBER[2]}[c])
        if (x + 1, y + 1) not in cells:
            relief.paint(x + 1, y + 1, rock.STONE[0])
    return carving(relief.moss(5, 28, 3.6).moss(28, 5, 3.2))


def bloom_shape():
    """An eight-petaled flower face on, 24x24: broad pale petals, amber veins and a bright heart."""
    rows = []
    for y in range(24):
        row = ""
        for x in range(24):
            dx, dy = x - 11.5, y - 11.5
            r, a = math.hypot(dx, dy), math.atan2(dy, dx)
            petal = abs(math.cos(4 * a))
            if r < 2.4:
                row += "O"
            elif r < 3.9:
                row += "a"
            elif r < 11.6 * (0.42 + 0.58 * petal ** 0.7) and petal > 0.28:
                row += "o" if petal > 0.965 and r < 8.6 else "#"
            else:
                row += "."
        rows.append(row)
    return rows


ANTLER_HALF = (
    # The left half of a stag's skull and antlers (24 rows of 12); mirrored for the right
    "##..........", "##...##.....", "##...##.....", "##..##..##..", ".##.##..##..", ".####...##..", "..###..##...", "#..##..##...",
    "##.##.##....", ".####.##....", "..######....", "...####.....", "....####....", ".....####.##", "......######", ".......#####",
    ".......##o##", ".......#oo##", "........####", "........####", ".........###", ".........###", "..........##", "............")


def antler_shape():
    return [row + row[::-1] for row in ANTLER_HALF]


# ---- lights -----------------------------------------------------------------------------------------------------------

BELLFLOWER = (
    "...............gG...............", "...............gG...............", "...............gg...............",
    "..............gG................", "..............gg................", "...............gG...............",
    "...............gG...............", ".........LL....gg...LL..........", "........LMMLL..gG.LLMML.........",
    ".........LLMMLgggGLMMLL.........", "...........LLgGGGgLL............", ".............gggggg.............",
    "............1gGggGg1............", "...........122333321............", "..........12334443321...........",
    ".........1233445443321..........", ".........1234455544321..........", "........123344555443321.........",
    "........123445555543321.........", "........123445555544321.........", "........123445555544321.........",
    "........123345555543321.........", "........1233445554433210........", ".......01233345554333210........",
    ".......012223345443322210.......", "......0122122344432212210.......", "......012.0123444321.0121.......",
    ".....012...012343210...010......", ".....01.....0125210.....0.......", ".............0252...............",
    "..............55................", "................................")


def amber_bellflower():
    tile = Tile()
    tile.stamp(BELLFLOWER, 0, 0, {"g": GRASS[0], "G": GRASS[2], "L": GRASS[1], "M": GRASS[3], "0": AMBER[0], "1": AMBER[1],
                                  "2": AMBER[2], "3": AMBER[3], "4": AMBER[4], "5": GLOW_CORE[0]})
    return tile


FRUIT = (".gg.", "1332", "3443", "2331", ".11.")


def glowfruit_vine():
    """Two strands wound round each other, meeting themselves at the cell's top and bottom, with fruit hung along them."""
    tile = Tile()
    for y in range(N):
        a = y / N * math.tau
        for phase, light in ((0.0, 1), (math.pi, 0)):
            x = 15.5 + 5.2 * math.sin(a + phase)
            tile.set(round(x) + 1, y, LEAF[1])
            tile.set(round(x), y, LEAF[2 + light])
    for i, (x, y, shape) in enumerate(((2, 3, "left"), (21, 8, "right"), (4, 18, "left"), (20, 24, "right"), (14, 13, "small"))):
        k = 1 + i % 2
        tile.stamp(LEAF_SHAPES[shape], x, y, {"d": LEAF[k - 1], "m": LEAF[k], "l": LEAF[k + 1], "h": LEAF[k + 2]})
    colors = {"g": GRASS[1], "1": AMBER[1], "2": AMBER[2], "3": AMBER[3], "4": GLOW_CORE[0]}
    for x, y in ((10, 6), (20, 2), (22, 16), (8, 25), (12, 20)):
        tile.stamp(FRUIT, x, y, colors)
    return tile


MUSHROOM_BIG = (
    "....000000....", "..0033333200..", ".033443333220.", "03345433343221", "03444333333221", "13333343332211", "11222222222110",
    ".01c1c1c1c10..", "....scCs......", "....scCs......", "....sccs......", "....scCs......", "....scCs......", "...sscCs......",
    "...scccss.....")
MUSHROOM_SMALL = ("..0000..", ".033320.", "03443221", "03333211", "11222110", ".0c1c0..", "..scs...", "..scs...", "..scs...", ".sccs...")


def honey_mushroom():
    tile = Tile()
    colors = {"0": AMBER[0], "1": AMBER[1], "2": AMBER[2], "3": AMBER[3], "4": AMBER[4], "5": GLOW_CORE[0],
              "s": CREAM[0], "c": CREAM[1], "C": CREAM[2]}
    tile.stamp(MUSHROOM_SMALL, 20, 16, colors, wrap=False)
    tile.stamp(MUSHROOM_SMALL, 3, 22, colors, wrap=False)
    tile.stamp(MUSHROOM_BIG, 8, 17, colors, wrap=False)
    tile.stamp((".000.", "03320", "03321", ".1c1.", "..c..", "..c.."), 24, 26, colors, wrap=False)
    return tile


def honey_mushroom_cap():
    """The pad's top: a honey-glazed dome with pale spots, darker toward its rim."""
    tile = Tile()
    for y in range(N):
        for x in range(N):
            d = math.hypot(x - 15.5, y - 15.5)
            t = d / 16 + (rnd(600, x // 3, y // 3) - 0.5) * 0.12
            light = -(x + y - 31) / 31
            tile.px[y][x] = AMBER[3 if t < 0.52 + light * 0.25 else 2 if t < 0.98 + light * 0.2 else 1]
    for cx, cy, r in ((10, 9, 3.2), (21, 12, 2.4), (14, 21, 2.8), (24, 23, 1.8), (5, 19, 1.8), (18, 4, 1.6), (28, 13, 1.3)):
        for y in range(N):
            for x in range(N):
                d = math.hypot(x - cx, y - cy)
                if d <= r:
                    tile.px[y][x] = AMBER[4] if d < r - 0.9 or (x + y) < cx + cy else GLOW_CORE[0]
                elif d <= r + 1 and x + y > cx + cy:
                    tile.px[y][x] = AMBER[1]
    return tile


def honey_mushroom_rim():
    """The cap seen from the side, light above and dark at the lip, honey running down it. The model shows the top quarter."""
    tile = Tile()
    for x in range(N):
        drip = 3 + int(rnd(610, x // 2) * 4)
        for y in range(N):
            shade = 4 if y < 1 else 3 if y < drip else 2 if y < drip + 1 else 1
            if y == drip and rnd(611, x) < 0.6:
                shade = 4
            tile.px[y][x] = AMBER[shade]
    return tile


def honey_mushroom_gills():
    tile = Tile()
    for y in range(N):
        for x in range(N):
            a = math.atan2(y - 15.5, x - 15.5)
            d = math.hypot(x - 15.5, y - 15.5)
            slot = int((a + math.pi) / math.tau * 36) % 2
            tile.px[y][x] = AMBER[1] if d > 15 else CREAM[1] if slot else CREAM[0]
            if slot and d < 9:
                tile.px[y][x] = CREAM[2]
    return tile


def honey_mushroom_stem():
    tile = Tile()
    for y in range(N):
        for x in range(N):
            strand = rnd(620, x)
            shade = 2 if strand > 0.6 else 1 if strand > 0.2 else 0
            if rnd(621, x, y // 6) < 0.18:
                shade = max(0, shade - 1)
            tile.px[y][x] = CREAM[shade]
    return tile


# ---- thorns -----------------------------------------------------------------------------------------------------------

def thorns(stem, tips):
    """A tangle of canes filling the cell, crossing its edges where the next cell's go on."""
    tile = Tile()
    bramble(tile, [(27, 31), (28, 22), (24, 14), (15, 11), (14, 3)], stem, tips, 3, width=1)
    bramble(tile, [(0, 27), (6, 20), (10, 12), (17, 6), (24, 5), (31, 9)], stem, tips, 1)
    bramble(tile, [(0, 9), (7, 13), (14, 20), (22, 24), (31, 27)], stem, tips, 4)
    bramble(tile, [(9, 31), (12, 25), (20, 17), (25, 10), (22, 0)], stem, tips, 6)
    bramble(tile, [(22, 31), (19, 26), (9, 22), (4, 14), (9, 0)], stem, tips, 2)
    return tile


FACE = (
    # A warden like the garden's statues, bearded under a studded band: 16 by 18 texels, digits into the stone's ramp
    "3555555555555542", "4634634634634631", "1111111111111110", "3455555555555421", "4666654445666642", "3555543334555531",
    "2111112542111110", "2000013653000010", "2100113654100120", "3445433654344320", "4566643654466531", "4555432543255421",
    "3444666665666420", "2346655335566531", "2245321001235420", "1254645645645310", "1145344345344210", "0134234234233100")


def garden_statue_face():
    """The fallen head's face, a crack down from its brow and moss over its edges."""
    relief = statue_stone()
    for dy, row in enumerate(FACE):
        for dx, c in enumerate(row):
            relief.paint(8 + dx, 7 + dy, rock.STONE[int(c)])
    for x, y in ((18, 9), (19, 10), (19, 11), (20, 12), (20, 13), (19, 14), (19, 15), (20, 16), (21, 17), (21, 18), (20, 19)):
        relief.paint(x, y, rock.STONE[0])
    return carving(relief.moss(7, 25, 2.8).moss(24, 6, 2.8))


def glow(tile, lit):
    """The tile's mask: white where its color is one of lit."""
    mask = Tile((0, 0, 0, 255))
    for y in range(N):
        for x in range(N):
            if tile.px[y][x] in lit:
                mask.px[y][x] = (255, 255, 255, 255)
    return mask


def tiles():
    out = {name: globals()[name]() for name in (
        "garden_earth", "garden_loose_earth", "garden_stony_earth", "garden_cobble", "garden_turf_top", "garden_turf_side",
        "garden_leaves", "garden_leaves_fringe", "garden_root_side", "garden_root_end", "garden_gate_leaves", "garden_gate_lock",
        "garden_gate_bud", "garden_gate_thorn", "garden_gate_symbol", "garden_statue_stone", "garden_statue_face",
        "garden_carved_stone", "amber_bellflower", "glowfruit_vine", "honey_mushroom", "honey_mushroom_cap", "honey_mushroom_rim",
        "honey_mushroom_gills", "honey_mushroom_stem")}
    out["garden_emblem_bloom"] = emblem(bloom_shape())
    out["garden_emblem_antler"] = emblem(antler_shape(), thin=True)
    out["garden_thorns"] = thorns(THORN, THORN_TIP)
    out["garden_poison_thorns"] = thorns(VENOM_STEM, VENOM_TIP)
    return out


# The luminous tiles and the palette entries of each that glow
LUMINOUS = {
    "garden_gate_bud": AMBER[2:] + GLOW_CORE, "garden_gate_symbol": AMBER, "garden_emblem_bloom": AMBER,
    "garden_emblem_antler": AMBER, "amber_bellflower": AMBER[1:] + GLOW_CORE, "glowfruit_vine": AMBER + GLOW_CORE,
    "honey_mushroom": AMBER[1:] + GLOW_CORE, "honey_mushroom_cap": AMBER[2:] + GLOW_CORE, "honey_mushroom_rim": AMBER[2:],
}


def outputs():
    files = {}
    drawn = tiles()
    for name, tile in drawn.items():
        files[BLOCKS / f"{name}.png"] = tile.image()
    for name, lit in LUMINOUS.items():
        files[MASKS / f"{name}.png"] = glow(drawn[name], set(lit)).image()
    return files


def main():
    check = "--check" in sys.argv[1:]
    differ = False
    for path, img in outputs().items():
        if check:
            same = path.exists() and Image.open(path).convert("RGBA").tobytes() == img.tobytes()
            if not same:
                print(f"DIFFERS: {path.relative_to(ROOT)}")
            differ |= not same
        else:
            img.save(path)
            print(f"wrote {path.relative_to(ROOT)}")
    sys.exit(1 if differ else 0)


if __name__ == "__main__":
    main()
