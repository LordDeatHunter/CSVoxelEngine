"""Writes the water wheel's model, assets/models/block/water_wheel.json: a wheel three blocks across and one cell
thick, drawn from the hub's cell (0..16) out to -16..32. Front faces north (-Z); everything is the turning part.

    python -I tools/generate-water-wheel-model.py

Two rims of sixteen beams, eight spokes a rim, a paddle board through both rims at every joint, copper straps where the
spokes meet the rims, a banded hub drum and an axle through the cell. Only existing block tiles are used, one model
unit to one tile unit, each board starting at another place of its tile so no two neighbors look the same.
"""
import math
from pathlib import Path

OUT = Path(__file__).resolve().parent.parent / "OpenGLTest/assets/models/block/water_wheel.json"
C = 8.0             # the axle, in model units
SIDES = 16          # beams of a rim, and paddles
RIM_IN, RIM_OUT = 17.0, 19.75
RIMS = ((2.75, 5.0), (11.0, 13.25))     # each rim's depth, front and back
PADDLE_IN, PADDLE_OUT = 14.5, 23.25     # under 24, so a turning tip never leaves the 3x3 cells
PADDLE_HALF, PADDLE_Z = 0.55, (1.75, 14.25)

elements = []


def rect(width, height, start, turned=False):
    """A tile rectangle of a face's own size, begun at a place of its own; turned lays the tile's grain along the face."""
    if turned:
        width, height = height, width
    u = round((start * 5.0) % max(16.0 - width, 0.001), 2)
    v = round((start * 3.0) % max(16.0 - height, 0.001), 2)
    return [round(c, 2) for c in (u, v, u + width, v + height)]


def box(low, high, faces, angle=0.0):
    elements.append((low, high, faces, angle))


def board(low, high, texture, start, angle, grain, skip=()):
    """A box of one wood, its grain along the axis named, without the faces nothing sees."""
    size = [h - l for l, h in zip(low, high)]
    spans = {"north": (0, 1), "south": (0, 1), "west": (2, 1), "east": (2, 1), "up": (0, 2), "down": (0, 2)}
    faces = {}
    for i, (face, (across, along)) in enumerate(spans.items()):
        if face in skip:
            continue
        # mill_beam's grain runs up its tile, oak_planks' across it
        along_v = "xyz"[along] == grain
        turned = along_v != (texture == "#wood") and "xyz"[across] == grain or along_v and texture != "#wood"
        faces[face] = (texture, rect(size[across], size[along], start + i * 0.37, turned), 90 if turned else 0)
    box(low, high, faces, angle)


# The axle, its ends bored like the shafts it meets
axle = {f: ("#wood", [6, 0, 10, 16], 0) for f in ("up", "down")}
axle |= {f: ("#wood", [6, 0, 10, 16], 90) for f in ("west", "east")}
axle |= {f: ("#port", [12, 10, 16, 14], 0) for f in ("north", "south")}
box((6, 6, 0), (10, 10, 16), axle)

# The hub drum: two banded blocks an eighth of a turn apart
for n, (half, z0, z1) in enumerate(((3.5, 2.0, 14.0), (3.5, 2.5, 13.5))):
    drum = {f: ("#brass", [0, 1, 7, 1 + z1 - z0], 0) for f in ("up", "down")}
    drum |= {f: ("#brass", [0, 1, z1 - z0, 8], 0) for f in ("west", "east")}
    drum |= {f: ("#brass", [4 * n, 4 * n + 1, 4 * n + 7, 4 * n + 8], 0) for f in ("north", "south")}
    box((C - half, C - half, z0), (C + half, C + half, z1), drum, 45.0 * n)

step = 360.0 / SIDES
# To a hundredth, so a face and its tile rectangle are written to the very same length
half_side = round(RIM_OUT * math.tan(math.radians(step / 2)), 2)
for r, (z0, z1) in enumerate(RIMS):
    # Spokes: four beams right through the hub, set back into the rim's depth
    for k in range(4):
        inset = 0.35 + 0.02 * k     # so crossing beams never share a plane
        board((C - 1, C + 3, z0 + inset), (C + 1, C + RIM_IN + 0.4, z1 - inset), "#wood", k + 4 * r, 90.0 * k, "y", ("up", "down"))
        board((C - 0.85, C + 3, z0 + inset + 0.1), (C + 0.85, C + RIM_IN + 0.4, z1 - inset - 0.1), "#wood", k + 4 * r + 9,
              90.0 * k + 45.0, "y", ("up", "down"))
    # The rim: beams end to end, every other one a hair proud so their mitered corners never fight
    for k in range(SIDES):
        proud = 0.06 if k % 2 else 0.0
        board((C - half_side, C + RIM_IN, z0 - proud), (C + half_side, C + RIM_OUT - proud, z1 + proud), "#wood", k + 17 * r,
              step * (k + 0.5), "x", ("west", "east"))
    # Copper straps over the joints the spokes come up to
    for k in range(8):
        strap = {f: ("#brass", [3, 1, 5.5, 4.5], 0) for f in ("north", "south")}
        strap |= {f: ("#brass", [3, 1, 5.5, 3.75], 0) for f in ("up", "down")}
        box((C - 1.25, C + RIM_IN - 0.45, z0 - 0.25), (C + 1.25, C + RIM_OUT + 0.3, z1 + 0.25), strap, 45.0 * k)

for k in range(SIDES):
    board((C - PADDLE_HALF, C + PADDLE_IN, PADDLE_Z[0]), (C + PADDLE_HALF, C + PADDLE_OUT, PADDLE_Z[1]), "#oak", k + 3,
          step * k, "z")


def num(value):
    return f"{round(value, 4):g}"


lines = ["{",
         "  // Three blocks across, one cell thick, from the hub's cell out: written by tools/generate-water-wheel-model.py.",
         "  // Front faces north (-Z).",
         '  "textures": {', '    "wood": "mill_beam",', '    "port": "bloomery_tuyere",', '    "brass": "alloy_band",',
         '    "oak": "oak_planks"', "  },", '  "parts": {', '    "rotor": {}', "  },",
         '  "elements": [']
for n, (low, high, faces, angle) in enumerate(elements):
    lines.append("    {")
    lines.append(f'      "from": [{", ".join(map(num, low))}], "to": [{", ".join(map(num, high))}],')
    if angle:
        lines.append(f'      "rotation": {{ "origin": [8, 8, 8], "axis": "z", "angle": {num(angle)} }},')
    lines.append('      "part": "rotor",')
    lines.append('      "faces": {')
    texts = []
    for face, (texture, uv, turn) in faces.items():
        text = f'        "{face}": {{ "texture": "{texture}", "uv": [{", ".join(map(num, uv))}]'
        texts.append(text + (f', "rotation": {turn}' if turn else "") + " }")
    lines.append(",\n".join(texts))
    lines.append("      }")
    lines.append("    }" + ("," if n < len(elements) - 1 else ""))
lines += ["  ]", "}", ""]
OUT.write_bytes("\n".join(lines).replace("\n", "\r\n").encode("utf-8"))
print(len(elements), "boxes")
