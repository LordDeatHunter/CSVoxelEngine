"""The brush the aspect icons are drawn with (generate-arcana-aspect-icons.py): shapes as sets of texels, relief shading
into a fixed ramp and a contour that is lit on one side and dark on the other.

Everything works at the sprite's own 32x32 resolution with hard edges: a shape is the texels whose centers lie inside it,
and a shaded texel is always one swatch of its ramp, never a blend. A ramp is a list of colors from dark to light; the one
light stands at the top left, in front of the picture.
"""
import math

from PIL import Image

SIZE = 32
_LENGTH = math.sqrt(0.55 ** 2 + 0.70 ** 2 + 0.62 ** 2)
LIGHT = (-0.55 / _LENGTH, -0.70 / _LENGTH, 0.62 / _LENGTH)
AROUND = ((1, 0), (-1, 0), (0, 1), (0, -1))


def hexes(text):
    """A ramp from a line of hex colors, dark to light."""
    return [tuple(int(word[i:i + 2], 16) for i in (0, 2, 4)) for word in text.split()]


def color(text):
    return hexes(text)[0]


# ---- shapes: sets of (x, y) ------------------------------------------------------------------------------------

def where(test):
    """The texels whose center passes test(x, y)."""
    return {(x, y) for y in range(SIZE) for x in range(SIZE) if test(x + 0.5, y + 0.5)}


def ellipse(cx, cy, rx, ry=None, turn=0.0):
    ry = rx if ry is None else ry
    c, s = math.cos(math.radians(turn)), math.sin(math.radians(turn))
    return where(lambda x, y: (((x - cx) * c + (y - cy) * s) / rx) ** 2 + (((y - cy) * c - (x - cx) * s) / ry) ** 2 <= 1.0)


def rect(left, top, right, bottom):
    return where(lambda x, y: left <= x <= right and top <= y <= bottom)


def polygon(*points):
    def inside(x, y):
        hit = False
        for i, (ax, ay) in enumerate(points):
            bx, by = points[i - 1]
            if (ay > y) != (by > y) and x < (bx - ax) * (y - ay) / (by - ay) + ax:
                hit = not hit
        return hit
    return where(inside)


def curve(points, steps=10):
    """A Catmull-Rom curve through the points, ends included."""
    path = []
    for i in range(len(points) - 1):
        p1, p2 = points[i], points[i + 1]
        p0 = points[i - 1] if i > 0 else p1
        p3 = points[i + 2] if i + 2 < len(points) else p2
        for step in range(steps):
            t = step / steps
            path.append(tuple(0.5 * (2 * p1[k] + (p2[k] - p0[k]) * t + (2 * p0[k] - 5 * p1[k] + 4 * p2[k] - p3[k]) * t * t
                                     + (3 * p1[k] - p0[k] - 3 * p2[k] + p3[k]) * t ** 3) for k in range(len(p1))))
    path.append(tuple(points[-1]))
    return path


def outline(*points):
    """A closed shape through the points; a point given as (x, y, 1) is a sharp corner, any other is rounded."""
    corners = [i for i, point in enumerate(points) if len(point) == 3]
    flat = [point[:2] for point in points]
    if not corners:
        ring = curve(flat[-2:] + flat + flat[:2])
        return polygon(*ring[20:-20])
    path = []
    for n, start in enumerate(corners):
        end = corners[(n + 1) % len(corners)]
        span = (end - start) % len(flat) or len(flat)
        path += curve([flat[(start + i) % len(flat)] for i in range(span + 1)])[:-1]
    return polygon(*path)


def stroke(points, width, end=None, curved=True):
    """A line through the points, width wide and tapering to end."""
    end = width if end is None else end
    path = curve(points) if curved else [
        tuple(a[k] + (b[k] - a[k]) * t / 12 for k in (0, 1)) for a, b in zip(points, points[1:]) for t in range(13)]
    last = max(1, len(path) - 1)

    def inside(x, y):
        return any((x - px) ** 2 + (y - py) ** 2 <= ((width + (end - width) * i / last) * 0.5) ** 2
                   for i, (px, py) in enumerate(path))
    return where(inside)


def moved(shape, dx, dy):
    return {(x + dx, y + dy) for x, y in shape}


def grown(shape):
    return shape | {(x + dx, y + dy) for x, y in shape for dx, dy in AROUND}


def shrunk(shape):
    return {(x, y) for x, y in shape if all((x + dx, y + dy) in shape for dx, dy in AROUND)}


def trimmed(shape):
    """The shape without the lone texels that stick out of its sides."""
    return {(x, y) for x, y in shape if sum((x + dx, y + dy) in shape for dx, dy in AROUND) > 1}


def depth(shape):
    """How far each texel lies inside the shape, by texel."""
    outside = [(x, y) for x in range(-1, SIZE + 1) for y in range(-1, SIZE + 1) if (x, y) not in shape]
    return {(x, y): min(math.hypot(x - ox, y - oy) for ox, oy in outside) for x, y in shape}


def grain(x, y, size=1.0):
    """Broad uneven patches from -1 to 1, for a shade value: the hand-worked surface of the item sprites."""
    x, y = x / size, y / size
    return (math.sin(x * 1.31 + y * 0.63 + 0.4) + math.sin(y * 1.57 - x * 0.83 + 1.9)) * 0.5


# ---- the picture -----------------------------------------------------------------------------------------------

class Emblem:
    def __init__(self):
        self.texels = {}

    def fill(self, shape, paint, inside=None):
        """One color; inside limits it to another shape."""
        for at in shape if inside is None else shape & inside:
            self.texels[at] = paint

    def erase(self, shape):
        for at in shape:
            self.texels.pop(at, None)

    def shade(self, shape, ramp, value, inside=None):
        """Each texel the ramp's swatch at value(x, y), 0 dark to 1 light; lone texels join their neighbors."""
        picks = {(x, y): max(0, min(len(ramp) - 1, int(value(x + 0.5, y + 0.5) * len(ramp)))) for x, y in shape}
        for at, pick in list(picks.items()):
            near = [picks[at[0] + dx, at[1] + dy] for dx, dy in AROUND if (at[0] + dx, at[1] + dy) in picks]
            if len(near) >= 3 and pick not in near:
                picks[at] = max(set(near), key=lambda one: (near.count(one), one))
        for at, pick in picks.items():
            if inside is None or at in inside:
                self.texels[at] = ramp[pick]

    def relief(self, shape, ramp, round_=4.0, low=0.05, high=1.0, inside=None):
        """The shape as a body whose edge curves away over round_ texels, lit from the top left."""
        outside = [(x, y) for x in range(-1, SIZE + 1) for y in range(-1, SIZE + 1) if (x, y) not in shape]
        height = {}
        for x, y in shape:
            depth = min(1.0, (min(math.hypot(x - ox, y - oy) for ox, oy in outside) - 0.4) / round_)
            height[x, y] = math.sqrt(1.0 - (1.0 - depth) ** 2) * round_
        for _ in range(2):
            height = {(x, y): sum(height.get((x + dx, y + dy), 0.0) for dx in (-1, 0, 1) for dy in (-1, 0, 1)) / 9.0
                      for x, y in height}

        def value(cx, cy):
            x, y = int(cx), int(cy)
            nx = (height.get((x - 1, y), 0.0) - height.get((x + 1, y), 0.0)) * 0.5
            ny = (height.get((x, y - 1), 0.0) - height.get((x, y + 1), 0.0)) * 0.5
            facing = (nx * LIGHT[0] + ny * LIGHT[1] + LIGHT[2]) / math.sqrt(nx * nx + ny * ny + 1.0)
            return low + (high - low) * (facing + 0.35) / 1.35
        self.shade(shape, ramp, value, inside)

    def ball(self, cx, cy, rx, ry, ramp, low=0.0, high=1.0, shape=None):
        """A sphere's shading over its own disc, or over shape."""
        def value(x, y):
            nx, ny = (x - cx) / rx, (y - cy) / ry
            nz = math.sqrt(max(0.0, 1.0 - nx * nx - ny * ny))
            return low + (high - low) * (nx * LIGHT[0] + ny * LIGHT[1] + nz * LIGHT[2] + 0.45) / 1.45
        self.shade(ellipse(cx, cy, rx, ry) if shape is None else shape, ramp, value)

    def dots(self, paint, *points):
        for at in points:
            self.texels[at] = paint

    def stamp(self, left, top, rows, key):
        """Hand-placed texels; '.' leaves what is there."""
        for y, row in enumerate(rows):
            for x, letter in enumerate(row):
                if letter != ".":
                    self.texels[left + x, top + y] = key[letter]

    def contour(self, dark, lit, shape=None):
        """One texel round everything painted so far (or round shape): lit where the light meets it, dark elsewhere."""
        body = set(self.texels) if shape is None else set(shape)
        for x, y in grown(body) - body:
            if shape is not None and (x, y) in self.texels:
                continue
            faces_light = ((x + 1, y) in body or (x, y + 1) in body) and (x - 1, y) not in body and (x, y - 1) not in body
            self.texels[x, y] = lit if faces_light else dark

    def close(self, paint):
        """Fills the one-texel gaps left between painted texels."""
        gaps = {(x, y) for x in range(SIZE) for y in range(SIZE) if (x, y) not in self.texels
                and sum((x + dx, y + dy) in self.texels for dx, dy in AROUND) >= 3}
        self.fill(gaps, paint)

    def image(self):
        picture = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
        for (x, y), paint in self.texels.items():
            if 0 <= x < SIZE and 0 <= y < SIZE:
                picture.putpixel((x, y), paint + (255,))
        return picture
