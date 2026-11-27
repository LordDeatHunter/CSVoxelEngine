"""Placeholder art for the magic stalk and the magic bean (see USER_TODO.md, "Magic stalk").

Writes, under OpenGLTest/assets/textures/:
  blocks/magic_stalk_log_side.png  vertical green fibers, a 4-step ramp
  blocks/magic_stalk_log_top.png   rings round a pale core
  blocks/magic_stalk_leaves.png    broad leaves with cutout gaps (also the spiral's pad block)
  items/magic_bean.png             a violet bean with a gold glint
All 32x32 RGBA, small fixed palettes, no blends or per-texel jitter. Run from the repo root:
  python tools/generate-magic-stalk-art.py
Delete this script once real art replaces its output.
"""
from PIL import Image

ROOT = "OpenGLTest/assets/textures/"
GREEN = [(0x24, 0x4A, 0x16), (0x3C, 0x7A, 0x22), (0x5E, 0xA8, 0x30), (0x92, 0xD4, 0x4C)]
CORE = (0xD2, 0xEE, 0x86)
CLEAR = (0, 0, 0, 0)


def save(img, path):
    img.save(ROOT + path)
    colors = {c for _, c in img.getcolors(1024) if c[3] > 0}
    print(f"{path}: {len(colors)} colors")


def log_side():
    img = Image.new("RGBA", (32, 32))
    # fiber widths across the tile, each a ramp index; a few highlight dashes break the stripes
    fibers = [1, 1, 2, 2, 3, 2, 1, 0, 1, 2, 2, 3, 3, 2, 1, 1, 0, 1, 2, 3, 2, 2, 1, 0, 1, 1, 2, 3, 2, 1, 1, 0]
    for x in range(32):
        for y in range(32):
            shade = fibers[x]
            if (x * 7 + y * 3) % 23 == 0 and shade < 3:
                shade += 1
            if (x * 5 + y * 11) % 29 == 0 and shade > 0:
                shade -= 1
            img.putpixel((x, y), GREEN[shade] + (255,))
    save(img, "blocks/magic_stalk_log_side.png")


def log_top():
    img = Image.new("RGBA", (32, 32))
    for x in range(32):
        for y in range(32):
            d = max(abs(x - 15.5), abs(y - 15.5))
            ring = int(d) // 3
            color = CORE if d < 4 else GREEN[[2, 1, 2, 3, 2, 0][ring % 6]]
            if d >= 14.5:
                color = GREEN[0]
            img.putpixel((x, y), color + (255,))
    save(img, "blocks/magic_stalk_log_top.png")


def leaves():
    img = Image.new("RGBA", (32, 32), CLEAR)
    # broad leaves: diamonds centered on a lattice, a midrib in the light step
    centers = [(8, 8), (24, 8), (16, 16), (8, 24), (24, 24), (0, 16), (32, 16), (16, 0), (16, 32)]
    for x in range(32):
        for y in range(32):
            best = None
            for cx, cy in centers:
                d = abs(x - cx) + abs(y - cy)
                if d <= 8 and (best is None or d < best[0]):
                    best = (d, cx, cy)
            if best is None:
                continue
            d, cx, cy = best
            if x == cx or y == cy:
                color = GREEN[3]
            elif d >= 7:
                color = GREEN[0]
            elif (x + y) % 2 == 0 and d >= 5:
                color = GREEN[1]
            else:
                color = GREEN[2]
            img.putpixel((x % 32, y % 32), color + (255,))
    save(img, "blocks/magic_stalk_leaves.png")


def bean():
    violet = [(0x1E, 0x0F, 0x33), (0x4A, 0x24, 0x7A), (0x75, 0x40, 0xB8), (0xA8, 0x78, 0xE8)]
    gold = (0xF2, 0xD4, 0x5C)
    img = Image.new("RGBA", (32, 32), CLEAR)
    # a kidney: an ellipse with a notch bitten out of its upper side
    for x in range(32):
        for y in range(32):
            ex = (x - 15.5) / 11.0
            ey = (y - 16.5) / 7.5
            inside = ex * ex + ey * ey <= 1.0
            nx = (x - 15.5) / 4.0
            ny = (y - 8.0) / 3.5
            if not inside or nx * nx + ny * ny <= 1.0:
                continue
            edge = ex * ex + ey * ey > 0.72
            if edge:
                color = violet[0]
            elif ey < -0.1 and ex < 0.2:
                color = violet[3]
            elif ey > 0.35:
                color = violet[1]
            else:
                color = violet[2]
            img.putpixel((x, y), color + (255,))
    for (x, y) in [(10, 13), (11, 13), (10, 14), (22, 18), (21, 19)]:
        img.putpixel((x, y), gold + (255,))
    save(img, "items/magic_bean.png")


log_side()
log_top()
leaves()
bean()
