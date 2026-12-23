"""Builds the Magma Elemental's foot: the mass of melt its skirt runs down into, from the skirt's rim to the lava.

The body stands StandRise blocks over the lava it rises from (the arena's deck hangs that high). Under the skirt's
three authored tiers (base_3, base_2, base_1) this adds three more of the same kind (foot_1..3): each a square frustum
that starts just inside the rim above it and widens on down, a little turned and tilted so their corners do not line
up, the last one widest where the lava cuts it (48 px under the model's origin). Their sides are cut from the skirt's
own painted plates (the tiers' hidden top faces, mirrored to the width needed), in the skin and in the emissive mask
alike, so the palette, the veins, the pixel scale and the glow are the skirt's. It also adds waist_core, a block inside
the joint of waist and skirt, so no gap opens between them when the body leans.

Re-runnable: it replaces what an earlier run (or the old stem) left. Placeholder art (USER_TODO.md). The clips are
untouched (tools/generate-magma-elemental-clips.py owns those).

    python -I tools/build-magma-elemental-foot.py
"""
import base64
import io
import json
import math
import uuid

from PIL import Image

MODEL = "OpenGLTest/assets/models/entity/magma_elemental.bbmodel"
EMISSIVE = "OpenGLTest/assets/textures/entities_emissive/magma_elemental.png"
NAMESPACE = uuid.UUID("0b6d2f3c-5a57-4e0e-8a53-0f2f3b1c9d10")
OWN = ("stem", "foot_1", "foot_2", "foot_3", "waist_core")
FREE = (48, 190, 512, 256)          # the skin's free corner this script owns
MOLTEN = (92, 0, 144, 52)           # base_1's top face: bright plates and veins
CRUSTED = (0, 44, 56, 92)           # the skirt's darker patch: plates of rock in the melt
# Each tier: top y, bottom y, half width at the top and at the bottom, (pitch, yaw, roll), its source and its row
TIERS = [
    (-8, -22, 29.5, 36, (0, 0, 2), MOLTEN, 196),
    (-22, -36, 34, 41, (-2.5, 11, 0), MOLTEN, 212),
    (-36, -54, 39, 47, (1.5, -8, -2), CRUSTED, 229),
]
CORE = ([-13, 12, -11], [13, 24, 11])   # inside waist_1's foot and base_3's top
CORE_UV = [81, 133, 107, 145]           # a piece of base_3's side


def strip(image, source, width, height, turn):
    """A width x height piece of the source patch, continued by its mirror image, from a different spot each turn."""
    patch = image.crop(source)
    both = Image.new("RGBA", (patch.width * 2, patch.height))
    both.paste(patch, (0, 0))
    both.paste(patch.transpose(Image.FLIP_LEFT_RIGHT), (patch.width, 0))
    left = (turn * 13) % (both.width - width + 1)
    top = (turn * 7) % (both.height - height + 1)
    return both.crop((left, top, left + width, top + height))


def main():
    with open(MODEL, encoding="utf-8") as f:
        model = json.load(f)
    gone = {e["uuid"] for e in model["elements"] if e["name"] in OWN}
    model["elements"] = [e for e in model["elements"] if e["uuid"] not in gone]
    texture = model["textures"][0]
    head, data = texture["source"].split(",")
    skin = Image.open(io.BytesIO(base64.b64decode(data))).convert("RGBA")
    mask = Image.open(EMISSIVE).convert("RGBA")
    blank = Image.new("RGBA", (FREE[2] - FREE[0], FREE[3] - FREE[1]))
    skin.paste(blank, FREE[:2])
    mask.paste(blank, FREE[:2])

    tier = next(e for e in model["elements"] if e["name"] == "base_1")
    lump = next(e for e in model["elements"] if e["name"] == "base_lump_r")
    added = []
    for index, (top, bottom, narrow, wide, rotation, source, row) in enumerate(TIERS):
        piece = json.loads(json.dumps(tier))
        piece["name"] = f"foot_{index + 1}"
        piece["uuid"] = str(uuid.uuid5(NAMESPACE, piece["name"]))
        middle = (top + bottom) / 2
        piece["origin"] = [0, middle, 0]
        piece["rotation"] = list(rotation)
        half = (top - bottom) / 2
        signs = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
        for corner, (x, z) in enumerate(signs):
            piece["vertices"][str(corner)] = [x * wide, -half, z * wide]
            piece["vertices"][str(corner + 4)] = [x * narrow, half, z * narrow]
        width = round(2 * wide)
        height = round(math.hypot(top - bottom, wide - narrow))
        side = 0
        for face in piece["faces"].values():
            keys = face["vertices"]
            if all(int(k) >= 4 for k in keys):
                continue                                  # the top keeps base_1's plates; the next tier up hides it
            if all(int(k) < 4 for k in keys):
                continue                                  # the underside is never seen
            u, v = FREE[0] + 8 + side * width, row
            turn = index * 4 + side
            skin.paste(strip(skin, source, width, height, turn), (u, v))
            mask.paste(strip(mask, source, width, height, turn), (u, v))
            low_a, high_a, high_b, low_b = keys
            face["uv"] = {low_a: [u, v + height], high_a: [u, v], high_b: [u + width, v], low_b: [u + width, v + height]}
            side += 1
        added.append(piece)

    core = json.loads(json.dumps(lump))
    core["name"] = "waist_core"
    core["uuid"] = str(uuid.uuid5(NAMESPACE, core["name"]))
    core["from"], core["to"] = CORE
    core["origin"] = [0, CORE[0][1], 0]
    for name, face in core["faces"].items():
        if name in ("up", "down"):
            face["uv"], face["texture"] = [0, 0, 0, 0], None
        else:
            narrow = 2 if name in ("east", "west") else 0
            face["uv"], face["texture"] = [CORE_UV[0] + narrow, CORE_UV[1], CORE_UV[2] - narrow, CORE_UV[3]], 0
    added.append(core)
    model["elements"].extend(added)

    out = io.BytesIO()
    skin.save(out, "PNG")
    texture["source"] = head + "," + base64.b64encode(out.getvalue()).decode()
    mask.save(EMISSIVE)

    base = next(g["uuid"] for g in model["groups"] if g["name"] == "Base")

    def attach(nodes):
        for node in nodes:
            if not isinstance(node, dict):
                continue
            node["children"] = [c for c in node.get("children", []) if isinstance(c, dict) or c not in gone]
            if node.get("uuid") == base:
                node["children"].extend(e["uuid"] for e in added)
                return True
            if attach(node["children"]):
                return True
        return False

    if not attach(model["outliner"]):
        raise SystemExit("no Base group in the outliner")
    with open(MODEL, "wb") as f:
        f.write(json.dumps(model, separators=(",", ":"), ensure_ascii=False).encode("utf-8"))
    print("built the foot:", ", ".join(e["name"] for e in added))


main()
