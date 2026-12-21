"""Deterministic generator of the sandworm's model, skin and fang sprite.

Writes, under OpenGLTest/assets:
  models/entity/sandworm.bbmodel + sandworm.png   the desert boss (plans/SANDWORM.md)
  textures/items/sandworm_fang.png                 the fang it drops

The rig, UV, PNG, JSON and clip machinery is the hell mobs' generator's (tools/generate-hell-mob-models.py),
loaded from that file, so every generated project is written the same way: no randomness and no image
library, so re-running reproduces every file byte for byte. Run from the repo root:
    python -I tools/generate-sandworm-model.py           (writes the three files)
    python -I tools/generate-sandworm-model.py --check   (exit 1 if any file differs)

This is NOT a humanoid rig. The worm is a chain of rigid segments (SandwormChain), and the renderer draws the
same three parts once per segment at that segment's position and orientation:
  Head   the outer collar, lip and teeth. Its centered Jaw child carries the contracting inner ring.
  Body   one ring of the body (drawn at every body segment, scaled down toward the tail)
  Tail   the tapering last segment with its fluted tip
Every part is authored centered on its own origin (0, 0, 0) in pixels (16 px = 1 block) and faces -Z, so the
chain places a part by a matrix alone. The body ring is BODY_LINK_PX long plus an overlap on each end, so a
bent chain shows no gap.

Clip contract: idle, bite (its "impact" event is the moment the inner ring contracts) and hurt, all on Head and Jaw. Every
clip also holds Body and Tail in the display layout (laid out behind the head, one after another), which the game
never plays (the chain places the parts) but the wiki viewer and DevStudio do, so the model reads as a worm
instead of three parts stacked at the origin.
Sign convention (BbmodelLoader.ReadAnimations): a rotation (x, y, z) in degrees maps to engine Euler
(-x, -y, z); positive Head x tips the mouth down. Jaw scales only in its local XY plane.

Pixel art uses a small hand-picked palette (never smooth noise): each face texel picks one of a few colors.
"""
import importlib.util
import json
import math
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

Clip, v = hell.Clip, hell.v

# The hell generator's humanoid bone list drives its clip and uuid code; this rig has its own.
hell.BONES = ("Head", "Jaw", "Body", "Tail")

BODY_LINK_PX = 40  # the chain's link distance for a body segment, in pixels (2.5 blocks)

OCHRE = hell.palette("51372e 694937 815d43 966e50 ac825e c19a71 d5b486")
ENAMEL = hell.palette("715347 937259 b49672 d2b891 ebd7b0")
FLESH = hell.palette("251820 40202a 5b2a32 79383b 974d46 b56a54")


def tissue(face, x, y, w, h, ax, ay):
    """Short radial folds between teeth. Leave the recess behind them in shadow."""
    ridge = (x + y // 5) % 7
    depth = 1 if face == "down" else 2
    return FLESH[depth + (ridge in (2, 3, 4)) + (ridge == 3 and y < h // 2)]


def enamel(face, x, y, w, h, ax, ay):
    # Taper the ivory highlight between darker mineral streaks along the root.
    ridge = min(x, w - 1 - x)
    value = 2 + (ridge > 0) + (ridge > w // 4) - (face == "down")
    if face == "north":
        value = 3 + (ridge > 1) - (y < h // 4)
    else:
        value -= (y > h * .6) + (y > h * .83 - x % 3)
    return ENAMEL[max(0, value)]


def hide(face, x, y, w, h, ax, ay):
    fold = (y + x // 5) % 9
    return OCHRE[(0, 1, 1, 2, 3, 3, 2, 1, 1)[fold]]


def scale_plate(face, x, y, w, h, ax, ay):
    """Dust gathers on the exposed crown. Fine striations trail into the softer joint."""
    if face == "down":
        return OCHRE[1]
    if face != "up":
        return OCHRE[2 + (y > h // 2) + (y == h - 1) - (y == 0)]
    edge = min(x, w - 1 - x)
    step = y + edge // 3
    streak = hell.hash2((x + y // 8) // 2, y // 7, ax - x) % 13
    shade = 4 + (streak > 9) - (streak < 2)
    if step < 3:
        shade = 3 + step
    if step > h * .7:
        shade -= 1
    if step > h - 3:
        shade -= 1
    if edge == 0 and y > h // 3:
        shade -= 1
    return OCHRE[max(1, shade)]


THROAT = hell.surface(FLESH, hell.sides(("00000", "01110", "01210", "01210", "00100")))
GUM = tissue
ENAMEL_EDGE = enamel
HIDE = hide


SANDWORM = {
    "name": "sandworm",
    "uuid": 0xf0,
    "skin": 768,
    "origins": dict.fromkeys(hell.BONES, (0, 0, 0)),
    "cubes": [],
}
SECTORS = []


def ring(name, bone, count, front, rear, paint, *, offset=0, tooth=False):
    """One segment of the tube. Each end specifies (depth, bore radius, outer radius).
    Only the two exposed rows of teeth have gaps between neighboring wedges."""
    for i in range(count):
        z, inner, outer = front
        end, bore, radius = rear
        if tooth:
            inner += 1.5 * (i % 2)
        width = 2 * max(outer, radius) * math.tan(math.pi / count)
        # Cuboid dimensions set the UV scale. The vertices below follow the actual annulus.
        SANDWORM["cubes"].append((f"{name}_{i}", bone, (-width / 2, inner, z),
                                  (width / 2, outer, end), paint))
        SECTORS.append((i * 360 / count + offset, count, (z, inner, outer), rear, tooth))


# The outer teeth stay seated in the lip. The muscular inner ring dilates independently.
ring("collar", "Head", 16, (-15, 16, 26), (25, 9, 20), HIDE)
ring("mantle", "Head", 16, (-24, 21, 29), (9, 20, 25), scale_plate)
ring("rim", "Head", 16, (-32, 18, 24), (-21, 16, 28), scale_plate)
ring("lip", "Head", 16, (-34, 15, 20), (-13, 13, 23), GUM)
ring("fang", "Head", 16, (-38, 8, 18), (-29, 12, 19), ENAMEL_EDGE, tooth=True)
ring("muscle", "Jaw", 16, (-24, 10, 21), (-6, 7, 22), GUM)
ring("rasp", "Jaw", 16, (-28, 6, 12), (-21, 9, 14), ENAMEL_EDGE, offset=22.5, tooth=True)
ring("throat", "Head", 8, (-11, 8, 18), (6, 1, 14), THROAT)
SANDWORM["cubes"].append(("gullet", "Head", (-8, -8, 5), (8, 8, 8), THROAT))

# Overlap the links through bends. Shorter back scales leave a band of dark flexible hide.
ring("joint", "Body", 8, (-BODY_LINK_PX / 2 - 4, 2, 20), (BODY_LINK_PX / 2 + 4, 2, 20), HIDE)
ring("scute", "Body", 8, (-19, 16, 23), (11, 15, 26), scale_plate, offset=22.5)
ring("tail", "Tail", 8, (-23, 1, 22), (12, 1, 14), scale_plate)
ring("tip", "Tail", 8, (7, .5, 15), (38, .5, 4), HIDE, offset=22.5)
SANDWORM["cubes"].append(("cap", "Tail", (-2, -2, 34), (2, 2, 38), HIDE))


def outliner(rig):
    cubes_of = {bone: [hell.uuid(rig, i + 1) for i, c in enumerate(rig["cubes"]) if c[1] == bone] for bone in hell.BONES}
    head = hell.group(rig, "Head", cubes_of["Head"] + [hell.group(rig, "Jaw", cubes_of["Jaw"])])
    return [head, hell.group(rig, "Body", cubes_of["Body"]), hell.group(rig, "Tail", cubes_of["Tail"])]


hell.outliner = outliner


BODY_OFFSET_PX = 48
TAIL_OFFSET_PX = 92


def laid_out(clip):
    """Holds the body ring and the tail behind the head, so a preview shows a worm (see the module doc)."""
    clip.pos("Body", [(0, v(0, 0, BODY_OFFSET_PX)), (clip.length, v(0, 0, BODY_OFFSET_PX))])
    clip.pos("Tail", [(0, v(0, 0, TAIL_OFFSET_PX)), (clip.length, v(0, 0, TAIL_OFFSET_PX))])
    return clip


def aperture(clip, keys):
    clip.tracks["Jaw"] = {"scale": [(t, v(r, r, 1)) for t, r in keys]}


def clips():
    idle = Clip("idle", 2.4, "loop", 1)
    # Breathing: the tooth ring pulses and the head sways, as it lies in wait.
    idle.rot("Head", [(0, v(0, -4, 0)), (1.2, v(2, 4, 0)), (2.4, v(0, -4, 0))])
    aperture(idle, [(0, .78), (1.2, .9), (2.4, .78)])
    bite = Clip("bite", 1.0, "once", 2)
    # Rears back with the mouth dilated, then snaps shut at the impact (0.45 s) and eases open again.
    bite.rot("Head", [(0, v()), (0.3, v(-16)), (0.45, v(22)), (0.7, v(8)), (1.0, v())])
    aperture(bite, [(0, .78), (.3, 1), (.45, .65), (.7, .9), (1, .78)])
    bite.event(0.45, "impact")
    hurt = Clip("hurt", 0.4, "once", 3)
    hurt.rot("Head", [(0, v()), (0.06, v(-14, 10, 4)), (0.2, v(-4, 3, 1)), (0.4, v())])
    aperture(hurt, [(0, .78), (.06, 1), (.2, .7), (.4, .78)])
    return [laid_out(idle), laid_out(bite), laid_out(hurt)]


# ---- the fang sprite -----------------------------------------------------------------------------

FANG_SIZE = 32
# One character per texel. The fluted root gives way to a narrow ivory cutting edge.
FANG_COLORS = dict(zip("#:-=.+", hell.palette("39202a 916049 c99261 e8bf82 f6dfa8 fff5d9")))
FANG = [
    "                                ",
    "                                ",
    "           #####  ####          ",
    "         ##:::::##::::##        ",
    "        #::---::--:---::#       ",
    "       #:-==--::-:--==-:#       ",
    "       #:==---:---===--::#      ",
    "        #--==---==---::--#      ",
    "         ##---==--::--==-#      ",
    "          #++..===...==--:#     ",
    "           #++...=..===--:#     ",
    "            #++.....===--:#     ",
    "             #++....===--:#     ",
    "             #++....==--::#     ",
    "             #++...===--:#      ",
    "             #++...===--:#      ",
    "            #++....==---:#      ",
    "            #++...===--:#       ",
    "           #++....==---:#       ",
    "           #++...===--:#        ",
    "          #++...===--:#         ",
    "         #++...===--:#          ",
    "        #++...===--:#           ",
    "       #++...===--:#            ",
    "      #++...==---##             ",
    "     #++..===--##               ",
    "    #+..===--##                 ",
    "   #+.==---##                   ",
    "  #.==--###                     ",
    "  #--###                        ",
    "  ###                           ",
    "                                ",
]


def fang_texel(x, y):
    c = FANG[y][x]
    return (0, 0, 0, 0) if c == " " else FANG_COLORS[c] + (255,)


# ---- outputs -------------------------------------------------------------------------------------

def model():
    project = hell.project(SANDWORM, clips())
    sectors = iter(SECTORS)
    for index, cube in enumerate(project["elements"]):
        if cube["name"] in ("cap", "gullet"):
            continue
        angle, count, near, far, tooth = next(sectors)
        piece = hell.sculpt(cube, 1, .99)
        piece["origin"] = [0, 0, 0]
        piece["rotation"] = [0, 0, (angle + 180) % 360 - 180]
        half = math.tan(math.pi / count)
        for key, point in piece["vertices"].items():
            z, inner, outer = near if point[2] < 0 else far
            root = point[1] > 0
            radius = outer if root else inner
            width = radius * half
            if tooth:
                # Fluted roots bend inward toward a short cutting edge.
                width *= .83 if root else .39
                z += 5 if root else 0
            point[:] = [round(math.copysign(width, point[0]), 5), radius, z]
        if not tooth:
            # Adjacent radial sections share these walls.
            for side in ("east", "west"):
                del piece["faces"][side]
        project["elements"][index] = piece
    return project


def outputs():
    text = hell.inline_number_arrays(json.dumps(model(), indent=4)) + "\n"
    return [
        (os.path.join(hell.ENTITY_DIR, "sandworm.bbmodel"), text.encode("utf-8"), True),
        (os.path.join(hell.ENTITY_DIR, "sandworm.png"), hell.skin(SANDWORM), False),
        (os.path.join(hell.ITEM_DIR, "sandworm_fang.png"), hell.png_bytes(FANG_SIZE, fang_texel), False),
    ]


if __name__ == "__main__":
    hell.main(outputs)
