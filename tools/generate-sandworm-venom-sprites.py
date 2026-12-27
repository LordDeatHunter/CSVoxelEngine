"""Deterministic generator of the sprites of the sandworm's venom. Writes under OpenGLTest/assets/textures/:

    items/venom_gob.png          a mouthful in flight: a wet lump with a tail, darker folds and a drip
    particles/venom_drip.png     what flies off it and splashes where it lands: a drop that stretches and breaks up
    particles/venom_bubble.png   a bubble in a pool of it: it swells out of the film, thins and pops into a ring of flecks

The strips are equal square frames side by side at the world's 32 texels a block, as generate-pharaoh-fight-sprites.py's.
Run from the repo root:
    python -I tools/generate-sandworm-venom-sprites.py               (writes every file)
    python -I tools/generate-sandworm-venom-sprites.py --sheet x.png (writes only a contact sheet to look at)
"""
import math
import os
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from arcana_fx_kit import D, K, L, M, TAU, W, blank, clean, dashes, disc, ease_out, grid, hash01, path, ring  # noqa: E402

TEXTURES = os.path.join(os.path.dirname(HERE), "OpenGLTest", "assets", "textures")

# Bile: a brown green in the folds to a sick yellow on the wet edge
VENOM = ("37401C", "566424", "7C8A30", "A4A845", "CBC873")


def venom_gob():
    X, Y = grid(32)
    img = blank(32)
    # A lump that leans the way it flies, with two lobes behind it
    lobes = ((18.6, 12.6, 7.6), (12.6, 18.2, 5.6), (8.2, 23.4, 3.3), (22.6, 18.4, 3.6))
    body = np.zeros(X.shape, bool)
    for x, y, r in lobes:
        body |= disc(X, Y, x, y, r)
    img[body] = D
    light = np.hypot(X - 20.5, Y - 9.5)
    img[body & (light < 13.5)] = M
    img[body & (light < 6.4)] = L
    # Folds of thicker stuff wound through it
    for points in ([(24, 17), (19, 18.4), (15, 16), (11, 19)], [(13.5, 9.5), (17, 11.8), (22, 11), (25, 13.4)], [(14, 23), (10.6, 22), (7, 25)]):
        fold = path(X, Y, points)
        img[body & (fold < 1.15)] = D
        img[body & (fold < 0.6)] = K
    rim = body & ~(np.roll(body, 1, 0) & np.roll(body, -1, 0) & np.roll(body, 1, 1) & np.roll(body, -1, 1))
    img[rim & (light > 7)] = K
    img[rim & (light <= 7)] = M
    for x, y, r in ((21.6, 8.2, 1.7), (18.4, 7.4, 0.9), (10.6, 16.2, 0.9)):
        img[disc(X, Y, x, y, r) & body] = W
    # A drip that has let go of it
    img[disc(X, Y, 4.6, 28.2, 1.5)] = D
    img[disc(X, Y, 4.9, 27.8, 0.7)] = M
    return img


def venom_drip(u, t, X, Y):
    img = blank(16)
    if u < 0.55:
        # A drop, drawn long as it falls
        long = 2.4 + 3.4 * u
        width = 2.5 - 1.4 * u
        near = path(X, Y, [(8, 9 - long), (8, 8 + long * 0.5)])
        taper = width * np.clip((Y - (8.5 - long)) / (long * 1.4), 0.25, 1)
        img[near < taper] = D
        img[near < taper - 0.8] = M
        img[disc(X, Y, 7.4, 8 + long * 0.35, 0.8)] = L
        return img
    # Then beads of it
    apart = ease_out((u - 0.55) / 0.45, 1.5)
    for n in range(5):
        a = TAU * n / 5 + 0.6
        reach = 1.6 + 3.8 * apart
        x, y = 8 + math.cos(a) * reach, 8.4 + math.sin(a) * reach * 0.8
        r = (1.35 - 0.8 * apart) * (0.75 + 0.5 * hash01(31, n))
        img[disc(X, Y, x, y, r)] = M if n % 2 else D
    return img


def venom_bubble(u, t, X, Y):
    img = blank(16)
    if u < 0.72:
        r = 1.1 + 4.1 * ease_out(u / 0.72, 1.6)
        skin = max(1.0, 1.9 - 1.2 * u)
        img[disc(X, Y, 8, 8, r)] = K if u < 0.25 else 0
        img[ring(X, Y, 8, 8, r - skin / 2, skin)] = D
        img[ring(X, Y, 8, 8, r - skin / 2, skin) & (Y < 8) & (X < 10)] = M
        if r > 2.2:
            img[disc(X, Y, 8 - r * 0.42, 8 - r * 0.46, 0.85)] = L
        return img
    pop = (u - 0.72) / 0.28
    img[ring(X, Y, 8, 8, 5.2 + 1.3 * pop, 1.0) & dashes(X, Y, 8, 8, 6, 0.42 - 0.2 * pop, 0.08)] = D if pop > 0.4 else M
    return img


STRIPS = {"venom_drip": (venom_drip, 16, 7), "venom_bubble": (venom_bubble, 16, 9)}


def color(img):
    table = np.zeros((len(VENOM) + 1, 4), np.uint8)
    for i, swatch in enumerate(VENOM):
        table[i + 1] = tuple(int(swatch[k:k + 2], 16) for k in (0, 2, 4)) + (255,)
    return Image.fromarray(table[img], "RGBA")


def render():
    files = {"items/venom_gob.png": color(venom_gob())}
    for name, (draw, size, frames) in STRIPS.items():
        X, Y = grid(size)
        files["particles/%s.png" % name] = color(np.hstack([clean(draw(t / frames, t, X, Y)) for t in range(frames)]))
    return files


def main():
    files = render()
    if "--sheet" in sys.argv:
        big = [image.resize((image.width * 8, image.height * 8), Image.NEAREST) for image in files.values()]
        sheet = Image.new("RGBA", (max(i.width for i in big) + 12, sum(i.height + 8 for i in big)), (196, 164, 104, 255))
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
