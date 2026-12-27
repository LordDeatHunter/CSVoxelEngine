"""Deterministic generator of the sprites of the pharaoh's fight. Writes under OpenGLTest/assets/textures/:

    items/cursed_orb.png             his curse in flight: a dark violet orb, two faint rings turning about it and the green
    items_emissive/cursed_orb.png    rot that shows through its cracks, with the mask of what of it glows
    particles/sand_puff.png          a clot of sand that swells and comes apart
    particles/sand_streak.png        sand driven past by the wind
    particles/sun_mote.png           a gold light: a dot, a plus, a ring
    particles/sun_flare.png          the flash of the sun's judgment
    particles/curse_wisp.png         what the curse sheds: a curl of green that thins out

The strips are equal square frames side by side at the world's 32 texels a block, as generate-particle-sprites.py's, whose
shared shapes they use. Run from the repo root:
    python -I tools/generate-pharaoh-fight-sprites.py               (writes every file)
    python -I tools/generate-pharaoh-fight-sprites.py --sheet x.png (writes only a contact sheet to look at)
"""
import importlib.util
import math
import os
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from arcana_fx_kit import (D, INK, K, L, M, TAU, W, angle_of, blank, clean, dashes, disc, ease_out, grid, hash01,  # noqa: E402
                           path, ring, seg, spiral)

_spec = importlib.util.spec_from_file_location("particle_sprites", os.path.join(HERE, "generate-particle-sprites.py"))
shared = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(shared)

TEXTURES = os.path.join(os.path.dirname(HERE), "OpenGLTest", "assets", "textures")

# Deep shade -> glint; the orb's last three are the rot's greens
SAND = ("8A5A34", "A9723C", "C68B49", "D9A65A", "ECC67E", "7A4C2C")
SUN = ("A65A1C", "D98A2A", "F5B53E", "FFD96C", "FFF2BE")
CURSE = ("1F5A3A", "2F8A4C", "55BE62", "96E07A", "DCFFC0")
ORB = ("1A0F2A", "2C1A45", "43286A", "603D90", "8560B8", "3A2A5C", "3F9A50", "8FE070", "E0FFC0")
ROT, LIT, GLINT = 7, 8, 9


def ellipse(cx, cy, reach, squash, tilt, a0, a1, steps=40):
    """Points along part of a tilted ellipse."""
    c, s = math.cos(tilt), math.sin(tilt)
    turns = [a0 + (a1 - a0) * n / steps for n in range(steps + 1)]
    return [(cx + math.cos(a) * reach * c - math.sin(a) * reach * squash * s,
             cy + math.cos(a) * reach * s + math.sin(a) * reach * squash * c) for a in turns]


def cursed_orb():
    X, Y = grid(32)
    img = blank(32)
    cx, cy, r, tilt = 16, 16, 9.4, -0.46
    # One faint ring, behind the orb above and before it below
    img[path(X, Y, ellipse(cx, cy, 14.2, 0.34, tilt, math.pi, TAU)) < 0.72] = INK
    d = np.hypot(X - cx, Y - cy)
    body = d <= r
    light = np.hypot(X - 11.8, Y - 11.4)
    for reach, swatch in ((99, K), (13.2, D), (8.6, M), (4.6, L), (2.0, W)):
        img[body & (light < reach)] = swatch
    # Patches a step lighter and darker, so that no band of the shading reads as flat
    for x, y, radius, swatch in ((19.5, 9.8, 1.9, M), (10.6, 17.8, 1.7, D), (13.4, 13.6, 1.2, M), (21.6, 13.8, 1.2, K)):
        img[body & disc(X, Y, x, y, radius)] = swatch
    # The rot curls up out of its dark side
    curl = path(X, Y, spiral(18.2, 18.4, 0.6, 6.2, 2.6, 0.92, 30))
    thick = 1.75 - np.hypot(X - 18.2, Y - 18.4) * 0.12
    inside = d <= r - 1.2
    img[inside & (curl < thick)] = ROT
    img[inside & (curl < thick - 0.75)] = LIT
    img[disc(X, Y, 18.2, 18.4, 1.3)] = GLINT
    img[body & (d > r - 1.0) & (light > 9)] = K
    front = path(X, Y, ellipse(cx, cy, 14.2, 0.34, tilt, 0, math.pi))
    img[front < 0.72] = L
    img[(front < 0.72) & (X > 21)] = M
    return img


def drift(seed, X, Y, cell):
    """Smooth noise 0..1 over cells of so many texels."""
    gx, gy = X / cell, Y / cell
    ix, iy = np.floor(gx).astype(int), np.floor(gy).astype(int)
    fx, fy = gx - ix, gy - iy
    fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
    corner = np.vectorize(lambda x, y: hash01(seed, int(x), int(y)))
    top = corner(ix, iy) * (1 - fx) + corner(ix + 1, iy) * fx
    low = corner(ix, iy + 1) * (1 - fx) + corner(ix + 1, iy + 1) * fx
    return top * (1 - fy) + low * fy


def sand_puff(u, t, X, Y):
    """Dust, not a lump: a ragged cloud that thins from its rim inward, single grains about it, lit softly from above."""
    img = blank(32)
    grow = ease_out(u, 1.7)
    reach = 8 + 6.5 * grow
    away = np.hypot(X - 16, (Y - 17 + 2 * grow) * 1.15) / reach
    ragged = 0.62 * drift(3, X, Y + 5 * u, 6.5) + 0.38 * drift(4, X, Y + 5 * u, 2.6)
    body = (1 - away) * 1.25 + (ragged - 0.5) * 1.1 - 0.62 * u
    img[body > 0.12] = M
    img[(body > 0.12) & (ragged + (Y - 16) * 0.03 > 0.62)] = D
    img[(body > 0.3) & (ragged - (Y - 14) * 0.03 < 0.42)] = L
    grain = np.vectorize(lambda x, y: hash01(6, int(x), int(y)))(X, Y)
    img[(body > -0.22) & (body <= 0.12) & (grain > 0.8)] = M
    img[(body > 0) & (body < 0.3) & (grain < 0.1 + 0.35 * u)] = 0
    return img


def sand_streak(u, t, X, Y):
    """Long grains streaming up the frame, each breaking into dashes."""
    img = blank(64)
    for n in range(9):
        x = 6 + 52 * hash01(21, n) + 2.5 * math.sin(TAU * (u + hash01(22, n)))
        top = 4 + 26 * hash01(23, n) - 10 * u
        length = (18 + 20 * hash01(24, n)) * (1 - 0.6 * u)
        color = (D, M, M, L)[int(4 * hash01(25, n))]
        lane = seg(X, Y, x, top, x + 3 * (hash01(26, n) - 0.5), top + length) < (1.1 if n % 3 == 0 else 0.7)
        gaps = ((Y + 7 * n) % 15) < 3 + 6 * u
        img[lane & ~gaps] = color
        img[lane & ~gaps & (Y < top + 3)] = L
    return img


def sun_mote(u, t, X, Y):
    return shared.mote(u, X, Y, 7)


def sun_flare(u, t, X, Y):
    return shared.soul_flare(u, t, X, Y)


def curse_wisp(u, t, X, Y):
    """A curl that unwinds as it thins."""
    img = blank(16)
    turn = 0.8 - 0.5 * u
    curl = spiral(8, 8, 0.8 + 2.2 * u, 5.2, 1.2 + 2.4 * u, turn)
    near = path(X, Y, curl)
    img[near < 1.5 - 0.8 * u] = D
    img[near < 0.8 - 0.3 * u] = M if u < 0.6 else D
    if u < 0.5:
        img[disc(X, Y, 8, 8, 1.7 - 2 * u)] = L
    return img


STRIPS = {"sand_puff": (sand_puff, 32, 8, SAND), "sand_streak": (sand_streak, 64, 6, SAND), "sun_mote": (sun_mote, 16, 7, SUN),
          "sun_flare": (sun_flare, 64, 8, SUN), "curse_wisp": (curse_wisp, 16, 7, CURSE)}


def color(img, swatches):
    table = np.zeros((len(swatches) + 1, 4), np.uint8)
    for i, swatch in enumerate(swatches):
        table[i + 1] = tuple(int(swatch[k:k + 2], 16) for k in (0, 2, 4)) + (255,)
    return Image.fromarray(table[img], "RGBA")


def render():
    orb = cursed_orb()
    lit = np.isin(orb, (ROT, LIT, GLINT))
    files = {"items/cursed_orb.png": color(orb, ORB),
             "items_emissive/cursed_orb.png": Image.fromarray(np.where(lit, 255, 0).astype(np.uint8)).convert("RGB")}
    for name, (draw, size, frames, swatches) in STRIPS.items():
        X, Y = grid(size)
        files["particles/%s.png" % name] = color(np.hstack([clean(draw(t / frames, t, X, Y)) for t in range(frames)]), swatches)
    return files


def main():
    files = render()
    if "--sheet" in sys.argv:
        big = [image.convert("RGBA").resize((image.width * 4, image.height * 4), Image.NEAREST) for image in files.values()]
        sheet = Image.new("RGBA", (max(i.width for i in big) + 12, sum(i.height + 8 for i in big)), (96, 88, 74, 255))
        y = 4
        for image in big:
            sheet.alpha_composite(image, (6, y))
            y += image.height + 8
        sheet.save(sys.argv[sys.argv.index("--sheet") + 1])
        return
    for name, image in files.items():
        image.save(os.path.join(TEXTURES, name), optimize=True)


if __name__ == "__main__":
    main()
