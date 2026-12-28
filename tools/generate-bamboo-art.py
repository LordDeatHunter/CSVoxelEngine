"""Draws the bamboo groves' tiles and writes the culm's models.

Writes assets/textures/blocks/plants/{bamboo_stalk,bamboo_leaves,bamboo_crown}.png, soil/{bamboo_litter,
bamboo_litter_side}.png and models/block/bamboo_<form>_<place>.json, and prints the "stages" and "stageHitboxes" of
assets/data/blocks/plants/bamboo.json, whose stages are the three forms (bare, leafy, crown) times the five places a
culm can stand in its cell (BambooStamp).

    python tools/generate-bamboo-art.py
"""
import json
import math
import random
from pathlib import Path

from PIL import Image

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"
TILES = ASSETS / "textures" / "blocks"
SIZE = 32


def ramp(swatches):
    return [tuple(bytes.fromhex(s)) + (255,) for s in swatches.split()]


# Dark to light: shadows lean blue, lights lean yellow. The older culms are a drier, yellower green
CULM = ramp("1f4a2c 2f6a33 45873a 65a445 8fc257 c3dd84")
OLD = ramp("3a4a22 566a2a 77883a 9ba64a bfc263 e2dc92")
LEAF = ramp("163b2a 23572f 357835 529a3b 7fba48 b3d766")
STRAW = ramp("3f3320 5c4a2a 7d6638 a2874c c6ac68 e2cf93")
DIRT = ramp("513c26 5b4630 644d31 705838 7a613e")

# ==== the culm: four strips of eight texels, a face of the stalk each crops one ===========================

# (swatches, the rows of its joints). A joint is a pale raised ring over a dark groove
STRIPS = [(CULM, (9,)), (CULM, (22,)), (OLD, (14,)), (CULM, (5, 21))]
ROUND = (1, 3, 4, 4, 3, 3, 2, 1)


def stalk():
    image = Image.new("RGBA", (SIZE, SIZE))
    rng = random.Random(4)
    for strip, (swatches, joints) in enumerate(STRIPS):
        streaks = {(x, y + n) for x, y, long in ((rng.randrange(1, 7), rng.randrange(SIZE), rng.randrange(3, 8)) for _ in range(9))
                   for n in range(long)}
        for y in range(SIZE):
            # How far the row lies under the nearest joint above it: a culm is paler just under a joint
            under = min((y - joint) % SIZE for joint in joints)
            for x in range(8):
                tone = ROUND[x]
                if under == 0:
                    tone += 1
                elif under == 1:
                    tone = max(0, tone - 2)
                elif under <= 3:
                    tone += x in (2, 3)
                elif (x, y) in streaks:
                    tone -= 1
                if under == SIZE - 1 or (len(joints) == 2 and under == 15):
                    tone -= 1
                image.putpixel((strip * 8 + x, y), swatches[max(0, min(5, tone))])
    return image


# ==== leaves =============================================================================================

def leaf(image, x, y, angle, length, tone, width=1.7):
    """One hanging blade from its stem to its point: light along the upper edge, dark under the midrib."""
    dx, dy = math.cos(angle), math.sin(angle)
    for step in range(int(length * 3)):
        t = step / (length * 3)
        # It droops toward the point
        px, py = x + dx * length * t, y + dy * length * t + 2.2 * t * t
        half = width * math.sin(math.pi * min(1, t * 0.85 + 0.12)) ** 0.8
        reach = int(math.ceil(half))
        for k in range(-reach, reach + 1):
            if abs(k) > half:
                continue
            tx, ty = int(px), int(py + k)
            if 0 <= tx < SIZE and 0 <= ty < SIZE:
                shade = tone + (1 if k < 0 else -1 if k > 0 else 0)
                image.putpixel((tx, ty), LEAF[max(0, min(5, shade))])


def twig(image, x, y, angle, length):
    for step in range(int(length * 2)):
        tx, ty = int(x + math.cos(angle) * step / 2), int(y + math.sin(angle) * step / 2)
        if 0 <= tx < SIZE and 0 <= ty < SIZE:
            image.putpixel((tx, ty), CULM[2 if step % 5 else 1])


def spray(image, rng, x, y, side, length, tone, blades):
    """A twig off the culm with a fan of blades at its end and one along it. side: 1 right, -1 left."""
    lift = -0.45 + rng.uniform(-0.15, 0.2)
    angle = lift if side > 0 else math.pi - lift
    twig(image, x, y, angle, length)
    ex, ey = x + math.cos(angle) * length, y + math.sin(angle) * length
    for n in range(blades):
        spread = -0.35 + 1.25 * n / max(1, blades - 1) + rng.uniform(-0.1, 0.1)
        leaf(image, ex, ey, spread if side > 0 else math.pi - spread, rng.uniform(7, 9.5), tone + (n == 0) - (n == blades - 1))
    mx, my = x + math.cos(angle) * length * 0.5, y + math.sin(angle) * length * 0.5
    leaf(image, mx, my, 0.9 if side > 0 else math.pi - 0.9, 6, tone - 1, 1.3)


def leaves():
    image = Image.new("RGBA", (SIZE, SIZE))
    rng = random.Random(11)
    spray(image, rng, 16, 24, -1, 6, 2, 3)
    spray(image, rng, 16, 19, 1, 6, 3, 3)
    spray(image, rng, 16, 9, -1, 5, 3, 3)
    return image


def crown():
    image = Image.new("RGBA", (SIZE, SIZE))
    rng = random.Random(23)
    # Back to front: the dark inside first, the lit outer sprays over it
    for y, side, length, tone, blades in ((30, 1, 5, 1, 4), (28, -1, 5, 1, 4), (20, 1, 4, 1, 4), (17, -1, 4, 1, 4), (9, 1, 4, 1, 4),
                                          (7, -1, 4, 1, 4), (25, -1, 7, 2, 4), (22, 1, 7, 3, 4), (14, -1, 7, 3, 4),
                                          (11, 1, 7, 2, 4), (5, -1, 6, 3, 4), (4, 1, 6, 3, 3)):
        spray(image, rng, 16, y, side, length, tone, blades)
    # The cut end of a culm, which the stalk's top face crops: a green ring round its hollow. In the crown it is one
    # more knot of green behind the stalk
    for y in range(8):
        for x in range(8):
            edge = min(x, y, 7 - x, 7 - y)
            image.putpixel((12 + x, 12 + y), CULM[(2, 3, 2, 1)[edge]])
    return image


# ==== the floor ==========================================================================================

def blade_on_ground(image, x, y, angle, length, swatches, tone, rows=SIZE):
    """A fallen leaf lying flat, wrapping round the tile's edges, with its shadow under it."""
    dx, dy = math.cos(angle), math.sin(angle)
    cells = []
    for step in range(int(length * 2)):
        t = step / (length * 2)
        px, py = x + dx * length * t, y + dy * length * t
        cells.append((int(px), int(py), t))
        if 0.2 < t < 0.7:
            cells.append((int(px - dy * 1.0), int(py + dx * 1.0), -1))
    for tx, ty, _ in cells:
        if ty + 1 < rows:
            image.putpixel(((tx + 1) % SIZE, (ty + 1) % SIZE), STRAW[0])
    for tx, ty, t in cells:
        if ty < rows:
            image.putpixel((tx % SIZE, ty % SIZE), swatches[max(0, min(5, tone - (t < 0)))])


def litter():
    image = Image.new("RGBA", (SIZE, SIZE), STRAW[1])
    rng = random.Random(7)
    for _ in range(26):
        image.putpixel((rng.randrange(SIZE), rng.randrange(SIZE)), STRAW[0])
    for n in range(74):
        # Mostly dry straw, now and then a leaf that fell green
        green = n % 9 == 5
        blade_on_ground(image, rng.randrange(SIZE), rng.randrange(SIZE), rng.uniform(0, math.tau), rng.uniform(4, 8),
                        LEAF if green else STRAW, rng.choice((2, 2, 3, 3) if green else (2, 2, 3, 3, 3, 4)))
    return image


def litter_side(top):
    dirt = Image.open(TILES / "soil" / "dirt.png").convert("RGBA")
    rng = random.Random(9)
    for x in range(SIZE):
        depth = 4 + rng.choice((0, 0, 1, 1, 2, 3))
        for y in range(depth):
            dirt.putpixel((x, y), top.getpixel((x, y)))
        dirt.putpixel((x, depth), STRAW[0])
    return dirt


# ==== the models =========================================================================================

# The culm's west and north corner in sixteenths, its thickness and the strip it wears
PLACES = [(6, 6, 4, 0), (3, 7, 3, 1), (9, 4, 4, 2), (4, 3, 4, 3), (9, 10, 3, 0)]
FORMS = ["bare", "leafy", "crown"]
NOTE = {
    "bare": "// A length of bamboo culm: four sides and the cut end, which only shows where no bamboo stands on it.",
    "leafy": "// A length of bamboo culm with sprays of leaves on two crossed planes.",
    "crown": "// The leafy top of a bamboo culm: its stalk inside four crossed planes of leaves.",
}


def plane(turn, texture, across=False):
    element = {"from": [0, 0, 8], "to": [16, 16, 8]} if not across else {"from": [8, 0, 0], "to": [8, 16, 16]}
    if turn:
        element["rotation"] = {"origin": [8, 8, 8], "axis": "y", "angle": turn}
    element["shade"] = False
    element["faces"] = {"east" if across else "north": {"uv": [0, 0, 16, 16], "texture": texture}}
    return element


def model(form, place):
    x, z, thick, strip = PLACES[place]
    u = strip * 4
    side = {"uv": [u, 0, u + thick, 16], "texture": "#stalk"}
    culm = {"from": [x, 0, z], "to": [x + thick, 16, z + thick],
            "faces": {**{face: side for face in ("north", "south", "west", "east")},
                      "up": {"uv": [6, 6, 10, 10], "texture": "#crown", "cullface": "up"}}}
    textures = {"particle": "#stalk", "stalk": "bamboo_stalk", "crown": "bamboo_crown"}
    elements = [culm]
    if form == "leafy":
        textures["leaves"] = "bamboo_leaves"
        elements += [plane(45, "#leaves"), plane(-45, "#leaves")]
    if form == "crown":
        elements += [plane(45, "#crown"), plane(-45, "#crown"), plane(0, "#crown"), plane(0, "#crown", across=True)]
    return {"textures": textures, "elements": elements}


def write(path, text):
    path.write_bytes(text.replace("\n", "\r\n").encode())


def main():
    top = litter()
    for folder, name, image in (("plants", "bamboo_stalk", stalk()), ("plants", "bamboo_leaves", leaves()), ("plants", "bamboo_crown", crown()),
                                ("soil", "bamboo_litter", top), ("soil", "bamboo_litter_side", litter_side(top))):
        image.save(TILES / folder / (name + ".png"))
    for form in FORMS:
        for place in range(len(PLACES)):
            body = json.dumps(model(form, place), indent=2)
            write(ASSETS / "models" / "block" / f"bamboo_{form}_{place}.json", "{\n  " + NOTE[form] + body[1:] + "\n")
    print('  "stages": [')
    print(",\n".join("    " + ", ".join(f'"block/bamboo_{form}_{p}"' for p in range(5)) for form in FORMS))
    print('  ],\n  "stageHitboxes": [')
    boxes = ",\n".join("    { \"min\": [%s, 0, %s], \"max\": [%s, 1, %s] }" % tuple(v / 16 for v in (x, z, x + t, z + t))
                       for x, z, t, _ in PLACES)
    print(",\n".join([boxes] * 3))
    print("  ]")


if __name__ == "__main__":
    main()
