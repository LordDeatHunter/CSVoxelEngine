"""Old Bloom: a heavy, slightly rotten waltz in D minor. A solo viola remembers a tune whose G sharp and E flat pull it sour;
the strings remember it in flower; the bass clarinet digs under it; then the whole orchestra dances it."""
from orchestra import Piece

A = "Dm | Dm | Gm | Dm | Eb | Eb | A7 | A7 | Dm | D7/F# | Gm | Gm | Eb | A7 | Dm | Dm"
TUNE = """D4:2 F4:1  A4:2 G#4:1  Bb4:1.5 A4:.5 G4:1  F4:2, r:1  G4:2 Bb4:1  Eb5:1.5 D5:.5 Bb4:1  C#5:2 A4:1  E4:2, r:1
          D4:2 F4:1  A4:1.5 C5:.5 Eb5:1  D5:2 Bb4:1  G4:1 A4:1 Bb4:1  Bb4:1.5 A4:.5 G4:1  E4:1 F4:1 C#4:1  D4:3  D4:2, r:1"""


def write():
    p = Piece("old_bloom", 3, 72, [(0, 100), (8, 104), (38, 104), (40, 96), (52, 100), (56, 108), (68, 108), (72, 98)], seed=11,
              trim={"solo_viola": 2, "harp": 1, "horns": -1})
    p.harmony(0, "Dm | Dm | Gm/D | Dm | Eb/D | Dm | A7 | A7").harmony(8, A)
    p.harmony(24, "Bb | F/A | Gm | Dm | Bb | F | C | A7 | Bb | F/A | Gm | D7/F# | Gm | Eb | Asus4 | A7")
    p.harmony(40, "Gm | Gm | Dm/F | Dm/F | Edim | A7 | Dm | Dm | Gm | Gm | Eb | Eb | C#dim7 | C#dim7 | A7 | A7").harmony(56, A)

    def waltz(bar, bars, vel, bass=("basses_pizz",), chords=("violas_short", "cellos_short"), low=38):
        """One low, two lifted: the second beat leans, the third is let fall."""
        before = None
        for start, length, chord in p.changes(bar, bars):
            n = round(length * p.meter)
            v = vel[0] + (vel[1] - vel[0]) * (start - bar) / bars
            for name in bass:
                part = getattr(p, name)
                key = chord.near(low)
                # Every other bar goes to the fifth, unless the bass is asked for by name.
                if chord.bass == chord.tones[0] and int(start) % 2 and not name.startswith("tuba"):
                    key = chord.near(low - 3, 2)
                part.note(p.beat_of(start), n * .55, key, v + .12, v, ring="pizz" in name)
            before = keys = None if not chords else _voices(chord, before)
            for beat in (1, 2):
                for i, key in enumerate(keys or []):
                    name = chords[0] if i else chords[-1]
                    getattr(p, name).note(p.beat_of(start) + beat, .5, key, v - (.02 if beat == 1 else .1), ring=True)

    def _voices(chord, before):
        from orchestra import voicing
        return voicing(chord, 53, 70, 3, before)

    # The bed: something large breathes under the leaves.
    waltz(0, 8, (.34, .5))
    p.bassoon.line(0, "D2:6 D2:6 D2:6 A2:5, r:1", (.35, .55), slur=True)
    p.harp.line(0, "r:3 r:1 A4:1 D5:1 r:3 r:1 A4:1 F5:1 r:3 r:1 Bb4:1 G5:1 r:3 C#5:1 E5:1 G5:1", (.35, .5))
    p.gong.drum(0, 1, "o..", 1)

    # The tune, alone.
    waltz(8, 16, (.42, .5))
    p.solo_viola.line(8, TUNE, (.5, .68, .6, .74, .8, .62, .5), slur=True)
    p.bassoon.line(12, "G2:6 A2:5, r:1 r:3 r:3 r:3 r:3 G2:3 A2:3 D2:6", (.4, .5), slur=True)
    p.harp.line(16, "r:1 D4:1 F4:1  r:1 A4:1 C5:1  r:1 Bb4:1 D5:1  r:1 G4:1 D5:1  r:1 G4:1 Bb4:1  r:1 G4:1 C#5:1  D3:.5 A3:.5 D4:.5 F4:.5 A4:.5 D5:.5  F5:3", (.4, .55))
    p.pad(("violas", "cellos"), 16, 8, 50, 66, (.25, .42))

    # In flower.
    waltz(24, 16, (.5, .6), chords=("violas_short",))
    p.violins.line(24, """F5:2 D5:1  C5:2 A4:1  Bb4:1 C5:1 D5:1  A4:3,  F5:2 G5:1  A5:2 F5:1  G5:1.5 F5:.5 E5:1  E5:2 C#5:1
        D5:1 F5:1 Bb5:1  A5:2 F5:1  G5:1 F5:1 D5:1  F#5:2 A5:1  Bb5:2 A5:.5 G5:.5  G5:2 Eb5:1  D5:3  C#5:2, r:1""", (.52, .62, .7, .8, .72), slur=True)
    p.cellos.line(24, """D4:3 C4:3 Bb3:2 D4:1 F4:2 E4:1 D4:3 C4:2 F4:1 E4:3 G4:2 E4:1
        F4:3 C4:3 D4:2 Bb3:1 C4:2 A3:1 D4:3 Eb4:2 G4:1 E4:3 G4:2 E4:1""", (.5, .6, .72, .66), slur=True)
    p.horns.line(32, "Bb3:3 C4:3 D4:3 D4:3 D4:2 D4:1 Eb4:3 D4:3 C#4:2, r:1", (.45, .66, .55), slur=True)
    p.basses.line(32, "Bb1:3 A1:3 G1:3 F#1:3 G1:3 Eb2:3 A1:6", (.45, .6), slur=True)
    p.harp.line(24, "Bb2:.5 F3:.5 Bb3:.5 D4:.5 F4:.5 Bb4:.5  A2:.5 F3:.5 A3:.5 C4:.5 F4:.5 A4:.5  G2:.5 D3:.5 G3:.5 Bb3:.5 D4:.5 G4:.5  D3:.5 A3:.5 D4:.5 F4:.5 A4:.5 D5:.5", .5)
    p.harp.line(28, "Bb2:.5 F3:.5 Bb3:.5 D4:.5 F4:.5 Bb4:.5  F2:.5 C3:.5 F3:.5 A3:.5 C4:.5 F4:.5  C3:.5 G3:.5 C4:.5 E4:.5 G4:.5 C5:.5  A2:.5 E3:.5 G3:.5 C#4:.5 E4:.5 G4:.5", .52)
    p.timpani.line(37, "r:3 A2:1 A2:1 A2:1 A2:1 r:2", (.4, .5))

    # Under the roots.
    p.bass_clarinet.line(40, "G3:1 A3:1 Bb3:1 D3:2, r:1 A3:1 G3:1 F3:1 D3:2, r:1 G3:1 F3:1 E3:1 C#3:2, r:1 D3:1 E3:1 F3:1 A3:2, r:1", (.6, .72, .6, .74), slur=True)
    p.violins_trem.line(40, "D5:6 D5:6 E5:3 C#5:3 D5:6 D5:6 Eb5:6", (.2, .3, .36))
    p.violas.line(40, "Bb3:6 A3:6 Bb3:3 A3:3 A3:6", (.3, .4), slur=True)
    p.basses_pizz.line(40, "G1:3 D2:3 F1:3 A1:3 E1:3 A1:3 D2:3 A1:3 G1:3 D2:3 Eb2:3 Bb1:3", (.5, .6))
    p.harp.line(41, "r:1 G4:.5 Bb4:.5 D5:1 r:3 r:1 F4:.5 A4:.5 D5:1 r:3 r:1 C#4:.5 E4:.5 G4:1 r:3 r:1 F4:.5 A4:.5 D5:1", .45)
    p.oboe.line(48, "Bb4:1 C5:1 D5:1 G5:2 F5:1 Eb5:1 F5:1 G5:1 Bb5:2, r:1", (.5, .72), slur=True)
    p.cellos.line(48, "G2:3 Bb2:3 G2:3 Eb2:3 E2:3 G2:3 A2:3 C#3:2, r:1", (.45, .8), slur=True)
    p.violas_short.line(52, "C#4:.5 E4:.5 G4:.5 Bb4:.5 G4:.5 E4:.5 " * 2 + "C#4:.5 E4:.5 G4:.5 A4:.5 G4:.5 E4:.5 " * 2, (.45, .85))
    p.violins_short.line(53, "Bb4:.5 C#5:.5 E5:.5 G5:.5 E5:.5 C#5:.5 A4:.5 C#5:.5 E5:.5 G5:.5 E5:.5 C#5:.5 A4:.5 C#5:.5 E5:.5 G5:.5 A5:.5 C#6:.5", (.5, .9))
    p.horns.line(52, "E4:3 G4:3 A4:3 C#5:2, r:1", (.45, .85), slur=True)
    p.timpani_roll.line(54, "A2:5.8 r:.2", (.35, .85))
    p.swell.drum(54.75, 1, "X..", 1, .85)

    # The dance.
    waltz(56, 14, (.72, .62), bass=("tuba", "basses"), chords=("violas_short", "cellos_short"))
    p.violins.line(56, TUNE, (.8, .9, .84, .95, .9, .7, .5), slur=True, up=12)
    p.solo_viola.line(56, TUNE, (.7, .8, .85, .6), slur=True)
    p.trumpets.line(64, "D4:2 F4:1 A4:1.5 C5:.5 Eb5:1 D5:2 Bb4:1 G4:2, r:1", (.5, .66, .5), slur=True)
    p.horns.line(56, "A3:3 F4:3 D4:3 A3:3 Bb3:3 G4:3 E4:3 C#4:3 A3:3 F#4:3 G4:3 D4:3 Eb4:3 C#4:3 A3:5, r:1", (.62, .72, .74, .5), slur=True)
    p.trombones.line(56, "r:1 [A3 D3]:1' [A3 D3]:1' " * 2 + "r:1 [Bb3 D3]:1' [Bb3 D3]:1' r:1 [A3 D3]:1' [A3 D3]:1' " + "r:1 [G3 Eb3]:1' [G3 Eb3]:1' " * 2 + "r:1 [G3 C#3]:1' [G3 C#3]:1' " * 2, (.5, .6))
    p.timpani.line(56, "D3:1 r:2 A2:1 r:2 D3:1 r:2 A2:1 r:1 A2:1 r:6 A2:1 r:2 A2:1 r:1 A2:1 D3:1 r:2 A2:1 r:2 D3:1 r:2 A2:1 r:1 A2:1 r:6 A2:1 r:1 A2:.5 A2:.5 D3:1 r:2", (.75, .7, .45))
    p.bass_drum.drum(56, 13, "x..", 1, .8)
    p.cymbals.drum(56, 1, "x..", 1)
    p.ride.drum(64, 1, "x..", 1)
    p.harp.line(69, "A2:.5 E3:.5 A3:.5 C#4:.5 E4:.5 G4:.5 D5:1 A4:1 F4:1 D4:1 A3:1 r:1", (.6, .45))
    p.gong.drum(56, 1, "x..", 1, .8)
    return p
