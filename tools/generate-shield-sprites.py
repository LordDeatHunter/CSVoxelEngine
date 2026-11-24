"""Placeholder 32x32 shield sprites (plans/COMBAT.md CB-4, USER_TODO.md).

A heater shield: a wooden face of vertical planks inside a rim, with a round boss in the middle. The wooden shield's rim
and boss are dark wood; each metal shield trims the same face with its metal. A small fixed palette per shield (a 3-step
wood ramp, a 3-step metal ramp, an outline), no blends or per-texel noise. Deterministic: rerunning writes the same files.

Run: python -I tools/generate-shield-sprites.py
"""
import os

from PIL import Image

SIZE = 32
OUT = os.path.join(os.path.dirname(__file__), "..", "OpenGLTest", "assets", "textures", "items")

OUTLINE = (34, 24, 18, 255)
WOOD = [(92, 60, 34, 255), (126, 84, 46, 255), (156, 108, 62, 255)]  # dark, mid, light
DARK_WOOD = [(58, 38, 22, 255), (78, 52, 30, 255), (100, 68, 40, 255)]

METALS = {
    "wooden_shield": DARK_WOOD,
    "copper_shield": [(122, 58, 30, 255), (178, 92, 52, 255), (226, 146, 96, 255)],
    "bronze_shield": [(110, 74, 30, 255), (170, 122, 56, 255), (222, 182, 104, 255)],
    "iron_shield": [(78, 80, 86, 255), (128, 132, 140, 255), (186, 190, 198, 255)],
    "steel_shield": [(64, 72, 86, 255), (118, 132, 152, 255), (196, 210, 228, 255)],
    "hot_steel_shield": [(150, 40, 16, 255), (230, 110, 30, 255), (255, 214, 120, 255)],
}


def inside(x, y):
    """The heater shape: straight sides down to two thirds, then curving to a point at the bottom."""
    cx = (SIZE - 1) / 2
    top, bottom = 3, SIZE - 3
    half = 11.5
    if y < top or y > bottom:
        return False
    if y < top + 14:
        return abs(x - cx) <= half
    t = (y - (top + 14)) / (bottom - (top + 14))
    return abs(x - cx) <= half * (1 - t) ** 0.7 + 0.3


def draw(name, metal):
    img = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    px = img.load()
    cx = (SIZE - 1) / 2
    for y in range(SIZE):
        for x in range(SIZE):
            if not inside(x, y):
                continue
            edge = not all(inside(x + dx, y + dy) for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)))
            rim = not all(inside(x + dx, y + dy) for dx in (-2, 0, 2) for dy in (-2, 0, 2))
            if edge:
                px[x, y] = OUTLINE
            elif rim:
                # The rim lit from the top left
                px[x, y] = metal[2] if x < cx and y < SIZE // 2 else metal[1]
            else:
                # Vertical planks, each four texels wide with a dark seam
                plank = int((x - 2) // 4)
                seam = (x - 2) % 4 == 0
                px[x, y] = WOOD[0] if seam else WOOD[1 + plank % 2]
    # The boss: a round stud in the middle, lit from the top left
    bx, by = cx, 13
    for y in range(SIZE):
        for x in range(SIZE):
            d2 = (x - bx) ** 2 + (y - by) ** 2
            if d2 <= 3.2 ** 2:
                px[x, y] = OUTLINE if d2 > 2.4 ** 2 else (metal[2] if x <= bx and y <= by else metal[1])
    path = os.path.join(OUT, name + ".png")
    img.save(path)
    colors = len(set(img.get_flattened_data()))
    print(f"{path}: {colors} colors")


for shield, trim in METALS.items():
    draw(shield, trim)
