"""Placeholder art for the wooden bucket (USER_TODO.md, "Wooden bucket").

Writes two 32x32 item sprites by recoloring the iron ones (read, never written) to the plank sprite's browns, with
stave seams, two vine hoops and a vine handle:
  items/wooden_bucket.png        from bucket.png
  items/wooden_water_bucket.png  from water_bucket.png

Run from the repo root: python tools/generate-wooden-bucket-art.py (--check compares instead of writing)
"""
import sys
from PIL import Image, ImageChops

ITEMS = "OpenGLTest/assets/textures/items/"

# The iron's gray ramp to the plank's browns, and the leather grip to vine
SWAP = {
    (32, 32, 32): (48, 32, 20),
    (60, 60, 60): (88, 62, 39),
    (76, 76, 76): (105, 76, 48),
    (97, 97, 97): (139, 104, 64),
    (125, 125, 125): (158, 121, 76),
    (161, 161, 161): (184, 145, 94),
    (99, 74, 51): (52, 84, 38),
    (113, 87, 60): (70, 108, 48),
    (127, 97, 67): (92, 134, 60),
}
WALL = [(105, 76, 48), (139, 104, 64), (158, 121, 76), (184, 145, 94)]
SEAM = (88, 62, 39)
HOOP = {(105, 76, 48): (52, 84, 38), (139, 104, 64): (70, 108, 48), (158, 121, 76): (92, 134, 60),
        (184, 145, 94): (92, 134, 60), SEAM: (52, 84, 38)}
SEAM_COLUMNS = (11, 15, 20)
HOOP_ROWS = (19, 25)
BODY_TOP = 16


def wooden(source):
    src = Image.open(ITEMS + source).convert("RGBA")
    img = Image.new("RGBA", src.size)
    for y in range(src.height):
        for x in range(src.width):
            r, g, b, a = src.getpixel((x, y))
            if a == 0:
                continue
            color = SWAP.get((r, g, b), (r, g, b))
            if y >= BODY_TOP and color in WALL and x in SEAM_COLUMNS:
                color = SEAM
            if y in HOOP_ROWS:
                color = HOOP.get(color, color)
            img.putpixel((x, y), color + (a,))
    return img


def main():
    stale = False
    for source, target in (("bucket.png", "wooden_bucket.png"), ("water_bucket.png", "wooden_water_bucket.png")):
        img = wooden(source)
        if "--check" not in sys.argv:
            img.save(ITEMS + target)
        elif ImageChops.difference(img, Image.open(ITEMS + target).convert("RGBA")).getbbox():
            print("differs:", target)
            stale = True
    sys.exit(1 if stale else 0)


if __name__ == "__main__":
    main()
