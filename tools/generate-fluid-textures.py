"""Generates the animated tiles of every fluid but the lava (tools/generate-lava-texture.py): the
spritesheets of water, restoring water and oil, of the mires (tar, quicksand, deep mud) and of the
liquids that live in vessels (milk, latex, creosote).

Each sheet is drawn from Worley cells on a torus, so a frame tiles on all four sides, and every
motion is a whole number of turns per loop, so the last frame runs into the first. Every pixel is
one color of a short palette. Each fluid moves its own way:

  water            a quiet skin of ripple cells with a few glints; and in its alpha the net of
                   sunlight it throws on its bed: two layers of cells that drift through each
                   other, and where their borders meet the net knots and flashes
  restoring water  blossoms: petaled rings that open from slow hearts and run out into each other
  oil              long, slow, stretched cells with a thin violet and bronze film along their rims
  tar              ropes of heavy folds, heaved to and fro
  quicksand        grains that creep into a sink and go under, over wet rings that close on it
  deep mud         wet lumps that shift, and domes of gas that swell, burst and settle
  milk             soft curls
  latex            thick lobes with a wet shine
  creosote         beads that swim together and part

Water's alpha is that net (test-fragment.glsl, Caustics), restoring water's how much of the texel
covers the water's own look (128 nothing, 255 all of it); in a vessel the shader draws either opaque,
as the other liquids and the mires are. SHEETS holds each sheet's layout, which the block's or molten material's
`spritesheet` JSON repeats.

    python tools/generate-fluid-textures.py [names]          writes the sheets (all without a name)
    python tools/generate-fluid-textures.py --preview <dir>  also a lake and a strip of frames of each
"""
import argparse
import importlib.util
import math
from pathlib import Path
from random import Random

import numpy as np
from PIL import Image

spec = importlib.util.spec_from_file_location("lava", Path(__file__).with_name("generate-lava-texture.py"))
lava = importlib.util.module_from_spec(spec)
spec.loader.exec_module(lava)
rgb, scatter, wrap = lava.rgb, lava.scatter, lava.wrap

TILE = 32
BLOCKS = lava.BLOCKS
TAU = math.tau


class Cells:
    """Seeds on a torus that circle their rest positions a whole number of times per loop."""

    def __init__(self, seed, size, count, orbit, stretch=(1.0, 1.0)):
        random = Random(seed)
        self.size, self.stretch = size, stretch
        self.rest = np.array(scatter(random, size, count, []))
        self.orbit = np.array([random.uniform(*orbit) for _ in range(count)])
        self.phase = np.array([random.random() for _ in range(count)])
        self.way = np.array([random.choice((-1, 1)) for _ in range(count)])
        self.rank = np.array([random.random() for _ in range(count)])

    def at(self, turn):
        angle = TAU * (self.way * turn + self.phase)
        return self.rest + self.orbit[:, None] * np.stack([np.cos(angle), 0.8 * np.sin(angle)], axis=1)

    def look(self, x, y, turn):
        """The nearest seed, the distance to it, the distance to the border with the next, and the way to the seed."""
        seeds = self.at(turn)
        dx = wrap(x[None] - seeds[:, 0, None, None], self.size) * self.stretch[0]
        dy = wrap(y[None] - seeds[:, 1, None, None], self.size) * self.stretch[1]
        d = np.hypot(dx, dy)
        order = np.argsort(d, axis=0)[:2]
        first, second = (np.take_along_axis(d, order[i][None], 0)[0] for i in (0, 1))
        near_x, near_y = (np.take_along_axis(v, order[0][None], 0)[0] for v in (dx, dy))
        return order[0], first, second - first, near_x, near_y

    def mounds(self, x, y, turn, soft):
        """A height over the cells: a round mound on every seed, run together over `soft` pixels where they meet."""
        seeds = self.at(turn)
        d = np.hypot(wrap(x[None] - seeds[:, 0, None, None], self.size) * self.stretch[0],
                     wrap(y[None] - seeds[:, 1, None, None], self.size) * self.stretch[1])
        return soft * np.log(np.exp(-d / soft).sum(axis=0))


class Waves:
    """A smooth field over the torus, about -1 to 1, some of whose waves travel once round per loop."""

    def __init__(self, seed, size, reach=3, count=6):
        random = Random(seed)
        self.size = size
        self.waves = []
        while len(self.waves) < count:
            kx, ky = random.randint(-reach, reach), random.randint(-reach, reach)
            if kx or ky:
                self.waves.append((kx, ky, random.uniform(0, TAU), random.choice((-1, 0, 1)), 1.0 / math.hypot(kx, ky) ** 0.7))
        self.scale = 1.6 / sum(w[4] for w in self.waves)

    def at(self, x, y, turn):
        return self.scale * sum(gain * np.sin(TAU * ((kx * x + ky * y) / self.size + travel * turn) + phase)
                                for kx, ky, phase, travel, gain in self.waves)


def grid(size):
    ys, xs = np.mgrid[0:size, 0:size]
    return xs + 0.5, ys + 0.5


def steps(value, edges):
    """Palette indices: how many of the rising edges each value has passed."""
    return np.searchsorted(np.array(edges), value, side="right").astype(np.uint8)


def lit(height):
    """How far a height field's slope faces the light, up and to the left."""
    return ((np.roll(height, -1, 1) - np.roll(height, 1, 1)) + (np.roll(height, -1, 0) - np.roll(height, 1, 0))) / 2.0


def water(size, frames):
    x, y = grid(size)
    area = (size / 32) ** 2
    broad, fine = Cells(3, size, round(1.7 * area), (3.0, 6.0)), Cells(8, size, round(3.0 * area), (2.5, 4.5))
    ripples = Cells(19, size, round(2.4 * area), (2.0, 4.0), (0.8, 1.1))
    bend, open_, calm = Waves(5, size, 4), Waves(12, size, 5, 10), Waves(23, size, 5, 10)
    for frame in range(frames):
        turn = frame / frames
        bx, by = x + 2.2 * bend.at(x, y, turn), y + 2.2 * bend.at(y, x, turn)
        # The skin: soft ripple cells, lit along the rim that faces the light where the water is not calm, and a glint
        # where a lit rim is at its strongest
        _, _, border, dx, dy = ripples.look(by, bx, turn)
        stir = calm.at(x, y, turn)
        skin = steps(-border, (-4.0,))
        rim = (border > 0.8) & (border < 1.4 + 2.2 * (stir - 0.45)) & (dx + dy < -1.0) & (stir > 0.45)
        skin[rim] = 2
        skin[rim & (border < 1.9) & (stir > 0.66)] = 3
        # The net of sunlight it throws on the bed: two layers of cells. It thins and breaks where the field is low, and
        # flashes where both layers' borders meet
        _, _, a, _, _ = broad.look(bx, by, turn)
        _, _, b, _, _ = fine.look(bx, by, turn)
        field = open_.at(x, y, turn)
        net = np.maximum(1.0 - a / (3.1 + 1.6 * field), 0.0) + 0.62 * np.maximum(1.0 - b / (2.8 + 1.3 * field), 0.0)
        yield skin, steps(net + 0.06 * field, (0.07, 0.44, 0.74, 1.10))


def restoring_water(size, frames):
    x, y = grid(size)
    hearts = Cells(21, size, round(0.8 * (size / 32) ** 2), (1.0, 2.5))
    bend = Waves(4, size, 3)
    petals = np.array([5, 6, 7, 5, 6, 8] * 20)
    for frame in range(frames):
        turn = frame / frames
        who, reach, border, dx, dy = hearts.look(x + 1.4 * bend.at(x, y, turn), y + 1.4 * bend.at(y, x, turn), turn)
        angle = np.arctan2(dy, dx)
        petal = np.abs(np.cos(petals[who] * angle / 2.0 + TAU * hearts.rank[who]))
        ring = (reach * (1.0 + 0.32 * (1.0 - petal)) / 11.0 - turn + hearts.rank[who]) % 1.0
        picture = steps(ring, (0.38, 0.66, 0.84))
        picture[(border < 1.3) & (picture < 2)] = 0
        picture[reach < 1.7] = 4
        yield picture


def oil(size, frames):
    x, y = grid(size)
    cells = Cells(17, size, round(1.5 * (size / 32) ** 2), (2.0, 4.0), (0.45, 1.0))
    bend, film = Waves(6, size, 2), Waves(9, size, 3)
    for frame in range(frames):
        turn = frame / frames
        bx, by = x + 6.0 * bend.at(y, x, turn), y + 7.0 * bend.at(x, y, turn)
        who, reach, border, _, dy = cells.look(bx, by, turn)
        picture = 2 - steps(border, (1.6, 4.6))
        # The film: a band inside each cell's upper rim that thins out and breaks, violet here and bronze or teal there
        shine = film.at(x, y, turn)
        band = (border > 2.0) & (border < 4.6) & (dy < 0.0) & (shine > -0.05)
        picture[band] = 3 + steps(cells.rank[who] + 0.25 * shine, (0.36, 0.70))[band]
        yield picture.astype(np.uint8)


def tar(size, frames):
    x, y = grid(size)
    bend, push, swell = Waves(14, size, 3, 9), Waves(15, size, 1, 4), Waves(16, size, 3)
    for frame in range(frames):
        turn = frame / frames
        # Ropes laid across the pool, heaved to and fro, each place in its own time
        heave = 0.42 * np.sin(TAU * (turn + 0.35 * push.at(x, y, 0)))
        rope = (y * 6.0 / size + 1.15 * bend.at(x, y, 0) + heave) % 1.0
        # A fold rises slowly and drops off sharply where it goes under the next
        height = np.where(rope < 0.74, np.sin(rope / 0.74 * math.pi / 2), np.cos((rope - 0.74) / 0.26 * math.pi / 2))
        height = height * (4.6 + 1.6 * swell.at(x, y, turn))
        yield steps(0.8 * lit(height) + 0.13 * height, (-0.55, 0.30, 0.95, 1.40, 1.85))


def quicksand(size, frames):
    x, y = grid(size)
    random = Random(41)
    sinks = np.array(scatter(random, size, 2, []))
    grains = np.array(scatter(random, size, round(75 * (size / 32) ** 2), [], tries=6))
    phase = np.array([random.random() for _ in grains])
    shade = np.array([random.choice((-1, 0, 0, 0, 1, 1)) for _ in grains])
    off = wrap(grains[:, None] - sinks[None], size)
    near = np.argmin(np.hypot(off[..., 0], off[..., 1]), axis=1)
    toward = -off[np.arange(len(grains)), near]
    toward /= np.maximum(np.hypot(toward[:, 0], toward[:, 1]), 1e-6)[:, None]
    # Creeping in, and round a little: the sink turns
    creep = toward + 0.7 * np.stack([-toward[:, 1], toward[:, 0]], axis=1)
    for frame in range(frames):
        turn = frame / frames
        age = (turn + phase) % 1.0
        at = grains + creep * (6.0 * (age - 0.5))[:, None]
        # A grain comes up and goes under: at both ends of its way its neighbors close over it
        weight = 14.0 * (1.0 - np.sin(age * math.pi)) ** 2
        d = (wrap(x[None] - at[:, 0, None, None], size) ** 2 + wrap(y[None] - at[:, 1, None, None], size) ** 2
             + weight[:, None, None])
        grain = np.argmin(d, axis=0)
        sx = wrap(x[None] - sinks[:, 0, None, None], size)
        sy = wrap(y[None] - sinks[:, 1, None, None], size)
        reach = np.hypot(sx, sy)
        who = np.argmin(reach, axis=0)
        r = reach.min(axis=0)
        angle = np.arctan2(np.take_along_axis(sy, who[None], 0)[0], np.take_along_axis(sx, who[None], 0)[0])
        ring = np.sin(TAU * (r / 12.0 + turn) + angle) * np.clip(1.25 - r / 26.0, 0.0, 1.0)
        picture = 2 + steps(ring, (-0.45, 0.62)).astype(int) - 1 + shade[grain]
        picture[r < 2.6] -= 1
        yield np.clip(picture + 1, 0, 5).astype(np.uint8)


def deep_mud(size, frames):
    x, y = grid(size)
    lumps, small = Cells(51, size, round(3.4 * (size / 32) ** 2), (1.0, 2.4), (0.75, 1.1)), Waves(53, size, 9, 9)
    random = Random(52)
    domes = scatter(random, size, round(1.1 * (size / 32) ** 2), [])
    domes = [(cx, cy, random.uniform(3.2, 5.8), random.random()) for cx, cy in domes]
    for frame in range(frames):
        turn = frame / frames
        # Soft wet lumps, the light lying on the slopes that face it
        bent = 1.3 * small.at(x, y, 0)
        height = lumps.mounds(x + bent, y + bent, turn, 1.7)
        picture = steps(lit(height) + 0.11 * (height + 4.0), (-0.75, 0.10, 0.86, 1.36))
        for cx, cy, radius, phase in domes:
            age = (turn + phase) % 1.0
            dx, dy = wrap(x - cx, size), wrap(y - cy, size)
            d = np.hypot(dx, dy)
            if age < 0.68:                          # it swells
                r = radius * math.sin(age / 0.68 * math.pi / 2)
                inside, side = d < r, (dx + dy) / max(r, 1.0)
                picture[(d < r + 1.0) & ~inside] = 0
                picture[inside] = np.where(side < -0.55, 3, np.where(side < 0.5, 2, 1))[inside]
                if r > 2.4:
                    picture[np.hypot(dx + 0.38 * r, dy + 0.38 * r) < 0.17 * r + 0.45] = 5
            elif age < 0.92:                        # it burst: a crater whose lip runs out and settles
                out = (age - 0.68) / 0.24
                r = radius * (1.0 + 0.5 * out)
                lip = np.abs(d - r) < 1.25 * (1.0 - out) + 0.2
                picture[d < radius * (1.0 - out)] = 0
                picture[lip] = np.where(dx + dy < 0, 4, 1)[lip]
        yield picture


def milk(size, frames):
    x, y = grid(size)
    first, second, third = Waves(61, size, 1, 4), Waves(62, size, 2, 5), Waves(63, size, 1, 4)
    for frame in range(frames):
        turn = frame / frames
        a, b = first.at(x, y, turn), third.at(y, x, turn)
        bx, by = x + 6.5 * a, y + 6.5 * b
        curl = np.sin(TAU * (bx + by) / size + 3.2 * second.at(bx, by, turn))
        yield steps(curl, (-0.86, -0.25, 0.60))


def latex(size, frames):
    x, y = grid(size)
    lobes, bend = Cells(73, size, 5, (2.0, 4.0), (0.7, 1.15)), Waves(72, size, 1, 4)
    for frame in range(frames):
        turn = frame / frames
        height = lobes.mounds(x + 2.5 * bend.at(x, y, turn), y + 2.5 * bend.at(y, x, turn), turn, 2.0)
        yield steps(lit(height) + 0.07 * (height + 5.0), (-0.80, -0.10, 1.02))


def creosote(size, frames):
    x, y = grid(size)
    beads = Cells(81, size, 9, (2.5, 5.0))
    radius = 1.5 + 2.0 * beads.rank
    for frame in range(frames):
        turn = frame / frames
        # Metaballs: two beads that come near run together
        at = beads.at(turn)
        dx, dy = wrap(x[None] - at[:, 0, None, None], size), wrap(y[None] - at[:, 1, None, None], size)
        pull = (radius[:, None, None] ** 2 / np.maximum(dx * dx + dy * dy, 0.3)).sum(axis=0)
        body = np.log(pull)
        light = lit(np.clip(body, -0.6, 1.4))
        picture = steps(body, (-0.45, 0.0)).astype(np.uint8)
        inside = body > 0.0
        picture[inside & (body < 0.75) & (light > 0.05)] = 4
        picture[inside & (body < 0.75) & (light <= 0.05)] = 3
        yield picture


# Each sheet: its painter, blocks a frame spans, frames, columns, frames per second (the JSON's `spritesheet`), and its
# palette with each color's alpha
SHEETS = {
    "water_still": (water, 4, 32, 8, 8, [("#2f69d2", 255), ("#3b78de", 255), ("#6fa6ee", 255), ("#c9e6fb", 255)]),
    "restoring_water": (restoring_water, 3, 16, 4, 6, [("#2f8a83", 136), ("#52b3a0", 148), ("#86d9bf", 172), ("#c3f3da", 212), ("#f4ffe6", 245)]),
    "oil_still": (oil, 3, 24, 6, 6, [("#0b0806", 255), ("#17100b", 255), ("#281c14", 255), ("#4a3358", 255), ("#6b4a28", 255), ("#2f5058", 255)]),
    "tar": (tar, 3, 16, 4, 4, [("#0a080c", 255), ("#141117", 255), ("#211c26", 255), ("#352d3b", 255), ("#574c62", 255), ("#8d8199", 255)]),
    "quicksand": (quicksand, 3, 16, 4, 4, [("#64401f", 255), ("#7d5130", 255), ("#946238", 255), ("#a87240", 255), ("#bf8950", 255), ("#d8a86c", 255)]),
    "deep_mud": (deep_mud, 3, 16, 4, 4, [("#19120d", 255), ("#271d15", 255), ("#35291e", 255), ("#483829", 255), ("#665241", 255), ("#9a8772", 255)]),
    "milk_still": (milk, 1, 24, 6, 6, [("#b9c3d3", 255), ("#d5dce5", 255), ("#e9edef", 255), ("#fbfbf6", 255)]),
    "latex_still": (latex, 1, 24, 6, 4, [("#b8b096", 255), ("#d3cbb4", 255), ("#e8e2d0", 255), ("#fbf8ee", 255)]),
    "creosote_still": (creosote, 1, 24, 6, 5, [("#1c1c0f", 255), ("#2a2813", 255), ("#3b3719", 255), ("#544d26", 255), ("#8a8143", 255)]),
}


# Water's alpha: the net of light on its bed, dark to flash (test-fragment.glsl, Caustics: 128 nothing, 255 the brightest)
NET = np.array([128, 156, 190, 222, 255], dtype=np.uint8)


def colored(picture, palette):
    picture, net = picture if isinstance(picture, tuple) else (picture, None)
    table = np.array([rgb(color) + (alpha,) for color, alpha in palette], dtype=np.uint8)
    texels = table[picture]
    if net is not None:
        texels[..., 3] = NET[net]
    return Image.fromarray(texels, "RGBA")


def write_previews(folder, name, cells, size):
    """The first frame laid out as a lake, and a strip of frames enlarged."""
    folder.mkdir(parents=True, exist_ok=True)
    opaque = [cell.convert("RGB") for cell in cells]
    repeats = 768 // size
    lake = Image.new("RGB", (repeats * size, repeats * size))
    for number in range(repeats * repeats):
        lake.paste(opaque[0], (number % repeats * size, number // repeats * size))
    lake.save(folder / f"{name}_lake.png")
    shown = opaque[::max(len(opaque) // 6, 1)][:6] if size > 32 else opaque[::2]
    scale = max(1, 256 // size)
    strip = Image.new("RGB", (len(shown[:6]) * (size * scale + 4), ((len(shown) + 5) // 6) * (size * scale + 4)))
    for number, frame in enumerate(shown):
        strip.paste(frame.resize((size * scale, size * scale), Image.NEAREST),
                    (number % 6 * (size * scale + 4), number // 6 * (size * scale + 4)))
    strip.save(folder / f"{name}_frames.png")


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("names", nargs="*", help="the sheets to draw (default: all)")
    parser.add_argument("--preview", type=Path, help="folder for preview images")
    args = parser.parse_args()
    for name in args.names or SHEETS:
        paint, span, frames, cols, fps, palette = SHEETS[name]
        size, rows = TILE * span, math.ceil(frames / cols)
        cells = [colored(picture, palette) for picture in paint(size, frames)]
        sheet = Image.new("RGBA", (size * cols, size * rows), (0, 0, 0, 0))
        for number, cell in enumerate(cells):
            sheet.paste(cell, (number % cols * size, number // cols * size))
        sheet.save(BLOCKS / f"{name}.png", optimize=True)
        print(f'{name}: "cols": {cols}, "rows": {rows}, "frames": {frames}, "fps": {fps}, "span": {span}')
        if args.preview:
            write_previews(args.preview, name, cells, size)


if __name__ == "__main__":
    main()
