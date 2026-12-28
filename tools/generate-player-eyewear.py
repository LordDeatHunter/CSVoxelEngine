"""The player's eyewear: assets/models/player/eyewear/<id>.bbmodel, its skin embedded, and its assets/data/look/eyewear entry.

    python -I tools/generate-player-eyewear.py              (writes the files)
    python -I tools/generate-player-eyewear.py --check      (exit 1 if any file differs)

Everything is on the head, in the player's own space: 16 units a block, the face looks to -Z, +X is its right side, where a
one-eyed piece is modeled (the game mirrors it). Grays take the piece's color (160 is the color itself), pure blues its accent.
Lenses are single see-through sheets: their alpha is drawn as it is.
What stands before the eyes lies between z -4.25 and -4.6, before a cap's nose guard and brow and the bridge of every nose. A
cap hides all but the elements that lie wholly before its cheek plates and under its brow (LookStyle.UnderCap), so a frame or
a strap is split at SPLIT. Straps go over the top of the ears, outside the hair cut close to the skull; the temples of glasses
go under it. A model with two faces lying on each other or on the head (they would flicker) is refused.
"""
import json
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

from lowpoly_kit import Rig, center, cross, sub, unit  # noqa: E402
from player_hair_kit import coplanar  # noqa: E402

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"
MODELS = ASSETS / "models" / "player" / "eyewear"
DATA = ASSETS / "data" / "look" / "eyewear"

DENSITY = 5
SKINS = (32, 48, 64, 96, 128)
# LookTint: 160 is the color itself, darker its shadows, lighter its highlights
SHADES = (58, 82, 107, 133, 160, 190, 222)
LIGHT = unit([0.35, 0.85, -0.45])

# The middle of the right eye
EYE = (1.6, 25.65)
# Where a cap's cheek plates begin: nothing that shows under a cap reaches back past it
SPLIT = -3.16
# The outside of a strap on the sides of the head and of a glasses' temple
STRAP, TEMPLE = 3.86, 3.62
# Inside the head, where straps and temples have their hidden side
INSIDE = 3.28


# ---- paint ----

def swatch(tone):
    return SHADES[max(0, min(len(SHADES) - 1, int(math.floor(tone + 0.5))))]


def main(tone):
    return (swatch(tone),) * 3 + (255,)


def accent(tone):
    return 0, 0, swatch(tone), 255


def lit(t, much=1.4):
    return 3.4 + much * (t.nx * LIGHT[0] + t.ny * LIGHT[1] + t.nz * LIGHT[2])


def metal(ink=main):
    """Smooth and shiny: a streak of light across every part."""
    def paint(t):
        streak = (t.px * 0.55 + t.py) % 2.3
        return ink(lit(t, 1.7) + (1.0 if 0.5 < streak < 0.95 else -0.6 if 1.5 < streak < 1.9 else 0))
    return paint


def plastic(ink=main):
    """Broad and matte, a light edge on top."""
    def paint(t):
        return ink(lit(t, 1.3) + (0.8 if t.ny > 0.6 else 0))
    return paint


def leather(ink=main):
    """Matte, worn lighter along the middle, darker at the edges."""
    def paint(t):
        edge = t.y == 0 or t.y == t.h - 1
        worn = 0.5 if (t.x // 3 + t.y // 2) % 5 == 0 else 0
        return ink(lit(t, 1.2) + (-0.9 if edge and t.h > 2 else worn))
    return paint


def folds(ink=main):
    """Cloth drawn tight: soft folds that run round the head."""
    def paint(t):
        fold = (t.py * 1.05 + 0.3 * math.sin(t.px * 1.2 + t.pz * 0.8)) % 1
        return ink(lit(t, 1.2) + (-0.7 if fold < 0.22 else 0 if fold < 0.55 else 0.5))
    return paint


def glass(alpha, low, high, ink=accent, tone=4.0, fade=0.0, shine=105):
    """See-through, by default in the accent color: a slanted glint in the upper corner, darker toward the top by fade."""
    def paint(t):
        across = (t.px - EYE[0] if t.px > 0 else t.px + EYE[0]) + (t.py - low) / (high - low) * 2
        up = (t.py - low) / (high - low)
        if up > 0.4 and (1.75 < across < 2.1 or 2.3 < across < 2.5):
            return ink(6)[:3] + (max(alpha, shine),)
        return ink(tone + fade * (0.5 - up))[:3] + (alpha,)
    return paint


def dyed(*swatches):
    """Glass of a color of its own, a hair off gray, dark to light, its last swatch the glint."""
    colors = [tuple(bytes.fromhex(c)) for c in swatches]
    return lambda tone: colors[max(0, min(len(colors) - 1, int(tone + 0.5) - 2))]


# ---- shapes ----

def oval(wide, high, corners=10, middle=EYE, turn=0.5):
    """The corners of a round lens, seen from the front."""
    return [(middle[0] + wide * math.cos(math.tau * (k + turn) / corners), middle[1] + high * math.sin(math.tau * (k + turn) / corners))
            for k in range(corners)]


def grown(outline, by):
    """An outline moved outward by a distance."""
    n, moved = len(outline), []
    for i in range(n):
        (ax, ay), (bx, by_), (cx, cy) = outline[i - 1], outline[i], outline[(i + 1) % n]
        one, two = (by_ - ay, ax - bx), (cy - by_, bx - cx)
        one = [c / math.hypot(*one) for c in one]
        two = [c / math.hypot(*two) for c in two]
        share = by / (1 + one[0] * two[0] + one[1] * two[1])
        moved.append((bx + (one[0] + two[0]) * share, by_ + (one[1] + two[1]) * share))
    return moved


class Eyewear(Rig):
    def __init__(self, name):
        super().__init__("eyewear_" + name, SKINS[0], DENSITY)
        self.bone("Head", (0, 22, 0))

    def project(self):
        """The model's text, on the smallest skin its faces fit."""
        for size in SKINS:
            self.skin = size
            try:
                return self.build({})
            except AssertionError:
                continue
        sys.exit("%s fits no skin" % self.name)

    def both(self, make):
        """Runs a builder for the right side and mirrored for the left: make(side) with side 1 or -1."""
        for side in (1, -1):
            make(side)

    def rim(self, outline, width, front, back, paint, side=1, bend=0.05, slope=0.1, name="rim"):
        """A frame round a lens (its outline counterclockwise from the front), standing off the face from back to front, turned
        back by bend toward the temple. Its face slopes away from the lens."""
        def at(points, z):
            return [[side * x, y, z + bend * max(0, x - 0.5)] for x, y in points]
        rings = [at(grown(outline, width), back), at(grown(outline, width), front + slope), at(outline, front), at(outline, back)]
        n = len(outline)
        points, faces = [p for ring in rings for p in ring], []
        for i in range(n):
            j = (i + 1) % n
            inside = center([ring[k] for ring in rings for k in (i, j)])
            for r, label in enumerate(("out", "front", "in", "back")):
                a, b = r * n, (r + 1) % 4 * n
                faces.append((label, [a + i, a + j, b + j, b + i], sub(points[a + j], points[a + i]), inside))
        self.mesh(name, "Head", points, faces, paint)

    def lens(self, outline, z, paint, side=1, bend=0.05):
        """A sheet of glass. It has one face, seen from both sides."""
        points = [[side * x, y, z + bend * max(0, x - 0.5)] for x, y in outline]
        ring, faces = list(range(len(points))), []
        behind = [0, 25.65, 0]
        while len(ring) > 4:
            faces.append(("lens", ring[:4], (1, 0, 0), behind))
            ring = [ring[0]] + ring[3:]
        faces.append(("lens", ring, (1, 0, 0), behind))
        self.mesh("lens", "Head", points, faces, paint)

    def bar(self, path, sizes, paint, name="bar", caps=(True, True)):
        """A flat bar along a path, upright. sizes: (thickness, height) at each point."""
        rings, last = [], len(path) - 1
        for i, p in enumerate(path):
            ahead = sub(path[min(i + 1, last)], path[max(i - 1, 0)])
            side = unit(cross((0, 1, 0), ahead))
            up = unit(cross(ahead, side))
            thick, high = sizes[i] if isinstance(sizes, list) else sizes
            rings.append([[p[k] + side[k] * a * thick / 2 + up[k] * b * high / 2 for k in range(3)]
                          for a, b in ((-1, -1), (-1, 1), (1, 1), (1, -1))])
        self.loft(name, "Head", rings, paint, caps)

    def temples(self, start, paint, high=0.32, drop=0.0):
        """The arms of glasses, from the frame's outer edge past the corner of the head and over the ears. start: (x, y, z)."""
        bend = (TEMPLE + INSIDE) / 2
        thick = TEMPLE - INSIDE

        def side(s):
            self.bar([[s * start[0], start[1], start[2]], [s * (bend + 0.02), start[1] + 0.1, start[2] + 0.45],
                      [s * bend, 26.55 - drop, SPLIT]], [(0.3, high * 1.25), (0.3, high * 1.15), (thick - 0.04, high)], paint, "joint")
            self.bar([[s * bend, 26.55 - drop, SPLIT], [s * bend, 26.66, -0.9], [s * bend, 26.62, 1.0], [s * bend, 26.0, 2.1]],
                     [(thick, high * 0.95), (thick, high * 0.9), (thick, high * 0.9), (thick * 0.96, high * 1.1)], paint, "temple")
        self.both(side)

    def band(self, stations, paint, name="band", side=1, puff=0.0):
        """Cloth or a strap lying round the head. stations: (x, z, lowest y, highest y) of its outside; the rest is in the
        head. puff: how far its middle bulges."""
        def inner(v):
            return max(-INSIDE, min(INSIDE, v))
        rings = []
        for x, z, low, high in stations:
            out = unit([x if abs(x) > 3.4 else 0, 0, z if abs(z) > 3.4 or abs(x) <= 3.4 else 0])
            ring = [[inner(x), low + 0.04, inner(z)], [x, low, z]]
            if puff:
                ring.append([x + out[0] * puff, (low + high) / 2, z + out[2] * puff])
            rings.append([[side * a, b, c] for a, b, c in ring + [[x, high, z], [inner(x), high - 0.04, inner(z)]]])
        n = len(rings[0])
        points, faces = [p for ring in rings for p in ring], []
        for r in range(len(rings) - 1):
            along, inside = sub(center(rings[r + 1]), center(rings[r])), center(rings[r] + rings[r + 1])
            for i in range(n - 1):
                quad = [r * n + i, r * n + n + i, r * n + n + i + 1, r * n + i + 1]
                faces.append(("low" if i == 0 else "high" if i == n - 2 else "out", quad, along, inside))
        self.mesh(name, "Head", points, faces, paint)


# ---- the pieces ----

CLEAR = glass(38, 24.6, 26.7)
PANE = glass(38, 24.6, 26.7, dyed("8fb0bc", "a8c8d2", "c2dce4", "daecf0", "f2fafc"))
TEAL = glass(140, 24.6, 26.7, dyed("3a747a", "509292", "6caea6", "94c8bc", "d0eee8"), 3.4, -2.0, 200)


def bridge(e, y, paint, reach=0.5, rise=0.2, z=-4.38, high=0.28):
    """The bow over the nose."""
    e.bar([[-reach, y, z], [-reach * 0.45, y + rise, z - 0.05], [reach * 0.45, y + rise, z - 0.05], [reach, y, z]], (0.24, high), paint,
          "bridge", (False, False))


def pair(e, outline, width, frame, lens, front=-4.5, back=-4.25, z=-4.36):
    """Two lenses in their rims."""
    def side(s):
        e.rim(outline, width, front, back, frame, s)
        e.lens(outline, z, lens, s)
    e.both(side)


def round_glasses(e):
    frame = metal()
    pair(e, oval(0.98, 0.98), 0.24, frame, CLEAR)
    bridge(e, 25.85, frame)
    e.temples((2.72, 26.15, -4.2), frame, 0.26)


def square_glasses(e):
    frame = plastic()
    pair(e, [(0.7, 24.9), (2.3, 24.9), (2.55, 25.2), (2.65, 26.3), (2.45, 26.5), (0.75, 26.5), (0.6, 26.3), (0.55, 25.1)], 0.38, frame, CLEAR)
    bridge(e, 26.1, frame, 0.32, 0.08, high=0.42)
    e.temples((2.9, 26.35, -4.2), frame, 0.42)


def half_rim(e):
    frame, wire = plastic(), metal(accent)
    outline = [(0.75, 24.75), (2.2, 24.75), (2.6, 25.15), (2.65, 26.36), (0.6, 26.36), (0.55, 25.0)]

    def side(s):
        # The heavy brow, thin toward the nose, over a lens in a wire
        e.bar([[s * 0.42, 26.3, -4.38], [s * 1.3, 26.48, -4.44], [s * 2.3, 26.5, -4.36], [s * 3.0, 26.52, -4.2]],
              [(0.34, 0.36), (0.42, 0.52), (0.42, 0.6), (0.34, 0.5)], frame, "brow")
        e.rim(outline, 0.13, -4.43, -4.29, wire, s, slope=0.03)
        e.lens(outline, -4.36, CLEAR, s)
    e.both(side)
    bridge(e, 26.1, wire, 0.46, 0.1, high=0.2)
    e.temples((2.95, 26.45, -4.16), frame, 0.36)


def reading_glasses(e):
    frame = metal()
    # Half moons, low on the nose, to look over
    pair(e, [(1.05, 24.65), (2.05, 24.65), (2.55, 25.0), (2.7, 25.55), (0.5, 25.55), (0.62, 25.0)], 0.2, frame, CLEAR, -4.62, -4.4, -4.5)
    bridge(e, 25.6, frame, 0.36, 0.14, -4.52, 0.22)
    e.temples((2.8, 25.6, -4.32), frame, 0.24, 0.35)


def cat_eye(e):
    frame = plastic()
    outline = [(0.95, 24.8), (1.95, 24.8), (2.45, 25.2), (2.75, 26.25), (2.2, 26.35), (0.8, 26.3), (0.55, 26.0), (0.6, 25.15)]
    pair(e, outline, 0.3, frame, CLEAR)
    bridge(e, 25.95, frame, 0.34, 0.1, high=0.34)

    def side(s):
        # The swept corner
        e.bar([[s * 1.9, 26.52, -4.46], [s * 2.75, 26.72, -4.4], [s * 3.45, 27.15, -4.15]], [(0.3, 0.3), (0.34, 0.5), (0.12, 0.1)], frame, "wing")
    e.both(side)
    e.temples((2.95, 26.4, -4.2), frame, 0.34)


def sunglasses(e):
    frame = plastic()
    dark = glass(243, 24.7, 26.6, tone=3.6, fade=-1.6, shine=243)
    pair(e, [(0.85, 24.75), (2.1, 24.75), (2.6, 25.2), (2.75, 26.4), (2.5, 26.6), (0.75, 26.6), (0.52, 26.35), (0.6, 25.05)], 0.3, frame, dark)
    bridge(e, 26.2, frame, 0.32, 0.08, high=0.46)
    e.temples((2.95, 26.35, -4.2), frame, 0.5)


def aviators(e):
    frame = metal()
    tint = glass(226, 24.4, 26.6, tone=4.0, fade=-2.4, shine=232)
    pair(e, [(1.2, 24.6), (2.1, 24.4), (2.75, 24.85), (2.9, 25.7), (2.65, 26.45), (0.7, 26.5), (0.5, 26.15), (0.62, 25.4)], 0.17, frame, tint)
    bridge(e, 25.75, frame, 0.45, 0.06, high=0.2)
    e.bar([[-0.72, 26.68, -4.42], [0.72, 26.68, -4.42]], (0.2, 0.2), frame, "brow_bar")
    e.temples((2.9, 26.2, -4.2), frame, 0.24)


def around(front, over=26.47, high=0.85):
    """A strap from its last station before the cap's cheek plates over the ear to the middle of the back of the head."""
    return [front, (STRAP, -0.9, over, over + high), (STRAP, 1.2, over, over + high), (STRAP, 3.45, over - 0.25, over + high - 0.2),
            (3.45, STRAP, over - 0.3, over + high - 0.25), (0, STRAP, over - 0.4, over + high - 0.35)]


def goggles(e):
    frame, strap = metal(), leather(accent)

    def side(s):
        outline = oval(1.0, 1.0, 8)
        e.rim(outline, 0.34, -4.68, -3.3, frame, s, bend=0.1, slope=0.16)
        e.lens(outline, -4.5, TEAL, s, bend=0.1)
        front = (STRAP, SPLIT, 25.5, 26.4)
        e.band([(2.55, -4.0, 25.2, 26.1), (3.45, -3.92, 25.3, 26.2), (STRAP, -3.5, 25.4, 26.3), front], strap, "strap", s)
        e.band(around(front), strap, "strap", s)
        e.bar([[s * 3.86, 26.12, -2.35], [s * 3.86, 26.36, -1.65]], (0.3, 1.15), frame, "buckle")
    e.both(side)
    bridge(e, 25.75, frame, 0.42, 0.12, -4.36, 0.42)


def visor(e):
    frame = metal()

    def light(t):
        up = (t.py - 25.2) / 1.2
        tone = (3.2, 4.2, 5.4, 4.4, 3.4)[max(0, min(4, int(up * 5)))]
        return 0, 0, swatch(tone), 205
    # One pane bent round the face, between a brow and a slim lower rail that rises over the nose
    line = [(0, -4.52, 25.62, 26.5), (0.75, -4.5, 25.3, 26.5), (1.9, -4.4, 25.15, 26.5), (3.0, -4.12, 25.25, 26.5), (3.66, -3.5, 25.6, 26.55),
            (3.56, SPLIT, 25.85, 26.6)]

    def side(s):
        points = [[s * x, y, z + 0.08] for x, z, low, high in line for y in (low, high)]
        faces = [("pane", [2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1], sub(points[2 * i + 2], points[2 * i]), [0, 26, 0]) for i in range(len(line) - 1)]
        e.mesh("pane", "Head", points, faces, light)
        e.bar([[s * x, high + 0.12, z] for x, z, _, high in line], [(0.34, 0.42)] * 4 + [(0.3, 0.4), (0.3, 0.36)], frame, "brow", (False, True))
        e.bar([[s * x, low - 0.06, z + 0.02] for x, z, low, _ in line], [(0.3, 0.24)] * 4 + [(0.26, 0.24), (0.24, 0.24)], frame, "rail", (False, True))
        bend = (TEMPLE + INSIDE) / 2
        e.bar([[s * bend, 26.25, SPLIT], [s * bend, 26.5, -2.2], [s * bend, 26.72, -0.8], [s * bend, 26.72, 1.1]],
              [(0.34, 1.0), (0.34, 0.75), (0.34, 0.42), (0.34, 0.34)], frame, "arm")
    e.both(side)


def night_vision(e):
    frame, tube = plastic(), metal()

    def eye(t):
        # Lit from the middle, over fine lines like a screen's
        x, y = (abs(t.px) - EYE[0]) / 1.05, (t.py - 25.72) / 0.72
        tone = 5.6 - 2.2 * math.hypot(x, y) - (0.7 if int(t.py * 5) % 2 else 0)
        return accent(6 if 0.25 < math.hypot(x + 0.45, y - 0.4) < 0.42 and x < -0.3 else max(2.6, tone))
    # A visor's plate, closed, bent round the face and cut out over the nose, with two eyes standing out of it
    line = [(0, -4.4, 25.55, 26.5), (0.75, -4.4, 25.1, 26.5), (1.9, -4.32, 24.75, 26.5), (3.0, -4.06, 24.85, 26.5), (3.66, -3.5, 25.4, 26.55),
            (3.56, SPLIT, 25.75, 26.6)]
    outline = [(0.95, 25.05), (2.2, 25.05), (2.68, 25.4), (2.68, 25.95), (2.25, 26.26), (0.95, 26.26), (0.55, 25.95), (0.55, 25.4)]

    def side(s):
        points = [[s * x, y, z + 0.08] for x, z, low, high in line for y in (low, high)]
        faces = [("plate", [2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1], sub(points[2 * i + 2], points[2 * i]), [0, 26, 0]) for i in range(len(line) - 1)]
        e.mesh("plate", "Head", points, faces, frame)
        e.bar([[s * x, high + 0.12, z] for x, z, _, high in line], [(0.34, 0.42)] * 4 + [(0.3, 0.4), (0.3, 0.36)], frame, "brow", (False, True))
        e.bar([[s * x, low - 0.06, z + 0.02] for x, z, low, _ in line], [(0.3, 0.24)] * 4 + [(0.26, 0.24), (0.24, 0.24)], frame, "rail", (False, True))
        e.rim(outline, 0.2, -4.74, -4.12, tube, s, bend=0.08, slope=0.1)
        e.lens(outline, -4.6, eye, s, bend=0.08)
        bend = (TEMPLE + INSIDE) / 2
        e.bar([[s * bend, 26.2, SPLIT], [s * bend, 26.5, -2.2], [s * bend, 26.72, -0.8], [s * bend, 26.72, 1.1]],
              [(0.34, 1.1), (0.34, 0.8), (0.34, 0.42), (0.34, 0.34)], frame, "arm")
    e.both(side)


def blindfold(e):
    cloth = folds()

    def side(s):
        front = (STRAP, SPLIT, 25.3, 26.98)
        e.band([(0, -4.5, 25.5, 26.7), (0.95, -4.32, 25.0, 26.8), (2.4, -4.1, 24.8, 26.9), (3.4, -4.0, 24.95, 26.95), (STRAP, -3.5, 25.12, 26.98), front],
               cloth, "cloth", s, 0.08)
        e.band(around(front, 26.47, 0.8), cloth, "cloth", s, 0.05)
        # The tails hang from the knot, one longer
        long = 0.55 if s > 0 else 0
        rings = []
        for x, y, z, wide in ((0.15, 26.35, 4.3, 0.3), (0.6, 25.5, 4.85, 0.42), (0.85, 24.3, 5.0, 0.5), (1.15, 22.95 - long, 4.75, 0.55)):
            rings.append([[s * (x + a * wide), y + a * 0.28, z + 0.14 * b - 0.12 * a] for a, b in ((-1, -1), (-1, 1), (1, 1), (1, -1))])
        e.loft("tail", "Head", rings, leather())
    e.both(side)
    rings = [[[x * w, 26.45 + y * h, z] for x, y in ((-1, -0.4), (-0.5, -1), (0.5, -1), (1, -0.4), (1, 0.4), (0.5, 1), (-0.5, 1), (-1, 0.4))]
             for z, w, h in ((3.7, 0.5, 0.45), (4.2, 0.72, 0.62), (4.65, 0.5, 0.42))]
    e.loft("knot", "Head", rings, cloth, (False, True))


def eyepatch(e):
    patch, strap = leather(), leather(accent)
    outline = [(1.65, 24.6), (2.55, 25.3), (2.85, 26.35), (2.45, 26.95), (0.95, 26.95), (0.5, 26.4), (0.75, 25.3)]
    middle = (1.65, 25.95)

    def ring(scale, z):
        return [[middle[0] + (x - middle[0]) * scale, middle[1] + (y - middle[1]) * scale, z + 0.07 * max(0, x - 0.5)] for x, y in outline]
    # A shallow bowl over the eye, with a flat hem
    e.loft("patch", "Head", [ring(1.0, -3.3), ring(1.0, -4.0), ring(0.82, -4.12), ring(0.45, -4.4)], patch, (False, True))
    # Down from the far side of the forehead, over the ear on the patch's side
    left, right = (-STRAP, SPLIT, 27.72, 28.12), (STRAP, SPLIT, 26.42, 26.82)
    e.band([(1.0, -3.9, 26.5, 26.9), (-1.4, -3.88, 27.05, 27.45), (-3.45, -3.88, 27.5, 27.9), (-STRAP, -3.5, 27.65, 28.05), left], strap, "strap")
    e.band([left, (-STRAP, 0, 27.9, 28.3), (-STRAP, 3.45, 27.7, 28.1), (-3.45, STRAP, 27.65, 28.05), (0, STRAP, 27.2, 27.6), (3.45, STRAP, 26.75, 27.15),
            (STRAP, 3.45, 26.7, 27.1), (STRAP, 0, 26.48, 26.88), right], strap, "strap")
    e.band([right, (STRAP, -3.5, 26.4, 26.8), (3.45, -3.88, 26.35, 26.75), (2.5, -3.9, 26.25, 26.65)], strap, "strap")


def chain(e, path, count, paint):
    """Links along a path, every other one turned. One element, so that a cap hides all of it."""
    lengths = [math.dist(a, b) for a, b in zip(path, path[1:])]

    def at(share):
        s = share * sum(lengths)
        for a, b, length in zip(path, path[1:], lengths):
            if s <= length or b is path[-1]:
                return [a[k] + (b[k] - a[k]) * s / length for k in range(3)]
            s -= length
    first = len(e.parts)
    for n in range(count):
        a, b = at(n / count), at((n + 1.12) / count if n + 1 < count else 1)
        e.bar([a, b], (0.1, 0.26) if n % 2 else (0.24, 0.12), paint)
    points, faces = [], []
    for _, _, corners, sides, _ in e.parts[first:]:
        faces += [(label, [i + len(points) for i in ids], along) for label, ids, along in sides]
        points += corners
    e.parts[first:] = [("chain", "Head", points, faces, paint)]


def monocle(e):
    frame = metal()
    outline = oval(1.0, 1.0)
    e.rim(outline, 0.28, -4.3, -3.75, frame, bend=0.06, slope=0.12)
    e.lens(outline, -4.14, PANE, bend=0.06)
    # The gallery, a small ledge the brow holds, and the eye the chain hangs from
    e.bar([[1.2, 26.92, -4.02], [2.0, 26.92, -3.98]], (0.42, 0.24), frame, "gallery")
    e.bar([[2.45, 24.82, -4.0], [2.72, 24.62, -3.94]], (0.2, 0.3), frame, "eye")
    chain(e, [[2.66, 24.6, -3.98], [2.86, 23.9, -4.0], [3.3, 23.35, -3.92], [3.75, 23.15, -3.55], [4.0, 23.15, -3.16], [4.05, 23.4, -2.3],
              [4.0, 23.9, -1.5], [3.85, 24.6, -0.95]], 15, metal(accent))


def scouter(e):
    shell = plastic()

    def screen(t):
        # A lit pane with a sight in it
        x, y = t.px - EYE[0], t.py - 25.7
        cross_ = abs(x) < 0.1 and 0.35 < abs(y) < 0.8 or abs(y) < 0.1 and 0.35 < abs(x) < 0.8
        edge = max(abs(x) / 1.2, abs(y) / 0.95) > 0.86
        return 0, 0, swatch(6 if cross_ else 5 if edge else 4 if y > 0 else 3.4), 225 if cross_ else 190 if edge else 140
    e.lens([(0.5, 25.0), (0.8, 24.75), (2.6, 24.75), (2.8, 25.0), (2.8, 26.45), (2.6, 26.65), (0.8, 26.65), (0.5, 26.4)], -4.42, screen, bend=0.04)
    # The arm along the temple that holds the pane by its outer edge
    e.bar([[2.7, 25.7, -4.4], [3.3, 25.75, -4.3], [3.85, 25.85, -3.75], [3.85, 25.9, SPLIT]], [(0.3, 1.5), (0.36, 1.2), (0.42, 0.9), (0.44, 0.8)], shell, "arm", (True, False))
    e.bar([[3.85, 25.9, SPLIT], [3.85, 25.95, -2.3]], (0.5, 0.86), shell, "arm", (False, True))

    def pod(z, grow, reach):
        return [[x, 25.75 + y * grow, z] for x, y in ((INSIDE, -1.0), (reach, -0.75), (reach + 0.18, 0), (reach, 0.75), (INSIDE, 1.0))]
    e.loft("pod", "Head", [pod(-2.6, 0.72, 4.05), pod(-2.3, 1.1, 4.3), pod(-1.15, 1.1, 4.3), pod(-0.85, 0.8, 4.05)], shell)
    e.bar([[4.5, 25.75, -2.05], [4.5, 25.75, -1.4]], (0.2, 0.5), metal(accent), "lamp")
    # Over the ear
    e.bar([[3.5, 26.5, -1.4], [3.5, 26.78, -0.5], [3.5, 26.72, 0.9], [3.5, 26.2, 1.6]], (0.56, 0.36), shell, "hook")


# id: name, what it is drawn by, its color, its accent and what that colors, and whether it is worn on one eye
PIECES = {
    "none": ("None", None),
    "round": ("Round Glasses", round_glasses, "#B98F4E", "#BFDCE8", "Lenses"),
    "square": ("Square Glasses", square_glasses, "#3A3338", "#BFDCE8", "Lenses"),
    "half_rim": ("Half-Rim Glasses", half_rim, "#6B4128", "#BFDCE8", "Lenses"),
    "reading": ("Reading Glasses", reading_glasses, "#8E959E", "#BFDCE8", "Lenses"),
    "cat_eye": ("Cat-Eye Glasses", cat_eye, "#A83248", "#C6DDE6", "Lenses"),
    "sunglasses": ("Sunglasses", sunglasses, "#2E2B31", "#3A4048", "Lenses"),
    "aviators": ("Aviators", aviators, "#C79F52", "#7A5A34", "Lenses"),
    "goggles": ("Goggles", goggles, "#A9793F", "#5E3F2A", "Strap"),
    "visor": ("Visor", visor, "#B4BCC8", "#2F9FD0", "Pane"),
    "blindfold": ("Blindfold", blindfold, "#2F2C38"),
    "eyepatch": ("Eyepatch", eyepatch, "#33292A", "#5A4030", "Strap"),
    "monocle": ("Monocle", monocle, "#C79F52", "#C79F52", "Chain"),
    "scouter": ("Scouter", scouter, "#D3D6DB", "#4FB868", "Screen"),
    "night_vision": ("Night Vision Goggles", night_vision, "#34353D", "#58C96C", "Eyes"),
}
# How strongly a piece's accent glows in the dark
GLOW = {"night_vision": 0.8}
ONE_EYED = ("eyepatch", "monocle", "scouter")


# ---- the files ----

def files():
    """Every generated file: path and bytes."""
    for n, (style, (name, build, *colors)) in enumerate(PIECES.items()):
        fields = {"name": name, "order": 10 * n}
        if build:
            fields |= {"model": True, **dict(zip(("color", "accent", "accentName"), colors))}
        if style in ONE_EYED:
            fields["oneEye"] = True
        if style in GLOW:
            fields["glow"] = GLOW[style]
        yield DATA / (style + ".json"), (json.dumps(fields, indent=2) + "\n").replace("\n", "\r\n").encode("ascii")
        if not build:
            continue
        rig = Eyewear(style)
        build(rig)
        faults = coplanar(rig)
        if faults:
            sys.exit("%s: faces lie on each other:\n  %s" % (style, "\n  ".join(map(str, faults))))
        yield MODELS / (style + ".bbmodel"), rig.project().encode("utf-8")


def run():
    check = "--check" in sys.argv[1:]
    stale = []
    for path, data in files():
        if check:
            if not path.exists() or path.read_bytes().replace(b"\r\n", b"\n") != data.replace(b"\r\n", b"\n"):
                stale.append(path.name)
            continue
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
    if stale:
        sys.exit("out of date: " + ", ".join(stale))


run()
