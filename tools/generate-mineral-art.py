"""Deterministic generator of the minerals' art (the sulfur, saltpeter, magnetite, charcoal and black powder of the
black powder chain). Art only: the blocks and items that use it are defined elsewhere. Writes, at native 32x32:

    OpenGLTest/assets/textures/blocks/sulfur_block.png      a crusty yellow deposit with darker ochre pits
    OpenGLTest/assets/textures/blocks/saltpeter_crust.png   a pale crystalline bloom over dry rock
    OpenGLTest/assets/textures/blocks/magnetite.png         near-black iron stone with a blue-gray metallic sheen
    OpenGLTest/assets/textures/items/sulfur.png             a lump of yellow crystal
    OpenGLTest/assets/textures/items/saltpeter.png          a spray of pale prisms
    OpenGLTest/assets/textures/items/magnetite_pebble.png   a faceted black pebble with its sheen
    OpenGLTest/assets/textures/items/charcoal.png           a charred length of branch, grain and broken ends
    OpenGLTest/assets/textures/items/black_powder.png       a heap of dark grains on a paper twist

The tiles wrap on both axes (every distance is taken on the torus). Each ramp has 3 to 5 separated tones; the
sprites are flat facets under a one-texel outline in the darkest tone of their own hue.

Run from the repo root: python -I tools/generate-mineral-art.py [sheet.png]
With a path it also writes a contact sheet of the eight at 1x and 8x.
"""
import math
import random
import sys
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures"
SIZE = 32


def rgb(text):
    return tuple(int(text[i:i + 2], 16) for i in (0, 2, 4)) + (255,)


def ramp(text):
    return [rgb(part) for part in text.split()]


# ==== tiles ==========================================================================================

def torus(a, b):
    d = abs(a - b) % SIZE
    return min(d, SIZE - d)


def cells(rng, count, spacing):
    """Seed points on the torus, none closer than spacing to another."""
    points = []
    while len(points) < count:
        p = (rng.uniform(0, SIZE), rng.uniform(0, SIZE))
        if all(math.hypot(torus(p[0], q[0]), torus(p[1], q[1])) >= spacing for q in points):
            points.append(p)
    return points


def nearest(points, x, y, stretch=(1.0, 1.0)):
    """Index of the nearest seed, its distance and the second nearest's, on the torus."""
    best = (9e9, -1)
    second = 9e9
    for i, (px, py) in enumerate(points):
        d = math.hypot(torus(x + 0.5, px) * stretch[0], torus(y + 0.5, py) * stretch[1])
        if d < best[0]:
            second = best[0]
            best = (d, i)
        elif d < second:
            second = d
    return best[1], best[0], second


def offset(points, i, x, y):
    """The wrapped offset of a texel from seed i."""
    dx = (x + 0.5 - points[i][0] + SIZE / 2) % SIZE - SIZE / 2
    dy = (y + 0.5 - points[i][1] + SIZE / 2) % SIZE - SIZE / 2
    return dx, dy


def lattice(rng, step):
    """Smooth wrapped value noise from a coarse random lattice."""
    n = SIZE // step
    grid = [[rng.random() for _ in range(n)] for _ in range(n)]

    def at(x, y):
        fx, fy = x / step, y / step
        x0, y0 = int(fx) % n, int(fy) % n
        tx, ty = fx - int(fx), fy - int(fy)
        tx, ty = tx * tx * (3 - 2 * tx), ty * ty * (3 - 2 * ty)
        a = grid[y0][x0] * (1 - tx) + grid[y0][(x0 + 1) % n] * tx
        b = grid[(y0 + 1) % n][x0] * (1 - tx) + grid[(y0 + 1) % n][(x0 + 1) % n] * tx
        return a * (1 - ty) + b * ty
    return at


def sulfur_block():
    """Crust plates lit from the upper left, dark seams between them, and pits of darker ochre with a lit lip."""
    crust = ramp("86631a ab8820 c9a52c dfc247 efdb7a")
    pit = ramp("4c320c 6e4c10")
    rng = random.Random(61)
    plates = cells(rng, 21, 4.2)
    level = [rng.choice((2, 2, 3)) for _ in plates]
    image = Image.new("RGBA", (SIZE, SIZE))
    for y in range(SIZE):
        for x in range(SIZE):
            i, d1, d2 = nearest(plates, x, y)
            dx, dy = offset(plates, i, x, y)
            tone = level[i]
            if d2 - d1 < 1.1:
                tone = 0 if d2 - d1 < 0.55 else 1
            elif dx + dy < -2.2:
                tone += 1
            elif dx + dy > 2.6:
                tone -= 1
            image.putpixel((x, y), crust[max(0, min(4, tone))])

    # Pits: a small dark hollow, deepest at its upper left, with the crust's brightest tone along its lower lip
    for cx, cy, shape in ((5, 6, 0), (20, 3, 1), (27, 14, 0), (12, 16, 2), (3, 24, 1), (19, 25, 0), (28, 28, 2),
                          (13, 29, 1)):
        hollow = (((0, 0), (1, 0), (0, 1), (1, 1), (2, 1)), ((0, 0), (1, 0), (2, 0), (1, 1), (2, 1)),
                  ((0, 0), (1, 0), (0, 1), (1, 1), (0, 2)))[shape]
        for n, (ox, oy) in enumerate(hollow):
            image.putpixel(((cx + ox) % SIZE, (cy + oy) % SIZE), pit[0 if n < 2 else 1])
        low = max(oy for _, oy in hollow)
        for ox, oy in hollow:
            if oy == low:
                image.putpixel(((cx + ox) % SIZE, (cy + oy + 1) % SIZE), crust[4])
    return image


def saltpeter_crust():
    """Dry rock showing through a bloom of pale crystal: the bloom is thick, banded, and casts onto the rock."""
    rock = ramp("4a4138 61564a 786b5c")
    bloom = ramp("9fabb0 c6d1d3 e4ecea fbfdfa")
    rng = random.Random(23)
    cover = lattice(rng, 4)
    thick = lattice(rng, 2)
    stones = cells(rng, 17, 4.6)
    spikes = cells(rng, 44, 2.3)

    def covered(x, y):
        return cover(x % SIZE, y % SIZE) * 0.6 + thick(x % SIZE, y % SIZE) * 0.4 > 0.53

    image = Image.new("RGBA", (SIZE, SIZE))
    for y in range(SIZE):
        for x in range(SIZE):
            if not covered(x, y):
                i, d1, d2 = nearest(stones, x, y)
                tone = 0 if d2 - d1 < 0.9 else 2 if sum(offset(stones, i, x, y)) < -1.5 else 1
                # The bloom stands proud of the rock: it shades the rock below and right of it
                if covered(x - 1, y - 1) or covered(x, y - 1):
                    tone = 0
                image.putpixel((x, y), rock[tone])
                continue
            i, d1, d2 = nearest(spikes, x, y, stretch=(1.0, 1.7))
            dx, dy = offset(spikes, i, x, y)
            tone = 2
            if d2 - d1 < 0.7:
                tone = 1
            elif dx + dy * 1.7 < -1.6:
                tone = 3
            if not covered(x + 1, y + 1) or not covered(x, y + 1):
                tone = 0
            elif not covered(x - 1, y - 1) and tone < 3:
                tone = 3
            image.putpixel((x, y), bloom[tone])
    return image


def magnetite():
    """Blocky crystal faces, each one flat tone, split by black seams; some faces carry diagonal bars of sheen."""
    iron = ramp("07080c 10131a 191d27 242a37")
    sheen = ramp("3b4860 5c6e8c")
    rng = random.Random(7)
    faces = cells(rng, 13, 6.0)
    level = [rng.choice((1, 2, 2, 3)) for _ in faces]
    bright = set(rng.sample(range(len(faces)), 5))
    phase = [rng.randrange(7) for _ in faces]
    image = Image.new("RGBA", (SIZE, SIZE))
    for y in range(SIZE):
        for x in range(SIZE):
            # Chebyshev-like distance gives squarer cells than a plain Voronoi: the octahedral habit
            best, second, index = 9e9, 9e9, -1
            for i, (px, py) in enumerate(faces):
                ax, ay = torus(x + 0.5, px), torus(y + 0.5, py)
                d = max(ax, ay) + 0.45 * min(ax, ay)
                if d < best:
                    second, best, index = best, d, i
                elif d < second:
                    second = d
            dx, dy = offset(faces, index, x, y)
            color = iron[level[index]]
            if second - best < 0.9:
                color = iron[0]
            elif index in bright:
                band = (x + y + phase[index]) % 7
                if band == 0 and abs(dx - dy) < 5:
                    color = sheen[1] if abs(dx - dy) < 2 else sheen[0]
                elif band == 1 and abs(dx - dy) < 4:
                    color = sheen[0]
            elif dx + dy < -2.5 and level[index] < 3:
                color = iron[level[index] + 1]
            image.putpixel((x, y), color)
    return image


# ==== sprites ========================================================================================

def sprite(facets, outline, marks=()):
    """Fills flat facets (a color and a polygon each), then single texels and runs (marks), then traces a
    one-texel outline round the whole silhouette."""
    image = Image.new("RGBA", (SIZE, SIZE))
    draw = ImageDraw.Draw(image)
    for color, points in facets:
        draw.polygon(points, fill=color)
    for color, texels in marks:
        for x, y in texels:
            if image.getpixel((x, y))[3]:
                image.putpixel((x, y), color)
    solid = [[image.getpixel((x, y))[3] > 0 for x in range(SIZE)] for y in range(SIZE)]
    for y in range(SIZE):
        for x in range(SIZE):
            if solid[y][x]:
                continue
            if any(0 <= x + ox < SIZE and 0 <= y + oy < SIZE and solid[y + oy][x + ox]
                   for ox, oy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                image.putpixel((x, y), outline)
    return image


def run(x, y, length, dx=1, dy=0):
    return [(x + dx * i, y + dy * i) for i in range(length)]


def sulfur():
    """One big angular lump and a smaller one in front of it, with two ochre pits."""
    y = ramp("5a4208 a87c12 d2aa20 ecca38 f8e678")
    pit = rgb("7a5410")
    peak, front = (15, 12), (8, 22)
    facets = [
        (y[3], [(7, 12), (12, 6), (19, 4), peak]),
        (y[4], [(12, 6), (19, 4), (17, 8), (13, 9)]),
        (y[2], [(19, 4), (25, 9), (27, 17), peak]),
        (y[2], [(5, 19), (7, 12), peak, (13, 25)]),
        (y[1], [(13, 25), peak, (27, 17), (24, 24), (17, 27)]),
        # The smaller lump in front
        (y[4], [(3, 22), (6, 18), (11, 18), front]),
        (y[3], [(3, 22), front, (7, 28), (4, 27)]),
        (y[2], [(11, 18), (14, 22), (12, 27), (7, 28), front]),
    ]
    marks = [
        (y[4], run(8, 14, 3) + run(9, 13, 2)),
        (y[1], run(21, 12, 3) + run(22, 13, 3)),
        (pit, [(18, 18), (19, 18), (18, 19), (22, 21), (23, 21)]),
        (y[3], [(19, 19), (20, 19), (23, 22), (24, 22)]),
        (y[1], run(9, 24, 2) + [(10, 25)]),
    ]
    return sprite(facets, y[0], marks)


def saltpeter():
    """A spray of four pale prisms from one root, each a lit face, a shaded face and a pointed cap."""
    c = ramp("47566a 8497ad bccbd8 e2ebf0 ffffff")
    rock = ramp("3f362e 5c5044 786a5a")

    def prism(base, tip, half, cap):
        """A bar from base to tip, half wide each side, with a pointed cap beyond the tip."""
        bx, by = base
        tx, ty = tip
        length = math.hypot(tx - bx, ty - by)
        ux, uy = (tx - bx) / length, (ty - by) / length
        nx, ny = -uy * half, ux * half
        point = (round(tx + ux * cap), round(ty + uy * cap))
        left = [(round(bx + nx), round(by + ny)), (round(tx + nx), round(ty + ny))]
        right = [(round(bx - nx), round(by - ny)), (round(tx - nx), round(ty - ny))]
        lit, shade = (left, right) if nx + ny < 0 else (right, left)
        return [(c[3], [lit[0], lit[1], tip, base]), (c[1], [shade[0], shade[1], tip, base]),
                (c[4], [lit[1], point, tip]), (c[2], [shade[1], point, tip])]

    facets = []
    facets += prism((19, 23), (25, 12), 2.4, 4)
    facets += prism((12, 23), (7, 13), 2.2, 4)
    facets += prism((16, 24), (16, 8), 3.0, 5)
    facets += prism((9, 25), (4, 21), 1.8, 3)
    facets += prism((22, 25), (27, 21), 1.8, 3)
    # The crumb of rock they grew on
    facets += [(rock[1], [(7, 24), (24, 24), (26, 27), (21, 29), (10, 29), (5, 27)]),
               (rock[2], [(7, 24), (24, 24), (22, 26), (9, 26)])]
    marks = [(rock[0], run(8, 28, 15)), (c[4], run(15, 12, 5, 0, 1))]
    return sprite(facets, c[0], marks)


def magnetite_pebble():
    """A blocky black pebble seen on its corner: a lit top face carrying the blue-gray sheen, a mid left face and a
    right face in shadow, with a lit rim where the faces meet."""
    m = ramp("06070b 131720 222836 333c4e")
    sheen = ramp("4c5b76 7a8fae")
    corner = (15, 17)
    facets = [
        (m[3], [(4, 14), (10, 6), (21, 4), (28, 10), corner]),
        (m[2], [(4, 14), corner, (14, 28), (8, 26), (3, 21)]),
        (m[1], [(28, 10), (29, 21), (23, 28), (14, 28), corner]),
        # A chip knocked off the right face's lower corner
        (m[2], [(23, 28), (26, 24), (29, 21), (27, 26)]),
    ]
    marks = [
        # The sheen: stepped bars across the top face, brightest in the middle of each
        (sheen[0], run(8, 13, 5, 1, -1) + run(11, 14, 6, 1, -1) + run(16, 14, 6, 1, -1)),
        (sheen[1], run(12, 13, 3, 1, -1) + run(17, 13, 3, 1, -1)),
        # The lit rim of the top face where it meets the two sides, and the ridge between the sides
        (sheen[0], run(5, 14, 10, 1, 0)[::2] + [(14, 16), (15, 17)] + run(17, 16, 5, 2, -1)),
        (m[0], run(15, 18, 10, 0, 1)),
        (m[3], [(6, 18), (7, 17), (6, 19)]),
        (m[2], [(20, 20), (21, 19), (20, 21)]),
    ]
    return sprite(facets, m[0], marks)


def charcoal():
    """A charred length of branch lying on the diagonal: bark-side grain, a snapped end showing its cracked heart."""
    w = ramp("141011 28221f 3b3430 544b45 72685f")
    ash = rgb("968c82")
    # The stick runs from lower left to upper right, about 7 texels thick
    facets = [
        (w[2], [(4, 22), (22, 5), (27, 10), (9, 27)]),
        (w[3], [(4, 22), (22, 5), (24, 7), (6, 24)]),
        (w[1], [(7, 25), (25, 8), (27, 10), (9, 27)]),
        # The far end: a snapped face seen at a slant
        (w[1], [(22, 5), (25, 3), (29, 7), (27, 10)]),
        (w[2], [(23, 5), (25, 4), (28, 7), (27, 9)]),
        # The near end: a jagged break
        (w[2], [(4, 22), (3, 25), (5, 26), (6, 29), (9, 27)]),
        # A stub of a twig
        (w[3], [(13, 13), (11, 9), (13, 8), (16, 11)]),
    ]
    marks = [
        # Grain: long dark cracks along the length, broken by cross checks where it charred into blocks
        (w[0], run(8, 21, 6, 1, -1) + run(16, 14, 5, 1, -1) + run(11, 22, 5, 1, -1) + run(19, 15, 5, 1, -1)),
        (w[0], [(12, 18), (13, 19), (18, 12), (19, 13), (15, 19), (16, 20), (22, 11), (23, 12)]),
        (w[4], run(7, 20, 4, 1, -1) + run(14, 13, 2, 1, -1) + run(19, 8, 3, 1, -1)),
        (ash, [(9, 18), (10, 17), (20, 7), (21, 6)]),
        # The snapped far face: rings cracked into a cross
        (w[0], [(25, 5), (26, 6), (27, 7), (26, 8), (25, 7)]),
        (w[3], [(24, 5), (26, 7)]),
        (w[0], [(5, 24), (6, 26), (7, 25)]),
        (w[4], [(12, 9), (13, 10)]),
    ]
    return sprite(facets, w[0], marks)


def black_powder():
    """A heap of coarse dark grains poured on a square of paper, a few spilled beside it."""
    g = ramp("0c0c10 1d1e24 31333b 494c57 666a78")
    paper = ramp("6b5a3e 9a8660 c4b082 e2d3a8")
    facets = [
        # The paper: a square seen at a slant, one corner curled
        (paper[2], [(2, 22), (15, 16), (30, 22), (17, 29)]),
        (paper[3], [(2, 22), (15, 16), (20, 18), (7, 24)]),
        (paper[1], [(12, 27), (26, 21), (30, 22), (17, 29)]),
        (paper[3], [(26, 19), (30, 22), (27, 23)]),
        # The heap
        (g[2], [(7, 22), (11, 13), (16, 9), (21, 13), (25, 22), (16, 25)]),
        (g[3], [(7, 22), (11, 13), (16, 9), (15, 16), (11, 23)]),
        (g[1], [(16, 25), (18, 15), (21, 13), (25, 22)]),
    ]
    marks = [
        (paper[0], run(5, 23, 3) + run(22, 24, 4) + run(13, 27, 5)),
        # Grains: two-texel clusters in the tones either side of their face
        (g[4], [(12, 14), (13, 14), (10, 18), (10, 19), (14, 11), (15, 11), (13, 20), (14, 20)]),
        (g[2], [(11, 16), (12, 16), (9, 21), (10, 21), (14, 17), (14, 18)]),
        (g[3], [(18, 12), (19, 12), (20, 17), (21, 17), (17, 21), (18, 21)]),
        (g[0], [(19, 15), (19, 16), (22, 20), (23, 20), (17, 23), (18, 23), (20, 19)]),
        (g[1], [(16, 13), (17, 13), (16, 18), (16, 19), (12, 22), (13, 22)]),
        # Spilled grains on the paper
        (g[1], [(4, 22), (5, 22), (21, 26), (22, 26), (26, 22)]),
        (g[2], [(9, 25), (10, 25), (24, 24)]),
    ]
    return sprite(facets, g[0], marks)


ART = {
    "blocks/sulfur_block.png": sulfur_block,
    "blocks/saltpeter_crust.png": saltpeter_crust,
    "blocks/magnetite.png": magnetite,
    "items/sulfur.png": sulfur,
    "items/saltpeter.png": saltpeter,
    "items/magnetite_pebble.png": magnetite_pebble,
    "items/charcoal.png": charcoal,
    "items/black_powder.png": black_powder,
}


def sheet(images, path, compare=()):
    """A contact sheet: each image at 1x and 8x (a tile also as a 3x3 block at 2x, which shows its seams), then
    the sprites it must not be mistaken for."""
    scale, gap = 8, 12
    column = SIZE * scale + gap
    rows = [list(images.items()), [(str(p), Image.open(p).convert("RGBA")) for p in compare]]
    width = max(len(row) for row in rows) * column + gap
    out = Image.new("RGBA", (width, 2 * (SIZE * scale + SIZE * 6 + 3 * gap) + gap), (86, 90, 104, 255))
    for r, row in enumerate(rows):
        top = gap + r * (SIZE * scale + SIZE * 6 + 3 * gap)
        for i, (name, image) in enumerate(row):
            left = gap + i * column
            big = image.resize((SIZE * scale, SIZE * scale), Image.NEAREST)
            out.paste(big, (left, top), big)
            below = top + SIZE * scale + gap
            out.paste(image, (left, below), image)
            if name.startswith("blocks/"):
                tiled = Image.new("RGBA", (SIZE * 3, SIZE * 3))
                for ty in range(3):
                    for tx in range(3):
                        tiled.paste(image, (tx * SIZE, ty * SIZE))
                tiled = tiled.resize((SIZE * 6, SIZE * 6), Image.NEAREST)
                out.paste(tiled, (left + SIZE + gap, below))
            else:
                twice = image.resize((SIZE * 2, SIZE * 2), Image.NEAREST)
                out.paste(twice, (left + SIZE + gap, below), twice)
    out.save(path)


if __name__ == "__main__":
    made = {name: draw() for name, draw in ART.items()}
    for name, image in made.items():
        image.save(ROOT / name)
        tones = len({image.getpixel((x, y)) for x in range(SIZE) for y in range(SIZE) if image.getpixel((x, y))[3]})
        print("%-28s %d tones" % (name, tones))
    if len(sys.argv) > 1:
        sheet(made, sys.argv[1], [ROOT / "items" / n for n in ("coal.png", "ash.png", "salt.png", "stone_pebble.png",
                                                               "flint.png", "basalt_pebble.png")]
              + [ROOT / "blocks" / n for n in ("basalt.png", "coal_ore.png")])
