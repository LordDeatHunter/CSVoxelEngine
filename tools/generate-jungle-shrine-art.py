"""Generate the jungle waystone, strangler root, shrine map icon, offering bowls and door bolt models.

The shrine block textures are hand-painted. The bowl and bolt models reference them without writing them.
Run from the repository root with an optional output path to preview the root and waystone tiles.
    python tools/generate-jungle-shrine-art.py [sheet.png]
Generate the waystone emissive masks with tools/generate-emissive-masks.py.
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
ROOT = [(48, 37, 29), (69, 54, 40), (92, 73, 53), (116, 94, 68), (140, 117, 86)]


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
        ramps = [STONE, MOSS, JADE, ROOT]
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


def disc(cx, cy, r):
    y, x = np.mgrid[0:N, 0:N]
    return (x + 0.5 - cx) ** 2 + (y + 0.5 - cy) ** 2 <= r * r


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
                t.ramp[y, x], t.shade[y, x] = 3, max(shade, 0)
            edge = int(cx + width) % N
            if t.ramp[y, edge] < 0:
                t.ramp[y, edge], t.shade[y, edge] = 3, 0
    grown = (noise(seed + 9, 4) > 0.7) & (t.ramp == 3)
    t.paint(grown, 1, np.where(rng.random((N, N)) > 0.5, 2, 1))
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
        "strangler_root": strangler_root(73),
        "waystone_jungle_stone": mossy(Tile(79), 83, 7),
        "waystone_jungle_runes": waystone_runes(89, False),
        "waystone_jungle_runes_upper": waystone_runes(89, True),
    }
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
