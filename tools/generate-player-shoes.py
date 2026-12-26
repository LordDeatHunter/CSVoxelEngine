"""The shoes a player's character can wear: a data file, a paint and a model for each style.

Writes, for every style in STYLES:
  OpenGLTest/assets/data/look/shoes/<id>.json          its name and place in the list
  OpenGLTest/assets/models/player/shoes/<id>.png       what the shoe leaves of the foot and the trouser leg, in the body's UV layout
  OpenGLTest/assets/models/player/shoes/<id>.bbmodel   the shoe itself, with its texture <id>_model.png beside it

Grays take the player's shoe color (LookTint: 160 is the color itself), pure blues its accent, one part a shoe (the soles, the
laces, the fur: Accent), which comes in the color its material is drawn in here. Everything else (laces, brass, beads) is drawn
off gray and stays. A pure green texel in the paint is bare: the body's own skin shows there, whatever the trousers
painted (sandals, bare feet). The shoes are made for the foot of tools/generate-player-body.py and stop the run when two faces
would flicker or a piece would sink into the ground. Recorded in USER_TODO.md.
Run: python tools/generate-player-shoes.py [--check]
"""
import io
import json
import sys
from dataclasses import dataclass
from pathlib import Path

from PIL import Image

from player_shoe_kit import Ramp, Shoe, bbmodel, body_faces, flicker, noise, texture

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"
ART = ASSETS / "models" / "player" / "shoes"
DATA = ASSETS / "data" / "look" / "shoes"

# ---- materials ----

HIDE = Ramp((70, 92, 114, 136, 158, 182, 206, 230))     # the player's color
RUBBER = Ramp(((122, 116, 112), (160, 154, 146), (194, 188, 178), (220, 215, 204), (240, 236, 226)))
TREAD = Ramp(((30, 27, 30), (43, 39, 42), (58, 53, 54), (76, 70, 68), (98, 91, 86)))
WELT = Ramp(((66, 42, 30), (92, 60, 40), (120, 82, 53), (150, 107, 70), (182, 138, 94)))
CORK = Ramp(((112, 78, 50), (142, 104, 68), (170, 130, 88), (194, 156, 110), (216, 182, 136)))
LACE = Ramp(((140, 130, 114), (182, 172, 152), (214, 205, 184), (238, 231, 213)))
BRASS = Ramp(((96, 64, 28), (140, 98, 40), (184, 138, 58), (220, 178, 88), (244, 214, 136)))
FLEECE = Ramp(((150, 134, 116), (184, 168, 146), (212, 198, 176), (234, 224, 204), (248, 242, 228)))
BEADS = {"T": (62, 142, 148), "W": (226, 216, 190), "R": (176, 66, 48)}
BARE = (0, 160, 0)


@dataclass
class Accent:
    """The part of a shoe that takes the accent: what the page calls it, the color it comes in and its shades, in blues."""
    name: str
    color: str
    ramp: Ramp


def accent(name, ramp, base):
    """A material as an accent. Its color is the shade at base, the one it is mostly painted in, so it looks as drawn until the
    player picks another; the lighter shades stay near it, or a black sole would get pale patches."""
    levels = [round(160 * sum(shade) / sum(ramp[base])) if step < base else 160 + 18 * (step - base)
              for step, shade in enumerate(ramp)]
    return Accent(name, "#%02X%02X%02X" % ramp[base], Ramp((0, 0, level) for level in levels))

FACING = {"top": 0, "front": 0, "out": 0, "in": -0.5, "back": -0.6, "bottom": -2}


def matte(ramp=HIDE, base=4, seed=1, size=(1.7, 1.2, 2.3), rim=True, mark=None):
    """Cloth or leather: broad patches a step lighter and darker, darker where a wall meets what is below. The game's own light
    brightens what looks up, so level faces get no extra step, or a pale toe burns out.
    mark(texel, step) may move the step or return a color of its own."""
    def paint(t):
        patch = noise(t.point, size, seed)
        step = base + FACING[t.side] + (patch > 0.64) - (patch < 0.36)
        if rim and t.side != "top":
            step += (t.up < 0.25) - (t.down < 0.25)
        if t.x < 0.18 and t.side in ("front", "back", "top"):
            step -= 2       # the shadow between the feet, or a pair reads as one block
        if mark:
            step = mark(t, step)
        return step if isinstance(step, tuple) else ramp.at(step)
    return paint


def underside(ramp, paint):
    """One flat shade underneath, the shade the body's own sole is painted in: the two lie in one plane."""
    return lambda t: ramp[0] if t.side == "bottom" and t.y < 0.2 else paint(t)


def ribbed(ramp, base, width=0.5):
    """Knit and elastic: upright ribs."""
    def paint(t):
        across = t.x if t.side in ("front", "back") else t.z
        return ramp.at(base + FACING[t.side] + (1 if across % width < width / 2 else -1))
    return paint


def row(value, low, texels=1):
    """Whether a coordinate lies in the texels that start at low."""
    return low <= value < low + 0.25 * texels


def bars(shoe, places, height, paint, x0=0.75, x1=2.65, thick=0.13):
    """Laces across a slope whose height is height(z)."""
    for number, z in enumerate(places):
        a, b = z - 0.13, z + 0.13
        shoe.along(f"Lace {number}", [(a, x0, x1, height(a) - 0.1, height(a) + thick),
                                      (b, x0, x1, height(b) - 0.1, height(b) + thick)], paint, skip=("bottom", "back"))


def line(z0, y0, z1, y1):
    return lambda z: y0 + (y1 - y0) * (z - z0) / (z1 - z0)


def profile(*points):
    """A height by z, straight between the points."""
    def height(z):
        for (z0, y0), (z1, y1) in zip(points, points[1:]):
            if z <= z1:
                return line(z0, y0, z1, y1)(z)
        return points[-1][1]
    return height


def lace_paint(t):
    return LACE.at(2 + (t.side == "top") - (t.x % 0.75 < 0.25) - (t.side == "back"))


# ---- the styles ----

def sneakers():
    shoe = Shoe()
    trim = accent("Soles", RUBBER, 3)

    def sole(t, step):
        return HIDE.at(3) if t.side != "top" and row(t.y, 0.25) and t.z > -2.4 else step

    rubber = matte(trim.ramp, 3, 5, rim=False, mark=sole)
    shoe.along("Sole", [(-3.0, 0.45, 2.95, 0.14, 0.75), (-2.45, -0.16, 3.6, 0, 0.75), (1.5, -0.16, 3.6, 0, 0.75),
                        (2.05, 0.15, 3.3, 0.12, 0.75)], underside(trim.ramp, rubber))
    shoe.along("Bumper", [(-2.94, 0.55, 2.86, 0.5, 1.0), (-2.42, -0.1, 3.45, 0.5, 1.05), (-1.95, -0.1, 3.45, 0.5, 0.8)],
               matte(trim.ramp, 3, 6, rim=False), skip=("bottom",))

    def upper(t, step):
        if t.side in ("in", "out"):
            slant = t.z + 0.8 * (t.y - 0.6)
            if 0.0 <= slant < 0.5 or 0.85 <= slant < 1.35 and t.y < 1.6:
                return trim.ramp.at(3 if t.up > 0.3 else 4)
            if t.z > 1.25:
                return step - 2
        return step - 2 if t.side == "back" else step

    slope = line(-2.4, 1.22, -1.3, 2.05)
    shoe.along("Upper", [(-2.86, 0.68, 2.74, 0.5, 0.98, 0.1), (-2.4, -0.03, 3.36, 0.5, 1.22, 0.25), (-1.3, -0.04, 3.37, 0.5, 2.05), (0.9, -0.04, 3.37, 0.5, 1.85),
                         (1.86, -0.04, 3.37, 0.5, 2.4)], matte(seed=3, mark=upper), skip=("bottom",))
    shoe.rising("Tongue", [(1.6, 1.0, 2.4, -1.74, -1.3), (2.6, 0.9, 2.5, -1.86, -1.3)], matte(base=4, seed=4),
                skip=("bottom", "back"))
    bars(shoe, (-2.24, -1.88), slope, lace_paint, 0.8, 2.6)
    return shoe, trim.ramp, 1.75, trim


def high_tops():
    shoe = Shoe()
    trim = accent("Soles", RUBBER, 3)

    def sole(t, step):
        return HIDE.at(2) if t.side != "top" and row(t.y, 0.25) else step

    rubber = matte(trim.ramp, 3, 7, rim=False, mark=sole)
    shoe.along("Sole", [(-2.95, 0.4, 3.0, 0, 0.75), (-2.45, -0.16, 3.6, 0, 0.75), (1.6, -0.16, 3.6, 0, 0.75),
                        (1.98, 0.1, 3.35, 0, 0.75)], underside(trim.ramp, rubber))
    shoe.along("Toe cap", [(-2.8, 0.6, 2.8, 0.7, 1.15), (-2.35, 0, 3.32, 0.7, 1.45, 0.2), (-1.9, -0.1, 3.44, 0.7, 1.68, 0.25)],
               matte(trim.ramp, 3, 8, mark=lambda t, s: s - 2 if t.z > -2.12 else s), skip=("bottom",))

    def canvas(t, step):
        if t.side in ("in", "out") and t.z < -1.25 and t.y > 1.7 and (t.y - 1.75) % 0.75 < 0.25:
            return trim.ramp.at(1)
        if t.side == "back" and abs(t.x - 1.6) < 0.38:
            return step - 2
        return step

    shoe.along("Foot", [(-2.0, -0.04, 3.37, 0.7, 1.6), (-1.6, -0.04, 3.37, 0.7, 2.1), (-1.0, -0.04, 3.37, 0.7, 2.3)],
               matte(seed=9), skip=("bottom", "front", "back"))
    shoe.rising("Shaft", [(0.7, -0.09, 3.42, -1.72, 1.84), (3.0, -0.09, 3.42, -1.72, 1.8), (4.05, -0.1, 3.45, -1.76, 1.84)],
                matte(seed=9, mark=canvas), skip=("bottom",), cut=0.25)
    shoe.rising("Collar", [(3.75, -0.17, 3.53, -1.84, 1.93), (4.2, -0.17, 3.53, -1.84, 1.93)], matte(base=2, seed=10), cut=0.25)
    shoe.rising("Tongue", [(1.9, 0.75, 2.6, -2.0, -1.5), (4.6, 0.7, 2.65, -2.04, -1.5)], matte(base=4, seed=11),
                skip=("bottom", "back"))
    for number, y in enumerate((2.15, 2.75, 3.35)):
        shoe.box(f"Lace {number}", (0.45, y, -2.18), (2.9, y + 0.27, -1.7), lace_paint, skip=("back",))

    def badge(t):
        return HIDE.at(3) if max(abs(t.y - 2.75), abs(t.z - 0.1)) < 0.25 else trim.ramp.at(4 if t.y > 2.75 else 3)

    for side, x0, x1 in (("out", 3.3, 3.56), ("in", -0.2, 0.06)):
        inner = "in" if side == "out" else "out"
        shoe.rising(f"Badge {side}", [(2.0, x0, x1, -0.3, 0.5), (2.25, x0, x1, -0.65, 0.85), (3.25, x0, x1, -0.65, 0.85),
                                      (3.5, x0, x1, -0.3, 0.5)], badge, skip=(inner,))
    return shoe, trim.ramp, 3.75, trim


def ankle_boots():
    shoe = Shoe()
    trim = accent("Soles", WELT, 1)
    leather_sole = matte(trim.ramp, 1, 12, rim=False)
    shoe.along("Sole", [(-3.15, 0.9, 2.5, 0.1, 0.36), (-2.5, -0.1, 3.45, 0, 0.36), (0.55, -0.12, 3.52, 0, 0.36)],
               underside(trim.ramp, leather_sole))
    shoe.along("Heel", [(0.5, -0.12, 3.5, 0, 0.62), (1.98, 0, 3.4, 0, 0.62)],
               underside(trim.ramp, matte(trim.ramp, 1, 13, rim=False, mark=lambda t, s: s - 1 if row(t.y, 0.25) else s)))

    def vamp(t, step):
        return step - 1.5 if t.side == "top" and row(t.z, -2.5) else step

    shoe.along("Foot", [(-3.05, 1.0, 2.4, 0.3, 0.8), (-2.55, 0.1, 3.25, 0.3, 1.2, 0.2), (-1.7, -0.04, 3.38, 0.3, 1.7, 0.3),
                        (-1.2, -0.04, 3.38, 0.3, 2.3), (1.86, -0.04, 3.38, 0.3, 2.3)], matte(base=4, seed=14, mark=vamp),
               skip=("bottom",))
    shoe.rising("Shaft", [(0.9, -0.09, 3.43, -1.72, 1.79), (3.4, -0.09, 3.43, -1.8, 1.79)], matte(seed=14),
                skip=("bottom",), cut=0.25)
    for side, x0, x1 in (("out", 3.3, 3.5), ("in", -0.16, 0.06)):
        shoe.rising(f"Gusset {side}", [(1.35, x0, x1, -0.15, 0.3), (1.9, x0, x1, -0.6, 0.75), (3.4 - 0.05, x0, x1, -0.85, 1.0)],
                    ribbed(HIDE, 1), skip=("bottom", "in" if side == "out" else "out"))
    shoe.box("Pull tab", (1.25, 2.7, 1.7), (2.05, 3.85, 1.96), matte(trim.ramp, 3, 15))
    return shoe, trim.ramp, 3.0, trim


def high_boots():
    shoe = Shoe()
    trim = Accent("Cuffs", "#74492B", Ramp((0, 0, shade) for shade in HIDE))
    shoe.along("Sole", [(-3.1, 0.75, 2.65, 0.08, 0.36), (-2.5, -0.12, 3.5, 0, 0.36), (0.45, -0.14, 3.56, 0, 0.36)],
               underside(TREAD, matte(TREAD, 2, 16, rim=False)))
    shoe.along("Heel", [(0.4, -0.14, 3.54, 0, 0.85), (2.1, 0.05, 3.4, 0, 0.85)], underside(TREAD, matte(TREAD, 1, 17)))
    shoe.along("Foot", [(-3.0, 0.85, 2.55, 0.3, 0.85), (-2.5, 0.08, 3.3, 0.3, 1.3, 0.2), (-1.75, -0.04, 3.38, 0.3, 1.75, 0.3),
                        (-1.2, -0.04, 3.38, 0.3, 2.35), (1.9, -0.04, 3.38, 0.3, 2.35)], matte(seed=18), skip=("bottom",))

    def shaft(t, step):
        # The leather folds at the ankle, and a seam runs up the outside
        if t.y < 3 and t.side != "top":
            fold = (t.y + 0.35 * noise(t.point, (1.5, 9, 1.5), 20)) % 0.8
            step += -1 if fold < 0.27 else (1 if fold < 0.5 else 0)
        return step - 2 if t.side == "out" and row(t.z, 0) else step

    shoe.rising("Shaft", [(0.9, -0.09, 3.43, -1.72, 1.8), (2.6, -0.09, 3.43, -1.74, 1.78), (4.9, -0.12, 3.5, -1.86, 1.96)],
                matte(seed=19, size=(1.3, 2.6, 1.3), mark=shaft), skip=("bottom", "top"), cut=0.25)
    shoe.rising("Cuff", [(4.1, -0.2, 3.72, -2.1, 2.2), (5.45, -0.16, 3.62, -1.98, 2.08)],
                matte(trim.ramp, 5, 21, mark=lambda t, s: s - 2 if t.side != "top" and row(t.down, 0.25) else s), cut=0.3)
    shoe.rising("Strap", [(1.95, -0.17, 3.54, -1.86, 1.96), (2.45, -0.17, 3.54, -1.88, 1.96)],
                matte(trim.ramp, 2, 22), cut=0.25)
    buckle(shoe, 3.48, 3.72, 1.8, 2.6, -0.75, 0.15, trim.ramp)
    return shoe, TREAD, 5.25, trim


def buckle(shoe, x0, x1, y0, y1, z0, z1, strap=HIDE):
    """A square brass frame on a strap on the outside of the foot, the strap showing in it."""
    def frame(t):
        if t.side == "out" and t.rim > 0.25:
            return strap.at(1)
        return BRASS.at(3 if t.up < 0.25 or t.side == "top" else 2 if t.left > 0.25 else 1)
    shoe.box("Buckle", (x0, y0, z0), (x1, y1, z1), frame, skip=("in",))


def work_boots():
    shoe = Shoe()
    trim = accent("Laces", CORK, 3)

    def lugs(t, step):
        across = t.x if t.side in ("front", "back") else t.z
        return step - 2 if t.y < 0.5 and across % 0.75 < 0.25 else step + (t.y > 0.5)

    tread = underside(TREAD, matte(TREAD, 2, 23, rim=False, mark=lugs))
    shoe.along("Sole", [(-3.15, 0.35, 3.05, 0.12, 0.9), (-2.7, -0.2, 3.72, 0, 0.9), (0.2, -0.2, 3.72, 0, 0.9)], tread)
    shoe.along("Heel", [(0.45, -0.2, 3.72, 0, 0.9), (1.9, -0.2, 3.72, 0, 0.9), (2.25, 0.1, 3.4, 0, 0.9)], tread)
    shoe.along("Shank", [(0.1, -0.08, 3.6, 0.02, 0.84), (0.6, -0.08, 3.6, 0.02, 0.84)], lambda t: TREAD.at(0),
               skip=("bottom",))

    def stitched(t):
        across = t.x if t.side in ("front", "back") else t.z
        return trim.ramp.at(4 if across % 0.5 < 0.25 else 1)

    shoe.along("Welt", [(-3.05, 0.4, 3.0, 0.8, 1.12), (-2.6, -0.14, 3.64, 0.8, 1.12), (1.75, -0.14, 3.64, 0.8, 1.12),
                        (2.12, 0.12, 3.36, 0.8, 1.12)], stitched, skip=("bottom",))
    shoe.along("Toe", [(-2.95, 0.6, 2.8, 1.0, 1.6), (-2.6, 0.1, 3.4, 1.0, 2.05, 0.3), (-1.9, -0.13, 3.56, 1.0, 2.2, 0.35)],
               matte(base=4, seed=24), skip=("bottom",))

    def quarter(t, step):
        return step - 1.5 if t.side in ("in", "out") and row(t.z - 0.4 * t.y, -1.5) else step

    slope = line(-2.0, 2.05, -1.45, 2.75)
    shoe.along("Foot", [(-2.0, -0.05, 3.46, 1.0, 2.05), (-1.45, -0.05, 3.46, 1.0, 2.75), (1.95, -0.05, 3.46, 1.0, 2.75)],
               matte(base=3, seed=25, mark=quarter), skip=("bottom", "front"))
    shoe.rising("Shaft", [(1.0, -0.1, 3.52, -1.76, 1.88), (4.0, -0.1, 3.52, -1.82, 1.88)], matte(seed=25), skip=("bottom",), cut=0.25)
    shoe.rising("Collar", [(3.5, -0.17, 3.62, -1.9, 1.98), (3.75, -0.22, 3.72, -2.0, 2.1), (4.15, -0.22, 3.72, -2.0, 2.1),
                           (4.4, -0.17, 3.62, -1.9, 1.98)], matte(base=2, seed=26), cut=0.3)
    shoe.rising("Tongue", [(2.0, 0.85, 2.6, -1.96, -1.6), (4.7, 0.8, 2.65, -2.12, -1.6)], matte(base=4, seed=27),
                skip=("bottom", "back"))

    def cord(t):
        return trim.ramp.at(3 + (t.side == "top") - 2 * (t.x % 0.75 < 0.25))

    bars(shoe, (-1.82,), slope, cord, 0.55, 2.9)
    for number, y in enumerate((2.55, 3.1)):
        shoe.box(f"Cord {number}", (0.6, y, -2.18), (2.85, y + 0.27, -1.7), cord, skip=("back",))
        for side, x0 in (("in", 0.22), ("out", 2.93)):
            shoe.box(f"Hook {number} {side}", (x0, y - 0.05, -2.05), (x0 + 0.32, y + 0.3, -1.7),
                     lambda t: BRASS.at(2 + (t.side == "top")), skip=("back",))
    shoe.box("Pull loop", (1.3, 3.9, 1.95), (2.05, 4.85, 2.22), matte(trim.ramp, 2, 28))
    return shoe, TREAD, 4.0, trim


def sandals():
    shoe = Shoe()
    trim = accent("Footbeds", CORK, 3)
    shoe.along("Outsole", [(-2.55, 0.45, 2.85, 0, 0.27), (-2.1, -0.14, 3.5, 0, 0.27), (1.6, -0.14, 3.5, 0, 0.27),
                           (1.95, 0.2, 3.1, 0, 0.27)], underside(TREAD, matte(TREAD, 2, 29, rim=False)))
    shoe.along("Footbed", [(-2.5, 0.5, 2.8, 0.2, 0.52), (-2.05, -0.09, 3.44, 0.2, 0.52), (1.55, -0.09, 3.44, 0.2, 0.52),
                           (1.88, 0.25, 3.05, 0.2, 0.58)],
               matte(trim.ramp, 3, 30, size=(0.9, 0.6, 0.9), rim=False), skip=("bottom",))

    slope = line(-2.1, 1.08, -1.35, 1.68)
    for number, (a, b) in enumerate(((-2.0, -1.66), (-1.42, -1.1))):
        shoe.along(f"Toe strap {number}", [(a, -0.05, 3.35, 0.4, slope(a), 0.15), (b, -0.05, 3.35, 0.4, slope(b), 0.15)],
                   matte(seed=31 + number, base=4), skip=("bottom",))
    shoe.rising("Ankle strap", [(1.95, -0.1, 3.4, -1.76, 1.76), (2.5, -0.1, 3.4, -1.76, 1.76)], matte(seed=32, base=4))
    for side, x0, x1 in (("out", 3.0, 3.31), ("in", -0.05, 0.2)):
        shoe.along(f"Side strap {side}", [(0.75, x0, x1, 0.4, 2.1), (1.4, x0, x1, 0.4, 2.1)], matte(seed=33, base=3),
                   skip=("bottom", "top", "in" if side == "out" else "out"))
    shoe.box("Heel strap", (0.9, 0.4, 1.5), (2.3, 2.1, 1.7), matte(seed=34, base=3), skip=("bottom", "top", "front"))
    shoe.box("Thong", (1.22, 1.2, -1.69), (1.98, 2.1, -1.3), matte(seed=35, base=3), skip=("bottom", "top", "back"))
    buckle(shoe, 3.28, 3.52, 1.8, 2.65, -0.85, 0.05)
    return shoe, TREAD, None, trim


def loafers():
    shoe = Shoe()
    trim = accent("Soles", WELT, 1)
    shoe.along("Sole", [(-3.05, 0.95, 2.45, 0.06, 0.3), (-2.45, -0.06, 3.4, 0, 0.3), (0.65, -0.12, 3.5, 0, 0.3)],
               underside(trim.ramp, matte(trim.ramp, 1, 36, rim=False)))
    shoe.along("Heel", [(0.6, -0.12, 3.48, 0, 0.5), (1.92, 0, 3.4, 0, 0.5)],
               underside(trim.ramp, matte(trim.ramp, 0, 37, rim=False)))

    def apron(t, step):
        # The raised seam round the top of the toe
        edge = min(t.run, t.left)
        return step - 2 if t.side == "top" and (0.25 <= edge < 0.5 or t.z < -2.62) else step

    slope = line(-2.4, 1.2, -1.2, 1.92)
    shoe.along("Vamp", [(-2.95, 1.05, 2.35, 0.25, 0.72), (-2.4, 0.08, 3.26, 0.25, 1.2, 0.2), (-1.2, -0.04, 3.38, 0.25, 1.92, 0.25)],
               matte(seed=38, base=4, mark=apron), skip=("bottom", "back"))
    shoe.along("Quarter", [(-1.4, -0.09, 3.43, 0.25, 1.5), (0.9, -0.09, 3.43, 0.25, 1.35), (1.84, -0.04, 3.38, 0.25, 1.85)],
               matte(seed=39, base=4), skip=("bottom",))

    def penny(t, step):
        return HIDE.at(0) if t.side == "top" and abs(t.x - 1.66) < 0.5 and 0.25 < t.down < 0.5 else step

    a, b = -2.02, -1.45
    shoe.along("Strap", [(a, -0.14, 3.49, 0.25, slope(a) + 0.13, 0.25), (b, -0.14, 3.49, 0.25, slope(b) + 0.13, 0.25)],
               matte(seed=40, base=5, mark=penny), skip=("bottom",))
    return shoe, trim.ramp, 1.25, trim


def moccasins():
    shoe = Shoe()
    trim = accent("Fur", FLEECE, 3)
    # The sole lifts off the ground toward the point of the toe
    shoe.along("Sole", [(-3.72, 1.42, 1.96, 0.62, 0.8), (-3.3, 0.98, 2.4, 0.26, 0.5), (-2.75, 0.4, 2.98, 0.05, 0.3),
                        (-2.1, -0.16, 3.52, 0, 0.27), (1.55, -0.16, 3.52, 0, 0.27), (1.95, 0.4, 2.95, 0.04, 0.27)],
               underside(CORK, matte(CORK, 1, 41, rim=False)))

    def gathers(t, step):
        # The leather is gathered into the seam round the toe: short folds that run down from it
        fold = (t.z * 4 / 3) % 1 < 0.34
        return step - 1.5 if fold and t.z < -1.35 and (t.side == "top" or t.side in ("in", "out") and t.up < 0.3) else step

    top = profile((-3.9, 1.14), (-3.35, 1.1), (-2.75, 1.16), (-2.1, 1.38), (-1.3, 1.85))
    shoe.along("Foot", [(-3.9, 1.5, 1.88, 0.78, top(-3.9)), (-3.35, 0.98, 2.4, 0.42, top(-3.35), 0.15),
                        (-2.75, 0.45, 2.93, 0.2, top(-2.75), 0.3), (-2.1, -0.02, 3.4, 0.2, top(-2.1), 0.35),
                        (-1.3, -0.1, 3.44, 0.2, 1.85, 0.3), (1.5, -0.1, 3.44, 0.2, 1.85), (1.88, 0.3, 3.0, 0.2, 1.7)],
               matte(seed=42, base=3, mark=gathers), skip=("bottom",))

    def plug(t, step):
        if min(t.run, t.left) < 0.25 or t.side in ("in", "out"):
            return trim.ramp.at(3) if (t.z * 2) % 1 < 0.5 else HIDE.at(1)
        return step

    shoe.along("Plug", [(z, 1.68 - half, 1.68 + half, 0.9, top(z) + 0.14)
                        for z, half in ((-3.6, 0.1), (-3.05, 0.42), (-2.4, 0.74), (-1.35, 1.0))],
               matte(seed=43, base=4, mark=plug), skip=("bottom",))
    shoe.rising("Shaft", [(1.0, -0.05, 3.37, -1.68, 1.7), (3.2, -0.05, 3.37, -1.72, 1.7)], matte(seed=44, base=3),
                skip=("bottom",))

    def band(t, step):
        if t.side == "top" or not row(t.y, 2.75, 2):
            return step
        across = t.x if t.side in ("front", "back") else t.z
        return BEADS["WTWR"[int((across + 8) * 4) % 4] if t.y > 3 else "TTTW"[int((across + 8) * 4) % 4]]

    shoe.rising("Fringe top", [(2.6, -0.16, 3.52, -1.9, 1.94), (3.4, -0.12, 3.46, -1.82, 1.86)],
                matte(seed=45, base=5, mark=band), skip=("bottom",), cut=0.2)
    tassels(shoe)
    shoe.rising("Fleece", [(3.25, -0.18, 3.58, -1.95, 2.0), (3.5, -0.22, 3.66, -2.04, 2.08), (3.9, -0.18, 3.58, -1.92, 1.98)],
                matte(trim.ramp, 3, 46, size=(0.6, 0.45, 0.6), rim=False), cut=0.3)
    return shoe, CORK, 3.5, trim


def tassels(shoe):
    """The cut strips that hang from the band of a moccasin, every other one longer."""
    paint = matte(seed=47, base=4, size=(0.4, 2, 0.4))
    for number in range(5):
        low = 1.7 if number % 2 else 1.95
        x = 0.02 + 0.72 * number
        shoe.box(f"Front tassel {number}", (x, low, -1.86), (x + 0.42, 2.65, -1.62), paint, skip=("top", "back"))
        shoe.box(f"Back tassel {number}", (x, low, 1.6), (x + 0.42, 2.65, 1.9), paint, skip=("top", "front"))
        z = -1.64 + 0.69 * number
        shoe.box(f"Out tassel {number}", (3.2, low + 0.05, z), (3.49, 2.65, z + 0.42), paint, skip=("top", "in"))
        shoe.box(f"In tassel {number}", (-0.14, low + 0.05, z), (0.2, 2.65, z + 0.42), paint, skip=("top", "out"))


STYLES = [      # id, name, the color it comes in, how it is made
    ("none", "Barefoot", None, None),
    ("sneakers", "Sneakers", "#3A3436", sneakers),
    ("high_tops", "High-Tops", "#96382F", high_tops),
    ("loafers", "Loafers", "#5A3422", loafers),
    ("moccasins", "Moccasins", "#A8743E", moccasins),
    ("sandals", "Sandals", "#6A3E24", sandals),
    ("ankle_boots", "Ankle Boots", "#403230", ankle_boots),
    ("work_boots", "Work Boots", "#A06A38", work_boots),
    ("high_boots", "High Boots", "#5C3820", high_boots),
]


# ---- the foot under the shoe ----

SKIN = (224, 176)
SHINS = (128, 176)      # the left ends of the two shins' rectangles: four sides in rows 36..60, the sole's in 60..72
KNEE_ROW, SOLE_ROW = 36, 60
BARE_TO = 1.75          # how far up a bare foot shows below long trousers


def foot_paint(sole, top):
    """The body under a shoe: its dark inside up to the height top, and the shoe's own underside. Bare without a shoe."""
    paint = Image.new("RGBA", SKIN)
    first = SOLE_ROW - round((BARE_TO if top is None else top) * 4)
    for left in SHINS:
        side = BARE if top is None else HIDE.at(2)
        paint.paste((*side, 255), (left, first, left + 48, SOLE_ROW))
        paint.paste((*(sole[0] if sole else BARE), 255), (left + 12, SOLE_ROW, left + 24, SOLE_ROW + 12))
    return paint


# ---- files ----

def png(image):
    buffer = io.BytesIO()
    image.save(buffer, "PNG")
    return buffer.getvalue()


def lines(text):
    return text.replace("\n", "\r\n").encode("utf-8")


def problems(style, shoe):
    faces = [face for _, piece in shoe.pieces for face in piece]
    if min(p[1] for face in faces for p in face.points) < 0:
        yield f"{style} sinks into the ground"
    for one, two, side, at in flicker(shoe, body_faces()):
        yield f"{style}: {one} and {two} share a plane ({side}, {at})"


def files():
    """Every file by its path."""
    made, wrong = {}, []
    for order, (style, name, color, make) in enumerate(STYLES):
        shoe, sole, top, trim = make() if make else (None, None, None, None)
        entry = {"name": name, "order": order * 10, "paint": True}
        if shoe:
            entry |= {"model": True, "color": color, "accent": trim.color, "accentName": trim.name}
        made[DATA / f"{style}.json"] = lines(json.dumps(entry, indent=2) + "\n")
        made[ART / f"{style}.png"] = png(foot_paint(sole, top))
        if not shoe:
            continue
        wrong += problems(style, shoe)
        sheet = texture(shoe)
        made[ART / f"{style}_model.png"] = png(sheet)
        made[ART / f"{style}.bbmodel"] = lines(bbmodel(style, shoe, sheet))
        faces = sum(len(piece) for _, piece in shoe.pieces)
        print(f"{style}: {len(shoe.pieces)} pieces, {faces} faces a foot, {sheet.width}x{sheet.height}, "
              f"{len(sheet.getcolors(4096))} colors")
    if wrong:
        sys.exit("\n".join(wrong))
    return made


def main():
    made = files()
    if "--check" in sys.argv[1:]:
        stale = [path.name for path, data in made.items() if not path.exists() or path.read_bytes() != data]
        sys.exit(f"stale: {', '.join(stale)}" if stale else 0)
    for path, data in made.items():
        path.write_bytes(data)


if __name__ == "__main__":
    main()
