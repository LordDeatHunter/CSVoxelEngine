"""Placeholder map icon of a tamed animal: ui/map/tamed.png, 32x32, a rose paw print in a dark outline (it must read at half
size on snow, sand and grass alike). Light from the top left, no blends.

Deterministic. Run from the repo root: python tools/generate-tamed-map-icon.py (--check compares). Replace with
hand-drawn art, then delete this script (USER_TODO.md).
"""
import io
import sys
from pathlib import Path

from PIL import Image

TARGET = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "ui" / "map" / "tamed.png"
OUTLINE, DARK, MID, LIGHT, SHINE = ((62, 20, 38), (172, 52, 92), (226, 88, 128), (250, 140, 168), (255, 206, 216))
# Each pad: center, half width, half height, in texels
TOES = [(6.0, 13.5, 3.2, 4.2), (12.0, 7.0, 3.2, 4.6), (20.0, 7.0, 3.2, 4.6), (26.0, 13.5, 3.2, 4.2)]
HEEL = [(16.0, 20.0, 6.0, 5.0), (12.0, 23.0, 5.0, 4.4), (20.0, 23.0, 5.0, 4.4)]


def inside(pad, x, y, grow=0.0):
    cx, cy, rx, ry = pad
    return ((x + 0.5 - cx) / (rx + grow)) ** 2 + ((y + 0.5 - cy) / (ry + grow)) ** 2 <= 1.0


def shade(pads, x, y):
    # How far down and right the texel lies in its pad picks the step
    cx = sum(p[0] for p in pads) / len(pads)
    cy = sum(p[1] for p in pads) / len(pads)
    reach = max(p[3] for p in pads) + (abs(pads[-1][0] - cx) if len(pads) > 1 else 0.0)
    t = ((x + 0.5 - cx) * 0.6 + (y + 0.5 - cy)) / reach
    return SHINE if t < -0.75 else LIGHT if t < -0.3 else MID if t < 0.45 else DARK


def main():
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    groups = [[toe] for toe in TOES] + [HEEL]
    for y in range(32):
        for x in range(32):
            if any(inside(p, x, y, 1.6) for g in groups for p in g):
                img.putpixel((x, y), OUTLINE + (255,))
    for g in groups:
        for y in range(32):
            for x in range(32):
                if any(inside(p, x, y) for p in g):
                    img.putpixel((x, y), shade(g, x, y) + (255,))
    png = io.BytesIO()
    img.save(png, "PNG")
    if "--check" in sys.argv:
        same = TARGET.exists() and TARGET.read_bytes() == png.getvalue()
        print("%s: %s" % (TARGET.name, "ok" if same else "differs"))
        return 0 if same else 1
    TARGET.write_bytes(png.getvalue())
    print("%s: %d colors" % (TARGET.name, len([c for _, c in img.getcolors() if c[3]])))
    return 0


if __name__ == "__main__":
    sys.exit(main())
