"""Shared helpers of the dinosaur generator (generate-dinosaur-models.py) on top of mob_rig_kit.py: body rings, a leg
solver, gaits made from the path of the foot, scaly hide, eyes with a pupil and a lid. Writes nothing by itself.
"""
import importlib.util
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
kit, ramp, hash2, grid, pick = mob.kit, mob.ramp, mob.hash2, mob.grid, mob.pick
Clip, swing, frame, octagon = mob.Clip, mob.swing, mob.frame, mob.octagon


def barrel(z, y, hw, hh, cut=0.45):
    """An eight-sided ring across the body, front to back."""
    a, b = hw * (1 - cut), hh * (1 - cut)
    return [[-a, y + hh, z], [a, y + hh, z], [hw, y + b, z], [hw, y - b, z],
            [a, y - hh, z], [-a, y - hh, z], [-hw, y - b, z], [-hw, y + b, z]]


def muzzle(z, top, bottom, brow, lip):
    """A six-sided ring across a head: narrow on top, widest at a third of its height, flat underneath."""
    mid = bottom + (top - bottom) * 0.4
    return [[-brow, top, z], [brow, top, z], [lip, mid, z], [lip * 0.92, bottom, z], [-lip * 0.92, bottom, z], [-lip, mid, z]]


def lit(t):
    """The step the body's own form gives: the back catches the light, the belly loses it."""
    return 1 if t.ny > 0.55 else -1 if t.ny < -0.25 else 0


def scales(t, seed, size=3):
    """Pebbled hide: scales of a few texels in staggered rows, a dark corner between them and a few lit ones."""
    a, b = grid(t)
    row = b // size
    a += (row % 2) * (size // 2 + 1)
    u, v, col = a % (size + 1), b % size, a // (size + 1)
    if v == size - 1 and u == size:
        return -1
    kind = hash2(col, row, seed) % 9
    return 1 if kind == 0 and v < size - 1 and u < size else -1 if kind == 1 and v < size - 1 and u < size else 0


def eyes(rig, bone, at, iris, lid, size=1, keyed=False):
    """Keep the sliding pupil and lid just above the socket, including at the extremes of the look tracks."""
    x, y, z = at
    h, w = 1.65 * size, 2.3 * size
    if not keyed:
        for side, sign in (("R", 1), ("L", -1)):
            rig.bone("Pupil" + side, (x * sign, y + h / 2, z + w / 2), bone)
            rig.bone("Lid" + side, (x * sign, y + h, z + w / 2), bone)
    mob.box_pair(rig, "socket", bone, (x - size, y - .33 * size, z - .36 * size),
                 (x - .16, y + h, z + w + .36 * size), lambda t: iris[0])
    mob.box_pair(rig, "eye", bone, (x - .45, y, z), (x, y + h, z + w), lambda t: iris[1 if t.py > y + h * .45 else 2])
    mob.box_pair(rig, "pupil", "Pupil*", (x - .4, y, z + .6 * size), (x + .08, y + h, z + 1.5 * size),
                 lambda t: iris[3] if t.py > y + h * .72 and t.pz < z + size else iris[0])
    # A little wider than the eye, so that no edge of it shows past a shut lid; open, it lies inside the socket
    mob.box_pair(rig, "lid", "Lid*", (x - .75, y - .06, z - .06), (x - .2, y + h, z + w + .06), lid)
    mob.box_pair(rig, "brow", bone, (x - size, y + h - .1, z - .55 * size),
                 (x + .37 * size, y + h + .68 * size, z + w + .55 * size), lid, top=.8)


def blink(clip, *times, held=None):
    """The lids shut for a moment at each time; held keeps them shut for the whole clip."""
    if held:
        lids(clip, (0, 1), (clip.length, 1))
        return
    keys = [(0, 0)]
    for time in times:
        keys += [(time, 0), (time + 0.05, 1), (time + 0.13, 1), (time + 0.18, 0)]
    lids(clip, *keys, (clip.length, 0))


def lids(clip, *keys):
    """The lids: (time, shut), 0 open and 1 shut."""
    for side, s in (("R", 1), ("L", -1)):
        clip.pos("Lid" + side, *[(time, 0.34 * shut * s, 0, 0) for time, shut in keys])


def look(clip, *keys):
    """The pupils slide: (time, share), -1 to the front and 1 to the back of the eye."""
    for side in "RL":
        clip.pos("Pupil" + side, *[(time, 0, 0, share * 0.5) for time, share in keys])


class Leg:
    """A leg of two or three bones seen from the side, solved from where its foot is to go."""

    def __init__(self, hip, knee, ankle, bend, upper, lower, foot=None):
        """hip, knee and ankle: (y, z) at rest; bend -1 for a knee that points forward, 1 for an elbow that points back."""
        self.hip, self.knee, self.ankle, self.bend, self.names = hip, knee, ankle, bend, (upper, lower, foot)

    @staticmethod
    def angle(a, b):
        return math.atan2(b[1] - a[1], b[0] - a[0])

    def solve(self, lift=0.0, shift=0.0, step=0.0, raised=0.0, pitch=0.0, lean=0.0):
        """The x angles of its bones with the hip lifted and shifted back, the foot put step behind its place, raised, and
        pitched toe up, on a body that leans."""
        hip = (self.hip[0] + lift, self.hip[1] + shift)
        ankle = (self.ankle[0] + raised, self.ankle[1] + step)
        a, b = math.dist(self.hip, self.knee), math.dist(self.knee, self.ankle)
        reach = min(max(math.dist(hip, ankle), abs(a - b) + 0.01), a + b - 0.01)
        line = self.angle(hip, ankle)
        inner = math.acos((a * a + reach * reach - b * b) / (2 * a * reach))
        thigh = min((line - inner, line + inner), key=lambda v: self.bend * -math.sin(v))
        knee = (hip[0] + a * math.cos(thigh), hip[1] + a * math.sin(thigh))
        shin = self.angle(knee, ankle)
        first = math.degrees(thigh - self.angle(self.hip, self.knee))
        second = math.degrees(shin - self.angle(self.knee, self.ankle))
        first, second = ((v + 180) % 360 - 180 for v in (first, second))
        return first - lean, second - first, pitch - second

    def key(self, clip, side, time, **how):
        for name, angle in zip(self.names, self.solve(**how)):
            if name:
                clip.rot(name + side, (time, angle, 0, 0))


def gait(clip, leg, side, shift, stride, height, stance, bob=lambda u: 0.0, lean=lambda u: 0.0, flick=-50, steps=12):
    """One leg's loop: the foot runs straight back on the ground for the stance share of it, then swings forward in an arc,
    its toe trailing. Returns the speed in blocks a second at which it does not slide."""
    for i in range(steps + 1):
        u = i / steps
        phase = (u + shift) % 1.0
        if phase < stance:
            step, raised, pitch = stride * (phase / stance - 0.5), 0.0, 0.0
        else:
            v = (phase - stance) / (1 - stance)
            step = stride * (0.5 - (3 * v * v - 2 * v * v * v))
            raised = height * math.sin(math.pi * v)
            pitch = flick * math.sin(math.pi * min(1.0, v * 1.25)) if v < 0.8 else 0.0
        leg.key(clip, side, u * clip.length, lift=bob(u), step=step, raised=raised, pitch=pitch, lean=lean(u))
    return stride / (16 * clip.length * stance)
