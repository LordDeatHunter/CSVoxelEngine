"""Placeholder 32x32 tiles for the item and fluid pipes (plans/TODO.md P-20).

Writes OpenGLTest/assets/textures/blocks/{item_pipe,fluid_pipe}.png. The pipe renderer crops a pipe's faces from the
middle of the tile (PipeShape.CoreSize of 16 pixels: tile rows and columns 10..21), so each tile is a cross of two casing
bands with a window strip running along each band and the core square where they meet. The colors are EnderIO's item and
fluid conduit palettes (CC0, see CREDITS.md): dark casing with a teal window for items, steel with a pale window for
fluids. Logged in USER_TODO.md; once hand-drawn art replaces them, delete this script.
"""
import os

from PIL import Image

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures", "blocks")

ITEM = {"edge": (30, 30, 30), "casing": (43, 43, 43), "rim": (55, 55, 55), "window": (4, 63, 67), "glint": (4, 77, 66)}
FLUID = {"edge": (64, 68, 69), "casing": (100, 114, 118), "rim": (155, 159, 160), "window": (174, 182, 185),
         "glint": (180, 188, 191)}

LO, HI = 10, 21  # the band the pipe shows, inclusive


def tile(colors):
    im = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    px = im.load()

    def band(across):
        # Color of a band pixel by its distance across the band (0 at an edge)
        if across in (LO, HI):
            return colors["edge"]
        if across in (LO + 1, HI - 1):
            return colors["rim"]
        if LO + 4 <= across <= HI - 4:
            return colors["glint"] if across == LO + 4 else colors["window"]
        return colors["casing"]

    for y in range(32):
        for x in range(32):
            in_row = LO <= y <= HI
            in_col = LO <= x <= HI
            if in_row and in_col:
                # The core: a framed square, window in the middle
                ring = min(x - LO, HI - x, y - LO, HI - y)
                px[x, y] = (colors["edge"] if ring == 0 else colors["rim"] if ring == 1
                            else colors["casing"] if ring == 2 else colors["window"]) + (255,)
            elif in_row:
                px[x, y] = band(y) + (255,)
            elif in_col:
                px[x, y] = band(x) + (255,)
    return im


if __name__ == "__main__":
    tile(ITEM).save(os.path.join(OUT, "item_pipe.png"))
    tile(FLUID).save(os.path.join(OUT, "fluid_pipe.png"))
    print("wrote item_pipe.png, fluid_pipe.png (5 colors each)")
