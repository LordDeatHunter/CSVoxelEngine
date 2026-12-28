"""Deterministic generator of the Field Guide's art, the early book the Codex Arcana grows out of: its sprite, the open book
in the hand and the menu's spread. Every shape is the Codex Arcana's own (tools/generate-codex-arcana-art.py, loaded from
that file; its sprite's pixels are the map BOOK_SPRITE below), so the upgrade reads as the same book in better covers:
here they are bark, tied with two vine cords, with a leaf where the codex has its emblem. Placeholder art (USER_TODO.md).

Writes, under OpenGLTest/assets:
  textures/items/field_guide.png                       the closed book (32x32)
  models/item/field_guide.bbmodel + field_guide.png    the open book in the hand (Item.HeldModel)
  textures/arcana/book/guide.png                       the menu's open book (240x156 in a 256x256 sheet)

The pages keep the codex's paper, since both books turn the same loose page. No randomness, no image library. Run from the
repo root:
    python -I tools/generate-field-guide-art.py           (writes the files)
    python -I tools/generate-field-guide-art.py --check   (exit 1 if any file differs)
"""
import importlib.util
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("codex_art", os.path.join(HERE, "generate-codex-arcana-art.py"))
codex = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(codex)

# ---- palette ------------------------------------------------------------------------------------------------

# Bark: the outline, then dark to light. Yellower and grayer than the codex's red leather
BARK = [(0x33, 0x2B, 0x1C), (0x57, 0x4A, 0x2E), (0x76, 0x66, 0x40), (0x93, 0x81, 0x54)]
# The leaf: its own dark outline, shade, body, light and the pale vein
LEAF = {"o": (0x2C, 0x47, 0x20), "d": (0x3F, 0x6B, 0x2B), "g": (0x5E, 0x92, 0x38), "l": (0x86, 0xB5, 0x4A),
        "v": (0xCB, 0xDB, 0x86)}
# The vine cords: shade and light
CORD = [(0x8C, 0x95, 0x4C), (0xB4, 0xBA, 0x6E)]

codex.LEATHER = BARK
codex.INK, codex.INK_FADED = BARK[0], BARK[1]

# ---- the sprite ---------------------------------------------------------------------------------------------

# The codex sprite's pixels without its emblem: 0-3 the cover's ramp, 7 and 9 the page block's two tones
BOOK_SPRITE = [
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "................................",
    "..............00000.............",
    ".............012111000000.......",
    "............012221332322200000..",
    "...........01232233333333333210.",
    "..........011333333333333322100.",
    ".........0113333333333333121070.",
    "........01133333333323311110790.",
    ".......012333333333322211107970.",
    "......0122333333333222211079790.",
    ".....01232233333333321110797910.",
    "....01233333333333222110797910..",
    "...01133333333333222110797910...",
    "..01111332233322222220797910....",
    ".01111112222322222210797910.....",
    "01221111222222221110797920......",
    "0211011221122221110797920.......",
    "022770000111221110797920........",
    "01299799700000000797920.........",
    ".017997997979999797910..........",
    "..0119979979977797910...........",
    "...00111199779999910............",
    ".....00001112222110.............",
    ".........000000000..............",
    "................................",
    "................................",
]
# The leaf, in the letters of LEAF, and where its top left lands on the sprite
LEAF_SPRITE = [
    ".....ooooo.",
    "...oolllvo.",
    "..olllvvgo.",
    ".ollgvggdo.",
    ".olgvggdo..",
    "ollvggddo..",
    "ogvggddo...",
    "ovgddoo....",
    "vooo.......",
]
LEAF_AT = (10, 11)
# Where each cord starts on the cover's far edge; both run along its short side, 3 down in 16 across
CORD_STARTS = ((10, 11), (3, 18))
assert len(BOOK_SPRITE) == 32 and all(len(row) == 32 for row in BOOK_SPRITE)
assert len({len(row) for row in LEAF_SPRITE}) == 1


def cord_at(x, y):
    """The cord's tone at a pixel of the cover, or None."""
    for left, top in CORD_STARTS:
        step = x - left
        if 0 <= step <= 16 and y == top + (3 * step + 8) // 16:
            return CORD[step // 2 % 2]
    return None


def sprite(x, y):
    c = BOOK_SPRITE[y][x]
    if c == ".":
        return (0, 0, 0, 0)
    lx, ly = x - LEAF_AT[0], y - LEAF_AT[1]
    if 0 <= ly < len(LEAF_SPRITE) and 0 <= lx < len(LEAF_SPRITE[0]) and LEAF_SPRITE[ly][lx] != ".":
        return LEAF[LEAF_SPRITE[ly][lx]] + (255,)
    if c in "79":
        return (codex.PAGE_LIGHT if c == "7" else codex.PAGE_DARK) + (255,)
    return (cord_at(x, y) or BARK[int(c)]) + (255,)


# ---- the open book ------------------------------------------------------------------------------------------

# The leaf on the front cover, in the covers' pixels
codex.EMBLEM = [
    "......oooo",
    "....oollvo",
    "...olllvgo",
    "..ollgvggo",
    ".ollgvggdo",
    ".olgvggddo",
    ".ogvggddo.",
    ".ovgddoo..",
    ".vooo.....",
    "v.........",
]
codex.EMBLEM_COLORS = LEAF
# The rows of the covers and the spine the two cords run over
CORD_ROWS = (4, 21)


def tied(paint):
    """A cover or the spine with the cords round its outside."""
    def tie(face, x, y, w, h, ax, ay):
        if face != "south":
            along, across = (y, x) if h >= w else (x, y)
            if along // codex.PIXEL in CORD_ROWS:
                return CORD[(across // codex.PIXEL) % 2]
        return paint(face, x, y, w, h, ax, ay)
    return tie


BOOK = dict(codex.BOOK)
BOOK["name"] = "field_guide"
BOOK["uuid"] = 0xB1
BOOK["cubes"] = [
    ("cover_left", (-42, -26, -2), (-2, 26, 0), tied(codex.cover(codex.LEATHER_FRONT, True))),
    ("cover_right", (2, -26, -2), (42, 26, 0), tied(codex.cover(codex.LEATHER_BACK, False))),
    ("spine", (-2, -26, -3), (2, 26, -1), tied(codex.spine)),
    ("pages_left", (-38, -24, 0), (-2, 24, 4), codex.page_block(codex.left_page)),
    ("pages_right", (2, -24, 0), (38, 24, 4), codex.page_block(codex.right_page)),
]


def menu(x, y):
    """The codex's open book in bark, the cords showing where they pass over the rim."""
    color = codex.menu_sheet(x, y)
    inside = 6 <= x <= 233 and 5 <= y <= 150
    if color[3] and not inside and (22 <= y <= 25 or 130 <= y <= 133):
        return CORD[(x + y) // 2 % 2] + (255,)
    return color


def outputs():
    text = codex.hell.inline_number_arrays(json.dumps(codex.project(BOOK), indent=4)) + "\n"
    assets = codex.ASSETS
    return [
        (os.path.join(assets, "textures", "items", "field_guide.png"), codex.hell.png_bytes(32, sprite), False),
        (os.path.join(assets, "models", "item", "field_guide.bbmodel"), text.encode("utf-8"), True),
        (os.path.join(assets, "models", "item", "field_guide.png"), codex.hell.skin(codex.cubes_rig(BOOK)), False),
        (os.path.join(assets, "textures", "arcana", "book", "guide.png"), codex.hell.png_bytes(256, menu), False),
    ]


if __name__ == "__main__":
    codex.hell.main(outputs)
