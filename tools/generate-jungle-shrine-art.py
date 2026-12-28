"""Generates the jungle shrines' placeholder tiles and the models of the offering bowl and the door bolt (WorldGen/Shrines, Simulation/Shrines).

Writes the 32x32 tiles shrine_*.png, strangler_root.png and waystone_jungle_*.png to OpenGLTest/assets/textures/blocks and the
bowl holding 0 to 12 stones to OpenGLTest/assets/models/block/shrine_bowl_<count>.json, the bolt's notches
to shrine_door_bolt_<notch>.json, and the map icon ui/map/jungle_shrine.png. Every tile is painted as a relief: a
mask says what stands out, and light from the upper left picks the shade out of one fixed ramp, so the set reads as one stone.
Only the palettes below, no blends. The emissive masks come from tools/generate-emissive-masks.py. Run from the repo root:
  python tools/generate-jungle-shrine-art.py [sheet.png]
With a path it also writes all tiles enlarged on one sheet.
"""
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image
import os

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

BLOCKS = Path("OpenGLTest/assets/textures/blocks")
MAP_ICON = Path("OpenGLTest/assets/textures/ui/map/jungle_shrine.png")
MODELS = Path("OpenGLTest/assets/models/block")
N = 32

# Weathered limestone gone gray-green, darkest to lightest
STONE = [(54, 53, 47), (76, 74, 63), (99, 96, 80), (122, 118, 97), (144, 139, 114), (166, 160, 131), (187, 180, 149)]
MOSS = [(37, 55, 33), (52, 77, 40), (70, 99, 48), (93, 122, 58), (119, 145, 74)]
JADE = [(24, 66, 60), (36, 98, 84), (58, 134, 110), (98, 176, 138), (158, 218, 170)]
CLAY = [(92, 50, 41), (120, 66, 51), (147, 86, 64)]
ROOT = [(48, 37, 29), (69, 54, 40), (92, 73, 53), (116, 94, 68), (140, 117, 86)]
FLINT = [(38, 44, 47), (58, 67, 70), (84, 96, 97), (118, 131, 128), (160, 171, 162)]


def noise(seed, cell):
    """Smooth tiling noise in 0..1, one value to a texel."""
    rng = np.random.default_rng(seed)
    n = N // cell
    grid = rng.random((n, n))
    out = np.zeros((N, N))
    for y in range(N):
        for x in range(N):
            fy, fx = y / cell, x / cell
            y0, x0 = int(fy), int(fx)
            ty, tx = fy - y0, fx - x0
            ty, tx = ty * ty * (3 - 2 * ty), tx * tx * (3 - 2 * tx)
            a = grid[y0 % n, x0 % n] * (1 - tx) + grid[y0 % n, (x0 + 1) % n] * tx
            b = grid[(y0 + 1) % n, x0 % n] * (1 - tx) + grid[(y0 + 1) % n, (x0 + 1) % n] * tx
            out[y, x] = a * (1 - ty) + b * ty
    return out


class Tile:
    """A tile as ramp indices: `shade` into `ramp`, a ramp to a texel."""

    def __init__(self, seed):
        worn = noise(seed, 8) * 0.65 + noise(seed + 1, 4) * 0.35
        self.shade = np.full((N, N), 3)
        self.shade[worn > 0.6] = 4
        self.shade[worn < 0.36] = 2
        self.ramp = np.full((N, N), 0)
        self.seed = seed

    def slab(self, x0, y0, x1, y1):
        """One dressed block: lit along its top and left edge, dark along the others, its corners worn round."""
        s = self.shade
        s[y0, x0:x1 + 1] = np.minimum(s[y0, x0:x1 + 1] + 2, 6)
        s[y0:y1 + 1, x0] = np.minimum(s[y0:y1 + 1, x0] + 1, 6)
        s[y1, x0:x1 + 1] = 1
        s[y0:y1 + 1, x1] = np.minimum(s[y0:y1 + 1, x1], 2)
        s[y1, x0] = s[y1, x1] = s[y0, x1] = 0
        return self

    def carve(self, mask, depth=1, light=2):
        """Cuts the ground away round what `mask` holds: the ground sinks, the raised part catches the light."""
        up = np.roll(mask, 1, 0)
        left = np.roll(mask, 1, 1)
        down = np.roll(mask, -1, 0)
        s = self.shade.copy()
        s[~mask] = np.clip(self.shade[~mask] - depth, 1, 6)
        s[mask] = np.clip(self.shade[mask], 3, 4)
        s[mask & (~up | ~left)] = np.clip(3 + light, 0, 6)
        s[mask & ~down] = 2
        s[~mask & (up | left)] = 0
        s[~mask & up & ~left] = 1
        self.shade = s
        return self

    def paint(self, where, ramp, shade):
        self.ramp[where] = ramp
        self.shade[where] = shade[where] if isinstance(shade, np.ndarray) else shade
        return self

    def image(self):
        ramps = [STONE, MOSS, JADE, CLAY, ROOT, FLINT]
        out = np.zeros((N, N, 4), np.uint8)
        for y in range(N):
            for x in range(N):
                ramp = self.ramp[y, x]
                if ramp < 0:
                    continue
                colors = ramps[ramp]
                out[y, x] = (*colors[min(max(self.shade[y, x], 0), len(colors) - 1)], 255)
        return Image.fromarray(out, "RGBA")


def mirrored(*boxes):
    """A mask of boxes (x0, y0, x1, y1), each with its mirror image."""
    mask = np.zeros((N, N), bool)
    for x0, y0, x1, y1 in boxes:
        mask[y0:y1 + 1, x0:x1 + 1] = True
        mask[y0:y1 + 1, N - 1 - x1:N - x0] = True
    return mask


def boxes(*rects):
    mask = np.zeros((N, N), bool)
    for x0, y0, x1, y1 in rects:
        mask[y0:y1 + 1, x0:x1 + 1] = True
    return mask


def disc(cx, cy, r):
    y, x = np.mgrid[0:N, 0:N]
    return (x + 0.5 - cx) ** 2 + (y + 0.5 - cy) ** 2 <= r * r


def masonry(seed):
    """Two courses of dressed blocks: one long above, two below."""
    t = Tile(seed)
    t.slab(0, 0, 19, 15).slab(20, 0, 31, 15)
    t.slab(0, 16, 9, 31).slab(10, 16, 31, 31)
    return t


def mossy(t, seed, amount):
    """Moss lying on the upper edges and hanging down in tongues."""
    long = noise(seed, 4)
    y, x = np.mgrid[0:N, 0:N]
    reach = (long[0] * 0.6 + long[8] * 0.4)[None, :] * amount
    top = y < reach
    second = (y >= 16) & (y - 16 < reach[:, ::-1] * 0.6 - 2) & (amount > 10)
    patch = noise(seed + 3, 8) > 0.72
    where = top | second | patch
    grain = noise(seed + 5, 4)
    shade = np.where(grain > 0.62, 3, np.where(grain > 0.4, 2, 1))
    edge = where & ~np.roll(where, -1, 0)
    t.paint(where, 1, shade)
    t.paint(edge, 1, 0)
    crown = where & ~np.roll(where, 1, 0) & (y > 0)
    t.paint(crown, 1, 4)
    return t


def cracked(t, seed):
    rng = np.random.default_rng(seed)
    for x, y, dx in ((6, 0, 0.5), (24, 6, -0.6), (14, 17, 0.7)):
        fx = float(x)
        for step in range(15):
            yy = y + step
            if yy >= N:
                break
            fx += dx * rng.random() + rng.choice([-0.6, 0.0, 0.6])
            xx = int(fx) % N
            t.shade[yy, xx] = 0
            if (xx + 1) < N and t.shade[yy, xx + 1] > 1:
                t.shade[yy, xx + 1] = 5
    for cx, cy in ((26, 27), (3, 12)):
        hole = disc(cx, cy, 3.2)
        t.shade[hole] = 1
        t.shade[hole & ~np.roll(hole, 1, 0)] = 0
        t.shade[hole & ~np.roll(hole, -1, 0)] = 4
    return t


FRAME = ((0, 0, 15, 1), (0, 30, 15, 31), (0, 0, 1, 31))


def face(seed, mouth_open=False):
    """A broad stone mask: a banded headdress, ear plugs, heavy brows over square eyes, a wide nose, bared teeth."""
    features = [*FRAME,
                (4, 3, 15, 5), (6, 7, 7, 8), (10, 7, 11, 8), (14, 7, 15, 8),   # headdress and its beads
                (3, 12, 4, 19),                                                # ear plugs
                (7, 10, 13, 11), (7, 12, 7, 16), (8, 16, 12, 16), (12, 12, 12, 15),  # brow and eye rims
                (14, 12, 15, 18), (12, 18, 15, 20)]                            # nose
    if mouth_open:
        features += [(8, 22, 15, 22), (8, 22, 8, 28), (8, 28, 15, 28)]
    else:
        features += [(6, 22, 15, 22), (6, 22, 6, 28), (6, 28, 15, 28), (9, 23, 10, 25), (13, 23, 14, 25)]
    t = Tile(seed).carve(mirrored(*features))
    t.paint(mirrored((9, 13, 11, 15)), 0, 1)
    t.paint(mirrored((10, 13, 11, 14)), 2, 2)
    t.paint(mirrored((10, 13, 10, 13)), 2, 3)
    t.paint(mirrored((2, 22, 4, 23), (2, 25, 4, 26)), 3, 1)
    t.paint(mirrored((2, 22, 4, 22), (2, 25, 4, 25)), 3, 2)
    if mouth_open:
        t.paint(mirrored((9, 23, 15, 27)), 0, 0)
        t.paint(mirrored((9, 23, 9, 24), (12, 23, 12, 24)), 0, 5)
    return t


def serpent(seed, mirrored_head=False):
    """The feathered serpent's head from the side: a ruff of feathers, a curled snout, an open jaw with its fangs. It looks to
    the right, or to the left when mirrored, lit from the upper left either way; a block's side shows it the other way round."""
    def boxes(*rects):
        mask = globals()["boxes"](*rects)
        return mask[:, ::-1] if mirrored_head else mask

    head = boxes((8, 9, 14, 24), (8, 9, 27, 14), (24, 6, 28, 11), (8, 20, 26, 24))
    fangs = boxes((22, 15, 23, 17), (18, 15, 18, 16), (21, 18, 21, 19))
    feathers = boxes((3, 5, 6, 7), (2, 10, 6, 12), (2, 15, 6, 17), (2, 20, 6, 22), (3, 25, 6, 27), (9, 4, 11, 7),
                     (14, 4, 16, 7), (19, 4, 21, 7), (9, 26, 11, 28), (14, 26, 16, 28), (19, 26, 21, 28))
    frame = boxes((0, 0, 31, 1), (0, 30, 31, 31))
    t = Tile(seed).carve(head | fangs | feathers | frame)
    t.paint(boxes((15, 15, 27, 19)) & ~fangs, 0, 0)
    t.paint(fangs, 0, 6)
    t.paint(boxes((14, 18, 20, 18)), 3, 2)
    t.paint(boxes((12, 10, 16, 12)), 0, 1)
    t.paint(boxes((13, 10, 15, 11)), 2, 2)
    t.paint(boxes((13, 10, 13, 10)), 2, 4)
    t.paint(boxes((26, 8, 26, 8)), 0, 0)
    t.paint(feathers, 3, 1)
    t.paint(feathers & (~np.roll(feathers, 1, 0) | ~np.roll(feathers, 1, 1)), 3, 2)
    return t


def fret(seed):
    """The stepped spiral, with a row of dots over it."""
    mask = boxes((0, 0, 31, 1), (0, 30, 31, 31),
                 (3, 10, 21, 12), (19, 10, 21, 24), (8, 22, 21, 24), (8, 16, 10, 24), (8, 16, 15, 18),
                 (24, 25, 31, 27), (26, 21, 31, 23), (28, 17, 31, 19), (0, 25, 4, 27), (0, 21, 2, 23),
                 (4, 4, 6, 6), (12, 4, 14, 6), (20, 4, 22, 6), (27, 4, 29, 6))
    t = Tile(seed).carve(mask)
    t.paint(boxes((23, 11, 24, 14)), 3, 1)
    return t


def pillar(seed):
    t = Tile(seed)
    # Flutes: a rounded rib every eight texels
    for x in range(N):
        t.shade[:, x] = np.clip(t.shade[:, x] + (2, 1, 1, 0, 0, -1, -2, -3)[x % 8], 0, 6)
    for y in (0, 16):
        t.shade[y, :] = np.minimum(t.shade[y, :] + 1, 6)
    for y in (15, 31):
        t.shade[y, :] = np.maximum(t.shade[y, :] - 2, 0)
    return t


def pillar_top(seed):
    t = Tile(seed).slab(0, 0, 31, 31)
    ring = disc(16, 16, 13) & ~disc(16, 16, 10)
    return t.carve(ring | boxes((0, 0, 31, 0), (0, 0, 0, 31)) | disc(16, 16, 4))


def tile_base(seed):
    return Tile(seed).slab(0, 0, 31, 31)


def pressure(seed):
    """A toad squatting in a ring, a hair higher than the floor."""
    ring = disc(16, 16, 14) & ~disc(16, 16, 12)
    toad = mirrored((13, 8, 15, 21), (10, 11, 15, 19), (10, 7, 12, 9), (7, 12, 9, 14), (7, 18, 9, 23), (10, 21, 12, 23))
    t = tile_base(seed).carve(ring | toad)
    t.paint(mirrored((11, 8, 11, 8)), 2, 3)
    return t


def spike_holes(seed, armed):
    t = tile_base(seed)
    for cx in (7, 16, 25):
        for cy in (7, 16, 25):
            hole = boxes((cx - 2, cy - 2, cx + 1, cy + 1))
            t.shade[hole] = 0
            t.shade[cy + 2, cx - 2:cx + 2] = 5
            t.shade[cy - 2:cy + 2, cx + 2] = 5
            if armed:
                t.paint(boxes((cx - 1, cy - 1, cx, cy)), 5, 2)
                t.ramp[cy - 1, cx - 1], t.shade[cy - 1, cx - 1] = 5, 4
    return t


def spikes(seed):
    """Knapped flint points on a clear ground."""
    t = Tile(seed)
    t.ramp[:] = -1
    for cx, top, half in ((5, 8, 3), (14, 2, 4), (23, 6, 3), (29, 13, 2)):
        for y in range(top, N):
            reach = min(half, int((y - top) * half / 12.0) + (y > top))
            for x in range(cx - reach, cx + reach + 1):
                if not 0 <= x < N:
                    continue
                side = x - cx
                shade = 3 if side < 0 else 2 if side == 0 else 1
                if (y * 3 + x) % 11 == 0:
                    shade += 1
                if side == -reach and y > top + 2:
                    shade = 4 if y % 5 else 3
                if side == reach:
                    shade = 0
                t.ramp[y, x], t.shade[y, x] = 5, shade
    return t


def door(seed):
    """The great door's slab: heavy, framed, a sun disc of jade in the middle of each block."""
    ring = disc(16, 16, 11) & ~disc(16, 16, 8)
    rays = mirrored((14, 1, 15, 3), (1, 14, 3, 15), (1, 16, 3, 17), (14, 28, 15, 30), (5, 5, 7, 7), (5, 24, 7, 26))
    t = Tile(seed).carve(ring | rays | boxes((0, 0, 31, 0), (0, 0, 0, 31)), depth=2)
    t.paint(disc(16, 16, 6), 2, 1)
    t.paint(disc(15, 15, 4.5), 2, 2)
    t.paint(disc(14, 13.5, 2), 2, 3)
    return t


def bolt_back(seed):
    """The stone behind the door's bolt: the slot it is heaved up in, a notch cut for every heave."""
    slot = boxes((12, 3, 19, 28))
    notches = boxes(*((x, y, x + 3, y + 1) for y in range(5, 28, 4) for x in (8, 20)))
    t = Tile(seed).carve(~(slot | notches) & boxes((2, 1, 29, 30)), depth=2)
    t.paint(slot, 0, 0)
    t.paint(notches, 2, 1)
    return t


def bolt_bar(seed):
    """The bolt itself: a worn stone bar with a band of jade at each end, bright where hands take hold of it."""
    t = Tile(seed).slab(0, 0, 31, 31)
    for x in (2, 27):
        t.paint(boxes((x, 0, x + 2, 31)), 2, 2)
        t.paint(boxes((x, 0, x, 31)), 2, 3)
    t.paint(boxes((9, 3, 22, 5), (9, 13, 22, 14)), 0, 6)
    return t


def bolt_model(notch):
    """The door's bolt heaved `notch` notches up: a block recessed on every side, with the bar standing out of the recess."""
    sides = ("north", "south", "west", "east")

    def box(lo, hi, faces):
        return {"from": lo, "to": hi, "faces": faces}

    low = 2 + notch * 2
    ends = {"up": {"texture": "#door", "cullface": "up"}, "down": {"texture": "#door", "cullface": "down"}}
    bar = {"texture": "#bar", "uv": [0, 0, 16, 8]}
    top = {"texture": "#bar", "uv": [0, 0, 16, 2]}
    end = {"texture": "#bar", "uv": [6, 0, 8, 8]}

    def across(z0, z1, front):
        return box([1, low, z0], [15, low + 3, z1], {front: bar, "up": top, "down": top, "west": end, "east": end})

    def along(x0, x1, front):
        return box([x0, low, 1], [x1, low + 3, 15], {front: bar, "up": top, "down": top, "north": end, "south": end})

    return {
        "textures": {"particle": "shrine_door", "door": "shrine_door", "back": "shrine_door_bolt_back", "bar": "shrine_door_bolt_bar"},
        "elements": [
            box([0, 0, 0], [16, 1, 16], {**ends, **{side: {"texture": "#door", "uv": [0, 15, 16, 16], "cullface": side} for side in sides},
                                         "up": {"texture": "#door"}}),
            box([0, 15, 0], [16, 16, 16], {**ends, **{side: {"texture": "#door", "uv": [0, 0, 16, 1], "cullface": side} for side in sides},
                                           "down": {"texture": "#door"}}),
            box([2.5, 1, 2.5], [13.5, 15, 13.5], {side: {"texture": "#back", "uv": [0, 1, 16, 15]} for side in sides}),
            across(0.25, 2.5, "north"), across(13.5, 15.75, "south"), along(0.25, 2.5, "west"), along(13.5, 15.75, "east"),
        ],
    }


def tablet(seed, number):
    """A number as the builders wrote it: a dot is one, a bar is five."""
    bars, dots = divmod(number, 5)
    rows = []
    height = bars * 7 + (6 if dots else 0)
    y = 16 - height // 2
    marks = []
    if dots:
        start = 16 - (dots * 6 - 1) / 2
        for i in range(dots):
            marks.append(disc(start + i * 6 + 2.5, y + 2.5, 2.2))
        y += 7
    for _ in range(bars):
        rows.append((5, y, 26, y + 4))
        y += 7
    mask = boxes(*rows) if rows else np.zeros((N, N), bool)
    for mark in marks:
        mask |= mark
    frame = mirrored((0, 0, 15, 1), (0, 30, 15, 31), (0, 0, 1, 31))
    t = Tile(seed).carve(mask | frame, depth=2)
    inner = mask & np.roll(mask, 1, 0) & np.roll(mask, 1, 1) & np.roll(mask, -1, 0)
    t.paint(mask, 2, 2)
    t.paint(inner, 2, 3)
    t.paint(mask & ~np.roll(mask, -1, 0), 2, 1)
    return t


def legend(seed):
    """Five dots over one bar: the hint that they are the same."""
    marks = np.zeros((N, N), bool)
    for i in range(5):
        marks |= disc(6 + i * 5, 9, 1.9)
    marks |= boxes((5, 21, 26, 25))
    link = boxes((15, 13, 16, 18), (13, 16, 18, 16))
    t = Tile(seed).carve(marks | link | mirrored(*FRAME), depth=2)
    t.paint(marks, 2, 2)
    t.paint(marks & np.roll(marks, 1, 0) & np.roll(marks, 1, 1), 2, 3)
    return t


def strangler_root(seed):
    """Thick gnarled roots running down a wall on a clear ground."""
    rng = np.random.default_rng(seed)
    t = Tile(seed)
    t.ramp[:] = -1
    for start, width, sway, phase in ((8, 3, 2.2, 0.0), (20, 4, 1.8, 2.0), (28, 2, 2.0, 4.0), (14, 2, 4.2, 1.0)):
        for y in range(N):
            cx = start + sway * np.sin((y / N) * 2 * np.pi + phase)
            for k in range(width):
                x = int(cx + k) % N
                shade = 4 if k == 0 else 1 if k == width - 1 else 3 if k == 1 else 2
                if (y + k * 5 + start) % 9 == 0:
                    shade -= 1
                t.ramp[y, x], t.shade[y, x] = 4, max(shade, 0)
            edge = int(cx + width) % N
            if t.ramp[y, edge] < 0:
                t.ramp[y, edge], t.shade[y, edge] = 4, 0
    grown = (noise(seed + 9, 4) > 0.7) & (t.ramp == 4)
    t.paint(grown, 1, np.where(rng.random((N, N)) > 0.5, 2, 1))
    return t


def pebble(seed):
    """The river stones that lie in the bowls."""
    t = Tile(seed)
    worn = noise(seed, 4)
    t.paint(np.ones((N, N), bool), 2, np.where(worn > 0.6, 3, np.where(worn > 0.35, 2, 1)))
    return t


def waystone_runes(seed, upper):
    """The jungle waystone's lit side: a jade sun over a serpent's jaw (upper) and a stair of glyphs (lower)."""
    t = Tile(seed)
    if upper:
        mask = (disc(16, 13, 9) & ~disc(16, 13, 6)) | disc(16, 13, 3) | mirrored((14, 0, 15, 2), (4, 12, 5, 14), (8, 25, 15, 27),
                                                                              (8, 28, 9, 30), (13, 28, 13, 29))
    else:
        mask = mirrored((14, 2, 15, 29), (10, 5, 15, 7), (8, 12, 15, 14), (10, 12, 11, 17), (6, 20, 15, 22), (6, 23, 7, 27))
    t.carve(mask, depth=2)
    t.paint(mask, 2, 3)
    t.paint(mask & ~np.roll(mask, 1, 0), 2, 4)
    return t


def bowl_model(count):
    """The offering bowl with `count` stones in it, up to three rows of five so they are counted at a glance."""
    def box(lo, hi, texture, faces=("north", "south", "west", "east", "up"), around=None):
        element = {"from": lo, "to": hi}
        if around:
            element["rotation"] = {"origin": [round((lo[i] + hi[i]) / 2, 2) for i in range(3)], "axis": "y", "angle": around}
        element["faces"] = {name: {"texture": texture} for name in faces}
        return element

    elements = [
        box([3, 0, 3], [13, 2, 13], "#stone"),
        box([5, 2, 5], [11, 8, 11], "#stone", ("north", "south", "west", "east")),
        box([1, 8, 2], [15, 10, 14], "#stone", ("north", "south", "west", "east", "up", "down")),
        box([0, 10, 1], [16, 13, 2.5], "#stone", ("north", "south", "west", "east", "up", "down")),
        box([0, 10, 13.5], [16, 13, 15], "#stone", ("north", "south", "west", "east", "up", "down")),
        box([0, 10, 2.5], [1.5, 13, 13.5], "#stone", ("west", "east", "up", "down")),
        box([14.5, 10, 2.5], [16, 13, 13.5], "#stone", ("west", "east", "up", "down")),
    ]
    for i in range(count):
        row, column = divmod(i, 5)
        x, z = 2.1 + column * 2.5, 3.2 + row * 3.5
        elements.append(box([round(x, 2), 10, round(z, 2)], [round(x + 1.9, 2), 12, round(z + 2.6, 2)], "#pebble"))
    return {"textures": {"particle": "#stone", "stone": "shrine_stone", "pebble": "shrine_pebble"}, "elements": elements}


BOWL_STONES = 12
BOLT_NOTCHES = 6
TABLET_NUMBERS = range(1, 10)


def map_icon():
    """The shrine from the front, 32x32: three steps lit from the left, a stair up the middle, a chamber with a dark door
    under a crest, moss on the treads."""
    image = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    px = image.load()
    rows = []  # (top row, bottom row, half width)
    for tier, half in enumerate((7, 10, 13)):
        rows.append((14 + tier * 5, 18 + tier * 5, half))
    rows.insert(0, (6, 13, 5))
    for top, bottom, half in rows:
        for y in range(top, bottom + 1):
            for x in range(16 - half, 16 + half):
                shade = 5 if x < 13 else 4 if x < 19 else 2
                if y == bottom:
                    shade -= 1
                px[x, y] = STONE[shade] + (255,)
        for x in range(16 - half, 16 + half):
            px[x, top] = (MOSS[3 if x < 17 else 2] if (x * 7 + top * 3) % 5 < 3 else STONE[6 if x < 17 else 4]) + (255,)
    for x in range(13, 19):
        px[x, 4] = STONE[3] + (255,)
        px[x, 5] = STONE[5 if x < 16 else 3] + (255,)
    for y in range(14, 29):
        for x in range(13, 19):
            px[x, y] = STONE[5 if y % 2 == 0 else 3] + (255,)
        px[12, y] = px[19, y] = STONE[1] + (255,)
    for y in range(8, 14):
        for x in range(14, 18):
            px[x, y] = STONE[0] + (255,)
    for x, length in ((11, 4), (20, 6), (7, 3), (24, 3)):
        top = next(y for y in range(N) if px[x, y][3])
        for y in range(top, top + length):
            px[x, y] = MOSS[1 if x > 16 else 2] + (255,)
    solid = [[px[x, y][3] > 0 for x in range(N)] for y in range(N)]
    for y in range(N):
        for x in range(N):
            if not solid[y][x] and any(0 <= x + dx < N and 0 <= y + dy < N and solid[y + dy][x + dx]
                                       for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                px[x, y] = (38, 40, 31, 255)
    return image


def main():
    tiles = {
        "shrine_stone": masonry(11),
        "shrine_stone_mossy": mossy(masonry(11), 23, 17),
        "shrine_stone_cracked": cracked(masonry(11), 5),
        "shrine_stone_face": face(31),
        "shrine_stone_serpent": serpent(37),
        "shrine_stone_serpent_mirrored": serpent(37, mirrored_head=True),
        "shrine_stone_fret": fret(41),
        "shrine_pillar": pillar(43),
        "shrine_pillar_top": pillar_top(47),
        "shrine_tile": tile_base(53),
        "shrine_pressure_tile": pressure(53),
        "shrine_spike_trap": spike_holes(53, False),
        "shrine_spike_trap_armed": spike_holes(53, True),
        "shrine_spikes": spikes(59),
        "shrine_dart_mask": face(31, mouth_open=True),
        "shrine_door": door(61),
        "shrine_door_bolt_back": bolt_back(101),
        "shrine_door_bolt_bar": bolt_bar(103),
        "shrine_legend": legend(67),
        "shrine_pebble": pebble(71),
        "strangler_root": strangler_root(73),
        "waystone_jungle_stone": mossy(Tile(79), 83, 7),
        "waystone_jungle_runes": waystone_runes(89, False),
        "waystone_jungle_runes_upper": waystone_runes(89, True),
    }
    for number in TABLET_NUMBERS:
        tiles[f"shrine_tablet_{number}"] = tablet(97, number)
    for name, tile in tiles.items():
        tile.image().save(BLOCKS / f"{name}.png")
    for count in range(BOWL_STONES + 1):
        text = json.dumps(bowl_model(count), indent=1)
        (MODELS / f"shrine_bowl_{count}.json").write_bytes(text.replace("\n", "\r\n").encode() + b"\r\n")
    for notch in range(BOLT_NOTCHES):
        text = json.dumps(bolt_model(notch), indent=1)
        (MODELS / f"shrine_door_bolt_{notch}.json").write_bytes(text.replace("\n", "\r\n").encode() + b"\r\n")
    map_icon().save(MAP_ICON)
    print(f"wrote {len(tiles)} tiles and {BOWL_STONES + 1} bowls")

    if len(sys.argv) > 1:
        scale, columns = 6, 8
        rows = -(-len(tiles) // columns)
        sheet = Image.new("RGBA", (columns * (N * scale + 8), rows * (N * scale + 8)), (40, 44, 48, 255))
        for i, tile in enumerate(tiles.values()):
            big = tile.image().resize((N * scale, N * scale), Image.NEAREST)
            sheet.paste(big, (i % columns * (N * scale + 8) + 4, i // columns * (N * scale + 8) + 4), big)
        sheet.save(sys.argv[1])


if __name__ == "__main__":
    main()
