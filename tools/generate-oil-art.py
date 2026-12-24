"""Placeholder art for the desert oil pools and the first plastic (USER_TODO.md, "Oil and plastic").

Writes four 32x32 tiles with small fixed palettes and separated ramps:
  blocks/oil_still.png  - the oil fluid's tile: slow near-black swirls with a brown edge shade
  blocks/tar_sand.png   - sand.png's grain (read, never written) stained with tar blots
  items/oil_bucket.png  - water_bucket.png (read, never written) with its water recolored to oil
  items/plastic_bar.png - rubber_bar.png's silhouette (read, never written) as a pale plastic bar

Run from the repo root: python tools/generate-oil-art.py
"""
import math
import random
from PIL import Image

BLOCKS = "OpenGLTest/assets/textures/blocks/"
ITEMS = "OpenGLTest/assets/textures/items/"


def tileable_noise(x, y, waves):
    """A sum of sines whose periods divide 32, so the tile wraps."""
    v = 0.0
    for (fx, fy, phase, amp) in waves:
        v += amp * math.sin(2 * math.pi * (fx * x + fy * y) / 32 + phase)
    return v


def oil_still():
    # Darkest to lightest: deep body, body, brown edge, a muted violet sheen band (never white). The steps are
    # close and the swirls small, so under a torch the tile reads as one dark body rather than a blob per block
    ramp = [(16, 11, 8), (21, 15, 10), (27, 19, 13), (33, 25, 27)]
    waves = [(2, 1, 0.3, 1.0), (1, 3, 1.7, 0.9), (3, -2, 2.9, 0.6), (4, 1, 0.8, 0.35)]
    img = Image.new("RGBA", (32, 32))
    for y in range(32):
        for x in range(32):
            v = tileable_noise(x, y, waves)
            # Mostly body; the brown edge and the sheen are thin bands on the swirl's crests
            if v > 2.0:
                i = 3
            elif v > 1.1:
                i = 2
            elif v > -1.2:
                i = 1
            else:
                i = 0
            img.putpixel((x, y), ramp[i] + (246,))
    img.save(BLOCKS + "oil_still.png")


def tar_sand():
    sand = Image.open(BLOCKS + "sand.png").convert("RGBA")
    shades = sorted({sand.getpixel((x, y))[:3] for y in range(32) for x in range(32)}, key=lambda c: sum(c))
    rank = {c: i for i, c in enumerate(shades)}
    n = len(shades)
    # Stained sand: the sand's own ramp, darker and browner
    stained = [(int(r * 0.62), int(g * 0.52), int(b * 0.45)) for (r, g, b) in shades]
    # Tar: three near-black browns keyed off the grain
    tar = [(22, 17, 13), (34, 26, 19), (50, 38, 27)]
    # Tar blots: a few ragged discs, measured with wrap-around so the tile repeats seamlessly
    rng = random.Random(7)
    blots = [(rng.uniform(0, 32), rng.uniform(0, 32), rng.uniform(2.2, 5.0)) for _ in range(7)]
    img = Image.new("RGBA", (32, 32))
    for y in range(32):
        for x in range(32):
            c = sand.getpixel((x, y))[:3]
            k = rank[c]
            ragged = 0.9 * math.sin(x * 1.7 + y * 0.6) * math.cos(y * 1.3 - x * 0.4)
            inside = False
            for (bx, by, r) in blots:
                dx = min(abs(x - bx), 32 - abs(x - bx))
                dy = min(abs(y - by), 32 - abs(y - by))
                if math.hypot(dx, dy * 1.3) < r + ragged:
                    inside = True
                    break
            if inside:
                img.putpixel((x, y), tar[min(2, k * 3 // n)] + (255,))
            else:
                img.putpixel((x, y), stained[k] + (255,))
    img.save(BLOCKS + "tar_sand.png")


def oil_bucket():
    src = Image.open(ITEMS + "water_bucket.png").convert("RGBA")
    # The water bucket's four water shades, darkest to the highlight, to oil's
    swap = {
        (43, 78, 149): (14, 10, 8),
        (39, 137, 205): (28, 20, 14),
        (66, 191, 232): (52, 36, 23),
        (115, 239, 232): (84, 70, 88),
    }
    img = Image.new("RGBA", src.size)
    for y in range(src.height):
        for x in range(src.width):
            p = src.getpixel((x, y))
            img.putpixel((x, y), swap[p[:3]] + (p[3],) if p[:3] in swap and p[3] else p)
    img.save(ITEMS + "oil_bucket.png")


def plastic_bar():
    src = Image.open(ITEMS + "rubber_bar.png").convert("RGBA")
    shades = sorted({src.getpixel((x, y))[:3] for y in range(src.height) for x in range(src.width) if src.getpixel((x, y))[3]}, key=lambda c: sum(c))
    # A pale, faintly cool plastic: outline, shadow, body, light, top edge
    ramp = [(86, 92, 104), (150, 158, 170), (196, 202, 210), (220, 225, 230), (238, 240, 242)]
    swap = {c: ramp[round(i * (len(ramp) - 1) / max(1, len(shades) - 1))] for i, c in enumerate(shades)}
    img = Image.new("RGBA", src.size)
    for y in range(src.height):
        for x in range(src.width):
            p = src.getpixel((x, y))
            img.putpixel((x, y), swap[p[:3]] + (p[3],) if p[3] else p)
    img.save(ITEMS + "plastic_bar.png")


if __name__ == "__main__":
    oil_still()
    tar_sand()
    oil_bucket()
    plastic_bar()
