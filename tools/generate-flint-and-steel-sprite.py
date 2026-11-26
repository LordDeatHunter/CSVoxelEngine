"""Deterministic placeholder sprites of the flint and steel (32x32 RGBA, items/):

    flint_and_steel.png  the striker over a flint chip, with sparks
    iron_striker.png     the striker alone, forged from a bloom

A C-shaped striker, in a small fixed palette (a 4-step steel ramp and the flint
sprite's own colors). Recorded in USER_TODO.md; replace with hand-drawn art and delete this script.
Run: python tools/generate-flint-and-steel-sprite.py
"""
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "items"

STEEL = [(34, 36, 42, 255), (84, 89, 100, 255), (146, 152, 166, 255), (214, 219, 228, 255)]


def flint_palette():
    flint = Image.open(ROOT / "flint.png").convert("RGBA")
    counts = {}
    fp = flint.load()
    for px in (fp[x, y] for y in range(flint.height) for x in range(flint.width)):
        if px[3] > 0:
            counts[px] = counts.get(px, 0) + 1
    shades = sorted(counts, key=lambda c: sum(c[:3]))
    # four steps from dark to light, taken from the flint sprite itself
    return [shades[round(i * (len(shades) - 1) / 3)] for i in range(4)]


def draw_striker(px):
    """A C open to the left, the grip bar across the top right."""
    for y in range(4, 20):
        for x in range(12, 30):
            inside_outer = 13 <= x <= 28 and 5 <= y <= 18
            inside_hole = 15 <= x <= 26 and 8 <= y <= 15
            if not inside_outer or inside_hole:
                continue
            if x < 15 and 8 <= y <= 15:
                continue  # the C's opening
            edge = x in (13, 28) or y in (5, 18) or (x == 14 and y in (7, 16))
            top = y <= 7
            px[x, y] = STEEL[0] if edge else STEEL[3] if top and x > 16 else STEEL[2] if top else STEEL[1]


def striker():
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    draw_striker(img.load())
    # centered on the canvas: the C spans x 13..28, y 5..18
    return img.transform((32, 32), Image.AFFINE, (1, 0, 4, 0, 1, -4), Image.NEAREST)


def main():
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    px = img.load()
    flint = flint_palette()

    # Flint chip: a faceted wedge in the lower left
    for y in range(17, 29):
        for x in range(4, 17):
            dx, dy = x - 10, y - 23
            if abs(dx) * 0.8 + abs(dy) > 6.5 or x + (28 - y) < 10:
                continue
            shade = 2 if dx + dy < -2 else 1 if dx + dy < 3 else 0
            if dx - dy == 0 or dx - dy == 1:
                shade = 3
            px[x, y] = flint[shade]
    # outline the chip in the darkest flint step
    outline = [(x, y) for y in range(32) for x in range(32) if px[x, y][3] == 0 and any(
        0 <= x + ox < 32 and 0 <= y + oy < 32 and px[x + ox, y + oy] in flint[1:]
        for ox, oy in ((1, 0), (-1, 0), (0, 1), (0, -1)))]
    for x, y in outline:
        px[x, y] = flint[0]

    draw_striker(px)

    # Two sparks off the strike
    for x, y in ((9, 13), (6, 11), (11, 10)):
        px[x, y] = (255, 214, 92, 255)

    colors = {px[x, y] for y in range(32) for x in range(32) if px[x, y][3] > 0}
    img.save(ROOT / "flint_and_steel.png")
    print(f"flint_and_steel.png: {len(colors)} colors")
    alone = striker()
    ap = alone.load()
    alone.save(ROOT / "iron_striker.png")
    print(f"iron_striker.png: {len({ap[x, y] for y in range(32) for x in range(32) if ap[x, y][3] > 0})} colors")


if __name__ == "__main__":
    main()
