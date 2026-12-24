"""Placeholder saddles of the rideable mounts: a group named "saddle" under the Torso group of models/entity/camel.bbmodel
(a leather seat over the hump on a red-brown blanket, with a girth and bronze stirrups) and of models/entity/dragonfly.bbmodel
(a light pad and seat on the thorax, its one strap run between the wing roots), and the camel's second seat, a group named
"saddle2" (a low pillion pad on the haunch behind the hump, with a cantle and a short blanket). The code hides each group
while its saddle is not worn.

It only adds: its elements go last in each file's element list, its group last in Torso, and its texels in the skin's empty
rows (the camel's embedded skin, dragonfly.png). A re-run takes its own additions out first, so the rest of both files
stays as it was, byte for byte; edit the animals freely and run it again. generate-critter-models.py writes the dragonfly
without a saddle: run this script after it. Deterministic. Run from the repo root: python tools/generate-saddle-art.py
(--check compares).

The riders' seats, in model units (16 a block, +X right, -Z front): camel (0, 34.9, 2.4) and behind it (0, 29.6, 9.6),
dragonfly (0, 15.3, 0).
"""
import base64
import io
import json
import re
import sys
from pathlib import Path

from PIL import Image

from lowpoly_kit import Rig, ramp

MODELS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "models" / "entity"

# Dark to light. The leather is the leather armor icons' ramp, the metal the bronze sprites'
LEATHER = ramp("301c19 49291f 633626 80492e 995f3c b07a4e c99565")
CLOTH = ramp("3b1119 5e1b20 842b27 aa432f cb6640")
TRIM = ramp("9a6a2c dba650 f3d58e")
BRONZE = ramp("4b2a0f 7f541e b37b2f d9a550 ffe0a0")


def lit(t):
    """How a face catches the light, in ramp steps: the top one up, the underside two down."""
    return 1 if t.ny > 0.6 else -2 if t.ny < -0.5 else 0


def pick(shades, level):
    return shades[max(0, min(len(shades) - 1, level))]


def edge(t):
    return min(t.x, t.w - 1 - t.x, t.y, t.h - 1 - t.y)


# ---- painters ----

def leather(base=3):
    """Plain hide: a lit upper rim, dark borders, and a broad fold of shade toward the bottom."""
    def paint(t):
        level = base + lit(t)
        if t.w < 3 or t.h < 3:
            return pick(LEATHER, level - (t.y == t.h - 1))
        if t.y == 0:
            return pick(LEATHER, level + 1)
        if edge(t) == 0:
            return pick(LEATHER, level - 2)
        return pick(LEATHER, level - (t.y * 3 >= t.h * 2) + (t.y == 1 and t.x * 2 < t.w))
    return paint


def flap(hem):
    """The skirt down the blanket, one piece over its bends: a dark border with a line of stitches inside it."""
    def paint(t):
        if abs(t.nx) < 0.35 and t.ny < 0.6:
            return LEATHER[1]
        row, side = int((t.py - hem) * 2), min(t.x, t.w - 1 - t.x)
        if side == 0 or row <= 0:
            return LEATHER[1]
        if side == 1 or row == 1:
            return LEATHER[6 if (row if side == 1 else t.x) % 2 else 2]
        return LEATHER[5 if row > 14 else 4 if row > 7 else 3]
    return paint


def seat(t):
    """The seat's top: worn bright along the middle, dark at the sides, two seams across."""
    if abs(t.nz) > 0.6:
        return LEATHER[2]
    if t.ny < 0.35:
        return LEATHER[4 if t.y == 0 else 1 if t.y == t.h - 1 else 2]
    across = abs(t.px)
    level = 4 if across < 1 else 3
    return pick(LEATHER, level - (t.y == t.h - 1))


def bronze(t):
    level = 2 + lit(t) + (t.y == 0) + (t.x == 0 and t.ny > -0.5) - (t.y == t.h - 1 and t.h > 1)
    return pick(BRONZE, level)


def buckle(t):
    if abs(t.nx) > 0.6 and t.w > 2 and t.h > 2 and edge(t) > 0:
        return LEATHER[0] if t.y != t.h // 2 else BRONZE[4]
    return bronze(t)


def weave(hem):
    """The blanket: broad woven bands with a row of diamonds above the hem at a height."""
    def paint(t):
        if abs(t.nx) < 0.35 and t.ny < 0.6:
            return pick(CLOTH, 1 if t.ny > -0.5 else 0)
        row = int((t.py - hem) * 2)
        column = int((t.pz + 40) * 2)
        shade = 2
        if row == 0:
            return TRIM[1 if column % 2 else 0]
        if row == 1:
            return CLOTH[0]
        if 2 <= row <= 6:
            reach = abs(column % 6 - 3) + abs(row - 4)
            return TRIM[2] if reach == 0 else TRIM[1] if reach == 2 else CLOTH[1] if reach > 2 else CLOTH[3]
        if row in (7, 10):
            return CLOTH[0]
        if row in (8, 9):
            return CLOTH[4 if row == 9 else 3]
        # The plain cloth, ribbed a step apart
        return pick(CLOTH, shade + (column % 5 == 0) - (column % 5 == 2))
    return paint


def fringe(t):
    """Threads with gaps between them."""
    if t.ny > 0.5 or t.ny < -0.5 or abs(t.nz) > 0.5:
        return None
    return None if t.x % 2 else TRIM[1 if t.y == 0 else 0]


# ---- shapes ----

def panel(rig, name, side, levels, paint, bottom=True):
    """A thick strip that hangs down one side of the body. levels, from the top: (outer x, y, inner x, y, front z, back z)."""
    for n in range(len(levels) - 1):
        points = []
        for ox, oy, ix, iy, front, back in levels[n:n + 2]:
            points += [[side * ox, oy, front], [side * ox, oy, back], [side * ix, iy, front], [side * ix, iy, back]]
        middle = [sum(p[i] for p in points) / 8 for i in range(3)]
        faces = [("outer", (0, 1, 5, 4), [0, 0, -side], middle), ("inner", (2, 3, 7, 6), [0, 0, side], middle),
                 ("front", (0, 2, 6, 4), [side, 0, 0], middle), ("back", (1, 3, 7, 5), [-side, 0, 0], middle)]
        if bottom and n == len(levels) - 2:
            faces.append(("bottom", (4, 5, 7, 6), [0, 0, 1], middle))
        rig.mesh("%s_%s%d" % (name, "right" if side > 0 else "left", n), "saddle", points, faces, paint)


def seat_loft(rig, rings):
    """rings, front to back: (z, half width at the foot, foot y, half width at the top, top y)."""
    rig.loft("saddle_seat", "saddle", [[[-foot, low, z], [-foot * 0.96, high - 0.8, z], [-top, high, z],
                                        [top, high, z], [foot * 0.96, high - 0.8, z], [foot, low, z]]
                                       for z, foot, low, top, high in rings], seat)


def camel_saddle():
    rig = Rig("camel_saddle", 256, 2, top=136)
    rig.bone("saddle", (0, 27, 2))
    seat_loft(rig, [(-1.6, 2.7, 32.0, 1.3, 36.3), (-0.2, 3.1, 33.0, 1.5, 35.2), (2.4, 3.3, 33.2, 1.9, 34.9),
                    (4.8, 3.3, 33.0, 2.0, 35.4), (6.4, 2.9, 31.9, 1.9, 36.4)])
    rig.box("saddle_cantle", "saddle", (-2.8, 34.6, 5.4), (2.8, 37.6, 6.8), leather(3), turn=(22.5, 0, 0), top=0.72)
    rig.box("saddle_horn", "saddle", (-1.1, 35.2, -2.1), (1.1, 37.6, -0.6), leather(3), turn=(-22.5, 0, 0), top=0.8)
    rig.box("saddle_horn_cap", "saddle", (-1.2, 37.3, -3.0), (1.2, 38.3, -1.0), bronze, turn=(-22.5, 0, 0), top=0.7)
    for side in (1, -1):
        where = "right" if side > 0 else "left"
        panel(rig, "saddle_blanket", side, [(2.75, 33.75, 2.35, 33.35, -0.3, 5.5), (3.95, 31.2, 3.4, 31.1, -2.6, 6.8),
                                            (5.75, 27.3, 5.15, 27.2, -4.0, 7.6), (6.2, 20.5, 5.75, 20.5, -4.0, 7.6)],
              weave(20.5))
        rig.box("saddle_fringe_" + where, "saddle", (side * 5.95 - 0.1, 19.3, -4.0), (side * 5.95 + 0.1, 20.5, 7.6), fringe)
        panel(rig, "saddle_flap", side, [(3.35, 33.9, 2.9, 33.6, 0.2, 5.0), (4.4, 31.3, 3.95, 31.2, -0.4, 5.6),
                                         (6.15, 27.35, 5.75, 27.3, -0.2, 5.4), (6.4, 24.0, 5.97, 24.0, 0.8, 4.8)],
              flap(24.0))
        panel(rig, "saddle_strap", side, [(4.75, 31.3, 4.4, 31.3, 2.4, 3.6), (6.5, 27.4, 6.15, 27.35, 2.4, 3.6),
                                          (6.8, 22.0, 6.4, 22.0, 2.4, 3.6)], leather(2))
        for end, lean in ((1.5, 22.5), (4.5, -22.5)):
            rig.box("saddle_stirrup_%s_%s" % (where, "front" if end < 3 else "back"), "saddle",
                    (side * 6.7 - 0.35, 18.9, end - 0.3), (side * 6.7 + 0.35, 22.4, end + 0.3), bronze,
                    turn=(lean, 0, 0))
        rig.box("saddle_tread_" + where, "saddle", (side * 6.8 - 0.8, 18.6, 0.6), (side * 6.8 + 0.8, 19.2, 5.4), bronze)
        panel(rig, "saddle_girth", side, [(5.2, 23.0, 4.75, 23.0, 0.5, 1.8), (4.85, 16.6, 4.4, 17.0, 0.5, 1.8)], leather(2))
        rig.box("saddle_buckle_" + where, "saddle", (side * 5.1 - 0.3, 17.6, 0.2), (side * 5.1 + 0.3, 19.6, 2.1), buckle)
    rig.box("saddle_girth_belly", "saddle", (-4.85, 16.6, 0.5), (4.85, 17.0, 1.8), leather(2))
    pillion(rig)
    return rig


def pillion(rig):
    """The camel's rear seat: a pad on the haunch, its front tucked against the hump's back slope, low enough that the
    front rider's cantle stays clear of the rear rider's chest; a cantle to hold and a short blanket down each flank."""
    rig.bone("saddle2", (0, 27, 9.6))
    rig.loft("saddle2_seat", "saddle2", [[[-foot, low, z], [-foot * 0.96, high - 0.8, z], [-top, high, z],
                                          [top, high, z], [foot * 0.96, high - 0.8, z], [foot, low, z]]
                                         for z, foot, low, top, high in [(7.4, 3.6, 27.6, 2.2, 30.5),
                                                                          (8.4, 3.9, 27.2, 2.2, 29.8),
                                                                          (9.6, 4.0, 27.0, 2.3, 29.6),
                                                                          (10.8, 3.9, 27.0, 2.3, 29.9),
                                                                          (11.6, 3.5, 26.6, 2.0, 30.6)]], seat)
    rig.box("saddle2_cantle", "saddle2", (-2.2, 29.9, 11.0), (2.2, 32.0, 11.9), leather(3), turn=(22.5, 0, 0), top=0.72)
    for side in (1, -1):
        where = "right" if side > 0 else "left"
        panel(rig, "saddle2_blanket", side, [(3.95, 28.9, 3.55, 28.7, 7.2, 11.7), (4.95, 26.8, 4.55, 26.7, 6.8, 12.0),
                                             (5.2, 21.2, 4.8, 21.2, 6.8, 12.0)], weave(21.2))
        rig.box("saddle2_fringe_" + where, "saddle2", (side * 5.0 - 0.1, 20.0, 6.8), (side * 5.0 + 0.1, 21.2, 12.0),
                fringe)
        panel(rig, "saddle2_strap", side, [(4.4, 28.4, 4.05, 28.3, 8.9, 10.1), (5.35, 26.6, 5.0, 26.6, 8.9, 10.1),
                                           (5.5, 22.4, 5.1, 22.4, 8.9, 10.1)], leather(2))


def dragonfly_saddle():
    rig = Rig("dragonfly_saddle", 256, 2, top=112)
    rig.bone("saddle", (0, 13, 0))

    def cloth(t):
        """Too small for the camel's diamonds: ribbed cloth, a dark hem and a row of bright stitches above it."""
        rib = int((t.pz + 40) * 2) % 4
        if t.ny > 0.6:
            return CLOTH[0 if edge(t) == 0 else 3 if rib < 2 else 2]
        if t.y == t.h - 1:
            return CLOTH[0]
        if t.y == t.h - 2:
            return TRIM[1] if (rib if abs(t.nz) < 0.5 else t.x) % 2 else CLOTH[1]
        return CLOTH[2]

    # The pad wraps the thorax's ridge (5 wide, up to y 14, z -4 to 4): two sloped sides and the flat between them
    rig.loft("saddle_pad", "saddle", [[[-3.75, 13.02, z], [-3.0, 14.4, z], [3.0, 14.4, z], [3.75, 13.02, z]]
                                      for z in (-4.4, 4.4)], cloth)
    seat_loft(rig, [(-3.0, 1.9, 14.2, 1.0, 16.4), (-1.8, 2.2, 14.2, 1.2, 15.6), (0.0, 2.4, 14.2, 1.4, 15.3),
                    (1.8, 2.4, 14.2, 1.4, 15.7), (3.0, 2.1, 14.2, 1.3, 16.5)])
    rig.box("saddle_cantle", "saddle", (-1.9, 15.6, 2.5), (1.9, 17.6, 3.3), leather(3), turn=(22.5, 0, 0), top=0.7)
    rig.box("saddle_horn", "saddle", (-0.9, 16.0, -3.4), (0.9, 17.6, -2.4), bronze, turn=(-22.5, 0, 0), top=0.7)
    for side in (1, -1):
        panel(rig, "saddle_strap", side, [(3.9, 13.5, 3.5, 13.4, -0.85, -0.15), (4.25, 13.05, 3.9, 12.9, -0.85, -0.15),
                                          (3.98, 11.0, 3.68, 11.0, -0.85, -0.05), (3.15, 4.7, 2.85, 5.0, 0.3, 1.4)],
              leather(3))
        rig.box("saddle_buckle_" + ("right" if side > 0 else "left"), "saddle", (side * 3.75 - 0.3, 8.4, -0.5),
                (side * 3.75 + 0.3, 10.0, 1.0), buckle, turn=(0, 0, side * -7.0))
    rig.box("saddle_strap_belly", "saddle", (-3.15, 4.7, 0.3), (3.15, 5.0, 1.4), leather(2))
    return rig


# ---- splicing: text in, text out, so nothing else in a file moves ----

def end_of(text, start):
    """The index after the JSON value that starts at an index."""
    return json.JSONDecoder().raw_decode(text, start)[1]


def last_in(text, start):
    """The index just after the last value of the array that starts at an index."""
    close = end_of(text, start) - 1
    return len(text[:close].rstrip())


def unsaddled(text):
    """The file without what an earlier run added."""
    while True:
        found = re.search(r',\s*(?=\{"name":"saddle\d*[_"]|\{"uuid":"[0-9a-f-]+","name":"saddle\d*")', text)
        if not found:
            break
        text = text[:found.start()] + text[end_of(text, found.end()):]
    assert '"saddle' not in text, "a saddle this script did not write is in the file: take it out by hand first"
    return text


def saddled(text, rig, gap):
    """gap: what stands before each added value, in the file's own layout."""
    made = json.loads(rig.build({}))
    model = json.loads(text)
    split = "groups" in model
    names = {g["uuid"]: g["name"] for g in model.get("groups", [])}
    torso = model["outliner"][0]
    assert (names[torso["uuid"]] if split else torso["name"]) == "Torso"

    def insert(at, values):
        return text[:at] + "".join("," + gap + json.dumps(v, separators=(",", ":")) for v in values) + text[at:]

    # One root bone per saddle ("saddle", then "saddle2" and on), each its own group under Torso
    for node, group in zip(made["outliner"], made["groups"]):
        # From Blockbench 5 on the outliner holds only ids and the groups array the rest; before, the outliner holds it
        # all. The uuid leads there, so a later run knows its own node
        entry = {"uuid": node["uuid"], "name": group["name"], "isOpen": False, "children": node["children"]}
        if not split:
            entry.update({k: group[k] for k in ("origin", "rotation", "color", "export", "visibility")})
        start = re.search(r'"outliner"\s*:\s*\[\s*\{', text).end()
        children = re.compile(r'"children"\s*:\s*').search(text, start).end()
        text = insert(last_in(text, children), [entry])
        if split:
            text = insert(last_in(text, re.search(r'"groups"\s*:\s*', text).end()), [group])
    return insert(last_in(text, re.search(r'"elements"\s*:\s*', text).end()), made["elements"])


def painted(png, rig):
    """The skin with the rig's rows laid in. Everything above them, clear texels included, stays as it is."""
    skin = Image.open(io.BytesIO(png)).convert("RGBA")
    below = (0, rig.top, skin.width, skin.height)
    skin.paste(rig.sheet.crop(below), below)
    out = io.BytesIO()
    skin.save(out, "PNG")
    return out.getvalue()


def main():
    camel, dragonfly = MODELS / "camel.bbmodel", MODELS / "dragonfly.bbmodel"
    out = {}

    rig = camel_saddle()
    text = saddled(unsaddled(camel.read_bytes().decode("utf-8")), rig, "")
    head = "data:image/png;base64,"
    source = json.loads(text)["textures"][0]["source"]
    skin = base64.b64encode(painted(base64.b64decode(source[len(head):]), rig)).decode("ascii")
    assert text.count(source) == 1
    out[camel] = text.replace(source, head + skin).encode("utf-8")

    rig = dragonfly_saddle()
    raw = dragonfly.read_bytes().decode("utf-8")
    out[dragonfly] = saddled(unsaddled(raw), rig, ("\r\n" if "\r\n" in raw else "\n") + " " * 8).encode("utf-8")
    skin = dragonfly.with_suffix(".png")
    out[skin] = painted(skin.read_bytes(), rig)

    stale = 0
    for path, data in out.items():
        if "--check" in sys.argv:
            same = path.read_bytes() == data
            stale += not same
            print("%s: %s" % (path.name, "ok" if same else "differs"))
        else:
            path.write_bytes(data)
            print("%s: %d bytes" % (path.name, len(data)))
    return 1 if stale else 0


if __name__ == "__main__":
    sys.exit(main())
