"""Generates the desert pyramid's trap and door tiles from its committed brick and tile art.

Writes OpenGLTest/assets/textures/blocks/:
  pyramid_pressure_tile.png  - a floor tile with a recessed plate and a carved eye (the dart and boulder triggers)
  pyramid_cracked_tiles.png  - a floor tile split by dark cracks (the crumbling floor)
  pyramid_false_wall.png     - the bricks with a hairline crack round one block (the hidden niche's wall)
  pyramid_sand_hatch.png     - a ceiling slab with a square hatch and sand in its seams (the sand trap)
  pyramid_seal.png           - the bricks with a gold seal on a blue band (the treasury's door)
  spike_trap_armed.png       - spike_trap.png with the tips risen and lit in its holes (the spike trap's tell)

Limited palette: only the shades already in pyramid_tiles.png / pyramid_bricks.png / the sarcophagus gold and blue,
plus one darker crack shade. No blends, no single white pixels. Run from the repo root:
  python tools/generate-pyramid-trap-tiles.py
"""
from pathlib import Path

from PIL import Image

BLOCKS = Path("OpenGLTest/assets/textures/blocks")

LIGHT = (230, 217, 179, 255)
PALE = (217, 204, 164, 255)
MID = (206, 194, 154, 255)
SHADE = (193, 180, 140, 255)
DUSK = (176, 158, 114, 255)
DARK = (150, 128, 88, 255)
CRACK = (112, 92, 58, 255)
SAND = (222, 196, 128, 255)
SAND_DARK = (196, 166, 98, 255)
GOLD_LIGHT = (246, 210, 80, 255)
GOLD = (220, 170, 40, 255)
GOLD_DARK = (170, 120, 20, 255)
BLUE = (28, 58, 160, 255)
BLUE_LIGHT = (44, 110, 224, 255)


def load(name):
    return Image.open(BLOCKS / f"{name}.png").convert("RGBA")


def rect(im, x0, y0, x1, y1, color):
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            im.putpixel((x, y), color)


def outline(im, x0, y0, x1, y1, color):
    for x in range(x0, x1 + 1):
        im.putpixel((x, y0), color)
        im.putpixel((x, y1), color)
    for y in range(y0, y1 + 1):
        im.putpixel((x0, y), color)
        im.putpixel((x1, y), color)


def path(im, points, color):
    """Draws a 1px polyline through integer points, stepping one axis at a time (no diagonal blends)."""
    for (x0, y0), (x1, y1) in zip(points, points[1:]):
        x, y = x0, y0
        im.putpixel((x % 32, y % 32), color)
        while (x, y) != (x1, y1):
            if x != x1:
                x += 1 if x1 > x else -1
            elif y != y1:
                y += 1 if y1 > y else -1
            im.putpixel((x % 32, y % 32), color)


def pressure_tile():
    im = load("pyramid_tiles")
    # A recessed plate over the middle: a dark rim, a lit top-left lip and a shaded inner field
    outline(im, 5, 5, 26, 26, DARK)
    for i in range(6, 26):
        im.putpixel((i, 6), DUSK)
        im.putpixel((6, i), DUSK)
        im.putpixel((i, 25), PALE)
        im.putpixel((25, i), PALE)
    rect(im, 7, 7, 24, 24, SHADE)
    # A carved eye on the plate, the trigger's sign
    eye = [
        "....######....",
        "..##......##..",
        ".#....##....#.",
        "#....####....#",
        ".#....##....#.",
        "..##......##..",
        "....######....",
    ]
    for j, row in enumerate(eye):
        for i, c in enumerate(row):
            if c == "#":
                im.putpixel((9 + i, 12 + j), CRACK)
    return im


def cracked_tiles():
    im = load("pyramid_tiles")
    path(im, [(3, 0), (5, 6), (11, 9), (14, 15), (12, 21), (16, 27), (15, 31)], CRACK)
    path(im, [(11, 9), (19, 7), (24, 2), (27, 0)], CRACK)
    path(im, [(14, 15), (22, 17), (31, 14)], CRACK)
    path(im, [(12, 21), (5, 24), (0, 23)], CRACK)
    path(im, [(22, 17), (25, 24), (29, 31)], CRACK)
    # The crack's lit lip on its lower-right side, in the tile's dark shade
    for y in range(32):
        for x in range(32):
            if im.getpixel((x, y)) == CRACK:
                for dx, dy in ((1, 0), (0, 1)):
                    p = ((x + dx) % 32, (y + dy) % 32)
                    if im.getpixel(p) not in (CRACK,):
                        im.putpixel(p, DARK)
    return im


def false_wall():
    im = load("pyramid_bricks")
    # A hairline crack wandering over one brick and a chipped corner, subtle but there for a careful eye
    path(im, [(18, 3), (20, 7), (19, 11), (22, 13)], DUSK)
    path(im, [(6, 18), (9, 21), (8, 25), (11, 28)], DUSK)
    for p in ((20, 7), (8, 25)):
        im.putpixel(p, DARK)
    return im


def sand_hatch():
    im = load("pyramid_tiles")
    outline(im, 2, 2, 29, 29, CRACK)
    outline(im, 3, 3, 28, 28, DARK)
    # Sand in the seams: grains along the hatch's edge, darker in the cracks
    for i in range(3, 29, 3):
        im.putpixel((i, 2), SAND)
        im.putpixel((2, i + 1), SAND)
        im.putpixel((i + 1, 29), SAND_DARK)
        im.putpixel((29, i), SAND_DARK)
    return im


def seal():
    im = load("pyramid_bricks")
    rect(im, 0, 12, 31, 19, BLUE)
    for x in range(0, 32, 4):
        im.putpixel((x, 12), BLUE_LIGHT)
        im.putpixel((x + 2, 19), BLUE_LIGHT)
    disc = [
        "...####...",
        ".##oooo##.",
        ".#oo**oo#.",
        "#oo*oo*oo#",
        "#o*oooo*o#",
        "#o*oooo*o#",
        "#oo*oo*oo#",
        ".#oo**oo#.",
        ".##oooo##.",
        "...####...",
    ]
    colors = {"#": GOLD_DARK, "o": GOLD, "*": GOLD_LIGHT}
    for j, row in enumerate(disc):
        for i, c in enumerate(row):
            if c in colors:
                im.putpixel((11 + i, 11 + j), colors[c])
    return im


def spike_trap_armed():
    # Every hole fills with a risen tip: the dark of the hole goes steel gray, the faint tips bright
    im = load("spike_trap")
    swap = {
        (42, 33, 24, 255): (97, 97, 97, 255),
        (97, 97, 97, 255): (210, 210, 210, 255),
        (161, 161, 161, 255): (210, 210, 210, 255),
    }
    for y in range(32):
        for x in range(32):
            p = im.getpixel((x, y))
            if p in swap:
                im.putpixel((x, y), swap[p])
    return im


def main():
    outputs = {
        "pyramid_pressure_tile": pressure_tile(),
        "pyramid_cracked_tiles": cracked_tiles(),
        "pyramid_false_wall": false_wall(),
        "pyramid_sand_hatch": sand_hatch(),
        "pyramid_seal": seal(),
        "spike_trap_armed": spike_trap_armed(),
    }
    for name, im in outputs.items():
        im.save(BLOCKS / f"{name}.png")
        print("wrote", BLOCKS / f"{name}.png")


if __name__ == "__main__":
    main()
