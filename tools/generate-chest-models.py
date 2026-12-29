"""Generates the chests of the upgrade ladder, each a model of its own (chest_upgrade_designs.py), and their upgrade kits.

For every chest it writes, from the one list of boxes:
  assets/models/block/chest_<name>.bbmodel          the world chest (groups Base and Lid), with its skin embedded
  assets/textures/chests/chest_<name>.png           that skin, 128 x 128 over 64 x 64 UV units
  assets/models/block/chest_<name>.json             the static twin: the icon, the held block, drops and break pieces
  assets/textures/blocks/chests/chest_<name>_<n>.png  the twin's 32 x 32 tiles, the squares of the skin
and the 32 x 32 sprite of the kit that makes it, assets/textures/items/tools/<name>_chest_kit.png. The lid clips are
those of the shared chest model (models/block/chest.bbmodel). Re-running reproduces every file. From the repo root:
    python tools/generate-chest-models.py
"""
import glob
import json
import os

from PIL import Image

import chest_upgrade_designs as designs

ASSETS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets")
HEADER = """// The static twin of the %s chest (the icon, the held block, drops and break pieces): the shut chest of
// chest_%s.bbmodel, box for box. Written by tools/generate-chest-models.py from tools/chest_upgrade_designs.py.
"""

# The latch each kit shows: the ramp of its plate and the mark on it (digits: 0 dark, 1 light)
KEYHOLE = ("..00..", ".0000.", ".0000.", "..00..", "..00..", "..00..")
LATCHES = {
    "copper": (designs.COPPER, designs.PATINA, KEYHOLE),
    "bronze": (designs.BRONZE, designs.LACQUER, ("000000", "0....0", "0.00.0", "0.0..0", "0.0000", "0.....")),
    "pewter": (designs.PEWTER, designs.BRASS, ("0.00.0", "0.00.0", "0.00.0", "0.00.0", "......", "000000")),
    "iron": (designs.IRON, designs.BRASS, KEYHOLE),
    "steel": (designs.STEEL, designs.BRASS, ("0.00.0", ".0000.", "001100", "001100", ".0000.", "0.00.0")),
    "rimesteel": (designs.RIME, designs.ICE, ("..00..", ".0110.", "011110", "011110", ".0110.", "..00..")),
    "magmasteel": (designs.MAGMA, designs.LAVA, ("0....0", "00..00", "010010", ".0110.", "..00..", "..00..")),
}


def slab(img, x0, y0, x1, y1, pal, clear=()):
    """A beveled plate with a one-texel outline, lit from the upper left."""
    for y in range(y0, y1):
        for x in range(x0, x1):
            if (x, y) in clear:
                continue
            shade = 4
            if x in (x0, x1 - 1) or y in (y0, y1 - 1):
                shade = 0
            elif y == y0 + 1 or x == x0 + 1:
                shade = 6 if x < x1 - 4 and y < y1 - 4 else 5
            elif y == y1 - 2 or x == x1 - 2:
                shade = 2
            elif (x + y) % 11 in (0, 1, 2):
                shade = 5
            elif (x + y) % 11 == 7:
                shade = 3
            img.putpixel((x, y), pal[shade])


def rivet(img, x, y, pal):
    img.putpixel((x, y), pal[6])
    img.putpixel((x + 1, y + 1), pal[1])
    img.putpixel((x + 1, y), pal[3])
    img.putpixel((x, y + 1), pal[3])


def kit(name):
    """A lid plate, a corner bracket and the lock that turn the chest below into this one."""
    pal, accent, mark = LATCHES[name]
    img = Image.new("RGBA", (32, 32))
    slab(img, 8, 2, 29, 17, pal, {(8, 2), (28, 2), (8, 16), (28, 16)})
    for x in (11, 24):
        rivet(img, x, 5, pal)
    # The bracket: an L of two arms joined without a seam
    slab(img, 2, 7, 9, 30, pal, {(2, 7), (8, 7)})
    slab(img, 2, 23, 22, 30, pal, {(21, 23), (21, 29)})
    for y in range(22, 25):
        for x in range(4, 7):
            img.putpixel((x, y), pal[4])
    for y in (22, 23, 24):
        img.putpixel((3, y), pal[6])
    img.putpixel((7, 22), pal[2])
    img.putpixel((7, 23), pal[1])
    img.putpixel((7, 24), pal[5])
    for x, y in ((5, 11), (5, 18), (5, 26), (12, 26), (17, 26)):
        rivet(img, x - 1, y - 1, pal)
    # The lock, over both
    slab(img, 17, 12, 30, 26, accent, {(17, 12), (29, 12), (17, 25), (29, 25)})
    for y, row in enumerate(mark):
        for x, digit in enumerate(row):
            if digit != ".":
                img.putpixel((20 + x + 1, 16 + y), accent[6 if digit == "1" else 0])
    return img


def write(path, data):
    path = os.path.normpath(os.path.join(ASSETS, path))
    if isinstance(data, Image.Image):
        data.save(path)
    else:
        with open(path, "w", encoding="utf-8", newline="\r\n") as file:
            file.write(data)


def main():
    with open(os.path.join(ASSETS, "models", "block", "chest.bbmodel"), encoding="utf-8") as file:
        shared = json.load(file)
    for design in designs.LADDER:
        built = design().build()
        name = built.chest.name
        for stale in glob.glob(os.path.join(ASSETS, "textures", "blocks", "chests", f"chest_{name}_[0-9]*.png")):
            os.remove(stale)
        write(f"models/block/chest_{name}.bbmodel", json.dumps(built.bbmodel(shared), indent=1))
        write(f"textures/chests/chest_{name}.png", built.skin)
        write(f"models/block/chest_{name}.json", HEADER % (name, name) + json.dumps(built.twin(), indent=2) + "\n")
        for index, tile in enumerate(built.tiles):
            write(f"textures/blocks/chests/{built.tile_name(index)}.png", tile)
        write(f"textures/items/tools/{name}_chest_kit.png", kit(name))
        low, high = built.chest.bounds()
        print(f"chest_{name}: {len(built.chest.boxes)} boxes, {len(built.tiles)} tiles, hitbox {low} {high}")


if __name__ == "__main__":
    main()
