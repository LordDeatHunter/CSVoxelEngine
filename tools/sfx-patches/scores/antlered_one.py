"""The Antlered One: a hunt in six-eight, counted here in eighths. Horns call in the fifths a natural horn has, the low
strings gallop, the violins ride over them; in the middle the wood goes quiet and the quarry looks back."""
from orchestra import Piece, voicing

A = "Dm | Dm | C | C | Bb | C | Dm | A | Dm | Dm | C | C | Bb | Gm | A | Dm"
TUNE = """D4:2 D4:1 F4:2 D4:1  A4:5, r:1  G4:2 G4:1 E4:2 C4:1  G4:5, r:1  F4:2 D4:1 F4:2 Bb4:1  G4:2 E4:1 G4:2 C5:1  A4:6  E4:3 C#4:3
          D4:2 D4:1 F4:2 D4:1  A4:3 D5:3  C5:2 G4:1 E4:2 G4:1  C5:5, r:1  Bb4:2 A4:1 G4:2 F4:1  G4:2 Bb4:1 A4:2 G4:1  A4:3 C#4:3  D4:5, r:1"""
UNDER = """A3:2 A3:1 D4:2 A3:1  D4:5, r:1  E4:2 E4:1 C4:2 G3:1  E4:5, r:1  D4:2 Bb3:1 D4:2 F4:1  E4:2 C4:1 E4:2 G4:1  F4:6  C#4:3 A3:3
           A3:2 A3:1 D4:2 A3:1  F4:3 A4:3  G4:2 E4:1 C4:2 E4:1  G4:5, r:1  F4:2 F4:1 D4:2 D4:1  D4:2 G4:1 F4:2 D4:1  E4:3 A3:3  A3:5, r:1"""
RIDE = """D5:6 G5:4 A5:1 Bb5:1 A5:6 F5:3 D5:3 G5:6 Eb5:3 F5:3 D5:6 C5:3 A4:3
          Bb4:3 D5:3 G5:5 F5:1 F5:3 E5:3 D5:3 A5:3 Bb5:6 A5:3 C6:3 A5:6 E5:3 C#5:3"""


def write():
    p = Piece("antlered_one", 6, 128, [(0, 366), (70, 372), (72, 340), (92, 340), (96, 366), (128, 372)], seed=23,
              trim={"horns_short": 1, "horns": 1, "flute": 2})
    p.harmony(0, " | ".join(["Dm"] * 7 + ["Asus4"])).harmony(8, A).harmony(24, A)
    b = "Gm | Gm | Dm | Dm | Eb | Eb | Bb | F | Gm | Gm | Dm | Dm | Eb | F | Dm | A7"
    p.harmony(40, b).harmony(56, b)
    p.harmony(72, "Bb | Bb | F/A | F/A | Gm | Gm | Dm | Dm | Eb | Eb | Bb/D | Bb/D | Cm | Cm | Asus4 | A | Dm | Dm | Bb | Bb | Gm | Gm | A | A")
    p.harmony(96, "A5 | A5 | Bb/A | Bb/A | Gm/A | Gm/A | A7 | A7").harmony(104, A).harmony(120, "Dm | Dm | Bb | C | Dm | Dm | Dm | A")

    def gallop(bar, bars, vel, light=False):
        """Hoofbeats: cellos on every eighth, basses on the two beats, violas between them."""
        before = None
        for start, length, chord in p.changes(bar, bars):
            root, beat = chord.above(36), p.beat_of(start)
            fifth = chord.above(root + 1, 2) if chord.bass == chord.tones[0] else chord.above(root + 1, 0)
            before = voicing(chord, 55, 69, 2, before)
            v = vel[0] + (vel[1] - vel[0]) * (start - bar) / bars
            for i in range(round(length * 6)):
                strong = i % 3 == 0
                key = root if i % 6 in (0, 1, 2, 3) else fifth
                if not light or i % 3 != 1:
                    p.cellos_short.note(beat + i, 1, key, v + (.12 if strong else -.08 if i % 3 == 1 else 0), ring=True)
                if strong:
                    p.basses_short.note(beat + i, 1, chord.above(28), v + (.1 if i % 6 == 0 else 0), ring=True)
                elif not light:
                    for k in before:
                        p.violas_short.note(beat + i, 1, k, v - (.16 if i % 3 == 1 else .06), ring=True)

    # Far off, then nearer.
    p.horns.line(0, "D3:2 D3:1 A3:3 A3:6 D3:2 A3:1 D4:3 D4:5, r:1", (.42, .5))
    p.horns.line(4, "D3:2 D3:1 A3:2 D3:1 A3:2 A3:1 D4:2 A3:1 [D4 A3]:2 [D4 A3]:1 [F4 D4]:3 [E4 A3]:6", (.55, .8))
    p.timpani.line(1, "D3:3 r:3 r:6 D3:3 A2:3 D3:3 r:3 D3:3 A2:3 D3:3 A2:3 D3:2 D3:1 A2:2 A2:1", (.35, .75))
    gallop(2, 2, (.35, .42), light=True)
    gallop(4, 4, (.45, .62))
    p.violins_trem.line(4, "A4:12 D5:6 E5:6", (.25, .5))

    # The hunting tune.
    p.horns.line(8, TUNE, (.74, .82, .76))
    p.trombones.line(8, UNDER, (.42, .5), gate=.9)
    gallop(8, 16, (.6, .62))
    p.timpani.line(8, "D3:3 r:3 r:6 C3:3 r:3 r:6 Bb2:3 r:3 C3:3 r:3 D3:3 r:3 A2:3 A2:2 A2:1 D3:3 r:3 r:6 C3:3 r:3 r:6 Bb2:3 r:3 D3:3 r:3 A2:3 A2:3 D3:3 r:3", .62)
    p.tambourine.drum(8, 16, "x..o..", 1, .6)
    # Again, with the strings.
    p.horns.line(24, TUNE, (.8, .9, .82))
    p.trombones.line(24, UNDER, (.55, .62), gate=.9)
    p.violins.line(24, TUNE, (.6, .75, .7), up=12, slur=True)
    p.bassoon.line(24, UNDER, (.5, .6), up=0)
    gallop(24, 16, (.64, .7))
    p.timpani.line(24, "D3:2 D3:1 A2:3 D3:3 r:3 C3:2 C3:1 C3:3 C3:3 r:3 Bb2:3 Bb2:3 C3:3 C3:3 D3:3 A2:3 A2:3 A2:2 A2:1 D3:2 D3:1 A2:3 D3:3 r:3 C3:2 C3:1 C3:3 C3:3 r:3 Bb2:3 Bb2:3 D3:3 D3:3 A2:3 A2:3 D3:3 A2:2 A2:1", .7)
    p.tambourine.drum(24, 16, "x.ox.o", 1, .7)
    p.swell.drum(38.7, .17, "X", 1, .7)

    # Riding.
    p.cymbals.drum(40, .17, "x", 1)
    p.violins.line(40, RIDE, (.7, .82, .78, .88, .7), slur=True)
    gallop(40, 16, (.6, .66))
    p.horns.line(40, "[Bb3 D4]:6 [Bb3 D4]:6 [A3 D4]:6 [A3 F4]:6 [Bb3 G4]:6 [Bb3 G4]:6 [Bb3 F4]:6 [A3 F4]:6 [Bb3 D4]:6 [Bb3 D4]:6 [A3 D4]:6 [A3 D4]:6 [G3 Bb3]:6 [A3 C4]:6 [A3 D4]:6 [G3 C#4]:5, r:1", (.45, .6))
    p.timpani.line(40, "D3:3 r:3 r:6 D3:3 r:3 r:3 A2:3 Bb2:3 r:3 r:6 Bb2:3 r:3 C3:3 C3:3 D3:3 r:3 r:6 D3:3 r:3 r:3 A2:3 Bb2:3 r:3 C3:3 r:3 A2:3 A2:3 A2:2 A2:1 A2:2 A2:1", .62)
    p.violins.line(56, RIDE, (.78, .9, .84, .95, .8), slur=True)
    p.trumpets.line(56, "D4:6 G4:4 A4:1 Bb4:1 A4:6 F4:3 D4:3 G4:6 Eb4:3 F4:3 D4:6 C4:3 A3:3 Bb3:3 D4:3 G4:5 F4:1 F4:3 E4:3 D4:3 A4:3 Bb4:6 A4:3 C5:3 A4:6 E4:3 C#4:2, r:1", (.6, .78, .7), slur=True)
    p.cellos.line(56, "G3:6 Bb3:3 D4:3 F3:6 A3:3 F3:3 Eb3:3 G3:3 Bb3:6 F3:3 Bb3:3 A3:3 F3:3 G3:6 Bb3:3 D4:3 D4:3 C4:3 A3:6 G3:3 Bb3:3 C4:3 A3:3 D4:3 F4:3 E4:3 C#4:3", (.62, .8), slur=True)
    gallop(56, 16, (.66, .72))
    p.horns_short.line(56, "D4:2 D4:1 G3:2 D4:1 r:6 A3:2 A3:1 D4:2 A3:1 r:6 Bb3:2 Bb3:1 Eb4:2 Bb3:1 r:6 Bb3:2 Bb3:1 D4:2 Bb3:1 C4:2 C4:1 F4:2 C4:1 "
                       "D4:2 D4:1 G3:2 D4:1 r:6 A3:2 A3:1 D4:2 A3:1 r:6 Bb3:2 Bb3:1 Eb4:2 Bb3:1 C4:2 C4:1 F4:2 C4:1 A3:2 A3:1 D4:2 A3:1 A3:2 A3:1 C#4:2 A3:1", (.7, .85))
    p.timpani.line(56, "D3:2 D3:1 D3:3 r:6 D3:2 D3:1 A2:3 r:6 Bb2:2 Bb2:1 Bb2:3 r:6 Bb2:3 Bb2:3 C3:3 C3:2 C3:1 D3:2 D3:1 D3:3 r:6 D3:2 D3:1 A2:3 r:6 Bb2:3 Bb2:3 C3:3 C3:3 A2:3 A2:3 A2:2 A2:1 A2:1 A2:1 A2:1", .74)
    p.bass_drum.drum(56, 16, "x..... ......", 1, .85)
    p.tambourine.drum(56, 16, "x.ox.o", 1, .75)

    # The wood goes quiet.
    p.gong.drum(72, .17, "o", 1, .9)
    p.pad(("violas", "violas", "cellos"), 72, 24, 50, 67, (.36, .42, .34, .5))
    p.flute.line(72, "F5:6 D5:3 Bb4:3 C5:6 A4:3 F4:2, r:1 Bb4:3 C5:3 D5:6 A4:5, r:1 r:6 G5:6 Eb5:3 Bb4:3 F5:6 D5:3 F5:3 G5:3 Eb5:3 C5:6 D5:6 C#5:5, r:1", (.6, .75, .8, .6), slur=True)
    p.harp.line(72, """Bb2:1 F3:1 Bb3:1 D4:1 F4:1 Bb4:1 r:6 A2:1 F3:1 A3:1 C4:1 F4:1 A4:1 r:6 G2:1 D3:1 G3:1 Bb3:1 D4:1 G4:1 r:6 D3:1 A3:1 D4:1 F4:1 A4:1 D5:1 r:6
        Eb2:1 Bb2:1 Eb3:1 G3:1 Bb3:1 Eb4:1 r:6 D3:1 F3:1 Bb3:1 D4:1 F4:1 Bb4:1 r:6 C3:1 G3:1 C4:1 Eb4:1 G4:1 C5:1 r:6 A2:1 E3:1 A3:1 D4:1 E4:1 A4:1 A2:1 E3:1 A3:1 C#4:1 E4:1 A4:1""", .5)
    p.horns.line(79, "D4:2 D4:1 A4:3 r:36 r:6", (.4, .45))
    p.timpani.line(73, "r:3 D3:2 D3:1 r:6 r:6 r:6 r:3 D3:2 D3:1 r:6 r:3 A2:2 A2:1", (.3, .36))
    p.solo_viola.line(88, "D4:4 F4:2 A4:6 Bb4:4 A4:1 G4:1 F4:6 G4:4 Bb4:2 D5:6 E5:3 C#5:3 A4:5, r:1", (.6, .78, .7), slur=True)
    p.basses.line(88, "D2:12 Bb1:12 G1:12 A1:12", (.35, .55), slur=True)
    p.horns.line(93, "D3:2 D3:1 G3:3 r:6 A3:2 A3:1 E4:3", (.42, .6))

    # The horns have found it.
    gallop(96, 8, (.45, .8))
    p.horns_short.line(96, "A3:2 A3:1 E4:2 A3:1 r:6 Bb3:2 Bb3:1 D4:2 Bb3:1 r:6 [Bb3 D4]:2 [Bb3 D4]:1 [D4 G4]:2 [Bb3 D4]:1 r:3 [D4 G4]:2 [D4 G4]:1 [C#4 G4]:2 [C#4 G4]:1 [E4 A4]:2 [C#4 G4]:1 [E4 A4]:2 [E4 A4]:1 [G4 C#5]:2 [G4 C#5]:1", (.55, .95))
    p.violins_trem.line(96, "E4:12 F4:12 G4:12 A4:6 C#5:6", (.35, .85))
    p.timpani_roll.line(100, "A2:23", (.35, .9))
    p.snare.drum(98, 6, "o--o--", 1, (.6, 1))
    p.swell.drum(102.6, .17, "X", 1)

    # All of them.
    p.cymbals.drum(104, .17, "X", 1)
    p.horns.line(104, TUNE, (.9, 1, .92))
    p.trombones.line(104, UNDER, (.7, .8, .74), gate=.9)
    p.violins.line(104, TUNE, (.85, .95, .85), up=12, slur=True)
    p.trumpets.line(112, "D4:2 D4:1 F4:2 D4:1 A4:3 D5:3 C5:2 G4:1 E4:2 G4:1 C5:5, r:1 Bb4:2 A4:1 G4:2 F4:1 G4:2 Bb4:1 A4:2 G4:1 A4:3 C#4:3 D4:5, r:1", (.75, .85, .75))
    p.tuba.line(104, "D2:12 C2:12 Bb1:6 C2:6 D2:6 A1:6 D2:12 C2:12 Bb1:6 G1:6 A1:6 D2:6", (.6, .7), gate=.9)
    gallop(104, 16, (.76, .8))
    p.timpani.line(104, "D3:2 D3:1 A2:3 D3:3 r:3 C3:2 C3:1 C3:3 C3:3 r:3 Bb2:3 Bb2:3 C3:3 C3:3 D3:3 A2:3 A2:3 A2:2 A2:1 D3:2 D3:1 A2:3 D3:3 r:3 C3:2 C3:1 C3:3 C3:3 r:3 Bb2:3 Bb2:3 D3:3 D3:3 A2:3 A2:3 D3:3 A2:2 A2:1", .85)
    p.bass_drum.drum(104, 16, "x..o..", 1, .9)
    p.snare.drum(104, 16, "x-ox-o", 1, .75)
    p.tambourine.drum(104, 16, "x.ox.o", 1, .85)
    p.cymbals.drum(112, .17, "x", 1)

    # Past, and away into the distance the piece begins in.
    p.horns.line(120, "[A3 D4]:2 [A3 D4]:1 [D4 A4]:3 [D4 A4]:6 [D4 F4]:2 [D4 F4]:1 [F4 Bb4]:3 [E4 G4]:6 D4:2 D4:1 A4:3 A4:6 r:6 A3:2 A3:1 A3:3", (.8, .7, .5, .36))
    gallop(120, 8, (.7, .34))
    p.violins_trem.line(120, "A5:12 Bb5:6 G5:6 A5:12 A4:6", (.5, .2))
    p.timpani.line(120, "D3:3 A2:3 D3:3 r:3 Bb2:3 r:3 C3:3 r:3 D3:3 A2:3 D3:3 r:3 D3:3 r:3", (.7, .35))
    p.bass_drum.drum(120, 4, "x..... ......", 1, (.8, .5))
    return p
