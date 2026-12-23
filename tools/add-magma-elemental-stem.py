"""Adds the Magma Elemental's stem: a column of running magma under its molten foot.

The body stands StandRise blocks over the lava it rises from (the arena's deck hangs that high), so it needs
something to stand on: one cube in the Base group, STEM_HEIGHT px tall under the foot, with one painted side reused
on all four. Paints the side into free space of the embedded skin and of the emissive mask. Placeholder art
(USER_TODO.md). Run once; it refuses to run over a model that already has the stem.

    python -I tools/add-magma-elemental-stem.py
"""
import base64
import io
import json
import random
import uuid

from PIL import Image

MODEL = "OpenGLTest/assets/models/entity/magma_elemental.bbmodel"
EMISSIVE = "OpenGLTest/assets/textures/entities_emissive/magma_elemental.png"
HALF = 21                 # half the stem's width, px
TOP = -8                  # the foot's underside
STEM_HEIGHT = 46          # down past the lava's surface, 48 px under the model's origin
U, V = 64, 190            # the painted side's corner in the skin
HOT = [(0xFF, 0xC9, 0x28), (0xF9, 0x8A, 0x14), (0xC7, 0x56, 0x24), (0x9D, 0x33, 0x20)]
CRUST = (0x4C, 0x3D, 0x42)


def paint(width, height):
    """Runs of magma falling in columns: hottest at the lava, crusted flecks toward the foot. No blends."""
    rng = random.Random(7)
    side = Image.new("RGBA", (width, height))
    px = side.load()
    for x in range(0, width, 2):
        y = 0
        while y < height:
            run = rng.randint(3, 9)
            depth = y / height
            # Cooler near the foot, brighter near the lava
            shade = min(3, max(0, int(3.4 - depth * 3 + rng.uniform(-0.9, 0.9))))
            color = CRUST if rng.random() < 0.16 * (1 - depth) else HOT[shade]
            for yy in range(y, min(height, y + run)):
                px[x, yy] = (*color, 255)
                px[x + 1, yy] = (*color, 255)
            y += run
    return side


def main():
    with open(MODEL, encoding="utf-8") as f:
        model = json.load(f)
    if any(e["name"] == "stem" for e in model["elements"]):
        raise SystemExit("the model already has its stem")

    width, height = 2 * HALF, STEM_HEIGHT
    side = paint(width, height)
    texture = model["textures"][0]
    head, data = texture["source"].split(",")
    skin = Image.open(io.BytesIO(base64.b64decode(data))).convert("RGBA")
    if skin.crop((U, V, U + width, V + height)).getbbox():
        raise SystemExit("the stem's texture space is taken")
    skin.paste(side, (U, V))
    out = io.BytesIO()
    skin.save(out, "PNG")
    texture["source"] = head + "," + base64.b64encode(out.getvalue()).decode()

    mask = Image.open(EMISSIVE).convert("RGBA")
    glow = side.copy()
    gp = glow.load()
    for y in range(height):
        for x in range(width):
            if gp[x, y][:3] == CRUST:
                gp[x, y] = (0, 0, 0, 255)
    mask.paste(glow, (U, V))
    mask.save(EMISSIVE)

    lump = next(e for e in model["elements"] if e["name"] == "base_lump_r")
    stem = json.loads(json.dumps(lump))
    stem["name"] = "stem"
    stem["uuid"] = str(uuid.UUID(int=random.Random(11).getrandbits(128)))
    stem["from"] = [-HALF, TOP - STEM_HEIGHT, -HALF]
    stem["to"] = [HALF, TOP, HALF]
    stem["origin"] = [0, TOP, 0]
    rect = [U, V, U + width, V + height]
    for name, face in stem["faces"].items():
        if name in ("up", "down"):
            face["uv"], face["texture"] = [0, 0, 0, 0], None
        else:
            face["uv"], face["texture"] = list(rect), 0
    model["elements"].append(stem)

    base = next(g["uuid"] for g in model["groups"] if g["name"] == "Base")

    def attach(nodes):
        for node in nodes:
            if not isinstance(node, dict):
                continue
            if node.get("uuid") == base:
                node["children"].append(stem["uuid"])
                return True
            if attach(node.get("children", [])):
                return True
        return False

    if not attach(model["outliner"]):
        raise SystemExit("no Base group in the outliner")
    with open(MODEL, "wb") as f:
        f.write(json.dumps(model, separators=(",", ":"), ensure_ascii=False).encode("utf-8"))
    print("added the stem")


main()
