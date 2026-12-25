"""Native 32x32 tiles of the arcana works, in the spell table's materials (its slate, brass and teal crystal:
textures/blocks/spell_border.png, spell_dial.png, station_brass.png), so the three stand together as one set of furniture:
the alembic's beaten belly, deck, frieze, pipe port, glass and cap, the orb table's dial and frieze, and the gas pipe (the
item and fluid pipes' geometry from generate-pipe-sprites.py in copper with a violet sight glass). The models
(models/block/alembic.json, alembic_upper.json, orb_table.json) crop them at two texels a unit and take their posts and
trim from oak_log_side and station_brass. Small fixed ramps, hard alpha except the glass; deterministic, so a re-run is
byte-identical."""
import importlib.util
import os

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "OpenGLTest", "assets", "textures", "blocks")


def ramp(values):
    return [tuple(bytes.fromhex(value)) + (255,) for value in values.split()]


SLATE = ramp("222431 303347 41465b 515974 737a92")
BRASS = ramp("4b3222 65462e 856041 9e7852 b18d5d caa875 e2cb9b")
TEAL = ramp("28454c 345761 49777c 629591 8dbeb4 c6e5db")
COPPER = ramp("3a1c14 5a2c1c 7c3e24 a0552c c27038 dc9150 f2b779")
VIOLET = ramp("1e1430 2f1f4a 45306a 5f4790 8166b4 a991d4 d2c3ef")


def hash2(x, y, salt=0):
    h = (x * 374761393 + y * 668265263 + salt * 2147483647) & 0xFFFFFFFF
    h = (h ^ (h >> 13)) * 1274126177 & 0xFFFFFFFF
    return (h ^ (h >> 16)) & 0xFF


def tile(color=None):
    return Image.new("RGBA", (32, 32), color or (0, 0, 0, 0))


def patches(im, ramp_, base, seed, inside=lambda x, y: True, density=19):
    """The spell table's stone: `base` broken by flat wide chips one shade lighter or darker, never a lone texel."""
    for y in range(32):
        for x in range(32):
            if inside(x, y):
                im.putpixel((x, y), ramp_[base])
    for i in range(density):
        x, y = hash2(i, 1, seed) % 32, hash2(i, 2, seed) % 32
        w, h = 3 + hash2(i, 3, seed) % 5, 1 + hash2(i, 4, seed) % 3
        shade = base + (1 if hash2(i, 5, seed) % 5 < 3 else -1)
        for dy in range(h):
            # The chip's rows are broken off at different lengths
            for dx in range(dy % 2, w - (dy + i) % 2):
                at = ((x + dx) % 32, (y + dy) % 32)
                if inside(*at):
                    im.putpixel(at, ramp_[shade])


def stamp(im, x, y, rows, colors, mirror=False):
    """Draws a pixel map: a digit is an index into `colors`, a dot leaves the texel alone."""
    for dy, row in enumerate(rows):
        for dx, ch in enumerate(row[::-1] if mirror else row):
            if ch != ".":
                im.putpixel((x + dx, y + dy), colors[int(ch)])


def belly():
    """The cauldron: beaten brass shaded round its turn in stepped bands, hammer marks on the lit shoulder, a riveted
    band above and below."""
    im = tile()
    # Shade by column: the light falls on the left shoulder, the right side turns away
    turn = [1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 5, 5, 4, 4, 4, 3, 3, 3, 3, 3, 2, 2, 2, 2, 1, 1, 1, 1, 1, 1, 1]
    for y in range(32):
        for x in range(32):
            # The bands' edges step in and out by a texel every few rows, as the hammer left them
            wobble = hash2(y // 3, 0, 5) % 3 - 1
            im.putpixel((x, y), BRASS[turn[min(31, max(0, x + wobble))]])
    for i in range(22):
        x, y = hash2(i, 6, 7) % 30, hash2(i, 7, 7) % 30
        shade = turn[x]
        for at in ((x, y), (x + 1, y)):
            im.putpixel(at, BRASS[min(5, shade + 1)])
        for at in ((x, y + 1), (x + 1, y + 1)):
            im.putpixel(at, BRASS[max(1, shade - 1)])
    for top in (11, 23):
        for x in range(32):
            im.putpixel((x, top), BRASS[min(5, turn[x] + 1)])
            im.putpixel((x, top + 1), BRASS[max(1, turn[x] - 1)])
            im.putpixel((x, top + 2), BRASS[0])
        for x in range(3, 32, 5):
            im.putpixel((x, top), BRASS[min(6, turn[x] + 2)])
            im.putpixel((x, top + 1), BRASS[min(5, turn[x] + 1)])
    return im


def dial(seed, inset):
    """A slate top in a brass line with bracketed corners, as the spell table's dial has it; `inset` is the texel the
    model's crop begins at."""
    im = tile()
    patches(im, SLATE, 1, seed)
    lo, hi = inset, 31 - inset
    for i in range(lo, hi + 1):
        for x, y, shade in ((i, lo, 4), (lo, i, 3), (i, hi, 0), (hi, i, 0)):
            im.putpixel((x, y), SLATE[shade])
    for i in range(lo + 2, hi - 1):
        for x, y, shade in ((i, lo + 2, 5), (lo + 2, i, 4), (i, hi - 2, 3), (hi - 2, i, 3)):
            im.putpixel((x, y), BRASS[shade])
        for x, y in ((i, lo + 3), (lo + 3, i)):
            if lo + 2 < i < hi - 2:
                im.putpixel((x, y), SLATE[0])
    bracket = ["5543", "5432", "43..", "32.."]
    for x, y, flip, turn in ((lo + 1, lo + 1, False, False), (hi - 4, lo + 1, True, False),
                             (lo + 1, hi - 4, False, True), (hi - 4, hi - 4, True, True)):
        stamp(im, x, y, bracket[::-1] if turn else bracket, BRASS, flip)
    return im


def ring(im, inner, outer, shades, ramp_):
    """A round band about the middle; `shades` are its lit (upper left) and shaded halves."""
    for y in range(32):
        for x in range(32):
            d = ((x - 15.5) ** 2 + (y - 15.5) ** 2) ** 0.5
            if inner <= d < outer:
                im.putpixel((x, y), ramp_[shades[0] if x + y < 31 else shades[1]])


def deck():
    """The top of the cauldron: slate in brass, of which the border round the glass shows."""
    return dial(21, 2)


def frieze(motif, seed):
    """A slate band under a brass line with a motif every four units, repeating down the tile every four units; the
    models take its top three."""
    im = tile()
    patches(im, SLATE, 2, seed, density=30)
    for top in range(0, 32, 8):
        for x in range(32):
            im.putpixel((x, top), BRASS[4])
            im.putpixel((x, top + 1), SLATE[0 if x % 8 in (0, 7) else 1])
            im.putpixel((x, top + 7), SLATE[1])
        for x in range(0, 32, 8):
            stamp(im, x, top + 1, motif, TEAL + BRASS[3:6])
    return im


def drops():
    """The alembic's frieze: hanging drops."""
    return frieze(["...33...", "...32...", "..3421..", "..2211..", "........"], 31)


def orbs():
    """The orb table's frieze: a row of little orbs, a brass bead between each two."""
    return frieze(["...33...", "8.3422.7", "7.2221.6", "...11...", "........"], 37)


def port():
    """Where a pipe meets a machine: a brass flange round a dark bore with a teal valve in it. The models show its
    middle twelve texels, the pipe's own width."""
    im = tile()
    patches(im, BRASS, 3, 41)
    ring(im, 4.8, 6.3, (5, 3), BRASS)
    ring(im, 3.8, 4.8, (1, 2), BRASS)
    ring(im, 0.0, 3.8, (0, 0), SLATE)
    stamp(im, 14, 14, ["2332", "3432", "3221", "2211"], TEAL)
    for x, y in ((10, 10), (21, 10), (10, 21), (21, 21)):
        im.putpixel((x, y), BRASS[1])
    return im


def cap():
    """The glass's lid from above: slate in brass, a teal star of drops running out from the finial to its corners."""
    im = dial(47, 4)
    ring(im, 6.4, 7.4, (3, 2), BRASS)
    for i, shade in ((5, 4), (6, 4), (7, 3), (8, 2)):
        for x, y in ((15 - i, 15 - i), (16 + i, 15 - i), (15 - i, 16 + i), (16 + i, 16 + i)):
            im.putpixel((x, y), TEAL[shade])
    ring(im, 3.0, 5.2, (2, 1), TEAL)
    return im


def glass():
    """The chamber's pane: almost clear, with a pale edge at its left and top, and two short stepped glints, so the gas
    shows through. The model shows columns 6 to 25 and rows 6 to 29."""
    im = tile(TEAL[5][:3] + (16,))
    edge, glint, faint = TEAL[5][:3] + (70,), TEAL[5][:3] + (165,), TEAL[4][:3] + (105,)
    for i in range(6, 30):
        im.putpixel((7, i), edge)
        if i < 26:
            im.putpixel((i, 6), edge)
    for x, y, length in ((16, 9, 7), (17, 9, 5), (19, 9, 4), (23, 21, 5), (23, 23, 4)):
        for i in range(length):
            im.putpixel((x - i, y + i), faint if i in (0, length - 1) else glint)
    return im


def table_top():
    """The orb table's dial: the cradle's brass seat in the middle, a teal ring of ticks round it, and a small well in
    each quarter where a filled orb would wait."""
    im = dial(53, 2)
    ring(im, 9.6, 10.6, (3, 4), SLATE)
    ring(im, 7.4, 8.4, (3, 2), TEAL)
    ring(im, 5.0, 6.4, (5, 3), BRASS)
    ring(im, 0.0, 5.0, (0, 0), SLATE)
    # A long tick to the middle of every side
    for i, shade in ((8, 4), (9, 5), (10, 4), (11, 2)):
        for a in (15, 16):
            for x, y in ((a, 15 - i), (a, 16 + i), (15 - i, a), (16 + i, a)):
                im.putpixel((x, y), TEAL[shade if a == 15 else max(1, shade - 1)])
    well = [".333.", "30012", "30152", "31552", ".222."]
    for x, y in ((7, 7), (20, 7), (7, 20), (20, 20)):
        stamp(im, x, y, [row.replace("5", "3") for row in well], [SLATE[0], TEAL[1], BRASS[2], BRASS[4]])
    return im


def gas_pipe():
    """The pipes' own tile in copper, its sight glass violet like the gas."""
    spec = importlib.util.spec_from_file_location("pipes", os.path.join(HERE, "generate-pipe-sprites.py"))
    pipes = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(pipes)
    pipes.IRON, pipes.BRASS, pipes.GLASS = COPPER, COPPER, VIOLET
    return pipes.tile(True)


if __name__ == "__main__":
    for name, draw in [("alembic_bronze", belly), ("alembic_rim", deck), ("alembic_band", drops), ("arcana_port", port),
                       ("alembic_cap", cap), ("alembic_glass", glass), ("orb_table_top", table_top),
                       ("orb_table_side", orbs), ("gas_pipe", gas_pipe)]:
        draw().save(os.path.join(OUT, name + ".png"))
