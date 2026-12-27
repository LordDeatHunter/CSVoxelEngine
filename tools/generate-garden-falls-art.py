"""Placeholder art of the Lost Garden's restoring waterfall (logged in USER_TODO.md; replace the PNGs, then delete this
script).

Writes to OpenGLTest/assets/textures/:
  blocks/restoring_water.png     32x32, the fluid's tile: milky jade in slow slanting folds (the shader adds the glow)
  blocks/garden_wet_rock.png     32x32, the cliff behind the fall: dark ledges with a wet shine and moss in the joints
  blocks/garden_pool_bed.png     32x32, the pool's floor: round pebbles in a warm glowing silt
  blocks_emissive/garden_pool_bed.png     its mask (white glows, black does not)
  blocks/petrified_key.png       32x32, the skin of the key on models/block/garden_petrified_key.json
  items/petrified_*.png          32x32: the garden's key, an apple, a flask and an orb turned to stone (their own sprites,
                                 read and never written, in the stone ramp), a stone hummingbird and a thorny stone bulb
  blocks/petrified_{turf_top,turf_side,earth,stony_earth,loose_earth,cobble,leaves,leaves_fringe,root_side,root_end,vine,
                    grass,fern,bush,bush_spray,flower,mushroom}.png     32x32: the garden's own tiles in the stone ramp, cracked
Small fixed palettes, separated ramps, hard pixels; every texel comes from a fixed rule, so re-running reproduces every file.
Run from anywhere:
    python tools/generate-garden-falls-art.py [--check]     (--check only compares; exit 1 when a file differs)

The turf top is written 32x32: run tools/generate-turf-sheets.py afterwards to make it the 3x3 sheet the block needs.
"""
import math
import sys
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
TEXTURES = ROOT / "OpenGLTest" / "assets" / "textures"
N = 32
CLEAR = (0, 0, 0, 0)


def ramp(hexes, alpha=255):
    return [tuple(bytes.fromhex(h)) + (alpha,) for h in hexes.split()]


# Every ramp runs dark to light
WATER = ramp("3f9c8f 52b3a0 6cc9b2 97e0c8", 224)
ROCK = ramp("141d22 233036 35464c 4b6065 68807f a3bdb6")
MOSS = ramp("263f32 426939 57803d 91ae54")  # the bush of garden_greens.py
PEBBLE = ramp("2f3c3c 4a5b58 6a7e77 8fa397 b6c6b4")
SILT = ramp("a8651c e09a34 ffc75c ffeaa6")
STONE = ramp("1a2325 384646 596a68 80928c aebcb2 dde6da")


# Colder than stone looks: the garden's amber light would turn a plain gray into earth
SLATE = ramp("131b27 2a3d54 4d6886 7a99b9 abc4dd e4f0fa")


def rnd(*key):
    """A fixed 0..1 value per integer key."""
    h = 2166136261
    for k in key:
        h = ((h ^ (k & 0xFFFFFFFF)) * 16777619) & 0xFFFFFFFF
        h ^= h >> 13
    h = (h * 0x5BD1E995) & 0xFFFFFFFF
    return ((h ^ (h >> 15)) & 0xFFFFFF) / 0x1000000


def picture(texel):
    img = Image.new("RGBA", (N, N))
    img.putdata([texel(x, y) for y in range(N) for x in range(N)])
    return img


def wrapped(d):
    return (d + N / 2) % N - N / 2


def water():
    def texel(x, y):
        turn = math.tau / N
        v = (math.sin((2 * x + y) * turn + 1.4 * math.sin((y - x) * turn))
             + 0.7 * math.sin((x - 3 * y) * turn + 2.1) + 0.45 * math.sin((5 * x + 2 * y) * turn + 0.6))
        v += (rnd(x, y, 5) - 0.5) * 0.5
        return WATER[3 if v > 1.35 else 2 if v > 0.35 else 1 if v > -0.8 else 0]
    return picture(texel)


def cells(points, stretch):
    """For every texel its nearest point, how far it is and how much farther the next one is, wrapping at the edges."""
    def at(x, y):
        found = sorted((math.hypot(wrapped(x + 0.5 - px), wrapped(y + 0.5 - py) * stretch), i) for i, (px, py) in enumerate(points))
        return found[0][1], found[0][0], found[1][0] - found[0][0]
    return at


def wet_rock():
    # Flat ledges: points in rows, each row shifted, and distances counted steeper upright
    points = [((c * 10.67 + (r % 2) * 5.3 + rnd(c, r, 1) * 4) % N, r * 6.4 + 3.2 + rnd(c, r, 2) * 1.6) for r in range(5) for c in range(3)]
    at = cells(points, 1.9)

    def texel(x, y):
        i, _, edge = at(x, y)
        _, _, above = at(x, y - 1)
        if edge < 1.0:
            return MOSS[1 + int(rnd(x, y, 9) * 3)] if rnd(i, 3) < 0.34 and rnd(x, y, 8) < 0.8 else ROCK[0]
        px, py = points[i]
        up = -wrapped(y + 0.5 - py) * 0.42 - wrapped(x + 0.5 - px) * 0.06
        if above < 1.0:
            # The wet lip of a ledge catches the light in short runs
            return ROCK[5] if rnd(x // 3, i, 4) < 0.4 else ROCK[4]
        shade = 2 + up * 0.75 + (rnd(i, 6) - 0.5) * 0.8 + (rnd(x, y, 7) - 0.5) * 1.1
        return ROCK[max(1, min(4, round(shade)))]
    return picture(texel)


def pool_bed():
    points = [((c * 8 + (r % 2) * 4 + rnd(c, r, 21) * 3.4) % N, (r * 8 + 4 + rnd(c, r, 22) * 3.4) % N) for r in range(4) for c in range(4)]
    size = [2.7 + rnd(i, 23) * 1.9 for i in range(len(points))]
    at = cells(points, 1.0)

    def texel(x, y):
        i, far, edge = at(x, y)
        if far > size[i] or edge < 0.7:
            # Bright in the middle of a gap, darker against the stones
            depth = far - size[i] + (rnd(x, y, 24) - 0.5) * 1.3
            return SILT[3 if depth > 1.7 else 2 if depth > 0.8 else 1 if depth > 0 else 0]
        px, py = points[i]
        light = -(wrapped(x + 0.5 - px) * 0.5 + wrapped(y + 0.5 - py)) / size[i]
        if far > size[i] - 0.9 and light < 0.3:
            return PEBBLE[0]
        return PEBBLE[max(1, min(4, round(2.1 + light * 1.7 + (rnd(x, y, 25) - 0.5) * 0.9)))]
    return picture(texel)


def mask(img, lit):
    return picture(lambda x, y: (255, 255, 255, 255) if img.getpixel((x, y)) in lit else (0, 0, 0, 255))


def luminance(c):
    return 0.3 * c[0] + 0.59 * c[1] + 0.11 * c[2]


def crack(img, points):
    """A dark line through the points, a light texel under it now and then; only where there is stone."""
    for (x0, y0), (x1, y1) in zip(points, points[1:]):
        steps = max(abs(x1 - x0), abs(y1 - y0))
        for s in range(steps + 1):
            x, y = round(x0 + (x1 - x0) * s / steps), round(y0 + (y1 - y0) * s / steps)
            if img.getpixel((x, y))[3]:
                img.putpixel((x, y), STONE[0])
                if x < N - 1 and s % 2 and img.getpixel((x + 1, y))[3] and img.getpixel((x + 1, y)) != STONE[0]:
                    img.putpixel((x + 1, y), STONE[5])
    return img


def moss(img, cx, cy, r):
    """A tuft of moss on the stone about a point."""
    for y in range(N):
        for x in range(N):
            d = math.hypot(x - cx, (y - cy) * 1.3) + (rnd(x, y, 31) - 0.5) * 1.6
            if d < r and img.getpixel((x, y))[3] and img.getpixel((x, y)) != STONE[0]:
                img.putpixel((x, y), MOSS[3 if y < cy and rnd(x, y, 32) < 0.6 else 2 if d < r * 0.7 else 1])
    return img


def petrify(source, cracks, tuft):
    """A sprite in stone: its shades ranked from dark to light onto the stone ramp, its outline kept, cracks and moss."""
    with Image.open(TEXTURES / source) as opened:
        img = opened.convert("RGBA")
    shades = sorted({luminance(c) for _, c in img.getcolors(4096) if c[3]})
    low, high = shades[0], shades[-1]

    def texel(x, y):
        c = img.getpixel((x, y))
        if not c[3]:
            return CLEAR
        edge = any(not (0 <= x + ox < N and 0 <= y + oy < N) or not img.getpixel((x + ox, y + oy))[3]
                   for ox, oy in ((-1, 0), (1, 0), (0, -1), (0, 1)))
        if edge:
            return STONE[0]
        level = 1.2 + 3.6 * (luminance(c) - low) / (high - low) + (rnd(x, y, 33) - 0.5) * 0.7
        return STONE[max(1, min(5, round(level)))]
    out = picture(texel)
    for line in cracks:
        crack(out, line)
    return moss(out, *tuft)


def petrify_tile(source, cracks=()):
    """A block's tile in stone: its own colors, ranked from dark to light, spread evenly over the slate ramp."""
    with Image.open(TEXTURES / "blocks" / f"{source}.png") as opened:
        img = opened.convert("RGBA")
    if img.width == 3 * N:
        img = img.crop((N, N, 2 * N, 2 * N))  # a 3x3 edge sheet: its top is the middle tile
    shades = sorted({c for _, c in img.getcolors(4096) if c[3]}, key=luminance)
    level = {c: SLATE[round(i * 4 / max(1, len(shades) - 1)) + 1] for i, c in enumerate(shades)}
    out = picture(lambda x, y: level[img.getpixel((x, y))] if img.getpixel((x, y))[3] else CLEAR)
    for line in cracks:
        for (x0, y0), (x1, y1) in zip(line, line[1:]):
            steps = max(abs(x1 - x0), abs(y1 - y0))
            for s in range(steps + 1):
                x, y = round(x0 + (x1 - x0) * s / steps), round(y0 + (y1 - y0) * s / steps)
                if out.getpixel((x, y))[3]:
                    out.putpixel((x, y), SLATE[0])
    return out


# What of the garden's blocks turns to stone: the new tile, the one it is made from and its cracks
CRACKED = [[(3, 0), (6, 7), (4, 13), (10, 19)], [(24, 31), (21, 25), (26, 18)]]
PETRIFIED = [
    ("turf_top", "garden_turf_top", CRACKED), ("turf_side", "garden_turf_side", ()), ("earth", "garden_earth", CRACKED),
    ("stony_earth", "garden_stony_earth", ()), ("loose_earth", "garden_loose_earth", ()),
    ("cobble", "garden_cobble", ()), ("leaves", "garden_leaves", CRACKED[1:]),
    ("leaves_fringe", "garden_leaves_fringe", ()), ("root_side", "garden_root_side", ()), ("root_end", "garden_root_end", ()),
    ("vine", "cliff_vine", ()), ("grass", "tall_grass_textureless", ()), ("fern", "fern_textureless", ()),
    ("bush", "bush_textureless", ()), ("bush_spray", "bush_spray_textureless", ()), ("flower", "cornflower", ()),
    ("mushroom", "honey_mushroom", ()),
]


# 0-5 the stone ramp upward: a hummingbird at rest, wings folded, its bill to the right
BIRD = """
................................
................................
................................
................00000...........
...............0554430..........
..............055444430.........
.............05544004330........
.............05444004333000.....
.............0444444333311100000
.............04444433322000.....
.............0444433322200......
............0344433332220.......
...........03554433332220.......
..........0355544433332210......
.........03555444333332210......
........035544433333332210......
.......0325443333322332210......
......03225433332223332210......
.....0322543322223333222100.....
....032224322223333322221000....
...032222222233333322221000.....
..03221122233333222222100.......
.03211002222222222221100........
0321100.00222222211100..........
0110000...0111111000............
000..000...00000................
.......000..0.00................
............0..0................
...........000000...............
.........0044433300.............
........044332222110............
........000000000000............
"""


def bird():
    lines = BIRD.strip().splitlines()
    assert len(lines) == N and all(len(line) == N for line in lines), [len(line) for line in lines]
    out = picture(lambda x, y: CLEAR if lines[y][x] == "." else STONE[int(lines[y][x])])
    crack(out, [(15, 12), (17, 15), (15, 18), (17, 21)])
    return moss(out, 10, 17, 2.6)


def bulb():
    """A stone ball with short thorns all round, overlapping scales on it and one of them ajar over something dark."""
    cx, cy, r = 16, 17, 10.5

    def solid(x, y):
        dx, dy = x + 0.5 - cx, y + 0.5 - cy
        d, a = math.hypot(dx, dy), math.atan2(dy, dx)
        thorn = abs((a * 9 / math.tau) % 1 - 0.5) * 2
        return d < r + 4.6 * max(0.0, 1 - thorn * 2.6)

    def texel(x, y):
        if not solid(x, y):
            return CLEAR
        if not all(solid(x + ox, y + oy) for ox, oy in ((-1, 0), (1, 0), (0, -1), (0, 1))):
            return STONE[0]
        dx, dy = x + 0.5 - cx, y + 0.5 - cy
        d = math.hypot(dx, dy)
        if d > r - 0.6:
            return STONE[4 if dx + dy < 0 else 2]
        # The slit it looks out of, a glint in it
        if abs(dy + 0.5 - 0.02 * dx * dx) < 1.7 - 0.045 * dx * dx:
            return MOSS[3] if (x, y) in ((13, 16), (18, 16)) else STONE[0]
        row = (dy + 12) / 5.0
        side = (dx + 12 + (int(row) % 2) * 3.5) / 7.0
        u, v = side % 1 - 0.5, row % 1
        if v > 0.98 - 1.5 * u * u and v < 1.25 - 1.5 * u * u:
            return STONE[1]
        light = 3.1 - (dx * 0.5 + dy) / r * 1.3 - (v - 0.4) * 0.9 + (rnd(x, y, 41) - 0.5) * 0.6
        return STONE[max(1, min(5, round(light)))]
    return moss(picture(texel), 10, 24, 3.0)


def key_skin():
    """The stone of the key lying on its pedestal: slanting facets like the bronze key's, worn and cracked."""
    def texel(x, y):
        band = (x * 2 + y + (x * 7 + y * 3) % 5) % 14
        shade = 5 if band < 2 else 4 if band < 6 else 3 if band < 11 else 2
        return STONE[1 if (x * 13 + y * 29) % 23 == 0 else shade]
    return crack(crack(picture(texel), [(4, 0), (9, 11), (6, 20), (12, 31)]), [(22, 2), (19, 13), (26, 22)])


def outputs():
    bed = pool_bed()
    return {
        "blocks/restoring_water": water(), "blocks/garden_wet_rock": wet_rock(), "blocks/garden_pool_bed": bed,
        "blocks_emissive/garden_pool_bed": mask(bed, SILT[1:]), "blocks/petrified_key": key_skin(),
        "items/petrified_key": petrify("ui/garden_key.png", [[(10, 16), (14, 18)], [(14, 25), (20, 27)]], (21, 8, 3.2)),
        "items/petrified_apple": petrify("items/apple.png", [[(20, 8), (17, 14), (21, 19), (18, 27)], [(17, 14), (10, 17)]], (7, 13, 3.6)),
        "items/petrified_flask": petrify("items/mana_draught.png", [[(17, 3), (16, 10), (19, 17), (15, 22), (17, 28)]], (12, 23, 3.0)),
        "items/petrified_orb": petrify("items/orb_growth.png", [[(8, 9), (13, 14), (12, 19), (17, 25)], [(13, 14), (21, 11)]], (21, 20, 3.0)),
        "items/petrified_hummingbird": bird(), "items/petrified_bulb": bulb(),
        **{f"blocks/petrified_{name}": petrify_tile(source, cracks) for name, source, cracks in PETRIFIED},
    }


def main():
    check = "--check" in sys.argv[1:]
    differ = False
    for name, img in outputs().items():
        path = TEXTURES / f"{name}.png"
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
