"""Deterministic generator of the bleached skull's two block tiles (placeholder art).

Writes, under OpenGLTest/assets/textures/blocks:
  bleached_bone.png        32x32 sun-bleached bone: a mottle of pale bone shades with a few hairline cracks
  bleached_skull_face.png  32x32 the skull's front: the same bone with two deep eye sockets, a brow over them and a
                           nasal hole between, mapped whole onto the cranium's front (models/block/bleached_skull.json)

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

BONE_LIGHT = (234, 226, 202)
BONE_MID = (214, 204, 176)
BONE_SHADE = (188, 176, 146)
BONE_CRACK = (146, 134, 108)
SOCKET = (62, 52, 44)
SOCKET_DEEP = (32, 27, 24)


def bone(x, y):
    """The bone mottle: mostly light, some mid, a little shade, and a few short diagonal cracks."""
    r = hell.hash2(x, y, 91) % 16
    if (x + 2 * y) % 23 == 0 and hell.hash2(x // 4, y // 4, 92) % 3 == 0:
        return BONE_CRACK
    if r < 9:
        return BONE_LIGHT
    return BONE_MID if r < 14 else BONE_SHADE


def in_ellipse(x, y, cx, cy, rx, ry):
    return ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 <= 1.0


def face(x, y):
    """The skull's front: two big sockets (darkest at their centers) under a shaded brow, a nasal hole below between
    them; the snout hides the bottom three sevenths of the cranium's front, so all of it sits in the top of the tile."""
    for cx in (9.5, 21.5):
        if in_ellipse(x, y, cx, 9.5, 5.2, 5.0):
            return SOCKET_DEEP if in_ellipse(x, y, cx, 10.0, 3.0, 3.0) else SOCKET
        if in_ellipse(x, y, cx, 3.0, 5.5, 1.6):
            return BONE_SHADE
    # The nasal hole: a narrowing slot down the middle
    if 11 <= y <= 18 and abs(x - 15.5) <= max(0.5, (18 - y) * 0.35):
        return SOCKET_DEEP if abs(x - 15.5) <= 0.5 else SOCKET
    return bone(x, y)


def tile(paint):
    return hell.png_bytes(SIZE, lambda x, y: paint(x, y) + (255,))


def outputs():
    return [(os.path.join(BLOCKS, "bleached_bone.png"), tile(bone), False),
            (os.path.join(BLOCKS, "bleached_skull_face.png"), tile(face), False)]


if __name__ == "__main__":
    hell.main(outputs)
