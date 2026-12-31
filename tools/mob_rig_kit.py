"""Shared helpers of the yeti, mummy and pharaoh generators (generate-yeti-model.py, generate-mummy-model.py,
generate-pharaoh-model.py) on top of lowpoly_kit.py. Writes nothing by itself.

Shapes: rings of four or eight points to loft into tapered limbs, slabs and horns. Clips: a small builder for the
kit's tracks, a two-bone leg solver that keeps a foot planted while the hips drop, and loops that close on
themselves. Output: the model with its embedded skin, and the emissive mask of the swatches that glow.

Signs (the kit's, the engine's own): +X is the model's right, -Z its front, a positive x rotation raises a hanging
limb forward and leans a torso back, a positive y turns to the model's left, a positive z lifts the right arm out.
"""
import importlib.util
import json
import math
import os
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("lowpoly_kit", HERE / "lowpoly_kit.py")
kit = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(kit)
ramp, hash2 = kit.ramp, kit.hash2


def load(module):
    """A sibling module of the tools folder by its file name without .py."""
    spec = importlib.util.spec_from_file_location(module, HERE / (module + ".py"))
    loaded = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(loaded)
    return loaded


eyelids = load("eyelids")
ASSETS = HERE.parent / "OpenGLTest" / "assets"
ENTITY_MODELS = ASSETS / "models" / "entity"
ENTITY_MASKS = ASSETS / "textures" / "entities_emissive"
DENSITY = 2  # two texels to a model unit, 32 to a block, as the block tiles


# ---- shapes ---------------------------------------------------------------------------------------

def quad(center, hx, hz, lean=(0.0, 0.0)):
    """A level ring of four points round a center, front edge first; lean shifts it without tilting it."""
    x, y, z = center[0] + lean[0], center[1], center[2] + lean[1]
    return [[x - hx, y, z - hz], [x + hx, y, z - hz], [x + hx, y, z + hz], [x - hx, y, z + hz]]


def octagon(center, hx, hz, cut=0.42):
    """A level ring of eight points: a box with its corners cut, for a neck, a staff or a bracelet."""
    x, y, z = center
    cx, cz = hx * cut, hz * cut
    return [[x - hx + cx, y, z - hz], [x + hx - cx, y, z - hz], [x + hx, y, z - hz + cz], [x + hx, y, z + hz - cz],
            [x + hx - cx, y, z + hz], [x - hx + cx, y, z + hz], [x - hx, y, z + hz - cz], [x - hx, y, z - hz + cz]]


def frame(center, along, side, half_side, half_other):
    """A ring of four points across a direction of travel: for a horn or a blade that runs anywhere in space."""
    along = kit.unit(along)
    side = kit.unit(kit.sub(side, [kit.dot(side, along) * c for c in along]))
    other = kit.cross(along, side)
    return [[center[i] + side[i] * a * half_side + other[i] * b * half_other for i in range(3)]
            for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]


def mirrored(points):
    """The same ring on the other side of the body, listed so that its faces still look outward."""
    return [[-p[0], p[1], p[2]] for p in points]


def flip(point):
    return [-point[0], point[1], point[2]]


def grid(t):
    """A texel's place on a lattice fixed to the model, so a pattern runs unbroken from one face to the next:
    across (round the part) and down."""
    if abs(t.ny) > 0.7:
        return math.floor(t.px * DENSITY), math.floor(t.pz * DENSITY)
    across = t.pz if abs(t.nx) > abs(t.nz) else t.px
    return math.floor(across * DENSITY), math.floor(-t.py * DENSITY)


def pick(swatches, tone):
    return swatches[max(0, min(len(swatches) - 1, tone))]


# ---- clips ----------------------------------------------------------------------------------------

class Clip:
    """One animation: keys per bone and channel, timeline events, and the times a blow lands hard."""

    def __init__(self, length, loop=False):
        self.length, self.loop = length, loop
        self.tracks, self.events, self.hard = {}, [], set()

    def keys(self, channel, bone, frames):
        self.tracks.setdefault(bone, {}).setdefault(channel, []).extend(frames)
        return self

    def rot(self, bone, *frames):
        return self.keys("rotation", bone, frames)

    def pos(self, bone, *frames):
        return self.keys("position", bone, frames)

    def scale(self, bone, *frames):
        return self.keys("scale", bone, frames)

    def event(self, time, name, hard=True):
        """A timeline event; a hard one also stops the motion dead at that time."""
        self.events.append((time, name))
        if hard:
            self.hard.add(time)
        return self

    def spec(self):
        return self.length, self.loop, self.tracks, self.events, self.hard


def swing(length, values, make, shift=0.0):
    """Keys of a loop from evenly spaced values that close on themselves; shift starts it part-way round."""
    n = len(values)
    start = round(shift * n) % n
    return [(length * i / n, *make(values[(start + i) % n])) for i in range(n + 1)]


def planted(thigh, shin, drop, slide=0.0):
    """The thigh and shin x angles that keep a foot where it stands while its hip sinks by drop and moves back by
    slide: the knee goes forward."""
    reach = math.hypot(thigh + shin - drop, slide)
    reach = min(reach, thigh + shin - 1e-6)
    knee = math.acos((thigh * thigh + shin * shin - reach * reach) / (2 * thigh * shin))
    hip = math.acos((thigh * thigh + reach * reach - shin * shin) / (2 * thigh * reach))
    tilt = math.atan2(slide, thigh + shin - drop)
    return math.degrees(hip + tilt), -math.degrees(math.pi - knee)


# ---- output ---------------------------------------------------------------------------------------

def save(rig, clips, glow=(), lids=None):
    """Writes models/entity/<name>.bbmodel and, for a skin with glowing swatches, its emissive mask. lids: what
    eyelids.close needs to know of the eyes of a mob that sleeps."""
    specs = {name: clip.spec() for name, clip in clips.items()}
    if os.environ.get("MOB_PREVIEW_ALIASES"):
        # DevStudio plays death and spawn as life-cycle modes with the game's own fall and pop on top; a copy under
        # another name shows the bare clip. Never commit a model written this way.
        specs.update({"x_" + name: specs[name] for name in ("death", "spawn") if name in specs})

    def shut(text):
        project = json.loads(text)
        eyelids.close(project, **lids)
        return json.dumps(project, separators=(",", ":")) + "\n"

    rig.save(ENTITY_MODELS / (rig.name + ".bbmodel"), specs, shut if lids else None)
    if not glow:
        return
    lit = set(glow)
    mask = Image.new("RGB", rig.sheet.size, (0, 0, 0))
    mask.putdata([(255, 255, 255) if texel in lit else (0, 0, 0) for texel in rig.sheet.getdata()])
    mask.save(ENTITY_MASKS / (rig.name + ".png"), "PNG", optimize=False)


# ---- mirrored pairs: a bone written "Arm*" is ArmR on the right (+X) and ArmL on the left ----------------

def _sides(bone):
    return ((1, bone.replace("*", "R")), (-1, bone.replace("*", "L")))


def box_pair(rig, name, bone, lo, hi, paint, turn=None, about=None, **taper):
    for side, owner in _sides(bone):
        a, b = (lo, hi) if side > 0 else ((-hi[0], lo[1], lo[2]), (-lo[0], hi[1], hi[2]))
        spin = turn and (turn[0], side * turn[1], side * turn[2])
        hinge = about and (side * about[0], about[1], about[2])
        rig.box(name, owner, a, b, paint, turn=spin, about=hinge, **taper)


def loft_pair(rig, name, bone, rings, paint, caps=(True, True)):
    for side, owner in _sides(bone):
        rig.loft(name, owner, rings if side > 0 else [mirrored(ring) for ring in rings], paint, caps)


def plate_pair(rig, name, bone, outline, half, paint, axis=0):
    for side, owner in _sides(bone):
        rig.plate(name, owner, outline if side > 0 else [flip(p) for p in outline], half, paint, axis)
