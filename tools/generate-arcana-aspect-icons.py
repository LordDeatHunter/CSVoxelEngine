"""Deterministic generator of the 27 aspect icons of the magic system (17 aspects, 10 fused).

Writes OpenGLTest/assets/textures/arcana/aspects/<name>.png, 32x32 each, hard alpha. Every icon is a small object or
scene drawn below at its own 32x32 detail with the brush of arcana_emblem_brush.py: a body of about 28x28 texels,
one light from the top left, a fixed palette of its own around the aspect's main color (arcana_art_common.ALL), and a
contour in a dark tone of that color which is lit where the light meets it, so it reads on the book's paper and on
the dark panels alike. The look is that of the item sprites (ingots, copper and primitive tools, coal, plank): one plain
idea per icon, five or six muted swatches whose darks shift in hue, broad matte patches and next to no white shine.
No scaling, no blends.

Run from the repo root:
    python -I tools/generate-arcana-aspect-icons.py           (writes the 27 icons and the spare)
    python -I tools/generate-arcana-aspect-icons.py --check   (exit 1 if any file differs)
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import arcana_art_common as art  # noqa: E402
from arcana_emblem_brush import (Emblem, color, curve, depth, ellipse, grain, grown, hexes, moved, outline,  # noqa: E402
                                 polygon, rect, stroke, trimmed, where)

OUT_DIR = os.path.join(art.TEXTURES, "arcana", "aspects")
DRAWN = {}

# Icons kept for later: written beside the others, read by nothing yet
SPARE = ["mud_alternate"]


def aspect(draw):
    DRAWN[draw.__name__.rstrip("_")] = draw
    return draw


# ---- everyday --------------------------------------------------------------------------------------------------

@aspect
def fire(e):
    """One flame of three tongues, cooling from its heart to its edges."""
    ramp = hexes("8E1C1E C5301F E9581A F68B1E FBBF3A FFE88A")
    body = outline((14, 1.6, 1), (18.6, 6), (20, 11), (21.4, 13.4), (24.6, 8.4, 1), (27, 14.6), (27, 21.6), (23.4, 27.4),
                   (16, 29.8),
                   (8.6, 27.6), (4.8, 21.8), (5, 15.6), (7.6, 10.4, 1), (9.6, 14.6), (13, 11), (14.8, 6.4))
    body = trimmed(body)
    deep = depth(body)
    e.shade(body, ramp, lambda x, y: 0.03 + min(deep[int(x), int(y)], 6.5) * 0.088 + max(0, y - 12) * 0.019
            - abs(x - 15.4) * 0.012 + 0.07 * math.sin(x * 1.25 + y * 0.35))
    e.contour(color("4A0F18"), color("7A1A1C"))


@aspect
def frost(e):
    """A snowflake cut from ice: six ridged arms, barbed and tipped, round a faceted plate."""
    deep, shade, mid, light, white = hexes("2C6FC2 58AEEA 8FD8FF C9F0FF FFFFFF")
    c = 16.0

    def arm(angle):
        ax, ay = math.sin(angle), -math.cos(angle)
        px, py = -ay, ax
        at = lambda along, side: (c + ax * along + px * side, c + ay * along + py * side)  # noqa: E731
        whole = polygon(at(0, -1.3), at(9.5, -1.1), at(10.4, -2), at(14, 0), at(10.4, 2), at(9.5, 1.1), at(0, 1.3))
        for along, reach in ((5.4, 3.4), (8.6, 2.7)):
            for side in (-1, 1):
                whole |= stroke([at(along - 0.4, 0), at(along + reach * 0.72, side * reach)], 1.5, curved=False)
        toward = px * -0.55 + py * -0.7
        for x, y in whole:
            side = (x + 0.5 - c) * px + (y + 0.5 - c) * py
            bright = side * toward > 0
            e.fill({(x, y)}, light if bright else (mid if ax * -0.55 + ay * -0.7 > 0 else shade))
        e.fill(polygon(at(10.6, -1), at(13.4, 0), at(10.6, 1)), white if ay < 0.3 else light)

    for turn in (3, 2, 4, 1, 5, 0):
        arm(turn * math.pi / 3)
    plate = polygon(*[(c + 4.6 * math.sin(i * math.pi / 3), c - 4.6 * math.cos(i * math.pi / 3)) for i in range(6)])
    facets = [mid, shade, deep, shade, light, white]
    for x, y in plate:
        turn = math.atan2(x + 0.5 - c, c - y - 0.5) % math.tau
        e.fill({(x, y)}, facets[int(turn / (math.pi / 3)) % 6])
    e.fill(ellipse(c, c, 1.5), white)
    e.contour(color("1D3F8A"), color("2C6FC2"))
    e.close(color("1D3F8A"))


@aspect
def water(e):
    """A single heavy drop, lit through from the far side."""
    ramp = hexes("1B3A74 235796 2F78B4 4A9CCB 7CC4DC BCE6E6")
    drop = outline((16, 1.6, 1), (19, 7.6), (24, 14), (26.2, 20.4), (23.4, 27), (16, 30), (8.6, 27), (5.8, 20.4), (8, 14),
                   (13, 7.6))
    deep = depth(drop)

    def value(x, y):
        nx, ny = (x - 16) / 10.4, (y - 20) / 10.4
        lit = 0.52 - nx * 0.30 - ny * 0.16
        bounce = max(0.0, nx * 0.75 + ny * 0.75 - 0.46) * 1.15 if deep[int(x), int(y)] > 1.6 else 0.0
        return lit + bounce + 0.035 * grain(x, y, 1.4)
    e.shade(drop, ramp[:5], value)
    e.fill(stroke([(12.6, 13.4), (10, 17), (9.6, 20.4)], 1.6, 2.2), ramp[4])
    e.fill(stroke([(11.4, 15.6), (10.2, 18)], 1.4), ramp[5])
    e.contour(color("111F48"), color("1F4580"))


@aspect
def earth(e):
    """A clod torn out of the ground: a lit top with moss creeping over it, strata and stones in its broken sides."""
    ramp = hexes("5A331F 7E4E2B A8743F C9985E E6C08A")
    moss = hexes("3F6E28 6BA136 A6CC55")
    stone = hexes("6E625C A89C8E E2D8C4")
    left = polygon((3, 9), (13, 13), (13.4, 27), (11, 27), (10, 25), (8, 25), (7.4, 22), (5, 21), (4, 17), (3, 15))
    right = polygon((13, 13), (29, 9), (29, 14), (27.6, 18), (26, 20), (25.4, 23.6), (23, 23.6), (22, 26), (19.6, 26), (18.6, 30),
                    (15, 30), (14.4, 27.4), (13, 27))
    top = polygon((2.6, 9.4), (6, 5.8), (12, 4), (20, 3.6), (26, 5.2), (29.4, 8.6), (24, 12), (13.4, 14.4), (7, 12.4))
    e.fill(left, ramp[2])
    e.fill(right, ramp[1])
    for start, end, on_left, on_right in ((16.4, 18.4, ramp[3], ramp[2]), (22, 40, ramp[1], ramp[0])):
        e.fill(left & where(lambda x, y: start <= y + (13 - x) * 0.3 < end), on_left)
        e.fill(right & where(lambda x, y: start <= y + (x - 13) * 0.22 < end), on_right)
    e.fill(top, ramp[3])
    e.fill(polygon((5, 9), (8, 6), (13, 4.4), (20, 4), (15, 7.4), (9, 10.6)), ramp[4])
    e.fill(polygon((16, 13.8), (13.4, 14.4), (7, 12.4), (8, 11.4), (13.4, 13.2)), ramp[4])
    e.fill(outline((16, 3.4), (21, 3.2), (26, 4.8), (29.4, 8.4), (28.4, 12), (26.4, 10.4), (24.4, 14.6), (22.4, 11), (20, 12.6),
                   (18.4, 8.6), (17.6, 5.4)), moss[1])
    e.fill(polygon((18, 3.4), (24, 4), (27, 6.4), (23, 6.8), (20, 5.6)), moss[2])
    e.dots(moss[0], (28, 10), (27, 10), (28, 11), (25, 12), (24, 14), (23, 12), (25, 13), (22, 11), (20, 12), (19, 10))
    for x, y, wide in ((6, 15, 3), (18, 17, 4), (15, 24, 3), (22, 21, 3)):
        e.fill(rect(x, y, x + wide, y + 2) | rect(x + 1, y + 2, x + wide, y + 3), stone[1])
        e.dots(stone[2], (x, y), (x + 1, y))
        e.dots(stone[0], (x + wide - 1, y + 1), (x + wide - 1, y + 2), (x + 1, y + 2), (x + wide - 2, y + 2))
    e.dots(ramp[2], (9, 11), (10, 11), (13, 7), (12, 7))
    e.fill(rect(9, 27, 11, 29), ramp[1])
    e.dots(ramp[2], (9, 27))
    e.fill(rect(22, 28, 24, 29), ramp[1])
    e.contour(color("33190F"), color("6E4124"))


@aspect
def air(e):
    """Three gusts rolling over into curls, a leaf carried on one."""
    ramp = hexes("4C7F80 79AAA2 A9CFC0 D5EADB F6FBEF")
    dark, lit = color("1F4548"), color("3B6E70")
    for path, width, end in (([(12.6, 23.4), (16, 23.4), (20.8, 23.4), (23.6, 25.6), (21.4, 28.4), (18, 27.8)], 2.6, 2.0),
                             ([(4, 12.4), (10, 12.4), (16.4, 12), (20.4, 9), (19.4, 4.8), (15.6, 4.2), (14.6, 7.4)], 2.6, 2.0),
                             ([(2.6, 18), (12, 18), (21, 17.8), (27.4, 15.2), (27.8, 11), (24.4, 9.4), (23.2, 12.4)], 3.4, 2.0)):
        gust = stroke(path, width, end)
        for x, y in gust:
            up, down = (x, y - 1) not in gust, (x, y + 1) not in gust
            along = (x - 3) / 26
            pick = 4 if up and not down else (1 if down and not up else 3)
            if along < 0.16:
                pick -= 1
            if x > 24 or (y < 8 and x > 18):
                pick -= 1
            e.fill({(x, y)}, ramp[max(0, pick)])
        e.contour(dark, lit, gust)
    leaf = hexes("33602B 4F8A35 78B24A A9D270")
    blade = outline((2.4, 29, 1), (2.8, 24), (6, 21), (11.4, 20.6, 1), (11.2, 25), (8, 28.4))
    e.fill(blade, leaf[1])
    e.fill(blade & where(lambda x, y: x + y < 31), leaf[2])
    e.fill(blade & where(lambda x, y: x + y < 31 and y < 23.4), leaf[3])
    e.fill(blade & where(lambda x, y: abs(x * 0.94 + y - 31.4) < 0.6), leaf[0])
    e.contour(color("1D3B22"), color("33602B"), blade)


@aspect
def growth(e):
    """A sprout of two broad ribbed leaves breaking out of a clod of soil."""
    ramp = hexes("24592B 3A7D33 5AA43C 86C84F B9E07A")
    soil = hexes("3A2418 56381F 754E2B 956A3B B4874F")
    dark, lit = color("17351F"), color("2B6630")
    mound = outline((3.6, 29.8, 1), (4.4, 26.6), (8, 25), (11, 22.8), (16, 22.2), (20.6, 23), (24, 25.4), (27.6, 26.8),
                    (28.4, 29.8, 1))
    e.shade(mound, soil, lambda x, y: 0.92 - (y - 22) * 0.075 - (x - 6) * 0.014 + 0.20 * grain(x, y, 1.15))
    e.contour(color("26160F"), color("4A2E1B"))
    stem = stroke([(16.2, 25), (15.4, 21), (15.8, 15)], 3, 2.4)
    e.shade(stem, ramp[:4], lambda x, y: 0.95 - (x - 14) * 0.3)
    e.contour(dark, lit, stem)
    left = outline((16, 18.6, 1), (10.4, 18.6), (4.8, 14.6), (2.4, 5, 1), (9, 5.4), (14, 10.6))
    right = outline((15.6, 17.6, 1), (17.4, 11), (22, 6.8), (29.6, 5, 1), (28.4, 12.4), (23, 17))
    for leaf, tip, foot in ((right, (29.6, 5), (15.6, 17.6)), (left, (2.4, 5), (16, 18.6))):
        slope = (foot[1] - tip[1]) / (foot[0] - tip[0])
        rib = lambda x, y: y - tip[1] - (x - tip[0]) * slope  # noqa: E731
        side = 0.0 if leaf is left else 0.12
        e.shade(leaf, ramp, lambda x, y: (0.80 if rib(x, y) < 0 else 0.42) - side - abs(rib(x, y)) * 0.02
                + 0.13 * math.sin((x - y if leaf is right else x + y) * 1.05))
        e.fill(leaf & where(lambda x, y: -0.7 <= rib(x, y) < 0.5), ramp[4] if leaf is left else ramp[3])
        e.contour(dark, lit, leaf)
    e.fill(rect(15, 17, 17, 21), ramp[2])


# ---- forces ----------------------------------------------------------------------------------------------------

@aspect
def storm(e):
    """A bolt with a white-hot face and a deep side, throwing two sparks."""
    deep, amber, gold, main, pale, white = hexes("B8720F DE9A1C F2BE2A F5E14A FFF6A0 FFFFFF")
    bolt = polygon((13.4, 2), (25, 2), (20, 11), (27, 11), (9, 30), (13.6, 18), (6, 18))
    e.fill(bolt, deep)
    face = polygon((13.4, 2), (23, 2), (17.2, 12), (23.8, 12), (10.8, 26.4), (15.6, 16.4), (6, 16.4)) & bolt
    e.fill(face, main)
    e.fill(face - moved(face, -1, 0) - moved(face, 0, -1), gold)
    e.fill(polygon((14.6, 3), (18.6, 3), (12, 15), (8, 15)), pale)
    e.fill(polygon((15, 3), (16.8, 3), (11, 13.4), (9.4, 14)), white)
    e.fill(polygon((17.4, 12.8), (20.8, 12.8), (15.4, 18.6)), pale)
    e.dots(amber, (12, 25), (13, 24), (14, 22), (22, 12), (21, 13))
    e.contour(color("6B3A0A"), color("A8640F"))


@aspect
def void(e):
    """A hole in the world and what it is swallowing: light wound round a black disc."""
    ramp = hexes("2F1263 5B2A8C 7238BE 9A5CE0 CE9BFF F4DCFF")
    black, faint = hexes("0D0418 1E0B38")
    cx, cy = 16, 16

    def polar(x, y):
        dx, dy = x - cx, (y - cy) / 0.92
        return math.hypot(dx, dy), math.atan2(dy, dx)

    def wind(x, y):
        r, a = polar(x, y)
        return ((a / math.tau) * 3 + math.log(max(r, 1)) * 1.55) % 1.0

    swirl = where(lambda x, y: polar(x, y)[0] < 9.6 or (polar(x, y)[0] < 14.8 - wind(x, y) * 7.5))
    e.shade(swirl, ramp, lambda x, y: 0.98 - wind(x, y) * 0.62 - max(0, polar(x, y)[0] - 7) * 0.045)
    e.fill(ellipse(cx, cy, 6.6, 6.2), ramp[5])
    e.fill(ellipse(cx + 0.5, cy + 0.5, 6.2, 5.8), ramp[4])
    e.fill(ellipse(cx, cy, 5.4, 5.0), black)
    e.fill(ellipse(cx + 0.6, cy + 0.6, 4.6, 4.2) - ellipse(cx - 0.4, cy - 0.4, 4.6, 4.2), faint)
    e.contour(color("22094A"), color("5A2A9E"))


@aspect
def light(e):
    """A sun with faceted rays, long and short by turns."""
    umber, gold, straw, main, white = hexes("C98A26 F0B93E FFDD7A FFF3B8 FFFFFF")
    c = 16.0
    for i in range(16):
        turn = i * math.tau / 16
        reach, half = (14.4, 3.2) if i % 4 == 0 else (14.0, 3.4) if i % 2 == 0 else (11.4, 1.9)
        ax, ay = math.sin(turn), -math.cos(turn)
        ray = polygon((c + ax * reach, c + ay * reach), (c + ax * 5 - ay * half, c + ay * 5 + ax * half),
                      (c + ax * 5 + ay * half, c + ay * 5 - ax * half))
        for x, y in ray:
            side = (x + 0.5 - c) * -ay + (y + 0.5 - c) * ax
            lit = side * (-ay * -0.55 + ax * -0.7) > 0
            e.fill({(x, y)}, main if lit else gold)
    e.fill(ellipse(c, c, 7.8), umber)
    e.ball(c, c, 7.0, 7.0, [gold, straw, straw, main, main, main, main, white], 0.1, 1.0)
    e.contour(color("8A4F14"), color("B87820"))


@aspect
def blood(e):
    """Thin runs of blood down from a wet edge, the longest breaking up above their beads."""
    ramp = hexes("5A0C1A 7E1420 A31D27 C43432 E06450")
    film = outline((2, 2, 1), (30, 2, 1), (29.6, 7), (26, 8), (23, 6.6), (19, 8.4), (15, 7), (11, 9), (7.6, 7.4), (3.4, 8))
    runs = [(4.5, 17, 1.7), (10.5, 27, 2.6), (15.5, 13, 1.5), (20.5, 21.4, 2.2), (27.5, 15.4, 1.8)]
    whole = set(film)
    for x, foot, r in runs:
        whole |= stroke([(x, 5), (x, foot)], 2.9, 1.9, curved=False) | ellipse(x, foot, r, r * 1.25)
    e.shade(whole, ramp, lambda x, y: 0.50 + 0.10 * grain(x, y, 1.7) + (0.16 if y < 4 else 0) - (x - 4) * 0.005)
    e.fill(whole - moved(whole, -1, 0), ramp[1])
    for x, foot, r in runs:
        bead = ellipse(x, foot, r, r * 1.25)
        e.fill(bead - moved(bead, -1, -1), ramp[0])
        e.dots(ramp[4], (int(x - r * 0.45), int(foot - r * 0.3)))
        e.dots(ramp[3], (int(x - r * 0.45), int(foot - r * 0.3) - 1))
    e.contour(color("300612"), color("5A0C1A"))


# ---- oddities --------------------------------------------------------------------------------------------------

@aspect
def time(e):
    """An hourglass between two bronze plates, half run out."""
    bronze = hexes("4A2A14 6E4420 94632E BA8740 DDB160")
    glass = hexes("5F7F88 8DAFB0 BAD3CB E6F2E6")
    sand = hexes("9C6A20 C9932C E6BC48 F7DE84")
    bulb = outline((7, 5, 1), (25, 5, 1), (24.6, 9.6), (21, 13.6), (17.8, 16), (21, 18.4), (24.6, 22.4), (25, 27, 1), (7, 27, 1),
                   (7.4, 22.4), (11, 18.4), (14.2, 16), (11, 13.6), (7.4, 9.6))
    e.shade(bulb, glass[:3], lambda x, y: 0.95 - (x - 8) / 17)
    e.fill(bulb & where(lambda x, y: y > 9.6 and y < 16), sand[2])
    e.fill(bulb & where(lambda x, y: y > 9.6 and y < 16 and x > 18.4), sand[1])
    e.fill(bulb & rect(8, 9, 21, 10), sand[3])
    e.fill(rect(15, 14, 17, 24), sand[2])
    pile = bulb & where(lambda x, y: y > 21 + abs(x - 16) * 0.5)
    e.shade(pile, sand, lambda x, y: 0.82 - (x - 9) * 0.036 - (y - 22) * 0.035 + 0.12 * grain(x, y))
    e.fill(bulb & (rect(8, 6, 10, 9) | rect(9, 20, 10, 23)), glass[3])
    e.contour(color("2C2A38"), color("4C6470"), bulb)
    for top in (1, 26):
        plate = rect(4, top, 28, top + 5) - {(4, top), (27, top), (4, top + 4), (27, top + 4)}
        e.shade(plate, bronze, lambda x, y: 0.98 - (y - top) * 0.17 - (x - 4) * 0.012 + 0.09 * grain(x, y))
        e.contour(color("2A160E"), color("4A2A14"), plate)


@aspect
def gravity(e):
    """A great weight slammed into the ground, the ground split under it and chips thrown up on both sides."""
    ramp = hexes("35249A 5242CC 7A6CFF A89FFF E0DCFF")
    slab = hexes("3A2F6E 5C4F9A 8A7DC8 BDB2EC")
    dark, lit, pit = color("1C1058"), color("4334B4"), color("160C40")
    ground = outline((2, 25, 1), (8, 23), (24, 22), (30, 23.6, 1), (28, 27), (25, 29.6, 1), (19, 28.6), (14, 30, 1), (9, 28.6),
                     (4, 28.4))
    e.fill(ground, slab[1])
    e.fill(ground & where(lambda x, y: y < 27), slab[2])
    e.fill(ground & where(lambda x, y: y < 27 and x < 6), slab[3])
    e.dots(pit, (4, 27), (5, 28), (27, 25), (28, 26), (26, 26), (25, 27), (12, 28), (13, 29), (20, 27), (21, 28))
    for left, top, rows in ((2, 17, ("ab", "bc", "bc")), (28, 13, ("ab", "bc", "bc")), (4, 8, ("ab.", "bbc", ".cc")),
                            (25, 3, ("ab", "bc"))):
        e.stamp(left, top, rows, {"a": slab[3], "b": slab[2], "c": slab[0]})
    ring = ellipse(16, 5.4, 4.2, 3.8) - ellipse(16, 5.4, 1.9, 1.6)
    e.relief(ring, ramp, 2, 0, 1)
    e.contour(dark, lit)
    front = polygon((8, 11), (19, 11), (21, 27), (4, 27))
    side = polygon((19, 11), (23.6, 9), (28, 24), (21, 27))
    top = polygon((8, 11), (12, 8.6), (23.8, 8.6), (19, 11.6))
    e.fill(front, ramp[2])
    e.fill(front & where(lambda x, y: x < 9.6 - (y - 11) * 0.25), ramp[3])
    e.fill(front & where(lambda x, y: y > 25), ramp[1])
    e.fill(side, ramp[1])
    e.fill(side & where(lambda x, y: y > 20 + (x - 21) * -0.4), ramp[0])
    e.fill(top, ramp[4])
    e.fill(front & where(lambda x, y: x > 18 + (y - 11) * 0.125), ramp[3])
    # an arrow cut into its face, pointing down
    for y, left, right in ((14, 11, 15), (15, 11, 15), (16, 11, 15), (17, 11, 15), (18, 9, 17), (19, 10, 16), (20, 11, 15), (21, 12, 14)):
        e.fill(rect(left, y, right, y + 1), ramp[0])
    e.dots(ramp[4], (9, 19), (10, 20), (11, 21), (12, 22), (13, 22), (14, 21), (15, 20), (16, 19))
    e.contour(dark, lit, front | side | top)


@aspect
def mirror(e):
    """A silver hand mirror with a violet stone in its crest, the sky and a long glint in its glass."""
    silver = hexes("4B5B78 7E90AC C7D3DE E8EFF5 FFFFFF")
    sky = hexes("2F5790 4A80BC 86BCE6 CDEEFF FFFFFF")
    gem = hexes("7A3CC0 C08CFF F0DCFF")
    dark, lit = color("26334E"), color("56688A")
    handle = rect(14, 22, 18, 28) | rect(13, 28, 19, 30)
    e.fill(handle, silver[2])
    e.fill(rect(14, 22, 15, 28) | rect(13, 28, 15, 30), silver[4])
    e.fill(rect(17, 22, 18, 28) | rect(18, 28, 19, 30), silver[1])
    e.fill(rect(14, 26, 18, 27), silver[0])
    e.contour(dark, lit)
    collar = polygon((11, 21), (21, 21), (18, 25), (14, 25))
    frame = ellipse(16, 13.4, 9.6, 9.6) | collar | ellipse(16, 4, 3.4, 2.4)
    e.relief(frame, silver, 2.6, 0, 1.05)
    e.contour(dark, lit, frame)
    glass = ellipse(16, 13.4, 6.9, 6.9)
    e.fill(grown(glass), silver[0])
    e.shade(glass, sky[:3], lambda x, y: 0.1 + (y - 6) / 15)
    e.fill(glass & where(lambda x, y: 21 < x + y < 26), sky[3])
    e.fill(glass & where(lambda x, y: 22 < x + y < 25 and x < 17), sky[4])
    e.fill(glass & where(lambda x, y: 28 < x + y < 30), sky[3])
    e.fill(rect(15, 3, 17, 5), gem[1])
    e.dots(gem[2], (15, 3))
    e.dots(gem[0], (16, 4))


@aspect
def hunger(e):
    """A pair of jaws about to close."""
    skin = hexes("3A4418 566420 78872B 9DA83C C3C860")
    bone = hexes("8F7A4E C4AE78 E8DCAC")
    maw = hexes("1E0C14 3E1420 64202A")
    head = outline((3.4, 6), (6, 3), (11, 2.4), (16, 3.4), (21, 2.4), (26, 3), (28.6, 6), (28.8, 16), (28.6, 26), (25, 29),
                   (16, 29.6),
                   (7, 29), (3.4, 26), (3.2, 16))
    e.shade(head, skin, lambda x, y: (0.86 - (y - 3) * 0.045 if y < 13 else 0.72 - (y - 20) * 0.055) - (x - 4) * 0.012
            + 0.13 * grain(x, y, 1.25))
    e.contour(color("1E2410"), color("445018"))
    mouth = where(lambda x, y: 9.4 + ((x - 16) / 13) ** 2 * 1.6 < y < 22.6 - ((x - 16) / 13) ** 2 * 1.6) & head
    e.fill(mouth, maw[0])
    e.fill(mouth - moved(mouth, 0, 1), maw[2])
    e.fill(mouth - moved(mouth, 0, -1), maw[1])
    for x, top, wide, tall in ((4, 10, 4, 6), (9, 9, 5, 9), (15, 9, 4, 6), (20, 9, 5, 9), (26, 10, 3, 5),
                               (7, 21, 3, -5), (12.4, 22, 4, -8), (17.6, 22, 4, -8), (24, 21, 3, -5)):
        tooth = polygon((x, top), (x + wide, top), (x + wide * 0.5, top + tall))
        e.fill(tooth, bone[1])
        e.fill(tooth & where(lambda px, py: px > x + wide * 0.62), bone[0])
        e.fill(tooth & where(lambda px, py: px < x + wide * 0.42), bone[2])


# ---- worldly ---------------------------------------------------------------------------------------------------

@aspect
def echo(e):
    """A bell in green bronze, its ringing going out on both sides."""
    ramp = hexes("11685F 1F978A 3FD0B8 86EBD6 DBFFF4")
    brass = hexes("9A5F1C F0B440 FFEBA0")
    dark, lit = color("0A3B3C"), color("1B7F78")
    for side in (-1, 1):
        for reach, spread, paint in ((9.6, 34, ramp[3]), (13.4, 40, ramp[2])):
            wave = [(16 + side * reach * math.cos(math.radians(t)), 11 + reach * math.sin(math.radians(t)))
                    for t in range(-spread, spread + 1, spread // 2)]
            e.fill(stroke(wave, 1.7), paint)
    e.contour(dark, lit)
    clapper = ellipse(17.4, 27, 2.6, 2.5)
    e.relief(clapper, brass, 2, 0, 1)
    e.contour(color("5A300C"), color("9A5F1C"), clapper)
    loop = ellipse(16, 4.4, 2.8, 2.6) - ellipse(16, 4.6, 1.0, 1.0)
    e.relief(loop, ramp, 2, 0, 1)
    e.contour(dark, lit, loop)
    bell = outline((16, 6), (19.6, 8), (20.8, 13), (22, 19), (25.4, 24, 1), (6.6, 24, 1), (10, 19), (11.2, 13), (12.4, 8))
    e.shade(bell, ramp, lambda x, y: 1.02 - abs(x - 13.6 + (y - 10) * 0.12) / (5.4 + max(0, y - 8) * 0.34))
    for y, paint in ((10, ramp[1]), (19, ramp[1]), (21, ramp[0])):
        e.fill(bell & rect(0, y, 32, y + 1), paint)
        e.fill(bell & rect(0, y + 1, 18, y + 2), ramp[4] if y > 10 else ramp[3])
    e.fill(bell & rect(20, 22, 32, 24), ramp[1])
    e.contour(dark, lit, bell)


@aspect
def metal(e):
    """An anvil with a polished face, a bar still glowing on it."""
    ramp = hexes("333C4E 566174 7F8A96 A9B5C1 DCE5EC FFFFFF")
    heat = hexes("C43A12 FF7A22 FFC24A FFF2B4")
    dark, lit = color("1A2030"), color("4A566A")
    foot = polygon((9, 23), (22, 23), (25.6, 27), (25.6, 30), (5.4, 30), (5.4, 27))
    waist = polygon((10.4, 16), (21.4, 16), (19.4, 20), (22, 24), (9, 24), (12, 20))
    body = polygon((2, 11.4), (8, 11), (29, 11), (29, 15.4), (24, 17), (10, 17), (5, 14.6))
    e.fill(foot | waist, ramp[2])
    e.fill((foot | waist) & where(lambda x, y: x > 17.6 + max(0, y - 23) * 0.5), ramp[1])
    e.fill(waist & where(lambda x, y: x < 13.4), ramp[3])
    e.fill(waist & rect(0, 16, 32, 18), ramp[0])
    e.fill(foot & rect(0, 23, 32, 27) & where(lambda x, y: y > 25 or x < 12), ramp[3])
    e.fill(foot & rect(0, 26, 19, 27), ramp[4])
    e.fill(foot & rect(0, 28, 32, 30), ramp[1])
    e.fill(foot & rect(18, 27, 32, 30), ramp[0])
    e.contour(dark, lit)
    e.fill(body, ramp[2])
    e.fill(body & where(lambda x, y: x > 21), ramp[1])
    e.fill(body & where(lambda x, y: x < 10), ramp[3])
    e.fill(body & where(lambda x, y: y > 15), ramp[1])
    e.fill(body & where(lambda x, y: y > 15 and x > 20), ramp[0])
    face = polygon((2, 11.6), (8, 9), (11, 8), (29.4, 8), (28.6, 11.6))
    e.fill(face, ramp[4])
    e.fill(polygon((9, 8.6), (22, 8.6), (18, 10.4), (6, 10.4)), ramp[5])
    e.fill(face & rect(0, 11, 32, 12), ramp[3])
    e.dots(ramp[0], (26, 9), (27, 9))
    e.dots(ramp[0], (10, 12), (10, 13), (10, 14), (10, 15))
    e.contour(dark, lit, body | face)
    bar = polygon((11, 7.6), (14, 4), (25, 4), (22, 7.6), (22, 9.6), (11, 9.6))
    e.fill(bar, heat[1])
    e.fill(polygon((11.4, 7), (14, 4), (25, 4), (22.4, 7)), heat[2])
    e.fill(rect(13, 5, 20, 6), heat[3])
    e.fill(bar & where(lambda x, y: x > 22 and y > 6), heat[0])
    e.fill(bar & rect(0, 9, 32, 10), heat[0])
    e.contour(color("6E1A0A"), color("A8300F"), bar)


@aspect
def soul(e):
    """A wisp with hollow eyes, trailing off into its tail."""
    ramp = hexes("6E3080 9A4AA2 C573C2 E3A0DC F7CFF0")
    body = outline((13, 1.8, 1), (18, 4.2), (23.4, 8), (25.4, 14), (23.6, 20), (21.6, 23), (23.4, 26), (28, 27.4, 1),
                   (23, 30), (16.4, 28.4),
                   (10.4, 24), (6.4, 18.4), (5.6, 12), (8.4, 7.4), (12.6, 5))
    body = trimmed(body)
    e.shade(body, ramp, lambda x, y: 0.94 - (x - 7) * 0.026 - abs(y - 9) * 0.020 + 0.07 * grain(x, y, 1.6))
    for x in (9, 16):
        eye = outline((x, 12.6), (x + 1.6, 10.6), (x + 4.4, 11.4), (x + 4.4, 15.4), (x + 2.4, 17.2), (x + 0.2, 15.6))
        e.fill(eye, color("3C1450"))
        e.fill(eye - moved(eye, 0, 1), color("230A32"))
    e.contour(color("38154A"), color("6E3080"))


# ---- fused -----------------------------------------------------------------------------------------------------

@aspect
def steam(e):
    """Three wisps rising side by side, each thinning out into a curl."""
    ramp = hexes("7D8CA3 AAB7C5 D2DADD F4F5EF")
    for path in ([(6, 28.6), (8.6, 25), (7.8, 21.4), (4.6, 18), (4.4, 14), (7.4, 11), (8.6, 8), (7, 5.6)],
                 [(25, 28.6), (27.6, 25), (26.8, 21.4), (23.6, 18), (23.4, 14), (26.4, 11), (27.6, 8), (26, 5.6)],
                 [(15.4, 30.4), (18, 26.6), (17.2, 22), (13.6, 17.8), (13.6, 13), (17, 9.4), (18, 5.6), (16, 2.6)]):
        line = curve(path)
        wisp = set()
        for step, (x, y) in enumerate(line):
            wisp |= ellipse(x, y, 0.75 + 1.25 * math.sin(math.pi * step / (len(line) - 1)) ** 0.8)
        for x, y in wisp:
            left, right = (x - 1, y) in wisp, (x + 1, y) in wisp
            pick = 0 if left and not right else (1 if (x + 2, y) not in wisp and left else 3)
            e.fill({(x, y)}, ramp[min(pick, 2) if y < 8 or y > 26 else pick])
        e.contour(color("333E58"), color("5E6C88"), wisp)


@aspect
def magma(e):
    """A cone of dark rock, its crater full and two streams of lava down its flanks."""
    rock = hexes("28222A 3B343B 544B50 716567 91827E")
    lava = hexes("9A1F1E D23A1E F4701A FBA82C FFE27A")
    cone = outline((10.6, 9, 1), (21.4, 9, 1), (23, 15), (26, 22), (30.4, 29.6, 1), (1.6, 29.6, 1), (6, 22), (9, 15))
    e.shade(cone, rock, lambda x, y: 0.90 - (x - (11 - (y - 9) * 0.45)) / (11 + (y - 9) * 0.88) * 0.80 + 0.13 * grain(x, y, 1.2))
    for path, width, end in (([(14, 9), (12.6, 14), (14.6, 18), (12.4, 23), (12.8, 30)], 3.0, 4.4),
                             ([(20, 9), (20.4, 13), (21.4, 16.4)], 2.4, 1.8)):
        flow = stroke(path, width, end) & cone
        e.fill(grown(flow) & cone, rock[0])
        e.shade(flow, lava[1:4], lambda x, y: 1.05 - (y - 9) * 0.042 + 0.12 * grain(x, y))
    e.contour(color("171218"), color("3B343B"))
    pool = ellipse(16, 9.4, 6, 2.0)
    burst = outline((11.4, 9.6), (10.6, 6.4), (12, 3.6, 1), (14, 6), (16.4, 1.6, 1), (18.2, 5.4), (21, 4, 1), (20.6, 9.6)) | pool
    deep = depth(burst)
    e.shade(burst, lava, lambda x, y: 0.12 + deep[int(x), int(y)] * 0.17 + max(0, y - 5) * 0.045)
    e.contour(color("5A1218"), color("8A1C1C"), burst)
    for left, top in ((5, 7), (25, 5)):
        clot = rect(left, top, left + 2, top + 2)
        e.fill(clot, lava[2])
        e.dots(lava[1], (left + 1, top + 1))
        e.dots(lava[3], (left, top))
        e.contour(color("5A1218"), color("8A1C1C"), clot)


@aspect
def mud(e):
    """A wet pool of mud, sagging over its own edge, with bubbles coming up through it."""
    ramp = hexes("38261B 523A29 6F5138 8E6D4B B08E64 DCC49C")
    dark, lit = color("1F1510"), color("38261B")
    pool = outline((1.6, 17.6), (4.6, 13.6), (10, 12.4), (16, 11.4), (23, 12.6), (28.4, 14.4), (30.4, 18), (27.6, 21.6), (20, 23.2),
                   (11, 23), (4.4, 21.4))
    sag = moved(pool, 0, 1) | moved(pool, 0, 2) | moved(pool, 0, 3)
    for x, foot, wide in ((7, 27.4, 3.4), (14.6, 29, 3.8), (21.4, 26.6, 2.6), (26, 25.6, 2.6)):
        sag |= stroke([(x, 20), (x, foot - wide / 2)], wide)
    e.shade(sag, ramp[:3], lambda x, y: 0.78 - (x - 4) * 0.016 - (y - 20) * 0.02)
    e.dots(ramp[3], (6, 25), (6, 26), (13, 26), (13, 27), (20, 25))
    e.fill(pool, ramp[2])
    ring = lambda x, y, cx, cy: math.hypot(x - cx, (y - cy) * 2.1)  # noqa: E731
    e.shade(pool, ramp[1:5], lambda x, y: 0.50 - (x - 6) * 0.008
            + 0.26 * math.sin(min(ring(x, y, 20.4, 16.4), ring(x, y, 8.8, 17.6) + 1.4) * 1.18 - 0.9))
    e.fill(pool - moved(pool, 0, -1), ramp[4])
    e.contour(dark, lit)
    for cx, cy, r in ((20.5, 14.5, 5), (8.9, 16.6, 3.4)):
        dome = ellipse(cx, cy, r, r) & where(lambda x, y: y < cy + r * 0.45)
        e.ball(cx, cy, r, r, ramp[:5], 0.10, 1.0, dome)
        e.contour(dark, lit, dome)
        e.dots(ramp[5], (int(cx - r * 0.45), int(cy - r * 0.55)), (int(cx - r * 0.45) - 1, int(cy - r * 0.55) + 1))


@aspect
def mud_alternate(e):
    """A handful of mud thrown at a wall: thick in the middle, flung out in lobes, starting to run. No aspect uses it."""
    ramp = hexes("3B281C 553C2A 72533A 917050 B39268")
    dark, lit = color("1F1510"), color("3B281C")
    splat = ellipse(15.6, 14.8, 10.8, 8.8)
    for path, width, end, bead in (([(12, 12), (5.4, 6.4)], 5, 2.6, 2.3), ([(18, 10), (20.8, 5.2)], 6, 3.2, 2),
                                   ([(20, 14), (28, 12.6)], 5, 2.4, 2.1), ([(12, 16), (4, 18)], 5.4, 2.6, 2.2),
                                   ([(21, 18), (25, 22.4)], 6, 3.4, 2.4), ([(17, 18), (17.4, 27)], 5.6, 3, 2.4),
                                   ([(10.4, 19), (9.6, 23)], 5, 3, 1.9)):
        splat |= stroke(path, width, end, curved=False) | ellipse(*path[-1], bead)
    splat = trimmed(splat)
    deep = depth(splat)

    def value(x, y):
        at = (int(x), int(y))
        rise = [deep.get((at[0] + dx, at[1] + dy), 0) for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))]
        return 0.50 + 0.10 * (rise[0] - rise[1]) + 0.13 * (rise[2] - rise[3]) + 0.17 * grain(x, y, 1.45) - (y - 14) * 0.006
    e.shade(splat, ramp, value)
    e.contour(dark, lit)
    for x, y, r in ((12.6, 3.4, 1.4), (28.4, 18, 1.5), (3.6, 25, 1.6)):
        drop = ellipse(x, y, r)
        e.fill(drop, ramp[2])
        e.dots(ramp[3], (int(x - 0.6), int(y - 0.6)))
        e.contour(dark, lit, drop)


@aspect
def blizzard(e):
    """A heavy snow cloud, its flakes driven sideways."""
    ramp = hexes("4A6488 6F90B0 9DBCD0 CADFE6 F2F8F4")
    dark, lit = color("22324F"), color("46628A")
    for x, y, run, fall in ((12, 18, 4, 7), (19.4, 18, 5, 9), (26.6, 18, 4, 7)):
        streak = stroke([(x, y), (x - run, y + fall)], 1.5, 1.5, curved=False)
        e.shade(streak, ramp[2:], lambda px, py: (py - y) / fall)
        e.contour(dark, lit, streak)
    for left, top in ((1, 19), (11, 27), (27, 26)):
        rows = (".w.", "wlw", ".w.")
        flake = {(left + x, top + y) for y, row in enumerate(rows) for x, letter in enumerate(row) if letter != "."}
        e.stamp(left, top, rows, {"w": ramp[4], "l": ramp[3]})
        e.contour(dark, lit, flake)
    puffs = [(7, 13, 4.8, 4.4), (25, 13.4, 4.8, 4.2), (20.4, 9.6, 6, 5.8), (12.4, 8, 6.4, 6), (16, 13.6, 7, 4.4)]
    whole = set().union(*[ellipse(*puff) for puff in puffs]) & rect(0, 0, 32, 17)
    for cx, cy, rx, ry in puffs:
        e.shade(ellipse(cx, cy, rx, ry) & whole, ramp, lambda x, y: 0.66 - (x - cx) / rx * 0.22 - (y - cy) / ry * 0.30
                - (y - 9) * 0.032 + 0.07 * grain(x, y, 1.3))
    e.contour(dark, lit, whole)


@aspect
def plasma(e):
    """A white-hot core throwing crooked arcs."""
    ramp = hexes("A3126E DB2C8A FF4FA0 FF8CC6 FFD0EA FFFFFF")
    dark, lit = color("560A4C"), color("A3126E")
    c = 16.0
    arcs = []
    for i in range(8):
        turn = i * math.pi / 4 + 0.12
        length = 16.6 if i % 2 else 13.6
        ax, ay = math.sin(turn), -math.cos(turn)
        at = lambda along, side: (c + ax * along - ay * side, c + ay * along + ax * side)  # noqa: E731
        arcs.append((at(5, -1.6), at(length * 0.70, 1.5), at(length * 0.62, -1.3), at(length, 0.8)))
    for path in arcs:
        e.fill(stroke(path, 2.8, 0.9, curved=False), ramp[2])
    e.contour(dark, lit)
    for path in arcs:
        e.fill(stroke(path, 1.5, 0.8, curved=False), ramp[4])
    core = ellipse(c, c, 7)
    e.shade(core, ramp, lambda x, y: 1.14 - math.hypot(x - c + 0.8, y - c + 0.9) / 8)
    e.contour(dark, lit, core)
    for path in arcs:
        e.dots(ramp[4], (int(path[0][0]), int(path[0][1])))


@aspect
def tempest(e):
    """A twister under its own black shelf of cloud, lightning breaking out of it."""
    ramp = hexes("28466E 41709A 6FA6C9 A4D0E4 E8F8FD")
    bolt = hexes("E09A1A FFE04A FFFBD0")
    for i in range(10, -1, -1):
        t = i / 10
        cx, cy, half = 14.8 + 3.2 * math.sin(t * 4.6) + t * 1.0, 5.4 + t * 22.6, 11 * (1 - t) ** 1.1 + 2.2
        disc = ellipse(cx, cy, half, 2.6 - t * 0.7)
        e.shade(disc, ramp, lambda x, y: 1.02 - (x - cx + half) / (2.3 * half) - (0.28 if y > cy + 0.5 else 0))
    e.fill(ellipse(14.6, 4.6, 9.6, 1.5), ramp[0])
    e.fill(ellipse(15, 5, 8.6, 1.1), ramp[1])
    e.contour(color("142444"), color("35608A"))
    for x, y in ((3, 17), (6, 24), (24, 27)):
        chip = {(x, y), (x + 1, y), (x + 1, y + 1)}
        e.fill(chip, ramp[3])
        e.contour(color("142444"), color("35608A"), chip)
    flash = polygon((24, 9), (28.4, 9), (25.6, 15), (29.4, 15), (20.4, 27), (23, 18.4), (19.6, 18.4))
    e.fill(flash, bolt[1])
    e.fill(flash - moved(flash, -1, 0), bolt[0])
    e.fill(polygon((24.6, 10), (26.4, 10), (22.6, 17), (21, 17)), bolt[2])
    e.contour(color("5A300C"), color("9A5F1C"), flash)


@aspect
def crystal(e):
    """A cluster of cut shards standing in their rock."""
    deep, shade, mid, light, white = hexes("2A8F98 5AC4C6 A6F0E8 D6FFF8 FFFFFF")
    rock = hexes("24404E 3E6472 6C96A0")
    dark, lit = color("124650"), color("2A8F98")

    def shard(tip, foot, half, cap):
        length = math.hypot(foot[0] - tip[0], foot[1] - tip[1])
        ax, ay = (foot[0] - tip[0]) / length, (foot[1] - tip[1]) / length
        at = lambda along, side: (tip[0] + ax * along - ay * side, tip[1] + ay * along + ax * side)  # noqa: E731
        whole = polygon(at(0, 0), at(cap, half), at(length, half), at(length, -half), at(cap, -half))
        along = lambda x, y: (x - tip[0]) * ax + (y - tip[1]) * ay  # noqa: E731
        side = lambda x, y: (x - tip[0]) * -ay + (y - tip[1]) * ax  # noqa: E731  (positive to the left)
        e.fill(whole, mid)
        e.fill(whole & where(lambda x, y: side(x, y) < -half * 0.3), shade)
        e.fill(whole & where(lambda x, y: side(x, y) < -half * 0.3 and along(x, y) > cap + (length - cap) * 0.55), deep)
        e.fill(whole & where(lambda x, y: side(x, y) > half * 0.42), light)
        e.fill(whole & where(lambda x, y: along(x, y) < cap + side(x, y) * 0.5 and side(x, y) >= -half * 0.3), white)
        e.contour(dark, lit, whole)

    shard((27.4, 9), (20.6, 27), 2.5, 4.4)
    shard((4.4, 9.4), (11.4, 27), 2.6, 4.4)
    shard((15.6, 2), (16, 27), 4.0, 6)
    shard((22.6, 15.4), (20.4, 28), 2.1, 3.4)
    shard((9, 17), (11.6, 28), 2.1, 3.4)
    base = outline((4, 29.8, 1), (6, 26), (10, 25.4), (13, 26.8), (17, 25.2), (21, 26.4), (25, 25.6), (28, 29.8, 1))
    e.relief(base, rock, 2.4, 0, 1)
    e.contour(color("12222E"), color("24404E"), base)


@aspect
def rot(e):
    """An apple gone bad: bitten, furred with mold, and lived in."""
    ramp = hexes("38261A 54391F 755427 967336 B7974C D3BC74")
    mold = hexes("4F6E50 7E9E74 B4CBA0")
    flesh = hexes("7A4E2A AC7E46 D6B478")
    worm = hexes("8E3A48 C96A70 EDA79A")
    dark, lit = color("20130F"), color("4A311C")
    body = outline((16, 9.4), (20, 7), (25.4, 8.4), (28.4, 14), (27.4, 21), (23.6, 27.4), (18.6, 29.4), (15.4, 28.4), (11.4, 29.4),
                   (6.4, 26.6), (3.4, 20), (3.4, 13), (7, 8), (12, 7))
    e.shade(body, ramp, lambda x, y: 0.93 - math.hypot(x - 9, y - 12) * 0.043 + 0.10 * grain(x, y, 1.35))
    e.fill(ellipse(16, 10.2, 3.4, 1.4), ramp[0])
    bite = ellipse(29.4, 12.6, 4.6, 3.6) | ellipse(29, 18, 4.2, 3.4)
    rim = (ellipse(29.4, 12.6, 6.4, 5.2) | ellipse(29, 18, 6, 5)) & body
    e.shade(rim, flesh, lambda x, y: 1.0 - (y - 9) * 0.06 + 0.12 * grain(x, y))
    e.erase(bite)
    e.contour(dark, lit)
    stem = stroke([(16, 11), (15.6, 6.4), (18, 2.6)], 2.2, 2.0)
    e.shade(stem, ramp[:4], lambda x, y: 0.9 - (x - 14.6 - (6 - y) * 0.3) * 0.36)
    e.contour(dark, lit, stem)
    patch = ellipse(8.8, 21.6, 3.8, 3.2) | ellipse(11.8, 25, 3, 2.0)
    e.shade(patch, mold, lambda x, y: 0.9 - (x - 6) * 0.07 - (y - 19) * 0.07 + 0.26 * grain(x, y, 0.8))
    e.fill(ellipse(16.6, 21.6, 3.4, 2.4), ramp[0])
    crawler = stroke([(16.6, 22), (17.6, 18.4), (14.6, 17), (13.8, 14)], 3.2, 3.2)
    e.fill(crawler, worm[1])
    e.fill(crawler - moved(crawler, -1, 0), worm[0])
    e.fill(crawler - moved(crawler, 1, 0), worm[2])
    e.dots(worm[0], (15, 17), (16, 18), (17, 20), (14, 16))
    e.dots(color("2A0E16"), (13, 13))
    e.contour(color("431722"), color("7A3040"), crawler)
    e.fill(rect(14, 23, 19, 24), ramp[0])


@aspect
def eclipse(e):
    """A black sun, its fire licking out all round it, one bead of light at the rim."""
    glow = hexes("7A1636 B8284A EA5A50 FF9A5A FFD98E FFFBE4")
    dark = hexes("0C0409 1C0B16 2A1220 4A2240")
    c = 16.0
    for i in range(12):
        # tongues of fire, long and short, all leaning the same way round
        turn = i * math.tau / 12 + 0.1
        length, half = ((14.6, 3.6), (12.8, 3.0))[i % 2]
        at = lambda along, a: (c + along * math.sin(turn + a), c - along * math.cos(turn + a))  # noqa: E731
        tongue = polygon(at(8, -half / 8.5), at(11.4, -0.02), at(length, 0.24), at(11, 0.3), at(8, half / 8.5))
        e.shade(tongue, glow[:4], lambda x, y: 1.05 - (math.hypot(x - c, y - c) - 9.6) / (length - 9.4))
    e.fill(ellipse(c, c, 10.4), glow[3])
    e.fill(ellipse(c, c, 9.7), glow[4])
    e.fill(ellipse(c, c, 8.8), dark[0])
    e.ball(c, c, 8.8, 8.8, dark, 0.05, 1.05, ellipse(c, c, 8.4))
    for x, y, r in ((13, 12.4, 1.8), (18.6, 18.6, 2.2), (12, 19.4, 1.3)):
        crater = ellipse(x, y, r)
        e.fill(crater, dark[1])
        e.fill(crater - moved(crater, -1, -1), dark[3])
    e.stamp(18, 6, ("...a...", "...a...", "..aba..", "aabbbaa", "..aba..", "...a...", "...a..."), {"a": glow[4], "b": glow[5]})
    e.contour(color("3E0A20"), color("8A1C38"))


@aspect
def prism(e):
    """A cut glass prism taking in a ray and letting it out in colors."""
    ramp = hexes("7B4A9C A06CC0 C493DC E2BDF0 F8E6FB")
    dark, lit = color("3C2052"), color("6E4590")
    ray = polygon((0.4, 17), (12, 12.6), (12, 15), (0.4, 19.4))
    e.fill(ray, color("FBF3D0"))
    e.fill(ray - moved(ray, 0, -1), color("DCC890"))
    e.contour(dark, lit)
    bands = hexes("CF4148 E88438 F0CC54 5CA868 467CC0")
    fan = where(lambda x, y: x > 14 and 6 + (x - 14) * 0.36 < y < 11.5 + (x - 14) * 0.82 and x + (y - 16) * 0.42 < 30.6)
    for x, y in fan:
        top, bottom = 6 + (x + 0.5 - 14) * 0.36, 11.5 + (x + 0.5 - 14) * 0.82
        e.fill({(x, y)}, bands[max(0, min(4, int((y + 0.5 - top) / (bottom - top) * 5)))])
    e.contour(dark, lit, fan)
    glass, foot = polygon((13, 2), (24.6, 28), (1.4, 28)), 24
    e.erase(grown(glass) - glass)
    e.fill(glass, ramp[2])
    e.fill(glass & where(lambda x, y: x > 13 + (y - 5) * 0.27), ramp[1])
    e.fill(glass & where(lambda x, y: x < 13 - (y - 5) * 0.27), ramp[4])
    e.fill(glass & where(lambda x, y: 13 - (y - 5) * 0.27 <= x < 13 - (y - 9) * 0.13), ramp[3])
    e.fill(glass & where(lambda x, y: y > foot and x > 13 - (y - 5) * 0.27 - (y - foot)), ramp[0])
    e.contour(dark, lit, glass)


def build(name):
    emblem = Emblem()
    DRAWN[name](emblem)
    return emblem.image()


def main():
    check = "--check" in sys.argv
    missing = [name for name in art.ALL if name not in DRAWN]
    if missing:
        raise SystemExit("no icon for: " + ", ".join(missing))
    names = [*art.ALL, *SPARE]
    stale = [name for name in names if not art.save(build(name), os.path.join(OUT_DIR, name + ".png"), check)]
    if stale:
        print("differs: " + ", ".join(stale))
        sys.exit(1)
    print(("checked" if check else "wrote") + " %d icons in %s" % (len(names), OUT_DIR))


if __name__ == "__main__":
    main()
