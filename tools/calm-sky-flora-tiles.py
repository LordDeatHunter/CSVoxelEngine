"""Recolors the sky's own trees in place, texel for texel (USER_TODO.md, "Calmer sky flora").

The tiles are committed art that was touched up by hand, so their pattern stays: each old color becomes one new one.

  blocks/sky_oak_leaves.png, _fringe   bright turquoise -> a muted mint beside the windcedar's gray-green
  blocks/apple_leaves.png              its leaves alone, which are the sky oak's, never its apples
  blocks/crystal_leaves.png            near-white cyan  -> a deep, cold blue
  blocks/crystal_log_side.png, _top    its bright veins only, dimmed to the leaves' blues
  blocks_emissive/crystal_log_*.png    nothing: the glow is dimmed in the block (emissive)

A tile already in its new colors is left alone, and one holding any other color stops the script: it was redrawn.
Run from anywhere: python -I tools/calm-sky-flora-tiles.py
"""
import sys
from pathlib import Path

from PIL import Image

BLOCKS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "blocks"

OAK = {"196260": "365a4d", "078875": "4a7461", "009c7f": "5d8a72", "10c194": "7ca58a"}
CRYSTAL = {"71c6e3": "38536f", "93d4ea": "476885", "b5e2f1": "5b809c", "d7f0f8": "83a7bb"}
VEINS = {"99d0f9": "6f98bb", "d6eeff": "9dbccd", "ac77c3": "8a6a9f", "5b50d0": "4c4a96"}

TILES = {
    "sky_oak_leaves": (OAK, True), "sky_oak_leaves_fringe": (OAK, True), "crystal_leaves": (CRYSTAL, True),
    "apple_leaves": (OAK, False), "crystal_log_side": (VEINS, False), "crystal_log_top": (VEINS, False),
}


def rgb(code):
    return tuple(int(code[i:i + 2], 16) for i in (0, 2, 4))


def main():
    for name, (codes, whole) in TILES.items():
        swap = {rgb(old): rgb(new) for old, new in codes.items()}
        image = Image.open(BLOCKS / f"{name}.png").convert("RGBA")
        colors = {p[:3] for _, p in image.getcolors(4096) if p[3]}
        if not colors & set(swap):
            print("already calm:", name)
            continue
        if whole and colors - set(swap):
            sys.exit(f"{name}.png holds colors its palette does not map: was the tile redrawn?")
        pixels = image.load()
        for y in range(image.height):
            for x in range(image.width):
                r, g, b, a = pixels[x, y]
                if a and (r, g, b) in swap:
                    pixels[x, y] = swap[(r, g, b)] + (a,)
        image.save(BLOCKS / f"{name}.png")
        print("wrote", name)


if __name__ == "__main__":
    main()
