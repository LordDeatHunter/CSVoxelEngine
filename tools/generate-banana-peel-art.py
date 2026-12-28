"""Placeholder art of the giant banana peel (USER_TODO.md "Giant banana peel").

Writes, under OpenGLTest/assets:
  textures/items/giant_banana_peel.png        the 32x32 icon
  models/item/giant_banana_peel.bbmodel       the open peel over a falling player, its skin embedded

The model's origin lies between the two fists on the stem, 16 units to the block, -Z ahead. Five flaps spread from the
crown on top of the stem and droop like an umbrella's, with a gap straight ahead to look out of: yellow skin above, pale
flesh with its strings below. Both pieces draw from the same three ramps; no blends. Deterministic. Run from the repo root:
    python tools/generate-banana-peel-art.py
Delete it once the art is redrawn by hand; never run it again over hand-edited files.
"""
import math
from pathlib import Path

from PIL import Image

from lowpoly_kit import Rig, hash2, ramp
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"

# Dark to light: skin from bruised ocher to a warm pale yellow, flesh, and the dried brown of stem, tips and freckles
SKIN = ramp("6b471c 946a24 bb8d30 d4a93c e3c052 efd67c")
FLESH = ramp("8f7446 b39a62 cfbb84 e2d3a4 f0e6c4")
DRIED = ramp("3d2717 5a3a20 7c5630 9c7440")
GREEN = ramp("6f7430 939638 b3b048")


def curve(points, steps):
    """A Catmull-Rom curve through the points, steps to a stretch."""
    ext, out = [points[0]] + list(points) + [points[-1]], []
    for a, b, c, d in zip(ext, ext[1:], ext[2:], ext[3:]):
        for s in range(steps):
            t = s / steps
            out.append(tuple(0.5 * (2 * b[k] + (c[k] - a[k]) * t + (2 * a[k] - 5 * b[k] + 4 * c[k] - d[k]) * t * t
                                    + (3 * b[k] - a[k] - 3 * c[k] + d[k]) * t ** 3) for k in range(len(b))))
    return out + [tuple(points[-1])]


# --- Icon ----------------------------------------------------------------------------------------------------------

class Icon:
    def __init__(self):
        self.px = {}

    def band(self, points, colors, line, seams=(), dried=0.0, first=0.0):
        """A tapering strip along (x, y, half width) points, outlined over what is there: lit from the upper left across its
        round, a darker seam at each share of its width, its last share (and its first) dried brown."""
        path = curve(points, 10)
        inside = {}
        for y in range(32):
            for x in range(32):
                best = None
                for n, (a, b) in enumerate(zip(path, path[1:])):
                    dx, dy = b[0] - a[0], b[1] - a[1]
                    t = max(0.0, min(1.0, ((x + .5 - a[0]) * dx + (y + .5 - a[1]) * dy) / max(1e-9, dx * dx + dy * dy)))
                    ox, oy = x + .5 - a[0] - dx * t, y + .5 - a[1] - dy * t
                    d = math.hypot(ox, oy)
                    if best is None or d < best[0]:
                        best = (d, ox, oy, a[2] + (b[2] - a[2]) * t, (n + t) / (len(path) - 1), dx * oy - dy * ox)
                d, ox, oy, half, along, turn = best
                if d <= half:
                    inside[x, y] = (ox / half, oy / half, along, math.copysign(d / half, turn))
        for x, y in inside:
            for q in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                if q not in inside and 0 <= q[0] < 32 and 0 <= q[1] < 32:
                    self.px[q] = line
        top = len(colors) - 1
        for (x, y), (ox, oy, along, side) in inside.items():
            lit = -(0.6 * ox + 0.8 * oy)
            index = round((lit * 0.8 + 1) / 2 * top)
            if any(abs(side - s) < 0.17 for s in seams):
                index -= 1
            shades = colors
            if along > 1 - dried or along < first:
                shades, index = DRIED, round((lit + 1) / 2 * 3)
            self.px[x, y] = shades[max(0, min(len(shades) - 1, index))]

    def image(self):
        img = Image.new("RGBA", (32, 32))
        for p, color in self.px.items():
            img.putpixel(p, color)
        return img


def icon():
    i = Icon()
    # Behind: two flaps seen from inside, then the stem that hangs from the crown
    i.band([(14, 8, 2.4), (10.5, 12, 2.9), (10.2, 17, 2.4), (11, 21.4, 0.9)], FLESH, FLESH[0], (0.3,), 0.14)
    i.band([(18, 8, 2.4), (21.5, 12, 2.9), (21.8, 17, 2.4), (21, 21.8, 0.9)], FLESH[:4], FLESH[0], (-0.3,), 0.14)
    i.band([(16, 8, 2.2), (16, 14, 1.7), (15.8, 21, 1.5), (16.6, 29.6, 1.7)], SKIN[1:], SKIN[0], (), 0.12)
    # In front: the two great flaps out to the sides, over the crown
    i.band([(16, 5.6, 2.2), (10, 5.7, 3.3), (5.2, 11.4, 3.1), (4.2, 18, 2.2), (5.2, 23.4, 0.8)], SKIN[1:], SKIN[0], (-0.2,), 0.13)
    i.band([(16, 5.6, 2.2), (22, 5.7, 3.3), (26.8, 11.4, 3.1), (27.8, 18.6, 2.2), (26.6, 24.4, 0.8)], SKIN[1:], SKIN[0], (0.2,), 0.13)
    i.band([(16, 5.4, 2.4), (16, 3.2, 1.5)], GREEN, DRIED[1])
    for x, y in ((8, 6), (5, 13), (24, 7), (27, 14), (28, 17), (11, 4)):
        i.px[x, y] = SKIN[1]
    return i.image()


# --- Model ---------------------------------------------------------------------------------------------------------

# A flap's middle line as (radius, height), and its half width at shares of its length
RISE = [(1.4, 12.4), (5.5, 15.3), (11.5, 15.6), (17.5, 13.0), (21.6, 8.4), (23.2, 3.4)]
WIDTH = [1.5, 4.6, 7.7, 7.4, 4.9, 1.3]
SHARES = (-1.0, -0.5, 0.0, 0.5, 1.0)
# Each flap's turn from straight ahead, its length and how far its tip hangs
FLAPS = [(37, 1.0, 0.0), (107, 0.94, -1.2), (181, 1.06, 0.8), (251, 0.9, -0.4), (322, 0.98, 1.0)]
THICK = 0.45


def flap(rig, number, turn, length, droop):
    a = math.radians(turn)
    # -Z ahead, +X right: out along the ground, and across to the flap's right
    out, right = (math.sin(a), -math.cos(a)), (math.cos(a), math.sin(a))
    rows = curve([(r * length, y - droop * (n / 5) ** 2, w) for n, ((r, y), w) in enumerate(zip(RISE, WIDTH))], 2)
    last = len(rows) - 1
    points = []
    for layer in (0, 1):
        for r, y, w in rows:
            for s in SHARES:
                # The skin arches over a ridge down its middle, its edges hanging
                drop = 2.6 * s * s * w / 7.7 - (0.35 if s == 0 else 0)
                points.append([out[0] * r + right[0] * s * w, y - drop - layer * THICK, out[1] * r + right[1] * s * w])
    columns = len(SHARES)
    at = lambda layer, r, c: (layer * (last + 1) + r) * columns + c
    faces = []
    for r in range(last):
        along = [points[at(0, r + 1, 2)][k] - points[at(0, r, 2)][k] for k in range(3)]
        for layer, label, up in ((0, "skin", -40), (1, "flesh", 40)):
            for c in range(columns - 1):
                ids = [at(layer, r, c), at(layer, r, c + 1), at(layer, r + 1, c + 1), at(layer, r + 1, c)]
                middle = [sum(points[i][k] for i in ids) / 4 for k in range(3)]
                # Seen from outside the flap: the flesh of a steep tip looks back at the stem
                behind = (-out[0] * 14, up, -out[1] * 14) if layer == 0 else (out[0] * 14, up, out[1] * 14)
                faces.append((label, ids, along, [middle[k] + behind[k] for k in range(3)]))
        for c in (0, columns - 1):
            ids = [at(0, r, c), at(0, r + 1, c), at(1, r + 1, c), at(1, r, c)]
            faces.append(("rim", ids, along, points[at(0, r, 2)]))
    faces.append(("rim", [at(0, last, 0), at(0, last, columns - 1), at(1, last, columns - 1), at(1, last, 0)], right_of(right),
                  points[at(0, last - 1, 2)]))

    def place(t):
        """A texel's share of the flap's length and of its half width there."""
        r = t.px * out[0] + t.pz * out[1]
        across = t.px * right[0] + t.pz * right[1]
        k = next((k for k in range(last) if rows[k + 1][0] >= r), last - 1)
        f = max(0.0, min(1.0, (r - rows[k][0]) / (rows[k + 1][0] - rows[k][0])))
        return (k + f) / last, across / max(0.6, rows[k][2] + (rows[k + 1][2] - rows[k][2]) * f), across

    def paint(t):
        along, share, across = place(t)
        out_share = abs(share)
        # The tip dries first, in a ragged line
        ragged = hash2(math.floor(across), number, 3) % 5 * 0.012
        if along > 0.93 - ragged:
            return DRIED[2 if along < 0.955 else 1]
        if t.face == "rim":
            return SKIN[2] if hash2(math.floor(along * 40), number) % 4 else DRIED[2]
        if t.face == "flesh":
            if out_share > 0.93:
                return SKIN[3]
            # Three strings run down the flesh, each broken where it lies against it
            string = min((abs(share - s), n) for n, s in enumerate((-0.55, 0.06, 0.6)))
            if string[0] < 0.055 and (math.floor(along * 14) + string[1] * 3 + number) % 4:
                return FLESH[1 if along > 0.7 else 2]
            # Pale down the middle of the hollow, darker into its rim and toward the crown
            return FLESH[2 if along < 0.14 or out_share > 0.86 else 4 if out_share < 0.45 and along < 0.7 else 3]
        if along < 0.1:
            return GREEN[1 if out_share > 0.6 else 2]
        if out_share > 0.95:
            return SKIN[1]
        # Freckles: short dashes along the flap, thicker toward the tip
        cell = hash2(math.floor(across * 1.0), math.floor(along * 24), number + 7) % 100
        if cell < 1 + 6 * along * along and along > 0.2:
            return DRIED[3] if cell % 3 else SKIN[1]
        # Three lengthwise planes: a light ridge, a lit left face, a darker right one, a seam between
        if abs(share) < 0.07:
            return SKIN[5]
        if abs(out_share - 0.5) < 0.045:
            return SKIN[2]
        shade = 4 if out_share < 0.5 else 3
        if along > 0.78:
            shade -= 1
        return SKIN[shade]

    rig.mesh("flap_%d" % number, "peel", points, faces, paint)


def right_of(right):
    return [right[0], 0, right[1]]


def tube(rig, name, rings, paint, sides=6):
    """rings: (x, y, z, radius) up the tube."""
    rig.loft(name, "peel", [[[x + r * math.cos(math.tau * n / sides), y, z + r * math.sin(math.tau * n / sides)]
                             for n in range(sides)] for x, y, z, r in rings], paint)


def model():
    rig = Rig("giant_banana_peel", 256, 2)
    rig.bone("peel", (0, 0, 0))
    for number, spec in enumerate(FLAPS):
        flap(rig, number, *spec)

    def stem(t):
        lit = t.nx < 0.3
        if t.py < -3.2 or t.face.startswith("cap"):
            return DRIED[1 if t.face.startswith("cap") else 3 if lit else 2]
        if t.py > 9.5:
            return GREEN[2 if lit else 1]
        if hash2(math.floor(t.px * 2 + t.pz * 2), math.floor(t.py * 2), 5) % 17 == 0:
            return SKIN[1]
        return SKIN[4 if t.nx < -0.3 else 3 if lit else 2]

    # The stem: a hair bent, cut off below the fists and swelling into the crown
    tube(rig, "stem", [(0, -4.6, 0.9, 1.25), (0, -3.2, 0.5, 1.0), (0, 0, 0, 0.95), (0, 5, -0.2, 1.15), (0, 9.5, 0, 1.7),
                       (0, 12.6, 0, 2.7)], stem)
    tube(rig, "crown", [(0, 11.6, 0, 3.1), (0, 13.4, 0, 2.5), (0.2, 14.8, 0.1, 1.2)],
         lambda t: DRIED[2 if t.ny > 0.9 else 3] if t.face.startswith("cap") or t.py > 14.3 else GREEN[1 if t.nx > 0.3 else 2])
    rig.save(ASSETS / "models" / "item" / "giant_banana_peel.bbmodel", {})


if __name__ == "__main__":
    picture = icon()
    picture.save(ASSETS / "textures" / "items" / "giant_banana_peel.png")
    print("giant_banana_peel.png:", len({c for _, c in picture.getcolors(1024) if c[3]}), "colors")
    model()
