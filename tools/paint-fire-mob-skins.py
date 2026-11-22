"""Deterministic painter of the fire salamander's and the fire wisp's skins (placeholder art).

Both models were built in Blockbench (no generator) and keep their skin embedded, so this script only repaints that
embedded texture, in place, on the UV layout the file already has (two texels to the model unit):
    OpenGLTest/assets/models/entity/fire_salamander.bbmodel
    OpenGLTest/assets/models/entity/fire_wisp.bbmodel

Every texel is colored from where it lies on the model (its cube, its face and its 3D position), so a blotch wraps
from the back down a flank and both sides of a cube agree. Each skin uses one small fixed palette (the count is
printed); texture comes from stepping a texel to the neighboring shade of its ramp, never from a blend. The models
glow through the masks tools/generate-emissive-masks.py derives from the skins, so run that after this one. Run from
the repo root:
    python -I tools/paint-fire-mob-skins.py           (repaints the two files)
    python -I tools/paint-fire-mob-skins.py --check   (exit 1 if a file differs)
"""
import base64
import json
import math
import os
import re
import struct
import sys
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, "..")
ENTITY_DIR = os.path.join(ROOT, "OpenGLTest", "assets", "models", "entity")

CLEAR = (0, 0, 0, 0)


def noise(*key):
    """A fixed value in [0, 1) for the key."""
    return (zlib.crc32(repr(key).encode()) & 0xFFFF) / 65536.0


def png_bytes(rows):
    def chunk(tag, body):
        return struct.pack(">I", len(body)) + tag + body + struct.pack(">I", zlib.crc32(tag + body) & 0xFFFFFFFF)

    height, width = len(rows), len(rows[0])
    raw = b"".join(b"\x00" + bytes(c for texel in row for c in texel) for row in rows)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


class Texel:
    """One texel of a cube face: the cube's name, the face, its column i and row j (from the face's top left) of
    w by h, and the 3D point p at its center."""

    def __init__(self, name, face, i, j, w, h, p):
        self.name, self.face, self.i, self.j, self.w, self.h, self.p = name, face, i, j, w, h, p

    @property
    def rim(self):
        """How many texels in from the nearest edge of its face (0 on the edge)."""
        return min(self.i, self.j, self.w - 1 - self.i, self.h - 1 - self.j)

    @property
    def side_rim(self):
        return min(self.i, self.w - 1 - self.i)

    def noise(self, *salt):
        return noise(self.name, self.face, self.i, self.j, *salt)


def point_on(face, frm, to, fx, fy):
    """The 3D point at fraction (fx, fy) from the top left of a face, as Blockbench lays a face's UV out."""
    def lerp(axis, t):
        return frm[axis] + (to[axis] - frm[axis]) * t

    if face == "north":
        return (lerp(0, 1 - fx), lerp(1, 1 - fy), frm[2])
    if face == "south":
        return (lerp(0, fx), lerp(1, 1 - fy), to[2])
    if face == "east":
        return (to[0], lerp(1, 1 - fy), lerp(2, 1 - fx))
    if face == "west":
        return (frm[0], lerp(1, 1 - fy), lerp(2, fx))
    if face == "up":
        return (lerp(0, fx), to[1], lerp(2, fy))
    return (lerp(0, fx), frm[1], lerp(2, 1 - fy))


def paint(project, color_of):
    width, height = project["resolution"]["width"], project["resolution"]["height"]
    rows = [[CLEAR] * width for _ in range(height)]
    for cube in project["elements"]:
        for face, data in cube["faces"].items():
            u1, v1, u2, v2 = data["uv"]
            w, h = round(u2 - u1), round(v2 - v1)
            for j in range(h):
                for i in range(w):
                    p = point_on(face, cube["from"], cube["to"], (i + 0.5) / w, (j + 0.5) / h)
                    rows[round(v1) + j][round(u1) + i] = color_of(Texel(cube["name"], face, i, j, w, h, p)) + (255,)
    return rows


# ---------------------------------------------------------------------------------------------------------------
# The fire salamander: a charcoal hide of small scales, lit from above, with molten blotches down its back in two
# loose rows, glowing crest plates, a mouth that glows at the seam and a tail that heats up toward its ember.

K0, K1, K2, K3 = (15, 12, 18), (31, 26, 36), (50, 43, 57), (78, 68, 84)
BELLY = (74, 28, 24)
RED, ORANGE, AMBER, YELLOW, WHITE = (158, 34, 16), (232, 89, 12), (251, 150, 40), (255, 212, 84), (255, 246, 204)
HIDE = [K0, K1, K2, K3]

# (x, y, z, radius) of each blotch's center on the hide
BLOTCHES = [
    (-2.1, 7.5, -5.0, 1.5), (2.2, 7.5, -2.6, 1.4), (-2.4, 7.5, 0.6, 1.7), (2.1, 7.5, 3.4, 1.5), (-1.5, 7.5, 5.2, 1.0),
    (3.5, 5.9, 0.2, 1.3), (-3.5, 6.0, -2.4, 1.2), (3.5, 5.7, -5.2, 1.0), (-3.5, 5.8, 3.6, 1.3),
    (-1.9, 7.2, -8.6, 1.1), (1.9, 7.2, -8.9, 1.1),
    (5.0, 6.0, -4.0, 1.0), (-5.0, 6.0, -4.0, 1.0), (5.0, 6.0, 3.5, 1.0), (-5.0, 6.0, 3.5, 1.0),
    (7.0, 3.4, -4.0, 0.8), (-7.0, 3.4, -4.0, 0.8), (7.0, 3.4, 3.5, 0.8), (-7.0, 3.4, 3.5, 0.8),
    (-1.2, 6.8, 7.7, 1.2), (1.3, 6.8, 10.4, 1.1), (-0.8, 6.2, 13.6, 1.0), (0.8, 6.2, 16.2, 0.9), (0.0, 5.6, 19.4, 0.8),
]


def blotch(t):
    """The molten color of a texel inside a blotch (a yellow heart, amber, an orange edge and a cooling red rim)."""
    nearest = min(math.dist(t.p, (x, y, z)) / (radius * 0.84) for x, y, z, radius in BLOTCHES)
    nearest += (t.noise("blotch") - 0.5) * 0.3
    if nearest < 0.4:
        return YELLOW
    if nearest < 0.78:
        return AMBER
    if nearest < 1.08:
        return ORANGE
    return RED if nearest < 1.36 else None


def scale_step(t):
    """Small scales in staggered rows of two texels: here and there one catches the light or sits in shadow."""
    row = t.j // 2
    cell = (t.i + row % 2) // 2
    roll = noise(t.name, t.face, cell, row, "scale")
    corner = ((t.i + row % 2) % 2, t.j % 2)
    if roll < 0.3 and corner == (0, 0):
        return 1
    return -1 if roll > 0.72 and corner == (1, 1) else 0


def hide(t):
    """The charcoal hide: the top catches the light, a flank darkens toward the belly."""
    if t.face == "down":
        if t.name not in ("body", "tail1", "tail2") or abs(t.p[0]) > 1.7:
            return K0
        # Belly scutes with the heat showing between them
        return (RED if abs(t.p[0]) < 0.8 else K0) if t.j % 4 == 3 else BELLY
    if t.face == "up":
        step = (1 if t.side_rim == 0 and t.w >= 8 else 2) + scale_step(t)
    else:
        below = t.h - 1 - t.j
        step = 2 if t.j == 0 and t.h >= 5 else 0 if below == 0 or (below == 1 and t.h >= 8) else 1
        step += max(0, scale_step(t)) if step == 1 else 0
    return HIDE[max(0, min(3, step))]


def eye(t, outward):
    # One eye a side, wrapped round the cube's front outer corner so it looks ahead and aside at once: the pupil on
    # the corner, the iris fading back from it on both faces, a brow above and a hot lower lid
    if t.face in ("north", outward):
        left_is_corner = (t.face == "north") == (outward == "east")
        from_corner = t.i if left_is_corner else t.w - 1 - t.i
        if t.j == 0 or from_corner >= 3:
            return K2
        return ORANGE if t.j == t.h - 1 else (K0, YELLOW, AMBER)[from_corner]
    return (K3 if t.rim else K2) if t.face == "up" else K1


def salamander(t, _bounds):
    name, face, x, _, z = t.name, t.face, *t.p
    if name.startswith("eye"):
        return eye(t, "east" if x > 0 else "west")
    if name.startswith("plate"):
        if face == "up":
            return YELLOW if t.rim else AMBER
        below = t.h - 1 - t.j
        return RED if below == 0 else AMBER if t.j == 0 and t.h > 2 else ORANGE
    if name == "tailEmber":
        return (WHITE if t.rim else YELLOW) if face in ("up", "south") else YELLOW if t.j < 2 else AMBER
    if name == "jaw":
        if face == "up":
            return AMBER if abs(x) < 0.8 and z > -12.8 else ORANGE if abs(x) < 1.6 and z > -13.3 else RED
        if face == "down":
            return K0
        return K2 if t.j == 0 else K0 if t.j == t.h - 1 else K1
    if name.endswith(("FootR", "FootL")):
        if face == "up":
            if t.j < 4 and t.i in (1, 4):
                return K0
            return K3 if t.j == 0 else K2 if t.j < 4 or scale_step(t) > 0 else K1
        return K0 if face == "down" or t.j == t.h - 1 else K1
    if name in ("skull", "snout"):
        if face == "down":
            return RED
        # The mouth glows where the head meets the jaw, hotter between the teeth
        if face in ("east", "west", "north") and t.j == t.h - 1 and (name == "snout" or z < -8.5):
            return AMBER if t.i % 3 == 1 else RED
        if name == "snout" and face == "up" and t.j in (1, 2) and t.i in (2, t.w - 3):
            return K0
    if name == "tail3" and z > 20.8:
        heat = (z - 20.8) + [0.0, 0.5, 0.0, -0.5][(t.i + t.j) % 4]
        if heat > 0.4:
            return AMBER if heat > 2.5 else ORANGE if heat > 1.5 else RED
    molten = None if face == "down" else blotch(t)
    return molten or hide(t)


# ---------------------------------------------------------------------------------------------------------------
# The fire wisp: a flame, white hot at its heart and cooling toward every tip, each band's edge cut into tongues.

FLAME = [(104, 18, 12), (170, 34, 14), (232, 89, 12), (251, 146, 38), (255, 204, 72), (255, 246, 204)]
EYE = (66, 18, 10)
TONGUE = [0.0, 1.0, 0.0, -1.0]

# cube name prefix: (the end the heat comes from, heat there, heat at the far end), in steps of the FLAME ramp
HEAT = {
    "crown1": ("bottom", 4.9, 3.6), "crown2": ("bottom", 4.1, 2.5), "crown3": ("bottom", 3.0, 0.8),
    "lick": ("bottom", 3.9, 1.2), "tailTip": ("top", 2.9, 0.4), "tailMidTip": ("top", 2.9, 0.4),
    "tail": ("top", 4.7, 2.7),
}


def flame(heat):
    return FLAME[max(0, min(len(FLAME) - 1, round(heat)))]


def core(t):
    """The heart: rings of heat round the middle of each face, the ring edges licking upward."""
    cx, cy = t.i - (t.w - 1) / 2, t.j - (t.h - 1) / 2
    if t.face == "north" and abs(abs(cx) - 3) < 1 and abs(cy) < 1.6:
        return EYE
    if t.face not in ("up", "down"):
        cy += TONGUE[t.i % 4] - 0.5
    ring = max(abs(cx), abs(cy)) * 0.6 + math.hypot(cx, cy) * 0.4
    return flame(6.0 - ring * 0.52 - (0.6 if t.rim == 0 else 0) - (0.5 if t.face == "up" else 0))


def wisp(t, bounds):
    name, face = t.name, t.face
    if name == "core":
        return core(t)
    if name.startswith(("ember", "mote")):
        if face not in ("down",) and (t.i, t.j) == (1, 1):
            return FLAME[5]
        cool = t.j == t.h - 1 or t.i == t.w - 1
        return flame((4.4 if name.startswith("mote") else 3.9) - (1 if cool else 0) - (1 if face == "down" else 0))
    source, hot, cold = next(v for k, v in HEAT.items() if name.startswith(k))
    low, high = bounds[name]
    along = (t.p[1] - low) / (high - low)
    if source == "top":
        along = 1 - along
    if face in ("up", "down"):
        along = 1 if (face == "up") == (source == "bottom") else 0
        cool = 0.7 if t.rim == 0 and t.w >= 4 else 0
    else:
        along += TONGUE[t.i % 4] / t.h
        cool = 0.7 if t.side_rim == 0 and t.w >= 4 else 0
    return flame(hot + (cold - hot) * along - cool)


def repaint(name, color_of):
    path = os.path.join(ENTITY_DIR, name + ".bbmodel")
    with open(path, "rb") as f:
        old = f.read()
    project = json.loads(old.decode("utf-8"))
    bounds = {cube["name"]: (cube["from"][1], cube["to"][1]) for cube in project["elements"]}
    rows = paint(project, lambda t: color_of(t, bounds))
    colors = {texel[:3] for row in rows for texel in row if texel[3]}
    url = b"data:image/png;base64," + base64.b64encode(png_bytes(rows))
    new, count = re.subn(rb"data:image/png;base64,[A-Za-z0-9+/=]+", lambda _: url, old, count=1)
    if count != 1:
        raise SystemExit(f"{name}: no embedded skin to repaint")
    return path, old, new, len(colors)


def main():
    check = "--check" in sys.argv[1:]
    stale = False
    for name, color_of in (("fire_salamander", salamander), ("fire_wisp", wisp)):
        path, old, new, colors = repaint(name, color_of)
        rel = os.path.relpath(path, ROOT)
        if check:
            stale |= old != new
            print(("ok    " if old == new else "STALE ") + rel)
            continue
        if old != new:
            with open(path, "wb") as f:
                f.write(new)
        print(f"{'wrote' if old != new else 'unchanged'} {rel} ({colors} colors)")
    sys.exit(1 if stale else 0)


if __name__ == "__main__":
    main()
