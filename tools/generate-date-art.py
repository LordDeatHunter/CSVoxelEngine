"""Placeholder art of the oasis palm's fruit: items/date.png (three glossy dates on one orange stalk, the pantry sibling of
items/apple.png) and blocks/hanging_dates.png (a cutout cross tile: a heavy cluster on an orange stalk that hangs from the
tile's top edge, like blocks/hanging_apple.png).

One date ramp of seven browns, plum in the shade and amber in the light, and one stalk ramp of four oranges; light from the
top left, no blends. Deterministic. Run from the repo root: python tools/generate-date-art.py (--check compares). Replace
with hand-drawn art, then delete this script (USER_TODO.md).
"""
import io
import math
import sys
from pathlib import Path

from PIL import Image

TEX = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures"


def ramp(swatches):
    return [tuple(bytes.fromhex(s)) + (255,) for s in swatches.split()]


# Dark to light: outline, core shade, shade, body, lit, bright, gloss
DATE = ramp("260f18 43181d 65281e 8a3d1f ae5a26 d48a3e ffd598")
STALK = ramp("5c2f16 9c541c d08328 f0b04a")


def date(img, cx, cy, half_length, half_width, degrees, shade=0):
    """One date: a blunt oval along an axis (degrees from straight down, positive leans right), stem end up. The skin is
    lit as a rounded body in flat bands, with long wrinkles a step darker and one glossy streak. shade darkens a back one."""
    a = math.radians(degrees)
    axis, side = (math.sin(a), math.cos(a)), (math.cos(a), -math.sin(a))

    def place(x, y):
        dx, dy = x + 0.5 - cx, y + 0.5 - cy
        return (dx * axis[0] + dy * axis[1]) / half_length, (dx * side[0] + dy * side[1]) / half_width

    def inside(x, y):
        u, v = place(x, y)
        return abs(u) ** 2.5 + abs(v) ** 2.2 <= 1

    for y in range(32):
        for x in range(32):
            if not inside(x, y):
                continue
            u, v = place(x, y)
            edge = [d for d in ((-1, 0), (0, -1), (1, 0), (0, 1)) if not inside(x + d[0], y + d[1])]
            if edge:
                level = 0
            else:
                # The body's normal: across and along the date, then the light from the top left and the front
                n = (side[0] * v + axis[0] * u ** 3, side[1] * v + axis[1] * u ** 3)
                light = -0.62 * n[0] - 0.62 * n[1] + 0.42 * math.sqrt(max(0, 1 - v * v))
                level = 1 + sum(light > t for t in (-0.38, -0.02, 0.3, 0.58))
                bend = v + 0.1 * math.sin(u * 4)
                if level > 1 and (abs(bend - 0.3) < 0.55 / half_width and -0.5 < u < 0.75
                                  or abs(bend + 0.2) < 0.45 / half_width and -0.1 < u < 0.6):
                    level -= 1
                if light > 0.6 and -0.6 < u < 0.05 and abs(v + 0.5) < 0.75 / half_width:
                    level = 6
            img.putpixel((x, y), DATE[max(0, level - shade) if level else 0])


def item():
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    # The stalk: a cut end at the top, then a strand to each date
    for x, y, c in ((17, 1, 2), (18, 1, 3), (17, 2, 1), (18, 2, 2), (19, 2, 0), (16, 3, 2), (17, 3, 2), (18, 3, 0),
                    (16, 4, 3), (17, 4, 1), (15, 5, 3), (16, 5, 2), (17, 5, 1),
                    (14, 6, 3), (15, 6, 2), (16, 6, 1), (17, 6, 2), (18, 6, 1),
                    (12, 7, 3), (13, 7, 2), (14, 7, 1), (16, 7, 1), (18, 7, 2), (19, 7, 1), (20, 7, 1),
                    (11, 8, 2), (12, 8, 1), (16, 8, 1), (16, 9, 1), (20, 8, 2), (21, 8, 1), (10, 9, 2), (11, 9, 1), (21, 9, 2), (22, 9, 1)):
        img.putpixel((x, y), STALK[c])
    date(img, 23.6, 16.6, 8.4, 5.2, 24, shade=1)
    date(img, 8.6, 17.0, 8.8, 5.4, -22)
    date(img, 16.4, 20.6, 10.0, 6.2, 3)
    # The stem caps
    for left, top in ((9, 8), (19, 8), (14, 10)):
        for dx, dy, c in ((1, 0, 3), (2, 0, 2), (0, 1, 2), (1, 1, 2), (2, 1, 1), (3, 1, 1), (0, 2, 1), (3, 2, 0)):
            img.putpixel((left + dx, top + dy), STALK[c])
    return img


# A cluster's date, stem end up: ramp indices, '.' is open
SMALL = (".00.",
         "0540",
         "0643",
         "0432",
         "0321",
         ".10.")


def hanging():
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    for y in range(0, 13):
        img.putpixel((15, y), STALK[3 if y % 4 else 2])
        img.putpixel((16, y), STALK[1 if y % 4 else 0])
    # The strands that fan out over the cluster's shoulders
    for side, near in ((-1, 15), (1, 16)):
        for step, (dx, y) in enumerate(((1, 5), (2, 6), (3, 6), (4, 7), (5, 8), (6, 9), (6, 10), (1, 8), (2, 9), (3, 10))):
            img.putpixel((near + side * dx, y), STALK[(2 if side < 0 else 1) if step % 3 else 3 if side < 0 else 2])
    # The heart of the cluster is in shade, so no light shows between the dates
    for y in range(12, 25):
        for x in range(10 + max(0, y - 17) // 2, 22 - max(0, y - 17) // 2):
            img.putpixel((x, y), DATE[1 if (x + y) % 5 else 0])
    # Rows from the back to the front, each overlapping the one above it: (x, y, shade)
    for x, y, shade in ((8, 9, 1), (20, 9, 2), (12, 8, 1), (16, 8, 1),
                        (6, 13, 0), (22, 13, 1), (10, 12, 0), (18, 12, 1), (14, 11, 0),
                        (7, 17, 0), (21, 17, 1), (12, 16, 0), (16, 16, 0),
                        (9, 21, 0), (18, 21, 1), (14, 20, 0), (11, 24, 0), (16, 24, 0), (14, 26, 0)):
        for dy, row in enumerate(SMALL):
            for dx, c in enumerate(row):
                if c != ".":
                    img.putpixel((x + dx, y + dy), DATE[max(0, int(c) - shade) if c != "0" else 0])
    # Strands that run down over the fruit and hold it
    for x, y, c in ((12, 9, 3), (11, 10, 3), (11, 11, 2), (10, 12, 2), (10, 13, 1), (15, 8, 3), (15, 9, 2), (14, 10, 2),
                    (19, 9, 2), (20, 10, 2), (20, 11, 1), (21, 12, 1), (21, 13, 1), (17, 9, 2), (17, 10, 1), (18, 11, 1),
                    (13, 15, 2), (13, 16, 1), (18, 15, 1), (18, 16, 1)):
        img.putpixel((x, y), STALK[c])
    return img


def main():
    stale = 0
    for path, img in ((TEX / "items" / "date.png", item()), (TEX / "blocks" / "hanging_dates.png", hanging())):
        png = io.BytesIO()
        img.save(png, "PNG")
        if "--check" in sys.argv:
            same = path.exists() and path.read_bytes() == png.getvalue()
            stale += not same
            print("%s: %s" % (path.name, "ok" if same else "differs"))
        else:
            path.write_bytes(png.getvalue())
            print("%s: %d colors" % (path.name, len([c for _, c in img.getcolors() if c[3]])))
    return 1 if stale else 0


if __name__ == "__main__":
    sys.exit(main())
