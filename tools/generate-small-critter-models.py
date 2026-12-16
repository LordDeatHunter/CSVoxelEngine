"""Deterministic generator of the small critters' models, skins and the firefly's glow mask.

Writes, under OpenGLTest/assets:
  models/entity/firefly.bbmodel + firefly.png       a firefly: a small dark beetle with a glowing lantern
  models/entity/butterfly.bbmodel + butterfly.png   a butterfly: orange wings veined and edged black, white spots
  models/entity/beetle.bbmodel + beetle.png         a scarab beetle: a domed green-bronze shell on six legs
  models/entity/frog.bbmodel + frog.png             a frog: a squat green hopper with a pale belly and bulging eyes
  textures/entities_emissive/firefly.png            the firefly's mask: white on its lantern, black elsewhere

The UV, PNG, JSON and clip machinery is the hell mobs' generator's (tools/generate-hell-mob-models.py) and the
painting and rig helpers the critter generator's (tools/generate-critter-models.py), both loaded from those files:
no randomness and no image library, so re-running reproduces every file byte for byte. Run from the repo root:
    python -I tools/generate-small-critter-models.py           (writes the nine files)
    python -I tools/generate-small-critter-models.py --check   (exit 1 if any file differs)

Models face -Z and use the entity file's scale. All four use three texels per model unit. Each keeps the six
groups EntityContract.HumanoidParts asks for (Torso, Head, ArmR/L, LegR/L): on the flyers ArmR/L are the wings, on
the walkers the front legs. Clips: idle, fly (the flyers) or walk (the walkers), hurt, death and spawn.
"""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))


def _load(name, file):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, file))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


hell = _load("hell_mobs", "generate-hell-mob-models.py")
critters = _load("critter_models", "generate-critter-models.py")

Clip, v = hell.Clip, hell.v
cut, pair, sides, both_parents = critters.cut, critters.pair, critters.sides, critters.both_parents
both, hold, front_dist, out_dist = critters.both, critters.hold, critters.front_dist, critters.out_dist

EMISSIVE_DIR = os.path.join(hell.ROOT, "OpenGLTest", "assets", "textures", "entities_emissive")


def common_clips(clip, hurt_bone="Torso", death_roll=170.0):
    """Hurt (a jolt), death (rolls over and sinks) and spawn (a pop up from the ground) for any critter."""
    hurt = Clip("hurt", 0.3, "once", 7)
    hurt.rot(hurt_bone, [(0, v()), (0.06, v(-16, 0, 10)), (0.18, v(4, 0, -4)), (0.3, v())])
    death = Clip("death", 0.6, "once", 8)
    death.rot("Torso", [(0, v()), (0.25, v(0, 0, death_roll * 0.7)), (0.6, v(0, 0, death_roll))])
    death.pos("Torso", [(0, v()), (0.6, v(0, -1.5))])
    spawn = Clip("spawn", 0.35, "once", 9)
    spawn.pos("Torso", [(0, v(0, -2)), (0.2, v(0, 0.8)), (0.35, v())])
    return [hurt, death, spawn]


# ---- the firefly ---------------------------------------------------------------------------------

ORANGE = hell.palette("692036 aa3828 e56c23 fba834 ffe48d")
COAL = critters.COAL
LAMP = hell.surface(hell.palette("5e842e 8ecb41 c6f756 e8ff92 ffffdf"),
                    hell.sides(("112211", "233332", "344443", "233332", "011110")))
EYE = hell.surface(critters.INK, hell.sides(("420", "210", "000")))


FIREFLY = {
    "name": "firefly",
    "uuid": 0xA0,
    "skin": 160, "texels_per_unit": 3,
    "shapes": {"thorax": (.75, 1), "head": (.8, 1), "wing": (1, .99), "elytron": (1, .73),
               "antenna": (1, 1, 0, 22.5), "lantern": (.66, 1)},
    "bones": ("Torso", "Head", "ArmR", "ArmL", "LegR", "LegL", "Lantern"),
    "parents": {"Head": "Torso", "Lantern": "Torso", **both_parents("Arm", "Torso"), **both_parents("Leg", "Torso")},
    "origins": {"Torso": (0, 4, 0), "Head": (0, 5, -3), "Lantern": (0, 5, 2),
                **sides({"Arm": (1, 7, -2), "Leg": (1.5, 3, 0)})},
    "cubes": [
        ("thorax", "Torso", (-2, 3, -3), (2, 7, 2), COAL),
        ("head", "Head", (-1.5, 3.5, -6), (1.5, 6.5, -3), hell.surface(ORANGE)),
        *pair("antenna", "Head", (0.5, 6, -9), (1.5, 7, -6), COAL, shared=True),
        *pair("elytron", "Arm", (0, 7, -3), (2, 8, 6), critters.STRIPE),
        *pair("wing", "Arm", (1, 7, -1), (7, 7.35, 5), critters.glass_wing(True), critters.glass_wing(False)),
        *pair("leg_front", "Leg", (1, 0, -2), (2, 3, -1), COAL),
        *pair("leg_back", "Leg", (1, 0, 1), (2, 3, 2), COAL),
        *pair("eye", "Head", (.7, 4, -6.3), (1.8, 5.8, -5.1), EYE, shared=True),
        ("lantern", "Lantern", (-2, 2.5, 2), (2, 6.5, 8), LAMP),
    ],
}

# The cubes that glow: the firefly's emissive mask is white on these and black elsewhere
FIREFLY_GLOW = ("lantern",)


def firefly_clips():
    idle = Clip("idle", 0.6, "loop", 1)
    # Hovering: the elytra held open, the hind wings a blur, the lantern pulsing in and out a little.
    both(idle, "Arm", [(t * 0.05, v(0, 0, 40 if i % 2 == 0 else 4)) for i, t in enumerate(range(13))])
    idle.pos("Lantern", [(0, v()), (0.3, v(0, -0.4, 0.4)), (0.6, v())])
    fly = Clip("fly", 0.4, "loop", 2)
    both(fly, "Arm", [(t * 0.05, v(0, 0, 50 if i % 2 == 0 else -6)) for i, t in enumerate(range(9))])
    fly.rot("Torso", hold(fly, v(8)))
    both(fly, "Leg", hold(fly, v(40)))
    return [idle, fly] + common_clips(fly)


# ---- the butterfly -------------------------------------------------------------------------------

def butter_wing(right, fore):
    """Monarch cells and paired cream spots on the scalloped outer margin."""
    tile = (
        "       kkkkkkkkkk ",
        "   kkkkkkwwwkkkwkk",
        " kk433332kkk22kkwk",
        "k332kk33333kk22kkk",
        "k22kkk2233333kk1kk",
        "kkk233kk222233kkwk",
        " kkk2233kk2222kkwk",
        "  kk112333kk11kkk ",
        "    kkk11122kkkwk ",
        "       kkkkkkkk   ",
    ) if fore else (
        "kkkkkkkkkkkkkk",
        "k2333k2333kkwk",
        "kk2233k233kkwk",
        " k2k233k22kkk ",
        " k22k233k1kwk ",
        " kk22k122kkk  ",
        "  kwkkkkkwk   ",
        "   kkwkwkk    ",
        "     kkk      ",
    )

    def paint(face, x, y, w, h, ax, ay):
        if face not in ("up", "down"):
            return cut(critters.INK[0])
        row = tile[front_dist(face, x, y, w, h) * len(tile) // h]
        c = row[out_dist(face, x, w, right) * len(row) // w]
        if c == " ":
            return cut(critters.INK[0])
        if c == "w":
            return critters.GLASS[4]
        return critters.INK[0] if c == "k" else ORANGE[int(c)]
    return paint


BUTTERFLY = {
    "name": "butterfly",
    "uuid": 0xA4,
    "skin": 192, "texels_per_unit": 3,
    "shapes": {"fore_wing": (1, .99), "hind_wing": (1, .99), "antenna": (1, 1, 0, 22.5),
               "body": (.65, 1), "head": (.86, 1)},
    "bones": ("Torso", "Head", "ArmR", "ArmL", "WingBackR", "WingBackL", "LegR", "LegL"),
    "parents": {"Head": "Torso", **both_parents("Arm", "Torso"), **both_parents("WingBack", "Torso"),
                **both_parents("Leg", "Torso")},
    "origins": {"Torso": (0, 4, 0), "Head": (0, 4, -4),
                **sides({"Arm": (1, 4.5, -1), "WingBack": (1, 4.5, 1), "Leg": (0.5, 3, -1)})},
    "cubes": [
        ("body", "Torso", (-1, 3, -4), (1, 5, 6), COAL),
        ("head", "Head", (-1, 3, -6), (1, 5, -4), COAL),
        *pair("antenna", "Head", (0.5, 5, -10), (1.5, 6, -5), COAL, shared=True),
        *pair("eye", "Head", (.5, 3.5, -6.4), (1.35, 4.7, -5.3), EYE, shared=True),
        *pair("fore_wing", "Arm", (1, 4, -7), (13, 5, 1), butter_wing(True, True), butter_wing(False, True)),
        *pair("hind_wing", "WingBack", (1, 4, 0), (10, 5, 8), butter_wing(True, False), butter_wing(False, False)),
        *pair("leg", "Leg", (0, 0, -2), (1, 3, 1), COAL),
    ],
}


def butterfly_clips():
    idle = Clip("idle", 1.6, "loop", 1)
    # Resting on the wind: the wings open and close slowly, high over the back.
    both(idle, "Arm", [(0, v(0, 0, 70)), (0.8, v(0, 0, 20)), (1.6, v(0, 0, 70))])
    both(idle, "WingBack", [(0, v(0, 0, 66)), (0.8, v(0, 0, 16)), (1.6, v(0, 0, 66))])
    fly = Clip("fly", 0.3, "loop", 2)
    # Flapping: a full beat from high over the back to below the body, the hind wings just behind.
    both(fly, "Arm", [(0, v(0, 0, 75)), (0.15, v(0, 0, -35)), (0.3, v(0, 0, 75))])
    both(fly, "WingBack", [(0, v(0, 0, 70)), (0.17, v(0, 0, -30)), (0.3, v(0, 0, 70))])
    fly.pos("Torso", [(0, v(0, -0.5)), (0.15, v(0, 0.6)), (0.3, v(0, -0.5))])
    both(fly, "Leg", hold(fly, v(30)))
    return [idle, fly] + common_clips(fly)


# ---- the beetle ----------------------------------------------------------------------------------

ELYTRA = hell.surface(critters.JADE, {"up": (
    "0111001110", "1233113321", "2342112432", "2432112342", "23.2112.32",
    "2..2112..2", "1..2112..1", "12.2112.21", "1221001221", "0110000110",
)})


BEETLE = {
    "name": "beetle",
    "uuid": 0xA8,
    "skin": 160, "texels_per_unit": 3,
    "shapes": {"shell": (1, .72), "horn": (1, .68, 0, -22.5), "head": (.82, 1),
               "leg_front": (.65, 1, 22.5), "leg_mid": (.65, 1, 22.5), "leg_back": (.65, 1, 22.5)},
    "bones": ("Torso", "Head", "ArmR", "ArmL", "LegMidR", "LegMidL", "LegR", "LegL"),
    "parents": {"Head": "Torso", **both_parents("Arm", "Torso"), **both_parents("LegMid", "Torso"),
                **both_parents("Leg", "Torso")},
    "origins": {"Torso": (0, 2, 0), "Head": (0, 3, -4),
                **sides({"Arm": (3, 3, -3), "LegMid": (3, 3, 0), "Leg": (3, 3, 3)})},
    "cubes": [
        ("shell", "Torso", (-3, 2, -3), (3, 7, 6), ELYTRA),
        ("belly", "Torso", (-2, 1, -3), (2, 2, 5), COAL),
        ("head", "Head", (-2, 2, -6), (2, 5, -3), COAL),
        ("horn", "Head", (-.66, 3.6, -7.8), (.66, 7.5, -5.8), COAL),
        ("collar", "Torso", (-3.1, 3, -4), (3.1, 6, -2.9), critters.STRIPE),
        *pair("eye", "Head", (1.2, 3, -6.2), (2.25, 4.3, -5), critters.GLOSS, shared=True),
        *pair("leg_front", "Arm", (2.65, 0, -4), (5, 3, -3), COAL),
        *pair("leg_mid", "LegMid", (2.65, 0, -0.5), (5, 3, 0.5), COAL),
        *pair("leg_back", "Leg", (2.65, 0, 3), (5, 3, 4), COAL),
    ],
}


def beetle_clips():
    idle = Clip("idle", 2.0, "loop", 1)
    idle.rot("Head", [(0, v()), (0.8, v()), (1.0, v(0, 12, 0)), (1.4, v(0, -10, 0)), (1.6, v()), (2.0, v())])
    walk = Clip("walk", 0.4, "loop", 2)
    # A tripod gait: the front and back legs of one side swing with the middle leg of the other.
    a, b = v(0, -22, 0), v(0, 22, 0)
    for bone, phase in (("ArmR", 0), ("LegMidL", 0), ("LegR", 0), ("ArmL", 1), ("LegMidR", 1), ("LegL", 1)):
        first, second = (a, b) if phase == 0 else (b, a)
        walk.rot(bone, [(0, first), (0.2, second), (0.4, first)])
    walk.pos("Torso", [(0, v()), (0.1, v(0, 0.3)), (0.2, v()), (0.3, v(0, 0.3)), (0.4, v())])
    return [idle, walk] + common_clips(walk)


# ---- the frog ------------------------------------------------------------------------------------

REED = hell.palette("173d2e 336037 579137 8abb45 c4df67")
BUTTER = hell.palette("846334 b3944c d9be6b f4df99 fff8c8")
FROG_SKIN = hell.surface(REED)
FROG_EYE = critters.amphibian_eye(REED)
FROG_FACE = hell.surface(REED, {"north": ("333344443333", "322333333223", "23n333333n32",
                                         "344444444443", "100000000001", "bbbbbbbbbbbb")},
                         accents={"n": REED[0], "b": BUTTER[3]})
FROG_TOES = hell.surface(REED, {"up": ("44144144", "33133133", "23322332", "22222222", "12233221"),
                                "north": ("33133133", "22022022")})


def pond_skin(face, x, y, w, h, ax, ay):
    """A pale dorsal line between staggered, dark-edged patches."""
    if face == "down":
        return BUTTER[2]
    if face == "up" and abs(2 * x + 1 - w) <= 2:
        return REED[4]
    if face in ("east", "west", "up"):
        u = x if face == "up" else front_dist(face, x, y, w, h)
        dx, dy = (u + 4 * (y // 7)) % 9, y % 7
        if 2 <= dx <= 6 and 1 <= dy <= 4 and abs(dx - 4) + abs(dy - 2.5) < 3:
            return REED[1 if dy < 4 else 3]
    return FROG_SKIN(face, x, y, w, h, ax, ay)


FROG = {
    "name": "frog",
    "uuid": 0xAC,
    "skin": 128, "texels_per_unit": 3,
    "bones": ("Torso", "Head", "ArmR", "ArmL", "LegR", "LegL"),
    "parents": {"Head": "Torso", **both_parents("Arm", "Torso"), **both_parents("Leg", "Torso")},
    "origins": {"Torso": (0, 2, 0), "Head": (0, 3, -3), **sides({"Arm": (2.5, 2, -3), "Leg": (3, 2, 2)})},
    "shapes": {
        "body": (.86, 1), "head": (.96, 1), "throat": (.62, 1), "eye": (1, .84),
        "arm": (.72, 1, 22.5, 0, 1), "hand": (1, .74), "thigh": (1, .72), "foot": (1, .77),
    },
    "cubes": [
        ("body", "Torso", (-3.15, 1, -3.5), (3.15, 5.35, 4), pond_skin),
        ("head", "Head", (-3.38, 2.45, -7.1), (3.38, 5.22, -2.42), FROG_FACE),
        ("throat", "Head", (-2.84, 1.04, -6.86), (2.84, 2.95, -2.63), hell.surface(BUTTER)),
        *pair("eye", "Head", (1.05, 4.81, -6.62), (3.31, 7.15, -4.29), FROG_EYE, shared=True),
        *pair("arm", "Arm", (1.96, .4, -4.28), (3.28, 3.25, -2.24), FROG_SKIN),
        *pair("hand", "Arm", (2.51, 0, -5.48), (4.51, .71, -2.92), FROG_TOES),
        *pair("thigh", "Leg", (2, .43, .25), (5.47, 3.92, 5.16), pond_skin),
        *pair("foot", "Leg", (3.04, 0, -1.22), (5.98, .84, 2.92), FROG_TOES),
    ],
}


def frog_clips():
    idle = Clip("idle", 2.4, "loop", 1)
    # Sitting: the throat pumps and now and then the head turns.
    idle.pos("Head", [(0, v()), (0.3, v(0, -0.3)), (0.6, v()), (0.9, v(0, -0.3)), (1.2, v()), (2.4, v())])
    idle.rot("Head", [(0, v()), (1.4, v()), (1.6, v(0, 14, 0)), (2.1, v(0, 14, 0)), (2.4, v())])
    walk = Clip("walk", 0.5, "loop", 2)
    walk.tracks.setdefault("Torso", {})["scale"] = [(0, v(1, 1, 1)), (.12, v(.94, 1.08, 1)), (.34, v(1, 1, 1)),
                                      (.42, v(1.08, .85, 1.05)), (.5, v(1, 1, 1))]
    # A run of hops: the hind legs kick out straight as the body leaps and fold again for the landing.
    walk.pos("Torso", [(0, v()), (0.12, v(0, 3)), (0.25, v(0, 4)), (0.38, v(0, 2)), (0.5, v())])
    walk.rot("Torso", [(0, v()), (0.12, v(-18)), (0.38, v(10)), (0.5, v())])
    both(walk, "Leg", [(0, v()), (0.12, v(-70)), (0.3, v(-30)), (0.45, v()), (0.5, v())])
    both(walk, "Arm", [(0, v()), (0.12, v(30)), (0.38, v(-30)), (0.5, v())])
    return [idle, walk] + common_clips(walk)


# ---- outputs -------------------------------------------------------------------------------------

def glow_mask(rig, glowing):
    """The rig's emissive mask: white on the texels of the named cubes, black elsewhere, at the skin's size."""
    owner = {}
    for (i, face), (u, w0, w, h) in hell.pack(rig).items():
        for y in range(w0, w0 + h):
            for x in range(u, u + w):
                owner[(x, y)] = i

    def texel(x, y):
        i = owner.get((x, y))
        lit = i is not None and rig["cubes"][i][0] in glowing
        return (255, 255, 255, 255) if lit else (0, 0, 0, 255)
    return hell.png_bytes(rig["skin"], texel)


def outputs():
    files = []
    for rig, clips in ((FIREFLY, firefly_clips()), (BUTTERFLY, butterfly_clips()), (BEETLE, beetle_clips()),
                       (FROG, frog_clips())):
        files.append((os.path.join(hell.ENTITY_DIR, rig["name"] + ".bbmodel"),
                      critters.project_text(rig, clips).encode("utf-8"), True))
        files.append((os.path.join(hell.ENTITY_DIR, rig["name"] + ".png"), hell.skin(rig), False))
    files.append((os.path.join(EMISSIVE_DIR, "firefly.png"), glow_mask(FIREFLY, FIREFLY_GLOW), False))
    return files


if __name__ == "__main__":
    hell.main(outputs)
