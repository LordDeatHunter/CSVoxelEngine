"""Deterministic generator of the volcanic key item sprite (placeholder art, listed in USER_TODO.md).

Writes OpenGLTest/assets/textures/items/volcanic_key.png: a heavy obsidian key with a glowing magma bow, drawn at half
resolution (one character per 2x2 texels of the 32x32 image) from a six-color palette (' ' transparent, '#' the
outline). The PNG encoder and the write/--check routine are the hell mobs' generator's
(tools/generate-hell-mob-models.py). Run from the repo root:
    python -I tools/generate-volcanic-key-sprite.py           (writes the file)
    python -I tools/generate-volcanic-key-sprite.py --check   (exit 1 if the file differs)
"""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

SIZE = 32

KEY = [
    "                ",
    "          ####  ",
    "         #mMMm# ",
    "        #mM##Mm#",
    "        #M#  #M#",
    "        #mM##Mm#",
    "        ##mMMm# ",
    "       #o###### ",
    "      #oO#      ",
    "     #oO#       ",
    "    #oO#        ",
    "   #oO#         ",
    "  #oOo##         ",
    " #o#oO#         ",
    " ##o#o#         ",
    "  ##  #         ",
]

PALETTE = {
    "#": (20, 14, 24),
    "o": (58, 44, 76),
    "O": (96, 78, 120),
    "m": (176, 60, 18),
    "M": (250, 150, 56),
}


def texel(x, y):
    row = KEY[y // 2]
    c = row[x // 2] if x // 2 < len(row) else " "
    return (0, 0, 0, 0) if c == " " else PALETTE[c] + (255,)


def outputs():
    return [(os.path.join(hell.ITEM_DIR, "volcanic_key.png"), hell.png_bytes(SIZE, texel), False)]


if __name__ == "__main__":
    print("colors:", len(PALETTE))
    hell.main(outputs)
