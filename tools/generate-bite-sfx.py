"""Render short, single-contact bite sounds for the eating pose. Run with Python and NumPy."""
from pathlib import Path
import wave

import numpy as np

RATE = 44100
OUT = Path(__file__).resolve().parents[1] / "OpenGLTest/assets/sfx"
# Duration, texture center frequency, fracture count, fracture brightness, mouth resonance, RMS dB.
FOODS = {
    "apple": (0.164, 2350, 44, 4800, 840, -23),
    "bread": (0.181, 720, 19, 1760, 510, -25),
    "meat": (0.198, 490, 13, 1290, 610, -24),
    "fish": (0.162, 930, 10, 2100, 760, -25),
    "date": (0.113, 620, 8, 1560, 940, -25),
}


def bite(kind, variant, seed):
    duration, center, count, brightness, mouth, level = FOODS[kind]
    rng = np.random.default_rng(seed)
    t = np.arange(round(duration * RATE)) / RATE
    x = t / duration
    rate = rng.uniform(0.88, 1.12)

    def texture(freq, width):
        # Shape a noise band in octaves, leaving room for the low jaw and lip sounds.
        bins = np.fft.rfftfreq(len(t), 1 / RATE)
        shape = np.exp(-0.5 * (np.log2(np.maximum(1, bins) / (freq * rate)) / width) ** 2)
        signal = np.fft.irfft(np.fft.rfft(rng.standard_normal(len(t))) * shape, n=len(t))
        return signal / signal.std()

    def pulse(start, attack, decay):
        age = np.maximum(0, t - start)
        return (1 - np.exp(-age / attack)) * np.exp(-age / decay)

    # Closing jaw, compression, then a softer release. Bread has a long, dry, muffled tear.
    body = texture(245, 0.65) * pulse(0, 0.003, 0.039)
    body += texture(center, 0.79) * (pulse(0.001, 0.002, duration * 0.27)
                                    + 0.53 * pulse(duration * 0.33, 0.007, 0.028))
    # Cluster short breakages at the front of a crunch and spread soft tears out.
    brittle = kind == "apple"
    for _ in range(count):
        start = duration * rng.beta(1.25, 4 if brittle else 2.4) * 0.8
        freq = brightness * rng.uniform(0.55, 1.65)
        grain = texture(freq, 0.46)
        amplitude = rng.uniform(0.65, 1.55) if brittle else rng.uniform(0.22, 0.7)
        body += amplitude * grain * pulse(start, 0.00018, rng.uniform(0.001, 0.005))
    # Small damped mouth clicks with a falling formant. Sticky foods pull apart in two stages.
    for start in (0.08, 0.41, 0.65):
        age = np.maximum(0, t - duration * (start + rng.uniform(-0.04, 0.04)))
        pitch = mouth * rate * rng.uniform(0.85, 1.3)
        phase = 2 * np.pi * pitch * (0.45 * age + 0.004 * (1 - np.exp(-age / 0.005)))
        strength = {"bread": 0.36, "apple": 0.72, "fish": 1.2, "date": 1.6, "meat": 1.45}[kind]
        body += strength * (np.sin(phase) + 0.36 * np.sin(2.3 * phase)) * np.exp(-age / 0.006)
    body = np.tanh(body * 0.74) * np.minimum(1, (1 - x) * 5)
    body *= 10 ** (level / 20) / np.sqrt(np.mean(body ** 2))
    pcm = np.repeat(np.rint(body * 32767).astype("<i2"), 2)
    with wave.open(str(OUT / f"bite_{kind}_{variant}.wav"), "wb") as wav:
        wav.setparams((2, 2, RATE, 0, "NONE", "not compressed"))
        wav.writeframes(pcm.tobytes())


if __name__ == "__main__":
    for index, name in enumerate(FOODS):
        for i in range(1, 4):
            bite(name, i, 1210 + index * 10 + i)
