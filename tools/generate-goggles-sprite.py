"""Deterministic generator of the goggles item sprite (placeholder art).

Writes OpenGLTest/assets/textures/items/goggles.png: a leather strap with two glass lenses, drawn at half
resolution (one character per 2x2 texels of the 32x32 image) from a six-color palette (' ' transparent,
'#' the outline). The PNG encoder and the write/--check routine are the hell mobs' generator's
(tools/generate-hell-mob-models.py). Run from the repo root:
    python -I tools/generate-goggles-sprite.py           (writes the file)
    python -I tools/generate-goggles-sprite.py --check   (exit 1 if the file differs)
"""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

SIZE = 32

GOGGLES = [
    "                ",
    "                ",
    "                ",
    "                ",
    "  ####    ####  ",
    " #llll#  #llll# ",
    "#lgGGgl##lgGGgl#",
    "#lGhGGlLLlGhGGl#",
    "#lGGGGl##lGGGGl#",
    "#lgGGgl##lgGGgl#",
    " #llll#  #llll# ",
    "  ####    ####  ",
    "                ",
    "                ",
    "                ",
    "                ",
]

PALETTE = {
    "#": (52, 36, 26),
    "l": (122, 84, 52),
    "L": (158, 114, 72),
    "g": (70, 132, 160),
    "G": (120, 190, 214),
    "h": (226, 246, 250),
}


def texel(x, y):
    c = GOGGLES[y // 2][x // 2]
    return (0, 0, 0, 0) if c == " " else PALETTE[c] + (255,)


def outputs():
    return [(os.path.join(hell.ITEM_DIR, "goggles.png"), hell.png_bytes(SIZE, texel), False)]


if __name__ == "__main__":
    print("colors:", len(PALETTE))
    hell.main(outputs)
