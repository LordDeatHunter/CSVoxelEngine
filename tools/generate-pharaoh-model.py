"""Deterministic generator of the pharaoh, the pyramid's undead miniboss. Writes:

    OpenGLTest/assets/models/entity/pharaoh.bbmodel             the model with its embedded skin and clips
    OpenGLTest/assets/textures/entities_emissive/pharaoh.png    the mask of its glowing eyes

Rig: the humanoid contract (Torso > Head, ArmL, ArmR, and the top-level LegL, LegR) with a joint more in each limb
(ArmR > ForearmR, LegR > ShinR and their left twins), the regalia as groups of their own in the fists (ForearmR >
Khopesh, ForearmL > Crook), the cloth that sways (Torso > Apron, Cloak) and Head > MaskShard, the quarter of the gold
mask that breaks off in the second phase. It floats: the toes hang 2 px over y = 0, the cobra's hood tops out at
39.55 px (about 2.5 blocks), and it faces -Z. Locators: cast at the crook's hook (Crook), blade_tip (Khopesh), hand_r and
hand_l in the fists.
Clips: idle, walk (a glide), throne_idle (seated, the regalia crossed on the chest), stand (rise as it leaves the
seat), combo (three khopesh cuts: impact each), summon (the crook raised: summon), curse (the crook thrust out:
release), stagger, phase (the mask cracks: crack as the shard leaves, burst as it screams), hurt and death (drawn up
rigid, then collapse as it drops out of the air and settle); and the moves of his fight: combo_spin (two cuts and a turn
right round), sand_step (dissolve, form, impact), pull (the crook cast: impact), throw (the khopesh let go: release, and
taken back: catch), obelisks, scarabs, storm and judgment (impact each) and ward (raise).
Groups of their own at the origin, posed by the game (pharaoh_props.py): Obelisk_n, Signs<row>_n, Scarab_n,
Sun_1, Hook_1. Run from the repo root: python -I tools/generate-pharaoh-model.py
"""
import importlib.util
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
ramp, hash2, grid = mob.ramp, mob.hash2, mob.grid
Clip, swing, quad, frame = mob.Clip, mob.swing, mob.quad, mob.frame

art = mob.load("desert_undead_art")
props = mob.load("pharaoh_props")
LINEN, HUSK, GOLD, TURQUOISE, EYE = art.LINEN, art.HUSK, art.GOLD, art.TURQUOISE, art.EYE
GLOW = art.GLOW + props.GLOW + [art.IVORY]
wraps, husk, gold = art.wraps, art.husk, art.gold

LAPIS = art.LAPIS
CRIMSON = ramp("441724 7d2430 ad3831 e7653e")

CLOTH = ("Apron", "Cloak")

# The most the fight shows at once (PharaohProps.RequiredParts)
OBELISKS, SCARABS = 4, 18


# ---- painters -------------------------------------------------------------------------------------

def striped(seed=0, wide=3):
    """Pleated lapis with narrow gold ribs and a shadow at the turned edge."""
    def paint(t):
        a, b = grid(t)
        across = abs(t.px) if abs(t.nz) > 0.5 else t.pz
        row = (a if abs(t.ny) > 0.7 else b) % (wide + 2)
        if t.ny < -0.7:
            return LAPIS[0]
        lit = (math.floor(across * 2) + seed) % 9 in (0, 1)
        if row < 2:
            return GOLD[(3 if row == 0 else 1) + int(lit)]
        if row == 2:
            return LAPIS[0]
        return LAPIS[3 if lit else 1 if row == wide + 1 else 2]
    return paint


def collar(t):
    """Gold-edged lapis scales and turquoise inlay."""
    a, b = grid(t)
    if t.ny < -0.7:
        return GOLD[0]
    if t.ny > 0.7:
        return GOLD[4 if abs(a) % 7 < 2 else 3]
    row = math.floor((t.high - t.py) * 2)
    if row == 0 or t.py < t.low + 0.65:
        return GOLD[4 if row == 0 else 2]
    if row == 1 or abs(a) % 5 == 0:
        return GOLD[1]
    if row == 2:
        return TURQUOISE[3 if abs(a) % 5 == 1 else 2]
    return LAPIS[2 if b % 3 else 1]


MASK_EYE = ("222222", "33bbb3", "3b333b", "3kkkkk", "3wiiww", "33bbb2", "344332")
MASK_INK = {"2": GOLD[2], "3": GOLD[3], "4": GOLD[4], "b": LAPIS[1],
            "k": LAPIS[0], "w": art.IVORY, "i": art.KOHL}


def mask(t):
    """Each side uses its own half of the kohl pattern so the left eye can come away."""
    if t.nz > -0.5:
        return GOLD[1 if t.ny < 0.5 else 3]
    x, y = abs(t.px), t.py
    if y >= 32.5:
        # Six texels from the nose to the temple. Only the ivory catches the wake-up light.
        return MASK_INK[MASK_EYE[t.y][math.floor(x * 2)]]
    if 31.35 <= y < 31.95 and x < 1.15:
        return GOLD[0]
    if y < 31.35:
        return GOLD[2 if x < 1.2 else 1]
    if x > 2.25:
        return GOLD[1]
    return GOLD[4 if x < 0.5 or 32 < y < 32.5 else 3]


def skull(t):
    """What the mask hides: dried skin drawn tight, a lit pit of an eye, bared teeth."""
    if t.nz < -0.5:
        x, y = abs(t.px), t.py
        if 32.75 <= y < 34.25 and 0.75 <= x < 2.25:
            return EYE[2 if 33.25 <= y < 33.75 and 1.25 <= x < 1.75 else 1] if 33.0 <= y < 34.0 and 1.0 <= x < 2.0 \
                else HUSK[0]
        if 30.0 <= y < 30.75 and x < 2.0:
            return LINEN[4 if math.floor(t.px * 2) % 2 else 0]
        if 31.5 <= y < 32.5 and x < 0.5:
            return HUSK[0]
    return husk(31)(t)


def pleats(seed=0):
    """The linen kilt: pleats down it, a gold hem."""
    def paint(t):
        a, b = grid(t)
        if t.ny > 0.7:
            return LINEN[4]
        if t.ny < -0.7:
            return LINEN[1]
        if t.y >= t.h - 2 and t.h > 4:
            return GOLD[2 if t.y == t.h - 1 else 3]
        return LINEN[2 if a % 3 == 0 else 5 if a % 3 == 1 and hash2(a, b // 4, seed) % 3 == 0 else 4]
    return paint


def panel(swatches, trim=GOLD, seed=0):
    """Hanging cloth: a trimmed edge down each side, a weave of short dashes, the end frayed dark."""
    def paint(t):
        if t.ny > 0.7:
            return swatches[3]
        if abs(t.nz) < 0.5:
            return swatches[1]
        if t.y >= t.h - 1 - hash2(t.x, seed, 2) % 2:
            return swatches[0]
        if t.x in (0, t.w - 1) and t.w > 4:
            return trim[3 if t.y % 4 else 1]
        tone = 2 if t.nz < 0 else 1
        return swatches[tone + 1 if hash2(t.x // 2, t.y // 3, seed) % 5 == 0 else tone]
    return paint


def apron(t):
    """The front panel: gold with a chevron of lapis and a crimson bar down it."""
    if abs(t.nz) < 0.5 or t.ny > 0.7:
        return GOLD[1]
    if t.nz > 0:
        return GOLD[1 if t.y % 3 else 0]
    if t.y >= t.h - 1 - (t.x % 2):
        return GOLD[0]
    middle = abs(t.x - (t.w - 1) / 2)
    row = (t.y + int(middle)) % 6
    if middle < 1:
        return CRIMSON[2 if t.y % 2 else 3]
    if row == 0:
        return LAPIS[2]
    if row == 1:
        return LAPIS[1]
    return GOLD[3 if row == 2 else 2]


def bronze(t):
    """The khopesh: a lit cutting edge along the outside of the curve, a dark fuller behind it."""
    if t.face in ("side1", "side3", "east", "west"):
        edge = t.y if t.face.startswith("side") else t.x
        span = t.h if t.face.startswith("side") else t.w
        if edge == 0:
            return GOLD[4]
        if edge >= span - 1:
            return GOLD[1]
        return GOLD[3 if edge < span / 2 else 2]
    return GOLD[4 if t.ny < -0.3 else 1]


def rod(t):
    """The crook's shaft: rings of lapis and gold along it."""
    along = math.floor((t.pz if abs(t.nz) < 0.7 else t.py) * 2)
    band = (along + 400) // 3
    swatches, base = (GOLD, 2) if band % 2 else (LAPIS, 1)
    return swatches[base + 1 if t.ny > 0.5 or t.nx > 0.5 else base]


def cobra(t):
    if t.nz < -0.5 and t.y in (1, 2) and t.x in (0, t.w - 1):
        return CRIMSON[3]
    return GOLD[4 if t.ny > 0.5 or t.y == 0 else 2 if t.nz < 0.5 else 1]


# ---- the rig --------------------------------------------------------------------------------------

def build():
    rig = mob.load("garden_boss_kit").Rig("pharaoh", 288)
    rig.bone("Torso", (0, 16.5, 0))
    rig.bone("Head", (0, 29.4, 0), "Torso")
    rig.bone("MaskShard", (-1.6, 34.2, -3.4), "Head")
    rig.bone("Apron", (0, 18.6, -2.6), "Torso")
    rig.bone("Cloak", (0, 28.2, 3.0), "Torso")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Arm" + side, (6.2 * s, 27.6, 0), "Torso")
        rig.bone("Forearm" + side, (6.4 * s, 21, 0), "Arm" + side)
        rig.bone("Leg" + side, (2.0 * s, 16.5, 0))
        rig.bone("Shin" + side, (2.0 * s, 9.5, 0), "Leg" + side)
    rig.bone("Khopesh", (6.45, 14.3, -0.4), "ForearmR")
    rig.bone("Crook", (-6.45, 14.3, -0.4), "ForearmL")

    # A wound, wasted body under the regalia
    rig.box("hips", "Torso", (-3.5, 15.4, -2.0), (3.5, 18.8, 2.1), wraps(1, 1), bottom=0.9)
    rig.loft("waist", "Torso", [quad((0, 18.5, 0), 2.7, 1.7), quad((0, 22.6, 0), 3.2, 1.9)], wraps(2, -1, rot=1))
    rig.loft("chest", "Torso", [quad((0, 22.3, 0), 3.7, 2.2), quad((0, 28.3, 0.2), 4.9, 2.5)], wraps(3, 1, rot=1))
    rig.loft("collar", "Torso", [quad((0, 25.4, -0.1), 5.4, 3.1), quad((0, 28.4, 0), 6.7, 3.4),
                                quad((0, 29.6, 0.1), 2.6, 2.3)], collar)
    mob.box_pair(rig, "pauldron", "Arm*", (4.55, 25.55, -2.1), (8.7, 28.25, 2.1), collar)
    rig.box("pectoral", "Torso", (-1.8, 23.4, -3.28), (1.8, 26.3, -2.05), gold(5), bottom=0.72)
    rig.box("sunstone", "Torso", (-1, 23.85, -3.6), (1, 25.9, -3.25), art.turquoise)
    rig.box("belt", "Torso", (-3.8, 18.3, -2.4), (3.8, 19.8, 2.5), gold(1))
    rig.box("buckle", "Torso", (-1.55, 17.9, -3.15), (1.55, 20.25, -2.35), gold(4, gem=True))
    rig.loft("kilt", "Torso", [quad((0, 12.6, 0.2), 4.8, 3.1), quad((0, 18.9, 0), 3.7, 2.3)], pleats(2))
    rig.box("apron", "Apron", (-1.8, 8.6, -3.8), (1.8, 18.8, -2.8), apron, bottom=0.62)
    # The torn robe: a band across the shoulders and four tatters of different lengths hanging from it
    rig.box("cloak_band", "Cloak", (-5.7, 26.2, 2.6), (5.7, 28.7, 3.8), panel(CRIMSON, seed=3))
    for n, (x, end) in enumerate(((-5.7, 9.5), (-2.85, 5.2), (0, 7.8), (2.85, 12))):
        rig.box("cloak_tatter%d" % n, "Cloak", (x, end, 2.7), (x + 2.85, 26.4, 3.7), panel(CRIMSON, seed=4 + n),
                bottom=0.5)

    # The three-piece mask covers the skull, with the left brow attached only to MaskShard.
    rig.box("skull", "Head", (-3.1, 29.8, -2.9), (3.1, 36.2, 3.0), skull, bottom=0.92)
    rig.box("mask_lower", "Head", (-3, 30.45, -3.9), (3, 32.5, -2.8), mask, bottom=0.9)
    rig.box("mask_right", "Head", (0, 32.5, -3.9), (3, 35.8, -2.8), mask)
    rig.box("mask_shard", "MaskShard", (-3, 32.5, -3.9), (0, 35.8, -2.8), mask)
    rig.box("nose", "Head", (-0.5, 31.95, -4.5), (0.5, 33.8, -3.8), gold(6), top=0.8)
    rig.box("chin", "Head", (-1.9, 29.8, -3.7), (1.9, 30.6, -2.5), gold(7))
    rig.box("beard", "Head", (-0.94, 26.2, -4.1), (0.94, 30.2, -3.0), striped(7, wide=2), bottom=0.78,
            turn=(22.5, 0, 0), about=(0, 29.9, -3.6))

    # A stepped nemes. The broad pleats lap over the two gold-capped tabs on the chest.
    rig.box("nemes_top", "Head", (-4.4, 35.65, -3.65), (4.4, 38.4, 3.9), striped(8))
    rig.box("nemes_back", "Head", (-3.75, 29.6, 2.85), (3.75, 36.4, 4.2), striped(9))
    rig.box("nemes_queue", "Head", (-1.2, 25.2, 3.0), (1.2, 30.0, 4.3), striped(10, wide=2), bottom=0.75)
    mob.box_pair(rig, "nemes_fold", "Head", (3.02, 29.6, -3.5), (5.25, 37.85, 3.75), striped(11))
    mob.box_pair(rig, "nemes_wing", "Head", (5.1, 29.7, -2.9), (6.65, 35.95, 3.2), striped(11))
    mob.box_pair(rig, "nemes_flare", "Head", (6.5, 29.85, -2.35), (7.75, 33.4, 2.85), striped(11))
    mob.box_pair(rig, "lappet", "Head", (2.6, 24.15, -3.85), (4.95, 30.25, -2.55), striped(12))
    mob.box_pair(rig, "lappet_gold", "Head", (2.52, 23.6, -3.95), (5.03, 24.8, -2.5), gold(11))
    rig.box("brow_band", "Head", (-5.35, 35.45, -4.05), (5.35, 36.65, 3.8), gold(13))
    rig.box("cobra", "Head", (-0.8, 35.6, -4.8), (0.8, 38.3, -3.85), gold(8, gem=True))
    rig.box("cobra_hood", "Head", (-1.45, 37.35, -5.1), (1.45, 39.55, -4.1), cobra, top=0.75)
    rig.box("cobra_snout", "Head", (-0.65, 37.6, -5.65), (0.65, 38.6, -5), gold(8))

    # Thin wound arms with gold at the shoulder and the wrist
    mob.loft_pair(rig, "upper_arm", "Arm*", [quad((6.4, 20.8, 0), 1.3, 1.3), quad((6.2, 27.9, 0), 1.6, 1.6)],
                  wraps(14, -1))
    mob.box_pair(rig, "armband", "Arm*", (4.5, 23.6, -1.8), (8.0, 25.0, 1.8), gold(15, gem=True))
    mob.loft_pair(rig, "forearm", "Forearm*", [quad((6.5, 15.2, 0), 1.15, 1.15), quad((6.4, 21.2, 0), 1.4, 1.4)],
                  wraps(16, 1, rot=1))
    mob.box_pair(rig, "bracer", "Forearm*", (5.0, 15.6, -1.5), (7.9, 17.6, 1.5), gold(17))
    mob.box_pair(rig, "fist", "Forearm*", (5.3, 13.0, -1.6), (7.6, 15.5, 0.9), wraps(18, 1, rot=3))

    # The khopesh, forward from the right fist: grip, guard, a straight run and the sickle that curves down from it
    rig.box("khopesh_grip", "Khopesh", (5.95, 13.7, -3.0), (6.95, 14.9, 1.5), husk(19))
    rig.box("khopesh_pommel", "Khopesh", (5.75, 13.4, 1.5), (7.15, 15.2, 2.4), gold(20), top=0.8)
    rig.box("khopesh_guard", "Khopesh", (5.65, 13.1, -3.7), (7.25, 15.5, -3.0), gold(21, gem=True))
    path = [((6.45, 14.3, -3.7), (0, 0, -1), 0.8), ((6.45, 14.3, -8.4), (0, -0.2, -1), 0.9),
            ((6.45, 12.9, -12.0), (0, -0.6, -0.8), 1.25), ((6.45, 9.9, -14.6), (0, -1, -0.45), 1.15),
            ((6.45, 5.6, -15.6), (0, -1, -0.1), 0.0)]
    rig.loft("khopesh_blade", "Khopesh", [frame(c, along, (1, 0, 0), 0.32 if width else 0.0, width)
                                          for c, along, width in path], bronze, caps=(False, False))

    # The crook, forward from the left fist, its head hooking down and back
    path = [((-6.45, 14.3, 2.6), (0, 0, -1)), ((-6.45, 14.3, -10.0), (0, 0, -1)), ((-6.45, 13.5, -12.4), (0, -0.7, -0.7)),
            ((-6.45, 11.4, -13.3), (0, -1, 0)), ((-6.45, 9.5, -12.4), (0, -0.7, 0.7)), ((-6.45, 9.0, -10.6), (0, 0, 1))]
    rig.loft("crook_rod", "Crook", [frame(c, along, (1, 0, 0), 0.55, 0.55) for c, along in path], rod)
    rig.box("crook_cap", "Crook", (-7.15, 13.6, 2.4), (-5.75, 15.0, 3.4), gold(22))

    mob.loft_pair(rig, "thigh", "Leg*", [quad((2, 9.3, 0), 1.3, 1.3), quad((2, 16.7, 0), 1.7, 1.7)], wraps(23, 1))
    mob.loft_pair(rig, "shin", "Shin*", [quad((2, 3.5, 0.2), 1.1, 1.2), quad((2, 9.7, 0), 1.3, 1.3)], wraps(24, -1, rot=1))
    mob.box_pair(rig, "anklet", "Shin*", (0.6, 4.2, -1.5), (3.4, 5.4, 1.7), gold(25))
    mob.box_pair(rig, "foot", "Shin*", (1.0, 2.0, -2.7), (3.0, 3.6, 1.3), wraps(26, 1), turn=(-22.5, 0, 0), top=0.85)

    mob.box_pair(rig, "greave", "Shin*", (0.45, 6.9, -1.45), (3.55, 8.7, 1.55), striped(6))
    mob.box_pair(rig, "sole", "Shin*", (0.74, 1.65, -2.95), (3.26, 2.35, 1.45), gold(4),
                 turn=(-22.5, 0, 0), about=(2, 2.8, -0.7))

    props.add(rig, OBELISKS, SCARABS)

    rig.locator("cast", "Crook", (-6.45, 10.4, -12.4))
    rig.locator("blade_tip", "Khopesh", (6.45, 5.6, -15.6))
    rig.locator("hand_r", "ForearmR", (6.45, 14.3, -0.4))
    rig.locator("hand_l", "ForearmL", (-6.45, 14.3, -0.4))
    return rig


# ---- clips ----------------------------------------------------------------------------------------

# The stance: hanging in the air, the khopesh held up and forward, the crook upright, the feet trailing
REST = {"Torso": (-2, 0, 0), "ArmR": (30, 0, 8), "ForearmR": (58, 0, 0), "ArmL": (22, 0, -8), "ForearmL": (72, 0, 0),
        "LegR": (8, 0, 0), "ShinR": (-16, 0, 0), "LegL": (-2, 0, 0), "ShinL": (-10, 0, 0)}
BODY = ("Torso", "Head", "ArmR", "ForearmR", "ArmL", "ForearmL", "LegR", "ShinR", "LegL", "ShinL", "Khopesh", "Crook",
        "Apron", "Cloak")
ROOTS = ("Torso", "LegR", "LegL")


def rest(bone):
    return REST.get(bone, (0, 0, 0))


def stand(clip, bones=BODY, start=True):
    for bone in bones:
        if start:
            clip.rot(bone, (0, *rest(bone)))
        clip.rot(bone, (clip.length, *rest(bone)))


def lift(clip, *frames):
    """Moves the whole body, which hangs in the air: (time, up, back)."""
    for name in ROOTS:
        clip.pos(name, *[(time, 0, up, back) for time, up, back in frames])


def billow(clip, frames):
    """The cloak and the apron thrown back and forth: (time, cloak, apron)."""
    clip.rot("Cloak", *[(time, cloak, 0, 0) for time, cloak, _ in frames])
    clip.rot("Apron", *[(time, flap, 0, 0) for time, _, flap in frames])


SEAT = (-4.5, 2.0)


def seated(clip, time):
    """The throne pose at a time: thighs level, shins hanging, the regalia crossed on the chest."""
    lift(clip, (time, *SEAT))
    clip.rot("Torso", (time, 3, 0, 0))
    clip.rot("Head", (time, 4, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        clip.rot("Arm" + side, (time, 8, 58 * s, 0))
        clip.rot("Forearm" + side, (time, 126, 0, 0))
        clip.rot("Leg" + side, (time, 88, 0, 0))
        clip.rot("Shin" + side, (time, -86, 0, 0))
    clip.rot("Khopesh", (time, 0, 0, 0))
    clip.rot("Crook", (time, 0, 0, 0))
    clip.rot("Apron", (time, 84, 0, 0))
    clip.rot("Cloak", (time, 0, 0, 0))


def clips():
    out = {}

    idle = out["idle"] = Clip(4.0, loop=True)
    lift(idle, (0, 0, 0), (1.0, 0.9, 0), (2.0, 0, 0), (3.0, -0.9, 0), (4.0, 0, 0))
    idle.rot("Torso", (0, -2, 0, 0), (1.0, -1, 3, 1), (2.0, -3, 0, 0), (3.0, -1, -3, -1), (4.0, -2, 0, 0))
    idle.rot("Head", (0, 0, 0, 0), (1.3, -2, 10, 0), (2.0, 2, 0, 0), (3.1, -2, -10, 0), (4.0, 0, 0, 0))
    idle.rot("ArmR", (0, 30, 0, 8), (2.0, 34, 0, 10), (4.0, 30, 0, 8))
    idle.rot("ForearmR", (0, 58, 0, 0), (2.2, 64, 0, 0), (4.0, 58, 0, 0))
    idle.rot("ArmL", (0, 22, 0, -8), (2.0, 26, 0, -10), (4.0, 22, 0, -8))
    idle.rot("ForearmL", (0, 72, 0, 0), (1.8, 76, 0, 0), (4.0, 72, 0, 0))
    idle.rot("LegR", (0, 8, 0, 0), (1.4, 12, 0, 0), (3.4, 5, 0, 0), (4.0, 8, 0, 0))
    idle.rot("ShinR", (0, -16, 0, 0), (1.6, -22, 0, 0), (3.6, -12, 0, 0), (4.0, -16, 0, 0))
    idle.rot("LegL", (0, -2, 0, 0), (1.9, 3, 0, 0), (3.2, -5, 0, 0), (4.0, -2, 0, 0))
    idle.rot("ShinL", (0, -10, 0, 0), (2.1, -6, 0, 0), (3.4, -15, 0, 0), (4.0, -10, 0, 0))
    idle.rot("Khopesh", (0, 0, 0, 0), (4.0, 0, 0, 0))
    idle.rot("Crook", (0, 0, 0, 0), (4.0, 0, 0, 0))
    idle.rot("Cloak", (0, -3, 0, 0), (1.2, -8, 0, 2), (2.4, -2, 0, 0), (3.3, -7, 0, -2), (4.0, -3, 0, 0))
    idle.rot("Apron", (0, 0, 0, 0), (1.5, 5, 0, 0), (2.8, -2, 0, 0), (4.0, 0, 0, 0))

    # The glide: leaning into it, the feet and the robe trailing
    walk = out["walk"] = Clip(1.6, loop=True)
    lift(walk, (0, 0.3, 0), (0.4, 0.8, 0), (0.8, 0.3, 0), (1.2, -0.3, 0), (1.6, 0.3, 0))
    walk.rot("Torso", (0, -10, 0, 0), (0.4, -9, 2, 1), (0.8, -11, 0, 0), (1.2, -9, -2, -1), (1.6, -10, 0, 0))
    walk.rot("Head", (0, 8, 0, 0), (0.8, 6, 0, 0), (1.6, 8, 0, 0))
    walk.rot("ArmR", (0, 36, 0, 8), (0.8, 40, 0, 10), (1.6, 36, 0, 8))
    walk.rot("ForearmR", (0, 62, 0, 0), (0.9, 56, 0, 0), (1.6, 62, 0, 0))
    walk.rot("ArmL", (0, 30, 0, -8), (0.8, 26, 0, -8), (1.6, 30, 0, -8))
    walk.rot("ForearmL", (0, 76, 0, 0), (0.7, 82, 0, 0), (1.6, 76, 0, 0))
    walk.rot("LegR", *swing(1.6, [-10, -16, -22, -14], lambda v: (v, 0, 0)))
    walk.rot("ShinR", *swing(1.6, [-22, -30, -24, -18], lambda v: (v, 0, 0)))
    walk.rot("LegL", *swing(1.6, [-24, -16, -8, -18], lambda v: (v, 0, 0)))
    walk.rot("ShinL", *swing(1.6, [-20, -16, -26, -32], lambda v: (v, 0, 0)))
    walk.rot("Cloak", *swing(1.6, [(-26, 0, 2), (-34, 0, 0), (-28, 0, -2), (-36, 0, 0)], lambda v: v))
    walk.rot("Apron", *swing(1.6, [-6, -10, -5, -9], lambda v: (v, 0, 0)))
    walk.rot("Khopesh", (0, 0, 0, 0), (1.6, 0, 0, 0))
    walk.rot("Crook", (0, 0, 0, 0), (1.6, 0, 0, 0))

    # On the throne: dead still but for a slow heave of the chest and the head
    throne = out["throne_idle"] = Clip(4.0, loop=True)
    seated(throne, 0)
    seated(throne, 4.0)
    throne.rot("Torso", (2.0, 5, 0, 0))
    throne.rot("Head", (1.2, 2, 5, 0), (2.8, 5, -5, 0))
    for side in "RL":
        throne.rot("Forearm" + side, (2.0, 123, 0, 0))

    # Standing: the arms uncross, it rises off the seat and hangs in the air before it
    up = out["stand"] = Clip(1.8)
    seated(up, 0)
    seated(up, 0.25)
    stand(up, start=False)
    lift(up, (0.6, SEAT[0] + 0.4, SEAT[1]), (1.2, 1.6, 0.6), (1.5, -0.4, 0), (1.8, 0, 0))
    up.rot("Torso", (0.6, -14, 0, 0), (1.2, 4, 0, 0))
    up.rot("Head", (0.6, 14, 0, 0), (1.2, -6, 0, 0))
    up.rot("ArmR", (0.6, 20, 20, 30), (1.2, 16, 0, 40))
    up.rot("ArmL", (0.6, 20, -20, -30), (1.2, 12, 0, -40))
    up.rot("ForearmR", (0.6, 90, 0, 0), (1.2, 50, 0, 0))
    up.rot("ForearmL", (0.6, 90, 0, 0), (1.2, 60, 0, 0))
    for side in "RL":
        up.rot("Leg" + side, (0.6, 84, 0, 0), (1.2, 14, 0, 0))
        up.rot("Shin" + side, (0.6, -80, 0, 0), (1.2, -30, 0, 0))
    up.rot("Apron", (0.6, 80, 0, 0), (1.2, 16, 0, 0), (1.5, -6, 0, 0))
    up.rot("Cloak", (0.6, 0, 0, 0), (1.2, 14, 0, 0), (1.5, -10, 0, 0))
    up.event(0.6, "rise", hard=False)

    # Three cuts: down across from the right shoulder, back across level, then both hands' worth from overhead
    combo = out["combo"] = Clip(2.15)
    stand(combo)
    lift(combo, (0, 0, 0), (0.3, 0.6, 0.6), (0.42, -0.4, -1.2), (0.78, 0, -1.2), (0.9, -0.2, -2.0), (1.36, 2.2, -1.0),
         (1.55, -1.6, -4.2), (1.75, -1.4, -4.0), (2.15, 0, 0))
    combo.rot("Torso", (0.3, 4, -36, 0), (0.42, -14, 32, 0), (0.56, -12, 36, 0), (0.78, -8, 44, 0), (0.9, -8, -42, 0),
              (1.04, -6, -46, 0), (1.36, 14, -6, 0), (1.55, -38, 0, 0), (1.75, -34, 0, 0))
    combo.rot("Head", (0.3, 0, 26, 0), (0.42, 10, -22, 0), (0.78, 6, -30, 0), (0.9, 6, 30, 0), (1.36, -8, 4, 0),
              (1.55, 30, 0, 0), (1.75, 26, 0, 0))
    combo.rot("ArmR", (0.3, 152, 0, 40), (0.42, 44, 0, -28), (0.56, 40, 0, -32), (0.78, 74, 0, -54), (0.9, 76, 0, 62),
              (1.04, 70, 0, 68), (1.36, 176, 0, 4), (1.55, 50, 0, -4), (1.75, 46, 0, -4))
    combo.rot("ForearmR", (0.3, 44, 0, 0), (0.42, 8, 0, 0), (0.78, 30, 0, 0), (0.9, 4, 0, 0), (1.36, 56, 0, 0),
              (1.55, 2, 0, 0), (1.75, 6, 0, 0))
    combo.rot("Khopesh", (0.3, 0, 0, 0), (0.42, -50, 0, 0), (0.78, -30, 0, 0), (0.9, -70, 0, 0), (1.36, 0, 0, 0),
              (1.55, -60, 0, 0), (1.75, -56, 0, 0))
    combo.rot("ArmL", (0.3, 6, 0, -34), (0.42, -10, 0, -30), (0.9, 0, 0, -44), (1.36, 30, 0, -50), (1.55, -24, 0, -30),
              (1.75, -20, 0, -30))
    combo.rot("ForearmL", (0.3, 60, 0, 0), (0.9, 50, 0, 0), (1.55, 40, 0, 0))
    billow(combo, [(0.3, 10, 6), (0.42, -34, -10), (0.78, -8, 4), (0.9, -30, -8), (1.36, 16, 10), (1.55, -44, -14),
                   (1.75, -20, 0)])
    combo.rot("LegR", (0.42, 20, 0, 0), (0.9, -4, 0, 0), (1.36, 0, 0, 0), (1.55, 34, 0, 0))
    combo.rot("ShinR", (0.42, -30, 0, 0), (0.9, -20, 0, 0), (1.55, -40, 0, 0))
    combo.rot("LegL", (0.42, -16, 0, 0), (0.9, 10, 0, 0), (1.55, -30, 0, 0))
    combo.rot("ShinL", (0.42, -24, 0, 0), (0.9, -30, 0, 0), (1.55, -10, 0, 0))
    combo.event(0.42, "impact")
    combo.event(0.9, "impact")
    combo.event(1.55, "impact")

    # The summons: the crook lifted high as the body rises, a shaking hold, then driven higher still as they come
    summon = out["summon"] = Clip(1.9)
    stand(summon)
    lift(summon, (0, 0, 0), (0.5, 1.6, 0.4), (0.96, 2.2, 0.4), (1.04, 3.4, 0), (1.4, 3.0, 0), (1.9, 0, 0))
    summon.rot("Torso", (0.5, 8, 0, 0), (0.66, 9, 0, 2), (0.82, 8, 0, -2), (0.96, 10, 0, 0), (1.04, 14, 0, 0),
               (1.4, 12, 0, 0))
    summon.rot("Head", (0.5, -16, 0, 0), (0.96, -20, 0, 0), (1.04, -30, 0, 0), (1.4, -26, 0, 0))
    summon.rot("ArmL", (0.5, 150, 0, -12), (0.66, 153, 0, -14), (0.82, 149, 0, -11), (0.96, 154, 0, -14),
               (1.04, 178, 0, -8), (1.4, 174, 0, -8))
    summon.rot("ForearmL", (0.5, 30, 0, 0), (0.96, 34, 0, 0), (1.04, 4, 0, 0), (1.4, 8, 0, 0))
    summon.rot("Crook", (0.5, -100, 0, 0), (0.96, -104, 0, 0), (1.04, -90, 0, 0), (1.4, -90, 0, 0))
    summon.rot("ArmR", (0.5, 10, 0, 30), (0.96, 6, 0, 36), (1.04, -20, 0, 62), (1.4, -16, 0, 58))
    summon.rot("ForearmR", (0.5, 40, 0, 0), (1.04, 14, 0, 0), (1.4, 18, 0, 0))
    billow(summon, [(0.5, 10, 6), (0.96, 14, 8), (1.04, -30, -16), (1.4, -12, -4)])
    summon.event(1.04, "summon")

    # The curse: the crook drawn in to the chest, then stabbed out at the victim
    curse = out["curse"] = Clip(1.4)
    stand(curse)
    lift(curse, (0, 0, 0), (0.42, 0.6, 1.4), (0.7, 0.8, 1.6), (0.8, -0.2, -1.6), (1.02, 0, -1.4), (1.4, 0, 0))
    curse.rot("Torso", (0.42, 6, 30, 0), (0.56, 7, 32, 1), (0.7, 6, 30, -1), (0.8, -16, -22, 0), (1.02, -14, -20, 0))
    curse.rot("Head", (0.42, -4, -24, 0), (0.7, -4, -26, 0), (0.8, 12, 18, 0), (1.02, 10, 16, 0))
    curse.rot("ArmL", (0.42, 10, -50, 0), (0.7, 10, -54, 0), (0.8, 84, 0, -4), (1.02, 80, 0, -4))
    curse.rot("ForearmL", (0.42, 118, 0, 0), (0.7, 122, 0, 0), (0.8, 4, 0, 0), (1.02, 10, 0, 0))
    curse.rot("Crook", (0.42, 0, 0, 0), (0.7, 0, 0, 0), (0.8, -84, 0, 0), (1.02, -84, 0, 0))
    curse.rot("ArmR", (0.42, 0, 0, 26), (0.8, -30, 0, 34), (1.02, -26, 0, 32))
    billow(curse, [(0.42, 8, 4), (0.8, -32, -12), (1.02, -14, -2)])
    curse.event(0.8, "release")

    # Staggered: knocked back with the arms flung wide, sagging, then gathering itself
    stagger = out["stagger"] = Clip(1.1)
    stand(stagger)
    lift(stagger, (0, 0, 0), (0.14, 0.6, 2.4), (0.45, -2.6, 3.0), (0.75, -2.0, 2.4), (1.1, 0, 0))
    stagger.rot("Torso", (0.14, 24, 8, 4), (0.45, -22, -6, -4), (0.75, -18, -4, -2))
    stagger.rot("Head", (0.14, -30, -10, 0), (0.45, 26, 8, 6), (0.75, 20, 4, 4))
    stagger.rot("ArmR", (0.14, -20, 0, 70), (0.45, 20, 0, 24), (0.75, 24, 0, 16))
    stagger.rot("ArmL", (0.14, -20, 0, -74), (0.45, 16, 0, -22), (0.75, 20, 0, -14))
    stagger.rot("ForearmR", (0.14, 20, 0, 0), (0.45, 30, 0, 0))
    stagger.rot("ForearmL", (0.14, 24, 0, 0), (0.45, 36, 0, 0))
    for side, forward in (("R", 1), ("L", -1)):
        stagger.rot("Leg" + side, (0.14, 30 + 10 * forward, 0, 0), (0.45, -16, 0, 0))
        stagger.rot("Shin" + side, (0.14, -10, 0, 0), (0.45, -40, 0, 0))
    billow(stagger, [(0.14, 40, 30), (0.45, -24, -8), (0.75, -6, 2)])

    # The second phase: doubled over and shaking, the mask splits and a quarter of it falls away, then the scream
    phase = out["phase"] = Clip(2.5)
    stand(phase)
    lift(phase, (0, 0, 0), (0.5, -2.2, 0.8), (0.9, -2.6, 0.8), (1.5, 2.8, 0), (2.0, 2.4, 0), (2.5, 0, 0))
    phase.rot("Torso", (0.5, -30, 0, 0), (0.6, -31, 4, 0), (0.7, -30, -4, 0), (0.8, -32, 4, 0), (0.9, -30, 0, 0),
              (1.5, 16, 0, 0), (1.66, 17, 3, 0), (1.82, 16, -3, 0), (2.0, 14, 0, 0))
    phase.rot("Head", (0.5, 24, 0, 0), (0.6, 22, -8, 0), (0.7, 24, 8, 0), (0.8, 22, -8, 0), (0.9, 26, 14, 0),
              (1.5, -34, 0, 0), (1.66, -32, 6, 0), (1.82, -34, -6, 0), (2.0, -28, 0, 0))
    phase.rot("ArmR", (0.5, 60, 30, 0), (0.9, 64, 34, 0), (1.5, -30, 0, 66), (2.0, -26, 0, 60))
    phase.rot("ArmL", (0.5, 60, -30, 0), (0.9, 64, -34, 0), (1.5, -30, 0, -66), (2.0, -26, 0, -60))
    phase.rot("ForearmR", (0.5, 110, 0, 0), (0.9, 114, 0, 0), (1.5, 24, 0, 0), (2.0, 28, 0, 0))
    phase.rot("ForearmL", (0.5, 110, 0, 0), (0.9, 114, 0, 0), (1.5, 24, 0, 0), (2.0, 28, 0, 0))
    for side in "RL":
        phase.rot("Leg" + side, (0.5, 40, 0, 0), (0.9, 44, 0, 0), (1.5, -14, 0, 0), (2.0, -10, 0, 0))
        phase.rot("Shin" + side, (0.5, -70, 0, 0), (0.9, -74, 0, 0), (1.5, -8, 0, 0), (2.0, -12, 0, 0))
    billow(phase, [(0.5, 14, 30), (0.9, 16, 34), (1.5, -40, -20), (1.75, -30, -10), (2.0, -36, -16)])
    phase.pos("MaskShard", (0, 0, 0, 0), (0.9, 0, 0, 0), (1.05, -1.5, 0.5, -3), (1.3, -3, -9, -6), (1.5, -4, -20, -7),
              (2.5, -4, -20, -7))
    phase.rot("MaskShard", (0, 0, 0, 0), (0.9, 0, 0, 0), (1.05, 30, -20, 20), (1.3, 150, -60, 80), (1.5, 260, -90, 120),
              (2.5, 260, -90, 120))
    phase.scale("MaskShard", (0, 1, 1, 1), (1.3, 1, 1, 1), (1.5, 0.01, 0.01, 0.01), (2.5, 0.01, 0.01, 0.01))
    phase.event(0.9, "crack", hard=False)
    phase.event(1.5, "burst")

    hurt = out["hurt"] = Clip(0.36)
    stand(hurt, ("Torso", "Head", "ArmR", "ArmL", "Cloak", "Apron"))
    hurt.rot("Torso", (0.08, 8, 8, 3), (0.2, 2, 4, 0))
    hurt.rot("Head", (0.08, -14, -12, 0), (0.2, -4, -4, 0))
    hurt.rot("ArmR", (0.08, 20, 0, 24), (0.2, 28, 0, 12))
    hurt.rot("ArmL", (0.08, 12, 0, -24), (0.2, 20, 0, -12))
    billow(hurt, [(0.08, 20, 14), (0.22, -8, -2)])

    # Death: drawn up rigid, the regalia fall from the hands, then the body drops out of the air and folds up
    death = out["death"] = Clip(2.4)
    lift(death, (0, 0, 0), (0.6, 3.2, 0), (1.2, 3.6, 0), (1.6, -8.4, -1), (1.7, -7.8, -1), (2.4, -8.6, -1))
    death.rot("Torso", (0, *REST["Torso"]), (0.6, 14, 0, 0), (0.8, 15, 3, 0), (1.0, 14, -3, 0), (1.2, 16, 0, 0),
              (1.6, -64, 6, 0), (1.7, -60, 6, 0), (2.4, -70, 6, 0))
    death.scale("Torso", (0, 1, 1, 1), (1.2, 1, 1, 1), (1.6, 0.9, 0.9, 0.9), (2.4, 0.72, 0.72, 0.72))
    death.rot("Head", (0, 0, 0, 0), (0.6, -30, 0, 0), (1.2, -34, 0, 0), (1.6, 40, 20, 10), (2.4, 46, 24, 12))
    death.rot("ArmR", (0, *REST["ArmR"]), (0.6, -10, 0, 50), (1.2, -14, 0, 56), (1.6, 40, 0, 30), (2.4, 50, 0, 34))
    death.rot("ArmL", (0, *REST["ArmL"]), (0.6, -10, 0, -50), (1.2, -14, 0, -56), (1.6, 30, 0, -36), (2.4, 36, 0, -40))
    death.rot("ForearmR", (0, *REST["ForearmR"]), (0.6, 10, 0, 0), (1.6, 30, 0, 0), (2.4, 24, 0, 0))
    death.rot("ForearmL", (0, *REST["ForearmL"]), (0.6, 10, 0, 0), (1.6, 50, 0, 0), (2.4, 56, 0, 0))
    death.rot("Khopesh", (0, 0, 0, 0), (1.2, 20, 0, 0), (1.6, -50, 0, 30), (2.4, -56, 0, 34))
    death.rot("Crook", (0, 0, 0, 0), (1.2, 20, 0, 0), (1.6, -40, 0, -40), (2.4, -46, 0, -44))
    for side, splay in (("R", 1), ("L", -1)):
        death.rot("Leg" + side, (0, *REST["Leg" + side]), (0.6, -6, 0, 0), (1.2, -8, 0, 0), (1.6, 96, 0, 12 * splay),
                  (2.4, 98, 0, 14 * splay))
        death.rot("Shin" + side, (0, *REST["Shin" + side]), (0.6, -4, 0, 0), (1.2, -4, 0, 0), (1.6, -160, 0, 0),
                  (2.4, -166, 0, 0))
    billow(death, [(0, 0, 0), (0.6, 12, 8), (1.2, 16, 10), (1.6, -50, 60), (1.8, -20, 70), (2.4, -8, 76)])
    death.event(1.6, "collapse")
    death.event(2.0, "settle", hard=False)
    fight(out)
    return out


ROOTS_GONE = 0.01


def fall_apart(clip, down, up):
    """The whole body runs down into the sand between two times and stands up out of it between two others."""
    lift(clip, (0, 0, 0), (down[0], 0.8, 0), (down[1], -15.5, 0), (up[0], -15.5, 0), (up[1], 1.6, 0))
    for name in ROOTS:
        clip.scale(name, (0, 1, 1, 1), (down[0], 1, 1, 1), (down[1], 1.25, ROOTS_GONE, 1.25), (up[0], 1.2, ROOTS_GONE, 1.2),
                   (up[1], 1, 1, 1), (clip.length, 1, 1, 1))


def fight(out):
    """The moves of his fight that came after the first six."""
    # Two cuts like the combo's, then low and wound up, and once and a half round with the blade flat out
    spin = out["combo_spin"] = Clip(2.45)
    stand(spin)
    lift(spin, (0, 0, 0), (0.3, 0.6, 0.6), (0.42, -0.4, -1.2), (0.78, 0, -1.2), (0.9, -0.2, -2.0), (1.45, -3.4, 0.4),
         (1.6, -2.6, 0), (1.8, 1.4, -0.6), (2.05, 0.8, 0), (2.45, 0, 0))
    spin.rot("Torso", (0.3, 4, 36, 0), (0.42, -14, -32, 0), (0.56, -12, -36, 0), (0.78, -8, -44, 0), (0.9, -8, 42, 0),
             (1.04, -6, 46, 0), (1.45, -14, -70, 0), (1.55, -14, -74, 0), (1.68, -10, 60, 0), (1.8, -8, 180, 0),
             (1.801, -8, -180, 0), (1.95, -6, -36, 0), (2.05, -5, -6, 0))
    # The turn ends where it began: it is keyed straight, and jumps a whole round in the middle of it
    spin.hard.update((1.55, 1.68, 1.8, 1.801, 1.95, 2.05))
    spin.rot("Head", (0.3, 0, -26, 0), (0.42, 10, 22, 0), (0.78, 6, 30, 0), (0.9, 6, -30, 0), (1.45, 8, 56, 0),
             (1.68, 6, -20, 0), (1.95, 4, 0, 0))
    spin.rot("ArmR", (0.3, 76, 0, 66), (0.42, 74, 0, -40), (0.56, 72, 0, -46), (0.78, 120, 0, -40), (0.9, 40, 0, 44),
             (1.04, 34, 0, 50), (1.45, 60, 0, -36), (1.55, 62, 0, -40), (1.68, 80, 0, 74), (1.8, 84, 0, 88), (1.95, 80, 0, 84))
    spin.rot("ForearmR", (0.3, 30, 0, 0), (0.42, 4, 0, 0), (0.78, 50, 0, 0), (0.9, 8, 0, 0), (1.45, 60, 0, 0), (1.68, 4, 0, 0),
             (1.95, 6, 0, 0))
    spin.rot("Khopesh", (0.3, -40, 0, 0), (0.42, -72, 0, 0), (0.78, 0, 0, 0), (0.9, -50, 0, 0), (1.45, -30, 0, 0),
             (1.68, -84, 0, 0), (1.95, -84, 0, 0))
    spin.rot("ArmL", (0.3, 0, 0, -40), (0.42, 10, 0, -20), (0.9, -10, 0, -30), (1.45, 40, 0, -10), (1.68, 10, 0, -80),
             (1.95, 6, 0, -76))
    spin.rot("ForearmL", (0.3, 60, 0, 0), (0.9, 50, 0, 0), (1.45, 100, 0, 0), (1.68, 20, 0, 0), (1.95, 24, 0, 0))
    billow(spin, [(0.3, 10, 6), (0.42, -34, -10), (0.78, -8, 4), (0.9, -30, -8), (1.45, 12, 14), (1.68, -50, -30),
                  (1.95, -56, -34), (2.2, -24, -8)])
    for side, forward in (("R", 1), ("L", -1)):
        spin.rot("Leg" + side, (0.42, 14 * forward, 0, 0), (0.9, -12 * forward, 0, 0), (1.45, 34, 0, 0), (1.55, 34, 0, 0),
                 (1.68, 20, 60, 10 * forward), (1.8, 10, 180, 20 * forward), (1.801, 10, -180, 20 * forward),
                 (1.95, 8, -36, 18 * forward), (2.05, 8, -6, 10 * forward))
        spin.rot("Shin" + side, (0.42, -26, 0, 0), (0.9, -26, 0, 0), (1.45, -64, 0, 0), (1.8, -20, 0, 0))
    spin.event(0.42, "impact")
    spin.event(0.9, "impact")
    spin.event(1.7, "impact", hard=False)

    # The sand step: arms flung up, he runs down into the floor; out of it again with the blade already high, and down
    step = out["sand_step"] = Clip(2.4)
    stand(step)
    fall_apart(step, (0.3, 0.55), (1.15, 1.42))
    lift(step, (1.55, 2.4, 0), (1.7, -1.8, -2.4), (1.95, -1.6, -2.2), (2.4, 0, 0))
    step.rot("Torso", (0.3, 12, 0, 0), (0.55, 4, 60, 0), (1.15, 10, -60, 0), (1.42, 12, -20, 0), (1.55, 16, -14, 0),
             (1.7, -40, 14, 0), (1.95, -36, 12, 0))
    step.rot("Head", (0.3, -26, 0, 0), (0.55, 0, 0, 0), (1.42, -6, 10, 0), (1.55, -10, 8, 0), (1.7, 28, -8, 0),
             (1.95, 26, -6, 0))
    step.rot("ArmR", (0.3, 120, 0, 60), (0.55, 60, 0, 30), (1.15, 176, 0, 10), (1.55, 178, 0, 8), (1.7, 48, 0, -8),
             (1.95, 44, 0, -8))
    step.rot("ForearmR", (0.3, 20, 0, 0), (1.15, 30, 0, 0), (1.55, 60, 0, 0), (1.7, 2, 0, 0), (1.95, 8, 0, 0))
    step.rot("Khopesh", (0.3, 0, 0, 0), (1.55, 0, 0, 0), (1.7, -60, 0, 0), (1.95, -56, 0, 0))
    step.rot("ArmL", (0.3, 120, 0, -60), (0.55, 60, 0, -30), (1.15, 40, 0, -50), (1.55, 34, 0, -56), (1.7, -24, 0, -34),
             (1.95, -20, 0, -32))
    step.rot("ForearmL", (0.3, 20, 0, 0), (1.55, 50, 0, 0), (1.7, 34, 0, 0))
    billow(step, [(0.3, 30, 20), (0.55, 50, 40), (1.15, 50, 40), (1.42, -30, -20), (1.55, 12, 8), (1.7, -44, -14),
                  (1.95, -18, 0)])
    step.event(0.45, "dissolve", hard=False)
    step.event(1.2, "form", hard=False)
    step.event(1.7, "impact")

    # The cast of the crook: drawn far back over the shoulder, thrown out along the line, and hauled in hand over hand
    pull = out["pull"] = Clip(1.95)
    stand(pull)
    lift(pull, (0, 0, 0), (0.55, 1.0, 1.8), (0.95, 1.4, 2.2), (1.05, -0.8, -2.8), (1.2, -0.6, -2.4), (1.5, 0.2, 2.6),
         (1.95, 0, 0))
    pull.rot("Torso", (0.55, 14, 44, 0), (0.75, 15, 48, 2), (0.95, 14, 50, 0), (1.05, -28, -26, 0), (1.2, -26, -24, 0),
             (1.5, 16, 34, 0))
    pull.rot("Head", (0.55, -8, -38, 0), (0.95, -8, -44, 0), (1.05, 22, 20, 0), (1.2, 20, 18, 0), (1.5, -6, -28, 0))
    pull.rot("ArmL", (0.55, 150, 0, -44), (0.75, 154, 0, -48), (0.95, 156, 0, -46), (1.05, 78, 0, 6), (1.2, 74, 0, 6),
             (1.5, 20, 0, -34))
    pull.rot("ForearmL", (0.55, 60, 0, 0), (0.95, 70, 0, 0), (1.05, 2, 0, 0), (1.2, 4, 0, 0), (1.5, 96, 0, 0))
    pull.rot("Crook", (0.55, 20, 0, 0), (0.95, 26, 0, 0), (1.05, -80, 0, 0), (1.2, -80, 0, 0), (1.5, -40, 0, 0))
    pull.rot("ArmR", (0.55, 40, 0, 36), (0.95, 44, 0, 40), (1.05, -34, 0, 40), (1.5, 50, 0, -10))
    pull.rot("ForearmR", (0.55, 40, 0, 0), (1.05, 30, 0, 0), (1.5, 90, 0, 0))
    billow(pull, [(0.55, 14, 8), (0.95, 18, 10), (1.05, -42, -16), (1.5, 24, 16)])
    pull.rot("LegR", (0.95, -14, 0, 0), (1.05, 30, 0, 0), (1.5, 30, 0, 0))
    pull.rot("LegL", (0.95, 16, 0, 0), (1.05, -26, 0, 0), (1.5, 26, 0, 0))
    pull.event(1.05, "impact")

    # The throw: wound right round, let go flat; empty-handed he waits with the arm held out till it comes back to it
    throw = out["throw"] = Clip(3.0)
    stand(throw)
    lift(throw, (0, 0, 0), (0.45, -0.6, 1.2), (0.65, -0.8, 1.4), (0.75, 0.4, -2.2), (1.0, 0.2, -1.6), (2.3, 0.2, -0.4),
         (2.45, 0.4, 1.6), (3.0, 0, 0))
    throw.rot("Torso", (0.45, 2, -58, 0), (0.65, 2, -66, 0), (0.75, -14, 40, 0), (1.0, -12, 52, 0), (1.4, -6, 6, 0),
              (2.3, -4, -4, 0), (2.45, 10, -40, 0), (2.62, 6, -30, 0))
    throw.rot("Head", (0.45, 0, 48, 0), (0.65, 0, 54, 0), (0.75, 8, -30, 0), (1.4, 2, 0, 0), (2.3, 2, 4, 0), (2.45, -6, 32, 0))
    throw.rot("ArmR", (0.45, 70, 0, 74), (0.65, 68, 0, 82), (0.75, 84, 0, -34), (1.0, 78, 0, -46), (1.4, 84, 0, 14),
              (2.3, 88, 0, 18), (2.45, 74, 0, 66), (2.62, 66, 0, 54))
    throw.rot("ForearmR", (0.45, 50, 0, 0), (0.65, 60, 0, 0), (0.75, 0, 0, 0), (1.4, 12, 0, 0), (2.3, 8, 0, 0), (2.45, 40, 0, 0))
    throw.rot("Khopesh", (0.45, -60, 0, 0), (0.75, -84, 0, 0), (2.45, -70, 0, 0), (2.62, -30, 0, 0))
    throw.scale("Khopesh", (0, 1, 1, 1), (0.75, 1, 1, 1), (0.76, ROOTS_GONE, ROOTS_GONE, ROOTS_GONE),
                (2.44, ROOTS_GONE, ROOTS_GONE, ROOTS_GONE), (2.45, 1, 1, 1), (3.0, 1, 1, 1))
    throw.rot("ArmL", (0.65, 60, 0, -20), (0.75, -20, 0, -50), (1.4, 14, 0, -24), (2.45, 30, 0, -44))
    throw.rot("ForearmL", (0.65, 90, 0, 0), (0.75, 40, 0, 0), (1.4, 80, 0, 0))
    billow(throw, [(0.65, 14, 10), (0.75, -40, -20), (1.4, -6, 0), (2.3, -8, -2), (2.45, 26, 18)])
    throw.event(0.75, "release")
    throw.event(2.45, "catch")

    # The obelisks: both arms haul upward against a great weight, then the crook's foot is driven into the floor
    raised = out["obelisks"] = Clip(1.7)
    stand(raised)
    lift(raised, (0, 0, 0), (0.4, -3.0, 0.4), (0.78, 2.4, 0.4), (0.9, -2.2, -0.6), (1.2, -1.8, -0.4), (1.7, 0, 0))
    raised.rot("Torso", (0.4, -30, 0, 0), (0.6, -4, 0, 3), (0.78, 16, 0, 0), (0.9, -24, 0, 0), (1.2, -20, 0, 0))
    raised.rot("Head", (0.4, 22, 0, 0), (0.78, -26, 0, 0), (0.9, 12, 0, 0), (1.2, 8, 0, 0))
    raised.rot("ArmL", (0.4, 40, 0, -20), (0.78, 170, 0, -20), (0.9, 62, 0, -6), (1.2, 60, 0, -6))
    raised.rot("ForearmL", (0.4, 20, 0, 0), (0.78, 20, 0, 0), (0.9, 30, 0, 0), (1.2, 32, 0, 0))
    raised.rot("Crook", (0.4, -20, 0, 0), (0.78, -10, 0, 0), (0.9, -6, 0, 0), (1.2, -6, 0, 0))
    raised.rot("ArmR", (0.4, 40, 0, 20), (0.78, 150, 0, 40), (0.9, 20, 0, 60), (1.2, 22, 0, 56))
    raised.rot("ForearmR", (0.4, 20, 0, 0), (0.78, 20, 0, 0), (0.9, 30, 0, 0))
    billow(raised, [(0.4, 10, 20), (0.78, -20, -10), (0.9, 30, 20), (1.2, -10, 0)])
    raised.event(0.9, "impact")

    # The scarabs: the crook swept low across the floor from one side to the other, calling them out of the wall
    scarabs = out["scarabs"] = Clip(1.5)
    stand(scarabs)
    lift(scarabs, (0, 0, 0), (0.45, -1.8, 0.6), (0.7, -2.6, -1.4), (0.95, -2.0, -1.0), (1.5, 0, 0))
    scarabs.rot("Torso", (0.45, -16, 52, 0), (0.7, -30, -30, 0), (0.95, -24, -46, 0))
    scarabs.rot("Head", (0.45, 10, -36, 0), (0.7, 20, 20, 0), (0.95, 14, 34, 0))
    scarabs.rot("ArmL", (0.45, 50, 0, -70), (0.7, 56, 0, 6), (0.95, 60, 0, 34))
    scarabs.rot("ForearmL", (0.45, 10, 0, 0), (0.7, 2, 0, 0), (0.95, 10, 0, 0))
    scarabs.rot("Crook", (0.45, -60, 0, 0), (0.7, -40, 0, 0), (0.95, -50, 0, 0))
    scarabs.rot("ArmR", (0.45, 30, 0, 30), (0.7, -30, 0, 50), (0.95, -26, 0, 46))
    billow(scarabs, [(0.45, 10, 10), (0.7, -34, 10), (0.95, -20, 0)])
    scarabs.event(0.7, "impact")

    # The storm: arms spread and head back he hangs high in the wind he called, till it lets go of him
    storm = out["storm"] = Clip(9.8)
    stand(storm)
    waves = [1.6 + n * 0.8 for n in range(10)]
    lift(storm, (0, 0, 0), (0.6, -1.6, 0.4), (1.0, 5.0, 0), *[(t, 5.2 + (0.9 if n % 2 else -0.6), 0) for n, t in enumerate(waves)],
         (9.3, 1.0, 0), (9.8, 0, 0))
    storm.rot("Torso", (0.6, -24, 0, 0), (1.0, 16, 0, 0), *[(t, 14, 7 if n % 2 else -7, 0) for n, t in enumerate(waves)],
              (9.3, -12, 0, 0))
    storm.rot("Head", (0.6, 18, 0, 0), (1.0, -30, 0, 0), *[(t, -26, -8 if n % 2 else 8, 0) for n, t in enumerate(waves)],
              (9.3, 12, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        storm.rot("Arm" + side, (0.6, 50, -20 * s, 10 * s), (1.0, 20, 0, 96 * s),
                  *[(t, 18, 0, (100 if n % 2 else 90) * s) for n, t in enumerate(waves)], (9.3, 20, 0, 30 * s))
        storm.rot("Forearm" + side, (0.6, 90, 0, 0), (1.0, 24, 0, 0), *[(t, 26 + 8 * (n % 2), 0, 0) for n, t in enumerate(waves)],
                  (9.3, 50, 0, 0))
        storm.rot("Leg" + side, (1.0, -10 - 6 * s, 0, 0), (5.0, -14 + 6 * s, 0, 0), (9.3, 4, 0, 0))
        storm.rot("Shin" + side, (1.0, -30, 0, 0), (5.0, -24, 0, 0), (9.3, -20, 0, 0))
    billow(storm, [(0.6, 10, 10), (1.0, -50, -24)] + [(t, -58 if n % 2 else -40, -30 if n % 2 else -14) for n, t in enumerate(waves)]
           + [(9.3, 0, 0)])
    storm.event(1.0, "impact")

    # The judgment: the obelisks called up, then khopesh and crook crossed over the head toward the sun; at each flare
    # they are torn apart, and crossed again for the next (PharaohMovesConfig's leads: 3.3, 5.9, 8.5)
    judge = out["judgment"] = Clip(9.7)
    stand(judge)
    flares = (3.3, 5.9, 8.5)
    lift(judge, (0, 0, 0), (0.4, -3.0, 0.4), (0.78, 2.4, 0.4), (0.9, -2.2, -0.6),
         *[key for t in flares for key in ((t - 1.3, 3.4, 0), (t - 0.12, 4.6, 0), (t, 2.0, 0), (t + 0.4, 2.2, 0))], (9.7, 0, 0))
    judge.rot("Torso", (0.4, -30, 0, 0), (0.78, 16, 0, 0), (0.9, -24, 0, 0),
              *[key for t in flares for key in ((t - 1.3, 10, 0, 0), (t - 0.12, 16, 0, 0), (t, -20, 0, 0), (t + 0.4, -14, 0, 0))])
    judge.rot("Head", (0.4, 22, 0, 0), (0.78, -26, 0, 0), (0.9, 12, 0, 0),
              *[key for t in flares for key in ((t - 1.3, -34, 0, 0), (t - 0.12, -42, 0, 0), (t, 16, 0, 0), (t + 0.4, 10, 0, 0))])
    for side, s in (("R", 1), ("L", -1)):
        judge.rot("Arm" + side, (0.4, 40, 0, 20 * s), (0.78, 160, 0, 30 * s), (0.9, 50, 0, 10 * s),
                  *[key for t in flares for key in ((t - 1.3, 164, 0, -14 * s), (t - 0.12, 172, 0, -20 * s), (t, 40, 0, 84 * s),
                                                    (t + 0.4, 36, 0, 76 * s))])
        judge.rot("Forearm" + side, (0.4, 20, 0, 0), (0.9, 30, 0, 0),
                  *[key for t in flares for key in ((t - 1.3, 30, 0, 0), (t - 0.12, 24, 0, 0), (t, 8, 0, 0), (t + 0.4, 14, 0, 0))])
        judge.rot("Leg" + side, (0.9, 16, 0, 0), (3.2, -8, 0, 0), (8.6, -4, 0, 0))
        judge.rot("Shin" + side, (0.9, -30, 0, 0), (3.2, -14, 0, 0), (8.6, -20, 0, 0))
    billow(judge, [(0.4, 10, 20), (0.9, 26, 16)]
           + [key for t in flares for key in ((t - 1.3, -6, 0), (t - 0.12, 4, 4), (t, -50, -30), (t + 0.4, -30, -12))])
    judge.event(0.9, "impact")

    # The ward: the cloak of sand drawn up round him with a turn of both hands
    ward = out["ward"] = Clip(1.25)
    stand(ward)
    lift(ward, (0, 0, 0), (0.35, -2.0, 0), (0.7, 2.0, 0), (0.9, 1.8, 0), (1.25, 0, 0))
    ward.rot("Torso", (0.35, -22, 30, 0), (0.7, 8, -20, 0), (0.9, 6, -14, 0))
    ward.rot("Head", (0.35, 16, -20, 0), (0.7, -10, 14, 0), (0.9, -8, 10, 0))
    for side, s in (("R", 1), ("L", -1)):
        ward.rot("Arm" + side, (0.35, 24, 0, -6 * s), (0.7, 96, 0, 62 * s), (0.9, 92, 0, 58 * s))
        ward.rot("Forearm" + side, (0.35, 30, 0, 0), (0.7, 62, 0, 0), (0.9, 66, 0, 0))
    billow(ward, [(0.35, 14, 16), (0.7, -44, -24), (0.9, -30, -10)])
    ward.event(0.7, "raise")


if __name__ == "__main__":
    mob.save(build(), clips(), GLOW)
