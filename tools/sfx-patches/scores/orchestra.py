"""What a score is written with: a piece (tempo, bars, harmony), its parts, and the players' small liberties.

A part is one layer of the sfxer patch, played by a recorded instrument (sfxer's instruments/ folder). Lines are text:
"D4:1.5 E4:.5 r:1 [D3 A3]:2" is note:beats, r a rest, [..] a chord; a note may end in ' (short), > (accent) or
, (a breath after it). Velocities are 0 to 1, one number or a shape spread evenly over the line, and a long note swells or
fades along it. Everything random comes from the piece's seed, so a score always writes the same patch.
"""
import bisect
import itertools
import json
import os
import random
import re

STEPS = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}
CHORDS = {
    "": (0, 4, 7), "m": (0, 3, 7), "7": (0, 4, 7, 10), "m7": (0, 3, 7, 10), "maj7": (0, 4, 7, 11), "dim": (0, 3, 6),
    "dim7": (0, 3, 6, 9), "aug": (0, 4, 8), "sus4": (0, 5, 7), "sus2": (0, 2, 7), "m6": (0, 3, 7, 9), "5": (0, 7),
    "7b9": (0, 4, 7, 10, 13), "m7b5": (0, 3, 6, 10), "madd9": (0, 3, 7, 14), "add9": (0, 4, 7, 14),
}


def midi(name):
    step, accidental, octave = re.fullmatch(r"([A-G])([#b]*)(-?\d)", name).groups()
    return STEPS[step] + accidental.count("#") - accidental.count("b") + 12 * (int(octave) + 1)


def spell(key):
    return ["C", "C#", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B"][key % 12] + str(key // 12 - 1)


class Chord:
    """A chord symbol: "Gm", "A7", "F/A"."""

    def __init__(self, symbol):
        self.symbol = symbol
        body, _, bass = symbol.partition("/")
        root, kind = re.fullmatch(r"([A-G][#b]?)(.*)", body).groups()
        self.root = midi(root + "0") % 12
        self.tones = [(self.root + i) % 12 for i in CHORDS[kind]]
        self.bass = midi(bass + "0") % 12 if bass else self.root

    def near(self, key, tone=None):
        """The key nearest to `key` that is the chord's tone number `tone` (None: its bass)."""
        want = self.bass if tone is None else self.tones[tone % len(self.tones)]
        return min((k for k in range(key - 6, key + 7) if k % 12 == want), key=lambda k: (abs(k - key), k))

    def above(self, key, tone=None):
        """The lowest key from `key` up that is the chord's tone (None: its bass)."""
        want = self.bass if tone is None else self.tones[tone % len(self.tones)]
        return key + (want - key) % 12

    def ladder(self, lo, hi):
        return [k for k in range(lo, hi + 1) if k % 12 in self.tones]


def voicing(chord, lo, hi, count, before=None):
    """`count` keys of the chord between lo and hi: all its tones if they fit, near where the voices were before."""
    ladder = chord.ladder(lo, hi)
    want = set(chord.tones)
    best = None
    for keys in itertools.combinations(ladder, count):
        gaps = [b - a for a, b in zip(keys, keys[1:])]
        cost = 9 * len(want - {k % 12 for k in keys}) if count >= len(want) else 6 * (len({chord.tones[1]} - {k % 12 for k in keys}))
        cost += sum(4 for g in gaps if g < 3 or g > 12)
        if before:
            moves = [k - b for k, b in zip(keys, before)]
            cost += sum(abs(m) for m in moves)
            # Voices that all leap the same way sound like one hand sliding on a keyboard.
            cost += 5 if len(set(moves)) == 1 and moves[0] else 0
        else:
            cost += abs(sum(keys) / count - (lo + hi) / 2)
        if best is None or cost < best[0]:
            best = (cost, keys)
    return list(best[1])


# Where everybody sits and how loud: instrument, articulation, pan, level, how much of them the hall gets, how early to begin so that the
# note is there on the beat, and what of a slow attack to leave out. A name with a number is a second desk of the same players.
STAGE = {
    "violins": ("violins", "sustain", -.5, 0, .27, 60, 40), "violins_short": ("violins", "staccato", -.5, 0, .25, 12, 0),
    "violins_trem": ("violins", "tremolo", -.42, -3, .3, 30, 0), "violins2": ("violins", "sustain", -.22, -1.5, .3, 60, 60),
    "violas": ("violas", "sustain", .15, -1, .27, 60, 40), "violas_short": ("violas", "staccato", .15, 0, .25, 12, 0),
    "cellos": ("cellos", "sustain", .42, 0, .26, 60, 40), "cellos_short": ("cellos", "staccato", .42, 0, .22, 12, 0),
    "cellos_trem": ("cellos", "tremolo", .4, -3, .28, 30, 0),
    "basses": ("contrabass", "sustain", .58, -1, .22, 60, 30), "basses_short": ("contrabass", "staccato", .58, 0, .2, 12, 0),
    "basses_pizz": ("contrabass", "pizzicato", .55, 0, .22, 5, 0),
    "solo_viola": ("solo_violin", "sustain", .08, 1, .24, 50, 30),
    "flute": ("flute", "sustain", -.12, -1, .32, 30, 0), "oboe": ("oboe", "sustain", .06, 0, .28, 20, 0),
    "bass_clarinet": ("clarinet", "sustain", -.2, 0, .28, 25, 0), "bassoon": ("bassoon", "sustain", .2, -1, .28, 20, 0),
    "bassoon_short": ("bassoon", "staccato", .2, -2, .28, 10, 0),
    "horns": ("horn", "sustain", -.3, 0, .36, 30, 0), "horns_short": ("horn", "staccato", -.3, 0, .36, 20, 0),
    "trumpets": ("trumpet", "sustain", .22, -2, .34, 20, 0), "trumpets_short": ("trumpet", "staccato", .22, -2, .34, 12, 0),
    "trombones": ("trombone", "sustain", .38, -1, .33, 25, 0), "trombones_short": ("trombone", "staccato", .38, 0, .33, 15, 0),
    "tuba": ("tuba", "sustain", .5, -1, .3, 30, 0), "tuba_short": ("tuba", "staccato", .5, 0, .3, 15, 0),
    "harp": ("harp", "pluck", -.62, -1, .3, 5, 0), "zither": ("dan_tranh", "pluck", -.4, -2, .28, 0, 0),
    "zither_trem": ("dan_tranh", "tremolo", -.4, -5, .32, 0, 0),
    "organ": ("organ", "manual", 0, -4, .38, 40, 0), "organ_pedal": ("organ", "pedal", 0, -3, .3, 60, 0),
    "timpani": ("timpani", "hit", -.12, 0, .34, 0, 0), "timpani_roll": ("timpani", "roll", -.12, -1, .34, 0, 0),
    "bells": ("tubular_bells", "hit", -.45, -5, .42, 0, 0), "xylophone": ("xylophone", "hit", .3, -6, .3, 0, 0),
    "bass_drum": ("bass_drum", "hit", .05, 0, .32, 5, 0), "toms_low": ("toms", "low", .24, -2, .3, 0, 0),
    "toms_high": ("toms", "high", -.2, -3, .3, 0, 0), "snare": ("snare", "hit", -.1, -7, .32, 0, 0),
    "snare_roll": ("snare", "roll", -.1, -9, .32, 0, 0), "cymbals": ("cymbals", "crash", .1, -5, .32, 0, 0),
    "ride": ("cymbals", "strike", .2, -8, .34, 0, 0), "swell": ("cymbals", "swell", 0, -5, .32, 0, 0),
    "gong": ("gong", "hit", -.15, -3, .34, 0, 0), "anvil": ("anvil", "hit", .45, -9, .34, 0, 0),
    "frame_drum": ("frame_drum", "low", .12, 0, .26, 0, 0), "frame_drum_high": ("frame_drum", "high", -.25, -4, .26, 0, 0),
    "darbuka_dum": ("darbuka", "dum", .3, -2, .22, 0, 0), "darbuka_tek": ("darbuka", "tek", .3, -5, .22, 0, 0),
    "darbuka_ka": ("darbuka", "ka", .34, -8, .22, 0, 0), "tambourine": ("tambourine", "hit", -.35, -9, .28, 0, 0),
    "tambourine_shake": ("tambourine", "shake", -.35, -13, .28, 0, 0), "finger_cymbals": ("finger_cymbals", "hit", -.5, -11, .36, 0, 0),
}
UNPITCHED = {"bass_drum", "toms", "snare", "cymbals", "gong", "anvil", "frame_drum", "darbuka", "tambourine", "finger_cymbals"}
RINGS = {"staccato", "pizzicato", "pluck", "hit", "crash", "strike", "swell", "low", "high", "dum", "tek", "ka", "shake"}


class Part:
    def __init__(self, piece, name, instrument, articulation, **opt):
        self.piece, self.name, self.instrument, self.articulation = piece, name, instrument, articulation
        self.opt = dict(gain=0.0, pan=0.0, hall=.26, loose_ms=9, lead_ms=0, pitched=True, source={}) | opt
        self.notes = []  # (start beat, beats, key, velocity, velocity at the end, legato, short)

    def note(self, beat, beats, key, vel, vel_to=None, legato=False, ring=False):
        """One note at an absolute beat. ring: it sounds as long as the instrument lets it."""
        self.notes.append((beat, None if ring else beats, midi(key) if isinstance(key, str) else key, vel, vel if vel_to is None else vel_to, legato))
        return self

    def line(self, bar, text, vel=.6, slur=False, gate=.96, ring=None, up=0):
        """Plays the text from the start of a bar (counted from 0). slur joins neighbors; gate is how much of its beats a note is held."""
        beat = start = self.piece.beat_of(bar)
        ring = self.articulation in RINGS if ring is None else ring
        tokens = re.findall(r"(\[[^\]]+\]|[^\s:]+):([\d.]+)([',>]*)", text)
        total = sum(float(t[1]) for t in tokens)
        assert "".join(text.split()) == "".join(f"{a}:{b}{c}" for a, b, c in tokens).replace(" ", ""), text
        shape = vel if isinstance(vel, (tuple, list)) else (vel, vel)
        at = lambda b: curve(shape, (b - start) / total)
        joined = False
        for keys, length, marks in tokens:
            beats = float(length)
            if keys == "r":
                joined = False
            else:
                accent = .1 if ">" in marks else 0
                held = beats * (.45 if "'" in marks else .8 if "," in marks else gate)
                for k in keys.strip("[]").split():
                    self.note(beat, held, midi(k) + up, min(1, at(beat) + accent), at(beat + beats), slur and joined, ring)
                joined = "'" not in marks and "," not in marks
            beat += beats
        return self

    def drum(self, bar, bars, text, step=.5, vel=1.0):
        """A drum pattern repeated: one sign a step, X loud, x medium, o soft, - a ghost, . nothing; spaces do not count."""
        signs = text.replace(" ", "")
        shape = vel if isinstance(vel, (tuple, list)) else (vel, vel)
        total = round(bars * self.piece.meter / step)
        for i in range(total):
            loud = {"X": .92, "x": .68, "o": .46, "-": .3}.get(signs[i % len(signs)])
            if loud:
                self.note(self.piece.beat_of(bar) + i * step, step, 60, loud * curve(shape, i / total), ring=True)
        return self


def curve(shape, t):
    t = max(0, min(1, t)) * (len(shape) - 1)
    i = min(int(t), len(shape) - 2)
    return shape[i] + (shape[i + 1] - shape[i]) * (t - i)


class Piece:
    def __init__(self, name, meter, bars, tempo, seed=1, lufs=-18, bright_db=4, dynamics_db=20, trim=None):
        """tempo: beats a minute, or [(bar, tempo), ...] glided between; two entries on one bar are a sudden change."""
        self.name, self.meter, self.bars, self.lufs, self.bright_db = name, meter, bars, lufs, bright_db
        self.seed, self.trim, self.dynamics_db = seed, trim or {}, dynamics_db
        self.parts, self.chords = [], {}
        points = tempo if isinstance(tempo, list) else [(0, tempo)]
        self.clock = self._clock([(b * meter, t) for b, t in points])

    def _clock(self, points):
        """Milliseconds at every 24th of a beat."""
        out = [0.0]
        for i in range(int(self.bars * self.meter * 24) + 24 * 32):
            beat = (i + .5) / 24
            k = bisect.bisect_right([p[0] for p in points], beat) - 1
            (b0, t0), (b1, t1) = points[k], points[min(k + 1, len(points) - 1)]
            tempo = t0 if b1 <= b0 else t0 + (t1 - t0) * (beat - b0) / (b1 - b0)
            out.append(out[-1] + 60000 / tempo / 24)
        return out

    def ms(self, beat):
        i = max(0, beat * 24)
        k = int(i)
        return self.clock[k] + (self.clock[k + 1] - self.clock[k]) * (i - k)

    def __getattr__(self, name):
        """The part of that name on the STAGE, seated the first time it plays."""
        if name not in STAGE:
            raise AttributeError(name)
        instrument, articulation, pan, gain, hall, lead, skip = STAGE[name]
        part = Part(self, name, instrument, articulation, pan=pan, gain=gain + self.trim.get(name, 0), hall=hall, lead_ms=lead,
                    pitched=instrument not in UNPITCHED, source={"start_ms": skip} if skip else {})
        self.parts.append(part)
        setattr(self, name, part)
        return part

    def pad(self, names, bar, bars, lo, hi, vel, gate=1.0):
        """Held chords, one voice for each named part (or that many for ("part", 3)), moving as little as they can."""
        shape = vel if isinstance(vel, (tuple, list)) else (vel, vel)
        voices = [getattr(self, n) for n in ([names[0]] * names[1] if isinstance(names[1], int) else names)]
        keys = None
        for start, length, chord in self.changes(bar, bars):
            keys = voicing(chord, lo, hi, len(voices), keys)
            for part, key in zip(voices, keys):
                part.note(self.beat_of(start), length * self.meter * gate, key, curve(shape, (start - bar) / bars),
                          curve(shape, (start + length - bar) / bars))
        return self

    def beat_of(self, bar):
        return bar * self.meter

    def harmony(self, bar, text):
        """Chords from a bar on: "Dm | Gm A7 | Dm"; a bar's chords share it evenly."""
        for i, cell in enumerate(text.split("|")):
            symbols = cell.split()
            for j, symbol in enumerate(symbols):
                self.chords[bar + i + j / len(symbols)] = Chord(symbol)
        return self

    def chord(self, bar):
        starts = sorted(self.chords)
        return self.chords[starts[bisect.bisect_right(starts, bar + 1e-6) - 1]]

    def changes(self, bar, bars):
        """(start, length, chord) of every chord in those bars, in bars."""
        starts = sorted(b for b in self.chords if bar - 1e-6 <= b < bar + bars - 1e-6)
        return [(b, (starts[i + 1] if i + 1 < len(starts) else bar + bars) - b, self.chords[b]) for i, b in enumerate(starts)]

    # ------------------------------------------------------------ writing

    def patch(self):
        length = self.ms(self.bars * self.meter)
        layers = []
        for index, part in enumerate(self.parts):
            if not part.notes:
                continue
            rng = random.Random(f"{self.seed}/{part.name}")
            o = part.opt
            notes = []
            drift = 0.0
            for beat, beats, key, vel, vel_to, legato in sorted(part.notes, key=lambda n: (n[0], n[2])):
                # Players wander a little together with themselves, not freshly on every note.
                drift = drift * .7 + rng.gauss(0, o["loose_ms"]) * .7
                at = self.ms(beat) + drift + rng.gauss(0, o["loose_ms"] * .35) - o["lead_ms"]
                if at < 0:
                    at = at + length if at < -o["loose_ms"] * 3 else 0.0
                if at >= length:
                    continue
                shift = rng.gauss(0, .022)
                n = {"at_ms": round(at, 1), "semitones": round(key - 60, 2)}
                if beats is not None:
                    n["length_ms"] = round(max(30, self.ms(beat + beats) - self.ms(beat) + (60 if legato else 0)), 1)
                n["velocity"] = round(min(1, max(.03, vel + shift)), 3)
                if beats is not None and abs(vel_to - vel) > .02 and n["length_ms"] > 350:
                    n["velocity_to"] = round(min(1, max(.03, vel_to + shift)), 3)
                if legato:
                    n["legato"] = True
                notes.append(n)
            # A slurred-over note has to last into the next one.
            for a, b in zip(notes, notes[1:]):
                if b.get("legato") and "length_ms" in a:
                    a["length_ms"] = round(max(a["length_ms"], b["at_ms"] - a["at_ms"] + 60), 1)
            layers.append({
                "id": part.name,
                "source": {"type": "instrument", "name": part.instrument, "articulation": part.articulation, "dynamics_db": self.dynamics_db, **o["source"]},
                "gain_db": o["gain"], "pan": o["pan"],
                "fx": [], "send": o["hall"],
                "notes": notes,
            })
        return {
            "name": self.name, "seed": self.seed, "duration": round(length, 3), "layers": layers,
            "master": {
                "send_fx": [{"type": "reverb", "size": .78, "decay_ms": 2300, "damping": .42, "predelay_ms": 24, "mix": 1}],
                "fx": [{"type": "eq", "low_db": -1.5, "low_hz": 90, "mid_db": self.bright_db / 2, "mid_hz": 2600, "mid_q": .6, "high_db": self.bright_db, "high_hz": 5000},
                       {"type": "compressor", "threshold_db": -20, "ratio": 2, "attack_ms": 30, "release_ms": 350}],
                "normalize": {"lufs": self.lufs, "peak_db": -1.5}, "loop": True, "loop_mode": "wrap",
            },
        }

    # ------------------------------------------------------------ proofreading

    def proof(self, sfxer):
        """What a proofreader would mark: notes an instrument does not have, and long notes that rub a semitone apart."""
        marks = []
        outside = {}
        sounding = []
        for part in self.parts:
            if not part.opt["pitched"]:
                continue
            with open(os.path.join(sfxer, "instruments", part.instrument, "instrument.json"), encoding="utf-8") as f:
                lo, hi = json.load(f)["range"]
            for beat, beats, key, vel, _, _ in part.notes:
                if not lo <= key <= hi:
                    outside.setdefault(f"{part.name}: {spell(round(key))} is outside {spell(lo)}..{spell(hi)}", []).append(int(beat / self.meter) + 1)
                sounding.append((beat, beats or 1, key, part.name))
        marks += [f"{what}, bars {sorted(set(bars))}" for what, bars in outside.items()]
        rubs = {}
        sounding.sort()
        for i, (b, d, k, who) in enumerate(sounding):
            for b2, d2, k2, who2 in sounding[i + 1:]:
                if b2 >= b + d:
                    if b2 > b + 16:
                        break
                    continue
                shared = min(b + d, b2 + d2) - b2
                if (k - k2) % 12 in (1, 11) and shared >= .7:
                    rubs.setdefault(int(b2 / self.meter), []).append(f"{spell(round(k))} {who} / {spell(round(k2))} {who2} ({shared:.1f})")
        for bar in sorted(rubs):
            marks.append(f"bar {bar + 1:3} [{self.chord(bar).symbol if self.chords else ''}]  " + "; ".join(dict.fromkeys(rubs[bar])))
        return marks
