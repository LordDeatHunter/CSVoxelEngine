"""Deterministic generator of the Codex Arcana item sprite (placeholder art).

Writes OpenGLTest/assets/textures/items/codex_arcana.png: a closed leather book with a brass clasp and a
violet rune circle on its cover, drawn at half resolution (one character per 2x2 texels of the 32x32 image)
from an eight-color palette (' ' transparent, '#' the outline). The PNG encoder and the write/--check
routine are the hell mobs' generator's (tools/generate-hell-mob-models.py). Run from the repo root:
    python -I tools/generate-codex-sprite.py           (writes the file)
    python -I tools/generate-codex-sprite.py --check   (exit 1 if the file differs)
"""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

SIZE = 32

CODEX = [
    "                ",
    "   ##########   ",
    "  #llllllllll#  ",
    "  #lLLLLLLLLl#p ",
    "  #lLLvVVvLLl#p ",
    "  #lLvVrrVvLl#p ",
    "  #lLVrVVrVLl#p ",
    "  #lLVrVVrVLbb# ",
    "  #lLVrVVrVLbb# ",
    "  #lLvVrrVvLl#p ",
    "  #lLLvVVvLLl#p ",
    "  #lLLLLLLLLl#p ",
    "  #llllllllll#p ",
    "   ##########p  ",
    "    pppppppppp  ",
    "                ",
]

PALETTE = {
    "#": (40, 26, 30),
    "l": (96, 52, 44),
    "L": (138, 78, 58),
    "p": (224, 214, 186),
    "b": (212, 170, 70),
    "v": (104, 70, 150),
    "V": (150, 108, 206),
    "r": (232, 208, 255),
}


def texel(x, y):
    c = CODEX[y // 2][x // 2]
    return (0, 0, 0, 0) if c == " " else PALETTE[c] + (255,)


def outputs():
    return [(os.path.join(hell.ITEM_DIR, "codex_arcana.png"), hell.png_bytes(SIZE, texel), False)]


if __name__ == "__main__":
    print("colors:", len(PALETTE))
    hell.main(outputs)
