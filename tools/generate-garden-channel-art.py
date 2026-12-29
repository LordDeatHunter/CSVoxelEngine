"""Lost Garden root channels, springs, basins and planters.

Writes 32x32 tiles to OpenGLTest/assets/textures/blocks/garden/:
  garden_channel_slab       the dressed top of a channel tile and the stone round the spring
  garden_channel_wall       the cut sides of a groove
  garden_channel_bed        a dry bed of cracked silt; garden_channel_bed_wet the same soaked, with the pebbles washed clean
  garden_channel_gold       beaten gold: the rims of the spring and of the root's planter
  garden_channel_arrows     two arrows round a tile that a click would turn (clear but for them)
  garden_root_bark          the withered root's bark
and models to OpenGLTest/assets/models/block/:
  garden_channel_<shape>_<turn>   the grooved tiles; a turn counts quarters from +x toward +z, as ChannelGrid does
  garden_spring_<side>            the spring, its one outlet toward a side of the world (0 +x, 1 +z, 2 -x, 3 -z)
  garden_root_basin_<side>        the moat round the planter's foot, its inlet opposite to that side
  garden_root_planter, garden_root_bare, garden_root_alive
The water lies in the grooves by the heights of Effects/Garden/ChannelWater.cs, which must follow BED, SPRING_BED, HALF and MOAT here.
Every texel comes from a fixed rule. Run from the repo root:
    python tools/generate-garden-channel-art.py [--check]     (--check only compares; exit 1 when a file differs)
"""
import importlib.util
import json
import math
import sys
from pathlib import Path
import os

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("garden_puzzle_art", HERE / "generate-garden-puzzle-art.py")
art = importlib.util.module_from_spec(spec)
spec.loader.exec_module(art)
N, Tile, rnd, rock = art.N, art.Tile, art.rnd, art.rock
MODELS = art.ROOT / "OpenGLTest" / "assets" / "models" / "block"

GOLD = art.ramp("593126 985025 c07b2f dfa641 facf62 fff0aa")
SILT = art.ramp("2f241c 45362a 5c4a38 756048 8f7a5c")
SOAKED = art.ramp("14252b 1d353c 2a4a50 3b6266 5c8482 86aaa0")
BARK = art.ramp("2b211c 40332a 5a4a3d 77664f 94806a")

# ---- the tiles --------------------------------------------------------------------------------------------------------


def slab():
    """A dressed slab: a chamfered border and a fine worked face, lighter than the walls so the grooves read in it."""
    tile = Tile()
    relief = rock.framed(rock.Relief(611, 0.55, wraps=False), 1, 0.7)

    def picked(x, y):
        # The mason's strokes, short and slanted
        return 0.55 if (x + y + int(rnd(1, x // 6, y // 5) * 8)) % 13 == 0 else 0
    relief.carve(picked)
    relief.crack([(22, 1), (24, 5), (23, 8)]).crack([(3, 25), (6, 27), (7, 30)])
    tile.px = [[rock.shade(rock.STONE, 1.3 if min(x, y, N - 1 - x, N - 1 - y) == 0 else relief.tone(x, y) + 0.75)
                for x in range(N)] for y in range(N)]
    return tile


def wall():
    """Staggered masonry. The channel uses the upper twelve rows along its lip."""
    tile = Tile()
    for y in range(N):
        for x in range(N):
            course, v = divmod(y, 8)
            u = (x + (2, 10, 4, 12)[course]) % 16
            tone = 2.65 + 1.6 * (rock.noise((x / 4, y / 3), 621) - 0.5)
            if u == 15 or v == 7:
                tone = 0.4
            elif u == 0 or v == 0:
                tone += 1.45
            elif u == 14 or v == 6:
                tone -= 0.85
            elif (u + v + course) % 9 in (2, 3):
                tone += 0.6
            tile.set(x, y, rock.shade(rock.STONE, tone))

    colors = dict(zip("0123456abcd", rock.STONE + rock.MOSS[:4]))
    for x, y in ((6, 0), (22, 16), (12, 24)):
        tile.stamp(["..15", ".14", "14", "1", ".2"], x, y, colors)
    for x, y in ((16, 5), (5, 21)):
        tile.stamp(["...dc", ".cccb", "cbbaba", ".ba"], x, y, colors)
    return tile


PEBBLES = [(i * 0.7548777 % 1 * N, i * 0.5698403 % 1 * N, 1.5 + rnd(630, i) * 1.5) for i in range(15)]


def bed(wet):
    """The floor of a channel. Dry silt breaks into plates; the water darkens it and lays the pebbles bare."""
    colors = SOAKED if wet else SILT
    plates = [(i * 0.7548777 % 1 * N, i * 0.5698403 % 1 * N) for i in range(13)]
    tile = Tile()

    def apart(x, y, cx, cy):
        return math.hypot((x - cx + N / 2) % N - N / 2, (y - cy + N / 2) % N - N / 2)
    for y in range(N):
        for x in range(N):
            near = sorted(apart(x, y, *p) for p in plates)
            edge = near[1] - near[0]
            tone = 1.9 + 1.7 * (rock.noise((x / 3, y / 3), 631, 0) - 0.5) + 0.7 * (0.5 - near[0] / 9)
            if edge < 1.1:
                tone = 0.9 if wet else 0
            elif edge < 2.2 and not wet:
                tone += 0.9
            for cx, cy, r in PEBBLES:
                d = apart(x, y, cx, cy)
                if d < r:
                    lit = ((cx - x) + (cy - y)) / r
                    tone = (3.4 if wet else 2.6) + 0.9 * lit
                elif d < r + 1 and x > cx and y > cy:
                    tone = 0
            tile.px[y][x] = rock.shade(colors, tone)
    return tile


def gold():
    """The amber-gold rim catches a broken reflection across each narrow crop."""
    tile = Tile()
    for y in range(N):
        for x in range(N):
            u, v = x % 16, y % 16
            band = (x + y + y // 3 + int(rnd(641, x // 3, y // 2) * 3)) % 16
            tone = 4 if band < 3 else 3 if band < 8 else 2 if band < 13 else 3
            if u == 15 or v == 15:
                tone = 0
            elif u == 0 or v == 0:
                tone += 1
            elif u == 14 or v == 14:
                tone -= 1
            elif band == 1 and rnd(642, x, y) > 0.74:
                tone = 5
            tile.px[y][x] = GOLD[tone]
    return tile


def arrows():
    """Two arrows chasing each other clockwise as seen from above, dark edged so they read on pale stone."""
    tile = Tile()
    inside = {}
    for y in range(N):
        for x in range(N):
            dx, dy = x - 15.5, y - 15.5
            d, a = math.hypot(dx, dy), math.degrees(math.atan2(dy, dx)) % 180
            # On the picture, whose y runs down, a growing angle runs clockwise
            if 20 <= a <= 118 and 10.4 <= d <= 13.3:
                inside[x, y] = 4 if d > 12.2 else 3
            head = (a - 118) / 34
            if 0 <= head <= 1 and abs(d - 11.8) <= 4.6 * (1 - head):
                inside[x, y] = 5 if d > 11.8 else 4
    for (x, y), tone in inside.items():
        tile.set(x, y, GOLD[tone])
    for y in range(N):
        for x in range(N):
            if (x, y) not in inside and any((x + i, y + j) in inside for i, j in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                tile.set(x, y, GOLD[0])
    return tile


def bark():
    """The living root's bark (garden_root_side) dead and gray, without its moss."""
    source = Tile.of("garden_root_side")
    tile = Tile()
    for y in range(N):
        for x in range(N):
            r, g, b, _ = source.px[y][x]
            green = g > r
            light = (r * 0.4 + g * 0.45 + b * 0.15) / 125
            tile.px[y][x] = rock.shade(BARK, (1.4 + 1.6 * (rnd(650, x // 2, y) - 0.5)) if green else light * 4.4 - 0.5)
    return tile


# ---- the models -------------------------------------------------------------------------------------------------------

BED, SPRING_BED = 10, 8     # the heights of the grooves' floor and of the spring's
HALF, LEDGE = 3, 4          # half a groove's width, and the same at its worn lip
MOAT = (4, 7)               # the planter's moat, from the middle of its cell
SIDES = ((1, 0), (0, 1), (-1, 0), (0, -1))
SHAPES = {"straight": (0, 2), "bend": (0, 1), "tee": (0, 1, 2)}
# A box's faces: the name, the neighbor it looks at, and whether that side is the cell's
AROUND = (("north", 0, -1), ("south", 0, 1), ("west", -1, 0), ("east", 1, 0))


def in_arm(x, z, side, half):
    """Whether the pixel lies in the arm of a groove that leads from the middle to a side."""
    dx, dz = x + 0.5 - 8, z + 0.5 - 8
    ux, uz = SIDES[side]
    return dx * ux + dz * uz > -half and abs(dx * uz) + abs(dz * ux) < half


def boxes(solid):
    """The pixels of a layer as few rectangles: (x0, z0, x1, z1), ends open."""
    left, found = {(x, z) for x in range(16) for z in range(16) if solid(x, z)}, []
    while left:
        z0, x0 = min((z, x) for x, z in left)
        x1 = x0
        while (x1, z0) in left:
            x1 += 1
        z1 = z0
        while all((x, z1) in left for x in range(x0, x1)):
            z1 += 1
        left -= {(x, z) for x in range(x0, x1) for z in range(z0, z1)}
        found.append((x0, z0, x1, z1))
    return found


def layer(y0, y1, solid, side, top):
    """A layer of stone: its top, and the sides that look into a groove or out of the cell."""
    elements = []
    for x0, z0, x1, z1 in boxes(solid):
        faces = {}
        for name, dx, dz in AROUND:
            rim = [(x, z0 if dz < 0 else z1 - 1) for x in range(x0, x1)] if dz else [(x0 if dx < 0 else x1 - 1, z) for z in range(z0, z1)]
            beyond = [(x + dx, z + dz) for x, z in rim]
            outside = not (0 <= beyond[0][0] < 16 and 0 <= beyond[0][1] < 16)
            if outside:
                faces[name] = {"texture": side, "cullface": name}
            elif not all(solid(x, z) for x, z in beyond):
                faces[name] = {"texture": side}
        if top:
            faces["up"] = {"texture": top, "cullface": "up"} if y1 == 16 else {"texture": top}
        elements.append({"from": [x0, y0, z0], "to": [x1, y1, z1], "faces": faces})
    return elements


def base(height, top):
    faces = {name: {"texture": "#slab", "cullface": name} for name, _, _ in AROUND}
    faces["up"] = {"texture": top}
    faces["down"] = {"texture": "#slab", "cullface": "down"}
    return {"from": [0, 0, 0], "to": [16, height, 16], "faces": faces}


STONES = {"particle": "#slab", "slab": "garden_channel_slab", "wall": "garden_channel_wall", "bed": "garden_channel_bed"}


def channel(shape, turn):
    sides = [(side + turn) % 4 for side in SHAPES[shape]]

    def cut(half):
        return lambda x, z: not any(in_arm(x, z, side, half) for side in sides)
    return {"textures": STONES, "elements": [base(BED, "#bed"), *layer(BED, 15, cut(HALF), "#wall", "#wall"),
                                             *layer(15, 16, cut(LEDGE), "#wall", "#slab")]}


def spring(side):
    def far(x, z):
        return math.hypot(x + 0.5 - 8, z + 0.5 - 8)

    def outlet(x, z, half=HALF):
        return in_arm(x, z, side, half)
    textures = STONES | {"bed": "garden_channel_bed_wet", "gold": "garden_channel_gold"}
    return {"textures": textures, "elements": [
        base(SPRING_BED, "#bed"),
        *layer(SPRING_BED, BED, lambda x, z: far(x, z) > 5.2, "#wall", "#bed"),
        *layer(BED, 14, lambda x, z: far(x, z) > 5.2 and not outlet(x, z), "#wall", None),
        *layer(14, 16, lambda x, z: 5.2 < far(x, z) <= 7.3 and not outlet(x, z), "#gold", "#gold"),
        *layer(14, 16, lambda x, z: far(x, z) > 7.3 and not outlet(x, z), "#wall", "#slab")]}


def basin(side):
    def off(x, z):
        return max(abs(x + 0.5 - 8), abs(z + 0.5 - 8))

    def frame(x, z):
        return off(x, z) > MOAT[1] and not in_arm(x, z, (side + 2) % 4, HALF)
    textures = STONES | {"gold": "garden_channel_gold"}
    return {"textures": textures, "elements": [
        base(BED, "#bed"),
        *layer(BED, 16, frame, "#gold", "#gold"),
        *layer(BED, 16, lambda x, z: off(x, z) < MOAT[0], "#wall", "#slab")]}


def box(lo, hi, texture, top=None, bottom=None, sides=True):
    faces = {name: {"texture": texture} for name, _, _ in AROUND} if sides else {}
    if top:
        faces["up"] = {"texture": top}
    if bottom:
        faces["down"] = {"texture": bottom}
    return {"from": lo, "to": hi, "faces": faces}


def planter():
    textures = {"particle": "#stone", "stone": "garden_statue_stone", "slab": "garden_channel_slab",
                "gold": "garden_channel_gold", "soil": "garden_earth"}
    return {"textures": textures, "elements": [
        box([4, 0, 4], [12, 2, 12], "#slab", "#slab"),
        box([5, 2, 5], [11, 3, 11], "#gold", "#gold"),
        box([6, 3, 6], [10, 9, 10], "#stone"),
        box([5, 9, 5], [11, 10, 11], "#gold", "#gold", "#gold"),
        box([4, 10, 4], [12, 13, 12], "#slab", None, "#slab"),
        # The rim, with the earth a little lower inside it
        box([2, 13, 2], [14, 16, 3], "#gold", "#gold", "#gold"),
        box([2, 13, 13], [14, 16, 14], "#gold", "#gold", "#gold"),
        box([2, 13, 3], [3, 16, 13], "#gold", "#gold", "#gold"),
        box([13, 13, 3], [14, 16, 13], "#gold", "#gold", "#gold"),
        box([3, 13, 3], [13, 15.5, 13], "#soil", "#soil", "#slab", sides=False)]}


def root(alive):
    """The trunk and its limbs; the crown is the sprite, crossed, which has the same trunk."""
    textures = {"particle": "#bark", "bark": "garden_root_side" if alive else "garden_root_bark",
                "crown": "garden_root_green" if alive else "garden_root_withered"}

    def limb(lo, hi, axis, angle):
        element = box(lo, hi, "#bark", "#bark")
        element["rotation"] = {"origin": [8, lo[1], 8], "axis": axis, "angle": angle}
        return element
    planes = [{"from": [0, 0, 8], "to": [16, 16, 8], "rotation": {"origin": [8, 8, 8], "axis": "y", "angle": angle}, "shade": False,
               "faces": {"north": {"uv": [0, 0, 16, 16], "texture": "#crown"}}} for angle in (45, -45)]
    return {"textures": textures, "elements": [
        box([5, 0, 5], [11, 1, 11], "#bark", "#bark"),
        box([6, 1, 6], [10, 5, 10], "#bark", "#bark"),
        limb([7, 5, 7], [9, 10, 9], "z", 22.5),
        limb([7, 4, 7], [9, 9, 9], "x", -22.5),
        *planes]}


def models():
    made = {f"garden_channel_{shape}_{turn}": channel(shape, turn) for shape in SHAPES for turn in range(4)}
    made |= {f"garden_spring_{side}": spring(side) for side in range(4)}
    made |= {f"garden_root_basin_{side}": basin(side) for side in range(4)}
    return made | {"garden_root_planter": planter(), "garden_root_bare": root(False), "garden_root_alive": root(True)}


def text(model):
    """A model with one element a line, in the working tree's line ends."""
    textures = ",\n".join(f'        "{k}": "{v}"' for k, v in model["textures"].items())
    elements = ",\n".join("        " + json.dumps(e) for e in model["elements"])
    note = "    // Written by tools/generate-garden-channel-art.py\n"
    return ("{\n" + note + '    "textures": {\n' + textures + '\n    },\n    "elements": [\n' + elements + "\n    ]\n}\n").replace("\n", "\r\n")


def tiles():
    return {"garden_channel_slab": slab(), "garden_channel_wall": wall(), "garden_channel_bed": bed(False),
            "garden_channel_bed_wet": bed(True), "garden_channel_gold": gold(), "garden_channel_arrows": arrows(),
            "garden_root_bark": bark()}


def write_models(only_check):
    changed = []
    for name, model in models().items():
        path, wanted = MODELS / f"{name}.json", text(model).encode()
        if path.exists() and path.read_bytes().replace(b"\r\n", b"\n") == wanted.replace(b"\r\n", b"\n"):
            continue
        changed.append(path.name)
        if not only_check:
            path.write_bytes(wanted)
    print(f"{len(changed)} models {'differ' if only_check else 'written'}: {', '.join(changed) or 'none'}")
    return changed


if __name__ == "__main__":
    check = "--check" in sys.argv
    models_changed = write_models(check)
    tiles_changed = art.write({art.BLOCKS / f"{name}.png": tile.image() for name, tile in tiles().items()})
    if check and (models_changed or tiles_changed):
        sys.exit(1)
