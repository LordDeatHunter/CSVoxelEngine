"""Shared palettes and drawing helpers of the sky people's building blocks.

Used by generate-sky-stone-tiles.py, generate-windcedar-art.py and generate-sky-home-art.py, so the whole set is cut
from the same few ramps: blue-gray skystone, dark red-brown timber, slate-blue roof, warm white plaster. A tile is
drawn as an array of ramp steps (0 = the ramp's darkest), never as blended colors, so its palette stays the ramp's.
Light comes from the upper left.
"""
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
BLOCKS = ROOT / "OpenGLTest" / "assets" / "textures" / "blocks"
EMISSIVE = ROOT / "OpenGLTest" / "assets" / "textures" / "blocks_emissive"
ITEMS = ROOT / "OpenGLTest" / "assets" / "textures" / "items"
SIZE = 32

# Darkest first. Shadows lean cool, lights lean warm or pale.
STONE = ["38434f", "4a5764", "5c6b79", "70808d", "8796a1", "a1adb4"]
TIMBER = ["28171a", "3e2020", "532925", "69342c", "7e4538", "945d49"]
PLANK = ["3c2220", "552c26", "6c392f", "814a3c", "965f4c", "aa7660"]
BARK = ["665c55", "877d72", "a59b8c", "beb5a4", "d3cbba", "e5decf"]
LEAVES = ["3a4a45", "4d6056", "637768", "7b8f7b", "98a992"]
SLATE = ["1e2739", "2b384f", "3a4b67", "4c6080", "627898", "7f94af"]
PLASTER = ["ab9e87", "c4b8a1", "d5cbb6", "e0d7c4", "e9e1d1"]
PAPER = ["c4b189", "dccda6", "ebdfc0", "f5ecd5"]
STRAW = ["75632f", "94803f", "b09b52", "c7b368", "dbca86"]
BRONZE = ["3a261c", "583b25", "7a5630", "9c733d", "bd9350", "dcb772"]


def rgb(code):
    return tuple(int(code[i:i + 2], 16) for i in (0, 2, 4))


class Tile:
    """A canvas of (ramp, step) texels; step -1 is transparent."""

    def __init__(self, ramp, step=2, width=SIZE, height=SIZE):
        self.w, self.h = width, height
        self.ramps = [ramp]
        self.ramp = np.zeros((height, width), int)
        self.step = np.full((height, width), step, int)

    def ramp_id(self, ramp):
        if ramp not in self.ramps:
            self.ramps.append(ramp)
        return self.ramps.index(ramp)

    def put(self, mask, steps, ramp):
        """Writes steps (an array or one number) of ramp where mask holds."""
        self.ramp[mask] = self.ramp_id(ramp)
        steps = np.broadcast_to(np.asarray(steps), self.step.shape)
        self.step[mask] = np.clip(steps[mask], 0, len(ramp) - 1)

    def nudge(self, mask, by):
        """Moves the masked texels along their own ramp."""
        for index, ramp in enumerate(self.ramps):
            own = mask & (self.ramp == index) & (self.step >= 0)
            self.step[own] = np.clip(self.step[own] + by, 0, len(ramp) - 1)

    def clear(self, mask):
        self.step[mask] = -1

    def image(self):
        out = Image.new("RGBA", (self.w, self.h), (0, 0, 0, 0))
        pixels = out.load()
        for y in range(self.h):
            for x in range(self.w):
                if self.step[y, x] >= 0:
                    pixels[x, y] = rgb(self.ramps[self.ramp[y, x]][self.step[y, x]]) + (255,)
        return out


def grid(width=SIZE, height=SIZE):
    """The x and y of every texel."""
    ys, xs = np.mgrid[0:height, 0:width]
    return xs, ys


def noise(seed, cell_x, cell_y=None, width=SIZE, height=SIZE):
    """Smooth value noise in 0..1 that wraps at the tile's edges; cells must divide the size."""
    cell_y = cell_y or cell_x
    rng = np.random.default_rng(seed)
    nx, ny = width // cell_x, height // cell_y
    lattice = rng.random((ny, nx))
    xs, ys = grid(width, height)
    fx, fy = xs / cell_x, ys / cell_y
    x0, y0 = fx.astype(int), fy.astype(int)
    tx, ty = fx - x0, fy - y0
    tx, ty = tx * tx * (3 - 2 * tx), ty * ty * (3 - 2 * ty)
    a, b = lattice[y0 % ny, x0 % nx], lattice[y0 % ny, (x0 + 1) % nx]
    c, d = lattice[(y0 + 1) % ny, x0 % nx], lattice[(y0 + 1) % ny, (x0 + 1) % nx]
    return (a * (1 - tx) + b * tx) * (1 - ty) + (c * (1 - tx) + d * tx) * ty


def rank(values):
    """Values replaced by their rank in 0..1, so a threshold is a share of the tile."""
    order = values.ravel().argsort().argsort().reshape(values.shape)
    return order / (values.size - 1)


def patches(seed, shares, cell=4, grit=0.35, width=SIZE, height=SIZE):
    """Matte blotches: steps 0..n-1 covering the given shares of the tile, from two sizes of wrapping noise and a
    little single-texel grit so the edges of a patch crumble."""
    rng = np.random.default_rng(seed + 1000)
    field = (noise(seed, cell, cell, width, height) + 0.55 * noise(seed + 1, max(2, cell // 2), None, width, height)
             + grit * rng.random((height, width)))
    field = rank(field)
    steps = np.zeros((height, width), int)
    edge = 0.0
    for share in shares[:-1]:
        edge += share
        steps += field > edge
    return steps


def relief(height_field, gain, wrap=True):
    """How far each texel's slope faces the light (upper left), as an amount to add to a step."""
    if wrap:
        dx = np.roll(height_field, -1, 1) - np.roll(height_field, 1, 1)
        dy = np.roll(height_field, -1, 0) - np.roll(height_field, 1, 0)
    else:
        padded = np.pad(height_field, 1, mode="edge")
        dx = padded[1:-1, 2:] - padded[1:-1, :-2]
        dy = padded[2:, 1:-1] - padded[:-2, 1:-1]
    return (0.6 * dx + 0.8 * dy) * gain


def save(tile, folder, name):
    image = tile if isinstance(tile, Image.Image) else tile.image()
    folder.mkdir(parents=True, exist_ok=True)
    image.save(folder / f"{name}.png")
    colors = {p for _, p in image.getcolors(4096) if p[3]}
    print(f"wrote {name}: {len(colors)} colors")
