"""The Magma Elemental: C minor with the flat second leaning on it. One figure, three and three and two, ground out by low brass
and strings from the first bar to the last; horns stand on it, drums break under it, and it cools once and boils over."""
from orchestra import Piece

A = "Cm | Cm | Db/C | Cm | Ab | Ab | Db | Cm | Cm | Cm | Db/C | Eb | Fm | Ab | G7 | Cm"
CALL = """C4:3 Db4:1  Eb4:2.5 C4:.5 G3:1  Ab3:3 F4:1  Eb4:4,  C4:3 Eb4:1  Ab4:2.5 G4:.5 Eb4:1  F4:3 Db4:1  C4:4,
          G4:3 F4:1  Eb4:2.5 F4:.5 G4:1  Ab4:3 F4:1  Bb4:2 G4:2  C5:3 Ab4:1  C5:2 Eb5:2  D5:3 B4:1  C5:3.5, r:.5"""


def write():
    p = Piece("magma_elemental", 4, 64, [(0, 122), (30, 126), (38, 126), (40, 112), (46, 118), (48, 128), (62, 128), (64, 122)], seed=59,
              trim={"horns": 2, "bass_drum": 1, "tuba": 1})
    p.harmony(0, "Cm | Cm | Cm | Cm").harmony(4, A)
    p.harmony(20, "Fm | Fm | Cm | Cm | Db | Db | Ab | G | Fm | Fm | Cm | Eb | Db | Db | G | G7 | Cm | Cm | Db/C | Db/C")
    p.harmony(40, "Cm | Cm | Fm/C | Cm | Ab/C | Db | Bdim | G7").harmony(48, A)

    def grind(bar, bars, vel, brass=True, half=False):
        """The figure: long, long, short; the short one leans up a half step and falls back."""
        for start, length, chord in p.changes(bar, bars):
            beat, low = p.beat_of(start), chord.above(36)
            fifth = chord.above(low + 1, 2) - low
            v = vel[0] + (vel[1] - vel[0]) * (start - bar) / bars
            for i in range(round(length)) if length >= 1 else [0]:
                b = beat + i * 4
                sixteen = [0, 0, 7, 0, 0, 0, 7, 0, 0, 0, 7, 0, 1, 1, 8, 1] if chord.bass == 0 else [0, 0, fifth, 0, 0, 0, fifth, 0, 0, 0, fifth, 0, fifth, fifth, 0, fifth]
                for k, up in enumerate(sixteen):
                    if half and k % 2:
                        continue
                    p.cellos_short.note(b + k / 4, .25, low + up, v + (.16 if k in (0, 6, 12) else -.06), ring=True)
                for k, d in ((0, 1.4), (1.5, 1.4), (3, .9)):
                    lean = 1 if k == 3 and chord.bass == 0 else 0
                    p.basses_short.note(b + k, d, chord.above(28) + lean, v + .1, ring=True)
                    if brass:
                        p.tuba.note(b + k, d * .85, chord.above(29) + lean, v - .04, v - .12)
                        p.trombones.note(b + k, d * .85, low + lean, v - .02, v - .1)

    def drums(bar, bars, vel, full=True):
        p.bass_drum.drum(bar, bars, "X.....X.....x...", .25, vel)
        p.toms_low.drum(bar, bars, "x-.-o-x-.-o-x-xo", .25, vel)
        if full:
            p.toms_high.drum(bar, bars, "....o.......o.x. ....o...x...oxxx", .25, vel)
            p.anvil.drum(bar, bars, "............x...", .25, vel)

    # It turns over.
    p.gong.drum(0, .25, "X", 1, .9)
    grind(0, 4, (.55, .7), brass=False)
    p.bass_drum.drum(0, 4, "X.....X.....x...", .25, (.7, .9))
    p.toms_low.drum(2, 2, "x-.-o-x-.-o-x-xo", .25, (.6, .9))
    p.trombones.line(2, "C3:2 r:2 [C3 G3]:4", (.45, .75))
    p.cellos_trem.line(0, "C3:8 Db3:4 C3:4", (.3, .5))
    p.swell.drum(2.9, .25, "X", 1, .9)

    # It stands.
    p.cymbals.drum(4, .25, "X", 1)
    grind(4, 16, (.66, .74))
    drums(4, 16, .82, full=False)
    p.anvil.drum(4, 16, "............x...", .25, .85)
    p.horns.line(4, CALL, (.82, .9, .86, 1), gate=.98)
    p.violas.line(12, "Eb4:4 Eb4:4 Db4:4 Eb4:4 Ab4:4 Ab4:4 G4:4 G4:3, r:1", (.5, .7))
    p.violins_trem.line(12, "G4:4 C5:4 Ab4:4 Bb4:4 C5:4 Eb5:4 F5:4 G5:3, r:1", (.35, .75))
    p.timpani.line(4, "C3:1.5 C3:1.5 C3:1 r:4 " * 3 + "F3:1.5 F3:1.5 F3:1 C3:1 C3:1 C3:.5 C3:.5 C3:1 " + "C3:1.5 C3:1.5 C3:1 r:4 " * 2 + "F3:1.5 F3:1.5 F3:1 C3:4 G3:1 G3:1 G3:1 G3:1 C3:4", .74)

    # It climbs.
    p.cymbals.drum(20, .25, "X", 1)
    grind(20, 16, (.7, .8))
    drums(20, 20, .9)
    p.trumpets.line(20, """C5:3 Ab4:1 F4:4, r:4 r:2 G4:1 C5:1 Db5:3 Ab4:1 F4:4, r:4 r:2 G4:1 B4:1
        C5:3 Ab4:1 C5:2 F5:2 Eb5:4 G4:2 Bb4:2 Db5:3 F5:1 Ab5:4 G5:3 F5:1 D5:2 B4:2""", (.7, .82, .76, .98), gate=.98)
    p.horns.line(20, """r:4 r:2 F3:1 Ab3:1 C4:3 G3:1 Eb4:4 r:4 r:2 Db4:1 F4:1 Eb4:3 C4:1 D4:4
        [Ab3 F4]:4 [C4 F4]:4 [C4 G4]:4 [Bb3 G4]:4 [Db4 F4]:4 [Db4 Ab4]:4 [B3 D4]:4 [D4 G4]:4""", (.76, .86, .95), gate=.98)
    p.violins.line(28, "F5:4 Ab5:4 G5:4 G5:2 Bb5:2 Ab5:4 F5:2 Db6:2 B5:4 D6:4", (.65, .95), slur=True)
    p.violas.line(28, "C4:4 C4:4 Eb4:4 Eb4:4 F4:4 F4:4 D4:4 F4:4", (.6, .85), slur=True)
    p.timpani.line(20, "F3:1.5 F3:1.5 F3:1 r:4 C3:1.5 C3:1.5 C3:1 r:4 F3:1.5 F3:1.5 F3:1 r:4 C3:1.5 C3:1.5 C3:1 G3:1 G3:1 G3:1 G3:1 "
                    "F3:1.5 F3:1.5 F3:1 r:4 C3:1.5 C3:1.5 C3:1 Eb3:4 F3:1.5 F3:1.5 F3:1 r:4 G3:1.5 G3:1.5 G3:1 G3:1 G3:1 G3:1 G3:1", .8)
    # The peak: the call broken over the figure, everything together.
    grind(36, 4, (.84, .7))
    p.cymbals.drum(36, .25, "X", 1)
    p.horns.line(36, "[C4 G4]:3 [Db4 Ab4]:1 [Eb4 G4]:2.5 [C4 G4]:.5 G3:1 [Ab3 F4]:4 [Ab3 Db4]:4", (1, .6), gate=.98)
    p.trumpets.line(36, "G5:3 Ab5:1 G5:3, r:1 F5:3 Db5:1 Ab4:3, r:1", (.95, .5), gate=.98)

    # It cools: a crust, and something moving under it.
    p.gong.drum(40, .25, "x", 1, .9)
    grind(40, 8, (.34, .7), brass=False, half=True)
    p.bass_drum.drum(40, 6, "x.....o.........", .25, .8)
    p.bassoon.line(40, "C3:3 Db3:1 Eb3:2.5 C3:.5 G2:1 Ab2:3 F3:1 Eb3:4 C3:3 Eb3:1 Ab3:2 F3:2 F3:3 D3:1 B2:3, r:1", (.62, .74, .7), slur=True)
    p.basses.line(40, "C2:16 C2:4 Db2:4 D2:4 G1:4", (.35, .6))
    p.violins_trem.line(42, "Ab4:4 G4:4 Ab4:4 F4:4 F4:4 G4:4", (.2, .75))
    p.horns.line(44, "r:4 [F3 Ab3]:4 [F3 B3]:4 [G3 D4]:3.5, r:.5", (.4, .85))
    p.timpani_roll.line(46, "G3:7.9 r:.1", (.3, .95))
    p.toms_low.drum(46, 2, "o-o-o-o- x-x-xoxo xoxoxoxo xxxxxxXX", .25, (.6, 1))
    p.swell.drum(46.9, .25, "X", 1)

    # It boils over.
    p.cymbals.drum(48, .25, "X", 1)
    p.cymbals.drum(56, .25, "X", 1)
    p.gong.drum(48, .25, "x", 1, .8)
    grind(48, 16, (.82, .74))
    drums(48, 15, .98)
    p.horns.line(48, CALL, (.95, 1, .96, 1, .85), gate=.98)
    p.trumpets.line(48, CALL, (.72, .82, .8, .95, .7), up=0, gate=.98)
    p.violins.line(48, CALL, (.85, .95, .9, 1, .7), up=12, slur=True)
    p.violas.line(48, "[G3 Eb4]:4 [G3 Eb4]:4 [Ab3 Db4]:4 [G3 Eb4]:4 [Ab3 C4]:4 [C4 Eb4]:4 [Ab3 F4]:4 [G3 Eb4]:4 [G3 Eb4]:4 [G3 Eb4]:4 [Ab3 Db4]:4 [Bb3 Eb4]:4 [Ab3 C4]:4 [C4 Eb4]:4 [B3 F4]:4 [G3 Eb4]:3.5, r:.5", (.66, .8, .6))
    p.timpani.line(48, "C3:1.5 C3:1.5 C3:1 r:4 C3:1.5 C3:1.5 C3:1 C3:1 C3:1 C3:.5 C3:.5 C3:1 "
                    "C3:1.5 C3:1.5 C3:1 r:4 F3:1.5 F3:1.5 F3:1 C3:1 C3:1 C3:.5 C3:.5 C3:1 " + "C3:1.5 C3:1.5 C3:1 r:4 C3:1.5 C3:1.5 C3:1 Eb3:1 Eb3:1 Eb3:1 Eb3:1 F3:1.5 F3:1.5 F3:1 C3:4 G3:1 G3:1 G3:1 G3:1 C3:4", .9)
    return p
