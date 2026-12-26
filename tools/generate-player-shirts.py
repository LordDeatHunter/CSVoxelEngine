#!/usr/bin/env python3
"""The shirts a character can wear (Player/Look, slot shirt): for each one its paint over the body's skin
(assets/models/player/shirt/<id>.png), its model (<id>.bbmodel, skin embedded) and its data file (assets/data/look/shirt).
Grays take the player's shirt color, gray 160 the color itself, and pure blues (ACCENT) on the same scale the accent of the
piece; leather, brass and horn stay as they are. SHIRTS names the colors each one comes in.

    python tools/generate-player-shirts.py [id ...]   write everything, or the shirts named
    python tools/generate-player-shirts.py --check    fail when a file differs or two faces would flicker

A new shirt is a function that returns (paints, parts), listed in SHIRTS. The shapes and the cloth are player_shirt_kit.py's.
"""
import importlib.util
import json
import math
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("player_shirt_kit", HERE / "player_shirt_kit.py")
kit = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(kit)
from_kit = ("around", "bare", "block", "box", "cloth", "cables", "crease", "flap", "gather", "mirrored", "plate", "ribs",
            "slanted", "sleeve", "trim", "turned", "ACCENT", "LINEN", "LEATHER", "BRASS", "HORN")
(around, bare, block, box, cloth, cables, crease, flap, gather, mirrored, plate, ribs, slanted, sleeve, trim, turned,
 ACCENT, LINEN, LEATHER, BRASS, HORN) = (getattr(kit, name) for name in from_kit)

ASSETS = HERE.parent / "OpenGLTest" / "assets"

# ---- folds a body makes ----------------------------------------------------------------------------

# Cloth hangs from the shoulders and the chest and is pulled in at the waist: the side it lies on, the fold's two ends,
# its width and how far it stands up
DRAPE = [
    ("N", (3.9, 19.4), (1.0, 17.4), 1.0, 1.0), ("N", (-3.9, 19.0), (-1.5, 17.5), 0.9, 0.8),
    ("N", (3.9, 15.6), (0.4, 14.3), 0.9, 1.0), ("N", (-3.9, 14.9), (-0.8, 13.7), 0.9, 1.0),
    ("N", (2.9, 13.4), (0.2, 12.7), 0.7, 0.7),
    ("S", (-3.6, 20.6), (-1.0, 17.8), 1.1, 0.8), ("S", (3.6, 20.2), (1.4, 17.6), 1.0, 0.6),
    ("S", (-3.9, 15.4), (-0.2, 14.2), 0.9, 1.0), ("S", (3.9, 14.8), (0.8, 13.5), 0.9, 0.9),
    ("E", (1.8, 17.4), (-1.8, 15.9), 0.9, 1.0), ("E", (1.8, 14.6), (-1.6, 13.5), 0.8, 1.0),
    ("W", (-1.8, 17.4), (1.8, 15.9), 0.9, 1.0), ("W", (-1.8, 14.6), (1.6, 13.5), 0.8, 1.0),
]


def drape(seed, depth=1.0):
    """The torso's folds as this shirt has them: the same pull on the cloth, never the same creases."""
    dice = np.random.default_rng(seed)
    folds = []
    for side, a, b, width, height in DRAPE:
        (ax, ay), (bx, by) = a, b
        up, down, reach = dice.uniform(-0.8, 0.8), dice.uniform(-0.9, 0.7), dice.uniform(-0.9, 0.9)
        folds.append(crease(side, (ax, ay + up), (bx + reach, by + down), width * dice.uniform(0.8, 1.2),
                            depth * height * dice.uniform(0.55, 1.1)))
    return folds


UPPER = [gather(20.0, 0.9, 0.7, 0.7, 0.6), gather(17.6, 0.8, 0.9, 0.8, 2.4), gather(15.9, 0.7, 1.0, 0.5, 4.0)]
FORE = [gather(14.4, 0.8, 1.0, 0.6, 1.0), gather(12.9, 0.7, 0.8, 0.7, 3.1), gather(11.5, 0.6, 0.7, 0.4, 5.0)]
LOOSE_FORE = [gather(14.3, 0.9, 1.0, 0.6, 1.0), gather(12.7, 0.9, 1.1, 0.5, 3.1), gather(11.7, 0.7, 1.0, 0.3, 5.0)]


def under_arm(t):
    """The shadow the arms and the head throw on the torso."""
    side = 0.7 * np.clip((np.abs(t.x) - 3.1) / 0.9, 0, 1) if t.side in "NS" else 0.5
    return -side * np.clip((t.y - 13) / 5, 0, 1) - 0.9 * np.clip((t.y - 21.2) / 0.7, 0, 1)


def on(paint, *parts):
    return {part: paint for part in parts}


ARMS = ("UpperArmL", "UpperArmR")
FORES = ("ForearmL", "ForearmR")


def pair(part, faces):
    """A right limb's faces and their mirror on the left."""
    return {part + "R": faces, part + "L": mirrored(faces)}


def merged(*groups):
    parts = {}
    for group in groups:
        for part, faces in group.items():
            parts.setdefault(part, []).extend(faces)
    return parts


def button(x, y, z, size=0.42, material=HORN):
    paint = cloth(5, material=material, patchy=0, over=[trim(lambda t: t.v > 0.6, material, 3)])
    half = size / 2
    return box(x - half, y - half, z - 0.16, x + half, y + half, z, paint, "S")


def neckline(half, depth, back=0.6, sharp=2.0):
    """The bare place under the chin: half wide at the top of the torso, depth deep in front."""
    def where(t):
        if t.side == "U":
            return (np.abs(t.x) < half) & (np.abs(t.z) < 1.4)
        if t.side not in "NS":
            return False
        deep = depth if t.side == "N" else back
        return np.abs(t.x) < half * np.clip(1 - np.clip((22 - t.y) / deep, 0, 2) ** sharp, 0, None) ** (1 / sharp)
    return where


def rim(where, width=0.5):
    """The band of cloth along a neckline: what the same line grown by width adds."""
    def band(t):
        near = np.zeros(t.shape, dtype=bool)
        for dx, dy in ((width, 0), (-width, 0), (0, width), (width * 0.7, width * 0.7), (-width * 0.7, width * 0.7)):
            near |= np.broadcast_to(where(t.shifted(dx, dy)), t.shape)
        return near & ~np.broadcast_to(where(t), t.shape)
    return band


def wrist(y=10.6):
    return bare(lambda t: (t.y < y) | (t.side == "D"))


def row(y, width=0.13):
    return lambda t: (np.abs(t.y - y) < width) & (t.side in "NSEW")


def below(y):
    return lambda t: t.y < y


# ---- the shirts --------------------------------------------------------------------------------------

def tshirt():
    neck = neckline(1.9, 1.5)
    body = cloth(4.4, drape(11), 11, shade=under_arm, over=[trim(rim(neck, 0.55), step=-1), bare(neck)])
    hem = cloth(4.4, drape(11), 11, shade=under_arm, over=[trim(row(12.55), step=-2)])
    arm = cloth(4.4, UPPER[:2], 12, over=[trim(row(17.35), step=-2)])
    parts = merged(
        {"Torso": around(4.04, 2.05, 11.75, 17.2, hem, (0.26, 0.31), "U")},
        pair("UpperArm", sleeve(0.26, 16.6, 21.45, arm, 0.36)))
    return {"Torso": body, **on(cloth(4.0, UPPER, 12, over=[bare(below(17.2))]), *ARMS)}, parts


def long_sleeve():
    """A henley: raglan sleeves in the accent, a buttoned placket, ribbed cuffs."""
    neck = neckline(1.7, 1.1)
    raglan = lambda t: (np.abs(t.x) > 2.0 + (22 - t.y) * 0.8) & (t.side in "NS") | (t.side in "EW") & (t.y > 19.4)
    body = cloth(4.8, drape(21), 21, shade=under_arm, over=[trim(raglan, ACCENT, step=-1), trim(rim(neck, 0.5), ACCENT, step=-1), bare(neck)])
    arm = cloth(4.2, UPPER, 22, ACCENT)
    fore = cloth(4.2, FORE, 23, ACCENT, over=[wrist(10.4)])
    strip = cloth(5.0, seed=24, patchy=0.3, over=[trim(lambda t: np.abs(t.x) > 0.42, step=-2)])
    cuff = cloth(4.2, seed=25, material=ACCENT, patchy=0.2, weave=ribs())
    hem = cloth(4.8, drape(21), 21, shade=under_arm, over=[trim(row(12.5), step=-2)])
    placket = box(-0.62, 17.7, -2.24, 0.62, 21.0, -1.9, strip, "S")
    for y in (18.3, 19.4, 20.5):
        placket += button(0, y, -2.24)
    parts = merged({"Torso": placket + around(4.04, 2.05, 11.9, 14.4, hem, (0.16, 0.22), "U")},
                   pair("Forearm", sleeve(0.24, 10.1, 11.7, cuff)))
    return {"Torso": body, **on(arm, *ARMS), **on(fore, *FORES)}, parts


def tank_top():
    neck = neckline(2.05, 3.3, 2.2, 2.4)

    def shoulder(t):
        if t.side in "EW":
            return t.y > 17.6
        if t.side == "U":
            return np.abs(t.x) > 3.35
        # The back is cut in between the shoulder blades
        cut = 3.35 if t.side == "N" else 2.75
        return np.abs(t.x) > cut + 1.2 * np.clip((18.6 - t.y) / 1.1, 0, 1) ** 2
    open_at = lambda t: np.broadcast_to(neck(t), t.shape) | np.broadcast_to(shoulder(t), t.shape)
    body = cloth(4.4, drape(31), 31, over=[trim(rim(open_at, 0.45), ACCENT, step=0), bare(open_at)])
    loose = cloth(4.4, drape(31), 31, over=[trim(row(12.4), step=-2)])
    return {"Torso": body}, {"Torso": around(4.04, 2.05, 11.75, 16.4, loose, (0.26, 0.31), "U")}


def collar(paint, spread=0.0, z=-2.18):
    """The two wings of a shirt collar and the stand behind them."""
    wing = plate([(0.2, 21.95), (2.95, 21.95), (2.9, 20.9), (1.75 + spread, 19.75), (0.35, 21.1)], z - 0.36, z, paint)
    wing = turned(wing, 7, "x", (0, 21.9, z))
    stand = box(2.55, 20.95, -2.1, 3.05, 21.96, 2.42, paint)
    return wing + mirrored(wing) + stand + mirrored(stand) + box(-2.5, 20.95, 2.05, 2.5, 21.9, 2.36, paint)


def button_shirt():
    """Sleeves rolled up over the elbow, a collar, a breast pocket, curved tails."""
    neck = neckline(1.5, 1.6, 0.0001)
    body = cloth(3.9, drape(41), 41, shade=under_arm, over=[bare(neck)])
    arm = cloth(3.8, UPPER, 42)
    roll = cloth(4.4, seed=43, patchy=0.3, over=[trim(lambda t: np.abs(t.v - 0.52) < 0.09, step=-3)])
    crisp = cloth(4.8, seed=44, patchy=0.25, over=[trim(lambda t: (t.v > 0.86) | (t.u < 0.09) | (t.u > 0.91), step=-1)])
    front = cloth(4.4, seed=45, patchy=0.3, over=[trim(lambda t: np.abs(t.x) > 0.5, step=-2)])
    pocket = cloth(4.4, seed=46, patchy=0.3, over=[trim(lambda t: np.abs(t.v - 0.3) < 0.07, step=-3)])
    tail = cloth(3.9, drape(41), 41, over=[trim(lambda t: t.v > 0.9, step=-1)])
    strip = box(-0.65, 12.9, -2.2, 0.65, 20.9, -1.9, front, "S")
    for y in (13.9, 15.8, 17.7, 19.6):
        strip += button(0, y, -2.2, material=ACCENT)
    # Slim enough to be tucked into a skirt's band, and no longer than it: the cloth below swings
    tails = plate([(-4.24, 13.6), (4.24, 13.6), (4.24, 12.8), (2.9, 12.0), (0, 11.7), (-2.9, 12.0), (-4.24, 12.8)], -2.3, -2.06, tail)
    tails += plate([(-4.24, 13.6), (4.24, 13.6), (4.24, 12.8), (2.9, 11.95), (0, 11.67), (-2.9, 11.95), (-4.24, 12.8)], 2.06, 2.3, tail)
    side = box(4.13, 12.8, -2.06, 4.24, 13.6, 2.06, tail, "NS")
    tails += side + mirrored(side)
    breast = plate([(-3.2, 18.6), (-1.3, 18.6), (-1.3, 16.9), (-2.25, 16.4), (-3.2, 16.9)], -2.24, -1.95, pocket, "S")
    parts = merged({"Torso": strip + tails + breast + collar(crisp)},
                   pair("UpperArm", sleeve(0.2, 15.35, 18.1, arm, 0.12)),
                   pair("Forearm", sleeve(0.52, 13.3, 15.05, roll)))
    return {"Torso": body, **on(arm, *ARMS), **on(cloth(4.2, FORE, 43, over=[bare(below(13.5))]), *FORES)}, parts


def loose_sleeves(paint_upper, paint_fore, out=0.42, cuff_paint=None, cuff_out=0.2, cuff=(10.1, 11.7)):
    """Full sleeves that sag over a tight cuff."""
    return merged(
        pair("UpperArm", sleeve(out, 14.95, 21.5, paint_upper, 0.05)),
        pair("Forearm", sleeve(out - 0.12, cuff[1] - 0.3, 15.5, paint_fore, 0.1) + (sleeve(cuff_out, cuff[0], cuff[1], cuff_paint) if cuff_paint else [])))


def hoodie():
    def hood_shadow(t):
        under = (t.side == "S") & (np.abs(t.x) < 3.6 - (20.6 - t.y) * 0.4) & (t.y > 14.9)
        return under_arm(t) - np.where(under, 1.8, 0)
    fleece = cloth(4.2, drape(51), 51, shade=hood_shadow)
    arm, fore = cloth(4.3, UPPER, 52, relief=2.6), cloth(4.3, LOOSE_FORE, 53, relief=2.6)
    rib = cloth(3.6, seed=54, patchy=0.2, weave=ribs())
    pouch = cloth(4.4, [crease("N", (2.4, 15.6), (0.4, 14.6), 0.8, 0.7)], 55, ACCENT, patchy=0.4,
                  over=[trim(lambda t: (t.side == "N") & (np.abs(t.x) > 3.15 - (t.y - 13.6) * 0.42), ACCENT, step=-2),
                        trim(lambda t: (t.side == "N") & (t.y > 16.2), ACCENT, step=-1)])
    hood = cloth(5.1, [crease("S", (0, 21.4), (0, 17.6), 1.0, 1.0), crease("S", (-2.8, 21.2), (-0.8, 18.4), 0.8, 0.9),
                       crease("S", (2.8, 21.2), (0.9, 18.6), 0.8, 0.7)], 56,
                 over=[trim(lambda t: (t.side == "S") & (np.abs(t.x) < 0.14), step=-2)])
    rolled = cloth(5.6, seed=58, patchy=0.3, over=[trim(lambda t: t.v > 0.8, step=-3)])
    inside = cloth(2.0, seed=57, patchy=0.4)
    cord = cloth(4.8, material=ACCENT, patchy=0, over=[trim(lambda t: t.v > 0.82, ACCENT, 2)])
    # The hood's bag hangs down the back, open at the top; two rolls bring it round to the throat
    bag = block((-3.0, 2.3, 3.0, 4.75), (-1.1, 2.3, 1.1, 3.0), 15.9, 18.7, hood, "UN")
    bag += block((-3.8, 2.3, 3.8, 5.5), (-3.0, 2.3, 3.0, 4.75), 18.7, 20.9, hood, "UDN")
    bag += block((-3.6, 2.3, 3.6, 5.1), (-3.8, 2.3, 3.8, 5.5), 20.9, 21.9, rolled, "UDN")
    bag += box(-3.7, 21.0, 2.3, 3.7, 21.5, 5.25, inside, "NSEWD")
    side = block((2.2, -2.5, 3.8, 3.0), (2.5, -2.3, 4.1, 3.0), 20.7, 21.93, hood, "S")
    throat = plate([(3.7, 21.85), (3.95, 20.8), (1.6, 19.2), (0.1, 18.5), (0.1, 19.6), (1.7, 20.9), (2.1, 21.85)], -3.02, -2.3, hood)
    cords = box(0.95, 16.7, -3.2, 1.25, 19.6, -2.9, cord)
    parts = merged(
        {"Torso": around(4.3, 2.4, 13.1, 21.55, fleece, (0.18, 0.2)) + around(4.2, 2.28, 11.8, 13.4, rib)
         + block((-2.2, -2.76, 2.2, -2.3), (-3.2, -2.8, 3.2, -2.3), 13.6, 16.6, pouch, "S")
         + bag + side + mirrored(side) + throat + mirrored(throat) + cords + mirrored(cords)},
        loose_sleeves(arm, fore, 0.46, rib))
    under = cloth(4.0, UPPER, 52)
    return {"Torso": cloth(3.4, drape(51), 51), **on(under, *ARMS), **on(cloth(4.0, FORE, 53, over=[wrist()]), *FORES)}, parts


def sweater():
    """Thick wool: a yoke knitted in, a fat hem and turned back cuffs."""
    def yoke(t):
        if t.side not in "NSEW":
            return False
        a = np.floor(t.h * 4 + 404).astype(int) % 8
        b = np.floor((t.y - 17.0) * 4).astype(int)
        return (b >= 0) & (b < 13) & ((b < 2) | (b > 10) | (np.abs(b - 6) + np.abs(a - 4) <= 3))
    wool = dict(patchy=0.35, relief=2.4)
    plaits = cables()
    body = cloth(4.4, drape(61), 61, shade=under_arm, over=[trim(yoke, ACCENT)],
                 weave=lambda t: np.where(t.y < 16.7, plaits(t), 0), **wool)
    arm, fore = cloth(4.3, UPPER, 62, over=[trim(yoke, ACCENT)], **wool), cloth(4.3, LOOSE_FORE, 63, **wool)
    rib = cloth(4.0, seed=64, patchy=0.2, weave=ribs())
    neck = around(3.05, 2.72, 20.75, 21.94, rib, (0.12, 0.1))
    parts = merged({"Torso": around(4.34, 2.42, 13.1, 21.6, body, (0.26, 0.24)) + around(4.72, 2.8, 11.55, 13.5, rib) + neck},
                   loose_sleeves(arm, fore, 0.46, rib, 0.62, (10.2, 12.2)))
    return {"Torso": cloth(3.6, drape(61), 61), **on(cloth(4, UPPER, 62), *ARMS), **on(cloth(4, FORE, 63, over=[wrist()]), *FORES)}, parts


def turtleneck():
    """Fine rib from the wrists to a folded roll neck, close to the body."""
    fine = dict(patchy=0.4, weave=ribs(4, 0))
    body = cloth(4.5, drape(71), 71, shade=under_arm, relief=2.6, **fine)
    arm, fore = cloth(4.4, UPPER, 72, relief=2.6, **fine), cloth(4.4, FORE, 73, relief=2.6, over=[bare(lambda t: (t.y < 9.9) | (t.side == "D"))], **fine)
    roll = cloth(4.9, [gather(20.9, 0.7, 0.9, 0.25, 1.2)], 74, patchy=0.3, weave=ribs(4, 0))
    band = cloth(4.2, seed=75, patchy=0.2, weave=ribs())
    parts = merged({"Torso": around(3.2, 3.0, 20.35, 21.5, roll, (0.12, 0.05)) + around(2.95, 2.7, 21.3, 21.96, roll)
                    + around(4.14, 2.16, 11.85, 13.3, band)},
                   pair("Forearm", sleeve(0.16, 9.7, 11.25, band)))
    return {"Torso": body, **on(arm, *ARMS), **on(fore, *FORES)}, parts


def tunic():
    """A long tunic, a little drawn in at the waist: wide short sleeves, a laced throat, trimmed skirts that part with the legs."""
    neck = lambda t: ((np.abs(t.x) < 0.55) & (t.y > 18.2) & (t.side == "N")) | neckline(1.9, 0.9)(t)
    laces = lambda t: (t.side == "N") & (np.abs(t.x) < 1.1) & ((t.y - 18.55) % 0.75 < 0.26) & (t.y > 18.55) & (t.y < 20.9)
    body = cloth(4.4, drape(81), 81, shade=under_arm, over=[bare(neck), trim(rim(neck, 0.6), ACCENT), trim(laces, LEATHER, 2)])
    hang = [crease("NS", (x, 13.2), (x * 1.12, 8.4), 0.75, 1.0) for x in (-3.2, -1.3, 1.0, 2.9)] \
        + [crease("EW", (z, 13.2), (z * 1.2, 8.4), 0.7, 1.0) for z in (-1.3, 0.9)]
    edge = lambda y: [trim(lambda t: (t.y < y + 0.85) & (t.side in "NSEW"), ACCENT), trim(row(y + 0.98), step=-2)]
    skirt = cloth(4.2, hang, 82, over=edge(9.0))
    blouse = cloth(4.4, drape(81), 81, shade=under_arm)
    top = cloth(4.2, hang, 82, over=[trim(row(13.3, 0.2), step=-2)])
    arm = cloth(4.3, UPPER, 83, over=[trim(lambda t: (t.y < 16.05) & (t.side in "NSEW"), ACCENT), trim(row(16.2), step=-2)])
    parts = merged({"Torso": around(4.04, 2.05, 13.42, 17.4, blouse, (0.42, 0.43), "UD") + around(4.46, 2.48, 11.25, 13.42, top, (0.1, 0.2), "U")},
                   pair("Thigh", tail_flap(9.0, skirt)), pair("UpperArm", sleeve(0.28, 15.5, 21.45, arm, 0.62)))
    return {"Torso": body, **on(cloth(4.0, UPPER, 83, over=[bare(below(16.2))]), *ARMS)}, parts


def tail_flap(y, paint):
    """The part of a long top that hangs over the right thigh: outside loose trousers, inside a skirt."""
    return flap((0.03, 3.9, 2.06, 0.2, 0.3), (0.14, 4.3, 2.56, 0.75, 0.8), y, 11.85, paint)


def under_shirt(seed):
    """The paints of the plain shirt under a vest, in the accent."""
    neck = neckline(1.4, 1.5, 0.0001)
    body = cloth(4.6, drape(seed), seed, ACCENT, shade=under_arm, over=[bare(neck)])
    return {"Torso": body, **on(cloth(4.4, UPPER, seed + 1, ACCENT), *ARMS),
            **on(cloth(4.4, FORE, seed + 2, ACCENT, over=[wrist()]), *FORES)}


def vest():
    """A buttoned waistcoat with points over a shirt in the accent."""
    puff = [cloth(4.7, UPPER, 92, ACCENT), cloth(4.7, LOOSE_FORE, 93, ACCENT)]
    cuff = cloth(5.2, seed=94, material=ACCENT, patchy=0.3, over=[trim(lambda t: np.abs(t.v - 0.12) < 0.1, ACCENT, 2)])
    wing = cloth(5.6, seed=95, material=ACCENT, patchy=0.3, over=[trim(lambda t: (t.v > 0.88) | (t.u < 0.08) | (t.u > 0.92), ACCENT, 4)])
    wool = cloth(4.3, drape(91), 91, shade=under_arm, relief=3.0, over=[
        trim(lambda t: (t.side == "N") & (np.abs(np.abs(t.x) - (0.62 + np.clip(t.y - 17.0, 0, None) * 0.46)) < 0.15), step=-2),
        trim(lambda t: (t.side == "N") & (np.abs(t.y - 14.7) < 0.14) & (np.abs(np.abs(t.x) - 2.7) < 0.95), step=-3)])
    silk = cloth(3.2, drape(96), 96, shade=under_arm, over=[trim(lambda t: (np.abs(t.y - 14.4) < 0.45) & (t.side == "S"), step=2)])
    # Worn over a skirt's band: wider at the hem than it is
    front = plate([(0.17, 12.75), (1.5, 11.45), (4.52, 12.6), (4.3, 18.4), (4.3, 21.7), (2.7, 21.85), (0.17, 17.0)], -2.64, -1.3, wool)
    side = block((3.3, -1.3, 4.3, 1.3), (3.3, -1.3, 4.52, 1.3), 12.6, 18.4, silk, "NS")
    back = plate([(-4.52, 12.4), (4.52, 12.4), (4.52, 12.6), (4.3, 18.4), (4.3, 21.7), (-4.3, 21.7), (-4.3, 18.4), (-4.52, 12.6)], 1.3, 2.62, silk)
    over = front + mirrored(front) + side + mirrored(side) + back
    for y in (13.3, 14.7, 16.1):
        over += button(-0.55, y, -2.64, 0.5, BRASS)
    over += box(-0.6, 13.75, 2.55, 0.6, 14.95, 2.74, cloth(4.6, material=BRASS, patchy=0.3), "N")
    parts = merged({"Torso": over + collar(wing, 0.2, -2.69)}, loose_sleeves(*puff, 0.46, cuff, 0.26))
    return under_shirt(97), parts


def jacket():
    """Worn open over a tee in the accent: a thick collar, a ribbed waist and cuffs, a brass zipper."""
    neck = neckline(1.8, 1.3)
    tee = cloth(4.0, drape(101), 101, ACCENT, shade=under_arm, over=[trim(rim(neck, 0.5), ACCENT, 2), bare(neck)])
    hide = cloth(4.3, drape(102), 102, shade=under_arm, relief=2.8, patchy=0.4, over=[
        trim(lambda t: (t.side == "N") & (np.abs(t.y - 15.2 + (np.abs(t.x) - 2.9) * 0.9) < 0.17) & (np.abs(np.abs(t.x) - 2.9) < 0.95), step=-3),
        trim(lambda t: (t.side in "NS") & (np.abs(t.y - 19.2) < 0.13), step=-2)])
    arm, fore = cloth(4.3, UPPER, 103, relief=2.5, patchy=0.4), cloth(4.3, LOOSE_FORE, 104, relief=2.5, patchy=0.4)
    rib = cloth(3.2, seed=105, patchy=0.2, weave=ribs())
    zipper = cloth(4.4, material=BRASS, patchy=0, weave=lambda t: np.where(np.floor(t.y * 4).astype(int) % 2 == 0, -2, 0))
    lapel = cloth(5.0, [crease("N", (2.2, 21.2), (2.6, 18.2), 0.8, 0.7)], 106, over=[trim(lambda t: t.v > 0.93, step=-2)])
    # The ribs fit inside a skirt's band, the leather over them hangs out over it
    front = plate([(1.35, 12.9), (4.47, 12.9), (4.47, 21.65), (2.3, 21.65), (1.6, 19.4)], -2.6, -1.3, hide)
    front += plate([(1.52, 11.8), (4.26, 11.8), (4.26, 13.1), (1.52, 13.1)], -2.3, -1.2, rib)
    front += box(1.18, 13.0, -2.7, 1.42, 18.9, -2.35, zipper) + box(1.26, 11.88, -2.35, 1.6, 13.0, -2.05, zipper, "U")
    front += box(3.3, 12.9, -1.3, 4.47, 21.6, 1.3, hide, "NS") + box(3.2, 11.8, -1.2, 4.26, 13.1, 1.2, rib, "NS")
    flap = plate([(1.5, 18.0), (3.55, 19.5), (3.3, 21.94), (2.0, 21.94)], -3.0, -2.56, lapel)
    stand = box(3.0, 20.7, -2.4, 3.62, 21.95, 2.75, lapel)
    back = plate([(-4.47, 12.9), (4.47, 12.9), (4.47, 21.65), (-4.47, 21.65)], 1.3, 2.6, hide)
    back += plate([(-4.26, 11.8), (4.26, 11.8), (4.26, 13.1), (-4.26, 13.1)], 1.2, 2.34, rib)
    back += box(-2.9, 20.7, 2.3, 2.9, 21.9, 2.95, lapel)
    parts = merged({"Torso": front + mirrored(front) + flap + mirrored(flap) + stand + mirrored(stand) + back},
                   loose_sleeves(arm, fore, 0.48, rib, 0.24))
    return {"Torso": tee, **on(cloth(3.8, UPPER, 103), *ARMS), **on(cloth(3.8, FORE, 104, over=[wrist()]), *FORES)}, parts


def overalls():
    """A bib and its straps over a pale tee with stripes in the accent."""
    stripe = lambda t: (t.side in "NSEW") & (np.floor(t.y * 4).astype(int) % 6 < 2)
    tee = cloth(4.8, drape(111), 111, LINEN, shade=under_arm, over=[trim(stripe, ACCENT, 4), bare(neckline(1.8, 1.4))])
    arm = cloth(4.8, UPPER[:2], 112, LINEN, over=[trim(stripe, ACCENT, 4)])
    seam = lambda t: (np.minimum(np.minimum(t.u, 1 - t.u) * t.w, np.minimum(t.v, 1 - t.v) * t.h_units))
    stitched = trim(lambda t: (np.abs(seam(t) - 0.38) < 0.13) & (np.floor((t.x + t.y) * 4).astype(int) % 3 > 0), step=2)
    pockets = lambda t: np.maximum(np.abs(np.abs(t.x) - 2.2) / 1.35, np.abs(t.y - 13.1) / 1.05)
    denim = cloth(4.0, drape(113, 1.3), 113, over=[
        trim(lambda t: (t.side == "S") & (np.abs(t.x) < 0.14), step=-2), trim(row(14.45), step=2),
        trim(lambda t: (t.side == "S") & (np.abs(pockets(t) - 0.96) < 0.09) & (t.y < 14.3), step=2)])
    bib = cloth(4.2, [crease("N", (2.3, 18.8), (0.6, 17.4), 0.8, 0.6)], 114, over=[stitched])
    pocket = cloth(4.8, seed=115, patchy=0.4, over=[stitched, trim(lambda t: (np.abs(t.x) < 0.13) & (t.side == "N"), step=-2)])
    strap = cloth(4.4, seed=116, patchy=0.3, over=[trim(lambda t: (np.abs(t.u - 0.5) > 0.36) & (t.side in "NS"), step=-1)])
    brass = cloth(5.0, material=BRASS, patchy=0.2, over=[trim(lambda t: t.v > 0.7, BRASS, 2)])
    front = plate([(-3.0, 14.6), (3.0, 14.6), (2.5, 19.4), (-2.5, 19.4)], -2.5, -1.95, bib)
    front += box(-1.6, 16.0, -2.78, 1.6, 18.4, -2.45, pocket, "S")
    back = plate([(-4.0, 14.6), (4.0, 14.6), (1.9, 17.6), (-1.9, 17.6)], 1.95, 2.44, denim)
    over = plate([(1.45, 19.0), (2.45, 19.0), (2.75, 22.1), (1.75, 22.1)], -2.36, -1.9, strap)
    over += box(1.75, 21.7, -1.9, 2.75, 22.1, 1.9, strap, "NS")
    over += plate([(0.55, 17.2), (1.55, 17.2), (2.75, 22.1), (1.75, 22.1)], 1.9, 2.32, strap)
    over += box(1.4, 18.35, -2.72, 2.4, 19.25, -2.45, brass)
    waist = around(4.16, 2.2, 11.8, 14.8, denim, (0.16, 0.16))
    parts = merged({"Torso": waist + front + back + over + mirrored(over)},
                   pair("UpperArm", sleeve(0.26, 16.8, 21.45, arm, 0.3)))
    return {"Torso": tee, **on(cloth(4.6, UPPER, 112, LINEN, over=[bare(below(17.4))]), *ARMS)}, parts


def poncho():
    """A woven blanket with a hole for the head: points in front and behind, a fringe, the corners over the arms."""
    def drop(t, x):
        # How far above the height of the slanted edge at x a texel is
        return t.y - (12.6 + np.abs(x) * 0.72)

    def woven(t):
        """The dark band in the wool, in shades, and the pattern in the accent."""
        if t.side not in "NSEW":
            return np.zeros(t.shape), np.zeros(t.shape, dtype=bool)
        d = np.floor(drop(t, t.x) * 4).astype(int)
        # Upright diamonds along the band, each at the height the band has in the diamond's middle
        along = np.abs(t.x if t.side in "NS" else t.z)
        middle = np.floor(along / 2) * 2 + 1
        up = drop(t, middle if t.side in "NS" else t.x) - 2.5
        whole = along < (8 if t.side in "NS" else 2)
        return np.where((d >= 5) & (d < 15), -2, 0), \
            (d >= 2) & (d < 4) | whole & (np.abs(along - middle) + np.abs(up) < 0.8) | (d >= 16) & (d < 18)
    wool = cloth(4.2, [crease("NS", (2.8, 21), (2.2, 15), 1.0, 0.9), crease("NS", (-2.6, 21), (-2.0, 15), 1.0, 0.8),
                       crease("NS", (0.4, 19), (0.2, 13), 0.9, 0.7)], 121, patchy=0.25, relief=2.2,
                 weave=lambda t: woven(t)[0], over=[trim(lambda t: woven(t)[1], ACCENT, 4)])
    low = lambda t: woven(t.shifted(0, -1.1))
    cape = cloth(4.2, UPPER[:1], 122, patchy=0.25, relief=2.2, weave=lambda t: low(t)[0], over=[trim(lambda t: low(t)[1], ACCENT, 4)])
    under = cloth(5.4, seed=123, patchy=0.3)
    teeth = []
    for i in range(12):
        x = -4.3 + i * 8.6 / 12
        for at, up in ((x, 0.0), (x + 0.08, -0.9), (x + 0.5, -0.9), (x + 0.58, 0.0)):
            teeth.append((at, 13.0 + abs(at) * 0.72 + up))
    outline = teeth + [(4.35, 21.85), (-4.35, 21.85)]
    front, back = plate(outline, -2.8, -2.2, wool), plate(outline, 2.2, 2.78, wool)
    ring = around(3.1, 3.1, 20.7, 21.95, under, (0.25, 0.12))
    shoulders = box(-4.35, 17.5, -2.2, 4.35, 21.85, 2.2, wool, "NS")
    parts = merged({"Torso": front + back + ring + shoulders},
                   pair("UpperArm", block((3.7, -2.05, 7.65, 2.05), (3.5, -2.75, 8.25, 2.75), 16.4, 21.7, cape)),
                   pair("Forearm", sleeve(0.2, 10.2, 11.6, cloth(1.8, seed=126, patchy=0.2, weave=ribs()))))
    return {"Torso": cloth(2.0, drape(124), 124), **on(cloth(2.0, UPPER, 124), *ARMS), **on(cloth(2.0, FORE, 125, over=[wrist()]), *FORES)}, parts


def scarf():
    """A thick knitted scarf in the accent over a plain shirt, one end down the chest and one down the back."""
    wool = lambda seed, folds=(): cloth(4.6, folds, seed, ACCENT, patchy=0.3, weave=ribs(4, 0))
    fringe = lambda seed: cloth(4.4, seed=seed, material=ACCENT, patchy=0.2, weave=lambda t: np.where(np.floor(t.h * 4 + 400).astype(int) % 3 == 0, -3, 0))
    upper = around(3.15, 2.95, 20.9, 21.96, wool(131, [gather(21.4, 0.6, 1.0, 0.3, 1)]))
    lower = turned(around(3.8, 3.45, 19.2, 21.2, wool(132, [gather(20.4, 0.8, 1.1, 0.4, 2.6)]), (-0.1, -0.1)), -4, "z", (0, 20.4, 0))
    end = plate([(-2.9, 15.6), (-0.9, 15.6), (-0.8, 20.2), (-2.6, 20.2)], -3.3, -2.35, wool(133, [crease("N", (-1.6, 20), (-1.9, 15), 0.7, 0.8)]))
    end += plate([(-2.8, 14.6), (-0.95, 14.6), (-0.95, 15.7), (-2.8, 15.7)], -3.15, -2.45, fringe(134))
    tail = plate([(0.7, 15.7), (2.7, 15.7), (2.6, 20.2), (0.9, 20.2)], 2.35, 3.3, wool(135, [crease("S", (1.6, 20), (1.8, 16), 0.7, 0.8)]))
    tail += plate([(0.8, 14.7), (2.6, 14.7), (2.6, 15.8), (0.8, 15.8)], 2.45, 3.15, fringe(136))
    cuff = cloth(3.6, seed=137, patchy=0.2, weave=ribs())
    hem = cloth(4.2, drape(138), 138, shade=under_arm, over=[trim(row(12.5), step=-2)])
    parts = merged({"Torso": upper + lower + end + tail + around(4.04, 2.05, 11.85, 14.6, hem, (0.12, 0.2), "U")},
                   pair("Forearm", sleeve(0.22, 10.2, 11.6, cuff)))
    return {"Torso": cloth(4.2, drape(138), 138, shade=under_arm), **on(cloth(4.1, UPPER, 139), *ARMS),
            **on(cloth(4.1, FORE, 140, over=[wrist()]), *FORES)}, parts


def gi():
    """A keikogi's jacket: the wearer's left side crossed over the right, a stitched collar band down its edge to the hem,
    wide sleeves to the forearm. It is closed without its belt, which is a style of the waist."""
    wide, slope = 1.4, 0.465

    def edge(y):
        """How far to the right the upper side reaches at a height: across the chest, then straight down."""
        return np.where(y > 13.3, -1.75 + (21.9 - y) * slope, 2.25)
    chest = lambda t: (np.abs(t.x) < 1.75 - (21.9 - t.y) * slope) if t.side == "N" else neckline(1.75, 1.0, 0.5)(t)

    # Two rows of stitches along the band
    seams = trim(lambda t: (t.side == "N") & (np.abs(np.abs(t.u - 0.5) - 0.2) < 0.09), ACCENT, step=-2)
    cotton = dict(patchy=0.4, relief=3.0)
    folds = drape(141, 0.9)
    body = cloth(4.4, folds, 141, shade=under_arm, **cotton)
    under = cloth(4.0, folds, 141, shade=under_arm, **cotton)
    band = cloth(4.6, seed=142, material=ACCENT, patchy=0.2, over=[seams])
    low_band = cloth(3.9, seed=143, material=ACCENT, patchy=0.2, over=[seams])
    stand = cloth(4.6, seed=144, material=ACCENT, patchy=0.3, over=[trim(lambda t: (np.abs(np.abs(t.v - 0.5) - 0.22) < 0.12) & (t.side in "NSEW"), ACCENT, step=-1)])
    hang = [crease("NS", (x, 13.2), (x * 1.1, 8.8), 0.9, 0.8) for x in (-2.7, 0.6)] + [crease("EW", (0.4, 13.2), (0.6, 8.8), 0.8, 0.8)]
    on_band = lambda t: (t.side == "N") & (t.x < edge(t.y)) & (t.x > edge(t.y) - wide)
    sewn_on = [trim(on_band, ACCENT), trim(lambda t: on_band(t) & (np.abs(np.abs(edge(t.y) - t.x - wide / 2) - 0.27) < 0.14), ACCENT, step=-2),
               trim(lambda t: (t.side == "N") & (np.abs(t.x - edge(t.y) - 0.1) < 0.13), step=-2)]
    skirt = cloth(4.3, hang, 145, over=[trim(row(9.8), step=-1), *sewn_on], **cotton)
    waist = cloth(4.3, hang, 145, over=[trim(row(13.4, 0.2), step=-1), *sewn_on], **cotton)
    arm = cloth(4.4, UPPER, 146, **cotton)
    fore = cloth(4.4, LOOSE_FORE, 147, over=[trim(row(12.75), step=-2)], **cotton)

    right = plate([(2.3, 21.65), (4.3, 21.65), (4.46, 13.4), (-1.6, 13.4)], -2.3, -1.3, under)
    left = plate([(-2.3, 21.65), (-4.3, 21.65), (-4.46, 13.34), (1.6, 13.34)], -2.54, -1.2, body)
    at = lambda y: float(edge(np.float64(y)))
    angle = math.degrees(math.atan(slope))
    low = slanted([(-at(21.9), 21.9), (wide - at(21.9), 21.9), (wide - at(16.4), 16.4), (-at(16.4), 16.4)], -angle, -2.46, -2.24, low_band)
    top = slanted([(at(21.9), 21.9), (at(21.9) - wide, 21.9), (at(13.28) - wide, 13.28), (at(13.28), 13.28)], angle, -2.8, -2.42, band)
    side = block((3.3, -1.3, 4.34, 1.3), (3.3, -1.3, 4.5, 1.3), 13.4, 21.6, body, "NS")
    back = plate([(-4.3, 21.65), (4.3, 21.65), (4.46, 13.4), (-4.46, 13.4)], 1.3, 2.46, body)
    neck = box(1.8, 20.9, -2.38, 2.92, 21.96, 2.5, stand)
    neck += mirrored(neck) + box(-2.8, 20.86, 1.4, 2.8, 21.83, 2.72, stand)
    hem = around(4.55, 2.58, 11.25, 13.45, waist, (0.03, 0.12), "U")
    parts = merged({"Torso": right + left + low + top + side + mirrored(side) + back + neck + hem},
                   pair("Thigh", tail_flap(9.25, skirt)),
                   pair("UpperArm", sleeve(0.48, 14.95, 21.5, arm, 0.08)), pair("Forearm", sleeve(0.38, 12.2, 15.5, fore, 0.5)))
    paint = cloth(3.8, folds, 141, shade=under_arm, over=[bare(chest)], **cotton)
    return {"Torso": paint, **on(cloth(3.8, UPPER, 146), *ARMS), **on(cloth(3.0, FORE, 147, over=[bare(below(12.7))]), *FORES)}, parts


# id, name, what draws it, the color it comes in, its accent's color and what that colors
SHIRTS = [
    ("tshirt", "T-Shirt", tshirt, "#5EA03C"),
    ("long_sleeve", "Long Sleeve", long_sleeve, "#CBC2AE", "#3E5F8E", "Sleeves"),
    ("tank_top", "Tank Top", tank_top, "#D2603A", "#EDE4D2", "Trim"),
    ("button_shirt", "Button Shirt", button_shirt, "#8FB4D8", "#C8B498", "Buttons"),
    ("hoodie", "Hoodie", hoodie, "#6F7886", "#B4BAC4", "Pocket"),
    ("sweater", "Sweater", sweater, "#2F6350", "#E6DCC4", "Pattern"),
    ("turtleneck", "Turtleneck", turtleneck, "#34353F"),
    ("scarf", "Scarf", scarf, "#56607A", "#B83E38", "Scarf"),
    ("vest", "Vest", vest, "#5E4A74", "#D3C9B4", "Shirt"),
    ("jacket", "Jacket", jacket, "#7C4E30", "#515762", "Shirt"),
    ("overalls", "Overalls", overalls, "#3F639C", "#6E747E", "Stripes"),
    ("tunic", "Tunic", tunic, "#8A3A40", "#D8BC78", "Trim"),
    ("gi", "Gi", gi, "#D9D3C5", "#C9BDA5", "Collar"),
    ("poncho", "Poncho", poncho, "#BE5A2C", "#EBD6A4", "Pattern"),
]


def files(index):
    """One shirt's files by their paths, and what would flicker."""
    name, title, make, color, *accent = SHIRTS[index]
    paints, parts = make()
    art = ASSETS / "models" / "player" / "shirt"
    data = {"name": title, "order": 10 * (index + 1), "paint": True, "model": True, "color": color,
            **dict(zip(("accent", "accentName"), accent))}
    written = {
        art / f"{name}.png": kit.png(kit.body_paint(paints)),
        art / f"{name}.bbmodel": kit.model(name, parts).replace("\n", "\r\n").encode(),
        ASSETS / "data" / "look" / "shirt" / f"{name}.json": (json.dumps(data, indent=2) + "\n").replace("\n", "\r\n").encode(),
    }
    return written, [f"{name}: {problem}" for problem in kit.flickers(parts)]


def main():
    named = [i for i, shirt in enumerate(SHIRTS) if shirt[0] in sys.argv] or range(len(SHIRTS))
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
        path.write_bytes(data)
    print(f"{len(written)} files")
    return 0


if __name__ == "__main__":
    sys.exit(main())
