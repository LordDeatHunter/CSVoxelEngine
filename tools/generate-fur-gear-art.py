"""Deterministic generator of the yeti fur set (USER_TODO.md "Yeti fur gear"): its worn models and its icons.

    OpenGLTest/assets/models/armor/{yeti_fur_hood,yeti_fur_cloak,snow_boots}.bbmodel     (skins embedded)
    OpenGLTest/assets/textures/items/{yeti_fur_hood,yeti_fur_cloak,snow_boots}.png       (32x32)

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

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, hash2, pick = mob.kit, mob.ramp, mob.hash2, mob.pick
cross, dot, unit = kit.cross, kit.dot, kit.unit

MODELS = mob.ASSETS / "models" / "armor"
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
    rig.loft("lining", "Head", [mob.quad((0, 22.25, 0.55), 4.12, 3.85), mob.quad((0, 27.6, 0.6), 4.3, 3.9),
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
    rig.box("jerkin", "Torso", (-4.27, 12.04, -2.29), (4.27, 21.86, 2.29), leather(2))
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
