"""Placeholder art: blocks/brazier.png, the coal baskets that light the volcano dungeon (USER_TODO.md "Brazier").

A 32x32 tile: glowing coals in four fire shades behind a soot-black iron cage (a frame and two bars each way), so it
reads as a basket of embers from every side. Run from the repo root: python tools/generate-brazier-tile.py
"""
from PIL import Image

DST = "OpenGLTest/assets/textures/blocks/brazier.png"
IRON = [(20, 18, 20), (38, 34, 36), (62, 54, 54)]
COAL = [(112, 38, 22), (196, 82, 28), (242, 150, 50), (255, 216, 116)]


def h(x, y, salt):
    v = (x * 73856093) ^ (y * 19349663) ^ (salt * 83492791)
    v = (v ^ (v >> 13)) * 1274126177 & 0xFFFFFFFF
    return (v ^ (v >> 16)) & 0xFFFF


out = Image.new("RGBA", (32, 32))
for y in range(32):
    for x in range(32):
        # Coals in 4x4 lumps, each one shade with a brighter core pixel pair and a dark seam on two sides
        lx, ly = x // 4, y // 4
        shade = 1 + h(lx, ly, 1) % 3
        if (x % 4 == 3 or y % 4 == 3) and h(lx, ly, 2) % 3:
            shade = 0
        elif x % 4 in (1, 2) and y % 4 == 1 and shade < 3:
            shade += 1
        color = COAL[shade]
        # The cage: a frame two pixels wide and a bar each third, lit on its top and left edge
        frame = x < 2 or x > 29 or y < 2 or y > 29
        bar = x in (10, 11, 20, 21) or y in (10, 11, 20, 21)
        if frame or bar:
            lit = (x in (0, 10, 20) or y in (0, 10, 20)) and not (x > 29 or y > 29)
            color = IRON[2] if lit and frame else IRON[1] if lit else IRON[0]
        out.putpixel((x, y), color + (255,))
out.save(DST)
