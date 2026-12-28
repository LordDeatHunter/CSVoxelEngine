"""Generate the art of the livestock's goods, all 32x32, under OpenGLTest/assets/textures:

    items/   raw_beef, cooked_beef, raw_buffalo_meat, cooked_buffalo_meat, cheese, soft_cheese_slice, dried_meat
    blocks/  milk_still, fresh_cheese, fresh_cheese_side, fresh_cheese_cut, cheese_rind, cheese_rind_side, cheese_cut

Run python -I tools/generate-livestock-item-sprites.py from the repository root.
"""
import math
from pathlib import Path

from PIL import Image

TEXTURES = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures"
SIZE = 32


def ramp(text):
    return [tuple(int(c[i:i + 2], 16) for i in (0, 2, 4)) for c in text.split()]


def noise(x, y, seed):
    h = (x * 374761393 + y * 668265263 + seed * 2147483647) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFF) / 65535


def pick(swatches, tone):
    return swatches[max(0, min(len(swatches) - 1, round(tone)))]


RAW = ramp("451222 6e1d30 97303c bb4a4b d6716a")
DARK_RAW = ramp("33101f 541a2a 762636 983b42 b85a55")
COOKED = ramp("33180f 552b1a 7a4325 9c5e34 bd8048")
DARK_COOKED = ramp("29140f 452318 643621 824d2d a26b3e")
DRIED = ramp("240e10 3f1718 5a221f 773127 95452f b5623f")
DRIED_FAT = ramp("a8795a cfa67c")
FAT = ramp("b58a78 dbb59f f3dcc6")
CRUST = ramp("7e4c26 ad763d d6a35e")
BONE = ramp("6b5548 a8947c d6c7a6 f1e8d0")
MILK = ramp("a9b3c4 cdd5df e6ebee f8f9f6")
CURD = ramp("b9ab8f d3c8ad e6dec7 f2edda faf7ea")
CHEESE = ramp("8f5518 c07f24 dda33a eec05a f7d983 fcebb0")
RIND = ramp("5a3a22 775029 94692f b08544 c9a263")
CURD_EDGE = ramp("7d6c52")


def outlined(pixels, edge, edges=None):
    out = dict(pixels)
    for (x, y), color in pixels.items():
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            spot = x + dx, y + dy
            if spot not in pixels and 0 <= spot[0] < SIZE and 0 <= spot[1] < SIZE:
                out[spot] = (edges or {}).get(color, edge)
    return out


def inside(x, y, points):
    """Even-odd test of a texel's middle against a polygon."""
    hit, px, py = False, x + 0.5, y + 0.5
    for (ax, ay), (bx, by) in zip(points, points[1:] + points[:1]):
        if (ay > py) != (by > py) and px < (bx - ax) * (py - ay) / (by - ay) + ax:
            hit = not hit
    return hit


def edge_distance(x, y, points):
    px, py, best = x + 0.5, y + 0.5, 99.0
    for (ax, ay), (bx, by) in zip(points, points[1:] + points[:1]):
        t = max(0.0, min(1.0, ((px - ax) * (bx - ax) + (py - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2)))
        best = min(best, math.hypot(px - ax - t * (bx - ax), py - ay - t * (by - ay)))
    return best


# A steak cut across the loin: broad above, a tail curling away below right
STEAK = [(4, 11), (7, 6.5), (13, 4), (20, 4.5), (25.5, 8), (28, 13), (27, 18.5), (23, 22), (20.5, 25), (17, 28), (13.5, 27.5),
         (12.5, 23.5), (9.5, 20.5), (5.5, 17)]


def t_bone(meat, fat):
    pixels = {}
    for y in range(SIZE):
        for x in range(SIZE):
            # The cut face sits on its own thickness, two texels lower
            if inside(x, y - 2, STEAK) and not inside(x, y, STEAK):
                pixels[x, y] = meat[1]
            if not inside(x, y, STEAK):
                continue
            depth = edge_distance(x, y, STEAK)
            light = 2.7 - (x - 16) * 0.05 - (y - 15) * 0.07
            grain = (x * 0.55 + y + 1.5 * math.sin(x * 0.5)) % 4.2
            color = pick(meat, light - (0.9 if grain < 1.1 else 0) + (0.7 if noise(x // 2, y, 5) > 0.86 else 0))
            if depth < 2.0 and (y < 14 or x > 22):
                color = fat[2 if y < 9 and noise(x, y, 3) > 0.3 else 1]
            elif depth < 2.9 and (y < 14 or x > 22) and noise(x // 2, y // 2, 6) > 0.5:
                color = fat[0]
            pixels[x, y] = color
    # The bone: a bar along the top of the cut and its stem down the middle
    for x in range(9, 24):
        y = round(10.4 - 0.10 * (x - 9))
        pixels[x, y], pixels[x, y + 1] = BONE[3], BONE[2 if x % 5 else 1]
    for y in range(10, 22):
        x = round(17.2 - (y - 10) * 0.22)
        pixels[x, y], pixels[x + 1, y] = BONE[3 if y < 17 else 2], BONE[1 if y > 11 else 2]
    return outlined(pixels, meat[0])


def rib(meat, fat):
    """A thick rib chop on its long bone, which runs up to the right."""
    pixels = {}
    for y in range(SIZE):
        for x in range(SIZE):
            t = max(0.0, min(1.0, ((x - 17) * 10.5 - (y - 14) * 10.5) / 220.5))
            bow = math.sin(t * math.pi) * 1.4
            d = math.hypot(x - 17 - t * 10.5 + bow * 0.7, y - 14 + t * 10.5 + bow * 0.7)
            knob = math.hypot(x - 27.6, y - 4.4)
            if d <= 1.75 or knob <= 2.5:
                shade = (x - 17) + (y - 14)
                pixels[x, y] = BONE[3 if shade < -0.2 or knob < 1.0 else 1 if shade > 2.2 else 2]
    for y in range(SIZE):
        for x in range(SIZE):
            dx, dy = x - 12.6, y - 18.8
            u, v = (dx - dy) / 1.414, (dx + dy) / 1.414
            r = math.hypot(u / 11.4, v / 9.2) + (noise(x // 3, y // 3, 2) - 0.5) * 0.05
            if r > 1:
                continue
            light = 2.7 - dx * 0.07 - dy * 0.10
            ring = math.hypot(u / 11.4 - 0.05, v / 9.2)
            if ring > 0.86:
                color = fat[2 if dx + dy < -6 else 1 if dx + dy < 7 else 0]
            elif 0.60 < ring < 0.70 and noise(x // 2, y // 2, 8) > 0.35:
                color = pick(meat, light - 1.3)
            else:
                streak = (u + 1.3 * math.sin(v * 0.7)) % 3.7 < 0.9
                color = pick(meat, light - (0.9 if streak else 0) + (0.8 if noise(x, y // 2, 4) > 0.9 else 0))
            pixels[x, y] = color
    return outlined(pixels, meat[0], {c: BONE[0] for c in BONE})


def wedge():
    """A wedge of aged cheese: its cut face with a few eyes toward the viewer, the rind at the back."""
    top = [(3, 15.5), (22, 6), (29, 11.5), (29, 13), (4, 17)]
    face = [(3, 16), (29, 12.4), (29, 22), (3, 26.5)]
    pixels = {}
    for y in range(SIZE):
        for x in range(SIZE):
            if inside(x, y, face):
                depth = (y - (16.0 - (x - 3) * 0.14)) / 10
                tone = 3.4 - depth * 1.4 - (x - 3) * 0.015
                tone += 0.6 if noise(x // 3, y, 7) > 0.8 else -0.6 if noise(x // 2, y, 9) < 0.14 else 0
                pixels[x, y] = pick(CHEESE, min(4, max(1.6, tone)))
                if x > 26:
                    pixels[x, y] = RIND[3 if x == 27 else 2]
                elif y > 24.6 - (x - 3) * 0.17:
                    pixels[x, y] = RIND[3]
            elif inside(x, y, top):
                pixels[x, y] = pick(CHEESE, 5 if noise(x // 2, y, 3) > 0.25 else 4)
                if (x - 22) * 5.5 - (y - 6) * 7 > -6 and x > 20:
                    pixels[x, y] = RIND[4]
    for cx, cy, r in ((9.5, 20.5, 1.9), (17.0, 17.6, 1.5), (21.6, 20.4, 1.3), (14.4, 23.0, 1.1)):
        for y in range(SIZE):
            for x in range(SIZE):
                d = math.hypot(x - cx, y - cy)
                if (x, y) in pixels and d <= r + 0.35:
                    pixels[x, y] = CHEESE[1 if d <= r - 0.2 and x - cx + y - cy < 0.6 else 2 if x - cx + y - cy < 1.2 else 5]
    return outlined(pixels, RIND[0])


def soft_slice():
    """A quarter of a soft cheese: its point toward the viewer's left, white paste on the cut face, the cloth-printed skin on
    top and round the back. No eyes and no dark rind, one ragged break where it crumbled."""
    top = [(3, 17), (17, 6), (25, 7.5), (29, 12.5), (28.5, 15.5), (4, 19)]
    face = [(3, 17.5), (24.5, 14.5), (24.5, 25), (4.5, 26.5), (3, 25)]
    back = [(24.5, 14.5), (29, 12.5), (28.5, 21.5), (24.5, 25)]
    pixels = {}
    for y in range(SIZE):
        for x in range(SIZE):
            if inside(x, y, top):
                weave = (x + y) % 4 == 0 and (x - y) % 8 < 5
                pixels[x, y] = CURD[3 if weave else 4]
            if inside(x, y, face):
                depth = (y - (17.5 - (x - 3) * 0.14)) / 10
                tone = 2.7 - depth * 1.5 + (soft(x, y, 27, 4) - 0.5) * 1.8
                pixels[x, y] = pick(CURD, max(0.8, tone))
            elif inside(x, y, back):
                pixels[x, y] = CURD[1 if x < 27 else 0]
    # The break runs down the cut face from its upper edge, lit along its right side
    for x, y in ((15, 17), (15, 18), (14, 19), (13, 20), (13, 21), (12, 22), (12, 23)):
        pixels[x, y], pixels[x + 1, y] = CURD[0], CURD[4]
    # Two crumbs' worth of holes at its low corner
    for x, y in ((20, 21), (21, 22), (7, 21)):
        pixels[x, y] = CURD[0]
    return outlined(pixels, CURD_EDGE[0])


# ---- block tiles ------------------------------------------------------------------------------------

def tile(paint):
    return {(x, y): paint(x, y) for y in range(SIZE) for x in range(SIZE)}


def soft(x, y, seed, size):
    """Smooth noise that repeats over the tile."""
    n = SIZE // size
    gx, gy = x / size, y / size
    ix, iy = int(gx), int(gy)
    fx, fy = gx - ix, gy - iy
    fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
    at = lambda a, b: noise(a % n, b % n, seed)
    return (at(ix, iy) * (1 - fx) + at(ix + 1, iy) * fx) * (1 - fy) + (at(ix, iy + 1) * (1 - fx) + at(ix + 1, iy + 1) * fx) * fy


def milk(x, y):
    """Still milk: broad pale swirls, a few bubbles."""
    v = soft((x + round(3 * soft(x, y, 2, 8))) % SIZE, y, 1, 8) * 0.7 + soft(x, y, 3, 4) * 0.3
    if noise(x, y, 11) > 0.992:
        return MILK[0]
    return MILK[3 if v > 0.5 else 2 if v > 0.27 else 1]


def curd_top(x, y):
    """Fresh cheese: white curd pressed in a cloth, its weave printed into the skin."""
    tone = 2.6 + (soft(x, y, 21, 8) - 0.5) * 2.4
    weave = (x + y) % 4 == 0 and (x - y) % 8 < 5
    return pick(CURD, tone - (1.0 if weave else 0) + (0.7 if noise(x, y, 22) > 0.93 else 0))


def curd_side(x, y):
    tone = 2.8 + (soft(x, y, 25, 8) - 0.5) * 1.8
    fold = (x + round(2 * soft(x, y, 26, 8))) % 8
    return pick(CURD, tone - (1.2 if fold == 0 else -0.6 if fold == 1 else 0))


def rind(swatches, seed):
    """A rind from above: mottled patches, rubbed paler on top of them, a few dark pits."""
    def paint(x, y):
        v = soft(x, y, seed, 8) * 0.6 + soft(x, y, seed + 1, 4) * 0.4
        tone = 1.1 + v * 3.2
        if noise(x, y, seed + 2) > 0.95:
            tone -= 1.4
        elif noise(x // 2, y, seed + 3) > 0.9:
            tone += 0.9
        return pick(swatches, tone)
    return paint


def rind_side(swatches, seed):
    """The same rind from the side, ringed by the boards it is turned on."""
    top = rind(swatches, seed)

    def paint(x, y):
        color = swatches.index(top(x, y))
        band = (y + round(1.4 * soft(x, 3, seed + 5, 8))) % 8
        return pick(swatches, color - (1 if band == 0 else -1 if band == 1 else 0))
    return paint


CRACKS = [(3, 4, 9), (19, 9, 11), (7, 17, 8), (22, 23, 8), (10, 28, 10)]


def curd_cut(x, y):
    """The inside of a soft cheese: pale crumbly paste, broken by a few ragged seams lit along their lower edge."""
    for n, (cx, cy, length) in enumerate(CRACKS):
        along = (x - cx) % SIZE
        if along >= length:
            continue
        across = (y - cy - round(3.4 * noise(along // 3, n, 33))) % SIZE
        if across < 2:
            return CURD[(1 if noise(x, n, 34) > 0.3 else 0) if across == 0 else 4]
    return pick(CURD, 2.8 + (soft(x, y, 28, 8) - 0.5) * 1.8 + (soft(x, y, 29, 4) - 0.5) * 1.4)


EYES = [(7, 6, 2.3), (20, 4, 1.5), (26, 13, 2.1), (13, 14, 1.4), (4, 21, 1.6), (18, 23, 2.4), (28, 27, 1.5), (10, 29, 1.7)]


def cut(x, y):
    """The inside: warm yellow with eyes, each dark under its upper left edge."""
    for cx, cy, r in EYES:
        dx, dy = (x - cx + 16) % 32 - 16, (y - cy + 16) % 32 - 16
        d = math.hypot(dx, dy)
        if d <= r:
            return CHEESE[1 if dx + dy < 0.2 else 2]
        if d <= r + 0.9 and dx + dy > 0.8:
            return CHEESE[5]
    return pick(CHEESE, 3.2 + (soft(x, y, 31, 8) - 0.5) * 1.8 + (-0.8 if noise(x // 3, y, 32) > 0.92 else 0))


def strip(top, bottom, half, wave, seed):
    """One curled strip of dried meat: a lit left edge, long dark fibers and a rim of dried fat broken along the right."""
    pixels = {}
    for y in range(top, bottom + 1):
        v = (y - top) / (bottom - top)
        middle, width = wave(v), half * min(1.0, 0.55 + 2.4 * min(v, 1.06 - v))
        left, right = round(middle - width), round(middle + width)
        turn = wave(v + 0.02) - wave(v - 0.02)
        for x in range(left, right + 1):
            u = (x - left) / max(1, right - left)
            # Where the strip curls toward the light it is a shade brighter
            tone = 2.6 - 2.0 * u + (0.6 if turn < -0.02 else -0.3)
            if x == left and v < 0.9:
                tone += 1.0
            # Two fibers follow the curl, each let go for a stretch
            for n, at in enumerate((0.36, 0.68)):
                if x == left + round(at * (right - left)) and noise(n, y // 5, seed) > 0.25:
                    tone -= 1.5
            pixels[x, y] = pick(DRIED[1:], tone)
        if noise(3, y // 4, seed) > 0.45 and 0.1 < v < 0.9:
            pixels[right, y] = DRIED_FAT[1 if y % 4 else 0]
    return outlined(pixels, DRIED[0])


def jerky():
    """Two curled strips of dried meat, one before the other."""
    pixels = strip(3, 25, 3.6, lambda v: 21.6 + 2.6 * math.sin(v * 6.4 + 0.4), 51)
    pixels.update(strip(5, 28, 4.0, lambda v: 10.8 + 2.8 * math.sin(v * 6.0 + 2.6), 64))
    return pixels


def write(folder, name, pixels):
    image = Image.new("RGBA", (SIZE, SIZE))
    for spot, color in pixels.items():
        image.putpixel(spot, color if len(color) == 4 else (*color, 255))
    image.save(TEXTURES / folder / f"{name}.png")
    print(name, len({c[:3] for c in pixels.values()}), "colors")


if __name__ == "__main__":
    write("items", "raw_beef", t_bone(RAW, FAT))
    write("items", "cooked_beef", t_bone(COOKED, CRUST))
    write("items", "raw_buffalo_meat", rib(DARK_RAW, FAT))
    write("items", "cooked_buffalo_meat", rib(DARK_COOKED, CRUST))
    write("items", "cheese", wedge())
    write("items", "soft_cheese_slice", soft_slice())
    write("items", "dried_meat", jerky())
    write("blocks", "milk_still", tile(milk))
    write("blocks", "fresh_cheese", tile(curd_top))
    write("blocks", "fresh_cheese_side", tile(curd_side))
    write("blocks", "fresh_cheese_cut", tile(curd_cut))
    write("blocks", "cheese_rind", tile(rind(RIND, 51)))
    write("blocks", "cheese_rind_side", tile(rind_side(RIND, 51)))
    write("blocks", "cheese_cut", tile(cut))
