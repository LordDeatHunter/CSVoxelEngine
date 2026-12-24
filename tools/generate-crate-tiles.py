"""Placeholder tiles for the crates (blocks/wooden_crate, tool_crate, reinforced_crate, provision_barrel, ore_crate_*).

Run from the repo root:  python -I tools/generate-crate-tiles.py

Every tile is 32x32 and wears only shades that already exist: the browns of blocks/oak_planks.png (the boards are
that tile itself, shifted a shade for frames, battens and stains), the grays of items/iron_ingot.png for bands and
hoops, and for each ore heap the shades of that ore's own chunk sprite (items/<ore>.png). No blends, no noise.

The crate models are inset boxes, so a face crops its tile: a 14 px wide side shows columns 2..29, a 14 px tall
crate rows 4..31 (rows 4..7 the lid's edge), an ore crate's 8 px box rows 16..31. Each tile is painted for that
window and filled outside it, since the block's cube copies (break debris) show the whole tile.
"""
from PIL import Image

BLOCKS = "OpenGLTest/assets/textures/blocks/"
ITEMS = "OpenGLTest/assets/textures/items/"
N = 32


def luminance(c):
    return 0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2]


def ramp_of(path, count, opaque_only=True):
    """The `count` most used opaque shades of an image, dark to light."""
    image = Image.open(path).convert("RGBA")
    uses = {}
    for y in range(image.height):
        for x in range(image.width):
            p = image.getpixel((x, y))
            if opaque_only and p[3] < 255:
                continue
            uses[p[:3]] = uses.get(p[:3], 0) + 1
    picked = sorted(uses, key=lambda c: -uses[c])[:count]
    return sorted(picked, key=luminance)


PLANKS = Image.open(BLOCKS + "oak_planks.png").convert("RGB")
WOOD = ramp_of(BLOCKS + "oak_planks.png", 6)
IRON = ramp_of(ITEMS + "iron_ingot.png", 5)


def shade(color, steps):
    """A wood shade moved `steps` along the plank ramp."""
    index = min(range(len(WOOD)), key=lambda i: abs(luminance(WOOD[i]) - luminance(color)))
    return WOOD[max(0, min(len(WOOD) - 1, index + steps))]


def boards(steps=0, vertical=False, shift=0):
    """The oak planks tile as a pixel grid, optionally turned upright and moved along the ramp."""
    grid = [[None] * N for _ in range(N)]
    for y in range(N):
        for x in range(N):
            source = PLANKS.getpixel(((y + shift) % N, x)) if vertical else PLANKS.getpixel((x, (y + shift) % N))
            grid[y][x] = shade(source, steps)
    return grid


def rect(grid, x0, y0, x1, y1, source, edge=True):
    """Copies `source` over the inclusive box, with a dark one-texel outline."""
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            border = edge and (x in (x0, x1) or y in (y0, y1))
            grid[y][x] = WOOD[0] if border else source[y][x]


def iron_band(grid, x0, y0, x1, y1, vertical):
    """An iron strap: a lit shoulder, a broad midtone and a dark underside across its width."""
    width = (x1 - x0 if vertical else y1 - y0) + 1
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            across = (x - x0) if vertical else (y - y0)
            along = y if vertical else x
            if across == 0:
                color = IRON[3] if along % 8 < 5 else IRON[2]
            elif across == width - 1:
                color = IRON[0]
            else:
                color = IRON[2] if (along + across) % 11 else IRON[1]
            grid[y][x] = color


def rivet(grid, x, y):
    grid[y][x] = IRON[4]
    grid[y][x + 1] = IRON[3]
    grid[y + 1][x] = IRON[1]
    grid[y + 1][x + 1] = IRON[0]


def save(grid, name):
    image = Image.new("RGBA", (N, N))
    for y in range(N):
        for x in range(N):
            image.putpixel((x, y), grid[y][x] + (255,))
    image.save(BLOCKS + name + ".png")
    print(name, len({grid[y][x] for y in range(N) for x in range(N)}), "shades")


def framed(base, frame, lid):
    """A crate side: the lid's edge over a framed panel."""
    grid = [row[:] for row in base]
    rect(grid, 0, 0, 31, 7, lid)            # the lid's edge (rows 4..7 show)
    rect(grid, 0, 8, 31, 11, frame)         # top rail
    rect(grid, 0, 28, 31, 31, frame)        # bottom rail
    rect(grid, 0, 8, 5, 31, frame)          # left stile (columns 2..5 show)
    rect(grid, 26, 8, 31, 31, frame)        # right stile
    return grid


def wooden_crate():
    base = boards()
    frame = boards(-1, vertical=True)
    lid = boards(1)
    side = framed(base, boards(-1), lid)
    rect(side, 0, 8, 5, 31, frame)
    rect(side, 26, 8, 31, 31, frame)
    # The diagonal brace, bottom left to top right, four texels wide with a dark edge either side
    brace = boards(-1, shift=3)
    for y in range(12, 28):
        start = 6 + (27 - y) * 18 // 16
        for k in range(-1, 5):
            x = start + k
            if 6 <= x <= 25:
                side[y][x] = WOOD[0] if k in (-1, 4) else brace[y][x]
    save(side, "crate_wooden_side")

    front = framed(base, boards(-1), lid)
    rect(front, 0, 8, 5, 31, frame)
    rect(front, 26, 8, 31, 31, frame)
    # A burned-in "this side up" arrow on the panel
    for k in range(4):
        for x in range(15 - k, 17 + k):
            front[14 + k][x] = WOOD[0]
    for y in range(18, 25):
        front[y][15] = WOOD[0]
        front[y][16] = WOOD[1]
    save(front, "crate_wooden_front")

    top = [row[:] for row in base]
    rect(top, 0, 0, 31, 5, boards(-1))
    rect(top, 0, 26, 31, 31, boards(-1))
    rect(top, 0, 0, 5, 31, frame)
    rect(top, 26, 0, 31, 31, frame)
    save(top, "crate_wooden_top")


def tool_crate():
    base = boards(-3, vertical=True)
    for row in base:
        for x in range(1, N, 6):
            row[x] = WOOD[0]
    batten = boards(2)
    lid = boards(-1)

    def panel():
        grid = [row[:] for row in base]
        rect(grid, 0, 0, 31, 7, lid)
        rect(grid, 0, 11, 31, 15, batten)
        rect(grid, 0, 24, 31, 28, batten)
        return grid

    side = panel()
    for y in (13, 26):
        for x in (4, 27):
            side[y][x] = WOOD[0]
    save(side, "crate_tool_side")

    front = panel()
    # A pick and a hammer crossed, burned in between the battens
    for k in range(7):
        front[17 + k][12 + k] = WOOD[5]
        front[17 + k][19 - k] = WOOD[5]
        front[17 + k][13 + k] = WOOD[4]
        front[17 + k][20 - k] = WOOD[4]
    for x in range(9, 14):
        front[17][x] = WOOD[5]
    for x in range(18, 22):
        front[16][x] = WOOD[5]
        front[17][x] = WOOD[5]
    save(front, "crate_tool_front")

    top = [row[:] for row in base]
    rect(top, 0, 6, 31, 10, batten)
    rect(top, 0, 21, 31, 25, batten)
    save(top, "crate_tool_top")


def reinforced_crate():
    base = boards(-1)
    lid = boards()
    side = [row[:] for row in base]
    rect(side, 0, 0, 31, 7, lid)
    iron_band(side, 0, 4, 31, 7, vertical=False)
    iron_band(side, 0, 28, 31, 31, vertical=False)
    for x0 in (2, 14, 26):
        iron_band(side, x0, 4, x0 + 3, 31, vertical=True)
        for y in (10, 18, 25):
            rivet(side, x0 + 1, y)
    save(side, "crate_reinforced_side")

    top = [row[:] for row in base]
    for x0 in (2, 14, 26):
        iron_band(top, x0, 0, x0 + 3, 31, vertical=True)
        for y in (4, 15, 26):
            rivet(top, x0 + 1, y)
    iron_band(top, 0, 0, 31, 3, vertical=False)
    iron_band(top, 0, 28, 31, 31, vertical=False)
    save(top, "crate_reinforced_top")


def barrel():
    staves = boards(0, vertical=True)
    side = [row[:] for row in staves]
    for y in range(N):
        for x in range(N):
            # Darker toward both ends of the visible width, so the stepped boxes read as a round
            if x % 4 == 0:
                side[y][x] = WOOD[0]
            elif y < 12 or y > 26:
                side[y][x] = shade(side[y][x], -1)
    for y0 in (5, 25):
        iron_band(side, 0, y0, 31, y0 + 2, vertical=False)
    save(side, "barrel_side")

    top = boards(-1)
    lid = boards(1)
    for y in range(N):
        for x in range(N):
            dx, dy = x - 15.5, y - 15.5
            reach = dx * dx + dy * dy
            if reach < 10.5 * 10.5:
                top[y][x] = lid[y][x]
            elif reach < 11.5 * 11.5:
                top[y][x] = WOOD[0]
            elif reach < 14 * 14:
                top[y][x] = IRON[2] if (x + y) % 9 else IRON[3]
            else:
                top[y][x] = IRON[0]
    save(top, "barrel_top")


def ore_crate():
    base = boards(-1)
    side = [row[:] for row in base]
    rect(side, 0, 14, 31, 19, boards(1))        # the rim (rows 16..19 show)
    rect(side, 0, 14, 5, 31, boards(-2, vertical=True))
    rect(side, 26, 14, 31, 31, boards(-2, vertical=True))
    save(side, "crate_ore_side")

    inside = boards(-3)
    for y in range(N):
        for x in range(N):
            if (x in (2, 29) or y in (2, 29)) and 2 <= x <= 29 and 2 <= y <= 29:
                inside[y][x] = WOOD[1]
    save(inside, "crate_inside")


def heap(metal, sprite):
    """A heap of raw chunks: lumps on a jittered lattice, each lit from the upper left, in the chunk sprite's shades."""
    colors = ramp_of(ITEMS + sprite + ".png", 6)
    gap, ramp = colors[0], colors[1:]
    seeds = []
    state = sum(ord(c) for c in metal) * 2654435761 % (1 << 32)
    for gy in range(5):
        for gx in range(5):
            state = (state * 1664525 + 1013904223) % (1 << 32)
            jx = (state >> 8) % 4
            state = (state * 1664525 + 1013904223) % (1 << 32)
            jy = (state >> 8) % 4
            state = (state * 1664525 + 1013904223) % (1 << 32)
            seeds.append((gx * 6.4 + 1 + jx, gy * 6.4 + 1 + jy, (state >> 8) % 2))

    def nearest(x, y):
        best, owner = 1e9, 0
        for i, (sx, sy, _) in enumerate(seeds):
            dx = min(abs(x - sx), N - abs(x - sx))
            dy = min(abs(y - sy), N - abs(y - sy))
            reach = dx * dx + dy * dy * 1.3
            if reach < best:
                best, owner = reach, i
        return owner

    owners = [[nearest(x, y) for x in range(N)] for y in range(N)]
    grid = [[None] * N for _ in range(N)]
    for y in range(N):
        for x in range(N):
            me = owners[y][x]
            right, below = owners[y][(x + 1) % N], owners[(y + 1) % N][x]
            left, above = owners[y][(x - 1) % N], owners[(y - 1) % N][x]
            if right != me or below != me:
                grid[y][x] = gap
            elif left != me or above != me:
                grid[y][x] = ramp[-1] if seeds[me][2] else ramp[-2]
            else:
                sx, sy, tone = seeds[me]
                lit = (x - sx) + (y - sy)
                step = 2 if lit < -1 else 1 if lit < 2 else 0
                grid[y][x] = ramp[min(len(ramp) - 2, step + tone)]
    save(grid, "ore_heap_" + metal)


wooden_crate()
tool_crate()
reinforced_crate()
barrel()
ore_crate()
for metal, sprite in (("copper", "malachite_ore"), ("tin", "cassiterite_ore"), ("lead", "galena_ore"),
                      ("silver", "argentite_ore"), ("iron", "hematite_ore"), ("gold", "gold_ore"), ("coal", "coal")):
    heap(metal, sprite)
