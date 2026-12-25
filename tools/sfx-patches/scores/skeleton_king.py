"""The Skeleton King: his own requiem, then his dance. The grave part and the brass later quote the Dies irae, a chant from the
thirteenth century; the organ carries the tomb, the xylophone the bones, spiccato strings everything that runs."""
from orchestra import Piece, voicing

GRAVE = "Cm G/B | Cm Ab | G Eb/Bb | Fm Cm | Cm Fm | G Gm/Bb | Ab Fm | G"
DANCE = "Cm | Cm | Fm | G7 | Cm | Ab | Ddim | G7 | Cm | Cm | Fm | Bb | Eb | Ab | G7 | Cm"
BONES = """C5:1 G4:.5 C5:.5 Eb5:1 D5:.5 C5:.5  G5:1.5 F#5:.5 G5:2  Ab5:1 G5:.5 F5:.5 C5:1 F5:1  D5:1.5 Eb5:.5 B4:2
           C5:1 G4:.5 C5:.5 Eb5:1 G5:1  C6:1.5 Bb5:.5 Ab5:2  F5:1 Ab5:.5 F5:.5 D5:1 Ab4:1  G4:1 B4:1 D5:1 F5:1
           Eb5:1 D5:.5 C5:.5 G4:1 C5:1  Eb5:1 D5:.5 Eb5:.5 G5:2  F5:1 C5:.5 F5:.5 Ab5:1 C6:1  Bb5:1 Ab5:.5 G5:.5 F5:2
           G5:1 Bb5:1 Eb5:2  C5:1 Eb5:1 Ab5:2  Ab5:1 F5:1 D5:1 B4:1  C5:3, r:1"""


def write():
    p = Piece("skeleton_king", 4, 72, [(0, 69), (7, 66), (8, 66), (8, 158), (69, 158), (71, 100), (72, 72)], seed=31,
              trim={"organ": -1, "xylophone": 1})
    p.harmony(0, GRAVE).harmony(8, "Cm | Cm | Ab | G | Cm | Cm | Fm | G7").harmony(16, DANCE)
    chant = "Cm | Gm | Cm | Ab | Bb | Gm | Fm | Cm | Cm | Fm | Cm | Ddim | Ab | Fm | G | G7"
    p.harmony(32, chant).harmony(48, "Fm | Fm | Cm | Cm | Ddim | G7 | Cm | G7").harmony(56, DANCE)

    # At the tomb: chant over a lament.
    organ = None
    for start, length, chord in p.changes(0, 8):
        organ = voicing(chord, 55, 72, 3, organ)
        for key in organ:
            p.organ.note(p.beat_of(start), length * 4 * .98, key, .62)
        p.organ_pedal.note(p.beat_of(start), length * 4 * .98, chord.above(36), .7)
        p.tuba.note(p.beat_of(start), length * 4 * .95, chord.near(36), .42, .5)
        p.basses.note(p.beat_of(start), length * 4, chord.near(36), .45, .5)
    p.trombones.line(0, "Eb4:2 D4:2 Eb4:2 C4:2 D4:2 Bb3:2 C4:2 C4:2 Eb4:1 Eb4:1 F4:1 Eb4:1 D4:1 C4:1 Bb3:1 D4:1 Eb4:2 C4:2 D4:2 B3:2", (.6, .74, .7, .9), gate=.98)
    p.horns.line(4, "G3:2 Ab3:2 G3:2 G3:2 Ab3:2 Ab3:2 B3:2 G3:2", (.5, .72))
    p.violins.line(4, "Eb5:1 Eb5:1 F5:1 Eb5:1 D5:1 C5:1 Bb4:1 D5:1 Eb5:2 C5:2 D5:2 B4:2", (.5, .85), slur=True)
    p.bells.line(0, "C4:4 r:4 G4:4 r:4 C4:4 r:4 C4:4 G4:4", (.75, .85))
    p.timpani.line(0, "C3:4 r:4 r:4 C3:2 C3:2 C3:4 r:3 D3:1 r:4 r:4", (.5, .7))
    p.timpani_roll.line(7, "G3:3.9 r:.1", (.4, .95))
    p.bass_drum.drum(0, 8, "o... ....", 1, (.8, 1))
    p.swell.drum(7.1, .25, "X", 1)
    p.gong.drum(0, .25, "x", 1, .8)

    def run(bar, bars, vel, high=False):
        """Bones underfoot: eighths in the low strings, every fourth one leaned on."""
        before = None
        for start, length, chord in p.changes(bar, bars):
            root, beat = chord.above(36), p.beat_of(start)
            third, fifth = chord.above(root + 1, 1), chord.above(root + 1, 2)
            figure = [root, root, fifth, root, third, root, fifth, third]
            v = vel[0] + (vel[1] - vel[0]) * (start - bar) / bars
            before = voicing(chord, 55, 70, 2, before)
            for i in range(round(length * 8)):
                p.cellos_short.note(beat + i / 2, .5, figure[i % 8], v + (.14 if i % 4 == 0 else 0), ring=True)
                if i % 4 == 0 or i % 8 == 6:
                    p.basses_short.note(beat + i / 2, .5, chord.above(28), v + .08, ring=True)
                if high and i % 2:
                    for k in before:
                        p.violas_short.note(beat + i / 2, .5, k, v - .08, ring=True)

    # He stands up.
    p.cymbals.drum(8, .25, "X", 1)
    run(8, 8, (.62, .72))
    p.snare.drum(8, 8, "x-.-x-o-", .5, (.6, .8))
    p.xylophone.line(9, "r:2 G5:.5 Eb5:.5 C5:1 r:4 r:2 B4:.5 D5:.5 G5:1 r:4 r:2 C6:.5 G5:.5 Eb5:1 r:2 Ab5:.5 F5:.5 C5:1 B4:.5 D5:.5 F5:.5 G5:.5 B5:.5 G5:.5 F5:.5 D5:.5", (.6, .8))
    p.trombones_short.line(8, "[C3 G3]:1 r:3 r:4 [C3 Ab3]:1 r:3 [B2 G3]:1 r:3 [C3 G3]:1 r:3 r:4 [C3 Ab3]:1 r:3 [B2 G3]:1 r:1 [B2 G3]:1 [B2 G3]:1", (.7, .85))
    p.timpani.line(8, "C3:1 r:3 r:4 C3:1 r:3 G3:1 r:3 C3:1 r:3 r:3 C3:1 F3:1 r:3 G3:1 r:1 G3:1 G3:1", .75)

    # The dance of bones.
    run(16, 16, (.62, .66), high=True)
    p.violins_short.line(16, BONES, (.76, .86, .8))
    p.xylophone.line(16, BONES, (.6, .72, .66))
    p.violins2.line(24, "G4:4 Bb4:4 Ab4:4 F4:4 G4:4 Ab4:4 F4:4 Eb4:3, r:1", (.45, .6), slur=True)
    p.bassoon_short.line(16, "C3:1 G2:1 C3:1 G2:1 " * 2 + "F2:1 C3:1 F2:1 C3:1 G2:1 D3:1 G2:1 D3:1 C3:1 G2:1 C3:1 G2:1 Ab2:1 Eb3:1 Ab2:1 Eb3:1 D3:1 Ab2:1 D3:1 F3:1 G2:1 B2:1 D3:1 G2:1", .7)
    p.horns.line(24, "[Eb3 G3]:4 [Eb3 G3]:4 [F3 Ab3]:4 [F3 Bb3]:4 [Eb3 G3]:4 [Eb3 Ab3]:4 [D3 F3]:4 [Eb3 G3]:3, r:1", (.45, .66))
    p.snare.drum(16, 16, "x-o-x-oo", .5, .62)
    p.timpani.line(16, "C3:1 r:3 r:4 F3:1 r:3 G3:1 r:2 G3:1 C3:1 r:3 r:4 D3:1 r:3 G3:1 r:1 G3:1 G3:1 " * 2, .66)
    p.bass_drum.drum(16, 16, "x... o...", 1, .75)

    # The chant, in the brass, over the running.
    p.cymbals.drum(32, 8, "x... .... .... ....", 1)
    run(32, 16, (.7, .76), high=True)
    chant_line = "Eb4:4 D4:4 Eb4:4 C4:4 D4:4 Bb3:4 C4:4 C4:4 Eb4:4 F4:4 Eb4:2 G4:2 F4:2 D4:2 Eb4:4 C4:4 D4:4 B3:4"
    p.trombones.line(32, chant_line, (.84, .92, .88, 1), gate=.98)
    p.horns.line(32, chant_line, (.8, .9, .95), gate=.98)
    p.tuba.line(32, "C2:4 G1:4 C2:4 Ab1:4 Bb1:4 G1:4 F1:4 C2:4 C2:4 F1:4 C2:4 D2:4 Ab1:4 F1:4 G1:4 G1:4", (.7, .82))
    sky = None
    for start, length, chord in p.changes(32, 16):
        sky = voicing(chord, 60, 79, 3, sky)
        for key in sky:
            p.organ.note(p.beat_of(start), 3.9, key, .6)
        p.organ_pedal.note(p.beat_of(start), 3.9, chord.above(36), .66)
        up = sorted({k for k in chord.ladder(67, 88)})[:6]
        for i in range(8):
            p.violins_short.note(p.beat_of(start) + i / 2, .5, up[[0, 1, 2, 3, 4, 3, 2, 1][i]], .7 + .12 * (i % 4 == 0), ring=True)
    p.timpani.line(32, "C3:1 r:2 C3:1 G3:1 r:3 C3:1 r:2 C3:1 C3:1 r:3 D3:1 r:3 D3:1 r:2 D3:1 F3:1 r:3 C3:1 C3:1 C3:1 C3:1 C3:1 r:2 C3:1 F3:1 r:3 C3:1 r:3 D3:1 r:2 D3:1 C3:1 r:3 F3:1 r:2 F3:1 G3:1 r:1 G3:1 r:1 G3:1 G3:1 G3:1 G3:1", .82)
    p.bass_drum.drum(32, 16, "X... x.o.", 1, .85)
    p.snare.drum(32, 16, "x-.-x-.- x-.-x-xx", .5, .75)
    p.bells.line(32, "C4:8 r:8 r:16 C4:8 r:8 r:8 G4:8", .85)

    # A breath: he bows, and the bones answer the bassoon.
    p.basses_pizz.line(48, "F1:2 C2:2 F1:2 C2:2 C2:2 G1:2 C2:2 G1:2 D2:2 Ab1:2 G1:2 D2:2 C2:2 G1:2 G1:1 A1:1 B1:1 D2:1", (.6, .75))
    p.bassoon.line(48, "C4:1.5 Bb3:.5 Ab3:1 F3:1 C3:2 F3:2 Eb3:1.5 F3:.5 G3:1 Eb3:1 C3:3, r:1 D3:1 F3:1 Ab3:1 F3:1 G3:2 B2:2 C3:3, r:1 r:4", (.66, .8, .7), slur=True)
    p.xylophone.line(49, "r:2 C6:.5 Ab5:.5 F5:.5 C5:.5 r:4 r:2 G5:.5 Eb5:.5 C5:.5 G4:.5 r:4 r:2 D5:.5 F5:.5 G5:.5 B5:.5 C6:1 G5:1 Eb5:1 C5:1", (.6, .75))
    p.violins_trem.line(52, "Ab4:4 B4:4 C5:4 D5:4", (.2, .7))
    p.bells.line(48, "C4:8 r:12 G4:8 r:4", .6)
    p.snare_roll.line(54, "C4:7.9 r:.1", (.2, .85))
    p.timpani_roll.line(55, "G3:3.9 r:.1", (.4, .95))
    p.swell.drum(54.9, .25, "X", 1)

    # Everybody dances.
    p.cymbals.drum(56, .25, "X", 1)
    p.cymbals.drum(64, .25, "X", 1)
    run(56, 14, (.76, .8), high=True)
    p.violins.line(56, BONES, (.86, .95, .9, .8), up=0, slur=True)
    p.violins_short.line(56, BONES, (.8, .9, .84))
    p.trumpets.line(64, "G4:4 Bb4:4 Ab4:4 F4:4 G4:4 Ab4:4 F4:4 Eb4:3, r:1", (.6, .74, .56), gate=.98)
    p.xylophone.line(56, BONES, (.64, .74, .5))
    p.trombones.line(56, "Eb4:4 G4:4 F4:4 D4:4 Eb4:4 C4:4 D4:4 B3:4 Eb4:4 G4:4 F4:4 D4:4 Eb4:4 C4:4 D4:4 C4:3, r:1", (.8, .9, .7), gate=.98)
    p.tuba.line(56, "C2:4 C2:4 F1:4 G1:4 C2:4 Ab1:4 D2:4 G1:4 C2:4 C2:4 F1:4 Bb1:4 Eb2:4 Ab1:4 G1:4 C2:3, r:1", (.7, .8, .6))
    sky = None
    for start, length, chord in p.changes(56, 16):
        sky = voicing(chord, 55, 74, 3, sky)
        for key in sky:
            p.organ.note(p.beat_of(start), 3.9, key, .62)
        p.organ_pedal.note(p.beat_of(start), 3.9, chord.above(36), .68)
    p.timpani.line(56, "C3:1 r:2 C3:1 C3:1 r:3 F3:1 r:3 G3:1 r:1 G3:1 G3:1 C3:1 r:3 C3:1 r:3 D3:1 r:2 D3:1 G3:1 G3:1 G3:1 G3:1 C3:1 r:2 C3:1 C3:1 r:3 F3:1 r:3 D3:1 r:1 D3:1 D3:1 C3:1 r:3 C3:1 r:3 G3:1 G3:1 G3:1 G3:1 C3:1 r:3", .85)
    p.bass_drum.drum(56, 15, "X... x.o.", 1, .9)
    p.snare.drum(56, 14, "x-oox-oo", .5, .8)
    p.bells.line(56, "C4:8 r:8 G4:8 r:8 C4:8 r:8 G4:8 C4:8", .85)
    return p
