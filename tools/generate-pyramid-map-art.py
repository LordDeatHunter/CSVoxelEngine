"""Placeholder art for the pyramid map (logged in USER_TODO.md; replace the PNG, then delete this script).

Writes one 32x32 sprite:
  OpenGLTest/assets/textures/items/pyramid_map.png  the item: the tower map's parchment (read from items/tower_map.png,
                                                    so the maps share a sheet), its tower and X scrubbed off, a stepped
                                                    pyramid drawn over the middle in the map pin's sandstone ramps
                                                    (ui/map/pyramid.png) with a dark doorway, and the tower map's red X
                                                    marking the door
The map pin is the pyramid icon the discovered pyramids already use (tools/generate-pyramid-map-icon.py).

Limited palette, hard pixels, no blends. Run from the repo root:  python tools/generate-pyramid-map-art.py [--check]
--check only compares the file on disk with what the script would write.
"""
import sys
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
TEXTURES = ROOT / "OpenGLTest" / "assets" / "textures"

CLEAR = (0, 0, 0, 0)
# The pyramid pin's palette (generate-pyramid-map-icon.py)
OUTLINE = (52, 34, 20, 255)
LIT = [(236, 204, 140, 255), (214, 178, 112, 255)]
SHADE = [(178, 136, 80, 255), (150, 110, 62, 255)]
DOOR = (40, 26, 16, 255)
# The tower map's red X, light to dark
RED = [(216, 32, 53, 255), (177, 26, 57, 255), (138, 20, 55, 255), (99, 15, 47, 255)]
PARCHMENT = {(226, 204, 150, 255), (192, 169, 122, 255), (159, 134, 95, 255), (134, 108, 74, 255), (117, 90, 61, 255)}
PARCHMENT_FILL = (192, 169, 122, 255)


def item_sprite():
    base = Image.open(TEXTURES / "items" / "tower_map.png").convert("RGBA")
    img = base.copy()
    px = img.load()
    # The tower and the X go: every pixel that is neither parchment nor clear takes the sheet's mottle from its mirror
    # across the middle (or plain parchment where that is ink too)
    for y in range(32):
        for x in range(32):
            c = px[x, y]
            if c == CLEAR or c in PARCHMENT:
                continue
            mirror = base.getpixel((31 - x, y))
            px[x, y] = mirror if mirror in PARCHMENT else PARCHMENT_FILL

    # Four steps of three rows, each two narrower a side than the one under it, lit left and shaded right, the top row
    # of each step its lighter tread
    steps, base_y, cx = 4, 19, 16
    for k in range(steps):
        half = 8 - 2 * k
        y1 = base_y - k * 3
        for y in range(y1 - 2, y1 + 1):
            for x in range(cx - half, cx + half):
                ramp = LIT if x < cx else SHADE
                px[x, y] = ramp[0] if y == y1 - 2 else ramp[1]
    summit = base_y - steps * 3
    for x in range(cx - 1, cx + 1):
        px[x, summit] = LIT[0] if x < cx else SHADE[0]
    # The outline: every clear-of-stone pixel touching the stone
    stone = {LIT[0], LIT[1], SHADE[0], SHADE[1]}
    shape = {(x, y) for y in range(32) for x in range(32) if px[x, y] in stone}
    for y in range(32):
        for x in range(32):
            if (x, y) in shape:
                continue
            if any((x + dx, y + dy) in shape for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1))):
                px[x, y] = OUTLINE
    # The doorway at the foot
    for y in range(base_y - 3, base_y + 1):
        for x in range(cx - 1, cx + 1):
            px[x, y] = DOOR
    # The red X in front of the door, under the base's outline: each stroke pixel with a darker one to its right, so it
    # reads at the hotbar's size
    for i in range(5):
        for x in {cx - 3 + i, cx + 1 - i}:
            y = base_y + 2 + i
            px[x, y] = RED[0] if i == 2 else RED[1]
            if px[x + 1, y] not in RED:
                px[x + 1, y] = RED[2]
    return img


def main():
    check = "--check" in sys.argv[1:]
    outputs = {TEXTURES / "items" / "pyramid_map.png": item_sprite()}
    differ = False
    for path, img in outputs.items():
        if check:
            same = path.exists() and list(Image.open(path).convert("RGBA").getdata()) == list(img.getdata())
            print(f"{'same' if same else 'DIFFERS'}: {path.relative_to(ROOT)}")
            differ |= not same
        else:
            img.save(path)
            print(f"wrote {path.relative_to(ROOT)}")
    sys.exit(1 if differ else 0)


if __name__ == "__main__":
    main()
