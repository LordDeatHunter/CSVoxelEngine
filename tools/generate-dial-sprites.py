"""Draws the clock and compass item sheets: one tilted metal case, a dial, and what turns on it.

  items/clock.png    8x9 cells of 32x32: 48 hand frames (a quarter hour each, 12:00 first), then 24 sun and moon
                     disc frames (15 degrees each clockwise, the sun at the pointer first). ClockFace.cs picks one.
  items/compass.png  4x4 cells of 32x32: the needle in 16 steps clockwise, north first (Compass.HeadingFrame).

Every frame of a sheet shares one silhouette, which the held item's extruded mesh relies on (ItemMeshCache).
The brushed grain of the cases is tools/dial-src/grain.png, noise from Pixel Composer (build-grain.py beside it);
the faint mottling of the faces is tools/arcana-fx-src/vapor.png. Everything else is drawn here.

    python tools/generate-dial-sprites.py [output folder]
"""
import math
import sys
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
OUT = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT / "OpenGLTest/assets/textures/items"
GRAIN = Image.open(ROOT / "tools/dial-src/grain.png").convert("L")
VAPOR = Image.open(ROOT / "tools/arcana-fx-src/vapor.png").convert("L").crop((0, 0, 64, 64))

SIZE = 32
CX, CY = 15.5, 13.5          # the dial's center
RX, RY = 16, 14              # the rim, squashed by the tilt
DEPTH = 4                    # texels of side wall under the rim
INNER = 11.8                 # the face's radius, in texels across


def ramp(colors):
    return [tuple(int(c[i:i + 2], 16) for i in (0, 2, 4)) + (255,) for c in colors.split()]


BRASS = ramp("3a1f14 5f3718 8a5a24 b57d2e d9a24a f0c878 fbe6ac")
PEWTER = ramp("22262e 3b4149 525962 68707b a1a8b3 cdd3db eef1f4")
CREAM = ramp("7d6547 a8916a cdbb93 e6d9b6 f6eed6")
DARK_PEWTER = ramp("1a1e26 262b35 333a45 434b57 525b68")
DAY = ramp("2f5f9e 4a86c4 78b4de b4dcee")
NIGHT = ramp("14122e 221f4a 35336e 504f96")
HORIZON = ramp("f2b070 b8586a")
SUN = ramp("fff0a8 fcc94a e08a2a")
MOON = ramp("f4f2e0 d2d0dc 9c9ac0")
COPPER = ramp("7d2a0a d1701f")
INK = ramp("2e1c16 6e4630")
RED = ramp("770202 d60b0b f0605a")
STEEL = ramp("8a92a0 cdd3db f4f6f8")


def step(value, count):
    return max(0, min(count - 1, math.floor(value)))


def dial(x, y):
    """A texel on the untilted dial, from its center."""
    return x - CX, (y - CY) * RX / RY


def point(degrees, radius):
    """Where an angle (clockwise from the top) and a radius land on the tilted dial."""
    a = math.radians(degrees)
    return CX + math.sin(a) * radius, CY - math.cos(a) * radius * RY / RX


def put(image, x, y, color):
    if 0 <= x < SIZE and 0 <= y < SIZE:
        image.putpixel((x, y), color)


def cells():
    return ((x, y) for y in range(SIZE) for x in range(SIZE))


def draw_case(colors, grain):
    image = Image.new("RGBA", (SIZE, SIZE))
    for k in range(DEPTH, 0, -1):                                # the side wall, darker toward the right
        for x, y in cells():
            u, v = dial(x, y - k)
            if math.hypot(u, v) <= RX:
                streak = (GRAIN.getpixel((x * 2 % 64, k * 5 % 64)) / 255 - .5) * 1.4 * grain
                put(image, x, y, colors[max(1, min(3, math.floor(2.3 - 1.7 * u / RX + streak)))])
    for x, y in cells():                                         # the rim: an outer bevel, a flat top, an inner bevel
        u, v = dial(x, y)
        r = math.hypot(u, v)
        if not INNER <= r <= RX:
            continue
        f = (r - INNER) / (RX - INNER)
        lit = (-u * .6 - v * .8) / r
        slope = 1 if f > .55 else -1 if f < .25 else .25
        turn = math.atan2(u, -v) / (2 * math.pi) % 1
        streak = GRAIN.getpixel((int(turn * 128) % 64, int(r * 3) % 64)) / 255 - .5
        shade = max(1, step(3.5 + lit * slope * 2.1 + streak * 1.5 * grain + (.5 if .25 <= f <= .55 else 0), 7))
        put(image, x, y, colors[5 if shade == 6 and not (lit > .9 and f > .4) else shade])
    alpha = image.getchannel("A").load()
    for x, y in cells():                                         # one closed outline, heavier in the shade
        if not alpha[x, y]:
            continue
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            a, b = x + dx, y + dy
            if not (0 <= a < SIZE and 0 <= b < SIZE) or not alpha[a, b] and math.hypot(*dial(a, b)) >= INNER:
                side = (x - 15.5) * .6 + (y - 15.5) * .8
                put(image, x, y, colors[2 if side < -7 else 1 if side < 5 else 0])
                break
    return image


def mottle(x, y):
    return VAPOR.getpixel((x * 2 % 64, y * 2 % 64)) / 255 - .68


def face_cells():
    """Each texel of the face, and whether the rim's shadow falls on it."""
    for x, y in cells():
        u, v = dial(x, y)
        if math.hypot(u, v) < INNER:
            yield x, y, u, v, math.hypot(u - 1.1, v - 1.6) >= INNER - .1


def draw_face(image, colors, base):
    for x, y, u, v, shadow in face_cells():
        shade = int(base) - 2 if shadow else step(base + mottle(x, y) * .55 + (u * .6 + v * .8) / INNER * .75, len(colors))
        put(image, x, y, colors[max(0, shade)])


def draw_stamp(image, x, y, rows, colors):
    for j, row in enumerate(rows):
        for i, key in enumerate(row):
            if key in colors and math.hypot(*dial(x + i, y + j)) < INNER:
                put(image, x + i, y + j, colors[key])


def draw_over(image, body, colors):
    """Lays texels on the face over the shadow they cast, one shade down and one texel down-right."""
    down = {c: colors[max(0, i - 1)] for i, c in enumerate(colors)}
    for x, y in body:
        under = (x + 1, y + 1)
        if under not in body and image.getpixel(under) in down:
            put(image, *under, down[image.getpixel(under)])
    for (x, y), color in body.items():
        put(image, x, y, color)


# ---- the clock ----

def draw_ticks(image):
    for hour in range(12):
        x, y = (round(c) for c in point(hour * 30, 10.2))
        if hour in (0, 6):
            for a in (15, 16):
                for b in ((y, y + 1) if hour == 0 else (y,)):
                    put(image, a, b, INK[0])
        elif hour in (3, 9):
            put(image, x, 13, INK[0])
            put(image, x, 14, INK[0])
        else:
            put(image, x, y, CREAM[0])


def hand(degrees, length, width):
    x1, y1 = point(degrees, length)
    dx, dy = x1 - CX, y1 - CY
    for x, y in cells():
        t = max(0, min(1, ((x - CX) * dx + (y - CY) * dy) / (dx * dx + dy * dy)))
        if math.hypot(x - CX - t * dx, y - CY - t * dy) <= width:
            yield x, y


def clock_hands(quarter):
    image = CASE_BRASS.copy()
    draw_face(image, CREAM, 3.45)
    draw_ticks(image)
    body = dict.fromkeys(hand(quarter % 4 * 90, 9.2, .62), INK[1])
    body.update(dict.fromkeys(hand(quarter * 7.5, 6.2, 1.2), INK[0]))
    draw_over(image, body, CREAM)
    for x, y in ((15, 13), (16, 13), (15, 14), (16, 14)):
        put(image, x, y, BRASS[5] if x + y == 28 else BRASS[3])
    return image


SUN_ROWS = ["...b...", ".b...b.", "..aab..", "b.abb.b", "..bbc..", ".b...b.", "...b..."]
MOON_ROWS = [".aab..", "aab...", "ab....", "ab...b", "bbb.bc", ".cbbc."]


def clock_disc(turn):
    """The disc with the sun that many degrees clockwise of the pointer."""
    image = CASE_BRASS.copy()
    a = math.radians(turn)
    for x, y, u, v, shadow in face_cells():
        up = math.sin(a) * u - math.cos(a) * v                   # toward the sun's side
        if shadow:
            color = DAY[0] if up > 0 else NIGHT[0]
        elif up > 1:
            color = DAY[step(1.3 + mottle(x, y) * 1.6 + up / INNER * .9, 4)]
        elif up > -1.4:
            color = HORIZON[0 if up > -.2 else 1]
        else:
            color = NIGHT[step(1.9 + mottle(x, y) * 1.6 + up / INNER * .9, 4)]
        put(image, x, y, color)
    for degrees, radius in ((128, 8.4), (232, 8.8), (118, 5.4)):
        put(image, *(round(c) for c in point(turn + degrees, radius)), MOON[1])
    for degrees, radius, rows, colors in ((0, 6.4, SUN_ROWS, SUN), (180, 6.2, MOON_ROWS, MOON)):
        x, y = (round(c) for c in point(turn + degrees, radius))
        draw_stamp(image, x - len(rows[0]) // 2, y - len(rows) // 2, rows, dict(zip("abc", colors)))
    draw_stamp(image, 14, 2, [".bb.", "abba", ".bb.", ".aa."], {"a": COPPER[0], "b": COPPER[1]})
    for x in (15, 16):                                           # the pointer's top sits on the rim, not the face
        put(image, x, 2, COPPER[1])
        put(image, x, 3, COPPER[1])
    return image


# ---- the compass ----

LETTERS = {
    "N": (14, 5, ["#..#", "##.#", "#.##", "#..#"]),
    "S": (14, 19, [".###", "##..", "..##", "###."]),
    "W": (5, 12, ["#...#", "#.#.#", "#.#.#", ".#.#."]),
    "E": (23, 12, ["###", "##.", "#..", "###"]),
}


def compass(degrees):
    image = CASE_PEWTER.copy()
    draw_face(image, DARK_PEWTER, 2.5)
    for name, (x, y, rows) in LETTERS.items():
        draw_stamp(image, x, y, rows, {"#": RED[1] if name == "N" else PEWTER[4]})
    body = {}
    for half, colors in ((180, STEEL), (0, RED)):
        x1, y1 = point(degrees + half, 5.7)
        dx, dy = x1 - CX, y1 - CY
        length = math.hypot(dx, dy)
        for x, y in cells():
            along = ((x - CX) * dx + (y - CY) * dy) / length
            across = ((x - CX) * dy - (y - CY) * dx) / length
            if 0 <= along <= length + .3 and abs(across) <= 1.9 - 1.3 * along / length:
                lit = across * (-.6 * dy + .8 * dx) / length     # the facet toward the upper left catches the light
                body[x, y] = colors[0 if lit < -.05 else 2 if along < 2.4 and lit > .05 else 1]
    draw_over(image, body, DARK_PEWTER)
    for x, y in ((15, 13), (16, 13), (15, 14), (16, 14)):
        put(image, x, y, PEWTER[6] if x + y == 28 else PEWTER[4])
    return image


def save_sheet(name, frames, columns):
    shape = frames[0].getchannel("A").tobytes()
    assert all(f.getchannel("A").tobytes() == shape for f in frames), f"{name}: the frames differ in silhouette"
    sheet = Image.new("RGBA", (columns * SIZE, math.ceil(len(frames) / columns) * SIZE))
    for i, frame in enumerate(frames):
        sheet.paste(frame, (i % columns * SIZE, i // columns * SIZE))
    sheet.save(OUT / name)
    print(name, sheet.size, len(frames), "frames,", len(sheet.getcolors(1 << 16)) - 1, "colors")


CASE_BRASS = draw_case(BRASS, 1)
CASE_PEWTER = draw_case(PEWTER, .7)
save_sheet("clock.png", [clock_hands(q) for q in range(48)] + [clock_disc(t * 15) for t in range(24)], 8)
save_sheet("compass.png", [compass(k * 22.5) for k in range(16)], 4)
