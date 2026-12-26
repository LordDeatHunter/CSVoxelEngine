"""Generates the player's long hairstyles: assets/models/player/hair/<id>.bbmodel, its skin embedded, and its
assets/data/look/hair entry.

    python -I tools/generate-player-long-hair.py               (writes the files)
    python -I tools/generate-player-long-hair.py --check       (exit 1 if any file differs)

What sits on the skull is in the group Head; what hangs is in the swinging parts (HairSwing): HairBack and HairBackEnd down
the back, HairL/HairR and their ends before the shoulders. The two links of a chain overlap round the bend, the lower one a
little thinner, so a bent chain shows no gap. The machinery is player_hair_kit.py; a model with two faces lying on each other
(they would flicker) is refused.
"""
import json
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

from player_hair_kit import Hair, around, coplanar  # noqa: E402

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"

# A tie is the accent: pure blues, 160 the color itself (LookTint)
TIE = ((0, 0, 92, 255), (0, 0, 125, 255), (0, 0, 160, 255), (0, 0, 194, 255))
RED, LINEN, LEATHER = "#A03C42", "#CFBD98", "#7B5338"

# Where the shell on the skull ends, by angle: over the ears and down the neck, or drawn back behind the ear
LONG = [(50, 25.2), (70, 24.0), (90, 23.4), (115, 23.0), (135, 22.7), (180, 22.4)]
DRAWN = [(55, 25.4), (72, 25.6), (80, 26.75), (104, 26.7), (116, 24.5), (135, 23.4), (180, 22.9)]
# The hairline of hair combed back, from temple to temple
BROW = (27.45, 28.0, 27.6, 28.05, 27.5)


def cloth(t):
    """The paint of a tie: wound threads, lit from above."""
    tone = 1.4 + 1.2 * t.ny + 0.6 * t.nx + (0.7 if t.x % 3 == 0 else 0)
    return TIE[max(0, min(3, int(tone)))]


def tie(h, at, ahead, radius, bone="Head", squash=1.0, half=0.35):
    """A band wound round hair that runs through a point."""
    h.tube([[at[k] - ahead[k] * half for k in range(3)], [at[k] + ahead[k] * half for k in range(3)]],
           (radius, radius), bone, cloth, sides=8, squash=squash)


def curtain(h, low=22.5, reach=0.0, spots=(-2.65, -0.95, 0.75, 2.4), part=0.15, ends=0.7):
    """Hair falling from a part in the middle over both sides of the head, over the ears."""
    def side(s):
        for n, z in enumerate(spots):
            # The foremost lies close beside the face, the others stand off over the ear
            up, off = 0.13 * (n % 2), reach - (0.42 if n == 0 else 0)
            h.lock([[part * s, 29.55 + up, z * 0.9], [2.3 * s, 30.0 + up, z * 0.95], [(4.0 + off + up) * s, 28.6 + up, z],
                    [(4.5 + off + up) * s, 25.6, z * 1.03], [(4.35 + off + up) * s, low + 0.35 * ((n * 2) % 3), z]],
                   2.05, 0.8, (0.7, 1, 1, 1, ends))
    h.both(side)


def corners(h, low, reach=0.0, width=2.2):
    """Hair over the back corners of the head, behind the locks that fall over the sides and the back."""
    h.both(lambda s: h.lock([[0.9 * s, 29.45, 0.9], [2.6 * s, 29.5, 2.55], [(3.5 + reach) * s, 28.2, 3.45 + reach],
                             [(3.68 + reach) * s, 25.6, 3.62 + reach], [(3.6 + reach) * s, low, 3.55 + reach]],
                            width, 0.75, (0.6, 1, 1, 1, 0.8), tone=-0.3))


def back_cover(h, low=23.2, spots=(-2.75, -0.95, 0.9, 2.7), reach=0.0, ends=0.9):
    """Hair falling from the crown over the back of the head."""
    for n, x in enumerate(spots):
        up = 0.13 * (n % 2)
        h.lock([[x * 0.5, 29.6 + up, 0.9], [x * 0.9, 29.85 + up, 2.9], [x, 28.4 + up, 4.15 + reach + up],
                [x, 25.6, 4.4 + reach + up], [x, low, 4.25 + reach + up]], 2.1, 0.8, (0.7, 1, 1, 1, ends))


def mane(h, low=13.2, wide=2.9, wave=0.0, thick=0.85, flare=1.0):
    """The hair down the back: a layer of locks to the bend and a longer one from under it."""
    for n in range(5):
        x, out = (n - 2) * wide / 2, 0.16 * (n % 2)
        way = wave * (1.0, 0.8, 1.15, 0.85, 1.0)[n]
        h.lock([[x, 23.95, 4.0], [x + way, 22.2, 4.25 + out], [x * flare - way, 20.2, 4.2 + out],
                [x * flare - way * 0.6, 18.3 + 0.5 * ((n * 2) % 3), 4.15 + out]], 1.8 + abs(wave) * 0.6, thick, (0.85, 1, 1, 0.5), "HairBack")
    for n in range(4):
        x, out = (n - 1.5) * wide * 0.62, 0.14 * (n % 2)
        way, end = -wave * (1.1, 0.85, 1.0, 0.9)[n], low + (0.7, 0, 0.35, 1.0)[n]
        h.lock([[x, 20.6, 3.95], [x + way, 18.6, 3.95 + out], [x * flare - way, 16.1, 3.85 + out], [x * flare + way * 0.7, end, 3.45 + out]],
               2.0 + abs(wave) * 0.7, thick * 0.9, (0.85, 1, 0.95, 0.35), "HairBackEnd")


def front_locks(h, low=16.0, width=1.35, wave=0.0, thick=0.75):
    """A lock before each shoulder."""
    def side(s):
        part = "HairR" if s > 0 else "HairL"
        h.lock([[3.05 * s, 24.7, -3.65], [(2.95 + wave) * s, 22.4, -3.75], [(2.8 - wave) * s, 19.7, -3.6]], width, thick,
               (0.9, 1, 0.9), part)
        h.lock([[2.85 * s, 21.2, -3.48], [(2.75 + wave) * s, 18.8, -3.5], [2.55 * s, low, -3.25]], width * 0.95, thick * 0.85,
               (0.85, 0.95, 0.3), part + "End")
    h.both(side)


def drawn_back(h, to, spread=0.35, rise=0.0):
    """Hair combed from the brow and the temples to a point behind."""
    for n, x in enumerate((-2.75, -1.4, 0.0, 1.4, 2.75)):
        up, edge = 0.13 * (n % 2), abs(x) / 2.75
        h.lock([[x * 0.97, BROW[n], -3.5], [x * 1.05, 29.25 - 0.35 * edge + up, -3.66], [x, 29.95 - 0.5 * edge + up + rise, -0.4],
                [x * 0.8 + to[0] * 0.2, max(to[1], 29.0) - 0.3 * edge + up, min(3.4, to[2] - 0.3)],
                [to[0] + x * spread, to[1] + 0.2 * (1 - edge), to[2]]], 1.75, 0.75, (0.45, 1, 1, 0.9, 0.5))

    def side(s):
        for n, (y, z) in enumerate(((27.7, -2.8), (26.9, -2.2))):
            h.lock([[3.55 * s, y, z], [(3.98 + 0.12 * n) * s, y + 0.25, 0.2], [(3.8 + 0.12 * n) * s, (y + to[1]) / 2, 2.7],
                    [to[0] + (1.5 - 0.5 * n) * s, to[1] - 0.2 - 0.3 * n, max(3.95, to[2] - 0.3)]], 1.5, 0.6, (0.6, 1, 1, 0.55))
        h.lock([[3.4 * s, 24.3, 1.7], [2.7 * s, 24.3 + (to[1] - 24.3) * 0.25, 3.85], [to[0] + 0.7 * s, to[1] - 0.5, 4.0]],
               1.5, 0.55, (0.6, 1, 0.5))
    h.both(side)


def strand(h, side, low=23.4, width=0.8):
    """A loose strand before the ear."""
    h.lock([[2.75 * side, 28.0, -3.5], [3.45 * side, 26.7, -3.85], [3.75 * side, 25.0, -3.75], [3.4 * side, low, -3.7]], width, 0.5,
           (0.6, 1, 0.9, 0.25), tone=0.2)


def plait(h, bone, path, width, thick, count, over=0.55, shrink=0.8, first=0):
    """A braid along a path: strands that cross over from the right and the left in turn, each tucked under the next."""
    lengths = [math.dist(a, b) for a, b in zip(path, path[1:])]

    def at(share):
        s = share * sum(lengths)
        for a, b, length in zip(path, path[1:], lengths):
            if s <= length or b is path[-1]:
                return [a[k] + (b[k] - a[k]) * s / length for k in range(3)]
            s -= length
    step = 1 / count
    # The heart of the braid, which shows between the strands
    h.lock(path, width * 0.62, thick * 0.7, (1, 0.95, shrink), bone, tone=-1.2, facing=[0, 0, 1 if path[0][2] >= 0 else -1])
    for n in range(count):
        s = 1 if (n + first) % 2 else -1
        size = 1 - (1 - shrink) * n / max(1, count - 1)
        a, m, b = at(n * step), at((n + 0.8) * step), at(min(1, (n + 1.9) * step))
        out = 0.1 if s > 0 else 0.0
        turned = path[0][2] >= 0
        off = (1 if turned else -1) * (thick * 0.18 * size + out + 0.07 * (n % 3))
        h.lock([[a[0] + s * width * 0.42 * size, a[1] + 0.25, a[2] - off * 0.4], [m[0] + s * width * 0.24 * size, m[1], m[2] + off],
                [b[0] - s * width * over * 0.4 * size, b[1], b[2] - off * 0.5]],
               width * 0.72 * size, thick * size, (0.75, 1, 0.5), bone, tone=0.25 if n % 2 else 0, facing=[0, 0, 1 if turned else -1])


# ---- the styles ----

def bob(h):
    h.dome()
    h.band(LONG)
    curtain(h, 22.3, 0.12, ends=0.95)
    back_cover(h, 22.2, reach=0.15, ends=0.95)
    corners(h, 22.35, 0.1)
    # A straight fringe over the brow
    for n, x in enumerate((-2.55, -1.3, 0.0, 1.3, 2.55)):
        up = 0.12 * (n % 2)
        h.lock([[x * 0.7, 29.65, -1.3], [x * 0.95, 29.6 + up, -3.2], [x, 28.4, -3.95 - up], [x, 26.75 + 0.2 * (n % 2), -3.9 - up]],
               1.55, 0.7, (0.7, 1, 1, 0.9))


def long_straight(h):
    h.dome()
    h.band(LONG)
    curtain(h)
    back_cover(h)
    corners(h, 22.7)
    h.both(lambda s: h.lock([[0.2 * s, 29.4, -2.9], [1.7 * s, 29.55, -3.75], [3.0 * s, 28.0, -4.15], [3.45 * s, 25.8, -4.1],
                             [3.15 * s, 23.6, -3.95]], 1.5, 0.7, (0.6, 1, 1, 1, 0.8)))
    front_locks(h)
    mane(h)


def long_wavy(h):
    h.dome(high=29.7, reach=0.5)
    h.band(LONG, reach=0.36)
    # Parted on the right, big waves to both sides
    for n, z in enumerate((-2.7, -0.9, 0.9, 2.6)):
        up = 0.15 * (n % 2)
        for s, reach in ((1, 0.15), (-1, 0.35)):
            reach -= 0.6 if n == 0 else 0
            h.lock([[1.2, 29.6 + up, z * 0.9], [(2.6 if s > 0 else -1.9), 30.4 + up, z], [(4.3 + reach + up) * s, 28.9 + up, z],
                    [(4.95 + reach + up) * s, 26.9, z * 1.05], [(4.5 + reach + up) * s, 24.9, z * 1.05],
                    [(5.0 + reach + up) * s, 23.2, z * 1.05], [(4.5 + reach) * s, 22.3 + 0.3 * (n % 2), z]], 2.1, 0.95,
                   (0.7, 1, 1, 1.05, 0.95, 1.05, 0.5))
    for n, x in enumerate((-2.9, -1.0, 0.95, 2.85)):
        up = 0.15 * (n % 2)
        h.lock([[x * 0.5, 29.8 + up, 0.8], [x * 0.95, 30.0 + up, 3.0], [x, 28.3, 4.6 + up], [x * 1.05, 26.4, 4.95 + up],
                [x, 24.8, 4.5 + up], [x * 1.05, 23.1, 4.75 + up]], 2.2, 0.9, (0.7, 1, 1, 1, 1, 0.9))
    # The front waves: a deep one from the part over the brow, a short one on the other side
    h.lock([[1.3, 29.4, -2.8], [-0.4, 30.0, -3.9], [-2.5, 28.7, -4.45], [-3.6, 27.0, -4.4], [-3.35, 25.4, -4.2], [-3.75, 23.7, -4.0]],
           1.8, 0.85, (0.6, 1, 1.1, 1, 0.9, 0.8))
    h.lock([[1.3, 29.4, -2.8], [2.4, 29.5, -3.8], [3.5, 28.0, -4.3], [3.85, 26.4, -4.2], [3.4, 25.0, -4.05], [3.75, 23.6, -3.9]],
           1.5, 0.8, (0.6, 1, 1, 1, 0.9, 0.8))
    corners(h, 22.9, 0.35, 2.4)
    front_locks(h, 16.4, 1.6, 0.4, 0.9)
    mane(h, 13.6, 3.2, 0.5, 1.0, 1.08)


def half_up(h):
    h.dome(low=28.3, high=29.3, reach=0.2)
    h.band(LONG)
    knot = (0, 27.6, 4.35)
    for n, x in enumerate((-2.65, -1.35, 0.0, 1.35, 2.65)):
        up, edge = 0.13 * (n % 2), abs(x) / 2.65
        h.lock([[x * 0.97, BROW[n], -3.5], [x * 1.05, 29.25 - 0.3 * edge + up, -3.66], [x, 30.0 - 0.45 * edge + up, -0.4],
                [x * 0.75, 29.5 - 0.3 * edge + up, 3.2], [x * 0.3, knot[1] + 0.3, knot[2]]], 1.75, 0.75, (0.45, 1, 1, 0.95, 0.5))

    def side(s):
        h.lock([[3.5 * s, 27.9, -3.0], [4.1 * s, 28.0, -0.4], [3.7 * s, 28.0, 2.9], [0.9 * s, 27.7, 4.3]], 1.6, 0.65, (0.6, 1, 1, 0.5))
        # The rest falls behind the ear and over its top
        for n, z in enumerate((-1.9, -0.4, 1.2, 2.75)):
            up = 0.12 * (n % 2)
            h.lock([[3.3 * s, 28.3, z - 0.3], [(4.1 + up) * s, 27.4, z], [(4.5 + up) * s, 25.4, z + 0.2],
                    [(4.3 + up) * s, 22.6 + 0.22 * n, z + 0.3]], 1.95, 0.7, (0.6, 1, 1, 0.7))
        strand(h, s, 22.9, 1.0)
    h.both(side)
    for n, x in enumerate((-2.8, -0.95, 0.9, 2.75)):
        up = 0.12 * (n % 2)
        h.lock([[x * 0.9, 27.6, 3.6], [x, 25.8, 4.35 + up], [x, 23.2, 4.3 + up]], 2.1, 0.75, (0.7, 1, 0.9))
    mane(h, 12.9)
    tie(h, (0, 27.55, 4.8), (0, 0.55, -0.83), 0.75)
    for n, x in enumerate((-0.6, 0.62, 0.0)):
        h.lock([[x * 0.5, 27.9, 4.75], [x, 27.9, 5.65 + 0.12 * n], [x * 1.4, 26.0, 5.85 + 0.1 * n],
                [x * 1.6, 23.7 - 0.5 * (n == 2), 5.3 + 0.12 * n]], 1.25, 0.8, (0.7, 1, 1, 0.3), tone=0.2)


def ponytail(h):
    h.dome(low=28.3, high=29.3, reach=0.2)
    h.band(DRAWN)
    drawn_back(h, (0, 24.6, 4.15))
    h.both(lambda s: strand(h, s))
    tie(h, (0, 24.0, 4.75), (0, 0.8, -0.6), 0.85)
    for n, (x, out) in enumerate(((-0.75, 0.0), (0.75, 0.12), (0.0, 0.62))):
        h.lock([[x * 0.4, 24.2, 4.7 + out * 0.4], [x, 23.0, 5.3 + out], [x * 1.35, 21.2, 5.2 + out],
                [x * 1.2, 18.6 + 0.4 * n, 4.7 + out]], 1.7, 1.1, (0.6, 1, 1.1, 0.75), "HairBack")
    for n, (x, out, low) in enumerate(((-0.65, 0.0, 14.6), (0.7, 0.12, 14.0), (0.05, 0.5, 13.2))):
        h.lock([[x, 20.4, 4.7 + out], [x * 1.3, 18.0, 4.55 + out], [x * 0.9, low, 3.9 + out * 0.6]], 1.6, 1.0, (0.9, 1, 0.2),
               "HairBackEnd")


def high_ponytail(h):
    h.dome(low=28.3, high=29.3, reach=0.2)
    h.band(DRAWN)
    drawn_back(h, (0, 29.5, 2.7), 0.25, 0.1)
    for n, x in enumerate((-2.3, -0.8, 0.75, 2.3)):
        h.lock([[x, 23.0, 3.8], [x * 1.05, 25.4, 4.05 + 0.12 * (n % 2)], [x * 0.8, 28.2, 4.1 + 0.12 * (n % 2)], [x * 0.25, 29.7, 2.9]],
               1.8, 0.65, (0.7, 1, 1, 0.5))
    h.both(lambda s: strand(h, s, 24.0, 0.7))
    tie(h, (0, 30.3, 2.7), (0, 0.9, 0.44), 0.95, half=0.45)
    for n, (x, out) in enumerate(((-0.85, 0.0), (0.85, 0.12), (0.0, 0.65))):
        h.lock([[x * 0.5, 30.4, 2.8], [x, 31.5 + out * 0.8, 4.3], [x * 1.2, 30.1 + out * 0.7, 6.1 + out], [x * 1.3, 27.2, 6.7 + out],
                [x * 1.2, 23.9 + 0.3 * n, 6.1 + out]], 1.9, 1.2, (0.55, 1, 1.1, 1.1, 0.9))
    for n, (x, out) in enumerate(((-0.8, 0.0), (0.85, 0.12), (0.05, 0.6))):
        h.lock([[x, 25.2, 6.0 + out], [x * 1.35, 22.4, 5.8 + out], [x * 1.2, 18.7 + 0.4 * n, 5.1 + out]], 1.75, 1.05,
               (0.9, 1.05, 0.7), "HairBack")
    for n, (x, out, low) in enumerate(((-0.7, 0.0, 16.0), (0.7, 0.12, 15.2), (0.0, 0.5, 14.6))):
        h.lock([[x, 20.5, 5.15 + out], [x * 1.2, 18.4, 4.75 + out], [x * 0.7, low, 4.1 + out]], 1.55, 0.95, (0.9, 1, 0.2),
               "HairBackEnd")


def bun(h):
    h.dome(low=28.3, high=29.3, reach=0.2)
    h.band(DRAWN)
    drawn_back(h, (0, 28.4, 3.9), 0.25)
    for n, x in enumerate((-2.3, -0.8, 0.75, 2.3)):
        h.lock([[x, 23.0, 3.8], [x * 1.05, 25.2, 4.05 + 0.12 * (n % 2)], [x * 0.35, 27.9, 4.2 + 0.12 * (n % 2)]], 1.8, 0.65, (0.7, 1, 0.6))
    # The bun: a coil of thick turns round a heart, leaning back off the crown, in the shadow of its own foot
    heart, back, up = (0, 29.9, 5.0), (0, 0.5, 0.866), (0, 0.866, -0.5)

    def on(angle, radius, out):
        s, c = math.sin(math.radians(angle)), math.cos(math.radians(angle))
        return [heart[0] + s * radius, heart[1] + up[1] * c * radius + back[1] * out, heart[2] + up[2] * c * radius + back[2] * out]
    h.tube([on(0, 0, -1.9), on(0, 0, -0.4)], (1.3, 1.7), tone=-2.2, sides=8)
    for turn, (radius, out, size) in enumerate(((1.7, 0.0, 1.05), (0.85, 0.85, 0.85))):
        for n in range(4):
            start = 90 * n + 40 * turn
            h.tube([on(start + a, radius + 0.14 * (n % 2), out + 0.12 * (n % 2)) for a in (-12, 22, 56, 102)],
                   (size * 0.7, size * 1.05, size, size * 0.55), tone=0.5 * turn + 0.3 * (n % 2))
    h.tube([on(0, 0, 0.8), on(0, 0, 1.8)], (0.75, 0.4), tone=0.6)

    def loose(s):
        strand(h, s, 23.0 if s > 0 else 23.7, 0.85)
        h.lock([[1.6 * s, 23.6, 3.8], [2.0 * s, 22.7, 4.15], [1.7 * s, 21.5 + 0.3 * s, 4.1]], 0.7, 0.4, (0.8, 1, 0.3))
    h.both(loose)


def pigtails(h):
    h.dome()
    h.band(DRAWN)

    def side(s):
        # From the part in the middle to the tie above the ear
        for n, z in enumerate((-2.8, -1.2, 0.5, 2.2)):
            up = 0.13 * (n % 2)
            h.lock([[0.15 * s, 29.55 + up, z], [2.2 * s, 29.95 + up, z * 0.95], [3.75 * s, 28.8 + up, 0.7 + (z - 0.7) * 0.65],
                    [4.15 * s, 27.5, 0.8 + (z - 0.8) * 0.25]], 1.85, 0.75, (0.7, 1, 1, 0.6))
        h.lock([[3.4 * s, 26.6, -2.7], [4.0 * s, 27.0, -1.2], [4.2 * s, 27.3, 0.6]], 1.2, 0.55, (0.5, 1, 0.6))
        # The back, combed from the part in the middle up to the tie
        for n, y in enumerate((28.9, 27.7, 26.5, 25.3, 24.1, 23.1)):
            h.lock([[0.22 * s, y, 3.88 + 0.05 * (n % 2)], [2.0 * s, y + (27.4 - y) * 0.2, 4.02 + 0.09 * (n % 2)],
                    [3.55 * s, y + (27.4 - y) * 0.55, 3.55 + 0.09 * (n % 2)], [4.0 * s, y + (27.4 - y) * 0.85, 2.0]], 1.65, 0.55,
                   (0.85, 1, 0.9, 0.5), tone=0.15 * (n % 2))
        tie(h, (4.55 * s, 27.5, 0.8), (0.9 * s, 0.43, 0), 0.9)
        for n, (z, out) in enumerate(((0.0, 0.0), (1.6, 0.12), (0.8, 0.55))):
            low = (23.0, 22.8, 22.5)[n]
            h.lock([[4.7 * s, 27.6, 0.8 + (z - 0.8) * 0.4], [(5.7 + out) * s, 28.0 + out * 0.6, z], [(6.5 + out) * s, 26.4, z + (z - 0.8) * 0.3],
                    [(6.3 + out) * s, 24.6, z + (z - 0.8) * 0.3], [(5.6 + out) * s, low, z]], 1.9, 1.5, (0.6, 1, 1.15, 1.05, 0.25),
                   facing=[s, 0.3, 0])
        # The fringe, open in the middle
        h.lock([[0.3 * s, 29.4, -2.6], [0.8 * s, 29.35, -3.7], [1.5 * s, 28.1, -4.0], [2.1 * s, 26.85, -3.9]], 1.5, 0.65, (0.6, 1, 1, 0.4))
        h.lock([[1.6 * s, 29.3, -2.8], [2.3 * s, 29.05, -3.75], [2.95 * s, 27.7, -4.0], [3.3 * s, 26.0, -3.8]], 1.5, 0.65, (0.6, 1, 1, 0.35))
    h.both(side)


def braid(h):
    h.dome(low=28.3, high=29.3, reach=0.2)
    h.band(DRAWN)
    drawn_back(h, (0, 28.0, 3.95), 0.45)
    for s in (1, -1):
        for n, (y, z) in enumerate(((25.6, 2.0), (24.0, 2.3))):
            h.lock([[3.6 * s, y, z], [2.6 * s, y + 0.3, 3.85], [0.7 * s, y + 0.1 - 0.6 * n, 4.2]], 1.5, 0.6, (0.6, 1, 0.7))
    h.both(lambda s: strand(h, s, 23.6))
    # Woven into the hair from the crown down, then free
    plait(h, "Head", [[0, 28.7, 4.4], [0, 26.3, 4.9], [0, 23.7, 4.92]], 2.9, 1.13, 5, shrink=1.0)
    plait(h, "HairBack", [[0, 24.2, 4.9], [0, 21.8, 4.97], [0, 18.9, 4.66]], 2.8, 1.25, 5, first=1, shrink=0.95)
    plait(h, "HairBackEnd", [[0, 20.0, 4.65], [0, 17.0, 4.4], [0, 14.4, 4.0]], 2.6, 1.2, 5, shrink=0.75)
    tie(h, (0, 14.0, 3.95), (0, 1, 0.12), 0.72, "HairBackEnd")
    for n, x in enumerate((-0.35, 0.4)):
        h.lock([[x * 0.6, 14.1, 3.95], [x * 1.6, 13.0, 3.95 + 0.12 * n], [x, 11.7 + 0.4 * n, 3.7 + 0.12 * n]], 0.95, 0.8, (0.7, 1, 0.25),
               "HairBackEnd")


def twin_braids(h):
    h.dome()
    h.band(LONG)
    corners(h, 23.0)

    def side(s):
        part = "HairR" if s > 0 else "HairL"
        for n, z in enumerate((-2.55, -0.95, 0.7, 2.4)):
            up = 0.13 * (n % 2)
            h.lock([[0.15 * s, 29.55 + up, z], [2.3 * s, 30.0 + up, z * 0.95], [(4.0 + up) * s, 28.6 + up, z * 0.95],
                    [(4.5 + up) * s, 26.6, z * 0.75 - 0.4], [(4.35 + up) * s, 24.9 - 0.2 * n, z * 0.45 - 1.4]], 2.0, 0.75, (0.7, 1, 1, 1, 0.6))
        for n, x in enumerate((0.9, 2.7)):
            up = 0.13 * (n % 2)
            h.lock([[x * 0.4 * s, 29.6 + up, 1.6], [x * s, 29.6 + up, 3.3], [x * 1.05 * s, 27.4, 4.3 + up], [(x + 0.8) * s, 24.6, 4.0 + up],
                    [(x + 1.2) * s, 23.0, 3.3]], 1.95, 0.7, (0.6, 1, 1, 1, 0.5))
        plait(h, "Head", [[4.35 * s, 25.6, -1.5], [4.0 * s, 24.6, -2.9], [3.2 * s, 23.6, -3.75]], 1.9, 1.05, 3, shrink=1.0)
        plait(h, part, [[3.0 * s, 24.3, -3.75], [2.9 * s, 22.2, -3.85], [2.8 * s, 19.9, -3.75]], 2.0, 1.05, 4, first=1, shrink=1.0)
        plait(h, part + "End", [[2.8 * s, 20.9, -3.66], [2.7 * s, 18.4, -3.58], [2.6 * s, 16.0, -3.45]], 1.85, 0.98, 5, shrink=0.8)
        tie(h, (2.6 * s, 15.7, -3.45), (0, 1, 0), 0.6, part + "End")
        h.lock([[2.6 * s, 15.8, -3.45], [2.6 * s, 14.9, -3.55], [2.5 * s, 13.8, -3.35]], 1.1, 0.8, (0.7, 1, 0.25), part + "End")
        h.lock([[0.2 * s, 29.45, -3.0], [1.5 * s, 29.6, -3.95], [2.6 * s, 28.1, -4.25], [3.4 * s, 26.4, -4.05]], 1.5, 0.65, (0.6, 1, 1, 0.45))
    h.both(side)


def dreadlocks(h):
    h.dome(tone=-1.2)
    h.band(LONG, tone=-1.2)

    def knots(length, thick):
        """The sizes of a dread along its path: lumps where it was rolled."""
        return [thick * (0.8 if i == 0 else 0.7 if i == length - 1 else (1.0, 0.86)[i % 2]) for i in range(length)]

    def dread(path, thick, bone="Head", tone=0.0):
        h.tube(path, knots(len(path), thick), bone, tone=tone)
    ends = [(-47, 25.0), (-74, 22.9), (-96, 22.6), (-118, 22.9), (48, 24.6), (75, 22.7), (97, 23.0), (119, 22.7)]
    for n, (angle, low) in enumerate(ends):
        up, lean = 0.2 * (n % 3), 5 * (n % 3 - 1)
        dread([around(angle, -3.0, 29.7 + up), around(angle, -1.0, 30.1 + up), around(angle, 0.45, 29.1 + up),
               around(angle + lean, 0.95, 27.4), around(angle + lean, 1.0 + 0.1 * (n % 2), (27.4 + low) / 2),
               around(angle + lean * 0.5, 0.83, low)], 0.8, tone=0.2 * (n % 2))
    for n, x in enumerate((-3.0, -1.8, -0.6, 0.6, 1.8, 3.0)):
        up = 0.16 * (n % 2)
        dread([[x * 0.4, 29.8 + up, 0.6], [x * 0.9, 30.0 + up, 2.6], [x, 28.8 + up, 4.1 + up], [x * 1.02, 26.6, 4.45 + up], [x, 24.8, 4.3 + up],
               [x, 23.3, 4.3 + up]], 0.74, tone=0.2 * (n % 2))
    for n, s in enumerate((1, -1)):
        dread([[1.2 * s, 29.8, 0.9], [2.6 * s, 29.9, 2.5], [3.6 * s, 28.6, 3.6], [3.85 * s, 26.6, 3.8], [3.75 * s, 24.7, 3.75],
               [3.7 * s, 22.9 + 0.3 * n, 3.7]], 0.82)
    # A second row from the crown, so the top is not bare
    for n, angle in enumerate((-150, -100, -65, 62, 102, 148)):
        dread([around(angle, -3.2, 30.2), around(angle, -1.6, 30.75), around(angle, 0.6, 30.0), around(angle, 1.55, 28.3),
               around(angle + 4, 1.75, 26.1 + 0.4 * (n % 2))], 0.7, tone=0.3 * (n % 2))
    for n, x in enumerate((-2.9, -1.75, -0.6, 0.55, 1.7, 2.85)):
        up, low = 0.22 * (n % 2), (13.8, 12.7, 13.5, 12.3, 13.9, 13.1)[n]
        dread([[x, 24.2, 4.2 + up], [x * 1.03, 22.6, 4.4 + up], [x, 21.0, 4.3 + up], [x * 1.02, 19.0, 4.2 + up]], 0.72, "HairBack",
              0.2 * (n % 2))
        dread([[x, 20.2, 4.15 + up], [x * 0.98, 18.2, 4.1 + up], [x * 1.02, 16.2, 3.95 + up], [x, low, 3.7 + up]], 0.66, "HairBackEnd",
              0.2 * (n % 2))

    def side(s):
        part = "HairR" if s > 0 else "HairL"
        for n, x in enumerate((2.2, 3.3)):
            z = -3.65 - 0.15 * n
            dread([[(x + 0.6) * s, 25.2, z], [x * s, 23.6, z - 0.1], [x * s, 21.8, z], [x * s, 20.0, z + 0.05]], 0.68, part, 0.2 * n)
            dread([[x * s, 21.1, z + 0.05], [x * 0.98 * s, 19.2, z + 0.05], [x * 0.95 * s, 16.4 + 1.1 * n, z + 0.2]], 0.61, part + "End",
                  0.2 * n)
    h.both(side)


# id: name, order, builder, and the color its ties come in
STYLES = {
    "bob": ("Bob", 200, bob),
    "long_straight": ("Long Straight", 210, long_straight),
    "long_wavy": ("Long Wavy", 220, long_wavy),
    "half_up": ("Half-Up", 230, half_up, LINEN),
    "ponytail": ("Ponytail", 240, ponytail, RED),
    "high_ponytail": ("High Ponytail", 250, high_ponytail, RED),
    "bun": ("Bun", 260, bun),
    "pigtails": ("Pigtails", 270, pigtails, RED),
    "braid": ("Braid", 280, braid, LEATHER),
    "twin_braids": ("Twin Braids", 290, twin_braids, LINEN),
    "dreadlocks": ("Dreadlocks", 300, dreadlocks),
}


def put(path, data, check):
    """Writes a file, or in a check tells whether it already holds the data (line ends aside)."""
    if check:
        same = path.exists() and path.read_bytes().replace(b"\r\n", b"\n") == data.replace(b"\r\n", b"\n")
        if not same:
            print("%s differs" % path)
        return same
    path.write_bytes(data)
    return True


def main(arguments):
    check = "--check" in arguments
    wanted = [a for a in arguments if not a.startswith("--")] or list(STYLES)
    fine = True
    for name in wanted:
        title, order, make, *ties = STYLES[name]
        h = Hair(name)
        make(h)
        h.skin = h.needed()
        flicker = coplanar(h)
        for pair in flicker:
            print("%s: %s and %s share %s at %s" % ((name,) + pair))
        fine &= not flicker
        fine &= put(ASSETS / "models/player/hair" / (name + ".bbmodel"), h.build({}).encode("utf-8"), check)
        accent = {"accent": ties[0], "accentName": "Hair Tie"} if ties else {}
        entry = json.dumps({"name": title, "order": order, "model": True, **accent}, indent=2) + "\n"
        fine &= put(ASSETS / "data/look/hair" / (name + ".json"), entry.replace("\n", "\r\n").encode("utf-8"), check)
        print("%s: %d parts, %d faces, %d%% of its %d px skin" % (
            name, len(h.parts), sum(len(p[3]) for p in h.parts), h.used * 100, h.skin))
    return 0 if fine else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
