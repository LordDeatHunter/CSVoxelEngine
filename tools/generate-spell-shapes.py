"""Deterministic generator of the spell shape strips: the neutral gray art the spell shapes, the jet and the
charge orbs are drawn with (ShapeStrips), which the game tints to the spell's color.

Writes OpenGLTest/assets/textures/arcana/fx/shape_<name>.png and .json for
  spike   an ice spike with two splinters at its foot, point up
  vine    a stretch of creeping stem with leaves, tiling along y (2 variants)
  arc     a stretch of lightning from the middle of the bottom edge to the middle of the top (4 flickers)
  lance   a long thin point with a breaking tail, point up
  shard   a dart, point up
  thread  a thin wavering thread, tiling along y
  patch   a ragged blot seen from above
  ice     a pane of ice
  gust    a crescent of wind, bulging up
  orb     a small orb (16 px)
  jet     a hard stream of water, tiling along y and flowing up

A strip is equal square frames side by side; the top of a frame is the way the shape points or flows. Five grays
from shade to glint, hard alpha, no lone texels. Nothing is random: every variation is a hash.

Run from the repo root:
    python -I tools/generate-spell-shapes.py
"""
import json
import math
import os

from PIL import Image

OUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures",
                       "arcana", "fx")
# shade -> glint; a tint multiplies these, so they sit high
RAMP = {1: (86, 86, 96), 2: (132, 132, 142), 3: (178, 178, 186), 4: (222, 222, 228), 5: (255, 255, 255)}
K, D, M, L, W = 1, 2, 3, 4, 5
TAU = math.tau


def hash01(*keys):
    h = 2166136261
    for key in keys:
        h = ((h ^ (int(key) & 0xFFFFFFFF)) * 16777619) & 0xFFFFFFFF
        h ^= h >> 15
        h = (h * 2246822519) & 0xFFFFFFFF
        h ^= h >> 13
    return h / 4294967296.0


def blank(n):
    return [[0] * n for _ in range(n)]


def put(frame, x, y, value, wrap=False):
    n = len(frame)
    x, y = int(x), int(y)
    if wrap:
        y %= n
    if 0 <= x < n and 0 <= y < n:
        frame[y][x] = value


def clean(frame, wrap=False):
    """Drops texels with no neighbor of any color beside them (4-connected)."""
    n = len(frame)
    out = [row[:] for row in frame]
    for y in range(n):
        for x in range(n):
            if not frame[y][x]:
                continue
            near = 0
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                xx, yy = x + dx, y + dy
                if wrap:
                    yy %= n
                if 0 <= xx < n and 0 <= yy < n and frame[yy][xx]:
                    near += 1
            if near == 0:
                out[y][x] = 0
    return out


def spike():
    n = 32
    f = blank(n)

    def one(tip_x, tip_y, base_left, base_right, ridge):
        for y in range(tip_y, n):
            t = (y - tip_y) / max(1, n - 1 - tip_y)
            left = tip_x + (base_left - tip_x) * t
            right = tip_x + (base_right - tip_x) * t
            mid = tip_x + (ridge - tip_x) * t
            for x in range(int(math.floor(left)), int(math.ceil(right)) + 1):
                if x < left - 0.5 or x > right + 0.5:
                    continue
                if x >= right - 0.8:
                    value = K
                elif x > mid + 0.5:
                    value = D if (y + x) % 7 else M
                elif x >= mid - 0.5:
                    value = W
                elif x <= left + 0.8:
                    value = M
                else:
                    value = L
                put(f, x, y, value)

    one(5, 17, 1, 10, 5)
    one(27, 20, 22, 31, 26)
    one(16, 0, 8, 25, 14)
    return [clean(f)], 0.5


def vine():
    n = 32
    frames = []
    for v in range(2):
        f = blank(n)
        sign = 1 if v == 0 else -1
        for y in range(n):
            cx = 15.5 + sign * 4.0 * math.sin(TAU * y / n)
            for x in range(n):
                d = abs(x + 0.5 - cx)
                if d < 1.0:
                    f[y][x] = M
                elif d < 2.0:
                    f[y][x] = D if x + 0.5 > cx else L
        for i, y0 in enumerate((3, 11, 19, 27)):
            side = sign * (1 if i % 2 == 0 else -1)
            cx = 15.5 + sign * 4.0 * math.sin(TAU * y0 / n)
            for dy in range(-2, 3):
                for dx in range(1, 8):
                    # A leaf: a pointed oval off the stem, leaning the way the vine creeps (up)
                    u, w = dx / 7.0, (dy + dx * 0.35) / 2.6
                    if w * w + (u - 0.5) ** 2 * 4 > 1.0:
                        continue
                    value = L if dy + dx * 0.35 < 0 else M
                    if abs(dy + dx * 0.35) < 0.5:
                        value = D
                    put(f, cx + side * (dx + 1), y0 - dy, value, wrap=True)
        frames.append(clean(f, wrap=True))
    return frames, 0.5


def arc():
    n = 32
    frames = []
    for v in range(4):
        f = blank(n)
        knots = [(15.5, n)]
        for i, y in enumerate((25, 19, 13, 7)):
            knots.append((15.5 + (hash01(v, i, 77) - 0.5) * 18.0, y))
        knots.append((15.5, 0))

        def stroke(points, core, half):
            for (x0, y0), (x1, y1) in zip(points, points[1:]):
                steps = int(max(abs(x1 - x0), abs(y1 - y0)) * 2) + 1
                for s in range(steps + 1):
                    t = s / steps
                    x, y = x0 + (x1 - x0) * t, y0 + (y1 - y0) * t
                    for dx in range(-3, 4):
                        d = abs(dx)
                        if d > half:
                            continue
                        xx, yy = int(x + dx), int(y - 0.001)
                        if not (0 <= xx < n and 0 <= yy < n):
                            continue
                        value = core if d < half else L
                        if f[yy][xx] < value:
                            f[yy][xx] = value

        stroke(knots, W, 1.5)
        # One fork off a knot, thinner, dying short of the edge
        kx, ky = knots[2 + v % 2]
        side = 1 if hash01(v, 5) < 0.5 else -1
        stroke([(kx, ky), (kx + side * 5, ky - 4), (kx + side * 7, ky - 9)], L, 0.5)
        frames.append(clean(f))
    return frames, 0.05


def lance():
    """A barbed head that fills most of the frame's width over a thick shaft, every rim hard (a deep right edge, a
    mid left one) so it reads against sky and grass alike, and a tail that tears into two strands of dashes (two
    frames, the dashes stepping back)."""
    n = 32
    frames = []
    for v in range(2):
        f = blank(n)
        for y in range(n):
            if y < 9:
                half = 0.8 + y * 1.05  # the head widens to the barbs
            elif y < 11:
                half = 10.0 - (y - 9) * 2.0  # barbs swept back, then cut in
            elif y < 13:
                half = 3.4
            elif y < 24:
                half = 3.4 - (y - 13) * 0.08
            else:
                half = 0
            for x in range(n):
                off = x + 0.5 - 16.0
                d = abs(off)
                if half > 0 and d <= half:
                    if d > half - 1.0:
                        value = K if off > 0 else M
                    elif off > 0.6:
                        value = D
                    elif d < 0.6 or (-1.6 < off < -0.6 and y < 9):
                        value = W
                    else:
                        value = L
                    f[y][x] = value
                elif y >= 24:
                    # Two strands torn off the shaft, dashes of three rows stepping back a row a frame
                    for strand in (-2, 2):
                        sx = 16 + strand + (1 if strand > 0 and y > 27 else 0) - (1 if strand < 0 and y > 27 else 0)
                        if x in (sx - 1, sx) and (y + v * 2 + (3 if strand > 0 else 0)) % 6 < 3:
                            f[y][x] = D if x == sx else M
        frames.append(clean(f))
    return frames, 0.09


def shard():
    """A broad dart: a long point to a wide shoulder over a short tail, the right half in shade with a deep rim, the
    left lit with a glint along its edge."""
    n = 32
    f = blank(n)
    for y in range(1, 31):
        half = (y - 1) * 0.8 if y <= 12 else max(1.5, 8.8 - (y - 12) * 0.42)
        for x in range(n):
            off = x + 0.5 - 16.0
            if abs(off) > half:
                continue
            if abs(off) > half - 1.1:
                value = K if off > 0 else M
            elif off > 0:
                value = D
            elif -2.2 < off < -0.6 and 4 < y < 22:
                value = W
            else:
                value = L
            f[y][x] = value
    return [clean(f)], 0.5


def thread():
    n = 32
    frames = []
    for v in range(3):
        f = blank(n)
        for y in range(n):
            cx = 16.0 + 3.0 * math.sin(TAU * (y / n + v / 3.0)) + 1.5 * math.sin(TAU * (2 * y / n - v / 3.0))
            x = int(cx)
            f[y][x] = W if (y + v * 4) % 8 < 5 else L
            f[y][x - 1 if cx - x < 0.5 else x + 1] = L
        frames.append(clean(f, wrap=True))
    return frames, 0.08


def patch():
    n = 32
    frames = []
    for v in range(2):
        f = blank(n)
        for y in range(n):
            for x in range(n):
                dx, dy = x + 0.5 - 16.0, y + 0.5 - 16.0
                r = math.hypot(dx, dy)
                a = math.atan2(dy, dx)
                edge = 13.0 + 1.0 * math.sin(a * 5 + 0.7) + 0.9 * math.sin(a * 11 + 2.1 + v * 0.9)
                if r > edge:
                    continue
                blot = math.sin(x * 0.9 + v * 1.3) + math.sin(y * 1.1 - v * 0.8) + math.sin((x + y) * 0.55)
                if r > edge - 1.2:
                    value = K
                elif blot > 1.3:
                    value = L
                elif blot < -1.2:
                    value = D
                else:
                    value = M
                f[y][x] = value
        # A few drops thrown clear of the blot
        for i in range(5):
            a = TAU * (i / 5.0 + 0.07 + v * 0.03)
            cx, cy = 16 + math.cos(a) * 14.2, 16 + math.sin(a) * 14.2
            for dx in (0, 1):
                for dy in (0, 1):
                    put(f, cx + dx, cy + dy, D)
        frames.append(clean(f))
    return frames, 0.45


def ice():
    n = 32
    f = blank(n)
    for y in range(1, 31):
        for x in range(1, 31):
            # Chamfered corners
            if min(x - 1, 30 - x) + min(y - 1, 30 - y) < 4:
                continue
            band = (x + y) % 17
            if x < 3 or y < 3:
                value = L
            elif x > 28 or y > 28:
                value = K
            elif band < 2:
                value = W
            elif band < 5:
                value = L
            elif (x - y) % 23 == 0:
                value = D
            else:
                value = M
            f[y][x] = value
    return [clean(f)], 0.5


def gust():
    n = 32
    frames = []
    for v in range(3):
        f = blank(n)
        for y in range(n):
            for x in range(n):
                dx, dy = x + 0.5 - 16.0, y + 0.5 - 30.0
                r = math.hypot(dx, dy)
                a = math.atan2(dx, -dy)  # 0 straight up
                if abs(a) > 0.62:
                    continue
                taper = 1.0 - abs(a) / 0.62
                # The front: thick in the middle, thinning to its two ends
                if abs(r - 26.0) < 0.5 + 2.0 * taper:
                    f[y][x] = W if r > 26.0 else L
                    continue
                # Streaks trailing behind it, in dashes that run along the arc
                for k, radius in enumerate((20.0, 14.5, 9.5)):
                    if abs(r - radius) > 1.0:
                        continue
                    dash = math.sin(a * (9 + k * 3) + v * TAU / 3 + k * 1.9)
                    if dash > -0.1 and taper > 0.15 + k * 0.12:
                        f[y][x] = M if k else L
        frames.append(clean(f))
    return frames, 0.07


def orb():
    n = 16
    frames = []
    for v in range(2):
        f = blank(n)
        radius = 4.6 + v * 1.0
        for y in range(n):
            for x in range(n):
                dx, dy = x + 0.5 - 8.0, y + 0.5 - 8.0
                r = math.hypot(dx, dy)
                if r > radius:
                    continue
                if r > radius - 1.1:
                    value = D
                elif math.hypot(dx + 1.5, dy + 1.5) < 1.5:
                    value = W
                elif dx + dy < 0:
                    value = L
                else:
                    value = M
                f[y][x] = value
        frames.append(f)
    return frames, 0.16


def jet():
    """A broken, moving stream: a shaded body (lit left, deep right), ripple crests that cross it and bow with the
    flow, ragged edges that notch in, holes near the rims and drops that break off beside it. Everything is laid out
    along the flow coordinate, so the strip tiles along y and slides 4 texels a frame (8 frames close the loop)."""
    n = 32
    frames = []
    # Edge offsets per 3-row band: a stream that swells and pinches in steps, not a smooth wave
    def edge(yy, side):
        band = (yy // 3) % (n // 3 + 1)
        base = 8.0 if side < 0 else 24.0
        swell = (hash01(band, 11 + side) - 0.5) * 2.6 + 0.9 * math.sin(TAU * yy / n * 2 + (0.0 if side < 0 else 2.1))
        return base + swell * (-1 if side < 0 else 1) * 0.8
    for v in range(8):
        f = blank(n)
        shift = v * 4
        for y in range(n):
            yy = (y + shift) % n
            left, right = edge(yy, -1), edge(yy, 1)
            for x in range(n):
                c = x + 0.5
                if c < left or c > right:
                    continue
                across = (c - left) / max(1.0, right - left)
                if across > 0.86:
                    value = K  # the deep rim
                elif across > 0.62:
                    value = D
                elif across < 0.14:
                    value = L  # the lit rim
                else:
                    value = M
                # Ripple crests: four per tile, each at its own height and reach, bowing up toward the middle (the
                # flow) and torn in places; a trough a step darker under each
                bow = int(round(2.5 * math.sin(math.pi * min(1.0, max(0.0, across)))))
                for k in range(4):
                    at = k * 8 + int(hash01(k, 41) * 4)
                    reach_from = 0.08 + hash01(k, 43) * 0.25
                    reach_to = 0.55 + hash01(k, 47) * 0.3
                    row = (yy + bow - at) % n
                    if not reach_from < across < reach_to:
                        continue
                    torn = hash01(x // 2, k, 49) < 0.22
                    if row == 0 and not torn:
                        value = W if across < 0.45 else L
                    elif row == 1 and not torn:
                        value = L
                    elif row == 2 and value in (M, L):
                        value = D
                # Foam flecks riding the lit half: 2x1 dashes
                for k in range(5):
                    fy = int(hash01(k, 51) * n)
                    fx = left + 2 + hash01(k, 53) * (right - left) * 0.4
                    if (yy - fy) % n == 0 and fx <= c < fx + 2:
                        value = W
                f[y][x] = value
            # Holes near the rims: 2x2 gaps where the stream breaks up
        for k in range(3):
            hy = int(hash01(k, 21) * n)
            side = -1 if k % 2 else 1
            for dy in range(2):
                yy = (hy + dy) % n
                y = (yy - shift) % n
                left, right = edge(yy, -1), edge(yy, 1)
                hx = int(left + 1.5) if side < 0 else int(right - 3.5)
                for dx in range(2):
                    put(f, hx + dx, y, 0)
        # Drops breaking off beside the stream: 2x2 blobs close to the rims, a lit texel over a mid one
        for k in range(2):
            dy0 = int(hash01(k, 31) * n)
            side = -1 if k % 2 == 0 else 1
            for dy in range(2):
                yy = (dy0 + dy) % n
                y = (yy - shift) % n
                left, right = edge(yy, -1), edge(yy, 1)
                gap = 1 + int(hash01(k, 33) * 2)
                dx0 = int(left) - gap - 2 if side < 0 else int(right) + gap
                for dx in range(2):
                    put(f, dx0 + dx, y, L if dy == 0 and dx == 0 else M)
        frames.append(clean(f, wrap=True))
    return frames, 0.04


STRIPS = {
    "spike": (spike, False), "vine": (vine, False), "arc": (arc, True), "lance": (lance, False),
    "shard": (shard, False), "thread": (thread, False), "patch": (patch, False), "ice": (ice, False),
    "gust": (gust, False), "orb": (orb, False), "jet": (jet, False),
}


def main():
    for name, (build, additive) in STRIPS.items():
        frames, seconds = build()
        n = len(frames[0])
        image = Image.new("RGBA", (n * len(frames), n), (0, 0, 0, 0))
        for i, frame in enumerate(frames):
            for y in range(n):
                for x in range(n):
                    if frame[y][x]:
                        image.putpixel((i * n + x, y), RAMP[frame[y][x]] + (255,))
        image.save(os.path.join(OUT_DIR, f"shape_{name}.png"))
        info = {"frameSize": n, "frames": len(frames), "secondsPerFrame": seconds, "loop": True,
                "blend": "additive" if additive else "alpha"}
        with open(os.path.join(OUT_DIR, f"shape_{name}.json"), "w", newline="\r\n") as out:
            out.write(json.dumps(info, indent=2) + "\n")
        print(f"shape_{name}: {len(frames)} x {n}")


if __name__ == "__main__":
    main()
