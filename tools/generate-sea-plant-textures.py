"""Deterministic generator of the sea plants' tiles and the kelp item sprite (placeholder art).

Writes:
  OpenGLTest/assets/textures/blocks/kelp.png       a kelp stalk with fronds, tileable top to bottom
  OpenGLTest/assets/textures/blocks/seagrass.png   short seagrass blades rising from the tile's foot
  OpenGLTest/assets/textures/items/kelp.png        a cut frond

Each is drawn at half resolution, one string per row and one character per 2x2 texels of the 32x32 image,
from a four-color ramp plus an outline (' ' transparent). The PNG encoder and the write/--check routine are
the hell mobs' generator's (tools/generate-hell-mob-models.py). Run from the repo root:
    python -I tools/generate-sea-plant-textures.py           (writes the three files)
    python -I tools/generate-sea-plant-textures.py --check   (exit 1 if any file differs)
"""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

SIZE = 32
BLOCK_DIR = os.path.join(hell.ROOT, "OpenGLTest", "assets", "textures", "blocks")

# The stalk enters and leaves at the same columns, so stacked cells join
KELP = [
    "       sS       ",
    "    kK sS       ",
    "   kKKksS       ",
    "   kKLKsS       ",
    "    kKKsS  Kk   ",
    "     kksS KKKk  ",
    "       sSkKLKk  ",
    "       sSKKKk   ",
    "       sSkk     ",
    "  kK   sS       ",
    " kKKK  sS       ",
    " kKLKk sS       ",
    "  kKKKksS   kK  ",
    "   kkKssS  kKKk ",
    "       sS kKLKk ",
    "       sSkKKk   ",
]

SEAGRASS = [
    "                ",
    "                ",
    "                ",
    "                ",
    "                ",
    "    L       K   ",
    "    K   L   K   ",
    " L  K   K  kK   ",
    " K  Kk  K  kK L ",
    " K kKk  Kk kK K ",
    " Kk KK kKk KK K ",
    " kK kK kK  Kk Kk",
    " kK kK kKk Kk kK",
    "  Kk K  KK kK kK",
    "  KkkK  kK kKkK ",
    "  kKkK  kKkkKkK ",
]

ITEM = [
    "                ",
    "          kk    ",
    "         kKKk   ",
    "        kKLKk   ",
    "        kKKKk   ",
    "       kKLKk    ",
    "      kKKKk     ",
    "     kKLKKk     ",
    "    kKKKKk      ",
    "    kKLKk       ",
    "   kKKKk        ",
    "   kKKk         ",
    "  ksKk          ",
    "  ssk           ",
    " ss             ",
    "                ",
]

KELP_RAMP = {"k": (30, 74, 44), "K": (52, 112, 58), "L": (104, 156, 72), "s": (58, 70, 34), "S": (92, 104, 44)}
GRASS_RAMP = {"k": (26, 86, 62), "K": (44, 130, 86), "L": (112, 178, 108)}

SPRITES = [
    (os.path.join(BLOCK_DIR, "kelp.png"), KELP, KELP_RAMP),
    (os.path.join(BLOCK_DIR, "seagrass.png"), SEAGRASS, GRASS_RAMP),
    (os.path.join(hell.ITEM_DIR, "kelp.png"), ITEM, KELP_RAMP),
]


def texel_of(rows, palette):
    def texel(x, y):
        c = rows[y // 2][x // 2]
        return (0, 0, 0, 0) if c == " " else palette[c] + (255,)
    return texel


def outputs():
    return [(path, hell.png_bytes(SIZE, texel_of(rows, palette)), False) for path, rows, palette in SPRITES]


if __name__ == "__main__":
    print("colors: kelp", len(KELP_RAMP), "seagrass", len(GRASS_RAMP))
    hell.main(outputs)
