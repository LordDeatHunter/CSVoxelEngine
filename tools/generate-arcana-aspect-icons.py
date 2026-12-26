"""Deterministic generator of the 27 aspect icons of the magic system (17 aspects, 10 fused).

Writes OpenGLTest/assets/textures/arcana/aspects/<name>.png, 32x32 each, hard alpha. Every icon is a small object or
scene drawn below at its own 32x32 detail with the brush of arcana_emblem_brush.py: a body of about 28x28 texels,
one light from the top left, a fixed palette of its own around the aspect's main color (arcana_art_common.ALL), and a
contour in a dark tone of that color which is lit where the light meets it, so it reads on the book's paper and on
the dark panels alike. The look is that of the item sprites (ingots, copper and primitive tools, coal, plank): one plain
idea per icon, five or six muted swatches whose darks shift in hue, broad matte patches and next to no white shine.
No scaling, no blends. The icons with a texture inside (a comment names it) are kept as finished texel rows, so writing them needs
no Pixel Composer.

Run from the repo root:
    python -I tools/generate-arcana-aspect-icons.py           (writes the 27 icons)
    python -I tools/generate-arcana-aspect-icons.py --check   (exit 1 if any file differs)
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import arcana_art_common as art  # noqa: E402
from arcana_emblem_brush import (Emblem, color, curve, ellipse, grain, grown, hexes, moved, outline, polygon, rect,  # noqa: E402
                                 stroke, trimmed, where)

OUT_DIR = os.path.join(art.TEXTURES, "arcana", "aspects")
DRAWN = {}


def aspect(draw):
    DRAWN[draw.__name__.rstrip("_")] = draw
    return draw


# ---- everyday --------------------------------------------------------------------------------------------------

@aspect
def fire(e):
    """A flickering flame: uneven licks with dark gaps between them, white-hot low in the middle."""
    ramp = hexes("4A0D16 8C1A1A C9311C F0641E FB9A2C FFCF52 FFF4C0")
    # the licks are ridge-noise streaks from Pixel Composer, bent and brought down to these texels
    e.stamp(3, 2, (".............bb...........", "............bcda..........", "...........bbcda..........",
                   "..........bbbcda..........", "..........bbbccca.........", ".........bcbbbbcca........",
                   ".........bccbbbbbca.......", ".........bcddbbbcca...b...", "...bb...bcddddcbbbca.bba..",
                   "..bdda..bcddddcbbbcabbbba.", "..bdda.bccdedddbbbcdabbba.", ".bcddeaccdeeeedbbbdddbbbca",
                   ".bcdeeedddefeeecbcdedcccca", ".bcdeeedddffeeecbcdeddccca", "bbcddeeeddffffedccdeedccca",
                   "bbddffeeefffffedddfeecccca", "bbdeffeeefgggfedddffedccca", "bbdeffeeefgggfeddeffedcbba",
                   "bcdeeedefggggfedeefeedbbda", "bcdeeeddfgggggfddeeeedbba.", ".adeeedcffggggfdceeeeddba.",
                   ".bcdefeccffggggdcccdeedca.", "..adefecccggggggcccdeeda..", "..bdeeeccgggggggcccdefea..",
                   "...adeecccggggggcccdefa...", "....aadcccceggfdcbcdaa....", "......aacccefffdbbaa......",
                   "........aadeeffaaa........", "..........aaaaa..........."),
            dict(zip("abcdefg", ramp)))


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
        for side in (-1, 1):
            whole |= stroke([at(5.0, 0), at(7.56, side * 3.0)], 1.5, curved=False)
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
    """A breaking wave, streaked with light, its crest going over into foam."""
    ramp = hexes("0E1B4A 17357E 2060B0 3390D0 62C2E4 A8E6F0 F2FFFB")
    e.stamp(1, 1, ("................cc.............", "...............cgga.ccc........", "...........ccccggggbggga.......",
                   "..........cggfbggggggggfa......", ".........cggggdggffgggfgacc....", ".........cgggffdffddffgdggga...",
                   ".......cccbfffddddeddccggggfa..", "......cggfddddefffffffdgggffa..", "....cccggfddeffeddcccdfdfggac..",
                   "...cgfcfffdefedccccccccfccggfa.", "...cffabcdefedcdffffffdcfgggfa.", "....aabcdefeddefecccccccdgggfa.",
                   ".....bccefedcefdccaaaaaccdfffa.", ".....bcdeedcefdcca.....accgca..", "....bcdeedcdfecca.......aggfa..",
                   "....bcdfecceedcca.......bgffa..", "...bcceedcdfdccca......ccafa...", "...bcdfdcceeccfca.....cgfaa.cc.",
                   "...bceeccdfdcceca.....cffa.cgfa", "..bcdfdcceedcedcca.....aa..cffa", "..bcdecccedccfcfbba.........aa.",
                   ".bccfccccfcbdfdfbbba...........", ".bccfccbdfbbdfbdebbbab.........", ".bcbebbbdebbdfddfbbbbbabb......",
                   ".bbdbbbbdbbbbfdbeebbbbggbabbb..", "bggfbbbbebbbbedbbfebbggggbggba.", "bgggbbbbfbbbbdebbbfebbggbgggga.",
                   "bbgebbbbfbbbbbfbbbbfdbbbbbggba.", "bbbbbbbbdbbbbbdbbbbbbbbbbbbbba.", ".aaaaaaaaaaaaaaaaaaaaaaaaaaaa.."),
            dict(zip("abcdefg", ramp)))


@aspect
def earth(e):
    """A clod torn out of the ground: a lit top with grass creeping over it, strata and stones in its broken sides."""
    ramp = hexes("33190F 5A331F 6E4124 3F6E28 7E4E2B 6E625C A8743F 6BA136 A89C8E C9985E A6CC55 E6C08A E2D8C4 D6EA86")
    # the dark patches in the soil are ridge noise from Pixel Composer, brought down to these texels
    e.stamp(2, 2, ("..............ccccccc.......", "........cccccchhkhhhhac.....", ".....cccjjjlllbhhknkknkac...",
                   "...ccjjjlllllllbhhkdnknkha..", "..cjjllllllllljjhkhhkkkdhha.", ".cjjllllllggljljhhkhhhkhhhha",
                   "cjjllllgllljjjgjhhdhkhdhkkha", "cjjlllllljjjljjjbhhhdhhhdhha", "cgjggjjjjjjjgjjljdhhhkhhbdda",
                   "ceegjjjggjjjjjjgjhhbdhhhebda", "ceeeglllljjjjjjjjbdjbdhdeeba", "cgeeggggglllljjeeebeebhdggga",
                   "cjjjjggggggeeeeeeeeeggdbggga", "cjjjmmijgggeeeegggggggbgeea.", ".aggiifjjjjgggggeeggeeeeeea.",
                   ".cgggffgjjjggggemmiieeeeeea.", ".cjggggbgggeeeeeiiifeeeeea..", "..aggjebbggeeeeeefbfggbga...",
                   "..ceebjjeegeeeeegebbbbbba...", "...aebbbbjgegggbbbbbmmiba...", "....abeebbebbbbbbbbbiifba...",
                   ".....aeeeeebbbbbbbbbbffa....", ".....ceeeeebbmmibbbbbaa.....", "......aaeeebbiifbbbba.......",
                   ".......caeebbbffbaaa........", "......cgeaaabbbbba..cc......", "......ceea..abbbba.ceea.....",
                   ".......aa...cbbbba..aa......", ".............aaaa..........."),
            dict(zip("abcdefghijklmn", ramp)))


@aspect
def air(e):
    """Three gusts rolling over into curls, in the pale colors of dawn."""
    ramp = hexes("5A5670 8C86A0 C2B8C0 E8DCCB FFFFFF")
    e.stamp(0, 0, ("................bb..............", "..............bbeeabb...........", ".............beeeeeeca..........",
                   "............bcdddddeeca.........", "............bedbbbddeda.........", "............beaaaabdeeca.bbb....",
                   "............bdea..aceecabeecab..", ".............adda.bceecaeeeeeca.", "..............aba.bcedceddddeeca",
                   "...............abbceedbedbbdeeda", "..............bbceeedcaeaaacdedc", "..b.......bbbbceeedddbadeabcdedc",
                   ".bcabbbbbbeeeeeddddbba.adbaceedc", ".bbddddddddddddddbbaa...aabceedb", "..aaaaaaabbbbbbbaaa......bceedda",
                   ".........aaaaaaa.......bbceeedba", "....................bbbceeeedda.", "................bbbbceeeeedddba.",
                   ".bbbbbb...bbbbbbceeeeeeddddbba..", "bddddbcabbcceeeeeddddddddbbaa...", ".aaaaabdddddddddddddddbbbaa.....",
                   "......aaaaaabbbbbbbbaaaaa.......", "............aaaaaaaabbbb........", "...............bbceeeeeca.......",
                   ".....bbbbbbbbbbeeeddddeeca......", "....bbdddbcccddddddddddeeca.....", ".....aaaaabddddbbbbbbbcdeca.....",
                   "..........aaaaaaaaaaaacdeca.....", "..................beabeedba.....", "..................bdddddda......",
                   "...................abdbba.......", "....................aaaa........"),
            dict(zip("abcde", ramp)))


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
    """A lightning bolt, white-hot along its middle."""
    ramp = hexes("5C2E10 9A5A14 D98E1C F6BE34 FFE468 FFF6B4 FFFFFF")
    # the shimmer is ridge noise from Pixel Composer, brought down to these texels
    e.stamp(5, 1, ("........bbbbbbbbbbbb...", ".......bfdddegeddddca..", ".......bfeefggedddca...",
                   "......bfeeffgfeeddca...", "......bfeffgggeedca....", ".....bfeeffggfedcca....",
                   ".....bfeefgggfedca.....", "....bfeeefgggedcca.....", "....bfffeggggedca......",
                   "...bfeeefgggfedcabbbbb.", "...bffffgfggfeddddddcca", "...bffefgfggfeeddeedca.",
                   "..bffffggggggeeeeeeca..", "..bffffgggggggfeedca...", ".bffffffffffggdddca....",
                   ".bfffffeefgfgddcca.....", "bffffeeeeffgedcca......", "bffffedddefgecca.......",
                   ".aaaaaaafegecca........", ".......bfegeca.........", "......bfegeca..........",
                   "......bfgeca...........", ".....bfegca............", ".....bfgca.............",
                   ".....bfca..............", "....bfca...............", "....bfa................",
                   "...bfa.................", "....a.................."),
            dict(zip("abcdefg", ramp)))


@aspect
def void(e):
    """A spiral of light winding through dark space toward a small bright core."""
    ramp = hexes("170A30 2A1154 4A1C8C 7A2CC8 B04CEE DC8CFF FBE4FF")

    def arm(path, width, least, floor=0.25):
        """A stroke that swells to width a little before its middle and thins out at both ends."""
        line, shape = curve(path), set()
        for i, (x, y) in enumerate(line):
            t = i / (len(line) - 1)
            swell = min(1.0, (t / 0.45 if t < 0.45 else (1 - t) / 0.55) * 1.5)
            shape |= ellipse(x, y, max(least, width * 0.5 * (floor + (1 - floor) * swell)))
        return shape

    arms = [([(at_x * 1.17 - 2.252, at_y * 1.17 - 1.901) for at_x, at_y in path], width) for path, width in (
        ([(9.4, 27), (6.2, 22.6), (5.2, 17), (6.6, 12)], 2.6),
        ([(27.2, 22.8), (23, 25.6), (17.6, 26.2)], 2.4),
        ([(3, 13.8), (5.6, 9.6), (10.4, 7.2), (16, 7), (21, 9.4), (23.4, 14), (22.4, 18.6), (19.8, 21)], 3.6),
        ([(19.4, 2.9), (24, 5.4), (26.7, 10.4), (27, 16), (24.6, 20.8), (20, 23.6), (14.4, 23.4), (10.2, 20), (8.9, 15),
          (11, 11), (13.6, 9.5)], 4.2))]
    e.shade(ellipse(16, 16, 12.6), ramp[:3],
            lambda x, y: 0.10 + abs(math.hypot(x - 16, y - 16) - 3) * 0.06 + 0.10 * grain(x, y, 1.7))
    for path, width in arms:
        e.fill(arm(path, width, 0.5), ramp[3])
    e.contour(color("12062A"), color("3A1670"))
    for share, least, floor, paint in ((0.68, 0.45, 0.25, ramp[4]), (0.36, 0.36, 0.05, ramp[5])):
        for path, width in arms:
            e.fill(arm(path, width * share, least, floor), paint)
    for path, width in arms[2:]:
        e.fill(arm(path[2:-2], 0.9, 0.3), ramp[6], arm(path, width * 0.3, 0.3, 0.0))
    e.fill(ellipse(16, 16, 5.2), ramp[0])
    e.stamp(12, 12, ("..ddee..", ".d....e.", "d..ee..e", "d.ewwe.d", "e.ewwe.d", "e..ee..d", ".e....d.", "..eedd.."),
            {"d": ramp[3], "e": ramp[4], "w": ramp[6]})
    e.dots(ramp[4], *(at for at in ((21, 16), (12, 21), (8, 23), (24, 24), (10, 10), (24, 10)) if e.texels[at] in ramp[:3]))


@aspect
def light(e):
    """A sparkle: a white star over a ringed amber glow, its beams shooting out past the ring and brightening."""
    umber, rust, amber, gold, straw, pale, white = hexes("7A3410 B85E18 E88E22 FBBB3C FFDC70 FFF2AE FFFEEE")
    c = 16.0

    def star(least):
        """The four long beams as far as they are at least this bright, 0 at their edge to 1 at the heart."""
        reach = lambda at: max(0.0, abs(at - c) - 0.5) ** 0.46  # noqa: E731
        return where(lambda x, y: 1 - (reach(x) + reach(y)) ** (1 / 0.46) / 14.6 > least)

    def corners(reach, half):
        """The four short beams between them."""
        beams = set()
        for i in range(4):
            ax, ay = math.cos(math.pi / 4 + i * math.pi / 2), math.sin(math.pi / 4 + i * math.pi / 2)
            beams |= polygon((c + ax * reach, c + ay * reach), (c + ay * half, c - ax * half), (c - ay * half, c + ax * half))
        return beams

    orb = ellipse(c, c, 10.6)
    whole = orb | star(0) | corners(13.6, 3.4)
    e.fill(whole, gold)
    e.contour(umber, rust)
    for x, y in set(e.texels) - whole:
        away = math.hypot(x + 0.5 - c, y + 0.5 - c)
        if away > 11.9:
            e.texels[x, y] = gold if away > 13.6 else amber
    e.fill(orb, straw)
    e.fill(orb & where(lambda x, y: x + y < 30), pale)
    e.shade(ellipse(c, c, 9.3), [rust, amber, gold],
            lambda x, y: 0.92 - math.hypot(x - c, y - c) * 0.072 + 0.16 * grain(x, y, 1.5))
    for reach, half, paint in ((13.6, 3.4, gold), (10.88, 2.108, straw), (8.16, 1.156, pale)):
        e.fill(corners(reach, half), paint)
    e.fill(ellipse(c, c, 5), pale)
    for least, paint in ((0, straw), (0.10, pale), (0.34, white)):
        e.fill(star(least), paint)
    e.fill(ellipse(c, c, 3.4), white)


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
    slab = hexes("2A1B80 4431B2 6554DC 9C90FF")
    dark, lit, pit = color("1C1058"), color("4334B4"), color("160C40")
    ground = outline((2, 25, 1), (8, 23), (24, 22), (30, 23.6, 1), (28, 27), (25, 29.6, 1), (19, 28.6), (14, 30, 1),
                     (9, 28.6),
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
    head = outline((4.4, 8.6), (7.6, 4.4), (12, 2.6), (16, 3), (20, 2.6), (24.4, 4.4), (27.6, 8.6), (28.8, 16), (27.6, 23.4),
                   (24.2, 27.6), (16, 29.6), (7.8, 27.6), (4.4, 23.4), (3.2, 16))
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
    """One steel ingot with brushed faces and a glint on its corner."""
    ramp = hexes("1C2130 353E50 566275 7E8CA0 AAB7C6 D6DFE6 FFFFFF")
    # the brushing is stretched ridge noise from Pixel Composer, brought down to these texels
    e.stamp(1, 2, (".......f.......................", ".......f.......................", ".......g..........bbbbbb.......",
                   ".......g........bbeeeeeea......", "......fgf.....bbeeeeeeeeea.....", ".....fgggf..bbeeeeffeeeeeea....",
                   ".ffgggggggggffeefffeeeeeedda...", ".....fgggfbfefffffeeeeddddda...", "......fgfeefffffeeeedddddddda..",
                   ".....bbgfffffeeeeeedddeeddddda.", "....bgegfffeeeeeeeddddeeeffdda.", "..bbffgffeeeeeeeddedeeeefdddda.",
                   ".bggffffeeeeeeddeeeeefddddddda.", "bffffgggggeeeeeeeefefdccddddda.", "bgfeefggfggeeeeeffccccccccccca.",
                   "bgffffffffggefffcccccccccccccda", "bffffffeeffggfcccccccccccccddda", "beeefffefffegccccccccccccddcaa.",
                   "beeefeefffeegcccccccccccccaa...", "befffeeeffeegcccccbbccccaa.....", ".afffeeeeeeegcccbbccccaa.......",
                   "..aeeeefeeeegbbbccccaa.........", "...aaeefeeeegcccccaa...........", ".....aeeeeeegcccaa.............",
                   "......adddeeccaa...............", ".......aadeeba.................", ".........aaaa.................."),
            dict(zip("abcdefg", ramp)))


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
    e.stamp(11, 19, ("m.mm.m", "mmmmmm", ".mm.mm"), {"m": color("2E0E40")})
    e.contour(color("38154A"), color("6E3080"))


# ---- fused -----------------------------------------------------------------------------------------------------

@aspect
def steam(e):
    """One plume of steam rolling up into curls."""
    ramp = hexes("36405C 5E6C8A 8C9BB4 B9C6D4 DCE5EA F6FAF6 FFFFFF")
    # the soft shading is ridge noise from Pixel Composer, wound round each puff and brought down to these texels
    e.stamp(1, 0, (".............bb...............", "..........bbbffabb............", ".........bfffeeeefa...........",
                   "........bffeeeeeeeea..........", ".......bffeggfggfeefa.........", "......bfffgdcccfgfffabbb......",
                   "......bffgecddddggcfffffab....", ".....bbfffcdggdcfgcffffffea...", "....bffffffdgccdggcdfffffeda..",
                   "...bffffffffgcdfggcggfggfedda.", "..bfffggggffgggggccfccccggdda.", ".bfffgfccfggefgfccfcceefegcdca",
                   ".bffgfcffffgfecccgfcgggeddccca", "bfeffcfggffggcddfgfcfcgfddgcba", "beeffcgfcceggcddfgfceeggcdgcba",
                   "beegcfgfcefgfcddeggffggfccgcba", ".aegcefgggggccdeeegggggccbbca.", ".bddceeggggfcdeeeeefffccbbbba.",
                   "..acddddcccccffeeeedccccbbba..", "..bcccccccccefffgggedcccbba...", "...abbbccccceffgccgfdcccba....",
                   "....aaabcccaffdggddgcaaaa.....", ".......aaaabfeddccdgca........", "..........bffedddcgcca........",
                   ".........bffeedcggcca.........", ".........befeddcbcca..........", "..........aeeddbbaa...........",
                   "..........bddddbba............", "...........aaddbba............", "............bdbbba............",
                   ".............abba.............", "..............aa.............."),
            dict(zip("abcdefg", ramp)))


@aspect
def magma(e):
    """A volcano going off: a white-hot crater and streams of lava branching down dark rock."""
    ramp = hexes("17121A 3A0E18 28222C 7E1720 3D3640 5A5058 C9301C 7E7274 F2681C A09490 FDA62E FFDE66 FFF8D2")
    # the rock's grain and the heat of the eruption are ridge noise from Pixel Composer, brought down to these texels
    e.stamp(0, 1, ("...............dd...............", "..............dddb..............", ".............ddddb..............",
                   "............dgggdb...dd....dd...", ".........d..diigddb.dgdb..dlib..", "....dd..dgbdiiiiiddbiigb..diib..",
                   "...dlib.dggbikkkiidkikgb...bb...", "...diibdkkiilllllikkkkkb........", "....bb.dkkkkllmmmlkkkkkb..dd....",
                   ".......dkkkllmmmmmmkkkkb.dlib...", "........bkkkmmmmmmmmkkkb.diib...", "........dkiillmmmmlkiiib..bb....",
                   "........edkkillllliiikia........", "........egkggilkigddgkka........", "........ekkdgklkgdeedika........",
                   ".......ejkkhgilkideeegkga.......", ".......ejkdhdiklkgeeegkda.......", "......ejjkkfdiklligeckkeca......",
                   "......ejjkkdikkkllidckkeea......", "......ejjhdikkigilidcckeea......", ".....ehjjhgkkidfglkdcckeeea.....",
                   ".....ehhhdkkidffilicccekeea.....", "....ehhhhgkidefdlldcccekeeca....", "....effhhdkgeffglgecceefkeea....",
                   "...ehfffhhkdfffglfecceffkeeca...", "..ehffffhdkffffdlfeceeffeeecca..", "..ehffffhkhhhffflfeeefffeeeeca..",
                   ".ehffffffkhhhfffflfeefffffeecca.", "ejhfffffkffhhffffleefffffeeeccca", ".aaaaaaaaaaaaaaaaaaaaaaaaaaaaaa."),
            dict(zip("abcdefghijklm", ramp)))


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
def blizzard(e):
    """A heavy snow cloud curling over itself, with the snow blown out from under it."""
    ramp = hexes("22324F 46628A 4A6488 6F90B0 9DBCD0 CADFE6 F2F8F4 FFFFFF")
    # the belly's shading is ridge noise from Pixel Composer, brought down to these texels
    e.stamp(0, 0, ("..........bbbb..................", "........bbggggab...bbb..........", ".......bggggggggabbgggab........",
                   "......bggggggggggggggggga.......", "......bgggfffgffffghhhhgfa......", ".....bggfffffffffghgeeehffa.....",
                   "....bbgffggfffffehheefffeea.....", "...bgggfffffeefgghhehhgfheab....", "..bgggfgggeggggfghhgfhgehegfa...",
                   "..bgggfggffgfffffghhhhgegefffa..", ".bggggffffefffffggggggeefffeeea.", ".bffffffeeeffffgfffeeeeffeeedda.",
                   "..aeeeeeeedeeeeffeeeeffeeedddca.", "..beeeeeddeeeeddeeeeeeeeeddcca..", "...addddccaddddccddddadddccca...",
                   "....aaaaaa.aaaaaaaaaa.aaaaaa....", "................................", "................................",
                   "......b.........b...............", ".....bga.......bga.....b........", "....bbgab.....bgega...bga.......",
                   "...bggegga.....aga...bbgab......", "....aagaa.......a...bggegga.....", ".....bga.............aagaa......",
                   "......a...............bga.......", "..............b........a........", "..b..........bga................",
                   ".bga........bgega............b..", "bgega........aga............bga.", ".aga..........a............bgega",
                   "..a.........................aga.", ".............................a.."),
            dict(zip("abcdefgh", ramp)))


@aspect
def plasma(e):
    """A white-hot core in churning currents, throwing crooked arcs that cool from pink to violet toward their tips."""
    ramp = hexes("2A0A3C 561470 9A2AA8 E8409E FF7CBC FFB8DC FFF2FA")
    hot = hexes("8A2CA6 C234A8 E8409E FF7CBC FFB8DC")
    c = 16.0
    away = lambda x, y: math.hypot(x - c, y - c)  # noqa: E731

    def arc(path, width, least):
        """A crooked line thinning out toward its end."""
        line = [tuple(a[k] + (b[k] - a[k]) * t / 12 for k in (0, 1)) for a, b in zip(path, path[1:]) for t in range(13)]
        return set().union(*[ellipse(x, y, max(least, width * 0.5 * (1 - i / (len(line) - 1)))) for i, (x, y) in enumerate(line)])

    arcs = []
    for i in range(8):
        turn = i * math.pi / 4 + 0.12
        length = 16.4 if i % 2 else 13.8
        ax, ay = math.sin(turn), -math.cos(turn)
        at = lambda along, side: (c + ax * along - ay * side, c + ay * along + ax * side)  # noqa: E731
        arcs.append((at(4, -1.6), at(length * 0.70, 1.5), at(length * 0.62, -1.3), at(length, 0.8)))
    for path in arcs:
        e.shade(arc(path, 4.2, 0.6), hot[:4], lambda x, y: 0.98 - (away(x, y) - 7) * 0.105)
    e.fill(ellipse(c, c, 8.6), ramp[3])
    e.contour(ramp[0], color("4A1668"))
    for path in arcs:
        e.shade(arc(path, 2.1, 0.4), hot[1:], lambda x, y: 1.05 - (away(x, y) - 7.6) * 0.115)
    e.fill(ellipse(c, c, 8.6), ramp[3])
    # the currents: ridge noise wound round the center in Pixel Composer, brought down to these texels
    e.stamp(8, 8, (".....ddddcc.....", "...cffeeeeddb...", "..deffbbbbdddb..", ".ceebbbccbbddda.",
                    ".ccaabbeeeefcda.", "ccaabeeffeefceea", "cbaabefggfefceeb", "dbabefggggfeeeeb",
                    "daacefggggfeeeeb", "daaccefggfeccddb", "daabeeeffeebcdbb", ".fabeeceecbbbbb.",
                    ".fffeeffccccbbb.", "..ffaaccccccbc..", "...ffbbaabbcc...", ".....ffeeee....."), dict(zip("abcdefg", ramp)))


@aspect
def tempest(e):
    """A twister wound out of bands of wind, open at the top, lightning breaking out of it."""
    ramp = hexes("101C3C 1F3A68 5C2E10 34629A 9A5A14 5E96C4 D98E1C 9CCBE4 FFE468 D6EEF8 FFF6B4 FFFFFF")
    # the bands are streaked with ridge noise from Pixel Composer, brought down to these texels
    e.stamp(0, 0, ("..........ddddddddddd.........", "....ddddddhhhhfffffffadddd....", "..ddjjjjjhaaaaaaaaaaffddddad..",
                   ".djjjaaaaaaaaaaaaaaaaaaaaddda.", "dhjjjaaaabbbbbbbbbbbbbbbaaddda", ".ajjjjjaaaabbbbbbbbbbbaffffdda",
                   "..ajjjjjjjjjjjjjhhhhhhhffddbba", "...ajjjjjjjjjjjjjjhfffddbbddda", "....ahhjjjjjhhhhddddbbbddfffda",
                   ".....ajhhffffdddddddffhkiiigda", "......ajjjhhhhhhhhhhhhkillgdda", ".......ahjjhhhhhhhhffdklligfa.",
                   "........affddddddddddkillghfa.", "..d.....djhhhhhhhhhhhklligbba.", ".dhadd...ajjhhhhhfffkillgddae.",
                   "..ahhhadddjfffddddddkllliiiigc", "...ahhhhhdjjhhhhhhhkillllligc.", "....aahhhaahhhhffffkllllligc..",
                   "......aaa.dhffffffkiiilllgc...", "..........djjjjjjjdddklligc...", "..........dfffddddddfkligc....",
                   "..........djhhhhhhddbkigc.....", "..........djjhhhddddkigc......", "..........djhhhhhffdkgc.......",
                   ".....dd...djjjhfddfakgc.......", "....dhhad.dhhhhffdakgc........", ".....aahhadjjhfddaekc.........",
                   ".......ahhdhffffba.c..........", "........aadhfffha.............", "...........ahffa..............",
                   "............aaa..............."),
            dict(zip("abcdefghijkl", ramp)))


@aspect
def crystal(e):
    """A cluster of cut shards standing in broken rock."""
    deep, shade, mid, light, white = hexes("2A8F98 5AC4C6 A6F0E8 D6FFF8 FFFFFF")
    rock = hexes("2C3F52 45606F 678793 95B2B6")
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
    # the rock: each piece a lit top over a front that turns away to the right
    for corners, ridge in ((((2, 27.6), (4.6, 25), (9, 24.6), (12, 27), (12, 30.6), (3, 30.6)), 27),
                           (((20, 27), (22.6, 24.4), (26.4, 25), (30, 28.4), (29.4, 30.6), (20, 30.6)), 27.2),
                           (((8.4, 26), (11, 22.6), (16, 21.8), (20.6, 23), (23, 26.6), (21.6, 30.6), (10, 30.6)), 25)):
        piece = polygon(*corners)
        left, right = min(x for x, _ in piece), max(x for x, _ in piece)
        middle = left + (right - left) * 0.56
        e.shade(piece, rock, lambda x, y: (0.90 if y < ridge + (x - middle) * 0.12 else 0.60 if x < middle else 0.32)
                + 0.12 * grain(x, y, 0.9) - max(0, y - 29) * 0.10)
        e.contour(color("17212F"), color("34495A"), piece)


@aspect
def rot(e):
    """An apple gone bad: bitten, bruised, furred with mold, and lived in."""
    ramp = hexes("20130F 2A0E16 38261A 4A311C 54391F 385240 8E3A48 7A4E2A 755427 4F6E50 967336 AC7E46 C96A70 7E9E74 "
                 "B7974C D6B478 EDA79A D3BC74 B4CBA0 F0DCA8 FFD2C4 DCE8C8")
    # the bruising and the mold are noise from Pixel Composer, brought down to these texels
    e.stamp(2, 1, ("...............dd.........", "..............dcca........", ".............decca........",
                   "............dieca.........", "............diea..........", "......ddddd.dica.ddddd....",
                   "....ddoooooakecadieeiiad..", "...dooooookkaecdiiieeeepa.", "..dooorrrokcccccciiiiehha.",
                   "..dkorrrrrreccccciikktppa.", ".dkkkrrrrorrocciiiekktpa..", ".dkkkrekoorqrokiieeikppa..",
                   "dikkorkkooqbgokkiiiiihha..", "dkkkrrroooqugkkkkkiiilla..", "dkkoooooooqmmgkkiiiieella.",
                   "dkkkkooooooqgmmgiiiiella..", "dkonokjkoooqmummgeeeehha..", "dknojknsikkkqmgmgeceella..",
                   "dkkknnvnnnkiicgmgecsnlla..", ".aknvnnjjjiicgmggcennjlla.", ".dissssjvjjccqmmgcejjjchha",
                   ".djssssjfjencqmgcceeeeccha", "..ajnnvjjjjjjccccieeeecca.", "..dejfjfjvjjjjieeieeiccca.",
                   "...aejinjjjjjeeeeeeeicca..", "...dniiijjfjjccceeiiica...", "....aeeeeejeccccccicca....",
                   ".....aacceeccacccceca.....", ".......aaaaaa.aaaaaa......"),
            dict(zip("abcdefghijklmnopqrstuv", ramp)))


@aspect
def eclipse(e):
    """A black sun, its fire licking out all round it, one bead of light at the rim."""
    ramp = hexes("0C0409 1C0B16 2A1220 3E0A20 4A2240 7A1636 8A1C38 6E3560 B8284A 9C4A72 EA5A50 FF9A5A FFD98E FFFBE4")
    # the moon's face and the uneven heat of the flames are noise from Pixel Composer, brought down to these texels
    e.stamp(1, 1, ("...................g..........", "..................gfd.........", "...........gg...ggmid.........",
                   "..........gimd.gkmkkd.........", "......g..gmmkldlmlldg.........", ".....gidggmmmmmmmmndmdgg......",
                   ".....gkklmmmhhhhhhnnmmmmd.....", ".....gmlmmhhheeejjjmnmlkd.....", ".....gmmmhheeeeeemmnnnmmd.....",
                   ".....gmmhheeeeeeeecmnmnndg....", "...ggglhheaaheeeecccmjjnmkdg..", "..gmlllheeabheechhccmjjnnlmmd.",
                   "..gmlmhheehhhecchccbbbjjmlkiid", "...dmmheeeeeeccccbbbbbjjmlddd.", "...gmlheeeeeccccbbbbbbbjmd....",
                   "....dmheeeecccccbbbbbbbjmmd...", ".gggllheeeecccccaaahbaajmmd...", "giikllheeeaccccbabbhaaajmkmd..",
                   ".dmmllleeaahcccbabhhaajmmkmd..", "..ddkmleechhcccbhhhbaajmddd...", "....ddmmacccbbhbbbbbaammd.....",
                   ".....gkmlabbbbhbbbbbammmd.....", ".....gklllaabbbbbbaammlmd.....", ".....gmmmllmaaaaaallmlkld.....",
                   "......dddddmmllllmmmdddid.....", "..........gllmldllmmd..d......", ".........gklmkd.dmid..........",
                   ".........gimdd...dd...........", ".........gfd..................", "..........d..................."),
            dict(zip("abcdefghijklmn", ramp)))


@aspect
def prism(e):
    """A block of cut glass: a white ray goes in on the left, through it, and leaves on the right in its colors."""
    ramp = hexes("3C1C58 4E2478 70389C 7A46A0 8A6A3A D8434C 4583CC A766C8 A98648 58B26A F08A34 D79BEA F7D04E E9D79A "
                 "F2CDF9 FFF4FF FFFBE6 FFFFFF")
    # the glints in the glass are cell noise from Pixel Composer, brought down to these texels
    e.stamp(0, 3, ("...............dd...............", "..............dppa..............", "..............dpha..............",
                   ".............dpohha.............", ".............doohha.............", "............dpoohhha............",
                   "............dooophha............", "...........dpooophhha...........", "...........dloooohhha...........",
                   "..........dpolooohhhoaddddddddd.", "..........doroollooooafffffffffa", "........idpooooopoppohakkkffffff",
                   ".....iiidpoppoppooooohammkkkkkkf", "..iiiqqqdpppooollhohhhhajmmmkkkk", "iiqqqqqdpooooolllhhohhhhajjmmmmk",
                   "qqqqnnndolloolllllhohhhhagjjjmmm", "qnnneedpoooolllllllhohhhhagjjjjm", "neee..dooooolllllllhohhhhaaggjjj",
                   "e....dpoooollllllllhhohhhhaagggj", ".....dooooollllllllhhohhhha.aggg", "....dpoooolllllllllhhhohhhha.aag",
                   "....dorooolllllllllhhhohhhha...a", "...dprobboooohhhhhhhhhhcchhha...", "...docccccccccccbbbbbbbbbbbha...",
                   "..dpbcchhhhcccccccccbbbbbbbbca..", "...aaaaaaaaaaaaaaaaaaaaaaaaaa..."),
            dict(zip("abcdefghijklmnopqr", ramp)))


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
