"""The Pharaoh: a court procession in D hijaz (D E flat F sharp G A B flat C). A cor anglais sings over a maqsum on goblet and
frame drums, plucked strings answer it; the brass carry him past; a flute is left alone in the hall before all return."""
from orchestra import Piece

A = "D5 | D5 | Eb | D | Cm | Cm | Eb | D | Gm | Gm | D | D | Cm | Eb | D | D"
SONG = """D4:1.5 Eb4:.5 F#4:1 G4:1  A4:3 Bb4:.5 A4:.5  G4:1 Bb4:.5 A4:.5 G4:1 Eb4:1  F#4:3, r:1
          G4:1 Eb4:.5 G4:.5 C5:1.5 Bb4:.5  A4:.5 G4:.5 Eb4:1 G4:2,  Bb4:1 G4:1 Eb4:.5 G4:.5 F#4:.5 Eb4:.5  D4:3, r:1
          D5:1.5 C5:.5 Bb4:1 A4:1  Bb4:.5 A4:.5 G4:1 Bb4:2,  A4:1.5 Bb4:.5 C5:.5 Bb4:.5 A4:1  F#4:2 A4:2,
          G4:1 C5:1 Eb5:1 D5:.5 C5:.5  Bb4:1.5 A4:.5 G4:1 Eb4:1  F#4:1 Eb4:.5 F#4:.5 G4:.5 F#4:.5 Eb4:1  D4:3, r:1"""
MARCH = """G4:3 A4:.5 Bb4:.5  D5:4  C5:3 Bb4:.5 A4:.5  G4:2 Eb5:2  Eb5:3 D5:.5 C5:.5  Bb4:2 G4:2  A4:3 G4:.5 A4:.5  F#4:3, r:1
           G4:3 A4:.5 Bb4:.5  D5:2 G5:2  Eb5:3 D5:.5 C5:.5  C5:2 G4:2  Bb4:1 C5:1 D5:1 Eb5:1  G5:3 Eb5:1  D5:4  A4:2 F#5:2"""


def write():
    p = Piece("pharaoh", 4, 64, [(0, 104), (8, 107), (38, 107), (40, 98), (47, 98), (48, 109), (62, 109), (64, 103)], seed=47,
              trim={"oboe": 2, "zither": 1, "flute": 3, "finger_cymbals": -2})
    p.harmony(0, " | ".join(["D5"] * 8)).harmony(8, A)
    march = "Gm | Gm | Cm | Cm | Eb | Eb | D | D | Gm | Gm | Cm | Cm | Eb | Eb | D | D7"
    p.harmony(24, march).harmony(40, "D5 | D5 | Gm/D | D5 | Cm/D | Eb/D | D5 | D7").harmony(48, A)

    def maqsum(bar, bars, vel, big=False):
        """dum tek . tek dum . tek . with the small strokes between, a new fill every fourth bar."""
        for at in range(bar, bar + bars, 4):
            n = min(4, bar + bars - at)
            p.darbuka_dum.drum(at, n, "X...x...", .5, vel)
            p.darbuka_tek.drum(at, n - 1, ".x.x..x.", .5, vel)
            p.darbuka_ka.drum(at, n - 1, "..--.-..--..-.--", .25, vel)
            p.darbuka_tek.drum(at + n - 1, 1, ".. x. .. x. .. x. xo xo", .25, vel)
            p.frame_drum.drum(at, n, "X...x...", .5, vel * .95)
            p.frame_drum_high.drum(at, n, "...o..o.", .5, vel)
            p.tambourine.drum(at, n, "..o...o.", .5, vel)
            p.tambourine_shake.drum(at, n, "o-o-o-o-", .5, vel)
            if big:
                p.bass_drum.drum(at, n, "X...x...", .5, vel * .9)
                p.toms_low.drum(at, n, "...o..xo", .5, vel * .9)

    def strings(bar, bars, vel, name="zither", low=62):
        """The plucked figure under the song: the scale turning round the chord's own notes."""
        for start, length, chord in p.changes(bar, bars):
            root, beat = chord.above(low - 12, 0), p.beat_of(start)
            fifth, top = chord.above(root + 1, -1 if len(chord.tones) == 2 else 2), root + 12
            figure = [root, fifth, top, fifth, root, top, fifth, top]
            for i in range(round(length * 8)):
                getattr(p, name).note(beat + i / 2, .5, figure[i % 8], vel + (.12 if i % 4 == 0 else 0), ring=True)

    def drone(bar, bars, vel):
        for start, length, chord in p.changes(bar, bars):
            p.basses.note(p.beat_of(start), length * 4, chord.above(33), vel)
            p.cellos.note(p.beat_of(start), length * 4, chord.above(38), vel - .05)
            p.cellos.note(p.beat_of(start), length * 4, chord.above(45, -1 if len(chord.tones) == 2 else 2), vel - .1)

    # The doors open.
    p.gong.drum(0, .25, "o", 1)
    drone(0, 8, .42)
    p.harp.line(0, "D2:.5 A2:.5 D3:.5 F#3:.5 A3:.5 D4:.5 F#4:.5 A4:.5  r:4  D2:.5 A2:.5 D3:.5 Eb3:.5 F#3:.5 G3:.5 A3:.5 Bb3:.5 C4:.5 D4:.5 Eb4:.5 F#4:.5 G4:.5 A4:.5 Bb4:.5 C5:.5  D5:4", (.45, .65))
    p.zither.line(2, "r:4 r:2 D5:.25 C5:.25 Bb4:.25 A4:.25 G4:.25 F#4:.25 Eb4:.25 D4:.25", (.6, .7))
    strings(4, 4, .46)
    p.frame_drum.drum(2, 2, "x... o...", .5, (.7, .9))
    maqsum(4, 4, .8)
    p.oboe.line(6, "r:2 A4:1 Bb4:.5 A4:.5 G4:.5 F#4:.5 Eb4:1 F#4:1.5, r:.5", (.4, .55), slur=True)

    # The song.
    maqsum(8, 16, .86)
    drone(8, 16, .45)
    strings(8, 16, .44)
    p.oboe.line(8, SONG, (.6, .74, .68, .82, .66), slur=True)
    p.harp.line(11, "r:2 D4:.5 F#4:.5 A4:.5 D5:.5  r:12  r:2 D5:.5 A4:.5 F#4:.5 D4:.5", .55)
    p.violas.line(16, "Bb3:2 A3:2 Bb3:4 A3:4 F#3:4 G3:4 G3:4 A3:4 F#3:3, r:1", (.4, .55), slur=True)
    p.finger_cymbals.drum(8, 16, "x....... ........ ....x... ........", .5)

    # He is carried past.
    p.cymbals.drum(24, .25, "x", 1)
    maqsum(24, 16, .96, big=True)
    strings(24, 16, .5)
    drone(24, 16, .6)
    p.horns.line(24, MARCH, (.76, .88, .82, .95), up=-12, gate=.98)
    p.trombones.line(24, "D3:4 G3:4 Eb3:4 Eb3:4 G3:4 G3:4 F#3:4 D3:3, r:1 D3:4 G3:4 G3:4 Eb3:4 G3:4 Bb3:4 A3:4 F#3:2 C4:2", (.6, .78), gate=.98)
    p.tuba.line(24, "G1:4 G1:4 C2:4 C2:4 Eb2:4 Eb2:4 D2:4 D2:3, r:1 G1:4 G1:4 C2:4 C2:4 Eb2:4 Eb2:4 D2:4 D2:3, r:1", (.6, .72))
    p.trumpets.line(32, MARCH.split("\n")[1], (.62, .8, .85), gate=.98)
    p.violins.line(24, """G5:.5 A5:.5 Bb5:.5 A5:.5 G5:2 r:4 G5:.5 F#5:.5 G5:.5 A5:.5 G5:2 r:4 Bb5:.5 A5:.5 G5:.5 F#5:.5 Eb5:2 r:4 F#5:.5 G5:.5 A5:.5 Bb5:.5 A5:2 r:4""", (.55, .66), slur=True)
    p.violins.line(32, MARCH.split("\n")[1], (.7, .85, .92), slur=True)
    p.violas.line(24, "D4:4 D4:4 C4:4 C4:4 Bb3:4 Bb3:4 A3:4 A3:4 D4:4 D4:4 C4:4 Eb4:4 Eb4:4 Eb4:4 D4:4 C4:4", (.5, .68))
    p.timpani.line(24, "D3:2 r:1 D3:1 r:4 C3:2 r:1 C3:1 r:4 Eb3:2 r:1 Eb3:1 r:4 D3:2 A2:1 D3:1 D3:1 A2:1 A2:1 A2:1 " * 2, .72)
    p.timpani_roll.line(39, "D3:3.8 r:.2", (.35, .85))
    p.swell.drum(38.9, .25, "X", 1, .9)

    # The hall when he has gone.
    p.gong.drum(40, .25, "x", 1, .85)
    drone(40, 8, .36)
    p.flute.line(40, """r:1 A5:2 Bb5:.5 A5:.5  G5:.5 F#5:.5 Eb5:.5 F#5:.5 D5:2,  r:1 D5:.5 G5:.5 Bb5:1.5 A5:.5  A5:3, r:1
        C6:1.5 Bb5:.5 G5:1 Eb5:1  G5:1 Bb5:.5 G5:.5 Eb5:2  F#5:.5 Eb5:.5 F#5:.5 G5:.5 A5:2  D5:3, r:1""", (.6, .74, .8, .6), slur=True)
    p.harp.line(41, "r:2 D3:.5 A3:.5 D4:.5 F#4:.5 A4:4 r:2 D3:.5 G3:.5 Bb3:.5 D4:.5 r:2 A3:.5 D4:.5 F#4:.5 A4:.5 r:2 C4:.5 Eb4:.5 G4:.5 C5:.5 r:2 Eb4:.5 G4:.5 Bb4:.5 Eb5:.5", .48)
    p.zither_trem.line(44, "Eb4:4 G4:4 F#4:4 A4:4", (.3, .7))
    p.finger_cymbals.drum(40, 6, "x... .... .... ....", 1)
    p.frame_drum.drum(40, 6, "o....... ....-...", .5)
    p.frame_drum.drum(46, 2, "o.o. o.o. xoxo xxxx", .5, (.6, 1))
    p.toms_low.drum(47, 1, "xoxo xxXX", .5, (.7, 1))
    p.snare_roll.line(47, "C4:3.9 r:.1", (.3, .7))
    p.swell.drum(46.9, .25, "X", 1, .9)

    # All of them, the song in the strings.
    p.cymbals.drum(48, .25, "X", 1)
    maqsum(48, 14, 1.0, big=True)
    strings(48, 16, .5)
    drone(48, 16, .6)
    p.violins.line(48, SONG, (.8, .9, .86, .95, .6), slur=True, up=12)
    p.oboe.line(48, SONG, (.76, .88, .84, .6), slur=True)
    p.horns.line(48, "[D3 A3]:4 [D3 A3]:4 [Eb3 Bb3]:4 [D3 A3]:4 [C3 G3]:4 [C3 G3]:4 [Eb3 Bb3]:4 [D3 A3]:4 [D3 Bb3]:4 [D3 Bb3]:4 [D3 A3]:4 [F#3 A3]:4 [C3 G3]:4 [Eb3 Bb3]:4 [D3 A3]:4 [D3 A3]:3, r:1", (.6, .74, .7, .4), gate=.98)
    p.trombones_short.line(48, ("[D3 A3]:1.5 [D3 A3]:.5 r:2 " * 2 + "[Eb3 Bb3]:1.5 [Eb3 Bb3]:.5 r:2 [D3 A3]:1.5 [D3 A3]:.5 r:2 " + "[C3 G3]:1.5 [C3 G3]:.5 r:2 " * 2 + "[Eb3 Bb3]:1.5 [Eb3 Bb3]:.5 r:2 [D3 A3]:1.5 [D3 A3]:.5 r:2"), .74)
    p.trumpets.line(56, "D4:4 G4:4 F#4:4 A4:4 G4:4 Bb4:4 A4:3, r:5", (.5, .7, .5))
    p.tuba.line(48, "D2:4 D2:4 Eb2:4 D2:4 C2:4 C2:4 Eb2:4 D2:4 G1:4 G1:4 D2:4 D2:4 C2:4 Eb2:4 D2:4 D2:3, r:1", (.6, .72, .45))
    p.timpani.line(48, "D3:2 r:1 D3:1 r:4 Eb3:2 r:1 Eb3:1 D3:2 A2:1 D3:1 C3:2 r:1 C3:1 r:4 Eb3:2 r:1 Eb3:1 D3:1 A2:1 A2:1 A2:1 D3:2 r:1 D3:1 r:4 D3:2 r:1 A2:1 D3:2 A2:2 C3:2 r:1 C3:1 Eb3:2 r:2 D3:2 r:2", .76)
    p.harp.line(62, "D2:.5 A2:.5 D3:.5 F#3:.5 A3:.5 D4:.5 F#4:.5 A4:.5 D5:2 A4:1 F#4:1", (.6, .5))
    p.frame_drum.drum(62, 2, "x... o...", .5, (.8, .6))
    return p
