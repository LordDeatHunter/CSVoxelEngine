"""Placeholder art of the Lost Garden's puzzles (logged in USER_TODO.md; replace the PNGs, then delete this script).

Writes 32x32 tiles to OpenGLTest/assets/textures/blocks/, the glow masks of the luminous ones (white glows, black does not)
to OpenGLTest/assets/textures/blocks_emissive/, and the sheet of the pictures drawn on the stones:
  singing flowers   garden_flower_stem, garden_flower_{red,yellow,blue,white,violet,orange}_{closed,open}
  stones            garden_mural, garden_mural_{left,middle,right}, garden_dial, garden_dial_top, garden_pull_knob
  things to count   garden_great_clover, garden_great_lily
  the hidden wall   garden_crumbs
  the vines         garden_curtain
  the pictures      textures/garden/puzzle_icons.png: one row of 32x32 frames in the order of the enum GardenIcon
                    (src/WorldGen/Garden/Puzzles/GardenIcon.cs); a new icon goes to the end of ICONS and of the enum
The stones are cut from garden_carved_stone.png (generate-garden-blocks-art.py), so they sit in its walls. An open flower and
its icon are the same drawing. Small fixed palettes, separated ramps, hard pixels; every texel comes from a fixed rule, so
re-running reproduces every file. Run from the repo root:
    python tools/generate-garden-puzzle-art.py [--check]     (--check only compares; exit 1 when a file differs)
"""
import importlib.util
import math
import sys
from pathlib import Path

from PIL import Image

_spec = importlib.util.spec_from_file_location("garden_stone", Path(__file__).resolve().parent / "garden_stone.py")
rock = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(rock)

ROOT = Path(__file__).resolve().parent.parent
TEXTURES = ROOT / "OpenGLTest" / "assets" / "textures"
BLOCKS = TEXTURES / "blocks"
MASKS = TEXTURES / "blocks_emissive"
SHEET = TEXTURES / "garden" / "puzzle_icons.png"
N = 32
CLEAR = (0, 0, 0, 0)
INK = (18, 22, 24, 255)


def ramp(hexes):
    return [tuple(bytes.fromhex(h)) + (255,) for h in hexes.split()]


# Every ramp runs dark to light
STEM = ramp("1f3d1c 35652a 559138 86c24f")
LEAF = ramp("1b3315 2a4c1b 3c6a22 54892c 78ab3b")
STONE = rock.STONE[1:6]
FIELD = ramp("1d2627 273233")
AMBER = ramp("7a3208 b9560d e88a1b ffb83a ffe07e")
EARTH = ramp("3d2919 503722 64472b 795936 8f6d43")
CREAM = ramp("8d7650 bfa671 e6d5a0")
STEEL = ramp("3f4a55 74828f b4c1ca e8eff2")
PINK = ramp("7d1f4c c2417a ee7aa6 ffbdd2")
PETALS = {
    "red": ramp("6d0d16 b3161f ea3430 ff7a62"),
    "yellow": ramp("8a5a06 cf9a0c ffd21f fff08a"),
    "blue": ramp("14246e 2347c4 3f82ff 9ccbff"),
    "white": ramp("6c7a92 b3c0d2 e9f0f7 ffffff"),
    "violet": ramp("3f1170 7426bd a94df0 dda0ff"),
    "orange": ramp("7c2a04 cf5207 ff8a1c ffc865"),
}


def rnd(*key):
    """A fixed 0..1 value per integer key."""
    h = 2166136261
    for k in key:
        h = ((h ^ (k & 0xFFFFFFFF)) * 16777619) & 0xFFFFFFFF
        h ^= h >> 13
    h = (h * 0x5BD1E995) & 0xFFFFFFFF
    return ((h ^ (h >> 15)) & 0xFFFFFF) / 0x1000000


class Tile:
    """A 32x32 canvas; what is drawn past its edge is lost."""

    def __init__(self, fill=CLEAR):
        self.px = [[fill] * N for _ in range(N)]

    @staticmethod
    def of(name):
        with Image.open(BLOCKS / f"{name}.png") as source:
            img = source.convert("RGBA")
        tile = Tile()
        for y in range(N):
            for x in range(N):
                tile.px[y][x] = img.getpixel((x, y))
        return tile

    def set(self, x, y, color):
        x, y = int(x), int(y)
        if 0 <= x < N and 0 <= y < N:
            self.px[y][x] = color

    def get(self, x, y):
        return self.px[y][x] if 0 <= x < N and 0 <= y < N else CLEAR

    def stamp(self, rows, x0, y0, colors):
        for dy, row in enumerate(rows):
            for dx, c in enumerate(row):
                if c in colors:
                    self.set(x0 + dx, y0 + dy, colors[c])

    def outlined(self, color=INK):
        """The drawing with a line of the color round it."""
        out = Tile()
        for y in range(N):
            for x in range(N):
                here = self.px[y][x]
                near = any(self.get(x + ox, y + oy)[3] for ox, oy in ((-1, 0), (1, 0), (0, -1), (0, 1)))
                out.px[y][x] = here if here[3] else color if near else CLEAR
        return out

    def image(self):
        img = Image.new("RGBA", (N, N))
        img.putdata([c for row in self.px for c in row])
        return img


# ---- the singing flowers ----------------------------------------------------------------------------------------------

def petal(tile, cx, cy, angle, length, width, profile, colors, start=1.0):
    """One petal from the heart out: lit on its upper left half, a pale ridge, a dark rim where it meets the next."""
    ux, uy = math.cos(angle), math.sin(angle)
    for y in range(N):
        for x in range(N):
            dx, dy = x + 0.5 - cx, y + 0.5 - cy
            along, across = dx * ux + dy * uy, -dx * uy + dy * ux
            t = (along - start) / (length - start)
            if not 0 <= t <= 1:
                continue
            half = width * profile(t)
            if abs(across) > half:
                continue
            light = -(ux * 0.3 + uy * 0.6) + (0.5 if across * (uy - ux) > 0 else -0.35)
            shade = 0 if abs(across) > half - 0.75 and half > 1.4 else 2 if light > -0.1 else 1
            if shade and abs(across) < 0.65 and 0.2 < t < 0.8:
                shade = 3
            tile.set(x, y, colors[shade])


def heart(tile, cx, cy, r, colors):
    for y in range(N):
        for x in range(N):
            dx, dy = x + 0.5 - cx, y + 0.5 - cy
            d = math.hypot(dx, dy)
            if d <= r:
                lit = -(dx + dy) / r
                tile.set(x, y, colors[0] if d > r - 0.8 and lit < 0.3 else colors[2] if lit > 0.35 else colors[1])


def rose(tile, cx, cy, r, colors):
    """A full round rose: petals wound round each other."""
    for y in range(N):
        for x in range(N):
            dx, dy = x + 0.5 - cx, y + 0.5 - cy
            d, a = math.hypot(dx, dy), math.atan2(dy, dx)
            edge = r * (0.93 + 0.07 * math.cos(5 * a + 0.6))
            if d > edge:
                continue
            turn = (d / r * 3.1 - (a + math.pi) / math.tau * 1.0) % 1.0
            shade = 0 if turn < 0.2 else 3 if turn > 0.82 and dx + dy < r * 0.5 else 2 if dx + dy < r * 0.45 else 1
            if d > edge - 0.9:
                shade = 0 if dx + dy > 0 else 1
            tile.set(x, y, colors[shade])


def sunflower(tile, cx, cy, r, colors):
    for ring, tone in ((0.5, colors[:1] + colors[:3]), (0.0, colors)):
        for i in range(12):
            petal(tile, cx, cy, (i + ring) * math.tau / 12, r, r * 0.2, lambda t: math.sin(min(1, t * 1.02 + 0.12) * math.pi) ** 0.7,
                  [tone[1], tone[1], tone[2], tone[3]], start=r * 0.3)
    heart(tile, cx, cy, r * 0.42, [EARTH[0], EARTH[1], EARTH[3]])
    for i in range(9):
        a = i * 2.4
        d = r * 0.1 * math.sqrt(i)
        tile.set(cx + d * math.cos(a), cy + d * math.sin(a), AMBER[2])


def star(tile, cx, cy, r, colors):
    for i in range(5):
        petal(tile, cx, cy, -math.pi / 2 + i * math.tau / 5, r * 1.08, r * 0.46, lambda t: (1 - t) ** 0.85, colors, start=0)
    heart(tile, cx, cy, r * 0.2, [colors[0], PETALS["yellow"][2], PETALS["yellow"][3]])


def daisy(tile, cx, cy, r, colors):
    for i in range(8):
        petal(tile, cx, cy, math.pi / 8 + i * math.tau / 8, r, r * 0.25, lambda t: 0.62 + 0.38 * math.sin(t * math.pi * 0.9) if t < 0.93 else 0.55,
              colors, start=r * 0.2)
    heart(tile, cx, cy, r * 0.3, [PETALS["yellow"][0], PETALS["yellow"][2], PETALS["yellow"][3]])


def allium(tile, cx, cy, r, colors):
    """A ball of round florets, each lit above and dark below, with a deep gap between them."""
    for y in range(N):
        for x in range(N):
            if math.hypot(x + 0.5 - cx, y + 0.5 - cy) <= r - 0.6:
                tile.set(x, y, colors[0])
    floret = (".hh.", "hhmm", "hmmd", ".dd.")
    spots = [(0.0, 0.0)] + [(a * math.tau / 6, 0.42) for a in range(6)] + [((a + 0.5) * math.tau / 12, 0.8) for a in range(12)]
    for a, d in sorted(spots, key=lambda s: -s[1]):
        dx, dy = math.cos(a) * d * r, math.sin(a) * d * r
        lit = -(dx + dy * 1.3) / r
        tone = 1 if lit > -0.55 else 0
        tile.stamp(floret, round(cx + dx - 2), round(cy + dy - 2),
                   {"h": colors[2 + tone], "m": colors[1 + tone], "d": colors[1]})


def flame(tile, cx, cy, r, colors):
    """A crown of three flames standing up from a cup, the outer two leaning out."""
    foot = cy + r * 0.85
    lick = lambda t: math.sin(min(1.0, 0.18 + t * 0.9) * math.pi) ** 0.9
    for angle, length, width in ((-2.5, 1.15, 0.24), (-0.64, 1.15, 0.24), (-2.12, 1.65, 0.3), (-1.02, 1.65, 0.3), (-math.pi / 2, 1.9, 0.36)):
        petal(tile, cx, foot, angle, r * length, r * width, lick, colors, start=0)
    for y in range(round(foot) - 4, round(foot) + 1):
        for x in range(round(cx) - 4, round(cx) + 4):
            if math.hypot(x + 0.5 - cx, (y + 0.5 - foot + 1) * 1.2) < 3.6:
                tile.set(x, y, colors[1] if x > cx else colors[2])


BLOSSOMS = {"red": rose, "yellow": sunflower, "blue": star, "white": daisy, "violet": allium, "orange": flame}
# The buds: half width, height and how sharply each is drawn to its point
BUDS = {"red": (7.0, 15, 0.5), "yellow": (8.4, 11, 0.4), "blue": (4.8, 19, 0.9), "white": (5.6, 12, 0.5),
        "violet": (6.4, 17, 0.7), "orange": (4.2, 21, 0.6)}


def stem(tile, top):
    for y in range(top, N):
        tile.set(14, y, STEM[1])
        tile.set(15, y, STEM[3] if y % 5 else STEM[2])
        tile.set(16, y, STEM[2])
        tile.set(17, y, STEM[0])


def blade(tile, x0, y0, angle, length, width, colors):
    """A long leaf bending down toward its point, its midrib pale."""
    for i in range(int(length * 3)):
        t = i / (length * 3)
        a = angle + t * t * (0.9 if math.cos(angle) > 0 else -0.9)
        x, y = x0 + math.cos(a) * length * t, y0 + math.sin(a) * length * t
        half = width * math.sin(min(1, 0.12 + t * 0.92) * math.pi)
        for k in range(-int(half) - 1, int(half) + 2):
            if abs(k) <= half:
                tile.set(x, y + k, colors[3] if k == 0 else colors[2] if k < 0 else colors[1] if k < half - 0.8 else colors[0])


def flower_stem():
    tile = Tile()
    stem(tile, 0)
    blade(tile, 16, 25, -0.95, 15, 3.0, STEM)
    blade(tile, 15, 22, math.pi + 0.9, 15, 3.0, STEM)
    blade(tile, 16, 12, -0.7, 10, 2.2, STEM)
    for x, y, h in ((9, 31, 5), (11, 31, 8), (20, 31, 7), (22, 31, 4)):
        for i in range(h):
            tile.set(x + (i > h * 0.6) * (1 if x > 15 else -1), y - i, STEM[2 if i > h / 2 else 1])
    return tile


def flower_open(color):
    tile = Tile()
    stem(tile, 20)
    BLOSSOMS[color](tile, 16, 14, 12.6, PETALS[color])
    return tile


def flower_closed(color):
    """The bud: folded petals in the flower's color, held in green sepals."""
    tile = Tile()
    half, height, point = BUDS[color]
    colors = PETALS[color]
    foot = 24
    stem(tile, foot)
    for y in range(foot - height, foot + 1):
        t = (foot - y) / height
        reach = half * math.sin(min(1.0, 0.3 + (1 - t) * 0.75) * math.pi) ** 0.5 * (1 - t ** 3) ** point if t < 1 else 0.6
        for x in range(N):
            u = x + 0.5 - 16
            if abs(u) > max(reach, 0.8):
                continue
            fold = u / max(reach, 0.8)
            shade = 0 if abs(fold) > 0.86 and reach > 2.5 else 1 if fold > 0.4 else 2 if fold > -0.15 else 1 if fold > -0.35 else 2
            tile.set(x, y, colors[shade])
    # The sepals, in three points up the bud
    for x in range(N):
        u = abs(x + 0.5 - 16)
        if u > half + 0.6:
            continue
        rise = 2 + (4 if u < 0.8 else 2 if u < 1.8 else 0) + (4 if half - 1.2 < u else 2 if half - 2.2 < u else 0)
        for y in range(foot - rise, foot + 2):
            if y == foot + 1 and u > half * 0.5:
                continue
            tile.set(x, y, STEM[3] if y == foot - rise else STEM[1] if x > 16 else STEM[2])
    return tile


# ---- the stones -------------------------------------------------------------------------------------------------------

def sunk(tile, inside):
    """Cuts the field the pictures stand on into the stone: dark, a hard shadow along its upper left edge."""
    for y in range(N):
        for x in range(N):
            if not inside(x, y):
                continue
            tile.px[y][x] = FIELD[0] if not inside(x - 1, y) or not inside(x, y - 1) else FIELD[1 if rnd(7, x // 3, y // 2) > 0.3 else 0]
    for y in range(N):
        for x in range(N):
            if inside(x, y) or not (inside(x - 1, y) or inside(x, y - 1)) or not 0 < x < N - 1 or not 0 < y < N - 1:
                continue
            tile.px[y][x] = STONE[4]
    return tile


def plain_stone():
    """garden_carved_stone's middle without its border, for the sides on which a wider mural goes on."""
    tile = Tile()
    source = Tile.of("garden_carved_stone")
    for y in range(N):
        for x in range(N):
            tile.px[y][x] = source.px[y][4 + (x * 3 + 5) % 24]
    return tile


def mural(left, right):
    """A mural's stone, framed at the tile's left and right edge or running on. A block's side shows its tile mirrored
    (ChunkFaceTables.TiledUv), so the block at a mural's left end takes the tile framed on the right."""
    tile = Tile.of("garden_carved_stone")
    plain = plain_stone()
    for y in range(N):
        for x in range(N):
            if (x < 16 and not left) or (x >= 16 and not right):
                tile.px[y][x] = tile.px[y][16] if y < 4 or y > 27 else plain.px[y][x]
    lo, hi = (3 if left else -9), (28 if right else N + 9)
    tile = sunk(tile, lambda x, y: lo <= x <= hi and 3 <= y <= 28)
    # Moss creeping over the frame's corners
    for cx, cy, r, on in ((3, 29, 5, left), (29, 2, 4, right)):
        if on:
            moss(tile, cx, cy, r, 30 + cx)
    return tile


def moss(tile, cx, cy, r, seed):
    for y in range(N):
        for x in range(N):
            d = math.hypot(x + 0.5 - cx, (y + 0.5 - cy) * 1.3) / r + (rnd(seed, x, y) - 0.5) * 0.55
            if d < 1:
                light = (cy - y) / r + (rnd(seed + 3, x, y) - 0.5) * 1.1
                tile.set(x, y, LEAF[4 if light > 0.62 else 3 if light > 0 else 2 if light > -0.65 else 1])


def dial():
    """A stone drum's face: a sunk disc for the number inside a ring with ten notches."""
    tile = Tile.of("garden_carved_stone")
    for y in range(N):
        for x in range(N):
            dx, dy = x - 15.5, y - 15.5
            d, a = math.hypot(dx, dy), math.atan2(dy, dx)
            if d <= 14.6:
                light = -(dx * 0.6 + dy * 0.8) / max(d, 0.1)
                tile.px[y][x] = STONE[0] if d > 13.8 else STONE[4 if light > 0.4 else 3 if light > -0.3 else 2]
                if 11.4 < d < 13.4 and abs(((a / math.tau * 10) + 0.5) % 1 - 0.5) < 0.07:
                    tile.px[y][x] = AMBER[1]
    return sunk(tile, lambda x, y: math.hypot(x - 15.5, y - 15.5) < 10.9)


def dial_top():
    """The drum from above: grooves a hand turns it by round a raised hub."""
    relief = rock.framed(rock.Relief(521, 0.8, wraps=False), 1, 0.6)

    def amount(x, y):
        dx, dy = x - 15.5, y - 15.5
        d = math.hypot(dx, dy)
        if d > 14.4:
            return -1.6
        if d > 6.5:
            return 1.4 - (2.4 if (math.atan2(dy, dx) / math.tau * 12) % 1 < 0.34 else 0)
        return -1.2 if d > 5.4 else 1.2 - 0.12 * d
    tile = Tile()
    tile.px = relief.carve(amount).texels()
    return tile


def pull_knob():
    """The knob's stone, turned round and worn smooth by hands, with an amber band."""
    tile = Tile()
    for y in range(N):
        for x in range(N):
            around = math.sin(math.pi * (x % 8 + 0.5) / 8)
            tone = 2.4 + 2.6 * around - (x % 8) * 0.22 + 0.9 * (rock.noise((x / 3, y / 3), 50) - 0.5)
            tile.px[y][x] = rock.shade(rock.STONE, tone)
            if 8 <= y <= 12:
                tile.px[y][x] = AMBER[(0, 4, 3, 2, 0)[y - 8]]
    return tile


# ---- the things to count, the crumbs and the vines --------------------------------------------------------------------

def clover_leaf(tile, cx, cy, r):
    """Four hearts round a stalk, each notched at its end and marked with a pale chevron."""
    for i in range(4):
        a = -math.pi / 2 + i * math.pi / 2
        ux, uy = math.cos(a), math.sin(a)
        for y in range(N):
            for x in range(N):
                dx, dy = x + 0.5 - cx, y + 0.5 - cy
                along, across = (dx * ux + dy * uy) / r, abs(-dx * uy + dy * ux) / r
                # A heart: two round lobes over a point at the stalk
                lobe = math.hypot(along - 0.66, across - 0.21) < 0.3
                taper = 0.06 < along < 0.66 and across < 0.08 + along * 0.62
                if not (lobe or taper) or (along > 0.78 and across < 0.07):
                    continue
                rim = math.hypot(along - 0.66, across - 0.21) > 0.22 and (along > 0.6 or across > along * 0.62 - 0.02)
                shade = 1 if rim else 3 if dx + dy < 0 else 2
                if abs(along + across * 0.6 - 0.62) < 0.055 and not rim:
                    shade = 4
                tile.set(x, y, LEAF[shade])


def great_clover():
    tile = Tile()
    for y in range(14, N):
        tile.set(15, y, STEM[2])
        tile.set(16, y, STEM[1])
    blade(tile, 16, 29, -0.5, 9, 1.6, STEM)
    blade(tile, 15, 28, math.pi + 0.5, 9, 1.6, STEM)
    clover_leaf(tile, 16, 12, 13)
    return tile


def lily_bloom(tile, cx, cy, r):
    """An open lily from the side: three petals before, two folded back, long amber stamens."""
    leaf = lambda t: math.sin(min(1.0, 0.2 + t * 0.86) * math.pi) ** 0.8
    foot = cy + r * 0.75
    for angle in (-2.75, -0.39):
        petal(tile, cx, foot, angle, r * 1.15, r * 0.24, leaf, [PINK[0], PINK[0], PINK[1], PINK[2]], start=0)
    for angle in (-2.2, -0.94, -math.pi / 2):
        petal(tile, cx, foot, angle, r * 1.5, r * 0.33, leaf, PINK, start=0)
    for dx, h in ((-3, 0.95), (0, 1.2), (3, 0.95)):
        for i in range(int(r * h * 0.7)):
            tile.set(cx + dx * i / (r * 0.7), foot - 3 - i, CREAM[2])
        tile.set(cx + dx * h, foot - 3 - int(r * h * 0.7), AMBER[2])
        tile.set(cx + dx * h - 1, foot - 3 - int(r * h * 0.7), AMBER[3])


def great_lily():
    tile = Tile()
    for y in range(18, N):
        tile.set(15, y, STEM[2])
        tile.set(16, y, STEM[1])
    blade(tile, 16, 30, -0.75, 13, 2.4, STEM)
    blade(tile, 15, 30, math.pi + 0.75, 13, 2.4, STEM)
    lily_bloom(tile, 16, 11, 11)
    return tile


def crumbs():
    tile = Tile()
    clod = (".ll.", "lmmd", "dmdd", ".dd.")
    crumb = ("ll", "md")
    shades = {"l": EARTH[4], "m": EARTH[3], "d": EARTH[1]}
    for x, y in ((6, 9), (19, 5), (13, 18), (24, 20), (5, 24)):
        tile.stamp(clod, x, y, shades)
    for i in range(26):
        x, y = int(rnd(70, i) * 29) + 1, int(rnd(71, i) * 29) + 1
        tile.stamp(crumb if i % 3 else ("m",), x, y, shades)
    return tile


IVY = ("..dd...", ".dllmd.", "dlhlmmd", "dllmmmd", ".dlmmd.", "..dmd..", "...d...")


def curtain():
    """Ivy strands hung so close that nothing shows between them, a few amber specks of light in the gaps."""
    tile = Tile(LEAF[0])
    for i in range(96):
        k = 0 if i < 40 else 1
        shades = {"d": LEAF[k], "m": LEAF[k + 1], "l": LEAF[k + 2], "h": LEAF[k + 3]}
        x0, y0 = int(rnd(80, i) * N), int(rnd(81, i) * N)
        for dy, row in enumerate(IVY):
            for dx, c in enumerate(row):
                if c != ".":
                    tile.set((x0 + dx) % N, (y0 + dy) % N, shades[c])
    dark = [(x, y) for y in range(2, 30) for x in range(2, 30)
            if tile.px[y][x] in (LEAF[0], LEAF[1]) and tile.px[y + 1][x] in (LEAF[0], LEAF[1])]
    for i in range(11):
        x, y = dark[int(rnd(82, i) * len(dark))]
        tile.set(x, y, AMBER[4])
        tile.set(x, y + 1, AMBER[2])
    return tile


# ---- the pictures -----------------------------------------------------------------------------------------------------

DIGITS = (
    "01110 11011 11011 11011 11011 11011 01110", "00110 01110 11110 00110 00110 00110 11111", "01110 11011 00011 00110 01100 11000 11111",
    "11110 00011 00011 01110 00011 00011 11110", "00011 00111 01111 11011 11111 00011 00011", "11111 11000 11110 00011 00011 11011 01110",
    "01110 11000 11000 11110 11011 11011 01110", "11111 00011 00011 00110 00110 01100 01100", "01110 11011 11011 01110 11011 11011 01110",
    "01110 11011 11011 01111 00011 00011 01110")


def digit_icon(number):
    tile = Tile()
    for r, row in enumerate(DIGITS[number].split()):
        for c, on in enumerate(row):
            if on == "0":
                continue
            for y in range(4):
                for x in range(4):
                    tile.set(6 + c * 4 + x, 2 + r * 4 + y, AMBER[4] if y == 0 and (r == 0 or DIGITS[number].split()[r - 1][c] == "0") else AMBER[3])
    return tile.outlined()


def pip_icon():
    tile = Tile()
    heart(tile, 16, 16, 13, [AMBER[2], AMBER[3], AMBER[4]])
    return tile.outlined()


def arrow_icon(turns):
    """An arrow to the right, turned clockwise a quarter turn at a time."""
    tile = Tile()
    for y in range(N):
        for x in range(N):
            px, py = x - 15.5, y - 15.5
            for _ in range(turns):
                px, py = py, -px
            if (-13 <= px <= 2 and abs(py) <= 4) or (2 < px <= 13.5 and abs(py) <= 13.5 - px):
                tile.set(x, y, STEEL[3] if y < 15 or x < 6 else STEEL[2])
    return tile.outlined()


def blossom_icon(color):
    tile = Tile()
    BLOSSOMS[color](tile, 16, 15 if color == "orange" else 16, 14, PETALS[color])
    return tile.outlined()


def mushroom_icon():
    tile = Tile()
    for y in range(N):
        for x in range(N):
            dx, dy = x - 15.5, y - 17
            if dy <= 0 and math.hypot(dx / 14, dy / 13) < 1:
                tile.set(x, y, AMBER[2] if dy > -3 else AMBER[3])
            elif 0 < dy < 12 and abs(dx) < 4.5 + dy * 0.1:
                tile.set(x, y, CREAM[2] if dx < 1 else CREAM[1])
    for cx, cy, r in ((10, 12, 2.6), (19, 8, 2.8), (24, 14, 1.9)):
        heart(tile, cx, cy, r, [GLOW, GLOW, GLOW])
    return tile.outlined()


GLOW = (255, 244, 196, 255)


def clover_icon():
    tile = Tile()
    for y in range(18, 31):
        tile.set(16 + (y - 18) // 5, y, STEM[2])
        tile.set(17 + (y - 18) // 5, y, STEM[1])
    clover_leaf(tile, 16, 14, 14)
    return tile.outlined()


def lily_icon():
    tile = Tile()
    lily_bloom(tile, 16, 16, 13)
    return tile.outlined()


STATUE = ("....0000....", "...033330...", "...032230...", "...033330...", "....0220....", "..00333300..", ".0333333330.", ".0320220230.",
          ".0320330230.", ".0320330230.", "..00333300..", "...032230...", "...032230...", "...032230...", ".0033333300.", ".0333333330.")


def statue_icon():
    tile = Tile()
    for r, row in enumerate(STATUE):
        for c, v in enumerate(row):
            if v in "023":
                for oy in range(2):
                    for ox in range(2):
                        tile.set(4 + c * 2 + ox, r * 2 + oy, {"0": INK, "2": STONE[2], "3": STONE[4]}[v])
    return tile


def wall_icon():
    """A piece of earth wall with a black crack down it."""
    tile = Tile()
    for y in range(2, 30):
        for x in range(2, 30):
            tile.set(x, y, EARTH[4] if x < 4 or y < 4 else EARTH[2] if x > 27 or y > 27 else EARTH[3])
    crack = [(16, 4), (14, 8), (18, 12), (13, 17), (17, 21), (14, 25), (16, 28)]
    crack += [(18, 12), (23, 15), (25, 19)]
    for (x0, y0), (x1, y1) in list(zip(crack, crack[1:]))[:6] + [(crack[7], crack[8]), (crack[8], crack[9]), ((13, 17), (7, 19))]:
        for i in range(17):
            x, y = x0 + (x1 - x0) * i / 16, y0 + (y1 - y0) * i / 16
            tile.set(x, y, INK)
            tile.set(x + 1, y, INK)
    return tile.outlined()


def chest_icon():
    tile = Tile()
    for y in range(6, 28):
        for x in range(3, 29):
            if y == 6 and x in (3, 28):
                continue
            tile.set(x, y, EARTH[4] if y < 14 else EARTH[3] if x < 26 else EARTH[2])
            if x in (6, 7, 24, 25):
                tile.set(x, y, LEAF[4])
            if y == 14:
                tile.set(x, y, INK)
    for y in range(12, 19):
        for x in range(13, 19):
            tile.set(x, y, AMBER[4] if y == 12 or x == 13 else AMBER[3])
    tile.set(15, 15, INK)
    tile.set(16, 15, INK)
    tile.set(15, 16, INK)
    tile.set(16, 16, INK)
    return tile.outlined()


def pickaxe_icon():
    tile = Tile()
    for i in range(22):
        for w in range(3):
            tile.set(4 + i + w, 28 - i, EARTH[4] if w == 0 else EARTH[3])
    for y in range(N):
        for x in range(N):
            dx, dy = x - 7, y - 24
            d, a = math.hypot(dx, dy), math.atan2(-dy, dx)
            if 0.12 < a < math.pi / 2 - 0.12:
                thick = 3.0 * math.sin((a - 0.12) / (math.pi / 2 - 0.24) * math.pi) ** 0.6
                if abs(d - 21) < thick:
                    tile.set(x, y, STEEL[3] if d > 21.6 else STEEL[2])
    return tile.outlined()


def torch_icon():
    tile = Tile()
    for y in range(15, 31):
        for x in range(14, 18):
            tile.set(x, y, EARTH[4] if x < 16 else EARTH[2])
    for y in range(1, 17):
        t = (y - 1) / 15
        half = 6.5 * math.sin(min(1, 0.05 + t * 0.85) * math.pi) ** 0.8
        for x in range(N):
            u = abs(x + 0.5 - 16)
            if u <= half:
                tile.set(x, y, GLOW if u < half * 0.35 and y > 7 else AMBER[4] if u < half * 0.65 else AMBER[2])
    return tile.outlined()


def eye_icon():
    tile = Tile()
    for y in range(N):
        for x in range(N):
            dx, dy = x + 0.5 - 16, y + 0.5 - 16
            if abs(dy) < 9.5 * (1 - (dx / 15) ** 2):
                d = math.hypot(dx, dy)
                tile.set(x, y, INK if d < 2.8 else AMBER[3] if d < 6.5 else STEEL[3])
    tile.set(14, 13, STEEL[3])
    return tile.outlined()


def disc(tile, cx, cy, r, colors):
    """A round face lit from its upper left."""
    for y in range(N):
        for x in range(N):
            dx, dy = x + 0.5 - cx, y + 0.5 - cy
            if math.hypot(dx, dy) <= r:
                tile.set(x, y, colors[2] if dx + dy < -r * 0.45 else colors[1] if dx + dy < r * 0.7 else colors[0])


def moon_icon():
    tile = Tile()
    disc(tile, 14, 16, 13.5, STEEL[1:])
    for y in range(N):
        for x in range(N):
            if math.hypot(x + 0.5 - 21, y + 0.5 - 13) <= 11.5:
                tile.px[y][x] = CLEAR
    return tile.outlined()


def sun_icon():
    tile = Tile()
    for i in range(8):
        petal(tile, 16, 16, i * math.tau / 8, 15, 3.0, lambda t: 1 - t * 0.85, [AMBER[1], AMBER[2], AMBER[3], AMBER[3]], start=7)
    disc(tile, 16, 16, 8, AMBER[2:])
    return tile.outlined()


def star_icon():
    tile = Tile()
    for i in range(5):
        petal(tile, 16, 17, -math.pi / 2 + i * math.tau / 5, 15.5, 6.0, lambda t: 1 - t, [STEEL[1], STEEL[2], STEEL[3], STEEL[3]], start=0)
    disc(tile, 16, 17, 4, [STEEL[2], STEEL[3], STEEL[3]])
    return tile.outlined()


def plant_icon(name):
    """The plant as it stands in the world: its own tile, as large as whole texels allow, in the middle."""
    source = Tile.of(name)
    xs = [x for y in range(N) for x in range(N) if source.px[y][x][3]]
    ys = [y for y in range(N) for x in range(N) if source.px[y][x][3]]
    width, height = max(xs) - min(xs) + 1, max(ys) - min(ys) + 1
    scale = max(1, min((N - 2) // width, (N - 2) // height))
    left, top = (N - width * scale) // 2, (N - height * scale) // 2
    tile = Tile()
    for y in range(height * scale):
        for x in range(width * scale):
            tile.set(left + x, top + y, source.px[min(ys) + y // scale][min(xs) + x // scale])
    return tile.outlined()


def square_icon(colors):
    """A floor tile from above: a lit upper left edge, a dark lower right one."""
    tile = Tile()
    for y in range(2, 30):
        for x in range(2, 30):
            tile.set(x, y, colors[3] if x < 5 or y < 5 else colors[0] if x > 26 or y > 26 else colors[2 if (x + y) % 9 < 4 else 1])
    return tile


def footprints_icon():
    tile = Tile()
    for cx, cy in ((10, 19), (22, 12)):
        for y in range(N):
            for x in range(N):
                dx, dy = x + 0.5 - cx, y + 0.5 - cy
                if math.hypot(dx / 4.6, (dy + 2) / 6.5) < 1 or math.hypot(dx / 3.6, (dy - 7.5) / 3.4) < 1:
                    tile.set(x, y, AMBER[4] if dx < -1 else AMBER[3])
    return tile.outlined()


def any_flower_icon():
    """A flower of no color in particular: six gray-green petals on a stem with a leaf."""
    tile = Tile()
    plain = [STONE[0], STONE[2], STONE[4], STEEL[3]]
    for y in range(18, 31):
        tile.set(15, y, STEM[3])
        tile.set(16, y, STEM[2])
        tile.set(17, y, STEM[1])
    blade(tile, 17, 29, -0.6, 10, 2.4, STEM)
    for i in range(6):
        petal(tile, 16, 11, i * math.tau / 6, 11, 3.4, lambda t: 0.55 + 0.45 * math.sin(t * math.pi) if t < 0.93 else 0.5, plain, start=2)
    heart(tile, 16, 11, 3.6, [AMBER[1], AMBER[2], AMBER[4]])
    return tile.outlined()


ICONS = [lambda color=color: blossom_icon(color) for color in ("red", "yellow", "blue", "white", "violet", "orange")] + [
    pip_icon, lambda: arrow_icon(2), lambda: arrow_icon(0), lambda: arrow_icon(3), lambda: arrow_icon(1), mushroom_icon, clover_icon,
    lily_icon, statue_icon, wall_icon, chest_icon, pickaxe_icon, torch_icon, eye_icon, any_flower_icon,
] + [lambda number=number: digit_icon(number) for number in range(10)] + [moon_icon, sun_icon, star_icon] + [
    lambda name=name: plant_icon(name) for name in ("honey_mushroom", "glow_mushroom", "buttercup", "poppy", "cornflower", "rose", "garden_tuft")
] + [lambda: square_icon([LEAF[2], LEAF[4], AMBER[3], AMBER[4]]), lambda: square_icon([FIELD[1], STONE[0], STONE[0], STONE[1]]), footprints_icon, Tile]


def sheet():
    img = Image.new("RGBA", (N * len(ICONS), N))
    for i, draw in enumerate(ICONS):
        img.paste(draw().image(), (i * N, 0))
    return img


def glow(tile, lit):
    """The tile's mask: white where its color is one of lit."""
    mask = Tile((0, 0, 0, 255))
    for y in range(N):
        for x in range(N):
            if tile.px[y][x] in lit:
                mask.px[y][x] = (255, 255, 255, 255)
    return mask


def outputs():
    drawn = {
        "garden_flower_stem": flower_stem(), "garden_mural": mural(True, True), "garden_mural_left": mural(False, True),
        "garden_mural_middle": mural(False, False), "garden_mural_right": mural(True, False), "garden_dial": dial(),
        "garden_dial_top": dial_top(), "garden_pull_knob": pull_knob(), "garden_great_clover": great_clover(),
        "garden_great_lily": great_lily(), "garden_crumbs": crumbs(), "garden_curtain": curtain()}
    lit = {"garden_curtain": AMBER}
    for color, colors in PETALS.items():
        drawn[f"garden_flower_{color}_closed"] = flower_closed(color)
        drawn[f"garden_flower_{color}_open"] = flower_open(color)
        lit[f"garden_flower_{color}_open"] = colors[1:] + PETALS["yellow"][2:]
    files = {BLOCKS / f"{name}.png": tile.image() for name, tile in drawn.items()}
    for name, colors in lit.items():
        files[MASKS / f"{name}.png"] = glow(drawn[name], set(colors)).image()
    files[SHEET] = sheet()
    return files


def write(files):
    """Writes the files, or with --check compares them and exits 1 when one differs."""
    check = "--check" in sys.argv[1:]
    differ = False
    for path, img in files.items():
        if check:
            same = path.exists() and Image.open(path).convert("RGBA").tobytes() == img.tobytes()
            if not same:
                print(f"DIFFERS: {path.relative_to(ROOT)}")
            differ |= not same
        else:
            path.parent.mkdir(parents=True, exist_ok=True)
            img.save(path)
            print(f"wrote {path.relative_to(ROOT)}")
    sys.exit(1 if differ else 0)


if __name__ == "__main__":
    write(outputs())
