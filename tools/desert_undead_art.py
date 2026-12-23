"""The palettes and painters the desert's undead share (generate-mummy-model.py, generate-pharaoh-model.py): old linen
wound in bandages, dried skin, dulled gold and the eye that glows. Writes nothing.
"""
import importlib.util
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
ramp, hash2, grid, pick = mob.ramp, mob.hash2, mob.grid, mob.pick

LINEN = ramp("4b4130 73634a 99855f bba781 d9caa2 efe6c8")
HUSK = ramp("1d181b 362b29 54403a 705848")
GOLD = ramp("6b3d14 a3661c d49a2c f2c955 fdeb9c")
TURQUOISE = ramp("0f4d55 1c8a8a 4fd0c0")
EYE = ramp("1c8a5a 59e08c d6ffc4")
GLOW = EYE[1:]


# ---- painters -------------------------------------------------------------------------------------

def wraps(seed=0, slant=1, rot=0):
    """Bandages wound round the part on a slant: a lit upper edge, a dark seam under each turn, some turns stained
    and, for rot out of 16, some torn open on the dried skin beneath."""
    def paint(t):
        a, b = grid(t)
        if t.ny > 0.7:
            return LINEN[4 if (a + b) % 4 else 3]
        if t.ny < -0.7:
            return LINEN[1]
        run = b + (slant * a) // 4
        band, row = run // 4, run % 4
        mark = hash2(band, seed, 3)
        if rot and hash2(band, a // 6, seed) % 16 < rot:
            return HUSK[1 if row == 0 else 2]
        stain = -1 if mark % 4 == 0 else 0
        if row == 0:
            return pick(LINEN, 4 + stain)
        if row == 3:
            return LINEN[1]
        return pick(LINEN, 3 + stain)
    return paint


def cloth(seed=0):
    """A loose strip: its weave runs along it, frayed dark at the end."""
    def paint(t):
        a, b = grid(t)
        if t.y >= t.h - 1 and t.h > 2:
            return LINEN[1 if (t.x + seed) % 2 else 2]
        if t.x == 0 and t.w > 2:
            return LINEN[4]
        return LINEN[2 if hash2(t.x, t.y // 3, seed) % 5 == 0 else 3]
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


def gold(seed=0, gem=False):
    """Dulled gold with a lit upper edge; a gem sets a turquoise stone in the middle of its front."""
    def paint(t):
        if gem and t.nz < -0.5 and abs(t.x - (t.w - 1) / 2) < 1 and abs(t.y - (t.h - 1) / 2) < 1:
            return TURQUOISE[2 if t.y < t.h / 2 else 1]
        if t.ny > 0.7 or t.y == 0:
            return GOLD[4 if (t.x + seed) % 3 == 0 else 3]
        if t.ny < -0.7 or t.y == t.h - 1 and t.h > 2:
            return GOLD[0]
        return GOLD[1 if hash2(t.x // 2, t.y, seed) % 4 == 0 else 2]
    return paint
