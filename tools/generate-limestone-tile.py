"""Placeholder art: blocks/limestone.png, the rock towers' pale limestone (USER_TODO.md "Limestone").

Remaps the stone tile's value pattern (so it stays seamless) onto a small pale warm-gray ramp and lays two
faint horizontal bedding seams. Run from the repo root: python tools/generate-limestone-tile.py
"""
from PIL import Image

SRC = "OpenGLTest/assets/textures/blocks/stone.png"
DST = "OpenGLTest/assets/textures/blocks/limestone.png"
# Dark to light: a pale, slightly warm gray ramp with separated steps
RAMP = [(128, 124, 114), (150, 146, 135), (170, 166, 154), (186, 182, 170), (200, 196, 184), (214, 211, 199)]
SEAMS = {9: 1, 22: 1}  # row -> ramp steps darker

stone = Image.open(SRC).convert("RGB")
w, h = stone.size
values = sorted(sum(stone.getpixel((x, y))) for y in range(h) for x in range(w))
cuts = [values[len(values) * (k + 1) // len(RAMP)] for k in range(len(RAMP) - 1)]
out = Image.new("RGBA", (w, h))
for y in range(h):
    for x in range(w):
        v = sum(stone.getpixel((x, y)))
        step = sum(1 for c in cuts if v >= c)
        # A seam wanders by a row with the column, so it never reads as a ruler line
        for row, darker in SEAMS.items():
            if y == row + ((x * 7 + row) // 11) % 2:
                step = max(0, step - darker - 1)
        out.putpixel((x, y), RAMP[step] + (255,))
out.save(DST)
