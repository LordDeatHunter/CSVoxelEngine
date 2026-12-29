"""Lost Garden puzzle sprites, glow masks and icons.

Writes 32x32 tiles to OpenGLTest/assets/textures/blocks/garden/ and their masks to blocks_emissive/.
  crown flower      garden_crown_flower_closed
  singing flowers   garden_flower_stem, garden_flower_{red,yellow,blue,white,violet,orange}_{closed,open}
  stones            garden_mural, garden_mural_{left,middle,right}, garden_dial, garden_dial_top, garden_pull_knob
  things to count   garden_great_clover, garden_great_lily
  the hidden wall   garden_crumbs
  the vines         garden_curtain
  the pictures      textures/garden/puzzle_icons.png: one row of 32x32 frames in the order of the enum GardenIcon
                    (src/WorldGen/Garden/Puzzles/GardenIcon.cs); a new icon goes to the end of ICONS and of the enum
The stones are cut from garden_carved_stone.png, so they sit in its walls. The blossoms and
the pictures are painted by garden_icon_art.py, so a picture shows what stands in the room. Small fixed palettes, separated ramps, hard pixels; every texel comes from a fixed rule, so
re-running reproduces every file. Run from the repo root:
    python tools/generate-garden-puzzle-art.py [--check]     (--check only compares; exit 1 when a file differs)
"""
import importlib.util
import math
import sys
from pathlib import Path

from PIL import Image
import os

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

_spec = importlib.util.spec_from_file_location("garden_greens", Path(__file__).resolve().parent / "garden_greens.py")
greens = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(greens)
_spec = importlib.util.spec_from_file_location("garden_stone", Path(__file__).resolve().parent / "garden_stone.py")
rock = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(rock)
_spec = importlib.util.spec_from_file_location("garden_icon_art", Path(__file__).resolve().parent / "garden_icon_art.py")
icons = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(icons)

ROOT = Path(__file__).resolve().parent.parent
TEXTURES = ROOT / "OpenGLTest" / "assets" / "textures"
BLOCKS = TEXTURES / "blocks"
MASKS = TEXTURES / "blocks_emissive"
SHEET = TEXTURES / "garden" / "puzzle_icons.png"
N = 32
CLEAR = (0, 0, 0, 0)


def ramp(hexes):
    return [tuple(bytes.fromhex(h)) + (255,) for h in hexes.split()]


# Every ramp runs dark to light
LEAF = greens.bush(0, 1, 3, 4, 5)
STONE = rock.STONE[1:6]
FIELD = ramp("1a2327 233033 293b3e")
AMBER = ramp("7a3208 b9560d e88a1b ffb83a ffe07e")
EARTH = ramp("3d2919 503722 64472b 795936 8f6d43")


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

    def under(self, paint):
        """The drawing with a blossom of garden_icon_art laid over it."""
        relief = icons.Relief()
        paint(relief)
        bloom = relief.image(outline=False)
        for y in range(N):
            for x in range(N):
                if bloom.getpixel((x, y))[3]:
                    self.px[y][x] = bloom.getpixel((x, y))
        return self

    def image(self):
        img = Image.new("RGBA", (N, N))
        img.putdata([c for row in self.px for c in row])
        return img


# ---- the singing flowers ----------------------------------------------------------------------------------------------

# The bud silhouettes share a stalk and a calyx, but each has its own folded petals.
# Rows are centered on the stalk. Color indices follow the open blossom's palette.
BUDS = {
    "red": """
        .....44332.....
        ...543223332...
        ..54345542221..
        .4535421334211.
        .5443224321321.
        454432221235321
        455443212354322
        344455445443321
        234444333332221
        .2333332222211.
        ..12222221110..
    """,
    "yellow": """
        ......454443......
        ...454343333443...
        ..54543433435432..
        .4543443434434432.
        453433432433432432
        343433332433332321
        .2322232223222211.
        ..12212211221110..
    """,
    "blue": """
        .....5.....
        ....454....
        ....543....
        ...45432...
        ...54332...
        ..4543322..
        ..5433422..
        .454334322.
        .443234321.
        .342244321.
        34323543221
        23345433211
        .244433221.
        .233322211.
        ..1222110..
    """,
    "white": """
        ....5544....
        ..55544554..
        .5543544543.
        .5435543443.
        454354434432
        443544434332
        334544343322
        .2344333321.
        ..12333221..
    """,
    "violet": """
        ......54......
        ....454334....
        ...54534532...
        ..4543543243..
        .543454324332.
        .434543245432.
        34345324543232
        45432455432432
        34324544324321
        23245432433221
        .234332332211.
        ..1223221110..
    """,
    "orange": """
        .....5....
        ....54....
        ....543...
        ...4543...
        ...45432..
        ...54432..
        ..454332..
        ..543432..
        .45434322.
        .54324322.
        .44325432.
        3432354322
        3323544321
        2345443321
        .34433221.
        .23332211.
        ..122211..
    """,
    "crown": """
        ......5......
        .....554.....
        .....543.....
        ....55443....
        ....54432....
        ...4544322...
        ...5443432...
        ..454334322..
        ..544334322..
        .45432354322.
        .54322544321.
        .44324544321.
        .33235443321.
        ..235443321..
        ..244333211..
        ...2332221...
        ....12211....
    """,
}


def stem(tile, top):
    for y in range(top, N):
        left, right = (1, 0) if top and y < top + 3 else (3, 1)
        tile.set(15, y, greens.STALK[left])
        tile.set(16, y, greens.STALK[right])


def leaf(tile, y, side, shade=0):
    """A cupped blade with a broken highlight along the midrib."""
    blade = [
        "......4544....", "....44333234..", "..34332222333.", ".3223444332112",
        "12343222233211", "2322111112221.", "11..11000111..", "........001...",
    ]
    greens.lay(tile.set, blade, 17 if side > 0 else 1, y - 3, greens.STALK, side < 0, shade)


def sprigs(tile, *places):
    for x, y, right in places:
        greens.lay(tile.set, greens.SPRIG, x, y, greens.BUSH[1:], right)


def flower_stem():
    tile = Tile()
    stem(tile, 0)
    leaf(tile, 5, 1)
    leaf(tile, 13, -1)
    leaf(tile, 21, 1, -1)
    sprigs(tile, (8, 25, False), (16, 26, True), (4, 26, False), (20, 27, True))
    for y in (6, 14, 22):
        tile.set(15, y, greens.STALK[4])
        tile.set(16, y + 1, greens.STALK[0])
    return tile


def flower_open(color):
    tile = Tile()
    stem(tile, 20)
    return tile.under(lambda p: icons.BLOOMS[color](p, 16, 14, 12.6))


def flower_closed(color):
    tile = Tile()
    stem(tile, 24)
    colors = icons.ORANGE if color == "crown" else icons.PETALS[color]
    rows = BUDS[color].split()
    x = (N - len(rows[0])) // 2
    greens.lay(tile.set, rows, x, 24 - len(rows), colors)
    # A pair of sepals curling inward and a smaller one in front.
    wing = ["4....", "34...", "233..", ".232.", ".1232", "..112", "....0"]
    for side in (0, 1):
        start = x - 1 if not side else N - x - 4
        greens.lay(tile.set, wing, start, 18, greens.STALK, side, -side)
    greens.lay(tile.set, ["...4....", "..43....", ".4332...", "32332212", "12221110", ".111000.", "...00..."],
               12, 20, greens.STALK)
    if color == "crown":
        sprigs(tile, (7, 25, False), (17, 25, True))
    return tile


# ---- the stones -------------------------------------------------------------------------------------------------------

def panel(x, y, depth):
    """Recessed slate behind the glyphs. The grain repeats across the open ends of a mural."""
    if depth < 1:
        return FIELD[0]
    band = (x + y + y // 4 + int(rnd(771, x // 4, y // 3) * 4)) % 16
    return FIELD[2 if band < 3 else 0 if band >= 13 else 1]


def mural(left, right):
    """TiledUv mirrors side faces, so the left block takes the right frame and vice versa."""
    tile = Tile()
    for y in range(N):
        for x in range(N):
            u = min(x if left else N, 31 - x if right else N)
            v = min(y, 31 - y)
            edge = min(u, v)
            if edge >= 4:
                tile.set(x, y, panel(x, y, edge - 4))
                continue
            # Three facets of cut stone and a recessed bronze fillet.
            lit = x < 16 if u < v else y < 16
            bevel = (5, 4, 2) if lit else (1, 2, 4)
            fleck = 1 if (x + y) % 16 in (3, 4, 5) else -1 if (x + y) % 16 == 12 else 0
            color = rock.STONE[bevel[edge] + fleck] if edge < 3 else AMBER[1 + fleck]
            if 13 <= (y if u < v else x) <= 18:
                # A leaf-shaped stud at the midpoint of each rail.
                across = min(y, 31 - y) if u < v else min(x, 31 - x)
                if across - abs(edge - 1) >= 13:
                    color = AMBER[4 - edge if across == 15 else 2 if across == 14 else 0]
            tile.set(x, y, color)

    inlay = dict(zip("01234abcde", AMBER + LEAF))
    if left:
        tile.stamp([".00111", "024320", "14310", "1310", "120", "10"], 0, 0, inlay)
        tile.stamp(["..db", ".ecb", "dcb..cd", "cba.db", "bdccba", "ccbaa", "ba.a"], 0, 25, inlay)
    if right:
        tile.stamp([".accbedc", "cbbdcbbc", "..acbadb", "....a.cb", "......ba"], 24, 0, inlay)
        tile.stamp(["....10", "...120", "..1310", ".14310", "024320", ".00110"], 26, 26, inlay)
    return tile


def dial():
    """Ten amber markers in a beveled ring. Leave the central 22 texels for the count."""
    tile = Tile.of("garden_carved_stone")
    for y in range(N):
        for x in range(N):
            dx, dy = x - 15.5, y - 15.5
            d = math.hypot(dx, dy)
            if d > 15.6:
                continue
            if d < 11:
                tile.set(x, y, panel(x, y, 11 - d))
                continue
            light = -(dx + dy) / d
            sector = abs((math.atan2(dx, dy) * 10 / math.tau + 0.5) % 1 - 0.5)
            if d > 14.8:
                color = rock.STONE[0]
            elif d < 11.7:
                color = AMBER[2 if light < 0 else 0]
            elif sector < 0.17 and d < 14.3:
                color = AMBER[4 if d < 13 else 3 if sector < 0.09 else 1]
            elif sector < 0.25 and d < 14.3:
                color = rock.STONE[0]
            else:
                bevel = 1 if d > 13.7 else -1 if d < 12.6 else 0
                color = rock.shade(rock.STONE, 3.25 + light * (0.95 + bevel) + rnd(14, x, y) - 0.5)
            tile.set(x, y, color)
    return tile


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
    for y in range(13, 19):
        for x in range(13, 19):
            if abs(x - 15.5) + abs(y - 15.5) < 3:
                tile.set(x, y, AMBER[4 if x + y < 31 else 2 if x + y < 33 else 0])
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
                shine = (x + y // 2) % 8
                shade = (0, 3, 2, 1, 0)[y - 8]
                if shade:
                    shade += 2 if shine in (0, 1) else 1 if shine < 4 else 0
                tile.px[y][x] = AMBER[min(4, shade)]
    return tile


# ---- the things to count, the crumbs and the vines --------------------------------------------------------------------

def great_clover():
    tile = Tile()
    stem(tile, 14)
    sprigs(tile, (4, 23, False), (20, 22, True), (8, 25, False), (16, 25, True))
    return tile.under(lambda p: icons.bloom_clover(p, 16, 12.5, 12.4))


def great_lily():
    tile = Tile()
    stem(tile, 18)
    leaf(tile, 25, 1)
    leaf(tile, 26, -1, -1)
    return tile.under(lambda p: icons.bloom_lily(p, 16, 12, 11.6))


def crumbs():
    tile = Tile()
    clod = (".hl.", "llmm", "mdds", ".ss.")
    crumb = ("ll", "md")
    shades = dict(zip("sdmlh", EARTH))
    for x, y in ((6, 9), (19, 5), (13, 18), (24, 20), (5, 24)):
        tile.stamp(clod, x, y, shades)
    for i in range(26):
        x, y = int(rnd(70, i) * 29) + 1, int(rnd(71, i) * 29) + 1
        tile.stamp(crumb if i % 3 else ("m",), x, y, shades)
    return tile


def curtain():
    """The bush's leaves hung so close that nothing shows between them, a few amber specks of light in the gaps."""
    tile = Tile(LEAF[0])

    def put(x, y, color):
        tile.set(x % N, y % N, color)
    for i in range(61):
        rows = (greens.FAN, greens.CURL, greens.FAN)[i % 3]
        greens.lay(put, rows, int(rnd(80, i) * N), int(rnd(81, i) * N), greens.BUSH, rnd(83, i) < 0.5, -2 if i < 34 else -1 if i < 66 else 0)
    # In front of the dense screen, hang staggered trails of paired leaves.
    for x, start in ((3, 0), (11, 4), (19, 1), (27, 6)):
        for j in range(0, N, 4):
            base = x + round(math.sin(j * math.tau / N + x))
            greens.lay(put, greens.TIP, base, start + j, greens.BUSH, j % 8 == 0, -1 if j % 12 else 0)
    dark = [(x, y) for y in range(2, 30) for x in range(2, 30)
            if tile.px[y][x] in (LEAF[0], LEAF[1]) and tile.px[y + 1][x] in (LEAF[0], LEAF[1])]
    for i in range(7):
        x, y = dark[int(rnd(82, i) * len(dark))]
        tile.set(x, y, AMBER[4])
        tile.set(x, y + 1, AMBER[2])
    return tile


# ---- the pictures -----------------------------------------------------------------------------------------------------


def plant_icon(name):
    """A plant as it stands in the world: its own tile in the middle, edged in a darker shade of itself."""
    tile = Tile.of(name)
    img = tile.image()
    left, top, right, bottom = img.getbbox()
    plant = Image.new("RGBA", (N, N))
    plant.paste(img.crop((left, top, right, bottom)), ((N - right + left) // 2, (N - bottom + top) // 2))
    return icons.edged(plant)


def square_icon(name, sunk=False):
    """A floor tile from above, as it lies in the room; one that gives way is sunk to its darkest shades."""
    tile = Tile.of(name)
    if sunk:
        for y in range(N):
            for x in range(N):
                light = sum(tile.px[y][x][:3]) / 3
                tile.px[y][x] = FIELD[1] if light < 60 else STONE[0] if light < 120 else STONE[1]
    for i in range(N):
        for x, y in ((0, i), (N - 1, i), (i, 0), (i, N - 1)):
            tile.set(x, y, FIELD[0] if sunk else AMBER[0])
    return tile.image()


ICONS = [lambda color=color: icons.blossom(color).image() for color in icons.BLOOMS] + [
    lambda draw=draw: draw().image() for draw in (
        icons.pip, lambda: icons.arrow(2), lambda: icons.arrow(0), lambda: icons.arrow(3), lambda: icons.arrow(1), icons.mushroom,
        icons.clover, icons.lily, icons.statue, icons.cracked_wall, icons.chest, icons.pickaxe, icons.torch, icons.eye,
        icons.any_flower, *(lambda number=number: icons.digit(number) for number in range(10)), icons.moon, icons.sun, icons.star,
        icons.honey_mushrooms, icons.glow_mushroom)
] + [lambda name=name: plant_icon(name) for name in ("buttercup", "poppy", "cornflower", "rose")] + [
     lambda: icons.button().image(), lambda: square_icon("garden_leaf_tile_lit"), lambda: square_icon("garden_leaf_tile_withering", sunk=True),
     lambda: icons.footprints().image(), lambda: Tile().image()]


def sheet():
    img = Image.new("RGBA", (N * len(ICONS), N))
    for i, draw in enumerate(ICONS):
        img.paste(draw(), (i * N, 0))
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
    drawn["garden_crown_flower_closed"] = flower_closed("crown")
    for color in icons.PETALS:
        drawn[f"garden_flower_{color}_closed"] = flower_closed(color)
        drawn[f"garden_flower_{color}_open"] = flower_open(color)
        lit[f"garden_flower_{color}_open"] = icons.LIT[color]
    files = {BLOCKS / f"{name}.png": tile.image() for name, tile in drawn.items()}
    for name, colors in lit.items():
        files[MASKS / f"{name}.png"] = glow(drawn[name], set(colors)).image()
    files[SHEET] = sheet()
    return files


def write(files):
    """Write the files, or with --check return whether any file differs."""
    check = "--check" in sys.argv[1:]
    differ = False
    for path, img in files.items():
        if check:
            same = Path(texture_folders.grouped(path)).exists() and Image.open(path).convert("RGBA").tobytes() == img.tobytes()
            if not same:
                print(f"DIFFERS: {path.relative_to(ROOT)}")
            differ |= not same
        else:
            path.parent.mkdir(parents=True, exist_ok=True)
            img.save(path)
            print(f"wrote {path.relative_to(ROOT)}")
    return differ


if __name__ == "__main__":
    sys.exit(int(write(outputs())))
