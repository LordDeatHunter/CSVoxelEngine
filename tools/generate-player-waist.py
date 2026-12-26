#!/usr/bin/env python3
"""What a character can wear round the waist (Player/Look, slot waist): for each piece its model
(assets/models/player/waist/<id>.bbmodel, skin embedded) and its data file (assets/data/look/waist/<id>.json).
Grays take the piece's color, gray 160 the color itself, pure blues (ACCENT) on the same scale its accent; PIECES names both.

    python tools/generate-player-waist.py [id ...]   write everything, or the pieces named
    python tools/generate-player-waist.py --check    fail when a file differs or two faces would flicker

Every piece is modeled over the bare torso, whose surface is at x 4 and z 2 to either side: the game moves what lies there out
to the clothes that are worn (Player/Look/WaistFit), so nothing here knows of a shirt. A band is one solid block through the body,
so no gap shows at its edge. What hangs down is in the group Skirt, which the game lays over the legs (SkirtDrape): it needs a
row of points every unit or so and stays at least 0.4 off the legs (z 1.6). Level faces keep off the heights of the hems
and bands of the clothes and of the body's joints (WaistFitTests names a pair that meets). Shapes and cloth are player_shirt_kit.py's.
"""
import importlib.util
import json
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("player_shirt_kit", HERE / "player_shirt_kit.py")
kit = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(kit)
from_kit = ("around", "block", "box", "bump", "cloth", "crease", "mirrored", "plate", "ribs", "trim", "turned", "Face",
            "ACCENT", "BRASS", "DENSITY", "TINT")
(around, block, box, bump, cloth, crease, mirrored, plate, ribs, trim, turned, Face,
 ACCENT, BRASS, DENSITY, TINT) = (getattr(kit, name) for name in from_kit)

ASSETS = HERE.parent / "OpenGLTest" / "assets"


# ---- shapes ----------------------------------------------------------------------------------------

def pillow(x0, y0, x1, y1, back, front, inset, paint):
    """A lump before the belly, its front smaller than its back by inset on every side: a knot, a boss, a pouch."""
    b = [(x1, y1, back), (x0, y1, back), (x0, y0, back), (x1, y0, back)]
    f = [(x1 - inset, y1 - inset, front), (x0 + inset, y1 - inset, front), (x0 + inset, y0 + inset, front), (x1 - inset, y0 + inset, front)]
    return [Face(f, paint)] + [Face([b[i], b[(i + 1) % 4], f[(i + 1) % 4], f[i]], paint) for i in range(4)]


def frame(x0, y0, x1, y1, back, front, bar, paint):
    """A rectangular ring of bars: a buckle, a link of a chain."""
    outer = [(x1, y1), (x0, y1), (x0, y0), (x1, y0)]
    inner = [(x1 - bar, y1 - bar), (x0 + bar, y1 - bar), (x0 + bar, y0 + bar), (x1 - bar, y0 + bar)]
    faces = []
    for i in range(4):
        k = (i + 1) % 4
        o, p, q, r = outer[i], outer[k], inner[k], inner[i]
        faces.append(Face([(*o, front), (*p, front), (*q, front), (*r, front)], paint))
        faces.append(Face([(*o, back), (*p, back), (*p, front), (*o, front)], paint))
        faces.append(Face([(*r, front), (*q, front), (*q, back), (*r, back)], paint))
    return faces


def behind(faces):
    """The faces turned round to the wearer's back."""
    return turned(faces, 180, "y", (0, 0, 0))


def leaning(degrees, x, z, y0, y1, paint):
    """A band that hangs lower on one hip than on the other."""
    slope = np.tan(np.radians(degrees))
    return [face.moved(lambda p: p + np.array([0, p[0] * slope, 0])) for face in around(x, z, y0, y1, paint)]


def tail(rows, front, thick, paint):
    """A strip of cloth hanging before the legs: rows of (y, middle x, half width) from the top down."""
    def ring(y, x, half):
        return [(x + half, y, front), (x - half, y, front), (x - half, y, front + thick), (x + half, y, front + thick)]
    rings = [ring(*row) for row in rows]
    faces = []
    for upper, lower in zip(rings, rings[1:]):
        for i, k in ((0, 1), (1, 2), (2, 3), (3, 0)):
            faces.append(Face([upper[i], upper[k], lower[k], lower[i]], paint))
    low = rings[-1]
    return faces + [Face([low[0], low[1], low[2], low[3]], paint)]


# ---- materials -------------------------------------------------------------------------------------

def leather(seed, material=TINT, base=4.0, edge=True, over=()):
    """Smooth hide: broad worn patches, and a pressed line inside either edge."""
    lines = [trim(lambda t: (t.side in "NSEW") & (np.minimum(t.v, 1 - t.v) * t.h_units * DENSITY < 1), material, step=-1)] if edge else []
    return cloth(base, seed=seed, material=material, patchy=0.5, grain=(2.4, 1.6), over=[*lines, *over])


def metal(seed, material=ACCENT, base=4.2):
    """Worn metal: one broad gleam from the upper left, the lower right dark."""
    return cloth(base, seed=seed, material=material, patchy=0.35, grain=(1.2, 1.0),
                 shade=lambda t: 1.7 * bump(np.abs((t.u + t.v) / 2 - 0.3), 0.22) - 1.5 * np.clip((t.u + t.v) / 2 - 0.62, 0, 1) * 2)


def holes(low, high, y, step=0.75):
    """The punched holes of a strap, between two places across the front."""
    return trim(lambda t: (t.side == "N") & (t.x > low) & (t.x < high) & (np.abs((t.x - low) % step - 0.25) < 0.13)
                & (np.abs(t.y - y) < 0.14), TINT, tone=0)


def stitches(y, tall=0.13):
    """A row of short stitches round the band."""
    return trim(lambda t: (t.side in "NSEW") & (np.abs(t.y - y) < tall) & (np.floor(t.h * DENSITY + 400) % 3 < 2), step=1)


def twist(t):
    """The strands of a rope, running up to one side."""
    if t.side not in "NSEW":
        return np.zeros(t.shape)
    strand = np.floor(t.h * DENSITY * t.left + t.y * DENSITY + 400).astype(int) % 4
    return np.where(strand == 0, -2, 0) + np.where(strand == 2, 1, 0)


# ---- the pieces --------------------------------------------------------------------------------------

def leather_belt():
    """A plain strap with a square buckle, its end tucked through a loop."""
    low, high = 12.45, 13.65
    middle = (low + high) / 2
    strap = around(4.27, 2.27, low, high, leather(201, over=[holes(1.1, 3.4, middle)]))
    end = box(-3.05, low + 0.09, -2.42, -0.5, high - 0.09, -2.2, leather(202, base=4.3))
    loop = box(-2.0, low - 0.1, -2.56, -1.5, high + 0.1, -2.1, leather(203, base=3.4, edge=False))
    buckle = frame(-0.95, low - 0.24, 1.05, high + 0.24, -2.2, -2.66, 0.38, metal(204))
    prong = box(-0.8, middle - 0.15, -2.74, 0.8, middle + 0.15, -2.36, metal(205, base=4.8))
    return {"Torso": strap + end + loop + buckle + prong}


def wide_belt():
    """A broad band stitched along both edges under a great round buckle."""
    low, high = 12.15, 14.28
    middle = (low + high) / 2
    strap = around(4.33, 2.33, low, high, leather(211, over=[stitches(low + 0.38), stitches(high - 0.38)]))
    r, c = 1.5, 0.62
    outline = [(r, c), (c, r), (-c, r), (-r, c), (-r, -c), (-c, -r), (c, -r), (r, -c)]
    disc = plate([(x, middle + y) for x, y in outline], -2.62, -2.2, metal(212, base=3.6), "S")
    boss = [(x * 0.68, middle + y * 0.68) for x, y in outline]
    raised = plate(boss, -2.84, -2.5, metal(213, base=4.8), "S")
    knob = pillow(-0.5, middle - 0.5, 0.5, middle + 0.5, -2.8, -3.06, 0.24, metal(214, base=5.2))
    loop = box(2.5, low - 0.08, -2.5, 3.05, high + 0.08, -2.2, leather(215, base=3.2, edge=False))
    return {"Torso": strap + disc + raised + knob + loop + mirrored(loop)}


def studded_belt():
    """Pyramid studs all the way round a dark strap, and a small buckle."""
    low, high = 12.35, 13.65
    middle = (low + high) / 2
    strap = around(4.28, 2.28, low, high, leather(221, base=3.8))
    stud = lambda x, seed: pillow(x - 0.36, middle - 0.36, x + 0.36, middle + 0.36, -2.2, -2.66, 0.27, metal(seed, base=4.6))
    row = [face for i, x in enumerate((1.72, 2.68, 3.64)) for face in stud(x, 222 + i)]
    back = [face for i, x in enumerate((-3.6, -2.64, -1.68, -0.72)) for face in stud(x, 226 + i)]
    # Those at the sides stand on x 4 instead of z 2
    side = [face for i, x in enumerate((-1.2, 0, 1.2)) for face in stud(x, 230 + i)]
    side = [face.moved(lambda p: p + np.array([0, 0, -2])) for face in side]
    side = turned(side, -90, "y", (0, 0, 0))
    buckle = frame(-0.98, low - 0.18, 0.98, high + 0.18, -2.2, -2.62, 0.36, metal(234))
    prong = box(-0.75, middle - 0.14, -2.7, 0.75, middle + 0.14, -2.34, metal(235, base=4.8))
    return {"Torso": strap + row + mirrored(row) + behind(back + mirrored(back)) + side + mirrored(side) + buckle + prong}


def crossed_belts():
    """Two narrow straps slung over the hips the opposite way, each with its own buckle."""
    parts = []
    for i, (lean, out, at) in enumerate(((9, 0.24, 1.55), (-9, 0.43, -1.35))):
        slope = np.tan(np.radians(lean))
        parts += leaning(lean, 4 + out, 2 + out, 12.42, 13.4, leather(241 + i, base=4.3 - 0.5 * i))
        middle = 12.91 + at * slope
        front = -2 - out
        clasp = frame(at - 0.72, middle - 0.72, at + 0.72, middle + 0.72, front + 0.1, front - 0.34, 0.3, metal(243 + i))
        clasp += box(at - 0.55, middle - 0.13, front - 0.42, at + 0.55, middle + 0.13, front - 0.1, metal(245 + i, base=4.8))
        parts += turned(clasp, lean, "z", (at, middle, 0))
    return {"Torso": parts}


def rope_belt():
    """Two turns of thick rope, knotted before one hip, the ends bound and frayed."""
    rope = lambda seed, base=4.4: cloth(base, seed=seed, patchy=0.3, weave=twist)
    turns = []
    for i, (low, out) in enumerate(((12.53, 0.42), (13.14, 0.36))):
        # Thicker in the middle than along its edges, as a cord is round
        x, z = 4 + out, 2 + out
        lower = block((-x, -z, x, z), (-x + 0.2, -z + 0.2, x - 0.2, z - 0.2), low, low + 0.33, rope(251 + i, 3.8), "U")
        upper = block((-x + 0.2, -z + 0.2, x - 0.2, z - 0.2), (-x, -z, x, z), low + 0.33, low + 0.66, rope(253 + i, 4.8), "D")
        turns += lower + upper
    x = 1.25
    knot = pillow(x - 0.95, 12.38, x + 0.95, 13.96, -2.1, -3.3, 0.34, rope(255, 4.6))
    wrap = box(x - 0.36, 12.24, -3.46, x + 0.36, 14.08, -2.2, rope(256, 5.0))
    ends = []
    for i, (lean, length) in enumerate(((0.55, 7.7), (-0.5, 8.7))):
        rows = [(y, x + lean * (0.5 + 0.5 * (12.6 - y) / (12.6 - length)), 0.32) for y in np.linspace(12.6, length, 5)]
        ends += tail(rows, -2.78 - 0.07 * i, 0.4, rope(257 + i))
        bottom, middle, _ = rows[-1]
        ends += tail([(bottom + 0.5, middle, 0.42), (bottom - 0.05, middle, 0.42)], -2.94, 0.64, cloth(4.2, seed=259 + i, material=ACCENT, patchy=0.3))
        ends += tail([(bottom - 0.02, middle, 0.3), (bottom - 0.95, middle, 0.46)], -2.89, 0.47, cloth(4.8, seed=261 + i, patchy=0.2, weave=ribs(2, 0)))
    return {"Torso": turns + knot + wrap, "Skirt": ends}


def sash():
    """A long cloth wound round the waist and knotted at one hip, its ends hanging down the thigh."""
    low, high = 12.25, 14.15
    wound = [crease("NS", (-3.9, y), (3.9, y + rise), 0.42, 0.55) for y, rise in ((12.75, 0.35), (13.6, -0.3))]
    wound += [crease("EW", (-1.9, 12.95), (1.9, 13.35), 0.42, 0.5)]
    band = around(4.3, 2.32, low, high, cloth(4.3, wound, 271, patchy=0.45), (0.02, 0.02))
    # The upper turn of the cloth lies over the lower one
    turn = around(4.42, 2.46, 13.17, 13.88, cloth(4.6, wound[1:], 272, patchy=0.45), (0.0, 0.0))
    x = -2.55
    knot = pillow(x - 0.95, 12.34, x + 0.95, 14.02, -2.2, -3.2, 0.36, cloth(4.7, [crease("N", (x - 0.6, 13.7), (x + 0.5, 12.8), 0.35, 0.6)], 273))
    end = lambda seed: cloth(4.3, [crease("NS", (x - 0.35, 12.4), (x - 0.25, 7), 0.4, 0.55), crease("NS", (x + 0.7, 12), (x + 0.5, 7), 0.3, 0.45)], seed,
                             over=[trim(lambda t: np.abs(t.y - hem(seed) - 0.95) < 0.26, ACCENT, step=0)])
    hem = lambda seed: 6.95 if seed == 274 else 8.15
    fringe = lambda seed: cloth(4.4, seed=seed, material=ACCENT, patchy=0.2, weave=ribs(3, 0))

    def hang(seed, middle, lean, front, half):
        bottom = hem(seed)
        rows = [(y, middle + lean * (12.7 - y) / 5.7, half * (0.62 + 0.38 * min(1, (12.7 - y) / 2.4))) for y in np.linspace(12.7, bottom, 6)]
        at = rows[-1]
        return tail(rows, front, 0.24, end(seed)) + tail([(bottom + 0.02, at[1], half * 0.93), (bottom - 0.6, at[1], half * 0.97)], front + 0.05, 0.14, fringe(seed + 2))
    return {"Torso": band + turn + knot, "Skirt": hang(274, x - 0.2, -0.12, -2.4, 0.78) + hang(275, x + 0.35, 0.45, -2.72, 0.7)}


def obi():
    """A broad stiff band with a cord round its middle and a flat bow at the back."""
    low, high = 12.25, 15.0
    pattern = trim(lambda t: (t.side in "NSEW") & (np.minimum(np.abs(t.y - 12.62), np.abs(t.y - 14.62)) < 0.13), ACCENT, step=0)
    band = around(4.3, 2.3, low, high, cloth(4.3, [crease("NS", (-3.8, 13.2), (3.8, 12.95), 0.3, 0.35)], 281, patchy=0.35, over=[pattern]))
    cord = around(4.44, 2.44, 13.45, 13.93, cloth(4.5, seed=282, material=ACCENT, patchy=0.2, weave=ribs(3, 1)))
    tie = pillow(-0.42, 13.4, 0.42, 14.04, -2.4, -2.72, 0.14, cloth(5, seed=283, material=ACCENT, patchy=0.2))
    silk = lambda seed, base=4.4: cloth(base, [crease("S", (0.4, 13.8), (3.0, 14.5), 0.4, 0.6), crease("S", (-0.4, 13.8), (-3.0, 14.5), 0.4, 0.6)], seed, patchy=0.4)
    loop = [(0.2, 13.35), (1.5, 12.95), (3.25, 13.05), (3.45, 14.1), (3.25, 14.95), (1.5, 14.75), (0.2, 14.15)]
    fold = [(0.35, 13.55), (1.5, 13.3), (2.75, 13.4), (2.85, 14.05), (2.75, 14.6), (1.5, 14.45), (0.35, 13.95)]
    bow = plate(loop, -3.02, -2.2, silk(284)) + plate(fold, -3.3, -2.9, silk(285, 4.9))
    drops = [turned(plate([(-0.75, 11.62), (0.75, 11.62), (0.6, 13.6), (-0.6, 13.6)], front, -2.1 + 0.05 * i, silk(286 + i, 3.8)), lean, "z", (0, 13.6, 0))
             for i, (lean, front) in enumerate(((14, -2.78), (-14, -2.68)))]
    knot = pillow(-0.62, 13.1, 0.62, 14.42, -2.3, -3.62, 0.2, cloth(4.7, seed=288, patchy=0.35))
    return {"Torso": band + cord + tie + behind(bow + mirrored(bow) + drops[0] + drops[1] + knot)}


def gi_belt():
    """The belt of a gi: wound twice, a flat knot in front and two stiff ends, a bar across each."""
    cotton = lambda seed, base=4.2, over=(): cloth(base, seed=seed, patchy=0.35, weave=lambda t: np.where(
        (t.side in "NSEW") & (np.floor(t.y * DENSITY * 1.0 + 400) % 2 < 1), -1, 0), over=over)
    band = around(4.3, 2.3, 12.35, 13.45, cotton(291))
    turn = around(4.42, 2.42, 12.5, 13.2, cotton(292, 4.7))
    knot = turned(pillow(-0.82, 12.36, 0.82, 13.54, -2.3, -3.02, 0.24, cotton(293, 5.0)), 10, "z", (0, 12.95, 0))
    ends = []
    for i, (lean, bottom, front) in enumerate(((1.75, 8.35, -2.72), (-1.6, 8.7, -2.46))):
        bar = trim(lambda t, b=bottom: np.abs(t.y - b - 0.9) < 0.3, ACCENT, step=0)
        rows = [(y, lean * (0.12 + 0.88 * (12.9 - y) / (12.9 - bottom)), 0.5) for y in np.linspace(12.9, bottom, 5)]
        ends += tail(rows, front, 0.22, cotton(294 + i, 4.5, [bar]))
    return {"Torso": band + turn + knot, "Skirt": ends}


def utility_belt():
    """Webbing with four pouches, two before the hips and two behind."""
    low, high = 12.35, 13.65
    middle = (low + high) / 2
    webbing = around(4.28, 2.28, low, high, cloth(3.9, seed=301, patchy=0.3, weave=ribs(3, 0), over=[stitches(low + 0.38), stitches(high - 0.38)]))
    clip = pillow(-0.85, low - 0.1, 0.85, high + 0.1, -2.2, -2.62, 0.14, metal(302, BRASS, 3.8))
    slot = box(-0.4, middle - 0.3, -2.7, 0.4, middle + 0.3, -2.5, metal(303, BRASS, 2.4))
    canvas = lambda seed, base=4.2: cloth(base, seed=seed, material=ACCENT, patchy=0.5)

    def pouch(x0, x1, top, bottom, seed):
        body = pillow(x0, bottom, x1, top, -2.1, -3.38, 0.16, canvas(seed, 4.0))
        lid = block((x0 - 0.1, -3.36, x1 + 0.1, -2.1), (x0 - 0.1, -3.54, x1 + 0.1, -2.1), top - 0.82, top + 0.12, canvas(seed + 1, 4.8))
        middle = (x0 + x1) / 2
        button = pillow(middle - 0.24, top - 1.02, middle + 0.24, top - 0.54, -3.4, -3.68, 0.1, metal(seed + 2, BRASS, 4.6))
        return body + lid + button
    front = pouch(1.75, 3.6, 13.76, 11.62, 304)
    back = pouch(0.55, 3.3, 13.8, 11.56, 308)
    return {"Torso": webbing + clip + slot + front + mirrored(front) + behind(back + mirrored(back))}


def chain_belt():
    """Heavy links round the waist, hooked into a round clasp, the spare end hanging."""
    steel = lambda seed, base=4.4: metal(seed, TINT, base)
    y = 12.98
    # Where links and clasp end: so deep in the body that no fit brings their backs out to the planes of clothes or thighs, and before
    # the links round the corner
    inside = -1.21

    def links(places, seed):
        """Links lying flat and standing on edge by turns, at places across the front, each turned a little: no upright
        face then runs along one of the clothes or the arms."""
        faces = []
        for i, x in enumerate(places):
            if i % 2 == 0:
                link = frame(x - 0.62, y - 0.46, x + 0.62, y + 0.46, -2.08, -2.38, 0.25, steel(seed + i))
            else:
                link = box(x - 0.45, y - 0.15, -2.5, x + 0.45, y + 0.15, inside, steel(seed + i, 3.6))
            faces += turned(link, 3, "y", (x, y, -2.2))
        return faces
    front = links([1.55 + 0.72 * i for i in range(4)], 311)
    back = links([0.74 * i for i in range(6)], 317)
    middle, half = back[:12], back[12:]
    side = [face.moved(lambda p: p + np.array([0, 0, -2])) for face in links([-1.44 + 0.72 * i for i in range(5)], 325)]
    side = turned(side, -90, "y", (0, 0, 0))
    r, c = 0.85, 0.37
    disc = [(r, c), (c, r), (-c, r), (-r, c), (-r, -c), (-c, -r), (c, -r), (r, -c)]
    clasp = plate([(px, y + py) for px, py in disc], -2.6, inside + 0.1, metal(331, base=4.0))
    clasp += pillow(-0.55, y - 0.55, 0.55, y + 0.55, -2.55, -2.95, 0.24, metal(332, base=4.8))
    hanging = []
    for i, at in enumerate((11.9, 11.16, 10.42, 9.68)):
        if i % 2 == 0:
            hanging += tail([(at + 0.47, 0, 0.11), (at - 0.47, 0, 0.11)], -2.76, 0.5, steel(333 + i, 3.6))
        else:
            hanging += frame(-0.4, at - 0.58, 0.4, at + 0.58, -2.38, -2.64, 0.24, steel(333 + i))
    drop = [(0.0, 9.5), (-0.52, 8.7), (0.0, 7.9), (0.52, 8.7)]
    hanging += plate(drop, -2.72, -2.34, metal(338, base=4.6))
    return {"Torso": front + mirrored(front) + behind(middle + half + mirrored(half)) + side + mirrored(side) + clasp, "Skirt": hanging}


def cincher():
    """A stiff band from the hips to the ribs, seamed down its panels and laced in front."""
    low, high = 12.15, 15.12
    seams = trim(lambda t: (t.side in "NS") & (np.abs(np.abs(t.x) - 2.6) < 0.13) | (t.side in "EW") & (np.abs(t.z) < 0.13), step=-1)
    hems = trim(lambda t: (t.side in "NSEW") & (np.minimum(t.y - low, high - t.y) < 0.26), step=-1)
    pulled = [crease("N", (s * 1.0, y), (s * 2.5, y - 0.35), 0.4, 0.45) for s in (1, -1) for y in (14.4, 13.4)]
    band = around(4.3, 2.3, low, high, cloth(4.2, pulled, 341, patchy=0.4, over=[seams, hems]))
    placket = box(0.42, low - 0.07, -2.5, 1.0, high + 0.07, -2.1, cloth(4.8, seed=342, patchy=0.3))
    laces = []
    for i, y in enumerate((12.75, 13.65, 14.55)):
        for k, lean in enumerate((24, -24)):
            strand = box(-0.72, y - 0.13, -2.62 - 0.1 * k, 0.72, y + 0.13, -2.44 + 0.06 * k, cloth(4.8 - 0.8 * (k == 0), seed=343 + i, material=ACCENT, patchy=0.2))
            laces += turned(strand, lean, "z", (0, y, 0))
    return {"Torso": band + placket + mirrored(placket) + laces}


# id, name, what draws it, the color it comes in, its accent's color and what that colors
PIECES = [
    ("leather_belt", "Leather Belt", leather_belt, "#7A4A2C", "#D0A24C", "Buckle"),
    ("wide_belt", "Wide Belt", wide_belt, "#4E342A", "#C99A48", "Buckle"),
    ("studded_belt", "Studded Belt", studded_belt, "#34303A", "#B9BEC8", "Studs"),
    ("crossed_belts", "Crossed Belts", crossed_belts, "#8A5A34", "#B4B8C0", "Buckles"),
    ("utility_belt", "Utility Belt", utility_belt, "#4A4238", "#8E7A4E", "Pouches"),
    ("rope_belt", "Rope Belt", rope_belt, "#B89A64", "#8C4A34", "Bindings"),
    ("chain_belt", "Chain Belt", chain_belt, "#A8AEBA", "#C99A48", "Clasp"),
    ("sash", "Sash", sash, "#A8323A", "#E0BC68", "Fringe"),
    ("gi_belt", "Gi Belt", gi_belt, "#34323C", "#C8A24E", "Bars"),
    ("obi", "Obi", obi, "#5A4684", "#E2C27A", "Cord"),
    ("cincher", "Waist Cincher", cincher, "#5E3A34", "#D8C8A4", "Laces"),
]


def files(index):
    """The files of one piece by their paths, and what would flicker."""
    name, title, make, color, accent, accent_name = PIECES[index]
    parts = make()
    data = {"name": title, "order": 10 * (index + 1), "model": True, "color": color, "accent": accent, "accentName": accent_name}
    return {
        ASSETS / "models" / "player" / "waist" / f"{name}.bbmodel": kit.model(name, parts).encode(),
        ASSETS / "data" / "look" / "waist" / f"{name}.json": (json.dumps(data, indent=2) + "\n").replace("\n", "\r\n").encode(),
    }, [f"{name}: {problem}" for problem in kit.flickers(parts)]


def main():
    named = [i for i, piece in enumerate(PIECES) if piece[0] in sys.argv] or range(len(PIECES))
    written, problems = {}, []
    with ProcessPoolExecutor(max_workers=4) as pool:
        for made, found in pool.map(files, named):
            written.update(made)
            problems += found
    for problem in problems:
        print("flicker:", problem)
    if "--check" in sys.argv:
        stale = [path.name for path, data in written.items()
                 if not path.exists() or path.read_bytes().replace(b"\r\n", b"\n") != data.replace(b"\r\n", b"\n")]
        if stale:
            print("differs:", ", ".join(stale))
        return 1 if stale or problems else 0
    for path, data in written.items():
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
    print(f"{len(written)} files")
    return 0


if __name__ == "__main__":
    sys.exit(main())
