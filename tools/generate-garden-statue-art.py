"""Placeholder art of the Lost Garden's statues (logged in USER_TODO.md; replace the PNGs, then delete this script).

Writes 32x32 tiles to OpenGLTest/assets/textures/blocks/:
  plinth    garden_plinth_top, garden_plinth_side and the side with a sign let into it, garden_plinth_{moon,sun,star}
  button    garden_button (a stone plate), garden_tuft (cutout: the grass that hides one, and grows without one)
The plinth is cut from the figure's own stone (tools/generate-garden-mob-models.py), so the two read as one piece; only
the lowest ten rows of a side show (models/block/garden_statue_plinth.json). Small fixed palettes, separated ramps, hard
pixels, every texel from a fixed rule. Run from the repo root:
    python tools/generate-garden-statue-art.py [--check]     (--check only compares; exit 1 when a file differs)
"""
import sys
from pathlib import Path

from PIL import Image

BLOCKS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "blocks"
N = 32
CLEAR = (0, 0, 0, 0)
# The rows of a side the plinth shows
FIRST = 22


def ramp(hexes):
    return [tuple(bytes.fromhex(h)) + (255,) for h in hexes.split()]


# Every ramp runs dark to light
STONE = ramp("3c3a38 625e58 8d877b b5ae9c dcd5bf")
MOSS = ramp("2a4a22 44762b 6ea436 a9d14c")
GRASS = ramp("24491c 36691f 4f9128 7bb53a b4dc5a")
AMBER = ramp("7a3208 b9560d ffb83a ffe07e")


def rnd(*key):
    """A fixed 0..1 value per integer key."""
    h = 2166136261
    for k in key:
        h = ((h ^ (k & 0xFFFFFFFF)) * 16777619) & 0xFFFFFFFF
        h ^= h >> 13
    h = (h * 0x5BD1E995) & 0xFFFFFFFF
    return ((h ^ (h >> 15)) & 0xFFFFFF) / 0x1000000


def canvas(fill=CLEAR):
    return [[fill] * N for _ in range(N)]


def put(px, x, y, color):
    if 0 <= x < N and 0 <= y < N:
        px[y][x] = color


def stone(seed):
    """Chiseled planes: short level strokes in the middle shades, a few lit and a few sunk."""
    px = canvas(STONE[3])
    for y in range(N):
        x = int(rnd(seed, y) * 6)
        while x < N:
            length = 3 + int(rnd(seed, y, x) * 6)
            shade = (2, 3, 3, 3, 4)[int(rnd(seed + 1, y, x) * 5)]
            for i in range(length):
                put(px, x + i, y, STONE[shade])
            x += length + int(rnd(seed + 2, y, x) * 3)
    return px


def moss(px, cx, cy, reach, seed, floor=N):
    """A creeping patch: dark at its rim, lit on top."""
    for y in range(int(cy - reach), int(cy + reach) + 1):
        for x in range(int(cx - reach * 1.6), int(cx + reach * 1.6) + 1):
            d = ((x - cx) / 1.6) ** 2 + (y - cy) ** 2
            edge = reach * (0.7 + 0.45 * rnd(seed, x, y))
            if d > edge * edge or y >= floor:
                continue
            rim = d > (edge - 1.1) ** 2
            put(px, x, y, MOSS[0 if rim and y > cy else 1 if rim else 3 if rnd(seed + 1, x, y) < 0.25 else 2])


def plinth_top():
    """The slab the figure stands on: a chamfered edge, a worn middle and moss in two corners."""
    px = stone(11)
    for y in range(N):
        for x in range(N):
            e = min(x, y, N - 1 - x, N - 1 - y) - 2
            if e <= 0:
                px[y][x] = STONE[4]
            elif e == 2:
                px[y][x] = STONE[1]
    for x, y in ((21, 6), (20, 7), (20, 8), (19, 9), (18, 10), (18, 11), (17, 12)):
        put(px, x, y, STONE[0])
        put(px, x + 1, y, STONE[4])
    moss(px, 7, 24, 4.2, 40)
    moss(px, 25, 8, 3.2, 41)
    return px


def plinth_side():
    """A lit upper lip, a sunk field and a heavy foot, with moss climbing from the ground."""
    px = stone(12)
    for x in range(N):
        put(px, x, FIRST, STONE[4])
        put(px, x, FIRST + 1, STONE[2] if x % 9 else STONE[1])
        put(px, x, N - 2, STONE[2] if rnd(13, x) < 0.7 else STONE[1])
        put(px, x, N - 1, STONE[1] if rnd(14, x) < 0.7 else STONE[0])
    for x, y in ((25, 24), (25, 25), (24, 26), (24, 27), (23, 28)):
        put(px, x, y, STONE[0])
    moss(px, 5, 31, 3.0, 42)
    moss(px, 27, 31, 2.4, 43)
    return px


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
    px = plinth_side()
    left, top = (N - 12) // 2, FIRST
    for y in range(10):
        for x in range(12):
            sunk = 0 < x < 11 and 0 < y < 9
            put(px, left + x, top + y, STONE[0] if sunk else STONE[4] if y == 0 or x == 0 else STONE[1])
    for y, row in enumerate(rows):
        for x, c in enumerate(row):
            if c != ".":
                put(px, left + 1 + x, top + 1 + y, AMBER[3] if c == "+" else AMBER[2])
    return px


def button():
    """A stone plate with a sunk ring; only the middle half shows."""
    px = stone(15)
    for y in range(N):
        for x in range(N):
            e = max(abs(x - 15.5), abs(y - 15.5))
            if 7 < e <= 8:
                px[y][x] = STONE[4] if x + y < N else STONE[1]
            elif 4 < e <= 5:
                px[y][x] = STONE[0]
            elif e <= 2:
                px[y][x] = AMBER[1] if e > 1 else AMBER[2]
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
