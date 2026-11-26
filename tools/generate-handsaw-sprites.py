"""Deterministic placeholder sprites of the bronze handsaw (32x32 RGBA, items/):

    bronze_saw_blade.png  the cast blade: a tapered bronze strip with a toothed edge
    bronze_handsaw.png    the blade fitted to a wooden loop grip
    mold_saw.png          the blade's black silhouette, the input tools/generate-mold-models.ps1 carves the saw mold from

The palette is the bronze hammer's (7 bronze steps, 4 wood steps), drawn without blends. Recorded in USER_TODO.md;
replace with hand-drawn art and delete this script (keep mold_saw.png a silhouette of the blade, then re-run the mold
generator).
Run: python tools/generate-handsaw-sprites.py
"""
import math
from pathlib import Path

from PIL import Image

ITEMS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "items"

BRONZE = [(46, 23, 15, 255), (95, 60, 21, 255), (127, 84, 30, 255), (179, 123, 47, 255), (207, 156, 73, 255),
          (240, 196, 104, 255)]
WOOD = [(33, 25, 25, 255), (58, 42, 34, 255), (82, 58, 42, 255), (111, 81, 52, 255)]

# The tool's axis runs from the grip (lower left) toward the tip (upper right)
ORIGIN = (9.5, 22.5)
AXIS = (1 / math.sqrt(2), -1 / math.sqrt(2))
SIDE = (1 / math.sqrt(2), 1 / math.sqrt(2))  # toward the teeth


def frame(x, y):
    dx, dy = x + 0.5 - ORIGIN[0], y + 0.5 - ORIGIN[1]
    return dx * AXIS[0] + dy * AXIS[1], dx * SIDE[0] + dy * SIDE[1]


def blade_shade(x, y):
    """Bronze step of a blade texel, or None off the blade."""
    u, v = frame(x, y)
    if u < 2 or u > 29:
        return None
    back = -3.2
    edge = 6.0 - 3.0 * (u - 2) / 27  # the blade tapers toward the tip
    if v < back or v > edge + 2.0:
        return None
    if v > edge:
        # sawteeth: a row of small triangles along the cutting edge
        phase = (u * 0.9) % 2.0
        return 2 if v - edge < (2.0 - phase) else None
    if v < back + 1.2:
        return 5
    if v < back + 3.0:
        return 4
    return 3 if v < edge - 1.0 else 2


def grip_shade(x, y):
    """Wood step of a grip texel, or None off the grip: a closed loop with a hole for the fingers."""
    u, v = frame(x, y)
    if not (-7.5 <= u <= 3.5 and -4.5 <= v <= 6.5):
        return None
    if -5 <= u <= 1 and -1.6 <= v <= 3.6:
        return None  # the finger hole
    return 3 if v < -2.5 else 2 if v < 4.5 else 1


def outline(img, color):
    px = img.load()
    edge = [(x, y) for y in range(32) for x in range(32) if px[x, y][3] == 0 and any(
        0 <= x + ox < 32 and 0 <= y + oy < 32 and px[x + ox, y + oy][3] > 0 and px[x + ox, y + oy] != color
        for ox, oy in ((1, 0), (-1, 0), (0, 1), (0, -1)))]
    for x, y in edge:
        px[x, y] = color


def blade():
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    px = img.load()
    for y in range(32):
        for x in range(32):
            s = blade_shade(x, y)
            if s is not None:
                px[x, y] = BRONZE[s]
    outline(img, BRONZE[0])
    return img


def handsaw():
    img = blade()
    px = img.load()
    for y in range(32):
        for x in range(32):
            s = grip_shade(x, y)
            if s is not None:
                px[x, y] = WOOD[s]
    # three rivets through the grip into the blade
    for x, y in ((11, 18), (12, 20), (13, 17)):
        if px[x, y][3] > 0:
            px[x, y] = BRONZE[5]
    outline(img, WOOD[0])
    return img


def silhouette(img):
    out = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    src, dst = img.load(), out.load()
    for y in range(32):
        for x in range(32):
            if src[x, y][3] > 0:
                dst[x, y] = (0, 0, 0, 255)
    return out


def colors(img):
    px = img.load()
    return len({px[x, y] for y in range(32) for x in range(32) if px[x, y][3] > 0})


def main():
    b = blade()
    for name, img in (("bronze_saw_blade", b), ("bronze_handsaw", handsaw()), ("mold_saw", silhouette(b))):
        img.save(ITEMS / f"{name}.png")
        print(f"{name}.png: {colors(img)} colors")


if __name__ == "__main__":
    main()
