"""Placeholder art for the rubber tree, the sap extractor, latex and the rubber bar (USER_TODO.md).

    textures/blocks/rubber_log_side.png              pale gray-green mottled bark, fine vertical grain
    textures/blocks/rubber_log_tapped.png            the same bark with a dark, milky-rimmed tap cut in the middle
                                                     and a short run of dried latex under it (the center 12 texels
                                                     hold it all, so the thinnest tapped trunk still shows it whole)
    textures/blocks/rubber_log_top.png               pale wood rings under a gray-green bark rim
    textures/blocks/rubber_tree_leaves.png           glossy dark leaves with bright highlights, open gaps
    textures/blocks/rubber_tree_leaves_textureless.png  the same leaves as a gray tint mask (the biome tint's input)
    textures/blocks/latex_still.png                  milky latex for a mold's pool, a vessel's pool and a stream
    textures/items/latex_bucket.png                  the user's water_bucket.png with its water recolored to latex
    textures/items/sap_extractor.png                 a small metal spile: spout, collar and a wooden handle
    textures/items/rubber_bar.png                    a dark, matte rubber bar
    textures/items/rubber_tree_seed.png              a mottled rubber tree seed

Every tile is drawn on a fixed small palette with separated ramps (no blends), seeded, so a re-run writes the same
files. Never re-run this once the user has drawn over one of them: delete that file's line below first.

Run: python -I tools/generate-rubber-art.py
"""
import random
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures"
BLOCKS = ROOT / "blocks"
ITEMS = ROOT / "items"
N = 32

# Bark: a gray-green ramp and a mossier side ramp for the mottles
BARK = [(84, 92, 80), (110, 120, 104), (138, 146, 128), (162, 168, 150), (186, 190, 172)]
MOTTLE = [(96, 110, 82), (120, 136, 100), (146, 158, 120)]
# Tap cut: the dark hole, its milky rim and the dried latex run
HOLE = [(34, 30, 28), (58, 50, 44)]
MILK = [(206, 202, 184), (236, 234, 222)]
DRIED = [(176, 160, 118), (202, 188, 140)]
# End grain
WOOD = [(150, 136, 104), (178, 164, 128), (200, 188, 152)]
# Leaves: deep, mid, glossy, highlight
LEAF = [(20, 50, 28), (30, 70, 36), (42, 94, 44), (66, 124, 60)]
LEAF_GRAY = [(54, 54, 54), (76, 76, 76), (98, 98, 98), (130, 130, 130)]
# Latex pool: four creams, no glow
LATEX = [(214, 208, 188), (228, 224, 208), (240, 238, 226), (250, 249, 242)]
# Water-to-latex recolor of the user's water bucket, shade for shade
WATER_TO_LATEX = {
    (43, 78, 149): (176, 170, 150),
    (39, 137, 205): (214, 208, 190),
    (66, 191, 232): (236, 232, 218),
    (115, 239, 232): (250, 248, 240),
}
CLEAR = (0, 0, 0, 0)


def new(fill=CLEAR):
    return Image.new("RGBA", (N, N), fill)


def put(img, x, y, color):
    img.putpixel((x % N, y % N), color + (255,) if len(color) == 3 else color)


def bark(seed):
    rng = random.Random(seed)
    img = new()
    # Base in two-texel columns of the mid ramp, so the grain reads at 2 texels a pixel
    for x in range(0, N, 2):
        shade = rng.choice([1, 2, 2, 3])
        for y in range(N):
            for dx in range(2):
                put(img, x + dx, y, BARK[shade])
    # Fine vertical grain lines, broken
    for _ in range(9):
        x = rng.randrange(0, N, 2)
        y0 = rng.randrange(N)
        for y in range(y0, y0 + rng.randint(6, 14)):
            put(img, x, y, BARK[0])
            put(img, x + 1, y, BARK[1])
    # Mottled patches (2x2 texel cells), the pale gray-green look of a rubber trunk
    for _ in range(14):
        cx, cy = rng.randrange(0, N, 2), rng.randrange(0, N, 2)
        tone = rng.choice([0, 1, 2])
        for cell in range(rng.randint(2, 5)):
            px = cx + 2 * rng.randint(-1, 1)
            py = cy + 2 * rng.randint(-1, 1)
            for dx in range(2):
                for dy in range(2):
                    put(img, px + dx, py + dy, MOTTLE[tone])
    # Pale lenticel flecks, two texels wide so none is a single glitter pixel
    for _ in range(10):
        x, y = rng.randrange(0, N, 2), rng.randrange(N)
        put(img, x, y, BARK[4])
        put(img, x + 1, y, BARK[3])
    return img


def tapped(base):
    img = base.copy()
    # A slanted tapping cut, 10 texels wide and 3 deep, in the middle third: milk along both lips, dark inside
    for i in range(10):
        x, y = 11 + i, 10 + i // 2
        put(img, x, y - 1, MILK[1])
        put(img, x, y, HOLE[0])
        put(img, x, y + 1, HOLE[0])
        put(img, x, y + 2, HOLE[1])
        put(img, x, y + 3, MILK[0])
    # The fresh bead at the low end of the cut and a short dried run under it
    for x, y in [(19, 18), (20, 18), (19, 19), (20, 19)]:
        put(img, x, y, MILK[1])
    for y in range(20, 23):
        put(img, 19, y, DRIED[1])
        put(img, 20, y, DRIED[0])
    return img


def top(seed):
    rng = random.Random(seed)
    img = new()
    c = (N - 1) / 2
    for y in range(N):
        for x in range(N):
            d = max(abs(x - c), abs(y - c))
            r = ((x - c) ** 2 + (y - c) ** 2) ** 0.5
            if d >= 14.5:
                put(img, x, y, BARK[1] if (x + y) % 4 else BARK[0])
            elif d >= 13.5:
                put(img, x, y, BARK[2])
            else:
                ring = int(r / 2.5 + rng.random() * 0.4) % 3
                put(img, x, y, WOOD[2 - ring] if ring else WOOD[1])
    put(img, 15, 15, WOOD[0])
    put(img, 16, 16, WOOD[0])
    return img


def leaves(seed, ramp):
    rng = random.Random(seed)
    img = new()
    # Big glossy leaves: ellipses 4..7 texels long, each a dark edge, a mid body and a highlight stripe
    for _ in range(46):
        cx, cy = rng.randrange(N), rng.randrange(N)
        length, width = rng.randint(4, 7), rng.randint(2, 3)
        vertical = rng.random() < 0.5
        for a in range(-length, length + 1):
            for b in range(-width, width + 1):
                if (a / (length + 0.5)) ** 2 + (b / (width + 0.5)) ** 2 > 1:
                    continue
                x, y = (cx + b, cy + a) if vertical else (cx + a, cy + b)
                edge = (a / (length + 0.5)) ** 2 + (b / (width + 0.5)) ** 2 > 0.55
                shade = 0 if edge else (2 if b == 0 else 1)
                put(img, x, y, ramp[shade])
        # Glossy highlight: two texels along the midrib
        hx, hy = (cx, cy - 1) if vertical else (cx - 1, cy)
        put(img, hx, hy, ramp[3])
        put(img, hx + (0 if vertical else 1), hy + (1 if vertical else 0), ramp[3])
    return img


def latex(seed):
    rng = random.Random(seed)
    img = new()
    for y in range(0, N, 2):
        for x in range(0, N, 2):
            shade = rng.choice([1, 1, 2, 2, 0])
            for dx in range(2):
                for dy in range(2):
                    put(img, x + dx, y + dy, LATEX[shade])
    # Soft ripples: short light runs, never single texels
    for _ in range(8):
        x, y = rng.randrange(0, N, 2), rng.randrange(0, N, 2)
        for dx in range(rng.randint(3, 6)):
            put(img, x + dx, y, LATEX[3])
    return img


def latex_bucket():
    src = Image.open(ITEMS / "water_bucket.png").convert("RGBA")
    out = src.copy()
    for y in range(N):
        for x in range(N):
            r, g, b, a = src.getpixel((x, y))
            if a and (r, g, b) in WATER_TO_LATEX:
                out.putpixel((x, y), WATER_TO_LATEX[(r, g, b)] + (a,))
    return out


def sap_extractor():
    img = new()
    outline = (32, 32, 36)
    metal = [(92, 98, 108), (138, 146, 156), (186, 192, 200)]
    handle = [(84, 56, 34), (120, 84, 52), (152, 110, 70)]
    # Diagonal: the handle low left, the collar in the middle, the spout up right
    for i in range(9):
        x, y = 6 + i, 25 - i
        for w in range(3):
            put(img, x + w, y, handle[w])
        put(img, x - 1, y, outline)
        put(img, x + 3, y, outline)
    # Collar: a 6x6 block of metal
    for y in range(12, 18):
        for x in range(14, 20):
            shade = 2 if x == 15 else 0 if x == 19 or y == 17 else 1
            put(img, x, y, metal[shade])
    for x in range(13, 21):
        put(img, x, 11, outline)
        put(img, x, 18, outline)
    for y in range(11, 19):
        put(img, 13, y, outline)
        put(img, 20, y, outline)
    # Spout: a half pipe running up and right, open on top, with a drop of latex at its lip
    for i in range(8):
        x, y = 20 + i, 11 - i
        put(img, x, y, metal[1])
        put(img, x, y + 1, metal[0])
        put(img, x - 1, y, metal[2])
        put(img, x + 1, y + 1, outline)
        put(img, x, y + 2, outline)
    put(img, 28, 3, MILK[1])
    put(img, 28, 4, MILK[0])
    put(img, 29, 4, MILK[0])
    return img


def rubber_bar():
    img = new()
    outline = (20, 18, 18)
    ramp = [(40, 36, 34), (58, 52, 48), (78, 72, 66), (100, 94, 86)]
    # A bar lying across the tile, seen a little from above: top face light, front face dark
    for x in range(5, 27):
        for y in range(12, 16):
            put(img, x, y, ramp[2] if y > 12 else ramp[3])
        for y in range(16, 21):
            put(img, x, y, ramp[1] if y < 20 else ramp[0])
    for x in range(4, 28):
        put(img, x, 11, outline)
        put(img, x, 21, outline)
    for y in range(11, 22):
        put(img, 4, y, outline)
        put(img, 27, y, outline)
    # A matte sheen, two texels wide
    for x in range(8, 12):
        put(img, x, 13, ramp[3])
    return img


def seed_sprite():
    img = new()
    outline = (36, 28, 22)
    ramp = [(92, 66, 44), (128, 94, 62), (164, 124, 84)]
    mottle = (70, 50, 34)
    for y in range(9, 24):
        for x in range(8, 25):
            if ((x - 16) / 8.2) ** 2 + ((y - 16) / 7.2) ** 2 > 1:
                continue
            shade = 2 if x < 14 and y < 14 else 0 if x > 19 or y > 20 else 1
            put(img, x, y, ramp[shade])
    for (x, y) in [(15, 15), (16, 15), (19, 13), (20, 13), (12, 18), (13, 18), (18, 19), (19, 19)]:
        put(img, x, y, mottle)
    for y in range(N):
        for x in range(N):
            if img.getpixel((x, y))[3]:
                continue
            if any(0 <= x + dx < N and 0 <= y + dy < N and img.getpixel((x + dx, y + dy))[3]
                   and img.getpixel((x + dx, y + dy))[:3] != outline
                   for dx, dy in [(1, 0), (-1, 0), (0, 1), (0, -1)]):
                put(img, x, y, outline)
    return img


def main():
    side = bark("rubber_log_side")
    side.save(BLOCKS / "rubber_log_side.png")
    tapped(side).save(BLOCKS / "rubber_log_tapped.png")
    top("rubber_log_top").save(BLOCKS / "rubber_log_top.png")
    leaves("rubber_tree_leaves", LEAF).save(BLOCKS / "rubber_tree_leaves.png")
    leaves("rubber_tree_leaves", LEAF_GRAY).save(BLOCKS / "rubber_tree_leaves_textureless.png")
    latex("latex_still").save(BLOCKS / "latex_still.png")
    latex_bucket().save(ITEMS / "latex_bucket.png")
    sap_extractor().save(ITEMS / "sap_extractor.png")
    rubber_bar().save(ITEMS / "rubber_bar.png")
    seed_sprite().save(ITEMS / "rubber_tree_seed.png")


if __name__ == "__main__":
    main()
