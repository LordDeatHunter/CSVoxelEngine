"""Placeholder art for the frost lands (USER_TODO.md "Frost lands"): the fur pelt block tile, drawn here, and the
yeti gear's item sprites, each a recolor of an existing sprite that maps every opaque pixel's luminance rank onto a
small fixed ramp (separated steps, no blends), plus the hearth stone, drawn here.

Run from the repository root: python tools/generate-frost-lands-art.py
"""
import base64
import io
import json
import os

from PIL import Image

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures")
MODELS = os.path.join(ROOT, "..", "models", "entity")

# Dark to light. The yeti's coat (tools/generate-yeti-model.py), with a darker first step for outlines
FUR = [(26, 34, 52), (47, 63, 90), (70, 92, 124), (98, 124, 156), (130, 155, 184), (165, 186, 208), (201, 215, 228)]
CLAW = [(38, 30, 40), (86, 70, 74), (138, 120, 112), (184, 170, 150), (221, 211, 191), (244, 238, 222)]
STONE = [(30, 30, 40), (52, 54, 68), (78, 82, 98), (108, 114, 130)]
EMBER = [(150, 52, 22), (226, 110, 30), (255, 190, 80)]
# The frostburn ramp (tools/generate-frostburn-sprites.py): violet-black to a cold white
COLD = [(26, 24, 48), (36, 62, 120), (52, 110, 190), (88, 170, 236), (160, 222, 255), (232, 248, 255)]
# The frost stalker's coat: a gray winter pelt with slate markings, a step off the yeti's bluer fur and dark enough
# to stand out on sunlit snow
PELT = [(30, 36, 52), (54, 64, 88), (82, 96, 122), (108, 124, 150), (136, 152, 176), (166, 180, 202)]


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


def repaint(image, ramp, invert=False, keep=None, keep_ramp=None):
    """Maps every opaque pixel of `image` onto `ramp` by luminance rank (reversed with `invert`, so a dark coat
    with light flecks becomes a light coat with dark flecks). Pixels `keep` picks go onto `keep_ramp` instead."""
    pixels = image.load()
    w, h = image.size
    cells = [(x, y) for y in range(h) for x in range(w) if pixels[x, y][3] > 0]
    kept = [c for c in cells if keep and keep(pixels[c])]
    rest = [c for c in cells if not (keep and keep(pixels[c]))]
    for group, target, flip in ((rest, ramp, invert), (kept, keep_ramp, False)):
        levels = sorted({round(luma(pixels[c])) for c in group})
        for c in group:
            step = levels.index(round(luma(pixels[c]))) * len(target) // len(levels)
            step = min(step, len(target) - 1)
            r, g, b = target[len(target) - 1 - step if flip else step]
            pixels[c] = (r, g, b, pixels[c][3])
    return image


def is_warm(c):
    return c[0] > 180 and c[0] > c[2] * 1.6


def frost_stalker_model():
    """models/entity/frost_stalker.bbmodel + .png: the jungle stalker's rig and clips with a pale winter coat (its
    dark coat's ranks reversed onto the pelt ramp) and ice-blue eyes in place of the amber ones."""
    skin = Image.open(os.path.join(MODELS, "jungle_stalker.png")).convert("RGBA")
    repaint(skin, PELT, invert=True, keep=is_warm, keep_ramp=COLD[3:]).save(os.path.join(MODELS, "frost_stalker.png"))
    with open(os.path.join(MODELS, "jungle_stalker.bbmodel"), encoding="utf-8") as f:
        text = f.read()
    with open(os.path.join(MODELS, "frost_stalker.bbmodel"), "w", encoding="utf-8", newline="") as f:
        f.write(text.replace("jungle_stalker", "frost_stalker"))


def frost_wisp_model():
    """models/entity/frost_wisp.bbmodel (embedded skin) and entities_emissive/frost_wisp.png: the fire wisp's rig,
    clips and glow mask with its flame ramp swapped for the frostburn ramp."""
    with open(os.path.join(MODELS, "fire_wisp.bbmodel"), encoding="utf-8") as f:
        model = json.load(f)
    texture = model["textures"][0]
    skin = Image.open(io.BytesIO(base64.b64decode(texture["source"].split(",")[1]))).convert("RGBA")
    out = io.BytesIO()
    repaint(skin, COLD).save(out, format="PNG")
    texture["source"] = "data:image/png;base64," + base64.b64encode(out.getvalue()).decode("ascii")
    texture["name"] = "frost_wisp.png"
    model["name"] = "frost_wisp"
    if "model_identifier" in model:
        model["model_identifier"] = "frost_wisp"
    with open(os.path.join(MODELS, "frost_wisp.bbmodel"), "w", encoding="utf-8", newline="") as f:
        json.dump(model, f, separators=(",", ":"))
    mask = Image.open(os.path.join(ROOT, "entities_emissive", "fire_wisp.png"))
    mask.save(os.path.join(ROOT, "entities_emissive", "frost_wisp.png"))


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
    recolor("firebolt", COLD[1:], "frost_bolt")
    frost_stalker_model()
    frost_wisp_model()


if __name__ == "__main__":
    main()
