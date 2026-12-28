"""Placeholder art for the den map (logged in USER_TODO.md; replace the PNGs, then delete this script).

Writes two 32x32 sprites:
  OpenGLTest/assets/textures/ui/map/den.png         the map pin: a spider seen from above in the den emblem's purples
                                                    (ui/dungeons/spider_den.png), lit from the upper left, its legs two
                                                    pixels thick so they hold at the minimap's size, a dark plum outline
  OpenGLTest/assets/textures/items/den_map.png      the item: the tower map's parchment (read from items/tower_map.png, so
                                                    the maps share a sheet), its ink scrubbed off, a small spider and the
                                                    red X under it

Limited palette, hard pixels, no blends. Run from the repo root:  python tools/generate-den-map-art.py [--check]
--check only compares the files on disk with what the script would write.
"""
import sys
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
TEXTURES = ROOT / "OpenGLTest" / "assets" / "textures"

CLEAR = (0, 0, 0, 0)
OUTLINE = (46, 28, 54, 255)
# The spider's body, light to dark, then the mark on its back and its eyes
BODY = [(176, 138, 180, 255), (146, 108, 152, 255), (116, 82, 124, 255), (90, 62, 98, 255), (68, 46, 76, 255)]
MARK = [(206, 134, 216, 255), (164, 92, 180, 255)]
EYE = (240, 138, 72, 255)
RED = [(216, 32, 53, 255), (177, 26, 57, 255), (138, 20, 55, 255)]
PARCHMENT = {(226, 204, 150, 255), (192, 169, 122, 255), (159, 134, 95, 255), (134, 108, 74, 255), (117, 90, 61, 255)}
PARCHMENT_FILL = (192, 169, 122, 255)

# Each leg of the left side from the body out, as corner points; the right side mirrors them
PIN_LEGS = (
    ((12, 12), (7, 9), (5, 3)),
    ((11, 14), (5, 13), (2, 9)),
    ((11, 17), (5, 18), (2, 23)),
    ((12, 19), (7, 23), (6, 29)),
)
SMALL_LEGS = (
    ((13, 11), (10, 9), (10, 6)),
    ((13, 12), (9, 12), (7, 10)),
    ((13, 14), (9, 14), (7, 17)),
    ((13, 15), (10, 17), (10, 19)),
)


def line(a, b):
    """The pixels of a straight run from a to b."""
    steps = max(abs(b[0] - a[0]), abs(b[1] - a[1]))
    return [(round(a[0] + (b[0] - a[0]) * i / steps), round(a[1] + (b[1] - a[1]) * i / steps)) for i in range(steps + 1)]


def legs(corners, thick):
    """Both sides' legs: the upper leg lighter than the foot, the right side a shade darker."""
    shape = {}
    for hip, knee, foot in corners:
        for part, (a, b) in enumerate(((hip, knee), (knee, foot))):
            for x, y in line(a, b):
                for t in range(thick):
                    # Thickened under a flat run and beside a steep one
                    px, py = (x, y + t) if part == 0 else (x + t, y)
                    shape.setdefault((px, py), BODY[1 + part if t == 0 else 2 + part])
                    shape.setdefault((31 - px, py), BODY[2 + part])
    return shape


def ball(cx, cy, rx, ry):
    """An oval lit from the upper left, in clean bands."""
    shape = {}
    for y in range(32):
        for x in range(32):
            dx, dy = (x - cx) / rx, (y - cy) / ry
            if dx * dx + dy * dy > 1:
                continue
            shade = (dx * 0.6 + dy * 0.8 + 1) / 2
            shape[x, y] = BODY[0 if shade < 0.2 else 1 if shade < 0.42 else 2 if shade < 0.68 else 3 if shade < 0.88 else 4]
    return shape


def outlined(px, shape):
    for (x, y) in shape:
        for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1)):
            nx, ny = x + dx, y + dy
            if (nx, ny) not in shape and 0 <= nx < 32 and 0 <= ny < 32:
                px[nx, ny] = OUTLINE
    for at, color in shape.items():
        px[at] = color


def map_pin():
    img = Image.new("RGBA", (32, 32), CLEAR)
    px = img.load()
    outlined(px, legs(PIN_LEGS, 2))
    outlined(px, ball(15.5, 20, 6.2, 7.2))
    outlined(px, ball(15.5, 10, 4.4, 4.2))
    # The mark down its back, and four eyes
    for y, half in ((16, 1), (17, 2), (18, 1), (20, 1), (21, 2), (22, 2), (23, 1)):
        for x in range(16 - half, 16 + half):
            px[x, y] = MARK[0] if x < 16 else MARK[1]
    for x, y in ((13, 8), (18, 8), (14, 7), (17, 7)):
        px[x, y] = EYE
    return img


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
    # The legs in one-pixel ink, without an outline of their own, so they stay apart at this size
    for at in legs(SMALL_LEGS, 1):
        px[at] = BODY[4]
    outlined(px, ball(15.5, 15, 3.2, 3.8))
    outlined(px, ball(15.5, 9.5, 2.3, 2.3))
    for x, y in ((15, 14), (16, 14), (15, 16), (16, 16)):
        px[x, y] = MARK[0] if x == 15 else MARK[1]
    for x in (14, 17):
        px[x, 9] = EYE
    # The red X under it, each stroke pixel with a darker one to its right, so it reads at the hotbar's size
    for i in range(5):
        for x in {13 + i, 17 - i}:
            y = 21 + i
            px[x, y] = RED[0] if i == 2 else RED[1]
            if px[x + 1, y] not in RED:
                px[x + 1, y] = RED[2]
    return img


def main():
    check = "--check" in sys.argv[1:]
    outputs = {TEXTURES / "ui" / "map" / "den.png": map_pin(), TEXTURES / "items" / "den_map.png": item_sprite()}
    differ = False
    for path, img in outputs.items():
        if check:
            same = path.exists() and Image.open(path).convert("RGBA").tobytes() == img.tobytes()
            print(f"{'same' if same else 'DIFFERS'}: {path.relative_to(ROOT)}")
            differ |= not same
        else:
            img.save(path)
            print(f"wrote {path.relative_to(ROOT)}")
    sys.exit(1 if differ else 0)


if __name__ == "__main__":
    main()
