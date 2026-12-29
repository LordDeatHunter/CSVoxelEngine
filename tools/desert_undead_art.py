"""The palettes and painters the desert's undead share (generate-mummy-model.py, generate-pharaoh-model.py): old linen
wound in bandages, dried skin, dulled gold and the eye that glows. Writes nothing.
"""
import importlib.util
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
ramp, hash2, grid = mob.ramp, mob.hash2, mob.grid

LINEN = ramp("4c3429 795439 a58154 c7aa74 e8d098 fff0c5")
HUSK = ramp("191420 362129 593638 825447")
GOLD = ramp("562521 984221 cf7626 f3b63b ffe58a")
LAPIS = ramp("10152e 1b3163 295397 4988c7")
TURQUOISE = ramp("123743 0f706e 37beb0 a0f8dc")
IVORY, KOHL = ramp("d8ccac 191c3a")
EYE = ramp("136754 3ef4ae dbffbf")
GLOW = EYE[1:]


def wraps(seed=0, slant=1, rot=0):
    """Wide turns of linen with a raised lip, short weather stains and occasional gaps."""
    def paint(t):
        a, b = grid(t)
        if t.ny > 0.7:
            return LINEN[5 if (a + b + seed) % 6 < 2 else 4]
        if t.ny < -0.7:
            return LINEN[1]
        band, row = divmod(b + (slant * a + seed) // 5 + seed, 5)
        patch = hash2(a // 4, band, seed)
        if rot and patch % 22 < rot and row in (2, 3, 4):
            return HUSK[0 if row == 4 else 2]
        if row == 4:
            return LINEN[2 if patch % 3 else 1]
        shade = 5 if row == 0 else 3 if row == 3 else 4
        if patch % 6 == 0 or hash2(band, seed, 3) % 5 == 0:
            shade -= 1
        return LINEN[shade]
    return paint


def cloth(seed=0):
    """Loose torn strips, their hem darker and ragged."""
    def paint(t):
        if t.ny < -0.7 or t.y >= t.h - 1 - (t.x + seed) % 2:
            return LINEN[1 if (t.x + seed) % 2 else 2]
        if t.x == 0 and t.w > 2:
            return LINEN[5]
        return LINEN[3 if hash2(t.x, t.y // 3, seed) % 4 == 0 else 4]
    return paint


def husk(seed=0):
    """Dried skin over bone: dark, ridged."""
    def paint(t):
        a, b = grid(t)
        if t.ny > 0.7:
            return HUSK[3]
        if t.ny < -0.7:
            return HUSK[0]
        return HUSK[1 if b % 3 == 0 and hash2(a // 2, b, seed) % 4 else 2]
    return paint


def turquoise(t):
    """A cut stone in a gold setting."""
    if t.ny > 0.5:
        return TURQUOISE[3]
    if t.nz > -0.5:
        return TURQUOISE[0]
    return TURQUOISE[3 if t.x + t.y < 2 else 1 if t.x + t.y >= t.w else 2]


def gold(seed=0, gem=False):
    """Dulled gold with a lit upper edge; a gem sets a turquoise stone in the middle of its front."""
    def paint(t):
        if gem and t.nz < -0.5 and abs(t.x - (t.w - 1) / 2) < 1 and abs(t.y - (t.h - 1) / 2) < 1:
            return TURQUOISE[3 if t.y < t.h / 2 else 2]
        if t.ny > 0.7 or t.y == 0:
            return GOLD[4 if (t.x + seed) % 3 == 0 else 3]
        if t.ny < -0.7 or t.y == t.h - 1 and t.h > 2:
            return GOLD[0]
        return GOLD[3 if (t.x + t.y + seed) % 7 < 2 else 2]
    return paint
