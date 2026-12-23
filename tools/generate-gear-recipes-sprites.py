"""Placeholder sprites of the gear-recipes session (USER_TODO.md), recolored from committed art with a fixed palette swap
so no new shade is invented: the hot steel chain coil from the steel chain on the hot steel gear's ramp, and the copper
hammer and its head from the bronze hammer on the copper ingot's ramp (the wooden haft keeps its colors).

Run from the repo root: python tools/generate-gear-recipes-sprites.py
"""
from pathlib import Path

from PIL import Image

ITEMS = Path("OpenGLTest/assets/textures/items")

# Dark to light, one shade for one shade
STEEL_CHAIN = [(21, 28, 39), (52, 68, 86), (100, 125, 144), (136, 160, 174), (217, 227, 222)]
HOT = [(120, 20, 10), (190, 50, 15), (235, 110, 30), (250, 175, 60), (255, 235, 150)]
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


swap("steel_chain", "hot_steel_chain", STEEL_CHAIN, HOT)
swap("bronze_hammer", "copper_hammer", BRONZE_HEAD, COPPER)
swap("bronze_hammer_head", "copper_hammer_head", BRONZE_HEAD, COPPER)
