"""Deterministic generator of the yeti fur set (USER_TODO.md "Yeti fur gear"): its worn models and its icons.

    Voxelite/assets/models/armor/{yeti_fur_hood,yeti_fur_cloak,snow_boots}.bbmodel       (skins embedded)
    Voxelite/assets/textures/items/{yeti_fur_hood,yeti_fur_cloak,snow_boots}.png         (32x32)

Every piece is a leather lining cut a little wider than the body part, and over it rows of fur locks: tapered wedges that
hang from the lining, each row over the roots of the next. Neighbors in a row sit at different depths, so no two faces
share a plane. The cloak ends at the hips and flares off the back, so the thighs swing under it.
Each model holds exactly the groups its slot covers (ArmorLook.PartsOf), pivoted like the player's own parts.
Run from the repo root: python -I tools/generate-fur-gear-art.py [--check]
"""
import importlib.util
import io
import math
import sys
from pathlib import Path

from PIL import Image
import os

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, hash2, pick = mob.kit, mob.ramp, mob.hash2, mob.pick
cross, dot, unit = kit.cross, kit.dot, kit.unit

MODELS = mob.ASSETS / "models" / "armor"
SPRITES = mob.ASSETS / "textures" / "items"
DENSITY = 4  # four texels to a model unit, as the player's own body and clothes
SKIN = 256

PIVOTS = {"Head": (0, 22, 0), "Torso": (0, 12, 0), "UpperArm*": (5.6, 21.2, 0), "Shin*": (1.6, 6, 0)}

# White-gray fur over cool shadows, and the leather armor's browns. The lightest fur stays under white, so noon sun on
# snow still shows every lock
FUR = ramp("444c5e 677187 8f99a9 b2bac4 ced3d7 e6e6e1")
LEATHER = ramp("2b1a18 48291f 65392a 854f34 a56c45")


# ---- painters -------------------------------------------------------------------------------------

def step(value, *limits):
    return sum(value >= limit for limit in limits)


def strands(across, seed):
    """A strand's own shift along its lock: hairs two or three texels wide, some longer than their neighbors."""
    return (hash2(math.floor(across * DENSITY / 2), seed, 7) % 5 - 2) * 0.06


def lock_paint(root, along, right, length, width, seed, lift):
    """A lock: in shade at its root, under the row above, pale toward its tip, lit on the left and dark down its right
    edge, with a parting or two combed along it."""
    parting = (hash2(seed, 3, 1) % 4 - 1) * 0.2

    def paint(t):
        p = [t.px - root[0], t.py - root[1], t.pz - root[2]]
        down, across = dot(p, along) / length, dot(p, right)
        side = across / width * 2
        tone = 1 + step(down + strands(across, seed), 0.06, 0.2, 0.5)
        if down + strands(across, seed) > 0.7 and side < 0.1:
            tone += 1
        if side > 0.6:
            tone -= 1
        elif abs(side - parting) < 0.13 and 0.34 < down < 0.8:
            tone -= 1
        if abs(dot([t.nx, t.ny, t.nz], right)) > 0.75:
            tone -= 1 if dot([t.nx, t.ny, t.nz], right) > 0 else 0
        if t.ny < -0.8:
            tone = min(tone, 2)
        return pick(FUR, max(1, tone + lift))
    return paint


def under_fur(seed):
    """The short fur between the locks: dark, combed downward."""
    def paint(t):
        across = t.pz if abs(t.nx) > abs(t.nz) else t.px
        column = math.floor(across * DENSITY)
        run = math.floor(-t.py * DENSITY) if abs(t.ny) < 0.7 else math.floor(t.pz * DENSITY)
        return FUR[2 if (run + hash2(column // 2, seed, 3) % 7) % 7 < 4 else 1]
    return paint


def leather(seed, tone=2):
    """Smooth hide in broad patches, lit along its upper edges, creased here and there."""
    def paint(t):
        a = math.floor((t.pz if abs(t.nx) > abs(t.nz) else t.px) * DENSITY)
        b = math.floor(-t.py * DENSITY) if abs(t.ny) < 0.7 else math.floor(t.pz * DENSITY)
        if t.ny < -0.7:
            return LEATHER[0]
        shade = tone
        if t.y == 0 and t.h > 3 or t.ny > 0.7:
            shade += 1
        elif t.y >= t.h - 1 and t.h > 3:
            shade -= 1
        elif (b + hash2(a // 5, seed, 3) % 4) % 7 == 0 and hash2(a // 5, b // 7, seed) % 3 == 0:
            shade -= 1
        elif hash2(a // 4, b // 3, seed) % 5 == 0:
            shade += 1
        return pick(LEATHER, shade)
    return paint


# ---- shapes ---------------------------------------------------------------------------------------

def lock(rig, bone, root, along, out, length, width, deep, seed, sway=0.0, flare=0.0, lift=0):
    """One lock from its root along a direction, standing off the surface toward out. It swells to its middle and
    narrows to a blunt tip that sways to one side and flares off the surface."""
    along = unit(along)
    out = unit(kit.sub(out, [dot(out, along) * c for c in along]))
    right = cross(out, along)  # the viewer's right, for one who faces the lock
    # Every lock of a piece has a standoff, a start and a tilt of its own, so no two share a plane
    n = len(rig.parts)
    tilt, turn = (n * 0.414 % 1 - 0.5) * 0.12, (n * 0.283 % 1 - 0.5) * 0.14
    along = unit([along[k] + out[k] * tilt for k in range(3)])
    out = unit([out[k] + right[k] * turn for k in range(3)])
    out = unit(kit.sub(out, [dot(out, along) * c for c in along]))
    right = cross(out, along)
    root = [root[k] + out[k] * (n * 0.618 % 1 - 0.5) * 0.3 + along[k] * (n * 0.755 % 1 - 0.5) * 0.3 for k in range(3)]

    def ring(at, half, near, far, shift, off):
        return [[root[k] + along[k] * at * length + right[k] * (shift + a * half) + out[k] * (off + b) for k in range(3)]
                for a, b in ((-1, near), (1, near), (1, far), (-1, far))]
    rings = [ring(0, width * 0.42, -0.35, deep * 0.55, 0, 0),
             ring(0.52, width * 0.52, -0.2, deep, sway * 0.35, flare * 0.4),
             ring(1, width * 0.21, 0.0, deep * 0.45, sway, flare)]
    rig.loft("lock", bone, rings, lock_paint(root, along, right, length, width, seed, lift))


def row(rig, bone, start, end, count, along, out, length, width, deep, seed, flare=0.0, lift=0, skip=()):
    """A row of locks from one point to another, uneven in length and sway: every second one sits deeper."""
    for n in range(count):
        if n in skip:
            continue
        k = (n + 0.5) / count
        root = [start[i] + (end[i] - start[i]) * k for i in range(3)]
        own = hash2(n, seed, 13)
        lock(rig, bone, root, along, out, length * (0.82 + own % 5 * 0.09), width * (0.94 + (own >> 5) % 3 * 0.09),
             deep - n % 2 * 0.15, seed * 31 + n, sway=((own >> 3) % 5 - 2) * 0.17, flare=flare, lift=lift)


def both(bone):
    return ((1, bone.replace("*", "R")), (-1, bone.replace("*", "L")))


# ---- the hood -------------------------------------------------------------------------------------

def yeti_fur_hood(rig):
    # The lining encloses the head; its front face is the dark rim round the player's own
    rig.loft("lining", "Head", [mob.quad((0, 21.93, 0.55), 4.12, 3.85), mob.quad((0, 27.6, 0.6), 4.3, 3.9),
                                mob.quad((0, 29.7, 0.75), 3.7, 3.65), mob.quad((0, 30.5, 1.2), 2.3, 2.4)],
             lambda t: leather(1, 1)(t) if t.nz < -0.7 else under_fur(1)(t))
    for s in (1, -1):
        out = (s, 0.1, 0)
        row(rig, "Head", (s * 4.15, 26.0, -2.6), (s * 4.15, 26.0, 4.2), 4, (0, -1, 0.06), out, 4.1, 2.0, 0.75, 20 + s, 0.15)
        row(rig, "Head", (s * 3.95, 29.0, -2.6), (s * 3.95, 29.0, 4.2), 4, (0, -1, 0.1), out, 4.0, 2.0, 0.95, 24 + s, 0.2)
        row(rig, "Head", (s * 2.2, 30.55, -2.0), (s * 2.2, 30.55, 3.4), 3, (s, -0.55, 0.1), (s * 0.5, 1, 0), 2.9, 2.1, 0.7,
            28 + s, 0.0, lift=0)
    back = (0, 0.1, 1)
    row(rig, "Head", (4.2, 25.8, 4.35), (-4.2, 25.8, 4.35), 5, (0, -1, 0), back, 4.1, 1.95, 0.8, 31, 0.2)
    row(rig, "Head", (4.0, 28.9, 4.2), (-4.0, 28.9, 4.2), 4, (0, -1, 0.04), back, 4.2, 2.1, 1.0, 33, 0.25)
    row(rig, "Head", (2.6, 30.5, 2.6), (-2.6, 30.5, 2.6), 3, (0, -0.5, 1), (0, 1, 0.5), 2.9, 2.0, 0.75, 35)
    # The top is combed back from the brow
    row(rig, "Head", (2.4, 30.35, -1.0), (-2.4, 30.35, -1.0), 3, (0, 0.03, 1), (0, 1, 0), 3.6, 1.9, 0.75, 37)
    ruff(rig)


def ruff(rig):
    """The thick fur edge round the face: locks that point away from it, a little forward."""
    spokes = []
    for s in (1, -1):
        for n, y in enumerate((22.7, 24.3, 25.9, 27.5)):
            spokes.append(((s * 3.55, y, -3.35), (s, (-0.5, -0.22, 0.0, 0.28)[n], -0.2)))
        spokes.append(((s * 3.2, 28.75, -3.35), (s * 0.75, 0.75, -0.2)))
    for x in (-1.75, 0.0, 1.75):
        spokes.append(((x, 29.05, -3.35), (x * 0.14, 1, -0.2)))
    for n, (root, along) in enumerate(spokes):
        own = hash2(n, 41, 13)
        lock(rig, "Head", root, along, (0, 0, -1), 2.1 + own % 3 * 0.2, 2.35 + own % 2 * 0.2, 1.25 - own % 4 * 0.1, 410 + n,
             sway=(own % 3 - 1) * 0.2, flare=-0.25)
        # A shorter lock behind each gap fills the edge out
        side = [-along[1], along[0], 0]
        lock(rig, "Head", [root[0] + side[0] * 0.85, root[1] + side[1] * 0.85, root[2] + 0.55], along, (0, 0, -1), 2.45, 2.2,
             0.7 + own % 3 * 0.06, 450 + n, flare=-0.1, lift=-1)


# ---- the cloak -----------------------------------------------------------------------------------

def yeti_fur_cloak(rig):
    # A leather jerkin shows down the front, between the cloak's two edges
    rig.box("jerkin", "Torso", (-4.27, 11.94, -2.29), (4.27, 21.86, 2.29), leather(2))
    # The hanging back: leather inside, flaring off the hips
    rig.loft("back", "Torso", [mob.quad((0, 21.4, 2.45), 4.4, 0.45), mob.quad((0, 14.2, 2.75), 4.45, 0.4),
                               mob.quad((0, 11.5, 3.5), 4.5, 0.35)],
             lambda t: leather(3, 1)(t) if t.nz < 0.3 else under_fur(3)(t))
    out = (0, 0, 1)
    for n, (y, z, length, flare) in enumerate(((13.7, 3.1, 2.9, 0.55), (16.0, 2.95, 3.3, 0.4), (18.4, 2.85, 3.4, 0.2),
                                               (20.8, 2.75, 3.5, 0.15))):
        odd = n % 2
        row(rig, "Torso", (4.5 - odd * 0.3, y, z), (-4.5 + odd * 0.3, y, z), 5 - odd, (0, -1, 0.2 if n == 0 else 0.06), out,
            length, 2.05 + odd * 0.4, 0.75, 50 + n, flare)
    for s in (1, -1):
        # The front edges, and the flank between them and the back
        for n, (y, length) in enumerate(((15.4, 3.1), (17.9, 3.4), (20.4, 3.5))):
            row(rig, "Torso", (s * 4.55, y, -2.3), (s * 1.0, y, -2.3), 2, (s * 0.05, -1, 0), (0, 0, -1), length, 2.0, 0.8,
                60 + n * 3 + s, 0.12)
            row(rig, "Torso", (s * 4.2, y - 0.3, -2.2), (s * 4.2, y - 0.3, 3.0), 3, (0, -1, 0), (s, 0, 0), length - 0.1, 1.9,
                0.42, 70 + n * 3 + s, 0.05)
    # Ties across the leather, the upper one with its ends hanging
    for y in (15.2, 18.1):
        rig.box("tie", "Torso", (-1.5, y, -2.75), (1.5, y + 0.6, -2.2), leather(5, 3))
        rig.box("knot", "Torso", (-0.45, y - 0.18, -3.05), (0.45, y + 0.78, -2.5), leather(6, 4))
    for s in (1, -1):
        rig.box("tie_end", "Torso", (s * 0.42 - 0.24, 16.5, -2.86), (s * 0.42 + 0.24, 18.2, -2.42), leather(7, 3),
                turn=(0, 0, s * 11.25), about=(0, 18.2, -2.6))
    collar(rig)
    capelet(rig)


def collar(rig):
    """A thick roll of fur on the shoulders, under the chin and round the nape."""
    rig.loft("collar", "Torso", [mob.quad((0, 20.7, 0.25), 4.5, 3.1), mob.quad((0, 22.2, 0.3), 3.7, 3.2)], under_fur(8))
    # The nape stands up inside the hood, so no neck shows between the two when the head bows
    rig.box("nape", "Torso", (-3.5, 21.6, 3.46), (3.5, 24.1, 4.17), under_fur(9), top=0.9)
    row(rig, "Torso", (3.9, 22.15, 3.35), (-3.9, 22.15, 3.35), 4, (0, -1, 0.35), (0, 0.35, 1), 2.7, 2.2, 1.0, 80, 0.2)
    for s in (1, -1):
        row(rig, "Torso", (s * 3.75, 22.2, -2.6), (s * 3.75, 22.2, 3.2), 3, (s * 0.75, -1, 0), (s, 0.75, 0), 2.2, 2.2, 0.8,
            83 + s, 0.1)
        row(rig, "Torso", (s * 3.9, 22.0, -2.75), (s * 0.35, 22.0, -2.75), 2, (-s * 0.08, -1, -0.3), (0, 0.3, -1), 2.6, 2.1,
            0.95, 87 + s, 0.15)


def capelet(rig):
    """The short sleeves: leather to above the elbow, two rows of fur over the shoulder."""
    for s, arm in both("UpperArm*"):
        lo, hi = sorted((s * 3.77, s * 7.43))
        rig.box("sleeve", arm, (lo, 15.45, -1.83), (hi, 21.43, 1.83), leather(9))
        for n, (y, length, deep) in enumerate(((18.9, 3.0, 0.6), (21.35, 3.4, 0.85))):
            seed = 90 + n * 5 + s
            row(rig, arm, (s * 7.6, y, -1.8), (s * 4.0, y, -1.8), 2, (0, -1, 0), (0, 0, -1), length, 2.0, deep, seed, 0.15)
            row(rig, arm, (s * 7.6, y, 1.8), (s * 4.0, y, 1.8), 2, (0, -1, 0), (0, 0, 1), length, 2.0, deep, seed + 20, 0.15)
            row(rig, arm, (s * 7.4, y, -2.0), (s * 7.4, y, 2.0), 2, (0, -1, 0), (s, 0, 0), length + 0.1, 2.15, deep, seed + 40,
                0.25)
        # Over the shoulder's top, so it is not a bare box from above
        row(rig, arm, (s * 4.7, 21.5, -2.0), (s * 4.7, 21.5, 2.0), 2, (s, -0.12, 0), (0, 1, 0), 3.3, 2.15, 0.65, 97 + s)


# ---- the boots -----------------------------------------------------------------------------------

def snow_boots(rig):
    for s, leg in both("Shin*"):
        def x(a, b):
            return sorted((s * a, s * b))
        near = 0.06 if s < 0 else 0.0  # the boots overlap between the legs: the left one is a hair slimmer
        lo, hi = x(-0.13, 3.43)
        rig.box("shaft", leg, (lo, 0.4, -1.83 + near), (hi, 5.78 - near, 1.83 - near), leather(11))
        lo, hi = x(-0.16, 3.62)
        rig.box("sole", leg, (lo, -0.05 - near / 2, -3.2 + near), (hi, 0.6 - near, 2.12 - near), leather(12, 1))
        lo, hi = x(-0.1, 3.52)
        rig.box("foot", leg, (lo, 0.45, -2.95 + near), (hi, 2.05 - near, 1.98 - near), leather(13, 3), top=0.9)
        # A thong wound round the ankle, tied in front
        lo, hi = x(-0.19, 3.66)
        rig.box("thong", leg, (lo, 1.9, -2.08 + near), (hi, 2.5 - near, 2.08 - near), leather(14, 1))
        cx = s * 1.65
        rig.box("knot", leg, (cx - 0.45, 1.75, -2.45), (cx + 0.45, 2.65, -1.9), leather(15, 4))
        # Two rows of fur: the shaft's, then the thick cuff over it
        for y, length, deep, seed in ((4.3, 2.0, 0.5, 100), (5.75, 2.5, 0.9, 110)):
            row(rig, leg, (s * 3.6, y, -1.75), (s * -0.1, y, -1.75), 2, (0, -1, 0), (0, 0, -1), length, 2.0, deep, seed + s, 0.1)
            row(rig, leg, (s * 3.6, y, 1.75), (s * -0.1, y, 1.75), 2, (0, -1, 0), (0, 0, 1), length, 2.0, deep, seed + 3 + s, 0.1)
            row(rig, leg, (s * 3.4, y, -2.0), (s * 3.4, y, 2.0), 2, (0, -1, 0), (s, 0, 0), length, 2.1, deep, seed + 6 + s, 0.1)
            # The inner side stays within the other boot, which stands against it
            row(rig, leg, (s * -0.05, y, -1.9), (s * -0.05, y, 1.9), 2, (0, -1, 0), (-s, 0, 0), length, 2.0, 0.42, seed + 9 + s)


# ---- the icons -----------------------------------------------------------------------------------

class Icon:
    """A 32x32 sprite in the two ramps. Shapes are painted back to front; the outline comes last, in the darkest shade of
    whatever it borders."""

    def __init__(self):
        self.cells = {}

    def shape(self, inside, shade, swatches=LEATHER):
        for y in range(1, 31):
            for x in range(1, 31):
                if inside(x + 0.5, y + 0.5):
                    self.cells[x, y] = swatches, max(1, min(len(swatches) - 1, shade(x, y)))

    def lock(self, x, y, angle, length, width, seed, lift=0):
        """A lock from its root at an angle (0 hangs down, 90 points right), shaded like the model's."""
        ax, ay = math.sin(math.radians(angle)), math.cos(math.radians(angle))

        def place(px, py):
            dx, dy = px - x, py - y
            return (dx * ax + dy * ay) / length, dx * ay - dy * ax

        def inside(px, py):
            down, across = place(px, py)
            half = width / 2 * (1 if down < 0.5 else 1 - (down - 0.5) * 1.5)
            return -0.08 <= down <= 1 and abs(across) <= half

        def shade(cx, cy):
            down, across = place(cx + 0.5, cy + 0.5)
            lit = across / width * 2 * (0.7 * ax - 0.7 * ay)  # toward the upper left
            tone = 1 + step(down, 0.06, 0.24)
            if down > 0.24:
                tone += (lit > -0.1) - (lit < -0.42) + (lit > 0.32 and 0.5 < down < 0.85)
            return tone + lift
        # Its shadow on the fur it hangs over parts it from its neighbors
        for x_, y_ in list(self.cells):
            swatches, tone = self.cells[x_, y_]
            if swatches is FUR and inside(x_ - 0.5, y_ - 0.5):
                self.cells[x_, y_] = FUR, min(tone, 2)
        self.shape(inside, shade, FUR)

    def lay(self, part, tone):
        """Lays another drawing over this one, with a dark line where it passes in front."""
        for x, y in part.cells:
            for c in ((x, y - 1), (x - 1, y), (x + 1, y), (x, y + 1)):
                if c in self.cells and c not in part.cells:
                    self.cells[c] = self.cells[c][0], tone
        self.cells.update(part.cells)

    def png(self):
        image = Image.new("RGBA", (32, 32), kit.CLEAR)
        for (x, y), (swatches, tone) in self.cells.items():
            image.putpixel((x, y), swatches[tone])
        for y in range(32):
            for x in range(32):
                near = [self.cells[c] for c in ((x, y - 1), (x - 1, y), (x + 1, y), (x, y + 1)) if c in self.cells]
                if (x, y) not in self.cells and near:
                    image.putpixel((x, y), near[0][0][0])
        out = io.BytesIO()
        image.save(out, "PNG", optimize=False)
        return out.getvalue()


def hem(icon, x0, x1, y, count, length, width, seed, fan=0.0, lift=0, bow=0.0):
    """A row of hanging locks; fan spreads its ends outward, bow drops them."""
    for n in range(count):
        k = (n + 0.5) / count * 2 - 1
        icon.lock((x0 + x1) / 2 + k * (x1 - x0) / 2, y + bow * k * k, k * fan, length * (0.88 + hash2(n, seed, 3) % 4 * 0.08),
                  width, seed * 17 + n, lift)


def hood_icon():
    icon = Icon()
    # The sides of the hood and its crown, then the lining and the ruff round it
    hem(icon, 5.5, 26.5, 16, 4, 13, 7, 3, fan=5)
    icon.shape(lambda x, y: ((x - 16) / 12) ** 2 + ((y - 14.5) / 12) ** 2 < 1, lambda x, y: 2, FUR)
    for n, angle in enumerate((250, 110, 226, 134, 204, 156, 180)):
        a = math.radians(angle)
        icon.lock(16 + math.sin(a) * 5.5, 15.5 + math.cos(a) * 6, angle, 8, 7, 50 + n)
    icon.shape(lambda x, y: abs(x - 16) < 6 and 14 < y < 26, lambda x, y: 1 + (y > 22) + (y > 22 and x < 14))
    ruff_part = Icon()
    for n, angle in enumerate((60, 300, 84, 276, 108, 252, 132, 228, 156, 204, 180)):
        a = math.radians(angle)
        ruff_part.lock(16 + math.sin(a) * 4.6, 17.6 + math.cos(a) * 6, angle, 4.6, 4.6, 80 + n, lift=1)
    icon.lay(ruff_part, 1)
    # The thong that closes it under the chin
    for s in (-1, 1):
        icon.shape(lambda x, y: abs(x - 16 - s * (1.0 + (y - 25) * 0.35)) < 1.0 and 25 < y < 30, lambda x, y: 3 if s < 0 else 2)
    icon.shape(lambda x, y: abs(x - 16) < 2 and 24 < y < 27, lambda x, y: 4 if y < 25 or x < 15 else 3)
    return icon


def cloak_icon():
    icon = Icon()
    icon.shape(lambda x, y: abs(x - 16) < 8 and 7 < y < 27, lambda x, y: 1 if y > 24 or x > 16 else 2)
    for s in (-1, 1):
        # The sleeve's leather edge under its fur
        icon.shape(lambda x, y: abs(x - 16 - s * 10.6) < 3.2 and 13 < y < 20, lambda x, y: 3 if y < 18 and x < 16 + s * 10.6 else 2)
    for y, length in ((18, 11), (11.5, 10.5)):
        for s in (-1, 1):
            for n, x in enumerate((7.6, 4.2)):
                icon.lock(16 + s * x, y - n, s * (4 - n * 4), length, 4.8, 5 + n)
    for s in (-1, 1):
        for n, (x, y, angle, length) in enumerate(((8.6, 7.5, 6, 10.5), (12, 7.5, 12, 10), (9.6, 4.5, 26, 8.5))):
            icon.lock(16 + s * x, y, s * angle, length, 5.6, 30 + n)
    for y in (14, 19):
        icon.shape(lambda x, cy: abs(x - 16) < 3 and y < cy < y + 2, lambda x, cy: 3)
        icon.shape(lambda x, cy: abs(x - 16) < 1.1 and y - 0.6 < cy < y + 3, lambda x, cy: 4 if x < 16 or cy < y + 1 else 3)
    # The collar, over the dark of the neck
    icon.shape(lambda x, y: ((x - 16) / 6) ** 2 + ((y - 4.5) / 3) ** 2 < 1, lambda x, y: 1)
    for n, (x, y, angle) in enumerate(((7, 2.6, 24), (4.6, 4.4, 12), (1.8, 6, 2))):
        for s in (-1, 1):
            icon.lock(16 + s * x, y, s * angle, 7.4, 5.4, 60 + n, lift=1)
    return icon


def boots_icon():
    whole = Icon()
    for ox, oy, dim in ((12, -4, -1), (0, 2, 0)):
        icon = Icon()

        def height(x):  # the top of the foot, falling to a round toe
            return 20.5 + max(0.0, 9 - x) ** 1.3 * 0.42

        def leather(x, y):
            x, y = x + 0.5 - ox, y + 0.5 - oy
            deep = y - height(x)
            tone = 2 + (x < 12) - (x > 14.5)
            if x < 10 and 0 <= deep < 1.6:
                tone = 4
            elif y > 24 or x > 8 and hash2(int(y) // 2, 1) % 3 == 0 and x > 10:
                tone -= 1
            return tone + dim
        icon.shape(lambda x, y: 7 < x - ox < 16 and 11 < y - oy < 26, leather)
        icon.shape(lambda x, y: 1.5 < x - ox < 16 and height(x - ox) < y - oy < 26, leather)
        icon.shape(lambda x, y: 1.5 < x - ox < 16.4 and 26 <= y - oy < 28 and not (9 < x - ox < 11 and y - oy > 27), lambda x, y: 1)
        # The thong round the ankle, tied in front
        icon.shape(lambda x, y: 6.6 < x - ox < 16.4 and 18 < y - oy < 20, lambda x, y: (4 if x - ox < 9 else 3) + dim)
        icon.shape(lambda x, y: 6 < x - ox < 17 and 3 < y - oy < 8, lambda x, y: 2 + dim, FUR)
        for y, length, reach in ((8, 8.5, 0), (3.2, 8.2, 0.8)):
            for n, x in enumerate((14.8 + reach, 8 - reach, 11.4)):
                icon.lock(ox + x, oy + y, (x - 11.4) * 2.2, length - (n == 1) * 0.8, 5, 40 + n, lift=dim)
        whole.lay(icon, 0)
    return whole


ICONS = {"yeti_fur_hood": hood_icon, "yeti_fur_cloak": cloak_icon, "snow_boots": boots_icon}


# ---- output ---------------------------------------------------------------------------------------

PIECES = {yeti_fur_hood: ("Head",), yeti_fur_cloak: ("Torso", "UpperArm*"), snow_boots: ("Shin*",)}


def model(build, parts):
    rig = kit.Rig(build.__name__, SKIN, DENSITY)
    for part in parts:
        x, y, z = PIVOTS[part]
        for side, name in both(part) if "*" in part else ((1, part),):
            rig.bone(name, (side * x, y, z))
    build(rig)
    text = rig.build({})
    print("%s: %d parts, %d faces, %d swatches, %d%% of its skin" % (
        rig.name, len(rig.parts), sum(len(p[3]) for p in rig.parts), len({c for _, c in rig.sheet.getcolors(1 << 20) if c[3]}),
        rig.used * 100))
    return text.encode("utf-8")


def outputs():
    for build, parts in PIECES.items():
        yield MODELS / (build.__name__ + ".bbmodel"), model(build, parts)
    for name, draw in ICONS.items():
        yield SPRITES / (name + ".png"), draw().png()


def main():
    stale = []
    for path, data in outputs():
        if "--check" not in sys.argv:
            path.write_bytes(data)
        elif not path.exists() or path.read_bytes().replace(b"\r\n", b"\n") != data.replace(b"\r\n", b"\n"):
            stale.append(path.name)
    if stale:
        sys.exit("out of date: " + ", ".join(stale))


if __name__ == "__main__":
    main()
