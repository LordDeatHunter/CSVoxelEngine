"""Deterministic generator of the sky islands' peaceful animals. Writes, under OpenGLTest/assets:

    models/entity/sky_manta.bbmodel      the manta with its embedded skin and clips
    models/entity/cloud_sheep.bbmodel    the same for the cloud sheep
    models/entity/shrine_fox.bbmodel     the same for the shrine fox
    textures/entities_emissive/sky_manta.png, shrine_fox.png    the texels of theirs that glow

Sky manta: Torso > WingR > WingMidR > WingTipR > StreamerR and the left twins, Torso > HornR, HornL, and
Torso > Tail > Tail2 > Tail3 > Tail4. It is 166 px from tip to tip and about 150 from its horns to the end of its tail,
modeled gliding level at the height of its body's center. Clips: idle, fly, glide, roll, hurt, death, spawn. Its two seats
are Torso > saddle (a cloth across the back, a low seat with a grip in front, a collar before the wings that holds it) and
Torso > saddle2 (a second pad behind it); the riders sit at (0, 16, 0) and (0, 15, 14.5).

Cloud sheep: the humanoid groups of a four-legged animal (ArmR > ArmLowerR and so on), Torso > Head > HeadWool, and
Torso > Fleece with everything a pair of shears takes off. Clips: idle, walk, run, float, sleep, graze, alert, hop,
shorn, hurt, death, spawn.

Shrine fox: the same groups, Torso > Neck > Head > EarR, EarL, and three tails of three bones each (Tail, TailR, TailL).
Clips: idle, walk, run, sit, look_back, dig (unearth), vanish (gone), hurt, death, spawn.

Run from the repo root: python -I tools/generate-sky-fauna-models.py
"""
import importlib.util
import math
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, hash2, grid, pick = mob.kit, mob.ramp, mob.hash2, mob.grid, mob.pick
Clip, swing, frame, octagon = mob.Clip, mob.swing, mob.frame, mob.octagon
# The saddles' leather, cloth and bronze; that script imports its kit by name
sys.path.insert(0, str(HERE))
tack = mob.load("generate-saddle-art")


def still(clip, *bones):
    """Keys the rest pose at both ends of a one-shot."""
    for bone in bones:
        clip.rot(bone, (0, 0, 0, 0), (clip.length, 0, 0, 0))


def rolling(length, steps, lag, make):
    """Keys of a loop that follow one sine, lag of a cycle behind it."""
    return [(length * i / steps, *make(math.sin(math.tau * (i / steps - lag)))) for i in range(steps + 1)]


# ==== the sky manta ==================================================================================

BACK = ramp("121a30 1b2947 263d63 345481 47709e 638fb8 8cb4cf")
MARK = ramp("7f9db8 a9c1d3 d0dfe8 eef5f7")
BELLY = ramp("8296ad a7b8c9 c8d5df e2eaee f6f9f8")
GLOW = ramp("6fd9e6 c9fbf4")
EYE = ramp("0b0d16 e8f4f2")

MANTA_Y = 8.0
# Front edge, back edge and thickness of the wing at each distance from the spine, and how far it has risen there
WING = [(11, -24, 20, 3.4, 0.0), (26, -20.5, 17, 2.5, 0.2), (42, -12.5, 16.5, 1.8, 0.7), (54, -4, 18.5, 1.3, 1.4),
        (66, 6, 22.5, 0.9, 2.4), (75, 15.5, 27, 0.6, 3.4), (83, 27, 31, 0.25, 4.6)]


def wing_at(x):
    """The wing's cross-section numbers at a distance from the spine."""
    x = max(WING[0][0], min(WING[-1][0], x))
    for a, b in zip(WING, WING[1:]):
        if x <= b[0]:
            u = (x - a[0]) / (b[0] - a[0])
            return [a[i] + (b[i] - a[i]) * u for i in range(1, 5)]


def wing_ring(x):
    front, back, thick, rise = wing_at(x)
    chord, y = back - front, MANTA_Y + rise
    return [[x, y, front], [x, y + thick, front + chord * 0.26], [x, y + thick * 0.7, front + chord * 0.66], [x, y, back],
            [x, y - thick * 0.45, front + chord * 0.66], [x, y - thick * 0.7, front + chord * 0.26]]


def manta_glow(t):
    """The faint lights a manta carries: two arcs of single points along each wing, thinning toward the tip."""
    x = abs(t.px)
    front, back, _, _ = wing_at(x)
    u = math.floor(x * 2)
    v = math.floor(t.pz * 2)
    for share, every, offset in ((0.36, 11, 3), (0.58, 15, 9)):
        row = math.floor((front + (back - front) * share) * 2)
        if 34 < u < 150 and u % every in (offset, offset + 1) and v == row + hash2(u // every, 5) % 5 - 2:
            return GLOW[1 if u % 2 else 0]
    return None


def wing_skin(t):
    x = abs(t.px)
    # The cut ends a joint shows when the wing bends
    if abs(t.nx) > 0.9:
        return BACK[2]
    front, back, _, _ = wing_at(x)
    chord = back - front
    v = (t.pz - front) / chord
    a, b = math.floor(x * 2), math.floor(t.pz * 2)
    ragged = (hash2(a // 3, 11) % 5) * 0.25
    if t.ny > 0:
        glow = manta_glow(t)
        if glow:
            return glow
        if t.pz - front < 1.1:
            return BACK[5]
        if back - t.pz < 1.0 + ragged:
            return BACK[1]
        # The pale chevron that runs from the shoulders out along the wing's leading half
        band = t.pz - front - 4.0 - (x - 12) * 0.10
        width = 6.5 - (x - 11) * 0.17
        if width > 0 and 0 < band < width + ragged:
            edge = min(band, width + ragged - band)
            return MARK[0 if edge < 0.55 else 1 if edge < 1.3 or hash2(a // 2, b, 3) % 5 == 0 else 2]
        # The current lines: thin lighter streaks that follow the sweep of the wing
        flow = math.floor((t.pz - 0.42 * x + 3.2 * math.sin(x * 0.11)) * 2)
        tone = 3 - (v > 0.55) - (x > 58)
        if flow % 9 == 0 and hash2(a // 7, flow, 2) % 4:
            tone += 1
        elif flow % 9 == 5 and hash2(a // 5, flow, 4) % 3 == 0:
            tone -= 1
        return pick(BACK, tone)
    # Below: cloud white, with a dark ragged hem along the back edge and a dark tip
    hem = 1.6 + ragged * 2 + max(0.0, x - 46) * 0.16
    if back - t.pz < hem:
        return BACK[2 if back - t.pz < hem - 0.8 else 4]
    if t.pz - front < 0.9:
        return BELLY[1]
    if x > 72 + ragged * 3:
        return BACK[3]
    tone = 4 - (v > 0.5) - (x > 56)
    flow = math.floor((t.pz - 0.42 * x) * 2)
    if flow % 11 == 0 and hash2(a // 6, flow, 6) % 3:
        tone -= 1
    return BELLY[max(1, tone)]


HULL = [(-32, 8.5, 1.5, 1.3), (-28, 12.5, 3.4, 2.4), (-17, 16.0, 5.6, 3.6), (-2, 16.5, 6.2, 4.0), (12, 14.5, 4.8, 3.0),
        (20, 11.0, 3.6, 2.3), (27, 5.0, 2.5, 1.7), (35, 1.7, 1.3, 1.1)]


def hull_ring(z, wide, top, bottom):
    y = MANTA_Y
    return [[wide, y, z], [wide * 0.62, y + top * 0.72, z], [0, y + top, z], [-wide * 0.62, y + top * 0.72, z],
            [-wide, y, z], [-wide * 0.62, y - bottom * 0.72, z], [0, y - bottom, z], [wide * 0.62, y - bottom * 0.72, z]]


def hull_skin(t):
    x = abs(t.px)
    a, b = math.floor(t.px * 2), math.floor(t.pz * 2)
    if t.nz < -0.8:
        # The wide slot of its mouth
        return BACK[0] if x < 7.0 and abs(t.py - MANTA_Y) < 0.7 else BELLY[1 if t.py < MANTA_Y else 0]
    if t.py > MANTA_Y:
        band = t.pz + 20.0 - x * 0.12
        if x > 4.5 + (hash2(b, 3) % 3) * 0.5 and 0 < band < 8:
            edge = min(band, 8 - band, x - 4.0)
            return MARK[0 if edge < 0.6 else 1 if edge < 1.4 or hash2(a // 2, b, 3) % 5 == 0 else 2]
        if t.pz > 27:
            return BACK[2 if b % 5 else 1]
        tone = 3
        if x < 1.0:
            tone = 4 if b % 6 else 3
        elif x < 2.5:
            tone = 2
        elif hash2(a // 3, b // 2, 9) % 7 == 0:
            tone = 4
        elif hash2(a // 2, b // 3, 12) % 6 == 0:
            tone = 2
        return BACK[tone]
    # Five gill slits to each side of a freckled belly
    for n in range(5):
        slit = -15.0 + n * 3.0
        if 4.5 < x < 11.0 - n * 0.8:
            run = t.pz - slit + (x - 4.5) * 0.18
            if 0 <= run < 0.5:
                return BACK[4]
            if 0.5 <= run < 1.0:
                return BELLY[1]
    if t.pz > -1 and x < 8 and hash2(a // 2, b // 2, 31) % 13 == 0:
        return BACK[4]
    if t.pz > 24:
        return BELLY[1]
    return BELLY[3 if hash2(a // 3, b // 2, 14) % 6 == 0 or x > 12 else 4]


def horn_skin(t):
    """The two curled fins beside its mouth: dark outside, pale inside, a light tip."""
    if t.pz < -41.0:
        return BACK[5]
    outside = t.nx * t.px > 0
    return BACK[3 if math.floor(t.pz * 2) % 4 else 2] if outside or t.ny > 0.5 else BELLY[2]


def tail_skin(t):
    b = math.floor(t.pz * 2)
    if t.ny < -0.5:
        return BELLY[1]
    ring = b % 13
    if ring == 0:
        return GLOW[0]
    return BACK[4 if ring in (1, 12) else 2 if ring % 4 else 3]


def leaf_skin(t):
    """The kite at the end of the tail and the ribbons at the wing tips: a bright rib in a dark blade."""
    if abs(t.ny) < 0.5:
        return BACK[2]
    b = math.floor(t.pz * 2)
    if abs(t.px) < 0.5 and t.pz > 80:
        return GLOW[0]
    return BACK[5 if b % 5 == 0 else 4 if b % 5 < 3 else 3]


def manta_eye(t):
    return EYE[1 if t.x == 1 and t.y == 0 else 0]


def manta():
    rig = kit.Rig("sky_manta", 512, mob.DENSITY)
    y = MANTA_Y
    rig.bone("Torso", (0, y, 0))
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Wing" + side, (13 * s, y, 0), "Torso")
        rig.bone("WingMid" + side, (42 * s, y + 0.7, 2), "Wing" + side)
        rig.bone("WingTip" + side, (66 * s, y + 2.4, 14), "WingMid" + side)
        rig.bone("Streamer" + side, (82 * s, y + 4.5, 30), "WingTip" + side)
        rig.bone("StreamerEnd" + side, (84.5 * s, y + 4.5, 43), "Streamer" + side)
        rig.bone("Horn" + side, (9 * s, y, -30), "Torso")
    rig.bone("Tail", (0, y + 0.3, 33), "Torso")
    for n, z in ((2, 52), (3, 70), (4, 88)):
        rig.bone("Tail%d" % n, (0, y + 0.3, z), "Tail" if n == 2 else "Tail%d" % (n - 1))

    rig.loft("hull", "Torso", [hull_ring(*station) for station in HULL], hull_skin)
    mob.box_pair(rig, "eye", "Torso", (12.0, y - 0.6, -27.4), (13.4, y + 1.2, -25.4), manta_eye)
    # A low fin where the back runs out into the tail
    rig.plate("dorsal", "Torso", [(0, y + 2.0, 24), (0, y + 1.0, 33), (0, y + 4.6, 32)], 0.35, tail_skin, axis=0)
    mob.loft_pair(rig, "wing", "Wing*", [wing_ring(x) for x in (11, 26, 42)], wing_skin, caps=(False, True))
    mob.loft_pair(rig, "wingmid", "WingMid*", [wing_ring(x) for x in (40.5, 54, 66)], wing_skin)
    mob.loft_pair(rig, "wingtip", "WingTip*", [wing_ring(x) for x in (64.5, 75, 83)], wing_skin)
    mob.plate_pair(rig, "streamer", "Streamer*", [(81.4, y + 4.5, 28), (83.0, y + 4.5, 28), (85.2, y + 4.5, 43),
                                                  (83.8, y + 4.5, 43)], 0.2, leaf_skin, axis=1)
    mob.plate_pair(rig, "streamerend", "StreamerEnd*", [(83.8, y + 4.5, 42.6), (85.2, y + 4.5, 42.6), (86.4, y + 4.5, 60)],
                   0.2, leaf_skin, axis=1)
    mob.loft_pair(rig, "horn", "Horn*", [frame((9.6, y, -29), (0, 0, -1), (0, 1, 0), 2.4, 0.7),
                                         frame((10.2, y - 0.4, -36), (-0.1, -0.1, -1), (0, 1, 0), 2.0, 0.6),
                                         frame((8.6, y - 1.0, -41), (-0.7, -0.1, -1), (0, 1, 0), 1.5, 0.5),
                                         frame((5.8, y - 1.4, -43), (-1, 0, -0.3), (0, 1, 0), 0.7, 0.3)], horn_skin)

    def rope(z, half):
        return [[-half, y + 0.3 - half, z], [half, y + 0.3 - half, z], [half, y + 0.3 + half, z], [-half, y + 0.3 + half, z]]

    for name, start, end, thick, thin in (("Tail", 32, 53, 1.25, 1.0), ("Tail2", 52, 71, 1.0, 0.75),
                                          ("Tail3", 70, 89, 0.75, 0.55)):
        rig.loft(name.lower(), name, [rope(start, thick), rope(end, thin)], tail_skin)
    rig.loft("tail4", "Tail4", [rope(88, 0.55), rope(98, 0.4)], tail_skin)
    for s in (1, -1):
        rig.plate("kite", "Tail4", [(0, y + 0.3, 92), (5.0 * s, y + 0.3, 99), (0, y + 0.3, 112)], 0.25, leaf_skin, axis=1)
    manta_saddles(rig)
    return rig


def hull_at(z):
    """The hull's half width, height over its middle and depth under it at a length."""
    for a, b in zip(HULL, HULL[1:]):
        if z <= b[0]:
            u = (z - a[0]) / (b[0] - a[0])
            return [a[i] + (b[i] - a[i]) * u for i in (1, 2, 3)]


def back_at(x, z, over=0.0):
    """The point over the back at a distance from the spine, that far off the hide."""
    wide, top, _ = hull_at(z)
    share = abs(x) / wide
    rise = 1 - share / 0.62 * 0.28 if share <= 0.62 else 0.72 * (1 - share) / 0.38
    return [x, MANTA_Y + top * rise + over, z]


CLOTH_HALF = 10.0


def saddle_cloth(front, back):
    """The camel's cloth for a back that lies flat: plain ribs along the middle, and toward each side a row of diamonds
    between two dark lines and a bright hem."""
    def paint(t):
        if t.ny < 0.3:
            return tack.CLOTH[1 if t.ny > -0.5 else 0]
        row, b = math.floor((CLOTH_HALF - abs(t.px)) * 2), math.floor(t.pz * 2)
        ends = min(math.floor((t.pz - front) * 2), math.floor((back - t.pz) * 2))
        if row <= 0 or ends <= 0:
            return tack.TRIM[1 if (b if row <= 0 else math.floor(t.px * 2)) % 3 else 0]
        if row == 1 or ends == 1 or row in (9, 12):
            return tack.CLOTH[0]
        if 2 <= row <= 8:
            reach = abs(b % 8 - 4) + abs(row - 5)
            return tack.TRIM[2] if reach == 0 else tack.TRIM[1] if reach == 3 else tack.CLOTH[1] if reach > 3 else tack.CLOTH[3]
        if row in (10, 11):
            return tack.CLOTH[4 if row == 11 else 3]
        return pick(tack.CLOTH, 2 + (b % 6 == 0) - (b % 6 == 3))
    return paint


def saddle_strap(t):
    """Hide with a lit edge toward the head and a dark one behind."""
    if t.ny < -0.5:
        return tack.LEATHER[1]
    edge = min(t.y, t.h - 1 - t.y) if t.h < t.w else min(t.x, t.w - 1 - t.x)
    return tack.LEATHER[2 if edge == 0 else 4 if t.ny > 0.4 else 3]


def saddle_blanket(rig, bone, front, back):
    def ring(z):
        # Bent where the back is, along it and across, so no hide comes through
        bend = min(CLOTH_HALF - 0.4, hull_at(z)[0] * 0.62)
        across = (-CLOTH_HALF, -bend, 0.0, bend, CLOTH_HALF)
        return [back_at(x, z, 0.55) for x in across] + [back_at(x, z, 0.1) for x in reversed(across)]

    stops = [front, *(station[0] for station in HULL if front < station[0] < back), back]
    rig.loft(bone + "_blanket", bone, [ring(z) for z in stops], saddle_cloth(front, back))


def saddle_pad(rig, bone, rings):
    """rings, front to back: (z, half width at the foot, half width at the top, top y)."""
    rig.loft(bone + "_seat", bone, [[[-foot, back_at(foot, z)[1], z], [-foot * 0.96, high - 0.7, z], [-top, high, z],
                                     [top, high, z], [foot * 0.96, high - 0.7, z], [foot, back_at(foot, z)[1], z]]
                                    for z, foot, top, high in rings], tack.seat)


def manta_saddles(rig):
    rig.bone("saddle", (0, 14.0, 0), "Torso")
    saddle_blanket(rig, "saddle", -6.5, 6.8)
    saddle_pad(rig, "saddle", [(-4.4, 2.6, 1.6, 16.9), (-2.8, 3.3, 2.1, 16.2), (0.0, 3.7, 2.4, 16.0), (2.8, 3.6, 2.4, 16.3),
                               (4.6, 3.0, 2.0, 17.2)])
    rig.box("saddle_cantle", "saddle", (-2.3, 16.3, 3.9), (2.3, 18.6, 4.9), tack.leather(3), turn=(20, 0, 0), top=0.72)
    # The grip: two bronze posts and a leather bar to hold on to
    for side, name in ((1, "right"), (-1, "left")):
        rig.box("saddle_post_" + name, "saddle", (side * 1.1 - 0.4, 15.4, -5.4), (side * 1.1 + 0.4, 18.4, -4.6), tack.bronze)
        # A strap runs from the seat to the collar, over the shoulder
        rig.loft("saddle_strap_" + name, "saddle",
                 [[back_at(side * (x - 0.8), z, 0.6), back_at(side * (x + 0.8), z, 0.6), back_at(side * (x + 0.8), z, 0.05),
                   back_at(side * (x - 0.8), z, 0.05)] for x, z in ((4.0, -5.6), (5.4, -11.0), (6.6, -17.0), (7.4, -24.5))],
                 saddle_strap)
        x, height, z = back_at(side * 7.4, -24.7, 0.9)
        rig.box("saddle_ring_" + name, "saddle", (x - 1.0, height - 0.9, z - 1.0), (x + 1.0, height + 0.1, z + 1.0), tack.buckle)
    rig.box("saddle_grip", "saddle", (-1.8, 18.0, -5.6), (1.8, 19.0, -4.4), tack.leather(2))

    def collar(z):
        wide, top, bottom = hull_at(z)
        return [hull_ring(z, wide + 0.55, top + 0.55, bottom + 0.55), hull_ring(z, wide - 0.2, top - 0.2, bottom - 0.2)]

    # The collar goes all round the body between the eyes and the wings
    (outer, inner), (outer2, inner2) = collar(-25.3), collar(-24.1)
    rig.loft("saddle_collar", "saddle", [[outer[i % 8], outer2[i % 8], inner2[i % 8], inner[i % 8]] for i in range(9)],
             saddle_strap, caps=(False, False))

    rig.bone("saddle2", (0, 12.8, 14), "Torso")
    saddle_blanket(rig, "saddle2", 7.4, 19.0)
    saddle_pad(rig, "saddle2", [(10.2, 2.9, 2.0, 15.5), (12.0, 3.4, 2.3, 15.1), (14.5, 3.6, 2.4, 15.0), (16.6, 3.3, 2.2, 15.4),
                                (17.8, 2.8, 1.9, 16.0)])
    rig.box("saddle2_cantle", "saddle2", (-2.1, 15.2, 17.2), (2.1, 17.2, 18.1), tack.leather(3), turn=(20, 0, 0), top=0.72)


def wingbeat(clip, length, reach, steps=16, base=0.0):
    """One long beat: the wing leads, the middle and the tip follow a share of the beat behind, so a wave runs out
    along it; the body rides against it and the tail trails the body."""
    for side, s in (("R", 1), ("L", -1)):
        clip.rot("Wing" + side, *rolling(length, steps, 0.0, lambda v: (0, 0, s * (base + reach * v))))
        clip.rot("WingMid" + side, *rolling(length, steps, 0.14, lambda v: (0, 0, s * (base * 0.5 + reach * 1.15 * v))))
        clip.rot("WingTip" + side, *rolling(length, steps, 0.30, lambda v: (0, 0, s * (base * 0.5 + reach * 1.5 * v))))
        clip.rot("Streamer" + side, *rolling(length, steps, 0.42, lambda v: (reach * 0.9 * v, 0, 0)))
        clip.rot("StreamerEnd" + side, *rolling(length, steps, 0.58, lambda v: (reach * 1.3 * v, 0, 0)))
        clip.rot("Horn" + side, *rolling(length, steps, 0.25, lambda v: (3 * v, s * (3 + 4 * v), 0)))
    clip.pos("Torso", *rolling(length, steps, 0.0, lambda v: (0, -reach * 0.11 * v, 0)))
    clip.rot("Torso", *rolling(length, steps, 0.2, lambda v: (reach * 0.14 * v, 0, 0)))
    for n, name in enumerate(("Tail", "Tail2", "Tail3", "Tail4")):
        clip.rot(name, *rolling(length, steps, 0.3 + n * 0.13,
                                lambda v, n=n: (reach * (0.22 + 0.12 * n) * v, (2 + 1.5 * n) * v, 0)))


def manta_clips():
    out = {}
    idle = out["idle"] = Clip(5.0, loop=True)
    wingbeat(idle, 5.0, 11)
    fly = out["fly"] = Clip(4.2, loop=True)
    wingbeat(fly, 4.2, 21)
    # Wings held a little raised, only their tips alive
    glide = out["glide"] = Clip(4.6, loop=True)
    wingbeat(glide, 4.6, 5, base=5)

    # Now and then one turns over in the air for no reason but its own: the wings cup, it rolls once and opens again
    roll = out["roll"] = Clip(3.6)
    roll.rot("Torso", (0, 0, 0, 0), (0.6, 4, 0, -16), (1.1, 6, 0, 40), (1.7, 2, 0, 170), (2.3, -2, 0, 300), (2.8, 0, 0, 368),
             (3.2, 0, 0, 357), (3.6, 0, 0, 360))
    roll.pos("Torso", (0, 0, 0, 0), (0.6, 0, -3, 0), (1.7, 0, 9, 0), (2.8, 0, 1, 0), (3.6, 0, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        roll.rot("Wing" + side, (0, 0, 0, 0), (0.6, 0, 0, 24 * s), (1.2, 0, 0, 34 * s), (2.2, 0, 0, 30 * s),
                 (2.9, 0, 0, -10 * s), (3.6, 0, 0, 0))
        roll.rot("WingMid" + side, (0, 0, 0, 0), (0.7, 0, 0, 20 * s), (1.4, 0, 0, 42 * s), (2.3, 0, 0, 34 * s),
                 (3.0, 0, 0, -14 * s), (3.6, 0, 0, 0))
        roll.rot("WingTip" + side, (0, 0, 0, 0), (0.8, 0, 0, 10 * s), (1.6, 0, 0, 44 * s), (2.4, 0, 0, 34 * s),
                 (3.1, 0, 0, -18 * s), (3.6, 0, 0, 0))
    for n, name in enumerate(("Tail", "Tail2", "Tail3", "Tail4")):
        roll.rot(name, (0, 0, 0, 0), (0.7 + 0.1 * n, -8, 0, 0), (1.5 + 0.1 * n, 12, 14, 0), (2.4 + 0.1 * n, -6, -12, 0),
                 (3.6, 0, 0, 0))

    hurt = out["hurt"] = Clip(0.5)
    hurt.rot("Torso", (0, 0, 0, 0), (0.1, -7, 0, 5), (0.5, 0, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        hurt.rot("Wing" + side, (0, 0, 0, 0), (0.12, 0, 0, 16 * s), (0.5, 0, 0, 0))
        hurt.rot("WingMid" + side, (0, 0, 0, 0), (0.16, 0, 0, 20 * s), (0.5, 0, 0, 0))

    # It folds its wings over its back and goes down like a leaf
    death = out["death"] = Clip(1.6)
    death.rot("Torso", (0, 0, 0, 0), (0.5, -12, 0, 14), (1.1, -24, 0, -10), (1.6, -34, 0, 8))
    for side, s in (("R", 1), ("L", -1)):
        death.rot("Wing" + side, (0, 0, 0, 0), (0.5, 0, 0, 30 * s), (1.6, 0, 0, 58 * s))
        death.rot("WingMid" + side, (0, 0, 0, 0), (0.6, 0, 0, 26 * s), (1.6, 0, 0, 40 * s))
        death.rot("WingTip" + side, (0, 0, 0, 0), (0.7, 0, 0, 20 * s), (1.6, 0, 0, 34 * s))
    for n, name in enumerate(("Tail", "Tail2", "Tail3", "Tail4")):
        death.rot(name, (0, 0, 0, 0), (1.6, 16, 6, 0))

    spawn = out["spawn"] = Clip(1.0)
    for side, s in (("R", 1), ("L", -1)):
        spawn.rot("Wing" + side, (0, 0, 0, 50 * s), (0.6, 0, 0, -8 * s), (1.0, 0, 0, 0))
        spawn.rot("WingMid" + side, (0, 0, 0, 40 * s), (0.7, 0, 0, -8 * s), (1.0, 0, 0, 0))
        spawn.rot("WingTip" + side, (0, 0, 0, 30 * s), (0.8, 0, 0, -8 * s), (1.0, 0, 0, 0))
    return out


# ==== the cloud sheep ================================================================================

# No shade past the 210s: the noon sun would clip it, and the whole back would go one flat white
CLOUD = ramp("5a6a94 7485b0 90a1c7 a9b8d6 bccae2 d0daeb")
COAT = ramp("8790a8 a6aec1 c2c8d6 d9dde6")
FACE = ramp("141626 212538 31374f 454d69 626b88")
HOOF = ramp("0f101b 1b1e2e")
SHEEP_EYE = ramp("e9b64a 0d0e18 f7e3a4")


def puff(center, rx, ry, rz, seed=0):
    """One billow of the fleece: a squat eight-sided ball, flat underneath as a cloud is."""
    x, y, z = center
    return [octagon((x, y + ry * f, z), rx * k, rz * k) for f, k in
            ((-0.82, 0.55), (-0.45, 0.93), (0.1, 1.0), (0.58, 0.8), (0.95, 0.4))]


def fleece(low, high, seed=0):
    """Tight curls: each a lit cap over a shaded hollow, the whole billow paler toward its top."""
    def paint(t):
        a, b = grid(t)
        row = b // 4
        col = (a + (row % 2) * 3 + hash2(row, 3, seed) % 2) % 6
        lift = (t.py - low) / (high - low)
        tone = 1 + round(3.2 * max(0.0, min(1.0, lift)))
        # The sun lights the top by itself: a step more there would leave its curls no shade to stand out in
        if abs(t.ny) > 0.5:
            tone -= 1
        step = b % 4
        if step == 0 and col in (1, 2, 3):
            tone += 1
        elif step == 3 and col in (1, 2, 3, 4) or step in (1, 2) and col == 5:
            tone -= 1
        elif step == 2 and col == 0 and hash2(a, b, seed) % 2:
            tone -= 1
        return pick(CLOUD, tone)
    return paint


def coat(t):
    """The shorn body: short nap in blade strokes."""
    a, b = grid(t)
    tone = 2 if t.ny > -0.3 else 1
    if t.ny > 0.6:
        tone = 3
    if (a + b * 2) % 7 == 0 or (b % 5 == 0 and hash2(a // 3, b, 8) % 3 == 0):
        tone -= 1
    return pick(COAT, tone)


def face(t):
    a, b = grid(t)
    if t.nz < -0.8:
        # The muzzle: two nostrils in a paler nose
        if abs(abs(t.px) - 0.75) < 0.26 and 14.6 < t.py < 15.2:
            return FACE[0]
        return FACE[4 if t.py > 14.2 else 3]
    if t.ny > 0.5:
        return FACE[3 if abs(t.px) < 0.8 else 2]
    if t.ny < -0.5:
        return FACE[1]
    if t.pz < -14.6:
        return FACE[3]
    return FACE[1 if hash2(a // 2, b // 2, 5) % 4 == 0 else 2]


def sheep_leg(t):
    a, b = grid(t)
    if t.py < 1.4:
        return HOOF[1 if t.ny > 0.5 or a % 3 == 0 else 0]
    return FACE[1 if b % 5 == 0 or t.nx * t.px < 0 else 3 if t.nz < -0.5 else 2]


def sheep_ear(t):
    if t.ny < -0.3:
        return FACE[4]
    return FACE[2 if abs(t.px) < 5.2 else 1]


def sheep_eye(t):
    """An amber eye with the level slot of a grazer's pupil."""
    if abs(t.nx) < 0.5 or t.y == 0:
        return FACE[0]
    middle = 0 < t.x < t.w - 1
    if t.y == 1:
        return SHEEP_EYE[1 if middle else 2]
    return SHEEP_EYE[0] if middle else FACE[1]


def barrel(z, y, hw, hh):
    """An eight-sided ring across the body, front to back."""
    c = 0.45
    return [[-hw + hw * c, y + hh, z], [hw - hw * c, y + hh, z], [hw, y + hh - hh * c, z], [hw, y - hh + hh * c, z],
            [hw - hw * c, y - hh, z], [-hw + hw * c, y - hh, z], [-hw, y - hh + hh * c, z], [-hw, y + hh - hh * c, z]]


SHEEP_FORE, SHEEP_HIND = -5.0, 5.5
SHEEP_HIP, SHEEP_KNEE = 9.2, 4.6


def sheep():
    rig = kit.Rig("cloud_sheep", 256, mob.DENSITY)
    rig.bone("Torso", (0, 11, 0))
    rig.bone("Head", (0, 15.6, -8.6), "Torso")
    rig.bone("HeadWool", (0, 18.2, -9.6), "Head")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Ear" + side, (2.4 * s, 17.4, -9.8), "Head")
        rig.bone("Arm" + side, (3.0 * s, SHEEP_HIP, SHEEP_FORE), "Torso")
        rig.bone("ArmLower" + side, (3.0 * s, SHEEP_KNEE, SHEEP_FORE), "Arm" + side)
        rig.bone("Leg" + side, (3.0 * s, SHEEP_HIP, SHEEP_HIND), "Torso")
        rig.bone("LegLower" + side, (3.0 * s, SHEEP_KNEE, SHEEP_HIND), "Leg" + side)
    rig.bone("Fleece", (0, 12.5, 0.5), "Torso")
    rig.bone("Tail", (0, 14.0, 9.5), "Fleece")

    # What is under the wool: a slim gray body and a neck
    rig.loft("body", "Torso", [barrel(-8.2, 12.6, 2.6, 2.8), barrel(-4.5, 12.0, 4.3, 4.3), barrel(3.0, 12.0, 4.5, 4.3),
                               barrel(7.4, 12.4, 3.4, 3.4), barrel(8.6, 12.8, 1.8, 2.0)], coat)
    rig.loft("neck", "Torso", [frame((0, 12.8, -6.6), (0, 0.5, -1), (1, 0, 0), 2.3, 2.6),
                               frame((0, 15.8, -10.0), (0, 0.5, -1), (1, 0, 0), 1.8, 2.0)], coat)
    rig.box("stub", "Torso", (-0.8, 11.6, 8.0), (0.8, 14.0, 9.4), coat)

    mob.loft_pair(rig, "foreleg", "Arm*", [octagon((3.0, SHEEP_KNEE - 0.3, SHEEP_FORE), 0.75, 0.8),
                                           octagon((3.0, SHEEP_HIP + 0.6, SHEEP_FORE), 1.1, 1.3)], sheep_leg)
    mob.box_pair(rig, "shin", "ArmLower*", (2.3, 0, SHEEP_FORE - 0.75), (3.7, SHEEP_KNEE + 0.2, SHEEP_FORE + 0.65), sheep_leg,
                 bottom=1.15)
    mob.loft_pair(rig, "thigh", "Leg*", [octagon((3.0, SHEEP_KNEE - 0.3, SHEEP_HIND), 0.75, 0.9),
                                         octagon((3.0, SHEEP_HIP + 0.8, SHEEP_HIND), 1.3, 1.9)], sheep_leg)
    mob.box_pair(rig, "hock", "LegLower*", (2.3, 0, SHEEP_HIND - 0.75), (3.7, SHEEP_KNEE + 0.2, SHEEP_HIND + 0.65), sheep_leg,
                 bottom=1.15)

    # A long dark face that hangs a little, ears out to the sides
    rig.loft("skull", "Head", [barrel(-8.2, 16.6, 2.2, 2.3), barrel(-10.6, 16.7, 2.5, 2.6), barrel(-13.6, 15.4, 1.9, 2.0),
                               barrel(-15.8, 14.5, 1.6, 1.5)], face)
    mob.box_pair(rig, "eye", "Head", (2.0, 16.3, -12.9), (2.75, 17.8, -11.1), sheep_eye)
    mob.loft_pair(rig, "ear", "Ear*", [frame((2.0, 17.5, -9.8), (1, -0.1, 0), (0, 0, 1), 0.7, 0.4),
                                       frame((4.6, 17.1, -9.6), (1, -0.3, 0), (0, 0, 1), 1.15, 0.45),
                                       frame((6.8, 15.9, -9.4), (1, -0.6, 0), (0, 0, 1), 0.3, 0.2)], sheep_ear)

    # The cloud: one great billow with smaller ones breaking out of it, no two alike
    for n, (at, rx, ry, rz) in enumerate((((0, 13.0, 0.8), 7.6, 6.6, 9.2), ((0.6, 18.6, 1.6), 5.2, 3.4, 6.2),
                                          ((5.4, 14.6, -3.6), 4.0, 4.2, 4.4), ((-5.6, 15.4, -2.2), 3.9, 4.0, 4.8),
                                          ((5.8, 12.6, 4.6), 3.8, 3.8, 4.4), ((-5.6, 12.4, 5.2), 4.0, 4.2, 4.0),
                                          ((0, 13.2, -6.4), 5.0, 4.8, 3.8), ((-1.8, 17.2, 6.4), 4.2, 3.6, 3.8),
                                          ((2.2, 15.0, 8.4), 3.6, 3.6, 3.0))):
        rig.loft("billow%d" % n, "Fleece", puff(at, rx, ry, rz), fleece(7.5, 20.5, n))
    rig.loft("tuft", "Tail", puff((0, 13.8, 11.4), 2.3, 2.2, 2.3), fleece(9.0, 17.5, 20))
    rig.loft("cap", "HeadWool", puff((0.2, 19.2, -9.6), 3.3, 2.1, 2.9), fleece(15.5, 21.0, 21))
    rig.loft("curl", "HeadWool", puff((-0.8, 19.6, -11.8), 1.7, 1.4, 1.5), fleece(15.5, 21.0, 22))
    return rig


SHEEP_LEGS = ("ArmR", "ArmL", "LegR", "LegL")


def lower(leg):
    return leg[:3] + "Lower" + leg[3]


def sheep_clips():
    out = {}

    idle = out["idle"] = Clip(4.0, loop=True)
    idle.pos("Torso", (0, 0, 0, 0), (2.0, 0, -0.25, 0), (4.0, 0, 0, 0))
    idle.scale("Fleece", (0, 1, 1, 1), (1.0, 1.025, 1.02, 1.02), (2.0, 1, 1, 1), (3.0, 1.02, 1.03, 1.015), (4.0, 1, 1, 1))
    idle.rot("Head", (0, 0, 0, 0), (0.9, 3, 14, 0), (1.7, 2, 14, 0), (2.4, -2, -8, 0), (3.2, 0, -8, 3), (4.0, 0, 0, 0))
    idle.rot("EarR", (0, 0, 0, 0), (1.9, 0, 0, 0), (2.0, 0, 0, 22), (2.1, 0, 0, -8), (2.25, 0, 0, 0), (4.0, 0, 0, 0))
    idle.rot("EarL", (0, 0, 0, 0), (3.0, 0, 0, 0), (3.1, 0, 0, -22), (3.2, 0, 0, 8), (3.35, 0, 0, 0), (4.0, 0, 0, 0))
    idle.rot("Tail", (0, 0, 0, 0), (0.5, 0, 0, 0), (0.6, 0, 16, 0), (0.7, 0, -16, 0), (0.8, 0, 12, 0), (0.95, 0, 0, 0),
             (4.0, 0, 0, 0))

    walk = out["walk"] = Clip(0.9, loop=True)
    stride = [(24, 0), (12, 0), (0, 0), (-12, 0), (-24, -4), (-8, -38), (12, -34), (24, -10)]
    for leg, shift in (("ArmR", 0.0), ("LegL", 0.25), ("ArmL", 0.5), ("LegR", 0.75)):
        walk.rot(leg, *swing(0.9, stride, lambda v: (v[0], 0, 0), shift))
        walk.rot(lower(leg), *swing(0.9, stride, lambda v: (v[1], 0, 0), shift))
    walk.pos("Torso", *swing(0.9, [0, 0.4, 0, 0.4], lambda v: (0, v, 0)))
    walk.rot("Torso", *swing(0.9, [(0, 0, 2.5), (0, 0, 0), (0, 0, -2.5), (0, 0, 0)], lambda v: v))
    walk.rot("Head", *swing(0.9, [(3, 0, -2), (-2, 0, 0), (3, 0, 2), (-2, 0, 0)], lambda v: v))
    walk.scale("Fleece", *swing(0.9, [(1.02, 0.98, 1.02), (0.99, 1.03, 0.99)] * 2, lambda v: v))
    walk.rot("Tail", *swing(0.9, [(0, 9, 0), (0, 0, 0), (0, -9, 0), (0, 0, 0)], lambda v: v))

    # A rocking gallop between its bounds: the fleece lags a beat behind the body
    run = out["run"] = Clip(0.44, loop=True)
    gather = [(40, -30), (18, -4), (-14, 0), (-40, -6), (-30, -52), (10, -70)]
    for leg, shift in (("ArmR", 0.0), ("ArmL", 0.12), ("LegR", 0.5), ("LegL", 0.62)):
        run.rot(leg, *swing(0.44, gather, lambda v: (v[0], 0, 0), shift))
        run.rot(lower(leg), *swing(0.44, gather, lambda v: (v[1], 0, 0), shift))
    run.pos("Torso", *swing(0.44, [0, 1.6, 2.2, 1.0], lambda v: (0, v, 0)))
    run.rot("Torso", *swing(0.44, [(7, 0, 0), (0, 0, 0), (-7, 0, 0), (0, 0, 0)], lambda v: v))
    run.rot("Head", *swing(0.44, [(-8, 0, 0), (2, 0, 0), (8, 0, 0), (0, 0, 0)], lambda v: v))
    run.scale("Fleece", *swing(0.44, [(1.07, 0.9, 1.05), (1.0, 1.02, 1.0), (0.95, 1.1, 0.97), (1.0, 1.0, 1.0)], lambda v: v))
    for side, s in (("R", 1), ("L", -1)):
        run.rot("Ear" + side, *swing(0.44, [(0, 0, 26 * s), (0, 0, -12 * s)], lambda v: v))
    run.rot("Tail", *swing(0.44, [(24, 0, 0), (-10, 0, 0)], lambda v: v))

    # Coming down through the air on its own wool: puffed up, the legs paddling at nothing
    drift = out["float"] = Clip(2.0, loop=True)
    drift.rot("Torso", (0, 6, 0, 6), (1.0, 2, 0, -6), (2.0, 6, 0, 6))
    drift.scale("Fleece", (0, 1.14, 1.16, 1.12), (0.5, 1.18, 1.12, 1.15), (1.0, 1.14, 1.16, 1.12), (1.5, 1.18, 1.12, 1.15),
                (2.0, 1.14, 1.16, 1.12))
    drift.rot("Head", (0, -14, 0, 0), (0.5, -20, 16, 0), (1.0, -14, 0, 0), (1.5, -20, -16, 0), (2.0, -14, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        drift.rot("Ear" + side, (0, 0, 0, 34 * s), (1.0, 0, 0, 42 * s), (2.0, 0, 0, 34 * s))
    for leg, shift in (("ArmR", 0.0), ("LegL", 0.25), ("ArmL", 0.5), ("LegR", 0.75)):
        out_ = 14 if leg[3] == "R" else -14
        drift.rot(leg, *swing(2.0, [30, 0, -30, 0], lambda v, o=out_: (v, 0, o), shift))
        drift.rot(lower(leg), *swing(2.0, [-10, -46, -20, -4], lambda v: (v, 0, 0), shift))

    # Asleep it is a small cloud that came down on the grass
    sleep = out["sleep"] = Clip(4.0, loop=True)
    sleep.pos("Torso", (0, 0, -7.0, 0), (2.0, 0, -6.8, 0), (4.0, 0, -7.0, 0))
    sleep.rot("Torso", (0, 0, 0, 0), (4.0, 0, 0, 0))
    sleep.scale("Fleece", (0, 1.03, 0.96, 1.03), (2.0, 1.07, 1.03, 1.06), (4.0, 1.03, 0.96, 1.03))
    sleep.rot("Head", (0, -20, 26, 8), (2.0, -17, 26, 8), (4.0, -20, 26, 8))
    sleep.pos("Head", (0, 0, -2.6, 1.0), (2.0, 0, -2.4, 1.0), (4.0, 0, -2.6, 1.0))
    for leg in SHEEP_LEGS:
        upper, under = (84, -160) if leg[0] == "A" else (76, -156)
        sleep.rot(leg, (0, upper, 0, 0), (4.0, upper, 0, 0))
        sleep.rot(lower(leg), (0, under, 0, 0), (4.0, under, 0, 0))

    graze = out["graze"] = Clip(3.4)
    graze.rot("Torso", (0, 0, 0, 0), (0.5, -9, 0, 0), (2.9, -9, 0, 0), (3.4, 0, 0, 0))
    graze.pos("Torso", (0, 0, 0, 0), (0.5, 0, -0.9, 0), (2.9, 0, -0.9, 0), (3.4, 0, 0, 0))
    graze.rot("Head", (0, 0, 0, 0), (0.5, -62, 0, 0), (0.8, -66, 9, 0), (1.05, -58, 11, 0), (1.35, -66, 4, 0),
              (1.6, -58, -3, 0), (1.9, -66, -9, 0), (2.15, -58, -10, 0), (2.5, -66, -4, 0), (2.8, -58, 0, 0), (3.4, 0, 0, 0))
    graze.pos("Head", (0, 0, 0, 0), (0.5, 0, -4.6, -1.0), (2.8, 0, -4.6, -1.0), (3.4, 0, 0, 0))
    for leg in ("ArmR", "ArmL"):
        s = 1 if leg[3] == "R" else -1
        graze.rot(leg, (0, 0, 0, 0), (0.5, 19, 0, 5 * s), (2.9, 19, 0, 5 * s), (3.4, 0, 0, 0))
        graze.rot(lower(leg), (0, 0, 0, 0), (0.5, -20, 0, 0), (2.9, -20, 0, 0), (3.4, 0, 0, 0))
    for leg in ("LegR", "LegL"):
        graze.rot(leg, (0, 0, 0, 0), (0.5, 9, 0, 0), (2.9, 9, 0, 0), (3.4, 0, 0, 0))
    graze.rot("Tail", (0, 0, 0, 0), (1.2, 0, 18, 0), (1.35, 0, -18, 0), (1.5, 0, 14, 0), (1.7, 0, 0, 0), (3.4, 0, 0, 0))

    alert = out["alert"] = Clip(1.3)
    alert.rot("Head", (0, 0, 0, 0), (0.15, 20, 0, 0), (0.6, 16, 0, 6), (0.9, 16, 0, -6), (1.3, 0, 0, 0))
    alert.pos("Head", (0, 0, 0, 0), (0.15, 0, 1.3, 0), (0.9, 0, 1.1, 0), (1.3, 0, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        alert.rot("Ear" + side, (0, 0, 0, 0), (0.12, 0, 0, 40 * s), (0.9, 0, 0, 30 * s), (1.3, 0, 0, 0))
    alert.scale("Fleece", (0, 1, 1, 1), (0.14, 0.96, 1.08, 0.97), (0.3, 1.04, 0.98, 1.03), (0.5, 1, 1, 1), (1.3, 1, 1, 1))

    # One bound: down on bent legs, up with all four off the ground at once, and stretched for the landing
    hop = out["hop"] = Clip(0.8)
    hop.pos("Torso", (0, 0, 0, 0), (0.07, 0, -1.4, 0), (0.2, 0, 0.8, 0), (0.8, 0, 0, 0))
    hop.rot("Torso", (0, 0, 0, 0), (0.12, 12, 0, 0), (0.35, 4, 0, 0), (0.62, -9, 0, 0), (0.8, 0, 0, 0))
    hop.scale("Fleece", (0, 1, 1, 1), (0.07, 1.14, 0.8, 1.1), (0.2, 0.9, 1.2, 0.92), (0.4, 1.04, 0.98, 1.03),
              (0.62, 0.98, 1.06, 0.98), (0.8, 1, 1, 1))
    for leg in SHEEP_LEGS:
        fore = leg[0] == "A"
        hop.rot(leg, (0, 0, 0, 0), (0.07, 24 if fore else 26, 0, 0), (0.18, -26, 0, 0), (0.38, 46 if fore else 34, 0, 0),
                (0.64, 26 if fore else -8, 0, 0), (0.8, 0, 0, 0))
        hop.rot(lower(leg), (0, 0, 0, 0), (0.07, -46, 0, 0), (0.18, -2, 0, 0), (0.38, -92, 0, 0), (0.64, -8, 0, 0),
                (0.8, 0, 0, 0))
    for side, s in (("R", 1), ("L", -1)):
        hop.rot("Ear" + side, (0, 0, 0, 0), (0.15, 0, 0, -34 * s), (0.45, 0, 0, 44 * s), (0.8, 0, 0, 0))
    hop.rot("Tail", (0, 0, 0, 0), (0.15, -26, 0, 0), (0.45, 34, 0, 0), (0.8, 0, 0, 0))

    # The wool comes off and the cold gets in: a shudder from nose to tail
    shorn = out["shorn"] = Clip(0.9)
    shake = [(0.1, 7), (0.18, -9), (0.26, 9), (0.34, -9), (0.42, 7), (0.5, -5), (0.6, 3)]
    shorn.rot("Head", (0, 0, 0, 0), *[(t, 4, v * 1.6, v) for t, v in shake], (0.9, 0, 0, 0))
    shorn.rot("Torso", (0, 0, 0, 0), *[(t + 0.05, 0, 0, v) for t, v in shake], (0.9, 0, 0, 0))
    shorn.pos("Torso", (0, 0, 0, 0), (0.1, 0, -0.9, 0), (0.6, 0, -0.5, 0), (0.9, 0, 0, 0))

    hurt = out["hurt"] = Clip(0.4)
    hurt.rot("Head", (0, 0, 0, 0), (0.09, 18, 0, 10), (0.4, 0, 0, 0))
    hurt.rot("Torso", (0, 0, 0, 0), (0.09, 6, 0, -5), (0.4, 0, 0, 0))

    # Over on its back, the legs in the air, and the wool goes out like a breath
    death = out["death"] = Clip(1.0)
    death.pos("Torso", (0, 0, 0, 0), (0.25, 0, 3.0, 0), (0.55, 0, -2.0, 0), (0.65, 0, -1.2, 0), (0.75, 0, -2.0, 0), (1.0, 0, -2, 0))
    death.rot("Torso", (0, 0, 0, 0), (0.25, 0, 0, 40), (0.55, 0, 0, 92), (1.0, 0, 0, 92))
    death.scale("Fleece", (0, 1, 1, 1), (0.25, 1.08, 1.08, 1.08), (0.6, 1.1, 0.9, 1.08), (1.0, 0.94, 0.86, 0.94))
    death.rot("Head", (0, 0, 0, 0), (0.3, 20, 0, 0), (0.7, -12, 0, -14), (1.0, -14, 0, -16))
    for leg in SHEEP_LEGS:
        ahead = 24 if leg[0] == "A" else -20
        death.rot(leg, (0, 0, 0, 0), (0.3, ahead * 1.6, 0, 0), (1.0, ahead, 0, 0))
        death.rot(lower(leg), (0, 0, 0, 0), (0.3, -50, 0, 0), (1.0, -16, 0, 0))

    spawn = out["spawn"] = Clip(0.6)
    spawn.scale("Fleece", (0, 0.5, 0.5, 0.5), (0.35, 1.12, 1.12, 1.12), (0.6, 1, 1, 1))
    spawn.pos("Torso", (0, 0, 5, 0), (0.4, 0, -0.8, 0), (0.6, 0, 0, 0))
    return out


# ==== the shrine fox =================================================================================

FUR = ramp("70728e 9496ad b4b6c9 cbccd8 dedcda")
VERMILION = ramp("6e1f2c a83238 d3553f ec8a63")
SOCK = ramp("4a4d68 666a88 8488a4")
FLAME = ramp("7cc4ef a9e1fa e2f8ff")
GOLD = ramp("7a4a1c c08a2c edcb66")
FOX_EYE = ramp("f0c24a 14121c")

FOX_FORE, FOX_HIND = -5.0, 5.2


def pelt(low, high, seed=0):
    """Short pale fur: staggered strokes that run down the body, shaded toward the belly."""
    def paint(t):
        a, b = grid(t)
        lift = (t.py - low) / (high - low)
        tone = 2 + round(2.0 * max(0.0, min(1.0, lift)))
        if t.ny < -0.5:
            tone -= 1
        shift = hash2(a, 17, seed) % 5
        stroke = (b + shift) % 5
        if stroke == 0:
            tone -= 1
        elif stroke == 3 and hash2(a, b // 5, seed) % 3 == 0:
            tone += 1
        return pick(FUR, tone)
    return paint


def fox_head(t):
    a, b = grid(t)
    x = abs(t.px)
    if t.pz < -15.8 and t.ny > -0.5:
        return SOCK[0]
    # The shrine's marks: two strokes over the brow and a line swept back from each eye
    if t.ny > 0.35 and -11.6 < t.pz < -9.0 and 0.5 < x < 1.0 + (t.pz + 11.6) * 0.18:
        return VERMILION[2 if t.pz < -10.4 else 1]
    if x > 1.4 and abs(t.ny) < 0.8 and -11.2 < t.pz < -8.2 and abs(t.py - (17.0 - (t.pz + 11.2) * 0.35)) < 0.3:
        return VERMILION[1]
    if t.pz < -13:
        return FUR[4 if t.ny > 0.3 else 2 if t.ny < -0.5 else 3]
    tone = 4 if t.ny > 0.3 else 1 if t.ny < -0.6 else 3
    if hash2(a // 2, b, 23) % 6 == 0:
        tone -= 1
    return FUR[max(0, tone)]


def fox_ear(t):
    if t.py > 23.0:
        return SOCK[0 if t.nz < 0 else 1]
    if t.nz < -0.5:
        inner = 0.35 + (24.6 - t.py) * 0.13
        middle = 1.9 + (t.py - 18.8) * 0.14
        if abs(abs(t.px) - middle) < inner:
            return VERMILION[1 if t.py < 20.2 else 2]
        return FUR[3]
    return FUR[2 if math.floor(t.py * 2) % 3 == 0 else 3]


def fox_eye(t):
    return FOX_EYE[1 if t.x == 1 else 0] if abs(t.nx) > 0.5 else VERMILION[0]


def fox_leg(t):
    """A slim leg in a smoke-gray sock with a ragged hem."""
    a, b = grid(t)
    hem = 4.6 + (hash2(a, 41) % 3) * 0.5
    if t.py < 0.9:
        return SOCK[0]
    if t.py < hem:
        return SOCK[2 if t.nz < -0.5 or t.ny > 0.5 else 1 if b % 5 else 0]
    return FUR[3 if t.nz < -0.5 else 2 if b % 4 else 1]


def brush(points, tip):
    """A tail's long hair: strokes along it, a band of red, and a flame from there to the end."""
    start, end = points[0], points[-1]
    axis = kit.unit(kit.sub(end, start))
    length = kit.dot(kit.sub(end, start), axis)

    def paint(t):
        s = kit.dot(kit.sub([t.px, t.py, t.pz], start), axis) / length
        a, b = math.floor(t.x), math.floor(s * length * 2)
        ragged = (hash2(a, 7, tip) % 4) * 0.022
        if s > 0.68 + ragged:
            return FLAME[2 if s > 0.88 else 1 if (b + a) % 4 else 0]
        if s > 0.61 + ragged:
            return VERMILION[2 if a % 3 else 1]
        tone = 3 if t.ny > -0.2 else 2
        stroke = (b + hash2(a, 3, tip) % 7) % 7
        if stroke in (0, 1):
            tone -= 1
        elif stroke == 4:
            tone += 1
        return pick(FUR, tone)
    return paint


def cord(t):
    return VERMILION[2 if (t.x + t.y) % 3 == 0 else 1]


def bell(t):
    if t.py < 11.0 and abs(t.px) < 0.3:
        return GOLD[0]
    return GOLD[2 if t.ny > 0.5 or t.x == 0 else 1]


def paper(t):
    return FUR[4 if t.y % 3 else 2]


TAILS = {"Tail": ((0, 12.8, 7.4), (0, 15.8, 12.2), (0, 20.8, 15.6), (0, 29.0, 15.4)),
         "TailR": ((0.8, 12.4, 7.4), (4.6, 14.2, 12.2), (9.2, 18.0, 15.2), (13.4, 25.2, 15.6))}
TAILS["TailL"] = tuple((-x, y, z) for x, y, z in TAILS["TailR"])


def fox():
    rig = kit.Rig("shrine_fox", 256, mob.DENSITY)
    rig.bone("Torso", (0, 11, 0))
    rig.bone("Neck", (0, 12.6, -5.8), "Torso")
    rig.bone("Head", (0, 16.6, -8.8), "Neck")
    for side, s in (("R", 1), ("L", -1)):
        rig.bone("Ear" + side, (1.8 * s, 18.8, -9.2), "Head")
        rig.bone("Arm" + side, (2.0 * s, 10.6, FOX_FORE), "Torso")
        rig.bone("ArmLower" + side, (2.0 * s, 5.4, FOX_FORE), "Arm" + side)
        rig.bone("Leg" + side, (2.0 * s, 11.2, FOX_HIND), "Torso")
        rig.bone("LegLower" + side, (2.0 * s, 6.0, FOX_HIND - 0.8), "Leg" + side)
    for name, points in TAILS.items():
        rig.bone(name, points[0], "Torso")
        rig.bone(name + "Mid", points[1], name)
        rig.bone(name + "Tip", points[2], name + "Mid")

    fur = pelt(7.5, 14.5)
    rig.loft("body", "Torso", [barrel(-7.4, 11.6, 2.0, 2.4), barrel(-4.4, 11.0, 2.8, 3.5), barrel(1.6, 11.6, 2.2, 2.5),
                               barrel(5.6, 11.4, 2.6, 2.9), barrel(8.0, 12.2, 1.3, 1.5)], fur)
    rig.loft("neck", "Neck", [frame((0, 11.8, -5.2), (0, 1, -0.75), (1, 0, 0), 2.3, 2.7),
                              frame((0, 14.6, -7.4), (0, 1, -0.75), (1, 0, 0), 1.9, 2.1),
                              frame((0, 17.0, -8.8), (0, 1, -0.6), (1, 0, 0), 1.6, 1.8)], pelt(10, 15, 3))
    # The ruff hangs in points over its chest
    for n, (x, drop) in enumerate(((0, 8.6), (1.5, 9.8), (-1.5, 9.8))):
        rig.plate("ruff%d" % n, "Neck", [(x - 1.2, 13.4, -8.2), (x + 1.2, 13.4, -8.2), (x, drop, -7.6)], 0.4, pelt(8, 12, 5 + n), axis=2)
    rig.loft("skull", "Head", [barrel(-7.4, 17.0, 1.9, 1.7), barrel(-9.6, 17.3, 2.7, 2.3), barrel(-12.0, 16.9, 2.1, 1.8),
                               barrel(-13.2, 16.3, 1.15, 1.05), barrel(-16.4, 15.8, 0.75, 0.65)], fox_head)
    mob.plate_pair(rig, "cheek", "Head", [(2.3, 17.6, -9.6), (4.3, 14.9, -8.2), (1.8, 15.2, -9.8)], 0.35, pelt(14, 17, 9), axis=2)
    mob.box_pair(rig, "eye", "Head", (1.9, 16.9, -12.2), (2.45, 17.5, -11.0), fox_eye)
    mob.plate_pair(rig, "ear", "Ear*", [(0.6, 18.7, -9.5), (3.2, 18.3, -9.1), (2.7, 25.0, -8.9)], 0.5, fox_ear, axis=2)

    mob.loft_pair(rig, "foreleg", "Arm*", [octagon((2.0, 5.2, FOX_FORE), 0.7, 0.8), octagon((2.0, 11.4, FOX_FORE), 1.0, 1.7)],
                  fox_leg)
    mob.loft_pair(rig, "forearm", "ArmLower*", [octagon((2.0, 0.6, FOX_FORE), 0.6, 0.6), octagon((2.0, 5.6, FOX_FORE), 0.7, 0.8)],
                  fox_leg)
    mob.box_pair(rig, "forepaw", "ArmLower*", (1.25, 0, FOX_FORE - 1.6), (2.75, 1.0, FOX_FORE + 0.7), fox_leg)
    mob.loft_pair(rig, "thigh", "Leg*", [octagon((2.0, 5.8, FOX_HIND - 0.8), 0.8, 1.0), octagon((2.0, 9.0, FOX_HIND + 0.1), 1.25, 2.1),
                                         octagon((2.0, 12.4, FOX_HIND), 1.2, 1.9)], fox_leg)
    mob.loft_pair(rig, "hock", "LegLower*", [frame((2.0, 6.2, FOX_HIND - 0.9), (0, -1, 0.7), (1, 0, 0), 0.75, 0.9),
                                             frame((2.0, 3.2, FOX_HIND + 1.6), (0, -1, 0.3), (1, 0, 0), 0.6, 0.65),
                                             frame((2.0, 0.6, FOX_HIND + 0.9), (0, -1, -0.2), (1, 0, 0), 0.6, 0.6)], fox_leg)
    mob.box_pair(rig, "hindpaw", "LegLower*", (1.25, 0, FOX_HIND - 0.8), (2.75, 1.0, FOX_HIND + 1.6), fox_leg)

    # A red cord round its neck with a bell and two folded papers: somebody's shrine still counts on it
    rig.loft("cord", "Neck", [frame((0, 13.0, -6.2), (0, 1, -0.75), (1, 0, 0), 2.35, 2.75),
                              frame((0, 13.8, -6.8), (0, 1, -0.75), (1, 0, 0), 2.25, 2.6)], cord)
    rig.box("bell", "Neck", (-0.8, 10.6, -9.9), (0.8, 12.2, -8.5), bell, bottom=1.15, top=0.7)
    mob.plate_pair(rig, "paper", "Neck", [(1.5, 12.7, -8.9), (2.5, 12.9, -8.4), (3.0, 10.2, -8.5), (1.9, 10.0, -9.0)], 0.12, paper,
                   axis=2)

    for name, (p0, p1, p2, p3) in TAILS.items():
        across = (0, 0, 1) if name == "Tail" else (0, 1, -0.4)
        side = (1, 0, 0) if name == "Tail" else across
        hair = brush((p0, p3), len(name) + ord(name[-1]))
        mid = [(p1[i] + p2[i]) / 2 for i in range(3)]
        d01, d12, d23 = kit.sub(p1, p0), kit.sub(p2, p1), kit.sub(p3, p2)
        bend1, bend2 = [a + b for a, b in zip(d01, d12)], [a + b for a, b in zip(d12, d23)]
        belly = [(p2[i] * 0.55 + p3[i] * 0.45) for i in range(3)]
        rig.loft("root", name, [frame(p0, d01, side, 0.8, 0.8), frame(p1, bend1, side, 1.5, 1.5)], hair)
        rig.loft("hair", name + "Mid", [frame(p1, bend1, side, 1.45, 1.45), frame(mid, d12, side, 2.1, 2.1),
                                        frame(p2, bend2, side, 2.4, 2.4)], hair)
        rig.loft("flame", name + "Tip", [frame(p2, bend2, side, 2.35, 2.35), frame(belly, d23, side, 2.0, 2.0),
                                         frame(p3, d23, side, 0.0, 0.0)], hair, caps=(True, False))
    return rig


FOX_TAILS = ("Tail", "TailR", "TailL")


def sway(clip, reach, base=(0.0, 0.0), spread=0.0, cycles=1):
    """The three tails breathing in turn: base is the pitch of the root and of the rest, spread fans the outer two."""
    length, steps = clip.length, 8 * cycles
    for n, name in enumerate(FOX_TAILS):
        s = (0, 1, -1)[n]
        for depth, part in enumerate(("", "Mid", "Tip")):
            lag = 0.12 * depth + 0.19 * n
            pitch = base[0] if depth == 0 else base[1]
            clip.rot(name + part, *[(length * i / steps,
                                     pitch + reach * 0.5 * math.sin(math.tau * (cycles * i / steps - lag)),
                                     (reach * (0.7 + 0.35 * depth)) * math.sin(math.tau * (cycles * i / steps - lag - 0.2)),
                                     s * spread * (1 if depth == 0 else 0.25)) for i in range(steps + 1)])


SIT = {"Torso": (42, 0, 0), "Neck": (-22, 0, 0), "Head": (-16, 0, 0), "ArmR": (-42, 0, 0), "ArmL": (-42, 0, 0),
       "LegR": (38, 0, 8), "LegL": (38, 0, -8), "LegLowerR": (-122, 0, 0), "LegLowerL": (-122, 0, 0)}
SIT_DROP = (0, -3.9, 0.6)


def fox_clips():
    out = {}

    idle = out["idle"] = Clip(3.6, loop=True)
    idle.pos("Torso", (0, 0, 0, 0), (1.8, 0, -0.2, 0), (3.6, 0, 0, 0))
    idle.rot("Neck", (0, 0, 0, 0), (1.2, 2, 6, 0), (2.4, -1, -5, 0), (3.6, 0, 0, 0))
    idle.rot("Head", (0, 0, 0, 0), (1.2, 0, 10, 0), (1.9, 0, 10, 4), (2.4, 0, -9, 0), (3.6, 0, 0, 0))
    idle.rot("EarR", (0, 0, 0, 0), (1.5, 0, 0, 0), (1.58, 0, -22, 10), (1.7, 0, 0, 0), (3.6, 0, 0, 0))
    idle.rot("EarL", (0, 0, 0, 0), (2.7, 0, 0, 0), (2.78, 0, 22, -10), (2.9, 0, 0, 0), (3.6, 0, 0, 0))
    sway(idle, 7)

    walk = out["walk"] = Clip(0.72, loop=True)
    stride = [(26, 0), (13, 0), (0, 0), (-13, 0), (-26, -6), (-8, -46), (14, -40), (27, -12)]
    for leg, shift in (("ArmR", 0.0), ("LegL", 0.08), ("ArmL", 0.5), ("LegR", 0.58)):
        gain = 1.0 if leg[0] == "A" else 0.6
        walk.rot(leg, *swing(0.72, stride, lambda v: (v[0], 0, 0), shift))
        walk.rot(lower(leg), *swing(0.72, stride, lambda v, g=gain: (v[1] * g, 0, 0), shift))
    walk.pos("Torso", *swing(0.72, [0, 0.35, 0, 0.35], lambda v: (0, v, 0)))
    walk.rot("Torso", *swing(0.72, [(0, 2, 1.5), (0, 0, 0), (0, -2, -1.5), (0, 0, 0)], lambda v: v))
    walk.rot("Neck", *swing(0.72, [(-8, -2, 0), (-10, 0, 0), (-8, 2, 0), (-10, 0, 0)], lambda v: v))
    walk.rot("Head", (0, 6, 0, 0), (0.72, 6, 0, 0))
    sway(walk, 8, base=(8, 5))

    # Low and long: the spine opens and closes, the tails stream straight out behind
    run = out["run"] = Clip(0.42, loop=True)
    bound = [(52, -30), (26, 0), (-10, 0), (-44, -8), (-52, -52), (6, -84)]
    for leg, shift in (("ArmR", 0.0), ("ArmL", 0.1), ("LegR", 0.52), ("LegL", 0.62)):
        gain = 1.0 if leg[0] == "A" else 0.65
        run.rot(leg, *swing(0.42, bound, lambda v: (v[0], 0, 0), shift))
        run.rot(lower(leg), *swing(0.42, bound, lambda v, g=gain: (v[1] * g, 0, 0), shift))
    run.pos("Torso", *swing(0.42, [-1.0, 0.4, 1.0, 0.2], lambda v: (0, v, 0)))
    run.rot("Torso", *swing(0.42, [(8, 0, 0), (0, 0, 0), (-8, 0, 0), (0, 0, 0)], lambda v: v))
    run.rot("Neck", *swing(0.42, [(-38, 0, 0), (-32, 0, 0), (-26, 0, 0), (-32, 0, 0)], lambda v: v))
    run.rot("Head", *swing(0.42, [(22, 0, 0), (24, 0, 0), (26, 0, 0), (24, 0, 0)], lambda v: v))
    for side, s in (("R", 1), ("L", -1)):
        run.rot("Ear" + side, (0, 34, 0, 6 * s), (0.42, 34, 0, 6 * s))
    sway(run, 8, base=(26, 14), spread=-8)

    # It sits with its forelegs together and its tails fanned up behind it, and waits
    sit = out["sit"] = Clip(4.0, loop=True)
    for bone, (x, y, z) in SIT.items():
        if bone not in ("Neck", "Head"):
            sit.rot(bone, (0, x, y, z), (4.0, x, y, z))
    x, y, z = SIT_DROP
    sit.pos("Torso", (0, x, y, z), (2.0, x, y - 0.15, z), (4.0, x, y, z))
    sit.rot("Neck", (0, -22, 0, 0), (2.0, -20, 0, 0), (4.0, -22, 0, 0))
    sit.rot("Head", (0, -16, 0, 0), (1.0, -16, 0, 9), (1.8, -16, 0, 9), (2.3, -16, 0, 0), (4.0, -16, 0, 0))
    sit.rot("EarR", (0, 0, 0, 0), (3.0, 0, 0, 0), (3.08, 0, -24, 10), (3.2, 0, 0, 0), (4.0, 0, 0, 0))
    sway(sit, 8, base=(-44, 4), spread=-10)

    # Half way along it stops and looks over its shoulder
    back = out["look_back"] = Clip(2.0)
    still(back, "ArmR", "ArmL", "LegR", "LegL")
    back.rot("Torso", (0, 0, 0, 0), (0.35, 0, 12, 0), (1.6, 0, 12, 0), (2.0, 0, 0, 0))
    back.rot("Neck", (0, 0, 0, 0), (0.35, 6, 62, 6), (1.6, 6, 62, 6), (2.0, 0, 0, 0))
    back.rot("Head", (0, 0, 0, 0), (0.4, 0, 62, 0), (0.9, 0, 64, 12), (1.25, 0, 62, 0), (1.6, 0, 62, 0), (2.0, 0, 0, 0))
    back.rot("EarR", (0, 0, 0, 0), (0.8, 0, 0, 0), (0.88, 0, -20, 10), (1.0, 0, 0, 0), (2.0, 0, 0, 0))

    # Nose down, both forepaws throwing earth back between its legs; then it straightens up over what it found
    dig = out["dig"] = Clip(3.0)
    dig.pos("Torso", (0, 0, 0, 0), (0.35, 0, -2.6, 1.0), (2.2, 0, -3.2, 1.0), (2.6, 0, 0, 0), (3.0, 0, 0, 0))
    dig.rot("Torso", (0, 0, 0, 0), (0.35, -20, 0, 0), *[(0.5 + 0.17 * n, -21 - n * 0.4, 0, 3 if n % 2 else -3) for n in range(10)],
            (2.2, -24, 0, 0), (2.6, 0, 0, 0), (3.0, 0, 0, 0))
    dig.rot("Neck", (0, 0, 0, 0), (0.35, -30, 0, 0), (2.2, -34, 0, 0), (2.6, 4, 0, 0), (3.0, 0, 0, 0))
    dig.rot("Head", (0, 0, 0, 0), (0.35, 6, 0, 0), (1.2, 4, 10, 0), (1.7, 4, -10, 0), (2.2, 0, 0, 0), (2.6, -8, 0, 8), (3.0, 0, 0, 0))
    for leg, first in (("ArmR", 0.4), ("ArmL", 0.57)):
        keys, shins = [(0, 0, 0, 0)], [(0, 0, 0, 0)]
        for n in range(5):
            t = first + n * 0.34
            keys += [(round(t, 3), 58, 0, 0), (round(t + 0.13, 3), -8, 0, 0)]
            shins += [(round(t, 3), -44, 0, 0), (round(t + 0.13, 3), -66, 0, 0)]
        dig.rot(leg, *keys, (2.6, 0, 0, 0), (3.0, 0, 0, 0))
        dig.rot(lower(leg), *shins, (2.6, 0, 0, 0), (3.0, 0, 0, 0))
    for side in "RL":
        dig.rot("Leg" + side, (0, 0, 0, 0), (0.35, 34, 0, 0), (2.2, 40, 0, 0), (2.6, 0, 0, 0), (3.0, 0, 0, 0))
        dig.rot("LegLower" + side, (0, 0, 0, 0), (0.35, -26, 0, 0), (2.2, -32, 0, 0), (2.6, 0, 0, 0), (3.0, 0, 0, 0))
    dig.event(2.2, "unearth", hard=False)

    # Gone: it gathers itself, turns once in the air and is not there any more
    vanish = out["vanish"] = Clip(0.9)
    vanish.pos("Torso", (0, 0, 0, 0), (0.2, 0, -3.0, 0), (0.45, 0, 6.0, -3), (0.8, 0, 14.0, -4), (0.9, 0, 14, -4))
    vanish.rot("Torso", (0, 0, 0, 0), (0.2, 6, 0, 0), (0.45, 24, 100, 0), (0.8, 10, 330, 0), (0.9, 0, 360, 0))
    vanish.scale("Torso", (0, 1, 1, 1), (0.2, 1.05, 0.95, 1.05), (0.42, 0.95, 1.05, 0.95), (0.8, 0.02, 0.02, 0.02),
                 (0.9, 0.02, 0.02, 0.02))
    for leg in SHEEP_LEGS:
        fore = leg[0] == "A"
        vanish.rot(leg, (0, 0, 0, 0), (0.2, 30, 0, 0), (0.45, 50 if fore else -40, 0, 0), (0.9, 60 if fore else 40, 0, 0))
        vanish.rot(lower(leg), (0, 0, 0, 0), (0.2, -50, 0, 0), (0.45, -30, 0, 0), (0.9, -90, 0, 0))
    vanish.event(0.85, "gone", hard=False)

    hurt = out["hurt"] = Clip(0.35)
    hurt.rot("Torso", (0, 0, 0, 0), (0.08, 8, 0, 6), (0.35, 0, 0, 0))
    hurt.rot("Head", (0, 0, 0, 0), (0.08, 14, 12, 0), (0.35, 0, 0, 0))

    # It lies down on its side as if to sleep
    death = out["death"] = Clip(1.0)
    death.pos("Torso", (0, 0, 0, 0), (0.3, 0, -1.5, 0), (0.65, 0, -8.2, 0), (1.0, 0, -8.2, 0))
    death.rot("Torso", (0, 0, 0, 0), (0.3, -6, 0, 24), (0.65, 0, 0, 84), (1.0, 0, 0, 84))
    death.rot("Neck", (0, 0, 0, 0), (0.6, -20, 0, 0), (1.0, -34, 0, 0))
    for leg in SHEEP_LEGS:
        ahead = 30 if leg[0] == "A" else -6
        death.rot(leg, (0, 0, 0, 0), (0.65, ahead, 0, 0), (1.0, ahead, 0, 0))
        death.rot(lower(leg), (0, 0, 0, 0), (0.65, -30, 0, 0), (1.0, -30, 0, 0))
    for n, name in enumerate(FOX_TAILS):
        death.rot(name, (0, 0, 0, 0), (0.7, -30, 0, 0), (1.0, -36, 0, 0))

    spawn = out["spawn"] = Clip(0.7)
    spawn.scale("Torso", (0, 0.05, 0.05, 0.05), (0.4, 1.04, 1.04, 1.04), (0.7, 1, 1, 1))
    spawn.pos("Torso", (0, 0, 9, 0), (0.4, 0, -1.4, 0), (0.7, 0, 0, 0))
    spawn.rot("Torso", (0, 0, 180, 0), (0.4, 0, 6, 0), (0.7, 0, 0, 0))
    return out


if __name__ == "__main__":
    mob.save(manta(), manta_clips(), glow=GLOW)
    mob.save(sheep(), sheep_clips())
    mob.save(fox(), fox_clips(), glow=FLAME)
