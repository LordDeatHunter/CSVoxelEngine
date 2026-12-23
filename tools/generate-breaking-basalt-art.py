"""Placeholder tiles for the two warning stages of the volcano arena's breaking deck (USER_TODO.md).

cracking_basalt: the cobbled basalt tile with thin dull-red cracks (the heat under it showing through).
breaking_basalt: the same cracks wide and bright, with an emissive mask so they glow.
Colors are the lava tile's palette. Run from the repo root:

    python -I tools/generate-breaking-basalt-art.py
"""
from PIL import Image

BLOCKS = "OpenGLTest/assets/textures/blocks/"
EMISSIVE = "OpenGLTest/assets/textures/blocks_emissive/"
DULL = (0x9D, 0x33, 0x20, 255)
DEEP = (0x60, 0x50, 0x50, 255)
HOT = (0xF9, 0x8A, 0x14, 255)
CORE = (0xFF, 0xC9, 0x28, 255)
RIM = (0xC7, 0x56, 0x24, 255)

# The cracks: polylines over the 32x32 tile, leaving its edges where neighbors continue them
CRACKS = [
    [(0, 9), (5, 11), (9, 10), (13, 15), (18, 16), (22, 21), (27, 20), (31, 23)],
    [(13, 15), (11, 20), (13, 25), (10, 31)],
    [(18, 16), (20, 10), (24, 7), (25, 0)],
    [(5, 11), (4, 5), (7, 0)],
    [(22, 21), (24, 27), (22, 31)],
]


def line(points):
    cells = []
    for (x0, y0), (x1, y1) in zip(points, points[1:]):
        steps = max(abs(x1 - x0), abs(y1 - y0))
        for i in range(steps + 1):
            cells.append((round(x0 + (x1 - x0) * i / steps), round(y0 + (y1 - y0) * i / steps)))
    return cells


def main():
    base = Image.open(BLOCKS + "cobbled_basalt.png").convert("RGBA")
    cracked = base.copy()
    breaking = base.copy()
    mask = Image.new("RGBA", base.size, (0, 0, 0, 255))
    for index, crack in enumerate(CRACKS):
        for step, (x, y) in enumerate(line(crack)):
            cracked.putpixel((x, y), DULL if (step + index) % 5 else DEEP)
            # The wide stage: a rim either side of a hot line, its core brightest in runs
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nx, ny = x + dx, y + dy
                if 0 <= nx < 32 and 0 <= ny < 32 and breaking.getpixel((nx, ny)) not in (HOT, CORE):
                    breaking.putpixel((nx, ny), RIM)
                    mask.putpixel((nx, ny), (255, 255, 255, 255))
            breaking.putpixel((x, y), CORE if (step + index * 3) % 7 < 3 else HOT)
            mask.putpixel((x, y), (255, 255, 255, 255))
    cracked.save(BLOCKS + "cracking_basalt.png")
    breaking.save(BLOCKS + "breaking_basalt.png")
    mask.save(EMISSIVE + "breaking_basalt.png")


main()
