"""Deterministic generator of the bleached skull's two block tiles.

Writes, under OpenGLTest/assets/textures/blocks:
  bleached_bone.png        32x32 sun-bleached bone: a mottle of pale bone shades with a few hairline cracks
  bleached_skull_face.png  32x32 the skull's front: the same bone with two deep eye sockets, a brow over them and a
                           nasal hole between, in the cranium's 16x14 UV region (models/block/bleached_skull.json)

A six-color palette (a four-step bone ramp and two socket darks), one texel per pixel, no blends. The PNG machinery is
the hell mobs' generator's (tools/generate-hell-mob-models.py). Run from the repo root:
    python -I tools/generate-bleached-skull-art.py           (writes both tiles)
    python -I tools/generate-bleached-skull-art.py --check   (exit 1 if a tile differs)
"""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

BLOCKS = os.path.join(hell.ROOT, "OpenGLTest", "assets", "textures", "blocks")
SIZE = 32

BONE_LIGHT = (217, 205, 178)
BONE_MID = (194, 180, 153)
BONE_SHADE = (173, 157, 132)
BONE_CRACK = (131, 113, 94)
SOCKET = (62, 52, 44)
SOCKET_DEEP = (32, 27, 24)


def bone(x, y):
    """The bone mottle: mostly light, some mid, a little shade, and a few short diagonal cracks."""
    r = hell.hash2(x // 3, y // 2, 91) % 16
    if (x + 2 * y) % 23 == 0 and hell.hash2(x // 4, y // 4, 92) % 3 == 0:
        return BONE_CRACK
    if r < 9:
        return BONE_LIGHT
    return BONE_MID if r < 14 else BONE_SHADE


def in_ellipse(x, y, cx, cy, rx, ry):
    return ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 <= 1.0


def face(x, y):
    """The centered 16 by 14 crop starts at (8, 18). The muzzle covers the lower center."""
    x -= 8
    y -= 18
    for cx in (3, 12):
        if in_ellipse(x, y, cx, 4.5, 2.7, 2.6):
            return SOCKET_DEEP if abs(x - cx) < 2 and y < 6 else SOCKET
        if y == 1 and abs(x - cx) <= 2:
            return BONE_CRACK
    if x in (7, 8) and 5 <= y <= 8:
        return SOCKET
    return bone(x, y)


def tile(paint):
    return hell.png_bytes(SIZE, lambda x, y: paint(x, y) + (255,))


def outputs():
    return [(os.path.join(BLOCKS, "bleached_bone.png"), tile(bone), False),
            (os.path.join(BLOCKS, "bleached_skull_face.png"), tile(face), False)]


if __name__ == "__main__":
    hell.main(outputs)
