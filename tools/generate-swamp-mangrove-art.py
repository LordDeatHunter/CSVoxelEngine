"""Deterministic placeholder art of the swamps and mangroves (32x32 RGBA, small fixed palettes, no blends):

    textures/blocks/swamp_oak_log_side.png / _top.png   the oak log tiles recolored to a dark, gray-green bark
    textures/blocks/mangrove_log_side.png / _top.png    the oak log tiles recolored to a gray-red mangrove bark
    textures/blocks/mangrove_leaves.png                 the oak leaf tile turned a quarter and recolored darker
    textures/blocks/mangrove_leaves_textureless.png     the oak tint mask turned a quarter (same grays, same mean)
    textures/blocks/hanging_moss.png                    the jungle vine sprite recolored to a gray-olive moss ramp
    textures/blocks/mangrove_roots.png                  a cutout tangle of arching root bands on transparency
    textures/items/mangrove_propagule.png               a long green pod with a brown cap

Recolors map every texel by its luminance rank onto a fixed ramp, so each output has at most the ramp's colors.
Recorded in USER_TODO.md; replace with hand-drawn art and delete this script.
Run: python tools/generate-swamp-mangrove-art.py
"""
from pathlib import Path

from PIL import Image

TEXTURES = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures"
BLOCKS = TEXTURES / "blocks"
ITEMS = TEXTURES / "items"

SWAMP_BARK = [(34, 36, 28, 255), (50, 52, 38, 255), (68, 68, 50, 255), (88, 86, 64, 255)]
MANGROVE_BARK = [(58, 34, 30, 255), (84, 50, 42, 255), (108, 70, 56, 255), (132, 94, 74, 255)]
MANGROVE_LEAVES = [(18, 44, 28, 255), (28, 64, 36, 255), (42, 86, 44, 255), (60, 106, 54, 255)]
MOSS = [(58, 66, 44, 255), (80, 90, 58, 255), (104, 112, 74, 255), (130, 136, 96, 255)]
ROOT = [(46, 28, 24, 255), (72, 44, 34, 255), (100, 66, 50, 255)]
POD = [(40, 70, 30, 255), (62, 98, 42, 255), (90, 126, 58, 255)]
CAP = [(70, 42, 28, 255), (104, 66, 40, 255)]


def luminance(c):
    return 0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2]


def recolor(img, steps):
    """The image's opaque texels, each replaced by the step its luminance rank falls in."""
    px = img.load()
    ranked = sorted({luminance(px[x, y]) for y in range(img.height) for x in range(img.width) if px[x, y][3] > 0})
    out = Image.new("RGBA", img.size, (0, 0, 0, 0))
    dst = out.load()
    for y in range(img.height):
        for x in range(img.width):
            c = px[x, y]
            if c[3] == 0:
                continue
            rank = ranked.index(luminance(c)) / max(1, len(ranked) - 1)
            dst[x, y] = steps[min(len(steps) - 1, int(rank * len(steps)))]
    return out


def hash01(x, y, salt):
    h = (x * 374761393 + y * 668265263 + salt * 2246822519) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFF) / 65535.0


def roots_tile():
    """Arching root bands, two texels thick, wrapped at 32 so the tile repeats; a lit top edge and a dark bottom."""
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    px = img.load()
    # Each band: (phase, amplitude, period, y offset); a band is a wrapped sine-ish arch drawn by integer steps
    bands = [(0, 5, 32, 6), (11, 4, 16, 15), (5, 6, 32, 24), (20, 3, 16, 30)]
    for phase, amp, period, y0 in bands:
        for x in range(32):
            t = ((x + phase) % period) / period
            arch = int(round(amp * (1 - (2 * t - 1) ** 2)))
            y = (y0 - arch) % 32
            for k, shade in ((0, 2), (1, 1), (2, 0)):
                px[x, (y + k) % 32] = ROOT[shade]
    # A few hanging rootlets, one texel wide
    for i in range(6):
        x = int(hash01(i, 3, 91) * 32)
        y = int(hash01(i, 5, 91) * 32)
        for k in range(3 + int(hash01(i, 7, 91) * 4)):
            px[x, (y + k) % 32] = ROOT[1 if k % 3 else 0]
    return img


def propagule_sprite():
    """A long, slightly bent seedling pod: a brown cap at the top, a green body tapering to a point."""
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    px = img.load()
    for i in range(24):
        y = 4 + i
        cx = 14 + i // 8
        half = 2 if i < 18 else 1
        for dx in range(-half, half + 1):
            shade = 2 if dx < 0 else (1 if dx == 0 else 0)
            px[cx + dx, y] = POD[shade]
    for dy in range(4):
        for dx in range(-2, 3):
            px[14 + dx, 1 + dy] = CAP[0 if dx > 0 or dy == 3 else 1]
    return img


def main():
    oak_side = Image.open(BLOCKS / "oak_log_side.png").convert("RGBA")
    oak_top = Image.open(BLOCKS / "oak_log_top.png").convert("RGBA")
    recolor(oak_side, SWAMP_BARK).save(BLOCKS / "swamp_oak_log_side.png")
    recolor(oak_top, SWAMP_BARK).save(BLOCKS / "swamp_oak_log_top.png")
    recolor(oak_side, MANGROVE_BARK).save(BLOCKS / "mangrove_log_side.png")
    recolor(oak_top, MANGROVE_BARK).save(BLOCKS / "mangrove_log_top.png")
    leaves = Image.open(BLOCKS / "oak_leaves.png").convert("RGBA").transpose(Image.Transpose.ROTATE_90)
    recolor(leaves, MANGROVE_LEAVES).save(BLOCKS / "mangrove_leaves.png")
    Image.open(BLOCKS / "oak_leaves_textureless.png").convert("RGBA").transpose(
        Image.Transpose.ROTATE_90).save(BLOCKS / "mangrove_leaves_textureless.png")
    recolor(Image.open(BLOCKS / "jungle_vine.png").convert("RGBA"), MOSS).save(BLOCKS / "hanging_moss.png")
    roots_tile().save(BLOCKS / "mangrove_roots.png")
    propagule_sprite().save(ITEMS / "mangrove_propagule.png")


if __name__ == "__main__":
    main()
