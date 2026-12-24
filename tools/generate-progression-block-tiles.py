"""Deterministic generator of the progression overhaul's block tiles (placeholder art, listed in USER_TODO.md).

Writes, under OpenGLTest/assets/textures/blocks (32x32, opaque and seamless unless noted):
  frostburn_ore                      intergrown, full-block cold-fire crystals
  igloo_bricks, igloo_lamp           packed snow blocks; the lamp is a snow frame around an ice pane with a frostburn flame
  pyramid_bricks                     large sandstone ashlars in the sandstone tile's own shades
  pyramid_bricks_carved_1..3         one framed block each, cut with invented signs that keep traces of paint
  pyramid_tiles                      four floor slabs with lapis studs where they meet
  pyramid_pillar, pyramid_pillar_top a fluted drum and its end
  sarcophagus_top, sarcophagus_foot_top  the lid's figure seen from above, one painting over the coffin's two cells
  sarcophagus_side/_front/_bottom    its long side, its end, the plain base
  dart_trap                          a carved face whose mouth is the dart hole
  spike_trap                         a floor slab with nine sockets
  spike_trap_spikes                  the spikes themselves, a cutout on a clear ground (for a cross or plane model)
Grain is a fixed hash of the texel, wrapped at 32 so every tile repeats; each family holds only its ramp's swatches.

Run from the repo root:
    python -I tools/generate-progression-block-tiles.py           (writes the tiles)
    python -I tools/generate-progression-block-tiles.py --check   (exit 1 if any file differs)
"""
import math
import os
import sys

from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

SIZE = 32
# Sandstone: the two joint shades of the tower's sandstone bricks, then the sandstone tile's five.
SAND = art.ramp("968058 b09e72 c1b48c cec29a d9cca4 e6d9b3 f4e8c5")
SNOW = art.ramp("a9bdcc c6d4dd e0e5e6 eef1f1 f9fafa")
ICE = art.ramp("3c6a9c 70aad8 86bee6 a8d6f2 d4eefc")
FROST = art.ramp("16103c 2a1c7a 2c4cd0 3a9cf0 86e4fa e4fcff")
GOLD = art.ramp("3c2408 6e460a 8e5e10 aa7814 dcaa28 f6d250 fff096")
LAPIS = art.ramp("101a54 1c3aa0 2c6ee0 62b0f8")
PAINT_BLUE, PAINT_RED = art.rgba("3f5f96"), art.rgba("9c4a34")
IRON = art.ramp("202020 3c3c3c 616161 a1a1a1 d2d2d2")
HOLE = art.rgba("2a2118")

# Invented signs, seven texels by nine.
SIGNS = {
    "staff": ("#.....#", "#.....#", ".#...#.", "..###..", "...#...", "...#...", ".#####.", "...#...", "...#..."),
    "well": ("..###..", ".#...#.", ".#...#.", "..###..", ".......", "#.#.#.#", ".#.#.#.", ".......", "#######"),
    "gate": ("#######", "#......", "#.###..", "#.#.#..", "#.###..", "#......", "#...#..", "#..#.#.", "#...#.."),
    "hill": ("...#...", ".#.#.#.", "..###..", "#######", "..###..", ".#...#.", "#.....#", "#.....#", "#######"),
    "hook": ("###....", "..#....", "..#.###", "..#.#..", "..###..", "....#..", "###.#..", "#...#..", "#####.."),
    "seed": ("...#...", "..#.#..", ".#...#.", "#..#..#", ".#...#.", "..#.#..", "...#...", ".#####.", "#.....#"),
}


def grain(x, y, salt):
    """A fixed 0..1 value per texel, wrapped at the tile edge."""
    n = ((x % SIZE) * 374761393 + (y % SIZE) * 668265263 + salt * 2246822519) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((n ^ (n >> 16)) & 0xFFFF) / 65535


def tile(fill):
    """A tile from fill(x, y) -> color."""
    image = Image.new("RGBA", (SIZE, SIZE), art.CLEAR)
    px = image.load()
    for y in range(SIZE):
        for x in range(SIZE):
            px[x, y] = fill(x, y)
    return image


def speckle(colors, base, x, y, salt, lighter=0.10, darker=0.14):
    """The base shade, or a neighbor on the ramp for a scattering of single grains."""
    roll = grain(x, y, salt)
    step = 1 if roll < lighter else -1 if roll > 1 - darker else 0
    return colors[max(0, min(len(colors) - 1, base + step))]


def block_face(colors, x, y, width, height, base, salt, joint=0, lit=None, shade=None):
    """One beveled block's texel, x and y measured inside the block: a joint line on the right and bottom, a lit top
    and left edge, a shaded edge before the joint, grain between."""
    lit = base + 1 if lit is None else lit
    shade = base - 1 if shade is None else shade
    if x == width - 1 or y == height - 1:
        return colors[joint]
    if y == 0 or x == 0:
        return colors[lit]
    if y == height - 2 or x == width - 2:
        return colors[shade]
    return speckle(colors, base, x * 7 + salt, y * 3 + salt, salt)


def bricks(colors, width, height, base, joint=0, soft_corners=False):
    """Courses of width x height blocks, every other course shifted half a block; each block's tone leans a step
    by its place."""
    def fill(x, y):
        course = y // height
        bx = (x + (width // 2 if course % 2 else 0)) % SIZE
        column, ix, iy = bx // width, bx % width, y % height
        lean = int(grain(column, course, 11 + width) * 3) - 1
        tone = max(joint + 2, min(len(colors) - 2, base + (lean if lean < 1 else 0)))
        if soft_corners and (ix in (0, width - 2)) and (iy in (0, height - 2)):
            return colors[joint + 1]
        return block_face(colors, ix, iy, width, height, tone, column * 5 + course * 3, joint)
    return tile(fill)


def frostburn_ore():
    """Intergrown blades of cold fire. Both the fracture beds and crystal faces wrap."""
    colors = art.ramp("202044 2c3264 354b87 4066a5 5089c2 69b2d9 95dbe9 d2f7f8")
    image = tile(lambda x, y: colors[1 + int((x + 2*y) % 16 < 7)])
    px = image.load()

    def blade(x, y, rows, tone=0, mirror=False):
        for j, row in enumerate(rows):
            for i, c in enumerate(row[::-1] if mirror else row):
                if c != ".":
                    px[(x+i) % SIZE, (y+j) % SIZE] = colors[max(0, int(c) + tone)]

    long = (".........65", ".......6764", ".....566553", "....5555443", "...4545442.",
            "...4454432.", "..4345432..", "..3454322..", ".2344321...", ".234321....",
            ".23321.....", "12321......", "1221.......", "121........")
    split = ("...54....", "..564..5.", ".4553.54.", ".4543543.", "34433542.", "34324432.",
             "3423432..", "2323321..", "222321...", "11221....", ".111.....")
    flake = ("....554", "..56543", ".44432.", "34321..", "2321...", "11.....")
    # Recessed faces run against the grain of the larger, exposed fans.
    for x, y in [(1, 0), (12, -4), (22, 4), (-4, 11), (6, 9), (14, 15), (23, 20), (3, 21)]:
        blade(x, y, long, -2, True)
    for x, y in [(0, 2), (18, 7), (8, 18), (24, 24)]:
        blade(x, y, split, -1)
    for x, y, shade in [(6, -3, 0), (21, 3, -1), (12, 12, 0), (-3, 17, 0), (20, 22, -1)]:
        blade(x, y, long, shade)
    for x, y, shade in [(2, -1, -1), (10, 5, 0), (23, 13, -1), (3, 19, 0), (14, 26, -1)]:
        blade(x, y, flake, shade)
    # Chipped tips and short secondary facets break up the long parallel cleavages.
    blade(14, 29, ("..5", ".64", "54.", "3.."))
    blade(20, 11, ("..46.", ".573.", "553.4", "43.53", "2.32."))
    blade(0, 15, (".43..", "342..", "23.45", "2.34."))
    blade(11, 23, ("..53", ".643", "453.", "32.."))
    blade(29, 4, ("..54", ".653", "442.", "32.."))
    return image


def igloo_bricks():
    return bricks(SNOW, 16, 8, 3, joint=0, soft_corners=True)


def igloo_lamp():
    image = igloo_bricks()
    px = image.load()
    flame = (0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 5, 4, 4, 3, 2)   # half widths, tip first
    for y in range(6, 26):
        for x in range(6, 26):
            frame = x in (6, 25) or y in (6, 25)
            px[x, y] = SNOW[0] if frame else speckle(ICE, 1 if (x + y) % 9 else 2, x, y, 5, 0.12, 0.10)
    for row, half in enumerate(flame):
        y = 8 + row
        for dx in range(-half, half + 1):
            edge = half - abs(dx)
            heat = row / len(flame)
            core = FROST[5] if edge >= 3 and heat > 0.45 else FROST[4] if edge >= 2 else FROST[3] if edge >= 1 else FROST[2]
            px[15 + dx + (1 if row < 4 and row % 2 else 0), y] = core
    for x in range(11, 21):                                    # the lamp's bowl
        px[x, 24] = SNOW[1] if x in (11, 20) else SNOW[3]
    return image


def pyramid_bricks():
    return bricks(SAND, 16, 16, 3)


def framed_block(inner):
    """A single 32x32 ashlar with a sunk panel: inner(x, y) -> color or None paints the panel (texels 4..27)."""
    def fill(x, y):
        if 4 <= x <= 27 and 4 <= y <= 27:
            color = inner(x, y)
            if color:
                return color
            if x == 4 or y == 4:
                return SAND[1]
            if x == 27 or y == 27:
                return SAND[5]
            return speckle(SAND, 2, x, y, 21)
        return block_face(SAND, x, y, SIZE, SIZE, 3, 17)
    return tile(fill)


def sign_at(name, left, top, x, y):
    rows = SIGNS[name]
    return 0 <= y - top < len(rows) and 0 <= x - left < 7 and rows[y - top][x - left] == "#"


def carved(layout):
    """layout: (sign, left, top, paint or None) entries."""
    def inner(x, y):
        for name, left, top, paint in layout:
            if sign_at(name, left, top, x, y):
                faded = grain(x, y, 31) < 0.3
                return SAND[0] if paint is None or faded else paint
        return None
    return framed_block(inner)


def pyramid_tiles():
    def fill(x, y):
        ix, iy = x % 16, y % 16
        dark = (x // 16 + y // 16) % 2
        wx, wy = min(x, SIZE - x) if x < 4 or x > 28 else abs(x - 16), min(y, SIZE - y) if y < 4 or y > 28 else abs(y - 16)
        if wx + wy <= 2:                                       # a lapis stud where four slabs meet
            return LAPIS[2] if wx + wy == 0 else LAPIS[1]
        if 3 <= ix <= 11 and 3 <= iy <= 11 and (ix in (3, 11) or iy in (3, 11)):
            return SAND[2 if dark else 3]                       # the inlaid line
        return block_face(SAND, ix, iy, 16, 16, 3 if dark else 4, 40 + dark)
    return tile(fill)


def pyramid_pillar():
    flute = (2, 3, 4, 5, 5, 4, 3, 1)                            # shade across one flute, its groove last
    def fill(x, y):
        if y == SIZE - 1:
            return SAND[0]
        if y in (0, SIZE - 3):
            return SAND[5]
        if y in (1, SIZE - 2):
            return SAND[2]
        return speckle(SAND, flute[x % 8], x, y, 50, 0.06, 0.08)
    return tile(fill)


def pyramid_pillar_top():
    def fill(x, y):
        dx, dy = x - 15.5, y - 15.5
        distance = math.hypot(dx, dy)
        scallop = 14.2 + 0.9 * math.cos(8 * math.atan2(dy, dx))
        if distance > scallop + 1:
            return block_face(SAND, x, y, SIZE, SIZE, 2, 60)
        if distance > scallop:
            return SAND[0]
        if distance > 11 or 7 < distance <= 8:
            return SAND[5] if dx + dy < 0 else SAND[3]
        if 10 < distance <= 11 or 6 < distance <= 7:
            return SAND[1]
        return speckle(SAND, 4, x, y, 61)
    return tile(fill)


def band(x, y):
    """The sarcophagus's shared rows, the same on its long sides and its ends so they meet round every corner: the
    mask's and the feet's striped sides (rows 0..5), the lid's gold and lapis edge (6..13), the trough's lit lip (14)
    and its gold foot rail (29..31)."""
    if y <= 5:
        return GOLD[1] if y == 5 else (LAPIS[1], LAPIS[2], GOLD[5], GOLD[3])[x % 4]
    if y == 6:
        return GOLD[6 if x % 4 == 1 else 5]
    if y in (7, 12):
        return GOLD[3]
    if 8 <= y <= 11:
        return GOLD[4] if x % 8 in (3, 4) and y in (9, 10) else LAPIS[2] if (x // 2 + y) % 2 else LAPIS[1]
    if y == 13:
        return GOLD[0]                                          # the shadow under the lid
    if y == 14:
        return SAND[6]
    if y == 29:
        return GOLD[3]
    if y == 30:
        return GOLD[5 if x % 4 else 6]
    if y == 31:
        return GOLD[1]
    return None


def sarcophagus_side():
    def fill(x, y):
        edge = band(x, y)
        if edge:
            return edge
        column = x % 8
        if column == 7:
            return SAND[1]
        if column == 0:
            return SAND[5]
        if 17 <= y <= 26 and column in (3, 4):                  # a lapis and gold stave down every panel
            return GOLD[4] if y in (17, 26) else LAPIS[1] if (y // 2) % 2 else LAPIS[2]
        return speckle(SAND, 3, x, y, 70)
    return tile(fill)


def sarcophagus_front():
    def fill(x, y):
        edge = band(x, y)
        if edge:
            return edge
        if x in (3, 28):                                        # the trough's corners (it is 26 texels wide)
            return SAND[5] if x == 3 else SAND[1]
        dx, dy = x - 15.5, y - 21.5
        distance = math.hypot(dx, dy)
        if distance <= 3.6:                                     # the sun disc
            return GOLD[6] if dx + dy < -2 else GOLD[5] if dx + dy < 2 else GOLD[4]
        if distance <= 4.6:
            return GOLD[1]
        if abs(dy) <= 1 and 6 <= abs(dx) <= 11:                 # its wings
            return LAPIS[2] if abs(dy) < 1 and int(abs(dx)) % 2 else LAPIS[1]
        if abs(dy) <= 2 and 5 <= abs(dx) <= 12:
            return GOLD[3]
        return speckle(SAND, 3, x, y, 71)
    return tile(fill)


EYE = art.rgba("1a1020")


def lid_figure(x, y):
    """The sarcophagus seen from above, one painting 32 texels wide and 64 long over its two cells (head at y 0, the
    cells meeting between rows 31 and 32): the trough's rim, the lid's gold edge and on it one figure from headcloth to
    feet. The mask's block shows texels 9..22 by 5..18 on its top, the feet's block 11..20 by 52..59."""
    if x < 3 or x > 28 or y < 1 or y > 62:
        return SAND[1]                                          # outside the trough: never drawn
    if x < 5 or x > 26 or y < 3 or y > 60:                      # the rim, lit outside and shaded under the lid
        return SAND[5] if x in (3, 28) or y in (1, 62) else SAND[2]
    if x in (5, 26) or y in (3, 60):
        return GOLD[3]
    if x in (6, 25) or y in (4, 59):
        return GOLD[5]
    dx = abs(x - 15.5)
    if 9 <= x <= 22 and 5 <= y <= 18:                           # the mask: a striped headcloth round a gold face
        face = math.hypot((x - 15.5) / 3.6, (y - 11.5) / 4.6)
        if face <= 1:
            if y == 10 and 1 <= dx <= 2.5:
                return EYE
            if y == 9 and 1 <= dx <= 3:
                return LAPIS[1]                                 # brows
            if y == 14 and dx <= 1:
                return GOLD[2]                                  # the mouth
            return GOLD[6] if x < 15 and y < 10 else GOLD[5] if x < 18 else GOLD[4]
        if face <= 1.25:
            return GOLD[1]
        return (LAPIS[1], LAPIS[2], GOLD[5], GOLD[3])[(y + int(dx)) % 4]
    if 52 <= y <= 59 and 11 <= x <= 20:                         # the feet, side by side, toes at the far end
        if x in (11, 20) or y in (52, 59):
            return GOLD[1]
        if dx < 1:
            return GOLD[2]
        if y >= 57:
            return GOLD[6] if int(dx) % 2 else GOLD[3]          # toes
        return GOLD[5] if x < 15 else GOLD[4]
    # the body: the headcloth's lappets and shoulders, a broad collar, crossed arms, then bands tapering to the ankles
    if y <= 18:
        half = 8.5
    elif y <= 30:
        half = 9.5
    else:
        half = 9.5 - (y - 30) * 0.16
    if y > 56 or dx > half:
        return speckle(SAND, 3, x, y, 72)
    if dx > half - 1 or y in (5, 56):
        return GOLD[1]                                          # the figure's outline
    if y <= 18:
        return (LAPIS[1], LAPIS[2], GOLD[5], GOLD[3])[(y + int(dx)) % 4]
    if y <= 24:                                                 # the collar: bands bowed round the neck
        ring = int(y - 19 + dx * dx * 0.04)
        return (GOLD[5], LAPIS[2], GOLD[4], PAINT_RED, GOLD[5], LAPIS[1], GOLD[3])[min(ring, 6)]
    if y <= 30:                                                 # the crossed arms
        cross = abs(dx - (30 - y) * 1.2)
        if cross < 1.5:
            return GOLD[6] if cross < 0.5 else GOLD[4]
        if cross < 2.5:
            return GOLD[1]
        return LAPIS[2] if (x + y) % 2 else LAPIS[1]
    if dx < 1:
        return GOLD[6]                                          # the column of signs down the middle
    if dx < 2:
        return GOLD[2]
    row = (y - 31) % 6
    if row == 0:
        return GOLD[5]
    if row == 5:
        return GOLD[3]
    if row in (2, 3):
        return LAPIS[1] if (int(dx) + y) % 3 == 0 else LAPIS[2]
    return PAINT_RED if row == 1 else GOLD[4]


# A model's top face samples its tile with v mirrored (ModelBaker.FlipV), so each half's rows are written back to front:
# the painting's row 0, the crown of the head, lands on the head half's outer end and its two halves meet in the middle.
def sarcophagus_top():
    return tile(lambda x, y: lid_figure(x, SIZE - 1 - y))


def sarcophagus_foot_top():
    return tile(lambda x, y: lid_figure(x, 2 * SIZE - 1 - y))


def sarcophagus_bottom():
    return tile(lambda x, y: block_face(SAND, x, y, SIZE, SIZE, 2, 73, lit=3, shade=1))


def dart_trap():
    def inner(x, y):
        dx, dy = x - 15.5, y - 17.5
        distance = math.hypot(dx, dy)
        if distance <= 2.6:
            return HOLE
        if distance <= 3.7:
            return SAND[0] if dx + dy < 0 else SAND[6]          # the mouth's lip
        if y in (10, 11) and 3 <= abs(dx) <= 5:                 # two eyes
            return SAND[0] if y == 10 else PAINT_BLUE
        if y == 8 and 2 <= abs(dx) <= 6:                        # brows
            return SAND[1]
        if distance <= 9.5 and distance > 8.5 and y < 24:       # the face's outline
            return SAND[1]
        if y == 24 and abs(dx) <= 7 and int(abs(dx)) % 2 == 0:  # teeth of the lower jaw
            return SAND[0]
        return None
    return framed_block(inner)


def spike_trap():
    centers = (5.5, 15.5, 25.5)                                # a 4x4 socket each, mirrored about the tile's middle

    def fill(x, y):
        dx = min((x - c for c in centers), key=abs)
        dy = min((y - c for c in centers), key=abs)
        if abs(dx) <= 1.5 and abs(dy) <= 1.5 and abs(dx) + abs(dy) < 3:
            if abs(dx) < 1 and abs(dy) < 1:
                return IRON[3] if dx < 0 and dy < 0 else IRON[2]   # the waiting tip
            return HOLE
        if abs(dx) <= 2.5 and abs(dy) <= 2.5 and abs(dx) + abs(dy) < 4.5:
            return SAND[1] if dx + dy < 0 else SAND[5]              # the socket's rim
        return block_face(SAND, x, y, SIZE, SIZE, 3, 80)
    return tile(fill)


def spike_trap_spikes():
    image = Image.new("RGBA", (SIZE, SIZE), art.CLEAR)
    px = image.load()
    for center, top in ((5, 6), (15, 2), (25, 8)):
        for y in range(top, SIZE):
            half = min(3, (y - top) // 6)
            for dx in range(-half, half + 2):
                x = center + dx
                px[x, y] = IRON[4] if dx == -half and half else IRON[3] if dx <= 0 else IRON[2] if dx < half + 1 else IRON[1]
        px[center, top] = px[center + 1, top] = IRON[4]
    return art.outline(image, IRON[0])


def outputs():
    images = {
        "frostburn_ore": frostburn_ore(),
        "igloo_bricks": igloo_bricks(),
        "igloo_lamp": igloo_lamp(),
        "pyramid_bricks": pyramid_bricks(),
        "pyramid_bricks_carved_1": carved((("staff", 7, 5, None), ("well", 18, 5, PAINT_BLUE),
                                           ("gate", 7, 17, PAINT_RED), ("hill", 18, 17, None))),
        "pyramid_bricks_carved_2": carved((("hook", 6, 11, PAINT_RED), ("seed", 14, 6, None), ("seed", 14, 17, PAINT_BLUE),
                                           ("staff", 22, 11, None))),
        "pyramid_bricks_carved_3": carved((("hill", 12, 5, PAINT_BLUE), ("well", 6, 17, None), ("hook", 19, 17, PAINT_RED))),
        "pyramid_tiles": pyramid_tiles(),
        "pyramid_pillar": pyramid_pillar(),
        "pyramid_pillar_top": pyramid_pillar_top(),
        "sarcophagus_top": sarcophagus_top(),
        "sarcophagus_foot_top": sarcophagus_foot_top(),
        "sarcophagus_side": sarcophagus_side(),
        "sarcophagus_front": sarcophagus_front(),
        "sarcophagus_bottom": sarcophagus_bottom(),
        "dart_trap": dart_trap(),
        "spike_trap": spike_trap(),
        "spike_trap_spikes": spike_trap_spikes(),
    }
    return [(os.path.join(art.BLOCKS, name + ".png"), image) for name, image in images.items()]


if __name__ == "__main__":
    sys.exit(art.run(outputs(), sys.argv))
