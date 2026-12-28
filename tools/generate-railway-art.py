"""Generates the railway's placeholder art: the track piece and minecart models (Blockbench .bbmodel, built from boxes)
with their skins, the rail, minecart and chest minecart item sprites, and the drive and buffer stop block tiles.

Every texture keeps to small fixed palettes with separated ramps (the iron ramp of the metal plate sprites, the oak
planks' wood ramp, a rust ramp and a weathered wood ramp for the old track), no blends and no single white pixels, at
native resolution: block tiles 32x32, item sprites 32x32, skins at two texels per model pixel (32 per block).

Run from the repo root: python tools/generate-railway-art.py
"""
import base64
import io
import json
import os
import random
import uuid

from PIL import Image
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets")


def ramp(text):
    return [tuple(int(c[i:i + 2], 16) for i in (0, 2, 4)) + (255,) for c in text.split()]


IRON = ramp("202020 3c3c3c 4c4c4c 616161 7d7d7d a1a1a1 d2d2d2")
OAK = ramp("583e27 7b5b39 8b6840 9e794c ac8656 b8915e")
RUST = ramp("2a1c16 4a2a1c 6b3a22 8a4b26 a8622f c07a3a")
GRAY_WOOD = ramp("3a3632 524b44 6a6157 7f766a 948a7c")
CLEAR = (0, 0, 0, 0)


# --- Painting helpers ---

def fill(img, x0, y0, x1, y1, color):
    for y in range(y0, y1):
        for x in range(x0, x1):
            img.putpixel((x, y), color)


def planks(img, x0, y0, w, h, pal, seed, along_x):
    """Wood with grain running along the long axis: a mid base, darker grain streaks, a lighter edge, a few knots."""
    rnd = random.Random(seed)
    for y in range(h):
        for x in range(w):
            u, v = (x, y) if along_x else (y, x)
            line = (v * 7 + (u // 9) * 3) % 5
            c = pal[2] if line in (1, 2) else pal[3]
            if (v + rnd.randint(0, 9)) % 6 == 0 and rnd.random() < 0.55:
                c = pal[1]
            img.putpixel((x0 + x, y0 + y), c)
    # The lit top edge and the shaded bottom edge of the board
    for u in range(w if along_x else h):
        for v_edge, c in ((0, pal[4]), ((h if along_x else w) - 1, pal[0])):
            px, py = (u, v_edge) if along_x else (v_edge, u)
            img.putpixel((x0 + px, y0 + py), c)
    for _ in range(max(1, w * h // 160)):
        kx, ky = x0 + rnd.randint(1, w - 3), y0 + rnd.randint(1, h - 3)
        img.putpixel((kx, ky), pal[0])
        img.putpixel((kx + 1, ky), pal[1])


def metal(img, x0, y0, w, h, pal, seed, light_top=True, rust=None):
    """Rolled iron: a mid body with a lit band on top, a shaded base, sparse pits (and rust flecks when given)."""
    rnd = random.Random(seed)
    for y in range(h):
        for x in range(w):
            t = y / max(1, h - 1)
            c = pal[5] if (light_top and y == 0) else pal[4] if t < 0.35 else pal[3] if t < 0.8 else pal[2]
            if rnd.random() < 0.06:
                c = pal[2]
            if rust and rnd.random() < 0.18:
                c = rust[rnd.randint(2, 4)]
            img.putpixel((x0 + x, y0 + y), c)


def panel(img, x0, y0, w, h, pal, seed):
    """A riveted iron plate: a dark frame, a mid face with faint hammer marks, rivets as a lit pixel over a dark one."""
    rnd = random.Random(seed)
    for y in range(h):
        for x in range(w):
            edge = x in (0, w - 1) or y in (0, h - 1)
            inner = x in (1, w - 2) or y in (1, h - 2)
            c = pal[1] if edge else pal[2] if inner else pal[3]
            if not edge and not inner and rnd.random() < 0.08:
                c = pal[4]
            img.putpixel((x0 + x, y0 + y), c)
    for x in range(3, w - 3, 6):
        for y in (3, h - 4):
            img.putpixel((x0 + x, y0 + y), pal[5])
            img.putpixel((x0 + x, y0 + y + 1), pal[1])


# --- Blockbench writer ---

FACES = ("north", "east", "south", "west", "up", "down")


def face_size(frm, to, face):
    dx, dy, dz = (to[i] - frm[i] for i in range(3))
    return {"north": (dx, dy), "south": (dx, dy), "east": (dz, dy), "west": (dz, dy), "up": (dx, dz), "down": (dx, dz)}[face]


def box(name, frm, to, regions):
    """One cube; regions maps a face (or '*') to a uv rect (u0, v0, u1, v1) in model units it is cut from."""
    faces = {}
    for face in FACES:
        u0, v0, u1, v1 = regions.get(face, regions["*"])
        w, h = face_size(frm, to, face)
        faces[face] = {"uv": [u0, v0, min(u1, u0 + w), min(v1, v0 + h)], "texture": 0}
    return {"name": name, "box_uv": False, "from": list(frm), "to": list(to), "origin": [0, 0, 0], "faces": faces,
            "uuid": str(uuid.uuid4())}


def bbmodel(name, groups, resolution, skin_png):
    elements, outliner = [], []
    for group, cubes in groups:
        elements += cubes
        outliner.append({"name": group, "origin": [0, 0, 0], "uuid": str(uuid.uuid4()),
                         "children": [c["uuid"] for c in cubes]})
    buffer = io.BytesIO()
    skin_png.save(buffer, "PNG")
    source = "data:image/png;base64," + base64.b64encode(buffer.getvalue()).decode()
    return {"meta": {"format_version": "4.10", "model_format": "free", "box_uv": False}, "name": name,
            "resolution": {"width": resolution[0], "height": resolution[1]}, "elements": elements, "outliner": outliner,
            "textures": [{"name": name + ".png", "id": "0", "source": source}], "animations": []}


def save(img, *parts):
    path = os.path.join(ROOT, *parts)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    img.save(path)
    print("wrote", path)


def save_json(data, *parts):
    path = os.path.join(ROOT, *parts)
    with open(path, "w", newline="\n") as f:
        json.dump(data, f, indent=1)
    print("wrote", path)


# --- The track piece: half a block of track along +X, one sleeper and two rails, its bed at y 0 ---
# Skin 32x32 model units at two texels each (64x64): the sleeper's wood at (0,0)-(14,14), the rail iron at (16,0)-(32,8).

def track_skin(wood, iron, rust, seed):
    img = Image.new("RGBA", (64, 64), CLEAR)
    planks(img, 0, 0, 28, 28, wood, seed, along_x=False)
    metal(img, 32, 0, 32, 16, iron, seed + 1, rust=rust)
    return img


SLEEPER = {"*": (0, 0, 14, 14)}
RAIL = {"*": (16, 0, 32, 8)}
GAUGE = 4.5  # rail center off the middle, in model pixels


def track_piece():
    cubes = [box("sleeper", (-2, 0, -7), (2, 1.5, 7), SLEEPER)]
    for side, z in (("rail_left", -GAUGE), ("rail_right", GAUGE)):
        cubes.append(box(side, (-4, 1.5, z - 0.75), (4, 3.5, z + 0.75), RAIL))
    return [("Piece", cubes)]


# --- The minecart: a riveted iron tub on four wheels, its bed (between the rails) at y 0, front toward +X ---
# Skin 64x64 model units at two texels each (128x128): plate (0,0)-(40,28), wheel (40,0)-(48,8), chest wood (40,8)-(64,32),
# chest band (40,32)-(64,36).

def cart_skin():
    img = Image.new("RGBA", (128, 128), CLEAR)
    panel(img, 0, 0, 80, 56, IRON, 11)
    fill(img, 80, 0, 96, 16, IRON[1])
    fill(img, 82, 2, 94, 14, IRON[2])
    fill(img, 86, 6, 90, 10, IRON[4])
    planks(img, 80, 16, 48, 48, OAK, 12, along_x=True)
    metal(img, 80, 64, 48, 8, IRON, 13)
    return img


PLATE = {"*": (0, 0, 40, 28)}
WHEEL = {"*": (40, 0, 48, 8)}
CHEST = {"*": (40, 8, 64, 32)}
BAND = {"*": (40, 32, 64, 36)}


def minecart():
    body = [
        box("floor", (-9, 4, -6.5), (9, 5, 6.5), PLATE),
        box("front", (8, 5, -6.5), (9, 13, 6.5), PLATE),
        box("back", (-9, 5, -6.5), (-8, 13, 6.5), PLATE),
        box("left", (-8, 5, -6.5), (8, 13, -5.5), PLATE),
        box("right", (-8, 5, 5.5), (8, 13, 6.5), PLATE),
    ]
    wheels = []
    for x in (-5.5, 5.5):
        for z in (-GAUGE, GAUGE):
            wheels.append(box("wheel", (x - 2, 1.5, z - 0.5), (x + 2, 5.5, z + 0.5), WHEEL))
    chest = [
        box("chest", (-6, 5, -4.5), (6, 14, 4.5), CHEST),
        box("band", (-6.2, 10, -4.7), (6.2, 11, 4.7), BAND),
    ]
    return [("Body", body), ("Wheels", wheels), ("Chest", chest)]


# --- Item sprites (32x32) ---

def rail_sprite():
    """Two short rails on three sleepers, seen from above at an angle."""
    img = Image.new("RGBA", (32, 32), CLEAR)
    for i, y in enumerate((7, 15, 23)):
        planks(img, 4, y, 24, 4, OAK, 20 + i, along_x=True)
    for x in (9, 20):
        fill(img, x, 3, x + 3, 29, IRON[3])
        fill(img, x, 3, x + 1, 29, IRON[5])
        fill(img, x + 2, 3, x + 3, 29, IRON[1])
        img.putpixel((x + 1, 3), IRON[6])
    return img


def cart_sprite(with_chest):
    img = Image.new("RGBA", (32, 32), CLEAR)
    top = 10 if not with_chest else 13
    if with_chest:
        planks(img, 9, 5, 14, 9, OAK, 31, along_x=True)
        fill(img, 9, 8, 23, 9, IRON[2])
        fill(img, 15, 9, 17, 11, IRON[5])
    fill(img, 4, top, 28, top + 13, IRON[2])
    fill(img, 5, top + 1, 27, top + 12, IRON[3])
    fill(img, 5, top + 1, 27, top + 2, IRON[5])
    fill(img, 4, top, 28, top + 1, IRON[1])
    for x in range(7, 26, 6):
        img.putpixel((x, top + 4), IRON[5])
        img.putpixel((x, top + 5), IRON[1])
    for x in (8, 21):
        fill(img, x, top + 12, x + 4, top + 16, IRON[1])
        fill(img, x + 1, top + 13, x + 3, top + 15, IRON[4])
    return img


# --- Block tiles (32x32) ---

def drive_tiles():
    """The track drive: a wooden casing with an iron roller on top and an arrow plate on its sides."""
    side = Image.new("RGBA", (32, 32), CLEAR)
    planks(side, 0, 0, 32, 32, OAK, 41, along_x=True)
    fill(side, 0, 0, 32, 3, IRON[2])
    fill(side, 0, 0, 32, 1, IRON[4])
    for x in range(10, 22):
        h = 22 - abs(x - 16) * 2 if x != 16 else 22
        fill(side, x, 10, x + 1, max(11, h), IRON[3])
    fill(side, 10, 10, 22, 11, IRON[5])
    top = Image.new("RGBA", (32, 32), CLEAR)
    planks(top, 0, 0, 32, 32, OAK, 42, along_x=False)
    for y in range(6, 26):
        for x in range(4, 28):
            top.putpixel((x, y), IRON[4] if (x + y) % 4 else IRON[3])
    fill(top, 4, 6, 28, 7, IRON[5])
    fill(top, 4, 25, 28, 26, IRON[1])
    for x in range(8, 25, 4):
        fill(top, x, 7, x + 1, 25, IRON[2])
    return side, top


def buffer_tiles():
    """The buffer stop: a timber frame with a red-and-iron buffer beam."""
    side = Image.new("RGBA", (32, 32), CLEAR)
    planks(side, 0, 0, 32, 32, OAK, 51, along_x=True)
    red = ramp("4a1414 6e1d1a 8f2a22 b03a2a")
    for y in range(8, 20):
        for x in range(2, 30):
            stripe = ((x + y) // 5) % 2
            side.putpixel((x, y), red[2] if stripe else IRON[5])
    fill(side, 2, 8, 30, 9, red[3])
    fill(side, 2, 19, 30, 20, red[0])
    for x in (7, 24):
        fill(side, x - 2, 10, x + 2, 18, IRON[2])
        fill(side, x - 1, 11, x + 1, 17, IRON[4])
    top = Image.new("RGBA", (32, 32), CLEAR)
    planks(top, 0, 0, 32, 32, OAK, 52, along_x=True)
    return side, top


def main():
    save(track_skin(OAK, IRON, None, 1), "textures", "railway", "track_new.png")
    save(track_skin(GRAY_WOOD, RUST, RUST, 2), "textures", "railway", "track_old.png")
    save_json(bbmodel("track_piece", track_piece(), (32, 32), track_skin(OAK, IRON, None, 1)),
              "models", "railway", "track_piece.bbmodel")
    skin = cart_skin()
    save(skin, "textures", "railway", "minecart.png")
    save_json(bbmodel("minecart", minecart(), (64, 64), skin), "models", "railway", "minecart.bbmodel")
    save(rail_sprite(), "textures", "items", "rail.png")
    save(cart_sprite(False), "textures", "items", "minecart.png")
    save(cart_sprite(True), "textures", "items", "chest_minecart.png")
    side, top = drive_tiles()
    save(side, "textures", "blocks", "track_drive_side.png")
    save(top, "textures", "blocks", "track_drive_top.png")
    side, top = buffer_tiles()
    save(side, "textures", "blocks", "buffer_stop_side.png")
    save(top, "textures", "blocks", "buffer_stop_top.png")


if __name__ == "__main__":
    main()
