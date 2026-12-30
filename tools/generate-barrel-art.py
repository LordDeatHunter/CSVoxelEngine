"""Draws the barrel: its eight-sided models (the open one and the lidded one a filled barrel is carried as) and its tiles.

The body is three rings of eight staves, the middle one wider, with an iron hoop over each step between them, so it bulges
like a coopered barrel. Every side is one box a quarter turn (or an eighth, by the element's rotation) from the next and
takes the same crop of its tile, whose seams fall on the corners. The tiles share oak's own browns and the iron of the
machine bands.

    python tools/generate-barrel-art.py [--preview <dir>]
"""
import argparse
import json
import math
from pathlib import Path
from random import Random

from PIL import Image

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"
TILES = ASSETS / "textures" / "blocks" / "storage"
MODELS = ASSETS / "models" / "block"

OAK = ["#583e27", "#694c30", "#7b5b39", "#8b6840", "#9e794c", "#ac8656"]
WET = ["#2f2118", "#3d2b1d", "#4c3624", "#5c432c", "#6d5035"]
IRON = ["#343a45", "#414956", "#505a67", "#606b78", "#737e8b", "#8994a1"]
POWDER = ["#0c0c10", "#17181d", "#24262d", "#353840", "#4c505b"]
ROPE = ["#3a2914", "#584022", "#806236", "#b08e54", "#d6b87a", "#ecd6a0"]

# Half the distance between two opposite sides, in model units
ENDS, BELLY, HOOP, INNER = 6.2, 7.0, 7.3, 5.2
SIDE = math.tan(math.pi / 8)
FLOOR_Y, LID_Y = 1.0, 15.2
HOOPS = ((2.5, 4.5), (11.5, 13.5))


def rgb(color):
    return tuple(int(color[i:i + 2], 16) for i in (1, 3, 5)) + (255,)


def save(name, texel):
    image = Image.new("RGBA", (32, 32))
    for y in range(32):
        for x in range(32):
            image.putpixel((x, y), rgb(texel(x, y)))
    image.save(TILES / f"{name}.png", optimize=True)
    return image


def streaks(seed, count, length):
    """Long broken marks along the grain: (column, first row) to how much lighter or darker."""
    random = Random(seed)
    marks = {}
    for _ in range(count):
        x, y, way = random.randrange(32), random.randrange(-4, 32), random.choice((-1, -1, 1))
        for step in range(random.randint(*length)):
            marks[x, y + step] = way
    return marks


def stave(ramp, marks, x, y, shade=0):
    """A stave is four texels: its seam, its lit edge, its face and the edge turning away. Seams fall on the corners."""
    column = (x - 2) % 4
    level = (0, len(ramp) - 2, len(ramp) - 3, len(ramp) - 4)[column]
    if column:
        level += marks.get((x, y), 0)
    return ramp[max(0, min(len(ramp) - 1, level + shade))]


def side(x, y, marks=streaks(5, 34, (4, 9))):
    # The end hoops, driven on near the rims, with the shadow each throws on the staves below it
    for top in (2, 27):
        if top <= y < top + 3:
            band = (5, 3, 1)[y - top]
            rivet = x % 8 == 4 and y == top + 1
            return IRON[5 if rivet else max(0, band - (1 if (x - 2) % 4 == 0 else 0))]
        if y == top + 3:
            return OAK[0]
    return stave(OAK, marks, x, y, -1 if y > 23 or y in (9, 10) else 0)


def hoop(x, y):
    # The two hoops' rows, and flat iron for their upper and lower faces everywhere else
    for top in (5, 23):
        if top <= y < top + 4:
            worn = x % 11 in (3, 4, 5)
            return IRON[(5, 4 if worn else 3, 2, 0)[y - top]]
    return IRON[4 if (x + y) % 9 in (0, 1, 2) else 3]


def inside(x, y, marks=streaks(9, 26, (4, 10))):
    return stave(WET, marks, x, y, 1 if y < 3 else 0 if y < 14 else -1)


def rim(x, y):
    """The staves' sawn ends: a light outer texel, a duller inner one, and the seams between them."""
    across, along = max((abs(x - 15.5), y), (abs(y - 15.5), x))
    if (along - 2) % 4 == 0:
        return OAK[1]
    return OAK[5] if across > 11.6 else OAK[4] if across > 10.6 else OAK[2]


def boards(x, y, marks=streaks(13, 22, (5, 12))):
    """Head boards six texels wide with the grain along them; the outermost texels lie in the wall's shadow."""
    row = (y - 1) % 6
    level = (0, 5, 4, 3, 3, 2)[row]
    if row:
        level += marks.get((y, x), 0)
    if math.hypot(x - 15.5, y - 15.5) > 9.7:
        level -= 2
    return OAK[max(0, min(5, level))]


def powder(size=32):
    """Grains in loose clumps, each lit from the upper left, lying close over the dark between them."""
    random = Random(21)
    level = [[1] * size for _ in range(size)]
    for _ in range(120):
        cx, cy, big = random.randrange(size), random.randrange(size), random.random() < 0.45
        shape = [(0, 0, 4 if big else 3), (1, 0, 2), (0, 1, 2), (1, 1, 0)]
        if big:
            shape += [(2, 1, 0), (1, 2, 0), (2, 0, 2), (0, 2, 1)]
            shape[3] = (1, 1, 3)
        for dx, dy, shade in shape:
            level[(cy + dy) % size][(cx + dx) % size] = shade
    return lambda x, y: POWDER[level[y][x]]


def box(lo, hi, faces, turned=False):
    element = {"from": [round(v, 3) for v in lo], "to": [round(v, 3) for v in hi]}
    if turned:
        element["rotation"] = {"origin": [8, 8, 8], "axis": "y", "angle": 45}
    element["faces"] = {face: {"texture": texture} for face, texture in faces.items()}
    return element


def ring(low, high, outer, inner, tile=None, top=None, bottom=None, lining=None):
    """Eight boxes round the middle. The turned four end a hair lower, so no two upper faces lie in one plane."""
    half = outer * SIDE
    elements = []
    for turned in (False, True):
        up = high - (0.02 if turned else 0)
        for facing, back in (("north", "south"), ("south", "north"), ("west", "east"), ("east", "west")):
            near, far = (8 - outer, 8 - inner) if facing in ("north", "west") else (8 + inner, 8 + outer)
            lo, hi = [8 - half, low, near], [8 + half, up, far]
            if facing in ("west", "east"):
                lo, hi = [near, low, 8 - half], [far, up, 8 + half]
            faces = {facing: tile, back: lining, "up": top, "down": bottom}
            elements.append(box(lo, hi, {face: texture for face, texture in faces.items() if texture}, turned))
    return elements


def head(low, high, tile, bottom):
    """A round of boards that fills the inside, as a square and the four strips the corners leave room for."""
    square, strip, reach = 4.38, 3.0, INNER + 0.1
    faces = {"up": tile, "down": bottom}
    return [box([8 - square, low, 8 - square], [8 + square, high, 8 + square], faces),
            box([8 - strip, low, 8 - reach], [8 + strip, high, 8 - square], faces),
            box([8 - strip, low, 8 + square], [8 + strip, high, 8 + reach], faces),
            box([8 - reach, low, 8 - strip], [8 - square, high, 8 + strip], faces),
            box([8 + square, low, 8 - strip], [8 + reach, high, 8 + strip], faces)]


def model(lid):
    elements = ring(0, HOOPS[0][0], ENDS, INNER, "#side", bottom="#rim")
    elements += ring(HOOPS[0][1], HOOPS[1][0], BELLY, INNER, "#side")
    elements += ring(HOOPS[1][1], 16, ENDS, INNER, "#side", top="#rim")
    for low, high in HOOPS:
        elements += ring(low, high, HOOP, ENDS - 0.4, "#hoop", top="#hoop", bottom="#hoop")
    elements += ring(LID_Y if lid else FLOOR_Y, 16, INNER + 0.1, INNER, lining="#inside")
    elements += head(FLOOR_Y - 0.5, FLOOR_Y, "#boards", "#boards")
    if lid:
        elements += head(LID_Y - 0.5, LID_Y, "#boards", "#boards")
        sides = {face: "#side" for face in ("north", "south", "west", "east", "up")}
        elements.append(box([7, LID_Y, 3.4], [9, LID_Y + 0.6, 12.6], sides))
    textures = {"particle": "#side", "side": "barrel_side", "rim": "barrel_top", "hoop": "barrel_hoop",
                "inside": "barrel_inside", "boards": "barrel_boards"}
    return {"textures": textures, "elements": elements}


def write_model(name, comment, content):
    lines = ["{", *(f"    // {line}" for line in comment), f'    "textures": {json.dumps(content["textures"])},', '    "elements": [']
    lines.append(",\n".join("        " + json.dumps(element) for element in content["elements"]))
    lines += ["    ]", "}", ""]
    (MODELS / f"{name}.json").write_bytes("\n".join(lines).replace("\n", "\r\n").encode())


def fuse(x, y, marks=streaks(31, 18, (1, 2))):
    """Rope twisted out of three strands, four texels to a cord, side by side all over the tile: the cord of a barrel's fuse
    wears one of them. Each strand is lit on its upper side and lies in the shade of the next; one of the three is darker,
    rubbed with powder."""
    along = (y + x % 4) % 12
    level = (1, 4, 3, 2)[along % 4]
    if along // 4 == 1:
        level -= 1
    level += (0, 1, 0, -1)[x % 4] + max(0, marks.get((y, x), 0))
    return ROPE[max(0, min(5, level))]


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--preview", type=Path, help="folder for an enlarged sheet of the tiles")
    args = parser.parse_args()
    tiles = [save("barrel_side", side), save("barrel_hoop", hoop), save("barrel_inside", inside), save("barrel_top", rim),
             save("barrel_boards", boards), save("barrel_powder", powder()), save("barrel_fuse", fuse)]
    made = "Written by tools/generate-barrel-art.py."
    write_model("barrel", ["An open barrel: three rings of eight staves with a hoop over each step, and a floor of boards inside.", made], model(False))
    write_model("barrel_filled", ["The barrel with its lid nailed on, as it is carried with something in it.", made], model(True))
    if args.preview:
        sheet = Image.new("RGBA", (len(tiles) * 264, 264), (120, 150, 190, 255))
        for number, tile in enumerate(tiles):
            sheet.paste(tile.resize((256, 256), Image.NEAREST), (number * 264 + 4, 4))
        sheet.save(args.preview / "barrel_tiles.png")


if __name__ == "__main__":
    main()
