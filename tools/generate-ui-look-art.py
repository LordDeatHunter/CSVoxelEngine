"""Draws the UI looks' sprite sheets, assets/textures/ui/looks/<look>.png: the frames, the item slots, the plates and the main
menu's stem, each a nine-slice piece at the place UI/Look/SkinSheet.cs names. One pixel is one art pixel (two canvas units).
Every piece is a height field lit from the top left and cut to the look's ramp, so each edge knows which way it faces. Cast
bronze is drawn here, the other looks in ui_look_oak.py, ui_look_steel.py and ui_look_magmasteel.py, all from the parts in
ui_look_kit.py. The game's name in letters of the look is a picture of its own, <look>-title.png.
Run: python tools/generate-ui-look-art.py"""
import random

import numpy as np
from PIL import Image

import ui_look_kit
import ui_look_magmasteel
import ui_look_oak
import ui_look_steel
from ui_look_kit import ASSETS, FRAME_ROOM, Relief, hexes, molten, over, shade_under, title, tube

OUT = ASSETS / "textures/ui/looks"


RAMP = hexes("22110f 4f2a20 734025 945529 af7031 c6873d e0a758 f7c777 ffe6a6")
VERDIGRIS = hexes("1f4038 2f6655 4f9478")
BED = hexes("2a1a15 301e17 38241b 43291b")
WELL = hexes("0a0504 1a100d 20140f")
SHEET = (272, 336)


def bed(w, h, x0, y0, x1, y1):
    """The panel's floor inside the box: dark, with slanting casting marks repeating every 46 pixels both ways."""
    yy, xx = np.mgrid[0:h, 0:w]
    k = (xx + yy) % 46
    i = np.where(k < 5, 2, np.where(k < 14, 1, 0))
    i = np.where((k == 2) & (yy % 23 < 9), 3, i)
    out = np.zeros((h, w, 4), np.uint8)
    out[y0:y1, x0:x1, :3] = np.array(BED)[i][y0:y1, x0:x1]
    out[y0:y1, x0:x1, 3] = 255
    return out


def weather(r, start, end, room, groove, pits, seed):
    """Sand pits and verdigris in the groove along the four runs between the corners, whole patches only."""
    rnd = random.Random(seed)
    w, h = r.w, r.h

    def spot(side, a, b):
        return [(a, b), (a, h - 1 - b), (b, a), (w - 1 - b, a)][side]

    for side in range(4):
        for _ in range((end - start) // 16):
            a, b = rnd.randrange(start + 2, end - 3), room + rnd.choice(pits)
            r.paint[spot(side, a, b)] = RAMP[1]
            r.paint[spot(side, a + 1, b + 1)] = RAMP[7]
        a = start + rnd.randrange(2, 9)
        while a < end - 13:
            n = rnd.randrange(4, 12)
            if rnd.random() < .6:
                for k in range(n):
                    r.paint[spot(side, a + k, room + groove)] = VERDIGRIS[1]
                    r.paint[spot(side, a + k, room + groove + 1)] = VERDIGRIS[0]
                    if 1 < k < n - 2:
                        r.paint[spot(side, a + k, room + groove - 1)] = VERDIGRIS[2]
            a += n + rnd.randrange(8, 20)


def frame():
    """The big panels' cast frame, 14 thick, a round boss on every corner, over the bed. Corners of 24, runs of 92."""
    n, m = 140, FRAME_ROOM
    r = Relief(n, n, 4, RAMP)
    d = r.inside(m, m, n - m, n - m, 10)
    r.lay((d > 0) & (d <= 14), np.interp(d, [0, 1, 3, 5, 7, 7.9, 8.6, 10, 12, 14],
                                         [0, 2.6, 4.4, 4.7, 3.6, 1.2, 2.6, 3.8, 3.0, 0]))
    for cx in (m + 6, n - m - 7):
        for cy in (m + 6, n - m - 7):
            q = np.hypot(r.x - cx, r.y - cy)
            r.lay(q < 11.2, np.interp(q, [0, 1.5, 3, 4, 5, 6.5, 8, 10, 11.5],
                                      [6.5, 6.2, 4.6, 3.4, 3.6, 5.4, 5.6, 3.6, 0]))
    weather(r, 24, n - 24, m, 7, (3, 4, 5, 10, 11), 7)
    floor = bed(n, n, m + 4, m + 4, n - m - 4, n - m - 4)
    shade_under(floor, m + 14)
    return over(floor, r.draw())


def slim():
    """The thin frame of popups, cards and the minimap, 8 thick with rounded corners, over the bed. Corners of 12."""
    n = 70
    r = Relief(n, n, 4, RAMP)
    d = r.inside(0, 0, n, n, 8)
    r.lay((d > 0) & (d <= 8), np.interp(d, [0, 1, 3, 4.5, 5.5, 6.5, 8], [0, 2, 3.4, 3, 1.4, 2.2, 0]))
    weather(r, 12, n - 12, 0, 5, (2, 3), 3)
    floor = bed(n, n, 3, 3, n - 3, n - 3)
    shade_under(floor, 8)
    return over(floor, r.draw())


def slot(lit):
    """One item's slot: a calm well inside a single thin cast edge. The selected one's edge is polished and twice as thick,
    in place of the thin one. Never a second line inside or outside it: slots stand side by side."""
    return ui_look_kit.slot((RAMP[8], RAMP[6]) if lit else (RAMP[5], RAMP[4]), WELL, hexes("46291c")[0], 1, lit)[0]


def plate(base, sunk=False, green=True, h=44):
    """A button, tab or label: slanting glints repeating every 116 pixels along it. Corners of 6."""
    w = 128
    r = Relief(w, h, base, RAMP)
    d = r.inside(0, 0, w, h, 4)
    rise = -1 if sunk else 1
    r.lay(d > 0, 3 + rise * np.interp(d, [0, 1, 2.6, 4, 5], [0, 1.6, 2.4, 1.9, 1.9]))
    k = (r.x + r.y) % 116
    # Clear of the far corners, which draw apart from the runs: a glint there would not meet its other half
    face = (r.x > 3) & (r.x < w - 6) & (r.y > 2) & (r.y < h - 6)
    for at, wide in ((25, 5), (34, 2), (104, 4), (110, 1)):
        r.add += np.where((np.abs(k - at) < wide) & face, 1, 0)
    out = r.draw(1.6)
    if green:  # wet sits in two of the corners
        for cx, cy, sx, sy in ((3, h - 4, 1, -1), (w - 4, 3, -1, 1)):
            for a in range(3):
                out[cy, cx + sx * a, :3] = VERDIGRIS[1]
                out[cy + sy * (a // 2), cx, :3] = VERDIGRIS[0]
    return out


def mold():
    """The button that cannot be pressed: the hollow its metal would fill."""
    w, h = 128, 44
    r = Relief(w, h, 2, RAMP)
    d = r.inside(0, 0, w, h, 4)
    r.lay(d > 0, 0)
    out = r.draw()
    out[d > 0, :3] = WELL[2]
    out[(d > 0) & (d <= 1), :3] = RAMP[0]
    out[(d > 1) & (d <= 2), :3] = RAMP[1]
    out[(d > 2) & (d <= 3) & (r.y < h / 2), :3] = WELL[0]
    return out


def sprue():
    """A stub on the frame's top edge where the metal went in, sawn off."""
    r = Relief(18, 11, 5, RAMP)
    d = r.inside(0, 0, 18, 11, 3)
    r.lay(d > 0, np.minimum(d, 2) * 1.2 + 3)
    for x in range(3, 16, 3):
        r.add[2:8, x] -= 1
    return r.draw()


def stem():
    """The main menu's upright bar, 18 thick with round ends. Corners of 8, a run of 46."""
    w, h = 18, 62
    r = Relief(w, h, 4, RAMP)
    q = np.hypot(r.x - 8.5, np.maximum(np.maximum(8.5 - r.y, r.y - (h - 9.5)), 0))
    r.lay(q < 9, tube(q, 9))
    for y0, n in ((14, 7), (38, 10)):
        for k in range(n):
            r.paint[(3, y0 + k)] = VERDIGRIS[1]
            r.paint[(2, y0 + k)] = VERDIGRIS[0]
    for x, y in ((12, 24), (6, 32), (13, 49)):
        r.paint[(x, y)], r.paint[(x + 1, y + 1)] = RAMP[1], RAMP[7]
    return r.draw(1.3)


def branch():
    """The bar from the stem to an entry's plate, 12 thick, flaring to 20 at both ends. Corners of 8."""
    w, h = 62, 20
    r = Relief(w, h, 4, RAMP)
    flare = 6 + np.maximum(0, 8 - np.minimum(r.x, w - 1 - r.x)) * .5
    q = np.abs(r.y - 9.5) / flare * 6
    r.lay(q < 6, tube(q, 6))
    return r.draw(1.3)


def joint():
    """The boss where a branch leaves the stem. Corners of 7."""
    r = Relief(16, 16, 5, RAMP)
    q = np.hypot(r.x - 7.5, r.y - 7.5)
    r.lay(q < 7.6, tube(q, 8))
    return r.draw(1.3)


def pieces():
    return {"frame": frame(), "slim": slim(), "slot": slot(False), "slot_lit": slot(True), "sprue": sprue(),
            "plate": plate(2), "hover": plate(3), "lit": plate(6, green=False), "pressed": plate(2, sunk=True), "mold": mold(),
            "entry": plate(2, h=62), "entry_lit": plate(6, green=False, h=62), "stem": stem(), "branch": branch(),
            "joint": joint(), "stem_metal": molten(10, 58, True), "branch_metal": molten(58, 10, False)}


# Each piece at the place SkinSheet.cs reads it from; a look leaves out what it has none of
PLACES = {"frame": (0, 0), "slim": (140, 0), "slot": (210, 0), "slot_lit": (238, 0), "sprue": (210, 30), "plate": (0, 140),
          "hover": (128, 140), "lit": (0, 184), "pressed": (128, 184), "mold": (0, 228), "stem": (212, 42),
          "stem_metal": (232, 42), "branch": (128, 228), "branch_metal": (192, 228), "joint": (128, 250),
          "strap": (192, 238), "strap_side": (226, 238), "entry": (0, 272), "entry_lit": (128, 272),
          "small": (0, 336), "small_hover": (28, 336), "small_lit": (56, 336), "small_pressed": (84, 336)}
LOOKS = {"bronze": (pieces, RAMP), "oak": (ui_look_oak.pieces, ui_look_oak.RAMP),
         "steel": (ui_look_steel.pieces, ui_look_steel.RAMP),
         "magmasteel": (ui_look_magmasteel.pieces, ui_look_magmasteel.RAMP)}

OUT.mkdir(parents=True, exist_ok=True)
for name, (draw, ramp) in LOOKS.items():
    drawn = draw()
    sheet = np.zeros((SHEET[1] + (28 if "small" in drawn else 0), SHEET[0], 4), np.uint8)
    for piece, art in drawn.items():
        px, py = PLACES[piece]
        ph, pw = art.shape[:2]
        sheet[py:py + ph, px:px + pw] = art
    Image.fromarray(sheet).save(OUT / f"{name}.png")
    Image.fromarray(title("CSVOXELENGINE", ramp)).save(OUT / f"{name}-title.png")
