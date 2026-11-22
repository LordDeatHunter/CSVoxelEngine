"""Deterministic generator of the magmasteel item sprites (placeholder art, listed in USER_TODO.md).

Writes, under OpenGLTest/assets/textures/items, one magmasteel_<piece>.png per iron sprite in SPRITES: the ingot, the
five armor pieces, the sword, axe and pickaxe and their heads. Each is a palette swap of its iron sprite, never noise:
the iron's cool gray metal pixels (blue at or over red) are repainted with the six fixed magmasteel shades below
(black volcanic steel rising to an ember glow), picked by the source shade's luminance rank, and every other pixel
(a wooden haft, the transparent border) is kept as it is. The PNG reader, writer and recolor are the vulcanite
generator's, loaded from its file.

Run from the repo root:
    python -I tools/generate-magmasteel-sprites.py           (writes the sprites)
    python -I tools/generate-magmasteel-sprites.py --check   (exit 1 if any file differs)
"""
import importlib.util
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("vulcanite_sprites", os.path.join(HERE, "generate-vulcanite-sprites.py"))
vulcanite = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(vulcanite)

ROOT = vulcanite.ROOT
ITEM_DIR = vulcanite.ITEM_DIR

# Darkest first: a small fixed ramp, cold black steel through dull red to an ember highlight.
PALETTE = (
    (24, 16, 20),
    (46, 26, 28),
    (78, 34, 30),
    (128, 46, 28),
    (196, 84, 36),
    (250, 160, 72),
)

# (output, iron source) pairs, both under ITEM_DIR
SPRITES = tuple(("magmasteel_" + piece, "iron_" + piece) for piece in (
    "ingot", "cap", "tunic", "pants", "boots", "gloves",
    "sword", "sword_head", "axe", "axe_head", "pickaxe", "pickaxe_head",
))


def outputs():
    result = []
    for name, source in SPRITES:
        width, height, rows = vulcanite.read_png(os.path.join(ITEM_DIR, source + ".png"))
        texel = vulcanite.recolor(rows, PALETTE)
        result.append((os.path.join(ITEM_DIR, name + ".png"), vulcanite.png_bytes(width, height, texel)))
    return result


def main():
    check = "--check" in sys.argv
    stale = []
    for path, data in outputs():
        old = None
        if os.path.exists(path):
            with open(path, "rb") as f:
                old = f.read()
        same = old == data
        if check:
            if not same:
                stale.append(os.path.relpath(path, ROOT))
            continue
        if not same:
            with open(path, "wb") as f:
                f.write(data)
        print("wrote" if not same else "unchanged", os.path.relpath(path, ROOT))
    if check:
        for path in stale:
            print("differs:", path)
        sys.exit(1 if stale else 0)


if __name__ == "__main__":
    main()
