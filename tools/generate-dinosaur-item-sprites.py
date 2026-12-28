"""Generate the icons of the dinosaurs' goods, 32x32, under OpenGLTest/assets/textures/items:

    raw_dinosaur_meat, cooked_dinosaur_meat

One great haunch on its bone, a strip of patterned skin left along its back; roasting browns the meat and crisps the skin.
Run python -I tools/generate-dinosaur-item-sprites.py from the repository root.
"""
import math
from pathlib import Path

from PIL import Image

ITEMS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "items"
SIZE = 32


def ramp(text):
    return [tuple(int(c[i:i + 2], 16) for i in (0, 2, 4)) for c in text.split()]


RAW = ramp("4a1728 7a2836 a23d42 c35a52 dc8272")
COOKED = ramp("32190f 57301a 7e4a27 a56a37 c98f52")
SKIN = ramp("2f3438 48535a 65746f 8b9682")
CRISP = ramp("2b150f 4a2517 6f3b1f 97592b")
BONE = ramp("6b5548 a8947c d6c7a6 f1e8d0")


def noise(x, y, seed):
    h = (x * 374761393 + y * 668265263 + seed * 2147483647) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFF) / 65535


def pick(swatches, tone):
    return swatches[max(0, min(len(swatches) - 1, round(tone)))]


def haunch(meat, skin):
    """The thigh fills the upper left, tapering down to the bone that sticks out at the lower right."""
    pixels = {}
    along = lambda x, y: ((x - 11.5) + (y - 12.5)) / 1.414
    across = lambda x, y: ((x - 11.5) - (y - 12.5)) / 1.414
    for y in range(SIZE):
        for x in range(SIZE):
            u, v = along(x, y), across(x, y)
            knobs = min(math.hypot(u - 20.4, v - 2.0), math.hypot(u - 20.4, v + 2.0))
            if 10 < u <= 20 and abs(v) <= 1.7 or knobs <= 2.3:
                pixels[x, y] = BONE[3 if v > 0.6 else 1 if v < -0.9 else 2]
    for y in range(SIZE):
        for x in range(SIZE):
            u, v = along(x, y), across(x, y)
            if not -10.2 <= u <= 14.2:
                continue
            # Round at the hip, drawn in toward the shank
            half = 10.6 * math.sqrt(max(0.0, 1 - (u / 10.4) ** 2)) if u < 0 else 10.6 - 7.6 * (u / 14.2) ** 1.25
            half += (noise(x // 3, y // 3, 4) - 0.5) * 0.5
            if abs(v) > half:
                continue
            side = v / max(half, 1)
            if side < -0.52 - 0.10 * math.sin(u * 0.9):
                # The skin down its back: broad bands across it
                band = (u + 1.2 * side) % 6.0 < 2.4
                pixels[x, y] = pick(skin, 2.1 + 1.3 * (side + 0.75) * 2 - (1.2 if band else 0))
                continue
            tone = 2.5 + 1.5 * math.sin((side - 0.05) * 2.2) - max(0.0, u - 6) * 0.12
            grain = (v * 1.3 + 1.6 * math.sin(u * 0.45)) % 4.4 < 0.95
            tone += (-0.95 if grain else 0) + (0.7 if noise(x, y // 2, 7) > 0.9 else 0)
            pixels[x, y] = pick(meat, tone)
    out = dict(pixels)
    for (x, y), color in pixels.items():
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            spot = x + dx, y + dy
            if spot not in pixels and 0 <= spot[0] < SIZE and 0 <= spot[1] < SIZE:
                out[spot] = BONE[0] if color in BONE else skin[0] if color in skin else meat[0]
    return out


def write(name, pixels):
    image = Image.new("RGBA", (SIZE, SIZE))
    for spot, color in pixels.items():
        image.putpixel(spot, (*color, 255))
    image.save(ITEMS / f"{name}.png")
    print(name, len(set(pixels.values())), "colors")


if __name__ == "__main__":
    write("raw_dinosaur_meat", haunch(RAW, SKIN))
    write("cooked_dinosaur_meat", haunch(COOKED, CRISP))
