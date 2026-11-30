"""Deterministic placeholder sprite of the slingshot (32x32 RGBA): textures/items/slingshot.png.

A forked branch drawn as three thick strokes (the handle and two arms out to the prong tips at texels (8, 4) and (24, 4),
where slingshot.json's bow.string.top and bottom name the band ends) with a leather wrap on the handle. Each stroke is
shaded across its width (lit edge, body, shaded edge) and the whole outlined in the darkest step: the wood steps are taken
from bow.png's own colors at fixed luminance quantiles, the wrap from leather.png's, so the sprite has a handful of
colors (the script prints the count) and no blends. The bands are drawn by code, so none are painted. Recorded in USER_TODO.md; replace with hand-drawn art (keep the
prong tips where slingshot.json names them) and delete this script.
Run: python tools/generate-slingshot-sprite.py
"""
from pathlib import Path

from PIL import Image

ITEMS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "items"
SIZE = 32

# (from, to) of each stroke, texel centers; the prong tips end the arms
HANDLE = ((16.0, 30.0), (16.0, 17.0))
LEFT_ARM = ((16.0, 18.0), (8.0, 4.0))
RIGHT_ARM = ((16.0, 18.0), (24.0, 4.0))
HALF_WIDTH = 1.6
WRAP_ROWS = range(21, 28)


def luminance(c):
    return 0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2]


def steps(path, quantiles):
    img = Image.open(path).convert("RGBA")
    px = img.load()
    texels = sorted((px[x, y] for y in range(img.height) for x in range(img.width) if px[x, y][3] > 0), key=luminance)
    return [texels[min(len(texels) - 1, int(q * len(texels)))][:3] + (255,) for q in quantiles]


def across(p, a, b):
    """The signed distance of p across segment a-b (negative on the lit, upper-left side), or None off its ends."""
    ax, ay = a
    bx, by = b
    dx, dy = bx - ax, by - ay
    length2 = dx * dx + dy * dy
    t = ((p[0] - ax) * dx + (p[1] - ay) * dy) / length2
    if t < -0.15 or t > 1.15:
        return None
    nx, ny = -dy, dx
    norm = (nx * nx + ny * ny) ** 0.5
    side = ((p[0] - ax) * nx + (p[1] - ay) * ny) / norm
    # Point the normal toward the upper-left light
    if nx + ny > 0:
        side = -side
    return side


def main():
    outline, shade, body, light = steps(ITEMS / "bow.png", (0.05, 0.3, 0.6, 0.9))
    wrap_dark, wrap, wrap_light = steps(ITEMS / "leather.png", (0.15, 0.5, 0.85))
    img = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    px = img.load()
    filled = set()
    for y in range(SIZE):
        for x in range(SIZE):
            best = None
            for a, b in (HANDLE, LEFT_ARM, RIGHT_ARM):
                d = across((x, y), a, b)
                if d is not None and abs(d) <= HALF_WIDTH and (best is None or abs(d) < abs(best)):
                    best = d
            if best is None:
                continue
            wrapped = x in range(14, 19) and y in WRAP_ROWS
            if best < -0.6:
                px[x, y] = wrap_light if wrapped else light
            elif best > 0.6:
                px[x, y] = wrap_dark if wrapped else shade
            else:
                px[x, y] = wrap if wrapped else body
            filled.add((x, y))
    # The wrap's lashing: every other row a shade darker
    for (x, y) in filled:
        if x in range(14, 19) and y in WRAP_ROWS and y % 2 == 0 and px[x, y] == wrap:
            px[x, y] = wrap_dark
    for y in range(SIZE):
        for x in range(SIZE):
            if (x, y) in filled:
                continue
            if any((x + dx, y + dy) in filled for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                px[x, y] = outline
    img.save(ITEMS / "slingshot.png")
    colors = {px[x, y] for y in range(SIZE) for x in range(SIZE) if px[x, y][3] > 0}
    print(f"slingshot.png: {len(colors)} colors")


if __name__ == "__main__":
    main()
