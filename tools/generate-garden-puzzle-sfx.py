"""Deterministic generator of the Lost Garden puzzles' sound effects (OpenGLTest/assets/sfx/garden_*.wav).

Placeholder clips, each 16-bit PCM, stereo (identical channels), 44100 Hz, the only format SfxManager loads:
    garden_note_{red,yellow,blue,white,violet,orange}.wav   a flower's note, a soft blown glass tone; the six are a
                                                            pentatonic scale, so any order of them sounds like a tune
    garden_flowers_close.wav    a sad falling chord: the flowers close, or the dials were wrong
    garden_dial_turn.wav        a stone dial grating on to its next notch
    garden_pull_stone.wav       the pull stone sinking and knocking on its foot
    garden_puzzle_solved.wav    a rising chime
    garden_scratching.wav       something scratching behind an earth wall, muffled
    garden_channel_turn.wav     a stone tile grinding round a quarter in its bed
    garden_channel_flow.wav     water running on into the next channel
    garden_tile_light.wav       a leaf tile lighting up under a foot: one soft drop of glass
    garden_tile_fall.wav        a leaf tile giving way: twigs cracking, then a rustle falling away

The file names are the SfxLibrary groups of the same names, played by the puzzles (Simulation/Garden/Puzzles) and
Particles/Garden/GardenPuzzleEffects, never named by a block. The noise comes from random.Random with a fixed seed and the
wav bytes are written by the wave module, so re-running reproduces the files byte for byte. Run from anywhere:
    python -I tools/generate-garden-puzzle-sfx.py           write the clips
    python -I tools/generate-garden-puzzle-sfx.py --check   exit 1 if a file on disk differs
"""
import io
import math
import os
import random
import struct
import sys
import wave

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SFX = os.path.join(ROOT, "OpenGLTest", "assets", "sfx")

RATE = 44100
PEAK = 0.5

# A pentatonic scale from C5 up
NOTES = {"red": 523.25, "yellow": 587.33, "blue": 659.26, "white": 783.99, "violet": 880.0, "orange": 1046.5}


def lowpass(samples, alpha):
    """One-pole low-pass: each output moves alpha of the way toward its input."""
    out = []
    state = 0.0
    for s in samples:
        state += alpha * (s - state)
        out.append(state)
    return out


def normalize(samples, peak=PEAK):
    top = max(abs(s) for s in samples) or 1.0
    return [s * peak / top for s in samples]


def silence(seconds):
    return [0.0] * int(RATE * seconds)


def add_tone(out, start, freq, seconds, level, bend=1.0, attack=0.025):
    """A blown glass tone: a sine with a soft octave and a breath of the twelfth, a slow swell and a long fall; bend is
    what its pitch ends on, as a share of where it starts."""
    first = int(start * RATE)
    count = min(int(seconds * RATE), len(out) - first)
    phase = 0.0
    for i in range(count):
        t = i / RATE
        u = i / count
        vibrato = 1.0 + 0.004 * math.sin(2.0 * math.pi * 5.5 * t) * min(1.0, t / 0.2)
        phase += 2.0 * math.pi * freq * (1.0 + (bend - 1.0) * u) * vibrato / RATE
        swell = min(1.0, t / attack)
        fall = math.exp(-3.2 * u) * min(1.0, (1.0 - u) / 0.1)
        tone = math.sin(phase) + 0.32 * math.sin(2.0 * phase) * math.exp(-4.0 * u) + 0.1 * math.sin(3.0 * phase) * math.exp(-9.0 * u)
        out[first + i] += tone * swell * fall * level


def note_clip(freq):
    out = silence(0.9)
    add_tone(out, 0.0, freq, 0.9, 1.0)
    return normalize(out, 0.42)


def close_clip():
    """An A minor chord let go from the top, each voice sagging as it dies."""
    out = silence(1.15)
    for start, freq in ((0.0, 659.26), (0.13, 523.25), (0.26, 440.0), (0.42, 329.63)):
        add_tone(out, start, freq, 0.72, 0.8, bend=0.89)
    return normalize(out, 0.45)


def dial_clip():
    rng = random.Random(0xD1A1)
    count = int(RATE * 0.22)
    grit = lowpass([rng.uniform(-1.0, 1.0) for _ in range(count)], 0.22)
    out = []
    for i in range(count):
        t = i / RATE
        rasp = 0.55 + 0.45 * math.sin(2.0 * math.pi * 47.0 * t)
        grate = grit[i] * rasp * min(1.0, t / 0.01) * (1.0 if t < 0.12 else math.exp(-(t - 0.12) / 0.012))
        knock = 0.0
        if t >= 0.13:
            k = t - 0.13
            knock = (math.sin(2.0 * math.pi * 310.0 * k) + 0.5 * math.sin(2.0 * math.pi * 743.0 * k)) * math.exp(-k / 0.014)
        out.append(0.7 * grate + 0.5 * knock)
    return normalize(out, 0.4)


def pull_clip():
    rng = random.Random(0x9011)
    count = int(RATE * 0.5)
    grit = lowpass(lowpass([rng.uniform(-1.0, 1.0) for _ in range(count)], 0.16), 0.3)
    out = []
    for i in range(count):
        t = i / RATE
        rasp = 0.6 + 0.4 * math.sin(2.0 * math.pi * (28.0 + 30.0 * t) * t)
        slide = grit[i] * rasp * min(1.0, t / 0.04) * (1.0 if t < 0.26 else math.exp(-(t - 0.26) / 0.02))
        thud = 0.0
        if t >= 0.27:
            k = t - 0.27
            thud = (math.sin(2.0 * math.pi * 96.0 * k) + 0.4 * math.sin(2.0 * math.pi * 236.0 * k)) * math.exp(-k / 0.05)
        out.append(1.6 * slide + 0.8 * thud)
    return normalize(out)


def solved_clip():
    """The scale run up and held: the garden is pleased."""
    out = silence(1.7)
    for k, freq in enumerate((523.25, 659.26, 783.99, 1046.5)):
        add_tone(out, k * 0.11, freq, 1.15, 0.7)
    add_tone(out, 0.44, 1318.5, 1.2, 0.5)
    return normalize(out, 0.45)


def scratching_clip():
    """Three quick strokes, a pause and two more, with the earth taking the edge off them."""
    rng = random.Random(0x5C4A7C)
    count = int(RATE * 1.3)
    noise = [rng.uniform(-1.0, 1.0) for _ in range(count)]
    low, high = lowpass(lowpass(noise, 0.28), 0.4), lowpass(noise, 0.05)
    out = [0.0] * count
    for start, length, level in ((0.03, 0.11, 0.8), (0.19, 0.1, 1.0), (0.34, 0.13, 0.7), (0.82, 0.1, 0.8), (0.98, 0.16, 0.6)):
        first = int(start * RATE)
        for k in range(int(length * RATE)):
            u = k / (length * RATE)
            claws = 0.5 + 0.5 * abs(math.sin(2.0 * math.pi * 33.0 * k / RATE))
            out[first + k] += (low[first + k] - high[first + k]) * math.sin(math.pi * u) ** 0.7 * claws * level
    return normalize(out, 0.35)


def channel_turn_clip():
    """A heavier dial: a low grind that swells, slows and seats itself with a knock."""
    rng = random.Random(0xC4A1)
    count = int(RATE * 0.42)
    grit = lowpass(lowpass([rng.uniform(-1.0, 1.0) for _ in range(count)], 0.2), 0.35)
    out = []
    for i in range(count):
        t = i / RATE
        rasp = 0.5 + 0.5 * math.sin(2.0 * math.pi * (36.0 - 28.0 * t) * t)
        grind = grit[i] * rasp * min(1.0, t / 0.03) * (1.0 if t < 0.28 else math.exp(-(t - 0.28) / 0.02))
        knock = 0.0
        if t >= 0.29:
            k = t - 0.29
            knock = (math.sin(2.0 * math.pi * 168.0 * k) + 0.45 * math.sin(2.0 * math.pi * 421.0 * k)) * math.exp(-k / 0.028)
        out.append(1.5 * grind + 0.6 * knock)
    return normalize(out, 0.42)


def channel_flow_clip():
    """A rush of filtered noise with bubbles in it, each a short tone sliding up."""
    rng = random.Random(0xF10A)
    count = int(RATE * 0.95)
    noise = [rng.uniform(-1.0, 1.0) for _ in range(count)]
    high, low = lowpass(noise, 0.18), lowpass(noise, 0.03)
    out = [(high[i] - low[i]) * 0.5 * min(1.0, i / RATE / 0.12) * min(1.0, (count - i) / RATE / 0.5) for i in range(count)]
    for _ in range(17):
        first, freq = int(rng.uniform(0.04, 0.7) * RATE), rng.uniform(380.0, 980.0)
        length = int(rng.uniform(0.03, 0.07) * RATE)
        phase = 0.0
        for k in range(length):
            u = k / length
            phase += 2.0 * math.pi * freq * (1.0 + 0.7 * u) / RATE
            out[first + k] += 0.3 * math.sin(phase) * math.sin(math.pi * u) ** 0.8
    return normalize(out, 0.36)


def tile_light_clip():
    out = silence(0.45)
    add_tone(out, 0.0, 698.46, 0.42, 1.0, attack=0.008)
    add_tone(out, 0.05, 1046.5, 0.36, 0.45, attack=0.008)
    return normalize(out, 0.34)


def tile_fall_clip():
    rng = random.Random(0x7A11)
    count = int(RATE * 0.6)
    noise = [rng.uniform(-1.0, 1.0) for _ in range(count)]
    high, low = lowpass(noise, 0.4), lowpass(noise, 0.09)
    out = [(high[i] - low[i]) * 0.55 * min(1.0, i / RATE / 0.05) * math.exp(-i / RATE / 0.17)
           * (0.55 + 0.45 * math.sin(2.0 * math.pi * 23.0 * i / RATE)) for i in range(count)]
    for start, freq in ((0.0, 610.0), (0.035, 840.0), (0.085, 520.0), (0.15, 700.0)):
        first = int(start * RATE)
        for k in range(int(0.03 * RATE)):
            t = k / RATE
            out[first + k] += (math.sin(2.0 * math.pi * freq * t) + noise[first + k]) * math.exp(-t / 0.005) * 0.8
    return normalize(out, 0.42)


CLIPS = [(f"garden_note_{color}.wav", lambda freq=freq: note_clip(freq)) for color, freq in NOTES.items()] + [
    ("garden_flowers_close.wav", close_clip),
    ("garden_dial_turn.wav", dial_clip),
    ("garden_pull_stone.wav", pull_clip),
    ("garden_puzzle_solved.wav", solved_clip),
    ("garden_scratching.wav", scratching_clip),
    ("garden_channel_turn.wav", channel_turn_clip),
    ("garden_channel_flow.wav", channel_flow_clip),
    ("garden_tile_light.wav", tile_light_clip),
    ("garden_tile_fall.wav", tile_fall_clip),
]


def encode(samples):
    frames = bytearray()
    for s in samples:
        value = int(round(max(-1.0, min(1.0, s)) * 32767.0))
        frames += struct.pack("<hh", value, value)
    buffer = io.BytesIO()
    with wave.open(buffer, "wb") as out:
        out.setnchannels(2)
        out.setsampwidth(2)
        out.setframerate(RATE)
        out.writeframes(bytes(frames))
    return buffer.getvalue()


def main():
    check = "--check" in sys.argv[1:]
    stale = False
    for name, build in CLIPS:
        path = os.path.join(SFX, name)
        data = encode(build())
        if check:
            try:
                with open(path, "rb") as f:
                    same = f.read() == data
            except OSError:
                same = False
            if not same:
                print("stale", os.path.relpath(path, ROOT))
                stale = True
            continue
        with open(path, "wb") as f:
            f.write(data)
        print("wrote", os.path.relpath(path, ROOT))
    if stale:
        sys.exit(1)


if __name__ == "__main__":
    main()
