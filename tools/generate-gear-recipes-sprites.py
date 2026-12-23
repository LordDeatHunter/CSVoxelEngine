"""Placeholder sprites of the gear-recipes session (USER_TODO.md), recolored from committed art with a fixed palette swap
so no new shade is invented: the copper
hammer and its head from the bronze hammer on the copper ingot's ramp (the wooden haft keeps its colors).

Run from the repo root: python tools/generate-gear-recipes-sprites.py
"""
from pathlib import Path

from PIL import Image

ITEMS = Path("OpenGLTest/assets/textures/items")

# Dark to light, one shade for one shade
BRONZE_HEAD = [(46, 23, 15), (59, 32, 15), (95, 60, 21), (127, 84, 30), (179, 123, 47), (207, 156, 73), (240, 196, 104)]
COPPER = [(42, 0, 0), (74, 0, 0), (115, 25, 0), (159, 50, 0), (209, 101, 11), (245, 134, 53), (255, 168, 72)]


def swap(source: str, target: str, old: list, new: list) -> None:
    table = dict(zip(old, new))
    image = Image.open(ITEMS / f"{source}.png").convert("RGBA")
    pixels = image.load()
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, a = pixels[x, y]
            if a and (r, g, b) in table:
                pixels[x, y] = (*table[(r, g, b)], a)
    image.save(ITEMS / f"{target}.png")


swap("bronze_hammer", "copper_hammer", BRONZE_HEAD, COPPER)
swap("bronze_hammer_head", "copper_hammer_head", BRONZE_HEAD, COPPER)
