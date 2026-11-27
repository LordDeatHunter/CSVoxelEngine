"""Deterministic placeholder art of the jungle rework (32x32 RGBA, small fixed palettes, no blends):

    textures/blocks/mahogany_log_side.png / _top.png   the oak log tiles recolored to a red-brown bark ramp
    textures/blocks/mahogany_leaves.png                the oak leaf tile recolored a step darker and bluer
    textures/blocks/mahogany_leaves_textureless.png    the oak tint mask a step darker (the biome tint's input)
    textures/blocks/jungle_vine.png                    the sky vine sprite recolored to a deep green ramp
    textures/blocks/overgrown_stone.png                the stone tile with hashed moss patches
    textures/blocks/mossy_cobblestone.png              the cobblestone tile with moss in its dark mortar and a few patches

Every texel is mapped by its luminance rank onto a fixed ramp, so each output has at most the ramp's colors.
Recorded in USER_TODO.md; replace with hand-drawn art and delete this script.
Run: python tools/generate-jungle-rework-art.py
"""
from pathlib import Path

from PIL import Image

BLOCKS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "blocks"

BARK = [(52, 24, 20, 255), (78, 36, 26, 255), (104, 50, 34, 255), (128, 66, 44, 255)]
LEAVES = [(22, 48, 24, 255), (32, 70, 28, 255), (46, 94, 34, 255), (64, 116, 44, 255)]
MASK = [(58, 58, 58, 255), (78, 78, 78, 255), (98, 98, 98, 255), (120, 120, 120, 255)]
VINE = [(26, 66, 30, 255), (40, 92, 38, 255), (62, 120, 50, 255), (92, 150, 64, 255)]
MOSS = [(44, 78, 30, 255), (62, 102, 38, 255), (86, 126, 48, 255)]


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


def moss_field(x, y, salt):
    """A tileable blobby field: hashed 8x8 lattice values, bilinear, wrapped at 32."""
    cell = 8
    gx, gy = x // cell, y // cell
    fx, fy = (x % cell) / cell, (y % cell) / cell

    def v(i, j):
        return hash01(i % (32 // cell), j % (32 // cell), salt)

    top = v(gx, gy) * (1 - fx) + v(gx + 1, gy) * fx
    bottom = v(gx, gy + 1) * (1 - fx) + v(gx + 1, gy + 1) * fx
    return top * (1 - fy) + bottom * fy + (hash01(x, y, salt + 7) - 0.5) * 0.25


def overgrow(base, threshold, salt, mortar_luma=None):
    """The base tile with moss where the field passes the threshold (and on every texel darker than mortar_luma)."""
    out = base.copy()
    px = out.load()
    for y in range(out.height):
        for x in range(out.width):
            c = px[x, y]
            f = moss_field(x, y, salt)
            in_mortar = mortar_luma is not None and luminance(c) <= mortar_luma
            if f < threshold and not in_mortar:
                continue
            shade = 0 if luminance(c) < 95 else (1 if luminance(c) < 130 else 2)
            if hash01(x, y, salt + 3) < 0.18:
                shade = min(2, shade + 1)
            px[x, y] = MOSS[shade]
    return out


def colors(img):
    return len({c for c in img.getdata() if c[3] > 0})


def save(img, name):
    img.save(BLOCKS / name)
    print(f"{name}: {colors(img)} colors")


def main():
    oak = lambda n: Image.open(BLOCKS / n).convert("RGBA")
    save(recolor(oak("oak_log_side.png"), BARK), "mahogany_log_side.png")
    save(recolor(oak("oak_log_top.png"), BARK), "mahogany_log_top.png")
    save(recolor(oak("oak_leaves.png"), LEAVES), "mahogany_leaves.png")
    save(recolor(oak("oak_leaves_textureless.png"), MASK), "mahogany_leaves_textureless.png")
    save(recolor(oak("sky_vine.png"), VINE), "jungle_vine.png")
    save(overgrow(oak("stone.png"), 0.62, 11), "overgrown_stone.png")
    save(overgrow(oak("cobblestone.png"), 0.74, 23, mortar_luma=72), "mossy_cobblestone.png")


if __name__ == "__main__":
    main()
