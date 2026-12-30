"""Draws the silk yarns and fabrics, and the tiles the spinning wheel and the loom show them with.

Sprites (textures/items/materials): spider_yarn, royal_yarn (thread on a wooden spool), spider_fabric, royal_fabric (the plain
fabric's folds in the silk's colors, a web and a damask woven in). Tiles (textures/blocks/stations): cloud_lint, spider_lint,
royal_lint, and <spider|royal>_yarn_warp and _cloth, recolored from the cotton ones. Colors come from the silk sprites.
"""
import math
import os

from PIL import Image

ROOT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "OpenGLTest", "assets", "textures")
ITEMS, TILES = os.path.join(ROOT, "items", "materials"), os.path.join(ROOT, "blocks", "stations")

# Dark to light
SILK = {
    "spider": [(51, 47, 69), (104, 103, 128), (133, 139, 162), (167, 178, 198), (198, 209, 223), (228, 234, 240)],
    "royal": [(48, 32, 63), (106, 67, 134), (134, 92, 177), (159, 120, 200), (192, 150, 225), (225, 194, 247)],
}
CLOUD = [(133, 147, 186), (169, 183, 214), (201, 213, 234), (227, 235, 246), (248, 250, 253)]
COTTON = [(124, 100, 72), (164, 138, 102), (194, 171, 132), (216, 197, 160), (233, 219, 189), (246, 237, 216)]
LINT = [(166, 168, 173), (198, 200, 201), (223, 224, 220), (239, 240, 234), (251, 251, 246)]
WOOD = [(56, 38, 25), (88, 62, 39), (123, 91, 57), (158, 121, 76), (184, 145, 94)]


def load(folder, name):
    return Image.open(os.path.join(folder, name + ".png")).convert("RGBA")


def save(img, folder, name):
    img.save(os.path.join(folder, name + ".png"))


def recolor(img, ramp, to):
    out = img.copy()
    swap = dict(zip(ramp, to))
    for y in range(img.height):
        for x in range(img.width):
            r, g, b, a = img.getpixel((x, y))
            if a:
                out.putpixel((x, y), (*swap[(r, g, b)], a))
    return out


def outline(img, color):
    """One texel of outline inside the silhouette's edge."""
    edge = [(x, y) for y in range(32) for x in range(32) if img.getpixel((x, y))[3]
            and any(not (0 <= x + i < 32 and 0 <= y + j < 32) or not img.getpixel((x + i, y + j))[3]
                    for i, j in ((1, 0), (-1, 0), (0, 1), (0, -1)))]
    for x, y in edge:
        img.putpixel((x, y), (*color(x, y), 255))


def spool(ramp):
    """Thread wound on a spool: two turned flanges, a belly of slanting turns lit from the upper left, a loose end."""
    img = Image.new("RGBA", (32, 32))
    cx = 15.0

    def flange(cy, rx, ry, depth, top):
        for y in range(32):
            for x in range(32):
                dx = (x - cx) / rx
                if abs(dx) > 1:
                    continue
                bow = ry * math.sqrt(1 - dx * dx)
                if cy - bow <= y <= cy + bow:
                    ring = math.hypot(dx, (y - cy) / ry)
                    shade = (1 if ring < 0.32 else 4 if dx + (y - cy) / ry < -0.35 else 3) if top else 3
                    img.putpixel((x, y), (*WOOD[shade], 255))
                elif cy + bow < y <= cy + bow + depth:
                    img.putpixel((x, y), (*WOOD[3 if dx < -0.35 else 2 if dx < 0.45 else 1], 255))

    flange(25, 10.5, 3.2, 2.5, False)
    for y in range(8, 26):
        t = (y - 16.5) / 8.5
        half = 7.6 + 1.9 * math.sqrt(max(0.0, 1 - t * t))
        for x in range(32):
            dx = (x - cx) / half
            if abs(dx) > 1:
                continue
            # The turns sag round the front; every third row is the groove between two
            turn = y + 2.2 * dx * dx * -1 + 0.22 * (x - cx)
            row = int(math.floor(turn)) % 3
            lit = 3.6 - 2.6 * max(0.0, dx + 0.25) - 0.9 * max(0.0, -dx - 0.55) - 0.7 * max(0.0, t)
            shade = lit + (0.9 if row == 1 else 0.0 if row == 0 else -1.1)
            if row == 1 and -0.62 < dx < -0.2 and -0.7 < t < 0.45:
                shade = 5
            img.putpixel((x, y), (*ramp[max(1, min(5, round(shade)))], 255))
    flange(6, 10.0, 3.4, 2.0, True)
    outline(img, lambda x, y: WOOD[0] if img.getpixel((x, y))[:3] in WOOD else ramp[0])
    # The loose end
    for i, (x, y) in enumerate([(25, 19), (26, 20), (27, 21), (27, 22), (27, 23), (28, 24), (29, 24), (30, 23)]):
        img.putpixel((x, y), (*ramp[4 if i % 3 else 5], 255))
        for ox, oy in ((1, 0), (0, 1), (-1, 0), (0, -1)):
            if 0 <= x + ox < 32 and not img.getpixel((x + ox, y + oy))[3]:
                img.putpixel((x + ox, y + oy), (*ramp[0], 255))
    for x, y in [(25, 19), (26, 20), (27, 21), (27, 22), (27, 23), (28, 24), (29, 24), (30, 23)]:
        img.putpixel((x, y), (*ramp[4], 255))
    return img


def fabric(ramp, motif):
    """The plain fabric's folds in the silk's colors, with a motif woven into the top fold (an isometric diamond)."""
    img = recolor(load(ITEMS, "fabric"), COTTON, ramp)
    for (u, v), step in motif.items():
        x, y = 15.5 + (u - v), 11.5 + (u + v) / 2
        for px in (int(math.floor(x)), int(math.floor(x)) + 1):
            p = (px, int(round(y)))
            if img.getpixel(p)[3] and img.getpixel(p)[:3] != ramp[0]:
                img.putpixel(p, (*ramp[step], 255))
    return img


def webbed(img, ramp):
    """A web on the top fold: four spokes and a ring that runs parallel to the fold's edges, a texel thin."""
    spots = {(x, 11) for x in range(7, 25)} | {(15, y) for y in range(6, 17)}
    for x in range(9, 22):
        rise = 3 - (abs(x - 15) + 1) // 2
        spots |= {(x, 11 - rise), (x, 11 + rise)}
    for p in spots:
        if img.getpixel(p)[3] and img.getpixel(p)[:3] != ramp[0]:
            img.putpixel(p, (*ramp[2], 255))
    return img


def damask():
    dots = {}
    for i in range(-5, 6):
        for j in range(-5, 6):
            d = abs(i) + abs(j)
            if max(abs(i), abs(j)) == 5:
                dots[(i, j)] = 1
            elif d == 3 or d == 0:
                dots[(i, j)] = 2
            elif d == 1:
                dots[(i, j)] = 5
    return dots


def strands(ramp, sway):
    """A hank of silk: long strands side by side that lean together, tileable on both axes."""
    img = Image.new("RGBA", (32, 32))
    across = [3, 4, 5, 4, 2, 3, 4, 3, 1, 3, 4, 5, 3, 2, 4, 3]
    for y in range(32):
        lean = round(sway * math.sin(y * math.tau / 32))
        for x in range(32):
            col = (x + lean) % 16
            shade = across[col]
            # A slow gleam runs over the strands, a step up or down for a stretch of each
            gleam = math.sin(y * math.tau / 32 * 2 + col * math.tau / 16 * 2)
            shade += 1 if gleam > 0.75 else -1 if gleam < -0.8 else 0
            img.putpixel((x, y), (*ramp[max(1, min(5, shade))], 255))
    return img


for name, ramp in SILK.items():
    save(spool(ramp), ITEMS, f"{name}_yarn")
    cloth = webbed(fabric(ramp, {}), ramp) if name == "spider" else fabric(ramp, damask())
    save(cloth, ITEMS, f"{name}_fabric")
    save(strands(ramp, 2), TILES, f"{name}_lint")
    save(recolor(load(TILES, "yarn_warp"), COTTON, ramp), TILES, f"{name}_yarn_warp")
    save(recolor(load(TILES, "woven_cloth"), COTTON, ramp), TILES, f"{name}_cloth")
save(recolor(load(TILES, "cotton_lint"), LINT, CLOUD), TILES, "cloud_lint")
