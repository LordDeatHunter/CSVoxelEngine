"""Deterministic generator of the fishing rod's held model, the bobber's model and the rod's sprite (placeholder art).

Writes, under OpenGLTest/assets:
  models/item/fishing_rod.bbmodel + fishing_rod.png        the rod in the hand, thrown and dropped (Item.HeldModel)
  models/item/fishing_bobber.bbmodel + fishing_bobber.png  the cast lure floating on the water (FishingPasses)
  textures/items/fishing_rod.png                           the inventory icon

The UV, PNG and JSON machinery is the hell mobs' generator's (tools/generate-hell-mob-models.py), loaded from that
file: no randomness and no image library, so re-running reproduces every file byte for byte. Run from the repo root:
    python -I tools/generate-fishing-art.py           (writes the five files)
    python -I tools/generate-fishing-art.py --check   (exit 1 if any file differs)

Held-model contract (Content/Models/HeldModel.cs): authored upright, tip toward +Y, centered on the origin, 16 px to
the block, every cube unrotated inside one group. The rod's tip (its highest cube top) is where the line leaves it
(RodProfile.Tip). The bobber floats with y = 0 on the water line: its red belly under it, the white cap and the
antenna above.
"""
import importlib.util
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))


def _load(name, file):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, file))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


hell = _load("hell_mobs", "generate-hell-mob-models.py")
hash2, clamp = hell.hash2, hell.clamp

MODEL_DIR = os.path.join(hell.ROOT, "OpenGLTest", "assets", "models", "item")

# ---- palettes (each ramp dark to light, 4-6 shades that read apart) -----------------------------------

CORK = [(112, 76, 44), (146, 102, 60), (178, 132, 82), (206, 164, 108), (228, 196, 142)]
BLANK = [(52, 32, 22), (76, 48, 30), (104, 68, 40), (134, 92, 56), (162, 118, 74)]
CANE = [(96, 74, 38), (128, 100, 52), (160, 128, 70), (190, 158, 94), (214, 186, 124)]
METAL = [(54, 58, 64), (88, 94, 102), (128, 134, 142), (170, 176, 182), (210, 214, 218)]
WRAP = [(70, 20, 22), (110, 30, 30), (150, 44, 40), (186, 70, 58)]
BOB_RED = [(104, 18, 20), (150, 28, 28), (196, 44, 38), (228, 78, 62), (246, 122, 100)]
BOB_WHITE = [(150, 150, 146), (192, 192, 186), (222, 222, 216), (242, 242, 238), (252, 252, 250)]
LINE = (226, 224, 214)


def ramp(colors, face, x, y, w, h, seed):
    """A lit cylinder look on a square rod: lighter on the top and the left side, a fine speckle, darker ends."""
    light = {"up": 3, "west": 2, "north": 2, "south": 1, "east": 1, "down": 0}[face]
    jitter = hash2(x, y, seed) % 3 - 1
    edge = -1 if face not in ("up", "down") and (x == 0 or x == w - 1) and w > 1 else 0
    return colors[max(0, min(len(colors) - 1, light + jitter + edge))]


def material(colors, seed):
    def paint(face, x, y, w, h, ax, ay):
        return ramp(colors, face, x, y, w, h, seed)
    return paint


def banded(colors, band, seed, every):
    """A rod wound with thread: a band row every few texels down the length."""
    def paint(face, x, y, w, h, ax, ay):
        if face not in ("up", "down") and y % every == 0:
            return ramp(band, face, x, y, w, h, seed + 1)
        return ramp(colors, face, x, y, w, h, seed)
    return paint


def cork(face, x, y, w, h, ax, ay):
    """Cork rings: a darker seam every third row and pitted speckles."""
    base = ramp(CORK, face, x, y, w, h, 61)
    if face not in ("up", "down") and y % 3 == 2:
        return CORK[max(0, CORK.index(base) - 2)]
    if hash2(x, y, 62) % 7 == 0:
        return CORK[0]
    return base


ROD = {
    "name": "fishing_rod",
    "uuid": 0xF1,
    "skin": 64,
    "group": "Rod",
    "cubes": [
        ("butt", (-1.5, -18, -1.5), (1.5, -16, 1.5), material(METAL, 50)),
        ("grip", (-1, -16, -1), (1, -7, 1), cork),
        ("seat", (-1.25, -7, -1.25), (1.25, -5, 1.25), material(METAL, 51)),
        ("reel_foot", (-2, -14, -0.5), (-1, -12, 0.5), material(METAL, 52)),
        ("reel", (-5, -15, -1.5), (-2, -11, 1.5), material(METAL, 53)),
        ("reel_spool", (-4.5, -14.5, -2), (-2.5, -11.5, 2), banded(METAL, WRAP, 54, 2)),
        ("reel_handle", (-4, -13.5, 2), (-3, -12.5, 4), material(BLANK, 55)),
        ("blank_low", (-0.75, -5, -0.75), (0.75, 6, 0.75), banded(BLANK, WRAP, 56, 4)),
        ("blank_high", (-0.5, 6, -0.5), (0.5, 17, 0.5), banded(CANE, WRAP, 57, 5)),
        ("guide_low", (-2, -2, -0.5), (-0.75, -1, 0.5), material(METAL, 58)),
        ("guide_mid", (-1.75, 7, -0.25), (-0.5, 8, 0.25), material(METAL, 59)),
        ("guide_high", (-1.5, 13, -0.25), (-0.5, 14, 0.25), material(METAL, 60)),
        ("tip", (-0.5, 17, -0.5), (0.5, 18, 0.5), material(METAL, 63)),
    ],
}


def bobber_cap(face, x, y, w, h, ax, ay):
    return ramp(BOB_WHITE, face, x, y, w, h, 71)


BOBBER = {
    "name": "fishing_bobber",
    "uuid": 0xF2,
    "skin": 32,
    "group": "Bobber",
    "cubes": [
        ("keel", (-1, -3, -1), (1, -2, 1), material(BOB_RED, 70)),
        ("belly", (-2, -2, -2), (2, 0.5, 2), material(BOB_RED, 72)),
        ("cap", (-1.5, 0.5, -1.5), (1.5, 2, 1.5), bobber_cap),
        ("antenna", (-0.5, 2, -0.5), (0.5, 4.5, 0.5), material(BOB_RED, 73)),
    ],
}


def cubes_rig(rig):
    """The hell generator's rig shape for a one-group held model: (name, group, from, to, paint) cubes."""
    return {
        "name": rig["name"],
        "uuid": rig["uuid"],
        "skin": rig["skin"],
        "origins": {rig["group"]: (0, 0, 0)},
        "cubes": [(name, rig["group"], frm, to, paint) for name, frm, to, paint in rig["cubes"]],
    }


def project(rig):
    flat = cubes_rig(rig)
    places = hell.pack(flat)
    return {
        "meta": {"format_version": "4.0", "model_format": "free", "box_uv": False},
        "name": rig["name"],
        "resolution": {"width": rig["skin"], "height": rig["skin"]},
        "textures": [{
            "id": "0",
            "name": rig["name"] + ".png",
            "source": rig["name"] + ".png",
            "width": rig["skin"],
            "height": rig["skin"],
            "uv_width": rig["skin"],
            "uv_height": rig["skin"],
            "particle": False,
            "use_as_default": False,
            "render_mode": "default",
        }],
        "elements": [hell.element(flat, i, c, places) for i, c in enumerate(flat["cubes"])],
        "outliner": [{
            "name": rig["group"],
            "origin": [0, 0, 0],
            "color": 0,
            "uuid": hell.uuid(flat, 0x100),
            "export": True,
            "mirror_uv": False,
            "isOpen": True,
            "locked": False,
            "visibility": True,
            "autouv": 0,
            "rotation": [0, 0, 0],
            "children": [hell.uuid(flat, i + 1) for i in range(len(flat["cubes"]))],
        }],
        "animations": [],
    }


# ---- the inventory icon: a rod rising from the bottom-left corner, its line hanging to a bobber ----------

ICON = 32


def icon_texel(x, y):
    # The rod runs along the diagonal from (3, 28) to (27, 4); u is how far along it a texel lies (0 butt .. 1 tip)
    # and d its distance across, in texels
    u = ((x - 3) + (28 - y)) / 48.0
    d = ((x - 3) - (28 - y)) / 2.0
    on_rod = 0.0 <= u <= 1.0
    width = 1.6 if u < 0.32 else (1.1 if u < 0.62 else 0.7)
    if on_rod and abs(d) <= width:
        shade = 1 if d > 0.3 else (3 if d < -0.3 else 2)
        if u < 0.06:
            return METAL[shade] + (255,)
        if u < 0.3:
            ring = int(u * 48) % 3 == 2
            return CORK[max(0, shade - (2 if ring else 0))] + (255,)
        if u < 0.34:
            return METAL[shade + 1] + (255,)
        colors = BLANK if u < 0.62 else CANE
        wrap = int(u * 48) % 5 == 0
        return (WRAP[shade] if wrap else colors[shade + 1]) + (255,)
    # The reel under the grip: a small disc below the rod
    rx, ry = x - 7, y - 25
    if rx * rx + ry * ry <= 5:
        edge = rx * rx + ry * ry >= 4
        return (METAL[1] if edge else METAL[3 if rx + ry < 0 else 2]) + (255,)
    # The line drops straight down from the tip to the bobber
    if x == 27 and 5 <= y <= 18:
        return LINE + (255,)
    # The bobber: white cap over a red belly
    bx, by = x - 27, y - 21
    if abs(bx) <= 2 and -2 <= by <= 3:
        if by < 0:
            return BOB_WHITE[3 if bx < 1 else 1] + (255,)
        if abs(bx) == 2 and by == 3:
            return (0, 0, 0, 0)
        return BOB_RED[3 if bx < 0 else (2 if bx < 2 else 1)] + (255,)
    if x == 27 and y == 18:
        return BOB_RED[2] + (255,)
    return (0, 0, 0, 0)


def outputs():
    files = []
    for rig in (ROD, BOBBER):
        text = hell.inline_number_arrays(json.dumps(project(rig), indent=4)) + "\n"
        files.append((os.path.join(MODEL_DIR, rig["name"] + ".bbmodel"), text.encode("utf-8"), True))
        files.append((os.path.join(MODEL_DIR, rig["name"] + ".png"), hell.skin(cubes_rig(rig)), False))
    files.append((os.path.join(hell.ITEM_DIR, "fishing_rod.png"), hell.png_bytes(ICON, icon_texel), False))
    return files


if __name__ == "__main__":
    hell.main(outputs)
