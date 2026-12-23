"""Deterministic generator of two worn armor sets, ten models under OpenGLTest/assets/models/armor:

    rimesteel_{cap,tunic,pants,boots,gloves}.bbmodel    pale steel with frost-blue veins: keeled, winged, swept back
    centipede_{cap,tunic,pants,boots,gloves}.bbmodel    dark red-brown plates with amber edges: banded lames, fangs

Each holds exactly the groups its slot covers (ArmorLook.PartsOf), pivoted like the player's own parts
(models/player/player.bbmodel), with its skin embedded; every part sits over the body part it is named for
(ArmorModelTests). Two texels to a model unit, as the other worn armor.
Run from the repo root: python -I tools/generate-frost-centipede-armor.py
    --preview also writes models/entity/armor_preview_{rimesteel,centipede}.bbmodel, a plain body wearing the whole
    set, to look at in DevStudio with a temporary entity file. Never commit those.
"""
import importlib.util
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, hash2, grid, pick = mob.kit, mob.ramp, mob.hash2, mob.grid, mob.pick
Clip, quad, frame = mob.Clip, mob.quad, mob.frame

ARMOR_MODELS = mob.ASSETS / "models" / "armor"

# The player's parts: pivot, then the corners of its box (the right side; the left mirrors it)
BODY = {"Head": ((0, 22, 0), (-3.4, 22, -3.4), (3.4, 28.8, 3.4)),
        "Torso": ((0, 12, 0), (-4, 12, -2), (4, 22, 2)),
        "UpperArm*": ((5.6, 21.2, 0), (4, 15.2, -1.6), (7.2, 21.2, 1.6)),
        "Forearm*": ((5.6, 15.2, 0), (4, 9.2, -1.6), (7.2, 15.2, 1.6)),
        "Thigh*": ((1.6, 12, 0), (0, 6, -1.6), (3.2, 12, 1.6)),
        "Shin*": ((1.6, 6, 0), (0, 0, -1.6), (3.2, 6, 1.6))}
SLOTS = {"cap": ("Head",), "tunic": ("Torso", "UpperArm*"), "pants": ("Thigh*",), "boots": ("Shin*",),
         "gloves": ("Forearm*",)}

STEEL = ramp("3d4a5e 5f7088 8598ad a9bccd cddbe6 eef5fa")
VEIN = ramp("1d5f9e 3d9ad6 86d4f5")
PLATE = ramp("2a1014 471a1c 6a2a24 8a3c2c a8553a")
AMBER = ramp("8a4a12 c47a1c eaa83a f7d57a")
HIDE = ramp("1c1214 33201f 4a302a")
FLESH = ramp("8a6a58 a8866e c4a288")


# ---- painters -------------------------------------------------------------------------------------

def steel(seed=0, veins=True):
    """A pale plate: lit along its upper edge, dark along its lower, frost veins branching across it."""
    def paint(t):
        a, b = grid(t)
        if t.ny < -0.7:
            return STEEL[1]
        rise, fall = a + b, a - b
        if veins and rise % 9 == seed % 9 and hash2(rise // 9, fall // 6, seed) % 3:
            return VEIN[1]
        if veins and fall % 13 == seed % 13 and hash2(fall // 13, rise // 4, seed) % 4 == 0:
            return VEIN[2]
        if t.ny > 0.7:
            return STEEL[5 if hash2(a // 2, b // 2, seed) % 4 == 0 else 4]
        if t.y == 0 and t.h > 2:
            return STEEL[5]
        if t.y >= t.h - 1 and t.h > 2:
            return STEEL[1]
        if t.x in (0, t.w - 1) and t.w > 4:
            return STEEL[2]
        return STEEL[4 if hash2(a // 3, b // 2, seed) % 5 == 0 else 3]
    return paint


def mail(seed=0):
    """The dark links worn under the plates."""
    def paint(t):
        a, b = grid(t)
        if abs(t.ny) > 0.7:
            return STEEL[1]
        return STEEL[2 if b % 2 == 0 and (a + b // 2 + seed) % 2 == 0 else 1]
    return paint


def shard(t):
    """An ice blade: a bright core, blue toward the edges."""
    if t.x in (0, t.w - 1) or t.y >= t.h - 1:
        return VEIN[1]
    return STEEL[5] if t.x == 1 and t.w > 3 else VEIN[2]


def chitin(seed=0, lames=0):
    """A red-brown shell plate with an amber lower edge. lames paints that many texel rows per band down the part,
    for a part that is several plates in one."""
    def paint(t):
        a, b = grid(t)
        if t.ny > 0.7:
            return PLATE[3 if hash2(a // 2, b // 3, seed) % 5 == 0 else 2]
        if t.ny < -0.7:
            return AMBER[0]
        rows = lames or t.h
        row = b % lames if lames else t.y
        if row == rows - 1 and rows > 2:
            return AMBER[1 if (a + seed) % 5 else 2]
        if row == 0:
            return PLATE[4 if (a + seed) % 5 < 2 else 3]
        if row == 1 and lames:
            return PLATE[3]
        return PLATE[1 if row >= rows - 3 or hash2(a // 2, b, seed) % 9 == 0 else 2]
    return paint


def leather(seed=0):
    """The dark hide between the plates."""
    def paint(t):
        a, b = grid(t)
        if abs(t.ny) > 0.7:
            return HIDE[1]
        return HIDE[2 if b % 4 == 0 and hash2(a // 2, b, seed) % 3 else 1]
    return paint


def amber(t):
    return AMBER[3 if t.y == 0 and t.x % 2 else 0 if t.y >= t.h - 1 and t.h > 2 else 2 if t.y < t.h / 2 else 1]


def flesh(t):
    return FLESH[2 if t.ny > 0.7 else 0 if t.ny < -0.7 else 1]


# ---- shared shapes ----------------------------------------------------------------------------------

def shell(rig, name, bone, grow, paint, trim=(0, 0)):
    """The body part's own box grown outward, so the part never shows through; trim lowers its top and raises its
    bottom."""
    _, lo, hi = BODY[bone]
    a = (lo[0] - grow, lo[1] + trim[1], lo[2] - grow)
    b = (hi[0] + grow, hi[1] - trim[0], hi[2] + grow)
    if "*" in bone:
        mob.box_pair(rig, name, bone, a, b, paint)
    else:
        rig.box(name, bone, a, b, paint)


def keel(y, half, ridge, back):
    """A ring across the chest with a ridge down its middle."""
    return [[-half, y, back], [-half, y, -2.45], [0, y, ridge], [half, y, -2.45], [half, y, back]]


# ---- rimesteel --------------------------------------------------------------------------------------

def rimesteel_cap(rig):
    rig.loft("crown", "Head", [quad((0, 26.4, 0), 3.85, 3.85), quad((0, 28.9, 0), 3.7, 3.7),
                               quad((0, 30.1, 0.3), 2.3, 2.6)], steel(1))
    rig.box("nape", "Head", (-3.8, 22.6, 3.3), (3.8, 26.6, 3.95), steel(2), bottom=1.06)
    mob.box_pair(rig, "cheek", "Head", (3.3, 22.9, -3.2), (3.95, 26.6, 3.5), steel(3))
    mob.box_pair(rig, "brow", "Head", (0, 26.5, -4.15), (4.0, 27.5, -3.5), steel(4), turn=(0, 0, 22.5),
                 about=(0, 26.6, -3.8))
    rig.box("nasal", "Head", (-0.55, 24.6, -4.2), (0.55, 27.2, -3.6), steel(5, veins=False), bottom=0.5)
    # A fin swept back along the crown and a wing behind each temple
    rig.plate("crest", "Head", [(0, 29.4, -3.4), (0, 32.4, -0.4), (0, 31.2, 3.9), (0, 29.2, 3.9)], 0.55, shard)
    mob.loft_pair(rig, "wing", "Head", [frame((3.9, 27.0, 0.4), (0.3, 0.5, 1), (1, 0, 0), 0.45, 1.5),
                                        frame((4.6, 28.8, 3.0), (0.3, 0.6, 1), (1, 0, 0), 0.4, 1.1),
                                        frame((5.2, 31.0, 5.6), (0.2, 0.7, 1), (1, 0, 0), 0.0, 0.0)],
                  steel(6), caps=(True, False))


def rimesteel_tunic(rig):
    shell(rig, "hauberk", "Torso", 0.28, mail(1))
    # A breastplate keeled down the middle, narrowing to the waist
    rig.loft("breastplate", "Torso", [keel(15.6, 3.1, -3.0, -2.2), keel(21.3, 4.45, -3.7, -2.2)], steel(7))
    rig.box("backplate", "Torso", (-4.1, 15.2, 2.2), (4.1, 21.3, 2.95), steel(8), bottom=0.8)
    rig.box("spine", "Torso", (-0.5, 14.6, 2.6), (0.5, 21.6, 3.3), steel(9, veins=False))
    rig.box("belt", "Torso", (-4.5, 12.8, -2.7), (4.5, 14.3, 2.7), steel(10, veins=False))
    rig.box("buckle", "Torso", (-0.9, 12.6, -3.1), (0.9, 14.5, -2.6), shard, bottom=0.5)
    rig.box("gorget", "Torso", (-3.3, 21.0, -2.7), (3.3, 22.6, 2.7), steel(11), top=0.86)
    rig.box("collar", "Torso", (-3.1, 21.4, 2.1), (3.1, 23.6, 2.9), steel(12), top=0.8)
    shell(rig, "sleeve", "UpperArm*", 0.2, mail(2), trim=(0, 0.1))
    # Pauldrons in two rising lames with an ice shard standing on the upper one
    mob.box_pair(rig, "pauldron", "UpperArm*", (3.6, 19.4, -2.4), (8.3, 21.8, 2.4), steel(13), turn=(0, 0, 22.5),
                 about=(4.2, 20.6, 0))
    mob.box_pair(rig, "pauldron_lame", "UpperArm*", (4.6, 17.4, -2.1), (7.9, 19.6, 2.1), steel(14), bottom=0.85)
    mob.plate_pair(rig, "pauldron_shard", "UpperArm*", [(6.2, 21.8, 0), (8.2, 22.6, 0), (9.6, 25.6, 0)], 0.7, shard,
                   axis=2)


def rimesteel_pants(rig):
    shell(rig, "breeches", "Thigh*", 0.2, mail(3), trim=(0.05, 0.2))
    mob.box_pair(rig, "cuisse", "Thigh*", (0.2, 7.4, -2.25), (3.4, 11.7, -1.6), steel(15), bottom=0.6)
    mob.box_pair(rig, "tasset", "Thigh*", (2.9, 8.0, -2.05), (4.0, 12.0, 2.05), steel(16), bottom=0.5)
    mob.box_pair(rig, "knee", "Thigh*", (0.5, 6.0, -2.5), (3.1, 7.6, -1.5), steel(17, veins=False), top=0.7)
    mob.box_pair(rig, "garter", "Thigh*", (-0.1, 8.4, -1.95), (3.6, 9.3, 1.95), steel(18, veins=False))


def rimesteel_boots(rig):
    shell(rig, "shaft", "Shin*", 0.2, mail(4), trim=(0.05, 0.45))
    mob.box_pair(rig, "sole", "Shin*", (-0.1, -0.05, -3.1), (3.6, 0.55, 2.0), steel(19, veins=False))
    mob.box_pair(rig, "toe", "Shin*", (0.0, 0.5, -3.5), (3.5, 2.1, -0.2), steel(20), top=0.7)
    mob.box_pair(rig, "greave", "Shin*", (0.4, 1.9, -2.3), (3.2, 6.0, -1.6), steel(21), bottom=0.7)
    mob.box_pair(rig, "cuff", "Shin*", (-0.15, 4.6, -2.0), (3.65, 5.6, 2.0), steel(22, veins=False))
    # A wing swept back off each heel
    mob.plate_pair(rig, "heel_wing", "Shin*", [(3.4, 1.4, 0.4), (3.4, 5.0, 0.8), (3.4, 6.4, 3.8), (3.4, 2.6, 2.0)],
                   0.4, shard)


def rimesteel_gloves(rig):
    shell(rig, "gauntlet", "Forearm*", 0.2, mail(5), trim=(0.5, -0.2))
    mob.box_pair(rig, "vambrace", "Forearm*", (3.6, 11.6, -2.0), (7.6, 14.7, 2.0), steel(23), bottom=0.9)
    mob.box_pair(rig, "cuff", "Forearm*", (3.5, 14.0, -2.15), (7.75, 15.2, 2.15), steel(24, veins=False))
    mob.box_pair(rig, "knuckles", "Forearm*", (7.1, 9.3, -1.6), (7.75, 11.1, 1.6), steel(25, veins=False))
    # A blade along the outside of the forearm, rising past the elbow
    mob.plate_pair(rig, "fin", "Forearm*", [(7.4, 11.4, 0), (7.4, 14.6, 0), (9.3, 16.4, 0), (8.3, 12.6, 0)], 0.5,
                   shard, axis=2)


# ---- centipede leather ------------------------------------------------------------------------------

def centipede_cap(rig):
    # Three arched bands front to back, each over the next like a centipede's back
    rig.box("band_back", "Head", (-3.75, 26.0, 0.9), (3.75, 29.5, 3.95), chitin(1), top=0.86)
    rig.box("band_mid", "Head", (-3.9, 26.4, -1.6), (3.9, 30.0, 1.6), chitin(2), top=0.86)
    rig.box("band_front", "Head", (-4.05, 26.3, -4.05), (4.05, 29.5, -1.1), chitin(3), top=0.84)
    mob.box_pair(rig, "cheek_upper", "Head", (3.3, 24.5, -3.1), (4.05, 26.8, 3.4), chitin(4))
    mob.box_pair(rig, "cheek_lower", "Head", (3.3, 22.7, -2.2), (3.9, 25.0, 3.5), chitin(5), bottom=0.8)
    rig.box("nape_upper", "Head", (-3.6, 24.4, 3.3), (3.6, 26.6, 4.05), chitin(6))
    rig.box("nape_lower", "Head", (-3.4, 22.6, 3.3), (3.4, 24.9, 3.9), chitin(7), bottom=0.85)
    # The fangs that hook in under the cheeks, and two antennae laid back from the brow
    mob.loft_pair(rig, "fang", "Head", [frame((3.7, 23.9, -2.4), (-0.1, -0.3, -1), (1, 0, 0), 0.55, 0.7),
                                        frame((3.5, 23.3, -4.3), (-0.6, -0.2, -0.8), (1, 0, 0), 0.45, 0.55),
                                        frame((2.3, 23.0, -5.3), (-1, 0, -0.3), (0, 0, 1), 0.0, 0.0)],
                  amber, caps=(True, False))
    mob.loft_pair(rig, "antenna", "Head", [frame((2.3, 29.2, -3.3), (0.3, 1, 0.5), (1, 0, 0), 0.4, 0.4),
                                           frame((2.9, 30.8, -2.2), (0.3, 0.6, 1), (1, 0, 0), 0.32, 0.32),
                                           frame((3.6, 31.7, 0.2), (0.2, 0.2, 1), (1, 0, 0), 0.0, 0.0)],
                  amber, caps=(True, False))


def centipede_tunic(rig):
    shell(rig, "jerkin", "Torso", 0.25, leather(1))
    # Four lames down the trunk, each flaring over the one below
    for n, (lo, hi, half, deep) in enumerate(((19.3, 21.8, 4.7, 2.95), (17.0, 19.7, 4.55, 2.85),
                                               (14.7, 17.4, 4.42, 2.75), (12.5, 15.1, 4.5, 2.8))):
        rig.box("lame%d" % n, "Torso", (-half, lo, -deep), (half, hi, deep), chitin(8 + n), top=0.93)
    rig.box("collar", "Torso", (-3.2, 21.2, -2.6), (3.2, 22.6, 2.6), chitin(12), top=0.85)
    shell(rig, "sleeve", "UpperArm*", 0.2, leather(2), trim=(0, 0.1))
    # Three shoulder segments stepping down the arm, a leg spine off the top two
    for n, (lo, hi, inner, outer, deep) in enumerate(((19.5, 22.1, 3.6, 8.3, 2.45), (17.7, 19.9, 4.4, 8.0, 2.25),
                                                       (16.1, 18.1, 4.8, 7.75, 2.05))):
        mob.box_pair(rig, "shoulder%d" % n, "UpperArm*", (inner, lo, -deep), (outer, hi, deep), chitin(13 + n), top=0.84)
    mob.plate_pair(rig, "shoulder_spine", "UpperArm*", [(7.9, 21.2, 0), (7.9, 19.9, 0), (9.9, 19.2, 0)], 0.55, amber,
                   axis=2)
    mob.plate_pair(rig, "arm_spine", "UpperArm*", [(7.7, 19.2, 0), (7.7, 18.0, 0), (9.3, 17.2, 0)], 0.5, amber, axis=2)


def centipede_pants(rig):
    shell(rig, "leggings", "Thigh*", 0.2, leather(3), trim=(0.05, 0.2))
    for n, (lo, hi, outer, deep) in enumerate(((9.7, 12.0, 3.95, 2.1), (7.8, 10.1, 3.8, 2.0), (6.0, 8.2, 3.7, 1.95))):
        mob.box_pair(rig, "lame%d" % n, "Thigh*", (-0.12, lo, -deep), (outer, hi, deep), chitin(16 + n), top=0.9)
    mob.plate_pair(rig, "hip_spine", "Thigh*", [(3.7, 11.4, 0), (3.7, 10.2, 0), (5.4, 9.4, 0)], 0.5, amber, axis=2)


def centipede_boots(rig):
    shell(rig, "shaft", "Shin*", 0.2, leather(4), trim=(0.05, 0.45))
    for n, (lo, hi, outer, deep) in enumerate(((4.0, 6.0, 3.8, 2.05), (2.2, 4.4, 3.7, 1.98))):
        mob.box_pair(rig, "lame%d" % n, "Shin*", (-0.12, lo, -deep), (outer, hi, deep), chitin(19 + n), top=0.9)
    mob.box_pair(rig, "sole", "Shin*", (-0.1, -0.05, -3.0), (3.6, 0.55, 2.0), leather(5))
    mob.box_pair(rig, "instep", "Shin*", (0.0, 0.5, -1.9), (3.55, 2.5, 1.95), chitin(21), top=0.9)
    mob.box_pair(rig, "toe", "Shin*", (0.1, 0.5, -3.3), (3.45, 1.9, -1.5), chitin(22), top=0.8)
    mob.plate_pair(rig, "heel_spur", "Shin*", [(1.6, 2.4, 1.9), (1.6, 1.2, 1.9), (1.6, 0.9, 3.7)], 0.5, amber)


def centipede_gloves(rig):
    shell(rig, "glove", "Forearm*", 0.2, leather(6), trim=(0.5, -0.2))
    for n, (lo, hi, grow) in enumerate(((13.2, 15.2, 0.55), (11.6, 13.6, 0.45), (10.2, 12.0, 0.36))):
        mob.box_pair(rig, "lame%d" % n, "Forearm*", (4 - grow, lo, -1.6 - grow), (7.2 + grow, hi, 1.6 + grow),
                     chitin(23 + n), top=0.9)
    # Three claws over the knuckles
    for n, z in enumerate((-1.3, -0.3, 0.7)):
        mob.box_pair(rig, "claw%d" % n, "Forearm*", (7.0, 8.4, z), (7.8, 10.4, z + 0.7), amber, bottom=0.3)


SETS = {"rimesteel": {"cap": rimesteel_cap, "tunic": rimesteel_tunic, "pants": rimesteel_pants,
                      "boots": rimesteel_boots, "gloves": rimesteel_gloves},
        "centipede": {"cap": centipede_cap, "tunic": centipede_tunic, "pants": centipede_pants,
                      "boots": centipede_boots, "gloves": centipede_gloves}}


# ---- output ---------------------------------------------------------------------------------------

def bones(rig, parts, parents=None):
    """The slot's groups at the player's pivots: flat for a worn piece, jointed for the preview body."""
    for part in parts:
        pivot, above = BODY[part][0], (parents or {}).get(part)
        if "*" not in part:
            rig.bone(part, pivot)
            continue
        rig.bone(part.replace("*", "R"), pivot, above and above.replace("*", "R"))
        rig.bone(part.replace("*", "L"), (-pivot[0], pivot[1], pivot[2]), above and above.replace("*", "L"))


def preview(material):
    """A plain body wearing the whole set, with a clip that spreads the limbs to show what they hide."""
    rig = kit.Rig("armor_preview_" + material, 256, mob.DENSITY)
    bones(rig, BODY, {"Forearm*": "UpperArm*", "Shin*": "Thigh*"})
    for part in BODY:
        shell(rig, "body", part, 0, flesh)
    for build in SETS[material].values():
        build(rig)
    spread = Clip(2.0, loop=True)
    for side, s in (("R", 1), ("L", -1)):
        spread.rot("UpperArm" + side, (0, 0, 0, 0), (1.0, 20, 0, 50 * s), (2.0, 0, 0, 0))
        spread.rot("Forearm" + side, (0, 0, 0, 0), (1.0, 50, 0, 0), (2.0, 0, 0, 0))
        spread.rot("Thigh" + side, (0, 0, 0, 0), (1.0, 30 * s, 0, 8 * s), (2.0, 0, 0, 0))
        spread.rot("Shin" + side, (0, 0, 0, 0), (1.0, -30, 0, 0), (2.0, 0, 0, 0))
    rig.save(mob.ENTITY_MODELS / (rig.name + ".bbmodel"), {"idle": Clip(1.0, loop=True).spec(), "spread": spread.spec()})


if __name__ == "__main__":
    for material, pieces in SETS.items():
        for slot, build in pieces.items():
            rig = kit.Rig("%s_%s" % (material, slot), 128, mob.DENSITY)
            bones(rig, SLOTS[slot])
            build(rig)
            rig.save(ARMOR_MODELS / (rig.name + ".bbmodel"), {})
        if "--preview" in sys.argv:
            preview(material)
