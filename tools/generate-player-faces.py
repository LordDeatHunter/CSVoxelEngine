"""The features of the player's face, as styles: eyes and mouths are paints over the head (assets/models/player/eyes/<id>.png,
mouth/<id>.png), noses are models with a paint of the shadow under them, ears are models (nose/<id>.bbmodel, ears/<id>.bbmodel,
their skins embedded), with the assets/data/look entries of all four.

    python -I tools/generate-player-faces.py              (writes the files)
    python -I tools/generate-player-faces.py --check      (exit 1 if any file differs)

A paint is drawn on the north face of the head, 32x32 texels (player.bbmodel). Grays take the skin color (160 is the color
itself), pure blues the accent (the iris, the lips), everything else is kept off gray. Eyes stay above row 20 and mouths below
row 21, so that noses fit between them and a fringe or a beard leaves most of them free. Eyes drawn open also get
<id>_half.png and <id>_shut.png, the same with their lids down (player_eye_lids.py), and a wink <id>_wink.png, the eye it closes.
Models are in the player's own space: 16 units a block, the face looks to -Z, +X is its right side. A nose keeps its bridge
(above y 25.4) within z -4.2, where glasses sit, and its underside near y 24.6, over a mustache. A model with two faces lying
on each other or on the head (they would flicker) is refused.
"""
import io
import json
import sys
from pathlib import Path

from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))

from lowpoly_kit import Rig, center, cross, dot, sub, unit  # noqa: E402
from player_eye_lids import lids  # noqa: E402
from player_hair_kit import coplanar  # noqa: E402

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"
MODELS = ASSETS / "models" / "player"
DATA = ASSETS / "data" / "look"

# LookTint: 160 is the skin color itself, darker its shadows, lighter its highlights
SKIN = (70, 92, 112, 130, 146, 160, 176, 194, 214)
BASE = SKIN.index(160)

# ---- the paints ----

# The body's skin, and where the head's face lies in it
SHEET = (224, 176)
FACE = (32, 0)

# The skin's own shades: brows, lids and folds, shadows, highlights
FLESH = {"b": SKIN[1], "n": SKIN[2], "=": SKIN[3], "-": SKIN[4], "0": SKIN[5], "+": SKIN[6]}
# Lashes, the white and its shade, the iris dark, middle and light, a tear and its light
EYE = FLESH | {"l": (52, 40, 40), "w": (232, 236, 240), "s": (186, 194, 206), "d": (0, 0, 74), "i": (0, 0, 150), "g": (0, 0, 206),
               "t": (142, 190, 226), "T": (212, 234, 248)}
# The inside, the teeth and their shade, the tongue and its shade; the lips from dark to light
MOUTH = FLESH | {"m": (74, 30, 32), "M": (112, 42, 44), "e": (236, 230, 218), "E": (198, 188, 172), "p": (206, 104, 100),
                 "q": (168, 74, 76), "1": (0, 0, 96), "2": (0, 0, 132), "3": (0, 0, 160), "4": (0, 0, 200)}
# Light falls from the viewer's left into both eyes, so a glint shows in one of the two mirrored eyes only: which one (0 the
# eye on the viewer's right), and what the other has in its place
GLINT = (250, 252, 255)
GLINTS = {"1": (0, "d"), "2": (1, "d"), "3": (0, "g"), "4": (1, "g")}

IRIS = {"accent": "#3A5A8C", "accentName": "Iris"}
LIPS = {"accent": "#B4544E", "accentName": "Lips"}

# id: (name, extra fields, first row, the eye from its outer corner to the nose, what the eye on the viewer's left has instead: a
# first row and art of its own, or for a style that winks, the eye drawn here being shut, the style both are while open).
# The first letter is the fourth texel from the middle of the cheek (column 4 of the face), the nose begins at the tenth
EYES = {
    "normal": ("Normal", IRIS, 9, """
...nbbbb
...bnnnnb

...=llll=
...ls2d1l
...wwidiw
...wwigiw
...-wgggs
....----""", None),
    "round": ("Round", IRIS, 8, """
....bbb
...b...b

...lllll
..lw2d1wl
..wwdddww
..wwdidww
..wwigiww
..-sgggs-
...-----""", None),
    "almond": ("Almond", IRIS, 9, """
...bbbb
..n...bbb

.l
..lllll
..lw2d1ll
...widiwl
....sgggs
.....---""", None),
    "narrow": ("Narrow", IRIS, 11, """
..bbbbbbb


.llllllll
..ww2d1ww
..-sgggs-
...-----""", None),
    "lashes": ("Long Lashes", IRIS, 8, """
.....bbb
...bb...b

.l..====
..l.llll=
.lllw2d1l
...wwdidw
..lwwigiw
...lsgggs
....----""", None),
    "starry": ("Starry", IRIS, 8, """
....bbbb

....llll
...lddddl
..lw2211wl
..ww2211ww
..wwddddww
..wwiiiiww
..-siggis-
...-gggg-
....----""", None),
    "cat": ("Cat", IRIS, 9, """
..bbb
....bbbb

.ll
..lllllll
..lg4l3gl
..lgglggl
...iilii
....---""", None),
    "dots": ("Dots", IRIS, 10, """
....nnn


....ddd
....2d1
....did
....iii
....---""", None),
    "happy": ("Happy", {}, 9, """
...bbbb
..b....b


....lll
...lllll
..ll...ll
..l.....l

...-----""", None),
    "calm": ("Closed", {}, 10, """
...bbbbb


...-----
..-00000-
..l.....l
..ll...ll
...lllll
....---""", None),
    "wink": ("Wink", IRIS, 9, """
...bbbb
..b....b


....lll
...lllll
..ll...ll
..l.....l

...-----""", "normal"),
    "sleepy": ("Sleepy", IRIS, 9, """
...nnnn
..n....n

...-----
..-00000-
..=======
.llllllll
..ww2d1ww
...sgggs
....----""", None),
    "tired": ("Tired", IRIS, 9, """
.....bbbb
...bbb

...-----
..=llllll
..lw2d1ww
...sigis
..-.....-
..n=---=n
...nnnnn""", None),
    "smug": ("Smug", IRIS, 11, """
..bbbbbb
.......bb
..=======
..lllllll
..wwww2d1
..-swwiig
...-----""", (8, """
...bbbb
..bb..bb


..=======
..lllllll
..2d1wwww
..giiwws-
...-----""")),
    "determined": ("Determined", IRIS, 11, """
..bbbbbb
..bbbbbbbb
...lllllbb
..lw2d1ll
..wwigiww
..=sgggs=
...=====""", None),
    "angry": ("Angry", IRIS, 8, """
..bbb
...bbbbb
......bbbb

..llll
..wwlllll
..www2d1l
...swigiw
....sggs
.....---""", None),
    "sad": ("Sad", IRIS, 8, """
.......bb
.....bbb
...bbb

....llll
...ll2d1w
..lwwdidw
...wwigiw
....sggs
....----""", None),
    "teary": ("Teary", IRIS, 8, """
.......bb
.....bbbb
...bbb

....llll
...ls2d1l
..lwwdidw
...Twgggw
...TTttTt
...tt..t
...Tt
...t""", None),
    "worried": ("Worried", IRIS, 8, """
......bbb
....bbb

...lllll
..lwwwwwl
..ww2d1ww
..wwigiww
..swwwwws
..=-----=""", None),
    "surprised": ("Surprised", IRIS, 7, """
...bbbbb
..b.....b


...lllll
..lwwwwwl
..wwwwwww
..ww2d1ww
..wwigiww
..wwwwwww
..swwwwws
...-----""", None),
}

SHUT_ALREADY = ("happy", "calm")

# id: (name, extra fields, first row, the mouth as the viewer sees it, 14 texels wide: columns 9 to 22 of the face)
MOUTHS = {
    "smile": ("Smile", {}, 23, """
..n........n
...bbbbbbbb
...-======-
.....----"""),
    "neutral": ("Neutral", {}, 24, """
...bbbbbbbb
....------"""),
    "smirk": ("Smirk", {}, 22, """
.nn
..bbb
....bbbbbbb
...-=====-"""),
    "grin": ("Grin", {}, 22, """
.n..........n
.mmmmmmmmmmmm
..meeeeeeeem
...mEEEEEEm
....------"""),
    "laugh": ("Laugh", {}, 21, """
.n..........n
.mmmmmmmmmmmm
..meeeeeeeem
..mMMMMMMMMm
..mMMppppMMm
...mppppppm
....mmmmmm
.....----"""),
    "frown": ("Frown", {}, 23, """
....bbbbbb
..bbb----bbb
..n........n
....-====-"""),
    "pout": ("Pout", {}, 23, """
....nbbbbn
...-bnnnnb-
....-++++-
....======
.....----"""),
    "gasp": ("Gasp", {}, 22, """
.....nmmn
....nmMMmn
....mMMMMm
....mMppMm
....nmppmn
.....===="""),
    "tongue": ("Tongue Out", {}, 23, """
..n........n
..mmmmmmmmmm
...-mpppqm-
....=pppq=
.....pppq
.....=pq="""),
    "gritted": ("Gritted Teeth", {}, 22, """
..mmmmmmmmmm
.mEeEeEeEeEem
.mmmmmmmmmmmm
.meEeEeEeEeEm
..mmmmmmmmmm
....------"""),
    "buck_teeth": ("Buck Teeth", {}, 23, """
..n........n
...bbbbbbbb
...=eeEee=
....eeEee
....=----"""),
    "fangs": ("Fangs", {}, 23, """
..n........n
..mmmmmmmmmm
...ee====ee
...-e----e-"""),
    "tusks": ("Tusks", {}, 22, """
...e......e
..ee......ee
..eEmmmmmmEe
..=nbbbbbbn=
....-====-"""),
    "full_lips": ("Full Lips", LIPS, 22, """
....33..33
..2333333332
..1111111111
...34444443
....333333
....------"""),
    "thin_lips": ("Thin Lips", LIPS, 23, """
.....2..2
...22222222
...11111111
....444444
.....----"""),
    "bow_lips": ("Small Lips", LIPS, 23, """
.....3..3
....333333
.....1111
.....3443
......--"""),
}

# The shadow under a nose: the first row and the texels from column 11 of the face
SHADOWS = {
    "none": (19, """
....n..n
....-..-"""),
    "small": (20, "..-====-"),
    "button": (20, "..-====-"),
    "straight": (20, "..-====-"),
    "pointed": (20, "...====\n....--"),
    "upturned": (20, "..-====-"),
    "wide": (20, "-========-\n..------"),
    "hooked": (20, "..-====-\n...===="),
    "long": (20, "..-====-\n...====\n....--"),
    "clown": (21, "..======\n...----"),
}


def draw(sheet, first, art, place, letters):
    """Lays texel art on the face: place(column, letter) gives the texel's column there, and what it is drawn with."""
    for row, line in enumerate(art.strip("\n").split("\n")):
        for column, letter in enumerate(line):
            if letter == ".":
                continue
            x, letter = place(column, letter)
            ink = GLINT if letter == "glint" else letters[letter]
            sheet.putpixel((FACE[0] + x, FACE[1] + first + row), (ink, ink, ink, 255) if isinstance(ink, int) else (*ink, 255))


def eyes(first, art, other):
    sheet = Image.new("RGBA", SHEET, (0, 0, 0, 0))
    for left, (row, lines) in enumerate(((first, art), other or (first, art))):
        def place(column, letter):
            if letter in GLINTS:
                shown, instead = GLINTS[letter]
                letter = "glint" if shown == left else instead
            return 27 - column if left else 4 + column, letter
        draw(sheet, row, lines, place, EYE)
    return sheet


def eye_files(style, fields, first, art, other):
    """The style file's fields and the paints of a pair of eyes, by what is added to its id."""
    if style in SHUT_ALREADY:
        return fields, {"": eyes(first, art, other)}
    paints = {}
    if isinstance(other, str):
        fields, paints["_wink"] = fields | {"winks": True}, eyes(first, art, None)
        style = other
        _, _, first, art, other = EYES[other]
    paints[""] = eyes(first, art, other)
    pairs = lids(style, first, art), lids(style, *other) if other else (None, None)
    for suffix, down, other_down in zip(("_half", "_shut"), *pairs):
        paints[suffix] = eyes(*down, other_down)
    return fields | {"lids": True}, paints


def mouth(first, art):
    sheet = Image.new("RGBA", SHEET, (0, 0, 0, 0))
    # The face is seen from before it, so the viewer's left is its right
    draw(sheet, first, art, lambda column, letter: (22 - column, letter), MOUTH)
    return sheet


def shadow(first, art):
    sheet = Image.new("RGBA", SHEET, (0, 0, 0, 0))
    draw(sheet, first, art, lambda column, letter: (11 + column, letter), FLESH)
    return sheet


# ---- the models ----

DENSITY = 5
SKINS = (16, 24, 32, 48, 64)
# Inside the head, off its surface: where noses and ears begin
ROOT_Z = -3.25
RED = ((112, 24, 30), (150, 32, 36), (190, 44, 44), (220, 70, 62), (240, 128, 112))


def flesh(step):
    gray = SKIN[max(0, min(len(SKIN) - 1, BASE + step))]
    return gray, gray, gray, 255


class Feature(Rig):
    def __init__(self, name):
        super().__init__(name, SKINS[0], DENSITY)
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

    def nose(self, rings, paint=None):
        """A nose from the bridge down. rings: (y, half width at the face, half width in front, z in front, y at the face).
        Its back is open, inside the head."""
        rows = [[(-root, back, ROOT_Z), (-front, y, z), (front, y, z), (root, back, ROOT_Z)] for y, root, front, z, back in rings]
        points = [p for row in rows for p in row]
        faces, middle = [], [0, center(points)[1], ROOT_Z]
        for i in range(len(rows) - 1):
            inside = [0, (rings[i][4] + rings[i + 1][4]) / 2, ROOT_Z]
            for k, label in enumerate(("left", "front", "right")):
                a, b = 4 * i + k, 4 * i + 4 + k
                faces.append((label, [a, a + 1, b + 1, b], (1, 0, 0) if k == 1 else (0, 0, 1), inside))
        last = 4 * len(rows) - 4
        faces.append(("top", [0, 1, 2, 3], (1, 0, 0), middle))
        faces.append(("under", [last, last + 1, last + 2, last + 3], (1, 0, 0), middle))
        tip = min(points, key=lambda p: p[2])[1]
        self.mesh("nose", "Head", points, faces, paint or nose_paint(tip))

    def ear(self, path, sizes, toward, hollow=0.8):
        """A pair of ears along a path from the head to the tip: a leaf with a raised rim round its hollow side. sizes: (how far
        it reaches above the path, how far below, how thick) at each point; toward: where the hollow side looks; hollow: how far
        along the path it goes."""
        for side in (1, -1):
            rings, last = [], len(path) - 1
            for i, p in enumerate(path):
                ahead = unit(sub(path[min(i + 1, last)], path[max(i - 1, 0)]))
                out = unit(sub(toward, [dot(toward, ahead) * c for c in ahead]))
                up = cross(ahead, out)
                up = up if up[1] > 0 else [-c for c in up]
                above, below, thick = sizes[i]
                # The hollow runs out at the tip, whose cap is only flat while its outline bulges
                floor = 0.45 if i == last else 0
                ring = [(above, 0.35), (above * 0.55, floor), (-below * 0.45, floor), (-below, 0.35), (-below * 0.4, -0.9), (above * 0.5, -0.9)]
                rings.append([[side * (p[0] + up[0] * a + out[0] * b * thick), *(p[k] + up[k] * a + out[k] * b * thick for k in (1, 2))]
                              for a, b in ring])
            self.loft("ear", "Head", rings, ear_paint(rings, hollow), caps=(False, True))


def nose_paint(tip):
    """The front is lit, most on the tip on the viewer's left; the sides and the underside are in the shade."""
    def paint(t):
        if t.face in ("left", "right"):
            return flesh(-1)
        if t.face == "under" or t.ny < -0.5:
            return flesh(-2)
        across = t.x / max(1, t.w - 1)
        return flesh(1 if t.face == "front" and abs(t.py - tip) < 0.45 and 0.4 < across < 0.9 else 0)
    return paint


def ear_paint(rings, hollow):
    root, tip = center(rings[0]), center(rings[-1])
    way = sub(tip, root)

    def paint(t):
        along = dot(sub((t.px, t.py, t.pz), root), way) / dot(way, way)
        if t.face == "side0":
            return flesh(1)
        if t.face == "side1" and along < hollow:
            return flesh(-3 if along < hollow * 0.55 and t.y > 0 else -2)
        return flesh({"side1": 0, "side2": 0, "side3": -1, "side4": -1}.get(t.face, 0))
    return paint


def plain_ears(rig, scale, middle, reach):
    """Ears that lie on the head: the outline seen from the side, its back edge upright, its front leaning in to the lobe."""
    shape = ("11111110", "10000000", "0-------", "0-==--0-", "0-==-00-", "00=--00-", "00--00--", "-00000--", "-1100---", "--00----")
    values = {"1": 1, "0": 0, "-": -1, "=": -3}
    edge = [(-0.6, 26.2), (-0.15, 26.4), (1.0, 26.4), (1.0, 25.3), (0.35, 24.4), (-0.3, 24.4)]

    def paint(t):
        if t.face == "rim":
            return flesh(0 if abs(t.px) > reach - 0.35 else -1)
        z, y = (t.pz - middle[1]) / scale + 0.2, (t.py - middle[0]) / scale + 25.4
        return flesh(values[shape[max(0, min(9, int((26.4 - y) / 0.2)))][max(0, min(7, int((z + 0.6) / 0.2)))]])

    placed = [((z - 0.2) * scale + middle[1], (y - 25.4) * scale + middle[0]) for z, y in edge]
    for side in (1, -1):
        points = [(side * x, y, z) for x in (3.25, reach) for z, y in placed]
        inside, n = center(points), len(placed)
        faces = [("out", [n + i for i in ids], (0, 0, 1), inside) for ids in ((0, 1, 2, 3), (0, 3, 4, 5))]
        faces += [("rim", [i, n + i, n + (i + 1) % n, (i + 1) % n], (1, 0, 0), inside) for i in range(n)]
        rig.mesh("ear", "Head", points, faces, paint)


def clown(rig):
    """A red ball."""
    middle, size = (0, 24.95, -4.0), 0.85

    def paint(t):
        lit = 0.6 * t.ny + 0.45 * t.nx - 0.55 * t.nz
        return RED[max(0, min(4, int(1.9 + 2.4 * lit)))] + (255,)
    rings = []
    for up, wide in ((1, 0.45), (0.45, 1), (-0.45, 1), (-1, 0.45)):
        rings.append([[middle[0] + size * wide * x, middle[1] + size * up, middle[2] + size * wide * z]
                      for x, z in ((-0.42, -1), (0.42, -1), (1, -0.42), (1, 0.42), (0.42, 1), (-0.42, 1), (-1, 0.42), (-1, -0.42))])
    rig.loft("nose", "Head", rings, paint)


# Rings of Feature.nose
NOSES = {
    "none": ("Flat", None),
    "small": ("Small", [(25.6, 0.42, 0.42, -3.52, 25.6), (24.75, 0.55, 0.55, -3.95, 24.56)]),
    "button": ("Button", [(25.4, 0.35, 0.25, -3.6, 25.45), (25.15, 0.7, 0.5, -3.98, 25.3), (24.75, 0.7, 0.5, -3.98, 24.6),
                          (24.5, 0.35, 0.25, -3.65, 24.45)]),
    "straight": ("Straight", [(26.3, 0.4, 0.22, -3.5, 26.4), (25.3, 0.5, 0.3, -3.88, 25.6), (24.8, 0.68, 0.42, -4.12, 24.95),
                              (24.55, 0.62, 0.38, -3.98, 24.5)]),
    "pointed": ("Pointed", [(25.9, 0.4, 0.12, -3.55, 25.9), (24.85, 0.62, 0.12, -4.4, 24.55)]),
    "upturned": ("Upturned", [(25.7, 0.4, 0.25, -3.5, 25.7), (25.3, 0.5, 0.35, -3.8, 25.5), (25.1, 0.62, 0.5, -4.2, 25.2),
                              (24.55, 0.62, 0.55, -3.7, 24.5)]),
    "wide": ("Wide", [(25.8, 0.5, 0.35, -3.55, 25.8), (25.2, 0.8, 0.5, -3.9, 25.4), (24.85, 1.2, 0.7, -4.05, 25.0),
                      (24.5, 1.1, 0.65, -3.9, 24.45)]),
    "hooked": ("Hooked", [(26.3, 0.4, 0.22, -3.55, 26.4), (25.75, 0.5, 0.28, -4.12, 25.9), (25.0, 0.55, 0.32, -4.38, 25.3),
                          (24.3, 0.6, 0.22, -4.3, 24.7), (24.4, 0.5, 0.2, -4.0, 24.65)]),
    "long": ("Long", [(26.1, 0.42, 0.24, -3.55, 26.2), (25.4, 0.55, 0.32, -4.2, 25.7), (24.85, 0.6, 0.28, -5.3, 25.2),
                      (24.55, 0.55, 0.24, -5.2, 24.6)]),
    "clown": ("Clown", clown),
}

EARS = {
    "round": ("Round", lambda rig: plain_ears(rig, 1, (25.4, 0.2), 3.8)),
    "small": ("Small", lambda rig: plain_ears(rig, 0.68, (25.3, 0.2), 3.8)),
    "large": ("Large", lambda rig: rig.ear(
        [(3.2, 25.4, 0.0), (4.0, 25.6, 0.35), (4.9, 25.9, 0.9), (5.4, 26.05, 1.25)],
        [(0.8, 0.8, 0.3), (1.35, 1.2, 0.4), (1.25, 1.1, 0.35), (0.7, 0.6, 0.2)], (0.6, 0, -1), 0.75)),
    "pointed": ("Pointed", lambda rig: rig.ear(
        [(3.2, 24.9, 0.0), (3.95, 25.5, 0.35), (4.6, 26.5, 0.9), (5.3, 27.9, 1.7)],
        [(0.8, 0.9, 0.3), (1.0, 0.95, 0.4), (0.75, 0.7, 0.3), (0.05, 0.05, 0.06)], (1, 0, -0.55))),
    "elf": ("Elf", lambda rig: rig.ear(
        [(3.2, 25.2, 0.0), (4.1, 25.6, 0.5), (5.3, 26.3, 1.4), (6.4, 27.1, 2.4), (7.3, 28.0, 3.4)],
        [(0.9, 0.9, 0.35), (1.2, 1.05, 0.45), (0.95, 0.8, 0.36), (0.5, 0.42, 0.24), (0.04, 0.04, 0.05)], (0.7, 0, -1))),
    "elf_drooping": ("Drooping Elf", lambda rig: rig.ear(
        [(3.2, 25.6, 0.0), (4.2, 25.8, 0.45), (5.4, 25.5, 1.05), (6.5, 24.6, 1.6), (7.2, 23.3, 2.1)],
        [(0.8, 0.8, 0.35), (0.95, 1.0, 0.42), (0.75, 0.85, 0.34), (0.45, 0.5, 0.22), (0.04, 0.04, 0.05)], (0.5, 0.2, -1))),
    "goblin": ("Goblin", lambda rig: rig.ear(
        [(3.2, 25.4, 0.0), (4.15, 25.6, 0.25), (5.2, 25.9, 0.65), (6.5, 26.4, 1.15), (7.7, 27.0, 1.6)],
        [(1.1, 1.0, 0.35), (1.85, 1.5, 0.5), (1.5, 1.6, 0.45), (0.65, 0.75, 0.28), (0.05, 0.05, 0.05)], (0.4, 0, -1))),
    "none": ("Hidden", None),
}


# ---- the files ----

def png(sheet):
    data = io.BytesIO()
    sheet.save(data, "PNG", optimize=False)
    return data.getvalue()


def entry(slot, style, name, order, **fields):
    text = json.dumps({"name": name, "order": order, **fields}, indent=2) + "\n"
    return DATA / slot / (style + ".json"), text.replace("\n", "\r\n").encode("ascii")


def model(slot, style, build):
    rig = Feature(slot + "_" + style)
    if callable(build):
        build(rig)
    else:
        rig.nose(build)
    faults = coplanar(rig)
    if faults:
        sys.exit("%s %s: faces lie on each other:\n  %s" % (slot, style, "\n  ".join(map(str, faults))))
    return MODELS / slot / (style + ".bbmodel"), rig.project().encode("utf-8")


def files():
    """Every generated file: path and bytes."""
    for n, (style, (name, fields, first, art, other)) in enumerate(EYES.items()):
        fields, paints = eye_files(style, fields, first, art, other)
        yield entry("eyes", style, name, 10 * n, paint=True, **fields)
        for suffix, paint in paints.items():
            yield MODELS / "eyes" / (style + suffix + ".png"), png(paint)
    for n, (style, (name, fields, first, art)) in enumerate(MOUTHS.items()):
        yield entry("mouth", style, name, 10 * n, paint=True, **fields)
        yield MODELS / "mouth" / (style + ".png"), png(mouth(first, art))
    for n, (style, (name, build)) in enumerate(NOSES.items()):
        yield entry("nose", style, name, 10 * n, paint=True, **({"model": True} if build else {}))
        yield MODELS / "nose" / (style + ".png"), png(shadow(*SHADOWS[style]))
        if build:
            yield model("nose", style, build)
    for n, (style, (name, build)) in enumerate(EARS.items()):
        yield entry("ears", style, name, 10 * n, **({"model": True} if build else {}))
        if build:
            yield model("ears", style, build)


def main():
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


main()
