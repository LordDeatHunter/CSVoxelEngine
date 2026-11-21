"""Deterministic generator of the volcano arena's heart tiles (placeholder art, listed in USER_TODO.md).

Writes, under OpenGLTest/assets/textures/blocks:
  magma_heart.png    the burning heart on the arena's center: a molten core in rings of glowing crust
  cooled_heart.png   the same heart once its tyrant has fallen: the core gone dark, the rings ash-gray

Each is a 32x32 opaque tile drawn at half resolution (one character per 2x2 texels) from one small palette per
state, the rings a pure function of the distance from the tile's center, so the tile reads the same on every face.
The PNG encoder and the write/--check routine are the hell mobs' generator's (tools/generate-hell-mob-models.py).
Run from the repo root:
    python -I tools/generate-magma-heart-textures.py           (writes the two tiles)
    python -I tools/generate-magma-heart-textures.py --check   (exit 1 if a file differs)
"""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

SIZE = 32
BLOCK_DIR = os.path.join(hell.ROOT, "OpenGLTest", "assets", "textures", "blocks")

# Rings from the center outward: core, inner glow, crust, outer glow, rim
BURNING = ((255, 214, 110), (250, 140, 44), (92, 30, 22), (196, 72, 26), (46, 20, 18))
COOLED = ((58, 52, 56), (84, 78, 80), (40, 36, 38), (70, 64, 66), (28, 26, 28))


def ring(x, y):
    """The ring index (0..4) of the half-resolution cell (x, y), by its squared distance from the center."""
    cx, cy = x - 7.5, y - 7.5
    d = cx * cx + cy * cy
    return 0 if d < 6 else 1 if d < 16 else 2 if d < 30 else 3 if d < 42 else 4


def texel_of(palette):
    return lambda x, y: palette[ring(x // 2, y // 2)] + (255,)


def outputs():
    return [(os.path.join(BLOCK_DIR, name + ".png"), hell.png_bytes(SIZE, texel_of(palette)), False)
            for name, palette in (("magma_heart", BURNING), ("cooled_heart", COOLED))]


if __name__ == "__main__":
    hell.main(outputs)
