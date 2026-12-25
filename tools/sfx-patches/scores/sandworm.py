"""The Sandworm: seven eighths to the bar, two and two and three, so the ground never comes down where it is expected. Drums roll,
cellos and basses circle a half step round E, and the brass climb out of it a note at a time."""
from orchestra import Piece

HUNT = "Em | Em | F/E | Em | Em | Em | F/E | Em | G | G | F | F | Am | F | B7 | B7"
THEME = """E4:4 F4:1 G4:2  B4:4 A4:3  A4:4 G4:1 F4:2  E4:7,  E4:4 G4:1 B4:2  E5:4 D5:3  C5:4 A4:1 F4:2  E4:6, r:1
           D5:4 B4:1 G4:2  B4:4 D5:3  C5:4 A4:1 F4:2  A4:4 C5:3  E5:4 D5:1 C5:2  C5:4 F5:3  D#5:4 B4:3  F#4:4 B4:2, r:1"""


def write():
    p = Piece("sandworm", 7, 80, [(0, 258), (36, 266), (46, 266), (48, 236), (60, 246), (62, 268), (77, 268), (80, 258)], seed=71,
              trim={"toms_low": 2, "toms_high": 1, "cellos_short": 1})
    p.harmony(0, " | ".join(["Em"] * 8)).harmony(8, HUNT)
    p.harmony(24, "Em | Em | F | F | G | G | Am | Am | Bb | Bb | Am | Am | F | F | B7 | B7 | Em | F | G | Am | Bb | Bb | B7 | B7")
    p.harmony(48, "Em | Em | Em | Em | C/E | C/E | F/E | F/E | Em | Em | Am/E | Am/E | B7 | B7 | B7 | B7").harmony(64, HUNT)

    def coil(bar, bars, vel, thin=False):
        """Two, two, three: the low strings turning round their root."""
        for start, length, chord in p.changes(bar, bars):
            beat, low = p.beat_of(start), chord.above(36)
            v = vel[0] + (vel[1] - vel[0]) * (start - bar) / bars
            third, fifth = chord.above(low, 1), chord.above(low, 2)
            near = low + 1 if chord.bass in (4, 11) else low + 2
            for i, key in enumerate([low, low, fifth, low, low, near, third]):
                lean = i in (0, 2, 4)
                if not thin or lean:
                    p.cellos_short.note(beat + i, 1, key, v + (.15 if lean else -.03), ring=True)
                if lean:
                    p.basses_short.note(beat + i, 1, chord.above(28), v + .12, ring=True)

    def roll(bar, bars, vel):
        """Drums under the sand: one keeps the seven, two answer across it."""
        p.toms_low.drum(bar, bars, "x-x-x-o x-x-xoo", 1, vel)
        p.toms_high.drum(bar, bars, ".o.o.x. .o.o.xx .o.o.x. oo.o.xx", 1, vel)
        p.bass_drum.drum(bar, bars, "X...x.. X.x.x..", 1, vel)
        p.frame_drum.drum(bar, bars, "x.x.x..", 1, vel)

    # The dunes begin to move.
    p.gong.drum(0, .2, "o", 1)
    p.bass_drum.drum(0, 4, "x...... x...o..", 1, (.6, .85))
    p.toms_low.drum(1, 3, "o-o-o--", 1, (.5, .9))
    p.cellos_trem.line(0, "E3:14 F3:7 E3:7", (.2, .45))
    p.basses.line(0, "E2:14 F2:7 E2:7", (.35, .55))
    coil(4, 4, (.48, .64))
    roll(4, 4, (.66, .85))
    p.trombones.line(6, "E3:7 [E3 B3]:6, r:1", (.35, .7))
    p.swell.drum(6.8, .15, "X", 1, .8)

    # What circles.
    coil(8, 16, (.62, .7))
    roll(8, 16, .8)
    p.cellos.line(8, THEME, (.76, .85, .8, .92), slur=True, up=-12)
    p.violas.line(8, THEME, (.66, .78, .74, .9), slur=True)
    p.horns.line(16, "[G3 B3]:7 [G3 D4]:7 [A3 C4]:7 [A3 C4]:7 [A3 E4]:7 [A3 F4]:7 [B3 D#4]:7 [A3 D#4]:6, r:1", (.5, .74), gate=.98)
    p.violins_trem.line(16, "B4:7 D5:7 C5:7 C5:7 E5:7 F5:7 F#5:7 A5:6, r:1", (.25, .65))
    p.timpani.line(8, "E3:4 E3:3 r:7 E3:4 B2:3 E3:2 E3:2 E3:3 " * 2 + "D3:4 D3:3 r:7 C3:4 C3:3 r:7 E3:4 E3:3 C3:4 C3:3 B2:2 B2:2 B2:3 B2:1 B2:1 B2:1 B2:1 B2:1 B2:1 B2:1", .7)

    # It rises, a step at a time.
    p.cymbals.drum(24, .15, "X", 1)
    coil(24, 24, (.68, .8))
    roll(24, 24, (.86, .98))
    p.trombones.line(24, "E3:7 G3:4 B3:3 F3:7 A3:4 C4:3 G3:7 B3:4 D4:3 A3:7 C4:4 E4:3 Bb3:7 D4:4 F4:3 E4:7 C4:4 A3:3 A3:7 C4:4 F4:3 F#4:7 D#4:4 B3:2, r:1", (.72, .82, .95, .85), gate=.98)
    p.horns.line(24, "r:7 B3:4 E4:3 r:7 C4:4 F4:3 r:7 D4:4 G4:3 r:7 E4:4 A4:3 r:7 F4:4 Bb4:3 A4:7 E4:4 C4:3 C4:7 F4:4 A4:3 B4:7 A4:4 F#4:2, r:1", (.7, .84, .98, .9), gate=.98)
    p.tuba.line(24, "E2:7 E2:7 F2:7 F2:7 G2:7 G2:7 A2:7 A2:7 Bb2:7 Bb2:7 A2:7 A2:7 F2:7 F2:7 B1:7 B1:6, r:1", (.6, .8), gate=.96)
    p.violins.line(32, "Bb4:4 D5:3 F5:7 E5:4 C5:3 A4:7 C5:4 F5:3 A5:7 B5:4 A5:3 F#5:4 D#5:2, r:1", (.7, .92), slur=True)
    p.trumpets.line(40, "E5:4 B4:3 F5:4 C5:3 G5:4 D5:3 A5:4 E5:3 Bb5:7 F5:4 D5:3 D#5:7 F#5:4 B5:2, r:1", (.76, .98), gate=.98)
    p.horns.line(40, "[E4 G4]:7 [F4 A4]:7 [D4 G4]:7 [E4 A4]:7 [D4 F4]:7 [F4 Bb4]:7 [D#4 F#4]:7 [D#4 A4]:6, r:1", (.8, .98), gate=.98)
    p.trombones.line(40, "[E3 B3]:7 [F3 C4]:7 [G3 B3]:7 [A3 C4]:7 [Bb3 D4]:7 [Bb3 D4]:7 [B2 F#3]:7 [B2 A3]:6, r:1", (.8, .95), gate=.98)
    p.tuba.line(40, "E2:7 F2:7 G2:7 A2:7 Bb2:7 Bb1:7 B1:7 B1:6, r:1", (.75, .85))
    p.violins.line(40, "B5:4 E5:3 C6:4 F5:3 D6:4 G5:3 C6:4 A5:3 D6:7 F6:4 D6:3 B5:7 A5:4 F#5:2, r:1", (.78, 1), slur=True)
    p.timpani.line(24, "E3:2 E3:2 E3:3 r:7 C3:2 C3:2 C3:3 r:7 D3:2 D3:2 D3:3 r:7 E3:2 E3:2 E3:3 r:7 D3:2 D3:2 D3:3 r:7 E3:2 E3:2 E3:3 r:7 C3:2 C3:2 C3:3 r:7 B2:2 B2:2 B2:3 B2:1 B2:1 B2:1 B2:1 B2:1 B2:1 B2:1", .8)
    p.timpani.line(40, "E3:4 E3:3 C3:4 C3:3 D3:4 D3:3 E3:4 E3:3 D3:2 D3:2 D3:3 D3:2 D3:2 D3:3 B2:2 B2:2 B2:3", .88)
    p.timpani_roll.line(47, "B2:6.8 r:.2", (.5, .95))
    p.cymbals.drum(40, .15, "X", 1)
    p.swell.drum(38.8, .15, "X", 1, .9)

    # It goes under; count the bars until it comes back.
    p.gong.drum(48, .15, "X", 1, .9)
    p.basses.line(48, "E2:28 E2:28 E2:28 B1:27, r:1", (.4, .34, .4, .7))
    p.bass_drum.drum(48, 12, "o...... ....-..", 1)
    p.toms_low.drum(50, 10, "....... ..-.o--", 1, .9)
    p.solo_viola.line(49, "r:4 B4:3 A4:4 G4:1 F4:2 E4:6, r:1 r:4 E4:1 G4:2 C5:7 C5:4 A4:3 A4:4 F4:3 E4:6, r:1 r:4 E4:1 G4:2 E5:7 C5:4 B4:1 A4:2 A4:7 F#4:7 B4:6, r:1", (.55, .72, .78, .7), slur=True)
    p.pad(("violas", "violas", "cellos"), 50, 14, 50, 67, (.24, .4, .36, .68))
    p.harp.line(48, "E2:1 B2:1 E3:1 G3:1 B3:1 E4:1 G4:1 r:21 C3:1 G3:1 C4:1 E4:1 G4:1 C5:1 E5:1 r:7 F2:1 C3:1 F3:1 A3:1 C4:1 F4:1 A4:1 r:7 E2:1 B2:1 E3:1 G3:1 B3:1 E4:1 G4:1 r:7 A2:1 E3:1 A3:1 C4:1 E4:1 A4:1 C5:1", .48)
    coil(58, 6, (.3, .76), thin=True)
    p.toms_low.drum(60, 4, "o-o-o-o x-x-x-x xoxoxox xxxxxXX", 1, (.6, 1))
    p.trombones.line(60, "B2:7 [B2 F#3]:7 [B2 A3]:7 [D#3 B3]:6, r:1", (.35, .95))
    p.horns.line(61, "D#3:7 [F#3 A3]:7 [A3 D#4]:6, r:1", (.45, .95))
    p.violins_trem.line(60, "F#4:7 A4:7 B4:7 D#5:7", (.25, .9))
    p.timpani_roll.line(62, "B2:13.8 r:.2", (.35, .95))
    p.swell.drum(62.7, .15, "X", 1)

    # It breaks the surface.
    p.cymbals.drum(64, .15, "X", 1)
    p.cymbals.drum(72, .15, "X", 1)
    coil(64, 16, (.82, .68))
    roll(64, 15, .98)
    p.horns.line(64, THEME, (.92, 1, .95, 1, .8), gate=.98)
    p.violins.line(64, THEME, (.84, .95, .9, 1, .7), slur=True, up=12)
    p.violas.line(64, THEME, (.8, .9, .7), slur=True)
    p.trumpets.line(72, THEME.split("\n")[1], (.74, .9, .78), gate=.98)
    p.trombones.line(64, "[E3 B3]:7 [E3 B3]:7 [F3 C4]:7 [E3 B3]:7 [E3 B3]:7 [E3 B3]:7 [F3 C4]:7 [E3 B3]:7 [G3 D4]:7 [G3 D4]:7 [F3 C4]:7 [F3 C4]:7 [A3 E4]:7 [F3 C4]:7 [B2 F#3]:7 [B2 A3]:6, r:1", (.78, .88, .6), gate=.98)
    p.tuba.line(64, "E2:7 E2:7 E2:7 E2:7 E2:7 E2:7 E2:7 E2:7 G2:7 G2:7 F2:7 F2:7 A2:7 F2:7 B1:7 B1:6, r:1", (.72, .82, .6))
    p.timpani.line(64, "E3:4 E3:3 E3:2 E3:2 E3:3 E3:4 B2:3 E3:2 E3:2 E3:3 " * 2 + "D3:4 D3:3 D3:2 D3:2 D3:3 C3:4 C3:3 C3:2 C3:2 C3:3 E3:4 E3:3 C3:4 C3:3 B2:2 B2:2 B2:3 B2:4 B2:3", .88)
    return p
