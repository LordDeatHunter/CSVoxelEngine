"""Healed scars of the player's character: a paint per scar in the layout of the body's skin (assets/models/player/scars/<id>.png)
and its data file (assets/data/look/scars/<id>.json).

    python -I tools/generate-player-scars.py              (writes the files, removes those of scars that are gone)
    python -I tools/generate-player-scars.py --check      (exit 1 if any file differs)

A scar is a raised line: a light core, thickest in its middle, with a dark notch on the side away from the light. All of it is
gray, so it takes the color of the skin (160 is the color itself).
Strokes are drawn round a part, not on the sheet: column 0 is the front's edge toward -X, then come the front, the +X side, the
back and the -X side, each row going down. So a cut runs over an edge of the body wherever the sheet has put the next face. What
exists on both sides is drawn for the right one (+X) and mirrored; the left one is cut a texel higher and its cross marks lie
elsewhere, so that a pair does not look stamped.
Rows of a shin and a forearm next to the joint are drawn once more on the joint's round head: keep scars from row 8 down there. An
eye's cuts stay off the nose's and above row 20, over what may lie under the eye; only the long one goes on to the cheek. They
cross the middle of the eye: the game lays them over the brow, the lids and the lashes, never over the eyeball.
"""
import io
import json
import sys
from pathlib import Path

from PIL import Image

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"
PAINTS = ASSETS / "models" / "player" / "scars"
DATA = ASSETS / "data" / "look" / "scars"
SHEET = (224, 176)

# ---- where the parts lie in the skin (RECTS of generate-player-body.py) ----

# Each face in the order round the part: its first column in the sheet, its first row, the way its columns run
HEAD = (32, 32, [(32, 0, 1), (31, 0, -1), (96, 0, 1), (95, 0, -1)])
TORSO = (32, 40, [(16, 64, 1), (0, 64, 1), (64, 64, 1), (48, 64, 1)])
SIDES = ("right", "left")


def limb(left, row):
    return 12, 24, [(left + 12, row, 1), (left, row, 1), (left + 36, row, 1), (left + 24, row, 1)]


LIMBS = {"upper_arm": {"right": limb(48, 104), "left": limb(0, 104)}, "forearm": {"right": limb(48, 140), "left": limb(0, 140)},
         "thigh": {"right": limb(176, 0), "left": limb(128, 0)}, "shin": {"right": limb(176, 36), "left": limb(128, 36)}}
LIMBS["hand"] = LIMBS["forearm"]


class Surface:
    """The four sides of a part, unrolled."""
    def __init__(self, face, rows, faces):
        self.face, self.rows, self.faces = face, rows, faces
        self.widths = [32, 16, 32, 16] if faces is TORSO[2] else [face] * 4
        self.round = sum(self.widths)

    def texel(self, column, row):
        if not 0 <= row < self.rows:
            sys.exit("a scar runs off its part at row %d" % row)
        column %= self.round
        for (u, v, way), width in zip(self.faces, self.widths):
            if column < width:
                return u + way * column, v + row
            column -= width


# ---- strokes ----

# LID: beside a cut through the brow, which it must part, so far lighter than the brow (92) is
NOTCH, SHADE, LID, CORE, RIDGE = 92, 120, 136, 208, 232


def ease(t):
    return t * t * (3 - 2 * t)


class Scar:
    def __init__(self):
        self.texels = {}

    def put(self, column, row, gray, over=True):
        if over or (column, row) not in self.texels:
            self.texels[column, row] = gray

    def cut(self, points, thick=2, marks=(), reach=2, notch=None, pits=False):
        """A cut through the points (column, row). thick: texels across its middle; marks: where along it (0..1) the short cross
        marks of old stitches lie, reach: how far they stick out; notch: the shade beside it;
        pits: the marks are only the dark pits on both sides that the thread left."""
        steep = abs(points[-1][1] - points[0][1]) >= abs(points[-1][0] - points[0][0])
        along, across = (1, 0) if steep else (0, 1)
        if points[0][along] > points[-1][along]:
            points = points[::-1]
        first, last = round(points[0][along]), round(points[-1][along])
        deep = notch or (NOTCH if thick > 1 else SHADE)
        core, edge = [], []
        for step in range(first, last + 1):
            t = (step - first) / max(1, last - first)
            for a, b in zip(points, points[1:]):
                if a[along] <= step <= b[along]:
                    share = (step - a[along]) / max(1e-6, b[along] - a[along])
                    middle = a[across] + (b[across] - a[across]) * share
                    break
            else:
                middle = points[0][across] if step < points[0][along] else points[-1][across]
            swell = ease(min(1, 3 * min(t, 1 - t)))
            width = max(1, round(1 + (thick - 1) * swell))
            low = round(middle - (width - 1) / 2)
            for i in range(width):
                core.append((step, low + i, width, i))
            # The light comes from the viewer's upper left: high columns, low rows
            dark = low - 1 if steep else low + width
            if 0 < t < 1 or last - first < 4:
                edge.append((step, dark, deep if 0.18 < t < 0.82 else max(deep, SHADE)))
        put = (lambda s, c, g, o: self.put(c, s, g, o)) if steep else (lambda s, c, g, o: self.put(s, c, g, o))
        if pits:
            edge = []
        for step, column, gray in edge:
            put(step, column, gray, False)
        for step, column, width, i in core:
            lit = i == width - 1 if steep else i == 0
            put(step, column, RIDGE if lit and width > 1 else CORE, True)
        for t in marks:
            step = round(first + (last - first) * t)
            row = [column for at, column, _, _ in core if at == step]
            low, high = min(row), max(row)
            if pits:
                put(step, low - 1, NOTCH, False)
                put(step, high + 1, NOTCH, False)
                continue
            for i in range(1, reach + 1):
                for column in (low - i, high + i):
                    put(step, column, CORE, True)
                    put(step + 1, column, NOTCH, False)


def mirrored(strokes, face, lift):
    return [dict(stroke, points=[(face - 1 - c, r - lift) for c, r in stroke["points"]],
                 marks=[1 - t for t in stroke.get("marks", ())]) for stroke in strokes]


def cut(*points, **how):
    return {"points": list(points), **how}


# ---- the scars: per place, id: (name, strokes) ----
# The face: the right eye lies in columns 19 to 24 and rows 9 to 17, the nose in 13 to 18, the mouth in 9 to 22 from row 21

EYE = {
    "small": ("Small Cut", [cut((20, 8), (23, 19), thick=1, notch=LID)]),
    "long": ("Long Deep Cut", [cut((21.4, 3), (21.4, 9), (22.4, 16), (23, 23), thick=2, notch=SHADE)]),
    "two": ("Two Cuts", [cut((20, 8), (22, 19), thick=1, notch=LID), cut((23, 7), (25, 19), thick=1, notch=LID)]),
    "three": ("Three Cuts", [cut((19, 9), (21, 15), thick=1, notch=LID), cut((21, 7), (23, 19), thick=1, notch=LID),
                             cut((24, 8), (26, 18), thick=1, notch=LID)]),
}
UNDER_EYE = {
    "cut": ("Cut", [cut((23, 22), (26, 22), (30, 21), thick=1)]),
    "notches": ("Notches", [cut((23, 21), (24, 23), thick=1), cut((26, 21), (27, 23), thick=1)]),
}
CHEEK = {
    "cut": ("Cut", [cut((24, 29), (28, 27), (34, 24), thick=2)]),
    "crossed": ("Crossed Cuts", [cut((24, 30), (28, 27), (33, 24), thick=2), cut((26, 25), (29, 27), (31, 30), thick=1)]),
    "two": ("Two Cuts", [cut((24, 27), (28, 25), (32, 24), thick=1), cut((25, 30), (29, 28), (34, 27), thick=2)]),
}
NOSE = {
    "cut": ("Cut", [cut((12, 16), (18, 16), thick=1, notch=NOTCH)]),
    "stitched": ("Stitched Cut", [cut((12, 16), (18, 16), thick=1, marks=(0.17, 0.83), pits=True)]),
}
FOREHEAD = {
    "cut": ("Cut", [cut((13, 5), (15, 4), (18, 3), thick=2)]),
    "two": ("Two Cuts", [cut((13, 3), (15, 3), (18, 2), thick=1), cut((13, 7), (16, 6), (18, 6), thick=1)]),
}
LIP = {
    "small": ("Small Cut", [cut((19, 21), (19, 26), thick=1)]),
    "long": ("Long Cut", [cut((20, 21), (19, 24), (19, 26), thick=2)]),
}
CHIN = {
    "cut": ("Cut", [cut((12, 30), (15, 29), (18, 28), thick=2)]),
    "split": ("Split Chin", [cut((16, 28), (15, 31), thick=2)]),
}
# The torso: columns 0 to 31 are the front, 32 to 47 its right side, 48 to 79 the back
NECK = {
    "cut": ("Cut", [cut((9, 3), (15, 4), (22, 2), thick=2)]),
    "stitched": ("Stitched Cut", [cut((8, 3), (15, 4), (23, 3), thick=2, marks=(0.2, 0.5, 0.8), reach=1)]),
}
CHEST = {
    "cut": ("Cut", [cut((19, 16), (24, 12), (29, 10), thick=2)]),
    "crossed": ("Crossed Cuts", [cut((19, 16), (24, 12), (29, 9), thick=3), cut((21, 9), (24, 13), (28, 17), thick=2)]),
    "claws": ("Claw Marks", [cut((21, 9), (19, 13), (18, 17)), cut((25, 8), (24, 13), (22, 18), thick=3),
                             cut((29, 9), (28, 13), (27, 17))]),
}
ABS = {
    "long": ("Long Cut", [cut((5, 23), (12, 27), (19, 30), (27, 36), thick=3, marks=(0.2, 0.4, 0.6, 0.8))]),
    "crossed": ("Crossed Cuts", [cut((6, 23), (14, 28), (23, 35), thick=3), cut((24, 22), (16, 28), (8, 34), thick=2)]),
    "two": ("Two Cuts", [cut((6, 26), (13, 25), (20, 22), thick=2), cut((10, 34), (18, 32), (26, 29), thick=3)]),
    "claws": ("Claw Marks", [cut((14, 21), (12, 27), (8, 33)), cut((20, 21), (18, 28), (13, 36), thick=3),
                             cut((26, 22), (24, 28), (20, 35))]),
}
BACK = {
    "long": ("Long Cut", [cut((51, 6), (58, 14), (67, 22), (76, 33), thick=3, marks=(0.15, 0.32, 0.5, 0.68, 0.85))]),
    "crossed": ("Crossed Cuts", [cut((53, 7), (62, 17), (73, 28), thick=3), cut((75, 8), (65, 17), (54, 27), thick=3)]),
    "two": ("Two Cuts", [cut((52, 14), (61, 11), (70, 6), thick=3), cut((58, 27), (66, 24), (76, 18), thick=3)]),
    "claws": ("Claw Marks", [cut((57, 7), (55, 17), (51, 27)), cut((64, 6), (62, 18), (57, 31), thick=3),
                             cut((71, 6), (69, 18), (64, 31), thick=3), cut((77, 9), (76, 18), (72, 27))]),
}
# A limb: columns 0 to 11 are the front, 12 to 23 the outer side, 24 to 35 the back
UPPER_ARM = {
    "cut": ("Cut", [cut((5, 18), (11, 16), (18, 13), thick=2)]),
    "long": ("Long Cut", [cut((17, 6), (15, 12), (13, 17), (9, 22), thick=2, marks=(0.25, 0.5, 0.75), reach=1)]),
    "crossed": ("Crossed Cuts", [cut((12, 11), (16, 15), (21, 20), thick=2), cut((21, 11), (17, 15), (12, 20), thick=2)]),
    "claws": ("Claw Marks", [cut((4, 12), (11, 10), (18, 11)), cut((4, 16), (11, 14), (19, 15), thick=2),
                             cut((6, 20), (12, 18), (18, 19))]),
}
FOREARM = {
    "cut": ("Cut", [cut((6, 13), (11, 11), (17, 9), thick=2)]),
    "two": ("Two Cuts", [cut((5, 10), (11, 9), (17, 8), thick=2), cut((7, 14), (13, 13), (19, 12), thick=2)]),
    "crossed": ("Crossed Cuts", [cut((13, 8), (16, 11), (21, 15), thick=2), cut((21, 8), (17, 11), (13, 15), thick=2)]),
    "claws": ("Claw Marks", [cut((5, 8), (4, 11), (2, 14)), cut((10, 8), (9, 11), (7, 14)), cut((15, 8), (14, 11), (12, 14))]),
}
HAND = {
    "cut": ("Cut", [cut((13, 20), (17, 18), (21, 17), thick=2)]),
}
THIGH = {
    "cut": ("Cut", [cut((3, 18), (8, 20), (14, 22), thick=2)]),
    "long": ("Long Cut", [cut((15, 7), (13, 13), (9, 18), (7, 22), thick=2, marks=(0.25, 0.5, 0.75), reach=1)]),
    "claws": ("Claw Marks", [cut((5, 12), (4, 17), (1, 21)), cut((10, 11), (9, 17), (6, 22), thick=2),
                             cut((15, 12), (14, 17), (11, 21))]),
}
SHIN = {
    "cut": ("Cut", [cut((3, 10), (8, 12), (14, 15), thick=2)]),
    "crossed": ("Crossed Cuts", [cut((13, 8), (16, 11), (21, 15), thick=2), cut((21, 8), (17, 11), (13, 15), thick=2)]),
    "claws": ("Claw Marks", [cut((5, 9), (4, 12), (2, 16)), cut((10, 8), (9, 12), (7, 16)), cut((15, 9), (14, 12), (12, 16))]),
}

# In the order the character page lists them; whether there is one on each side
PLACES = [("eye", EYE, True), ("under_eye", UNDER_EYE, True), ("nose", NOSE, False), ("cheek", CHEEK, True),
          ("forehead", FOREHEAD, False), ("lip", LIP, True), ("chin", CHIN, False), ("neck", NECK, False), ("chest", CHEST, True),
          ("abs", ABS, False), ("back", BACK, False), ("upper_arm", UPPER_ARM, True), ("forearm", FOREARM, True),
          ("hand", HAND, True), ("thigh", THIGH, True), ("shin", SHIN, True)]
FACE = {"eye", "under_eye", "nose", "cheek", "forehead", "lip", "chin"}


def paint(place, side, strokes):
    if place in LIMBS:
        surface, lift = Surface(*LIMBS[place][side]), 1
    else:
        surface, lift = (Surface(*HEAD), 0) if place in FACE else (Surface(*TORSO), 1)
    if side == "left":
        strokes = mirrored(strokes, surface.face, lift)
    scar = Scar()
    for stroke in strokes:
        scar.cut(**stroke)
    sheet = Image.new("RGBA", SHEET, (0, 0, 0, 0))
    for (column, row), gray in scar.texels.items():
        sheet.putpixel(surface.texel(column, row), (gray, gray, gray, 255))
    return sheet


# ---- the files ----

def png(sheet):
    data = io.BytesIO()
    sheet.save(data, "PNG", optimize=False)
    return data.getvalue()


def files():
    """Every generated file: path and bytes."""
    order = 0
    for place, kinds, paired in PLACES:
        for side in SIDES if paired else (None,):
            for kind, (name, strokes) in kinds.items():
                style = "_".join(filter(None, (place, side, kind)))
                entry = {"name": name, "order": order, "place": place, **({"side": side} if side else {})}
                order += 10
                yield DATA / (style + ".json"), (json.dumps(entry, indent=2) + "\n").replace("\n", "\r\n").encode("ascii")
                yield PAINTS / (style + ".png"), png(paint(place, side, strokes))


def main():
    made = dict(files())
    there = {path for folder in (DATA, PAINTS) if folder.exists() for path in folder.iterdir()}
    if "--check" in sys.argv[1:]:
        stale = [path.name for path, data in made.items()
                 if path not in there or path.read_bytes().replace(b"\r\n", b"\n") != data.replace(b"\r\n", b"\n")]
        stale += [path.name for path in there - made.keys()]
        if stale:
            sys.exit("out of date: " + ", ".join(stale))
        return
    for path in there - made.keys():
        path.unlink()
    for path, data in made.items():
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
    print("%d scars" % (len(made) // 2))


main()
