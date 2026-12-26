"""Deterministic generator of the 27 aspect icons of the magic system (17 aspects, 10 fused).

Writes OpenGLTest/assets/textures/arcana/aspects/<name>.png, 32x32 each, hard alpha. Every icon is a small object or
scene drawn below at its own 32x32 detail with the brush of arcana_emblem_brush.py: a body of about 28x28 texels,
one light from the top left, a fixed palette of its own around the aspect's main color (arcana_art_common.ALL), and a
contour in a dark tone of that color which is lit where the light meets it, so it reads on the book's paper and on
the dark panels alike. No noise, no scaling, no blends.

Run from the repo root:
    python -I tools/generate-arcana-aspect-icons.py           (writes the 27 icons)
    python -I tools/generate-arcana-aspect-icons.py --check   (exit 1 if any file differs)
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import arcana_art_common as art  # noqa: E402
from arcana_emblem_brush import (Emblem, color, ellipse, grown, hexes, moved, outline, polygon, rect, shrunk,  # noqa: E402
                                 stroke, trimmed, where)

OUT_DIR = os.path.join(art.TEXTURES, "arcana", "aspects")
DRAWN = {}


def aspect(draw):
    DRAWN[draw.__name__.rstrip("_")] = draw
    return draw


# ---- everyday --------------------------------------------------------------------------------------------------

@aspect
def fire(e):
    """A flame of three tongues, hotter layer by layer, with two embers leaving it."""
    red, orange, amber, yellow, pale = hexes("C4300F FF6A1F FF9A2B FFCB45 FFF3B0")
    body = outline((17, 2, 1), (18.6, 6.5), (22.2, 11), (23.4, 14.2), (25.8, 9.6, 1), (27.6, 16), (27, 23), (22.5, 28),
                   (16, 29.6), (9.4, 28), (5, 23), (4.6, 16.5), (7.2, 10.8, 1), (9.4, 15.2), (11.6, 11.4), (13.4, 7))
    e.fill(body, red)
    e.fill(moved(body, -1, 1) & body, orange)
    e.fill(outline((15.6, 7, 1), (17.4, 12), (20.6, 16), (22, 18.6), (24.6, 15.6, 1), (24.4, 22), (21, 27), (15.6, 28.6),
                   (10, 26.8), (7, 22), (7.2, 15.6, 1), (10, 19), (13, 14.6)), amber)
    e.fill(outline((15, 12.6, 1), (17, 17), (20, 21), (20.4, 24.4), (15.8, 28), (11, 25.6), (10, 21.4), (13, 18)), yellow)
    e.fill(outline((15, 18.6, 1), (17.8, 23), (17.4, 26.2), (15, 27.2), (12.8, 25.6), (13, 22)), pale)
    e.dots(amber, (12, 11), (13, 9), (6, 14), (5, 17), (5, 18), (15, 5))
    e.fill({(9, 4), (9, 5), (9, 6), (10, 6)}, orange)
    e.fill({(24, 5), (24, 6)}, orange)
    e.dots(yellow, (9, 6), (24, 6))
    e.contour(color("7A150C"), color("A32410"))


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
    """A heavy drop, light caught low on its far side, two droplets flung off it."""
    ramp = hexes("123C9C 1B57C6 2F7BE6 4C9BF5")
    cyan, pale, white = hexes("6FC6FF B8ECFF FFFFFF")
    drop = outline((15, 2, 1), (18.2, 8), (22.6, 14), (24.6, 20), (22.4, 26.4), (15, 29.6), (7.6, 26.4), (5.4, 20), (7.4, 14),
                   (11.8, 8))
    drop = trimmed(trimmed(drop)) | {(14, 2), (15, 2), (14, 3), (15, 3)}
    e.shade(drop, ramp, lambda x, y: 0.95 - ((x - 7) * 0.62 + (y - 8) * 0.10) / 17)
    e.fill((ellipse(15, 19.6, 8, 8.4) - ellipse(13, 17.6, 7.6, 8)) & shrunk(drop), cyan)
    e.fill((ellipse(15, 19.8, 7.2, 7.6) - ellipse(13.4, 18, 7, 7.4)) & shrunk(drop), pale)
    e.fill(stroke([(14, 7.6), (10.6, 13), (8.8, 18)], 1.6, 2.4) & drop, pale)
    e.fill(stroke([(12, 12), (9.8, 16)], 1.3, 1.8), white)
    e.dots(white, (9, 21), (9, 22))
    small = ellipse(26, 9, 2.2, 2.6) | {(26, 5)}
    e.fill(small, ramp[2])
    e.dots(pale, (24, 8), (25, 7))
    e.dots(cyan, (26, 10), (27, 9))
    e.dots(ramp[2], (4, 9), (3, 10), (4, 10), (5, 10), (3, 11), (4, 11), (5, 11))
    e.dots(pale, (3, 10))
    e.contour(color("0E2468"), color("1B4BAE"))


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
    ramp = hexes("4A9F96 86CFB6 B9EACF DDF3E4 FFFFFF")
    leaf = hexes("2F7A2C 6BC23C C4F080")
    dark, lit = color("1B5654"), color("37807A")
    for path, width, end in (([(13.6, 23.4), (16, 23.2), (20.4, 23.2), (23.6, 25.4), (21.6, 28.2), (18, 28)], 3.0, 1.9),
                             ([(4, 12.6), (10, 12), (16.4, 11.8), (20.6, 9), (19.6, 4.8), (15.6, 4.2), (14.4, 7.4)], 3.4, 1.9),
                             ([(3.6, 18.2), (12, 17.8), (21, 17.8), (27, 15.2), (27.4, 11), (24.2, 9.8), (23.2, 12.6)], 3.8, 1.9)):
        gust = stroke(path, width, end)
        e.relief(gust, ramp, 2.2, 0.1, 1.05)
        e.contour(dark, lit, gust)
    e.stamp(2, 21, (
        "......aab",
        "...aaaabb",
        "..aaaaccb",
        ".aaaaccb.",
        ".aaaccbb.",
        ".aaccbbb.",
        ".accbbb..",
        "ccbbb...."), {"a": leaf[2], "b": leaf[1], "c": leaf[0]})
    blade = {(x, y) for y, (left, right) in enumerate(((8, 11), (5, 11), (4, 11), (3, 10), (3, 10), (3, 10), (3, 9), (2, 7)), 21)
             for x in range(left, right)}
    e.contour(color("164A24"), color("2A6E2E"), blade)


@aspect
def growth(e):
    """A sprout of two broad ribbed leaves over a crumb of soil, the next one still curled between them."""
    ramp = hexes("1F6B2B 3B9430 5FBF3A 8FDD4C D2F590")
    soil = hexes("4A2C1E 7A4A2A A66F40 CF9A62")
    dark, lit = color("124019"), color("236F2E")
    mound = outline((5.4, 29.6, 1), (8, 26), (15.6, 24), (23, 26), (26.6, 29.6, 1))
    e.relief(mound, soil, 3, 0, 1)
    e.dots(soil[0], (11, 27), (12, 27), (20, 27), (23, 28))
    e.contour(color("2E1910"), color("5E3820"))
    bud = stroke([(15, 18), (14.6, 11), (17.4, 8), (18.8, 11)], 2.6, 1.6)
    e.fill(bud, ramp[2])
    e.dots(ramp[4], (14, 11), (14, 10), (15, 9), (16, 8))
    e.dots(ramp[1], (15, 14), (15, 15), (15, 13), (18, 10))
    e.contour(dark, lit, bud)
    stem = stroke([(16.4, 26.4), (15.4, 22), (15.6, 16)], 3, 2.6)
    e.shade(stem, ramp[:4], lambda x, y: 0.95 - (x - 14) * 0.3)
    e.contour(dark, lit, stem)
    left = outline((16, 20, 1), (10.4, 19.8), (4.8, 15.8), (3, 7, 1), (9, 7.4), (14, 12.4))
    right = outline((15.4, 19, 1), (17.4, 12.8), (22, 9), (29, 8, 1), (28, 14), (23, 18.4))
    for leaf, tip, foot in ((right, (29, 8), (15.4, 19)), (left, (3, 7), (16, 20))):
        slope = (foot[1] - tip[1]) / (foot[0] - tip[0])
        rib = lambda x, y: y - tip[1] - (x - tip[0]) * slope  # noqa: E731
        e.fill(leaf, ramp[2])
        e.fill(leaf & where(lambda x, y: rib(x, y) < 0), ramp[3])
        e.fill(leaf & where(lambda x, y: rib(x, y) > 0) - moved(leaf, 0, -2), ramp[1])
        e.fill(leaf & where(lambda x, y: -0.7 <= rib(x, y) < 0.5), ramp[4] if leaf is left else ramp[1])
        e.contour(dark, lit, leaf)
    e.fill(rect(15, 18, 17, 22), ramp[2])
    e.dots(ramp[3], (15, 19), (15, 20), (15, 21))
    e.dots(ramp[4], (5, 8), (6, 8), (7, 8), (8, 8), (9, 9), (22, 10), (23, 9), (24, 9), (25, 9), (26, 8), (21, 11))
    e.dots(ramp[1], (6, 14), (7, 13), (9, 17), (10, 16), (12, 18), (12, 17), (23, 15), (22, 15), (26, 13), (25, 13))
    e.dots(ramp[2], (8, 10), (8, 11), (11, 12), (11, 13), (20, 12), (20, 13), (23, 10), (23, 11))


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
    """A thick spill running down in drips, one drop already falling."""
    ramp = hexes("5A0718 850C24 B3122E B3122E D42B44 F0586A")
    pink, white = hexes("FF9AA2 FFE9E6")
    spill = outline((2.6, 7), (4, 3.6), (10, 2.8), (17, 3.4), (24, 2.6), (28.6, 4), (29.4, 7.6), (28, 11), (22, 11.4), (16, 12),
                    (9, 11.6), (4, 11))
    for path, width, end in (([(5.6, 9), (5.6, 16.4)], 4.4, 4.6), ([(12.4, 9), (12.4, 25)], 4.6, 5.8),
                             ([(19.4, 9), (19.4, 14.6)], 4.2, 4.2), ([(25.8, 9), (25.8, 20)], 4.0, 5.0)):
        spill |= stroke(path, width, end)
    e.relief(spill, ramp, 3.4, 0.0, 1.0)
    drop = ellipse(19.5, 25.8, 2.6, 2.9) | {(19, 20), (19, 21), (18, 22), (19, 22), (20, 22)}
    e.relief(drop, ramp, 2.6, 0.0, 1.0)
    e.dots(pink, (5, 5), (4, 6), (9, 4), (10, 4), (11, 4), (21, 4), (22, 4), (4, 15), (24, 18), (11, 22), (11, 23), (18, 13),
           (18, 24))
    e.dots(white, (6, 4), (7, 4), (8, 4), (5, 4), (11, 24), (24, 19), (4, 16), (18, 25))
    e.contour(color("33040F"), color("6E0A20"))


# ---- oddities --------------------------------------------------------------------------------------------------

@aspect
def time(e):
    """An hourglass in turned brass, the sand running."""
    brass = hexes("6B4416 96692A C9A24B E8C96E FFF0B8")
    inside, back, glass, white = hexes("2B3946 486270 A9CDD0 F4FFFB")
    sand = hexes("B87424 E8AC34 FFD766 FFF4B8")
    bulb = outline((7.4, 5, 1), (24.6, 5, 1), (24, 10), (20, 14), (17.6, 16), (20, 18), (24, 22), (24.6, 27, 1), (7.4, 27, 1),
                   (8, 22), (12, 18), (14.4, 16), (12, 14), (8, 10))
    for x in (4, 26):
        e.fill(rect(x, 5, x + 2, 27), brass[3] if x < 16 else brass[2])
        e.fill(rect(x + 1, 5, x + 2, 27), brass[2] if x < 16 else brass[1])
        for y in (11, 19):
            e.dots(brass[4], (x, y))
            e.dots(brass[1], (x, y + 2), (x + 1, y + 2))
    e.contour(color("3E230C"), color("7A5220"))
    e.fill(bulb, glass)
    hollow = shrunk(bulb)
    e.fill(hollow, inside)
    e.fill(hollow & where(lambda x, y: x - y * 0.2 < 13 and y < 15), back)
    e.fill(hollow & where(lambda x, y: 9.6 + abs(x - 16) * -0.12 < y < 16), sand[1])
    e.fill(hollow & where(lambda x, y: 9.6 < y < 16 and x < 13.6), sand[2])
    e.fill(hollow & rect(9, 9, 23, 10), sand[3])
    e.fill(rect(15, 15, 17, 27), sand[2])
    e.fill(rect(15, 16, 16, 22), sand[3])
    pile = hollow & where(lambda x, y: y > 20.4 + abs(x - 16) * 0.62)
    e.fill(pile, sand[1])
    e.fill(pile & where(lambda x, y: x < 16 and y < 23.4 + abs(x - 16) * 0.62), sand[2])
    e.fill(pile & where(lambda x, y: x > 18 and y > 23), sand[0])
    e.dots(sand[3], (15, 21), (14, 22), (13, 22), (12, 23))
    e.dots(white, (9, 7), (9, 8), (10, 8), (10, 9), (10, 20), (9, 21), (9, 22), (22, 21), (21, 11))
    for top in (2, 26):
        plate = rect(3, top, 29, top + 4) - {(3, top), (28, top), (3, top + 3), (28, top + 3)}
        e.fill(plate, brass[2])
        e.fill(plate & rect(3, top, 29, top + 1), brass[4])
        e.fill(plate & rect(3, top + 1, 20, top + 2), brass[3])
        e.fill(plate & rect(3, top + 3, 29, top + 4), brass[0])
        e.fill(plate & rect(22, top + 1, 29, top + 3), brass[1])
        e.dots(white, (6, top), (7, top), (8, top))
        e.contour(color("3E230C"), color("7A5220"), plate)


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
    """A gaping maw: fangs above and below, the tongue already out."""
    skin = hexes("3F4C10 5E6E17 7E8F1E A3B533 D8E26E")
    bone = hexes("B39A62 EBDDA6 FFFCE6")
    tongue = hexes("8E1F3C D2405A FF8A92")
    head = outline((2.8, 14), (5, 7), (11, 3.6), (16, 4.4), (21, 3.6), (27, 7), (29.2, 14), (28, 21), (23, 25.6), (9, 25.6), (4, 21))
    e.relief(head, skin, 4.4, 0, 1.0)
    e.dots(skin[1], (7, 9), (8, 8), (24, 9), (27, 16), (4, 17), (12, 5), (20, 5))
    e.dots(skin[4], (6, 9), (11, 5), (19, 5))
    e.contour(color("232C08"), color("5E6E17"))
    mouth = outline((5.6, 13), (9, 8.4), (16, 7.6), (23, 8.4), (26.4, 13), (24.6, 19.6), (20, 22.6), (12, 22.6), (7.4, 19.6))
    e.fill(mouth, color("6A1428"))
    e.fill(moved(mouth, 0, 1) & mouth & where(lambda x, y: ((x - 16) / 9.2) ** 2 + ((y - 14.6) / 6.2) ** 2 < 1), color("26060F"))
    lick = stroke([(16, 17), (17, 21), (18.6, 25), (18.4, 27)], 6.4, 5.6)
    e.fill(lick, tongue[1])
    e.fill(lick & where(lambda x, y: x > 19 + (y - 17) * 0.1), tongue[0])
    e.fill(stroke([(14.6, 18), (15.6, 22), (16.6, 26)], 1.4), tongue[2])
    e.dots(tongue[0], (17, 20), (17, 21), (18, 22), (18, 23), (18, 24), (18, 25))
    e.contour(color("4A0E1E"), color("6A1428"), lick & rect(0, 23, 32, 32))
    for x, y, wide, tall in ((7, 10, 3, 4), (10, 8, 4, 8), (14, 8, 4, 4), (18, 8, 4, 8), (22, 10, 3, 4),
                             (8, 20, 3, -4), (10.6, 22, 3.4, -6), (21, 22, 3.4, -6)):
        tooth = polygon((x, y), (x + wide, y), (x + wide * 0.5, y + tall))
        e.fill(tooth, bone[1])
        e.fill(tooth & where(lambda px, py: px > x + wide * 0.6), bone[0])
        e.fill(tooth & where(lambda px, py: px < x + wide * 0.4), bone[2])
    e.fill(mouth - moved(mouth, 0, 1), skin[0])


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
    """A wisp with hollow eyes, its crown and tail licking like a flame."""
    ramp = hexes("8A3C9E BC5FC4 E58AD8 F8B8EC FFE9FB FFFFFF")
    dark, lit = color("4C1A62"), color("8A3C9E")
    body = outline((11.4, 7), (12.6, 2, 1), (15.6, 4.6), (18.4, 5), (22.6, 3, 1), (23, 7), (25, 12), (24, 18), (21, 21.6), (21.6, 24.8),
                   (25, 25.6), (29, 23, 1), (28, 28), (22, 30), (15, 27.8), (10.6, 23), (6.6, 18), (5, 12.4), (7.4, 9), (6.4, 5.6, 1))
    e.relief(body, ramp[:5], 6, 0.05, 1.08)
    e.fill(outline((10, 17.6), (12, 21.6), (16, 25.4), (21, 27.4), (17, 26.6), (12.4, 23)), ramp[4])
    for x in (9, 17):
        eye = ellipse(x + 2, 13.4, 2.3, 3.1)
        e.fill(eye, color("3A0F50"))
        e.fill(eye - moved(eye, 0, 1), color("22062F"))
        e.dots(ramp[5], (x + 2, 14), (x + 2, 15))
        e.dots(ramp[2], (x + 1, 15))
    e.fill(ellipse(15.2, 19.4, 1.4, 1.5), color("3A0F50"))
    e.contour(dark, lit)
    for x, y, r in ((4, 24.4, 1.6), (27.6, 17, 1.2)):
        mote = ellipse(x, y, r)
        e.fill(mote, ramp[3])
        e.dots(ramp[5], (int(x - 0.6), int(y - 0.6)))
        e.contour(dark, lit, mote)


# ---- fused -----------------------------------------------------------------------------------------------------

@aspect
def steam(e):
    """A kettle on the boil over the embers, its steam rolling out of the spout and over it."""
    ramp = hexes("69728C 949FB5 BAC3D0 D9DEE3 F2F5F8 FFFFFF")
    steel = hexes("3E475E 66718C 95A1B6 C8D0DB FFFFFF")
    copper = hexes("8E3F20 C8683A F2A468 FFDCB0")
    dark, lit = color("232A40"), color("525D7A")
    spout = stroke([(14, 27), (19.4, 25.6), (21.6, 22), (24.4, 20)], 4, 2.4)
    e.relief(spout, steel, 2, 0, 1)
    e.contour(dark, lit)
    grip = stroke([(3.6, 23), (3.4, 16.6), (6, 13.6), (13, 13.6), (15.6, 16.6), (15.4, 23)], 1.9)
    e.fill(grip, copper[1])
    e.fill(grip & rect(14, 14, 32, 32), copper[0])
    e.dots(copper[2], (3, 16), (3, 17), (3, 18), (4, 15), (6, 13), (7, 12), (8, 12), (9, 12), (10, 12), (5, 14))
    e.dots(copper[3], (7, 12), (8, 12))
    e.contour(color("4A1A10"), color("8E3F20"), grip)
    pot = outline((5.6, 20), (13.4, 20), (17.6, 24), (17, 28), (15, 30, 1), (4, 30, 1), (2, 28), (1.8, 24))
    e.ball(9.4, 26, 8.6, 7, steel, 0.0, 0.9, pot)
    e.fill(pot & rect(0, 28, 32, 29), copper[1])
    e.fill(pot & rect(0, 29, 32, 30), copper[0])
    e.dots(copper[2], (4, 28), (5, 28), (6, 28), (7, 28), (8, 28))
    e.contour(dark, lit, pot)
    lid = rect(6, 19, 13, 20)
    knob = rect(8, 17, 11, 19)
    e.fill(lid, steel[3])
    e.dots(steel[1], (11, 19), (12, 19))
    e.fill(knob, copper[1])
    e.dots(copper[3], (8, 17))
    e.dots(copper[2], (9, 17), (8, 18))
    e.contour(dark, lit, lid | knob)
    e.fill(rect(7, 21, 12, 22), steel[1])
    cloud = [(26, 17, 2.4), (27, 13.4, 3), (22.6, 11.6, 3.8), (6, 7, 3.4), (26.4, 8.4, 3.6), (11.4, 6.8, 4), (21.4, 6.6, 4.4), (16, 7, 4)]
    whole = set().union(*[ellipse(*puff) for puff in cloud])
    for cx, cy, r in cloud:
        e.ball(cx, cy, r, r, ramp, 0.02, 0.98)
    e.contour(color("3A3F58"), color("69728C"), whole)


@aspect
def magma(e):
    """A volcano with its head blown open, lava running down its flanks and rock flung out."""
    rock = hexes("5C2026 7E2C2C A24034 C66244 E8945E")
    lava = hexes("B8260F E0401A FF7A22 FFC23C FFF4B0")
    cone = outline((10.4, 12.6, 1), (21.6, 12.6, 1), (23.4, 18), (26.4, 24), (30, 29.6, 1), (2, 29.6, 1), (5.6, 24), (8.6, 18))
    e.shade(cone, rock, lambda x, y: 0.98 - (x - (10.4 - (y - 12) * 0.45)) / (12 + (y - 12) * 1.0))
    for x, y, wide in ((4, 27, 4), (6, 23, 3), (8, 19, 2), (22, 22, 3), (24, 26, 3)):
        e.fill(rect(x, y, x + wide, y + 1), rock[0] if x > 16 else rock[1])
        e.fill(rect(x, y + 1, x + wide - 1, y + 2), rock[2] if x > 16 else rock[4])
    for path, width, end in (([(16, 12), (15, 17), (17.4, 21), (16.4, 25), (18, 30)], 5.4, 5.6), ([(13, 13), (11.6, 17), (12, 20)], 3, 2.4),
                             ([(15.6, 19), (11.4, 24), (10.6, 28)], 3.4, 2.6), ([(20, 13), (21, 17)], 2.6, 2.2)):
        flow = stroke(path, width, end) & cone
        e.fill(flow, lava[0])
        e.fill(flow & moved(flow, -1, -1), lava[1])
    for path, width in (([(16, 12), (15, 17), (17.4, 21), (16.4, 25), (18, 30)], 3), ([(15.6, 19), (11.4, 24), (10.6, 27)], 1.5)):
        e.fill(stroke(path, width) & cone, lava[2])
        e.fill(moved(stroke(path, width * 0.45), 0, 0) & cone, lava[3])
    e.contour(color("380E18"), color("7E2C2C"))
    burst = outline((9.4, 13.4), (10.6, 9), (9, 5, 1), (13, 7.6), (15.6, 1.8, 1), (18.4, 7), (22.6, 3.6, 1), (21.6, 9.4), (22.6, 13.4), (16, 15))
    e.fill(burst, lava[1])
    e.fill(moved(burst, 0, 2) & shrunk(burst), lava[2])
    e.fill(outline((12, 13), (13, 9.6), (15.6, 6, 1), (18, 9.6), (20, 13), (16, 14.4)), lava[3])
    e.fill(outline((14, 13), (15.6, 9, 1), (17.6, 13)), lava[4])
    e.contour(color("6E120C"), color("A82410"), burst)
    for left, top in ((4, 8), (26, 9), (27, 2)):
        clot = rect(left, top, left + 2, top + 2)
        e.fill(clot, lava[2])
        e.dots(lava[3], (left, top))
        e.contour(color("6E120C"), color("A82410"), clot)


@aspect
def mud(e):
    """A boot stuck fast in a mire that is already creeping up it."""
    ramp = hexes("33231A 4E3827 6B5136 8C6E4C B5966E EADCC0")
    hide = hexes("4A2014 73371F 9A5430 C8864E F4CE94")
    dark, lit = color("1F140F"), color("4E3827")
    edge, edge_lit = color("2C120C"), color("6A3420")
    pool = ellipse(16, 24.4, 13.8, 5.4)
    e.fill(pool, ramp[2])
    e.fill(pool - moved(pool, 0, -2), ramp[1])
    e.fill(pool - moved(pool, 0, -1), ramp[0])
    e.fill(pool - moved(pool, 1, 1), ramp[4])
    e.fill(ellipse(16.6, 24.6, 11.6, 3.6) - ellipse(17, 25.2, 11.2, 3.4), ramp[3])
    e.contour(dark, lit)
    boot = outline((7, 3, 1), (16, 3, 1), (15.6, 9), (17, 12.4), (22, 13), (26, 15.6), (27, 19.6), (26.6, 23, 1), (7.6, 23, 1), (7, 14))
    e.relief(boot, hide, 3.4, 0.0, 0.92)
    e.fill(rect(6, 3, 17, 6), hide[3])
    e.fill(rect(6, 3, 10, 6), hide[4])
    e.fill(rect(14, 3, 17, 6), hide[2])
    e.fill(rect(7, 6, 16, 7), hide[0])
    e.fill(rect(7, 10, 16, 11) & boot, hide[0])
    e.fill(rect(10, 9, 13, 12), color("F2C04A"))
    e.dots(hide[0], (11, 10))
    e.dots(color("FFF0B0"), (10, 9))
    e.dots(hide[4], (19, 13), (20, 14), (21, 14))
    crept = boot & where(lambda x, y: y > 18.6 + 1.6 * math.sin(x * 1.15 + 0.6))
    e.contour(edge, edge_lit, boot | rect(6, 3, 17, 6))
    e.fill(crept, ramp[2])
    e.fill(crept - moved(crept, 0, 1), ramp[4])
    e.fill(crept & where(lambda x, y: x > 22), ramp[1])
    e.dots(ramp[3], (9, 20), (10, 21), (13, 20), (14, 20), (17, 21))
    rim = where(lambda x, y: abs(y - 22.8 - 0.8 * math.sin(x * 0.9)) < 1.1 and 5.6 < x < 28.6)
    e.fill(rim, ramp[3])
    e.fill(rim - moved(rim, 0, 1), ramp[4])
    e.dots(ramp[5], (8, 22), (9, 22), (16, 21), (17, 21), (4, 24), (5, 23))
    for y, left, right in ((25, 7, 13), (26, 17, 25), (27, 11, 16)):
        e.fill(rect(left, y, right, y + 1), ramp[3])
        e.fill(rect(left + 1, y + 1, right + 1, y + 2), ramp[1])
    for left, top in ((21, 7), (26, 9), (3, 15)):
        clot = rect(left, top, left + 2, top + 2)
        e.fill(clot, ramp[3])
        e.dots(ramp[5], (left, top))
        e.contour(dark, lit, clot)


@aspect
def blizzard(e):
    """A snow cloud driven sideways, streaks and flakes flying under it."""
    ramp = hexes("4F7FB4 7FB2DC BFE3F5 E4F6FF FFFFFF")
    dark, lit = color("1F3A68"), color("4676AC")
    for x, y, run, fall in ((12.4, 18, 4.4, 9.4), (22.6, 18, 4.4, 10), (29, 17, 2.6, 5)):
        streak = stroke([(x, y), (x - run, y + fall)], 1.9, 1.6)
        e.fill(streak, ramp[2])
        e.fill(streak & where(lambda px, py: py > y + fall * 0.6), ramp[4])
        e.contour(dark, lit, streak)
    for left, top in ((2, 19), (13, 19), (24, 24)):
        rows = ("..w..", ".mwm.", "wwlww", ".mwm.", "..w..")
        flake = {(left + x, top + y) for y, row in enumerate(rows) for x, letter in enumerate(row) if letter != "."}
        e.stamp(left, top, rows, {"w": ramp[4], "m": ramp[2], "l": ramp[1]})
        e.contour(dark, lit, flake)
    puffs = [(6.6, 11.6, 4.4, 3.8), (25, 12, 4.6, 3.8), (11, 13, 5, 3), (18, 13, 6, 3.2), (21, 9, 5, 4.6), (13.4, 8, 6.4, 5.8)]
    for cx, cy, rx, ry in puffs:
        e.ball(cx, cy, rx, ry, ramp, 0.0, 1.06)
    whole = set().union(*[ellipse(*puff) for puff in puffs])
    e.fill(whole - moved(whole, 0, -1), ramp[0])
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
    """An apple gone bad: bitten, slumping, furred with mold, and lived in."""
    ramp = hexes("33270F 50401A 6E5A24 93803A BFAE62")
    mold = hexes("5C8A5A 9CC48A E2F2CC")
    flesh = hexes("9A7034 D2B066 F2E2A4")
    worm = hexes("A83C54 F08A94 FFD6CC")
    dark, lit = color("1D150A"), color("50401A")
    body = outline((16, 9.4), (20, 7), (25.4, 8.4), (28.4, 14), (27.4, 21), (23.6, 27.4), (18.6, 29.4), (15.4, 28.4), (11.4, 29.4),
                   (6.4, 26.6), (3.4, 20), (3.4, 13), (7, 8), (12, 7))
    e.relief(body, ramp, 5, 0.06, 1.1)
    e.fill(ellipse(16, 10.4, 3.6, 1.5), ramp[0])
    bite = ellipse(29.4, 12.6, 4.6, 3.6) | ellipse(29, 18, 4.2, 3.4)
    rim = (ellipse(29.4, 12.6, 6.6, 5.4) | ellipse(29, 18, 6.2, 5.2)) & body
    e.fill(rim, flesh[1])
    e.fill(rim & where(lambda x, y: y > 20), flesh[0])
    e.fill(rim & where(lambda x, y: y < 14), flesh[2])
    e.erase(bite)
    e.contour(dark, lit)
    stem = stroke([(16, 11), (15.6, 6.4), (18.4, 3)], 2.2, 2.0)
    e.fill(stem, ramp[2])
    e.dots(ramp[4], (15, 6), (15, 7), (16, 5), (17, 4), (17, 3))
    e.contour(dark, lit, stem)
    leaf = outline((14, 6.4, 1), (10.6, 6), (6.6, 3, 1), (11, 2), (14, 4))
    e.fill(leaf, ramp[3])
    e.dots(ramp[4], (8, 3), (9, 3), (10, 3), (11, 3))
    e.dots(ramp[1], (9, 4), (10, 4), (11, 5), (12, 5), (13, 5))
    e.contour(dark, lit, leaf)
    patch = ellipse(8.6, 21.4, 3.8, 3.2) | ellipse(11.4, 24.8, 3, 2.2)
    e.fill(patch, mold[0])
    e.fill(moved(patch, -1, -1) & patch, mold[1])
    e.dots(mold[2], (6, 19), (8, 21), (10, 20), (11, 24), (7, 23), (5, 21), (9, 23))
    e.dots(ramp[0], (8, 12), (9, 12), (8, 13), (21, 25), (22, 25), (17, 27), (19, 11))
    e.dots(mold[1], (21, 24), (5, 14))
    e.fill(ellipse(16.4, 21.8, 3.6, 2.6), ramp[0])
    crawler = stroke([(16.4, 22), (17.4, 18.4), (14.4, 17), (13.6, 14)], 3.4, 3.4)
    e.fill(crawler, worm[1])
    e.fill(crawler - moved(crawler, -1, 0), worm[0])
    e.fill(crawler - moved(crawler, 1, 0), worm[2])
    e.dots(worm[0], (14, 17), (15, 18), (16, 20), (17, 20), (13, 16), (14, 16))
    e.dots(color("2A0A14"), (13, 13))
    e.contour(color("4E1626"), color("8A2F46"), crawler)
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
    """A glass prism: a white ray in, the colors out."""
    ramp = hexes("8A4BB0 BE7FDC F2B8FF FBDCFF FFFFFF")
    rays = hexes("FF5A6A FFB03A FFF06A 5FE08A 5AA8FF")
    dark, lit = color("4E2370"), color("8A4BB0")
    ray = polygon((1.6, 20), (12, 14), (12, 17), (1.6, 23.4))
    e.fill(ray, color("FFFDE8"))
    e.fill(ray - moved(ray, 0, -1), color("FFE9A0"))
    e.contour(dark, lit)
    fan = polygon((16, 11), (30.4, 10), (30.4, 24.4), (16, 13.4))
    for x, y in fan:
        spread = (x + 0.5 - 16) / 14.4
        top, bottom = 11 - spread, 13.4 + spread * 11
        e.fill({(x, y)}, rays[max(0, min(4, int((y + 0.5 - top) / (bottom - top) * 5)))])
    e.contour(dark, lit, fan)
    glass = polygon((15, 2), (26, 28), (4, 28))
    e.erase(grown(glass) - glass)
    e.fill(glass, ramp[2])
    e.fill(glass & where(lambda x, y: x > 15 + (y - 6) * 0.30), ramp[1])
    e.fill(glass & where(lambda x, y: x < 15 - (y - 6) * 0.30), ramp[3])
    e.fill(glass & where(lambda x, y: x < 15 - (y - 2) * 0.33), ramp[4])
    e.fill(glass & where(lambda x, y: y > 25), ramp[0])
    e.fill(glass & where(lambda x, y: y > 25 and x < 14), ramp[1])
    e.fill(glass & where(lambda x, y: 26 < x + y < 28.4 and 9 < y < 22), ramp[4])
    e.fill(glass & where(lambda x, y: 30 < x + y < 31.4 and 12 < y < 23), ramp[3])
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
    stale = [name for name in art.ALL if not art.save(build(name), os.path.join(OUT_DIR, name + ".png"), check)]
    if stale:
        print("differs: " + ", ".join(stale))
        sys.exit(1)
    print(("checked" if check else "wrote") + " %d icons in %s" % (len(art.ALL), OUT_DIR))


if __name__ == "__main__":
    main()
