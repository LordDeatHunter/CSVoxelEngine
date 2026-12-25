"""Placeholder art of the Lost Garden's floor puzzles and its climb (logged in USER_TODO.md; replace the PNGs, then delete
this script).

Writes 32x32 tiles to OpenGLTest/assets/textures/blocks/ and the glow masks of the luminous ones to blocks_emissive/:
  root channels   garden_channel_{straight,bend,tee}_{turn}_{dry,wet}, garden_spring, garden_root_withered, garden_root_green
  safe path       garden_leaf_tile, garden_leaf_tile_withering, garden_leaf_tile_lit, garden_start_stone
  climb           garden_moss, garden_crown_flower_closed, garden_crown_flower_open
A channel has a picture for each of its turns, so the light falls on every one from the same side. On a block's top the image's
right is the world's +x and its upper edge +z; a turn counts quarters from +x toward +z, as ChannelGrid does. The palettes and
the canvas are those of generate-garden-puzzle-art.py. Every texel comes from a fixed rule. Run from the repo root:
    python tools/generate-garden-floor-art.py [--check]     (--check only compares; exit 1 when a file differs)
"""
import importlib.util
import math
import sys
from pathlib import Path

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("garden_puzzle_art", HERE / "generate-garden-puzzle-art.py")
art = importlib.util.module_from_spec(spec)
spec.loader.exec_module(art)
N, Tile, rnd = art.N, art.Tile, art.rnd
LEAF, STONE, EARTH, AMBER, STEM = art.LEAF, art.STONE, art.EARTH, art.AMBER, art.STEM

WATER = art.ramp("0d3a4c 17637a 2a93a6 5fc6cb c4f3ee")
BARK = art.ramp("2b211c 4a3a30 6f5a49 94806a")
DEAD = art.ramp("3a2f12 6b5518 9c7d22 c9a63c")
MOSS = art.ramp("24401a 38611f 53832a 76a838 a2cb52")

# The openings of a channel at turn 0, by side: 0 +x, 1 +z, 2 -x, 3 -z; and how many of its turns look different
SHAPES = {"straight": ((0, 2), 2), "bend": ((0, 1), 4), "tee": ((0, 1, 2), 4)}
WAYS = ((1, 0), (0, -1), (-1, 0), (0, 1))  # each side in the image, whose y runs down


def in_channel(x, y, openings, half):
    """Whether the texel lies in the channel: a round basin in the middle and an arm to each opening."""
    dx, dy = x - 15.5, y - 15.5
    if math.hypot(dx, dy) <= half + 0.6:
        return True
    for side in openings:
        ux, uy = WAYS[side]
        if dx * ux + dy * uy > 0 and abs(dx * uy) + abs(dy * ux) <= half:
            return True
    return False


def bed(x, y, wet):
    if wet:
        # Short ripples, no two in line
        band = (y * 3 + x + int(rnd(11, y // 3) * 17)) % 19
        return WATER[4] if band == 0 and rnd(12, x // 3, y) > 0.45 else WATER[3] if band < 3 else WATER[2] if band < 13 else WATER[1]
    crack = (x * 5 + y * 3 + int(rnd(13, x // 5, y // 4) * 11)) % 13 == 0
    return EARTH[0] if crack else EARTH[2] if rnd(14, x // 2, y) > 0.35 else EARTH[1]


def cut(tile, inside, wet):
    """Cuts a bed into the stone: a hard shadow under its upper left bank, a pale lip on the lower right one."""
    for y in range(N):
        for x in range(N):
            if inside(x, y):
                shaded = (not inside(x, y - 1) and y > 0) or (not inside(x - 1, y) and x > 0)
                deep = (not inside(x, y - 2) and y > 1) or (not inside(x - 2, y) and x > 1)
                tile.px[y][x] = (WATER[0] if wet else art.INK) if shaded else (WATER[1] if wet else EARTH[0]) if deep else bed(x, y, wet)
            elif (inside(x, y - 1) and y > 0) or (inside(x - 1, y) and x > 0):
                tile.px[y][x] = STONE[4]
            elif (inside(x, y + 1) and y < N - 1) or (inside(x + 1, y) and x < N - 1):
                tile.px[y][x] = STONE[1]
    return tile


def channel(shape, turn, wet):
    openings = [(side + turn) % 4 for side in SHAPES[shape][0]]
    tile = cut(Tile.of("garden_carved_stone"), lambda x, y: in_channel(x, y, openings, 4.6), wet)
    # Moss in the corners the channel leaves alone
    for k, (cx, cy) in enumerate(((2, 2), (29, 3), (3, 29), (29, 29))):
        if rnd(20, len(openings), turn, k) > 0.4:
            art.moss(tile, cx, cy, 4, 40 + k)
    return tile


def spring():
    """A welling pool that fills the tile to the middle of every side, so a channel may lead off any of them."""
    tile = cut(Tile.of("garden_carved_stone"), lambda x, y: math.hypot(x - 15.5, y - 15.5) < 13.4 or in_channel(x, y, (0, 1, 2, 3), 4.6), True)
    for r, tone in ((10.0, 3), (6.2, 4), (2.6, 4)):
        for i in range(120):
            a = i * math.tau / 120
            if rnd(21, int(r), i // 9) > 0.3:
                tile.set(15.5 + math.cos(a) * r + 0.5, 15.5 + math.sin(a) * r + 0.5, WATER[tone])
    for k, (cx, cy) in enumerate(((3, 3), (28, 3), (3, 28), (28, 28))):
        art.moss(tile, cx, cy, 4.5, 60 + k)
    return tile


def limb(tile, points, width, colors):
    """A root through the points, thick at its first and thin at its last, lit on its left."""
    steps = 14
    spans = list(zip(points, points[1:]))
    for s, ((x0, y0), (x1, y1)) in enumerate(spans):
        for i in range(steps + 1):
            t = (s + i / steps) / len(spans)
            half = max(0.6, width * (1 - t * 0.85))
            x, y = x0 + (x1 - x0) * i / steps, y0 + (y1 - y0) * i / steps
            for k in range(-int(half + 0.5), int(half + 0.5) + 1):
                shade = 3 if k < -half * 0.35 else 0 if k > half * 0.55 else 2 if (int(y) + k) % 5 else 1
                tile.set(x + k, y, colors[shade])


ROOTS = (([(16, 31), (15, 24), (17, 17), (13, 11), (15, 5)], 4.4), ([(17, 25), (23, 20), (24, 13), (28, 9)], 2.6),
         ([(14, 23), (8, 19), (8, 12), (4, 8)], 2.6), ([(15, 30), (9, 29), (4, 31)], 2.4), ([(17, 30), (23, 28), (28, 31)], 2.4))
LEAFLET = (".hm.", "hmmd", ".md.")
TIPS = ((15, 5), (28, 9), (4, 8), (24, 14), (8, 13), (17, 17), (13, 10), (22, 20), (10, 20), (20, 5), (10, 3))


def root(is_green):
    tile = Tile()
    for points, width in ROOTS:
        limb(tile, points, width, [STEM[0], EARTH[1], EARTH[3], EARTH[4]] if is_green else BARK)
    for i, (x, y) in enumerate(TIPS):
        if is_green:
            tile.stamp(LEAFLET, x - 3, y - 2, {"h": LEAF[4], "m": LEAF[3], "d": LEAF[1]})
            tile.stamp(LEAFLET, x, y, {"h": STEM[3], "m": LEAF[3], "d": LEAF[2]})
        elif i in (3, 5, 8):
            # The last curled leaves
            tile.stamp((".m", "md", "d."), x, y, {"m": DEAD[2], "d": DEAD[0]})
    if is_green:
        for x, y in ((14, 3), (26, 8), (4, 6)):
            tile.stamp((".y.", "yoy", ".y."), x, y, {"y": AMBER[4], "o": AMBER[2]})
    return tile


def leaf_tile(colors, rim, gaps):
    """A mat of broad leaves laid like shingles in a frame of twigs; gaps is how many holes it has."""
    tile = Tile(colors[0])
    # Each leaf hangs over the one below it, so the lowest row is laid first
    for row in range(4, -1, -1):
        for column in range(-1, 5):
            cx, top = column * 8 + (4 if row % 2 else 0) + 4, row * 7 - 4
            for y in range(top, top + 12):
                t = (y - top) / 11
                half = 4 if t < 0.55 else round(4 * (1 - t) / 0.45)
                for dx in range(-half, half + 1):
                    edge = abs(dx) == half or y == top + 11
                    vein = dx == 0 or (abs(dx) == (y - top) % 4 and abs(dx) > 0 and t < 0.8)
                    tile.set(cx + dx, y, colors[0] if edge else colors[3] if vein and dx <= 0 else colors[2] if dx < 0 or vein else colors[1])
    for i in range(gaps):
        gx, gy = 5 + rnd(31, i) * 21, 5 + rnd(32, i) * 21
        for y in range(N):
            for x in range(N):
                if math.hypot(x - gx, (y - gy) * 1.4) < 2.6:
                    tile.set(x, y, art.INK)
    for i in range(N):
        for depth in range(2):
            knot = i % 8 in (0, 1)
            for x, y, lit in ((i, depth, True), (depth, i, True), (i, N - 1 - depth, False), (N - 1 - depth, i, False)):
                tile.set(x, y, rim[(3 if depth == 0 else 1) if lit else (1 if depth else 0)] if not knot else rim[2])
    return tile


def start_stone():
    """A slab with the prints of two feet worn into it."""
    tile = Tile.of("garden_carved_stone")
    # The ball of a foot, narrower toward the instep, and its heel
    prints = lambda x, y: any(math.hypot((x - cx) / (3.9 - max(0, y - cy) * 0.35), (y - cy + 1) / 5.2) < 1
                              or math.hypot((x - cx) / 2.6, (y - cy - 7.2) / 2.5) < 1 for cx, cy in ((10, 15), (21, 11)))
    for y in range(N):
        for x in range(N):
            if prints(x, y):
                tile.px[y][x] = AMBER[0] if not prints(x - 1, y) or not prints(x, y - 1) else AMBER[2 if (x + y) % 5 else 3]
            elif prints(x - 1, y) or prints(x, y - 1):
                tile.px[y][x] = STONE[4]
    return tile


def moss_tile():
    """Deep cushions of moss: domes that crowd each other, lit on their upper left and dark in the clefts, wrapping at the
    edges, with a fine nap over them."""
    # Spread evenly without rows (the R2 sequence)
    domes = [(i * 0.7548777 % 1 * N, i * 0.5698403 % 1 * N, 3.2 + rnd(52, i) * 2.6) for i in range(30)]

    def height(x, y):
        def dome(cx, cy, r):
            dx, dy = (x - cx + N / 2) % N - N / 2, (y - cy + N / 2) % N - N / 2
            return r * math.sqrt(max(0.0, 1 - (dx * dx + dy * dy) / (r * r)))
        return 0.62 * max(dome(*d) for d in domes)
    relief = art.rock.Relief(56, 0.35).carve(height)
    tile = Tile()
    tile.px = [[art.rock.shade(MOSS, 0.72 * relief.tone(x, y) - 0.45 + 1.1 * (rnd(57, x, y) - 0.5)) for x in range(N)] for y in range(N)]
    return tile


def crown_flower(is_open):
    tile = Tile()
    art.stem(tile, 18)
    art.blade(tile, 16, 30, -0.7, 13, 2.8, STEM)
    art.blade(tile, 15, 30, math.pi + 0.7, 13, 2.8, STEM)
    if is_open:
        art.sunflower(tile, 16, 13, 12.8, AMBER[1:])
        art.heart(tile, 16, 13, 4.6, [AMBER[2], AMBER[4], art.GLOW])
        return tile
    art.flame(tile, 16, 15, 6.5, [STEM[0], STEM[1], STEM[2], AMBER[2]])
    return tile


def outputs():
    drawn = {f"garden_channel_{shape}_{turn}_{'wet' if wet else 'dry'}": channel(shape, turn, wet)
             for shape, (_, turns) in SHAPES.items() for turn in range(turns) for wet in (False, True)}
    drawn |= {
        "garden_spring": spring(), "garden_root_withered": root(False), "garden_root_green": root(True),
        "garden_leaf_tile": leaf_tile(LEAF, EARTH, 0), "garden_leaf_tile_withering": leaf_tile(DEAD, BARK, 5),
        "garden_leaf_tile_lit": leaf_tile([LEAF[2], LEAF[4], AMBER[3], AMBER[4]], AMBER, 0),
        "garden_start_stone": start_stone(), "garden_moss": moss_tile(),
        "garden_crown_flower_closed": crown_flower(False), "garden_crown_flower_open": crown_flower(True)}
    lit = {"garden_leaf_tile_lit": AMBER[3:], "garden_crown_flower_open": AMBER[2:] + [art.GLOW]}
    files = {art.BLOCKS / f"{name}.png": tile.image() for name, tile in drawn.items()}
    for name, colors in lit.items():
        files[art.MASKS / f"{name}.png"] = art.glow(drawn[name], set(colors)).image()
    return files


if __name__ == "__main__":
    art.write(outputs())
