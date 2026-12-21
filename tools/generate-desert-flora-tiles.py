"""Placeholder 32x32 desert tiles: red sand, barrel cactus, agave, desert shrub, three wildflowers, dry grass.
Limited palettes (4-8 shades per hue), crisp pixels, no blends."""
import random, math, sys
from PIL import Image

# Run from the repo root: python tools/generate-desert-flora-tiles.py
OUT = sys.argv[1] if len(sys.argv) > 1 else "OpenGLTest/assets/textures/blocks"
N = 32

def hexc(h):
    h = h.lstrip('#'); return tuple(int(h[i:i+2], 16) for i in (0, 2, 4)) + (255,)

def canvas(): return Image.new('RGBA', (N, N), (0, 0, 0, 0))

def put(im, x, y, c):
    if 0 <= x < N and 0 <= y < N: im.putpixel((x, y), c)

def save(im, name): im.save(f"{OUT}/{name}.png")

# ---------------- red sand: clustered grains, calm so the ripples read ----------------
def red_sand():
    pal = [hexc(c) for c in ("8f3f22", "a64c28", "b85a2f", "c76a38", "d47e47", "e09358")]
    rnd = random.Random(7)
    im = Image.new('RGBA', (N, N))
    # Base: mid shades in small blobs (tileable via wrap)
    base = [[2 if rnd.random() < 0.55 else 3 for _ in range(N)] for _ in range(N)]
    for _ in range(70):
        cx, cy = rnd.randrange(N), rnd.randrange(N)
        s = rnd.choice([1, 2, 4])
        for dx, dy in [(0, 0), (1, 0), (0, 1), (1, 1)][:rnd.choice([1, 2, 3, 4])]:
            base[(cy + dy) % N][(cx + dx) % N] = s
    for _ in range(26):
        cx, cy = rnd.randrange(N), rnd.randrange(N)
        base[cy][cx] = rnd.choice([0, 5])
        if base[cy][cx] == 5: base[cy][(cx + 1) % N] = 4
    for y in range(N):
        for x in range(N):
            im.putpixel((x, y), pal[base[y][x]])
    save(im, "red_sand")

# ---------------- barrel cactus: ribbed side, flower-ringed top ----------------
GREEN = [hexc(c) for c in ("293e30", "395539", "517045", "68824d", "819b59", "a1b570")]
SPINE = [hexc(c) for c in ("8a6a3a", "c9a865", "e8d39a")]
def barrel_side():
    im = Image.new('RGBA', (N, N))
    for y in range(N):
        for x in range(N):
            r = x % 4  # rib: 0 groove, 1 rising, 2 ridge, 3 falling
            shade = [1, 3, 4, 2][r]
            if r == 2 and (y + 3 * (x // 4)) % 7 == 0: shade = 5
            im.putpixel((x, y), GREEN[shade])
    # Areoles with spines on the ridges
    for col in range(0, N, 4):
        for y0 in range(2 + (col // 4) % 2 * 4, N, 8):
            x = col + 2
            put(im, x, y0, SPINE[2]); put(im, x, y0 + 1, SPINE[0]); put(im, x + 1, y0 - 1, SPINE[1])
    save(im, "barrel_cactus_side")

def barrel_top():
    im = Image.new('RGBA', (N, N))
    c = 15.5
    for y in range(N):
        for x in range(N):
            dx, dy = x - c, y - c
            ang = math.atan2(dy, dx)
            rib = (ang / (2 * math.pi) * 20) % 1.0
            shade = 4 if rib < 0.25 else 3 if rib < 0.5 else 2 if rib < 0.75 else 1
            d = math.hypot(dx, dy)
            if d > 13: shade = max(1, shade - 1)
            im.putpixel((x, y), GREEN[shade])
    # Crown of yellow flowers around the center
    YEL = [hexc(c) for c in ("b8651a", "e39a24", "f5c842", "fbe582")]
    for k in range(9):
        a = k / 9 * 2 * math.pi
        fx, fy = int(round(c + 6 * math.cos(a))), int(round(c + 6 * math.sin(a)))
        for dx, dy, s in [(0, 0, 0), (1, 0, 2), (-1, 0, 2), (0, 1, 2), (0, -1, 3), (1, 1, 1), (-1, -1, 3)]:
            put(im, fx + dx, fy + dy, YEL[s])
    for dx in range(-2, 2):
        for dy in range(-2, 2):
            put(im, int(c) + dx, int(c) + dy, SPINE[1] if (dx + dy) % 2 else SPINE[2])
    save(im, "barrel_cactus_top")

# ---------------- agave: fan of thick pointed leaves ----------------
def leaf(im, x0, y0, ang, length, width, pal, tip):
    # pal: [dark edge, body, light midrib]
    for i in range(length):
        t = i / length
        w = width * (1 - t) ** 0.8
        cx = x0 + math.cos(ang) * i
        cy = y0 - math.sin(ang) * i
        nx, ny = -math.sin(ang), -math.cos(ang)
        steps = max(1, int(w * 2) + 1)
        for s in range(-steps, steps + 1):
            o = s / 2
            if abs(o) > w: continue
            px, py = int(round(cx + nx * o)), int(round(cy + ny * o))
            edge = abs(o) > w - 0.9
            col = pal[0] if edge else (pal[2] if abs(o) < 0.6 else pal[1])
            put(im, px, py, col)
        if i == length - 1:
            put(im, int(round(cx)), int(round(cy)), tip)

def agave():
    im = canvas()
    BLUE = [hexc(c) for c in ("34514b", "517769", "719b86", "9bb6a1")]
    tip = hexc("5a3a20")
    leaves = [(90, 26, 3.6), (66, 24, 3.4), (114, 24, 3.4), (40, 19, 3.2), (140, 19, 3.2),
              (18, 13, 2.8), (162, 13, 2.8), (80, 15, 3.0), (101, 14, 3.0)]
    order = sorted(leaves, key=lambda l: -abs(l[0] - 90))
    for a, ln, w in order:
        front = abs(a - 90) < 15 and ln < 20
        pal = [BLUE[0], BLUE[2] if front else BLUE[1], BLUE[3] if front else BLUE[2]]
        leaf(im, 15.5, 31, math.radians(a), ln, w, pal, tip)
    save(im, "agave")

# ---------------- desert shrub: rounded olive bush on twigs ----------------
def shrub():
    im = canvas()
    OL = [hexc(c) for c in ("343c24", "485535", "626e40", "7d884f", "96a261")]
    TW = [hexc(c) for c in ("4a3524", "6b4e33")]
    YEL = hexc("d6ac62")
    rnd = random.Random(11)
    # twigs
    for x0, x1 in [(15, 9), (16, 22), (15, 15), (16, 12), (15, 19)]:
        for y in range(31, 21, -1):
            t = (31 - y) / 10
            put(im, int(round(x0 + (x1 - x0) * t)), y, TW[(y + x0) % 2])
    # foliage: overlapping lumps, lit from top-left
    lumps = [(9, 17, 6), (16, 13, 7), (23, 17, 6), (13, 21, 5), (20, 21, 5), (16, 9, 4)]
    for cx, cy, r in lumps:
        for y in range(cy - r, cy + r + 1):
            for x in range(cx - r, cx + r + 1):
                d = math.hypot(x - cx, (y - cy) * 1.1)
                if d > r - (0.6 if rnd.random() < 0.35 else 0): continue
                lit = (cx - x) + (cy - y)
                s = 4 if lit > r * 0.9 else 3 if lit > 0 else 2 if lit > -r * 0.8 else 1
                if d > r - 1.2: s = max(0, s - 1)
                put(im, x, y, OL[s])
    for _ in range(9):
        x, y = rnd.randrange(6, 27), rnd.randrange(6, 22)
        if im.getpixel((x, y))[3]: put(im, x, y, YEL)
    save(im, "desert_shrub")

# ---------------- wildflowers ----------------
STEM = [hexc(c) for c in ("2f4a22", "4a6b2e", "6a8c3c")]
def stalk(im, x, top, bottom=31, sway=0):
    for y in range(bottom, top - 1, -1):
        t = (bottom - y) / max(1, bottom - top)
        put(im, int(round(x + sway * t * t)), y, STEM[1] if y % 3 else STEM[0])
    return int(round(x + sway))

def globemallow():  # orange cup flowers on leafy wands
    im = canvas()
    OR = [hexc(c) for c in ("9c3214", "d25a1e", "f07f2c", "ffaa5a")]
    LEAF = [hexc(c) for c in ("5d7a52", "86a37a")]  # gray-green felt leaves
    for x, top, sw in [(9, 9, -3), (15, 5, 0), (21, 8, 3), (12, 15, -1), (19, 14, 1)]:
        tx = stalk(im, x, top, sway=sw)
        for y in range(top + 2, 31, 4):
            t = (31 - y) / max(1, 31 - top)
            sx = int(round(x + sw * t * t))
            put(im, sx - 1, y, LEAF[0]); put(im, sx + 1, y - 1, LEAF[1])
        for y in range(top, top + 7, 3):
            t = (31 - y) / max(1, 31 - top)
            fx = int(round(x + sw * t * t))
            for dx, dy, s in [(0, 0, 0), (-1, 0, 2), (1, 0, 2), (0, -1, 3), (-1, -1, 1), (1, -1, 2), (0, 1, 1)]:
                put(im, fx + dx, y + dy, OR[s])
    save(im, "globemallow")

def lupine():  # blue flower spikes
    im = canvas()
    BL = [hexc(c) for c in ("27306e", "3a4fb0", "5d7ee0", "9db6f5")]
    LEAF = [hexc(c) for c in ("2f5a2a", "4c8040")]
    for x, top, sw in [(8, 8, -2), (14, 4, 0), (20, 7, 1), (25, 12, 2), (11, 13, -1)]:
        stalk(im, x, top, sway=sw)
        spike = 10
        for i in range(spike):
            y = top + i
            t = (31 - y) / max(1, 31 - top)
            fx = int(round(x + sw * t * t))
            w = 0 if i < 2 else 1
            for dx in range(-w, w + 1):
                s = 3 if (i + dx) % 3 == 0 and dx <= 0 else 2 if dx <= 0 else 1
                if i == 0: s = 3
                put(im, fx + dx, y, BL[s])
            if i % 3 == 2: put(im, fx + w + 1 if w else fx + 1, y, BL[0])
        # palmate leaves near the ground
        ly = 27
        for dx in (-2, -1, 1, 2):
            put(im, x + dx, ly + abs(dx) // 2, LEAF[1 if dx < 0 else 0])
    save(im, "lupine")

def marigold():  # yellow daisies on gray stems
    im = canvas()
    YE = [hexc(c) for c in ("a0700e", "e0b21c", "f7d43a", "fff08a")]
    CEN = hexc("b8701a")
    for x, top, sw in [(8, 10, -2), (16, 6, 0), (24, 11, 2), (12, 16, -1), (21, 17, 1)]:
        fx = stalk(im, x, top + 2, sway=sw)
        cy = top
        for dx, dy, s in [(-2, 0, 1), (2, 0, 2), (0, -2, 3), (0, 2, 1), (-1, -1, 3), (1, -1, 3), (-1, 1, 2), (1, 1, 2),
                          (-2, -1, 2), (2, 1, 1), (-1, 0, 2), (1, 0, 2), (0, -1, 3), (0, 1, 2)]:
            put(im, fx + dx, cy + dy, YE[s])
        put(im, fx, cy, CEN)
        put(im, fx - 1, cy + 4, STEM[2]); put(im, fx + 1, cy + 7, STEM[2])
    save(im, "desert_marigold")

def dry_grass():
    im = canvas()
    GO = [hexc(c) for c in ("7a5a2a", "a07a3a", "c49a4e", "dcbb6e", "eed596")]
    rnd = random.Random(5)
    blades = []
    for i in range(16):
        x = 5 + i * 1.5 + rnd.uniform(-0.6, 0.6)
        h = rnd.randint(12, 26)
        lean = rnd.uniform(-5, 5) + (x - 16) * 0.35
        blades.append((x, h, lean))
    blades.sort(key=lambda b: b[1])
    for x, h, lean in blades:
        for i in range(h):
            t = i / h
            px = int(round(x + lean * t * t))
            y = 31 - i
            s = 1 if t < 0.25 else 2 if t < 0.55 else 3 if t < 0.85 else 4
            if (px + i) % 7 == 0: s = max(0, s - 1)
            put(im, px, y, GO[s])
        # a seed head on the taller blades
        if h > 20:
            tx = int(round(x + lean)); ty = 31 - h
            put(im, tx, ty, GO[4]); put(im, tx + (1 if lean > 0 else -1), ty + 1, GO[3])
    save(im, "dry_grass")

red_sand(); barrel_side(); barrel_top(); agave(); shrub(); globemallow(); lupine(); marigold(); dry_grass()
print("ok")
