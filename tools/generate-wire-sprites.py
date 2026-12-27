"""Deterministic generator of the wire, spring and wirecutter sprites, and the wound wire tile.

One hank of wire (two strands of a coil, one end loose) and one spring (a helix seen from the side) are repainted for every
metal that has a plate, each in the plate's own ramp (METALS in generate-metal-plate-sprites.py), so a metal reads the
same as plate, wire and spring. The strands are shaded across: a dark underside, the calm metal, one light line along
the top that fades toward the turns. The wirecutter is hand-placed: two bronze jaws on a pin over oak grips. The tile is
the spring coiler's copper wire (models/block/spring_coiler.json).

Run from the repo root:
    python -I tools/generate-wire-sprites.py           (writes the sprites)
    python -I tools/generate-wire-sprites.py --check   (exit 1 if any file differs)
"""
import importlib.util
import math
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import progression_art_common as art  # noqa: E402

spec = importlib.util.spec_from_file_location("plates", os.path.join(HERE, "generate-metal-plate-sprites.py"))
plates = importlib.util.module_from_spec(spec)
spec.loader.exec_module(plates)

SIZE = 32
STEPS = 240


def hank():
    """The wire's drawing as swatch keys: two rings of one strand around one middle, one end loose."""
    rows = [["."] * SIZE for _ in range(SIZE)]
    turn = math.radians(-20)

    def ring(rx, ry):
        path = []
        for i in range(STEPS):
            a = math.tau * i / STEPS
            u, v = rx * math.cos(a), ry * math.sin(a)
            path.append((15.5 + u * math.cos(turn) - v * math.sin(turn), 15 + u * math.sin(turn) + v * math.cos(turn),
                         math.cos(a)))
        return path

    loose = [(21 + 7.5 * t, 23.5 + 5.5 * t - 3 * t * t, 1.0) for t in (i / 30 for i in range(31))]
    for path in (loose, ring(12.4, 10.4), ring(9.2, 7.2)):
        for y in range(SIZE):
            for x in range(SIZE):
                near = min(path, key=lambda p: (p[0] - x - 0.5) ** 2 + (p[1] - y - 0.5) ** 2)
                distance = math.hypot(near[0] - x - 0.5, near[1] - y - 0.5)
                if distance > 1.95:
                    continue
                if distance > 1.05:
                    # The ring between two strands stays the inner one's dark line
                    if rows[y][x] == "." or path is not loose:
                        rows[y][x] = "a" if y > 18 else "b"
                    continue
                above = near[1] - y - 0.5
                shine = -0.75 < near[2] < 0.1
                rows[y][x] = "d" if above < -0.3 else ("g" if -0.55 < near[2] < -0.1 else "f") if shine and above > 0.1 else "e"
    return ["".join(row) for row in rows]


def helix():
    """The spring's drawing as swatch keys: four near turns falling to the right, each led back behind to the next."""
    rows = [["."] * SIZE for _ in range(SIZE)]
    half = 3.5

    def turn(top, near):
        side = -1 if near else 1
        path = []
        for i in range(STEPS + 1):
            a = math.pi * i / STEPS
            path.append((15.5 + side * 8.6 * math.cos(a), top + half * i / STEPS + (0.7 if near else -0.4) * math.sin(a),
                         side * math.cos(a)))
        for y in range(SIZE):
            for x in range(SIZE):
                close = min(path, key=lambda p: (p[0] - x - 0.5) ** 2 + (p[1] - y - 0.5) ** 2)
                distance = math.hypot(close[0] - x - 0.5, close[1] - y - 0.5)
                if distance > (2.2 if near else 1.3):
                    continue
                if near and distance > 1.3:
                    rows[y][x] = "a" if y > 17 else "b"
                    continue
                above = close[1] - y - 0.5
                if not near:
                    rows[y][x] = "d" if above > 0 else "c"
                elif above > 0.35 and close[2] < 0.35:
                    rows[y][x] = "g" if -0.6 < close[2] < -0.05 else "f"
                else:
                    rows[y][x] = "d" if above < -0.45 else "e"

    for n in range(3):
        turn(4 + n * 2 * half + half, near=False)
    for n in range(4):
        turn(4 + n * 2 * half, near=True)
    # The far strands are inked where they leave the coil's outline
    painted = [row[:] for row in rows]
    for y in range(1, SIZE - 1):
        for x in range(1, SIZE - 1):
            if painted[y][x] == "." and any(painted[y + dy][x + dx] in "cd" for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                rows[y][x] = "a" if y > 17 else "b"
    return ["".join(row) for row in rows]


# j k l m n: the bronze from dark to light, p the pin; o q r s t: the oak grips from dark to light
WIRECUTTER = (
    "................................",
    "...........jj......jj...........",
    "..........jlnj....jnlj..........",
    "..........jlmnj..jnmlj..........",
    ".........jklmnj..jnmlkj.........",
    ".........jkllmj..jmllkj.........",
    ".........jkllmnjjnmllkj.........",
    ".........jkkllmjjmllkkj.........",
    "..........jkllmjjmllkj..........",
    "..........jkklljjllkkj..........",
    "...........jkkllllkkj...........",
    "............jklnmlkj............",
    "............jlnppmlj............",
    "............jlmppklj............",
    "............jkmlkkkj............",
    "...........jklmjjlkkj...........",
    "..........jkllj..jllkj..........",
    ".........jkllj....jllkj.........",
    "........oqqkj......jkqqo........",
    "........oqrqo......oqrqo........",
    ".......oqrsqo......oqsrqo.......",
    ".......oqstqo......oqtsqo.......",
    ".......oqstqo......oqtsqo.......",
    ".......oqssqo......oqssqo.......",
    ".......oqrsqo......oqsrqo.......",
    ".......oqrsqo......oqsrqo.......",
    ".......oqqrqo......oqrqqo.......",
    "........oqrro......orrqo........",
    "........oqqro......orqqo........",
    ".........ooo........ooo.........",
    "................................",
    "................................",
)
TOOL = {**art.keyed("jklmnp", "45240e 906023 b37b2f cf9c49 f0c468 5f3c15"),
        **art.keyed("oqrst", "3a1f14 6b3d20 87522b a5693a bf8650")}


# The spring coiler's spool and spring, seamless both ways: eight strands lying side by side, a texel of shadow between
# them, and a shine that wanders along each strand by a step or two so the rows never line up into a grid.
WOUND = art.ramp("5e2c22 8c4832 b4683f d28a56 eab182")
SHINE = (3, 9, 6, 13, 1, 11, 5, 15)


def wound_wire():
    image = Image.new("RGBA", (SIZE, SIZE), art.CLEAR)
    px = image.load()
    for y in range(SIZE):
        strand, across = divmod(y, 4)
        for x in range(SIZE):
            along = (x - SHINE[strand]) % 16
            shine = along < 5
            px[x, y] = WOUND[(4 if along in (1, 2, 3) else 3 if shine or along > 13 else 2, 3 if shine else 2, 1, 0)[across]]
    return image


def outputs():
    made = [(os.path.join(art.BLOCKS, "wound_wire.png"), wound_wire()),
            (os.path.join(art.ITEMS, "wirecutter.png"), art.paint(WIRECUTTER, TOOL))]
    drawings = {"wire": hank(), "spring": helix()}
    for metal, colors in plates.METALS.items():
        for part, rows in drawings.items():
            made.append((os.path.join(art.ITEMS, "%s_%s.png" % (metal, part)), art.paint(rows, plates.swatches(colors))))
    return made


if __name__ == "__main__":
    sys.exit(art.run(outputs(), sys.argv))
