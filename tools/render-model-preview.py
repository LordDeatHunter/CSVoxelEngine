"""Draws a Blockbench model into a PNG sheet, for looking at a generated mob without running the game. Writes only
the file it is told to.

    python -I tools/render-model-preview.py <model.bbmodel> <out.png> [clip[@time,time,...]] ...

The first row is the front, the side, the three-quarter view and the back in the first frame of idle; every clip named
after it adds a row of three-quarter frames, at the given times or at six even steps. The clips are sampled as the
engine does (AnimationClip): Catmull-Rom where either key asks for it, and bone turns X first, then Y, then Z. Only
meshes are drawn, which is all lowpoly_kit.py writes.
"""
import base64
import io
import json
import math
import sys

import numpy as np
from PIL import Image, ImageDraw

CELL, SCALE = 260, 7.0
BACKDROP = (92, 108, 120)
LIGHT = np.array([0.35, 0.8, -0.5]) / math.sqrt(0.35 ** 2 + 0.8 ** 2 + 0.5 ** 2)


def turn(degrees):
    """The matrix of a bone's Euler degrees for row vectors: X first, then Y, then Z."""
    a, b, c = (math.radians(d) for d in degrees)
    x = np.array([[1, 0, 0], [0, math.cos(a), math.sin(a)], [0, -math.sin(a), math.cos(a)]])
    y = np.array([[math.cos(b), 0, -math.sin(b)], [0, 1, 0], [math.sin(b), 0, math.cos(b)]])
    z = np.array([[math.cos(c), math.sin(c), 0], [-math.sin(c), math.cos(c), 0], [0, 0, 1]])
    return x @ y @ z


class Model:
    def __init__(self, path):
        with open(path, encoding="utf-8") as file:
            data = json.load(file)
        self.groups = {g["uuid"]: g for g in data["groups"]}
        self.elements = {e["uuid"]: e for e in data["elements"]}
        self.clips = {a["name"]: a for a in data["animations"]}
        source = data["textures"][0]["source"].split(",")[1]
        self.skin = np.array(Image.open(io.BytesIO(base64.b64decode(source))).convert("RGBA")).astype(float)
        self.bones = []
        self.walk(data["outliner"], None)

    def walk(self, nodes, parent):
        for node in nodes:
            if isinstance(node, dict):
                members = [self.elements[c] for c in node["children"] if isinstance(c, str)]
                self.bones.append((node["uuid"], parent, [e for e in members if e["type"] == "mesh"]))
                self.walk(node["children"], node["uuid"])

    def value(self, clip, bone, channel, time, rest):
        animator = clip["animators"].get(bone) if clip else None
        keys = sorted((k["time"], [float(k["data_points"][0][a]) for a in "xyz"], k["interpolation"])
                      for k in (animator or {}).get("keyframes", []) if k["channel"] == channel)
        if not keys:
            return np.array(rest, float)
        if time <= keys[0][0]:
            return np.array(keys[0][1])
        if time >= keys[-1][0]:
            return np.array(keys[-1][1])
        i = max(n for n, k in enumerate(keys) if k[0] <= time)
        (t1, p1, m1), (t2, p2, m2) = keys[i], keys[i + 1]
        u, p1, p2 = (time - t1) / (t2 - t1), np.array(p1), np.array(p2)
        if "catmullrom" not in (m1, m2):
            return p1 + (p2 - p1) * u
        p0, p3 = np.array(keys[max(i - 1, 0)][1]), np.array(keys[min(i + 2, len(keys) - 1)][1])
        return 0.5 * (2 * p1 + (p2 - p0) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u * u
                      + (3 * p1 - p0 - 3 * p2 + p3) * u ** 3)

    def pose(self, clip, time):
        """Every face in model space: its corners and their texels."""
        placed, faces = {}, []
        for bone, parent, meshes in self.bones:
            pivot = np.array(self.groups[bone]["origin"], float)
            above, at, from_pivot = placed[parent] if parent else (np.eye(3), np.zeros(3), np.zeros(3))
            local = np.diag(self.value(clip, bone, "scale", time, (1, 1, 1))) @ turn(
                self.value(clip, bone, "rotation", time, (0, 0, 0)))
            shift = pivot - from_pivot + self.value(clip, bone, "position", time, (0, 0, 0))
            matrix, place = local @ above, shift @ above + at
            placed[bone] = matrix, place, pivot
            for mesh in meshes:
                origin = np.array(mesh["origin"], float)
                points = {k: (np.array(v) + origin - pivot) @ matrix + place for k, v in mesh["vertices"].items()}
                for face in mesh["faces"].values():
                    ids = face["vertices"]
                    faces.append((np.array([points[i] for i in ids]), np.array([face["uv"][i] for i in ids], float)))
        return faces


def draw(model, faces, yaw, pitch=0.0, ground=True):
    """One view: yaw 0 looks at the front (-Z), 90 at its right side."""
    a, b = math.radians(yaw), math.radians(pitch)
    right = np.array([-math.cos(a), 0, -math.sin(a)])
    toward = np.array([math.sin(a) * math.cos(b), math.sin(b), -math.cos(a) * math.cos(b)])
    up = np.cross(toward, right)
    color = np.tile(np.array(BACKDROP, float), (CELL, CELL, 1))
    depth = np.full((CELL, CELL), -1e9)
    base = CELL - 36
    if ground:
        color[base:] *= 0.82
    height, width = model.skin.shape[:2]
    for corners, uv in faces:
        normal = np.cross(corners[1] - corners[0], corners[2] - corners[0])
        length = np.linalg.norm(normal)
        if length < 1e-9:
            continue
        normal /= length
        if normal @ toward <= 1e-4:
            continue
        shade = 0.62 + 0.38 * max(0.0, float(normal @ LIGHT))
        x = CELL / 2 + corners @ right * SCALE
        y = base - corners @ up * SCALE
        z = corners @ toward
        for i in range(1, len(corners) - 1):
            pick = [0, i, i + 1]
            px, py = x[pick], y[pick]
            area = (px[1] - px[0]) * (py[2] - py[0]) - (px[2] - px[0]) * (py[1] - py[0])
            x0, x1 = max(0, int(px.min())), min(CELL - 1, int(px.max()) + 1)
            y0, y1 = max(0, int(py.min())), min(CELL - 1, int(py.max()) + 1)
            if abs(area) < 1e-9 or x0 > x1 or y0 > y1:
                continue
            gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
            w1 = ((gx - px[0]) * (py[2] - py[0]) - (px[2] - px[0]) * (gy - py[0])) / area
            w2 = ((px[1] - px[0]) * (gy - py[0]) - (gx - px[0]) * (py[1] - py[0])) / area
            w0 = 1 - w1 - w2
            far = w0 * z[pick[0]] + w1 * z[pick[1]] + w2 * z[pick[2]]
            u = w0 * uv[pick[0], 0] + w1 * uv[pick[1], 0] + w2 * uv[pick[2], 0]
            v = w0 * uv[pick[0], 1] + w1 * uv[pick[1], 1] + w2 * uv[pick[2], 1]
            texel = model.skin[np.clip(v.astype(int), 0, height - 1), np.clip(u.astype(int), 0, width - 1)]
            inside = (w0 >= -1e-6) & (w1 >= -1e-6) & (w2 >= -1e-6) & (far > depth[y0:y1 + 1, x0:x1 + 1]) \
                & (texel[..., 3] > 127)
            depth[y0:y1 + 1, x0:x1 + 1][inside] = far[inside]
            color[y0:y1 + 1, x0:x1 + 1][inside] = texel[inside][:, :3] * shade
    return Image.fromarray(np.clip(color, 0, 255).astype(np.uint8))


def main(path, out, *wanted):
    model = Model(path)
    idle = model.pose(model.clips.get("idle"), 0.0)
    rows = [[("front", draw(model, idle, 0)), ("side", draw(model, idle, 90)), ("three-quarter", draw(model, idle, 35, 22)),
             ("back", draw(model, idle, 205, 22))]]
    for spec in wanted:
        name, _, times = spec.partition("@")
        clip = model.clips[name]
        times = [float(t) for t in times.split(",")] if times else [clip["length"] * n / 5 for n in range(6)]
        rows.append([("%s %.2f" % (name, t), draw(model, model.pose(clip, t), 35, 15)) for t in times])
    sheet = Image.new("RGB", (max(map(len, rows)) * CELL, len(rows) * CELL), BACKDROP)
    ink = ImageDraw.Draw(sheet)
    for r, row in enumerate(rows):
        for c, (label, picture) in enumerate(row):
            sheet.paste(picture, (c * CELL, r * CELL))
            ink.text((c * CELL + 6, r * CELL + 4), label, fill=(255, 255, 255))
    sheet.save(out)


if __name__ == "__main__":
    main(*sys.argv[1:])
