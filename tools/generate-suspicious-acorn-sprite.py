"""Deterministic placeholder sprite of the suspicious acorn (32x32 RGBA): textures/items/suspicious_acorn.png.

The plain acorn (textures/items/acorn.png, hand-drawn, only read) with the forest ent's tell on its shell: two knots with a
dull amber gleam in them over a crooked split. Only the acorn's own browns and the one amber, no blends. Recorded in
USER_TODO.md; replace with hand-drawn art and delete this script. Run: python tools/generate-suspicious-acorn-sprite.py
"""
from pathlib import Path

from PIL import Image

ITEMS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "items"
COLORS = {
    "k": (53, 34, 16, 255),    # the knots' hollows and the split
    "r": (90, 60, 30, 255),    # the bark lip over them
    "s": (122, 78, 36, 255),   # the shade under them
    "h": (184, 132, 72, 255),  # the lit lower lip
    "a": (214, 150, 58, 255),  # the gleam
}
# From (10, 17) on; a dot keeps the acorn
FACE = [
    ".rr.....rrr.",
    "rkkr...rkkkr",
    "rkakr..rkakr",
    ".rkkh...rkkh",
    "..hh.....hh.",
    "............",
    "..k...kk.k..",
    "..skkk.sks..",
    "...ss...s...",
]
LEFT, TOP = 10, 17


def main():
    img = Image.open(ITEMS / "acorn.png").convert("RGBA")
    px = img.load()
    for row, line in enumerate(FACE):
        for column, key in enumerate(line):
            if key != ".":
                px[LEFT + column, TOP + row] = COLORS[key]
    img.save(ITEMS / "suspicious_acorn.png")


if __name__ == "__main__":
    main()
