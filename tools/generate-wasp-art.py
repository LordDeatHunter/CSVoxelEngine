"""Deterministic generator of the giant wasps' art. Writes, under OpenGLTest/assets:

    models/entity/giant_wasp.bbmodel                  the wasp with its embedded skin and clips
    textures/items/{wasp_stinger,wasp_wing,wasp_paper,wasp_honey}.png
    textures/blocks/{wasp_nest_paper,wasp_nest_dark,wasp_comb}.png
    textures/ui/effect_honeyed.png
    models/block/{wasp_nest,wasp_nest_mouth,wasp_nest_neck,wasp_nest_tip}.json   (their boxes are printed for the hitboxes)

Wasp: the flyer's contract (Torso > Head > JawR, JawL; Torso > ArmR, ArmL the fore wings, WingBackR/L the hind wings;
Torso > LegR, LegL the middle legs, LegFront* and LegBack*, each with a shin of its own; Torso > Abdomen1 > Abdomen2 >
Stinger). It is modeled in the air, legs hanging, and faces -Z. Clips: idle (hover), fly, sting (impact), hurt, death,
spawn.

Small fixed muted palettes; every outline is the darkest shade of its own color. Placeholder art (USER_TODO.md).
Run from the repo root: python -I tools/generate-wasp-art.py
"""
import importlib.util
import json
import math
import random
from pathlib import Path

from PIL import Image
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, hash2, grid, pick, Clip = mob.kit, mob.ramp, mob.hash2, mob.grid, mob.pick, mob.Clip

TEXTURES = mob.ASSETS / "textures"
N = 32

AMBER = ramp("5c3a14 86571c b17c29 cf9c3d e2ba62")
UMBER = ramp("20140f 33221a 4a3326 654a38 836450")
EYE = ramp("2c1110 4c1d17 763023 a34d35 cc7f58")
WING = ramp("5a4128 846242 ab8a63 cbb18a e0cfae")
PAPER = ramp("4c3f33 6b5b4a 8a7863 a6937a bfae93 d6c8ae")
HONEY = ramp("5f3510 8c5216 b9771f d99c33 edc05c f7dd93")
DARK = ramp("1c130f 2c1f18 40301f")


# ==== the wasp =======================================================================================

def chitin(colors, base=2):
    """Matte shell: lighter on top, darker below, in soft patches."""
    def paint(t):
        a, b = grid(t)
        tone = base + (1 if t.ny > 0.45 else -1 if t.ny < -0.45 else 0)
        patch = hash2(a // 3, b // 2, 7) % 7
        return pick(colors, tone + (1 if patch == 0 else -1 if patch == 1 else 0))
    return paint


def banded(first, width, dark_share=0.45):
    """The abdomen: amber plates, each edged behind by a dark band that runs to a point along the back."""
    amber, umber = chitin(AMBER, 3), chitin(UMBER, 1)

    def paint(t):
        along = (t.pz - first) / width
        point = max(0.0, 1.2 - abs(t.px)) * 0.22 if t.ny > 0.2 else 0.0
        place = along - math.floor(along)
        if place > 1 - dark_share - point:
            return umber(t)
        return AMBER[1] if place > 1 - dark_share - point - 0.12 else amber(t)
    return paint


def thorax(t):
    """Dark, with two amber streaks down the back and an amber collar."""
    if t.pz < -3.6 or t.ny > 0.4 and 1.0 < abs(t.px) < 2.0 and t.pz < 2.5:
        return chitin(AMBER, 2)(t)
    return chitin(UMBER, 2)(t)


def face(t):
    """An amber mask under a dark brow."""
    if t.nz < -0.5 and t.py < 11.2 or t.ny < -0.5:
        return chitin(AMBER, 3)(t)
    return chitin(UMBER, 2)(t)


def eye(t):
    a, b = grid(t)
    if t.ny > 0.4:
        return EYE[3]
    return pick(EYE, 1 + (b < -22) + ((a + b) % 4 == 0))


def leg(t):
    return chitin(AMBER, 2)(t) if t.py > 4.2 else chitin(UMBER, 2)(t)


def film(t):
    """A smoky amber membrane with dark veins that fan out from the shoulder and a dark leading edge."""
    if abs(t.ny) < 0.6:
        return WING[0]
    x, z = abs(t.px), t.pz
    if t.y == 0 or t.x == 0 and t.w > 6:
        return WING[1]
    fan = math.atan2(z + 2.0, x + 3.0) * 9.0
    vein = abs(fan - round(fan)) < 0.13
    cross = math.floor(x * 2) % 9 == 4 and math.floor(fan) % 2 == 0
    if vein or cross:
        return WING[1]
    return WING[3 + (math.floor(fan) % 3 == 0) if hash2(int(x * 2) // 3, int(z * 2) // 3, 3) % 4 else 2]


def ring(y, z, hx, hy, cut=0.45):
    """An upright ring of eight points round the body's long axis."""
    cx, cy = hx * cut, hy * cut
    return [[-cx, y + hy, z], [cx, y + hy, z], [hx, y + cy, z], [hx, y - cy, z],
            [cx, y - hy, z], [-cx, y - hy, z], [-hx, y - cy, z], [-hx, y + cy, z]]


LEGS = (("Front", -2.6, -1.6), ("", -0.4, 0.4), ("Back", 1.8, 3.0))


def wasp():
    rig = kit.Rig("giant_wasp", 128, mob.DENSITY)
    rig.bone("Torso", (0, 9.5, 0))
    rig.bone("Head", (0, 10, -4.6), "Torso")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Jaw" + side, (s * 1.3, 8.2, -8.0), "Head")
        rig.bone("Arm" + side, (s * 1.8, 12.4, -1.8), "Torso")
        rig.bone("WingBack" + side, (s * 1.8, 12.2, 1.0), "Torso")
        for name, z, _ in LEGS:
            rig.bone("Leg%s%s" % (name, side), (s * 2.0, 7.4, z), "Torso")
            rig.bone("Shin%s%s" % (name, side), (s * 4.0, 4.6, z), "Leg%s%s" % (name, side))
    rig.bone("Abdomen1", (0, 9.4, 4.6), "Torso")
    rig.bone("Abdomen2", (0, 9.2, 10.6), "Abdomen1")
    rig.bone("Stinger", (0, 7.8, 17.2), "Abdomen2")

    rig.loft("thorax", "Torso", [ring(9.6, -4.6, 1.9, 1.9), ring(9.8, -2.6, 3.0, 3.0), ring(9.8, 1.4, 3.0, 2.9),
                                 ring(9.4, 3.8, 1.6, 1.7)], thorax)
    rig.loft("waist", "Torso", [ring(9.4, 3.6, 0.8, 0.8), ring(9.4, 5.6, 0.7, 0.7)], chitin(UMBER, 1), caps=(False, False))
    rig.loft("head", "Head", [ring(9.8, -8.4, 1.8, 1.9), ring(10.0, -7.0, 2.6, 2.5), ring(10.0, -5.0, 2.0, 2.0)], face)
    mob.box_pair(rig, "eye", "Head", (1.7, 9.2, -8.1), (3.0, 12.2, -5.9), eye, top=0.8)
    mob.box_pair(rig, "jaw", "Jaw*", (0.3, 7.2, -9.4), (1.3, 8.2, -7.6), chitin(UMBER, 2), turn=(0, 12, 0))
    mob.box_pair(rig, "feeler", "Head", (0.7, 11.6, -8.8), (1.2, 12.1, -7.4), chitin(UMBER, 2), turn=(24, 0, 0))
    mob.box_pair(rig, "feeler tip", "Head", (1.2, 11.7, -12.2), (1.7, 12.2, -8.6), chitin(AMBER, 1), turn=(-14, -10, 0))

    rig.loft("abdomen front", "Abdomen1", [ring(9.4, 5.2, 1.1, 1.1), ring(9.3, 7.2, 3.0, 2.9), ring(9.1, 10.8, 3.4, 3.3)],
             banded(5.2, 2.9))
    rig.loft("abdomen back", "Abdomen2", [ring(9.1, 10.6, 3.3, 3.2), ring(8.7, 13.8, 2.6, 2.6), ring(8.0, 17.0, 1.0, 1.1)],
             banded(5.2, 2.9))
    rig.loft("stinger", "Stinger", [ring(7.9, 16.8, 0.6, 0.6), ring(7.3, 19.0, 0.35, 0.35), ring(6.5, 20.8, 0.12, 0.12)],
             chitin(UMBER, 2))

    # Each wing is an inner and an outer pane, so it narrows at the root and rounds off at the tip
    mob.plate_pair(rig, "fore wing", "Arm*", [(1.8, 12.4, -2.4), (10.0, 12.6, -5.2), (10.0, 12.6, 0.2), (1.8, 12.4, -0.8)],
                   0.1, film, axis=1)
    mob.plate_pair(rig, "fore wing tip", "Arm*", [(10.0, 12.6, -5.2), (16.0, 12.8, -4.6), (17.2, 12.8, -2.2),
                                                  (10.0, 12.6, 0.2)], 0.1, film, axis=1)
    mob.plate_pair(rig, "hind wing", "WingBack*", [(1.8, 12.2, 0.4), (10.4, 12.3, 1.2), (9.2, 12.3, 5.0), (1.8, 12.2, 2.0)],
                   0.1, film, axis=1)

    for name, z, foot in LEGS:
        reach = foot * 2.4 - z
        mob.loft_pair(rig, "thigh", "Leg%s*" % name,
                      [mob.quad((1.6, 7.6, z), 0.55, 0.55), mob.quad((4.0, 4.6, z + reach * 0.35), 0.45, 0.45)], leg)
        mob.loft_pair(rig, "shin", "Shin%s*" % name,
                      [mob.quad((4.0, 4.7, z + reach * 0.35), 0.4, 0.4), mob.quad((3.5, 0.4, z + reach), 0.2, 0.2)], leg)
    return rig


FORE, HIND = "Arm", "WingBack"
LEG_BONES = [part + name + side for name, _, _ in LEGS for side in "RL" for part in ("Leg", "Shin")]


def buzz(clip, amp=34.0, lift=10.0, beats=10):
    """The wing beat: both pairs, the hind ones a little behind, sweeping as they come down."""
    steps = round(clip.length * beats) * 2
    for bone, share, shift in ((FORE, 1.0, 0), (HIND, 0.85, 1)):
        for side, s in (("R", 1), ("L", -1)):
            keys = []
            for i in range(steps + 1):
                up = 1 if (i + shift) % 2 == 0 else -1
                keys.append((clip.length * i / steps, 10 * up, s * 5 * up, s * (lift + amp * share * up)))
            clip.rot(bone + side, *keys)


def dangle(clip, sway, tuck=0.0):
    """The hanging legs trail and sway; tuck folds them up and back."""
    for i, (name, _, _) in enumerate(LEGS):
        for side, s in (("R", 1), ("L", -1)):
            phase = 0.13 * i + (0.5 if s < 0 else 0)
            back = {"Front": 0.6, "": 1.0, "Back": 1.3}[name]
            clip.rot("Leg%s%s" % (name, side), *kit.wave(clip.length, 6, lambda k, b=back, m=s: (
                -tuck * b + sway * k, 0, m * (2 * k - tuck * 0.2)), phase=phase))
            clip.rot("Shin%s%s" % (name, side), *kit.wave(clip.length, 6, lambda k, b=back: (
                -tuck * 0.7 * b + sway * 1.4 * k, 0, 0), phase=phase + 0.12))


def pose_legs(clip, time_poses):
    """time_poses: (time, thigh x, shin x, spread), the front pair a little ahead of the back one."""
    for name, _, _ in LEGS:
        k = {"Front": 1.15, "": 1.0, "Back": 0.8}[name]
        for side, s in (("R", 1), ("L", -1)):
            clip.rot("Leg%s%s" % (name, side), *[(t, a * k, 0, s * c) for t, a, _, c in time_poses])
            clip.rot("Shin%s%s" % (name, side), *[(t, b * k, 0, 0) for t, _, b, _ in time_poses])


def wasp_clips():
    out = {}
    # Hovering: the abdomen hangs and pumps, the head looks about
    idle = out["idle"] = Clip(2.0, loop=True)
    buzz(idle)
    dangle(idle, 5)
    idle.rot("Torso", *kit.wave(2.0, 8, lambda k: (8 + 1.5 * k, 0, 1.2 * k)))
    idle.rot("Abdomen1", *kit.wave(2.0, 8, lambda k: (16 + 4 * k, 0, 0), phase=0.1))
    idle.rot("Abdomen2", *kit.wave(2.0, 8, lambda k: (14 + 6 * k, 0, 0), phase=0.2))
    idle.rot("Head", (0, -6, 0, 0), (0.4, -6, 12, 0), (0.8, -8, 12, 3), (1.1, -4, -10, 0), (1.6, -8, -10, -3), (2.0, -6, 0, 0))

    # Chasing: laid out flat, the legs tucked and the abdomen trailing
    fly = out["fly"] = Clip(0.8, loop=True)
    buzz(fly, amp=40, lift=6, beats=12.5)
    dangle(fly, 3, tuck=34)
    fly.rot("Torso", *kit.wave(0.8, 6, lambda k: (-10 + 1.5 * k, 0, 1.5 * k)))
    fly.rot("Abdomen1", *kit.wave(0.8, 6, lambda k: (8 + 3 * k, 0, 0), phase=0.15))
    fly.rot("Abdomen2", *kit.wave(0.8, 6, lambda k: (4 + 4 * k, 0, 0), phase=0.3))
    fly.rot("Head", (0, 8, 0, 0), (0.8, 8, 0, 0))

    # Rears up, whips the abdomen under itself point first, holds a beat and swings back
    sting = out["sting"] = Clip(0.8)
    sting.rot("Torso", (0, 0, 0, 0), (0.2, -16, 0, 0), (0.38, 46, 0, 0), (0.5, 44, 0, 0), (0.8, 6, 0, 0))
    sting.pos("Torso", (0, 0, 0, 0), (0.2, 0, 1.0, 1.6), (0.38, 0, 0.6, -3.4), (0.5, 0, 0.4, -3.0), (0.8, 0, 0, 0))
    sting.rot("Abdomen1", (0, 14, 0, 0), (0.2, -14, 0, 0), (0.38, 52, 0, 0), (0.5, 50, 0, 0), (0.8, 14, 0, 0))
    sting.rot("Abdomen2", (0, 12, 0, 0), (0.2, -10, 0, 0), (0.38, 46, 0, 0), (0.5, 48, 0, 0), (0.8, 12, 0, 0))
    sting.rot("Stinger", (0, 0, 0, 0), (0.2, -8, 0, 0), (0.38, 14, 0, 0), (0.8, 0, 0, 0))
    sting.pos("Stinger", (0, 0, 0, 0), (0.2, 0, 0, -0.6), (0.38, 0, -0.5, 1.2), (0.55, 0, 0, 0), (0.8, 0, 0, 0))
    sting.rot("Head", (0, 0, 0, 0), (0.2, 10, 0, 0), (0.38, -34, 0, 0), (0.5, -32, 0, 0), (0.8, 0, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        sting.rot("Jaw" + side, (0, 0, 0, 0), (0.2, 0, -18 * s, 0), (0.38, 0, 8 * s, 0), (0.8, 0, 0, 0))
    pose_legs(sting, [(0, 0, 0, 0), (0.2, -24, -20, 4), (0.38, 38, 26, 12), (0.5, 34, 22, 10), (0.8, 0, 0, 0)])
    sting.event(0.38, "impact")

    hurt = out["hurt"] = Clip(0.35)
    hurt.rot("Torso", (0, 0, 0, 0), (0.08, 18, 8, 14), (0.2, -6, -4, -6), (0.35, 0, 0, 0))
    hurt.pos("Torso", (0, 0, 0, 0), (0.08, 0, 0.4, 1.4), (0.35, 0, 0, 0))
    hurt.rot("Abdomen1", (0, 14, 0, 0), (0.08, 40, 0, 0), (0.35, 14, 0, 0))
    hurt.rot("Head", (0, 0, 0, 0), (0.08, -16, 0, 8), (0.35, 0, 0, 0))

    # Death: the wings stall, it tips over, drops on its back and curls up
    death = out["death"] = Clip(1.2)
    death.rot("Torso", (0, 0, 0, 0), (0.25, 20, 0, 60), (0.5, 10, 0, 150), (0.7, 0, 0, 180), (0.8, 0, 0, 172), (0.92, 0, 0, 180),
              (1.2, 0, 0, 180))
    death.pos("Torso", (0, 0, 0, 0), (0.3, 0, 0.6, 0), (0.7, 0, -5.6, 0), (0.8, 0, -4.8, 0), (0.92, 0, -5.6, 0), (1.2, 0, -5.6, 0))
    death.rot("Abdomen1", (0, 14, 0, 0), (0.4, -10, 0, 0), (0.8, 30, 0, 0), (1.2, 44, 0, 0))
    death.rot("Abdomen2", (0, 12, 0, 0), (0.4, -10, 0, 0), (0.8, 30, 0, 0), (1.2, 50, 0, 0))
    death.rot("Head", (0, 0, 0, 0), (0.4, 14, 0, 0), (1.2, -22, 8, 0))
    pose_legs(death, [(0, 0, 0, 0), (0.3, 26, 20, 14), (0.7, -10, -20, 20), (0.95, 14, -34, -6), (1.2, 8, -58, -14)])
    for bone, back in ((FORE, 24), (HIND, 34)):
        for side, s in (("R", 1), ("L", -1)):
            death.rot(bone + side, (0, 0, 0, 30 * s), (0.12, 0, 0, -30 * s), (0.25, 0, -8 * s, 26 * s), (0.5, 0, -back * s, 30 * s),
                      (0.75, 0, -back * s, 4 * s), (1.2, 0, -back * s, 6 * s))

    # Out of the nest: unfolds from a ball into its hover
    spawn = out["spawn"] = Clip(0.5)
    spawn.rot("Torso", (0, 40, 0, 0), (0.25, 14, 0, 0), (0.5, 8, 0, 0))
    spawn.rot("Abdomen1", (0, 60, 0, 0), (0.3, 4, 0, 0), (0.5, 16, 0, 0))
    spawn.rot("Abdomen2", (0, 60, 0, 0), (0.3, 2, 0, 0), (0.5, 14, 0, 0))
    pose_legs(spawn, [(0, -40, -50, -8), (0.3, 8, 10, 4), (0.5, 0, 0, 0)])
    return out


# ==== sprites ========================================================================================

def sprite():
    return Image.new("RGBA", (N, N), kit.CLEAR)


def put(im, x, y, color, wrap=False):
    if wrap:
        x, y = x % im.width, y % im.height
    if 0 <= x < im.width and 0 <= y < im.height:
        im.putpixel((x, y), color)


def outlined(im, color):
    """Rings what is drawn with one color, on the clear texels that touch it."""
    solid = {(x, y) for y in range(im.height) for x in range(im.width) if im.getpixel((x, y))[3]}
    for x, y in solid:
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            if (x + dx, y + dy) not in solid:
                put(im, x + dx, y + dy, color)
    return im


def save(im, folder, name):
    im.save(TEXTURES / folder / (name + ".png"), "PNG", optimize=False)
    print(folder + "/" + name, len({c for _, c in im.getcolors(4096) if c[3]}), "colors")


def stinger():
    """A banded barb: the plump venom sac low on the left, the shaft curving up to a fine point on the right."""
    im = sprite()
    for i in range(121):
        t = i / 120
        x = 8.5 + 17.5 * t + 2.5 * math.sin(t * math.pi)
        y = 23.0 - 17.5 * t + 4.0 * math.sin(t * math.pi)
        half = 5.6 * (1 - t) ** 0.75 + 0.5 if t > 0.12 else 5.0
        for py in range(N):
            for px in range(N):
                dx, dy = px - x, py - y
                if dx * dx + dy * dy > half * half:
                    continue
                side = (dx * 0.55 + dy * 0.83) / max(half, 1)
                tone = 3 if side < -0.45 else 2 if side < 0.25 else 1
                band = 0.16 < t < 0.27 or 0.38 < t < 0.47
                colors = UMBER if t > 0.55 or band else AMBER
                if not (im.getpixel((px, py))[3] and t < 0.1):
                    im.putpixel((px, py), colors[tone + (1 if colors is AMBER and side < -0.7 else 0)])
    return outlined(im, UMBER[0])


def wing():
    """One long smoky pane from the upper right to the root at the lower left, its veins fanning out of the root."""
    im = sprite()
    root, tip = (5.0, 26.5), (27.0, 5.5)
    ax, ay = tip[0] - root[0], tip[1] - root[1]
    length = math.hypot(ax, ay)
    ax, ay = ax / length, ay / length
    for y in range(N):
        for x in range(N):
            u = ((x - root[0]) * ax + (y - root[1]) * ay) / length
            w = (x - root[0]) * -ay + (y - root[1]) * ax
            if not 0.0 <= u <= 1.0:
                continue
            front = -(1.0 + 3.2 * math.sin(min(1, u * 1.05) * math.pi) ** 0.7)
            back = 1.0 + 7.4 * math.sin(min(1.0, u ** 1.25) * math.pi) ** 0.8
            if not front <= w <= back:
                continue
            fan = (w - front) / max(1.0, back - front) * 4.0
            if w < front + 1.2:
                c = WING[1]
            elif abs(fan - round(fan)) < 0.16 and 0.5 < fan < 3.6 or abs(u - 0.62) < 0.018 or abs(u - 0.38) < 0.016 and fan > 2:
                c = WING[1] if u < 0.75 else WING[2]
            else:
                c = WING[4] if fan < 1.6 and u > 0.3 else WING[3] if fan < 3 else WING[2]
            im.putpixel((x, y), c)
    return outlined(im, WING[0])


def paper_scraps():
    """Two torn, curling scraps of nest paper, the strips they are made of running across them."""
    im = sprite()

    def scrap(top, bottom, left, right, light, phase):
        """A strip of paper between two wavy edges, its ends torn ragged."""
        cells = {}
        for x in range(left, right + 1):
            u = (x - left) / (right - left)
            bend = 3.2 * math.sin(u * math.pi * 1.1 + phase)
            ragged = hash2(x // 2, light + 3, 8) % 3
            for y in range(round(top - bend + ragged * 0.7), round(bottom - bend - ragged) + 1):
                torn = hash2(y // 2, light + 1, 9) % 4
                if x < left + torn or x > right - (torn + y) % 4:
                    continue
                strip = (y + bend + 0.8 * math.sin(x * 0.7)) - top
                tone = 5 if strip < 1 else (3, 4, 2, 3, 4)[int(strip / 2) % 5]
                if u > 0.72:
                    tone -= 1
                cells[x, y] = max(1, tone - light)
        # No crumbs: a texel hanging on by a single side goes
        for _ in range(3):
            cells = {(x, y): tone for (x, y), tone in cells.items()
                     if sum((x + dx, y + dy) in cells for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))) > 1}
        for (x, y), tone in cells.items():
            im.putpixel((x, y), PAPER[tone])
        for x, y in cells:
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                if (x + dx, y + dy) not in cells:
                    put(im, x + dx, y + dy, PAPER[0])
    scrap(7, 15, 10, 28, 1, 0.6)
    scrap(16, 26, 3, 23, 0, 0.0)
    return im


def hexes(x, y, scale):
    """The comb cell a texel lies in, its distance to the wall between two cells (0 on it) and its place in the cell."""
    best = []
    row_height = scale * 0.8660254
    row = round(y / row_height)
    for r in (row - 1, row, row + 1):
        offset = (r % 2) * scale / 2
        col = round((x - offset) / scale)
        for c in (col - 1, col, col + 1):
            cx, cy = c * scale + offset, r * row_height
            best.append((math.hypot(x - cx, y - cy), c, r, x - cx, y - cy))
    best.sort()
    near, other = best[0], best[1]
    return (near[1], near[2]), other[0] - near[0], near[3], near[4]


def honey():
    """A broken wedge of comb: open cells brimming with honey, a run of it down the front edge."""
    im = sprite()
    for y in range(N):
        for x in range(N):
            top = 8 + abs(x - 17) * 0.28
            low = 24 - abs(x - 14) * 0.35 + (1 if hash2(x // 2, 3) % 3 == 0 else 0)
            if not 4 <= x <= 27 or not top <= y <= low:
                continue
            (c, r), wall, dx, dy = hexes(x + 1.5, (y + 1) * 1.05, 6.4)
            if wall < 1.25:
                tone = 2 if dy < 0 else 1
            else:
                full = hash2(c, r, 4) % 5
                tone = 0 if full == 0 else 4 if dx + dy < -1.2 else 3
            if y > low - 3.2:
                tone = max(1, tone - 1)
            im.putpixel((x, y), HONEY[tone])
    # Two runs of honey off the lower edge, each ending in a drop
    for left, start, end in ((10, 21, 28), (18, 20, 26)):
        for y in range(start, end + 1):
            wide = 3 if y > end - 3 else 2
            for x in range(left, left + wide):
                if y < end or x == left + 1:
                    im.putpixel((x, y), HONEY[4 if x == left else 3])
    return outlined(im, HONEY[0])


def honeyed_icon():
    """A single drop of honey."""
    im = sprite()
    for y in range(4, 28):
        for x in range(N):
            half = 0.6 + (y - 4) * 0.62 if y < 17 else math.sqrt(max(0.0, 81 - (y - 18.6) ** 2))
            if abs(x - 15.5) <= half:
                lean = (x - 15.5) + (y - 18) * 0.7
                im.putpixel((x, y), HONEY[4 if lean < -6 else 3 if lean < 1.5 else 2 if lean < 8 else 1])
    for x, y in ((12, 15), (11, 16), (11, 17), (10, 18), (10, 19), (11, 18)):
        im.putpixel((x, y), HONEY[5])
    return outlined(im, HONEY[0])


# ==== block tiles ====================================================================================

def nest_paper():
    """Layered paper: long wavy strips laid over each other like shingles, each with a pale lip, the shadow it throws on
    the strip under it and the thin growth lines the wasps leave, gray and brown strips mixed."""
    im = sprite()
    lips = (0, 6, 11, 17, 22, 27)

    def lip(k, x):
        phase = k * 1.9
        return (lips[k % 6] + 32 * (k // 6) + 1.7 * math.sin(math.tau * x / N + phase)
                + 0.9 * math.sin(math.tau * 2 * x / N + phase * 2.3))
    for x in range(N):
        for y in range(N):
            k = max(k for k in range(-6, 12) if round(lip(k, x)) <= y)
            depth, height = y - round(lip(k, x)), round(lip(k + 1, x)) - round(lip(k, x))
            strip = k % 6
            # Where one mouthful of pulp ended and the next began, the tone changes along the strip
            patch = hash2((x + strip * 5) % N // 8, strip, 5) % 3
            if depth == 0:
                tone = 1
            elif depth == height - 1:
                tone = 5 if patch else 4
            else:
                tone = (2, 3, 3)[patch] + (1 if depth == height - 2 else 0) - (1 if depth == 1 else 0)
                if (x + depth * 2 + strip * 3) % 8 == 0:
                    tone -= 1
            im.putpixel((x, y), pick(PAPER, tone))
    return im


# Four rows of cells stretched to the tile's height, so it closes on itself
COMB_ROWS = 8 * 0.8660254 * 4 / N


def nest_dark():
    """What shows through the opening: comb cells in the dark, one here and there with honey in it."""
    im = sprite()
    for y in range(N):
        for x in range(N):
            (c, r), wall, dx, dy = hexes(x, y * COMB_ROWS, 8)
            if wall < 1.5:
                color = HONEY[1] if dy < 0 else HONEY[0]
            else:
                color = HONEY[2] if hash2(c % 4, r % 4, 6) % 4 == 0 else DARK[2] if dy > 1.5 else DARK[1] if dx > 0 else DARK[0]
            im.putpixel((x, y), color)
    return im


def comb():
    """A full comb: capped and open cells of honey between waxy walls."""
    im = sprite()
    for y in range(N):
        for x in range(N):
            (c, r), wall, dx, dy = hexes(x, y * COMB_ROWS, 8)
            kind = hash2(c % 4, r % 4, 11) % 6
            if wall < 1.4:
                tone = 4 if dy < -0.5 else 2
            elif kind == 0:
                tone = 0 if dx + dy < 0 else 1
            elif kind < 3:
                tone = 3 if dx + dy < 1.5 else 2
            else:
                tone = 5 if dx < -1 and dy < -1 else 4 if dx + dy < 0 else 3
            im.putpixel((x, y), HONEY[tone])
    return im


# ---- the nest's shaped blocks: paper boxes in 0..16 units, the opening on the north side ----

SIDES = ("up", "down", "north", "south", "west", "east")


def paper_box(low, high, dark=(), skip=()):
    """One box whose texels lie where it lies in the cell, so the paper's layers run on from box to box."""
    (x0, y0, z0), (x1, y1, z1) = low, high
    uvs = {"up": (x0, z0, x1, z1), "down": (x0, z0, x1, z1), "north": (x0, 16 - y1, x1, 16 - y0),
           "south": (x0, 16 - y1, x1, 16 - y0), "west": (z0, 16 - y1, z1, 16 - y0), "east": (z0, 16 - y1, z1, 16 - y0)}
    faces = {side: {"uv": list(uvs[side]), "texture": "#dark" if side in dark else "#paper"}
             for side in SIDES if side not in skip}
    return {"from": list(low), "to": list(high), "faces": faces}


def opening(low, high, hole_low, hole_high, depth):
    """A box with a dark hole in its north side, no quad of it as large as a whole cell's face."""
    (x0, y0, z0), (x1, y1, z1) = low, high
    (hx0, hy0), (hx1, hy1) = hole_low, hole_high
    back, middle = z0 + depth, (x0 + x1) / 2
    return [paper_box((x0, y0, back), (middle, y1, z1), dark=("north",), skip=("east",)),
            paper_box((middle, y0, back), (x1, y1, z1), dark=("north",), skip=("west",)),
            paper_box((x0, y0, z0), (hx0, y1, back), dark=("east",), skip=("south",)),
            paper_box((hx1, y0, z0), (x1, y1, back), dark=("west",), skip=("south",)),
            paper_box((hx0, hy1, z0), (hx1, y1, back), dark=("down",), skip=("south", "west", "east")),
            paper_box((hx0, y0, z0), (hx1, hy0, back), dark=("up",), skip=("south", "west", "east"))]


def nest_models():
    return {
        # A whole small nest: its neck, a cap, the body with a lip under the opening, and the taper
        "wasp_nest": [paper_box((6.5, 14.5, 6.5), (9.5, 16, 9.5), skip=("up", "down")),
                      paper_box((4, 12.5, 4), (12, 14.5, 12), skip=("down",)),
                      *opening((2, 5, 2), (14, 12.5, 14), (5.5, 6.5), (10.5, 10.5), 4),
                      paper_box((5, 5.5, 1), (11, 6.5, 2), skip=("south",)),
                      paper_box((3.5, 3, 3.5), (12.5, 5, 12.5), skip=("up",)),
                      paper_box((5.5, 1, 5.5), (10.5, 3, 10.5), skip=("up",))],
        # The opening of a larger one, a whole cell
        "wasp_nest_mouth": opening((0, 0, 0), (16, 16, 16), (3.5, 4), (12.5, 12), 7),
        # What it hangs by, and how it ends
        "wasp_nest_neck": [paper_box((1, 0, 1), (15, 3.5, 15)),
                           paper_box((3.5, 3.5, 3.5), (12.5, 8, 12.5), skip=("down",)),
                           paper_box((5.5, 8, 5.5), (10.5, 16, 10.5), skip=("up", "down"))],
        "wasp_nest_tip": [paper_box((1, 12.5, 1), (15, 16, 15)),
                          paper_box((3, 8, 3), (13, 12.5, 13), skip=("up",)),
                          paper_box((5.5, 4, 5.5), (10.5, 8, 10.5), skip=("up",))],
    }


def save_models():
    for name, elements in nest_models().items():
        model = {"textures": {"particle": "#paper", "paper": "wasp_nest_paper", "dark": "wasp_nest_dark"}, "elements": elements}
        path = mob.ASSETS / "models" / "block" / f"{name}.json"
        path.write_text(json.dumps(model, indent=1) + "\n", encoding="utf-8", newline="\r\n")
        boxes = [{"min": [v / 16 for v in e["from"]], "max": [v / 16 for v in e["to"]]} for e in elements]
        print(name, json.dumps(boxes))


if __name__ == "__main__":
    mob.save(wasp(), wasp_clips())
    save_models()
    for folder, name, draw in (("items", "wasp_stinger", stinger), ("items", "wasp_wing", wing),
                               ("items", "wasp_paper", paper_scraps), ("items", "wasp_honey", honey),
                               ("ui", "effect_honeyed", honeyed_icon), ("blocks", "wasp_nest_paper", nest_paper),
                               ("blocks", "wasp_nest_dark", nest_dark), ("blocks", "wasp_comb", comb)):
        save(draw(), folder, name)
