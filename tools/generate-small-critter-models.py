"""Deterministic generator of the small critters' models, skins and the firefly's glow mask (placeholder art).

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

Every model is authored four times too large (16 px = 1 block, feet on y = 0, facing -Z, no rest rotation) and
drawn at its entity file's "scale", so a critter's few cubes still get a texel or two per face. Each keeps the six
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

Clip, v, hash2 = hell.Clip, hell.v, hell.hash2
mottle, over, cut, pair, sides, both_parents = (critters.mottle, critters.over, critters.cut, critters.pair,
                                                 critters.sides, critters.both_parents)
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

FIRE_SHELL = [(46, 38, 34), (34, 28, 26), (62, 50, 42)]
FIRE_PRONOTUM = [(206, 92, 52), (176, 72, 42), (226, 118, 70)]
FIRE_SPOT = (36, 28, 26)
FIRE_LANTERN = [(232, 255, 128), (206, 246, 96), (250, 255, 178)]
FIRE_WING = (214, 226, 220)
FIRE_LEG = [(30, 24, 22), (52, 42, 36)]


def pronotum_rule(face, x, y, w, h):
    return FIRE_SPOT if face == "up" and x in (w // 2 - 1, w // 2) and 1 <= y <= h - 2 else None


def fire_wing(right):
    """A glassy hind wing: veined at its root and leading edge, open cells toward the tip."""
    def paint(face, x, y, w, h, ax, ay):
        out = out_dist(face, x, w, right)
        chord = front_dist(face, x, y, w, h)
        if face not in ("up", "down") or chord == 0 or out == 0:
            return FIRE_SHELL[1]
        return cut(FIRE_WING) if hash2(out, chord, 41) % 3 else FIRE_WING
    return paint


FIREFLY = {
    "name": "firefly",
    "uuid": 0xA0,
    "skin": 64,
    "bones": ("Torso", "Head", "ArmR", "ArmL", "LegR", "LegL", "Lantern"),
    "parents": {"Head": "Torso", "Lantern": "Torso", **both_parents("Arm", "Torso"), **both_parents("Leg", "Torso")},
    "origins": {"Torso": (0, 4, 0), "Head": (0, 5, -3), "Lantern": (0, 5, 2),
                **sides({"Arm": (1, 7, -2), "Leg": (1.5, 3, 0)})},
    "cubes": [
        ("thorax", "Torso", (-2, 3, -3), (2, 7, 2), mottle(FIRE_SHELL, 40)),
        ("head", "Head", (-1.5, 3.5, -6), (1.5, 6.5, -3), over(mottle(FIRE_PRONOTUM, 42), pronotum_rule)),
        *pair("antenna", "Head", (0.5, 6, -9), (1.5, 7, -6), mottle(FIRE_LEG, 43), shared=True),
        *pair("elytron", "Arm", (0, 7, -3), (2, 8, 6), mottle(FIRE_SHELL, 44)),
        *pair("wing", "Arm", (1, 7, -1), (7, 8, 5), fire_wing(True), fire_wing(False)),
        *pair("leg_front", "Leg", (1, 0, -2), (2, 3, -1), mottle(FIRE_LEG, 45)),
        *pair("leg_back", "Leg", (1, 0, 1), (2, 3, 2), mottle(FIRE_LEG, 46)),
        ("lantern", "Lantern", (-2, 2.5, 2), (2, 6.5, 8), mottle(FIRE_LANTERN, 47)),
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

BUTTER_BODY = [(40, 32, 28), (28, 22, 20), (58, 46, 38)]
BUTTER_ORANGE = [(238, 132, 36), (226, 110, 26), (246, 156, 58)]
BUTTER_BLACK = (26, 20, 18)
BUTTER_WHITE = (246, 240, 226)


def butter_wing(right, seed):
    """An orange wing with black veins and a black border dotted white along its outer edge."""
    orange = mottle(BUTTER_ORANGE, seed)

    def paint(face, x, y, w, h, ax, ay):
        if face not in ("up", "down"):
            return BUTTER_BLACK
        out = out_dist(face, x, w, right)
        chord = front_dist(face, x, y, w, h)
        edge = out >= w - 2 or chord == 0 or chord >= h - 2
        if edge:
            return BUTTER_WHITE if (out + chord) % 3 == 0 and out >= w - 2 else BUTTER_BLACK
        if out % 3 == 2 or chord == h // 2:
            return BUTTER_BLACK
        return orange(face, x, y, w, h, ax, ay)
    return paint


BUTTERFLY = {
    "name": "butterfly",
    "uuid": 0xA4,
    "skin": 64,
    "bones": ("Torso", "Head", "ArmR", "ArmL", "WingBackR", "WingBackL", "LegR", "LegL"),
    "parents": {"Head": "Torso", **both_parents("Arm", "Torso"), **both_parents("WingBack", "Torso"),
                **both_parents("Leg", "Torso")},
    "origins": {"Torso": (0, 4, 0), "Head": (0, 4, -4),
                **sides({"Arm": (1, 4.5, -1), "WingBack": (1, 4.5, 1), "Leg": (0.5, 3, -1)})},
    "cubes": [
        ("body", "Torso", (-1, 3, -4), (1, 5, 6), mottle(BUTTER_BODY, 50)),
        ("head", "Head", (-1, 3, -6), (1, 5, -4), mottle(BUTTER_BODY, 51)),
        *pair("antenna", "Head", (0.5, 5, -10), (1.5, 6, -5), mottle([BUTTER_BLACK], 52), shared=True),
        *pair("fore_wing", "Arm", (1, 4, -7), (13, 5, 1), butter_wing(True, 53), butter_wing(False, 53)),
        *pair("hind_wing", "WingBack", (1, 4, 0), (10, 5, 8), butter_wing(True, 54), butter_wing(False, 54)),
        *pair("leg", "Leg", (0, 0, -2), (1, 3, 1), mottle([BUTTER_BLACK, BUTTER_BODY[0]], 55)),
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

BEETLE_SHELL = [(46, 112, 84), (34, 86, 70), (72, 140, 96)]
BEETLE_SHEEN = (150, 120, 52)
BEETLE_DARK = [(30, 34, 30), (44, 46, 40)]
BEETLE_LEG = [(28, 26, 24), (46, 40, 34)]


def shell_rule(face, x, y, w, h):
    if face == "up" and x == w // 2:
        return BEETLE_DARK[0]
    return BEETLE_SHEEN if face == "up" and hash2(x, y, 60) % 7 == 0 else None


BEETLE = {
    "name": "beetle",
    "uuid": 0xA8,
    "skin": 64,
    "bones": ("Torso", "Head", "ArmR", "ArmL", "LegMidR", "LegMidL", "LegR", "LegL"),
    "parents": {"Head": "Torso", **both_parents("Arm", "Torso"), **both_parents("LegMid", "Torso"),
                **both_parents("Leg", "Torso")},
    "origins": {"Torso": (0, 2, 0), "Head": (0, 3, -4),
                **sides({"Arm": (3, 3, -3), "LegMid": (3, 3, 0), "Leg": (3, 3, 3)})},
    "cubes": [
        ("shell", "Torso", (-3, 2, -3), (3, 7, 6), over(mottle(BEETLE_SHELL, 61), shell_rule)),
        ("belly", "Torso", (-2, 1, -3), (2, 2, 5), mottle(BEETLE_DARK, 62)),
        ("head", "Head", (-2, 2, -6), (2, 5, -3), mottle(BEETLE_DARK, 63)),
        ("horn", "Head", (-0.5, 4, -8), (0.5, 6, -6), mottle(BEETLE_DARK, 64)),
        *pair("leg_front", "Arm", (3, 0, -4), (5, 3, -3), mottle(BEETLE_LEG, 65)),
        *pair("leg_mid", "LegMid", (3, 0, -0.5), (5, 3, 0.5), mottle(BEETLE_LEG, 66)),
        *pair("leg_back", "Leg", (3, 0, 3), (5, 3, 4), mottle(BEETLE_LEG, 67)),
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

FROG_GREEN = [(84, 150, 62), (66, 126, 52), (110, 170, 74)]
FROG_SPOT = (48, 92, 40)
FROG_BELLY = (218, 214, 150)
FROG_EYE = (226, 190, 60)
FROG_PUPIL = (20, 20, 18)


def frog_body_rule(face, x, y, w, h):
    if face == "down":
        return FROG_BELLY
    return FROG_SPOT if face in ("up", "east", "west") and hash2(x, y, 70) % 6 == 0 else None


def frog_eye_rule(face, x, y, w, h):
    if face == "north" and y >= 1:
        return FROG_PUPIL if x in (w // 2 - 1, w // 2) else FROG_EYE
    return FROG_EYE if face in ("east", "west", "up") else None


FROG = {
    "name": "frog",
    "uuid": 0xAC,
    "skin": 64,
    "bones": ("Torso", "Head", "ArmR", "ArmL", "LegR", "LegL"),
    "parents": {"Head": "Torso", **both_parents("Arm", "Torso"), **both_parents("Leg", "Torso")},
    "origins": {"Torso": (0, 2, 0), "Head": (0, 3, -3), **sides({"Arm": (2.5, 2, -3), "Leg": (3, 2, 2)})},
    "cubes": [
        ("body", "Torso", (-3, 1, -3), (3, 5, 4), over(mottle(FROG_GREEN, 71), frog_body_rule)),
        ("head", "Head", (-3, 2, -7), (3, 5, -3), over(mottle(FROG_GREEN, 72), frog_body_rule)),
        *pair("eye", "Head", (1, 5, -6), (3, 7, -4), over(mottle([FROG_EYE], 73), frog_eye_rule), shared=True),
        *pair("arm", "Arm", (2, 0, -4), (3, 2, -2), mottle(FROG_GREEN, 74)),
        *pair("thigh", "Leg", (2, 0, 1), (5, 3, 5), over(mottle(FROG_GREEN, 75), frog_body_rule)),
        *pair("foot", "Leg", (3, 0, -1), (6, 0.5, 2), mottle(FROG_GREEN, 76)),
    ],
}


def frog_clips():
    idle = Clip("idle", 2.4, "loop", 1)
    # Sitting: the throat pumps and now and then the head turns.
    idle.pos("Head", [(0, v()), (0.3, v(0, -0.3)), (0.6, v()), (0.9, v(0, -0.3)), (1.2, v()), (2.4, v())])
    idle.rot("Head", [(0, v()), (1.4, v()), (1.6, v(0, 14, 0)), (2.1, v(0, 14, 0)), (2.4, v())])
    walk = Clip("walk", 0.5, "loop", 2)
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
