"""Deterministic generator of the centipede hide, leather and armor sprites (placeholder art, in USER_TODO.md).

Writes, under OpenGLTest/assets/textures/items: centipede_hide, salted_centipede_hide, centipede_leather and the five
centipede_<piece> armor icons. All of them are plated, never plain leather: the silhouette and the light of an
existing icon (the hide, the leather roll, the leather armor) are kept, and the surface is rebuilt as overlapping
segments, each a band that droops at the sides, shaded dark red-brown from the centipede skin's own swatches
(models/entity/centipede.bbmodel) with an amber lower edge and a shadow line under it.

Run from the repo root:
    python -I tools/generate-centipede-gear-sprites.py           (writes the sprites)
    python -I tools/generate-centipede-gear-sprites.py --check   (exit 1 if any file differs)
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

# Swatches of the centipede skin. Plates darkest first, then the amber edge's two steps.
INK = art.rgba("171826")
PLATE = art.ramp("300c1a 45212f 6d1323 822838 944130")
AMBER = art.ramp("c96632 e8a746")
SALT = art.ramp("9e8d83 e2dbcd f6f0dd")

# (source icon, segment height, droop in texels at the icon's side edges, vertical phase)
PIECES = {
    "centipede_cap": ("leather_cap", 5, 3, 1),
    "centipede_tunic": ("leather_tunic", 5, 2, 0),
    "centipede_pants": ("leather_pants", 5, 2, 2),
    "centipede_boots": ("leather_boots", 5, 0, 1),
    "centipede_gloves": ("leather_gloves", 5, 0, 3),
    "centipede_hide": ("hide", 6, 4, 0),
    "centipede_leather": ("leather", 4, 0, 0),
}

# Salt crystals on the salted hide: plus-shaped grains (center texels), as on the salted hide.
SALT_GRAINS = ((10, 9), (20, 8), (15, 13), (8, 17), (22, 16), (13, 21), (19, 22), (16, 5))


def plated(source_name, height, droop, phase, slant=0):
    source = art.load(art.ITEMS, source_name)
    src = source.load()
    shades = sorted({src[x, y] for y in range(32) for x in range(32) if src[x, y][3] > 0}, key=art.luma)
    light = {shade: i / max(1, len(shades) - 1) for i, shade in enumerate(shades)}
    out = source.copy()
    px = out.load()
    for y in range(32):
        for x in range(32):
            if src[x, y][3] == 0:
                continue
            edge = any(not (0 <= x + dx < 32 and 0 <= y + dy < 32) or src[x + dx, y + dy][3] == 0
                       for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)))
            t = light[src[x, y]]
            if edge or t < 0.12:
                px[x, y] = INK
                continue
            side = (x - 15.5) / 15.5
            row = (y + phase - round(droop * side * side) + round(slant * x)) % height
            if row == height - 1:
                px[x, y] = AMBER[1] if t > 0.5 else AMBER[0]
            elif row == 0:
                px[x, y] = PLATE[0]
            elif row == 1:
                px[x, y] = PLATE[1] if t < 0.6 else PLATE[2]
            else:
                px[x, y] = PLATE[4] if t > 0.75 else PLATE[3] if t > 0.4 else PLATE[1]
    return out


def salted(hide):
    out = hide.copy()
    px = out.load()
    for x, y in SALT_GRAINS:
        for dx, dy, shade in ((0, 0, 2), (1, 0, 1), (-1, 0, 1), (0, 1, 0), (0, -1, 1)):
            if px[x + dx, y + dy][3] > 0 and px[x + dx, y + dy] != INK:
                px[x + dx, y + dy] = SALT[shade]
    return out


def outputs():
    images = {}
    for name, (source, height, droop, phase) in PIECES.items():
        images[name] = plated(source, height, droop, phase, slant=0.5 if name == "centipede_leather" else 0)
    images["salted_centipede_hide"] = salted(images["centipede_hide"])
    return [(os.path.join(art.ITEMS, name + ".png"), image) for name, image in images.items()]


if __name__ == "__main__":
    sys.exit(art.run(outputs(), sys.argv))
