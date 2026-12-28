"""Deterministic generator of the workbench upgrades' art. Writes, under OpenGLTest/assets:

    textures/items/kings_jaw.png                the Skeleton King's lower jawbone (32x32 icon)
    textures/blocks/workbench_saw_blade.png     the mounted handsaw's bronze (columns run from the back to the teeth)
    textures/blocks/workbench_saw_grip.png      its wooden grip
    textures/blocks/workbench_jaw_bone.png      the mounted jaw's old bone
    textures/blocks/workbench_jaw_fittings.png  tarnished gold (upper half) and dark iron (lower half)
    textures/blocks/workbench_cutter_grip.png   the wirecutter's red-brown grips (its icon's colors)
    models/block/workbench_saw.json             workbench.json plus the handsaw hung from a peg on its front
    models/block/workbench_side_jaw.json        workbench_side.json plus the jaw clamped to its front edge
    models/block/workbench_wirecutter.json      workbench.json plus the wirecutter lying on its top

The three models are the current bench files with elements appended, so re-running after an edit of the plain bench
carries the edit over (the game draws what each adds, so any set of upgrades shows together). No randomness, no blending: every texel is a swatch of a fixed ramp.
Run from the repo root: python -I tools/generate-workbench-upgrade-art.py [wirecutter]
("wirecutter" writes only the wirecutter's tile and model and leaves the older art alone.)
"""
import json
import sys
from pathlib import Path

from PIL import Image
import os

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"
ITEMS = ASSETS / "textures" / "items"
BLOCKS = ASSETS / "textures" / "blocks"
MODELS = ASSETS / "models" / "block"


def ramp(swatches):
    return [tuple(bytes.fromhex(s)) + (255,) for s in swatches.split()]


# Dark to light. The bone's shadows lean to the king's violet, the gold's to a tarnished green-brown.
BONE = ramp("3b2a35 65494d 8f7059 b8976f d9bd8d f0dfb4")
WEATHERED = ramp("4a3a40 6e5652 93795f b09a74 c9b68c e0d3ab")  # the tile: grayer, since daylight warms it
GOLD = ramp("3d2c1c 6b4c20 a17427 d3a136 f4d468")
BRONZE = ramp("5f3c15 7f541e b37b2f cf9c49 f0c468")
WOOD = ramp("211919 3a2a22 523a2a 6f5134")
IRON = ramp("20222e 363b4a 535c6b 7d8896")
GRIP = ramp("45240e 6b3d20 87522b a5693a bf8650")

# ---- the icon -------------------------------------------------------------------------------------
# The jaw in three-quarter view, chin to the lower left: the near half runs right and rises into its hinge, the far
# half stands behind it in shadow. a-f = bone, 1-5 = gold, dark to light.
JAW = """
................................
...........................aaa..
...........aaa............affea.
..........addca...........afeeda
.......aa.adcba.......aa..aeedca
......adcaacba.......afea.aedca.
......adcccbba.......afedaaedca.
......accccbba.......aeedaaedca.
.......acccba........aeeddddcba.
.......acccba........aeeddddcba.
..aa...acccba........aeedddccba.
.a5a...acccba........aeedddccba.
.a54a..acccba....aaaaaeedddccba.
a554a..acccba....affeaeedddccba.
a5543a.acccaaaaaaafedaeedddccba.
a55432aaccbaaffeaafedafedddccba.
.a5432aacaaaaafedafedafeddccba..
.afed3aaaffeaafedafedeeeddccba..
.afeedaaafedaafedeeeeeedddccba..
.aeed3aeafedeeeeeeeeddbddccba...
..aeeeeeeeee5432dddddddbdccba...
.afeeedddddd55432dddddbbccba....
.aeeedddddddd5432ddddbdccba.....
aeeedddddddd55432dddccccbba.....
aeeddddddddd54432dccccccba......
aedddddddccc54321cccccbba.......
adddddcccccc44321cccbbaa........
accdccccccbb43211bbbaa..........
.abccccbbbbb3321aaaa............
..abbbbbaaaa221a................
...aaaaa....aaa.................
................................
"""


def icon():
    rows = [r for r in JAW.strip("\n").split("\n")]
    assert len(rows) == 32 and all(len(r) == 32 for r in rows), [(i, len(r)) for i, r in enumerate(rows) if len(r) != 32]
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    for y, row in enumerate(rows):
        for x, ink in enumerate(row):
            if ink in "abcdef":
                img.putpixel((x, y), BONE["abcdef".index(ink)])
            elif ink in "12345":
                img.putpixel((x, y), GOLD[int(ink) - 1])
    return img


# ---- the block tiles ------------------------------------------------------------------------------

def tile(texel):
    img = Image.new("RGBA", (32, 32))
    for y in range(32):
        for x in range(32):
            img.putpixel((x, y), texel(x, y))
    return img


def hash2(a, b, seed=0):
    v = (a * 374761393 + b * 668265263 + seed * 2246822519) & 0xFFFFFFFF
    v = ((v ^ (v >> 13)) * 1274126177) & 0xFFFFFFFF
    return v ^ (v >> 16)


def blade_texel(x, y):
    """Bands along the blade, back edge at the left, with a few short scratches along its length."""
    column = x % 16
    tone = 4 if column < 1 else 3 if column < 3 else 2 if column < 6 else 1
    scratch = hash2(column, y // 4, 3) % 11
    if 3 <= column < 6 and scratch == 0:
        tone += 1
    elif 2 <= column < 6 and scratch == 1:
        tone -= 1
    return BRONZE[tone]


def grip_texel(x, y):
    """Straight dark grain with a lit edge every fourth column."""
    streak = hash2(x, (y + x * 5) // 7, 5) % 8
    tone = 3 if x % 4 < 2 else 2
    if streak == 0:
        tone = max(1, tone - 1)
    elif streak == 1:
        tone = min(3, tone + 1)
    return WOOD[tone]


CRACKS = [[(3, 6), (4, 7), (4, 8), (5, 9)], [(20, 19), (21, 20), (22, 20), (23, 21)], [(27, 3), (26, 4), (26, 5)]]


def bone_texel(x, y):
    """Smooth layers of old bone: long clusters in three close swatches, with a few hand-placed cracks."""
    if any((x, y) in crack for crack in CRACKS):
        return WEATHERED[1]
    if any((x, y - 1) in crack for crack in CRACKS):
        return WEATHERED[5]
    row = (y + (hash2(x // 5, 0, 9) % 2)) // 2
    pick = hash2((x + row * 3) // 6, row, 21) % 9
    return WEATHERED[5 if pick < 2 else 3 if pick < 4 else 4]


def fittings_texel(x, y):
    if y < 16:
        edge = y % 8
        tone = 4 if edge == 0 else 3 if edge < 3 else 2 if edge < 6 else 1
        stain = hash2(x // 2, y // 2, 4) % 9
        return GOLD[max(1, tone - 1) if stain == 0 else min(4, tone + 1) if stain == 1 and edge < 6 else tone]
    edge = y % 4
    tone = 3 if edge == 0 else 2 if edge < 3 else 1
    return IRON[tone - 1 if hash2(x // 2, y, 6) % 7 == 0 else tone]


def cutter_grip_texel(x, y):
    """A rounded grip every eight columns: lit along its middle, dark at its edges, with a worn fleck here and there."""
    column = x % 8
    tone = (1, 2, 3, 3, 2, 2, 1, 0)[column]
    fleck = hash2(column, y // 3, 8) % 9
    if fleck == 0 and 1 < column < 5:
        tone += 1
    elif fleck == 1 and 0 < column < 6:
        tone -= 1
    return GRIP[tone]


# ---- the models -----------------------------------------------------------------------------------

SIDES = ("north", "south", "west", "east", "up", "down")


def box(lo, hi, texture, uv=(0, 0), turn=None, skip=()):
    """One element whose faces each crop the tile at uv (0..16) by the face's own size."""
    dx, dy, dz = (hi[i] - lo[i] for i in range(3))
    spans = {"north": (dx, dy), "south": (dx, dy), "west": (dz, dy), "east": (dz, dy), "up": (dx, dz), "down": (dx, dz)}
    faces = {}
    for side in SIDES:
        if side in skip:
            continue
        w, h = spans[side]
        u, v = min(uv[0], 16 - w), min(uv[1], 16 - h)
        # ModelBaker mirrors a tile's u on the four sides and its v on top and bottom: undo it, so uv is the tile's own
        if side in ("up", "down"):
            v = 16 - v - h
        else:
            u = 16 - u - w
        faces[side] = {"texture": texture, "uv": [round(c, 4) for c in (u, v, u + w, v + h)]}
    element = {"from": list(lo), "to": list(hi), "faces": faces}
    if turn:
        axis, angle, origin = turn
        element["rotation"] = {"origin": list(origin), "axis": axis, "angle": angle}
    return element


def saw():
    """The handsaw hung by its grip in front of the outer leg, teeth outward."""
    blade, grip = "#saw_blade", "#saw_grip"
    parts = [
        # The peg in the apron, through the finger hole
        box((13.0, 11.3, 0.1), (14.0, 12.3, 2.0), grip, (4, 4), skip=("south",)),
        # The grip: a closed loop
        box((11.6, 12.3, 0.2), (15.4, 13.4, 1.0), grip, (0, 0)),
        box((11.3, 9.4, 0.25), (12.6, 12.6, 0.95), grip, (2, 2)),
        box((14.4, 9.4, 0.25), (15.7, 12.6, 0.95), grip, (6, 2)),
        box((11.5, 8.0, 0.15), (15.6, 9.9, 1.05), grip, (0, 8)),
        # Two rivets through the cheek, one above the other
        box((13.2, 9.0, 0.05), (13.8, 9.6, 0.3), blade, (0, 0)),
        box((13.2, 8.1, 0.05), (13.8, 8.7, 0.3), blade, (0, 0)),
        # The blade, narrowing toward the tip
        box((11.7, 5.2, 0.35), (15.2, 8.0, 0.85), blade, (0, 0)),
        box((11.7, 2.7, 0.35), (14.7, 5.2, 0.85), blade, (0, 3)),
        box((11.7, 0.3, 0.35), (14.2, 2.7, 0.85), blade, (0, 6)),
    ]
    # Teeth: squares on their corner, half sunk in the cutting edge
    for x, y in ((15.2, 7.3), (15.2, 6.0), (14.7, 4.6), (14.7, 3.4), (14.2, 2.15), (14.2, 0.95)):
        parts.append(box((x - 0.5, y - 0.5, 0.4), (x + 0.5, y + 0.5, 0.8), blade, (1.5, 8), ("z", 45, (x, y, 0.6))))
    return parts


def jaw():
    """The jawbone clamped to the bench's edge: its branches grip the top, the toothed chin juts out under the drawer."""
    bone, metal = "#jaw_bone", "#jaw_fittings"
    parts = [
        # The chin and its lower lip
        box((6.6, 3.7, 0.2), (13.4, 7.3, 3.4), bone, (2, 0)),
        box((7.7, 2.7, 0.7), (12.3, 3.8, 2.9), bone, (0, 8)),
        # The gold band about the chin
        box((8.8, 2.4, 0.05), (11.2, 7.6, 3.6), metal, (0, 0)),
        # The clamp's screw under it, with its cross handle
        box((9.5, 0.9, 1.5), (10.5, 2.5, 2.5), metal, (0, 9)),
        box((7.0, 0.4, 1.65), (13.0, 1.1, 2.35), metal, (2, 12)),
        box((6.3, 0.15, 1.4), (7.1, 1.35, 2.6), metal, (6, 8)),
        box((12.9, 0.15, 1.4), (13.7, 1.35, 2.6), metal, (6, 8)),
    ]
    for side in (-1, 1):
        def piece(xs, ys, zs, texture, uv, turn=None):
            """A mirrored piece: xs run outward from the jaw's middle."""
            x0, x1 = (10 + xs[0], 10 + xs[1]) if side > 0 else (10 - xs[1], 10 - xs[0])
            mid = [(x0 + x1) / 2, (ys[0] + ys[1]) / 2, (zs[0] + zs[1]) / 2]
            parts.append(box((x0, ys[0], zs[0]), (x1, ys[1], zs[1]), texture, uv, turn and ("z", turn * side, mid)))

        # The cheek turns the chin up into the branch, which rises past the drawer to a hinge knob and an inner spur
        piece((2.6, 5.5), (4.3, 9.2), (0.3, 2.9), bone, (1, 5), -22.5)
        piece((3.5, 5.7), (7.6, 14.4), (0.15, 1.6), bone, (4, 0))
        piece((4.5, 6.0), (14.2, 15.9), (0.05, 1.3), bone, (8, 12))
        piece((2.9, 3.9), (12.9, 15.3), (0.2, 1.3), bone, (12, 8))
        # The iron strap that holds the branch to the bench's edge
        piece((2.7, 5.9), (11.6, 12.8), (0.0, 1.7), metal, (0, 8))
        # A fang with a gold cap, and two teeth toward the middle
        piece((2.3, 3.7), (6.9, 9.2), (0.35, 1.45), bone, (10, 0))
        piece((2.2, 3.8), (9.0, 10.3), (0.25, 1.48), metal, (0, 0))
        piece((2.5, 3.5), (10.2, 11.3), (0.4, 1.35), metal, (0, 0))
        piece((1.25, 2.15), (6.9, 9.1), (0.45, 1.35), bone, (12, 0))
        piece((0.15, 1.05), (6.9, 8.7), (0.45, 1.35), bone, (12, 0))
    return parts


def wirecutter():
    """The wirecutter lying open on the table top behind the vise: jaws toward the wall, grips toward the worker."""
    blade, grip = "#cutter_blade", "#cutter_grip"
    parts = [
        # The joint, and the rivet standing out of it
        box((5.9, 16.0, 6.9), (8.1, 17.0, 9.1), blade, (0, 0), skip=("down",)),
        box((6.6, 17.0, 7.6), (7.4, 17.3, 8.4), blade, (0, 2), skip=("down",)),
    ]
    for side in (-1, 1):
        def piece(xs, zs, height, texture, uv, turn):
            """A mirrored piece: xs run outward from the joint, and turn swings its far end outward."""
            x0, x1 = (7 + xs[0], 7 + xs[1]) if side > 0 else (7 - xs[1], 7 - xs[0])
            origin = ((x0 + x1) / 2, 16.0, (zs[0] + zs[1]) / 2)
            parts.append(box((x0, 16.0, zs[0]), (x1, 16.0 + height, zs[1]), texture, uv,
                             ("y", turn * side, origin), skip=("down",)))

        # A jaw, narrowing to its tip, then the arm behind the joint and its grip
        piece((0.35, 1.95), (8.6, 11.3), 0.85, blade, (0, 4), 22.5)
        piece((0.75, 1.75), (11.0, 13.0), 0.75, blade, (0, 7), 0)
        piece((0.7, 1.6), (5.3, 7.3), 0.7, blade, (0, 10), -45)
        piece((1.5, 2.9), (2.4, 6.0), 1.0, grip, (0, 0), 0)
    return parts


def upgraded(source, target, note, textures, elements):
    text = (MODELS / source).read_bytes().replace(b"\r\n", b"\n").decode("utf-8")
    comment = "  // North-facing joiner bench. The vise half meets the drawer half along its west edge.\n"
    last_texture = text.index("\n  },\n  \"elements\"")
    tail = "\n    }\n  ]\n}"
    assert comment in text and text.rstrip().endswith(tail), source
    body = text.rstrip()[:-len(tail)]
    added = "".join(',\n    "%s": "%s"' % t for t in textures)
    body = body[:last_texture] + added + body[last_texture:]
    body = body.replace(comment, comment + note)
    out = body + "\n    }"
    for e in elements:
        out += ",\n    {\n      \"from\": %s, \"to\": %s,\n" % (json.dumps(e["from"]), json.dumps(e["to"]))
        if "rotation" in e:
            r = e["rotation"]
            out += '      "rotation": { "origin": %s, "axis": "%s", "angle": %s },\n' % (
                json.dumps(r["origin"]), r["axis"], json.dumps(r["angle"]))
        lines = ['        "%s": { "texture": "%s", "uv": %s }' % (side, f["texture"], json.dumps(f["uv"]))
                 for side, f in e["faces"].items()]
        out += '      "faces": {\n' + ",\n".join(lines) + "\n      }\n    }"
    out += "\n  ]\n}\n"
    (MODELS / target).write_bytes(out.replace("\n", "\r\n").encode("utf-8"))


def write_wirecutter():
    tile(cutter_grip_texel).save(BLOCKS / "workbench_cutter_grip.png")
    upgraded("workbench.json", "workbench_wirecutter.json",
             "  // The bench as it is, plus the wirecutter upgrade (tools/generate-workbench-upgrade-art.py).\n",
             [("cutter_blade", "workbench_saw_blade"), ("cutter_grip", "workbench_cutter_grip")], wirecutter())


def main():
    write_wirecutter()
    if "wirecutter" in sys.argv[1:]:
        return
    icon().save(ITEMS / "kings_jaw.png")
    for name, texel in (("saw_blade", blade_texel), ("saw_grip", grip_texel), ("jaw_bone", bone_texel),
                        ("jaw_fittings", fittings_texel)):
        tile(texel).save(BLOCKS / f"workbench_{name}.png")
    upgraded("workbench.json", "workbench_saw.json",
             "  // The bench as it is, plus the bronze handsaw upgrade (tools/generate-workbench-upgrade-art.py).\n",
             [("saw_blade", "workbench_saw_blade"), ("saw_grip", "workbench_saw_grip")], saw())
    upgraded("workbench_side.json", "workbench_side_jaw.json",
             "  // The half as it is, plus the King's Jaw upgrade (tools/generate-workbench-upgrade-art.py).\n",
             [("jaw_bone", "workbench_jaw_bone"), ("jaw_fittings", "workbench_jaw_fittings")], jaw())


if __name__ == "__main__":
    main()
