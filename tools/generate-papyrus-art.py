"""Placeholder art of the oasis papyrus and what it becomes (logged in USER_TODO.md; replace the PNGs, then delete this
script). Five 32x32 sprites:
  blocks/papyrus_plant.png         the cross tile: bare stems under feathery umbels
  blocks/papyrus_plant_picked.png  the same stand cut to stubs with a few young shoots
  items/papyrus.png                three cut stems tied with a cord
  items/papyrus_paper.png          a sheet of pressed strips
  items/waystone_scroll.png        that paper rolled up, a waystone's cyan rune on its band

Small fixed ramps, hard pixels, no blends, no randomness.
Run from the repo root: python tools/generate-papyrus-art.py [--check] (--check only compares).
"""
import io
import math
import sys
from pathlib import Path

from PIL import Image

TEX = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures"


def ramp(swatches):
    return [tuple(bytes.fromhex(s)) + (255,) for s in swatches.split()]


# Dark to light
STEM = ramp("1f4a32 2f6b3a 4f8f42 7db454")
UMBEL = ramp("5b6b26 86932f b4b944 dcd873")
SHEET = ramp("5c4426 8a6b3c b08f55 cdb075 e2cc95 f2e4b8")
CORD = ramp("4a2a1c 7c4a2a a86c3c")
RUNE = ramp("0f4a56 1f8f9c 4fdce0 c8fff6")


def new():
    return Image.new("RGBA", (32, 32), (0, 0, 0, 0))


def put(img, x, y, color):
    if 0 <= x < 32 and 0 <= y < 32:
        img.putpixel((x, y), color)


def line(x0, y0, x1, y1):
    n = max(abs(x1 - x0), abs(y1 - y0), 1)
    return [(round(x0 + (x1 - x0) * i / n), round(y0 + (y1 - y0) * i / n)) for i in range(n + 1)]


def stem(img, x0, y0, x1, y1):
    """A two-texel stem from its foot to its head, lit on the left, its lower part in shade."""
    for x, y in line(x0, y0, x1, y1):
        low = y > 24
        put(img, x, y, STEM[2 if low else 3])
        put(img, x + 1, y, STEM[0 if low else 1])


def umbel(img, cx, cy, radius):
    """A papyrus head: rays fanning up and out from the stem, drooping at the sides, with pale tips."""
    for i, degrees in enumerate((-196, -168, -142, -116, -90, -64, -38, -12, 16)):
        a = math.radians(degrees)
        reach = radius - (i % 2)
        x1, y1 = cx + math.cos(a) * reach, cy + math.sin(a) * reach
        ray = line(round(cx), round(cy), round(x1), round(y1))
        for k, (x, y) in enumerate(ray):
            t = k / max(1, len(ray) - 1)
            put(img, x, y, UMBEL[3] if t > 0.85 else UMBEL[2] if t > 0.45 else UMBEL[1])
    for dx in (0, 1):
        put(img, round(cx) + dx, round(cy) + 1, UMBEL[0])


def plant():
    img = new()
    stands = [(5, 31, 5, 15, 5), (26, 31, 26, 13, 5), (10, 31, 10, 7, 6), (20, 31, 21, 6, 6), (15, 31, 15, 14, 5)]
    for x0, y0, x1, y1, _ in stands:
        stem(img, x0, y0, x1, y1)
    for _, _, x1, y1, r in stands:
        umbel(img, x1, y1, r)
    return img


def picked():
    img = new()
    for x, top in ((6, 25), (11, 22), (15, 24), (20, 21), (25, 26)):
        stem(img, x, 31, x, top)
        put(img, x, top, SHEET[5])
        put(img, x + 1, top, SHEET[3])
    # Young shoots between the stubs
    for x, top in ((9, 26), (18, 25), (23, 27)):
        for y in range(top, 32):
            put(img, x, y, STEM[3] if y < 29 else STEM[2])
        put(img, x, top, UMBEL[3])
    return img


def outlined(img, color):
    """The sprite with a one-texel outline round its silhouette."""
    out = img.copy()
    for y in range(32):
        for x in range(32):
            if img.getpixel((x, y))[3]:
                continue
            if any(0 <= x + dx < 32 and 0 <= y + dy < 32 and img.getpixel((x + dx, y + dy))[3]
                   for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                out.putpixel((x, y), color)
    return out


def bundle():
    img = new()
    for x0, y0, x1, y1 in ((5, 25, 18, 12), (7, 27, 20, 14), (9, 29, 23, 15)):
        for x, y in line(x0, y0, x1, y1):
            put(img, x, y - 1, STEM[3])
            put(img, x, y, STEM[2])
            put(img, x + 1, y, STEM[1])
        put(img, x0, y0, SHEET[5])
        put(img, x0, y0 - 1, SHEET[4])
    for cx, cy in ((19, 10), (23, 14), (22, 9)):
        umbel(img, cx, cy, 6)
    # The cord across the bundle's middle
    for k, (x, y) in enumerate(line(10, 18, 17, 24)):
        put(img, x, y, CORD[2 if k < 4 else 1])
        put(img, x + 1, y, CORD[1 if k < 4 else 0])
    return outlined(img, STEM[0])


def paper():
    img = new()
    ragged = {5: 1, 6: 0, 11: 1, 12: 1, 18: 0, 19: 1, 24: 1, 25: 1}
    for y in range(4, 28):
        left, right = 7 + ragged.get(y, 0), 24 - ragged.get(31 - y, 0)
        for x in range(left, right + 1):
            # Strips laid across, three texels each, over the ones laid down
            strip = (y - 4) // 3
            shade = 4 if strip % 2 == 0 else 3
            if (y - 4) % 3 == 0:
                shade += 1
            if (x + strip * 5) % 9 == 0 and (y - 4) % 3 != 0:
                shade -= 1
            if x >= right - 1 or y >= 26:
                shade = min(shade, 2 if x == right or y == 27 else 3)
            put(img, x, y, SHEET[shade])
    # The lifted corner
    for i in range(4):
        for x in range(21 + i, 25):
            put(img, x, 4 + i, (0, 0, 0, 0))
        put(img, 20 + i, 4 + i, SHEET[2])
        for x in range(20, 20 + i):
            put(img, x, 4 + i, SHEET[5])
    return outlined(img, SHEET[0])


def scroll():
    img = new()
    # The roll, seen from a little above: a lit barrel of paper with its spiral at the right end
    for y in range(10, 22):
        t = (y - 10) / 11
        shade = 4 if t < 0.12 else 5 if t < 0.3 else 4 if t < 0.55 else 3 if t < 0.8 else 2
        for x in range(4, 26):
            put(img, x, y, SHEET[shade - (1 if (x * 3 + y * 7) % 17 == 0 and shade > 2 else 0)])
    for y in range(9, 23):
        half = round(3 * math.sqrt(max(0.0, 1 - ((y - 15.5) / 7) ** 2)))
        for x in range(26 - half, 26 + half + 1):
            put(img, x, y, SHEET[4])
    for x, y in ((25, 11), (26, 11), (27, 12), (27, 13), (28, 14), (28, 15), (28, 16), (27, 17), (27, 18), (26, 19),
                 (25, 19), (24, 18), (24, 17), (24, 16), (24, 15), (25, 14), (26, 15), (26, 16)):
        put(img, x, y, SHEET[1])
    # The loose edge under the roll
    for x in range(6, 23):
        put(img, x, 22, SHEET[3])
        if x < 21:
            put(img, x, 23, SHEET[2])
    # The band and the rune on it
    for y in range(9, 24):
        for x in range(10, 18):
            put(img, x, y, RUNE[0])
        put(img, 10, y, CORD[1])
        put(img, 17, y, CORD[0])
    for x, y in ((13, 11), (14, 11), (12, 13), (15, 13), (13, 14), (14, 14), (13, 15), (14, 15), (13, 16), (14, 16),
                 (12, 17), (15, 17), (13, 19), (14, 19)):
        put(img, x, y, RUNE[2])
    for x, y in ((12, 12), (15, 12), (12, 18), (15, 18)):
        put(img, x, y, RUNE[1])
    for x, y in ((13, 14), (13, 11)):
        put(img, x, y, RUNE[3])
    return outlined(img, SHEET[0])


SPRITES = {
    "blocks/papyrus_plant.png": plant,
    "blocks/papyrus_plant_picked.png": picked,
    "items/papyrus.png": bundle,
    "items/papyrus_paper.png": paper,
    "items/waystone_scroll.png": scroll,
}


def main():
    stale = []
    for name, draw in SPRITES.items():
        image, path = draw(), TEX / name
        if "--check" in sys.argv:
            if not path.exists() or Image.open(path).convert("RGBA").tobytes() != image.tobytes():
                stale.append(name)
            continue
        data = io.BytesIO()
        image.save(data, "PNG")
        path.write_bytes(data.getvalue())
        print("wrote", path)
    if stale:
        sys.exit("differs: " + ", ".join(stale))


if __name__ == "__main__":
    main()
