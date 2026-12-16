"""Repaint the embedded fire wisp skin and regenerate its emissive mask separately.

Run with --check to detect stale art. The salamander now has a custom embedded skin.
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
    path, old, new, colors = repaint("fire_wisp", wisp)
    rel = os.path.relpath(path, ROOT)
    if check:
        print(("ok    " if old == new else "STALE ") + rel)
        sys.exit(0 if old == new else 1)
    if old != new:
        with open(path, "wb") as f:
            f.write(new)
    print(f"{'wrote' if old != new else 'unchanged'} {rel} ({colors} colors)")


if __name__ == "__main__":
    main()
