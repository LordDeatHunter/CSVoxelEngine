"""Native 32x32 tiles of the arcana works: the alembic's bronze cauldron and rim, its glass, the orb table's top and
side, and the gas pipe (the item and fluid pipes' geometry from generate-pipe-sprites.py in copper with a violet sight
glass). Small fixed ramps, hard alpha except the glass's faint pane; deterministic, so a re-run is byte-identical."""
import importlib.util
import os

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "OpenGLTest", "assets", "textures", "blocks")


def ramp(values):
    return [tuple(bytes.fromhex(value)) + (255,) for value in values.split()]


BRONZE = ramp("2a1f10 4a3618 6e5222 93702e b8913c d8b354 f2d68a")
COPPER = ramp("3a1c14 5a2c1c 7c3e24 a0552c c27038 dc9150 f2b779")
WOOD = ramp("2b1a10 42291a 5a3a24 72502f 8c653c a57d4c")
VIOLET = ramp("1e1430 2f1f4a 45306a 5f4790 8166b4 a991d4 d2c3ef")


def hash2(x, y, salt=0):
    h = (x * 374761393 + y * 668265263 + salt * 2147483647) & 0xFFFFFFFF
    h = (h ^ (h >> 13)) * 1274126177 & 0xFFFFFFFF
    return (h ^ (h >> 16)) & 0xFF


def cauldron():
    """Hammered bronze: vertical staves of beaten metal, two riveted bands, a dark seam between staves."""
    im = Image.new("RGBA", (32, 32))
    for y in range(32):
        for x in range(32):
            stave = x % 8
            shade = 3 if stave in (2, 3, 4) else 2 if stave in (1, 5) else 1
            if stave == 3 and y % 6 == 1:
                shade = 4
            if hash2(x // 2, y // 3, 1) < 40:
                shade = max(1, shade - 1)
            if stave == 7:
                shade = 0
            if y in (4, 5, 26, 27):
                shade = 5 if y in (4, 26) else 2
                if x % 8 == 3:
                    shade = 6 if y in (4, 26) else 3
            im.putpixel((x, y), BRONZE[shade])
    return im


def rim():
    """The cauldron's top: a bright rolled lip round a dark mouth plate with a hammered pattern."""
    im = Image.new("RGBA", (32, 32))
    for y in range(32):
        for x in range(32):
            edge = min(x, y, 31 - x, 31 - y)
            if edge <= 1:
                shade = 5 if edge == 0 else 4
            elif edge == 2:
                shade = 2
            else:
                shade = 2 if hash2(x // 2, y // 2, 2) < 90 else 1
            im.putpixel((x, y), BRONZE[shade])
    return im


def glass():
    """The chamber's pane: almost clear, with two hard diagonal glints and a clear rim, so the gas shows through."""
    im = Image.new("RGBA", (32, 32))
    pane = (214, 232, 226, 18)
    glint = (238, 246, 242, 150)
    for y in range(32):
        for x in range(32):
            d = x + y
            if 30 <= d <= 31 or 37 <= d <= 37:
                if 4 <= x <= 27 and 4 <= y <= 27:
                    im.putpixel((x, y), glint)
                    continue
            im.putpixel((x, y), pane)
    return im


def table_top():
    """Oak boards across the top with a bronze inlaid ring where the orb stands."""
    im = Image.new("RGBA", (32, 32))
    for y in range(32):
        for x in range(32):
            board = y // 8
            shade = 3 if (x + board * 5) % 11 else 2
            if y % 8 == 7:
                shade = 1
            if hash2(x // 3, y, 3) < 30:
                shade = 4
            pixel = WOOD[shade]
            r2 = (x - 15.5) ** 2 + (y - 15.5) ** 2
            if 36 <= r2 <= 64:
                pixel = BRONZE[5 if x + y < 31 else 3]
            elif 28 <= r2 < 36:
                pixel = BRONZE[1]
            im.putpixel((x, y), pixel)
    return im


def table_side():
    """Upright oak grain with a bronze band under the lip."""
    im = Image.new("RGBA", (32, 32))
    for y in range(32):
        for x in range(32):
            shade = 2 + ((x // 2 + hash2(x // 2, 0, 4) // 64) % 3 == 0)
            if x % 10 == 9:
                shade = 1
            pixel = WOOD[shade]
            if y in (3, 4):
                pixel = BRONZE[5 if y == 3 else 3]
            elif y == 5:
                pixel = BRONZE[1]
            im.putpixel((x, y), pixel)
    return im


def gas_pipe():
    """The pipes' own tile in copper, its sight glass violet like the gas."""
    spec = importlib.util.spec_from_file_location("pipes", os.path.join(HERE, "generate-pipe-sprites.py"))
    pipes = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(pipes)
    pipes.IRON, pipes.BRASS, pipes.GLASS = COPPER, COPPER, VIOLET
    return pipes.tile(True)


if __name__ == "__main__":
    for name, draw in [("alembic_bronze", cauldron), ("alembic_rim", rim), ("alembic_glass", glass),
                       ("orb_table_top", table_top), ("orb_table_side", table_side), ("gas_pipe", gas_pipe)]:
        draw().save(os.path.join(OUT, name + ".png"))
