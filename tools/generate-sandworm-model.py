"""Deterministic generator of the sandworm's model, skin and fang sprite.

Writes, under OpenGLTest/assets:
  models/entity/sandworm.bbmodel + sandworm.png   the desert boss (plans/SANDWORM.md)
  textures/items/sandworm_fang.png                 the fang it drops

The rig, UV, PNG, JSON and clip machinery is the hell mobs' generator's (tools/generate-hell-mob-models.py),
loaded from that file, so every generated project is written the same way: no randomness and no image
library, so re-running reproduces every file byte for byte. Run from the repo root:
    python -I tools/generate-sandworm-model.py           (writes the three files)
    python -I tools/generate-sandworm-model.py --check   (exit 1 if any file differs)

This is NOT a humanoid rig. The worm is a chain of rigid segments (SandwormChain), and the renderer draws the
same three parts once per segment at that segment's position and orientation:
  Head   the skull, upper jaw, upper fangs, eyes and crest (drawn at the head segment), with the lower
         jaw nested under it as the group Jaw (hinge at the back of the mouth)
  Body   one ring of the body (drawn at every body segment, scaled down toward the tail)
  Tail   the tapering last segment with its fluted tip
Every part is authored centered on its own origin (0, 0, 0) in pixels (16 px = 1 block) and faces -Z, so the
chain places a part by a matrix alone. The body ring is BODY_LINK_PX long plus an overlap on each end, so a
bent chain shows no gap.

Clip contract: idle, bite (its "impact" event is the moment the jaws snap shut) and hurt, all on Head and Jaw. Every
clip also holds Body and Tail in the display layout (laid out behind the head, one after another), which the game
never plays (the chain places the parts) but the wiki viewer and DevStudio do, so the model reads as a worm
instead of three parts stacked at the origin.
Sign convention (BbmodelLoader.ReadAnimations): a rotation (x, y, z) in degrees maps to engine Euler
(-x, -y, z); a positive x on Head or Jaw tips the snout down, so a positive Jaw x opens the mouth.

Pixel art uses a small hand-picked palette (never smooth noise): each face texel picks one of a few colors.
"""
import importlib.util
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

Clip, v = hell.Clip, hell.v

# The hell generator's humanoid bone list drives its clip and uuid code; this rig has its own.
hell.BONES = ("Head", "Jaw", "Body", "Tail")

BODY_LINK_PX = 40  # the chain's link distance for a body segment, in pixels (2.5 blocks)

pair = hell.pair
OCHRE = hell.palette("39202a 67302b 95442a c36b35 df9948 f5c76c ffe5a1")
ENAMEL = hell.palette("916049 c99261 e8bf82 f6dfa8 fff5d9")
AMBER = hell.palette("ca3217 ff701a ffac13 fff164")
MAW = hell.carved(hell.palette("1c1021 521328 942038 d64848"))
PLATE = hell.surface(OCHRE, hell.sides((
    "334444333444433", "23..44...44..32", "1233..333..3321", "012233222332210",
    "122112333211221", "211001111100112", "100110000011001", "001000111000100",
)), grain=2)
BASALT = hell.palette("211627 41202c 672738 993735 c65c34")
RIDGE = hell.surface(BASALT, hell.sides((
    "334444443333", "232333332232", "12..2222..21", "0112....2110",
    "001122221100", "111000000111", "000011110000",
)), grain=2)
THROAT = hell.surface(BASALT, {"north": (
    "011222222110", "123333333321", "232222222232", "321111111123",
    "210000000012", "210000000012", "121000000121", "212233332212",
)})


def shell(face, x, y, w, h, ax, ay):
    """Interlocking rows of scales under a stepped ridge and a pale worn lip."""
    edge = min(x, w - x - 1)
    if face == "down":
        return OCHRE[2]
    # Exposed leading edge, followed by a dark stepped band of chevrons.
    step = y - edge // 3
    if face == "up" and 1 <= step <= 7:
        return OCHRE[(6, 5, 3, 1, 0, 2, 4)[step - 1]]
    if edge == 0 or y == h - 1:
        return OCHRE[1]
    if y == 0:
        return OCHRE[6]
    ridge = y - min(5, edge // 3)
    if ridge in (0, 1, 2):
        return OCHRE[(2, 1, 5)[ridge]]
    if ridge < 0:
        return OCHRE[3 if y > 1 else 4]
    if y >= h - 3:
        return OCHRE[5 if y == h - 3 else 3]
    # Stagger the rows by half a scale. Keep whole scales on one swatch.
    row = y // 7
    col, u = divmod(x + 5 * (row % 2), 10)
    v = y % 7 + abs(u - 5) // 2
    if v == 6:
        return OCHRE[3]
    if v == 5 and 2 <= u <= 6:
        return OCHRE[5]
    return OCHRE[5 if (col + 3 * row) % 5 == 0 else 4]


def snout(face, x, y, w, h, ax, ay):
    """Paired vents and a stepped stripe across the digging plate."""
    if face == "north":
        dx = min(x, w - 1 - x)
        notch = y - dx // 3
        if 4 <= dx <= 10 and 5 <= notch <= 8:
            return OCHRE[0 if notch < 8 else 3]
        if 10 <= notch <= 12:
            return OCHRE[(3, 2, 5)[notch - 10]]
        if dx >= 18 and 5 <= notch < 10:
            return OCHRE[3]
    return shell(face, x, y, w, h, ax, ay)


def ivory(face, x, y, w, h, ax, ay, root=True):
    """Long flutes with dark roots and a bright cutting edge."""
    if face in ("down", "up"):
        return ENAMEL[3]
    edge = min(x, w - x - 1)
    if root and y < h // 5 + (x // 2) % 2:
        return ENAMEL[1 if edge else 0]
    return ENAMEL[2 if edge == 0 else 4 if edge == 1 or y > h * 2 // 3 else 3]


def tip(face, x, y, w, h, ax, ay):
    return ivory(face, x, y, w, h, ax, ay, root=False)


def eye(face, x, y, w, h, ax, ay):
    """Amber lateral eye with a slit pupil under a dark lid."""
    if face not in ("east", "west"):
        return OCHRE[0]
    dx, dy = abs(2 * x + 1 - w), abs(2 * y + 1 - h)
    if dx + dy > w + 1 or dy >= h - 1:
        return OCHRE[0]
    if x in (w // 2 - 2, w // 2 - 1) and y in (2, 3):
        return ENAMEL[4]
    if dx <= 2 or (dx <= 4 and dy <= 3):
        return OCHRE[0]
    return AMBER[min(3, (h - dy) // 3)]


SANDWORM = {
    "name": "sandworm",
    "uuid": 0xf0,
    "skin": 448,
    "origins": {"Head": (0, 0, 0), "Jaw": (0, -16, -18), "Body": (0, 0, 0), "Tail": (0, 0, 0)},
    "shapes": {
        "skull": (0.76, 1), "snout": (1, 0.63), "keel": (1, .55, 0, 22.5),
        "hood": (1, .68, -22.5), "chin": (.62, 1), **{f"gill_{i}": (.72, 1, 0, 22.5) for i in range(3)},
        "cheek": (0.58, 1, -22.5), "visor": (1, 0.87, 0, 22.5),
        "sabre": (0.8, 1), "hook": (0.22, 1),
        "fang": (0.52, 1), "incisor": (0.74, 1),
        "jaw": (0.68, 1), "tusk": (1, 0.44), "tooth": (1, 0.65),
        "ring": (0.83, 1), "shell": (1, 0.76), "flank": (.62, 1, -22.5), "scute": (.78, 1, 0, 22.5),
        "sail": (1, 0.74, 0, 22.5, 0), "crest": (1, 0.8, 0, 22.5, 0),
        "tail": (1, 0.5, 0, 90, 0), "sting": (1, 0.24, 0, 90, 0),
    },
    "cubes": [
        ("skull", "Head", (-23, -20, -19), (23, 21, 24), PLATE),
        ("snout", "Head", (-20, -5, -39), (20, 15, -13), snout),
        ("maw", "Head", (-15, -20, -25), (15, -4, -15), THROAT),
        *pair("jowl", "Head", (14, -21, -30), (20, -4, -14), RIDGE),
        ("gum", "Head", (-18, -7, -36), (18, -5, -22), MAW),
        *pair("cheek", "Head", (16, -15, -25), (28, 3, 11), shell),
        *pair("socket", "Head", (17, 0, -31), (25, 16, -6), RIDGE),
        *pair("eye", "Head", (24, 1, -29), (26, 15, -8), eye),
        *pair("visor", "Head", (11, 14, -32), (29, 21, -2), shell),
        ("crest", "Head", (-19, 15, -15), (19, 25, 18), shell),
        ("keel", "Head", (-8, 12, -35), (8, 21, -10), RIDGE),
        *pair("hood", "Head", (17, 1, -6), (30, 22, 20), shell),
        *[piece for i in range(3) for piece in pair(f"gill_{i}", "Head",
          (21, -13, -5 + i * 9), (28, 7, 3 + i * 9), RIDGE)],
        # The upper tusk sweeps forward, then bends back under the jaw.
        *pair("sabre", "Head", (14, -16, -41), (24, -3, -31), ivory),
        *pair("hook", "Head", (15, -29, -40), (23, -16, -32), tip),
        *pair("fang", "Head", (7, -16, -37), (14, -6, -30), ivory),
        *pair("incisor", "Head", (1, -12, -37), (7, -6, -31), ivory),
        ("jaw", "Jaw", (-17, -26, -37), (17, -16, -15), RIDGE),
        ("chin", "Jaw", (-14, -30, -38), (14, -23, -19), shell),
        ("tongue", "Jaw", (-12, -16, -34), (12, -14, -18), MAW),
        *pair("tusk", "Jaw", (10, -18, -36), (16, -7, -30), ivory),
        *pair("tooth", "Jaw", (2, -17, -36), (8, -10, -30), ivory),
        ("ring", "Body", (-19, -19, -BODY_LINK_PX // 2 - 2), (19, 17, BODY_LINK_PX // 2 + 2), PLATE),
        ("shell", "Body", (-22, 8, -18), (22, 22, 18), shell),
        *pair("flank", "Body", (15, -16, -17), (24, 12, 17), shell),
        ("sail", "Body", (-12, 19, -14), (12, 27, 11), RIDGE),
        # Pitch these pieces along the chain so each narrows toward the next.
        *pair("scute", "Body", (14, -12, 4), (26, 12, 18), RIDGE),
        ("tail", "Tail", (-16, 0, -38), (16, 38, -6), shell),
        ("sting", "Tail", (-9, 0, 5), (9, 30, 23), RIDGE),
    ],
}

NESTED_UNDER_HEAD = ("Jaw",)


def outliner(rig):
    cubes_of = {bone: [hell.uuid(rig, i + 1) for i, c in enumerate(rig["cubes"]) if c[1] == bone] for bone in hell.BONES}
    head = hell.group(rig, "Head", cubes_of["Head"] + [hell.group(rig, "Jaw", cubes_of["Jaw"])])
    return [head, hell.group(rig, "Body", cubes_of["Body"]), hell.group(rig, "Tail", cubes_of["Tail"])]


hell.outliner = outliner


BODY_OFFSET_PX = 48
TAIL_OFFSET_PX = 92


def laid_out(clip):
    """Holds the body ring and the tail behind the head, so a preview shows a worm (see the module doc)."""
    clip.pos("Body", [(0, v(0, 0, BODY_OFFSET_PX)), (clip.length, v(0, 0, BODY_OFFSET_PX))])
    clip.pos("Tail", [(0, v(0, 0, TAIL_OFFSET_PX)), (clip.length, v(0, 0, TAIL_OFFSET_PX))])
    return clip


def clips():
    idle = Clip("idle", 2.4, "loop", 1)
    # Breathing: the jaw works slowly and the head sways, as it lies in wait.
    idle.rot("Head", [(0, v(0, -4, 0)), (1.2, v(2, 4, 0)), (2.4, v(0, -4, 0))])
    idle.rot("Jaw", [(0, v(6)), (1.2, v(14)), (2.4, v(6))])
    bite = Clip("bite", 1.0, "once", 2)
    # Rears back with the jaws gaping, then snaps shut at the impact (0.45 s) and eases open again.
    bite.rot("Head", [(0, v()), (0.3, v(-16)), (0.45, v(22)), (0.7, v(8)), (1.0, v())])
    bite.rot("Jaw", [(0, v(4)), (0.3, v(52)), (0.45, v(-2)), (0.7, v(10)), (1.0, v(4))])
    bite.event(0.45, "impact")
    hurt = Clip("hurt", 0.4, "once", 3)
    hurt.rot("Head", [(0, v()), (0.06, v(-14, 10, 4)), (0.2, v(-4, 3, 1)), (0.4, v())])
    hurt.rot("Jaw", [(0, v()), (0.06, v(40)), (0.2, v(16)), (0.4, v())])
    return [laid_out(idle), laid_out(bite), laid_out(hurt)]


# ---- the fang sprite -----------------------------------------------------------------------------

FANG_SIZE = 32
# One character per texel. The fluted root gives way to a narrow ivory cutting edge.
FANG_COLORS = dict(zip("#:-=.+", [OCHRE[0], *ENAMEL]))
FANG = [
    "                                ",
    "                                ",
    "           #####  ####          ",
    "         ##:::::##::::##        ",
    "        #::---::--:---::#       ",
    "       #:-==--::-:--==-:#       ",
    "       #:==---:---===--::#      ",
    "        #--==---==---::--#      ",
    "         ##---==--::--==-#      ",
    "          #++..===...==--:#     ",
    "           #++...=..===--:#     ",
    "            #++.....===--:#     ",
    "             #++....===--:#     ",
    "             #++....==--::#     ",
    "             #++...===--:#      ",
    "             #++...===--:#      ",
    "            #++....==---:#      ",
    "            #++...===--:#       ",
    "           #++....==---:#       ",
    "           #++...===--:#        ",
    "          #++...===--:#         ",
    "         #++...===--:#          ",
    "        #++...===--:#           ",
    "       #++...===--:#            ",
    "      #++...==---##             ",
    "     #++..===--##               ",
    "    #+..===--##                 ",
    "   #+.==---##                   ",
    "  #.==--###                     ",
    "  #--###                        ",
    "  ###                           ",
    "                                ",
]


def fang_texel(x, y):
    c = FANG[y][x]
    return (0, 0, 0, 0) if c == " " else FANG_COLORS[c] + (255,)


# ---- outputs -------------------------------------------------------------------------------------

def model():
    """Each tusk bends at a shared ring. Shear both ends back and omit the internal caps."""
    project = hell.project(SANDWORM, clips())
    for piece in project["elements"]:
        section = piece["name"].split("_")[0]
        if section in ("hood", "cheek", "scute"):
            # Draw the outer edge back into the next plate.
            for point in piece["vertices"].values():
                if point[0] * piece["origin"][0] > 0:
                    point[2] += 7
        if section == "snout":
            for point in piece["vertices"].values():
                if point[2] < 0 and point[1] > 0:
                    point[2] += 6
        if section not in ("sabre", "hook"):
            continue
        root = section == "sabre"
        del piece["faces"]["down" if root else "up"]
        for vertex in piece["vertices"].values():
            if (vertex[1] > 0) == root:
                vertex[2] += 5 if root else 9
                vertex[0] += (1 if root else -3) * (1 if piece["origin"][0] > 0 else -1)
    return project


def outputs():
    text = hell.inline_number_arrays(json.dumps(model(), indent=4)) + "\n"
    return [
        (os.path.join(hell.ENTITY_DIR, "sandworm.bbmodel"), text.encode("utf-8"), True),
        (os.path.join(hell.ENTITY_DIR, "sandworm.png"), hell.skin(SANDWORM), False),
        (os.path.join(hell.ITEM_DIR, "sandworm_fang.png"), hell.png_bytes(FANG_SIZE, fang_texel), False),
    ]


if __name__ == "__main__":
    hell.main(outputs)
