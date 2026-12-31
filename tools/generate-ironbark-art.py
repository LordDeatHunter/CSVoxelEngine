"""Placeholder art for the ironbark, the tall tree of the desert hollows' clefts (USER_TODO.md).

    textures/blocks/trees/ironbark_log_side.png       near-black furrowed bark, rust red in the furrows' lit flanks
    textures/blocks/trees/ironbark_log_top.png        deep red heartwood rings under that bark's rim
    textures/blocks/trees/ironbark_leaves.png         narrow hanging dusty olive leaves with open gaps
    textures/blocks/trees/ironbark_leaves_fringe.png  loose sprays of the same leaves for the crown's outline
    textures/items/farming/ironbark_seed.png          a woody seed capsule on its twig

Every tile is drawn on a small palette of well separated shades and seeded, so a re-run writes the same files. Never
re-run this once one of them has been redrawn by hand: delete its line below first.

Run: python tools/generate-ironbark-art.py
"""
import math
import random
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures"
TREES = ROOT / "blocks" / "trees"
ITEMS = ROOT / "items" / "farming"
N = 32
CLEAR = (0, 0, 0, 0)

# Darkest furrow, bark body, lit bark, ridge light; then the rust of a furrow's flank, dark and lit
BARK = [(30, 21, 23), (56, 41, 39), (84, 64, 57), (118, 94, 81)]
RUST = [(84, 40, 28), (122, 60, 37)]
WOOD = [(74, 28, 24), (107, 43, 33), (140, 63, 44), (172, 91, 62)]
LEAF = [(40, 48, 30), (64, 74, 41), (93, 103, 56), (126, 133, 77), (163, 163, 107)]
SEED = [(38, 24, 20), (71, 46, 33), (108, 72, 47), (146, 103, 67), (184, 141, 96)]


def new():
    return Image.new("RGBA", (N, N), CLEAR)


def put(img, x, y, color):
    img.putpixel((x % N, y % N), color + (255,))


def bark():
    """Long ridges between furrows that wander a texel or two and join: each ridge lit on its left, dark on its right."""
    rng = random.Random(41)
    img = new()
    centers = [2, 8, 13, 19, 25]
    paths = []
    for c in centers:
        phase, swing = rng.uniform(0, math.tau), rng.uniform(0.7, 1.6)
        paths.append([c + round(swing * math.sin(phase + math.tau * y / N)) for y in range(N)])
    for y in range(N):
        cuts = sorted(p[y] % N for p in paths)
        for x in range(N):
            left = min((x - c) % N for c in cuts)
            right = min((c - x) % N for c in cuts)
            if left == 0:
                shade = BARK[0]
            elif left == 1:
                shade = BARK[2]
            elif right == 1:
                shade = BARK[1] if (y // 5 + x) % 3 else BARK[0]
            else:
                shade = BARK[2] if left == 2 and (y // 4 + x) % 3 == 0 else BARK[1]
            put(img, x, y, shade)
    # The ridges break into plates: short cross cracks with a lit lip under them
    for p in paths:
        y = rng.randrange(6)
        while y < N:
            for dx in range(1, rng.randint(4, 6)):
                put(img, p[y] + dx, y, BARK[0])
                put(img, p[(y + 1) % N] + dx, y + 1, BARK[3] if dx < 3 else BARK[2])
            y += rng.randint(7, 12)
    # Rust shows deep in some furrows, in runs of several texels
    for p in paths:
        for _ in range(2):
            start = rng.randrange(N)
            for y in range(start, start + rng.randint(4, 8)):
                put(img, p[y % N], y, RUST[0])
                if y % 3:
                    put(img, p[y % N] + 1, y, RUST[1])
    return img


def log_top():
    img = new()
    c = (N - 1) / 2
    for y in range(N):
        for x in range(N):
            edge = max(abs(x - c), abs(y - c))
            radius = math.hypot(x - c + 0.9, (y - c + 0.6) * 1.08)
            angle = math.atan2(y - c, x - c)
            if edge >= 14.5:
                put(img, x, y, BARK[0] if (x * 3 + y * 5) % 7 < 3 else BARK[1])
            elif edge >= 12.5:
                put(img, x, y, BARK[2] if (x + y) % 5 else RUST[0])
            else:
                ring = (radius + 0.5 * math.sin(3 * angle)) % 3.4
                put(img, x, y, WOOD[0] if ring < 0.9 else WOOD[2] if ring < 2.4 else WOOD[1])
    # Lit from the upper left, one check running out from the heart
    for i in range(3, 9):
        put(img, int(c) - i, int(c) - i // 2, WOOD[3])
    for i in range(2, 9):
        put(img, int(c) + i, int(c) + i // 3 + 1, WOOD[0])
    return img


def leaf(img, x, y, length, lean, ramp):
    """One narrow leaf hanging from (x, y): dark on the right, a lit rib, a dark tip."""
    for i in range(length):
        cx = x + round(lean * i)
        wide = 1 if i in (0, length - 1) else 2
        for w in range(wide):
            put(img, cx + w, y + i, ramp[1] if i == length - 1 or w else ramp[2])


def leaves():
    rng = random.Random(7)
    img = new()
    # Back to front: shaded sprays, then lit ones over them
    for ramp, count in [(LEAF[0:3], 48), (LEAF[1:4], 34), (LEAF[2:5], 14)]:
        for _ in range(count):
            leaf(img, rng.randrange(N), rng.randrange(N), rng.randint(5, 9), rng.uniform(-0.45, 0.45), ramp)
    # Gaps of sky, never a lone texel
    for _ in range(7):
        x, y = rng.randrange(N), rng.randrange(N)
        for dy in range(rng.randint(3, 5)):
            for dx in range(2):
                img.putpixel(((x + dx + dy // 2) % N, (y + dy) % N), CLEAR)
    return img


def fringe():
    rng = random.Random(19)
    img = new()
    for _ in range(9):
        x, y = rng.randrange(N), rng.randrange(N)
        for i in range(6):
            put(img, x + i, y - i // 3, BARK[2])
            if i % 2 == 0:
                shade = rng.choice([0, 1, 2])
                leaf(img, x + i, y - i // 3 + 1, rng.randint(4, 7), rng.uniform(-0.4, 0.4), LEAF[shade:shade + 3])
    return img


def seed():
    """An urn-shaped capsule: a round body lit from the upper left, a dark valve on top and a short twig."""
    img = new()
    cx, cy, rx, ry = 15.5, 18.5, 7.5, 8.0
    for y in range(N):
        for x in range(N):
            dx, dy = (x - cx) / rx, (y - cy) / ry
            r = math.hypot(dx, dy)
            if r > 1:
                continue
            light = -0.55 * dx - 0.65 * dy + 0.5 * math.sqrt(max(0.0, 1 - r * r))
            shade = 0 if r > 0.88 else 4 if light > 0.86 else 3 if light > 0.52 else 2 if light > 0.12 else 1
            put(img, x, y, SEED[shade])
    # Ribs down the body follow its curve
    for rib in (-0.45, 0.1, 0.55):
        for y in range(13, 26):
            dy = (y - cy) / ry
            x = round(cx + rib * rx * math.sqrt(max(0.0, 1 - dy * dy)))
            put(img, x, y, SEED[1])
    # The flared rim, its open valve and the twig
    for x in range(10, 22):
        put(img, x, 10, SEED[0])
        put(img, x, 11, SEED[3] if x < 15 else SEED[2])
        put(img, x, 12, SEED[0])
    for x in range(12, 20):
        put(img, x, 9, SEED[1])
        put(img, x, 8, SEED[0])
    for i in range(6):
        put(img, 15 + i // 2, 7 - i, BARK[3])
        put(img, 16 + i // 2, 7 - i, BARK[1])
    for i in range(7):
        leaf_shade = LEAF[3] if i < 4 else LEAF[2]
        put(img, 18 + i, 3 + i // 3, leaf_shade)
        put(img, 18 + i, 4 + i // 3, LEAF[1])
    return img


for folder, name, draw in [
    (TREES, "ironbark_log_side", bark),
    (TREES, "ironbark_log_top", log_top),
    (TREES, "ironbark_leaves", leaves),
    (TREES, "ironbark_leaves_fringe", fringe),
    (ITEMS, "ironbark_seed", seed),
]:
    draw().save(folder / f"{name}.png")
