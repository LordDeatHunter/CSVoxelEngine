"""Deterministic generator of the metal chain sprites (placeholder art, listed in USER_TODO.md).

Writes items/<metal>_chain.png for lead, bronze, silver, iron, steel, rimesteel and magmasteel: one short diagonal length of
chain, three links seen face-on joined by two seen edge-on, each a capsule lit from the top-left with five shades
taken from that metal's ingot icon (steel has no ingot: its shades are the steel armor's, as rimesteel's are).

Run from the repo root:
    python -I tools/generate-metal-chain-sprites.py           (writes the sprites)
    python -I tools/generate-metal-chain-sprites.py --check   (exit 1 if any file differs)
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

# o (outline), d (shade), m (body), l (light), w (glint)
METALS = {
    "lead": "2c303c 464c5c 646c7e 848c9e a8b0c0",
    "bronze": "311309 5f3c15 906023 cf9c49 f0c468",
    "silver": "5a606c 8c94a0 bac0ca dce0e8 f8faff",
    "iron": "202020 4c4c4c 7d7d7d a1a1a1 eaeaea",
    "steel": "151c27 344456 647d90 88a0ae d9e3de",
    "rimesteel": "1c2236 3a475e 5c6e86 86e4fa e4fcff",
    "magmasteel": "181014 4e221e 802e1c c45424 faa048",
}

CENTER = 15.5
AXIS = (-0.7071, 0.7071)   # the chain runs from the top-right to the bottom-left
LIGHT = (-0.7071, -0.7071)
# Face-on links: (position along the axis, half length, outer radius, inner radius). Edge-on links pass through their
# holes: (position, half length, radius).
FACE_LINKS = ((-12.5, 1.5, 4.6, 2.4), (0.0, 1.5, 4.6, 2.4), (12.5, 1.5, 4.6, 2.4))
EDGE_LINKS = ((-6.25, 3.4, 1.2), (6.25, 3.4, 1.2))


def offset(x, y, position, half):
    """The vector from the nearest point of a link's axis segment to the texel, and its length."""
    rx, ry = x - CENTER - AXIS[0] * position, y - CENTER - AXIS[1] * position
    along = max(-half, min(half, rx * AXIS[0] + ry * AXIS[1]))
    vx, vy = rx - AXIS[0] * along, ry - AXIS[1] * along
    return vx, vy, (vx * vx + vy * vy) ** 0.5


def shade(vx, vy, length):
    lit = (vx * LIGHT[0] + vy * LIGHT[1]) / max(length, 0.001)
    return "w" if lit > 0.92 else "l" if lit > 0.3 else "m" if lit > -0.45 else "d"


def chain(swatches):
    image = art.paint(("." * 32,) * 32, swatches)
    px = image.load()
    for y in range(32):
        for x in range(32):
            for position, half, outer, inner in FACE_LINKS:
                vx, vy, length = offset(x, y, position, half)
                if inner < length <= outer:
                    px[x, y] = swatches[shade(vx, vy, length)]
            for position, half, radius in EDGE_LINKS:
                vx, vy, length = offset(x, y, position, half)
                if length <= radius:
                    px[x, y] = swatches["l" if vx * LIGHT[0] + vy * LIGHT[1] > 0.2 else "d"]
    return art.outline(image, swatches["o"])


def outputs():
    return [(os.path.join(art.ITEMS, metal + "_chain.png"), chain(art.keyed("odmlw", colors)))
            for metal, colors in METALS.items()]


if __name__ == "__main__":
    sys.exit(art.run(outputs(), sys.argv))
