"""Deterministic generator of the fire wisp's item sprites (placeholder art).

Writes under OpenGLTest/assets/textures/items/:
    firebolt.png     the bolt a fire wisp casts: a fireball whose flames swirl round a white-hot core
    wisp_ember.png   the ember at a wisp's heart: a flame with a second small tongue and a few sparks
    wisp_charm.png   the wisp charm: an ember set in a copper ring on a leather cord

Each is drawn at the full 32x32 from shapes (a texel is tested at its center), in flat bands of one shared palette of
twelve colors, and then outlined: a six-step fire ramp, a copper ramp, two leathers and the dark of the charm's
outline. No sprite uses more than nine of them (the counts are printed). The PNG encoder and the write/--check routine
are the hell mobs' generator's (tools/generate-hell-mob-models.py). The sprites glow through the masks
tools/generate-emissive-masks.py derives from them, so run that after this one. Run from the repo root:
    python -I tools/generate-fire-wisp-sprites.py           (writes the files)
    python -I tools/generate-fire-wisp-sprites.py --check   (exit 1 if a file differs)
"""
import importlib.util
import math
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

SIZE = 32

PALETTE = {
    "D": (96, 16, 14),
    "r": (179, 32, 15),
    "o": (232, 89, 12),
    "O": (251, 140, 42),
    "y": (253, 194, 60),
    "w": (255, 248, 220),
    "#": (46, 28, 22),
    "c": (116, 60, 32),
    "C": (182, 106, 56),
    "H": (234, 164, 98),
    "l": (112, 76, 46),
    "L": (160, 116, 74),
}

FIRE = "roOyw"


def empty():
    return [[None] * SIZE for _ in range(SIZE)]


def fill(grid, color_at):
    """Sets every texel color_at(x, y) names, x and y being the texel's center."""
    for y in range(SIZE):
        for x in range(SIZE):
            key = color_at(x + 0.5, y + 0.5)
            if key:
                grid[y][x] = key


def outlined(grid, key):
    """Rings the drawing: every empty texel beside a filled one takes the outline color."""
    def filled(x, y):
        return 0 <= x < SIZE and 0 <= y < SIZE and grid[y][x] is not None

    ring = [(x, y) for y in range(SIZE) for x in range(SIZE)
            if grid[y][x] is None and (filled(x - 1, y) or filled(x + 1, y) or filled(x, y - 1) or filled(x, y + 1))]
    for x, y in ring:
        grid[y][x] = key
    return grid


def depth(x, y, circles):
    """How deep the point lies inside the union of the (x, y, radius) circles; negative outside it."""
    return max(radius - math.hypot(x - cx, y - cy) for cx, cy, radius in circles)


def fire_band(x, y, circles, steps, sink=0.0):
    """The fire ramp by depth: a band per step, each hotter band read sink texels lower so the heat sits low."""
    hit = None
    for index, (key, step) in enumerate(zip(FIRE, steps)):
        if depth(x, y - sink * index, circles) >= step:
            hit = key
    return hit


def tongue(start, end, bend, radius, count=24):
    """A flame as a chain of shrinking circles from start to end, swayed sideways by bend on the way."""
    circles = []
    for index in range(count):
        u = index / (count - 1)
        sway = bend * math.sin(math.pi * u) * (1 - u) * 2
        circles.append((start[0] + (end[0] - start[0]) * u * u + sway, start[1] + (end[1] - start[1]) * u,
                        radius * (1 - u) ** 0.85 + 0.4))
    return circles


def wisp_ember():
    grid = empty()
    small = tongue((9.5, 24.5), (6.0, 11.5), 1.2, 3.6)
    main = tongue((15.5, 21.5), (20.0, 3.5), -2.2, 8.0)
    fill(grid, lambda x, y: fire_band(x, y, small, (0.0, 1.5, 2.9)))
    fill(grid, lambda x, y: fire_band(x, y, main, (0.0, 1.7, 3.3, 4.9, 6.5), sink=0.9))
    outlined(grid, "D")
    for x, y, key in ((25, 9, "O"), (27, 14, "y"), (11, 6, "o")):
        grid[y][x] = key
    return grid


def firebolt():
    center_x, center_y = 16.0, 16.5
    circles = [(center_x, center_y, 7.2)]
    for arm in range(3):
        for index in range(10):
            u = index / 9
            angle = arm * math.tau / 3 - 0.5 + u * 1.5
            reach = 4.5 + 7.3 * u
            circles.append((center_x + math.cos(angle) * reach, center_y + math.sin(angle) * reach,
                            4.6 * (1 - u) ** 0.9 + 0.5))
    grid = empty()
    fill(grid, lambda x, y: fire_band(x, y, circles, (0.0, 1.5, 3.0, 4.6, 6.0)))
    return outlined(grid, "D")


def wisp_charm():
    ring_x, ring_y, outer, inner = 16.0, 21.5, 7.4, 4.7

    def cord(x, y):
        dx, dy = (x - 16.0) / 6.6, (y - 8.4) / 6.2
        if y > 13.6 or abs(math.hypot(dx, dy) - 1) > 0.15:
            return None
        return "L" if dx + dy < -0.5 else "l"

    def pendant(x, y):
        dx, dy = x - ring_x, y - ring_y
        radius = math.hypot(dx, dy)
        if radius > outer:
            # The bail that hangs the ring on the cord
            return "C" if abs(x - 16.0) < 1.2 and 12.6 < y < 14.6 else None
        if radius > inner:
            lit = (-dx - dy) / (radius * math.sqrt(2))
            if radius < inner + 0.9:
                return "c"
            return "H" if lit > 0.5 else "c" if lit < -0.45 else "C"
        heart = math.hypot(dx + 1.0, dy + 1.0)
        if radius > inner - 0.9 and dx + dy > 0:
            return "r"
        return "w" if heart < 1.3 else "y" if heart < 2.6 else "O" if heart < 4.0 else "o"

    grid = empty()
    fill(grid, cord)
    fill(grid, pendant)
    return outlined(grid, "#")


SPRITES = {"firebolt": firebolt, "wisp_ember": wisp_ember, "wisp_charm": wisp_charm}


def outputs():
    files = []
    for name, draw in SPRITES.items():
        grid = draw()
        print(f"{name}: {len({key for row in grid for key in row if key})} colors")
        files.append((os.path.join(hell.ITEM_DIR, name + ".png"),
                      hell.png_bytes(SIZE, lambda x, y, g=grid: PALETTE[g[y][x]] + (255,) if g[y][x] else (0, 0, 0, 0)),
                      False))
    return files


if __name__ == "__main__":
    hell.main(outputs)
