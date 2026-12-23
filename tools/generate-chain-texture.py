"""Placeholder art: blocks/chain.png, the chains the volcano arena's decks hang on (USER_TODO.md "Chain").

A 32x32 cutout for the cross model: a strand of interlocked links, edge-on and face-on by turns, in five iron
shades. It tiles vertically (four 8-pixel link pairs). Run from the repo root: python tools/generate-chain-texture.py
"""
from PIL import Image

DST = "OpenGLTest/assets/textures/blocks/chain.png"
# Dark to light: soot-black iron with one warm highlight from the lava below
D0, D1, D2, D3, D4 = (24, 22, 24), (44, 40, 42), (70, 64, 64), (104, 94, 90), (150, 120, 96)

# One 8-row period, drawn on columns 12..19: a face-on link (an open oval) and an edge-on link (a bar) through it
FACE = [
    "..2332..",
    ".24..31.",
    ".3....2.",
    ".3....2.",
    ".2....1.",
    ".13..21.",
    "..1221..",
    "...00...",
]
EDGE = [
    "...34...",
    "...23...",
    "...23...",
    "...12...",
    "...12...",
    "...01...",
    "........",
    "........",
]
SHADES = {"0": D0, "1": D1, "2": D2, "3": D3, "4": D4}

out = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
for y in range(32):
    face = FACE[y % 8]
    # The edge-on link hangs through the face-on one: half a period lower
    edge = EDGE[(y + 4) % 8]
    for i in range(8):
        key = edge[i] if edge[i] != "." else face[i]
        if key != ".":
            out.putpixel((12 + i, y), SHADES[key] + (255,))
out.save(DST)
