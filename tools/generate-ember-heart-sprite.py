"""Deterministic generator of the ember heart item sprite (placeholder art, listed in USER_TODO.md).

Writes OpenGLTest/assets/textures/items/ember_heart.png: a cracked obsidian heart with a molten core, the volcano boss's
summoning item, drawn at half resolution (one character per 2x2 texels of the 32x32 image) from a six-color palette
(' ' transparent, '#' the outline). The PNG encoder and the write/--check routine are the hell mobs' generator's
(tools/generate-hell-mob-models.py). Run from the repo root:
    python -I tools/generate-ember-heart-sprite.py           (writes the file)
    python -I tools/generate-ember-heart-sprite.py --check   (exit 1 if the file differs)
"""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

SIZE = 32

HEART = [
    "                ",
    "   ####  ####   ",
    "  #ooOo##oOoo#  ",
    " #oOmmo##omMOo# ",
    " #oMMYmoomYMmo# ",
    " #omYYMmmMYYmo# ",
    " #oomYYMMYYmoo# ",
    "  #oomYYYYmoo#  ",
    "  #ooomYYmooo#  ",
    "   #oOomMmOo#   ",
    "    #oomMmo#    ",
    "     #oomo#     ",
    "      #oo#      ",
    "       ##       ",
    "                ",
    "                ",
]

PALETTE = {
    "#": (18, 12, 20),
    "o": (52, 38, 64),
    "O": (90, 72, 112),
    "m": (186, 58, 16),
    "M": (246, 128, 36),
    "Y": (255, 220, 120),
}


def texel(x, y):
    row = HEART[y // 2]
    c = row[x // 2] if x // 2 < len(row) else " "
    return (0, 0, 0, 0) if c == " " else PALETTE[c] + (255,)


def outputs():
    return [(os.path.join(hell.ITEM_DIR, "ember_heart.png"), hell.png_bytes(SIZE, texel), False)]


if __name__ == "__main__":
    print("colors:", len(PALETTE))
    hell.main(outputs)
