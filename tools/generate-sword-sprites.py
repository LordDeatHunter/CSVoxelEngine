"""Draws the large swords' item sprites and their unhafted blades (42x42): iron, steel, tin, lead, silver, gold, bronze and
magmasteel, plus the hot steel blade. Hand-placed shapes, no noise and no source sprite (listed in USER_TODO.md).

One drawing in every metal: a dark iron guard and pommel, a leather grip, the metal's own gem, and a blade shaded as a
flattened diamond, a bright ridge down the middle with a lit face over it and a shaded one under it, crossed by slanted
glints that swap from bright to dark at the ridge, as reflections do on two faces that lean apart. The blade alone is the
sword's, moved, so forging one and hafting it shows the same piece of metal. The copper and cinder swords and the Bleeding
Edge are drawings of their own and are not written.

Run from the repo root:
    python -I tools/generate-sword-sprites.py           (writes the sprites)
    python -I tools/generate-sword-sprites.py --check   (exit 1 if any file differs)
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

SIZE = 42

# Seven shades a metal, darkest first: two for the outline, five for the faces
METALS = {
    "iron": "2b2e33 45494f 63686d 83888b a3a8a8 c4c8c5 e6e8e2",
    "steel": "282e38 3f4a5a 5b6a7e 7e8ea3 a3b2c4 c8d3de eef2f2",
    "hot_steel": "4a0c08 78140a be320f eb6e1e faaf3c fdd069 ffeb96",
    "tin": "2e333b 465061 65738a 8a9ab0 aebccc cfd9e2 eef3f6",
    "lead": "262a36 3a4052 545b70 70788e 8d95aa a9b1c2 c6ccd8",
    "silver": "4a4f5e 737a8a 9aa2b0 bcc3cd d8dde5 eceff4 ffffff",
    "gold": "5e3a0c 8f5f12 bd861c dcaa28 f0c840 fae27a fff6b8",
    "bronze": "311309 55300f 7f541e a57029 c98d3d e3b061 f5d48c",
    "magmasteel": "241318 4e1c1e 802e1c b0431f d9661f f79a3c ffe0a0",
}

# The stone set in each sword's guard; a metal without one has no sword here, only a blade
GEMS = {
    "iron": "253a5e 3c5e8b 4f8fba 73bed3",
    "steel": "282e38 444e5c 687484 929eae",
    "tin": "253a5e 3c5e8b 818e9e a4b0bf",
    "lead": "2c303c 646c7e 646c7e 848c9e",
    "silver": "5a606c bac0ca bac0ca dce0e8",
    "gold": "6e460a dcaa28 dcaa28 f6d250",
    "bronze": "253a5e 3c5e8b 9a6826 bb8536",
    "magmasteel": "181014 2e1a1c 4e221e 802e1c",
}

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

# The blade sprite's blade lies this far left of and below the sword's
BLADE_LEFT, BLADE_DOWN = 7, 6


def glint(at, middle, reach):
    return abs(at - middle) <= reach


def face_shade(along, across):
    """The shade of a blade texel off its outline: along runs from the pommel to the point, across from the ridge (0)
    out to either edge, negative on the lit side."""
    if across == 0:
        return 6
    at = along + 1.5 * across
    if across < 0:
        shade = 5 if across <= -3 else 4
        return shade + (1 if glint(at, 42, 4) or glint(at, 70, 4) else -1 if glint(at, 54, 5) else 0)
    shade = 3 if across >= 3 else 2
    return shade + (1 if glint(at, 56, 5) else -1 if glint(at, 43, 4) or glint(at, 71, 4) else 0)


def draw(rows, metal, left=0, down=0):
    """Paints a map in one metal; its blade is shaded as the sword's texel left and down of where it lies."""
    shades = art.ramp(METALS[metal])
    swatches = dict(HILT)
    if metal in GEMS:
        swatches.update(art.keyed("ghij", GEMS[metal]))

    def filled(x, y):
        return 0 <= x < SIZE and 0 <= y < SIZE and rows[y][x] != "."

    image = art.paint([row.replace("#", ".") for row in rows], swatches, SIZE)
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
                sx, sy = x + left, y - down
                shade = face_shade(sx + SIZE - 1 - sy, sx + sy - (SIZE - 1))
            px[x, y] = shades[shade]
    return image


def outputs():
    result = []
    for metal in METALS:
        result.append((os.path.join(art.ITEMS, metal + "_sword_head.png"), draw(BLADE, metal, BLADE_LEFT, BLADE_DOWN)))
        if metal in GEMS:
            result.append((os.path.join(art.ITEMS, metal + "_sword.png"), draw(SWORD, metal)))
    return result


if __name__ == "__main__":
    sys.exit(art.run(outputs(), sys.argv[1:]))
