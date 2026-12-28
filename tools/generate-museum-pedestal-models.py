"""Deterministic writer of the museum pedestals' models (assets/models/block/{small,medium,large}_pedestal.json): low
plinths of stone and wood, 3x2, 5x3 and 8x4 cells with the large one's corners cut, the brass plate on north (-Z). The
numbers of the plates are those of `pedestal.plate` in data/blocks, and TOP is the height the skeletons stand at
(`at` in data/fossils), so change them together.

From the ground up: a stone brick skirting, panels of oak between stone piers, and a stone rim round a deck of oak. The
two long ones are drawn a cell at a time (MultiblockSlices.cs), so every box here is cut where it crosses a cell's edge.

Run from the repo root:
    python -I tools/generate-museum-pedestal-models.py           (writes the models)
    python -I tools/generate-museum-pedestal-models.py --check   (exit 1 if a file differs)
"""
import json
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TARGET = os.path.join(ROOT, "OpenGLTest", "assets", "models", "block")
TEXTURES = {"particle": "stone_bricks", "stone": "stone_bricks", "wood": "oak_planks", "brass": "pedestal_brass"}
TOP = 10
SIDES = (("west", 0, 0), ("east", 0, 1), ("down", 1, 0), ("up", 1, 1), ("north", 2, 0), ("south", 2, 1))


class Plinth:
    def __init__(self):
        self.elements = []

    def box(self, low, high, texture, skip=""):
        """One cuboid cut at the cells' edges, without the faces the cuts make. skip names sides nobody sees by their first letter."""
        spans = [cuts(low[i], high[i]) for i in range(3)]
        for x in spans[0]:
            for y in spans[1]:
                for z in spans[2]:
                    a, b = [x[0], y[0], z[0]], [x[1], y[1], z[1]]
                    faces = {}
                    for side, axis, end in SIDES:
                        outer = (a[axis] == low[axis]) if end == 0 else (b[axis] == high[axis])
                        if outer and side[0] not in skip:
                            faces[side] = {"texture": "#" + texture}
                    if faces:
                        self.elements.append({"from": a, "to": b, "faces": faces})

    def body(self, x0, z0, x1, z1, open_sides="nsew"):
        """A block of the plinth: skirting, panels, rim and deck. open_sides are those the air is at; the others run on into the
        next block of it."""
        def inset(by):
            return (x0 + (by if "w" in open_sides else 0), z0 + (by if "n" in open_sides else 0),
                    x1 - (by if "e" in open_sides else 0), z1 - (by if "s" in open_sides else 0))
        hidden = "".join(side for side in "nsew" if side not in open_sides)
        a, b, c, d = inset(0.5)
        self.box([a, 0, b], [c, 2, d], "stone", "d" + hidden)
        a, b, c, d = inset(2)
        self.box([a, 2, b], [c, 8, d], "wood", "ud" + hidden)
        # The rim, and the deck a little lower inside it
        a, b, c, d = inset(1)
        e, f, g, h = inset(4)
        if "n" in open_sides:
            self.box([a, 8, b], [c, TOP + 0.5, f], "stone", hidden)
        if "s" in open_sides:
            self.box([a, 8, h], [c, TOP + 0.5, d], "stone", hidden)
        if "w" in open_sides:
            self.box([a, 8, f], [e, TOP + 0.5, h], "stone", "ns" + hidden)
        if "e" in open_sides:
            self.box([g, 8, f], [c, TOP + 0.5, h], "stone", "ns" + hidden)
        self.box([e, 8, f], [g, TOP, h], "wood", "nsewd")

    def pier(self, x, z, wide=4):
        self.box([x - wide / 2, 2, z - wide / 2], [x + wide / 2, 8, z + wide / 2], "stone", "ud")

    def plate(self, middle, wide):
        """The brass plate, 7 high, its face half a unit inside the volume's front."""
        self.box([middle - wide / 2, 1.5, 0.5], [middle + wide / 2, 8.5, 2], "brass", "s")


def cuts(low, high):
    """The runs of low..high between cells' edges."""
    edges = [low] + [e for e in range(16, 129, 16) if low < e < high] + [high]
    return list(zip(edges, edges[1:]))


def small():
    p = Plinth()
    p.body(0, 0, 48, 32)
    for x in (3.5, 44.5):
        for z in (3.5, 28.5):
            p.pier(x, z)
    p.plate(24, 24)
    return p


def medium():
    p = Plinth()
    p.body(0, 0, 80, 48)
    for x in (3.5, 24, 56, 76.5):
        for z in (3.5, 44.5):
            p.pier(x, z)
    for x in (3.5, 76.5):
        p.pier(x, 24)
    p.plate(40, 28)
    return p


def large():
    p = Plinth()
    # The corner cells are left out: a wing two cells deep at either end of the main block
    p.body(16, 0, 112, 64, "nsew")
    p.body(0, 16, 17, 48, "nsw")
    p.body(111, 16, 128, 48, "nse")
    for x in (19.5, 42, 86, 108.5):
        for z in (3.5, 60.5):
            p.pier(x, z)
    for x in (3.5, 124.5):
        for z in (19.5, 44.5):
            p.pier(x, z)
    p.plate(64, 40)
    return p


def text(name, plinth):
    lines = ["{", "  // A museum pedestal's plinth, written by tools/generate-museum-pedestal-models.py (change it there).",
             '  "textures": ' + json.dumps(TEXTURES) + ",", '  "elements": [']
    lines.append(",\n".join("    " + json.dumps(element) for element in plinth.elements))
    lines += ["  ]", "}", ""]
    return "\n".join(lines).replace("\n", "\r\n").encode("utf-8")


if __name__ == "__main__":
    for name, make in (("small_pedestal", small), ("medium_pedestal", medium), ("large_pedestal", large)):
        plinth, path = make(), os.path.join(TARGET, name + ".json")
        wanted = text(name, plinth)
        if "--check" in sys.argv:
            with open(path, "rb") as file:
                if file.read() != wanted:
                    sys.exit(name + " differs")
            continue
        with open(path, "wb") as file:
            file.write(wanted)
        print("wrote", name, len(plinth.elements), "elements")
