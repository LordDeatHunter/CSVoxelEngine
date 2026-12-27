"""Deterministic writer of the electric blocks' models (assets/models/block/, docs/agents/electricity.md), in model units
with the front on north (-Z). The attach points and hitboxes in the blocks' JSON follow the numbers here, so change the
two together.

Run from the repo root:
    python -I tools/generate-electric-models.py           (writes the models)
    python -I tools/generate-electric-models.py --check   (exit 1 if any file differs)
"""
import json
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FOLDER = os.path.join(ROOT, "OpenGLTest", "assets", "models", "block")
SIDES = ("north", "south", "west", "east", "up", "down")

TILES = {
    "sheet": "nickel_sheet", "fins": "nickel_fins", "coils": "nickel_coils", "ceramic": "insulator", "magnet": "machine_magnet",
    "lead": "lead_sheet", "pole": "utility_pole", "rubber": "battery_case", "lithium": "lithium_case", "steel": "mill_steel",
    "brass": "alloy_band", "wound": "wound_wire", "gear": "machine_pinions", "iron": "boiler_plating", "fire": "fire_bricks",
    "soot": "kiln_soot", "element": "heating_element", "gauge": "battery_gauge", "wood": "mill_beam",
}


class Model:
    def __init__(self, note, parts=None, **tiles):
        self.note, self.parts, self.elements, self.tiles = note, parts, [], {**TILES, **tiles}

    def box(self, low, high, texture, skip="", part=None, spin=None, uv=None, **other):
        """One cuboid. skip names hidden sides by first letter; other gives a side its own tile; uv maps a side to a crop;
        spin turns it (degrees, axis) about its own middle."""
        faces = {}
        for side in SIDES:
            if side[0] in skip:
                continue
            face = {"texture": "#" + other.get(side, texture)}
            if uv and side in uv:
                face["uv"] = uv[side]
            elif min(low) < 0 or max(high) > 16:
                face["uv"] = self.crop(low, high, side)
            faces[side] = face
        element = {"from": low, "to": high}
        if spin:
            element["rotation"] = {"origin": [(a + b) / 2 for a, b in zip(low, high)], "axis": spin[1], "angle": spin[0]}
        if part:
            element["part"] = part
        element["faces"] = faces
        self.elements.append(element)

    @staticmethod
    def crop(low, high, side):
        """The side's place in the tile grid, moved into one tile when it fits there."""
        x, y, z = ((low[i], high[i]) for i in range(3))
        u, v = {"north": (x, y), "south": (x, y), "west": (z, y), "east": (z, y), "up": (x, z), "down": (x, z)}[side]
        wide, tall = u[1] - u[0], v[1] - v[0]
        left = u[0] % 16 if u[0] % 16 + wide <= 16 else 0
        top = -v[1] % 16 if side not in ("up", "down") else v[0] % 16
        top = top if top + tall <= 16 else 0
        return [left, top, left + wide, top + tall]

    def text(self):
        used = [name for name in self.tiles if any(f["texture"] == "#" + name for e in self.elements for f in e["faces"].values())]
        lines = ["{", "  // %s Written by tools/generate-electric-models.py (change it there)." % self.note,
                 '  "textures": ' + json.dumps({"particle": self.tiles[used[0]], **{n: self.tiles[n] for n in used}}) + ","]
        if self.parts:
            lines.append('  "parts": ' + json.dumps(self.parts) + ",")
        lines.append('  "elements": [')
        lines.append(",\n".join("    " + json.dumps(e) for e in self.elements))
        lines += ["  ]", "}", ""]
        return "\n".join(lines).replace("\n", "\r\n")


def insulator(m, x, y, z, foot=True):
    """A ceramic insulator standing at (x, y, z) with a metal cap, six units high."""
    if foot:
        m.box([x - 2, y, z - 2], [x + 2, y + 1, z + 2], "steel", "d")
    m.box([x - 1.5, y + 1, z - 1.5], [x + 1.5, y + 2, z + 1.5], "ceramic", "ud")
    m.box([x - 2, y + 2, z - 2], [x + 2, y + 3, z + 2], "ceramic")
    m.box([x - 1, y + 3, z - 1], [x + 1, y + 4, z + 1], "ceramic", "ud")
    m.box([x - 1.5, y + 4, z - 1.5], [x + 1.5, y + 5, z + 1.5], "ceramic")
    m.box([x - 0.75, y + 5, z - 0.75], [x + 0.75, y + 6, z + 0.75], "brass", "d")


def connector():
    m = Model("Wire connector: a ceramic insulator on a steel foot, authored standing on a floor and turned to its face.")
    m.box([4.5, 0, 4.5], [11.5, 1, 11.5], "steel", "d")
    for x in (5, 10):
        for z in (5, 10):
            m.box([x, 1, z], [x + 1, 1.5, z + 1], "brass", "d")
    m.box([6, 1, 6], [10, 2, 10], "steel", "d")
    m.box([5.5, 2, 5.5], [10.5, 3, 10.5], "ceramic")
    m.box([6.5, 3, 6.5], [9.5, 4, 9.5], "ceramic", "ud")
    m.box([6, 4, 6], [10, 5, 10], "ceramic")
    m.box([7, 5, 7], [9, 6, 9], "ceramic", "ud")
    m.box([7.25, 6, 7.25], [8.75, 7.5, 8.75], "brass", "d")
    return m


def pole_base():
    m = Model("Utility pole, the ground piece: a creosoted trunk in a steel shoe.")
    m.box([4.5, 0, 4.5], [11.5, 3, 11.5], "steel")
    m.box([5.5, 3, 5.5], [10.5, 16, 10.5], "pole", "ud")
    m.box([5, 10, 5], [11, 11, 11], "steel")
    return m


def pole_middle():
    m = Model("Utility pole, a middle piece: trunk with climbing irons.")
    m.box([5.5, 0, 5.5], [10.5, 16, 10.5], "pole", "ud")
    m.box([2.5, 4, 7.5], [5.5, 5, 8.5], "steel", "e")
    m.box([10.5, 12, 7.5], [13.5, 13, 8.5], "steel", "w")
    return m


def pole_top():
    m = Model("Utility pole, the head: a braced crossarm with three insulators.")
    m.box([6, 0, 6], [10, 10, 10], "pole", "d")
    m.box([0, 6, 5], [16, 9, 6.5], "pole")
    m.box([0, 6, 9.5], [16, 9, 11], "pole")
    m.box([7, 7, 4.5], [9, 8, 11.5], "steel")
    m.box([2.6, 3.4, 5.25], [6.6, 4.4, 6], "steel", spin=(-45, "z"))
    m.box([9.4, 3.4, 5.25], [13.4, 4.4, 6], "steel", spin=(45, "z"))
    m.box([0.5, 9, 6], [3.5, 9.5, 10], "steel")
    m.box([12.5, 9, 6], [15.5, 9.5, 10], "steel")
    insulator(m, 2, 9.5, 8, foot=False)
    insulator(m, 8, 9.5, 8, foot=False)
    insulator(m, 14, 9.5, 8, foot=False)
    return m


def coupling(m, z, part):
    side = "north" if z == 0 else "south"
    m.box([5, 5, z], [11, 11, z + 1], "iron", "s" if z == 0 else "n", part=part, uv={side: [8, 8, 14, 14]}, **{side: "gear"})


def dynamo():
    m = Model("Dynamo: a wound armature turning between the poles of a horseshoe magnet, open on top under a strap.", {"armature": {}})
    m.box([1, 0, 1.5], [15, 2.5, 14.5], "sheet")
    m.box([1.5, 2.5, 3.5], [4, 12.5, 12.5], "magnet", "d")
    m.box([12, 2.5, 3.5], [14.5, 12.5, 12.5], "magnet", "d")
    m.box([4, 2.5, 3.5], [12, 4, 12.5], "magnet", "dew")
    m.box([1.5, 12.5, 6.5], [14.5, 14.5, 9.5], "sheet")
    m.box([1, 12, 6], [2.5, 15, 10], "steel")
    m.box([13.5, 12, 6], [15, 15, 10], "steel")
    m.box([1, 4, 4.5], [1.5, 11, 5.5], "brass", "e")
    m.box([1, 4, 10.5], [1.5, 11, 11.5], "brass", "e")
    m.box([14.5, 4, 4.5], [15, 11, 5.5], "brass", "w")
    m.box([14.5, 4, 10.5], [15, 11, 11.5], "brass", "w")
    # Bearings at either end, and the terminal block on the yoke
    for z in (1.5, 13):
        m.box([5.5, 2.5, z], [10.5, 5, z + 1.5], "sheet", "d")
        m.box([4.5, 5, z], [5.5, 11, z + 1.5], "sheet")
        m.box([10.5, 5, z], [11.5, 11, z + 1.5], "sheet")
        m.box([5.5, 11, z], [10.5, 12, z + 1.5], "sheet")
    m.box([6, 14.5, 6], [10, 16, 10], "ceramic", "d")
    # The armature: two crossed bodies of windings on a steel shaft, a brass commutator behind them
    m.box([5, 6, 4], [11, 10, 11], "wound", part="armature")
    m.box([6, 5, 4], [10, 11, 11], "wound", part="armature")
    m.box([6, 6, 11], [10, 10, 12.5], "brass", part="armature")
    m.box([7, 7, 1], [9, 9, 15], "steel", "ns", part="armature")
    coupling(m, 0, "armature")
    coupling(m, 15, "armature")
    return m


def motor():
    m = Model("Electric motor: a finned barrel on two feet with a fan behind its grille and a terminal box on top.", {"rotor": {}})
    m.box([1.5, 0, 2], [6, 1.5, 14], "sheet")
    m.box([10, 0, 2], [14.5, 1.5, 14], "sheet")
    m.box([3, 1.5, 3.5], [13, 3, 12.5], "sheet", "d")
    m.box([2, 4.5, 3], [14, 11.5, 13], "fins")
    m.box([3.5, 3, 3], [12.5, 13, 13], "fins")
    # The end bell on the front, the fan's cage on the back
    m.box([4, 4, 1], [12, 12, 3], "sheet", "s")
    m.box([4, 4, 13], [12, 5, 15], "sheet", "n")
    m.box([4, 11, 13], [12, 12, 15], "sheet", "n")
    m.box([4, 5, 13], [5, 11, 15], "sheet", "nud")
    m.box([11, 5, 13], [12, 11, 15], "sheet", "nud")
    m.box([5, 13, 5], [11, 15, 11], "sheet", "d")
    m.box([6, 15, 6], [10, 16, 10], "ceramic", "d")
    m.box([5.5, 7.5, 13.25], [10.5, 8.5, 14.5], "brass", part="rotor")
    m.box([7.5, 5.5, 13.25], [8.5, 10.5, 14.5], "brass", part="rotor")
    m.box([7, 7, 13], [9, 9, 15], "steel", "ns", part="rotor")
    coupling(m, 0, "rotor")
    coupling(m, 15, "rotor")
    return m


def battery(level):
    m = Model("Lead-acid battery, charge stage %d of 5: a ribbed rubber case, lead lid and posts, a sight glass on each side." % level)
    m.box([1, 0, 1], [15, 10, 15], "rubber", "u")
    m.box([0.5, 10, 0.5], [15.5, 12, 15.5], "lead")
    for x, z in ((3, 3), (3, 10), (10, 3), (10, 10)):
        m.box([x, 12, z], [x + 3, 13, z + 3], "rubber", "d")
    m.box([6, 12, 6], [10, 14.5, 10], "lead", "d")
    m.box([6.5, 14.5, 6.5], [9.5, 16, 9.5], "brass", "d")
    m.box([4, 12, 7.5], [6, 12.75, 8.5], "lead", "ed")
    m.box([10, 12, 7.5], [12, 12.75, 8.5], "lead", "wd")
    gauges(m, level, 0)
    return m


def lithium(level):
    m = Model("Lithium battery, charge stage %d of 5: four slim cells in a nickel frame, a sight glass on each side." % level,
              gauge="lithium_gauge")
    m.box([1, 0, 1], [15, 1.5, 15], "sheet")
    for x in (1.75, 8.5):
        for z in (1.75, 8.5):
            m.box([x, 1.5, z], [x + 5.75, 12, z + 5.75], "lithium", "ud")
    m.box([1, 12, 1], [15, 13.5, 15], "sheet")
    m.box([5.5, 1.5, 1], [10.5, 12, 2], "sheet", "ud")
    m.box([5.5, 1.5, 14], [10.5, 12, 15], "sheet", "ud")
    m.box([1, 1.5, 5.5], [2, 12, 10.5], "sheet", "ud")
    m.box([14, 1.5, 5.5], [15, 12, 10.5], "sheet", "ud")
    m.box([4, 13.5, 6.5], [12, 14.5, 9.5], "wound", "d")
    m.box([6, 14.5, 6], [10, 16, 10], "ceramic", "d")
    gauges(m, level, 1)
    return m


def gauges(m, level, low):
    """The sight glass of a charge stage in the middle of each side, 3 units wide and 10 high."""
    left, high = 0.5 + level * 3, low + 10
    glass, rim, end = [left, 0.5, left + 3, 10.5], [0, 12, 0.5, 16], [0, 14, 3, 14.5]
    m.box([6.5, low, 0.5], [9.5, high, 1], "gauge", "s", uv={"north": glass, "up": end, "down": end, "west": rim, "east": rim})
    m.box([6.5, low, 15], [9.5, high, 15.5], "gauge", "n", uv={"south": glass, "up": end, "down": end, "west": rim, "east": rim})
    m.box([0.5, low, 6.5], [1, high, 9.5], "gauge", "e", uv={"west": glass, "up": rim, "down": rim, "north": rim, "south": rim})
    m.box([15, low, 6.5], [15.5, high, 9.5], "gauge", "w", uv={"east": glass, "up": rim, "down": rim, "north": rim, "south": rim})


def lamp(level):
    m = Model("Electric lamp, %s: a bulb in a wire cage on a nickel foot, authored standing on a floor and turned to its face." % level,
              bulb="electric_bulb_" + level)
    m.box([4, 0, 4], [12, 1, 12], "sheet", "d")
    m.box([5.5, 1, 5.5], [10.5, 2, 10.5], "ceramic", "d")
    m.box([6.5, 2, 6.5], [9.5, 3.5, 9.5], "brass", "ud")
    m.box([5, 3.5, 5], [11, 10, 11], "bulb")
    m.box([6, 10, 6], [10, 11, 10], "bulb", "d")
    # The cage: four rods, a hoop and a cross over the top
    for x, z in ((4, 4), (11.5, 4), (4, 11.5), (11.5, 11.5)):
        m.box([x, 1, z], [x + 0.5, 12, z + 0.5], "steel", "d")
    m.box([4.5, 6.5, 4], [11.5, 7, 4.5], "steel", "we")
    m.box([4.5, 6.5, 11.5], [11.5, 7, 12], "steel", "we")
    m.box([4, 6.5, 4.5], [4.5, 7, 11.5], "steel", "ns")
    m.box([11.5, 6.5, 4.5], [12, 7, 11.5], "steel", "ns")
    m.box([4.5, 11.5, 4], [11.5, 12, 4.5], "steel", "we")
    m.box([4.5, 11.5, 11.5], [11.5, 12, 12], "steel", "we")
    m.box([4, 11.5, 4.5], [4.5, 12, 11.5], "steel", "ns")
    m.box([11.5, 11.5, 4.5], [12, 12, 11.5], "steel", "ns")
    # The terminal its wires are tied to
    m.box([12, 0, 6.5], [15, 1, 9.5], "sheet", "dw")
    m.box([12.5, 1, 7], [14.5, 2.5, 9], "ceramic", "d")
    m.box([13, 2.5, 7.5], [14, 3.5, 8.5], "brass", "d")
    return m


def furnace():
    """3x2x2 cells: the hearth's mouth is KilnLayout.Electric's, x 8..24, y 4..19 and 20 deep."""
    m = Model("Electric furnace, 3x2x2 cells: a fire brick hearth lined with heating elements and a low cabinet of coils beside it.")
    m.box([0, 0, 0], [32, 3, 32], "fire")
    m.box([1, 3, 1], [31, 4, 31], "sheet", "d", up="element")
    # The hearth's walls: brick outside, elements inside
    m.box([1, 4, 2], [8, 20, 31], "fire", "d", east="element")
    m.box([24, 4, 2], [31, 20, 31], "fire", "d", west="element")
    m.box([8, 4, 20], [24, 20, 31], "fire", "dew", north="element")
    m.box([8, 19, 2], [24, 20, 20], "fire", "ewsu", down="soot")
    # A nickel frame round the mouth
    m.box([5, 4, 0.5], [8, 21, 2], "sheet", "ds")
    m.box([24, 4, 0.5], [27, 21, 2], "sheet", "ds")
    m.box([8, 19, 0.5], [24, 21, 2], "sheet", "s")
    m.box([7, 3, 0], [25, 4, 1], "steel", "s")
    # The roof, stepped in, held by two straps
    m.box([1, 20, 2], [31, 24, 31], "fire", "d")
    m.box([4, 24, 5], [28, 28, 28], "sheet", "d")
    m.box([9, 28, 9], [23, 30, 24], "fins", "d")
    m.box([6, 20, 1.5], [8, 24.5, 31.5], "steel", "d")
    m.box([24, 20, 1.5], [26, 24.5, 31.5], "steel", "d")
    # The cabinet of coils on the east, its lid and the terminals' ceramic
    m.box([32, 0, 0], [48, 2, 32], "sheet")
    m.box([33, 2, 1], [47, 13, 31], "coils", "du", west="fire")
    for z in (0.5, 15, 29.5):
        m.box([46, 2, z], [47.5, 13, z + 2], "sheet", "du")
    m.box([32.5, 2, 0.5], [34, 13, 2], "sheet", "du")
    m.box([32, 13, 0], [48, 15, 32], "sheet")
    m.box([37, 15, 5], [43, 16, 11], "ceramic", "d")
    m.box([37, 15, 21], [43, 16, 27], "ceramic", "d")
    # Two flat leads over the lid from the terminals into the hearth's wall
    for z in (6.5, 22.5):
        m.box([31, 15, z], [37, 16, z + 3], "wound", "dew")
    return m


def outputs():
    models = {"wire_connector": connector(), "utility_pole": pole_base(), "utility_pole_middle": pole_middle(),
              "utility_pole_top": pole_top(), "dynamo": dynamo(), "electric_motor": motor(), "electric_furnace": furnace()}
    for level in range(5):
        models["battery_%d" % level] = battery(level)
        models["lithium_battery_%d" % level] = lithium(level)
    for level in ("off", "dim", "half", "bright"):
        models["electric_lamp_" + level] = lamp(level)
    return models


if __name__ == "__main__":
    stale = []
    for name, model in outputs().items():
        path, wanted = os.path.join(FOLDER, name + ".json"), model.text().encode("utf-8")
        if "--check" not in sys.argv:
            with open(path, "wb") as file:
                file.write(wanted)
        elif not os.path.exists(path) or open(path, "rb").read() != wanted:
            stale.append(name)
    print("stale: " + ", ".join(stale) if stale else "ok, %d models" % len(outputs()))
    sys.exit(1 if stale else 0)
