#!/usr/bin/env python3
"""Writes the Magma Elemental's fight clips into assets/models/entity/magma_elemental.bbmodel.

The model's geometry, skin and its `idle` and `hurt` clips were authored in Blockbench and are left alone; this script
owns every other clip (the ones the fight plays, `MagmaMove` in code, plus the `under` and `spent` loops and `death`) and
replaces them by name, so it can be re-run. Poses are written as (Arm, ArmLower, Hand z) triples for the right arm
and mirrored for the left; a clip's left-handed twin is the whole clip mirrored.

Run from the repo root:  python -I tools/generate-magma-elemental-clips.py
"""
import json
import pathlib
import uuid

MODEL = pathlib.Path(__file__).resolve().parent.parent / "OpenGLTest/assets/models/entity/magma_elemental.bbmodel"
NAMESPACE = uuid.UUID("6f0c2a6e-3c1d-4a53-9a55-7c1f2b0e51aa")

# --- Arm poses, right arm: (ArmR, ArmLowerR, HandR z). y swings the arm forward, z lifts it (negative: down).
IDLE = ((0, 30.64, -36.33), (0, 38.98, -9.14), -22)
IDLE_L = ((0, 32.17, -32.15), (0, 38.05, -3.49), -14)      # the left arm's idle, in right-arm form
HIGH = ((0, -20.43, 64.8), (0, 34.07, 19.06), -25)         # one arm wound up and back
HIGHER = ((0, -27, 68), (0, 30, 22), -38)
DOWN = ((0, 64.76, -45), (0, 5.58, -14.61), 10)            # one fist on the ground ahead
OVER = ((0, 5.91, 50.04), (0, 6.78, 36.47), -40)           # a fist overhead
OVER_TOP = ((0, 2, 58), (0, 5, 40), -46)
FEINT = ((0, 20, 34), (0, 8, 24), -30)                     # overhead, dipped as if to strike
DOWN2 = ((0, 74.34, -48.01), (0, 2.99, -17.15), 10)        # both fists on the ground ahead
WIDE = ((0, -30.08, -10.01), (0, 15.79, -24.97), -30)      # thrown wide
WIDE2 = ((0, -34.28, -3.49), (0, 16.94, -26.67), -36)
HANG = ((0, 8.68, -75.26), (0, 0.52, -20.33), 0)           # down at the side
BACK = ((0, -23.35, -32.66), (0, 16.8, 15.75), 0)          # drawn back low for a sweep
BACK2 = ((0, -30, -36), (0, 14, 18), 0)
MID = ((0, 45.09, -27.3), (0, 13.03, -2.49), 0)            # a sweep passing the front
THRU = ((0, 68.62, -105.95), (0, -6.99, -31.92), -15)      # a sweep followed through
GUARD = ((0, -12.24, -40.6), (0, 40.28, -21.31), -20)      # the idle arm tucked in
RAISED = ((0, -25, 42), (0, 10, 30), -30)                  # raised wide and high
HALF_UP = ((0, 10, 35), (0, 6.78, 25), -30)
PLUNGE = ((0, 25, -72), (0, 5, -15), 0)                    # fists driven into the lava beside the body
TORN = ((0, -10, -60), (0, 5, -25), 10)                    # torn down to the sides
PROP = ((0, 55, -62), (0, 5, -10), 20)                     # propped on the fists, slumped
CLUTCH = ((0, 70, -20), (0, 40, 0), -10)                   # crossed over the chest
BRACE = ((0, -18, -30), (0, 30, -22), -24)                 # braced for a spit


def mirror(v):
    """A rotation or pose mirrored left for right."""
    if isinstance(v, tuple) and len(v) == 3 and isinstance(v[0], tuple):
        return (mirror(v[0]), mirror(v[1]), -v[2])
    return (v[0], -v[1], -v[2])


class Clip:
    def __init__(self, name, length, loop="once"):
        self.name, self.length, self.loop = name, length, loop
        self.tracks = {}   # (bone, channel) -> [(time, (x, y, z))]
        self.events = []   # (time, name)

    def key(self, bone, channel, time, value):
        self.tracks.setdefault((bone, channel), []).append((round(time, 3), tuple(value)))
        return self

    def rot(self, bone, *keys):
        for time, value in keys:
            self.key(bone, "rotation", time, value)
        return self

    def scale(self, bone, *keys):
        for time, value in keys:
            self.key(bone, "scale", time, value)
        return self

    def pos(self, bone, *keys):
        for time, value in keys:
            self.key(bone, "position", time, value)
        return self

    def arm(self, side, *keys):
        """Keys one arm: (time, pose) with the pose in right-arm form; side 'R' or 'L'."""
        for time, pose in keys:
            upper, lower, hand = pose if side == "R" else mirror(pose)
            self.key("Arm" + side, "rotation", time, upper)
            self.key("ArmLower" + side, "rotation", time, lower)
            self.key("Hand" + side, "rotation", time, (0, 0, hand))
        return self

    def arms(self, *keys):
        return self.arm("R", *keys).arm("L", *keys)

    def spine(self, *keys):
        """Keys the spine: (time, waist x, chest x, head x, jaw x) with optional (yaw, roll) of waist and head."""
        for key in keys:
            time, waist, chest, head, jaw = key[:5]
            yaw = key[5] if len(key) > 5 else 0
            roll = key[6] if len(key) > 6 else 0
            self.key("Waist", "rotation", time, (waist, yaw, roll))
            self.key("Chest", "rotation", time, (chest, yaw * 0.5, roll * 0.75))
            self.key("Head", "rotation", time, (head, -yaw * 0.75, 0))
            self.key("Jaw", "rotation", time, (jaw, 0, 0))
        return self

    def event(self, time, name):
        self.events.append((time, name))
        return self

    def mirrored(self, name):
        twin = Clip(name, self.length, self.loop)
        swap = {"R": "L", "L": "R"}
        for (bone, channel), keys in self.tracks.items():
            other = bone[:-1] + swap[bone[-1]] if bone[-1] in swap and bone[:-1] in ("Arm", "ArmLower", "Hand") else bone
            for time, value in keys:
                twin.key(other, channel, time, mirror(value) if channel == "rotation" else value)
        twin.events = list(self.events)
        # Each arm starts and ends on its own idle, which is not the other's mirrored
        for key in [k for k in twin.tracks if k[0][:-1] in ("Arm", "ArmLower", "Hand")]:
            twin.tracks[key] = [(time, value) for time, value in twin.tracks[key] if 0 < time < self.length]
        idle_arms(twin, 0)
        idle_arms(twin, self.length)
        return twin


SPINE_IDLE = (-8, -12, 8, -6)


def idle_spine(time):
    return (time,) + SPINE_IDLE


def idle_arms(clip, time):
    return clip.arm("R", (time, IDLE)).arm("L", (time, IDLE_L))


def slam_r():
    c = Clip("slam_r", 1.7)
    c.spine(idle_spine(0), (0.5, 6, 8, 16, -28, -16), (0.85, 9, 11, 18, -30, -19), (0.95, -18, -14, 6, -12, 12),
            (1.2, -16, -13, 8, -10, 12), idle_spine(1.7))
    idle_arms(c, 0)
    c.arm("R", (0.5, HIGH), (0.85, HIGHER), (0.95, DOWN), (1.2, DOWN))
    c.arm("L", (0.5, GUARD), (1.2, GUARD))
    idle_arms(c, 1.7)
    c.scale("Body", (0, (1, 1, 1)), (0.55, (0.97, 1.05, 0.97)), (0.85, (0.96, 1.06, 0.96)), (0.98, (1.07, 0.93, 1.07)),
            (1.3, (1, 1, 1)), (1.7, (1, 1, 1)))
    return c.event(0.95, "impact")


def crush():
    c = Clip("crush", 2.3)
    c.spine(idle_spine(0), (0.6, 14, 14, 28, -40), (0.85, 8, 9, 22, -30), (1.05, 16, 16, 30, -44),
            (1.3, 18, 18, 32, -46), (1.4, -26, -20, 2, -14), (1.75, -24, -19, 4, -12), idle_spine(2.3))
    idle_arms(c, 0)
    c.arms((0.6, OVER), (0.85, FEINT), (1.05, OVER), (1.3, OVER_TOP), (1.4, DOWN2), (1.75, DOWN2))
    idle_arms(c, 2.3)
    c.scale("Body", (0, (1, 1, 1)), (0.6, (0.95, 1.09, 0.95)), (1.3, (0.94, 1.11, 0.94)), (1.43, (1.14, 0.86, 1.14)),
            (1.8, (1, 1, 1)), (2.3, (1, 1, 1)))
    return c.event(1.4, "impact")


def smash():
    c = Clip("smash", 2.1)
    c.spine(idle_spine(0), (0.65, 14, 14, 28, -40), (0.95, 16, 16, 30, -44), (1.1, -24, -18, 4, -14),
            (1.4, -22, -17, 6, -12), idle_spine(2.1))
    idle_arms(c, 0)
    c.arms((0.65, OVER), (0.95, OVER_TOP), (1.1, DOWN2), (1.4, DOWN2))
    idle_arms(c, 2.1)
    c.scale("Body", (0, (1, 1, 1)), (0.7, (0.95, 1.09, 0.95)), (0.95, (0.95, 1.1, 0.95)), (1.13, (1.12, 0.88, 1.12)),
            (1.5, (1, 1, 1)), (2.1, (1, 1, 1)))
    return c.event(1.1, "impact")


def sweep_r():
    c = Clip("sweep_r", 1.7)
    c.spine(idle_spine(0), (0.45, -14, -16, 10, -22, -38), (0.75, -16, -18, 10, -24, -44), (0.9, -22, -22, 8, -30, 5),
            (1.02, -20, -20, 8, -26, 40), (1.25, -18, -18, 8, -18, 42), idle_spine(1.7))
    idle_arms(c, 0)
    c.arm("R", (0.45, BACK), (0.75, BACK2), (0.9, MID), (1.02, THRU), (1.25, THRU))
    c.arm("L", (0.5, GUARD), (1.25, GUARD))
    idle_arms(c, 1.7)
    c.scale("Body", (0, (1, 1, 1)), (0.75, (1.03, 0.95, 1.03)), (1.02, (1.05, 0.93, 1.05)), (1.4, (1, 1, 1)),
            (1.7, (1, 1, 1)))
    return c.event(0.9, "impact")


def surge():
    c = Clip("surge", 2.2)
    c.spine(idle_spine(0), (0.45, 10, 10, 20, -20), (0.7, -28, -22, -10, -26), (0.9, -30, -24, -12, -34),
            (1.1, -28, -22, -10, -28), (1.2, 6, 8, 26, -46), (1.5, 4, 6, 24, -40), idle_spine(2.2))
    idle_arms(c, 0)
    c.arms((0.45, HALF_UP), (0.7, PLUNGE), (1.1, PLUNGE), (1.2, WIDE), (1.5, WIDE))
    idle_arms(c, 2.2)
    c.scale("Body", (0, (1, 1, 1)), (0.45, (0.97, 1.05, 0.97)), (0.72, (1.1, 0.88, 1.1)), (0.9, (1.07, 0.9, 1.07)),
            (1.1, (1.12, 0.86, 1.12)), (1.22, (0.94, 1.1, 0.94)), (1.6, (1, 1, 1)), (2.2, (1, 1, 1)))
    return c.event(1.2, "impact")


def erupt():
    c = Clip("erupt", 2.2)
    c.spine(idle_spine(0), (0.55, 12, 14, 30, -38), (0.8, 13, 15, 32, -44, 4), (0.98, 14, 16, 32, -46, -4),
            (1.15, -22, -18, 0, -16), (1.5, -20, -16, 2, -12), idle_spine(2.2))
    idle_arms(c, 0)
    c.arms((0.55, RAISED), (0.98, RAISED), (1.15, TORN), (1.5, TORN))
    idle_arms(c, 2.2)
    c.scale("Body", (0, (1, 1, 1)), (0.55, (0.95, 1.08, 0.95)), (0.98, (0.94, 1.1, 0.94)), (1.18, (1.12, 0.87, 1.12)),
            (1.6, (1, 1, 1)), (2.2, (1, 1, 1)))
    return c.event(1.15, "impact")


def spit():
    c = Clip("spit", 2.6)
    rear = (10, 14, 30, -4)
    heave = (-22, -20, 0, -50)
    releases = (0.8, 1.3, 1.8)
    c.spine(idle_spine(0))
    idle_arms(c, 0)
    c.scale("Chest", (0, (1, 1, 1)))
    c.pos("Head", (0, (0, 0, 0)))
    for release in releases:
        c.spine((release - 0.25, *rear), (release, *heave))
        c.arms((release - 0.25, BRACE), (release, WIDE))
        c.scale("Chest", (release - 0.22, (1.1, 1.06, 1.12)), (release, (0.97, 0.98, 0.96)))
        c.pos("Head", (release - 0.25, (0, 0, 3)), (release, (0, 0, -5)))
        c.event(release, "release" if release == releases[0] else f"release{releases.index(release) + 1}")
    c.spine((2.1, -20, -18, 2, -40), idle_spine(2.6))
    c.arms((2.1, WIDE))
    idle_arms(c, 2.6)
    c.scale("Chest", (2.6, (1, 1, 1)))
    c.pos("Head", (2.1, (0, 0, -4)), (2.6, (0, 0, 0)))
    return c


THRUST = ((0, 86, 6), (0, 4, 2), -12)                      # one fist thrust straight out ahead
COCKED = ((0, -38, 10), (0, 62, 6), -20)                   # that fist drawn back beside the chest


def lance():
    c = Clip("lance", 1.9)
    c.spine(idle_spine(0), (0.5, 8, 8, 14, -20, -24), (0.95, 10, 10, 16, -26, -30), (1.05, -10, -8, 4, -44, 20),
            (1.4, -8, -6, 6, -36, 18), idle_spine(1.9))
    idle_arms(c, 0)
    c.arm("R", (0.5, COCKED), (0.95, COCKED), (1.05, THRUST), (1.4, THRUST))
    c.arm("L", (0.5, GUARD), (1.4, GUARD))
    idle_arms(c, 1.9)
    c.scale("Body", (0, (1, 1, 1)), (0.5, (0.97, 1.05, 0.97)), (0.95, (0.95, 1.07, 0.95)), (1.08, (1.06, 0.95, 1.06)),
            (1.5, (1, 1, 1)), (1.9, (1, 1, 1)))
    return c.event(1.05, "impact")


def barrage():
    c = Clip("barrage", 3.0)
    rear = (12, 14, 26, -6)
    heave = (-16, -14, 4, -48)
    releases = (0.8, 1.15, 1.5, 1.85, 2.2)
    c.spine(idle_spine(0))
    idle_arms(c, 0)
    c.scale("Chest", (0, (1, 1, 1)))
    for index, release in enumerate(releases):
        side = 1 if index % 2 == 0 else -1
        c.spine((release - 0.17, *rear, 10 * side), (release, *heave, -8 * side))
        c.arms((release - 0.17, RAISED), (release, HALF_UP))
        c.scale("Chest", (release - 0.15, (1.1, 1.06, 1.12)), (release, (0.97, 0.98, 0.96)))
        c.event(release, "release" if index == 0 else f"release{index + 1}")
    c.spine((2.5, -14, -12, 4, -36), idle_spine(3.0))
    c.arms((2.5, WIDE))
    idle_arms(c, 3.0)
    c.scale("Chest", (3.0, (1, 1, 1)))
    return c


def geyser():
    c = Clip("geyser", 2.4)
    c.spine(idle_spine(0), (0.5, 12, 14, 28, -30), (0.9, 13, 15, 30, -36), (1.05, -30, -24, -8, -30),
            (1.35, -28, -22, -10, -40, 3), (1.65, -30, -24, -8, -30, -3), (1.9, -28, -22, -10, -36), idle_spine(2.4))
    idle_arms(c, 0)
    c.arms((0.5, OVER), (0.9, OVER_TOP), (1.05, PLUNGE), (1.9, PLUNGE))
    idle_arms(c, 2.4)
    c.scale("Body", (0, (1, 1, 1)), (0.5, (0.96, 1.07, 0.96)), (0.9, (0.95, 1.08, 0.95)), (1.08, (1.1, 0.88, 1.1)),
            (1.35, (1.06, 0.92, 1.06)), (1.65, (1.1, 0.88, 1.1)), (1.9, (1.06, 0.92, 1.06)), (2.4, (1, 1, 1)))
    return c.event(1.05, "impact")


SPENT_SPINE = (-34, -28, -18, -24)


def slump():
    c = Clip("slump", 0.9)
    c.spine(idle_spine(0), (0.35, -16, -18, -6, -14), (0.55, -36, -30, -20, -30), (0.9, *SPENT_SPINE))
    idle_arms(c, 0)
    c.arms((0.35, HANG), (0.55, PROP), (0.9, PROP))
    c.scale("Body", (0, (1, 1, 1)), (0.35, (1.02, 0.97, 1.02)), (0.58, (1.1, 0.86, 1.1)), (0.9, (1.06, 0.9, 1.06)))
    return c


def spent():
    c = Clip("spent", 2.4, "loop")
    for time, deep in ((0, 0), (1.2, 1), (2.4, 0)):
        c.spine((time, SPENT_SPINE[0] - 2 * deep, SPENT_SPINE[1] - 3 * deep, SPENT_SPINE[2] - 4 * deep,
                 SPENT_SPINE[3] - 6 * deep))
        c.arms((time, PROP))
        c.scale("Body", (time, (1.06, 0.9 + 0.02 * deep, 1.06)))
        c.scale("Chest", (time, (1 + 0.03 * deep, 1, 1 + 0.04 * deep)))
    return c


def enrage():
    c = Clip("enrage", 2.6)
    c.spine(idle_spine(0), (0.35, -26, -22, -12, -10), (0.8, -30, -25, -14, -8), (0.9, 14, 18, 36, -48),
            (1.2, 13, 17, 34, -46, 8), (1.5, 14, 18, 36, -48, -8), (1.9, 12, 16, 34, -44), idle_spine(2.6))
    idle_arms(c, 0)
    c.arms((0.35, CLUTCH), (0.8, CLUTCH), (0.9, WIDE2), (1.9, WIDE2))
    idle_arms(c, 2.6)
    c.scale("Body", (0, (1, 1, 1)), (0.35, (1.05, 0.92, 1.05)), (0.8, (1.08, 0.88, 1.08)), (0.93, (0.94, 1.12, 0.94)),
            (1.9, (0.97, 1.05, 0.97)), (2.6, (1, 1, 1)))
    return c.event(0.9, "roar")


DOWN_SPINE = (-35, -40, -40, 0)
# How far under the lava's surface the body rests while it is down: all of it, raised arms included
DEEP = (0, -200, 0)
UP = (0, 0, 0)


def under():
    """The loop it rests on while down: all of it under the surface, so nothing shows."""
    c = Clip("under", 2.0, "loop")
    for time in (0, 2.0):
        c.spine((time, *DOWN_SPINE))
        c.arms((time, HANG))
        c.pos("Body", (time, DEEP))
    return c


def emerge():
    c = Clip("emerge", 1.6)
    c.spine((0, *DOWN_SPINE), (0.6, -30, -32, -25, -4), (1.0, 10, 12, 30, -42), idle_spine(1.6))
    c.arms((0, HANG), (0.6, HANG), (1.0, WIDE))
    idle_arms(c, 1.6)
    # It comes up out of the lava whole, overshoots and settles
    c.pos("Body", (0, DEEP), (0.15, DEEP), (0.45, (0, -70, 0)), (0.8, (0, 5, 0)), (1.0, UP), (1.6, UP))
    c.scale("Body", (0, (1, 1, 1)), (0.6, (0.94, 1.06, 0.94)), (0.85, (0.95, 1.08, 0.95)), (1.02, (1.05, 0.96, 1.05)),
            (1.25, (1, 1, 1)), (1.6, (1, 1, 1)))
    return c.event(0.3, "surface")


def submerge():
    c = Clip("submerge", 1.3, "hold")
    c.spine(idle_spine(0), (0.4, -20, -30, -30, -20), (0.9, *DOWN_SPINE), (1.3, *DOWN_SPINE))
    idle_arms(c, 0)
    c.arms((0.4, HANG), (1.3, HANG))
    # A short crouch, then it sinks straight down and the lava closes over it
    c.pos("Body", (0, UP), (0.3, (0, -6, 0)), (0.7, (0, -70, 0)), (1.05, DEEP), (1.3, DEEP))
    c.scale("Body", (0, (1, 1, 1)), (0.3, (1.06, 0.93, 1.06)), (0.7, (0.96, 1.04, 0.96)), (1.05, (1, 1, 1)),
            (1.3, (1, 1, 1)))
    return c.event(0.75, "sink")


def entrance():
    c = Clip("entrance", 4.4)
    c.spine((0, *DOWN_SPINE), (0.9, *DOWN_SPINE), (1.5, -30, -34, -20, -20, -14), (2.1, -32, -30, -10, -26, 14),
            (2.6, -6, -8, 6, -12), (2.85, 12, 14, 26, -20), (3.0, 12, 16, 36, -48), (3.3, 11, 15, 34, -46, 8),
            (3.6, 12, 16, 36, -48, -8), (3.85, 10, 14, 34, -44), idle_spine(4.4))
    # One fist breaks the surface and comes down, then the other, and the body hauls itself up between them
    c.arm("R", (0, HANG), (0.7, HANG), (1.15, OVER), (1.5, DOWN), (2.1, DOWN), (2.6, IDLE), (2.85, HALF_UP),
          (3.0, WIDE2), (3.85, WIDE2))
    c.arm("L", (0, HANG), (1.4, HANG), (1.75, OVER), (2.1, DOWN), (2.3, DOWN), (2.6, IDLE_L), (2.85, HALF_UP),
          (3.0, WIDE2), (3.85, WIDE2))
    idle_arms(c, 4.4)
    c.pos("Body", (0, DEEP), (0.7, DEEP), (1.15, (0, -92, 0)), (1.5, (0, -62, 0)), (1.75, (0, -58, 0)),
          (2.1, (0, -40, 0)), (2.3, (0, -36, 0)), (2.6, (0, 5, 0)), (2.85, UP), (4.4, UP))
    c.scale("Body", (0, (1, 1, 1)), (2.3, (1, 1, 1)), (2.6, (0.92, 1.1, 0.92)), (2.85, (1.04, 0.97, 1.04)),
            (3.02, (0.95, 1.1, 0.95)), (3.85, (0.98, 1.04, 0.98)), (4.4, (1, 1, 1)))
    return c.event(0.9, "surface").event(3.0, "roar")


# The lava's surface under the rig's origin: the body stands this far over it on its foot (StandRise blocks)
LAVA = -48


def death():
    """It melts, as a slime does but slower and in parts: the face goes slack, the arms droop, stretch and run down
    into the lava, the head and shoulders sag into the torso, the whole body slumps flat and wide down onto the lava,
    and the low mound that is left sinks and draws in to nothing."""
    c = Clip("death", 4.0, "hold")
    one = (1, 1, 1)
    # The core gives out: a last swell of the chest, the jaw falls open, the head lolls forward
    c.spine(idle_spine(0), (0.35, -4, -6, 14, -30), (0.9, -12, -16, -14, -44), (1.6, -18, -24, -34, -50),
            (2.4, -22, -30, -44, -50), (4.0, -22, -30, -44, -50))
    # The arms let go and hang, then thin and lengthen until they run into the lava, and what is left draws up into
    # the slumping body
    idle_arms(c, 0)
    c.arms((0.5, HANG), (4.0, HANG))
    for side in "RL":
        c.scale("Arm" + side, (0, one), (0.5, one), (1.3, (1.2, 0.85, 0.85)), (2.1, (1.35, 0.55, 0.55)),
                (2.8, (0.35, 0.4, 0.4)), (4.0, (0.35, 0.4, 0.4)))
        c.scale("ArmLower" + side, (0, one), (0.5, one), (1.3, (1.35, 0.8, 0.8)), (2.1, (1.6, 0.55, 0.55)),
                (2.8, (0.4, 0.5, 0.5)), (4.0, (0.4, 0.5, 0.5)))
        c.scale("Hand" + side, (0, one), (0.7, one), (1.5, (1.5, 0.7, 0.7)), (2.1, (1.8, 0.45, 0.45)),
                (2.8, (0.5, 0.5, 0.5)), (4.0, (0.5, 0.5, 0.5)))
    # Head and shoulders sag into the torso; the rock plates of the crest slide down its back
    c.scale("Chest", (0, one), (0.3, (1.06, 1.04, 1.06)), (0.9, (1.04, 0.96, 1.04)), (1.7, (1.14, 0.74, 1.14)),
            (2.5, (1.22, 0.5, 1.22)), (4.0, (1.22, 0.5, 1.22)))
    c.pos("Head", (0, UP), (0.8, UP), (1.6, (0, -8, 2)), (2.4, (0, -18, 4)), (4.0, (0, -18, 4)))
    c.scale("Head", (0, one), (0.8, one), (1.6, (1.1, 0.78, 1.1)), (2.4, (1.2, 0.5, 1.2)), (4.0, (1.2, 0.5, 1.2)))
    c.pos("Crest", (0, UP), (0.9, UP), (1.7, (0, -12, 2)), (2.5, (0, -30, 4)), (4.0, (0, -30, 4)))
    c.scale("Waist", (0, one), (1.0, one), (1.8, (1.1, 0.82, 1.1)), (2.6, (1.16, 0.62, 1.16)), (4.0, (1.16, 0.62, 1.16)))
    # The whole body slumps: flatter and wider as it goes down onto the lava, then the mound sinks and draws in
    c.scale("Body", (0, one), (1.2, (1.02, 0.97, 1.02)), (1.9, (1.14, 0.72, 1.14)), (2.5, (1.45, 0.32, 1.45)),
            (3.1, (1.9, 0.06, 1.9)), (3.6, (1.3, 0.03, 1.3)), (3.95, (0.1, 0.02, 0.1)), (4.0, (0.1, 0.02, 0.1)))
    c.pos("Body", (0, UP), (1.2, (0, -3, 0)), (1.9, (0, -16, 0)), (2.5, (0, -34, 0)), (3.1, (0, LAVA, 0)),
          (3.6, (0, LAVA - 3, 0)), (3.95, (0, LAVA - 14, 0)), (4.0, (0, LAVA - 14, 0)))
    return c.event(1.3, "melt").event(2.3, "melt2").event(3.1, "sink")


def clips():
    slam, sweep = slam_r(), sweep_r()
    return [under(), emerge(), submerge(), entrance(), slam, slam.mirrored("slam_l"), crush(), sweep, sweep.mirrored("sweep_l"),
            smash(), surge(), erupt(), spit(), lance(), barrage(), geyser(), slump(), spent(), enrage(), death()]


def number(value):
    return format(round(float(value), 3), "g")


def uid(*parts):
    return str(uuid.uuid5(NAMESPACE, "/".join(str(p) for p in parts)))


def to_blockbench(clip, bones):
    animators = {}
    for (bone, channel), keys in clip.tracks.items():
        animator = animators.setdefault(bones[bone], {"name": bone, "type": "bone", "rotation_global": False,
                                                       "quaternion_interpolation": False, "keyframes": []})
        for time, (x, y, z) in sorted(keys):
            frame = {"channel": channel, "data_points": [{"x": number(x), "y": number(y), "z": number(z)}],
                     "uuid": uid(clip.name, bone, channel, time), "time": time, "color": -1}
            if channel == "scale":
                frame["uniform"] = x == y == z
            frame.update({"interpolation": "catmullrom", "easing": "linear", "easingArgs": []})
            animator["keyframes"].append(frame)
    if clip.events:
        animators["effects"] = {"name": "Effects", "type": "effect", "keyframes": [
            {"channel": "timeline", "data_points": [{"script": name}], "uuid": uid(clip.name, "event", name),
             "time": time, "color": -1, "interpolation": "linear", "easing": "linear", "easingArgs": []}
            for time, name in sorted(clip.events)]}
    return {"uuid": uid(clip.name), "name": clip.name, "loop": clip.loop, "override": False, "length": clip.length,
            "snapping": 24, "selected": False, "group_name": "", "scope": 0, "anim_time_update": "", "blend_weight": "",
            "start_delay": "", "loop_delay": "", "animators": animators}


def main():
    model = json.loads(MODEL.read_text(encoding="utf-8"))
    bones = {group["name"]: group["uuid"] for group in model["groups"]}
    written = clips()
    names = {clip.name for clip in written}
    kept = [animation for animation in model["animations"] if animation["name"] not in names]
    model["animations"] = kept + [to_blockbench(clip, bones) for clip in written]
    MODEL.write_bytes(json.dumps(model, separators=(",", ":"), ensure_ascii=False).encode("utf-8"))
    print("kept", [a["name"] for a in kept], "wrote", sorted(names))


if __name__ == "__main__":
    main()
