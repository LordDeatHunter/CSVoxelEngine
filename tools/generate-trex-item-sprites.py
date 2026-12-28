"""Generate the icons of what a T-rex leaves, 32x32, under OpenGLTest/assets/textures/items, and the drop its blade draws:

    trex_tooth      one great tooth, root up
    jaw_blade       half a lower jaw on a bound grip, its teeth along the cutting side
    tooth_necklace  a tooth between two small ones on a cord
    particles/blood_drop  the venom drip's frames in dull reds

Run python -I tools/generate-trex-item-sprites.py from the repository root.
"""
import math
from pathlib import Path

from PIL import Image

ITEMS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "items"
SIZE = 32


def ramp(text):
    return [tuple(int(c[i:i + 2], 16) for i in (0, 2, 4)) for c in text.split()]


# Dark to light, the first of each its outline
ENAMEL = ramp("5c4630 8f7550 b89c6e d8c294 ece0ba f8f3dc")
ROOT = ramp("35231c 573a2a 7a5439 9a7250")
JAW = ramp("3b2f28 66523f 8a7257 ab9172 c9b391 dfcfae")
LEATHER = ramp("2a1713 4b2a1f 6e4029 935b38")
BLOOD = ramp("4a1619 7c2526 a63d36")


def noise(x, y, seed):
    h = (x * 374761393 + y * 668265263 + seed * 2147483647) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFF) / 65535


def pick(swatches, tone):
    return swatches[max(1, min(len(swatches) - 1, round(tone)))]


def tooth(pixels, x0, y0, length, half, lean, root=0.0):
    """A tooth hanging point down from (x0, y0), bent by `lean`; the first `root` rows are its root."""
    for y in range(SIZE):
        t = (y + 0.5 - y0) / length
        if not 0 <= t < 1:
            continue
        middle = x0 + lean * (t * t - 0.25 * t)
        wide = half * (1 - t ** 1.9) + 0.35
        if root:
            # A blunt, worn root, broadest where the enamel starts
            wide *= 0.62 + 0.38 * min(1, (y + 0.5 - y0) / root) ** 0.5
        for x in range(SIZE):
            side = (x + 0.5 - middle) / wide
            if abs(side) > 1:
                continue
            rooted = y + 0.5 - y0 < root + 1.1 * math.sin(x * 1.15)
            if rooted:
                tone = 2.1 - 1.3 * side + (noise(x, y // 4, 3) - 0.5) * 1.3
                pixels[x, y] = pick(ROOT, tone)
                continue
            # Light down the left, the right side in shade, faint long cracks and a notched back edge
            tone = 3.9 - 1.5 * side - (0.9 if side > 0.55 and y % 2 else 0)
            tone -= 0.8 if noise(x, y // 5, 11) > 0.82 else 0
            pixels[x, y] = pick(ENAMEL, tone)


def outlined(pixels):
    out = dict(pixels)
    ramps = (ENAMEL, ROOT, JAW, LEATHER)
    for (x, y), color in pixels.items():
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            spot = x + dx, y + dy
            if spot not in pixels and 0 <= spot[0] < SIZE and 0 <= spot[1] < SIZE:
                out[spot] = next(r[0] for r in ramps if color in r)
    return out


def trex_tooth():
    pixels = {}
    tooth(pixels, 13.5, 2, 28.5, 7.2, 8.5, root=8.5)
    return outlined(pixels)


def jaw_blade():
    bone, teeth, grip = {}, {}, {}
    # Along the weapon from its pommel, and across it toward the cutting side
    for y in range(SIZE):
        for x in range(SIZE):
            u = ((x + 0.5 - 2.5) - (y + 0.5 - 29.5)) / 1.414
            v = ((x + 0.5 - 2.5) + (y + 0.5 - 29.5)) / 1.414
            if 0 <= u < 11 and abs(v) <= (2.0 if u < 1.8 else 1.35):
                wrap = (u + v * 0.8) % 2.8 < 1.0
                grip[x, y] = pick(JAW, 3.4 - v) if u < 1.8 else pick(LEATHER, 2.4 - 0.7 * v - (1.2 if wrap else 0))
            if not 9.5 <= u <= 36:
                continue
            t = (u - 9.5) / 26.5
            # The jaw dips toward its edge and comes up at the chin; deep where it hinged
            bend = 1.3 * math.sin(t * math.pi) - 0.9
            half = 3.9 - 1.6 * t if t > 0.16 else 2.4 + 1.25 * t / 0.16
            if t > 0.9:
                half *= math.sqrt(max(0.0, 1 - ((t - 0.9) / 0.1) ** 2)) * 0.9 + 0.1
            side = (v - bend) / half
            if abs(side) <= 1:
                tone = 3.3 - 1.5 * side + (noise(x // 2, y, 5) - 0.5) * 0.9
                # The groove along the jaw and the gum line the teeth stand in
                if abs(side - 0.1) < 0.2 and 0.15 < t < 0.8:
                    tone -= 1.2
                if side > 0.62:
                    tone -= 0.8
                bone[x, y] = pick(JAW, tone)
            elif side > 0 and 0.12 < t < 0.93:
                # Teeth raked back toward the hand
                out = (v - bend) - half
                step = 5.0
                at = (u + out * 0.55 - 13.0) % step
                tall = 4.9 - 1.7 * t
                reach = tall * (1 - abs(at - 2.0) / 2.1)
                if out <= reach:
                    teeth[x, y] = pick(ENAMEL, 4.7 - 1.0 * out / tall - (1.3 if at > 2.4 else 0))
    pixels = {**teeth, **bone, **grip}
    return outlined(pixels)


def tooth_necklace():
    pixels = {}
    # The cord: two arms that hang in a curve from the upper corners
    for i in range(400):
        t = i / 399
        for sign in (-1, 1):
            x, y = 16 + sign * 12.5 * t ** 0.75, 14 - 12 * t ** 2.2
            spot = int(x), int(y)
            pixels[spot] = LEATHER[3 if (spot[0] + spot[1]) % 3 == 0 else 2]
    tooth(pixels, 7.5, 12, 9, 1.9, -1.4)
    tooth(pixels, 24.5, 12, 9, 1.9, 1.4)
    tooth(pixels, 15.4, 14, 16, 3.9, 2.8)
    # The binding over each root
    for x0, y0, half, rows in ((7, 11, 1, 2), (24, 11, 1, 2), (15, 13, 3, 3)):
        for x in range(x0 - half, x0 + half + 1):
            for y in range(y0, y0 + rows):
                pixels[x, y] = LEATHER[1 if (y - y0) % 2 else 3 if x <= x0 else 2]
    return outlined(pixels)


def write(name, pixels):
    image = Image.new("RGBA", (SIZE, SIZE))
    for spot, color in pixels.items():
        if 0 <= spot[0] < SIZE and 0 <= spot[1] < SIZE:
            image.putpixel(spot, (*color, 255))
    image.save(ITEMS / f"{name}.png")
    print(name, len(set(pixels.values())), "colors")


def blood_drop():
    folder = ITEMS.parent / "particles"
    drip = Image.open(folder / "venom_drip.png").convert("RGBA")
    shades = sorted({c for _, c in drip.getcolors() if c[3]}, key=sum)
    image = Image.new("RGBA", drip.size)
    for y in range(drip.height):
        for x in range(drip.width):
            color = drip.getpixel((x, y))
            if color[3]:
                shade = shades.index(color) * len(BLOOD) // len(shades)
                image.putpixel((x, y), (*BLOOD[shade], color[3]))
    image.save(folder / "blood_drop.png")


if __name__ == "__main__":
    write("trex_tooth", trex_tooth())
    write("jaw_blade", jaw_blade())
    write("tooth_necklace", tooth_necklace())
    blood_drop()
