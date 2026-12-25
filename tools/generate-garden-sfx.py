"""Placeholder sounds of the Lost Garden's gates and keys (logged in USER_TODO.md; replace the wavs, then delete this).

Writes to OpenGLTest/assets/sfx/, 16-bit stereo at 44100 Hz, each starting on its transient:
  garden_unlock_{1,2}   a key turning in an old bronze lock, two clacks, and the plate's rattle as it comes loose
  garden_bloom_1        a soft rising shimmer of a bud or a sigil waking
  garden_vines_{1,2}    woody creaks over dragging leaves
  garden_rattle_{1,2,3} a short dry shake of leaves with a dull knock of bronze
  garden_rustle_{1,2}   a wall of leaves withering: a long rustle that thins out into single ticks
  garden_chord_1        a low warm chord that swells and rings off
  garden_key_1          two small bronze chimes
Every sample follows from a fixed seed, so re-running reproduces every file. Run from the repo root:
    python tools/generate-garden-sfx.py
"""
from pathlib import Path
import wave

import numpy as np

RATE = 44100
OUT = Path(__file__).resolve().parents[1] / "OpenGLTest/assets/sfx"


def clock(seconds):
    return np.arange(round(seconds * RATE)) / RATE


def band(rng, t, center, octaves):
    """Noise shaped to a band, its width in octaves."""
    bins = np.fft.rfftfreq(len(t), 1 / RATE)
    shape = np.exp(-0.5 * (np.log2(np.maximum(1, bins) / center) / octaves) ** 2)
    signal = np.fft.irfft(np.fft.rfft(rng.standard_normal(len(t))) * shape, n=len(t))
    return signal / signal.std()


def hit(t, start, attack, decay):
    age = np.maximum(0, t - start)
    return (1 - np.exp(-age / attack)) * np.exp(-age / decay) * (t >= start)


def bell(t, start, pitch, decay, partials=((1, 1.0), (2.76, 0.45), (5.4, 0.2))):
    age = np.maximum(0, t - start)
    return sum(gain * np.sin(2 * np.pi * pitch * ratio * age) * hit(t, start, 0.001, decay / ratio ** 0.7)
               for ratio, gain in partials)


def leaves(rng, t, density, brightness):
    """Many tiny dry flakes; density gives how likely one starts at each moment (0 to 1 over the clip)."""
    out = np.zeros(len(t))
    for _ in range(int(150 * t[-1])):
        start = rng.random()
        if rng.random() > density(start):
            continue
        at = int(start * len(t))
        length = min(len(t) - at, int(rng.uniform(0.004, 0.022) * RATE))
        if length < 64:
            continue
        age = np.arange(length) / RATE
        out[at:at + length] += (band(rng, age, brightness * rng.uniform(0.6, 1.6), 0.6)
                                * np.exp(-age / (length / RATE / 4)) * rng.uniform(0.3, 1))
    return out


def save(name, signal, level):
    signal = signal * np.minimum(1, np.linspace(1, 0, len(signal)) * 12)
    signal = signal * 10 ** (level / 20) / np.sqrt(np.mean(signal ** 2))
    signal = np.tanh(signal * 1.1) / 1.1
    pcm = np.repeat(np.rint(np.clip(signal, -1, 1) * 32767).astype("<i2"), 2)
    with wave.open(str(OUT / f"{name}.wav"), "wb") as wav:
        wav.setparams((2, 2, RATE, 0, "NONE", "not compressed"))
        wav.writeframes(pcm.tobytes())


def unlock(seed):
    rng = np.random.default_rng(seed)
    t = clock(1.0)
    pitch = rng.uniform(0.94, 1.06)
    out = np.zeros(len(t))
    # The key slides in, turns against the wards, the bolt falls, the plate hangs rattling
    out += 0.5 * band(rng, t, 2600, 0.8) * hit(t, 0.0, 0.004, 0.03)
    for start, gain in ((0.24, 0.5), (0.33, 0.55), (0.52, 1.5)):
        out += gain * (band(rng, t, 1500, 0.7) * hit(t, start, 0.0004, 0.012)
                       + 0.8 * bell(t, start, 610 * pitch, 0.07) + 0.9 * bell(t, start, 170 * pitch, 0.05))
    for i in range(5):
        out += 0.4 * 0.7 ** i * bell(t, 0.62 + i * 0.06 + rng.uniform(0, 0.015), 930 * pitch * rng.uniform(0.95, 1.05), 0.09)
    return out


def bloom(seed):
    rng = np.random.default_rng(seed)
    t = clock(1.5)
    out = 0.14 * band(rng, t, 3200, 0.7) * np.sin(np.pi * np.clip(t / 1.3, 0, 1)) ** 2
    for i, pitch in enumerate((392, 494, 587, 784, 988)):
        out += (0.8 - i * 0.1) * bell(t, i * 0.13, pitch, 0.55, ((1, 1.0), (2.0, 0.25), (3.01, 0.08)))
    return out


def vines(seed):
    rng = np.random.default_rng(seed)
    t = clock(0.95)
    out = 0.5 * leaves(rng, t, lambda x: 0.9 - 0.5 * x, 3000)
    # A creak is a train of stick-slip clicks through a wooden body, its rate bending as the vine tightens
    for start, length, rate in ((0.02, 0.4, 62), (0.36, 0.45, 48)):
        phase = np.cumsum(rate * rng.uniform(0.9, 1.1) * (1 + 0.8 * np.clip((t - start) / length, 0, 1))) / RATE
        clicks = np.maximum(0, np.sin(2 * np.pi * phase)) ** 14
        window = np.sin(np.pi * np.clip((t - start) / length, 0, 1))
        out += window * clicks * (band(rng, t, 640, 0.5) + 0.7 * band(rng, t, 1300, 0.4))
    return out


def rattle(seed):
    rng = np.random.default_rng(seed)
    t = clock(0.42)
    out = 0.9 * leaves(rng, t, lambda x: 1 - x, 3400)
    for i in range(3):
        out += 0.75 ** i * (0.5 * bell(t, i * 0.075, 260 * rng.uniform(0.95, 1.05), 0.05)
                            + 0.7 * band(rng, t, 900, 0.8) * hit(t, i * 0.075, 0.001, 0.018))
    return out


def rustle(seed):
    rng = np.random.default_rng(seed)
    t = clock(1.7)
    swell = np.minimum(1, t / 0.12) * np.exp(-t / 0.7)
    return 0.35 * band(rng, t, 2300, 0.9) * swell + leaves(rng, t, lambda x: (1 - x) ** 1.5, 3600)


def chord(seed):
    rng = np.random.default_rng(seed)
    t = clock(3.2)
    swell = (1 - np.exp(-t / 0.18)) * np.exp(-t / 1.25)
    out = np.zeros(len(t))
    for pitch, gain in ((98, 0.9), (146.8, 0.8), (196, 0.7), (246.9, 0.5), (293.7, 0.4), (440, 0.16)):
        for detune in (-0.0022, 0.0022):
            out += gain * np.sin(2 * np.pi * pitch * (1 + detune) * t + rng.uniform(0, np.pi)) * swell
    return out + 0.35 * bell(t, 0.0, 587, 0.9, ((1, 1.0), (2.0, 0.2)))


def key(seed):
    t = clock(0.7)
    return bell(t, 0, 1175, 0.16) + 0.9 * bell(t, 0.085, 1568, 0.24)


if __name__ == "__main__":
    for variant in (1, 2):
        save(f"garden_unlock_{variant}", unlock(6200 + variant), -22)
        save(f"garden_vines_{variant}", vines(6220 + variant), -24)
        save(f"garden_rustle_{variant}", rustle(6240 + variant), -26)
    for variant in (1, 2, 3):
        save(f"garden_rattle_{variant}", rattle(6260 + variant), -25)
    save("garden_bloom_1", bloom(6280), -25)
    save("garden_chord_1", chord(6290), -21)
    save("garden_key_1", key(6300), -24)
