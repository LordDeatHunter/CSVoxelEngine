"""Placeholder art for the two sinking grounds (USER_TODO.md, "Quicksand and deep mud").

Writes two 32x32 tiles, each from one fixed ramp, wrapping on both axes:
  blocks/quicksand.png  - sand.png's own grain, darker and wetter, under one slow swirl
  blocks/deep_mud.png   - mud.png's own grain, darker, with wet sheens and slow bubbles

Run from the repo root: python tools/generate-mire-art.py
"""
import math

from PIL import Image

BLOCKS = "OpenGLTest/assets/textures/blocks/"
SIZE = 32


def wrap(d):
    """The shortest way round the tile."""
    return (d + SIZE / 2) % SIZE - SIZE / 2


def waves(x, y, parts):
    """A sum of sines whose periods divide the tile, so it wraps."""
    return sum(a * math.sin(2 * math.pi * (fx * x + fy * y) / SIZE + p) for fx, fy, p, a in parts)


def save(name, ramp, shades):
    img = Image.new("RGBA", (SIZE, SIZE))
    for y in range(SIZE):
        for x in range(SIZE):
            img.putpixel((x, y), ramp[max(0, min(len(ramp) - 1, shades[y][x]))] + (255,))
    img.save(BLOCKS + name + ".png")


def grain_of(name):
    """The brightness rank (0 darkest) of every texel of a tile the user drew; an edge sheet gives its middle tile."""
    img = Image.open(BLOCKS + name + ".png").convert("RGB")
    at = SIZE if img.width == 3 * SIZE else 0
    img = img.crop((at, at, at + SIZE, at + SIZE))
    tones = sorted({sum(img.getpixel((x, y))) for x in range(SIZE) for y in range(SIZE)})
    return [[tones.index(sum(img.getpixel((x, y)))) / (len(tones) - 1) for x in range(SIZE)] for y in range(SIZE)]


def quicksand():
    # Dark to light: sand.png's own hues a step darker, its brightest grain gone
    ramp = [(136, 90, 52), (152, 102, 57), (168, 114, 62), (182, 125, 67), (194, 137, 75), (207, 152, 86)]
    grain = grain_of("sand")
    drift = [(1, 1, 0.4, 1.0), (1, -2, 2.1, 0.7), (2, 1, 1.2, 0.5)]
    shades = [[0] * SIZE for _ in range(SIZE)]
    for y in range(SIZE):
        for x in range(SIZE):
            dx, dy = wrap(x - 13.5), wrap(y - 18) * 1.25
            r = math.hypot(dx, dy)
            # One slow arm winding in, lost in the drift before it reaches the tile's border
            fade = max(0.0, 1 - r / 17)
            arm = math.sin(math.atan2(dy, dx) + r * 0.8)
            ripple = 0.95 * arm * min(1.0, 2.2 * fade) + 0.35 * waves(x, y, drift)
            shades[y][x] = round(2.35 + 2.1 * (grain[y][x] - 0.5) + 0.95 * ripple)
    save("quicksand", ramp, shades)


def deep_mud():
    # Dark to light: mud.png's browns two steps down, up to a cool wet sheen
    ramp = [(33, 25, 19), (41, 31, 23), (49, 38, 28), (58, 45, 34), (71, 59, 48), (93, 83, 72)]
    grain = grain_of("mud")
    swell = [(1, 1, 0.2, 1.0), (2, -1, 1.9, 0.8), (1, -2, 0.7, 0.6), (3, 1, 2.6, 0.35)]
    shades = [[0] * SIZE for _ in range(SIZE)]
    for y in range(SIZE):
        for x in range(SIZE):
            v = waves(x, y, swell)
            shade = round(1.45 + 1.1 * (grain[y][x] - 0.5) + 0.6 * v)
            # The sheen lies along the upper side of a swell, broken by the grain
            slope = waves(x, y + 1, swell) - v
            if v > 0.35 and slope > 0.12 and grain[y][x] > 0.3:
                shade = 4
            shades[y][x] = min(shade, 4)
    # Slow bubbles of three sizes: a dark foot on the shadow side, a domed skin, one dull glint
    for cx, cy, radius in [(8, 11, 2.2), (23, 22, 3.1), (19, 5, 1.2)]:
        for oy in range(-4, 5):
            for ox in range(-4, 5):
                r = math.hypot(ox, oy)
                if r > radius + 0.45:
                    continue
                shades[(cy + oy) % SIZE][(cx + ox) % SIZE] = (
                    (0 if ox + oy >= 0 else 3) if r > radius - 0.55 else 3 if ox + oy < 1 else 2)
        shades[(cy - 1) % SIZE][(cx - 1) % SIZE] = 5
        if radius > 3:
            shades[cy - 1][cx] = 4
            shades[cy][cx - 1] = 4
    save("deep_mud", ramp, shades)


if __name__ == "__main__":
    quicksand()
    deep_mud()
