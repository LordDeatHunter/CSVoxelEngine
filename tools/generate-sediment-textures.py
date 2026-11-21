"""Deterministic generator of the sea-floor sediment tiles (placeholder art).

Writes, under OpenGLTest/assets/textures/blocks:
  silt.png         a pale gray-brown ooze with soft drifts
  shell_sand.png   light sand flecked with shell fragments
  sea_clay.png     a smooth blue-gray clay in level bands

Each 32x32 tile is drawn in 2x2-texel grains from a four-step ramp; the grain of a cell is a fixed hash
of its wrapped coordinates, so every tile repeats seamlessly. No blends: every texel is a palette color.
The PNG encoder and the write/--check routine are the hell mobs' generator's
(tools/generate-hell-mob-models.py). Run from the repo root:
    python -I tools/generate-sediment-textures.py           (writes the three files)
    python -I tools/generate-sediment-textures.py --check   (exit 1 if any file differs)
"""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

SIZE = 32
GRAINS = SIZE // 2
BLOCK_DIR = os.path.join(hell.ROOT, "OpenGLTest", "assets", "textures", "blocks")

SILT = [(128, 122, 110), (146, 140, 126), (160, 154, 140), (176, 170, 156)]
SHELL = [(196, 180, 146), (214, 200, 166), (228, 216, 186), (244, 238, 222)]
CLAY = [(92, 110, 124), (106, 124, 138), (120, 138, 150), (136, 152, 162)]


def grain_hash(gx, gy, salt):
    h = (gx * 73856093) ^ (gy * 19349663) ^ (salt * 83492791)
    h = (h ^ (h >> 13)) * 1274126177 & 0xFFFFFFFF
    return (h ^ (h >> 16)) & 0xFF


def silt_texel(x, y):
    gx, gy = x // 2, y // 2
    # Soft drifts: a slow diagonal wave picks the base step, the hash nudges single grains
    wave = ((gx + 2 * gy) % GRAINS) * 4 // GRAINS
    base = [1, 2, 2, 1][wave]
    roll = grain_hash(gx, gy, 1)
    step = base + (1 if roll > 214 else -1 if roll < 40 else 0)
    return SILT[max(0, min(3, step))] + (255,)


def shell_texel(x, y):
    gx, gy = x // 2, y // 2
    roll = grain_hash(gx, gy, 2)
    # Mostly the two middle sand steps; the rare bright grain and its right neighbor read as a shell flake
    if roll > 236 or grain_hash((gx - 1) % GRAINS, gy, 2) > 246:
        return SHELL[3] + (255,)
    return SHELL[0 if roll < 26 else 1 if roll < 130 else 2] + (255,)


def clay_texel(x, y):
    gx, gy = x // 2, y // 2
    # Level bands two grains tall, each row offset so the bands waver; a few darker pits
    band = ((gy + (1 if grain_hash(gx // 4, gy // 2, 3) > 128 else 0)) // 2) % 4
    step = [1, 2, 3, 2][band]
    if grain_hash(gx, gy, 4) < 14:
        step = 0
    return CLAY[step] + (255,)


SPRITES = [("silt", silt_texel, SILT), ("shell_sand", shell_texel, SHELL), ("sea_clay", clay_texel, CLAY)]


def outputs():
    return [(os.path.join(BLOCK_DIR, name + ".png"), hell.png_bytes(SIZE, texel), False)
            for name, texel, _ in SPRITES]


if __name__ == "__main__":
    print("colors per tile:", ", ".join(f"{name} {len(ramp)}" for name, _, ramp in SPRITES))
    hell.main(outputs)
