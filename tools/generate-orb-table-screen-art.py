"""Deterministic generator of the orb table screen's placeholder art: the orb table seen from above, which the screen a
right-click on an orb table opens draws its gases, orbs and text over (Rendering/Overlays/OrbTableScreenRenderer.cs, laid
out by UI/OrbTable/OrbTableLayout.cs, whose texel numbers this file repeats).

Writes, under OpenGLTest/assets/textures/arcana/orb_table:
  table.png  448x320  the table: the gas tray on the left, the cradle in its inlaid hoop with a plate beside it at the top
                      right, the INFUSE button's bed, the strip for its line of text and the orb shelf under them
  gas.png    34x34    one well of the gas tray (the screen draws one per aspect, the piped ones first)
  orb.png    34x34    one square well of the orb shelf

It is the circle screen's table in another cut: the palette and the slate, brass and well drawing come from
generate-circle-screen-art.py. No randomness and no image library: re-running reproduces every file byte for byte.
Run from the repo root:
    python -I tools/generate-orb-table-screen-art.py           (writes the files)
    python -I tools/generate-orb-table-screen-art.py --check   (exit 1 if any file differs)
"""
import importlib.util
import math
import os
import sys

_spec = importlib.util.spec_from_file_location(
    "circle_art", os.path.join(os.path.dirname(os.path.abspath(__file__)), "generate-circle-screen-art.py"))
art = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(art)

OUT = os.path.join(art.ROOT, "OpenGLTest", "assets", "textures", "arcana", "orb_table")
SLATE, BRASS = art.SLATE, art.BRASS

# ---- layout (OrbTableLayout's texels) ----------------------------------------------------------------------

W, H = 448, 320
CELL = 34
TRAY = (8, 8, 218, 304)
CX, CY, HOOP, WELL = 286, 60, 48, 22
PLATE = (338, 12, 102, 96)
BED = (234, 116, 206, 32)
STRIP = (234, 152, 206, 32)
SHELF = (234, 188, 206, 124)
SHELF_RULE = 247


def bed(c):
    """The bed the INFUSE button sits in: a dark recess in a brass rim, a rivet at either end."""
    x, y, w, h = BED
    art.sunken_panel(c, x, y, w, h, 33)
    c.rect(x + 3, y + 3, w - 6, h - 6, SLATE[0])


def cradle(c):
    """The hoop the orb hangs in: a dark disc in brass, a tick for every twentieth of an orb, the groove the gauge
    lights and the well in the middle, four claws over its lip."""
    inside = lambda x, y: math.hypot(x + 0.5 - CX, y + 0.5 - CY) < HOOP
    art.flecked(c, CX - HOOP, CY - HOOP, 2 * HOOP, 2 * HOOP, SLATE[1], SLATE[0], SLATE[2], 35, inside)
    art.ring(c, CX, CY, HOOP - 4, HOOP, BRASS)
    art.ring(c, CX, CY, HOOP, HOOP + 1, [SLATE[0]] * 4)
    art.ring(c, CX, CY, 31, 37, [SLATE[0]] * 4)
    art.ring(c, CX, CY, 37, 38, [SLATE[1], SLATE[1], SLATE[2], SLATE[3]], sunken=True)
    for i in range(20):
        angle = i * math.tau / 20
        dx, dy = math.sin(angle), -math.cos(angle)
        for r in range(39, 43 if i % 2 == 0 else 41):
            c.set(int(CX + dx * r), int(CY + dy * r), SLATE[3])
    art.well(c, CX, CY, WELL, 41)
    # Four claws reach over the well's lip
    for dx, dy in ((0, -1), (1, 0), (0, 1), (-1, 0)):
        for r in range(17, 29):
            wide = 1 if r < 21 else 2
            for side in range(-wide, wide + 1):
                x, y = CX + dx * r + dy * side, CY + dy * r + dx * side
                c.set(x, y, BRASS[3] if side == -wide else BRASS[0] if side == wide else BRASS[2])


def plate(c):
    """The slate plate beside the cradle that names the gas and how full the orb is."""
    x, y, w, h = PLATE
    art.sunken_panel(c, x, y, w, h, 37)


def shelf(c):
    """The orb shelf: the table's own orbs over the ones carried, a dashed brass rule between them."""
    x, y, w, h = SHELF
    art.sunken_panel(c, x, y, w, h, 39)
    for i in range(x + 6, x + w - 6):
        c.set(i, SHELF_RULE, BRASS[0] if (i // 3) % 2 else BRASS[1])


def table():
    art.W, art.H = W, H
    c = art.Canvas(W, H)
    art.slab(c)
    art.sunken_panel(c, *TRAY, 31)
    cradle(c)
    plate(c)
    bed(c)
    art.sunken_panel(c, *STRIP, 43)
    shelf(c)
    art.frame(c)
    return c


def gas():
    """A round well for one gas."""
    c = art.Canvas(CELL, CELL)
    m = CELL // 2
    art.ring(c, m, m, 13, 15, [SLATE[0], SLATE[0], SLATE[2], SLATE[3]], sunken=True)
    art.disc(c, m, m, 13, SLATE[0])
    return c


def orb():
    """A square well for one kind of orb: brass-edged, shadowed under its upper left."""
    c = art.Canvas(CELL, CELL)
    c.rect(0, 0, CELL, CELL, SLATE[0])
    for i in range(1, CELL - 1):
        c.set(i, 1, BRASS[0])
        c.set(1, i, BRASS[0])
        c.set(i, CELL - 2, BRASS[2])
        c.set(CELL - 2, i, BRASS[2])
    c.rect(4, 4, CELL - 6, CELL - 6, SLATE[1])
    for x, y in ((0, 0), (CELL - 1, 0), (0, CELL - 1), (CELL - 1, CELL - 1)):
        c.set(x, y, art.CLEAR)
    return c


def main():
    check = "--check" in sys.argv
    differs = False
    for name, canvas in (("table.png", table()), ("gas.png", gas()), ("orb.png", orb())):
        path = os.path.join(OUT, name)
        data = canvas.png()
        if check:
            same = os.path.exists(path) and open(path, "rb").read() == data
            print(("same    " if same else "DIFFERS ") + path)
            differs |= not same
        else:
            os.makedirs(OUT, exist_ok=True)
            with open(path, "wb") as f:
                f.write(data)
            print("wrote " + path)
    sys.exit(1 if differs else 0)


if __name__ == "__main__":
    main()
