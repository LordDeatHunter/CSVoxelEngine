"""Deterministic generator of the Pharaoh's Mask. Writes:

    OpenGLTest/assets/models/armor/pharaohs_mask.bbmodel    as it is worn, with its embedded skin
    OpenGLTest/assets/textures/items/pharaohs_mask.png      its icon, 32x32, from the same ramps

The trophy of the pharaoh (generate-pharaoh-model.py) on the player's head: a gold face in relief with painted eyes, a
nemes of gold and lapis pleats that flares over the shoulders, two lappets, a tied queue, a cobra on the brow and a
plaited beard. One group, Head, pivoted like the player's own, with its skin embedded, four texels to a model unit.

The hood is closed round the whole head and the face stands well before it, so no hair, ear, mustache or whisker shows
through; a long beard hangs out below the chin. Only the lappets, the beard and the queue reach below the neck: the rest
ends above the shoulders, so a turning head sweeps over them.

Run from the repo root: python -I tools/generate-pharaohs-mask.py
    --check   exit 1 if either differs from the file
"""
import importlib.util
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
kit, ramp, hash2, pick, quad = mob.kit, mob.ramp, mob.hash2, mob.pick, mob.quad

OUT = mob.ASSETS / "models" / "armor" / "pharaohs_mask.bbmodel"
ICON = mob.ASSETS / "textures" / "items" / "pharaohs_mask.png"
DENSITY = 4
SKIN = 192

GOLD = ramp("4e2c16 7a4a1c a26a22 c48e30 dcae48 eed07c")
LAPIS = ramp("161c48 1e2f74 2b489c 4570c0")
CARNELIAN = ramp("6e201e a83a2a")
TURQUOISE = ramp("1c7a80 48b8b0")
EYE_WHITE = ramp("d8ccac")[0]
KOHL = ramp("191c3a")[0]

# From the upper left of whoever looks at the face: +X is the wearer's right
LIGHT = kit.unit([0.5, 0.75, -0.45])


# ---- painters -------------------------------------------------------------------------------------

def cell(value):
    return math.floor(value * DENSITY)


def patch(t, seed, size=4):
    """-1, 0 or 1 in broad uneven patches: worn metal and folded cloth, never single texels."""
    a, b = cell(t.pz if abs(t.nx) > 0.7 else t.px), cell(t.pz if abs(t.ny) > 0.7 else t.py)
    b += hash2(a // 2, seed, 5) % 2
    a += hash2(b // 2, seed, 7) % 2
    mark = hash2(a // size, b // (size - 1), seed) % 8
    return 1 if mark == 0 else -1 if mark == 1 else 0


def lit(t):
    """How far a surface looks into the light, -1 to 1."""
    return t.nx * LIGHT[0] + t.ny * LIGHT[1] + t.nz * LIGHT[2]


def gold(base=3, seed=0):
    """Beaten gold: a tone by where the surface faces, worn in patches, dark along its lower edge."""
    def paint(t):
        tone = base + (1 if lit(t) > 0.6 else -1 if lit(t) < -0.1 else 0)
        if t.y == 0 and t.h > 2 and abs(t.ny) < 0.7:
            return pick(GOLD, tone + 1)
        if t.y >= t.h - 1 and t.h > 2 and abs(t.ny) < 0.7:
            return pick(GOLD, tone - 2)
        return pick(GOLD, tone + patch(t, seed))
    return paint


GOLD_ROWS, LAPIS_ROWS = 4, 3
PLEATS = GOLD_ROWS + LAPIS_ROWS


def nemes(seed=0, shade=0, hem=None):
    """The headcloth: rounded pleats of gold with lapis sunk between them, level round the head.
    hem is the height of its gold lower edge."""
    def paint(t):
        if t.ny < -0.7:
            return LAPIS[0]
        if hem is not None and t.py < hem + 0.5 and t.ny < 0.7:
            return GOLD[3 if t.py > hem + 0.25 else 1]
        if t.ny > 0.85:
            # The top of the crown: a flat of gold inside a sunken ring
            worn = patch(t, seed, 6)
            return GOLD[3 + min(worn, 0)] if t.ny > 0.99 else pick(LAPIS, (2 if lit(t) > 0.7 else 1) + max(worn, 0))
        row = cell(t.py + 0.01) % PLEATS
        step = PLEATS - 1 - row
        glint = 1 if lit(t) > 0.62 else 0
        worn = patch(t, seed, 6)
        if step >= GOLD_ROWS:
            return pick(LAPIS, (1, 2, 1)[step - GOLD_ROWS] + shade + max(glint, worn if step == GOLD_ROWS + 1 else 0))
        return pick(GOLD, (4, 3, 3, 2)[step] + shade + (glint if step < 2 else 0) + (min(worn, 0) if step == 1 else 0))
    return paint


def band(t):
    """The brow band: a line of lapis between two gold edges."""
    if abs(t.ny) > 0.7:
        return GOLD[4 if t.ny > 0 else 1]
    row = cell(28.0 - t.py)
    if row in (1, 2):
        return LAPIS[2 if row == 1 else 1] if cell(t.pz if abs(t.nx) > 0.7 else t.px + 100) % 4 else GOLD[3]
    return GOLD[5 if row == 0 else 2]


# The painted half of the face from the middle outward, one letter a texel, the forehead first. A dot is bare gold.
FEATURES = (
    "............",
    "............",
    "....bbbb....",
    "..bbBBBBbb..",
    "..b......bbb",
    "...kkkkkk...",
    "..kwwiiwwkk.",
    "..kwwiiww.kk",
    "...llllll...",
    "............",
    "............",
    "............",
    "............",
    "............",
    "uuu.........",
    "mmmm........",
    "ppp.........",
    "ss..........",
)
INKS = {"b": LAPIS[1], "B": LAPIS[2], "k": KOHL, "w": EYE_WHITE, "i": KOHL, "l": LAPIS[1],
        "u": GOLD[3], "m": GOLD[0], "p": GOLD[5], "s": GOLD[2]}


def face(t):
    """The gold face, painted in the wearer's coordinates so the features run across the facets."""
    if abs(t.ny) > 0.7 or t.nz > -0.35:
        return GOLD[2]
    u, row = cell(abs(t.px)), cell(27.25 - t.py)
    if 0 <= row < len(FEATURES) and u < 12 and FEATURES[row][u] != ".":
        return INKS[FEATURES[row][u]]
    # The light falls on the forehead, the bridge and the cheek on its side; the jaw and the far cheek fall away
    slope = t.px * 0.3 + (t.py - 24.2) * 0.26
    if 24.0 < t.py < 25.0 and 1.0 < abs(t.px) < 2.6:
        slope += 0.55
    if abs(t.px) > 2.6:
        slope -= 0.45
    slope += 0.22 * patch(t, 3, 5)
    return GOLD[5 if slope > 1.0 else 4 if slope > -0.35 else 3 if slope > -1.25 else 2]


def nose(t):
    if t.ny < -0.5:
        return GOLD[1]
    if t.nz < -0.7:
        return GOLD[4 if t.y >= t.h - 2 else 5]
    return GOLD[4 if t.nx > 0 else 2]


def ear(t):
    if abs(t.ny) < 0.5 and t.nz < -0.7 and 0 < t.y < t.h - 2 and 0 < t.x < t.w - 1:
        return GOLD[1]
    return GOLD[4 if t.px > 0 or t.ny > 0.7 else 3]


def beard(t):
    """The plaited beard: lapis strands crossing under gold rings, a gold cap at the tip."""
    if abs(t.ny) > 0.8:
        return GOLD[1]
    row = cell(22.4 - t.py)
    if row >= 8:
        return GOLD[2 if t.nx < 0 else 3]
    if row % 4 == 3:
        return GOLD[4 if t.nx >= 0 else 2]
    strand = (cell(t.px + t.pz) + row) % 3 == 0
    return LAPIS[1 if t.nx < -0.3 else 3 if strand else 2]


def cobra(t):
    """The snake on the brow: a hood set with stones between gold edges."""
    if t.nz < -0.6 and 28.7 < t.py < 30.1:
        u = cell(abs(t.px))
        if u <= 0:
            return GOLD[4]
        if u == 1 or u == 2 and 29.0 < t.py < 29.8:
            return (TURQUOISE[1], TURQUOISE[0], LAPIS[2], LAPIS[1], CARNELIAN[1])[min(4, cell(30.1 - t.py))]
        return GOLD[4 if t.px > 0 else 2]
    return gold(3, 9)(t)


def cobra_head(t):
    if abs(t.nx) > 0.7 and t.x == t.w // 2 and t.y == t.h // 2:
        return CARNELIAN[1]
    return GOLD[5 if t.ny > 0.7 else 1 if t.ny < -0.7 else 4 if t.nx > 0.3 or t.nz < -0.7 else 3]


# ---- shapes ---------------------------------------------------------------------------------------

def skin(rig, name, rings, paint):
    """Lofts level rings with every texel row level too, so a pleat runs round a part without a step."""
    n = len(rings[0])
    points = [p for ring in rings for p in ring]
    faces = []
    for r in range(len(rings) - 1):
        inside = kit.center(rings[r] + rings[r + 1])
        for i in range(n):
            j = (i + 1) % n
            faces.append(("side", [r * n + i, r * n + n + i, r * n + n + j, r * n + j],
                          kit.sub(points[r * n + j], points[r * n + i]), inside))
    for start, inside in ((0, kit.center(rings[1])), (len(points) - n, kit.center(rings[-2]))):
        ring = list(range(start, start + n))
        while len(ring) >= 3:
            faces.append(("cap", ring[:4], [1, 0, 0], inside))
            ring = [ring[0]] + ring[3:]
    rig.mesh(name, "Head", points, faces, paint)


def skin_pair(rig, name, rings, paint):
    skin(rig, name, rings, paint)
    skin(rig, name, [mob.mirrored(ring) for ring in rings], paint)


def cut_box(y, half_x, front, back, cut):
    """A level ring: a rectangle about x 0 with its corners cut."""
    return [[-half_x + cut, y, front], [half_x - cut, y, front], [half_x, y, front + cut], [half_x, y, back - cut],
            [half_x - cut, y, back], [-half_x + cut, y, back], [-half_x, y, back - cut], [-half_x, y, front + cut]]


def wing_ring(y, outer, front, back, slope):
    """A level ring of the flared side: its outer edge narrower than its root, so it reads as cloth and not as a slab."""
    return [[3.2, y, front], [(3.2 + outer) / 2 + 0.3, y, front + 0.25 * slope], [outer, y, front + slope],
            [outer, y, back - slope], [(3.2 + outer) / 2 + 0.3, y, back - 0.25 * slope], [3.2, y, back]]


def face_ring(y, outer, outer_z, inner, inner_z):
    return [[-outer, y, -4.3], [-outer, y, outer_z], [-inner, y, inner_z], [inner, y, inner_z], [outer, y, outer_z],
            [outer, y, -4.3]]


def mask(rig):
    rig.box("cowl", "Head", (-3.72, 21.76, -3.7), (3.72, 27.6, 3.7), nemes(1, shade=-1))
    # Behind the face, wide and deep enough to hold a mustache or whiskers
    rig.box("frame", "Head", (-4.32, 21.6, -4.6), (4.32, 27.5, -2.2), nemes(1, shade=-1))
    skin(rig, "crown", [cut_box(27.4, 3.95, -4.5, 3.95, 0.55), cut_box(28.75, 3.95, -4.5, 3.95, 0.55),
                        cut_box(30.0, 3.12, -3.67, 3.12, 0.85), cut_box(30.5, 1.9, -2.45, 1.9, 0.6)], nemes(2))
    skin(rig, "brow_band", [cut_box(27.0, 4.5, -5.05, -2.0, 0.6), cut_box(28.0, 4.5, -5.05, -2.0, 0.6)], band)
    skin_pair(rig, "wing", [wing_ring(22.3, 6.5, -2.7, 2.7, 1.1), wing_ring(24.2, 6.2, -3.0, 2.9, 1.1),
                            wing_ring(26.4, 5.4, -3.4, 3.1, 0.9), wing_ring(28.1, 4.65, -3.2, 3.0, 0.7),
                            wing_ring(29.0, 3.7, -3.0, 2.9, 0.5)],
              nemes(3, hem=22.3))
    skin(rig, "back", [cut_box(22.15, 5.1, 2.0, 4.7, 0.6), cut_box(25.6, 4.7, 2.0, 4.8, 0.6),
                       cut_box(28.6, 3.7, 2.0, 3.85, 0.5)], nemes(4, hem=22.15))
    skin(rig, "queue", [quad((0, 20.3, 4.55), 0.75, 0.4), quad((0, 22.0, 4.5), 1.15, 0.6),
                        quad((0, 23.6, 4.6), 0.8, 0.5)], nemes(5))
    rig.box("queue_tie", "Head", (-1.3, 21.55, 4.2), (1.3, 22.05, 5.25), gold(3, 6))
    skin_pair(rig, "lappet", [quad((3.5, 21.15, -4.55), 0.95, 0.38), quad((3.7, 22.8, -4.4), 1.0, 0.5),
                              quad((4.3, 24.6, -3.9), 0.8, 0.45)], nemes(6, hem=21.15))
    skin(rig, "face", [face_ring(21.74, 2.1, -4.72, 1.25, -4.98), face_ring(23.25, 3.0, -4.75, 1.75, -4.98),
                       face_ring(24.75, 3.4, -4.72, 2.25, -5.05), face_ring(25.5, 3.4, -4.7, 2.25, -4.85),
                       face_ring(26.25, 3.4, -4.72, 2.25, -5.05), face_ring(27.25, 3.3, -4.7, 2.25, -4.9)], face)
    rig.loft("nose", "Head", [quad((0, 23.9, -4.93), 0.5, 0.6), quad((0, 24.35, -5.03), 0.5, 0.65),
                              quad((0, 26.25, -4.98), 0.25, 0.2)], nose)
    mob.box_pair(rig, "ear", "Head", (3.3, 24.5, -4.85), (4.1, 26.25, -4.2), ear)
    rig.loft("beard", "Head", [quad((0, 20.0, -5.95), 0.42, 0.35), quad((0, 20.7, -5.6), 0.62, 0.5),
                               quad((0, 22.4, -4.95), 0.5, 0.45)], beard)
    rig.loft("cobra", "Head", [quad((0, 27.6, -4.85), 0.4, 0.5), quad((0, 28.5, -5.3), 0.5, 0.3),
                               quad((0, 29.3, -5.4), 1.05, 0.3), quad((0, 30.1, -5.25), 0.6, 0.3)], cobra)
    rig.box("cobra_head", "Head", (-0.45, 29.85, -6.0), (0.45, 30.5, -4.4), cobra_head)


# ---- icon -----------------------------------------------------------------------------------------

# Half the icon from its middle line outward, one row a line: the cobra, the crown, the band, the face and the beard.
# A dot is empty, "n" headcloth, "f" face, "o" the outline; the rest are the letters of ICON_INKS.
ICON_HALF = (
    "GDo.............",
    "HDonnnno........",
    "CTDnnnnnno......",
    "GBDnnnnnnno.....",
    "GBDnnnnnnnno....",
    "GDnnnnnnnnnno...",
    "HHHHHHHHHnnno...",
    "BBgBBgBBgnnnno..",
    "DDDDDDDDDnnnno..",
    "fffffffffnnnno..",
    "ffbbbbbffnnnnno.",
    "fbffffffbnnnnno.",
    "ffkkkkkfDGnnnno.",
    "ffwkkwwkkgnnnno.",
    "NfblllbfDgnnnnno",
    "NfffffffDDnnnnno",
    "Nfffffffnnnnnnno",
    "Dfffffffnnnnnnno",
    "fffffffnnnnnnnno",
    "Mmfffffnnnnnnnno",
    "Hffffffnnnnnnnno",
    "Dffffonnnnnnnnno",
    "BBfffonnnnnooooo",
    "BLofoonnnnno....",
    "HDoo.onnnnno....",
    "BBo..onnnnno....",
    "BLo..onnnnno....",
    "HDo..ohhhhho....",
    "BBo...ooooo.....",
    "GDo.............",
    "Do..............",
    "o...............",
)
ICON_INKS = {"G": GOLD[4], "H": GOLD[5], "D": GOLD[2], "g": GOLD[3], "h": GOLD[3], "N": GOLD[4], "M": GOLD[0],
             "m": GOLD[0], "B": LAPIS[2], "L": LAPIS[3], "b": LAPIS[1], "l": LAPIS[2], "k": KOHL, "w": EYE_WHITE,
             "C": CARNELIAN[1], "T": TURQUOISE[1], "o": GOLD[0]}


def icon():
    """The mask from the front, lit from the upper left: the left half a tone lighter than the right."""
    image = Image.new("RGBA", (32, 32), kit.CLEAR)
    for y, row in enumerate(ICON_HALF):
        for u, key in enumerate(row):
            for x in (15 - u, 16 + u):
                if key != ".":
                    image.putpixel((x, y), icon_ink(key, u, y, x < 16))
    return image


def icon_ink(key, u, y, left):
    if key == "n":
        step = (y - u // 4) % 4
        if step < 2:
            return LAPIS[(2 if left else 1) + (1 if step == 0 and left and u < 11 else 0)]
        return GOLD[(5 if left and u < 12 else 4) if step == 2 else 3 if left else 2]
    if key == "f":
        # Forehead and near cheek lit, the far cheek and the jaw falling away
        slope = (0.9 if left else -0.5) - (y - 13) * 0.13 - max(u - 5, 0) * 0.35
        return GOLD[5 if slope > 0.75 else 4 if slope > -0.7 else 3 if slope > -1.6 else 2]
    if key == "N" and not left:
        return GOLD[2]
    return ICON_INKS[key]


def same(path, image):
    return path.exists() and Image.open(path).convert("RGBA").tobytes() == image.tobytes()


def main(check):
    rig = kit.Rig("pharaohs_mask", SKIN, DENSITY)
    rig.bone("Head", (0, 22, 0))
    mask(rig)
    if check:
        return OUT.exists() and OUT.read_text("utf-8") == rig.build({}) and same(ICON, icon())
    rig.save(OUT, {})
    icon().save(ICON, optimize=True)
    return True


if __name__ == "__main__":
    if not main("--check" in sys.argv):
        sys.exit("stale: %s or %s" % (OUT, ICON))
