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
  Head   the outer collar, lip and teeth. Its centered Jaw child carries the contracting inner ring, and its six
         children Petal0..Petal5 are the lobes that shut over the mouth in a bud and fold back open like a flower, each
         hinged at its group's pivot on the lip (SandwormPose.Petal turns them in the game)
  Body   one ring of the body (drawn at every body segment, scaled down toward the tail): the hide, the raw flesh under the
         plates and the horns. Its eight children Plate0..Plate7 are the plates over it, each hinged at its group's pivot on
         the edge toward the head: they lie flat, and lift while the worm stands (SandwormPose.Plate)
  Tail   the tapering last segment with its fluted tip
Every part is authored centered on its own origin (0, 0, 0) in pixels (16 px = 1 block) and faces -Z, so the
chain places a part by a matrix alone. The body ring is BODY_LINK_PX long plus an overlap on each end, so a
bent chain shows no gap.

Clip contract: idle, bite (its "impact" event is the moment the inner ring contracts), hurt, roar, spit and slam, on Head,
Jaw, the petals and (slam) the Tail; the game poses the same parts itself (SandwormPose, SandwormMotion). Every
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
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

Clip, v = hell.Clip, hell.v

# The hell generator's humanoid bone list drives its clip and uuid code; this rig has its own.
PETALS = 6
PLATES = 8
hell.BONES = ("Head", "Jaw", "Body", "Tail") + tuple(f"Petal{i}" for i in range(PETALS)) + tuple(f"Plate{i}" for i in range(PLATES))
HINGE = (23, -23)  # a petal's hinge: its distance from the centerline and its depth
PLATE_HINGE = (20, -18)  # a plate's


def plate_angle(i):
    return 360 * i / PLATES + 22.5


def hinge_at(hinge, degrees):
    a = math.radians(degrees)
    return round(-hinge[0] * math.sin(a), 4), round(hinge[0] * math.cos(a), 4), hinge[1]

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


def flesh(face, x, y, w, h, ax, ay):
    """What the plates cover: bands of muscle across, a dark seam between two, pale where a band stands highest."""
    band = (y + (x // 4) % 2) % 8
    shade = (1, 2, 3, 4, 4, 3, 2, 1)[band]
    if min(x, w - 1 - x) < 1:
        shade -= 1
    return FLESH[max(0, min(5, shade + (band == 3 and hell.hash2(x // 3, y // 8, ax) % 3 == 0)))]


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


def lobe(face, x, y, w, h, ax, ay):
    """A petal: a plated back with a dark keel, wet folds inside running to a pale vein, a gum rim."""
    middle = abs(2 * x + 1 - w)
    if face == "up":
        if middle < 3:
            return OCHRE[1 + (y % 4 == 1)]
        return scale_plate(face, x, y, w, h, ax, ay) if middle < w - 3 else OCHRE[2]
    if face == "down":
        if middle > w - 4:
            return FLESH[5 - (y % 3 == 0)]
        vein = middle < 3 or (y + middle // 3) % 6 == 0
        return FLESH[(4 if vein else 2) + (hell.hash2(x // 2, y // 3, w) % 4 == 0)]
    return FLESH[3 + (x % 3 == 1)]


def spine(face, x, y, w, h, ax, ay):
    """A horn of the back: dark at the root, worn pale at the point."""
    return OCHRE[min(6, 1 + (h - 1 - y) * 5 // max(1, h - 1) + (x == w // 2))]


THROAT = hell.surface(FLESH, hell.sides(("00000", "01110", "01210", "01210", "00100")))
GUM = tissue
ENAMEL_EDGE = enamel
HIDE = hide


SANDWORM = {
    "name": "sandworm",
    "uuid": 0xf0,
    "skin": 768,
    "origins": dict.fromkeys(hell.BONES, (0, 0, 0)) | {f"Petal{i}": hinge_at(HINGE, 360 * i / PETALS) for i in range(PETALS)}
    | {f"Plate{i}": hinge_at(PLATE_HINGE, plate_angle(i)) for i in range(PLATES)},
    "cubes": [],
}
SECTORS = []


def sector(name, bone, angle, count, front, rear, paint, kind="wall"):
    """One of count equal wedges of a tube, turned angle degrees round the centerline. Each end specifies (depth, bore
    radius, outer radius). A wall shares its sides with its neighbors, a lobe shows them, a tooth narrows to an edge."""
    z, inner, outer = front
    end, _, radius = rear
    width = 2 * max(outer, radius) * math.tan(math.pi / count)
    # Cuboid dimensions set the UV scale. The vertices below follow the actual annulus.
    SANDWORM["cubes"].append((name, bone, (-width / 2, inner, z), (width / 2, outer, end), paint))
    SECTORS.append((angle, count, front, rear, kind))


def ring(name, bone, count, front, rear, paint, *, offset=0, tooth=False):
    """One segment of the tube. Only the exposed rows of teeth have gaps between neighboring wedges."""
    z, inner, outer = front
    for i in range(count):
        sector(f"{name}_{i}", bone, i * 360 / count + offset, count,
               (z, inner + 1.5 * (i % 2) if tooth else inner, outer), rear, paint, "tooth" if tooth else "wall")


def petal(i):
    """A lobe in three plates bending in over the mouth, with two rows of hooks inside."""
    bone, angle = f"Petal{i}", i * 360 / PETALS
    sector(f"root_{i}", bone, angle, PETALS, (-32, 17.5, 22.5), (-22, 20, 25), lobe, "lobe")
    sector(f"blade_{i}", bone, angle, PETALS, (-41, 10.5, 14.5), (-32, 17.5, 22.5), lobe, "lobe")
    sector(f"nail_{i}", bone, angle, PETALS, (-47, 1.5, 3.5), (-41, 10.5, 14.5), lobe, "lobe")
    for side in (-1, 0, 1):
        sector(f"hook_{i}_{side + 1}", bone, angle + side * 17, 34, (-35, 8 + abs(side), 18), (-31, 13, 19), ENAMEL_EDGE, "tooth")
    for side in (-1, 1):
        sector(f"barb_{i}_{side + 1}", bone, angle + side * 13, 26, (-42, 3, 11), (-38, 8, 13), ENAMEL_EDGE, "tooth")


# The outer teeth stay seated in the lip. The muscular inner ring dilates independently.
ring("collar", "Head", 16, (-15, 16, 26), (25, 9, 20), HIDE)
ring("mantle", "Head", 16, (-24, 21, 29), (9, 20, 25), scale_plate)
ring("rim", "Head", 16, (-26, 20, 26), (-20, 17, 29), scale_plate)
ring("lip", "Head", 16, (-26, 14, 20.5), (-13, 13, 23), GUM)
ring("fang", "Head", 16, (-31, 8, 16), (-22, 12, 18), ENAMEL_EDGE, tooth=True)
for lobe_index in range(PETALS):
    petal(lobe_index)
ring("muscle", "Jaw", 16, (-24, 10, 21), (-6, 7, 22), GUM)
ring("rasp", "Jaw", 16, (-28, 6, 12), (-21, 9, 14), ENAMEL_EDGE, offset=22.5, tooth=True)
ring("throat", "Head", 8, (-11, 8, 18), (6, 1, 14), THROAT)
SANDWORM["cubes"].append(("gullet", "Head", (-8, -8, 5), (8, 8, 8), THROAT))

# Overlap the links through bends. Shorter back scales leave a band of dark flexible hide.
ring("joint", "Body", 8, (-BODY_LINK_PX / 2 - 4, 2, 20), (BODY_LINK_PX / 2 + 4, 2, 20), HIDE)
ring("meat", "Body", 8, (-17, 12, 21), (13, 12, 21), flesh, offset=22.5)
for plate in range(PLATES):
    sector(f"scute_{plate}", f"Plate{plate}", plate_angle(plate), 8, (-19, 16, 23), (11, 21.4, 26), scale_plate, "lobe")
# Horns down the back, the middle row the tallest: they lean to the rear
for row, (turn, height) in enumerate(((0, 37), (45, 33), (-45, 33))):
    sector(f"horn_{row}", "Body", turn, 20, (-9, 22, 24), (9, 22, height), spine, "horn")
ring("tail", "Tail", 8, (-23, 1, 22), (12, 1, 14), scale_plate)
ring("tip", "Tail", 8, (7, .5, 15), (38, .5, 4), HIDE, offset=22.5)
SANDWORM["cubes"].append(("cap", "Tail", (-2, -2, 34), (2, 2, 38), HIDE))


def outliner(rig):
    cubes_of = {bone: [hell.uuid(rig, i + 1) for i, c in enumerate(rig["cubes"]) if c[1] == bone] for bone in hell.BONES}
    mouth = [hell.group(rig, bone, cubes_of[bone]) for bone in hell.BONES if bone == "Jaw" or bone.startswith("Petal")]
    head = hell.group(rig, "Head", cubes_of["Head"] + mouth)
    plates = [hell.group(rig, bone, cubes_of[bone]) for bone in hell.BONES if bone.startswith("Plate")]
    return [head, hell.group(rig, "Body", cubes_of["Body"] + plates), hell.group(rig, "Tail", cubes_of["Tail"])]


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


def petals(clip, keys):
    """Folds every petal back by the keyed degrees: a turn about its hinge's tangent, as the loader's Euler angles
    (X first, then Y, then Z; the file holds x and y negated)."""
    for i in range(PETALS):
        a = math.tau * i / PETALS
        c, s = math.cos(a), math.sin(a)
        track = []
        for t, degrees in keys:
            co, si = math.cos(math.radians(degrees)), math.sin(math.radians(degrees))
            # The turn's matrix about (c, s, 0), columns first
            m00, m10, m20 = co + c * c * (1 - co), c * s * (1 - co), -s * si
            m21, m22 = c * si, co
            y = math.asin(max(-1, min(1, -m20)))
            track.append((t, v(-math.degrees(math.atan2(m21, m22)), -math.degrees(y), math.degrees(math.atan2(m10, m00)))))
        clip.rot(f"Petal{i}", track)


def clips():
    idle = Clip("idle", 2.4, "loop", 1)
    # Breathing: the tooth ring pulses and the head sways, as it lies in wait.
    idle.rot("Head", [(0, v(0, -4, 0)), (1.2, v(2, 4, 0)), (2.4, v(0, -4, 0))])
    aperture(idle, [(0, .78), (1.2, .9), (2.4, .78)])
    petals(idle, [(0, 6), (1.2, 16), (2.4, 6)])
    bite = Clip("bite", 1.0, "once", 2)
    # Rears back with the mouth dilated, then snaps shut at the impact (0.45 s) and eases open again.
    bite.rot("Head", [(0, v()), (0.3, v(-16)), (0.45, v(22)), (0.7, v(8)), (1.0, v())])
    aperture(bite, [(0, .78), (.3, 1), (.45, .65), (.7, .9), (1, .78)])
    petals(bite, [(0, 10), (.3, 80), (.45, 0), (.7, 14), (1, 10)])
    bite.event(0.45, "impact")
    hurt = Clip("hurt", 0.4, "once", 3)
    hurt.rot("Head", [(0, v()), (0.06, v(-14, 10, 4)), (0.2, v(-4, 3, 1)), (0.4, v())])
    aperture(hurt, [(0, .78), (.06, 1), (.2, .7), (.4, .78)])
    petals(hurt, [(0, 10), (.06, 45), (.2, 4), (.4, 10)])
    roar = Clip("roar", 2.2, "once", 4)
    # The petals fold right back, tremble while it lasts, and shut again.
    roar.rot("Head", [(0, v()), (.35, v(10)), (.7, v(-24)), (1.1, v(-22, 5, 3)), (1.5, v(-22, -5, -3)), (2.2, v())])
    aperture(roar, [(0, .78), (.35, .66), (.7, 1.1), (1.1, 1), (1.5, 1.1), (2.2, .78)])
    petals(roar, [(0, 10), (.35, 0), (.7, 84), (.9, 74), (1.1, 84), (1.3, 74), (1.5, 82), (2.2, 10)])
    spit = Clip("spit", 1.0, "once", 5)
    # Shuts and swells, then heaves it out.
    spit.rot("Head", [(0, v()), (.45, v(-18)), (.6, v(12)), (1, v())])
    aperture(spit, [(0, .78), (.45, .6), (.6, 1.12), (1, .78)])
    petals(spit, [(0, 10), (.45, 0), (.6, 58), (1, 10)])
    slam = Clip("slam", 1.2, "once", 6)
    slam.rot("Tail", [(0, v()), (.7, v(58)), (.86, v(-12)), (1.2, v())])
    petals(slam, [(0, 10), (1.2, 10)])
    slam.event(0.86, "impact")
    return [laid_out(clip) for clip in (idle, bite, hurt, roar, spit, slam)]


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
        angle, count, near, far, kind = next(sectors)
        tooth = kind == "tooth"
        piece = hell.sculpt(cube, 1, .99)
        piece["origin"] = [0, 0, 0]
        piece["rotation"] = [0, 0, (angle + 180) % 360 - 180]
        half = math.tan(math.pi / count)
        for key, point in piece["vertices"].items():
            z, inner, outer = near if point[2] < 0 else far
            root = point[1] > 0
            radius = outer if root else inner
            width = radius * half
            if kind == "horn" and root:
                # The whole edge gathers over the rear of the root
                width *= .2
                z = far[0] - (3 if near == (z, inner, outer) else 0)
            if tooth:
                # Fluted roots bend inward toward a short cutting edge.
                width *= .83 if root else .39
                z += 5 if root else 0
            point[:] = [round(math.copysign(width, point[0]), 5), radius, z]
        if kind == "wall":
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
