"""The dynamite stick, 32x32.

Writes, under OpenGLTest/assets/textures:
  items/weapons/dynamite.png          the icon, the drop and the stick in hand
  items/weapons/dynamite_lit.png      the thrown stick, its shortened fuse ending in the spark
  items_emissive/dynamite_lit.png     what of that glows (red channel, TextureAtlas.BuildEmissive's rule)

A round tube lying toward the upper right, shaded across from the upper left, with two bands of paper bent round it and its
far end showing. The spark's middle must stay where Entities.LitStick has it (SparkOnSprite), which lights the ground and
sheds the sparks from there. Deterministic. Run from the repo root:
    python tools/generate-dynamite-art.py
"""
import math
from pathlib import Path

from PIL import Image

TEXTURES = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures"
SIZE = 32


def ramp(text):
    """The opaque colors of a ramp, dark to light."""
    return [tuple(int(hexed[i:i + 2], 16) for i in (0, 2, 4)) + (255,) for hexed in text.split()]


RED = ramp("3a0f20 611624 8d1f28 b82e2a d94a31 ef7444 fba868")
PAPER = ramp("5a4130 8c6d4c bd9c6e e2c993 f8eabf")
FUSE = ramp("33241f 66493a 9c7a58 d3b88a")
SPARK = ramp("c8401a ff8a26 ffd04e fff7cf")

# The near end of the tube's axis, its length to the middle of the far face, its radius and how deep its round ends are
NEAR = (8.6, 24.4)
LENGTH = 19.0
RADIUS = 4.35
DEPTH = 1.8

UNLIT_FUSE = [(22, 9), (23, 8), (24, 8), (25, 7), (25, 6), (26, 5), (27, 4), (28, 4), (29, 5)]
LIT_FUSE = UNLIT_FUSE[:7]

# The spark about the fuse's end, a letter a shade of SPARK, and how strongly each glows
SPARK_ART = [
    "....a....",
    ".a..b..a.",
    "..b.c.b..",
    "...cdc...",
    "abcdddcba",
    "...cdc...",
    "..b.c.b..",
    ".a..b..a.",
    "....a....",
]
SPARK_GLOW = (110, 170, 225, 255)


def tube():
    """Every texel of the tube as (along, across in -1..1, whether it is the far face)."""
    texels, half = {}, math.sqrt(0.5)
    for y in range(SIZE):
        for x in range(SIZE):
            rx, ry = x + 0.5 - NEAR[0], y + 0.5 - NEAR[1]
            along, across = (rx - ry) * half, (rx + ry) * half / RADIUS
            if abs(across) > 1:
                continue
            bulge = DEPTH * math.sqrt(1 - across * across)
            if -bulge <= along <= LENGTH + bulge:
                texels[x, y] = along, across, along > LENGTH - bulge
    return texels


def face_color(along, across, edge):
    if edge:
        return PAPER[0]
    if ((along - LENGTH) / DEPTH) ** 2 + across ** 2 > 0.62:
        return PAPER[1 if across > -0.1 else 2]
    return PAPER[4 if across < -0.35 else 3 if across < 0.25 else 2]


def side_color(along, across, edge):
    shade = 4 if across <= -0.62 else 5 if across < -0.3 else 4 if across < 0.02 else 3 if across < 0.38 else \
        2 if across < 0.72 else 1
    # What lies round the tube bows with it
    bow = along + 1.5 * math.sqrt(1 - across * across)
    if 3.2 < bow < 5.6 or 13.6 < bow < 16.0:
        return PAPER[0 if edge else shade - 1]
    if edge:
        return RED[0]
    # Each band's shadow, the shine in two short runs, and the wrapping's seam
    if 5.6 <= bow < 6.5 or 16.0 <= bow < 16.9:
        shade = max(1, shade - 1)
    if shade == 5 and 7.4 < bow < 9.6:
        shade = 6
    elif shade == 5 and 11.8 < bow < 13:
        shade = 4
    if abs(bow - (10.6 + across * 2.2)) < 0.45 and shade < 5:
        shade -= 1
    return RED[shade]


def neighbors(x, y):
    return (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)


def stick(fuse):
    texels = tube()
    colors = {}
    for at, (along, across, face) in texels.items():
        edge = any(n not in texels for n in neighbors(*at))
        colors[at] = (face_color if face else side_color)(along, across, edge)
    for at in fuse:
        for n in neighbors(*at):
            colors.setdefault(n, FUSE[0])
    for i, at in enumerate(fuse):
        colors[at] = FUSE[3 - i % 3]
    return colors


def add_spark(colors):
    """Draws the spark over the fuse's end; returns the glow of each of its texels."""
    glow = {}
    cx, cy = LIT_FUSE[-1]
    for j, row in enumerate(SPARK_ART):
        for i, letter in enumerate(row):
            at = cx - 4 + i, cy - 4 + j
            if letter == "." or not all(0 <= c < SIZE for c in at):
                continue
            shade = "abcd".index(letter)
            colors[at] = SPARK[shade]
            glow[at] = (SPARK_GLOW[shade],) * 3 + (255,)
    return glow


def write(path, colors, ground=(0, 0, 0, 0)):
    image = Image.new("RGBA", (SIZE, SIZE), ground)
    for at, color in colors.items():
        image.putpixel(at, color)
    image.save(TEXTURES / path)


write("items/weapons/dynamite.png", stick(UNLIT_FUSE))
lit = stick(LIT_FUSE)
write("items_emissive/dynamite_lit.png", add_spark(lit), (0, 0, 0, 255))
write("items/weapons/dynamite_lit.png", lit)
