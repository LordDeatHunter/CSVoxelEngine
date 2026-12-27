"""Draws the metal blades' item sprites: the large swords and their unhafted blades (42x42) in iron, steel, tin, lead, silver,
gold, bronze, rimesteel and magmasteel, the daggers and their unhafted blades (32x32) in those and copper.
Hand-placed shapes, no noise and no source sprite (listed in USER_TODO.md). The iron dagger's blade alone is the
user's own drawing, which its map reproduces exactly.

One drawing in every metal: a dark iron guard and pommel, a leather grip, the metal's own gem (a dagger's plain guard is of its
metal, but for the special ones, SPECIAL_DAGGERS), and a blade shaded as a flattened diamond, a bright ridge down the middle with a lit face over it and a shaded one
under it, crossed by slanted glints that swap from bright to dark at the ridge, as reflections do on two faces that lean
apart. A blade alone is its weapon's, moved, so making one and hafting it shows the same piece of metal. The copper and
cinder swords and the Bleeding Edge are drawings of their own and are not written, nor are the vulcanite karambit, its blade
and the daggers of bone, claw and stone.

Run from the repo root:
    python -I tools/generate-blade-sprites.py           (writes the sprites that do not exist yet)
    python -I tools/generate-blade-sprites.py tin lead  (writes those metals' again, over what is there)
    python -I tools/generate-blade-sprites.py --check   (exit 1 if any file differs)
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

# Seven shades a metal, darkest first: two for the outline, five for the faces
METALS = {
    "iron": "2b2e33 45494f 63686d 83888b a3a8a8 c4c8c5 e6e8e2",
    "steel": "282e38 3f4a5a 5b6a7e 7e8ea3 a3b2c4 c8d3de eef2f2",
    "tin": "2e333b 465061 65738a 8a9ab0 aebccc cfd9e2 eef3f6",
    "lead": "262a36 3a4052 545b70 70788e 8d95aa a9b1c2 c6ccd8",
    "silver": "4a4f5e 737a8a 9aa2b0 bcc3cd d8dde5 eceff4 ffffff",
    "gold": "5e3a0c 8f5f12 bd861c dcaa28 f0c840 fae27a fff6b8",
    "bronze": "311309 55300f 7f541e a57029 c98d3d e3b061 f5d48c",
    "copper": "3f0d08 731c08 9f3a10 c65c1c e8803a f7a65c ffd49a",
    "rimesteel": "1d3140 345a6e 588da3 94c6d3 b5dce5 d5f2f6 ffffff",
    "magmasteel": "241318 4e1c1e 802e1c b0431f d9661f f79a3c ffe0a0",
}

# The stone set in each sword's guard; a metal without one has no sword here
GEMS = {
    "iron": "253a5e 3c5e8b 4f8fba 73bed3",
    "steel": "282e38 444e5c 687484 929eae",
    "tin": "253a5e 3c5e8b 818e9e a4b0bf",
    "lead": "2c303c 646c7e 646c7e 848c9e",
    "silver": "5a606c bac0ca bac0ca dce0e8",
    "gold": "6e460a dcaa28 dcaa28 f6d250",
    "bronze": "253a5e 3c5e8b 9a6826 bb8536",
    "rimesteel": "1d3140 345a6e 588da3 86e4fa",
    "magmasteel": "181014 2e1a1c 4e221e 802e1c",
}

# The metals whose sword is drawn elsewhere, so only their dagger and its blade are written
DAGGER_ONLY = ("copper",)

# The metals whose dagger is the special one
SPECIAL_DAGGERS = ("rimesteel",)

# 0-5 the guard's and pommel's dark iron, a-e the leather grip
HILT = art.keyed("012345abcde", "20232a 333841 4a515b 666e77 858d93 a9afb0 2b1a1b 46291f 68402b 8c5c3a ae7f52")

# '#' the blade, g-j the gem, the rest the hilt's
SWORD = (
    "....................................######",
    "...................................#######",
    "..................................########",
    ".................................#########",
    "................................##########",
    "...............................###########",
    "..............................###########.",
    ".............................###########..",
    "............................###########...",
    "...........................###########....",
    "..........................###########.....",
    ".........................###########......",
    "........................###########.......",
    ".......................###########........",
    "......................###########.........",
    ".....................###########..........",
    "....................###########...........",
    "...................###########............",
    "..................###########.............",
    ".................###########..............",
    "................###########...............",
    "...............###########................",
    "..............###########.................",
    "......000.....##########..................",
    ".....05540...##########...................",
    ".....045440..#########....................",
    "....04444342#########.....................",
    "....04320233########......................",
    "....0320.02hgg####........................",
    "....0220.0hjig##..........................",
    ".....00.03gijh42..........................",
    "........03ggh2340.........................",
    ".......ab433002340........................",
    "......accc00..04430.......................",
    ".....abdba..0024330.......................",
    "....accca..02233320.......................",
    "..0abdba...0233200........................",
    ".044aca.....0000..........................",
    "02433a....................................",
    "023330....................................",
    ".0220.....................................",
    "..00......................................",
)

BLADE = (
    "..........................................",
    "..........................................",
    "..........................................",
    "..........................................",
    "..........................................",
    "..........................................",
    ".............................######.......",
    "............................#######.......",
    "...........................########.......",
    "..........................#########.......",
    ".........................##########.......",
    "........................###########.......",
    ".......................###########........",
    "......................###########.........",
    ".....................###########..........",
    "....................###########...........",
    "...................###########............",
    "..................###########.............",
    ".................###########..............",
    "................###########...............",
    "...............###########................",
    "..............###########.................",
    ".............###########..................",
    "............###########...................",
    "...........###########....................",
    "..........###########.....................",
    ".........###########......................",
    "........###########.......................",
    ".......###########........................",
    ".......##########.........................",
    "......##########..........................",
    "......#########...........................",
    ".....#########............................",
    ".....########.............................",
    "......#####...............................",
    ".......##.................................",
    "..........................................",
    "..........................................",
    "..........................................",
    "..........................................",
    "..........................................",
    "..........................................",
)

# A-G the metal's own shades, for the guard
DAGGER = (
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    ".......................####.....",
    "......................#####.....",
    ".....................######.....",
    "....................#######.....",
    "...................#######......",
    "..................#######.......",
    ".................#######........",
    "................#######.........",
    ".........AAAA..#######..........",
    ".........ABBBAAB#####...........",
    "..........ABEDABB###............",
    "...........ADDEABB#.............",
    "...........aaBDEAA..............",
    "...........abaBDDA..............",
    "..........accbaDEBA.............",
    ".........acdcaaABBA.............",
    ".......aacdca...ABA.............",
    ".......abcca.....AA.............",
    ".......abba.....................",
    "........aaa.....................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
)

# The dagger's blade with the tang the grip hides, its shades placed by hand
DAGGER_BLADE = (
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "...................####.........",
    "..................#####.........",
    ".................######.........",
    "................#######.........",
    "...............#######..........",
    "..............#######...........",
    ".............#######............",
    "............#######.............",
    "...........#######..............",
    "...........######...............",
    "...........BECCA................",
    "..........BEBBA.................",
    ".........BCB....................",
    ".........BB.....................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
)

# The special metals' dagger: a broader blade, a small oval guard of dark iron with the metal's gem, a short grip. Every shade
# is placed by hand, A-G the metal's
SPECIAL_DAGGER = (
    "................................",
    "................................",
    "................................",
    "........................BBBBA...",
    ".......................BEEFGA...",
    "......................BEDEGBA...",
    ".....................BEDEGBBA...",
    "....................BFDDGBBCA...",
    "...................BFDDGCBCA....",
    "..................BGEDGDCCA.....",
    ".................BGFEGDDDA......",
    "................BGFFGDDDA.......",
    "...............BFFFGCDEA........",
    "..............BFEFGCDEA.........",
    "..........10.BFEEGBCEA..........",
    ".........14310EEGBBDA...........",
    ".........033430GBBCA............",
    "..........14gg30BCA.............",
    "..........0gijg30A..............",
    "..........bghig20...............",
    ".........bddgg2330..............",
    "........bcdca00320..............",
    ".......bdcba...00...............",
    ".....110dca.....................",
    "....14430a......................",
    "....14320.......................",
    "....13220.......................",
    ".....000........................",
    "................................",
    "................................",
    "................................",
    "................................",
)

# Its blade, with the tang the grip hides
SPECIAL_DAGGER_BLADE = (
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    ".....................BBBBA......",
    "....................BEEFGA......",
    "...................BEDEGBA......",
    "..................BEDEGBBA......",
    ".................BFDDGBBCA......",
    "................BFDDGCBCA.......",
    "...............BGEDGDCCA........",
    "..............BGFEGDDDA.........",
    ".............BGFFGDDDA..........",
    "............BFFFGCDEA...........",
    "...........BFEFGCDEA............",
    "..........BFEEGBCEA.............",
    ".........BFEEGBBDA..............",
    ".........AEEGBBCA...............",
    ".........BAGCBCA................",
    "........BECACCA.................",
    ".......BECA.AA..................",
    "......BECA......................",
    "......BCA.......................",
    "......AA........................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
)

# Where a map's blade lies: a texel is x - y + the first along it and x + y - the second across it. A blade alone keeps its
# weapon's own count, so both are shaded alike
SWORD_AXIS = (41, 41)
BLADE_AXIS = (54, 40)
DAGGER_AXIS = (31, 31)
DAGGER_BLADE_AXIS = (39, 31)

# Where the glints cross a blade, as (middle, reach) along it: bright and dark on the lit face, bright and dark on the shaded
# one; then how far out its ground edges start
SWORD_GLINTS = (((42, 4), (70, 4)), ((54, 5),), ((56, 5),), ((43, 4), (71, 4)), 3)
DAGGER_GLINTS = (((38, 3), (54, 3)), ((46, 3),), ((46, 3),), ((38, 3), (54, 3)), 2)


def crossed(at, glints):
    return any(abs(at - middle) <= reach for middle, reach in glints)


def face_shade(along, across, glints):
    """The shade of a blade texel off its outline: along runs from the pommel to the point, across from the ridge (0)
    out to either edge, negative on the lit side."""
    if across == 0:
        return 6
    lit_bright, lit_dark, shaded_bright, shaded_dark, edge = glints
    at = along + 1.5 * across
    if across < 0:
        shade, bright, dark = 5 if across <= -edge else 4, lit_bright, lit_dark
    else:
        shade, bright, dark = 3 if across >= edge else 2, shaded_bright, shaded_dark
    return shade + (1 if crossed(at, bright) else -1 if crossed(at, dark) else 0)


def draw(rows, metal, axis, glints):
    """Paints a map in one metal, its blade shaded along its axis."""
    size = len(rows)
    shades = art.ramp(METALS[metal])
    swatches = dict(HILT)
    swatches.update(zip("ABCDEFG", shades))
    if metal in GEMS:
        swatches.update(art.keyed("ghij", GEMS[metal]))

    def filled(x, y):
        return 0 <= x < size and 0 <= y < size and rows[y][x] != "."

    image = art.paint([row.replace("#", ".") for row in rows], swatches, size)
    px = image.load()
    for y, row in enumerate(rows):
        for x, key in enumerate(row):
            if key != "#":
                continue
            if not (filled(x + 1, y) and filled(x, y + 1)):
                shade = 0
            elif not (filled(x - 1, y) and filled(x, y - 1)):
                shade = 1
            else:
                shade = max(1, min(6, face_shade(x - y + axis[0], x + y - axis[1], glints)))
            px[x, y] = shades[shade]
    return image


def outputs(metals):
    result = []

    def add(name, image):
        result.append((os.path.join(art.ITEMS, name + ".png"), image))

    for metal in metals:
        special = metal in SPECIAL_DAGGERS
        add(metal + "_dagger_head", draw(SPECIAL_DAGGER_BLADE if special else DAGGER_BLADE, metal, DAGGER_BLADE_AXIS, DAGGER_GLINTS))
        add(metal + "_dagger", draw(SPECIAL_DAGGER if special else DAGGER, metal, DAGGER_AXIS, DAGGER_GLINTS))
        if metal in DAGGER_ONLY:
            continue
        add(metal + "_sword_head", draw(BLADE, metal, BLADE_AXIS, SWORD_GLINTS))
        if metal in GEMS:
            add(metal + "_sword", draw(SWORD, metal, SWORD_AXIS, SWORD_GLINTS))
    return result


if __name__ == "__main__":
    named = [arg for arg in sys.argv[1:] if not arg.startswith("-")]
    unknown = [metal for metal in named if metal not in METALS]
    if unknown:
        sys.exit("unknown metal: " + ", ".join(unknown))
    sprites = outputs(named or METALS)
    # Unless its metal is named, a sprite that is there may be a hand-made one by now and is left alone
    if not named and "--check" not in sys.argv:
        sprites = [(path, image) for path, image in sprites if not os.path.exists(path)]
    sys.exit(art.run(sprites, sys.argv[1:]))
