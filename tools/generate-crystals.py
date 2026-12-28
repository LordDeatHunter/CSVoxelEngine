"""The crystal blocks and the crystals that grow out of them (FaceCluster, ClusterShape.Spikes), with their glow masks.

Writes, for sapphire, amethyst, jade and ember, under OpenGLTest/assets/textures:
  blocks/<gem>_crystal.png                  the block's tile, 32x32, opaque, seamless, eight shades
  blocks/<gem>_crystal_spikes.png           the facets of its spikes, 32x32, opaque, in the same shades
  blocks_emissive/<both names>.png          their glow, brightest on the lit edges, nearly none in the gaps

The three gems share one tile: crystal points growing straight at the viewer, each a real six-sided solid with growth bands
round its point. Ember is one mass split along slanting cleavage planes, with lit edges and dark hollows.

The spikes tile holds four strips of 8 texels, one per facing of a facet: turned to the light, half lit, half dark, in
shadow. Row 0 is the point of a spike and the rows run down to its root, one texel per texel of the world, so a facet shows the
middle texels of its strip from the top as far down as it is long.

A new gem is a palette here and a block JSON like blocks/ores/sapphire_crystal.json. Needs Pillow and numpy; run from anywhere:
    python tools/generate-crystals.py [--check]
--check writes nothing and fails when a committed tile differs.
"""
import math
import sys
from pathlib import Path

import numpy as np
from PIL import Image

from arcana_fx_forms import levels, solid3, turn3
from arcana_fx_kit import TAU, grid, hash01, pnoise

TEXTURES = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures"
SIZE = 32
WRAPS = [(x, y) for x in (-SIZE, 0, SIZE) for y in (-SIZE, 0, SIZE)]

# Eight shades each, darkest first: shadows lean to the neighboring hue, lights go pale
GEMS = {
    "sapphire": "0a0e34 141c5c 1c3390 2454c4 3480e4 5cb0f2 9cd8fa eefbff",
    "amethyst": "1a0936 33135a 541f8c 7633be 9c4ed8 c67ce8 e8aaf2 fdebfc",
    "jade": "05201e 0a3834 115a44 1c7e54 3ea464 78c67c b4e094 f2fad4",
    "ember": "3a0a14 66121a 9c2418 ce4418 f07424 fba63c ffd670 fff6c8",
}
# How much of its color each shade gives off in the dark: a glimmer for the gems, a real glow for ember
GLIMMER = [0, 8, 14, 26, 46, 84, 136, 200]
GLOW = [26, 44, 70, 100, 132, 164, 200, 235]

# The gems' crystal points: center x, center y, half width, in texels
POINTS = [(8, 8, 10.5), (25, 6, 9.6), (16, 22, 11), (32, 22, 9.8)]
# The centers of the pieces ember splits into
PIECES = [(4, 5), (15, 2), (26, 9), (9, 15), (20, 19), (31, 22), (3, 26), (14, 29), (24, 30)]
# Per strip of the spikes tile: the rows its growth bands start at, and the shade at the point
STRIPS = [((2, 7, 16), 7), ((2, 7, 15), 6), ((2, 8, 16), 5), ((3, 9, 18), 4)]


def shifted(values, down, right):
    return np.roll(values, (down, right), (0, 1))


def quartz(length, width, tip):
    """The planes of a six-sided crystal along +y: a shaft with these half sizes and a point `tip` long."""
    planes = []
    for side in range(6):
        c, s = math.cos(TAU * side / 6 + 0.26), math.sin(TAU * side / 6 + 0.26)
        planes += [(c, 0, s, width), (c * tip, width, s * tip, float(width * (length + tip)))]
    return planes + [(0, -1, 0, length)]


def gem_tile():
    X, Y = grid(SIZE)
    height = np.full((SIZE, SIZE), -1e9)
    owner, facet = np.zeros((2, SIZE, SIZE), int)
    light, along = np.zeros((2, SIZE, SIZE))
    for i, (x, y, width) in enumerate(POINTS):
        lean, angle = hash01(4, i + 3) * TAU, 0.12 + 0.20 * hash01(5, i)
        turn = (turn3((math.cos(lean), math.sin(lean), 0), angle) @ turn3((1, 0, 0), math.pi / 2)
                @ turn3((0, 1, 0), hash01(6, i) * TAU))
        for copy, (ox, oy) in enumerate(WRAPS):
            inside, face, lit, depth, place = solid3(X, Y, x + ox, y + oy, quartz(3, width, width * 0.80), turn)
            depth = depth + 3 * hash01(9, i)
            front = inside & (depth > height)
            height = np.where(front, depth, height)
            owner = np.where(front, 1 + i * len(WRAPS) + copy, owner)
            facet = np.where(front, face, facet)
            light = np.where(front, lit + 0.10 * (hash01(31, i) - 0.5), light)
            along = np.where(front, place[..., 1], along)
    band = (along + 0.6) % 4.2
    light = light + np.where(band < 0.75, 0.22, np.where(band < 1.4, -0.10, 0))
    shade = levels(light, (0.0, 0.36, 0.62, 0.82, 1.02, 1.22))

    # The ridge between two facets catches the light on its brighter side
    for step in ((0, 1), (1, 0), (0, -1)):
        ridge = (shifted(owner, *step) == owner) & (shifted(facet, *step) != facet) & (light > shifted(light, *step) + 0.08)
        shade = np.where(ridge, np.minimum(7, shade + 1), shade)
    # A crystal in front has a lit rim up and left, and throws a shadow down and right
    gap = np.zeros((SIZE, SIZE), bool)
    for step in ((0, 1), (1, 0)):
        other = shifted(owner, *step) != owner
        shade = np.where(other & (height > shifted(height, *step) + 0.8), np.minimum(7, shade + 1), shade)
        gap |= other & (shifted(height, *step) > height + 0.8)
    for step in ((0, -1), (-1, 0)):
        behind = (shifted(owner, *step) != owner) & (shifted(height, *step) > height + 0.8)
        shade = np.where(behind, np.maximum(0, shade - 2), shade)
    return np.where(gap | (owner == 0), 0, shade)


def ember_tile():
    X, Y = grid(SIZE)
    nearest, second = np.full((2, SIZE, SIZE), 99.0)
    owner = np.zeros((SIZE, SIZE), int)
    c, s = math.cos(0.62), math.sin(0.62)
    for i, (x, y) in enumerate(PIECES):
        for ox, oy in WRAPS:
            u, v = X - x - ox, Y - y - oy
            across, along = np.abs(u * c + v * s) * 1.55, np.abs(v * c - u * s) * 0.82
            reach = np.maximum(across, along * 0.7 + across * 0.45) + 0.6 * hash01(12, i)
            closer = reach < nearest
            second = np.where(closer, nearest, np.minimum(second, reach))
            owner = np.where(closer, i, owner)
            nearest = np.where(closer, reach, nearest)
    lit = np.array([hash01(14, i) for i in range(len(PIECES))])[owner]
    plane = ((X * 0.78 + Y * 0.62 + lit * 17) % 6.5) / 6.5
    threads = pnoise((X * 0.8 - Y * 0.6) / 2.2 + 40, (X * 0.6 + Y * 0.8) / 9 + 40, 80, 80, 5)
    shade = levels(0.05 + lit * 0.75 + (plane > 0.55) * 0.16 + (threads - 0.5) * 0.3, (0.12, 0.3, 0.5, 0.68, 0.88, 1.1))
    edge = second - nearest < 0.75
    shade = np.where(edge, np.minimum(7, shade + 2), shade)
    return np.where(shifted(edge, 1, 1) & ~edge, np.maximum(0, shade - 2), shade)


def spikes_tile():
    tile = np.zeros((SIZE, SIZE), int)
    for strip, (bands, brightest) in enumerate(STRIPS):
        for x in range(8):
            for y in range(SIZE):
                bend = y + abs(x - 3.5) * 0.8
                shade = brightest - sum(bend >= row for row in bands) - (strip == 3 and y > 26)
                shade += any(row - 1 <= bend < row for row in bands[1:])  # the pale line over each growth band
                shade += x == 2 and 1 < y < 25                            # the ridge shared with the brighter facet
                shade -= x == 5 and (y + strip * 5) % 13 < 6              # threads running down the facet
                shade += x == 3 + strip % 2 and 6 <= (y + strip * 4) % 17 <= 9
                tile[y, x + 8 * strip] = min(7, max(0, shade))
    return tile


def files():
    """Every file this writes: its path and its texels."""
    gem, ember, spikes = gem_tile(), ember_tile(), spikes_tile()
    for name, ramp in GEMS.items():
        colors = np.array([tuple(bytes.fromhex(color)) for color in ramp.split()], np.uint8)
        glow = np.array(GLOW if name == "ember" else GLIMMER, np.uint8)
        for suffix, shades in (("crystal", ember if name == "ember" else gem), ("crystal_spikes", spikes)):
            yield TEXTURES / "blocks" / f"{name}_{suffix}.png", colors[shades]
            yield TEXTURES / "blocks_emissive" / f"{name}_{suffix}.png", np.repeat(glow[shades][..., None], 3, axis=2)


def main():
    check = "--check" in sys.argv
    stale = []
    for path, texels in files():
        image = Image.fromarray(texels, "RGB").convert("RGBA")
        if not check:
            image.save(path)
        elif not path.exists() or Image.open(path).convert("RGBA").tobytes() != image.tobytes():
            stale.append(path.name)
    if stale:
        raise SystemExit("differs from the committed tiles: " + ", ".join(stale))


if __name__ == "__main__":
    main()
