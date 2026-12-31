"""Deterministic generator of the hell mobs' models, skins and the ember shard sprite.

Writes, under OpenGLTest/assets:
  models/entity/hellbrute.bbmodel + hellbrute.png      the melee brute (L-10)
  models/entity/cinderwitch.bbmodel + cinderwitch.png  the fire caster
  textures/items/ember_shard.png                       the shard both drop, and the caster's bolt sprite

No randomness and no image library: every shade comes from a small integer hash of the texel, the PNGs
are encoded here with zlib at a fixed level and filter 0, and the JSON is dumped in a fixed key order, so
re-running reproduces every file byte for byte. Run from the repo root:
    python -I tools/generate-hell-mob-models.py           (writes the five files)
    python -I tools/generate-hell-mob-models.py --check   (exit 1 if any file differs)

Rig contract (EntityContract.RequireHumanoid, the goblin's): the groups Torso, Head, ArmL, ArmR, LegL and
LegR, with Head, ArmL and ArmR nested under Torso and the legs at the top level; the model faces -Z (the
"north" face is the front); units are pixels (16 px = 1 block) with the feet on y = 0. Group origins are
absolute pivots. Element rotations use the authored axes and mesh vertices are local to their origin.

Clip contract: both models have idle, walk, hurt, death and spawn; the brute's "melee" carries the
"impact" event and the caster's "throw" (its cast) carries "release" (Hellbrute.ValidateContent,
Cinderwitch.ValidateContent). The event times pace the attacks.

Sign convention (BbmodelLoader.ReadAnimations): a rotation (x, y, z) in degrees maps to engine Euler
(-x, -y, z). For limbs a NEGATIVE x raises a hanging limb forward and a positive x swings it back; for
the torso and head a positive x leans forward. Position keys are in pixels, y up.

UV layout: every face of every cube gets its own rectangle, packed in rows across the skin in cube
order (north, south, west, east, up, down, each its true size), and is painted by the cube's material.
"""
import json
import os
import re
import struct
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import eyelids
import texture_folders  # a flat texture path finds the file in its group folder

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ENTITY_DIR = os.path.join(ROOT, "OpenGLTest", "assets", "models", "entity")
ITEM_DIR = os.path.join(ROOT, "OpenGLTest", "assets", "textures", "items")
FACES = ("north", "south", "west", "east", "up", "down")
BONES = ("Torso", "Head", "ArmR", "ArmL", "LegR", "LegL")
NESTED = {"Head": "Torso", "ArmR": "Torso", "ArmL": "Torso"}


def hash2(a, b, seed=0):
    """A small integer hash of two ints, stable across Python versions."""
    v = (a * 374761393 + b * 668265263 + seed * 2246822519) & 0xFFFFFFFF
    v = ((v ^ (v >> 13)) * 1274126177) & 0xFFFFFFFF
    return v ^ (v >> 16)


def clamp(c):
    return tuple(max(0, min(255, int(v))) for v in c)


def shade(base, x, y, seed, spread=18):
    """The base color with a fine speckle and a coarser blotch, so no surface reads flat."""
    fine = hash2(x, y, seed) % (2 * spread + 1) - spread
    blotch = -14 if hash2(x // 2, y // 2, seed + 7) % 10 < 3 else 0
    return clamp(c + fine + blotch for c in base)


# ---- materials: (u, v, w, h, face, x, y) -> rgb, x and y the texel inside the face ------------------

def material(base, seed, spread=18):
    def paint(face, x, y, w, h, ax, ay):
        return shade(base, ax, ay, seed, spread)
    return paint


def face_with_eyes(base, seed, eye, eye_row, eye_cols, mouth=None):
    skin = material(base, seed)

    def paint(face, x, y, w, h, ax, ay):
        if face == "north":
            if y == eye_row and x in eye_cols:
                return eye
            if mouth is not None and y == eye_row + 3 and 2 <= x < w - 2:
                return mouth
        return skin(face, x, y, w, h, ax, ay)
    return paint


def surface(ramp, panels=None, grain=1, accents=None):
    """Place pixel motifs in local UVs. Break up exposed planes with short, staggered color runs."""
    def paint(face, x, y, w, h, ax, ay):
        tile = panels and panels.get(face)
        if tile:
            row = tile[y * len(tile) // h]
            ink = row[x * len(row) // w]
            if ink != ".":
                return ramp[int(ink)] if ink.isdigit() else accents[ink]

        # Grain follows leather straps and cloth folds. Keep clusters stable when the atlas is repacked.
        band = (y + x % 2) // (2 * grain)
        u = (x + hash2(band, w) % 3) // 3
        fleck = hash2(u, band, h) % 10
        tone = 2 + (fleck >= 7) - (fleck <= 1)
        if face == "down" or y == h - 1 and face != "up":
            tone = max(0, tone - 2)
        elif face == "up" or y == 0:
            tone += 1
        elif x in (0, w - 1) and w >= 5:
            tone -= 1
        return ramp[tone]
    return paint


def sides(tile):
    return dict.fromkeys(("north", "south", "east", "west"), tile)


# ---- the two rigs: cubes as (name, bone, from, to, material) --------------------------------------

def palette(swatches):
    """Read a dark-to-light row of hex colors shared by related materials."""
    return [tuple(bytes.fromhex(color)) for color in swatches.split()]


def carved(shades):
    """Pick from four adjacent swatches. Cluster chipped highlights in two-pixel patches."""
    shadow, base, light, glint = shades

    def paint(face, x, y, w, h, ax, ay):
        chip = hash2(ax // 2, ay // 2) % 8
        if h == 1 and face == "down":
            return shadow
        if y == 0 and h > 1:
            return glint if chip < 2 else light
        if y == h - 1 and h > 2:
            return shadow
        if w > 3 and x in (0, w - 1):
            return shadow if chip < 5 else base
        if (h == 1 or w == 1) and chip < 3:
            return shades[chip + 1]
        return light if chip == 1 else base
    return paint


def pair(name, bone, start, end, paint):
    """Mirror the right-hand detail across X. Only limbs get a side-specific pivot."""
    x, y, z = start
    u, v, w = end
    limb = bone in ("Arm", "Leg")
    return [(name + "_right", bone + "R" if limb else bone, start, end, paint),
            (name + "_left", bone + "L" if limb else bone, (-u, y, z), (-x, v, w), paint)]


RED = palette("411b24 69232a 94312b b84a31 e47542")
OXBLOOD = carved(RED[:4])
HIDE = carved(RED[1:])
IRON = carved(palette("211d29 403643 605260 847480"))
BRASS = carved(palette("673820 9d582d c57c39 e9a858"))
IVORY = carved(palette("947055 c89f72 e9cd98 fff0cd"))
FLAME = carved(palette("ff8b16 ffaf21 ffd344 fff36b"))
BRUTE = {
    "shapes": {
        "chest": (0.78, 1.04), "pelt": (0.48, 1), "buckle": (0.68, 1),
        "horn_base": (1, 0.85, 22.5), "horn": (1, 0.55, -22.5, 0, 0),
        "tip": (1, 0, 45, 0, 0), "tusk": (1, 0, -22.5, -22.5, 0),
        "brow": (1, 1, 22.5), "jaw": (0.8, 1), "pec": (0.82, 1),
        "spike": (1, 0, -22.5, 0, 0), "deltoid": (0.8, 1.08),
        "pauldron": (1.1, 0.8), "shackle": (1, 0.94), "scar": (1, 1, -22.5),
    },
    "name": "hellbrute",
    "uuid": 0xb0,
    "skin": 128,
    "origins": {"Torso": (0, 11, 0), "Head": (0, 23, -1), "ArmR": (9.5, 22, 0), "ArmL": (-9.5, 22, 0),
                "LegR": (3.5, 11, 0), "LegL": (-3.5, 11, 0)},
    "cubes": [
        ("torso", "Torso", (-5, 11, -3), (5, 20, 3), OXBLOOD),
        ("chest", "Torso", (-7, 17, -4), (7, 24, 4), HIDE),
        ("hump", "Torso", (-5, 20, 3), (5, 26, 6), OXBLOOD),
        ("belt", "Torso", (-6, 10, -3.5), (6, 13, 3.5), IRON),
        ("buckle", "Torso", (-2, 10, -4), (2, 13, -3.5), BRASS),
        ("pelt", "Torso", (-2.5, 6, -3.7), (2.5, 10, -3), OXBLOOD),
        ("skull", "Head", (-4, 23, -6), (4, 30, 1), OXBLOOD),
        ("jaw", "Head", (-3.5, 21, -8), (3.5, 24, -4.1), HIDE),
        ("snout", "Head", (-1.5, 24, -8), (1.5, 25.8, -6), HIDE),
        *pair("eye", "Head", (1, 25.8, -6.3), (3.2, 26.6, -5.9), FLAME),
        *pair("brow", "Head", (0.3, 26.6, -7), (4.3, 28, -5), HIDE),
        *pair("tusk", "Head", (1.7, 22.3, -9), (3.3, 26, -6.8), IVORY),
        *pair("horn_base", "Head", (4, 26, -4), (7, 29, -1), BRASS),
        *pair("horn", "Head", (4.8, 28, -4), (7.7, 32, -1), IVORY),
        *pair("tip", "Head", (6.6, 30.9, -3.6), (9, 34.8, -1.4), IVORY),
        *pair("pec", "Torso", (0.3, 18, -5), (6.6, 22, -3.3), HIDE),
        *pair("arm", "Arm", (7.1, 10.2, -2.5), (12, 23, 2.5), HIDE),
        *pair("deltoid", "Arm", (7, 18, -3.5), (13, 24, 3.5), OXBLOOD),
        *pair("shackle", "Arm", (6.5, 10, -3.5), (12.5, 14, 3.5), IRON),
        *pair("rim", "Arm", (6.3, 13, -3.7), (12.7, 14.1, 3.7), BRASS),
        *pair("fist", "Arm", (6.5, 5, -3), (12.5, 10, 3), OXBLOOD),
        *pair("thumb", "Arm", (6, 7, -4), (8, 9.8, -2), HIDE),
        *pair("knuckles", "Arm", (8, 6, -3.6), (12, 9, -3), HIDE),
        *pair("leg", "Leg", (1, 2.2, -2.5), (5.8, 11, 2.5), OXBLOOD),
        *pair("anklet", "Leg", (0.7, 2, -3), (6.3, 4, 3), IRON),
        *pair("hoof", "Leg", (0.5, 0, -4), (6.5, 2, 3), IRON),
        ("pauldron", "ArmR", (6.8, 21, -4.2), (14, 25, 4.2), IRON),
        ("spike", "ArmR", (9, 24, -2), (13, 30, 2), IVORY),
        ("stud", "ArmR", (12, 22, -4.5), (13, 23, -4), BRASS),
        *pair("nostril", "Head", (0.4, 24.5, -8.3), (1.2, 25.3, -8), IRON),
        *pair("scar", "Torso", (3, 19, -5.2), (4, 21, -4.4), OXBLOOD),
        *pair("bolt", "Arm", (10, 11, -3.9), (11, 12, -3), BRASS),
    ],
}

PLUM = palette("170f24 2e183a 482451 663266 914877 b96084")
RUSSET = palette("39152a 712237 a73a37 d65d3c f39557")
COPPER = palette("54232a 893831 b95630 e78037 ffb64b")
FIRE = palette("a42620 e54b13 ff8a16 ffc835 fff5a3")
NIGHT = surface(PLUM[:5], grain=2)
MAGENTA = surface(PLUM[1:], grain=2)
BRAID = surface(RUSSET, sides(["1223", "3211", "1322", "2113", "3221", "1123", "2121", "1011"]))
BAND = surface(COPPER, sides(["344333334443", "222122222122", "100011100011"]))
GLOVE = surface(FIRE, sides(["011110", "122321", "234432", "123332", "012210"]))
LACING = surface(PLUM + FIRE[1:], {"north": [
    "1100000000000011", "2210000000000122", "2221000110001222", "2222101111012222",
    "2222160110612222", "2222116776112222", "2222160110612222", "2222116776112222",
    "2222160110612222", "2222111111112222", "1222211111122221", "1122222222222211",
]})
VISAGE = surface(RUSSET + FIRE, {"north": [
    "000000000000", "011111111110", "121111111121", "100111111001",
    "100000000001", "108800008801", "108901109801", "211123321112",
    "222223322222", "122100001221", "112222222211", "001111111100",
]})
SKIRT = surface(PLUM + FIRE[1:], sides([
    "01121100112110011211", "12232211223221122321", "12332112233221123321",
    "12332112233221123321", "12332112233221123321", "12.321122.322112.321",
    "12332112233221123321", "12242112244221124221", "12424212422421242421",
    "14262424266242426241", "32676262677626267623", "26787676788767678762",
    "11100111100111100111", "00000000000000000000",
]))
WITCH = {
    "name": "cinderwitch", "uuid": 0xc0, "skin": 224, "texels_per_unit": 2,
    "origins": {"Torso": (0, 9, 0), "Head": (0, 18, 0), "ArmR": (5.5, 17, 0), "ArmL": (-5.5, 17, 0),
                "LegR": (1.75, 9, 0), "LegL": (-1.75, 9, 0)},
    "shapes": {
        "bodice": (0.76, 1), "skirt": (1.28, 0.72), "peplum": (1.28, 0.85),
        "collar": (0.85, 1.1), "lock": (0.65, 1),
        "cheek": (0.68, 1), "brim": (1, 0.92), "crown": (1, 0.56, 22.5, 0, 0),
        "fold": (1, 0.55, 67.5, 0, 0), "sleeve": (1.22, 0.72),
        "cuff": (1.1, 1), "boot": (1, 0.85), "buckle": (1, 1, 45),
    },
    "cubes": [
        ("bodice", "Torso", (-3.8, 9, -2.4), (3.8, 18, 2.4), MAGENTA),
        ("skirt", "Torso", (-4.8, 2.8, -3.4), (4.8, 10.5, 3.4), SKIRT),
        ("peplum", "Torso", (-3.9, 8, -2.8), (3.9, 12, 2.8), NIGHT),
        ("belt", "Torso", (-3.5, 11, -2.45), (3.5, 12.5, 2.45), BAND),
        ("collar", "Torso", (-4.45, 15, -3), (4.45, 18.5, 3), NIGHT),
        ("lacing", "Torso", (-3.1, 12, -3.1), (3.1, 17.8, -2), LACING),
        ("face", "Head", (-3, 18, -3.4), (3, 24, 2), VISAGE),
        ("hair", "Head", (-3.6, 17, 0), (3.6, 24, 3.6), BRAID),
        *pair("cheek", "Head", (2.8, 17.8, -3.7), (4, 24, 1), BRAID),
        *pair("lock", "Head", (2.35, 15.3, -3.8), (3.6, 19.3, -2.4), BRAID),
        *pair("bead", "Head", (2.4, 16, -3.95), (3.55, 17, -2.25), BAND),
        ("brim", "Head", (-8, 23.3, -6.5), (8, 24.5, 6.5), NIGHT),
        ("hatband", "Head", (-4.2, 24.5, -4.1), (4.2, 26, 4.1), BAND),
        ("buckle", "Head", (-1, 24, -4.6), (1, 26, -4), GLOVE),
        ("crown", "Head", (-3.8, 25.6, -3.7), (3.8, 31, 3.7), NIGHT),
        ("charm", "Head", (-7.75, 29, -0.5), (-6.75, 31.5, 0.5), GLOVE),
        ("fold", "Head", (-4, 29.3, -2), (0, 35.4, 2), MAGENTA),
        *pair("sleeve", "Arm", (3.55, 10, -2), (7.45, 18, 2), MAGENTA),
        *pair("cuff", "Arm", (3.2, 9.6, -2.3), (7.8, 11.2, 2.3), BAND),
        *pair("fire", "Arm", (4.15, 7.4, -1.6), (6.85, 10, 1.6), GLOVE),
        *pair("boot", "Leg", (0.3, 0, -2), (3.2, 9, 1.5), NIGHT),
    ],
}


def face_size(frm, to, face, density):
    dx, dy, dz = (int(round((to[i] - frm[i]) * density)) for i in range(3))
    return {"north": (dx, dy), "south": (dx, dy), "west": (dz, dy), "east": (dz, dy),
            "up": (dx, dz), "down": (dx, dz)}[face]


def pack(rig):
    """Lays every cube face out in rows across the skin: {(cube index, face): (u, v, w, h)}."""
    density = rig.get("texels_per_unit", 1)
    places = {}
    u = v = row = 0
    for i, (_, _, frm, to, _) in enumerate(rig["cubes"]):
        for face in FACES:
            w, h = (max(1, s) for s in face_size(frm, to, face, density))
            if u + w > rig["skin"]:
                u, v, row = 0, v + row, 0
            places[(i, face)] = (u, v, w, h)
            u += w
            row = max(row, h)
    assert v + row <= rig["skin"], rig["name"] + " does not fit its skin"
    return places


def uuid(rig, n):
    return "4e110000-0000-4000-8000-%04x%08x" % (rig["uuid"], n)


def bone_uuid(rig, bone):
    return uuid(rig, 0x100 + BONES.index(bone))


def sculpt(element, bottom=1, top=1, roll=0, pitch=0, anchor=0.5):
    """Taper two rectangular rings, collapsing a zero-size end to one vertex.
    Keep untapered pieces as cubes. Anchor is the pivot height as a fraction of the piece."""
    lo, hi = element["from"], element["to"]
    origin = [(a + b) / 2 for a, b in zip(lo, hi)]
    origin[1] = lo[1] + (hi[1] - lo[1]) * anchor
    element["origin"] = origin
    element["rotation"] = [pitch, 0, -roll if element["name"].endswith("_left") else roll]
    if bottom == top == 1:
        return element

    vertices = {}
    for level, scale in enumerate((bottom, top)):
        for corner, (x, z) in enumerate(((-1, -1), (1, -1), (1, 1), (-1, 1))):
            vertices[str(level * 4 + corner)] = [
                x * (hi[0] - lo[0]) * scale / 2,
                (hi if level else lo)[1] - origin[1],
                z * (hi[2] - lo[2]) * scale / 2,
            ]
            if scale == 0:
                break

    # Perimeter order and UV corners match Chunk.CubeFaces, including both caps.
    faces = {}
    for side, corners in (("north", "0451"), ("south", "2673"), ("west", "3740"),
                          ("east", "1562"), ("up", "4765"), ("down", "3012")):
        u, v, r, b = element["faces"][side]["uv"]
        uv = dict(zip(corners, ([u, b], [u, v], [r, v], [r, b])))
        for keys, apex, edge in (("0123", "0", b), ("4567", "4", v)):
            if (bottom if apex == "0" else top) != 0:
                continue
            uv = {key: value for key, value in uv.items() if key not in keys}
            if not uv:
                break
            if len(uv) == 2:
                uv[apex] = [(u + r) / 2, edge]
                # Keep the apex in the winding position of the collapsed edge.
                corners = "".join(dict.fromkeys(apex if key in keys else key for key in corners))
        if uv:
            faces[side] = {"vertices": list(corners), "uv": uv, "texture": 0}
    return {"name": element["name"], "uuid": element["uuid"], "type": "mesh", "origin": origin,
            "rotation": element["rotation"], "vertices": vertices, "faces": faces}


def element(rig, i, cube, places):
    name, bone, frm, to, _ = cube
    faces = {}
    for face in FACES:
        u, v, w, h = places[(i, face)]
        faces[face] = {"uv": [u, v, u + w, v + h], "texture": 0}
    piece = {
        "name": name,
        "box_uv": False,
        "rescale": False,
        "locked": False,
        "from": list(frm),
        "to": list(to),
        "autouv": 0,
        "color": 0,
        "origin": list(rig["origins"][bone]),
        "rotation": [0, 0, 0],
        "type": "cube",
        "uuid": uuid(rig, i + 1),
        "faces": faces,
    }
    key = name.removesuffix("_left").removesuffix("_right")
    shape = rig.get("shapes", {}).get(key)
    return sculpt(piece, *shape) if shape else piece


def group(rig, bone, children):
    return {
        "name": bone,
        "origin": list(rig["origins"][bone]),
        "color": 0,
        "uuid": bone_uuid(rig, bone),
        "export": True,
        "mirror_uv": False,
        "isOpen": True,
        "locked": False,
        "visibility": True,
        "autouv": 0,
        "rotation": [0, 0, 0],
        "children": children,
    }


def outliner(rig):
    cubes_of = {bone: [uuid(rig, i + 1) for i, c in enumerate(rig["cubes"]) if c[1] == bone] for bone in BONES}
    torso = group(rig, "Torso", cubes_of["Torso"] + [group(rig, b, cubes_of[b]) for b in ("Head", "ArmL", "ArmR")])
    return [torso, group(rig, "LegL", cubes_of["LegL"]), group(rig, "LegR", cubes_of["LegR"])]


# ---- clips ---------------------------------------------------------------------------------------

def num(v):
    s = ("%.3f" % v).rstrip("0").rstrip(".")
    return "0" if s in ("", "-0") else s


class Clip:
    def __init__(self, name, length, loop, n):
        self.name, self.length, self.loop, self.n = name, length, loop, n
        self.tracks = {}
        self.events = []

    def rot(self, bone, keys):
        self.tracks.setdefault(bone, {})["rotation"] = keys
        return self

    def pos(self, bone, keys):
        self.tracks.setdefault(bone, {})["position"] = keys
        return self

    def event(self, time, script):
        self.events.append((time, script))
        return self

    def build(self, rig):
        counter = [0]

        def key_uuid():
            counter[0] += 1
            return uuid(rig, 0x10000 * self.n + counter[0])

        animators = {}
        for bone in BONES:
            if bone not in self.tracks:
                continue
            kfs = []
            for channel in ("rotation", "position", "scale"):
                for t, val in self.tracks[bone].get(channel, []):
                    kfs.append({
                        "channel": channel,
                        "data_points": [{"x": num(val[0]), "y": num(val[1]), "z": num(val[2])}],
                        "uuid": key_uuid(),
                        "time": t,
                        "color": -1,
                        "interpolation": "catmullrom",
                    })
            animators[bone_uuid(rig, bone)] = {"name": bone, "type": "bone", "keyframes": kfs}
        if self.events:
            animators["effects"] = {"name": "Effects", "type": "effect", "keyframes": [{
                "channel": "timeline",
                "data_points": [{"script": s}],
                "uuid": key_uuid(),
                "time": t,
                "color": -1,
                "interpolation": "linear",
            } for t, s in self.events]}
        return {
            "uuid": uuid(rig, 0x300 + self.n),
            "name": self.name,
            "loop": self.loop,
            "override": False,
            "length": self.length,
            "snapping": 24,
            "selected": False,
            "anim_time_update": "",
            "blend_weight": "",
            "start_delay": "",
            "loop_delay": "",
            "animators": animators,
        }


def v(x=0.0, y=0.0, z=0.0):
    return (x, y, z)


def cycle(times, xs, make):
    return [(t, make(x)) for t, x in zip(times, xs)]


def common_clips(heavy):
    """hurt, death and spawn: the same beats for both, the brute's slower and deeper."""
    s = 1.25 if heavy else 1.0
    hurt = Clip("hurt", 0.4, "once", 5)
    hurt.rot("Torso", [(0, v()), (0.06, v(-12 / s, 0, 4)), (0.18, v(-4, 0, 1)), (0.4, v())])
    hurt.rot("Head", [(0, v()), (0.06, v(-18, 8, 0)), (0.2, v(-5, 2, 0)), (0.4, v())])
    hurt.rot("ArmR", [(0, v()), (0.06, v(-18, 0, 24)), (0.2, v(-5, 0, 6)), (0.4, v())])
    hurt.rot("ArmL", [(0, v()), (0.06, v(-18, 0, -24)), (0.2, v(-5, 0, -6)), (0.4, v())])
    death = Clip("death", 0.8, "once", 6)
    death.rot("Head", [(0, v()), (0.2, v(-26, 12, 0)), (0.8, v(-32, 12, 0))])
    death.rot("ArmR", [(0, v()), (0.18, v(-90, 0, 22)), (0.5, v(-125, 0, 36)), (0.8, v(-115, 0, 32))])
    death.rot("ArmL", [(0, v()), (0.18, v(-78, 0, -22)), (0.5, v(-118, 0, -36)), (0.8, v(-108, 0, -32))])
    death.rot("LegR", [(0, v()), (0.25, v(22)), (0.8, v(28))])
    death.rot("LegL", [(0, v()), (0.25, v(-18)), (0.8, v(-24))])
    spawn = Clip("spawn", 0.45, "once", 7)
    spawn.pos("Torso", [(0, v(0, -2.5 * s)), (0.18, v(0, 1.0)), (0.32, v(0, -0.4)), (0.45, v())])
    spawn.rot("ArmR", [(0, v(-90, 0, 24)), (0.18, v(-105, 0, 30)), (0.45, v())])
    spawn.rot("ArmL", [(0, v(-90, 0, -24)), (0.18, v(-105, 0, -30)), (0.45, v())])
    spawn.rot("Head", [(0, v(-12)), (0.18, v(-8)), (0.45, v())])
    return [hurt, death, spawn]


def guard_clips():
    """A brute's guard (CB-11): both arms swung up and in before the chest and face,
    the body set back behind them, up within 0.15 s and held for the rest of the clip (the mob cuts it when it
    lowers the guard); and the break a heavy blow smashes it open with, the arms flung wide and the body rocked back."""
    guard = Clip("guard", 2.0, "once", 11)
    guard.rot("Torso", [(0, v()), (0.15, v(-8, 0, 0)), (2.0, v(-8, 0, 0))])
    guard.rot("Head", [(0, v()), (0.15, v(12, 0, 0)), (2.0, v(12, 0, 0))])
    guard.rot("ArmR", [(0, v()), (0.15, v(-80, 0, 40)), (2.0, v(-80, 0, 40))])
    guard.rot("ArmL", [(0, v()), (0.15, v(-80, 0, -40)), (2.0, v(-80, 0, -40))])
    guard.rot("LegR", [(0, v()), (0.15, v(10)), (2.0, v(10))])
    guard.rot("LegL", [(0, v()), (0.15, v(-12)), (2.0, v(-12))])
    guard_break = Clip("guard_break", 1.0, "once", 12)
    guard_break.rot("Torso", [(0, v(-8, 0, 0)), (0.12, v(-22, 0, 0)), (0.5, v(-12, 0, 3)), (1.0, v())])
    guard_break.rot("Head", [(0, v(12, 0, 0)), (0.12, v(-22, 0, 0)), (0.5, v(-8, 0, 0)), (1.0, v())])
    guard_break.rot("ArmR", [(0, v(-80, 0, 40)), (0.12, v(-50, 0, -55)), (0.5, v(-20, 0, -30)), (1.0, v())])
    guard_break.rot("ArmL", [(0, v(-80, 0, -40)), (0.12, v(-50, 0, 55)), (0.5, v(-20, 0, 30)), (1.0, v())])
    guard_break.rot("LegR", [(0, v(10)), (0.12, v(-16)), (0.5, v(-6)), (1.0, v())])
    guard_break.rot("LegL", [(0, v(-12)), (0.12, v(18)), (0.5, v(8)), (1.0, v())])
    return [guard, guard_break]


def brute_clips():
    idle = Clip("idle", 2.8, "loop", 1)
    # Heavy breathing: the hunched chest heaves, the fists hang and sway, the head swings slowly.
    idle.pos("Torso", [(0, v()), (1.4, v(0, 0.7)), (2.8, v())])
    idle.rot("Torso", [(0, v(8, 0, 0)), (0.7, v(10, 0, 1.5)), (1.4, v(8, 0, 0)), (2.1, v(10, 0, -1.5)), (2.8, v(8, 0, 0))])
    idle.rot("Head", [(0, v(-8, 0, 0)), (0.9, v(-6, 16, 0)), (1.4, v(-8, 0, 0)), (2.0, v(-6, -12, 0)), (2.8, v(-8, 0, 0))])
    idle.rot("ArmR", [(0, v(-6, 0, 6)), (1.4, v(2, 0, 9)), (2.8, v(-6, 0, 6))])
    idle.rot("ArmL", [(0, v(-6, 0, -6)), (1.4, v(2, 0, -9)), (2.8, v(-6, 0, -6))])
    t = [0, 0.3, 0.6, 0.9, 1.2]
    walk = Clip("walk", 1.2, "loop", 2)
    # A lumbering stomp: short heavy strides, a deep bob at each footfall, the shoulders rolling.
    walk.pos("Torso", [(0, v(0, -0.8)), (0.3, v(0, 0.6)), (0.6, v(0, -0.8)), (0.9, v(0, 0.6)), (1.2, v(0, -0.8))])
    walk.rot("Torso", [(0, v(12, 8, 0)), (0.3, v(10, 0, 3)), (0.6, v(12, -8, 0)), (0.9, v(10, 0, -3)), (1.2, v(12, 8, 0))])
    walk.rot("Head", [(0, v(-10, -6, 0)), (0.3, v(-8, 0, -2)), (0.6, v(-10, 6, 0)), (0.9, v(-8, 0, 2)), (1.2, v(-10, -6, 0))])
    walk.rot("ArmR", cycle(t, [-30, -4, 30, 4, -30], lambda x: v(x, 0, 8)))
    walk.rot("ArmL", cycle(t, [30, 4, -30, -4, 30], lambda x: v(x, 0, -8)))
    walk.rot("LegR", cycle(t, [26, 3, -26, -3, 26], lambda x: v(x)))
    walk.rot("LegL", cycle(t, [-26, -3, 26, 3, -26], lambda x: v(x)))
    walk.pos("LegR", [(0, v()), (0.6, v()), (0.9, v(0, 1.4)), (1.2, v())])
    walk.pos("LegL", [(0, v()), (0.3, v(0, 1.4)), (0.6, v()), (1.2, v())])
    melee = Clip("melee", 0.85, "once", 4)
    # Both fists raised overhead, a held beat, then hammered down into the ground at the impact
    # (0.45 s) with the whole body following through, then a slow heave back up.
    melee.pos("Torso", [(0, v()), (0.22, v(0, 1.0)), (0.36, v(0, 1.2)), (0.45, v(0, -2.2)), (0.6, v(0, -1.6)), (0.85, v())])
    melee.rot("Torso", [(0, v(8, 0, 0)), (0.22, v(-14, 0, 0)), (0.36, v(-18, 0, 0)), (0.45, v(30, 0, 0)), (0.6, v(26, 0, 0)), (0.85, v(8, 0, 0))])
    melee.rot("Head", [(0, v(-8)), (0.22, v(-4)), (0.45, v(-20)), (0.6, v(-18)), (0.85, v(-8))])
    melee.rot("ArmR", [(0, v()), (0.22, v(-165, 0, -14)), (0.36, v(-172, 0, -16)), (0.45, v(-40, 0, -6)), (0.6, v(-30, 0, -4)), (0.85, v())])
    melee.rot("ArmL", [(0, v()), (0.22, v(-165, 0, 14)), (0.36, v(-172, 0, 16)), (0.45, v(-40, 0, 6)), (0.6, v(-30, 0, 4)), (0.85, v())])
    melee.rot("LegR", [(0, v()), (0.22, v(-6)), (0.45, v(16)), (0.6, v(12)), (0.85, v())])
    melee.rot("LegL", [(0, v()), (0.22, v(-6)), (0.45, v(16)), (0.6, v(12)), (0.85, v())])
    melee.event(0.45, "impact")
    return [idle, walk, melee] + guard_clips() + common_clips(heavy=True)


def witch_clips():
    idle = Clip("idle", 2.4, "loop", 1)
    # A restless caster: the robe sways, the hands circle a little as if keeping a flame alive.
    idle.pos("Torso", [(0, v()), (1.2, v(0, 0.4)), (2.4, v())])
    idle.rot("Torso", [(0, v(0, 0, 0)), (0.6, v(0, 4, 2)), (1.2, v(0, 0, 0)), (1.8, v(0, -4, -2)), (2.4, v(0, 0, 0))])
    idle.rot("Head", [(0, v()), (0.8, v(4, 12, 0)), (1.2, v()), (1.7, v(2, -10, 0)), (2.4, v())])
    idle.rot("ArmR", [(0, v(-30, 0, 6)), (0.6, v(-38, 8, 10)), (1.2, v(-30, 0, 6)), (1.8, v(-24, -8, 4)), (2.4, v(-30, 0, 6))])
    idle.rot("ArmL", [(0, v(-24, 0, -6)), (0.6, v(-18, -8, -4)), (1.2, v(-24, 0, -6)), (1.8, v(-32, 8, -10)), (2.4, v(-24, 0, -6))])
    t = [0, 0.25, 0.5, 0.75, 1.0]
    walk = Clip("walk", 1.0, "loop", 2)
    # A gliding shuffle: short steps under the robe, the arms half raised and barely swinging.
    walk.pos("Torso", [(0, v(0, 0.2)), (0.25, v(0, 0.6)), (0.5, v(0, 0.2)), (0.75, v(0, 0.6)), (1.0, v(0, 0.2))])
    walk.rot("Torso", [(0, v(4, 5, 0)), (0.25, v(3, 0, 1.5)), (0.5, v(4, -5, 0)), (0.75, v(3, 0, -1.5)), (1.0, v(4, 5, 0))])
    walk.rot("ArmR", cycle(t, [-34, -24, -14, -24, -34], lambda x: v(x, 0, 8)))
    walk.rot("ArmL", cycle(t, [-14, -24, -34, -24, -14], lambda x: v(x, 0, -8)))
    walk.rot("LegR", cycle(t, [22, 3, -22, -3, 22], lambda x: v(x)))
    walk.rot("LegL", cycle(t, [-22, -3, 22, 3, -22], lambda x: v(x)))
    cast = Clip("throw", 0.65, "once", 3)
    # Draws the right hand back past the shoulder as the left reaches out to aim, then thrusts the right
    # palm forward at the release (0.38 s), the body leaning into it, and settles.
    cast.rot("Torso", [(0, v()), (0.2, v(-8, 22, 0)), (0.32, v(-6, 20, 0)), (0.38, v(12, -14, 0)), (0.5, v(8, -8, 0)), (0.65, v())])
    cast.rot("Head", [(0, v()), (0.2, v(-2, -18, 0)), (0.38, v(4, 12, 0)), (0.65, v())])
    cast.rot("ArmR", [(0, v(-30, 0, 6)), (0.2, v(-60, 0, 40)), (0.32, v(-70, 0, 44)), (0.38, v(-95, 0, 0)), (0.5, v(-80, 0, 0)), (0.65, v(-30, 0, 6))])
    cast.rot("ArmL", [(0, v(-24, 0, -6)), (0.2, v(-85, 0, -10)), (0.38, v(-60, 0, -14)), (0.65, v(-24, 0, -6))])
    cast.rot("LegR", [(0, v()), (0.2, v(8)), (0.38, v(-10)), (0.65, v())])
    cast.rot("LegL", [(0, v()), (0.2, v(-8)), (0.38, v(12)), (0.65, v())])
    cast.event(0.38, "release")
    return [idle, walk, cast] + common_clips(heavy=False)


# ---- outputs -------------------------------------------------------------------------------------

def project(rig, clips):
    places = pack(rig)
    return {
        "meta": {"format_version": "4.0", "model_format": "free", "box_uv": False},
        "name": rig["name"],
        "resolution": {"width": rig["skin"], "height": rig["skin"]},
        "textures": [{
            "id": "0",
            "name": rig["name"] + ".png",
            "source": rig["name"] + ".png",
            "width": rig["skin"],
            "height": rig["skin"],
            "uv_width": rig["skin"],
            "uv_height": rig["skin"],
            "particle": False,
            "use_as_default": False,
            "render_mode": "default",
        }],
        "elements": [element(rig, i, c, places) for i, c in enumerate(rig["cubes"])],
        "outliner": outliner(rig),
        "animations": [c.build(rig) for c in clips],
    }


def png_bytes(size, texel):
    """Minimal RGBA8 PNG: IHDR, one IDAT (filter 0 on every row, zlib level 9), IEND."""

    def chunk(tag, data):
        body = tag + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    rows = []
    for y in range(size):
        row = bytearray()
        for x in range(size):
            row += bytes(texel(x, y))
        rows.append(b"\x00" + bytes(row))
    png = b"\x89PNG\r\n\x1a\n"
    png += chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(b"".join(rows), 9))
    png += chunk(b"IEND", b"")
    return png


def close_eyes(rig, model, **eyes):
    """Lids for a mob that sleeps (eyelids.close); skin() paints them afterwards."""
    rig["lids"] = eyelids.close(model, density=rig.get("texels_per_unit", 1), **eyes)
    return model


def skin(rig):
    places = pack(rig)
    owner = {}
    for (i, face), (u, v, w, h) in places.items():
        for y in range(v, v + h):
            for x in range(u, u + w):
                owner[(x, y)] = (i, face, x - u, y - v, w, h)

    lids = rig.get("lids", {})

    def texel(x, y):
        if (x, y) in lids:
            return lids[x, y] + (255,)
        if (x, y) not in owner:
            return (0, 0, 0, 0)
        i, face, fx, fy, w, h = owner[(x, y)]
        color = rig["cubes"][i][4](face, fx, fy, w, h, x, y)
        # A material may answer RGBA for a cutout texel (a wing's open cells); plain RGB is opaque.
        return clamp(color[:3]) + (color[3] if len(color) > 3 else 255,)
    return png_bytes(rig["skin"], texel)


SHARD_SIZE = 32
SHARD_OUTLINE = (58, 18, 10)
SHARD_DARK, SHARD_MID, SHARD_LIGHT, SHARD_CORE = (176, 52, 18), (232, 108, 30), (255, 172, 64), (255, 236, 160)
# The shard's silhouette at half resolution, one string per row ('#' outline, '.' body, '+' bright facet,
# '*' core); each character covers 2x2 texels of the 32x32 sprite, like the hand-made item sprites.
SHARD = [
    "                ",
    "          ##    ",
    "         #+.#   ",
    "        #++..#  ",
    "       #+*+..#  ",
    "      #+**+..#  ",
    "     #++*+...#  ",
    "    #++*+...#   ",
    "   #.+*+...#    ",
    "   #.++...#     ",
    "  #..+...#      ",
    "  #.....#       ",
    "  #....#        ",
    "   #..#         ",
    "    ##          ",
    "                ",
]


def shard_texel(x, y):
    c = SHARD[y // 2][x // 2]
    if c == " ":
        return (0, 0, 0, 0)
    if c == "#":
        return SHARD_OUTLINE + (255,)
    if c == "*":
        return SHARD_CORE + (255,)
    if c == "+":
        return SHARD_LIGHT + (255,)
    return (SHARD_MID if hash2(x, y, 41) % 3 else SHARD_DARK) + (255,)


def inline_number_arrays(text):
    """Folds every array of plain numbers onto one line, the way Blockbench writes them."""
    return re.sub(r"\[\s*(-?[\d.]+(?:,\s*-?[\d.]+)*)\s*\]",
                  lambda m: "[" + ", ".join(p.strip() for p in m.group(1).split(",")) + "]", text)


def outputs():
    files = []
    for rig, clips in ((BRUTE, brute_clips()), (WITCH, witch_clips())):
        text = inline_number_arrays(json.dumps(project(rig, clips), indent=4)) + "\n"
        files.append((os.path.join(ENTITY_DIR, rig["name"] + ".bbmodel"), text.encode("utf-8"), True))
        files.append((os.path.join(ENTITY_DIR, rig["name"] + ".png"), skin(rig), False))
    files.append((os.path.join(ITEM_DIR, "ember_shard.png"), png_bytes(SHARD_SIZE, shard_texel), False))
    return files


def main(make=outputs):
    """Writes (or with --check compares) every file make() returns; the sky mobs' generator hands its
    own outputs to this same routine."""
    check = "--check" in sys.argv
    stale = []
    for path, data, is_text in make():
        old = None
        if os.path.exists(path):
            with open(path, "rb") as f:
                old = f.read()
        # A text file may come back from git with CRLF line endings; compare it by content.
        same = old is not None and (old.replace(b"\r\n", b"\n") == data if is_text else old == data)
        if check:
            if not same:
                stale.append(os.path.relpath(path, ROOT))
            continue
        if not same:
            with open(path, "wb") as f:
                f.write(data)
        print("wrote" if not same else "unchanged", os.path.relpath(path, ROOT))
    if check:
        for path in stale:
            print("differs:", path)
        sys.exit(1 if stale else 0)


if __name__ == "__main__":
    main()
