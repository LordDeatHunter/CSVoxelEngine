"""Draws the farmed cotton's art (32x32, drawn texel by texel in the cotton plant's own palette):

blocks/  cotton_stage0 (seedling), cotton_stage1 (leafy young plant), cotton_stage2 (grown, in flower and green boll)
items/   cotton_seeds (dark brown seeds, a tuft of lint left on each)

The ripe and picked stages are the wild plant's tiles (cotton_plant, cotton_plant_picked), which this never writes.

    python -I tools/generate-cotton-crop-art.py [--out DIR] [name ...]

Without names it writes all four; name the ones to redraw, so a tile edited by hand is never lost. --out writes them
flat into another folder, to look at first."""
import os
import sys

from PIL import Image

N = 32
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures")

PALETTE = {
    # The cotton plant's greens, outline first
    "#": "044c4c", "d": "1a7546", "m": "42a23d", "l": "7ace4a", "h": "afef5a",
    # Petals: a pale yellow, well apart from the white of a ripe boll
    "O": "a8752f", "P": "dcb04a", "Q": "f3d873", "R": "fbf0b4",
    # Seed coat, outline first, and the lint on it
    "k": "2e1b16", "a": "4a2c20", "b": "6b4230", "c": "8f5f42", "e": "b98a63",
    "g": "a4adaf", "w": "d8dedf", "W": "f6f7f7",
}

SEEDLING = """
........##........
.......#hl#.......
..###..#lm#..###..
.#hll#.#lm#.#llm#.
#hllmm##lm##mlmmd#
#lmmmmd#lm#dmmmdd#
.#ddmmddlmddmmdd#.
..###dd#lm#dd###..
.....###lm###.....
.......#lm#.......
.......#lm#.......
"""

# The foot of the plant, the same leaves in every later stage
FOOT = """
........#hlmml#lm###..##........
........#lmlmlmlm##l##lh#.......
.........#mmmdmmm##lmlml#.......
..........#mdmdlm#mdmmm#........
...........#dd#lm#dmdm#.........
............###lm##dd#..........
..............#lm#.##...........
"""

YOUNG = """
...............##...............
..............#hl#..............
..............#lm#..###.........
........###...#lm#.#llh#........
.......#hll##.#lm##mlml#........
.......#llmmm##lm#mmmd#.........
........#mmdmm#lm#dmd#..........
.........##dd##lm####...........
...........###dlm#..............
..............#lm#..............
..............#lm#..............
.........####.#lm#..............
"""

# The grown plant without what it carries: its stem, upper leaves and the branches to its five bolls
GROWN = """
..............#lm#..............
..............#lm#..............
..............#lm#..............
..............#lm#..............
..............#lm#.#.#m.........
..............#lm##l#mlh........
.........m##..#lm##lmlm#........
.........#hl##llm#mdmmm#........
..........lmlmllm#dmdm#.........
..........#mmmdmmm#dd#..........
...........#mdmdm#.##...........
............#ddlm#.....##.......
.............##mm#...##mm#......
........#.....#lm#.##mm##.......
.......mm##...#lm##mm##.........
.......##mm####lmmm##...........
"""

GREEN_BOLL = """
...##...
..#lm#..
.#hlmd#.
.#llmd#.
.#lmmd#.
..#dd#..
"""

FLOWER = """
..OO.OO.
.OQRORQO
.OPRQRPO
..OPQPO.
..#dOd#.
...##...
"""

SEED_RIGHT = """
......gg..
.....gWWg.
...kkwWWg.
..kbcwWwg.
.kbeccwg..
.kbeccbk..
kbceccbk..
kbccbbak..
kabbbaak..
.kkaakk...
...kk.....
"""

SEED_LEFT = """
..gg......
.gWWg.....
.gWWwkk...
.gwWwcbk..
..gwecbbk.
..kceccbk.
..kbceccbk
..kbccbbak
..kaabbbak
...kkaakk.
.....kk...
"""


def rows(art):
    return art.strip("\n").split("\n")


def stamp(image, art, x0, y0):
    for y, row in enumerate(rows(art)):
        for x, key in enumerate(row):
            if key != "." and 0 <= x0 + x < N and 0 <= y0 + y < N:
                h = PALETTE[key]
                image.putpixel((x0 + x, y0 + y), tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) + (255,))


def drawn(*stamps):
    image = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    for art, x0, y0 in stamps:
        stamp(image, art, x0, y0)
    return image


def standing(art, x0=0, lift=0):
    """The stamp that sets `art` on the tile's bottom edge, `lift` rows up."""
    return art, x0, N - len(rows(art)) - lift


SPRITES = {
    "cotton_stage0": ("blocks", drawn(standing(SEEDLING, 7))),
    "cotton_stage1": ("blocks", drawn(standing(FOOT), standing(YOUNG, 0, 7))),
    "cotton_stage2": ("blocks", drawn(standing(FOOT), standing(GROWN, 0, 7), (FLOWER, 12, 4), (GREEN_BOLL, 4, 9),
                                      (GREEN_BOLL, 21, 8), (GREEN_BOLL, 2, 17), (FLOWER, 22, 15))),
    "cotton_seeds": ("items", drawn((SEED_RIGHT, 6, 4), (SEED_LEFT, 16, 6), (SEED_LEFT, 0, 14), (SEED_RIGHT, 21, 17),
                                    (SEED_RIGHT, 10, 17))),
}


def main(args):
    out = None
    if args[:1] == ["--out"]:
        out, args = args[1], args[2:]
    unknown = set(args) - set(SPRITES)
    if unknown:
        sys.exit(f"unknown: {', '.join(sorted(unknown))}")
    for name, (folder, image) in SPRITES.items():
        if args and name not in args:
            continue
        path = os.path.join(out or os.path.join(ROOT, folder), f"{name}.png")
        image.save(path)
        print(path)


if __name__ == "__main__":
    main(sys.argv[1:])
