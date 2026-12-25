"""Placeholder art of the Lost Garden's statues (logged in USER_TODO.md; replace the PNGs, then delete this script).

Writes 32x32 tiles to OpenGLTest/assets/textures/blocks/:
  plinth    garden_plinth_top, garden_plinth_side and the side with a sign let into it, garden_plinth_{moon,sun,star}
  button    garden_button (a stone plate), garden_tuft (cutout: the grass that hides one, and grows without one)
The plinth is cut from the figure's own stone (tools/garden_stone.py), so the two read as one piece; only
the lowest ten rows of a side show (models/block/garden_statue_plinth.json). Small fixed palettes, separated ramps, hard
pixels, every texel from a fixed rule. Run from the repo root:
    python tools/generate-garden-statue-art.py [--check]     (--check only compares; exit 1 when a file differs)
"""
import importlib.util
import math
import sys
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("garden_stone", HERE / "garden_stone.py")
rock = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(rock)
N, STONE, ramp, rnd = rock.N, rock.STONE, rock.ramp, rock.rnd

BLOCKS = HERE.parent / "OpenGLTest" / "assets" / "textures" / "blocks"
CLEAR = (0, 0, 0, 0)
# The rows of a side the plinth shows
FIRST = 22


# Every ramp runs dark to light
GRASS = ramp("24491c 36691f 4f9128 7bb53a b4dc5a")
AMBER = ramp("7a3208 b9560d ffb83a ffe07e")


def canvas(fill=CLEAR):
    return [[fill] * N for _ in range(N)]


def put(px, x, y, color):
    if 0 <= x < N and 0 <= y < N:
        px[y][x] = color


def plinth_top():
    """The slab the figure stands on: a chamfered edge, a groove round a worn middle, a crack and moss in two corners."""
    tile = rock.Relief(11, 0.8, wraps=False)

    def amount(x, y):
        inset = min(x, y, N - 1 - x, N - 1 - y)
        return -1.6 if inset < 3 else -1.3 if inset == 6 else 0.3 if inset in (5, 7) else 0
    tile.carve(amount).crack([(24, 3), (21, 7), (22, 11), (18, 15), (19, 18)])
    return tile.moss(7, 24, 5.0).moss(26, 8, 3.6).texels()


def plinth_relief():
    """A side: a rounded lip, a band of upright leaves cut under it and a heavy foot."""
    tile = rock.Relief(12, 0.7)
    profile = (1.4, 1.6, -1.2, -0.6, -0.3, -0.1, 0.0, -0.8, 1.2, 0.9)

    def amount(x, y):
        row = y - FIRST
        if row < 0:
            return 0
        if not 3 <= row <= 6:
            return profile[row]
        at = x % 4
        return profile[row] + (-1.7 if at == 0 else 0.9 if at == 2 else 0.4 if row > 3 else -0.9)
    return tile.carve(amount)


def plinth_side():
    return plinth_relief().crack([(26, 21), (24, 25), (25, 28)]).moss(5, 31, 3.4).moss(27, 31, 2.8).texels()


# The signs, ten by eight texels let into the middle of a side: '#' inlay, '+' its lit edge, '.' the sunk field
SIGNS = {
    "moon": ("...+##....",
             "..+##.....",
             ".+##......",
             ".+##......",
             ".+##......",
             ".+###...#.",
             "..+#####..",
             "...+###..."),
    "sun": ("....+#....",
            ".#......#.",
            "...+##....",
            "#.+####..#",
            "#.+####..#",
            "...+##....",
            ".#......#.",
            "....+#...."),
    "star": ("....++....",
             "....+#....",
             "...+##....",
             "+++######.",
             ".+######..",
             "..+####...",
             "..+#.##...",
             ".+#...##.."),
}


def plinth_sign(rows):
    """The side with a sign's panel let into its middle: a raised rim round a dark field, the sign in amber."""
    left, top = (N - 12) // 2, FIRST
    px = plinth_side()
    for y in range(10):
        for x in range(12):
            sunk = 0 < x < 11 and 0 < y < 9
            put(px, left + x, top + y, STONE[0 if y == 1 or x == 1 else 1] if sunk else STONE[6 if y == 0 or x == 0 else 3])
        put(px, left - 1, top + y, STONE[1])
        put(px, left + 12, top + y, STONE[1])
    for y, row in enumerate(rows):
        for x, c in enumerate(row):
            if c != ".":
                put(px, left + 1 + x, top + 1 + y, AMBER[3] if c == "+" else AMBER[2])
    return px


def button():
    """A stone plate: a rounded rim, a sunk ring and an amber eye in the raised middle; only the middle half shows."""
    tile = rock.Relief(15, 0.7)

    def amount(x, y):
        reach = max(abs(x - 15.5), abs(y - 15.5))
        return 1.5 if 6 < reach < 8 else -1.8 if 4 < reach < 6 else 1.0 if reach < 4 else 0
    px = tile.carve(amount).texels()
    for y in range(13, 19):
        for x in range(13, 19):
            d = math.hypot(x - 15.5, y - 15.5)
            if d < 2.6:
                px[y][x] = STONE[0] if d > 2.2 else AMBER[0 if x + y > 32 else 3 if x + y < 30 else 2]
    return px


def tuft():
    """A thick tuft of garden grass: blades fanned from one root, dark at the foot and lit at the tips."""
    px = canvas()
    blades = 15
    for i in range(blades):
        lean = (i - (blades - 1) / 2) / ((blades - 1) / 2)
        height = int(19 - 8 * abs(lean) + 5 * rnd(20, i))
        foot = 16 + lean * 7
        for h in range(height):
            t = h / height
            x = int(round(foot + lean * 7 * t * t))
            shade = min(4, int(t * 4.4 + (rnd(21, i) - 0.5)))
            put(px, x, N - 1 - h, GRASS[max(0, shade)])
            if t < 0.6:
                put(px, x + (1 if i % 2 else -1), N - 1 - h, GRASS[max(0, shade - 1)])
    return px


def outputs():
    drawn = {"garden_plinth_top": plinth_top(), "garden_plinth_side": plinth_side(), "garden_button": button(),
             "garden_tuft": tuft()}
    for name, rows in SIGNS.items():
        drawn[f"garden_plinth_{name}"] = plinth_sign(rows)
    files = {}
    for name, px in drawn.items():
        image = Image.new("RGBA", (N, N))
        image.putdata([c for row in px for c in row])
        files[BLOCKS / f"{name}.png"] = image
    return files


def main():
    differ = False
    for path, image in outputs().items():
        if "--check" not in sys.argv[1:]:
            image.save(path)
            continue
        same = path.exists() and list(Image.open(path).convert("RGBA").getdata()) == list(image.getdata())
        if not same:
            print("differs:", path.name)
            differ = True
    return 1 if differ else 0


if __name__ == "__main__":
    sys.exit(main())
