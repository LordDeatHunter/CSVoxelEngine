"""Generates the farming textures (32x32 RGBA, deterministic):

blocks/  farmland_dry, farmland_wet (tops; the sides wear dirt), wheat_stage0..3, barley_stage0..3,
         wild_wheat, wild_barley, cotton_plant_picked (derived from cotton_plant: the bolls taken, the burrs open)
items/   primitive_hoe, iron_hoe, iron_hoe_head, wheat_seeds, barley_seeds, wheat, barley

Run from the repo root: python -I tools/generate-farming-textures.py
Every ramp is 4-8 contrasting shades, lit from the upper left (the pixel-art rules of the other generators).
"""
import math
import os
import random
import sys

from PIL import Image, ImageDraw

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures")
BLOCKS = os.path.join(ROOT, "blocks")
ITEMS = os.path.join(ROOT, "items")
S = 32


def hexc(h):
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) + (255,)


def ramp(*hexes):
    return [hexc(h) for h in hexes]


# Soil: the dirt tile's browns pushed darker for the turned earth; the wet soil darker and richer still
DRY_SOIL = ramp("36271a", "45331f", "564028", "684e30", "7c5f3a", "8f7046", "a58554")
WET_SOIL = ramp("1e150e", "291d13", "362719", "443120", "533d27", "654b30", "80643f")
PEBBLE = ramp("3c3c3c", "545454", "6f6f6f", "8a8a8a")

# Plant greens (the cotton plant's), the ripe wheat's gold and barley's straw, unripe barley's blue-green
STEM = ramp("0f4a36", "1a6a3e", "2f8a3c", "4fae42", "7ace4a", "afef5a")
GOLD = ramp("5e3f14", "84601e", "ab842c", "cfa83f", "e6c55c", "f6e28e")
STRAW = ramp("5c4b26", "7e6a35", "a28d4a", "c2ae62", "dccb82", "efe4b4")
BARLEY_GREEN = ramp("1f4f40", "2f6e52", "4a8f62", "6fae74", "9ccd8e")

OUTLINE = hexc("211919")
WOOD = ramp("3a2a22", "523a2a", "6f5134", "8c6a44")
FLINT = ramp("303131", "414444", "5b6060", "7a8181", "9aa2a2")
VINE = ramp("36492f", "477739", "569845", "63b84c")
IRON = ramp("282c34", "393e48", "555b67", "848c9a", "a9b1bd", "c4ccd7")
TWINE = ramp("5a4524", "7d6234", "a2854a", "c4a868")


def blank():
    return Image.new("RGBA", (S, S), (0, 0, 0, 0))


def put(img, x, y, c):
    if 0 <= x < S and 0 <= y < S:
        img.putpixel((x, y), c)


def opaque(img, x, y):
    return 0 <= x < S and 0 <= y < S and img.getpixel((x, y))[3] > 0


def outline(img, color=OUTLINE):
    """A 1 px outline on every transparent pixel that touches an opaque one (4-neighborhood)."""
    src = img.copy()
    for y in range(S):
        for x in range(S):
            if opaque(src, x, y):
                continue
            if any(opaque(src, x + dx, y + dy) for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                img.putpixel((x, y), color)


def save(img, folder, name):
    path = os.path.join(folder, name + ".png")
    img.save(path)
    print("wrote", os.path.relpath(path, ROOT))


# --- Farmland -----------------------------------------------------------------------------------------------------

def farmland(soil, wet, seed):
    """Four furrows across the tile: a lit ridge falling into a dark trough, broken by clods and the odd pebble."""
    rnd = random.Random(seed)
    img = blank()
    # Shade index by row within a furrow (period 8): ridge crest lit, its far slope down into the trough
    profile = [5, 4, 4, 3, 2, 1, 0, 2]
    for y in range(S):
        for x in range(S):
            i = profile[y % 8]
            # The furrow lines wobble a little along X so they read as hand-turned
            if (x * 7 + (y // 8) * 13) % 11 == 0 and y % 8 in (2, 5):
                i -= 1
            n = rnd.random()
            if n < 0.12:
                i -= 1
            elif n > 0.9:
                i += 1
            img.putpixel((x, y), soil[max(0, min(len(soil) - 2, i))])
    # Clods: small lumps on the ridges, lit top left
    for _ in range(14):
        cx, cy = rnd.randrange(S), rnd.choice([0, 1, 8, 9, 16, 17, 24, 25])
        put(img, cx, cy, soil[5])
        put(img, cx + 1, cy, soil[4])
        put(img, cx, cy + 1, soil[3])
        put(img, cx + 1, cy + 1, soil[2])
    # Pebbles in the troughs
    for _ in range(4):
        px, py = rnd.randrange(S - 1), rnd.choice([5, 13, 21, 29])
        put(img, px, py, PEBBLE[2])
        put(img, px + 1, py, PEBBLE[1])
        put(img, px, py + 1, PEBBLE[0])
    if wet:
        # Damp glints along the ridge crests and standing dark water in a few trough cells
        for _ in range(18):
            gx, gy = rnd.randrange(S), rnd.choice([0, 8, 16, 24])
            put(img, gx, gy, soil[6])
        for _ in range(10):
            wx, wy = rnd.randrange(S), rnd.choice([6, 14, 22, 30])
            put(img, wx, wy, soil[0])
    return img


# --- Crops --------------------------------------------------------------------------------------------------------

def stalk(img, x0, height, lean, stem, base=S - 1):
    """A 1 px stalk rising from the bottom row, curving by `lean` pixels at its top; returns the top (x, y)."""
    top = (x0, base)
    for t in range(height):
        f = t / max(1, height - 1)
        x = x0 + round(lean * f * f)
        y = base - t
        # Darker at the foot, lighter toward the head
        shade = 1 + min(len(stem) - 3, int(f * (len(stem) - 2)))
        put(img, x, y, stem[shade])
        top = (x, y)
    return top


def leaf(img, x, y, direction, length, stem):
    """A blade leaving the stalk at (x, y), rising outward: lit along its upper edge."""
    for i in range(1, length + 1):
        lx = x + direction * i
        ly = y - (i + 1) // 2
        put(img, lx, ly, stem[3] if i < length else stem[4])
        put(img, lx, ly + 1, stem[1])


def ear(img, x, top, rows, grain, awn=None, awn_len=0, droop=0):
    """A grain head hanging off (x, top): `rows` kernel rows two wide, lit left; barley's awns fan up from them."""
    for r in range(rows):
        y = top + r
        dx = round(droop * (r / max(1, rows - 1)) ** 2)
        left, right = x - 1 + dx, x + dx
        light = 4 if r % 2 == 0 else 3
        put(img, left, y, grain[light])
        put(img, right, y, grain[light - 2])
        # The kernels' seams: a dark notch on alternate sides
        put(img, left - 1 if r % 2 else right + 1, y, grain[1])
        if awn is not None and r < rows - 1 and r % 2 == 0:
            for a in range(1, awn_len + 1):
                top_shade = len(awn) - 1
                put(img, left - a, y - a, awn[top_shade - 1 if a < awn_len else top_shade])
                put(img, right + a, y - a, awn[top_shade - 2 if a < awn_len else top_shade - 1])
    put(img, x - 1, top - 1, grain[-1])


def crop_stage(kind, stage, seed):
    rnd = random.Random(seed)
    img = blank()
    ripe = stage == 3
    grain = (GOLD if kind == "wheat" else STRAW) if ripe else (STEM if kind == "wheat" else BARLEY_GREEN)
    stem = STEM if not ripe else (GOLD if kind == "wheat" else STRAW)
    heights = [7, 14, 23, 27][stage]
    columns = [3, 8, 12, 16, 20, 24, 28]
    for i, cx in enumerate(columns):
        h = heights - rnd.randrange(0, 4) - (2 if i % 2 else 0)
        lean = rnd.choice([-2, -1, 1, 2]) if stage >= 2 else rnd.choice([-1, 0, 1])
        if stage == 0:
            # A sprout: two short blades out of the soil
            put(img, cx, S - 1, STEM[1])
            leaf(img, cx, S - 1, -1, 2 + rnd.randrange(2), STEM)
            leaf(img, cx, S - 2, 1, 3 + rnd.randrange(2), STEM)
            stalk(img, cx, max(3, h - 2), 0, STEM)
            continue
        tx, ty = stalk(img, cx, h, lean, stem)
        # Leaves low on the stalk; a ripe crop's have dried to straw
        leaf_stem = stem if ripe else STEM
        leaf(img, cx + (0 if lean == 0 else 0), S - 4 - rnd.randrange(3), -1 if i % 2 else 1, 3 + stage, leaf_stem)
        if stage >= 2 and i % 2 == 0:
            leaf(img, cx + round(lean * 0.25), S - 10 - rnd.randrange(3), 1 if i % 2 else -1, 3, leaf_stem)
        if stage >= 2:
            rows = 6 if ripe else 5
            # A ripe head is heavy and nods over
            droop = (1 if lean > 0 else -1) * (2 if ripe else 0)
            awn = None
            if kind == "barley":
                awn = STRAW if ripe else BARLEY_GREEN
            ear(img, tx, ty - 1, rows, grain, awn, awn_len=3 if ripe else 2, droop=droop)
    return img


def wild_crop(kind, seed):
    """A wild stand: three or four thin, uneven stalks among grass blades, a few heads half ripe."""
    rnd = random.Random(seed)
    img = blank()
    grain = GOLD if kind == "wheat" else STRAW
    for cx in (5, 11, 18, 25):
        leaf(img, cx, S - 1, -1, 3 + rnd.randrange(3), STEM)
        leaf(img, cx + 1, S - 2, 1, 3 + rnd.randrange(3), STEM)
    for i, cx in enumerate((7, 14, 21, 27)):
        h = 22 - rnd.randrange(0, 7)
        lean = rnd.choice([-2, -1, 1, 2])
        tx, ty = stalk(img, cx, h, lean, STEM if i % 2 else STRAW)
        awn = STRAW if kind == "barley" else None
        ear(img, tx, ty - 1, 4, grain if i != 1 else STEM, awn, awn_len=2, droop=(1 if lean > 0 else -1))
    return img


# --- Picked cotton ------------------------------------------------------------------------------------------------

def cotton_picked():
    """The cotton plant with its bolls taken: each white boll cleared, the burr under it open and empty."""
    src = Image.open(os.path.join(BLOCKS, "cotton_plant.png")).convert("RGBA")
    img = src.copy()
    whites = {hexc(h)[:3] for h in ("a4adaf", "e9ecec", "f6f7f7", "d8dedf")}
    dark, mid, inner, light = hexc("3b2921"), hexc("4c3324"), hexc("715333"), hexc("96764f")
    tuft = hexc("d8dedf")
    seen = set()
    for y in range(S):
        for x in range(S):
            if (x, y) in seen or src.getpixel((x, y))[:3] not in whites or src.getpixel((x, y))[3] == 0:
                continue
            # Flood the boll
            stack, cells = [(x, y)], []
            seen.add((x, y))
            while stack:
                cx, cy = stack.pop()
                cells.append((cx, cy))
                for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    nx, ny = cx + dx, cy + dy
                    if (nx, ny) in seen or not (0 <= nx < S and 0 <= ny < S):
                        continue
                    p = src.getpixel((nx, ny))
                    if p[3] and p[:3] in whites:
                        seen.add((nx, ny))
                        stack.append((nx, ny))
            if len(cells) < 6:
                continue
            x0 = min(c[0] for c in cells)
            x1 = max(c[0] for c in cells)
            y1 = max(c[1] for c in cells)
            for c in cells:
                img.putpixel(c, (0, 0, 0, 0))
            # The burr's cup row (the boll's lowest): its hollow shows brown
            for cx in range(x0 + 1, x1):
                put(img, cx, y1, inner if (cx - x0) % 2 else light)
            put(img, x0, y1, dark)
            put(img, x1, y1, dark)
            # Four dried bracts curling up and out of the cup, lit on the left
            mid_x = (x0 + x1) // 2
            for bx, by, c in ((x0, y1 - 1, mid), (x0 - 1 if x0 > 0 else x0, y1 - 2, dark),
                              (mid_x - 1, y1 - 1, light), (mid_x - 1, y1 - 2, mid), (mid_x - 2, y1 - 3, dark),
                              (mid_x + 1, y1 - 1, inner), (mid_x + 2, y1 - 2, mid), (mid_x + 2, y1 - 3, dark),
                              (x1, y1 - 1, inner), (x1 + 1 if x1 < S - 1 else x1, y1 - 2, dark)):
                put(img, bx, by, c)
            # A wisp of fiber the picker left behind
            put(img, mid_x, y1 - 1, tuft)
    return img


# --- Items --------------------------------------------------------------------------------------------------------

def shade_line(img, a, b, width, ramp_, light_side=1):
    """A thick straight shaft from a to b, shaded across its width (lit on the upper left side)."""
    ax, ay = a
    bx, by = b
    length = math.hypot(bx - ax, by - ay)
    ux, uy = (bx - ax) / length, (by - ay) / length
    nx, ny = -uy, ux  # left normal
    for y in range(S):
        for x in range(S):
            px, py = x + 0.5 - ax, y + 0.5 - ay
            t = px * ux + py * uy
            d = px * nx + py * ny
            if t < -0.5 or t > length + 0.5 or abs(d) > width / 2:
                continue
            # Which side faces the light (up-left): the normal's dot with (-1, -1)
            facing = (nx * -1 + ny * -1) * light_side
            k = (d / (width / 2)) * (1 if facing > 0 else -1)
            idx = int(round((k + 1) / 2 * (len(ramp_) - 1)))
            # A grain fleck now and then
            if (x * 3 + y * 5) % 9 == 0:
                idx = max(0, idx - 1)
            img.putpixel((x, y), ramp_[max(0, min(len(ramp_) - 1, idx))])


def polygon(img, points, ramp_, light=(-1, -1)):
    """A filled polygon shaded by position along the light direction, with a bright rim on the lit edge."""
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).polygon(points, fill=255)
    xs = [p[0] for p in points]
    ys = [p[1] for p in points]
    lx, ly = light
    proj = [x * lx + y * ly for x, y in zip(xs, ys)]
    lo, hi = min(proj), max(proj)
    for y in range(S):
        for x in range(S):
            if not mask.getpixel((x, y)):
                continue
            p = (x * lx + y * ly - lo) / max(1e-6, hi - lo)
            idx = int(p * (len(ramp_) - 1) + 0.5)
            # The edge toward the light catches a highlight
            if not mask.getpixel((max(0, x + int(math.copysign(1, lx))), max(0, y + int(math.copysign(1, ly))))) \
                    if 0 <= x + lx < S and 0 <= y + ly < S else False:
                idx = len(ramp_) - 1
            img.putpixel((x, y), ramp_[max(0, min(len(ramp_) - 1, idx))])
    return mask


def hoe(head_ramp, lashing=None):
    img = blank()
    # The haft, bottom left to top right
    shade_line(img, (2.5, 29.5), (20.5, 11.5), 2.6, WOOD)
    # The blade: a thin plate set square to the haft at its top, reaching down and forward to a wider edge
    blade = [(19.6, 11.2), (22.8, 8.6), (29.6, 15.2), (26.2, 18.6)]
    polygon(img, blade, head_ramp, light=(-1, -1))
    # The bevelled cutting edge along the plate's far end
    for x, y in ((26, 18), (27, 17), (28, 16), (29, 15)):
        put(img, x, y, head_ramp[-1])
    if lashing:
        # Vine lashings binding the flint to the haft
        for x, y, c in ((18, 13, 2), (19, 12, 3), (20, 11, 2), (19, 14, 1), (20, 13, 2), (21, 12, 3),
                        (17, 12, 1), (21, 14, 1)):
            put(img, x, y, lashing[c])
    else:
        # The iron socket gripping the haft
        for x, y, c in ((18, 13, 2), (19, 12, 4), (20, 11, 3), (19, 13, 1), (20, 12, 3), (21, 11, 1)):
            put(img, x, y, IRON[c])
    outline(img)
    return img


def hoe_head():
    img = blank()
    # The blade on its own, laid flat: socket at the upper left, the plate running down to its edge
    blade = [(6.5, 11.5), (12.5, 5.5), (27.5, 20.5), (21.5, 26.5)]
    polygon(img, blade, IRON, light=(-1, -1))
    for x, y in ((21, 26), (22, 25), (23, 24), (24, 23), (25, 22), (26, 21), (27, 20)):
        put(img, x, y, IRON[-1])
    # The socket's eye at the heel, where the haft goes in
    for x, y, c in ((8, 10, 0), (9, 9, 0), (10, 8, 0), (9, 10, 1), (10, 9, 1), (11, 10, 2), (10, 11, 2)):
        put(img, x, y, IRON[c])
    outline(img)
    return img


def seeds(grain, seed):
    rnd = random.Random(seed)
    img = blank()
    spots = [(9, 13), (15, 10), (20, 14), (12, 19), (18, 20), (23, 19), (8, 24), (15, 25), (21, 25)]
    for sx, sy in spots:
        sx += rnd.randrange(-1, 2)
        sy += rnd.randrange(-1, 2)
        tilt = rnd.choice([-1, 1])
        # A grain: three by four, lit top left, with the crease down its belly
        for dy in range(4):
            for dx in range(3):
                if (dx, dy) in ((0, 0), (2, 3)) and tilt > 0 or (dx, dy) in ((2, 0), (0, 3)) and tilt < 0:
                    continue
                idx = 3 - dy // 2 - (1 if dx == 2 else 0) + (1 if dx == 0 and dy < 2 else 0)
                put(img, sx + dx, sy + dy, grain[max(0, min(len(grain) - 1, idx))])
        put(img, sx + 1, sy + 1, grain[1])
        put(img, sx + 1, sy + 2, grain[1])
    outline(img, hexc("2a1c10"))
    return img


def sheaf(grain, awn, seed):
    """A bound sheaf: four stalks fanning from the lower left, their heads up at the top right, tied with twine."""
    rnd = random.Random(seed)
    img = blank()
    stems = [((4, 29), (20, 9)), ((5, 29), (24, 12)), ((3, 28), (16, 7)), ((6, 30), (26, 16))]
    for (a, b) in stems:
        shade_line(img, a, b, 1.6, grain[:4])
    heads = [(20, 9), (24, 12), (16, 7), (26, 16)]
    for hx, hy in heads:
        # The head runs on along the stalk's line: a column of kernels angled up and right
        for k in range(6):
            x = hx + k * 0.75
            y = hy - k * 0.75
            ix, iy = int(round(x)), int(round(y))
            put(img, ix, iy, grain[4 if k % 2 == 0 else 3])
            put(img, ix + 1, iy, grain[2])
            put(img, ix, iy + 1, grain[2])
            if awn is not None and k % 2 == 0 and k < 5:
                for a in range(1, 3):
                    put(img, ix - a + 1, iy - a, awn[5])
                    put(img, ix + a + 1, iy - a + 1, awn[4])
        put(img, int(round(hx + 4.5)), int(round(hy - 4.5)), grain[5])
    # The twine band
    for x, y, c in ((9, 21, 3), (10, 22, 2), (11, 23, 1), (8, 22, 2), (9, 23, 1), (12, 22, 2), (10, 20, 3),
                    (11, 21, 2), (12, 21, 1), (13, 22, 1)):
        put(img, x, y, TWINE[c])
    outline(img)
    return img


def main():
    save(farmland(DRY_SOIL, False, 11), BLOCKS, "farmland_dry")
    save(farmland(WET_SOIL, True, 11), BLOCKS, "farmland_wet")
    for kind, seed in (("wheat", 100), ("barley", 200)):
        for stage in range(4):
            save(crop_stage(kind, stage, seed + stage), BLOCKS, f"{kind}_stage{stage}")
    save(wild_crop("wheat", 301), BLOCKS, "wild_wheat")
    save(wild_crop("barley", 302), BLOCKS, "wild_barley")
    save(cotton_picked(), BLOCKS, "cotton_plant_picked")
    save(hoe(FLINT, VINE), ITEMS, "primitive_hoe")
    save(hoe(IRON), ITEMS, "iron_hoe")
    save(hoe_head(), ITEMS, "iron_hoe_head")
    save(seeds(ramp("4a2f10", "6e4a1c", "94682a", "b98a3a", "d8ad58"), 401), ITEMS, "wheat_seeds")
    save(seeds(ramp("4d4426", "726537", "988a4e", "b9ab6a", "d6ca8e"), 402), ITEMS, "barley_seeds")
    save(sheaf(GOLD, None, 501), ITEMS, "wheat")
    save(sheaf(STRAW, STRAW, 502), ITEMS, "barley")


if __name__ == "__main__":
    sys.exit(main())
