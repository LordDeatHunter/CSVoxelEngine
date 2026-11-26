"""Deterministic placeholder art of the stone pebbles and the cobbled stones (32x32 RGBA):

    textures/items/<stone>_pebble.png   the flint sprite's silhouette and shading, recolored to the stone's palette
    textures/blocks/cobbled_<stone>.png the cobblestone tile's pattern, recolored to the stone's palette
    textures/blocks/flint.png           the stone tile's pattern in the flint sprite's palette (the flint pile's stones,
                                        so a flint pile reads apart from a stone pebble pile)

Each palette is four steps taken from the source tile's own colors at fixed luminance quantiles, and every texel is
mapped by its luminance rank onto them, so each output has at most four colors and no blends. Recorded in USER_TODO.md;
replace with hand-drawn art and delete this script.
Run: python tools/generate-stone-pebble-art.py
"""
from pathlib import Path

from PIL import Image

TEXTURES = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures"
BLOCKS = TEXTURES / "blocks"
ITEMS = TEXTURES / "items"

# Stones with a pebble and a cobbled block; stone's cobbled block is the committed cobblestone, so it gets a pebble only
STONES = ["stone", "sandstone", "red_sandstone", "frost_stone", "charred_stone", "basalt", "hellrock"]
QUANTILES = (0.08, 0.35, 0.65, 0.92)


def luminance(c):
    return 0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2]


def opaque_texels(img):
    px = img.load()
    return [px[x, y] for y in range(img.height) for x in range(img.width) if px[x, y][3] > 0]


def palette(path):
    texels = sorted(opaque_texels(Image.open(path).convert("RGBA")), key=luminance)
    return [texels[min(len(texels) - 1, int(q * len(texels)))][:3] + (255,) for q in QUANTILES]


def recolor(pattern_path, steps):
    """The pattern's opaque texels, each replaced by the step its luminance rank falls in."""
    img = Image.open(pattern_path).convert("RGBA")
    px = img.load()
    ranked = sorted({luminance(c) for c in opaque_texels(img)})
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


def colors(img):
    return len(set(opaque_texels(img)))


def save(img, path):
    img.save(path)
    print(f"{path.relative_to(TEXTURES)}: {colors(img)} colors")


def main():
    for stone in STONES:
        steps = palette(BLOCKS / f"{stone}.png")
        save(recolor(ITEMS / "flint.png", steps), ITEMS / f"{stone}_pebble.png")
        if stone != "stone":
            save(recolor(BLOCKS / "cobblestone.png", steps), BLOCKS / f"cobbled_{stone}.png")
    save(recolor(BLOCKS / "stone.png", palette(ITEMS / "flint.png")), BLOCKS / "flint.png")


if __name__ == "__main__":
    main()
