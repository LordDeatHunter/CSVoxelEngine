"""Placeholder icons of the waypoints, the compass and the lists' small buttons, all 32x32 with no blends:
ui/map/waypoint.png (a map pin in grays, tinted with the waypoint's color), ui/map/death.png (a red skull),
ui/map/spawn.png (a house with a light-blue roof) and, flat white because the UI tints them, ui/icons/pencil.png,
ui/icons/cross.png, ui/icons/share.png (a speech bubble with an arrow), ui/icons/list.png (three bulleted lines) and
ui/icons/grid.png (nine squares). Light from the top left.

Deterministic. Run from the repo root: python tools/generate-waypoint-icons.py (--check compares). Replace with
hand-drawn art, then delete this script (USER_TODO.md).
"""
import io
import math
import sys
from pathlib import Path

from PIL import Image

UI = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "ui"
SIZE = 32
# Outline first, then dark to light
PIN = ((74, 74, 74), (140, 140, 140), (186, 186, 186), (226, 226, 226), (255, 255, 255))
SKULL = ((74, 12, 18), (142, 24, 30), (198, 40, 40), (234, 78, 66), (255, 138, 116))
SOCKET = (40, 6, 14)
WALL = ((62, 44, 34), (150, 116, 84), (196, 162, 118), (228, 200, 154))
ROOF = ((24, 56, 88), (52, 112, 162), (92, 166, 214), (150, 214, 248))
DOOR = ((78, 46, 28), (118, 74, 42))
WHITE = (255, 255, 255)


def blank():
    return Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))


def put(img, x, y, color):
    if 0 <= x < SIZE and 0 <= y < SIZE:
        img.putpixel((x, y), color + (255,))


def outline(img, color):
    """One texel of color around everything drawn so far, corners left open."""
    solid = [[img.getpixel((x, y))[3] > 0 for x in range(SIZE)] for y in range(SIZE)]
    for y in range(SIZE):
        for x in range(SIZE):
            if solid[y][x]:
                continue
            if any(0 <= x + dx < SIZE and 0 <= y + dy < SIZE and solid[y + dy][x + dx]
                   for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                put(img, x, y, color)


def waypoint():
    img = blank()
    cx, cy, r = 16.0, 11.5, 8.6
    for y in range(SIZE):
        for x in range(SIZE):
            px, py = x + 0.5 - cx, y + 0.5 - cy
            inside = math.hypot(px, py) <= r
            if py > 4.0:
                # The sides run straight from the round head to the point
                inside = inside or abs(px) <= (28.5 - (y + 0.5)) * 0.56 and y < 29
            if not inside or math.hypot(px, py) <= 3.1:
                continue
            t = (px * 0.75 + py) / r
            put(img, x, y, PIN[4] if t < -0.75 else PIN[3] if t < 0.05 else PIN[2] if t < 0.95 else PIN[1])
    outline(img, PIN[0])
    return img


def death():
    img = blank()
    for y in range(SIZE):
        for x in range(SIZE):
            px, py = x + 0.5 - 16.0, y + 0.5 - 13.0
            cranium = (px / 11.0) ** 2 + (py / 9.6) ** 2 <= 1.0
            jaw = abs(px) <= 6.5 and 7.0 <= py <= 14.5
            if not cranium and not jaw:
                continue
            t = (px * 0.7 + py) / 11.0
            put(img, x, y, SKULL[4] if t < -0.85 else SKULL[3] if t < -0.2 else SKULL[2] if t < 0.75 else SKULL[1])
    # Eyes, the nose and the gaps between the teeth
    for sx in (-1, 1):
        for y in range(SIZE):
            for x in range(SIZE):
                if ((x + 0.5 - 16.0 - sx * 4.9) / 2.9) ** 2 + ((y + 0.5 - 14.0) / 3.3) ** 2 <= 1.0:
                    put(img, x, y, SOCKET)
    for x, y in ((15, 18), (16, 18), (14, 20), (15, 19), (16, 19), (17, 20), (15, 20), (16, 20)):
        put(img, x, y, SOCKET)
    for x in (12, 15, 16, 19):
        for y in (24, 25, 26, 27):
            if x in (15, 16) and x == 16:
                continue
            put(img, x, y, SKULL[0])
    outline(img, SKULL[0])
    return img


def spawn():
    img = blank()
    for y in range(16, 28):
        for x in range(7, 25):
            put(img, x, y, WALL[3] if x < 11 else WALL[2] if x < 20 else WALL[1])
    for x in range(7, 25):
        put(img, x, 16, WALL[1])
    for y in range(19, 28):
        for x in range(13, 19):
            put(img, x, y, DOOR[1] if x < 16 else DOOR[0])
    for y in range(4, 16):
        half = (y - 3) * 1.12
        for x in range(SIZE):
            px = x + 0.5 - 16.0
            if abs(px) > half:
                continue
            course = (y - 4) % 4 == 3
            tone = 3 if px < -half * 0.45 else 2 if px < half * 0.4 else 1
            put(img, x, y, ROOF[max(1, tone - 1) if course else tone])
    outline(img, WALL[0])
    # The roof's outline is a dark shade of the roof
    for y in range(0, 17):
        for x in range(SIZE):
            if img.getpixel((x, y))[:3] == WALL[0] and img.getpixel((x, y))[3]:
                put(img, x, y, ROOF[0])
    return img


def segment(img, x0, y0, x1, y1, half, keep=lambda u, v: True):
    dx, dy = x1 - x0, y1 - y0
    length = math.hypot(dx, dy)
    for y in range(SIZE):
        for x in range(SIZE):
            px, py = x + 0.5 - x0, y + 0.5 - y0
            u = (px * dx + py * dy) / length
            v = (px * dy - py * dx) / length
            if 0.0 <= u <= length and abs(v) <= half and keep(u, v):
                put(img, x, y, WHITE)


def pencil():
    img = blank()
    # From the eraser down to the point: the ferrule is a gap, the wood narrows to the lead
    length = math.hypot(20.0, 20.0)
    segment(img, 27.0, 4.0, 7.0, 24.0, 4.0,
            lambda u, v: not 4.6 <= u <= 6.2 and (u < length - 7.5 or abs(v) <= (length - u) * 0.53))
    # The line it writes
    for y in (27, 28):
        for x in range(4, 28):
            put(img, x, y, WHITE)
    return img


def cross():
    img = blank()
    segment(img, 5.0, 5.0, 27.0, 27.0, 3.2)
    segment(img, 27.0, 5.0, 5.0, 27.0, 3.2)
    return img


def share():
    img = blank()
    for y in range(4, 22):
        for x in range(2, 30):
            corner = min(x - 2, 29 - x) + min(y - 4, 21 - y)
            if corner >= 2:
                put(img, x, y, WHITE)
    for y in range(22, 29):
        for x in range(7, 7 + (29 - y)):
            put(img, x, y, WHITE)
    # An arrow to the right cut out of the bubble
    clear = (0, 0, 0, 0)
    for x in range(8, 18):
        for y in (12, 13):
            img.putpixel((x, y), clear)
    for x in range(17, 24):
        for y in range(SIZE):
            if abs(y + 0.5 - 13.0) <= 23.5 - x:
                if 7 <= y <= 18:
                    img.putpixel((x, y), clear)
    return img


# Three 6 px bands with 3 px between them, shared by both view glyphs
BANDS = (4, 13, 22)


def block(img, x0, y0, width):
    for y in range(y0, y0 + 6):
        for x in range(x0, x0 + width):
            put(img, x, y, WHITE)


def list_view():
    img = blank()
    for y in BANDS:
        block(img, 4, y, 6)
        block(img, 13, y, 15)
    return img


def grid_view():
    img = blank()
    for y in BANDS:
        for x in BANDS:
            block(img, x, y, 6)
    return img


FILES = {
    "map/waypoint.png": waypoint,
    "map/death.png": death,
    "map/spawn.png": spawn,
    "icons/pencil.png": pencil,
    "icons/cross.png": cross,
    "icons/share.png": share,
    "icons/list.png": list_view,
    "icons/grid.png": grid_view,
}


def main():
    ok = True
    for name, draw in FILES.items():
        img = draw()
        png = io.BytesIO()
        img.save(png, "PNG")
        target = UI / name
        if "--check" in sys.argv:
            same = target.exists() and target.read_bytes() == png.getvalue()
            print("%s: %s" % (name, "ok" if same else "differs"))
            ok &= same
            continue
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(png.getvalue())
        print("%s: %d colors" % (name, len([c for _, c in img.getcolors() if c[3]])))
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
