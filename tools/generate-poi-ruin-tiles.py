"""Placeholder tiles for the places of interest: blocks/bone_block.png, tattered_canvas.png, goblin_bedroll.png and
chieftain_bedroll.png (32x32, opaque).

Single-texel detail, a few well-separated shades per hue (the oak planks / tower altar top style). Deterministic.
Run from the repo root: python tools/generate-poi-ruin-tiles.py. Replace with hand-drawn art, then delete this
script (USER_TODO.md).
"""
import random
from PIL import Image

SIZE = 32
OUT = "OpenGLTest/assets/textures/blocks/"

# Old bone: shadow to highlight, five steps
BONE = [(92, 78, 58), (148, 132, 100), (194, 180, 146), (222, 212, 182), (244, 238, 216)]
# Weathered canvas: five steps of tan, plus a faded rust patch (three steps)
CANVAS = [(92, 70, 44), (138, 108, 70), (176, 146, 102), (206, 180, 132), (230, 210, 164)]
RUST = [(104, 50, 36), (148, 74, 52), (182, 104, 74)]


def save(img, name):
    img.save(OUT + name)
    print(f"{name}: {len(set(img.get_flattened_data()))} colors")


def bone():
    """Two bone shafts lying across the face, each shaded round (lit top, shadowed bottom), split by a dark seam,
    with lengthwise grain, a few hairline cracks and worn pits."""
    rng = random.Random(0xB0E5)
    img = Image.new("RGB", (SIZE, SIZE))
    # Row shade of one 16-row shaft: seam, shadowed underside, body, lit top
    shaft = [0, 2, 4, 4, 3, 3, 3, 3, 3, 3, 3, 2, 2, 2, 1, 1]
    for y in range(SIZE):
        for x in range(SIZE):
            img.putpixel((x, y), BONE[shaft[y % 16]])
    # Grain: short runs one shade down inside the bodies
    for _ in range(46):
        y = rng.randrange(SIZE)
        base = shaft[y % 16]
        if base < 2:
            continue
        x = rng.randrange(SIZE)
        for dx in range(rng.randint(3, 7)):
            img.putpixel(((x + dx) % SIZE, y), BONE[base - 1])
    # Highlight flecks on the lit rows
    for _ in range(18):
        y = rng.choice([r for r in range(SIZE) if shaft[r % 16] == 3])
        img.putpixel((rng.randrange(SIZE), y), BONE[4])
    # Hairline cracks: a stepped dark line a few texels long
    for _ in range(4):
        x, y = rng.randrange(SIZE), rng.choice([4, 6, 8, 20, 22, 24])
        for _ in range(rng.randint(4, 7)):
            img.putpixel((x % SIZE, y), BONE[0])
            x += 1
            y += rng.choice([-1, 0, 0, 1])
            y = max(2, min(SIZE - 3, y))
    # Worn pits
    for _ in range(8):
        y = rng.choice([r for r in range(SIZE) if shaft[r % 16] in (3, 4)])
        img.putpixel((rng.randrange(SIZE), y), BONE[1])
    save(img, "bone_block.png")


def canvas():
    """Woven canvas: weft rows of two separated shades, warp ticks, a water stain and a stitched rust patch."""
    rng = random.Random(0xCA57)
    img = Image.new("RGB", (SIZE, SIZE))
    for y in range(SIZE):
        for x in range(SIZE):
            shade = 3 if y % 2 == 0 else 2
            if y % 2 == 1 and x % 4 == (y // 2) % 4:
                shade = 1
            if y % 2 == 0 and (x * 7 + y * 3) % 11 == 0:
                shade = 4
            img.putpixel((x, y), CANVAS[shade])
    # A water stain: a blob shifted one shade down, darker at its rim
    cx, cy = 22, 9
    for y in range(SIZE):
        for x in range(SIZE):
            d = ((x - cx) ** 2 + ((y - cy) * 1.3) ** 2) ** 0.5 + rng.random() * 1.2
            r, g, b = img.getpixel((x, y))
            i = CANVAS.index((r, g, b))
            if d < 5.5:
                img.putpixel((x, y), CANVAS[max(1, i - 1)])
            elif d < 6.6:
                img.putpixel((x, y), CANVAS[1])
    # The patch: rust cloth with a dark stitched border
    x0, y0, w, h = 4, 17, 11, 10
    for y in range(y0, y0 + h):
        for x in range(x0, x0 + w):
            edge = x in (x0, x0 + w - 1) or y in (y0, y0 + h - 1)
            if edge:
                img.putpixel((x, y), CANVAS[0] if (x + y) % 2 == 0 else RUST[0])
            else:
                img.putpixel((x, y), RUST[2] if y % 2 == 0 else RUST[1])
    # Frayed holes in the weave
    for _ in range(6):
        x, y = rng.randrange(SIZE), rng.randrange(SIZE)
        img.putpixel((x, y), CANVAS[0])
    save(img, "tattered_canvas.png")


bone()
canvas()

# Bedrolls: a straw-stuffed hide mat with a rolled head end; the chieftain's a dark fur with a red-dyed trim
HIDE = [(70, 46, 28), (106, 72, 44), (140, 100, 62), (172, 130, 84)]
STRAW = [(150, 118, 52), (196, 160, 74), (228, 196, 110)]
FUR = [(36, 30, 32), (62, 52, 52), (92, 80, 76), (124, 110, 102)]
TRIM = [(110, 30, 26), (168, 50, 38)]


def bedroll(name, body, edge, seed):
    rng = random.Random(seed)
    img = Image.new("RGB", (SIZE, SIZE))
    for y in range(SIZE):
        for x in range(SIZE):
            # Hair or hide grain: short vertical strokes stepped between the middle shades
            shade = 2 if (x * 3 + (y // 3) * 5) % 7 < 3 else 1
            img.putpixel((x, y), body[shade])
    for _ in range(60):
        x, y = rng.randrange(SIZE), rng.randrange(SIZE)
        for dy in range(rng.randint(2, 4)):
            img.putpixel((x, (y + dy) % SIZE), body[3] if rng.random() < 0.5 else body[0])
    # The rolled head end: the top quarter, a ridge of edge color shaded round
    for y in range(0, 8):
        for x in range(SIZE):
            ramp = [0, 1, 1, 2, 2, 1, 1, 0][y] if len(edge) >= 3 else [0, 1, 1, 1, 1, 1, 0, 0][y]
            img.putpixel((x, y), edge[min(ramp, len(edge) - 1)])
    for x in range(0, SIZE, 5):
        img.putpixel((x, 3), edge[0])
        img.putpixel((x, 4), edge[0])
    # A dark border so the mat reads as a separate piece on the floor
    for i in range(SIZE):
        for x, y in ((i, SIZE - 1), (0, i), (SIZE - 1, i)):
            img.putpixel((x, y), body[0])
    save(img, name)


bedroll("goblin_bedroll.png", HIDE, STRAW, 0xBED1)
bedroll("chieftain_bedroll.png", FUR, TRIM, 0xBED2)
