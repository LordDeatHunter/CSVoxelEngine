"""Deterministic generator of the 27 aspect icons of the magic system (17 aspects, 10 fused).

Writes OpenGLTest/assets/textures/arcana/aspects/<name>.png, 32x32 each, hard alpha. Every icon is a small object or
scene drawn below at its own 32x32 detail with the brush of arcana_emblem_brush.py: a body of about 28x28 texels,
one light from the top left, a fixed palette of its own around the aspect's main color (arcana_art_common.ALL), and a
contour in a dark tone of that color which is lit where the light meets it, so it reads on the book's paper and on
the dark panels alike. The look is that of the item sprites (ingots, copper and primitive tools, coal, plank): one plain
idea per icon, five or six muted swatches whose darks shift in hue, broad matte patches and next to no white shine.
No scaling, no blends. Most icons are kept as finished texel rows; a comment names the Pixel Composer texture in them, which is
not needed to write them.

Run from the repo root:
    python -I tools/generate-arcana-aspect-icons.py           (writes the 27 icons)
    python -I tools/generate-arcana-aspect-icons.py --check   (exit 1 if any file differs)
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import arcana_art_common as art  # noqa: E402
from arcana_emblem_brush import (Emblem, color, curve, ellipse, grain, hexes, moved, outline, polygon, rect, stroke,  # noqa: E402
                                 where)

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
    """Runs of blood down from a wet edge, each gathering into a bead."""
    ramp = hexes("2E0614 560A1E 86132A B3182E D93A3C F07A62 FFC9B0")
    # the uneven wetness is ridge noise from Pixel Composer, brought down to these texels
    e.stamp(1, 1, (".bbbbbbbbbbbbbbbbbbbbbbbbbbbb.", "bcddddccccddcccccddddccdccccca", "bcfgggffffffdccfffffdddddcccca",
                   "bcdeeeddcddeddddddeedddddcccca", "bcdeeeddccdeedddddeedcccccccca", "bcdedddcccdddccdddeeccccccccca",
                   "bcdedccbbcddcccccdddcbabbbcca.", ".aeedaaaecccaaecccceca.aaecca.", ".beeda.becca.becaaaeca..becca.",
                   ".bedda.becca.beca.bcca..becca.", ".beda..bbcca..aca.beca...acca.", ".beda..bbcca..bda.beca...bcca.",
                   ".beda..bbcca.bgdcabeca...bcca.", ".beda..bbcca.bccbabcca..bgdca.", ".bddda.becca.bbba.beca..bedca.",
                   ".bgdca.becca..aa..beca..bccca.", ".bddca..acca......bcca..bccba.", ".bccba..bcca......bcca...aaa..",
                   "..aaa...bcca......bdca........", "........bca......bgfdca.......", "........bcca.....bfddca.......",
                   "........bcca.....bddcca.......", ".......bddca.....bcccba.......", ".......bgfda......abba........",
                   "......bdfddca......aa.........", "......bdddcca.................", "......bccccba.................",
                   "......bcccbba.................", ".......abbba..................", "........aaa..................."),
            dict(zip("abcdefg", ramp)))


# ---- oddities --------------------------------------------------------------------------------------------------

@aspect
def time(e):
    """An hourglass between two bronze plates and their posts, half run out."""
    ramp = hexes("2A160E 22303E 4A2A14 7A4C24 7E4E16 48646E AE7834 B87E24 7EA2A6 DCA850 E4B442 B2D2CC F8DA7C F8DC96 "
                 "E4F6EE FFF6CC FFFFFF")
    # the grain of the bronze and the sand is ridge noise from Pixel Composer, brought down to these texels
    e.stamp(1, 0, ("..cccccccccccccccccccccccccc..", ".cnnnnnnjjjjjjjjjjjjjjjjjjjja.", "cnnnnnnnnjjjjjjjgggggggdddddda",
                   "cgggggnggddddddndddddddnggddda", "cggddddcddcccccdcddccdddccccca", ".ccccccccccccccccccccccccccca.",
                   ".cjgaflqolllliiiiiiifflfbcjga.", ".cjgaflqolllliiiiiiiiflfbcjga.", ".cjgaflqollllliiiiiiiflfbcjga.",
                   ".cnnafpqppllliiiiiiippppbcnna.", ".cdda.bmmmpppppppppphhhb.cdda.", ".cjga.fmmmmmmkkkhhhhhhhb.cjga.",
                   ".cjga..bbmmmkkkhhhhhhbb..cjga.", ".cjga....bkkkkkhhhhhb....cjga.", ".cjga.....bkkkhheeeb.....cjga.",
                   ".cjga......bbkmkebb......cjga.", ".cnna......fflmkibf......cnna.", ".cdda.....flllmkiffb.....cdda.",
                   ".cjga....fllpimkifffb....cjga.", ".cjga..ffolllimkiffffbf..cjga.", ".cjga.flqoiiiimkipfffffb.cjga.",
                   ".cjga.flqoiiiipmiiiffffb.cjga.", ".cnnafllqliikpmmmkiiffffbcnna.", ".cddaflqqlmkkkkkkkkkfflfbcdda.",
                   ".cjgaflqlmmmkkkkkkkkkflfbcjga.", ".cjgaflqpmmkkkkhkkkkkhlfbcjga.", ".cnnnnnnnnnnnnjjjjgggggggggga.",
                   "cjjjjnnnnjjjjjjjjggggggjjgggja", "cjggggnggddddddnddddgggnggggga", "cccccddcddccccccccccccccccccca",
                   ".addddddddcccccccccccccccccca.", "..aaaaaaaaaaaaaaaaaaaaaaaaaa.."),
            dict(zip("abcdefghijklmnopq", ramp)))


@aspect
def gravity(e):
    """A great weight slammed into the ground, an arrow cut into its face, chips thrown up on both sides."""
    ramp = hexes("150B3E 160C40 1C1058 2A1B80 2F2190 4334B4 5242CC 6554DC 7A6CFF 9C90FF ADA4FF EAE6FF")
    # the stone's grain is ridge noise from Pixel Composer, brought down to these texels
    e.stamp(1, 0, (".............cccc.............", "............clkkkc............", "...........flkkkigc.....ff....",
                   "..........fllkkkiigc...fjhc...", "..........flkccccigc...fhdc...", "..........flkc..cigc....cc....",
                   "..........flkc..cigc..........", "...ff.....flkc..cigc..........", "..fjhc....clkcffcggcccc.......",
                   "..fhhdc.fkgkkegkgggegiic......", "...cddcfkkkeeekkkeeegiic......", "....ccflllllllllllggiiic......",
                   "......fkkkkllkkkikgggiiic..ff.", ".....fkkkkkkkkkiikggggggc.fjhc", ".....fkkkkaaaakiikegggggc.fhdc",
                   ".....fkikkaeeekiigkegggggcfhdc", ".ff..fkiiiaeeekiggkeeggggc.cc.", "fjhcfkkiiiaeeekiggkeeegggc....",
                   "fhdcfkkiaaeeeeaaggkeeeeegc....", "fhdcfkigleeeeeelggkeeeeeggc...", ".cc.fkgggleeeeliigkeeeeeegc...",
                   "...fkkggggleeliiiikeeeeeeec...", "...fkkggggglliiiiikeeeeeeeeff.", "..ffkgggggggggggiiikeeeeeeekkc",
                   ".fggkggiiigggggggiikeeeeeeiiic", "fggkkgiiiigggggggiikeeagggbic.", ".cgeeeeeeeeeeeeeeeeeeggeebgbc.",
                   ".fgbgggiigggeeeeeggbiggebeec..", "..cebggggggbeeeeeeggbgeeecc...", "...ccccccccebeccccccccccc.....",
                   "...........ccc................"),
            dict(zip("abcdefghijkl", ramp)))


@aspect
def mirror(e):
    """A mirror in a heavy silver frame, a long glint across its glass."""
    ramp = hexes("26334E 1E3A6E 4B5B78 2F63A6 4F92D0 7E90AC 86C4EA B4C3D3 C6EEFC DEE7EF FFFFFF")
    # the depth in the glass is cell noise from Pixel Composer, brought down to these texels
    e.stamp(3, 0, ("...........cccc...........", ".........cckkkjac.........", ".......cckkkkkkkjac.......",
                   "....ccckkkkkkkkjjjjacc....", "...ckkkkkkccccccjjjkkja...", "..ckkkkkccbbbbbbcckkjjha..",
                   "..ckkkccbbbdddikkbccjjha..", ".ckkkcbbbddddikkkidbchhha.", ".ckkcbbdddddikkkiddidchfa.",
                   ".ckkcbdddddikkkiddiddchfa.", ".ckkcbddddikkkiddidddchfa.", "ckkkcbdddikkkiddiddddchhha",
                   "ckkkcbddikkkiddidddddchhfa", "ckkcbbdikkkiediddddddichfa", "ckkcbeikkkieeiddddddeichfa",
                   "ckkcbikkkieeieeeeeeeeicffa", "ckkcbkkkieeieeeeeeeeeicffa", "ckkcbkkieeieeeeeeeeeeicffa",
                   "ckkcbkieeieeeeeeeeeeiicffa", "ckjjciggieeeeeeeeeeeichffa", "cjjjcbgigeeeeeegeeeeichfca",
                   ".ajjcbigeeeggggggeeeicffa.", ".ckkcbggeegggggggggeicffa.", ".cjjcbggeggggggggggiicffa.",
                   ".cjjjcgggggggggggiiicffca.", "..ajjjcciggggggiiicchfca..", "..chhhhhcciiiiiiccfffcca..",
                   "...ahffhhhccccccfffccca...", "....aaahhhhhhhffcccaaa....", ".......aahhhfffccaa.......",
                   ".........aahfccaa.........", "...........aaaa..........."),
            dict(zip("abcdefghijk", ramp)))


@aspect
def hunger(e):
    """A round maw from the front, ring after ring of teeth leading down into the dark."""
    ramp = hexes("12060C 2C0A18 171B0C 5A1424 2E3812 4E3C24 92283A 4E5E1C 8F7A4E 7A8C28 A8B640 C4AE78 D4D878 EADFB2")
    # the hide's blotches are ridge noise from Pixel Composer, brought down to these texels
    e.stamp(0, 0, ("................ee..............", "...........eeeeejkceee..........", "........eeemmkkjjjkmmmce........",
                   ".......emmmmmkkjjjkmmmkkc.......", ".....eemmmmmmmkjjjkkmmkkkce.....", "....emmmmmmmlbbiiiiikkkkkjjc....",
                   "...emmmmmmlllbddiiiibbkkkjjhc...", "...emmmmmlllldddiiidddikjjjjc...", "..ekkmmmblllldddiiidddiiijjhhc..",
                   "..ekkkmbbddllbfffibbdiiiijjjhc..", ".ekkkknbdddblbfffabbbiiiiijjhhc.", ".ekjjnnnddiiiaaffaaffiiidgjjjhc.",
                   ".ekjjnnnnbiiiaaaaaafffbdddjjjhc.", ".ekkjnnnnniiiaaaaaafffbdddijjjc.", "emkkknnndbaaaaaaaaaaaabdiiijjjhc",
                   "emmkkbdddbaaaaaaaaaaaaiiiiiijhhc", "emmmkbdddlllaaaaaaafffiiiiiijhhc", "emmkknnndlllaaaaaaaafffdiiijhhc.",
                   ".cmmknnnnnlaaaaaaaaaafbddgijjhc.", ".emkknnnnbbaaalaaiiaabbddghjjhc.", ".emkknnnddbblllaaiiibllldghjhhc.",
                   ".ekkkhnddddbnllaaiiiblllllhhhhc.", "..cjhhhddddnnllbbnibdlllleehhc..", "..ejhhhhdnnnndddnnndddllleehhc..",
                   "...chhhhjnnnndddnnnddgleeeeec...", "...ehhhjjjnnndddnnnnggheeeec....", "....chhjjjjhnggnnnnnhhheeec.....",
                   ".....ccjjjjhheeeeehhhhheec......", ".......cjjjhheeeeeehhheec.......", "........cchheeeeeeeehhcc........",
                   "..........cccceeeecccc..........", "..............cccc.............."),
            dict(zip("abcdefghijklmn", ramp)))


# ---- worldly ---------------------------------------------------------------------------------------------------

@aspect
def echo(e):
    """A bell in green bronze, its ringing going out on both sides."""
    ramp = hexes("0A3038 5A300C 12605C 9A5F1C 1F978A D99632 3FD0B8 F6C85A 8FEBD8 FFEEB0 E2FFF6")
    # the patina is ridge noise from Pixel Composer, brought down to these texels
    e.stamp(0, 0, ("...............cc...............", "..............ciia..............", ".............ciigga.............",
                   "....c.......ckiaagea.......c....", "...cga......ciiaceea......cga...", "..cggga.....ciggeeca.....cggga..",
                   "..cgia.......akigea.......aiga..", ".cgiiaac....ckkigeea....caaiiga.", ".cgiaaiia..ckkkigeeca..ciiaaiga.",
                   ".cgiaaiia..ckkkigeeca..ciiaaiga.", "cggiaaka..ccccccccccca..akaaigga", "cgiaaaka..ckkkkkkgggga..ckaaaiga",
                   "cgiaaika..ckkkkiggecca..ckiaaiga", "cgiaaika..ckkkkigeecca..ckiaaiga", "cgiaaaka..ckkkkigeecca..ckaaaiga",
                   "cggiaaka..ckkkkigeccca..ckaaigga", ".agiaaiiacikkkkigeccccaciiaaiga.", ".cgiaaiiacikkkkigeccccaciiaaiga.",
                   ".cgiiaaa.ccccccccccccca.aaaiiga.", "..agia...ckkkkkkkggggga...aiga..", "..cggga.cgiikkiiggecccca.cggga..",
                   "...aga.ccccccccccccccccca.aga...", "....a..ckkkkkkkkgggeeccca..a....", "......cgiiiiiiigggggeeccca......",
                   ".......aaaaaaaaddddaaaaaa.......", "..............dhjhfb............", "..............dhjhfdb...........",
                   "..............dhhhfdb...........", "..............dfffddb...........", "...............bdddb............",
                   "................bbb............."),
            dict(zip("abcdefghijk", ramp)))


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
    """A wisp with a faint light in its hollow eyes, trailing off into its tail."""
    ramp = hexes("2A0E42 5A2478 9244A8 C573C8 EAA8E4 FCDCF6")
    # the drift in its body is ridge noise from Pixel Composer, brought down to these texels
    e.stamp(4, 1, (".........bbb.............", "........bdeeab...........", "........beeeddab.........",
                   ".......beeeedddda........", ".....bbeeeeedddddab......", "....bfeeeffeedddddda.....",
                   "...bffeeeffeeedddddda....", "..bfffeefffeeeeeeddca....", ".bfffffeffeeeeeeeedcca...",
                   "bfffffaaafeeeaaaaeddca...", "bffffaaaaaeeaaaaaddddca..", "bffffaaaaaeeaaaaaddddda..",
                   "bffffaadaaeeaadaaddcdda..", "bffffadfaaeeadfdaddccca..", "bffffaaaaaeeaadaaddccca..",
                   "bffffaaaaeeeeaaadddccca..", "bfffffeaeeeeddadddddca...", ".afffeeeeeeeddccdddcca...",
                   ".bffeeeaeaaeadcccdcca....", "..aeeddaaaaaadcccccca....", "..beedddaaeaadccccca.....",
                   "...aedddddddddcccca......", "....adddddddcccccca......", ".....addddddcccccca......",
                   "......adddddcccccccab....", ".......addddccccccbbbabb.", "........aadccccccbbbbbbba",
                   "..........acccccccbbbbba.", "...........aacccccbbbba..", ".............aaaabbaaa...",
                   ".................aa......"),
            dict(zip("abcdef", ramp)))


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
    ramp = hexes("1A2434 0E3C4A 2E4152 48626F 1F7480 6C8C94 44B0B6 9ABAB8 8AE2DC C6F8EE FFFFFF")
    # the glints in the faces and the grain of the rock are noise from Pixel Composer, brought down to these texels
    e.stamp(1, 0, (".............e................", "............ekb...............", "...........ekkkb..............",
                   "...........ekkkb.....e........", "..........ekjkkib...ekb.......", "..........ekjkkiib.ejkb.......",
                   ".........ekkjkkiibekjkgb......", "........ekkkkkjiiiekkkgb..ee..", "..ee....ekkkjjjiiikjjggb.ejjb.",
                   ".ejjb....bkkjjjiiikjjggeejjeb.", ".ejjebe..ekkjjjiggkjjggkkjjeb.", ".ejjjeeb.ekkjjjgggjjjggkkkkeb.",
                   ".ekjkeeb.ekkjjjgggjjigekjieeb.", ".ekkiiegbekkjjigggjjigkjjieeb.", ".ekjjiegbekkjiigggjiggjjiieeb.",
                   ".ekjjieggbkkjiigggjiggjjiggb..", "..bjjiiggbjjjiieegjieejiigeb..", "..ejjjiggbjjjiieeejgeejgeeb...",
                   "...bjjiiggjjjiieeejgejjgeeb...", "...ekkjjggjjjiieeejgejggeeb...", "....bkjjggjjjiieeegeejgeeb....",
                   "....ekjjigjjjiieeegeeggeeb....", "....ekkjigjjjjjjjjgeegeeb.....", ".....bkjiihhhhhhhhhhegeeb.....",
                   "...ccfffjhhhffffhhggghfffa....", "..cfffffggfffffffffffhffdfa...", ".cfddffhhffffddddffffdfdddda..",
                   "cffdddfffffddddddddfdddddcdda.", "cfddddddffdddccccddddfddccccca", "cddddddddddccccccccddddcccccca",
                   ".addddcccdcccccccccccddcccccca", "..aaaaaaaaaaaaaaaaaaaaaaaaaaa."),
            dict(zip("abcdefghijk", ramp)))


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
