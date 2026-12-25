"""Deterministic generator of the Lost Garden waterfall room's sound effects (OpenGLTest/assets/sfx/garden_*.wav).

Placeholder clips, each 16-bit PCM, stereo (identical channels), 44100 Hz, the only format SfxManager loads:
    garden_petrified_crack.wav      stone ticking and cracking: a petrified thing in the water, the key off its pedestal
    garden_petrified_restored.wav   the shell bursting and a rising glass shimmer: it is itself again
    garden_falls_murmur.wav         four seconds of a small fall into a pool, faded at both ends so that one laid over the end
                                    of the last never clicks

The file names are the groups of the same names, played by LiveWaterfall, PetrifiedRestorer and WaterfallEffects. The noise
comes from random.Random with a fixed seed and the wav bytes are written by the wave module, so re-running reproduces the
files byte for byte. Run from anywhere:
    python -I tools/generate-garden-falls-sfx.py           write the clips
    python -I tools/generate-garden-falls-sfx.py --check   exit 1 if a file on disk differs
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


def lowpass(samples, alpha):
    """One-pole low-pass: each output moves alpha of the way toward its input."""
    out = []
    state = 0.0
    for s in samples:
        state += alpha * (s - state)
        out.append(state)
    return out


def normalize(samples, peak):
    top = max(abs(s) for s in samples) or 1.0
    return [s * peak / top for s in samples]


def add_chip(out, rng, start, level, pitch):
    """One small crack: a click of bright noise over two short stone partials."""
    first = int(start * RATE)
    for i in range(min(int(0.09 * RATE), len(out) - first)):
        t = i / RATE
        click = rng.uniform(-1.0, 1.0) * math.exp(-t / 0.0035)
        ring = (math.sin(2.0 * math.pi * pitch * t) + 0.6 * math.sin(2.0 * math.pi * pitch * 2.37 * t)) * math.exp(-t / 0.014)
        out[first + i] += (0.9 * click + 0.45 * ring) * level


def crack_clip():
    rng = random.Random(0xC4AC)
    out = [0.0] * int(RATE * 0.55)
    for start, level, pitch in ((0.0, 1.0, 430.0), (0.07, 0.5, 690.0), (0.11, 0.7, 520.0), (0.2, 0.35, 810.0), (0.24, 0.55, 610.0),
                                (0.36, 0.25, 900.0), (0.41, 0.3, 740.0)):
        add_chip(out, rng, start, level, pitch)
    return normalize(lowpass(out, 0.55), 0.45)


def restored_clip():
    rng = random.Random(0x4E57)
    out = [0.0] * int(RATE * 1.5)
    for k in range(11):
        add_chip(out, rng, rng.random() ** 2 * 0.22, 1.0 - 0.06 * k, 380.0 + rng.random() * 500.0)
    for k, freq in enumerate((587.33, 783.99, 880.0, 1174.66, 1567.98)):
        first = int((0.1 + 0.075 * k) * RATE)
        for i in range(len(out) - first):
            t = i / RATE
            tone = math.sin(2.0 * math.pi * freq * t) + 0.25 * math.sin(4.0 * math.pi * freq * t) * math.exp(-t / 0.12)
            out[first + i] += 0.34 * tone * min(1.0, t / 0.02) * math.exp(-t / (0.34 - 0.03 * k))
    fade = int(0.08 * RATE)
    for i in range(fade):
        out[-1 - i] *= i / fade
    return normalize(out, 0.5)


def murmur_clip():
    rng = random.Random(0xFA11)
    count = int(RATE * 4.0)
    noise = [rng.uniform(-1.0, 1.0) for _ in range(count)]
    body = lowpass(lowpass(noise, 0.09), 0.2)
    spray = [a - b for a, b in zip(lowpass(noise, 0.4), lowpass(noise, 0.12))]
    out = [b * 1.5 + 0.22 * s * (0.8 + 0.2 * math.sin(2.0 * math.pi * 0.75 * i / RATE)) for i, (b, s) in enumerate(zip(body, spray))]
    # Round little bubbles: short tones that slide up
    for _ in range(46):
        first = int(rng.random() * (count - RATE * 0.12))
        freq, level = 330.0 + rng.random() * 620.0, 0.05 + 0.1 * rng.random()
        phase = 0.0
        for i in range(int(RATE * 0.07)):
            t = i / RATE
            phase += 2.0 * math.pi * freq * (1.0 + 6.0 * t) / RATE
            out[first + i] += math.sin(phase) * level * min(1.0, t / 0.004) * math.exp(-t / 0.02)
    edge = RATE
    for i in range(edge):
        # Equal power, so two laid over each other stay as loud
        share = math.sin(0.5 * math.pi * i / edge)
        out[i] *= share
        out[-1 - i] *= share
    return normalize(out, 0.32)


CLIPS = [
    ("garden_petrified_crack.wav", crack_clip),
    ("garden_petrified_restored.wav", restored_clip),
    ("garden_falls_murmur.wav", murmur_clip),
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
