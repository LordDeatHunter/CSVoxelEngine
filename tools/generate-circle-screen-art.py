"""Deterministic generator of the circle screen's placeholder art: the spell table seen from above, which the screen
that opens from a spell table draws its orbs, arcs and text over (Rendering/Overlays/CircleScreenRenderer.cs, laid out
by UI/Circle/CircleScreenLayout.cs, whose texel numbers this file repeats).

Writes, under OpenGLTest/assets/textures/arcana/circle:
  table.png    608x344  the table: the orb tray on the left, the inlaid circle with its heart and four ring wells in
                        the middle, the slot rail under it and the pinned note page on the right
  slot.png     58x60    one plaque of the slot rail (the screen draws one per spell slot of the staff), for up to four
  slot_medium.png 40x60 the same for a staff of five or six slots
  slot_narrow.png 30x60 the same for seven or eight, its round well a square one
  closed.png   44x44    the brass shutter over a ring well the held staff cannot open

The slate, brass and teal are the spell table's own colors (textures/blocks/spell_dial.png), the page and its ink
the Codex Arcana's (textures/items/codex_arcana.png), so the screen is that table and that book. No randomness and no image
library: re-running reproduces every file byte for byte. Run from the repo root:
    python -I tools/generate-circle-screen-art.py           (writes the files)
    python -I tools/generate-circle-screen-art.py --check   (exit 1 if any file differs)
"""
import math
import os
import struct
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "OpenGLTest", "assets", "textures", "arcana", "circle")

# ---- palette ---------------------------------------------------------------------------------------------

SLATE = [(34, 36, 49), (48, 51, 71), (65, 70, 91), (81, 89, 116), (115, 122, 146)]
BRASS = [(101, 70, 46), (158, 120, 82), (177, 141, 93), (202, 168, 117)]
TEAL = [(52, 87, 97), (73, 119, 124), (98, 149, 145), (141, 190, 180)]
PAGE_DARK = (0xC2, 0xBC, 0xAB)
PAGE_LIGHT = (0xE0, 0xD6, 0xBA)
INK = (0x44, 0x29, 0x23)
INK_FADED = (0x8A, 0x4E, 0x3A)
CLEAR = (0, 0, 0, 0)

# ---- layout (CircleScreenLayout's texels) ------------------------------------------------------------------

W, H = 608, 344
PACK_LEFT, PACK_TOP, PACK_CELL, PACK_COLUMNS = 14, 34, 36, 4
BASE_ASPECTS, FUSED_ASPECTS, FUSED_GAP = 17, 10, 14
CX, CY, RING = 304, 128, 78
DISC = 112
HEART_WELL, PLACE_WELL = 24, 22
NOTE = (440, 8, 160, 328)
RAIL = (170, 250, 268, 88)
BUTTON_RULE = 296


def hash2(a, b, seed=0):
    v = (a * 374761393 + b * 668265263 + seed * 2246822519) & 0xFFFFFFFF
    v = ((v ^ (v >> 13)) * 1274126177) & 0xFFFFFFFF
    return v ^ (v >> 16)


class Canvas:
    def __init__(self, width, height, fill=CLEAR):
        self.w, self.h = width, height
        self.px = [[fill] * width for _ in range(height)]

    def set(self, x, y, color):
        if 0 <= x < self.w and 0 <= y < self.h:
            self.px[y][x] = color if len(color) == 4 else color + (255,)

    def get(self, x, y):
        return self.px[y][x]

    def rect(self, x, y, w, h, color):
        for yy in range(y, y + h):
            for xx in range(x, x + w):
                self.set(xx, yy, color)

    def png(self):
        def chunk(tag, data):
            body = tag + data
            return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

        rows = b"".join(b"\x00" + b"".join(bytes(p) for p in row) for row in self.px)
        return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", self.w, self.h, 8, 6, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))


def flecked(c, x0, y0, w, h, base, dark, light, seed, inside=None):
    """Fills a region with `base` broken by short two- and three-texel flecks of its neighbors, never a lone texel."""
    for y in range(y0, y0 + h):
        for x in range(x0, x0 + w):
            if inside is None or inside(x, y):
                c.set(x, y, base)
    for y in range(y0, y0 + h):
        for x in range(x0, x0 + w):
            v = hash2(x, y, seed)
            if v % 61 != 0:
                continue
            color = light if (v >> 8) % 3 else dark
            length = 2 + (v >> 12) % 2
            for i in range(length):
                if x + i < x0 + w and (inside is None or inside(x + i, y)):
                    c.set(x + i, y, color)
            if (v >> 16) % 3 == 0 and y + 1 < y0 + h and (inside is None or inside(x, y + 1)):
                c.set(x, y + 1, color)


def lit(nx, ny):
    """How far a rim's outward normal faces the light from the upper left: 3 (bright) down to 0."""
    d = -(nx * 0.6 + ny * 0.8)
    return 3 if d > 0.45 else 2 if d > -0.1 else 1 if d > -0.65 else 0


def ring(c, cx, cy, r_in, r_out, ramp, sunken=False):
    """A band between two radii shaded round its turn; a sunken one is lit on the far side."""
    for y in range(int(cy - r_out) - 1, int(cy + r_out) + 2):
        for x in range(int(cx - r_out) - 1, int(cx + r_out) + 2):
            dx, dy = x + 0.5 - cx, y + 0.5 - cy
            d = math.hypot(dx, dy)
            if r_in <= d < r_out:
                level = lit(dx / d, dy / d)
                c.set(x, y, ramp[3 - level if sunken else level])


def disc(c, cx, cy, r, color):
    for y in range(int(cy - r) - 1, int(cy + r) + 2):
        for x in range(int(cx - r) - 1, int(cx + r) + 2):
            if math.hypot(x + 0.5 - cx, y + 0.5 - cy) < r:
                c.set(x, y, color)


def well(c, cx, cy, r, seed):
    """A round recess: a brass lip, a dark floor with a shadow under its upper left edge."""
    ring(c, cx, cy, r - 3, r, BRASS)
    inside = lambda x, y: math.hypot(x + 0.5 - cx, y + 0.5 - cy) < r - 3
    flecked(c, cx - r, cy - r, 2 * r, 2 * r, SLATE[0], SLATE[0], SLATE[1], seed, inside)
    for y in range(cy - r, cy + r):
        for x in range(cx - r, cx + r):
            dx, dy = x + 0.5 - cx, y + 0.5 - cy
            d = math.hypot(dx, dy)
            # The lip's lower right inner edge catches the light
            if r - 5 <= d < r - 3 and lit(dx / d, dy / d) == 0:
                c.set(x, y, SLATE[2])


def slab(c):
    """The table top: slate flags in a running bond, each lit along its top and left and dark in its seams."""
    flecked(c, 0, 0, W, H, SLATE[2], SLATE[1], SLATE[3], 11)
    course = 43
    for row in range(-1, H // course + 2):
        top = row * course + (hash2(row, 3, 5) % 7)
        shift = (row % 2) * 38 + hash2(row, 9, 5) % 17
        for x in range(W):
            c.set(x, top, SLATE[1])
            c.set(x, top + 1, SLATE[3])
        for col in range(-1, W // 76 + 2):
            left = col * 76 + shift + hash2(row, col, 7) % 15
            for y in range(top + 1, top + course + 8):
                next_top = (row + 1) * course + (hash2(row + 1, 3, 5) % 7)
                if y >= next_top:
                    break
                c.set(left, y, SLATE[1])
                c.set(left + 1, y, SLATE[3])


def frame(c):
    """The brass band round the table's edge, lit from the upper left, with a rivet at every corner."""
    for i, (a, b) in enumerate([(SLATE[0], SLATE[0]), (BRASS[3], BRASS[1]), (BRASS[2], BRASS[1]), (BRASS[1], BRASS[0])]):
        for x in range(i, W - i):
            c.set(x, i, a)
            c.set(x, H - 1 - i, b)
        for y in range(i, H - i):
            c.set(i, y, a)
            c.set(W - 1 - i, y, b)
    for y in range(4, H - 4):
        c.set(4, y, SLATE[0])
        c.set(W - 5, y, SLATE[0])
    for x in range(4, W - 4):
        c.set(x, 4, SLATE[0])
        c.set(x, H - 5, SLATE[0])
    # The corners are cut, so the table is not a hard rectangle
    for cx, cy in ((0, 0), (W - 1, 0), (0, H - 1), (W - 1, H - 1)):
        sx, sy = (1 if cx == 0 else -1), (1 if cy == 0 else -1)
        for i in range(3):
            for j in range(3 - i):
                c.set(cx + sx * i, cy + sy * j, CLEAR)


def sunken_panel(c, x, y, w, h, seed):
    """A recessed field: dark slate inside a brass line, shadowed along its top and left."""
    c.rect(x, y, w, h, BRASS[1])
    for i in range(w):
        c.set(x + i, y, BRASS[0])
        c.set(x + i, y + h - 1, BRASS[2])
    for j in range(h):
        c.set(x, y + j, BRASS[0])
        c.set(x + w - 1, y + j, BRASS[2])
    flecked(c, x + 1, y + 1, w - 2, h - 2, SLATE[1], SLATE[0], SLATE[2], seed)
    c.rect(x + 1, y + 1, w - 2, 2, SLATE[0])
    c.rect(x + 1, y + 1, 2, h - 2, SLATE[0])


def tray(c):
    """The orb tray: a recessed field with a well per aspect, the fused ones under an engraved rule."""
    sunken_panel(c, 8, 8, 156, 328, 21)
    fused_top = PACK_TOP + ((BASE_ASPECTS + PACK_COLUMNS - 1) // PACK_COLUMNS) * PACK_CELL + FUSED_GAP
    for x in range(14, 158, 1):
        c.set(x, 30, BRASS[0] if (x // 3) % 2 else BRASS[1])
        c.set(x, fused_top - 7, BRASS[0] if (x // 3) % 2 else BRASS[1])
    for index in range(BASE_ASPECTS + FUSED_ASPECTS):
        fused = index >= BASE_ASPECTS
        local = index - BASE_ASPECTS if fused else index
        top = fused_top if fused else PACK_TOP
        cx = PACK_LEFT + (local % PACK_COLUMNS) * PACK_CELL + PACK_CELL // 2
        cy = top + (local // PACK_COLUMNS) * PACK_CELL + PACK_CELL // 2
        ring(c, cx, cy, 15, 17, [SLATE[0], SLATE[0], SLATE[2], SLATE[3]], sunken=True)
        disc(c, cx, cy, 15, SLATE[0])


def circle(c):
    """The inlaid circle: a dark disc in a brass hoop, a ring of ticks, the track the ring wells sit on, the spokes to
    the heart, and the five wells."""
    inside = lambda x, y: math.hypot(x + 0.5 - CX, y + 0.5 - CY) < DISC
    flecked(c, CX - DISC, CY - DISC, 2 * DISC, 2 * DISC, SLATE[1], SLATE[0], SLATE[2], 31, inside)
    ring(c, CX, CY, DISC - 4, DISC, BRASS)
    ring(c, CX, CY, DISC, DISC + 1, [SLATE[0]] * 4)
    ring(c, CX, CY, DISC - 9, DISC - 8, [BRASS[0], BRASS[0], BRASS[1], BRASS[1]])
    # Ticks: a long one every fifteen degrees, a short one between, a teal stud at every quarter's middle
    for i in range(48):
        angle = i * math.tau / 48
        dx, dy = math.sin(angle), -math.cos(angle)
        long = i % 2 == 0
        for r in range(92 if long else 96, 101):
            x, y = int(CX + dx * r), int(CY + dy * r)
            c.set(x, y, SLATE[3] if long else SLATE[2])
            if long:
                c.set(x + 1, y, SLATE[0])
    # The track the ring places sit on: a groove, lit along its outer lower right lip
    ring(c, CX, CY, RING - 3, RING + 3, [SLATE[0]] * 4)
    ring(c, CX, CY, RING + 3, RING + 4, [SLATE[1], SLATE[1], SLATE[2], SLATE[3]], sunken=True)
    ring(c, CX, CY, RING - 4, RING - 3, [SLATE[3], SLATE[2], SLATE[1], SLATE[1]], sunken=True)
    # The spokes from the heart out to each ring well
    for dx, dy in ((0, -1), (1, 0), (0, 1), (-1, 0)):
        for r in range(HEART_WELL, RING - PLACE_WELL + 1):
            for side in (-1, 0, 1):
                c.set(CX + dx * r + dy * side, CY + dy * r + dx * side, SLATE[0])
            c.set(CX + dx * r + dy * 2 + (1 if dx == 0 else 0) * 0, CY + dy * r + dx * 2, SLATE[2])
    # A teal stud on the track between each two ring places, where a fusion shows
    for i in range(4):
        angle = (i + 0.5) * math.tau / 4
        sx, sy = int(CX + math.sin(angle) * RING), int(CY - math.cos(angle) * RING)
        for j, row in enumerate(("..1..", ".123.", "12321", ".121.", "..0..")):
            for k, ch in enumerate(row):
                if ch != ".":
                    c.set(sx - 2 + k, sy - 2 + j, TEAL[int(ch)])
    well(c, CX, CY, HEART_WELL, 41)
    # The heart's well has a second, inner hoop
    ring(c, CX, CY, HEART_WELL - 7, HEART_WELL - 6, [TEAL[0], TEAL[0], TEAL[1], TEAL[1]])
    for i, (dx, dy) in enumerate(((0, -1), (1, 0), (0, 1), (-1, 0))):
        well(c, CX + dx * RING, CY + dy * RING, PLACE_WELL, 43 + i)


def rail(c):
    """The slot rail under the circle: a recessed shelf the slot plaques stand on."""
    x, y, w, h = RAIL
    sunken_panel(c, x, y, w, h, 51)
    for i in range(x + 6, x + w - 6):
        c.set(i, y + h - 24, BRASS[0] if (i // 3) % 2 else BRASS[1])


def note(c):
    """The note page: a sheet of the Codex Arcana's paper pinned to the table, its lower right corner turned up."""
    x, y, w, h = NOTE
    # Its shadow on the slate, down and to the right
    c.rect(x + 3, y + 3, w, h, SLATE[1])
    c.rect(x, y, w, h, PAGE_LIGHT)
    for yy in range(y, y + h):
        for xx in range(x, x + w):
            v = hash2(xx, yy, 61)
            if v % 211 == 0:
                for i in range(3 + (v >> 9) % 3):
                    if xx + i < x + w - 2:
                        c.set(xx + i, yy, PAGE_DARK)
    c.rect(x, y + h - 3, w, 3, PAGE_DARK)
    c.rect(x + w - 3, y, 3, h, PAGE_DARK)
    for i in range(w):
        c.set(x + i, y, INK)
        c.set(x + i, y + h - 1, INK)
    for j in range(h):
        c.set(x, y + j, INK)
        c.set(x + w - 1, y + j, INK)
    # The turned corner
    fold = 14
    for j in range(fold):
        for i in range(fold - j):
            c.set(x + w - 1 - i, y + h - 1 - j, SLATE[1] if i + j < fold - 12 else SLATE[2])
    for j in range(fold):
        i = fold - 1 - j
        c.set(x + w - 1 - i, y + h - 1 - j, INK)
        for k in range(1, min(i, j) + 1):
            c.set(x + w - 1 - i - k + 0, y + h - 1 - j - 0, PAGE_DARK) if k <= 2 else None
    for i in range(fold):
        c.set(x + w - 1 - fold, y + h - 1 - i, INK) if i < 1 else None
    # A dashed rule over the buttons
    for i in range(x + 10, x + w - 10):
        if (i // 4) % 2 == 0:
            c.set(i, BUTTON_RULE, INK_FADED)
    # Two brass pins
    for px in (x + 9, x + w - 14):
        for j, row in enumerate((".000.", "03320", "03210", "02110", ".000.")):
            for k, ch in enumerate(row):
                if ch != ".":
                    c.set(px + k, y + 5 + j, BRASS[int(ch)] if ch != "0" else INK)


def table():
    c = Canvas(W, H)
    slab(c)
    tray(c)
    circle(c)
    rail(c)
    note(c)
    frame(c)
    return c


def slot(w):
    """A slot plaque: a brass-edged tile with a well for the spell's heart and a tab for its number. The narrowest has no
    room for a round well, so its whole upper field is sunk."""
    h = 60
    c = Canvas(w, h)
    c.rect(0, 0, w, h, SLATE[0])
    for i in range(1, 3):
        for x in range(i, w - i):
            c.set(x, i, BRASS[3] if i == 1 else BRASS[2])
            c.set(x, h - 1 - i, BRASS[1] if i == 2 else BRASS[0])
        for y in range(i, h - i):
            c.set(i, y, BRASS[3] if i == 1 else BRASS[2])
            c.set(w - 1 - i, y, BRASS[1] if i == 2 else BRASS[0])
    flecked(c, 3, 3, w - 6, h - 6, SLATE[1], SLATE[0], SLATE[2], 71)
    if w >= 40:
        r = min(19, w // 2 - 3)
        ring(c, w // 2, 24, r - 2, r, [SLATE[0], SLATE[0], SLATE[2], SLATE[3]], sunken=True)
        disc(c, w // 2, 24, r - 2, SLATE[0])
    else:
        c.rect(3, 9, w - 6, 30, SLATE[0])
        c.rect(3, 39, w - 6, 1, SLATE[3])
        c.rect(w - 4, 9, 1, 30, SLATE[2])
    c.rect(3, h - 17, w - 6, 1, BRASS[0])
    for cx, cy in ((0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1)):
        c.set(cx, cy, CLEAR)
    return c


def closed():
    """The shutter over a ring well a staff cannot open: a brass lid in four leaves, riveted at its middle."""
    size = 44
    c = Canvas(size, size)
    m = size // 2
    disc(c, m, m, 21, BRASS[1])
    for y in range(size):
        for x in range(size):
            dx, dy = x + 0.5 - m, y + 0.5 - m
            d = math.hypot(dx, dy)
            if d >= 19 or d < 5:
                continue
            # Each leaf is lighter toward the upper left, and the seams between the leaves are dark
            if abs(dx) < 1 or abs(dy) < 1:
                c.set(x, y, BRASS[0])
            elif abs(dx - 1.5) < 0.6 or abs(dy - 1.5) < 0.6:
                c.set(x, y, BRASS[2])
            else:
                c.set(x, y, BRASS[2] if (dx < 0 and dy < 0) else BRASS[1])
    ring(c, m, m, 19, 21, BRASS)
    ring(c, m, m, 21, 22, [INK] * 4)
    ring(c, m, m, 3, 5, BRASS)
    disc(c, m, m, 3, SLATE[0])
    # A bar across the lid: closed
    for x in range(m - 12, m + 13):
        c.set(x, m + 9, BRASS[0])
        c.set(x, m + 10, BRASS[3])
        c.set(x, m + 11, BRASS[0])
    return c


def main():
    check = "--check" in sys.argv
    differs = False
    for name, canvas in (("table.png", table()), ("slot.png", slot(58)), ("slot_medium.png", slot(40)),
                         ("slot_narrow.png", slot(30)), ("closed.png", closed())):
        path = os.path.join(OUT, name)
        data = canvas.png()
        if check:
            same = os.path.exists(path) and open(path, "rb").read() == data
            print(("same    " if same else "DIFFERS ") + path)
            differs |= not same
        else:
            os.makedirs(OUT, exist_ok=True)
            with open(path, "wb") as f:
                f.write(data)
            print("wrote " + path)
    sys.exit(1 if differs else 0)


if __name__ == "__main__":
    main()
