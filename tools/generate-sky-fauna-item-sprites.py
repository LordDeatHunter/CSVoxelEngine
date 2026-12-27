"""Generate the 32x32 icons of what a cloud sheep leaves: cloud_wool, raw_mutton and cooked_mutton.

Run python -I tools/generate-sky-fauna-item-sprites.py from the repository root.
"""
import math
from pathlib import Path

from PIL import Image

OUT = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "items"
SIZE = 32


def ramp(text):
    return [tuple(int(c[i:i + 2], 16) for i in (0, 2, 4)) for c in text.split()]


def noise(x, y, seed):
    h = (x * 374761393 + y * 668265263 + seed * 2147483647) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFF) / 65535


WOOL = ramp("5d6a94 8593ba a9b7d6 c9d5ea e3ebf6 f8fafd")
RAW = ramp("4a1424 7a2134 a5323f c44f52 dd7a70")
COOKED = ramp("3a1c14 5c2f1c 80451f a3622c c4853f")
FAT = ramp("c79a86 e6c3ab f7e4d0")
CRUST = ramp("8f5a2c c08a4a e2b571")
BONE = ramp("6b5548 a8947c d6c7a6 f1e8d0")

# The tuft's billows, the nearest last: center, radius
BILLOWS = [(11.0, 13.0, 6.4), (20.5, 11.5, 6.8), (24.0, 18.5, 5.4), (8.5, 20.0, 5.4), (16.0, 20.5, 7.4)]


def wool():
    tones = {}
    for n, (cx, cy, r) in enumerate(BILLOWS):
        for y in range(SIZE):
            for x in range(SIZE):
                dx, dy = x - cx, y - cy
                d = math.hypot(dx, dy)
                if d > r:
                    continue
                # Lit from the upper left, with one curl wound into each billow
                light = 3.4 - (dx + dy * 1.3) / r * 1.5
                turn = (math.atan2(dy, dx) / math.tau + d / 4.6 + n * 0.3) % 1.0
                if 1.4 < d and turn < 0.24:
                    light -= 1.3
                elif 1.4 < d and turn < 0.40:
                    light += 0.5
                if d > r - 1.0 and dx + dy > 0:
                    light -= 1.0
                light += (noise(x, y, n) - 0.5) * 0.5
                tones[x, y] = max(1, min(5, round(light)))
    return outlined({p: WOOL[t] for p, t in tones.items()}, WOOL[0])


def leg(meat, fat):
    """A leg on its bone: the fat round end below right, the bone's knuckle above left."""
    pixels = {}
    a, b = (7.0, 7.5), (15.0, 15.0)
    for y in range(SIZE):
        for x in range(SIZE):
            t = max(0.0, min(1.0, ((x - a[0]) * (b[0] - a[0]) + (y - a[1]) * (b[1] - a[1])) / 120.25))
            d = math.hypot(x - a[0] - t * 8.0, y - a[1] - t * 7.5)
            knuckle = min(math.hypot(x - 5.4, y - 8.2), math.hypot(x - 8.4, y - 5.4))
            if d <= 1.5 or knuckle <= 2.0:
                pixels[x, y] = BONE[3 if x + y < 13.5 or (d <= 0.6 and x < 11) else 1 if x - y > 1.5 and t > 0.3 else 2]
    for y in range(SIZE):
        for x in range(SIZE):
            # A pear lying along the diagonal
            u, v = ((x - 19.0) + (y - 18.8)) / 1.414, ((x - 19.0) - (y - 18.8)) / 1.414
            half = 7.8 * math.sqrt(max(0.0, 1 - (u / 10.6) ** 2)) * (0.80 + 0.028 * u)
            if abs(u) > 10.6 or abs(v) > half:
                continue
            light = 2.6 - (x - 19.0) * 0.09 - (y - 18.8) * 0.17 + (noise(x // 2, y, 5) - 0.5) * 1.1
            grain = (v + 1.6 * math.sin(u * 0.45)) % 3.1
            if grain < 0.75 and abs(v) < half - 1.5:
                light -= 1.0
            color = meat[max(1, min(4, round(light)))]
            # The fat runs along the upper side in an uneven strip
            if v > half - 2.2 - noise(x // 3, 1, 9) * 1.2 and u > -8.5:
                color = fat[2 if noise(x, y, 3) > 0.45 else 1]
            elif v > half - 3.6 and noise(x, y, 4) > 0.75:
                color = fat[0]
            pixels[x, y] = color
    return outlined(pixels, meat[0], {c: BONE[0] for c in BONE})


def outlined(pixels, edge, edges=None):
    out = dict(pixels)
    for (x, y), color in pixels.items():
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            spot = x + dx, y + dy
            if spot not in pixels and 0 <= spot[0] < SIZE and 0 <= spot[1] < SIZE:
                out[spot] = (edges or {}).get(color, edge)
    return out


if __name__ == "__main__":
    for name, pixels in (("cloud_wool", wool()), ("raw_mutton", leg(RAW, FAT)), ("cooked_mutton", leg(COOKED, CRUST))):
        image = Image.new("RGBA", (SIZE, SIZE))
        for spot, color in pixels.items():
            image.putpixel(spot, (*color, 255))
        image.save(OUT / f"{name}.png")
        print(name, len(set(pixels.values())), "colors")
