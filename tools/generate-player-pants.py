"""Draws the pants, shorts and skirts a player's character can wear: the paint laid over the body's skin (<id>.png), where the
cloth stands off the legs the model (<id>.bbmodel), and the style's file (assets/data/look/pants/<id>.json).

    python tools/generate-player-pants.py            writes assets/models/player/pants/ and assets/data/look/pants/
    python tools/generate-player-pants.py --check    compares them with what is there
    python tools/generate-player-pants.py kilt ...   only these styles

Gray is cloth in the color the player picks, pure blue (accent) the same in the piece's second color, anything else keeps its own
color. STYLES names the colors each one comes in. Belts are styles of the waist: here are only slim bands, inside every shirt
that is worn over the pants and outside every one tucked into a skirt. A skirt's cloth is in the group "Skirt", which
the game lays over the legs (SkirtDrape); its rows and columns are where it can bend."""

import io
import json
import math
import sys
from pathlib import Path

from PIL import Image

from player_pants_kit import (FACE, LEG_H, Model, accent, body_sheet, bump, noise, paint_hips, paint_leg, png, rand, smooth)

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"
ART, DATA = ASSETS / "models" / "player" / "pants", ASSETS / "data" / "look" / "pants"

HIPS = (0, 12, 0)
JOINTS = {"ThighR": (1.6, 12, 0), "ThighL": (-1.6, 12, 0), "ShinR": (1.6, 6, 0), "ShinL": (-1.6, 6, 0)}

STITCH, STITCH_DARK = accent(4), accent(3)

# Colors of their own: leather, brass
LEATHER = ((52, 34, 28), (78, 52, 38), (106, 72, 48), (136, 96, 62))
BRASS = ((112, 80, 40), (168, 128, 62), (214, 178, 98), (244, 220, 154))


# ---- paint over the legs and hips -------------------------------------------------------------------------------------------

def leg_paint(image, texel, rows=LEG_H):
    """texel(x, y, m) over both legs: x is where the light falls, m the same place counted so that 0..11 is the outer side,
    12..23 the front (12 outermost), 24..35 the inner side and 36..47 the back (47 outermost)."""
    paint_leg(image, "R", lambda x, y: texel(x, y, x), rows)
    paint_leg(image, "L", lambda x, y: texel(x, y, (35 - x) % 48), rows)


def leg_form(x, y, m):
    """The volume of a leg: each side lit from the upper left, the inner side and the lower leg darker."""
    across = x % FACE
    level = 0.55 * bump(across, 3, 4) - 0.75 * smooth((across - 8) / 3) - 0.5 * (y / LEG_H)
    if 24 <= m < 36:
        level -= 0.9
    return level


def fold(y, x, at, slope, depth, wave=0.0, seed=0):
    """A crease running across: dark in it, lit on the cloth bulging above it."""
    off = y - (at + slope * x + wave * noise(x, 0, 4, 1, (seed, at)))
    if abs(off) < 0.55:
        return -depth
    if -2.2 < off <= -0.55:
        return depth * 0.55
    return 0.0


def belted_hips(image, name, seam):
    """The hips of plain long trousers: a sewn waistband with belt loops, over cloth of the named weave."""
    def texel(x, y):
        level = 3.8 + 0.6 * noise(x, y, 5, 4, name, 96) - (seam if x in (31, 32) and y > 4 else 0)
        if y > 4:
            return level
        if x % 16 in (5, 6):
            return 5.4 - 1.4 * (y == 4)
        return level + (0.9 if y == 0 else -1.4 if y == 4 else 0.3)
    paint_hips(image, texel, 12)


def under_shorts(image):
    """What is under a skirt: plain dark shorts."""
    leg_paint(image, lambda x, y, m: 1.0 if y < 9 else 0.0, 10)
    paint_hips(image, lambda x, y: 1.4 + 0.6 * noise(x, y, 6, 4, "under", 96), 10)


def jeans():
    image = body_sheet()

    def leg(x, y, m):
        side, across = m // FACE, m % FACE
        level = 3.7 + leg_form(x, y, m) + 0.55 * noise(x + y * 0.5, y, 3, 5, "denim")
        level += 1.7 * bump(m, 17.5, 6) * bump(y, 11, 11) + 1.1 * bump(m, 17.5, 6) * bump(y, 26, 6)
        level += 1.1 * bump(m, 41.5, 6) * bump(y, 12, 9)
        if side == 1:
            level += sum(fold(y, across, at, -0.45, 1.3) for at in (6, 9.5)) if across > 4 else 0
            level += fold(y, across, 22, 0.18, 1.0) if 2 < across < 11 else 0
        if side == 3:
            level += sum(fold(y, across, at, 0.12, 1.4, 1.0, "knee") for at in (22, 25.5))
        level += fold(y, x, 34, 0, 1.3, 1.6, "ankle") if y < 36 else 0
        if side == 0 and across in (5, 6):
            level += -1.7 if across == 5 else 0.7
        if side == 0 and across == 7 and y % 3:
            return STITCH_DARK
        if side == 1 and (across, y) in {(0, 5), (1, 5), (2, 4), (3, 3), (4, 2), (4, 1), (4, 0)}:
            return STITCH
        if side == 3 and 2 <= across <= 9:
            low = 8 if across in (5, 6) else 7
            if y == low or y < low and across in (2, 9):
                return STITCH if (across + y) % 4 else STITCH_DARK
            if y < low:
                level += 0.7 - (1.2 if y == 3 + abs(across - 5.5) // 2 else 0)
        # Turned up once at the ankle: the paler inside of the denim over its own shadow
        if y in (36, 37, 38, 39, 40):
            return 5.6 + 0.5 * leg_form(x, y, m) - (1.6 if y == 40 else 0) + (0.8 if y == 36 else 0)
        return level - (1.5 if y in (35, 41) else 0)
    leg_paint(image, leg)

    def hips(x, y):
        level = 3.6 + 0.6 * noise(x, y, 4, 4, "yoke", 96) - 0.5 * smooth((x % 16 - 11) / 4)
        front = x - 31.5
        if y < 5:
            if y == 4 and x % 3:
                return STITCH
            if min(abs(front) - 9.5, abs(x - 80) - 0.5, key=abs) in (-0.5, 0.5):
                return STITCH_DARK if y in (0, 4) else 5.4
            if abs(front) < 1.5 and 1 <= y <= 3:
                return BRASS[3 if (front < 0 and y == 1) else 2 if y < 3 else 1]
            return level + (1.0 if y == 0 else 0.3)
        if abs(front) < 1:
            return level - 1.6 * (front < 0)
        if abs(front - 3.5) < 1 and y < 10 and y % 3:
            return STITCH
        return level
    paint_hips(image, hips, 12)
    return image, None


def trousers():
    image = body_sheet()

    def leg(x, y, m):
        side, across = m // FACE, m % FACE
        level = 3.9 + leg_form(x, y, m) * 1.15 + 0.4 * noise(x, y, 5, 12, "wool")
        # The pressed crease down the front and the back: a lit edge with its shadow beside it
        if side in (1, 3):
            crease = x % FACE - 5.5
            level += 1.3 if crease == -0.5 else -1.1 if crease == 0.5 else 0
        level += fold(y, across, 3 + 2 * side, 0.7, 0.8) if side == 1 and across > 6 else 0
        level += sum(fold(y, x, at, 0, 0.9, 2.0, "break") for at in (36, 39)) if side != 1 or abs(across - 5.5) > 1 else 0
        # The satin stripe down the outer seam
        if side == 0 and across in (5, 6):
            return accent(4.3 + 0.7 * leg_form(x, y, m) + (0.6 if across == 5 else -0.4))
        if side == 0 and across in (4, 7):
            level -= 0.8
        if side == 1 and y < 7 and across == y // 3:
            level -= 2.2
        if side == 1 and y < 7 and across == y // 3 + 1:
            level += 0.9
        # Turned-up hems
        if y == 42:
            level -= 1.6
        if y > 42:
            level += 0.9
        return level
    leg_paint(image, leg)
    belted_hips(image, "wool", 1.6)
    return image, None


def tube(model, part, levels, sheet, texel):
    """A loose trouser leg: rings at (height, how far it stands off the leg), closed at both ends."""
    side = 1 if part.endswith("R") else -1
    model.part(part, JOINTS[part])

    def ring(y, off):
        # The shin's inner side leans out, so it shares no plane with the thigh's, the other leg's or a shoe's
        inner, outer = 0.05 if part.startswith("Thigh") else 0.02 + (7 - y) * 0.024, 3.2 + off
        xs = (outer, inner) if side > 0 else (-inner, -outer)
        return [(xs[0], y, 1.6 + off), (xs[0], y, -1.6 - off), (xs[1], y, -1.6 - off), (xs[1], y, 1.6 + off)]
    top, bottom = levels[0][0], levels[-1][0]
    width, height = sheet
    at = model.patch(width, height, texel)
    rings = [ring(*level) for level in levels]
    model.rounds(part, rings, [(top - y) / (top - bottom) for y, _ in levels], at, sheet)
    shade = model.patch(4, 4, lambda x, y: 0.6)
    uvs = ((shade[0], shade[1]), (shade[0], shade[1] + 4), (shade[0] + 4, shade[1] + 4), (shade[0] + 4, shade[1]))
    model.quad(part, (rings[0][0], rings[0][1], rings[0][2], rings[0][3]), uvs)
    model.quad(part, (rings[-1][1], rings[-1][0], rings[-1][3], rings[-1][2]), uvs)


def turned(side, x, width):
    """A tube's column counted as leg_paint counts m, on the scale of 48."""
    m = int(x * 48 / width)
    return m if side == "R" else (35 - m) % 48


def shorts():
    image = body_sheet()
    leg_paint(image, lambda x, y, m: 1.5, 20)
    paint_hips(image, lambda x, y: 4 + 0.6 * noise(x, y, 5, 4, "jersey", 96), 12)
    model = Model("shorts", 128, 96)
    for side in "RL":
        def cloth(x, y, side=side):
            m = turned(side, x, 60)
            face, across = m // FACE, m % FACE
            level = 4.2 + leg_form(int(x * 48 / 60), y, m) + 0.6 * noise(x, y, 4, 7, ("jersey", side))
            level += sum(fold(y, across, at, slope, 1.2, 1.0, at) for at, slope in ((5, 0.7), (11, 0.5))) if face in (1, 3) else 0
            if face == 0 and 4 <= across <= 7:
                return accent(4.6 - (0.9 if m % 12 == 7 else 0) - (1 if y > 20 else 0))
            if face == 0 and across in (3, 8):
                level -= 1.3
            if y == 20:
                level -= 1.6
            if y > 20:
                level += 0.5
            return level
        tube(model, "Thigh" + side, ((12.3, 0.3), (9.5, 0.55), (6.5, 0.85)), (60, 23), cloth)
    waistband(model, cord=True)
    return image, model


def waistband(model, cord=False, low=11.96, high=12.95):
    """A gathered elastic waist close round the hips, under every shirt. The ends of its cord hang out
    below their hems and go with the thighs, as a long top's flaps over them do."""
    model.part("Torso", HIPS)

    def gathers(x, y, w, h):
        return 4.2 + (0.9 if x % 3 == 0 else -0.9 if x % 3 == 2 else 0) + (0.7 if y == 0 else -1.0 if y == h - 1 else 0)
    model.box("Torso", (-4.08, low, -2.1), (4.08, high, 2.1),
              {"side": gathers, "up": lambda x, y, w, h: 5, "down": lambda x, y, w, h: 0.6})
    if not cord:
        return
    for side, x, bottom in (("L", -0.75, 10.0), ("R", 0.35, 10.5)):
        model.box("Thigh" + side, (x, bottom, -2.15), (x + 0.4, 11.7, -1.85),
                  {"all": lambda i, j, w, h: accent(3 if j >= h - 2 or i else 5)}, skip=("south",))


def cargo():
    image = body_sheet()

    def leg(x, y, m):
        side, across = m // FACE, m % FACE
        level = 3.8 + leg_form(x, y, m) + 0.7 * noise(x, y, 5, 5, "canvas")
        level += 0.9 * bump(m, 17.5, 6) * bump(y, 11, 9)
        if side == 1 and 19 <= y <= 30:
            # A second layer over the knee
            if y in (19, 30) or across in (1, 10):
                level -= 1.6
            elif y in (20, 29) and across % 2:
                return accent(level + 1.6)
            else:
                return accent(level + 0.6)
        elif side != 1:
            level += sum(fold(y, across, at, 0.15, 1.3, 1.5, "canvas") for at in (21, 25))
        level += sum(fold(y, x, at, 0, 1.3, 2.4, "stack") for at in (34, 37.5))
        if side == 0 and across == 6:
            level -= 1.4
        if side == 3 and 2 <= across <= 9 and y < 9:
            level += -1.7 if y in (2, 8) or across in (2, 9) else 0.6
        if y in (41, 42):
            level += -1.8 if y == 41 else 0.8
        return level
    leg_paint(image, leg)
    belted_hips(image, "canvas", 1.2)
    model = Model("cargo", 96, 96)
    for side, s in (("R", 1), ("L", -1)):
        part = "Thigh" + side

        def block(name, x0, x1, y0, y1, z, flap=False, outer="east" if s > 0 else "west"):
            def body(x, y, w, h):
                level = 4.3 + 0.5 * noise(x, y, 4, 4, ("pocket", side, name)) - 0.9 * (y / h) + 0.5 * bump(x, 2, 3)
                edge = x in (0, w - 1) or y in (0, h - 1)
                if flap:
                    if y == h - 2 and abs(x - (w - 1) / 2) <= 1:
                        return accent(7 if x < w / 2 - 0.5 else 2)
                    return accent(level + (0.8 if y == 0 else -1.3 if y == h - 1 else 0.2))
                if abs(x - (w - 1) / 2) < 0.6:
                    level -= 1.2
                return level - (1.2 if edge else 0)
            low = (x0, y0, -z) if s > 0 else (-x1, y0, -z)
            high = (x1, y1, z) if s > 0 else (-x0, y1, z)
            joint = "Shin" + side if name == "shin" else part
            model.part(joint, JOINTS[joint])
            model.box(joint, low, high, {outer: body, "up": lambda x, y, w, h: 5.2, "down": lambda x, y, w, h: 0.8,
                                         "side": lambda x, y, w, h: 3.0 - 1.2 * (y == h - 1)},
                      skip=("west" if s > 0 else "east",))
        block("thigh", 3.0, 3.72, 6.9, 9.8, 1.25)
        block("flap", 3.0, 3.98, 9.3, 10.4, 1.45, flap=True)
        block("shin", 3.0, 3.6, 3.3, 5.0, 0.95)
    return image, model


def baggy():
    image = body_sheet()
    leg_paint(image, lambda x, y, m: 1.5)
    paint_hips(image, lambda x, y: 4 + 0.6 * noise(x, y, 5, 4, "fleece", 96), 12)
    model = Model("baggy", 160, 112)
    for side in "RL":
        def cloth(x, y, w, rows, folds, side=side):
            m = turned(side, x, w)
            face, across = m // FACE, m % FACE
            level = 4.2 + leg_form(int(x * 48 / w), y, m) * 1.2 + 0.4 * noise(x, y, 8, 6, ("fleece", side, rows), w)
            level += sum(fold(y, x if n % 2 else w - x, at, slope, 1.3, 1.4, (side, n)) for n, (at, slope) in enumerate(folds))
            if face == 0 and across == 6:
                level -= 1.2
            return level
        tube(model, "Thigh" + side, ((12.3, 0.3), (10.2, 0.46), (8, 0.85), (5.6, 0.82)), (68, 27),
             lambda x, y: cloth(x, y, 68, 27, ((9, 0.09), (19, 0.06))))

        def low(x, y):
            level = cloth(x, y, 68, 26, ((9, 0.05), (15, 0.03)))
            return level + (0.9 if x % 3 == 0 else -0.9 if x % 3 == 2 else 0) - 0.4 if y >= 21 else level
        tube(model, "Shin" + side, ((7, 0.3), (5.6, 0.62), (4, 0.92), (2.5, 1.1), (1.7, 0.6), (0.7, 0.6)), (68, 26), low)
    waistband(model, cord=True)
    return image, model


def gi_pants():
    """The loose cotton trousers of a gi, wide and straight, ending above the ankle."""
    image = body_sheet()
    leg_paint(image, lambda x, y, m: 2.0, 36)
    paint_hips(image, lambda x, y: 4 + 0.5 * noise(x, y, 5, 4, "cotton", 96), 12)
    model = Model("gi_pants", 160, 112)
    for side in "RL":
        def cloth(x, y, rows, folds, side=side):
            m = turned(side, x, 68)
            face, across = m // FACE, m % FACE
            level = 4.4 + leg_form(int(x * 48 / 68), y, m) + 0.35 * noise(x, y, 8, 7, ("cotton", side, rows), 68)
            level += sum(fold(y, across, at, slope, 1.0) for at, slope in folds) if face in (1, 3) and 2 < across < 11 else 0
            # Long hanging folds beside the crease of the leg
            level += 0.9 * bump(m, 15.5, 1.8) + 0.8 * bump(m, 44, 1.8) + (0.5 if 24 <= m < 36 else 0)
            return level - (0.9 if face == 0 and across == 6 else 0)
        tube(model, "Thigh" + side, ((12.3, 0.3), (10.2, 0.5), (8, 0.74), (5.6, 0.8)), (68, 27),
             lambda x, y: cloth(x, y, 27, ((9, 0.35),)))

        def low(x, y):
            # Rows of stitches round the wide hem
            return cloth(x, y, 19, ((6, 0.12),)) - (1.0 if y in (14, 16) else -0.4 if y > 16 else 0)
        tube(model, "Shin" + side, ((7, 0.3), (5.6, 0.62), (4, 0.84), (2.39, 0.96)), (68, 19), low)
    waistband(model)
    return image, model


# ---- skirts -----------------------------------------------------------------------------------------------------------------

class Skirt:
    """The cloth of a skirt: columns round a cut-cornered box, folded in and out, down rows of heights."""

    def __init__(self, model, front, side, corner, fold_at, share=0.5):
        """front, side and corner are columns per wall; fold_at(i) is how far column i stands out (0..1); an odd column sits at
        share of the way through its fold."""
        self.model = model
        model.part("Skirt", HIPS)
        self.walls = (side, corner, front, corner, side, corner, front, corner)
        self.count = sum(self.walls)
        self.fold_at = fold_at
        self.share = share
        self.across = [self.place(i) / self.count for i in range(self.count + 1)]

    def place(self, i):
        return i if i % 2 == 0 else i - 1 + 2 * self.share

    def ring(self, y, half_x, half_z, depth, inset=0.0):
        half_x, half_z = half_x - inset, half_z - inset
        cx, cz = 0.75, 1.0
        x, z = half_x, half_z
        corners = [(x, z - cz), (x, cz - z), (x - cx, -z), (cx - x, -z), (-x, cz - z), (-x, z - cz), (cx - x, z), (x - cx, z)]
        points = []
        for i in range(self.count):
            wall, along = 0, self.place(i)
            while along >= self.walls[wall]:
                along -= self.walls[wall]
                wall += 1
            (x0, z0), (x1, z1) = corners[wall], corners[(wall + 1) % 8]
            t = along / self.walls[wall]
            px, pz = x0 + (x1 - x0) * t, z0 + (z1 - z0) * t
            out = depth * self.fold_at(i)
            nx, nz = px / half_x ** 2, pz / half_z ** 2
            size = math.hypot(nx, nz)
            points.append((px + nx / size * out, y, pz + nz / size * out))
        return points

    def relief(self, column):
        """How far the cloth stands out at a place between columns."""
        for i in range(self.count):
            a, b = self.across[i] * self.count, self.across[i + 1] * self.count
            if a <= column < b:
                t = (column - a) / (b - a)
                return self.fold_at(i) * (1 - t) + self.fold_at((i + 1) % self.count) * t
        return self.fold_at(0)

    def slope(self, column):
        return (self.relief((column + 0.35) % self.count) - self.relief((column - 0.35) % self.count)) / 0.7

    def cloth(self, rows, width, texel):
        """rows are (height, half width, half depth, fold depth) from the waist to the hem; texel(x, y, column, t)."""
        top, bottom = rows[0][0], rows[-1][0]
        height = round((top - bottom) * 4)
        spans = [(top - row[0]) / (top - bottom) for row in rows]
        outer, inner = [self.ring(*row) for row in rows], [self.ring(*row, inset=0.16) for row in rows]
        columns = [(x + 0.5) * self.count / width for x in range(width)]
        at = self.model.patch(width, height, lambda x, y: texel(x, y, columns[x], y / (height - 1)))
        self.model.rounds("Skirt", outer, spans, at, (width, height), self.across)
        lining = self.model.patch(width, height, lambda x, y: 0.4 + 1.3 * y / height + 0.5 * self.relief(columns[x]))
        self.model.rounds("Skirt", inner, spans, lining, (width, height), self.across)
        hem = self.model.patch(width, 1, lambda x, y: 2.6)
        self.model.rounds("Skirt", (outer[-1], inner[-1]), (0, 1), hem, (width, 1), self.across)


def skirt_band(model, texel, up=5.0):
    """The waistband of a skirt, over the shirt: its cloth comes out from under it."""
    model.part("Torso", HIPS)
    model.box("Torso", (-4.4, 11.65, -2.42), (4.4, 13.25, 2.42),
              {"side": texel, "up": lambda x, y, w, h: up, "down": lambda x, y, w, h: 0.6})


def sewn_band(x, y, w, h):
    return 4.4 + 0.5 * noise(x, y, 6, 3, "band") + (1.0 if y == 0 else -1.5 if y == h - 1 else 0)


def short_skirt():
    image = body_sheet()
    under_shorts(image)
    model = Model("skirt", 128, 112)
    weights = {2: 1, 6: 0, 8: 0, 12: 1}

    def folds(i):
        return weights.get(i, 0.9 if i % 4 == 2 and i > 13 else 0.15 if i % 2 else 0)
    cloth = Skirt(model, 8, 4, 1, folds)

    def texel(x, y, column, t):
        level = 4.3 + 1.7 * cloth.slope(column) - 0.9 * (1 - cloth.relief(column)) * t + 0.5 * noise(x, y, 3, 9, "drill", 112)
        level += 0.8 * (1 - t) - 0.3 - (1.6 if y == 0 else 0)
        # The button row down the middle of the front (column 9), and a patch pocket to each side of it
        off = x - 35.5
        if abs(off) < 2.6 and abs(off) > 1.6:
            level -= 1.3
        if abs(off) < 1 and y % 5 in (2, 3):
            return accent(5 if y % 5 == 2 and off < 0 else 2.6 if off < 0 or y % 5 == 2 else 0.6)
        if 5 <= abs(off) <= 12 and 5 <= y <= 13:
            if y == 13 or abs(off) in (5.5, 11.5):
                return level - 1.5
            level += 1.1 if y == 5 else -0.9 if y == 7 else 0.4
        if y == 21:
            level -= 1.3
        return level + (0.7 if y > 21 else 0)
    cloth.cloth(((12.8, 4.2, 2.2, 0), (11.2, 4.28, 2.4, 0.1), (9.4, 4.45, 2.7, 0.25), (7.8, 4.65, 3.0, 0.4), (6.7, 4.8, 3.2, 0.5)),
                112, texel)
    skirt_band(model, sewn_band)
    return image, model


def pleated_skirt():
    image = body_sheet()
    under_shorts(image)
    model = Model("pleated_skirt", 144, 112)
    cloth = Skirt(model, 12, 6, 2, lambda i: i % 2, 0.72)

    def texel(x, y, column, t):
        pleat = (column / 2) % 1
        level = 4.9 - 1.1 * pleat + 0.45 * noise(x, y, 3, 8, "pleat", 132) - 0.4 * t
        if pleat > 0.72:
            level = 1.6 - 0.8 * t + 1.2 * (1 - t)
        elif pleat < 0.12:
            level += 0.9
        if y == 0:
            level -= 1.6
        # Two woven stripes above the hem
        if y in (16, 17, 19):
            return accent(4.4 if pleat <= 0.72 else 2)
        return level
    cloth.cloth(((12.8, 4.15, 2.15, 0.05), (11.2, 4.25, 2.35, 0.25), (9.4, 4.45, 2.75, 0.42), (7.8, 4.65, 3.1, 0.55), (6.9, 4.8, 3.3, 0.62)),
                132, texel)
    skirt_band(model, sewn_band)
    return image, model


def kilt():
    image = body_sheet()
    under_shorts(image)
    model = Model("kilt", 144, 128)

    # Pleats at the sides and the back, a flat apron in front (columns 8 to 20)
    def folds(i):
        return 0.55 if 8 <= i <= 20 else i % 2
    cloth = Skirt(model, 12, 6, 2, folds, 0.7)

    def band(p):
        p %= 18
        return -1.5 if p < 6 else 0.9 if p in (11, 12) else 0.0

    def texel(x, y, column, t):
        apron = 8 <= column < 20
        level = 4.4 + band(x + 3) + band(y + 2) + 0.35 * noise(x, y, 4, 4, "wool", 132)
        if (x + 3) % 18 == 9 or (y + 2) % 18 == 9:
            return accent(4) if apron or (column / 2) % 1 < 0.7 else level - 2
        if not apron:
            pleat = (column / 2) % 1
            level += 0.4 - 0.7 * pleat if pleat < 0.7 else -2.0
        if y == 0:
            level -= 1.5
        # The apron's open edge with its fringe
        if 19 <= column < 20:
            return level + (1.6 if y % 2 else -1.4)
        return level - (1.4 if y == 25 else 0)
    cloth.cloth(((12.8, 4.2, 2.2, 0.05), (11.2, 4.28, 2.38, 0.2), (9.4, 4.42, 2.6, 0.34), (7.4, 4.58, 2.85, 0.46), (6.2, 4.7, 3.0, 0.5)),
                132, texel)
    skirt_band(model, lambda x, y, w, h: sewn_band(x, y, w, h) - 1.2)

    def pouch(x, y, w, h):
        fur = ((92, 80, 70), (134, 118, 102), (176, 160, 140), (214, 202, 184))
        if y < 3:
            return LEATHER[3 if y == 0 else 2 if x < w - 2 else 1]
        if y == 3:
            return BRASS[2 if abs(x - (w - 1) / 2) < 1 else 1]
        strand = 2.2 - 1.4 * y / h + 1.1 * noise(x, y, 1.4, 4, "fur") + (0.6 if x < w / 2 else -0.4)
        return fur[min(3, max(0, round(strand)))]
    # In two halves, so it can bend where the cloth does between the legs
    for low, high, inner, shift in ((0, 1.25, "west", 0), (-1.25, 0, "east", 5)):
        model.box("Skirt", (low, 7.5, -3.75), (high, 10.3, -2.95),
                  {"north": lambda x, y, w, h, shift=shift: pouch(x + shift, y, 2 * w, h), "up": lambda x, y, w, h: LEATHER[3],
                   "all": lambda x, y, w, h: LEATHER[1] if y < 3 else (112, 98, 86)}, skip=("south", inner))
    return image, model


def long_skirt():
    image = body_sheet()
    under_shorts(image)
    model = Model("long_skirt", 160, 128)
    cloth = Skirt(model, 12, 6, 2, lambda i: 0.0 if i % 2 else 0.6 + 0.4 * rand("gather", i))

    def texel(x, y, column, t):
        level = 4.2 + 1.5 * cloth.slope(column) * (0.35 + 0.65 * t) - 0.8 * (1 - cloth.relief(column)) * t
        level += 0.55 * noise(x, y, 3, 14, "linen", 132) + 0.7 * (1 - t) - 0.2
        if y < 2:
            level -= 1.6 - 0.8 * y
        # A broad woven border over the hem
        if y in (33, 40):
            return accent(4.4 if cloth.slope(column) > -0.2 else 3)
        if 33 < y < 40:
            diamond = abs((x % 6) - 2.5) + abs(y - 36.5)
            return accent(4 + 0.8 * cloth.slope(column)) if diamond < 2.1 else 1.8 + 0.8 * cloth.slope(column)
        return level - (1.4 if y == 43 else 0)
    cloth.cloth(((12.8, 4.2, 2.2, 0), (11, 4.3, 2.45, 0.2), (9, 4.45, 2.75, 0.4), (7.2, 4.6, 3.0, 0.5), (6, 4.72, 3.15, 0.55),
                 (4.4, 4.9, 3.35, 0.65), (3, 5.05, 3.5, 0.72), (1.8, 5.2, 3.65, 0.8)), 132, texel)
    skirt_band(model, lambda x, y, w, h: sewn_band(x, y, w, h) - (0.9 if x % 4 == 3 else 0))
    return image, model


def ruffled_skirt():
    """Two short tiers over leggings in the accent."""
    image = body_sheet()

    def leggings(x, y, m):
        side, across = m // FACE, m % FACE
        level = 3.2 + leg_form(x, y, m) + 0.35 * noise(x, y, 4, 9, "knit")
        level += 1.6 * bump(across, 4, 3) * (0.6 + 0.4 * bump(y, 14, 16)) if side in (0, 1) else 0.7 * bump(across, 4, 3)
        level += 0.9 * bump(m, 17.5, 5) * bump(y, 25, 4)
        if side == 3:
            level += sum(fold(y, across, at, 0.1, 0.9) for at in (23, 26))
        return accent(level)
    leg_paint(image, leggings)
    paint_hips(image, lambda x, y: accent(3.2 + 0.6 * noise(x, y, 6, 4, "knit", 96)), 10)
    model = Model("ruffled_skirt", 144, 128)

    def tier(name, rows):
        cloth = Skirt(model, 12, 6, 2, lambda i: 0.0 if i % 2 else 0.55 + 0.45 * rand(name, i))

        def texel(x, y, column, t):
            level = 4.5 + 1.6 * cloth.slope(column) * (0.3 + 0.7 * t) - 1.0 * (1 - cloth.relief(column)) * (0.3 + 0.7 * t)
            level += 0.45 * noise(x, y, 3, 7, name, 132) + 0.5 * t - (1.5 if y == 0 else 0)
            last = round((rows[0][0] - rows[-1][0]) * 4) - 1
            return 6.6 if y == last and cloth.slope(column) > -0.5 else level - (1.2 if y == last - 1 else 0)
        cloth.cloth(rows, 132, texel)
    tier("upper", ((12.8, 4.2, 2.2, 0), (11.4, 4.3, 2.42, 0.14), (9.9, 4.6, 2.95, 0.6), (9, 4.8, 3.25, 0.8)))
    tier("lower", ((10.9, 4.2, 2.3, 0.05), (9.4, 4.4, 2.6, 0.2), (8, 4.7, 3.05, 0.6), (6.9, 4.95, 3.4, 0.85)))
    skirt_band(model, lambda x, y, w, h: sewn_band(x, y, w, h) - 1.4)
    return image, model


# id: name, what draws it, whether it hides the legs down to the shoes, the color it comes in, its accent's color and what that
# colors
STYLES = {
    "jeans": ("Jeans", jeans, True, "#2B62AE", "#C6A06A", "Stitching"),
    "trousers": ("Trousers", trousers, True, "#5B5461", "#2C2A33", "Side Stripe"),
    "cargo": ("Cargo Pants", cargo, True, "#74734A", "#4E4B38", "Patches"),
    "baggy": ("Baggy Pants", baggy, True, "#59407F", "#E2DED0", "Drawstring"),
    "gi_pants": ("Gi Pants", gi_pants, False, "#D9D3C5"),
    "shorts": ("Shorts", shorts, False, "#C0453C", "#E2DED0", "Stripe"),
    "skirt": ("Button Skirt", short_skirt, False, "#9A6638", "#E0C9A2", "Buttons"),
    "pleated_skirt": ("Pleated Skirt", pleated_skirt, False, "#2B3C5E", "#E9E4D6", "Stripes"),
    "kilt": ("Kilt", kilt, False, "#97323A", "#DEC880", "Lines"),
    "ruffled_skirt": ("Ruffled Skirt", ruffled_skirt, True, "#C66A98", "#5A3558", "Leggings"),
    "long_skirt": ("Long Skirt", long_skirt, False, "#3E7A5A", "#E6D9B0", "Border"),
}


def files(names):
    for name in names:
        title, draw, covers, color, *second = STYLES[name]
        image, model = draw()
        yield ART / f"{name}.png", png(image)
        if model:
            yield ART / f"{name}.bbmodel", model.build().encode().replace(b"\n", b"\r\n")
        style = {"name": title, "order": 10 * list(STYLES).index(name), "paint": True, "model": model is not None, "color": color,
                 **dict(zip(("accent", "accentName"), second)), "coversLegs": covers}
        style = {key: value for key, value in style.items() if value is not False}
        yield DATA / f"{name}.json", (json.dumps(style, indent=2) + "\n").encode().replace(b"\n", b"\r\n")


def same(path, data):
    if not path.exists():
        return False
    if path.suffix != ".png":
        return path.read_bytes().replace(b"\r\n", b"\n") == data.replace(b"\r\n", b"\n")
    ours, theirs = Image.open(io.BytesIO(data)).convert("RGBA"), Image.open(path).convert("RGBA")
    return ours.size == theirs.size and ours.tobytes() == theirs.tobytes()


def main():
    names = [name for name in sys.argv[1:] if name != "--check"] or list(STYLES)
    stale = {path: data for path, data in files(names) if not same(path, data)}
    if "--check" in sys.argv:
        for path in stale:
            print(f"{path.name} is not what this script draws")
        sys.exit(1 if stale else 0)
    for path, data in stale.items():
        path.write_bytes(data)
        print(f"wrote {path.name}")


if __name__ == "__main__":
    main()
