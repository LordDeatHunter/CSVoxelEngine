"""Placeholder map pin icons of the mapped dungeons: ui/map/hideout.png (32x32, transparent).

A goblin hideout: a grassy mound with a plank door in an arched dark doorway, two red eyes glinting inside; the same
dark outline as the other map pins (tools/generate-map-icons.py), single-texel detail, a small palette. Deterministic.
Run from the repo root: python tools/generate-dungeon-map-icons.py. Replace with hand-drawn art, then delete this
script (USER_TODO.md).
"""
from PIL import Image

SIZE = 32
OUTLINE = (20, 22, 28, 255)
GRASS = [(58, 104, 46, 255), (86, 142, 60, 255), (126, 182, 80, 255)]
DOOR = [(86, 54, 30, 255), (130, 86, 48, 255)]
DARK = (34, 26, 24, 255)
EYE = (226, 52, 40, 255)


def mound(x, y):
    """The hill: a half ellipse standing on the bottom rows."""
    cx, base = 15.5, 27.5
    return ((x - cx) / 14.0) ** 2 + ((y - base) / 18.0) ** 2 <= 1.0 and y <= base


def doorway(x, y):
    """An arched opening in the hill's middle."""
    cx = 15.5
    if abs(x - cx) > 5 or y > 27 or y < 15:
        return False
    return y >= 19 or (x - cx) ** 2 + (y - 19.5) ** 2 <= 25


img = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
for y in range(SIZE):
    for x in range(SIZE):
        if not mound(x, y):
            continue
        # Lit from the top left: lighter on the upper left of the hill, darker low and right
        d = (y - 10) * 0.6 + (x - 8) * 0.25
        img.putpixel((x, y), GRASS[2] if d < 4 else GRASS[1] if d < 10 else GRASS[0])
        if doorway(x, y):
            img.putpixel((x, y), DARK)
# The door: planks on the doorway's right half, open a crack on the left where the eyes look out
for y in range(17, 28):
    for x in range(16, 21):
        if doorway(x, y):
            img.putpixel((x, y), DOOR[1] if x % 2 == 0 else DOOR[0])
for x, y in ((12, 21), (14, 21)):
    img.putpixel((x, y), EYE)
# Grass tufts on the hill's crown
for x, y in ((9, 13), (13, 11), (19, 11), (23, 14)):
    img.putpixel((x, y), GRASS[2])
    img.putpixel((x, y - 1), GRASS[1])
# The dark outline round everything drawn
drawn = {(x, y) for y in range(SIZE) for x in range(SIZE) if img.getpixel((x, y))[3]}
for x, y in drawn:
    for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        n = (x + dx, y + dy)
        if n not in drawn and 0 <= n[0] < SIZE and 0 <= n[1] < SIZE:
            img.putpixel(n, OUTLINE)

img.save("OpenGLTest/assets/textures/ui/map/hideout.png")
print(f"hideout.png: {len(set(img.get_flattened_data()))} colors")
