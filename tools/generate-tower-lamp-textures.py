"""Deterministic generator of the battle tower's wall lights (placeholder art, listed in USER_TODO.md).

For each tower brick it writes blocks/tower_lamp<suffix>.png and its glow mask, blocks_emissive/tower_lamp<suffix>.png,
under OpenGLTest/assets/textures: an arched window set into that brick's own masonry, a dressed stone frame round it, thin
bars across it and a fire burning behind them (a cold one in the frosted brick). The masonry and the frame are the brick
tile's own texels and colors, read from it, so a repainted brick only needs a rerun. The mask holds the glass alone, dimmer
toward its rim, so the stone never glows.

No randomness and no image library: the PNG codec is generate-emissive-masks.py's. Run from the repo root:
    python -I tools/generate-tower-lamp-textures.py           (writes the six files)
    python -I tools/generate-tower-lamp-textures.py --check   (exit 1 if any file differs)
"""
import importlib.util
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
TEXTURES = os.path.join(HERE, "..", "OpenGLTest", "assets", "textures")
SIZE = 32

# A fire from its rim to its heart, six separated shades each
WARM = [(0x6B, 0x2C, 0x14), (0xA8, 0x4A, 0x1B), (0xD9, 0x7A, 0x26), (0xF2, 0xAE, 0x45), (0xFB, 0xD7, 0x7F), (0xFF, 0xF2, 0xC4)]
COLD = [(0x1D, 0x40, 0x6B), (0x2A, 0x68, 0xA6), (0x43, 0x98, 0xD6), (0x7C, 0xC6, 0xEE), (0xB8, 0xE6, 0xF8), (0xE8, 0xFA, 0xFF)]
GLOW = [70, 110, 160, 205, 235, 255]    # how much of the block's glow each shade carries

VARIANTS = [("", WARM), ("_sandstone", WARM), ("_frost", COLD)]

TOP, BOTTOM = 8, 24                     # the window's first and last row
ARCH = {8: 12, 9: 11, 10: 10}           # the first column of the arch's rows; the rows under it start at column 9
BARS_X, BAR_Y = (13, 18), 16
HEART_X2, HEART_Y = 31, 19              # the fire's heart: twice its column (between two texels) and its row

# The flame's ragged edge, texels it reaches further out per column from the window's left
RAGGED = [0, 2, 1, 3, 0, 1, 4, 3, 1, 2, 0, 3, 1, 0]


def load_codec():
    spec = importlib.util.spec_from_file_location("masks", os.path.join(HERE, "generate-emissive-masks.py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def in_window(x, y):
    left = ARCH.get(y, 9)
    return TOP <= y <= BOTTOM and left <= x <= SIZE - 1 - left


def near_window(x, y, reach):
    return any(in_window(x + dx, y + dy) for dy in range(-reach, reach + 1) for dx in range(-reach, reach + 1))


def shade(x, y):
    """The fire's shade at a glass texel: hottest at its heart, taller than it is wide."""
    across = abs(2 * x - HEART_X2)
    up = HEART_Y - y
    rise = up * 3 // 2 if up > 0 else -up * 5 // 2
    far = across + rise - (RAGGED[x - 9] if up > 0 else 0)
    for level, reach in ((5, 5), (4, 9), (3, 13), (2, 17), (1, 21)):
        if far <= reach:
            return level
    return 0


def paint(brick, fire):
    """The tile and its mask as rows of RGBA texels."""
    ramp = sorted({texel[:3] for row in brick for texel in row}, key=sum)
    tile, mask = [], []
    for y in range(SIZE):
        tile_row, mask_row = [], []
        for x in range(SIZE):
            glow = 0
            if in_window(x, y):
                if x in BARS_X or y == BAR_Y:
                    color = ramp[0]
                else:
                    level = shade(x, y)
                    color, glow = fire[level], GLOW[level]
            elif near_window(x, y, 1):
                color = ramp[0]                               # the recess
            elif near_window(x, y, 3):
                outer = not near_window(x, y, 2)
                lit = x < 9 and y < BOTTOM or y < TOP         # the dressed frame, lit from the top left
                if x in (6, 7, 24, 25) and y in (13, 19) or x == 16 and y < TOP:
                    color = ramp[1]                           # its joints
                elif lit:
                    color = ramp[-1] if outer else ramp[-2]
                else:
                    color = ramp[1] if outer else ramp[2]
            else:
                color = brick[y][x][:3]
            tile_row.append(color + (255,))
            mask_row.append((glow, glow, glow, 255))
        tile.append(tile_row)
        mask.append(mask_row)
    return tile, mask


def outputs(codec):
    for suffix, fire in VARIANTS:
        brick = codec.read_png(os.path.join(TEXTURES, "blocks", f"tower_bricks{suffix}.png"))
        tile, mask = paint(brick, fire)
        yield os.path.join(TEXTURES, "blocks", f"tower_lamp{suffix}.png"), codec.png_bytes(tile)
        yield os.path.join(TEXTURES, "blocks_emissive", f"tower_lamp{suffix}.png"), codec.png_bytes(mask)


def main():
    check = "--check" in sys.argv[1:]
    stale = False
    for path, data in outputs(load_codec()):
        rel = os.path.relpath(path, os.path.join(HERE, ".."))
        if check:
            same = os.path.exists(path) and open(path, "rb").read() == data
            stale |= not same
            print(("ok    " if same else "STALE ") + rel)
            continue
        with open(path, "wb") as f:
            f.write(data)
        print("wrote " + rel)
    sys.exit(1 if stale else 0)


if __name__ == "__main__":
    main()
