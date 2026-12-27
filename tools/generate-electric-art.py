"""Deterministic generator of the art of the electric networks (docs/agents/electricity.md): the machines' block tiles and
their glow masks, the strands hanging wires are drawn with, the insulated wires' sprites and the shock's status icon.

Every metal keeps the ramp its plate has (METALS in generate-metal-plate-sprites.py), so a strand, a hank and a plate of
one metal read alike. Tiles are drawn to be cropped anywhere: a calm face, broad diagonal bands and no frame.

Run from the repo root:
    python -I tools/generate-electric-art.py           (writes the art)
    python -I tools/generate-electric-art.py --check   (exit 1 if any file differs)
"""
import importlib.util
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import progression_art_common as art  # noqa: E402

spec = importlib.util.spec_from_file_location("wires", os.path.join(HERE, "generate-wire-sprites.py"))
wires = importlib.util.module_from_spec(spec)
spec.loader.exec_module(wires)

SIZE = 32
GLOW = os.path.join(art.TEXTURES, "blocks_emissive")
STRANDS = os.path.join(art.TEXTURES, "wires")

NICKEL = art.ramp("3d3a38 57534e 726d64 8d877a a59f8f c0baa6 ded9c4")
CERAMIC = art.ramp("5b4a42 85705f ab9681 cbb9a0 e2d5bd f3ead8")
MAGNET = art.ramp("17181f 23252f 313541 424855 586070 78828f")
RUBBER = art.ramp("141317 1e1d22 2a292f 38373e 4a4951 63626a")
LEAD = art.ramp("2c303c 393e4c 464c5c 555c6d 646c7e 848c9e a8b0c0")
POLE = art.ramp("231811 33241a 443124 56402f 6a503b 7f634a")
LITHIUM = art.ramp("26323a 36464f 4a5d66 61767e 7d9297 a2b4b5 cad6d2")
ACID = art.ramp("5a3a12 8a5c1a b98426 deb044 f4d982")
TEAL = art.ramp("124a4c 1c6f6e 2f9a92 5cc4b4 a8ead6")
CONDUCTORS = ("copper", "silver", "sterling", "gold", "electrum")


def tile(paint):
    image = Image.new("RGBA", (SIZE, SIZE), art.CLEAR)
    px = image.load()
    for y in range(SIZE):
        for x in range(SIZE):
            color = paint(x, y)
            if color is not None:
                px[x, y] = color
    return image


def bands(ramp, base=3):
    """A metal sheet: two broad bands of light running down to the left, a thin accent beside each that fades out."""
    def paint(x, y):
        d = (x + y) % 32
        if d in (3, 4, 5, 6, 7, 8, 9):
            return ramp[base + 1]
        if d == 11 and (x // 3) % 4 != 1:
            return ramp[base + 1]
        if d in (22, 23, 24):
            return ramp[base + 1] if (y // 6) % 3 else ramp[base]
        if d in (14, 15, 16, 17, 18):
            return ramp[base - 1] if d == 16 and (y // 4) % 3 == 0 else ramp[base]
        return ramp[base]
    return tile(paint)


def fins(ramp):
    """Cooling ribs, eight texels apart: a lit crest, its face, and the dark gap to the next."""
    shape = (5, 4, 4, 3, 3, 2, 0, 1)

    def paint(x, y):
        shade = shape[y % 8]
        if y % 8 == 0 and (x + (y // 8) * 11) % 16 > 9:
            shade = 4
        if y % 8 == 3 and (x + (y // 8) * 5) % 16 < 5:
            shade = 4
        return ramp[shade]
    return tile(paint)


def rings(ramp):
    """Glazed ceramic: discs of a turned insulator, a glint wandering along the upper edge of each."""
    shape = (4, 4, 3, 1)

    def paint(x, y):
        shade = shape[y % 4]
        at = (x + (y // 4) * 7) % 16
        if y % 4 == 0 and at in (3, 4, 5):
            shade = 5
        if y % 4 == 2 and at > 9:
            shade = 2
        return ramp[shade]
    return tile(paint)


def magnet():
    """Forged magnetite: dark facets with cool edges, coarse grain."""
    def paint(x, y):
        cell = ((x + y // 2) // 9, (y + x // 5) // 8)
        shade = (2, 3, 2, 1, 3, 2, 2)[(cell[0] * 3 + cell[1] * 5) % 7]
        edge = (x + y // 2) % 9 == 0
        top = (y + x // 5) % 8 == 0
        if top:
            shade = min(5, shade + 1) if (x // 3) % 3 else shade
        elif edge:
            shade = max(0, shade - 1)
        return MAGNET[shade]
    return tile(paint)


def case(ramp, seam):
    """A molded battery case: upright ribs with rounded shoulders between flat grooves."""
    shape = (1, 3, 4, 3, 3, 2, 2, 0)

    def paint(x, y):
        shade = shape[x % 8]
        if x % 8 == 2 and (y + (x // 8) * 9) % 32 < 7:
            shade = 5
        if y % 16 == seam:
            shade = max(0, shade - 1)
        return ramp[shade]
    return tile(paint)


def gauge(ramp):
    """Five sight glasses, 6x20 texels each and empty to full from the left: the battery's five charge stages."""
    image = Image.new("RGBA", (SIZE, SIZE), NICKEL[1])
    px = image.load()
    for level in range(5):
        left = 1 + level * 6
        for y in range(20):
            for x in range(6):
                rim = x in (0, 5) or y in (0, 19)
                if rim:
                    color = NICKEL[5] if y == 0 or x == 0 else NICKEL[2]
                else:
                    filled = 18 - y < level * 4.5 and level > 0
                    surface = filled and 18 - (y - 1) >= level * 4.5
                    color = ramp[4 if surface else (3 if x == 1 else 2 if x < 4 else 1)] if filled else RUBBER[2 if x == 1 else 1]
                px[left + x, y + 1] = color
    return image


def element(hot):
    """The heating element: a flat coil winding to and fro, its loops held by ceramic bars. hot is how it glows at work."""
    cold = [NICKEL[0], NICKEL[1], NICKEL[2], NICKEL[4]]
    glowing = art.ramp("5a1a10 b8381a f0752a ffc266")
    wire = glowing if hot else cold
    ground = art.ramp("2a1512 3a1c16")[1] if hot else MAGNET[1]

    def paint(x, y):
        if x % 16 in (0, 1):
            return (CERAMIC[1], CERAMIC[2])[x % 16] if not hot else art.ramp("7a4634 9b5f44")[x % 16]
        along = (0, 0, 1, 1, 2, 2, 1, 1)[(x + 2 * (y // 6)) % 8]
        row = (y + along) % 6
        if row in (1, 2, 3):
            return wire[(3, 2, 1)[row - 1]] if row != 1 or (x // 2) % 5 else wire[2]
        return ground if row != 4 else wire[0]
    return tile(paint)


def coils():
    """The coil block: rows of wound nickel wire in a riveted frame."""
    shape = (1, 4, 5, 3, 2, 0)

    def paint(x, y):
        edge = min(x, y, 31 - x, 31 - y)
        if edge < 3:
            lit = x < 3 and x <= 31 - y or y < 3 and y <= 31 - x
            return NICKEL[(5 if lit else 2, 4 if lit else 3, 1)[edge]]
        if x in (15, 16):
            return CERAMIC[3 if x == 15 else 2]
        slant = (x // 2) % 3
        shade = shape[(y - 3 + slant) % 6]
        if shade == 5 and (x + y * 3) % 13 > 6:
            shade = 4
        return NICKEL[shade]
    image = tile(paint)
    px = image.load()
    for cx, cy in ((1, 1), (29, 1), (1, 29), (29, 29)):
        px[cx, cy], px[cx + 1, cy], px[cx, cy + 1], px[cx + 1, cy + 1] = NICKEL[6], NICKEL[4], NICKEL[4], NICKEL[1]
    return image


# The lamp's glass from its rim to the light round the filament, and the filament
GLASS = {
    "off": "4a545a 66747a 7d8a8e 8f9c9e 5e4a34",
    "dim": "4e3a26 77552f 9c723e c08a48 f0a94c",
    "half": "7d6034 b08442 d0a052 eec070 ffe09a",
    "bright": "a88848 dcb866 f2d48c fbe8b4 fffae6",
}
FILAMENT = ("..ff..", ".f..f.", ".f..f.", "f.ff.f", "f.ff.f")


def glass_shade(x, y):
    """How bright the bulb is at a texel of the 12x13 crop its model shows (from texel 10, 12), 0 rim to 4 filament."""
    if 13 <= x < 19 and 0 <= y - 17 < 5 and FILAMENT[y - 17][x - 13] == "f":
        return 4
    away = ((x - 15.5) / 6.0) ** 2 + ((y - 18.5) / 7.0) ** 2
    return 3 if away < 0.28 else 2 if away < 0.72 else 1 if x not in (10, 21) else 0


def glass(level):
    """The bulb, seen from any side: light falling off in steps from the filament to the rim."""
    ramp = art.ramp(GLASS[level])

    def paint(x, y):
        # A cold bulb shows the sky on its shoulder
        if level == "off" and x == 12 and 14 <= y < 19:
            return art.rgba("b4c0c0")
        return ramp[glass_shade(x, y)]
    return tile(paint)


def glass_glow():
    def paint(x, y):
        value = (50, 100, 150, 200, 255)[glass_shade(x, y)]
        return value, value, value, 255
    return tile(paint)


def pole():
    return art.recolor(art.load(art.BLOCKS, "mill_beam"), POLE)


def strand(ramp):
    """What a hanging wire wears: a twist of strands that repeats along its length, 16 texels to the block's half."""
    def paint(x, y):
        twist = (x + y) % 8
        return ramp[(3, 4, 4, 5, 4, 3, 2, 2)[twist]]
    return tile(paint)


def cable():
    """Rubber round a wire: smooth and dark, with one worn line of light."""
    def paint(x, y):
        v = y % 16
        return RUBBER[4 if v in (3, 4) and (x + y) % 16 < 11 else 3 if v < 7 else 2 if v < 12 else 1]
    return tile(paint)


def insulated(metal):
    """The hank of generate-wire-sprites.py in rubber, bare metal at its loose end."""
    colors = wires.plates.swatches(wires.plates.METALS[metal])
    coat = dict(zip("abcdefg", [RUBBER[0], RUBBER[0], RUBBER[1], RUBBER[1], RUBBER[3], RUBBER[4], RUBBER[5]]))
    rows = wires.hank()
    image = art.paint(rows, {**colors, **coat})
    px = image.load()
    # The last texels of the loose end are stripped: a collar of the metal's shade, then the metal
    for y in range(24, SIZE):
        for x in range(26, SIZE):
            if rows[y][x] != ".":
                px[x, y] = colors[rows[y][x]]
    return image


BOLT = (
    "................................",
    "................................",
    "..................aaaa..........",
    ".................afeda..........",
    "................afeeda..........",
    "................afedca..........",
    "...............afeedca..........",
    "....a.........afeedca...........",
    "...aea........afedca......a.....",
    "...adea......afeedca.....aea....",
    "....adea....afeedca.....aeda....",
    ".....ada....afedcaaaa..aeda.....",
    "......a....afeeddddea..ada......",
    "..........afeeeeeedca...a.......",
    "..........aeeeeeedca............",
    "..........accccedca.............",
    "...........aaaaedca.............",
    "......a.......aedca.............",
    ".....ada......aedca......a......",
    "....adea.....aeedca.....aea.....",
    "...adea......aedca......adea....",
    "...aea.......aedca.......adea...",
    "....a.......aedca.........aea...",
    "............aedca..........a....",
    "............adca................",
    "...........aedca................",
    "...........adca.................",
    "...........aca..................",
    "...........aa...................",
    "................................",
    "................................",
    "................................",
)


def outputs():
    blocks = {
        "nickel_sheet": bands(NICKEL), "nickel_fins": fins(NICKEL), "nickel_coils": coils(),
        "insulator": rings(CERAMIC), "machine_magnet": magnet(), "lead_sheet": bands(LEAD),
        "utility_pole": pole(), "battery_case": case(RUBBER, 9), "lithium_case": case(LITHIUM, 9),
        "battery_gauge": gauge(ACID), "lithium_gauge": gauge(TEAL),
        "heating_element": element(hot=False), "heating_element_hot": element(hot=True),
    }
    made = [(os.path.join(art.BLOCKS, name + ".png"), image) for name, image in blocks.items()]
    for level in GLASS:
        made.append((os.path.join(art.BLOCKS, "electric_bulb_%s.png" % level), glass(level)))
        if level != "off":
            made.append((os.path.join(GLOW, "electric_bulb_%s.png" % level), glass_glow()))
    for metal in CONDUCTORS:
        made.append((os.path.join(STRANDS, metal + ".png"), strand(art.ramp(wires.plates.METALS[metal]))))
        made.append((os.path.join(art.ITEMS, "insulated_%s_wire.png" % metal), insulated(metal)))
    made.append((os.path.join(STRANDS, "rubber.png"), cable()))
    made.append((os.path.join(art.TEXTURES, "ui", "effect_electrocuted.png"), art.paint(BOLT, art.keyed("abcdef",
        "5a3208 9a5f0e d99a1c f6c93c fdea8c fffbe0"))))
    return made


if __name__ == "__main__":
    os.makedirs(STRANDS, exist_ok=True)
    sys.exit(art.run(outputs(), sys.argv))
