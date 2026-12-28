"""Placeholder statue a player places (logged in USER_TODO.md; replace the files, then delete this script).

The Lost Garden's own statues are a plinth block with the figure drawn over it by the statue pass. The block a player sets
down has no pass, so it wears the figure as a model of boxes over its two cells. Writes under OpenGLTest/assets/:
  models/block/garden_statue_figure.json          the plinth, the legs and the skirt ("side" is the plinth's sign tile)
  models/block/garden_statue_figure_upper.json    the body, the arms and the head
  textures/blocks/garden_statue_figure.png        32x32: the chest, the face and the skirt, cut from tools/garden_stone.py
Run from the repo root:
    python tools/generate-garden-figure-model.py [--check]     (--check only compares; exit 1 when a file differs)
    python tools/generate-garden-figure-model.py --boxes       (prints the hitboxes for data/blocks/garden/garden_statue_figure*.json)
"""
import importlib.util
import sys
from pathlib import Path

from PIL import Image
import os

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("garden_stone", HERE / "garden_stone.py")
rock = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(rock)
N, STONE = rock.N, rock.STONE

ASSETS = HERE.parent / "OpenGLTest" / "assets"

# The face, thirteen rows of twelve: a shade of the stone ramp each. A wreath covers rows 2 and 3, a nose and a beard of
# their own stand out of it.
FACE = ("334455443322",
        "344556544332",
        "222222222221",
        "233333333321",
        "455566665542",
        "310014510013",
        "421024520023",
        "444535635443",
        "344436644332",
        "335556655533",
        "344200002443",
        "245445544542",
        "123344443321")


def tile():
    """Chest at (0, 0) 16x19, face at (17, 0) 12x13, skirt at (0, 21) 16x8, plain worn stone in the 16x19 left over."""
    stone = rock.Relief(31, 0.95, wraps=False)

    def amount(x, y):
        if x < 16 and y < 19:
            side = abs(x - 7.5)
            height = 1.5 - 0.028 * side * side - (1.7 if side < 0.6 and y > 3 else 0)   # a round chest, parted
            if 9 <= y <= 10:
                height -= 1.5 if side < 6.5 else 0                                       # under the breast muscles
            if y > 10 and side < 5:
                height += 0.9 if (y - 11) % 3 else -0.7                                  # the belly's rows
            return height
        if x < 16 and 21 <= y < 29:
            return (-1.9 if x % 4 == 3 else 0.8 if x % 4 == 1 else 0.2) + (1.0 if y == 28 else 0)   # pleats, a hem
        return 0
    stone.carve(amount).moss(2, 17, 2.4).moss(14, 1, 2.0).moss(29, 30, 1.8)
    for y, row in enumerate(FACE):
        for x, shade in enumerate(row):
            stone.paint(17 + x, y, STONE[int(shade)])
    return stone.texels()


def box(x0, y0, z0, x1, y1, z1, front=None):
    """A box from corner to corner in model units; front is the top left of its north face on the figure's tile."""
    return (x0, y0, z0), (x1, y1, z1), front


def pair(x0, y0, z0, x1, y1, z1):
    return [box(x0, y0, z0, x1, y1, z1), box(16 - x1, y0, z0, 16 - x0, y1, z1)]


# Facing north, like every block that turns
LOWER = [box(1, 0, 1, 15, 5, 15),
         *pair(4.5, 5, 5, 7.5, 7, 10),            # boots
         *pair(5, 7, 6.5, 7.5, 12, 9.5),          # legs
         *pair(4.5, 9, 6, 7, 10.5, 7),            # knees
         box(4, 12, 5, 12, 16, 11, (0, 10.5)),    # skirt
         box(6.5, 11, 4.5, 9.5, 16, 5),           # tabard
         *pair(1.5, 12.5, 6, 4, 16, 9.5)]         # hands
UPPER = [box(4, 0, 5.5, 12, 9.5, 10.5, (0, 0)),   # body
         box(3.5, 0, 5, 12.5, 1.5, 11),           # belt
         *pair(1.5, 0, 6.5, 4, 6, 9.5),           # arms
         *pair(1, 0.5, 6, 4, 2.5, 10),            # bracers
         *pair(0.5, 6, 5, 4, 9, 11),              # shoulders
         box(5, 9.5, 5.5, 11, 16, 11, (8.5, 0)),  # head
         box(4.5, 14, 5, 11.5, 15, 11.5),         # wreath
         box(7.5, 11.5, 5, 8.5, 13.5, 5.5),       # nose
         box(6, 9.5, 4.5, 10, 11, 5.5)]           # beard

# Face name: its axis, the side of the box it is on, and the two axes it spans
FACES = {"north": (2, 0, 0, 1), "south": (2, 1, 0, 1), "west": (0, 0, 2, 1), "east": (0, 1, 2, 1),
         "up": (1, 1, 0, 2), "down": (1, 0, 0, 2)}


def shows(corners, name, others):
    """Whether any quarter texel of a face is free of the other boxes."""
    axis, far, u, v = FACES[name]
    point = [0.0, 0.0, 0.0]
    point[axis] = corners[far][axis] + (0.01 if far else -0.01)
    steps = lambda a: range(int((corners[1][a] - corners[0][a]) * 4))
    for i in steps(u):
        for j in steps(v):
            point[u], point[v] = corners[0][u] + i / 4 + 0.125, corners[0][v] + j / 4 + 0.125
            if not any(all(low[a] < point[a] < high[a] for a in range(3)) for low, high, _ in others):
                return True
    return False


def plain(low, high, name):
    """The uv of a face cut from the tile's plain stone, or None for one that wears the mossy statue stone: a face too
    large for it, a top, and the ledges moss settles on."""
    _, _, u, v = FACES[name]
    wide, tall = high[u] - low[u], high[v] - low[v]
    if name in ("up", "down") or wide > 8 or tall > 9.5 or tall <= 3:
        return None
    left = 8 + int(2 * (8 - wide) * rock.rnd(1, 2 * low[0], 2 * low[1], len(name))) / 2
    top = 6.5 + int(2 * (9.5 - tall) * rock.rnd(2, 2 * low[0], 2 * low[1], len(name))) / 2
    return left, top, left + wide, top + tall


def num(value):
    return str(int(value)) if value == int(value) else str(value)


def element(part, others, plinth):
    low, high, front = part
    lines = []
    for name in FACES:
        if not shows((low, high), name, others):
            continue
        if plinth:
            texture, uv = ("#top", None) if name == "up" else ("#side", None if name == "down" else (1, 11, 15, 16))
        elif front is not None and name == "north":
            texture, uv = "#figure", (*front, front[0] + high[0] - low[0], front[1] + high[1] - low[1])
        else:
            uv = plain(low, high, name)
            texture = "#figure" if uv else "#stone"
        wrapped = f', "uv": [{", ".join(map(num, uv))}]' if uv else ""
        lines.append(f'                "{name}": {{ "texture": "{texture}"{wrapped} }}')
    return ('        {\n'
            f'            "from": [{", ".join(map(num, low))}],\n'
            f'            "to": [{", ".join(map(num, high))}],\n'
            '            "faces": {\n' + ",\n".join(lines) + '\n            }\n        }')


def model(parts, others, comment, textures):
    drawn = [element(p, [q for q in parts if q is not p] + others, p is LOWER[0]) for p in parts]
    return ("{\n" + "".join(f"    // {line}\n" for line in comment)
            + '    "textures": {\n' + ",\n".join(f'        "{k}": "{v}"' for k, v in textures) + "\n    },\n"
            + '    "elements": [\n' + ",\n".join(drawn) + "\n    ]\n}\n")


def moved(parts, by):
    return [((a[0], a[1] + by, a[2]), (b[0], b[1] + by, b[2]), f) for a, b, f in parts]


def outputs():
    stone = [("figure", "garden_statue_figure"), ("stone", "garden_statue_stone")]
    lower = model(LOWER, moved(UPPER, 16), (
        "The lower cell of the garden statue a player places, facing north: a plinth with whatever sign its side tile carries,",
        "the legs and the skirt. From tools/generate-garden-figure-model.py; the boxes of data/blocks/garden/garden_statue_figure*.json",
        "are these elements."),
        [("particle", "#stone"), ("top", "garden_plinth_top"), ("side", "garden_plinth_side"), *stone])
    upper = model(UPPER, moved(LOWER, -16), (
        "The upper cell of the garden statue a player places: body, arms and head. From",
        "tools/generate-garden-figure-model.py; the boxes of data/blocks/garden/garden_statue_figure*_upper.json are these elements."),
        [("particle", "#stone"), *stone])
    image = Image.new("RGBA", (N, N))
    image.putdata([c for row in tile() for c in row])
    return {ASSETS / "models" / "block" / "garden_statue_figure.json": lower,
            ASSETS / "models" / "block" / "garden_statue_figure_upper.json": upper,
            ASSETS / "textures" / "blocks" / "garden_statue_figure.png": image}


def boxes(parts):
    share = lambda corner: ", ".join(num(c / 16) for c in corner)
    return ",\n".join(f'    {{ "min": [{share(low)}], "max": [{share(high)}] }}' for low, high, _ in parts)


def main():
    if "--boxes" in sys.argv[1:]:
        print(boxes(LOWER), boxes(UPPER), sep="\n\n")
        return 0
    differ = False
    for path, made in outputs().items():
        text = isinstance(made, str)
        if "--check" not in sys.argv[1:]:
            path.write_bytes(made.replace("\n", "\r\n").encode()) if text else made.save(path)
            continue
        same = path.exists() and (path.read_bytes().replace(b"\r\n", b"\n").decode() == made if text
                                  else Image.open(path).convert("RGBA").tobytes() == made.tobytes())
        if not same:
            print("differs:", path.name)
            differ = True
    return 1 if differ else 0


if __name__ == "__main__":
    sys.exit(main())
