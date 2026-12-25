"""The Lost Garden's carved stone and the moss on it, shared by its tile and model generators. Writes nothing.

One cool ramp, wide enough that torchlight leaves it stone and not wood. A tile is carved as a height map and shaded from
it (Relief): lit where it faces the upper left, dark where it turns away or lies in a hollow.
"""
import math

N = 32


def ramp(hexes):
    return [tuple(bytes.fromhex(h)) + (255,) for h in hexes.split()]


STONE = ramp("1d252b 303d42 48585b 64777a 84968f a6b5a4 c6cfb6")
MOSS = ramp("263f32 31553a 57803d 719844 91ae54")  # the bush of garden_greens.py


def rnd(*key):
    """A fixed 0..1 value per integer key."""
    h = 2166136261
    for k in key:
        h = ((h ^ (int(k) & 0xFFFFFFFF)) * 16777619) & 0xFFFFFFFF
        h ^= h >> 13
    h = (h * 0x5BD1E995) & 0xFFFFFFFF
    return ((h ^ (h >> 15)) & 0xFFFFFF) / 0x1000000


def noise(point, seed=0, wrap=0):
    """Smooth 0..1 noise with a feature a unit, of a point of any dimension; wrap repeats it every so many units."""
    cell = [math.floor(c) for c in point]
    part = [c - f for c, f in zip(point, cell)]
    part = [p * p * (3 - 2 * p) for p in part]
    total = 0.0
    for corner in range(1 << len(cell)):
        weight, key = 1.0, []
        for axis, base in enumerate(cell):
            bit = corner >> axis & 1
            weight *= part[axis] if bit else 1 - part[axis]
            key.append((base + bit) % wrap if wrap else base + bit)
        total += weight * rnd(seed, *key)
    return total


def shade(colors, tone):
    return colors[max(0, min(len(colors) - 1, math.floor(tone + 0.5)))]


class Relief:
    """A carved tile: a height for every texel, colors laid over the stone, and moss."""

    def __init__(self, seed, rough=1.0, wraps=True):
        """Weathered stone: broad worn hollows with small chips in them."""
        self.seed, self.wraps, self.ink, self.extra = seed, wraps, {}, {}
        self.height = [[rough * (1.5 * noise((x / 8, y / 8), seed, 4) + 1.1 * noise((x / 4, y / 4), seed + 1, 8)
                                 + 0.4 * noise((x / 2, y / 2), seed + 2, 16)) for x in range(N)] for y in range(N)]
        # Pits and chips, two or three texels each, spread evenly without rows (the R2 sequence)
        for i in range(22):
            x, y = int(i * 0.7548777 % 1 * N), int((i * 0.5698403 + rnd(seed)) % 1 * N)
            for dx, dy in ((0, 0), (1, 0), (0, 1))[:1 + int(rnd(seed + 3, i) * 3)]:
                self.height[(y + dy) % N][(x + dx) % N] -= 0.9 + 0.5 * rnd(seed + 4, i)

    def at(self, x, y):
        if self.wraps:
            return self.height[y % N][x % N]
        return self.height[max(0, min(N - 1, y))][max(0, min(N - 1, x))]

    def carve(self, amount):
        """Adds amount(x, y) to every texel's height."""
        for y in range(N):
            for x in range(N):
                self.height[y][x] += amount(x, y)
        return self

    def crack(self, points):
        """A deep crack along a run of points."""
        for (x0, y0), (x1, y1) in zip(points, points[1:]):
            steps = max(abs(x1 - x0), abs(y1 - y0), 1)
            for s in range(steps + 1):
                x, y = round(x0 + (x1 - x0) * s / steps), round(y0 + (y1 - y0) * s / steps)
                self.height[y % N][x % N] -= 2.6
        return self

    def paint(self, x, y, color):
        self.ink[x, y] = color

    def tone(self, x, y):
        slope = (self.at(x + 1, y) - self.at(x - 1, y)) + (self.at(x, y + 1) - self.at(x, y - 1))
        around = sum(self.at(x + i, y + j) for i in (-2, 0, 2) for j in (-2, 0, 2)) / 9
        return 3.1 + 0.85 * slope + 0.75 * (self.at(x, y) - around) + self.extra.get((x, y), 0)

    def texels(self, colors=STONE):
        """The rows of the finished tile."""
        return [[self.ink.get((x, y)) or shade(colors, self.tone(x, y)) for x in range(N)] for y in range(N)]

    def moss(self, cx, cy, reach, wide=1.5, floor=N):
        """A cushion of moss: tufts lit on their upper left, a dark rim below and its shadow on the stone."""
        inside = set()
        for y in range(int(cy - reach) - 1, int(cy + reach) + 2):
            for x in range(int(cx - reach * wide) - 1, int(cx + reach * wide) + 2):
                edge = 0.62 + 0.6 * noise((x / 2.3, y / 2.3), self.seed + 40)
                if y < floor and math.hypot((x - cx) / wide, y - cy) < reach * edge:
                    inside.add((x, y))
        for x, y in inside:
            tuft = 0.6 * noise((x / 2.1 + 9, y / 1.9), self.seed + 41) + 0.4 * rnd(self.seed + 42, x, y)
            tone = -0.1 + 4.2 * tuft + 0.9 * (cy - y) / reach
            if (x, y - 1) not in inside or (x - 1, y) not in inside:
                tone += 0.8
            if (x, y + 1) not in inside:
                tone = 0
            self.ink[self.fold(x, y)] = shade(MOSS, tone)
        for x, y in inside:
            for below in ((x, y + 1), (x + 1, y + 1)):
                if below not in inside:
                    self.extra[self.fold(*below)] = -1.8
        return self

    def fold(self, x, y):
        return (x % N, y % N) if self.wraps else (x, y)


def step(value, edge, width=1.0):
    """0 below the edge and 1 past it, over so many texels."""
    return max(0.0, min(1.0, (value - edge) / width + 0.5))


def framed(tile, border, depth=2.2, lip=0.0):
    """Sinks the middle of a tile inside a frame border texels wide, its outer edge chamfered."""
    def amount(x, y):
        inset = min(x, y, N - 1 - x, N - 1 - y)
        return -depth * step(inset, border) - (1.2 if inset == 0 else 0) + (lip if inset == border + 1 else 0)
    return tile.carve(amount)
