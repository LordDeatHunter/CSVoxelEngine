"""Placeholder art for the frost lands (USER_TODO.md "Frost lands"): the fur pelt block tile, drawn here, and the
yeti gear's item sprites, each a recolor of an existing sprite that maps every opaque pixel's luminance rank onto a
small fixed ramp (separated steps, no blends), plus the hearth stone, drawn here.

Run from the repository root: python tools/generate-frost-lands-art.py
"""
import os

from PIL import Image

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures")

# Dark to light. The yeti's coat (tools/generate-yeti-model.py), with a darker first step for outlines
FUR = [(26, 34, 52), (47, 63, 90), (70, 92, 124), (98, 124, 156), (130, 155, 184), (165, 186, 208), (201, 215, 228)]
CLAW = [(38, 30, 40), (86, 70, 74), (138, 120, 112), (184, 170, 150), (221, 211, 191), (244, 238, 222)]
STONE = [(30, 30, 40), (52, 54, 68), (78, 82, 98), (108, 114, 130)]
EMBER = [(150, 52, 22), (226, 110, 30), (255, 190, 80)]


def luma(c):
    return 0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2]


def recolor(source, ramp, target):
    """Writes `source` (an item sprite) to `target` with every opaque pixel mapped onto `ramp` by luminance rank."""
    image = Image.open(os.path.join(ROOT, "items", source + ".png")).convert("RGBA")
    pixels = image.load()
    w, h = image.size
    cells = [(x, y) for y in range(h) for x in range(w) if pixels[x, y][3] > 0]
    levels = sorted({round(luma(pixels[x, y])) for x, y in cells})
    for x, y in cells:
        step = levels.index(round(luma(pixels[x, y]))) * len(ramp) // len(levels)
        r, g, b = ramp[min(step, len(ramp) - 1)]
        pixels[x, y] = (r, g, b, pixels[x, y][3])
    image.save(os.path.join(ROOT, "items", target + ".png"))


def hash2(a, b, seed=0):
    n = (a * 374761393 + b * 668265263 + seed * 1274126177) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1103515245) & 0xFFFFFFFF
    return n ^ (n >> 16)


def fur_pelt_tile():
    """blocks/fur_pelt: shaggy fur combed one way, as two-pixel strands of uneven length whose pointed tips overlap
    the strand below; no line runs straight across the tile. 32x32, five tones, tiles on both axes."""
    image = Image.new("RGBA", (32, 32))
    p = image.load()
    for strand in range(16):
        x0 = strand * 2
        y = hash2(strand, 0, 11) % 9
        while y < 32 + 9:
            length = 5 + hash2(strand, y, 5) % 6
            for i in range(length):
                yy = (y + i) % 32
                # A strand: lit near its root, mid along its length, dark at its tip, the tip one pixel narrow
                tone = 5 if i < 2 else 4 if i < length - 2 else 3
                left, right = tone, max(tone - 1, 2)
                if i == length - 1:
                    left, right = 2, 3
                p[x0, yy] = FUR[left] + (255,)
                p[(x0 + 1) % 32, yy] = FUR[right] + (255,)
            y += length
    image.save(os.path.join(ROOT, "blocks", "fur_pelt.png"))


def hearth_stone_sprite():
    """items/hearth_stone: a river stone with a glowing rune cut into it."""
    image = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    p = image.load()
    cx, cy = 15.5, 16.5
    for y in range(32):
        for x in range(32):
            dx, dy = (x - cx) / 10.5, (y - cy) / 8.5
            d = dx * dx + dy * dy
            if d > 1:
                continue
            tone = 2
            if d > 0.78:
                tone = 0
            elif dy > 0.25 or (dx > 0.45 and dy > -0.2):
                tone = 1
            elif dy < -0.45 and dx < 0.3:
                tone = 3
            p[x, y] = STONE[tone] + (255,)
    # The rune: a hearth's flame as three strokes
    rune = {(15, 12): 2, (15, 13): 2, (16, 13): 1, (14, 14): 1, (15, 14): 2, (16, 14): 2, (14, 15): 1, (15, 15): 2,
            (16, 15): 2, (17, 15): 1, (14, 16): 1, (15, 16): 1, (16, 16): 2, (17, 16): 1, (14, 17): 0, (15, 17): 1,
            (16, 17): 1, (17, 17): 0, (15, 18): 0, (16, 18): 0, (12, 19): 0, (13, 20): 0, (14, 20): 0, (15, 20): 0,
            (16, 20): 0, (17, 20): 0, (18, 20): 0, (19, 19): 0}
    for (x, y), tone in rune.items():
        p[x, y] = EMBER[tone] + (255,)
    image.save(os.path.join(ROOT, "items", "hearth_stone.png"))


def main():
    fur_pelt_tile()
    recolor("leather_cap", FUR, "yeti_fur_hood")
    recolor("leather_tunic", FUR, "yeti_fur_cloak")
    recolor("leather_boots", FUR, "snow_boots")
    recolor("fang_dagger", CLAW, "yeti_claw_dagger")
    hearth_stone_sprite()


if __name__ == "__main__":
    main()
