"""Generate the art of the fossils that is no model, 32x32, under OpenGLTest/assets/textures:

    items/<part>.png     every fossil part, seen from its own group of the skeleton (models/entity/<dinosaur>_skeleton.bbmodel,
                         generate-fossil-models.py: run that first), without its stand, on four small ramps of old bone
    items/bone_meal.png  a heap of ground bone
    blocks/old_bone.png, blocks/fossil.png    the giant bones in the rock, and the cell of them a part is broken out of
    blocks/pedestal_brass.png                 the plate of the museum pedestals

Run python -I tools/generate-fossil-sprites.py from the repository root.
"""
import base64
import io
import json
import math
import re
from pathlib import Path

from PIL import Image

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"
SIZE = 32
FINE = 6


def ramp(text):
    return [tuple(int(c[i:i + 2], 16) for i in (0, 2, 4)) for c in text.split()]


# Dark to light, the first of each its outline: tan, pale gray, ochre and umber bone
BONES = {
    "raptor": ramp("4a3524 775a3d 9c7b55 bd9c70 d6ba8e e8d3ad"),
    "pterodactyl": ramp("45413a 6e685d 928b7c b3ac9a cec8b5 e3decd"),
    "triceratops": ramp("4f3516 80592a a67a3e c59a57 dab677 ead09a"),
    "trex": ramp("38241c 5f4032 835d47 a67e61 c4a080 dcc09f"),
}
OLD_BONE = ramp("4a3827 6b543b 8a7050 a68b66 bfa580 d3bd98")
BRASS = ramp("4d3714 7a5a22 a27c33 c29b48 d9b665 ecd28c")

# How each part is turned to the eye: yaw and pitch in degrees, then a turn of the picture
SIDE = (62, 14, 0)
LONG = (90, 10, 38)
VIEWS = {"skull": (58, 14, 0), "jaw": (50, 32, 0), "horns": (48, 20, 0), "frill": (28, 8, 0), "spine": LONG, "neck": (90, 8, 0), "tail": LONG,
         "ribs": (78, 8, 0), "hips": (62, 12, 0), "left_wing": (-20, 62, 24), "right_wing": (20, 62, -24), "arms": (52, 14, 0), "legs": (56, 14, 0),
         "front_legs": (48, 10, 0), "hind_legs": (48, 10, 0), "left_leg": (-62, 10, 0), "right_leg": (62, 10, 0)}


def noise(x, y, seed):
    h = (x * 374761393 + y * 668265263 + seed * 2147483647) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFF) / 65535


def smooth(x, y, size, seed, wrap=None):
    """Patches about size pixels wide, 0 to 1, repeating every `wrap` pixels when it is given."""
    fx, fy = x / size, y / size
    i, j = math.floor(fx), math.floor(fy)
    u, v = (w * w * (3 - 2 * w) for w in (fx - i, fy - j))
    n = wrap // size if wrap else 1 << 20
    a, b, c, d = (noise((i + k) % n, (j + m) % n, seed) for m in (0, 1) for k in (0, 1))
    return (a * (1 - u) + b * u) * (1 - v) + (c * (1 - u) + d * u) * v


def faces_of(model, part):
    """The faces of a part's group, without its stand, the far row of ribs and every other near one: points with where each lies on the skin."""
    project = json.loads(model.read_text(encoding="utf-8"))
    group = next(g for g in project["outliner"] if any(q["uuid"] == g["uuid"] and q["name"] == part for q in project["groups"]))
    elements = {e["uuid"]: e for e in project["elements"]}
    for child in group["children"]:
        element = elements[child]
        if element["name"].startswith(("stand", "ribL")):
            continue
        if re.fullmatch(r"ribR\d*[13579]", element["name"]):
            continue
        points = {k: [v[i] + element["origin"][i] for i in range(3)] for k, v in element["vertices"].items()}
        for face in element["faces"].values():
            yield [(points[k], face["uv"][k]) for k in face["vertices"]]


def skin_of(model):
    project = json.loads(model.read_text(encoding="utf-8"))
    return Image.open(io.BytesIO(base64.b64decode(project["textures"][0]["source"].split(",")[1]))).convert("RGBA")


def turned(p, view):
    yaw, pitch, roll = (math.radians(a) for a in view)
    x, y, z = p
    # The eye goes round to the animal's right side by yaw, its head to the left of the picture, and up by pitch
    x, z = x * math.cos(yaw) + z * math.sin(yaw), -x * math.sin(yaw) + z * math.cos(yaw)
    y, z = y * math.cos(pitch) + z * math.sin(pitch), -y * math.sin(pitch) + z * math.cos(pitch)
    x, y = x * math.cos(roll) - y * math.sin(roll), x * math.sin(roll) + y * math.cos(roll)
    return x, y, z


def render(faces, skin, view, swatches):
    """The faces from the front of the picture, by a depth buffer at FINE times the size, each pixel then the tone it has on
    average. A hole in the skin is one here too, and the inside seen through it is dark."""
    shapes = [[turned(p, view) for p, _ in face] for face in faces]
    skins = [[uv for _, uv in face] for face in faces]
    xs, ys = [p[0] for s in shapes for p in s], [p[1] for s in shapes for p in s]
    room = (SIZE - 4) * FINE
    scale = room / max(max(xs) - min(xs), max(ys) - min(ys))
    ox, oy = (SIZE * FINE - (max(xs) + min(xs)) * scale) / 2, (SIZE * FINE + (max(ys) + min(ys)) * scale) / 2
    depth, tones = {}, {}
    for shape, uvs in zip(shapes, skins):
        flat = [(p[0] * scale + ox, oy - p[1] * scale, p[2]) for p in shape]
        for k in range(1, len(flat) - 1):
            a, b, c = flat[0], flat[k], flat[k + 1]
            area = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
            if abs(area) < 1e-6:
                continue
            u, v = [shape[k][i] - shape[0][i] for i in range(3)], [shape[k + 1][i] - shape[0][i] for i in range(3)]
            n = [u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]]
            size = math.sqrt(sum(q * q for q in n)) or 1
            inside = n[2] > 0
            n = [q / size * (-1 if inside else 1) for q in n]
            light = -1.3 if inside else 0.62 * n[1] - 0.5 * n[0] - 0.6 * n[2]
            for y in range(max(0, math.floor(min(a[1], b[1], c[1]))), min(SIZE * FINE - 1, math.ceil(max(a[1], b[1], c[1]))) + 1):
                for x in range(max(0, math.floor(min(a[0], b[0], c[0]))), min(SIZE * FINE - 1, math.ceil(max(a[0], b[0], c[0]))) + 1):
                    px, py = x + 0.5, y + 0.5
                    w1 = ((px - a[0]) * (c[1] - a[1]) - (py - a[1]) * (c[0] - a[0])) / area
                    w2 = ((b[0] - a[0]) * (py - a[1]) - (b[1] - a[1]) * (px - a[0])) / area
                    if w1 < -0.01 or w2 < -0.01 or w1 + w2 > 1.01:
                        continue
                    z = a[2] + w1 * (b[2] - a[2]) + w2 * (c[2] - a[2])
                    if z >= depth.get((x, y), 1e9):
                        continue
                    s, t = (uvs[0][i] + w1 * (uvs[k][i] - uvs[0][i]) + w2 * (uvs[k + 1][i] - uvs[0][i]) for i in (0, 1))
                    if skin.getpixel((min(skin.width - 1, max(0, int(s))), min(skin.height - 1, max(0, int(t)))))[3] > 0:
                        depth[x, y], tones[x, y] = z, light
    if not depth:
        raise ValueError("nothing to draw")
    near, far = min(depth.values()), max(depth.values())
    pixels = {}
    for y in range(SIZE):
        for x in range(SIZE):
            own = [(x * FINE + i, y * FINE + j) for i in range(FINE) for j in range(FINE)]
            filled = [q for q in own if q in depth]
            if len(filled) < FINE * FINE * 0.36:
                continue
            tone = sum(tones[q] for q in filled) / len(filled)
            back = (sum(depth[q] for q in filled) / len(filled) - near) / max(1e-6, far - near)
            # What lies behind falls into shade, so near bones stand off far ones
            level = 3.3 + 2.4 * tone - 1.5 * max(0.0, back - 0.35) + (smooth(x, y, 5, 7) - 0.5) * 0.9
            pixels[x, y] = swatches[max(1, min(len(swatches) - 1, round(level)))]
    out = dict(pixels)
    for x, y in pixels:
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            spot = x + dx, y + dy
            if spot not in pixels and 0 <= spot[0] < SIZE and 0 <= spot[1] < SIZE:
                out[spot] = swatches[0]
    return out


def save(pixels, folder, name):
    image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    for (x, y), color in pixels.items():
        image.putpixel((x, y), (*color, 255))
    image.save(ASSETS / "textures" / folder / (name + ".png"))


def bone_meal():
    swatches, pixels = BONES["pterodactyl"], {}
    for x in range(SIZE):
        t = (x + 0.5 - 16) / 13.5
        if abs(t) >= 1:
            continue
        top = 26 - 13.5 * (1 - abs(t) ** 1.5) - 1.2 * math.sin(x * 0.9)
        bottom = 27.5 - 3.0 * t * t
        for y in range(math.ceil(top), math.floor(bottom) + 1):
            down = (y - top) / max(1, bottom - top)
            level = 4.9 - 1.3 * down - 1.2 * max(0, t) + (noise(x, y, 31) > 0.8) * 0.9 - (noise(x, y, 32) > 0.86) * 1.3
            pixels[x, y] = swatches[max(1, min(5, round(level)))]
    out = dict(pixels)
    for x, y in pixels:
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            out.setdefault((x + dx, y + dy), swatches[0])
    return out


def old_bone():
    """Weathered bone: long soft grain, a few pores and cracks. It repeats on every side."""
    pixels = {}
    for y in range(SIZE):
        for x in range(SIZE):
            level = 1.9 + 2.6 * smooth(x, y, 8, 41, SIZE) + 0.9 * (smooth(x, y * 1, 4, 42, SIZE) - 0.5) + (noise(x, y // 4, 43) - 0.5) * 0.9
            pixels[x, y] = OLD_BONE[max(1, min(5, round(level)))]
    # Cracks that wander down it, lit on their right lip
    for start, seed in ((6, 1), (19, 2), (27, 3)):
        x = start
        for y in range(SIZE):
            if noise(y // 3, seed, 44) > 0.3:
                pixels[x % SIZE, y] = OLD_BONE[0]
                pixels[(x + 1) % SIZE, y] = OLD_BONE[4]
            x += (noise(y, seed, 45) > 0.72) - (noise(y, seed, 46) > 0.72)
    return pixels


def fossil():
    """The same bone, darker, with a run of small vertebrae and their ribs curled in it."""
    under = {spot: OLD_BONE[max(0, OLD_BONE.index(color) - 2)] for spot, color in old_bone().items()}
    marks = {}
    for k in range(9):
        a = -2.5 + k * 0.52
        r = 10.4 - k * 0.42
        cx, cy = 16 + math.cos(a) * r, 16 + math.sin(a) * r
        for y in range(SIZE):
            for x in range(SIZE):
                dx, dy = x + 0.5 - cx, y + 0.5 - cy
                along, out = -dx * math.sin(a) + dy * math.cos(a), dx * math.cos(a) + dy * math.sin(a)
                if max(abs(along) / 1.9, abs(out) / 2.4) <= 1:
                    marks[x, y] = OLD_BONE[max(2, min(5, round(4 - 0.5 * dy - 0.3 * dx)))]
                elif abs(along) < 0.62 and -7.2 + 0.3 * k < out < -2.2:
                    marks.setdefault((x, y), OLD_BONE[4 if out > -4.5 else 3])
    out = dict(under)
    for (x, y) in marks:
        for dx, dy in ((0, 1), (1, 0), (1, 1)):
            out[(x + dx) % SIZE, (y + dy) % SIZE] = OLD_BONE[0]
    out.update(marks)
    return out


def brass():
    """Brushed brass: level strokes, two tones apart at most, a dull edge every 16 pixels left to the model."""
    pixels = {}
    for y in range(SIZE):
        for x in range(SIZE):
            level = 3.0 + 1.1 * (noise(x // 7, y, 51) - 0.5) + 0.9 * (smooth(x, y, 8, 52, SIZE) - 0.5) - (noise(x // 3, y, 53) > 0.95)
            pixels[x, y] = BRASS[max(1, min(5, round(level)))]
    return pixels


if __name__ == "__main__":
    for path in sorted((ASSETS / "data" / "fossils").glob("*.json")):
        text = "\n".join(line for line in path.read_text(encoding="utf-8").splitlines() if not line.strip().startswith("//"))
        dinosaur = json.loads(text)
        model = ASSETS / "models" / "entity" / (dinosaur["model"] + ".bbmodel")
        skin = skin_of(model)
        for item in dinosaur["parts"]:
            part = item.removeprefix("item/")
            view = VIEWS[part.removeprefix(path.stem + "_")]
            save(render(list(faces_of(model, part)), skin, view, BONES[path.stem]), "items", part)
    save(bone_meal(), "items", "bone_meal")
    save(old_bone(), "blocks", "old_bone")
    save(fossil(), "blocks", "fossil")
    save(brass(), "blocks", "pedestal_brass")
