"""Author of the sfx patches in this folder: builds every <clip>.json from the recipes and layers below.

    SFXER_HOME=<sfxer checkout> python -I tools/sfx-patches/make_patches.py [group ...]

Needs the sfxer checkout (built with `bun run build`) only for the groups that start from one of its recipes.
Running it overwrites the named groups' patches (all of them without names), so a patch that was tuned by hand in
its JSON is lost: tune here instead, or leave that group out. Then render with render.py."""
import json, math, os, random, subprocess, sys

SFXER = os.environ.get("SFXER_HOME", "")
OUT = os.path.dirname(os.path.abspath(__file__))


def env(points, curve="exp"):
    return {"env": [list(p) for p in points], "curve": curve}


def L(id, source, amp=None, gain=0.0, fx=None, start=0, seed=None, pan=None):
    layer = {"id": id, "source": source, "gain_db": round(gain, 2), "fx": fx or []}
    if amp is not None:
        layer["amp"] = amp
    if start:
        layer["start_ms"] = start
    if seed is not None:
        layer["seed"] = seed
    if pan is not None:
        layer["pan"] = pan
    return layer


def modal(material, size, hard=0.6, damp=0.1, hz=None, modes=24, pos=0.28):
    s = {"type": "modal", "material": material, "size": round(size, 3), "damping": damp, "mode_count": modes,
         "strike": {"hardness": hard, "position": pos}}
    if hz:
        s["hz"] = hz
    return s


def noise(color="white", density=None):
    s = {"type": "noise", "color": color}
    if density is not None:
        s["density_hz"] = density
    return s


def parts(kind, rate, hz, decay, q=3, jitter=12, chirp=0, reg=0, spread=0.6):
    if isinstance(rate, dict) and "env" in rate:
        rate = {**rate, "env": [[t, max(v, 0.5)] for t, v in rate["env"]]}
    return {"type": "particles", "kind": kind, "rate_hz": rate, "hz": list(hz), "decay_ms": list(decay), "q": q,
            "gain_jitter_db": jitter, "chirp_semitones": chirp, "regularity": reg, "spread": spread}


def flt(mode, hz, q=0.707, slope=12):
    return {"type": "filter", "mode": mode, "hz": hz, "q": q, "slope": slope}


bp = lambda hz, q=1.0: flt("bandpass", hz, q)
lp = lambda hz, q=0.707, slope=12: flt("lowpass", hz, q, slope)
hp = lambda hz, q=0.707, slope=12: flt("highpass", hz, q, slope)
rev = lambda size=0.15, mix=0.07, decay=220: {"type": "reverb", "size": size, "decay_ms": decay, "mix": mix, "damping": 0.5}
trans = lambda a=4, s=0: {"type": "transient", "attack_db": a, "sustain_db": s}
shaper = lambda d=4: {"type": "shaper", "drive_db": d, "curve": "tanh"}


def patch(name, layers, lufs=-18, seed=1, master=None, duration=None):
    p = {"name": name, "seed": seed, "duration": duration or "auto", "layers": layers,
         "master": {"fx": master if master is not None else [rev()], "normalize": {"lufs": lufs, "peak_db": -1}}}
    return p


def recipe(name, seed=1, **params):
    args = ["bun", "packages/cli/dist/main.js", "recipe", name, "--seed", str(seed), "--json"]
    for k, v in params.items():
        args += ["-p", f"{k}={v}"]
    r = subprocess.run(args, cwd=SFXER, capture_output=True, text=True, shell=False)
    if r.returncode != 0:
        raise SystemExit(f"recipe {name} failed: {r.stderr} {r.stdout}")
    d = json.loads(r.stdout)
    return d.get("patch", d)


def with_lufs(p, lufs, name=None):
    p.setdefault("master", {}).setdefault("normalize", {})["lufs"] = lufs
    p["master"]["normalize"]["peak_db"] = -1
    if name:
        p["name"] = name
    return p


K = [0.0, 1.0, -1.0, 0.5]  # per-variant nudge
click = lambda hz, ms, gain: L("contact", noise(), env([(0, 1), (ms, 0)]), gain, [bp(hz, 0.8)])
thump = lambda hz, ms, gain, color="brown": L("thump", noise(color), env([(0, 0), (1, 1), (ms, 0)]), gain, [lp(hz, slope=24)])
# A thud with its weight at `hz` and nothing under it: the thump above puts most of its energy below 100 Hz, which under a
# short hit is a drum (or, on small speakers, nothing at all). Bodies, soil and footfalls use this one
thud = lambda hz, ms, gain, id="thud", start=0: L(id, noise("pink"), env([(0, 0), (2, 1), (ms, 0)]), gain, [bp(hz, 0.6)], start=start)

flutter = lambda rate, depth: {"type": "gain", "db": {"random": {"rate_hz": rate, "depth": depth}, "base": 0}}


def voice(id, hz, ms, glide, vowel, shift, gain=0.0, start=0, rough=0.03, breath=-12, tilt=2600, drive=5):
    """A voiced call (a quack, a grunt): a jittering buzz that glides in pitch (`glide`: [(ms, semitones)]) through a
    mouth, plus breath noise through the same mouth. `vowel` is a human vowel letter or, for a voice that is not
    human, its own resonances as [(hz, q, gain_db)]. Returns its two layers."""
    amp = env([(0, 0), (min(30, ms * 0.2), 1), (ms * 0.6, 0.8), (ms, 0)], "linear")
    mouth = {"type": "formant", "shift_semitones": shift, "mix": 0.9}
    if isinstance(vowel, str):
        mouth["vowel"] = vowel
    else:
        mouth["bands"] = [{"hz": hz_, "q": q, "gain_db": db} for hz_, q, db in vowel]
    return [
        L(id, {"type": "osc", "shape": "saw", "hz": {"random": {"rate_hz": 70, "depth": hz * rough}, "base": hz},
               "pitch_semitones": env(glide, "linear")},
          amp, gain, [lp(tilt), mouth, shaper(drive), flutter(55, 3)], start=start),
        L(id + "_air", noise("pink"), amp, gain + breath, [mouth], start=start),
    ]


G = {}  # group -> list of patch builders (one per variant)


def group(name, count, lufs):
    def deco(fn):
        G[name] = [(lambda i=i: with_lufs(fn(i, K[i]), lufs, f"{name}_{i + 1}" if count > 1 else name)) for i in range(count)]
        return fn
    return deco


def reversed_group(name, source, lufs):
    """Group `name` is group `source` played backwards (sfxer's master.reverse), clip for clip: a close from its open,
    a release from its press. Never authored by itself, so the pair cannot drift apart."""
    def build(make, n):
        p = make()
        p["master"]["reverse"] = True
        return with_lufs(p, lufs, name + p["name"][len(source):])
    G[name] = [(lambda make=make, n=n: build(make, n)) for n, make in enumerate(G[source])]


# ---------------------------------------------------------------- blocks: place
@group("place_stone", 3, -19)
def _(i, k):
    return patch("", [
        L("body", modal("stone", 0.5 + 0.05 * k, 0.7, 0.12, modes=32), fx=[{"type": "eq", "low_db": 3, "high_db": 1}]),
        click(3000 + 400 * k, 10, -8),
        thud(230, 80, -3),
        L("knock", noise("pink"), env([(0, 1), (38, 0)]), -1, [bp(620 + 60 * k, 1.4)]),
        L("grit", parts("burst", env([(0, 260), (70, 0)]), (1400, 5200), (2, 14)), env([(0, 1), (90, 0)]), -17),
    ], seed=11 + i, master=[shaper(8), rev(0.12, 0.06, 180)])


@group("place_wood", 3, -19)
def _(i, k):
    return patch("", [
        L("body", modal("wood", 0.5 + 0.05 * k, 0.6, 0.22, modes=28), fx=[{"type": "eq", "low_db": 2, "high_db": 0}]),
        click(2100 + 250 * k, 7, -9),
        thump(190, 85, -5),
    ], seed=21 + i, master=[trans(3), rev(0.14, 0.07, 200)])


@group("place_soft", 3, -20)
def _(i, k):
    return patch("", [
        L("pat", noise("pink"), env([(0, 0), (2, 1), (110 + 10 * k, 0)]), 0,
          [hp(110), lp(env([(0, 1100 + 150 * k), (100, 260)]), 0.8)]),
        thud(280, 80, -6),
        L("scuff", noise(), env([(0, 1), (45, 0)]), -10, [bp(4500, 0.8)]),
        L("grit", parts("burst", env([(0, 420), (90, 0)]), (900, 6500), (3, 22), q=2), env([(0, 1), (130, 0)]), -2),
    ], seed=31 + i, master=[rev(0.1, 0.05, 150)])


@group("place_metal", 2, -19)
def _(i, k):
    return patch("", [
        L("body", modal("metal", 0.36 + 0.05 * k, 0.75, 0.86, modes=32)),
        click(4200, 6, -8),
        thump(210, 80, -2),
    ], seed=41 + i, master=[shaper(6), rev(0.14, 0.07, 200)])


@group("place_glass", 2, -20)
def _(i, k):
    return patch("", [
        L("body", modal("glass", 0.3 + 0.04 * k, 0.8, 0.55, modes=28)),
        click(5200, 5, -9),
        thump(240, 60, -10),
    ], seed=51 + i, master=[rev(0.14, 0.07, 200)])


@group("place_plant", 2, -23)
def _(i, k):
    return patch("", [
        L("rustle", parts("burst", env([(0, 320), (150, 0)]), (1800, 7500), (3, 16), q=2), env([(0, 1), (170, 0)]), 0),
        L("swish", noise("pink"), env([(0, 0), (15, 1), (120, 0)]), -6, [bp(env([(0, 2400), (110, 3600 + 300 * k)]), 1.2)]),
        thump(200, 60, -10),
    ], seed=61 + i, master=[rev(0.1, 0.05, 150)])


# ---------------------------------------------------------------- blocks: break
@group("break_stone", 3, -17)
def _(i, k):
    return patch("", [
        L("crack", modal("stone", 0.52 + 0.05 * k, 0.92, 0.12, modes=40), fx=[{"type": "eq", "low_db": 2, "high_db": 2}]),
        L("snap", noise(), env([(0, 1), (26, 0)]), -4, [bp(2600 + 300 * k, 0.7)]),
        thud(200, 130, -1),
        L("knock", noise("pink"), env([(0, 1), (55, 0)]), 0, [bp(560 + 50 * k, 1.2)]),
        L("debris", parts("burst", env([(0, 520), (110, 150), (380, 0)]), (700, 4600), (4, 30), q=3),
          env([(0, 1), (260, 0.5), (420, 0)], "linear"), -8),
        L("pebbles", parts("click", env([(20, 140), (330, 0)]), (1500, 6000), (1, 6)), env([(0, 1), (360, 0)], "linear"), -15),
    ], seed=71 + i, master=[shaper(8), rev(0.16, 0.08, 260)])


@group("break_wood", 3, -17)
def _(i, k):
    return patch("", [
        L("crack", modal("wood", 0.55 + 0.05 * k, 0.95, 0.1, modes=36), fx=[{"type": "eq", "low_db": 1, "high_db": 2}]),
        L("splinter", noise("crackle", env([(0, 2600), (160, 200)])), env([(0, 1), (190, 0)]), -6,
          [{"type": "resonator", "material": "wood", "size": 0.35 + 0.04 * k, "damping": 0.5, "mix": 0.8}]),
        L("snap", noise(), env([(0, 1), (14, 0)]), -6, [bp(3300, 0.8)]),
        thump(170, 120, -5),
        L("chips", parts("click", env([(10, 110), (260, 0)]), (900, 4200), (1, 8)), env([(0, 1), (300, 0)], "linear"), -14),
    ], seed=81 + i, master=[trans(4), shaper(3), rev(0.16, 0.08, 240)])


@group("break_soft", 3, -19)
def _(i, k):
    return patch("", [
        L("puff", noise("pink"), env([(0, 0), (3, 1), (170, 0)]), 0, [hp(100), lp(env([(0, 1800 + 200 * k), (150, 260)]), 0.8)]),
        thud(170, 130, -4),
        L("crumble", parts("burst", env([(0, 600), (100, 220), (330, 0)]), (400, 2800), (4, 34), q=2),
          env([(0, 1), (240, 0.5), (380, 0)], "linear"), -5),
        L("grains", parts("click", env([(10, 160), (300, 0)]), (1200, 5000), (1, 5)), env([(0, 1), (320, 0)], "linear"), -17),
    ], seed=91 + i, master=[shaper(3), rev(0.12, 0.06, 180)])


@group("break_metal", 2, -17)
def _(i, k):
    return patch("", [
        L("clang", modal("metal", 0.44 + 0.05 * k, 0.9, 0.7, modes=40)),
        L("snap", noise(), env([(0, 1), (12, 0)]), -6, [bp(4500, 0.8)]),
        thump(190, 110, -6),
        L("rattle", parts("ping", env([(15, 90), (280, 0)]), (1800, 6500), (8, 50)), env([(0, 1), (330, 0)], "linear"), -13),
    ], seed=101 + i, master=[shaper(6), rev(0.18, 0.09, 300)])


def hits(id, source, times, gain, amp=None, fx=None, pan=None):
    """`source` struck again at each of `times` [(ms, gain)], as the notes of one layer."""
    return {**L(id, source, amp, gain, fx, pan=pan), "notes": [{"at_ms": at, "gain_db": round(db, 1)} for at, db in times]}


def scattered(r, count, low, high, decay, peak=None, tilt=0.0):
    """A body as a resonator of `count` partials scattered over `low`..`high` Hz, no two of them in a ratio: short noise
    through it is a dry clack that starts on all of them at once. With a `peak` they fade by `tilt` dB per octave squared
    away from it and the higher ones die sooner. `decay` is the shortest and longest ring in ms."""
    partials = []
    for i in range(count):
        hz = low * (high / low) ** ((i + r.random()) / count)
        fade = tilt * math.log2(hz / peak) ** 2 if peak else 0
        gain = -fade - 9 * r.random()
        ring = (decay[0] + (decay[1] - decay[0]) * r.random()) * (min(1.3, (peak / hz) ** 0.5) if peak else (low / hz) ** 0.35)
        partials.append({"hz": round(hz), "gain_db": round(gain, 1), "decay_ms": round(ring, 1)})
    return partials


ringing = lambda partials, mix: {"type": "resonator", "modes": partials, "mix": mix}


def shard_times(r, early, span, falls):
    """When the pieces of a pane land and how loud: `early` of them within `span` ms of the crack, then the handfuls
    `falls` [(ms, count, spread ms, gain)], each piece bouncing now and then, sooner and softer every time."""
    times = [(round(4 + span * r.random() ** 1.4, 1), -9 * r.random()) for _ in range(early)]
    for at, count, spread, loudest in falls:
        for _ in range(count):
            ms, db, gap = at + spread * r.random() ** 1.8, loudest - 9 * r.random(), 16 + 20 * r.random()
            times.append((round(ms, 1), db))
            while r.random() < 0.45:
                ms, gap, db = ms + gap, gap * 0.6, db - 3 - 2 * r.random()
                times.append((round(ms, 1), db))
    return sorted(times)


# A pane goes in its own way each time: its cracks (ms, gain), the handfuls that land after it (see shard_times), and
# the seeds of their scatter and of their noise. The seeds were screened: some patterns fall like coins or ring like a chime
PANES = [
    ([(0, 0), (43, -1)], [(162, 8, 40, -6), (313, 5, 30, -10), (443, 7, 60, -13), (648, 3, 30, -18)], 326, 1026),
    ([(0, -5), (19, 0), (47, -9)], [(130, 5, 20, -7), (254, 12, 70, -7), (518, 5, 40, -14)], 1741, 1442),
    ([(0, -2), (31, 0)], [(119, 3, 20, -6), (205, 8, 55, -7), (416, 10, 70, -11), (691, 5, 40, -17)], 2343, 1045),
]


@group("break_glass", 3, -17)
def _(i, k):
    # A window pane smashed, dry, after CC0 recordings (freesound 540451, 566448): cracks that die in a few hundredths of
    # a second over a short dry knock (the pane's weight: without it the clip reads as a chime), then pieces that each land
    # as a click on many partials at once, with silence between them. No single decaying sines (droplets), no wash of noise
    # (a splash), nothing that rings past 50 ms (a chime) and no reverb
    cracks, falls, scatter, seed = PANES[i]
    r = random.Random(scatter)
    layers = [
        hits("crack", noise(), cracks, 0, env([(0, 1), (3, 0.55), (9, 0.24), (22, 0.1), (48, 0.03), (100, 0)]),
             [hp(2120), lp(11160), ringing(scattered(r, 33, 2000, 12500, (11, 31), 4600, 3.9), 0.77), shaper(0)]),
        hits("knock", noise("pink"), cracks, 3, env([(0, 1), (5, 0.4), (22, 0)]), [bp(650, 0.6)]),
    ]
    times = shard_times(r, 20, 160, falls)
    # Seven sizes of piece from left to right, each with its own partials
    for n in range(7):
        body = scattered(r, 8, 3118 * (1 + 0.13 * n), 12500, (12, 36), 3800 + 480 * n, 3.9)
        layers.append(hits(f"shard{n}", noise(), times[n::7], 1, env([(0, 1), (1.5, 0.35), (4.5, 0)]),
                           [hp(2300), lp(11500), ringing(body, 0.75)], pan=round(-0.45 + 0.15 * n, 2)))
    return patch("", layers, seed=seed, master=[shaper(9)])


@group("break_plant", 3, -22)
def _(i, k):
    return patch("", [
        L("snap", modal("wood", 0.16 + 0.03 * k, 0.9, 0.55, modes=16), gain=-3),
        L("rustle", parts("burst", env([(0, 480), (60, 200), (240, 0)]), (1600, 8000), (3, 18), q=2),
          env([(0, 1), (270, 0)], "linear"), 0),
        L("swish", noise("pink"), env([(0, 0), (10, 1), (150, 0)]), -7, [bp(env([(0, 3400), (140, 2000)]), 1.1)]),
    ], seed=121 + i, master=[rev(0.1, 0.05, 150)])


# ---------------------------------------------------------------- blocks: mining hits
@group("hit_plant", 3, -24)
def _(i, k):
    return patch("", [
        L("rustle", parts("burst", env([(0, 420), (40, 180), (190, 0)]), (1700, 7800), (3, 17), q=2),
          env([(0, 1), (210, 0)], "linear"), 0),
        L("swish", noise("pink"), env([(0, 0), (8, 1), (120, 0)]), -6, [bp(env([(0, 3000 + 300 * k), (110, 2100)]), 1.1)]),
        L("tap", modal("wood", 0.14 + 0.02 * k, 0.7, 0.6, modes=12), gain=-8),
    ], seed=126 + i, master=[rev(0.1, 0.05, 150)])


@group("hit_metal", 3, -18)
def _(i, k):
    return patch("", [
        L("body", modal("metal", 0.4 + 0.05 * k, 0.8, 0.8, modes=36)),
        click(4400 + 300 * k, 7, -7),
        thump(200, 90, -2),
    ], seed=131 + i, master=[shaper(6), rev(0.14, 0.07, 220)])


@group("hit_glass", 2, -19)
def _(i, k):
    # A tool on a pane that holds: a dry tick, the pane's dull body under it and a few hairline cracks creeping on for a
    # tenth of a second. It repeats several times a second, so nothing rings past 50 ms: the `modal` glass body it was is a bell
    r = random.Random(20 + i)
    creep = sorted((round(7 + 100 * r.random() ** 1.7, 1), -10 * r.random()) for _ in range(8))
    pane = scattered(r, 11, 1500 * (1 + 0.13 * i), 11500, (14, 46), 3300 + 600 * i, 3)
    hairline = scattered(r, 8, 3200, 11500, (5, 18), 5200, 5)
    body = scattered(r, 14, 350 * (1 + 0.1 * i), 1800, (12, 34))
    return patch("", [
        L("tick", noise(), env([(0, 1), (2.2, 0.4), (9, 0.06), (22, 0)]), 0, [hp(1500), lp(11000), ringing(pane, 0.9)]),
        L("edge", noise(), env([(0, 1), (1.5, 0.3), (6, 0)]), -3, [hp(3500), lp(10500)]),
        hits("creep", noise(), creep, 5, env([(0, 1), (1, 0.35), (3.2, 0)]), [hp(3000), lp(11000), ringing(hairline, 0.75)]),
        L("body", noise("pink"), env([(0, 1), (3, 0.5), (9, 0.1), (20, 0)]), 3, [hp(200), lp(3000), ringing(body, 0.85)]),
    ], seed=920 + i, master=[shaper(5)])


# ---------------------------------------------------------------- explosions, fuse
@group("explosion", 3, -14)
def _(i, k):
    return recipe("explosion", seed=161 + i, size=0.55 + 0.06 * k, debris=0.5, crack=0.7, brightness=0.55, wetness=0.3)


@group("fuse", 1, -25)
def _(i, k):
    return patch("", [
        L("hiss", noise(), env([(0, 0), (40, 1), (650, 0.8), (880, 0.05), (920, 0)], "linear"), 0,
          [hp(3200), {"type": "gain", "db": {"random": {"rate_hz": 45, "depth": 5}, "base": 0}}]),
        L("spit", parts("click", 70, (2500, 9000), (1, 5)), env([(0, 1), (650, 0.8), (880, 0.05), (920, 0)], "linear"), -8),
    ], seed=171, master=[rev(0.1, 0.05, 150)])


@group("fuse_hiss", 1, -26)
def _(i, k):
    # A length of fuse burning down: the hiss of the fuse clip going on, spitting unevenly
    p = patch("", [L("hiss", noise(), None, 0, [hp(3000), {"type": "gain", "db": {"random": {"rate_hz": 40, "depth": 5}, "base": 0}}]),
                   L("spit", parts("click", {"random": {"rate_hz": 3, "depth": 40}, "base": 62}, (2500, 9000), (1, 5)), None, -8),
                   L("flare", noise("pink"), None, -8, [bp({"random": {"rate_hz": 4, "depth": 700}, "base": 2300}, 0.9), {"type": "gain", "db": {"random": {"rate_hz": 6, "depth": 7}, "base": -4}}])],
              seed=172, master=[rev(0.1, 0.05, 150)], duration=4000)
    p["master"]["loop"] = True
    return p


@group("sizzle", 2, -20)
def _(i, k):
    # A lit fuse going under: a small plunge, a wet hiss that is gone in half a second, and the last bubbles over it. Lower and
    # wetter than the fuse's own dry hiss (nearly all of it over 8 kHz), and a third of the quench's length with none of its
    # crack: a spark goes out, not a blade. The hiss stays where it is, since a sinking one reads as a zap, and its flutter
    # is slow and shallow, since a deep fast one with clicks reads as gunfire
    long = 720
    return patch("", [
        L("plunge", noise("pink"), env([(0, 0), (6, 1), (90, 0)]), -8, [lp(900)]),
        L("hiss", noise(), env([(0, 0), (45, 1), (200, 0.75), (450, 0.32), (long, 0)]), 5,
          [hp(2400), lp(6500), flutter(24, 4), flutter(7, 3)]),
        L("wet", noise("pink"), env([(0, 0), (40, 1), (280, 0.45), (long * 0.85, 0)]), -6,
          [bp({"random": {"rate_hz": 13, "depth": 350}, "base": 1200}, 0.9), flutter(17, 5)]),
        L("spit", parts("burst", env([(0, 130), (300, 50), (long * 0.9, 5)]), (1800, 6000), (2, 9), jitter=10),
          env([(0, 0.6), (60, 1), (long * 0.9, 0)]), -12),
        L("bubbles", parts("bubble", env([(0, 60), (250, 70), (long + 100, 4)]), (380, 1900), (12, 45), chirp=6, jitter=10),
          env([(0, 0.5), (90, 1), (long + 120, 0)], "linear"), -6),
    ], seed=1755 + 14 * i, master=[rev(0.14, 0.06, 180)])


# ---------------------------------------------------------------- mobs
@group("mob_hit", 3, -17)
def _(i, k):
    return patch("", [
        L("slap", noise("pink"), env([(0, 1), (46, 0)]), 0, [bp(950 + 120 * k, 0.8)]),
        thud(300, 60, -1),
        L("flesh", noise("pink"), env([(0, 0), (5, 1), (120, 0)]), -6, [bp(520, 0.5)]),
        L("cloth", parts("burst", env([(0, 300), (60, 0)]), (700, 3000), (3, 14), q=2), env([(0, 1), (70, 0)]), -5),
        L("smack", noise(), env([(0, 1), (30, 0)]), -6, [hp(1400), lp(9000)]),
    ], seed=191 + i, master=[trans(4), shaper(4), rev(0.1, 0.05, 150)])


@group("mob_death", 2, -16)
def _(i, k):
    return patch("", [
        thud(260, 140, 0),
        L("slap", noise("pink"), env([(0, 1), (50, 0)]), -4, [bp(800, 0.9)]),
        L("smack", noise(), env([(0, 1), (24, 0)]), -9, [bp(3600, 0.8)]),
        L("breath", noise("pink"), env([(0, 0), (60, 1), (420, 0)]), -7,
          [bp(env([(0, 900 + 80 * k), (400, 260)]), 1.6)], start=40),
        thud(240, 120, -3, "fall", start=260 + 30 * i),
        L("fallslap", noise("pink"), env([(0, 1), (30, 0)]), -9, [bp(700, 0.9)], start=260 + 30 * i),
    ], seed=201 + i, master=[shaper(4), rev(0.16, 0.09, 300)])


@group("rock_mob_hit", 2, -17)
def _(i, k):
    return patch("", [
        L("body", modal("stone", 0.62 + 0.05 * k, 0.85, 0.2, modes=36)),
        click(2600, 12, -8),
        thud(210, 110, -2),
        L("knock", noise("pink"), env([(0, 1), (50, 0)]), 0, [bp(480, 1.2)]),
        L("grit", parts("burst", env([(0, 320), (140, 0)]), (900, 4500), (3, 22)), env([(0, 1), (170, 0)]), -11),
    ], seed=211 + i, master=[shaper(8), rev(0.16, 0.08, 240)])


@group("rock_mob_death", 1, -16)
def _(i, k):
    p = recipe("crumble", seed=221, length_ms=800, size=0.55, density=0.6, brightness=0.5)
    p["layers"].append(thud(190, 220, 0))
    p["master"]["fx"] = [shaper(8)] + list(p["master"].get("fx", []))
    p["layers"].append(L("crack", modal("stone", 0.7, 0.95, 0.1, modes=40), gain=-2))
    return p


@group("fire_mob_hit", 2, -18)
def _(i, k):
    return patch("", [
        L("sizzle", noise(), env([(0, 1), (30, 0.5), (190, 0)]), 0, [bp(env([(0, 5200 + 400 * k), (180, 2400)]), 0.9)]),
        L("crackle", parts("click", env([(0, 260), (170, 0)]), (2000, 8000), (1, 6)), env([(0, 1), (200, 0)], "linear"), -6),
        thump(230, 90, -2),
    ], seed=231 + i, master=[shaper(3), rev(0.12, 0.06, 180)])


@group("fire_mob_death", 1, -17)
def _(i, k):
    return patch("", [
        L("whoosh", noise("pink"), env([(0, 0), (30, 1), (520, 0)]), 0, [bp(env([(0, 3200), (500, 260)]), 1.2)]),
        L("hiss", noise(), env([(0, 0.8), (600, 0)]), -8, [hp(4000)]),
        L("crackle", parts("click", env([(0, 300), (450, 0)]), (1800, 8000), (1, 7)), env([(0, 1), (520, 0)], "linear"), -6),
        thump(200, 160, -3),
    ], seed=241, master=[shaper(3), rev(0.2, 0.1, 380)])


def squeak(hz, ms, up, down, gain):
    # A small animal's cry: a thin voice through a small mouth (resonances at 2.6 and 4.2 kHz). A bare triangle wave
    # gliding up and down, which this used to be, is a chiptune blip
    return voice("squeak", hz * 0.55, ms, [(0, 0), (ms * 0.3, up), (ms, down)], [(2600, 4, 0), (4200, 6, -6), (1500, 5, -8)], 0,
                 gain, rough=0.02, breath=-9, tilt=9000, drive=4)


@group("small_hit", 2, -19)
def _(i, k):
    return patch("", squeak(1500 + 250 * k, 110, 5, -4, -1) + [
        L("pat", noise(), env([(0, 1), (28, 0)]), 0, [bp(2600, 0.7)]),
        thump(280, 70, -3),
    ], seed=251 + i, master=[rev(0.1, 0.05, 150)])


@group("small_death", 1, -19)
def _(i, k):
    return patch("", squeak(1700, 260, 3, -12, -1) + [
        L("pat", noise(), env([(0, 1), (28, 0)]), 0, [bp(2400, 0.7)]),
        thump(260, 90, -3),
    ], seed=261, master=[rev(0.12, 0.06, 200)])


@group("fish_hit", 2, -19)
def _(i, k):
    return recipe("gore", seed=271 + i, kind="splat", size=0.22 + 0.05 * k, viscosity=0.3, weight=0.3, crunch=0, brightness=0.55)


# ---------------------------------------------------------------- player
@group("player_hurt", 3, -16)
def _(i, k):
    # After CC0 pain grunts and body hits (freesound 547197-547205, 719053, 685204): a fleshy thud at 200-800 Hz with
    # no ring under 100 Hz (that is the drum), then a quarter second of voice: a buzz that starts high and falls
    # about an octave, mouthed "ah" or "oh", swelling over 50 ms. Half of it is breath: a bare low buzz is a rude noise, not a voice
    vowel, shift = [("a", -2), ("o", 3), ("e", -3)][i]
    return patch("", [
        thud(330 + 30 * k, 50, 0),
        L("slap", noise("pink"), env([(0, 1), (22, 0)]), -6, [bp(1500 + 150 * k, 0.8)]),
        L("exhale", noise("pink"), env([(0, 0), (40, 1), (150, 0.6), (240, 0)], "linear"), -11, [bp(1900, 0.6)], start=18),
        L("cloth", parts("burst", env([(0, 300), (60, 0)]), (700, 3000), (3, 14), q=2), env([(0, 1), (70, 0)]), -11),
    ] + voice("grunt", 250 + 16 * k, 230 + 15 * i, [(0, 1), (40, 3), (120, -1), (245, -9)], vowel, shift, -1, start=18,
              rough=0.012, breath=-2, tilt=4500, drive=3),
        seed=281 + i, master=[hp(110), rev(0.1, 0.05, 150)])


@group("player_death", 1, -15)
def _(i, k):
    # The hurt drawn out: the same thud, then a groan that falls for two thirds of a second and runs out of breath,
    # and the body dropping (a soft double thump, not a drum)
    drop = lambda at, gain: [
        thud(260, 110, gain, f"drop{at}", start=at),
        L(f"dropslap{at}", noise("pink"), env([(0, 1), (30, 0)]), gain - 7, [bp(800, 0.8)], start=at),
    ]
    return patch("", [
        thud(320, 55, 0),
        L("slap", noise("pink"), env([(0, 1), (24, 0)]), -6, [bp(1400, 0.8)]),
        L("breath", noise("pink"), env([(0, 0), (200, 0.5), (500, 1), (900, 0)], "linear"), -9,
          [bp(env([(0, 1900), (880, 700)]), 0.7)], start=60),
    ] + voice("groan", 215, 620, [(0, 2), (50, 3), (200, -1), (620, -12)], "a", -2, -1, start=18, rough=0.012, breath=-2,
              tilt=4500, drive=3) + drop(640, -3) + drop(790, -9),
        seed=291, master=[hp(100), rev(0.3, 0.14, 600)])


@group("eat", 3, -20)
def _(i, k):
    # After CC0 references (freesound 682095, 699846): a bite is one crunch that grows over ~120 ms and crackles on
    # for 300-400 ms, bright (centroid 4.5-9 kHz), not a row of short knocks; a softer chew follows
    def crunch(at, ms, gain, hz):
        return [
            L(f"crackle{at}", noise("crackle", env([(0, 900), (ms * 0.35, 6500), (ms, 600)])),
              env([(0, 0.25), (ms * 0.4, 1), (ms, 0)], "linear"), gain,
              [hp(1400), bp(hz, 0.4), {"type": "gain", "db": {"random": {"rate_hz": 80, "depth": 8}, "base": 0}}], start=at),
            L(f"bits{at}", parts("burst", env([(0, 250), (ms * 0.4, 800), (ms, 0)]), (2500, 11000), (1, 9), q=2, jitter=16),
              env([(0, 0.4), (ms * 0.4, 1), (ms, 0)], "linear"), gain - 2, start=at),
        ]
    return patch("", crunch(0, 250 + 20 * k, 0, 5200 + 500 * k) + crunch(300 + 25 * k, 170, -6, 4200)
                 + [L("snap", noise(), env([(0, 0), (1, 1), (16, 0)]), -8, [bp(3400, 0.7)])],
                 seed=301 + i, master=[rev(0.08, 0.04, 120)])


@group("drink", 2, -21)
def _(i, k):
    return patch("", [
        L("gulp", parts("bubble", 8.5 + 1.5 * k, (230, 520), (45, 90), chirp=7, reg=0.85, jitter=4, spread=0.2),
          env([(0, 1), (360, 1), (430, 0)], "linear"), 0),
        L("wet", noise("pink"), env([(0, 0), (30, 0.7), (420, 0)]), -3,
          [bp({"random": {"rate_hz": 9, "depth": 900}, "base": 2600}, 1.2)]),
        L("lips", parts("bubble", 30, (1800, 5200), (4, 14), chirp=5), env([(0, 1), (400, 0)], "linear"), -6),
    ], seed=311 + i, master=[rev(0.08, 0.04, 120)])


@group("heal", 1, -21)
def _(i, k):
    return recipe("magic", seed=321, kind="heal", length_ms=520, pitch_semitones=2, darkness=0.05, brightness=0.6, wetness=0.3)


@group("tool_break", 2, -17)
def _(i, k):
    return patch("", [
        L("snap", modal("wood", 0.36 + 0.05 * k, 1.0, 0.25, modes=30)),
        L("clink", modal("metal", 0.24, 0.9, 0.75, modes=28), gain=-5, start=18),
        L("crack", noise(), env([(0, 1), (18, 0)]), -4, [bp(3600, 0.8)]),
        L("bits", parts("click", env([(20, 120), (260, 0)]), (1500, 6500), (1, 8)), env([(0, 1), (300, 0)], "linear"), -11),
        thump(200, 90, -6),
    ], seed=331 + i, master=[trans(4), shaper(3), rev(0.16, 0.08, 260)])


@group("splash", 3, -19)
def _(i, k):
    # After CC0 references (freesound 398039, 404829, 444017, 444019, 829676) and their spectrograms: a body entering
    # water is a full-band slap and a low plunge, a dip, then a second surge as the cavity closes and the crown falls
    # back, and drips for most of a second. The energy sits at 400 Hz-6 kHz (centroid 2-3 kHz, not hiss): a wash of
    # noise over bubbles that ring at 300-3600 Hz. The two surges with the dip between them, each opened by its own
    # slap, are what keeps the bubbles from reading as a steady magic shimmer
    back = 270 + 40 * i
    surge = lambda top, low: env([(0, 0), (15, top), (100, low), (back, 0.75 * top), (back + 200, low), (950, 0)], "linear")
    crack = lambda at, gain, top: L(f"crack{at}", noise(), env([(0, 0), (2, 1), (16, 0.3), (80, 0)]), gain,
                                    [hp(300), lp(env([(0, top), (80, 2000)]), 0.7)], start=at)
    return patch("", [
        L("slap", noise("pink"), env([(0, 0), (3, 1), (60, 0.3), (130, 0)]), 4, [bp(900 + 100 * k, 0.45)]),
        crack(0, -3, 11000), crack(back - 20, -8, 8000),
        L("plunge", noise("brown"), env([(0, 0), (8, 1), (170, 0)]), 4, [lp(220, slope=24)]),
        L("wash", noise("pink"), surge(1, 0.15), 1,
          [bp({"random": {"rate_hz": 14, "depth": 700}, "base": 1800 + 150 * k}, 0.4), flutter(38, 6)]),
        L("gulp", parts("bubble", env([(0, 60), (260, 25), (420, 0)]), (260, 900), (35, 110), chirp=7, jitter=8),
          env([(0, 1), (460, 0)], "linear"), -3, start=35),
        L("bubbles", parts("bubble", env([(0, 650), (90, 130), (back, 560), (back + 200, 110), (950, 0)]), (700, 3600),
                           (5, 26), chirp=6, jitter=14), surge(1, 0.25), -3),
        L("spray", parts("burst", env([(0, 800), (100, 200), (back, 650), (800, 0)]), (2200, 8500), (2, 14), q=1.5,
                         jitter=14), surge(1, 0.2), -7),
        L("drips", parts("bubble", env([(0, 8), (300, 22), (1100, 0)]), (1200, 4200), (6, 22), chirp=8, jitter=10),
          env([(0, 1), (1150, 0)], "linear"), -11, start=250),
    ], seed=21, master=[rev(0.25, 0.12, 420)])


@group("throw", 2, -24)
def _(i, k):
    return recipe("whoosh", seed=351 + i, length_ms=190 + 20 * i, peak=0.4, speed=0.7, tonal=0.1, pan_sweep=0.2, brightness=0.55)


@group("bow_shoot", 3, -21)
def _(i, k):
    # An arrow let go: the limbs' soft thump in the bow hand, then one narrow band of air that swells for a tenth of a second,
    # brightens as the arrow passes and sinks as it goes. All of it noise: the plucked string this used to have rang like a
    # guitar's. A wide band, a hard start or a louder thump makes it a drum hit or a whip's crack
    peak, end = 88 + 8 * k, 400 + 25 * k
    gust = env([(0, 0), (peak * 0.35, 0.22), (peak * 0.7, 0.7), (peak, 1), (peak + (end - peak) * 0.3, 0.5),
                (peak + (end - peak) * 0.65, 0.15), (end, 0)], "linear")
    return patch("", [
        thud(210 + 15 * k, 75, -14),
        L("whoosh", noise("pink"), gust, 0, [bp(env([(0, 600), (peak, 1500 + 130 * k), (end, 420)]), 2.1), flutter(30, 3)]),
        L("air", noise(), gust, -25, [hp(3500), lp(env([(0, 6000), (peak, 11000), (end, 4000)]))]),
    ], seed=361 + i, master=[hp(100), rev(0.15, 0.06, 220)])


# ---------------------------------------------------------------- guard blocks
# A blow turned by a raised guard (an item's `guard.sound`). It is heard while a fight is on, over the mob's hit, so it is
# leveled with the body hits and starts on the contact like them; the body behind it says what took the blow


@group("shield_block", 3, -17)
def _(i, k):
    # A wooden shield: a broad board struck flat, held in the arm so it barely rings. A dry knock at 500-1000 Hz
    # (planks, not a drum skin: little under 200 Hz and no ringing low mode), a short slap of the face, a crack of the
    # edge of the blow and a split-second rattle of the rim. A board with its low end boosted read as a drum hit
    return patch("", [
        L("board", modal("wood", 0.44 + 0.03 * k, 0.9, 0.85, modes=30), fx=[{"type": "eq", "low_db": -4, "high_db": 2}]),
        L("knock", noise("pink"), env([(0, 0), (1, 1), (45, 0)]), 0, [bp(640 - 40 * k, 1.0)]),
        L("splinter", noise("crackle", env([(0, 2400), (60, 600)])), env([(0, 1), (70, 0)]), -8,
          [{"type": "resonator", "material": "wood", "size": 0.3 + 0.03 * k, "damping": 0.6, "mix": 0.8}]),
        thud(240, 70, -9),
        L("slap", noise("pink"), env([(0, 1), (16, 0)]), -4, [bp(1800 + 150 * k, 0.8)]),
        click(3400 + 200 * k, 5, -9),
        L("rim", parts("click", env([(4, 120), (90, 0)]), (900, 3200), (2, 9)), env([(0, 1), (110, 0)], "linear"), -14),
    ], seed=901 + i, master=[hp(140), shaper(9), rev(0.12, 0.06, 180)])


@group("shield_block_metal", 3, -17)
def _(i, k):
    # A metal shield: a dished plate struck hard, a bright clang held short by the arm behind it (shorter and lower
    # than a mining hit on metal, wider than a blade), the blow's thud under it and the boss rattling
    return patch("", [
        L("plate", modal("metal", 0.62 + 0.05 * k, 0.85, 0.85, modes=40)),
        click(3600 + 300 * k, 6, -6),
        thud(200, 110, -1),
        L("boss", noise("pink"), env([(0, 0), (2, 1), (50, 0)]), -5, [bp(620 + 40 * k, 1.4)]),
        L("rattle", parts("ping", env([(10, 70), (180, 0)]), (1600, 5200), (6, 30), jitter=12), env([(0, 1), (220, 0)], "linear"), -17),
    ], seed=911 + i, master=[shaper(6), rev(0.14, 0.07, 220)])


@group("blade_parry", 3, -18)
def _(i, k):
    # A blade turning a blow: steel on steel, the edge catching the other with a sharp hit and grinding along it for a
    # tenth of a second or two (stick-slip through a metal resonator, high and bright, its slips speeding up as the edges
    # part) while the blade rings out under it, almost nothing under 300 Hz. A long, lightly damped ring alone read as a
    # bell: the scrape has to carry it
    return patch("", [
        L("ring", modal("metal", 0.26 + 0.03 * k, 0.95, 0.6, modes=36), gain=-4),
        click(5200 + 300 * k, 5, -4),
        L("scrape", {"type": "friction", "rate_hz": env([(0, 700 + 80 * k), (220, 2400)], "linear"), "roughness": 0.8,
                     "grain_ms": [0.05, 0.4], "cascade": 0.6, "gain_jitter_db": 10},
          env([(0, 0), (6, 1), (130 + 20 * i, 0.7), (260 + 20 * i, 0)], "linear"), 2,
          [{"type": "resonator", "material": "metal", "size": 0.18 + 0.02 * k, "damping": 0.7, "mix": 0.6}, hp(1500), lp(10000)],
          start=4),
        L("hiss", noise(), env([(0, 0), (8, 1), (200 + 20 * i, 0)]), -12, [bp(env([(0, 3500), (220, 6500)]), 1.2)], start=4),
        thud(320, 60, -10),
    ], seed=921 + i, master=[hp(250), shaper(4), rev(0.14, 0.07, 220)])


# ---------------------------------------------------------------- item uses
@group("bucket_fill", 2, -21)
def _(i, k):
    return patch("", [
        L("scoop", noise("pink"), env([(0, 0), (30, 1), (260, 0)]), 0, [bp(env([(0, 700), (240, 2600 + 200 * k)]), 1.4)]),
        L("bubbles", parts("bubble", env([(0, 70), (300, 0)]), (450, 2400), (12, 40), chirp=7), env([(0, 1), (330, 0)], "linear"), -5),
        L("pail", modal("metal", 0.4, 0.4, 0.75, modes=16), gain=-12, start=20),
    ], seed=371 + i, master=[rev(0.14, 0.07, 220)])


@group("bucket_pour", 2, -21)
def _(i, k):
    return patch("", [
        L("pour", noise("pink"), env([(0, 0), (20, 1), (380, 0)]), 0, [bp(env([(0, 2800 + 200 * k), (360, 650)]), 1.3)]),
        L("spray", parts("burst", env([(0, 380), (380, 0)]), (1500, 6000), (3, 20), q=2), env([(0, 1), (400, 0)], "linear"), -9),
        L("bubbles", parts("bubble", env([(60, 90), (460, 0)]), (350, 1800), (14, 48), chirp=8), env([(0, 1), (500, 0)], "linear"), -6),
    ], seed=381 + i, master=[rev(0.16, 0.08, 260)])


@group("ignite", 2, -19)
def _(i, k):
    # The fire catching: no flint of its own (the strike group is the attempt), a whoomp a tenth of a second in
    at = 100
    return patch("", [
        L("whoomp", noise("pink"), env([(0, 0), (60, 1), (380, 0)]), 0,
          [lp(env([(0, 300), (70, 1700 + 200 * k), (360, 380)]), 0.9)], start=at),
        L("crackle", parts("click", env([(0, 60), (200, 140), (420, 0)]), (1200, 6000), (1, 8)),
          env([(0, 1), (440, 0)], "linear"), -6, start=at + 25),
        L("flare", noise(), env([(0, 0), (50, 1), (300, 0)]), -12, [hp(4500)], start=at),
    ], seed=391 + i, master=[shaper(3), rev(0.14, 0.07, 240)])


@group("strike", 2, -21)
def _(i, k):
    # After CC0 flint and lighter strikes (freesound 539973, 786127, 175524): a gritty scrape that builds for
    # 80 ms at 3-8 kHz and ends in the snap of stone on steel, which barely rings (a clear ring reads as a little bell) while sparks tick
    snap = 85 + 10 * i
    grit = env([(0, 0), (8, 0.4), (snap - 15, 1), (snap + 10, 0.2), (snap + 40, 0)], "linear")
    return patch("", [
        L("scrape", noise(), grit, 3, [bp(env([(0, 2600), (snap, 6500 + 400 * k)]), 1.0), flutter(120, 9)]),
        L("grit", noise("crackle", env([(0, 1200), (snap, 4500)])), grit, -1, [hp(2000)]),
        L("flint", modal("stone", 0.14 + 0.02 * k, 1.0, 0.88, modes=20), gain=-5, start=snap),
        L("steel", modal("metal", 0.12, 0.9, 0.93, hz=2300 + 150 * k, modes=10), gain=-15, start=snap),
        L("snap", noise(), env([(0, 1), (5, 0)]), -4, [bp(5200 + 400 * k, 0.8)], start=snap),
        L("sparks", parts("click", env([(0, 320), (120, 0)]), (3000, 9500), (1, 4)), env([(0, 1), (140, 0)]), -8, start=snap),
    ], seed=396 + i, master=[rev(0.1, 0.05, 150)])


@group("plop", 2, -22)
def _(i, k):
    # After a CC0 puddle splash (freesound 841834): something small crossing the surface is a short wet slap at
    # 800 Hz-3 kHz, one hollow bloop and a few late drips, not a single pure blip
    return patch("", [
        L("slap", noise("pink"), env([(0, 0), (2, 1), (50, 0)]), 2, [bp(1400 + 150 * k, 0.5)]),
        L("bloop", parts("bubble", 16, (380 + 50 * k, 620), (40, 80), chirp=8, reg=0.9, jitter=3, spread=0.2),
          env([(0, 1), (90, 1), (130, 0)], "linear"), -11, start=12),
        L("bubbles", parts("bubble", env([(0, 260), (90, 80), (300, 0)]), (800, 3200), (5, 22), chirp=6, jitter=12),
          env([(0, 1), (330, 0)], "linear"), -2),
        L("spray", parts("burst", env([(0, 400), (120, 0)]), (2200, 7500), (2, 12), q=1.5), env([(0, 1), (140, 0)]), -12),
        L("drips", parts("bubble", env([(0, 18), (360, 0)]), (1400, 3800), (6, 20), chirp=8),
          env([(0, 1), (380, 0)], "linear"), -10, start=110),
    ], seed=346 + i, master=[rev(0.16, 0.08, 260)])


@group("lava_bubble", 3, -24)
def _(i, k):
    # A thick bubble giving way: a low, slow gloop that rises as the hole opens, the soft slap of the skin and a little
    # sputter of the gas; far heavier than water, so nothing above 2 kHz but a breath
    return patch("", [
        L("gloop", {"type": "osc", "shape": "sine", "hz": env([(0, 92 + 14 * k), (60, 128 + 16 * k), (170, 250 + 30 * k)])},
          env([(0, 0), (14, 1), (90, 0.7), (190, 0)]), -13),
        L("mud", noise("brown"), env([(0, 0), (20, 1), (110, 0.6), (240, 0)]), 2, [bp(env([(0, 190), (170, 430 + 40 * k)]), 0.8)]),
        L("slap", noise("pink"), env([(0, 0), (4, 1), (70, 0)]), 3, [bp(620 + 90 * k, 0.6)], start=46),
        L("glop", parts("bubble", env([(0, 40), (160, 14), (330, 0)]), (190, 760), (22, 70), chirp=5, jitter=10),
          env([(0, 1), (340, 0)], "linear"), 1, start=60),
        L("gas", noise("pink"), env([(0, 0), (30, 1), (260, 0)]), -6, [bp(1500, 0.6)], start=50),
    ], seed=3301 + i, master=[lp(2600), rev(0.14, 0.07, 260)])


@group("till", 2, -21)
def _(i, k):
    return patch("", [
        L("scrape", noise("pink"), env([(0, 0), (20, 1), (150, 0.6), (240, 0)], "linear"), 0,
          [bp(env([(0, 500), (120, 1500 + 150 * k), (230, 700)]), 1.1),
           {"type": "gain", "db": {"random": {"rate_hz": 55, "depth": 5}, "base": 0}}]),
        L("grit", parts("burst", env([(0, 380), (230, 0)]), (600, 3600), (3, 20), q=2), env([(0, 1), (250, 0)], "linear"), -6),
        thump(150, 90, -4),
    ], seed=401 + i, master=[rev(0.1, 0.05, 150)])


@group("harvest", 2, -20)
def _(i, k):
    return patch("", [
        L("pluck", modal("wood", 0.2 + 0.02 * k, 0.9, 0.3, modes=16)),
        L("rustle", parts("burst", env([(0, 420), (140, 0)]), (1800, 7500), (3, 16), q=2), env([(0, 1), (160, 0)], "linear"), -3),
        L("pop", modal("bell", 0.1, 0.5, 0.85, hz=1318.5 * (1.122 if i else 1.0), modes=6), gain=-12, start=35),
        thump(260, 60, -6, "pink"),
    ], seed=411 + i, master=[shaper(6), rev(0.12, 0.07, 200)])


# ---------------------------------------------------------------- doors, stations
@group("door_open", 2, -20)
def _(i, k):
    p = recipe("door", seed=421 + i, kind="creak", material="wood", size=0.5, force=0.5, length_ms=380, wetness=0.15)
    p["layers"].insert(0, L("latch", modal("wood", 0.42, 0.7, 0.2, modes=20), gain=-4))
    p["layers"].insert(1, thump(220, 70, -6, "pink"))
    p["master"]["fx"] = [shaper(8)] + list(p["master"].get("fx", []))
    return p


@group("door_close", 2, -19)
def _(i, k):
    # A board door shutting on its frame, after a CC0 wooden door clattering shut (freesound 349266, which AudioSet
    # hears as "Door", "Slam", "Thunk"): a bright crack as the panel meets the stop that drops at once to a woody body
    # at 180-350 Hz (centroid ~700 Hz, two thirds of the energy under 500 Hz, tonal), a second knock ~55 ms later as
    # the panel bounces back onto the frame and the latch catches, and the room after it, ~350 ms in all. The wood
    # bodies are heavily damped with few modes and nothing is kept under 100 Hz: sfxer's `door` recipe with
    # kind=close rang a hollow body for half a second at 1.3-4.2 kHz over a 76 Hz sine boom, a metal clang
    second = 52 + 8 * i
    return patch("", [
        L("crack", noise(), env([(0, 1), (12, 0)], "linear"), -2, [bp(2600 + 200 * k, 0.7)]),
        L("panel", modal("wood", 0.75 + 0.05 * k, 0.75, 0.35, modes=16), gain=0, fx=[lp(1600)]),
        L("board", modal("wood", 0.5 + 0.04 * k, 0.8, 0.4, modes=14), gain=-2, fx=[lp(2200)]),
        L("knock", noise("pink"), env([(0, 1), (40, 0)]), -3, [bp(330 + 30 * k, 1.2)]),
        thud(190, 110, -2),
        L("latch", modal("wood", 0.6 + 0.04 * k, 0.7, 0.4, modes=14), gain=-3, start=second, fx=[lp(1800)]),
        L("latch_crack", noise(), env([(0, 1), (8, 0)], "linear"), -10, [bp(3200, 0.8)], start=second),
        thud(220, 80, -5, "latch_thud", start=second),
    ], seed=431 + i, master=[hp(100), shaper(6), rev(0.3, 0.14, 340)])


@group("chest_locked", 2, -20)
def _(i, k):
    # A hand on a chest that stays shut: the lid jumps against its latch four times in the rattle's half second, each a
    # wooden knock with the small iron hasp ticking after it, and settles. Dry and close, with nothing under 100 Hz
    knocks = [(0, 0), (92 + 8 * i, -3), (186 - 6 * i, -2), (300 + 10 * i, -8)]
    layers = []
    for at, gain in knocks:
        layers += [
            L(f"lid{at}", modal("wood", 0.46 + 0.04 * k, 0.75, 0.4, modes=14), gain=gain, start=at, fx=[lp(2600)]),
            thud(240 + 20 * k, 60, gain - 4, f"box{at}", start=at),
            L(f"hasp{at}", modal("metal", 0.12 + 0.01 * k, 0.7, 0.7, modes=12), gain=gain - 11, start=at + 14, fx=[lp(5200)]),
        ]
    return patch("", layers, seed=441 + i, master=[hp(100), shaper(5), rev(0.2, 0.08, 220)])


@group("quench", 3, -18)
def _(i, k):
    # Hot metal into water: the crack of the first steam, a wet roar that sputters, and a boil that thins out to single
    # bubbles while the hiss sinks. Two to two and a half seconds
    long = 2150 + 200 * k
    return patch("", [
        L("crack", noise(), env([(0, 0), (2, 1), (60, 0.25), (170, 0)]), 2, [bp(env([(0, 7500), (150, 3200)]), 0.6), trans(5)]),
        L("spit", parts("burst", env([(0, 130), (450, 45), (long * 0.8, 4)]), (2200, 7500), (2, 9), jitter=14),
          env([(0, 1), (500, 0.6), (long * 0.85, 0)]), -6),
        L("hiss", noise(), env([(0, 0), (25, 1), (400, 0.75), (1200, 0.38), (long * 0.8, 0.12), (long, 0)], "linear"), 2,
          [bp(env([(0, 6800), (700, 4300 + 350 * k), (long, 2500)]), 0.7), flutter(26, 5), flutter(5, 3)]),
        L("wet", noise("pink"), env([(0, 0), (40, 1), (500, 0.5), (long * 0.75, 0)]), -4,
          [bp({"random": {"rate_hz": 13, "depth": 420}, "base": 1250 + 120 * k}, 1.1), flutter(17, 6)]),
        L("boil", parts("bubble", env([(0, 90), (500, 60), (1300, 22), (long, 2)]), (320, 2100), (12, 48), chirp=7, jitter=14),
          env([(0, 0.7), (150, 1), (long * 0.7, 0.45), (long + 150, 0)], "linear"), -10),
        L("plunge", noise("pink"), env([(0, 0), (6, 1), (140, 0)]), -4, [lp(850)]),
    ], seed=1451 + 7 * i, master=[rev(0.22, 0.1, 420)])


@group("pour", 1, -21)
def _(i, k):
    return patch("", [
        L("stream", noise("pink"), env([(0, 0), (80, 1), (520, 0.9), (700, 0)], "linear"), 0,
          [bp({"random": {"rate_hz": 7, "depth": 250}, "base": 750}, 1.2)]),
        L("glug", parts("bubble", 26, (160, 620), (25, 70), chirp=5, jitter=8), env([(0, 0), (60, 1), (560, 1), (700, 0)], "linear"), -4),
        L("sizzle", noise(), env([(0, 0), (150, 1), (700, 0)], "linear"), -13, [hp(4200)]),
    ], seed=461, master=[rev(0.14, 0.07, 240)])


@group("bellows", 2, -23)
def _(i, k):
    return patch("", [
        L("air", noise("pink"), env([(0, 0), (70, 1), (260, 0.6), (400, 0)], "linear"), 0,
          [bp(env([(0, 380), (120, 1250 + 150 * k), (390, 320)]), 1.0)]),
        L("leather", modal("membrane", 0.7, 0.3, 0.6, modes=10), gain=-9),
    ], seed=471 + i, master=[rev(0.12, 0.06, 200)])


# ---------------------------------------------------------------- UI and rewards
def button_click(size, seed):
    # After CC0 button clicks (freesound 671105, 670266, 773604): 15-50 ms, a hard tick at 2-5 kHz on a small
    # plastic body, with a little knuckle of low-mid under it and no pitch to speak of (a tone is the retro beep)
    return patch("", [
        L("body", modal("plastic", size, 0.8, 0.8, modes=20), fx=[{"type": "eq", "low_db": -2, "high_db": 3}]),
        L("tick", noise(), env([(0, 1), (4, 0)]), 0, [bp(4000, 0.6)]),
        L("knuckle", noise("pink"), env([(0, 0), (1, 1), (22, 0)]), -9, [bp(480, 0.7)]),
    ], seed=seed, master=[rev(0.06, 0.03, 60)])


@group("ui_click", 2, -26)
def _(i, k):
    # A slot move in the panel: the buttons' click, a size smaller
    return button_click(0.16 + 0.03 * i, 481 + i)


@group("ui_open", 1, -24)
def _(i, k):
    # After CC0 bag and cloth recordings (freesound 568992, 530484, 494789): opening a pack is a third of a second
    # of cloth friction, low and soft (most of it at 200-800 Hz, centroid under 1 kHz), that swells to a peak at
    # 150 ms and flaps once more, with a small clasp let go at the start. ui_close is this clip reversed (below), so
    # the reverb is kept very short: its tail is what the close starts with
    swell = env([(0, 0), (50, 0.6), (150, 1), (225, 0.3), (290, 0.6), (370, 0)], "linear")
    return patch("", [
        L("rustle", noise("pink"), swell, -4,
          [bp({"random": {"rate_hz": 18, "depth": 380}, "base": 900}, 0.5), lp(3800), flutter(90, 14)]),
        L("body", noise("pink"), swell, -8, [bp(340, 0.7), flutter(35, 6)]),
        L("fibers", parts("burst", env([(0, 300), (150, 900), (370, 0)]), (400, 3200), (2, 10), q=1.5, jitter=18), swell, 0),
        L("scrape", noise("crackle", env([(0, 600), (150, 1800), (370, 300)])), swell, -6, [bp(1200, 0.6)]),
        L("clasp", modal("wood", 0.2, 0.45, 0.7, modes=12), gain=-9, start=25),
        L("flap", modal("membrane", 0.5, 0.2, 0.85, modes=8), gain=-10, start=140),
    ], seed=491, master=[rev(0.06, 0.03, 70)])


reversed_group("ui_close", "ui_open", -24)


@group("craft", 2, -19)
def _(i, k):
    root = 1046.5 * (1.0 if i == 0 else 1.122)
    return patch("", [
        L("knock", modal("wood", 0.42, 0.7, 0.3, modes=24)),
        thump(200, 80, -6),
        L("tink", modal("bell", 0.15, 0.8, 0.62, hz=root, modes=8), gain=-5, start=25),
        L("tink2", modal("bell", 0.15, 0.8, 0.55, hz=root * 1.4983, modes=8), gain=-4, start=105),
        L("sparkle", parts("ping", env([(90, 70), (330, 0)]), (4000, 9500), (12, 50)), env([(0, 1), (380, 0)], "linear"), -18),
    ], seed=511 + i, master=[trans(3), rev(0.18, 0.1, 380)])


@group("waystone_discover", 1, -18)
def _(i, k):
    up = 3  # semitones above the first take, which sat too low
    p = recipe("magic", seed=521, kind="shimmer", length_ms=1100, pitch_semitones=up, darkness=0.05, brightness=0.65, wetness=0.4)
    p["layers"].append({"id": "chime", "source": modal("bell", 0.2, 0.7, 0.1, hz=round(523.25 * 2 ** (up / 12), 2), modes=8),
                        "gain_db": -2, "fx": [],
                        "notes": [{"at_ms": 0, "semitones": 0}, {"at_ms": 90, "semitones": 7}, {"at_ms": 180, "semitones": 12},
                                  {"at_ms": 270, "semitones": 19, "gain_db": 1}]})
    return p


@group("museum_complete", 1, -18)
def _(i, k):
    # A finished dinosaur: a small pleased "ta-da" on a mallet instrument - three quick notes up a major chord, then the
    # octave struck with its third and left to ring, a soft wooden knock under the first and a little glitter on the last
    root = 659.25  # E5
    step = lambda id, semitones, at, gain, damp: [
        L(id, modal("wood", 0.3, 0.55, damp, hz=round(root * 2 ** (semitones / 12), 2), modes=6), gain=gain, start=at),
        L(id + "_ring", modal("bell", 0.15, 0.45, damp + 0.2, hz=round(2 * root * 2 ** (semitones / 12), 2), modes=5),
          gain=gain - 9, start=at)]
    return patch("", [
        thud(220, 70, -12),
        *step("do", 0, 0, -3, 0.35), *step("mi", 4, 95, -3, 0.35), *step("sol", 7, 190, -2, 0.3),
        *step("top", 12, 330, 0, 0.1), *step("third", 16, 345, -5, 0.15),
        L("glitter", parts("ping", env([(0, 40), (350, 0)]), (4500, 9000), (10, 40)), env([(0, 1), (420, 0)], "linear"), -22,
          start=350),
    ], seed=541, master=[hp(150), rev(0.2, 0.12, 450)])


@group("waystone_travel", 1, -17)
def _(i, k):
    # After CC0 warp and spell whooshes (freesound 735062, 876167, 683178): air that swells for half a second while
    # it brightens (500 Hz up to 4 kHz), breaks into sparkle at the peak and falls away softly. No struck body and no
    # low end: a bell or a low-passed thump under it is the pot hit under water
    peak = 480
    rise = env([(0, 0), (150, 0.12), (360, 0.55), (peak, 1), (peak + 90, 0.45), (1150, 0)], "linear")
    tone = lambda hz, gain: L(f"tone{hz}", {"type": "osc", "shape": "triangle", "hz": hz, "unison": 7, "detune_cents": 30,
                                            "pitch_semitones": env([(0, -5), (peak, 2), (1150, 3)], "linear")},
                              rise, gain, [{"type": "chorus", "rate_hz": 0.7, "depth_ms": 3, "delay_ms": 14, "mix": 0.5}])
    return patch("", [
        L("swell", noise("pink"), rise, 0,
          [bp(env([(0, 500), (300, 1300), (peak, 4200), (1150, 2200)]), 1.2), flutter(9, 3)]),
        L("air", noise(), rise, -14, [hp(4500), lp(env([(0, 6000), (peak, 14000), (1150, 6000)]))]),
        tone(660, -11), tone(990, -14),
        L("sparkle", parts("ping", env([(0, 3), (300, 35), (peak, 130), (peak + 200, 45), (1100, 0)]), (2600, 9500), (15, 70),
                           chirp=2, jitter=12), env([(0, 0.3), (peak, 1), (1200, 0)], "linear"), -10),
        L("glint", parts("ping", env([(0, 60), (260, 0)]), (5000, 12000), (8, 30), chirp=3, jitter=10),
          env([(0, 1), (300, 0)], "linear"), -13, start=peak - 20),
    ], seed=531, master=[hp(170), {"type": "reverb", "size": 0.6, "decay_ms": 1100, "mix": 0.26, "damping": 0.35}])


# ---------------------------------------------------------------- duck
# A duck's bill, not a mouth: the nasal band near 2 kHz, a weaker one below it and a little edge above
BILL = [(2050, 5, 0), (1350, 6, -5), (3000, 8, -10)]


def quack(at, hz, ms, gain, id="quack"):
    # After CC0 duck recordings (freesound 719110, 791152, 418509, 517792): a quack is 150-200 ms of harsh buzz at
    # 250-430 Hz whose energy sits far above the fundamental, in a nasal band at 1.2-2.6 kHz; it swells over 50 ms,
    # its pitch arcs up and sags, and it stops short
    return voice(f"{id}{at}", hz, ms, [(0, -3), (ms * 0.25, 1), (ms * 0.6, 0), (ms, -4)], BILL, 0, gain, start=at,
                 rough=0.05, breath=-14, tilt=6000, drive=9)


@group("duck_hit", 3, -18)
def _(i, k):
    # A struck duck: one loud, high, alarmed quack and a shorter one on its heels
    return patch("", quack(0, 292 + 14 * k, 190, 0) + quack(215 + 10 * i, 272 + 14 * k, 130, -5) + [
        L("pat", noise("pink"), env([(0, 1), (30, 0)]), -8, [bp(1100, 0.7)]),
    ], seed=601 + i, master=[hp(350), rev(0.1, 0.06, 160)])


@group("duck_death", 2, -18)
def _(i, k):
    # Three quacks running down: each lower, weaker and longer than the last, the final one sagging away
    last = 420 + 20 * i
    return patch("", quack(0, 300 + 12 * k, 170, 0) + quack(205, 275 + 12 * k, 170, -3)
                 + voice(f"sag{last}", 250 + 10 * k, 240, [(0, -2), (50, 0), (140, -2), (240, -7)], BILL, -1, -6, start=last,
                         rough=0.06, breath=-11, tilt=6000, drive=9)
                 + [L("pat", noise("pink"), env([(0, 1), (30, 0)]), -8, [bp(1000, 0.7)])],
                 seed=611 + i, master=[hp(320), rev(0.12, 0.07, 200)])


@group("duck_ambient", 3, -21)
def _(i, k):
    # A duck talking to its raft: two to four even quacks, the first the loudest, each a touch lower
    count = [3, 2, 4][i]
    layers = []
    for n in range(count):
        layers += quack(n * (205 + 12 * i), (270 + 20 * k) * 0.97 ** n, 150 - 8 * n, -2.5 * n)
    return patch("", layers, seed=621 + i, master=[hp(320), rev(0.12, 0.07, 200)])


# ---------------------------------------------------------------- dry brush (a tumbleweed)
def twig(at, size, gain, tone=3600):
    # One dry stick snapping: a sharp, broad crack (the fibers letting go) over a tiny, hard-struck wood body that dies
    # in a few hundredths and keeps nothing under 1.2 kHz, where a twig's body read as a drum
    return [L(f"crack{at}", noise(), env([(0, 1), (3, 0.5), (16, 0)], "linear"), gain, [bp(tone, 0.5)], start=at),
            L(f"twig{at}", modal("wood", size, 1.0, 0.7, modes=10), gain=gain - 5, start=at, fx=[hp(1200)])]


def snap_cluster(at, size, gain, tone):
    # A thicker stick breaking: the fibers go in a quick run of three cracks, the first the loudest, with a crunch
    # of splinters through them; it is what tells a snapping branch from a log fire's even crackle
    return (twig(at, size, gain, tone) + twig(at + 7, size * 0.9, gain - 4, tone * 1.15)
            + twig(at + 16, size * 1.1, gain - 7, tone * 0.9)
            + [L(f"crunch{at}", noise(), env([(0, 1), (40, 0)], "linear"), gain - 6, [bp(tone * 0.8, 0.7)], start=at)])


@group("brush_hit", 2, -19)
def _(i, k):
    # A struck ball of dry sticks, after a CC0 recording of sticks snapping (freesound 403646, which CLAP hears as dry
    # twigs snapping): a few distinct snaps rather than a continuous crackle (that read as a fire), centroid ~3.5 kHz
    # with most of it at 2-8 kHz and almost no tone, and a short dry rustle. No thump and no body under it: the ball
    # is light and hollow
    return patch("", twig(0, 0.07 + 0.005 * k, 0) + twig(31 + 7 * i, 0.06, -4) + twig(74 - 6 * i, 0.08, -8) + [
        L("crackle", parts("click", env([(0, 220), (120, 0)]), (2500, 8000), (1, 3), q=3, jitter=14),
          env([(0, 1), (150, 0)], "linear"), -12),
        L("rustle", noise(), env([(0, 0), (5, 1), (120, 0)]), -14, [bp(env([(0, 5000 + 300 * k), (110, 3200)]), 0.8)]),
    ], seed=631 + i, master=[hp(900), rev(0.08, 0.04, 120)])


@group("brush_death", 2, -18)
def _(i, k):
    # The ball comes apart: two thicker sticks break (a run of cracks each, with their crunch) a tenth of a second
    # apart, a few loose twigs snap after them and the bits patter down, thinning out over a third of a second
    return patch("", snap_cluster(0, 0.09 + 0.005 * k, 0, 2800) + snap_cluster(105 + 15 * i, 0.1, -2, 2500)
                 + twig(58 - 6 * i, 0.07, -8) + twig(200 + 10 * i, 0.08, -10) + twig(270, 0.07, -14) + [
        L("crackle", parts("click", env([(0, 160), (200, 60), (380, 0)]), (2000, 7000), (1, 3), q=3, jitter=14),
          env([(0, 1), (400, 0)], "linear"), -14),
        L("rustle", noise(), env([(0, 0), (6, 1), (240, 0)]), -12, [bp(env([(0, 4000 + 300 * k), (230, 2600)]), 0.8)]),
    ], seed=641 + i, master=[hp(600), rev(0.1, 0.05, 160)])


@group("ui_press", 2, -26)
def _(i, k):
    # A button going down under the mouse. ui_release, its coming back up, is this clip reversed (below)
    return button_click(0.22 + 0.03 * i, 486 + i)


reversed_group("ui_release", "ui_press", -28)


@group("ignite_fail", 2, -22)
def _(i, k):
    # After a CC0 ember going out (freesound 155660): the sparks that did not catch. A dull crackling hiss at 1.5-5 kHz
    # that sputters (the level drops out and comes back two or three times) and dies in a third of a second, a puff
    # of smoke under it and a few damp ticks; no falling sweep, which reads as a laser. It starts a tenth of a second in, on the strike's snap
    at = 100
    sputter = env([(0, 0), (10, 1), (60, 0.3), (110, 0.65), (170, 0.12), (230, 0.35), (340 + 30 * i, 0)], "linear")
    return patch("", [
        L("fizz", noise(), sputter, -3, [hp(1500), lp(4800 + 300 * k), flutter(28, 12)], start=at),
        L("crackle", noise("crackle", env([(0, 900), (340, 80)])), sputter, 0, [hp(1200), lp(7000)], start=at),
        L("puff", noise("pink"), env([(0, 0), (40, 1), (220, 0)]), -5, [bp(env([(0, 520), (200, 260)]), 0.8)], start=at),
        L("ticks", parts("click", env([(0, 70), (300, 0)]), (1500, 5000), (1, 5)), env([(0, 1), (320, 0)], "linear"), -5,
          start=at),
    ], seed=398 + i, master=[rev(0.1, 0.05, 150)])


# ---------------------------------------------------------------- smithing
def modes(id, partials, gain=0.0, start=0, tune=1.0, fx=None):
    """A struck body given as its own partials, [(hz, gain_db, decay_ms)], where the material presets ring too long or
    too sweetly: an anvil's face, hot iron under the hammer."""
    return L(id, {"type": "modal", "modes": [{"hz": round(hz * tune, 1), "gain_db": db, "decay_ms": ms} for hz, db, ms in partials]},
             gain=gain, start=start, fx=fx)


# After CC0 smithing recordings (freesound 521972, 386099, 784155, 386219): a hammer on hot iron is a dull clank at
# 750-1350 Hz that dies in a tenth of a second (soft iron does not ring), the anvil under it answers with a few bright
# partials at 3-6.5 kHz that fall 18 dB in a third of a second, and the stump takes the weight at 100-250 Hz. A bell
# preset's sweet, slow, harmonic ring is what made the old one a chime
IRON = [(764, -3, 70), (925, 0, 95), (1025, -2, 80), (1324, -3, 110), (1790, -7, 60), (2466, -9, 75)]
ANVIL = [(1519, -8, 150), (3350, -3, 230), (4532, -5, 200), (5348, -2, 300), (6541, -8, 170)]


@group("hit_anvil", 3, -17)
def _(i, k):
    tune = 1.0 + 0.035 * k
    return patch("", [
        modes("iron", IRON, 0, tune=tune),
        modes("ring", ANVIL, -7 + 1.5 * k, tune=1.0 + 0.012 * k),
        click(5200 + 500 * k, 5, -5),
        thud(190 + 15 * k, 75, -5),
        L("scale", parts("click", env([(0, 220), (90, 0)]), (3500, 9000), (1, 4)), env([(0, 1), (110, 0)]), -17),
    ], seed=151 + i, master=[trans(4), shaper(5), rev(0.14, 0.07, 200)])


@group("forge_done", 2, -18)
def _(i, k):
    # The last blow, heavier and lower than the ones before it, a short rebound of the hammer, and the piece going
    # into the slack tub: a hiss that starts bright and sinks over half a second while the water boils off it
    # (CC0 steam, freesound 234782: 5-9 kHz, a swell of a quarter second, no tone). No chime
    quench = 170 + 20 * i
    return patch("", [
        modes("iron", IRON, 0, tune=0.84 + 0.03 * k),
        modes("ring", ANVIL, -9, tune=0.93),
        click(4600, 6, -5),
        thud(165, 120, -2),
        L("weight", noise("brown"), env([(0, 0), (3, 1), (90, 0)]), -6, [hp(70), lp(210, slope=24)]),
        modes("rebound", IRON, -11, start=95, tune=1.08),
        L("hiss", noise(), env([(0, 0), (35, 1), (180, 0.6), (620, 0)]), -10,
          [bp(env([(0, 7600), (600, 3000 + 300 * k)]), 0.7), flutter(45, 5)], start=quench),
        L("boil", parts("bubble", env([(0, 220), (420, 0)]), (600, 2800), (6, 26), chirp=6, jitter=12),
          env([(0, 1), (480, 0)], "linear"), -14, start=quench + 20),
        L("spit", parts("click", env([(0, 160), (380, 0)]), (3000, 9000), (1, 5)), env([(0, 1), (420, 0)], "linear"), -19,
          start=quench),
    ], seed=441 + i, master=[shaper(5), rev(0.16, 0.08, 280)])


# ---------------------------------------------------------------- leatherwork
def creak(id, at, ms, gain, low, high, hz=(180, 750)):
    """Stick-slip: an uneven train of short low puffs that speeds up and slows down, each one a grain of the surface
    letting go. Slow and low it is leather under strain or a plank giving; after CC0 leather stress recordings
    (freesound 501012, 501013): nearly all of it under 800 Hz and none of it a note, so the puffs are plain filtered
    noise with no ringing body behind them (a resonator made it a drum)."""
    return L(id, parts("burst", env([(0, low), (ms * 0.5, high), (ms, low * 0.8)], "linear"), hz, (3, 12), q=1.6, reg=0.7,
                       jitter=8, spread=0.2),
             env([(0, 0), (ms * 0.15, 1), (ms * 0.7, 0.8), (ms, 0)], "linear"), gain, start=at)


@group("leather_done", 2, -19)
def _(i, k):
    # After CC0 leather and wet slap recordings (freesound 501012, 501013, 676988, 495117): the worked hide is
    # slapped flat, a broad soft smack at 1-1.4 kHz that takes a few milliseconds to land and has no thump under it,
    # and pulled taut, which creaks: low (under 800 Hz), uneven, a third of a second, with the rasp of the grain
    pull = 80 + 15 * i
    return patch("", [
        L("slap", noise("pink"), env([(0, 0), (4, 1), (30, 0.4), (70, 0)]), 0, [bp(1150 + 120 * k, 0.5)]),
        L("smack", noise(), env([(0, 0), (3, 1), (22, 0)]), -8, [hp(1500), lp(6000)]),
        creak("creak", pull, 420 + 40 * k, 2, 20, 52),
        creak("strain", pull + 70, 320, -3, 34, 85, (300, 1100)),
        L("rasp", noise("pink"), env([(0, 0), (90, 1), (300, 0.5), (400, 0)], "linear"), -8,
          [bp({"random": {"rate_hz": 16, "depth": 500}, "base": 1900}, 0.6), flutter(60, 9)], start=pull),
    ], seed=541 + i, master=[rev(0.1, 0.05, 150)])


@group("salt", 2, -24)
def _(i, k):
    # After CC0 salt and dusting recordings (freesound 668739, 868463, 448137): two shakes of grains, all of it
    # above 5 kHz (centroid near 8.5 kHz) and pure noise, then the grains ticking down onto the hide and a short
    # dull rub as the hand works them in
    shake = lambda at, ms, gain: [
        L(f"grains{at}", parts("click", env([(0, 1400), (ms * 0.4, 2600), (ms, 0)]), (4200, 10500), (0.5, 3), jitter=14),
          env([(0, 0.3), (ms * 0.4, 1), (ms, 0)], "linear"), gain, start=at),
        L(f"hiss{at}", noise(), env([(0, 0), (ms * 0.4, 1), (ms, 0)], "linear"), gain - 7, [hp(5000), lp(11000), flutter(110, 8)], start=at),
    ]
    second = 170 + 20 * i
    return patch("", shake(0, 150, 0) + shake(second, 190, -1) + [
        L("fall", parts("click", env([(0, 260), (260, 0)]), (2600, 7500), (0.6, 4), jitter=16), env([(0, 1), (300, 0)], "linear"),
          -9, start=90),
        L("rub", noise("pink"), env([(0, 0), (70, 1), (190, 0.5), (260, 0)], "linear"), -8,
          [bp({"random": {"rate_hz": 20, "depth": 450}, "base": 1700 + 150 * k}, 0.6), flutter(75, 10)], start=second + 150),
    ], seed=551 + i, master=[rev(0.08, 0.04, 110)])


# ---------------------------------------------------------------- quern
# A quern's stones as a body, after CC0 millstones and stone rubbed on stone (freesound 868058-868060, 846425, 844329):
# a crowd of short resonances at 240 Hz-3.4 kHz that the grinding keeps exciting, none of them long enough to be a note
QUERN_STONE = [(238, -9, 60), (366, -9, 55), (468, -7, 50), (572, -5, 46), (676, -3, 42), (808, -1, 38), (944, 0, 34),
               (1056, 0, 30), (1420, 1, 26), (1930, 0, 20), (2650, -2, 14), (3400, -5, 10)]


def stone_body(tune=1.0, mix=0.9):
    return {"type": "resonator", "mix": mix,
            "modes": [{"hz": round(hz * tune, 1), "gain_db": db, "decay_ms": ms} for hz, db, ms in QUERN_STONE]}


@group("quern_grind", 2, -22)
def _(i, k):
    # One turn of the top stone, two seconds as the game waits between two of them (QuernManager.GrindSeconds), so a driven
    # quern's turns run on from one into the next. After CC0 millstones, mortars and stone rubbed on stone (freesound
    # 868058-868060, 846425, 846434, 844329, 578490): the grind is not noise but grains, twenty and more onsets a
    # second of stone catching and letting go (sfxer's `friction`), ringing the stones at 300 Hz-2 kHz (centroid
    # 500-800 Hz) with next to nothing above 2 kHz; it judders six times a second as the runner rides its high spots
    # (twelve rasps a turn, so the turns join in step), grain cracks between the faces, and the weight sits at
    # 60-250 Hz. A steady band of hiss, as the first one had (3.5 onsets a second, a tenth of it above 2 kHz), is
    # what a cloth rustle measures like (freesound 493457), so there is no noise layer above 250 Hz here
    turn = env([(0, 0), (50, 0.9), (420, 1), (980, 0.8), (1400, 1), (1820, 0.85), (1990, 0)], "linear")
    judder = lambda depth, phase=0.0: {"type": "gain", "db": {"lfo": {"hz": 6, "depth": -depth, "shape": "saw", "phase": phase}, "base": 0}}
    tune = 1 + 0.05 * k
    return patch("", [
        L("grind", {"type": "friction", "rate_hz": {"random": {"rate_hz": 9, "depth": 260}, "base": 300 + 30 * k},
                    "roughness": 1, "grain_ms": [0.08, 0.4], "cascade": 0.55, "gain_jitter_db": 12},
          turn, 0, [hp(260), stone_body(tune), lp(3600), judder(9), flutter(17, 4)]),
        L("rasp", {"type": "friction", "rate_hz": {"random": {"rate_hz": 6, "depth": 50}, "base": 150},
                   "roughness": 1, "grain_ms": [0.15, 0.9], "cascade": 0.75, "gain_jitter_db": 12},
          turn, -5, [hp(200), stone_body(tune * 0.82, 0.8), lp(1800, slope=24), judder(10, 0.08)]),
        L("crunch", parts("burst", {"random": {"rate_hz": 5, "depth": 9}, "base": 22}, (800, 3800), (3, 13), q=2, jitter=18),
          turn, -5, [lp(4500)]),
        L("crack", parts("click", 7, (600, 1900), (2, 8), jitter=10), turn, -11),
        L("knock", {"type": "friction", "rate_hz": 70, "roughness": 1, "grain_ms": [2.5, 7], "cascade": 0.3, "gain_jitter_db": 10},
          turn, -10, [hp(45), lp(200, slope=24), judder(6, 0.04)]),
        L("rumble", noise("brown"), turn, -19, [hp(60), lp(220, slope=24), flutter(9, 4)]),
    ], seed=561 + i, master=[shaper(3), rev(0.1, 0.05, 150)], duration=2000)


@group("quern_done", 2, -20)
def _(i, k):
    # The crushed stone coming out from under the rim: the top stone settles with a knock, and a short pour of grit
    # and a few pebbles runs off (CC0 stone crumble and gravel pour, freesound 521955, 588467: 2-8 kHz, all noise,
    # half a second)
    pebble = lambda at, size, gain: L(f"pebble{at}", modal("stone", size, 0.9, 0.5, modes=14), gain=gain, start=at)
    return patch("", [
        L("settle", modal("stone", 0.62 + 0.04 * k, 0.6, 0.45, modes=24), gain=-2),
        thud(240, 60, -6),
        L("pour", parts("burst", env([(0, 700), (160, 420), (480, 0)]), (1100, 6000), (3, 18), q=2, jitter=14),
          env([(0, 0.5), (90, 1), (520, 0)], "linear"), -1, start=30),
        L("sift", noise(), env([(0, 0), (80, 1), (420, 0)], "linear"), -15, [bp(3600, 0.5), flutter(70, 8)], start=30),
        pebble(120 + 20 * i, 0.2, -8), pebble(235, 0.15, -11), pebble(330 - 25 * i, 0.24, -12), pebble(430, 0.17, -16),
    ], seed=571 + i, master=[rev(0.12, 0.06, 180)])


# ---------------------------------------------------------------- spinning wheel, loom
# Both turn sounds are one rotation at speed 1 long (QuernManager.FullRotationSeconds, 4/3 s) and play once a turn there, with
# everything periodic a whole number of times in them, so a driven station's turns run on from one into the next
TURN_MS = 1333


def sticks(id, seed, times, gain, low=420, high=3600, peak=950, ring=(5, 19), ms=14):
    """Dry wood on wood at each of `times`: a tick of noise through short partials in no ratio to each other (see `scattered`).
    A `modal` wood body rings on one low note, which many times in a row is a drum or a drip."""
    r = random.Random(seed)
    return hits(id, noise(), times, gain, env([(0, 0), (0.6, 1), (4, 0.35), (ms, 0)]),
                [hp(low * 0.7), lp(high * 1.3), ringing(scattered(r, 22, low, high, ring, peak, 3.0), 0.88)])


@group("wheel_turn", 3, -23)
def _(i, k):
    # A light wooden wheel on a dry axle: the whirr of the flyer and the air off the spokes, swelling with the treadle, the
    # axle's creak as the crank comes over, and the treadle's two soft knocks. The flyer is a flutter in the noise: struck one
    # by one, its beats are a machine gun
    turn = env([(0, 0), (60, 0.75), (330, 1), (640, 0.7), (980, 1), (1270, 0.7), (1330, 0)], "linear")
    wobble = lambda hz, depth, shape="sine": {"type": "gain", "db": {"lfo": {"hz": hz, "depth": -depth, "shape": shape}, "base": 0}}
    wood = lambda size: {"type": "resonator", "modes": scattered(random.Random(1840 + i), 16, 380, 2600, (6, 26), size, 2.5), "mix": 0.85}
    return patch("", [
        L("whirr", noise("pink"), turn, -5, [bp(620 + 50 * k, 1.1), wobble(27, 7), wobble(6, 4)]),
        L("spokes", noise("pink"), turn, -13, [bp(1500 + 120 * k, 0.8), wobble(9, 9)]),
        L("axle", {"type": "friction", "rate_hz": {"random": {"rate_hz": 7, "depth": 70}, "base": 150}, "roughness": 1,
                   "grain_ms": [0.2, 1.4], "cascade": 0.6, "gain_jitter_db": 12},
          env([(0, 0), (180, 0.15), (330, 1), (520, 0.2), (800, 0.15), (960, 0.8), (1130, 0.15), (1325, 0)], "linear"), 5, [hp(300), wood(800), lp(3000)]),
        creak("crank", 230 + 25 * i, 270, 3, 34, 88, (420, 1500)),
        creak("crank_back", 850 + 20 * i, 240, 0, 30, 76, (380, 1300)),
        # The squeak: grains alone are rustling cloth. A buzz that catches and slips, too rough to hold its note
        *[L(f"squeak{at}", {"type": "osc", "shape": "saw", "hz": {"random": {"rate_hz": 55, "depth": 34}, "base": hz + 24 * k},
                            "pitch_semitones": env([(0, -3), (ms * 0.5, 2), (ms, -1)], "linear")},
            env([(0, 0), (ms * 0.25, 0.7), (ms * 0.55, 1), (ms, 0)], "linear"), gain,
            [wood(900), bp(1150, 0.7), flutter(48, 10)], start=at)
          for at, ms, hz, gain in ((250 + 25 * i, 210, 290, -5), (875 + 20 * i, 170, 235, -9))],
        sticks("treadle", 1850 + i, [(12, 0), (31, -7), (680, -2), (704, -9)], -3, 260, 1900, 520),
    ], seed=1801 + i, master=[rev(0.1, 0.05, 160)], duration=TURN_MS)


@group("wheel_done", 2, -20)
def _(i, k):
    # The yarn off the spindle: the wheel runs out in a few slowing ticks, the thread is snapped, and the ball is brushed into
    # the hand
    snap = 400 + 25 * i
    return patch("", [
        sticks("run_out", 1860 + i, [(0, 0), (62, -2), (140, -4), (245, -7)], -6, 700, 4200, 1500, (3, 12), 9),
        L("snap", noise(), env([(0, 1), (2, 0.4), (13, 0)]), -3, [bp(3300 + 250 * k, 0.7)], start=snap),
        L("fibers", parts("burst", env([(0, 420), (110, 0)]), (1800, 6800), (2, 9), q=2), env([(0, 1), (130, 0)]), -4, start=snap),
        L("ball", noise("pink"), env([(0, 0), (14, 1), (90, 0)]), -2, [bp(620 + 40 * k, 0.6), lp(2600)], start=snap + 130),
        L("brush", noise("pink"), env([(0, 0), (70, 1), (150, 0.4), (210, 0.8), (330, 0)], "smooth"), 0,
          [bp({"random": {"rate_hz": 18, "depth": 600}, "base": 2300}, 0.6), flutter(50, 6)], start=snap + 140),
    ], seed=1811 + i, master=[rev(0.08, 0.04, 130)])


@group("loom_turn", 3, -21)
def _(i, k):
    # One pick of the shuttle: the treadle's click and creak lift the threads, the shuttle runs across its race and is caught with
    # a clack, and the batten beats the thread home, sticks a few milliseconds apart and the reed's rattle, with little under
    # 300 Hz (weight there is a drum)
    catch, beat = 385 + 12 * i, 700 + 14 * i
    return patch("", [
        sticks("treadle", 1870 + i, [(4, 0), (58, -6)], -9, 320, 2400, 700),
        creak("lift", 40, 220, -5, 30, 70, (380, 1400)),
        L("shed", parts("click", env([(0, 170), (150, 0)]), (1500, 4600), (0.6, 3)), env([(0, 1), (160, 0)]), -11, start=70),
        L("shuttle", noise("pink"), env([(0, 0), (60, 0.8), (170, 1), (200, 0)], "linear"), 0,
          [bp(env([(0, 1000), (200, 2300 + 150 * k)]), 1.2), flutter(38, 7)], start=catch - 198),
        sticks("catch", 1880 + i, [(catch, 0), (catch + 13, -6)], -2, 600, 4200, 1350),
        sticks("batten", 1890 + i, [(beat, 0), (beat + 8, -2), (beat + 21, -5), (beat + 43, -10)], 3, 380, 3800, 850, (7, 26), 20),
        L("reed", noise("pink"), env([(0, 1), (12, 0.4), (60, 0)]), -2, [bp(1800 + 120 * k, 0.6)], start=beat),
        sticks("frame", 1900 + i, [(beat + 96, 0), (beat + 141, -4), (beat + 214, -9)], -7, 700, 4000, 1500, (4, 15)),
        creak("settle", beat + 190, 240, -10, 26, 52, (340, 1200)),
    ], seed=1821 + i, master=[rev(0.1, 0.05, 150)], duration=TURN_MS)


@group("loom_done", 2, -20)
def _(i, k):
    # The cloth cut off the beam and shaken out: two snips of shears, each a scrape that closes on a dry click, then two flaps
    # of cloth: a rustle all the way through with a soft crack at its top. Smooth swells of noise alone are wind
    def snip(at, gain):
        return [
            L(f"slide{at}", {"type": "friction", "rate_hz": env([(0, 500), (80, 1400)]), "roughness": 0.7, "grain_ms": [0.05, 0.25],
                             "cascade": 0.3, "gain_jitter_db": 8}, env([(0, 0), (20, 0.6), (78, 1), (88, 0)], "linear"), gain - 2,
              [hp(2200), ringing(scattered(random.Random(1910 + i), 14, 2600, 9000, (4, 14), 4800, 2.0), 0.7)], start=at),
            hits(f"close{at}", noise(), [(at + 84, 0), (at + 91, -6)], gain - 1, env([(0, 1), (3, 0.3), (12, 0)]),
                 [hp(1500), ringing(scattered(random.Random(1920 + i), 16, 1900, 8000, (5, 22), 3600, 2.5), 0.85)]),
        ]

    def flap(at, ms, gain):
        top = round(at + ms * 0.4)
        return [
            L(f"rustle{at}", parts("burst", env([(0, 160), (ms * 0.4, 620), (ms, 60)], "linear"), (700, 5200), (3, 15), q=1.6, jitter=14),
              env([(0, 0), (ms * 0.35, 1), (ms, 0)], "linear"), gain, start=at),
            L(f"air{at}", noise("pink"), env([(0, 0), (ms * 0.38, 1), (ms * 0.7, 0)], "exp"), gain - 5, [bp(900 + 80 * k, 0.7), flutter(45, 9)], start=at),
            hits(f"crack{at}", noise("pink"), [(top, 0), (top + 27, -5), (top + 61, -8)], gain, env([(0, 0), (2, 1), (30, 0)]), [bp(1250 + 90 * k, 0.5), lp(5200)]),
        ]

    first = 310 + 20 * i
    return patch("", snip(0, 0) + snip(142 + 12 * i, -1) + flap(first, 210, 0) + flap(first + 215, 260, -3),
                 seed=1831 + i, master=[rev(0.1, 0.05, 160)])


# ---------------------------------------------------------------- bellows return, multiblock
@group("bellows_return", 2, -25)
def _(i, k):
    # The bag drawing its breath back in as the weight comes off: softer than the press and turned around, air that
    # swells for a third of a second while its tone rises (an intake) and stops, with the boards and the leather
    # creaking open under it (CC0 air and accordion bellows, freesound 446482, 537679, 504111)
    ms = 520 + 40 * i
    intake = env([(0, 0), (120, 0.35), (ms * 0.68, 1), (ms * 0.86, 0.45), (ms, 0)], "linear")
    return patch("", [
        L("air", noise("pink"), intake, 0, [bp(env([(0, 420), (ms * 0.7, 1500 + 150 * k), (ms, 1100)], "linear"), 0.9), flutter(30, 3)]),
        L("wheeze", noise(), intake, -13, [bp(env([(0, 1900), (ms, 3400)], "linear"), 3.0)]),
        creak("boards", 40, 300, -7, 18, 46, (250, 900)),
        creak("leather", 150, 280, -11, 35, 80),
    ], seed=476 + i, master=[rev(0.12, 0.06, 200)])


@group("multiblock_form", 2, -17)
def _(i, k):
    # Bricks pulling together into one structure: a short drag of stone on stone, then the whole mass seating with a
    # deep knock and a latch-like clack, and dust settling. After CC0 stone doors, slabs and bolts (freesound 465807,
    # 466272, 448395, 105281): the weight sits at 60-250 Hz and lasts a quarter second, the clack at 1-1.8 kHz
    seat = 190 + 20 * i
    return patch("", [
        L("drag", noise("crackle", env([(0, 900), (seat, 3600)])), env([(0, 0), (40, 0.5), (seat - 10, 1), (seat + 30, 0)], "linear"), -5,
          [{"type": "resonator", "material": "stone", "size": 0.8, "damping": 0.55, "mix": 0.7}, bp(env([(0, 500), (seat, 1100)]), 0.5)]),
        L("mass", modal("stone", 0.86 + 0.04 * k, 0.75, 0.12, modes=40), gain=0, start=seat, fx=[{"type": "eq", "low_db": 4, "high_db": 0}]),
        thud(170, 240, 0, "seat", start=seat),
        L("weight", noise("brown"), env([(0, 0), (4, 1), (260, 0)]), -1, [hp(55), lp(200, slope=24)], start=seat),
        L("knock", noise("pink"), env([(0, 1), (60, 0)]), -3, [bp(520, 1.0)], start=seat),
        L("clack", modal("stone", 0.3, 0.95, 0.4, modes=20), gain=-7, start=seat + 85 + 10 * i),
        L("bolt", modal("metal", 0.3, 0.8, 0.9, hz=1620 + 120 * k, modes=10), gain=-14, start=seat + 85 + 10 * i),
        L("dust", parts("burst", env([(0, 380), (200, 140), (520, 0)]), (900, 5200), (3, 26), q=2, jitter=14),
          env([(0, 1), (560, 0)], "linear"), -13, start=seat + 20),
        L("crumbs", parts("click", env([(40, 60), (420, 0)]), (1400, 5000), (1, 6)), env([(0, 1), (460, 0)], "linear"), -18,
          start=seat + 40),
    ], seed=581 + i, master=[shaper(7), rev(0.3, 0.13, 520)])


# ---------------------------------------------------------------- inserts
@group("insert_wood", 2, -22)
def _(i, k):
    # Fuel into a hearth, after CC0 logs and sticks thrown on a pile (freesound 801816, 521468, 349266): a dry knock at
    # 300 Hz-1.4 kHz that is over in a tenth of a second, a lighter second knock as the piece rolls to rest, and
    # crumbs of charcoal
    roll = 75 + 20 * i
    return patch("", [
        L("knock", modal("wood", 0.38 + 0.04 * k, 0.85, 0.3, modes=26), fx=[{"type": "eq", "low_db": -1, "high_db": 3}]),
        click(2200 + 250 * k, 6, -6),
        thud(300, 50, -9),
        L("roll", modal("wood", 0.3 - 0.03 * k, 0.7, 0.4, modes=20), gain=-7, start=roll),
        L("rest", modal("wood", 0.34, 0.5, 0.5, modes=16), gain=-13, start=roll + 80),
        L("crumbs", parts("click", env([(0, 160), (200, 0)]), (1200, 5200), (1, 6), jitter=12), env([(0, 1), (230, 0)], "linear"), -14,
          start=20),
    ], seed=591 + i, master=[shaper(9), rev(0.14, 0.07, 190)])


@group("insert_stone", 2, -22)
def _(i, k):
    # Ore, stone or metal into a hearth, a quern or a crucible, after CC0 rocks and bricks dropped on stone
    # (freesound 504389, 385938, 655350, 398698): a hard clack at 1.4-2.4 kHz with no ring to it, a knock at 500 Hz
    # under it, two smaller clacks as it tumbles to rest, and grit
    return patch("", [
        L("clack", modal("stone", 0.3 + 0.03 * k, 0.92, 0.3, modes=26), fx=[{"type": "eq", "low_db": 2, "high_db": 1}]),
        click(3400 + 300 * k, 6, -8),
        L("knock", noise("pink"), env([(0, 1), (34, 0)]), -3, [bp(540 + 50 * k, 1.2)]),
        thud(280, 55, -7),
        L("tumble", modal("stone", 0.24, 0.85, 0.4, modes=18), gain=-7, start=85 + 15 * i),
        L("rest", modal("stone", 0.27, 0.7, 0.5, modes=14), gain=-13, start=165 + 15 * i),
        L("grit", parts("burst", env([(0, 300), (150, 0)]), (1500, 6000), (2, 12), q=2.5, jitter=12), env([(0, 1), (180, 0)], "linear"), -10),
    ], seed=596 + i, master=[trans(-4), shaper(11), rev(0.12, 0.06, 170)])


@group("insert_soft", 2, -23)
def _(i, k):
    # A hide, a lump of clay or a handful of plants laid into a station, after CC0 cloth and bag drops (freesound
    # 584439, 493457, 495117): no knock at all, a soft flop at 300 Hz-1.2 kHz that takes 15 ms to land, and the rustle
    # of the thing settling
    return patch("", [
        L("flop", noise("pink"), env([(0, 0), (30, 1), (90, 0.4), (190, 0)]), -3, [bp(650 + 90 * k, 0.4)]),
        L("rustle", parts("burst", env([(0, 520), (70, 240), (220, 0)]), (1500, 7000), (2, 11), q=2, jitter=14),
          env([(0, 0.6), (30, 1), (240, 0)], "linear"), 0),
        L("settle", noise("pink"), env([(0, 0), (50, 1), (170, 0)], "linear"), -5,
          [bp({"random": {"rate_hz": 18, "depth": 700}, "base": 3200}, 0.6), flutter(70, 9)], start=40),
    ], seed=601 + i + 10, master=[rev(0.1, 0.05, 150)])


# ---------------------------------------------------------------- water exit, jelly
@group("splash_exit", 3, -21)
def _(i, k):
    # Coming up out of the water: not the entry's slap and plunge but what the body lifts with it running back off.
    # After CC0 recordings of water emptied and poured off (freesound 844507, 419407, 335757, 237260): the surface
    # heaves open (a soft swell at 400-1100 Hz, no crack), then two gushes of run-off at 1-4 kHz (centroid 2-3.3 kHz),
    # the second weaker, each a wash of noise with the bubbles of the run-off in it, and a handful of separate drips.
    # Lighter than the splash and with nothing under 250 Hz
    second = 300 + 40 * i
    gush = lambda at, ms, gain, base: [
        L(f"gush{at}", noise("pink"), env([(0, 0), (30, 1), (ms * 0.4, 0.5), (ms, 0)], "linear"), gain,
          [hp(350), bp({"random": {"rate_hz": 13, "depth": 600}, "base": base}, 0.4), flutter(34, 7)], start=at),
        L(f"patter{at}", parts("burst", env([(0, 500), (ms * 0.5, 240), (ms, 0)]), (700, 3200), (4, 18), q=1.0, jitter=12),
          env([(0, 1), (ms, 0)], "linear"), gain - 6, start=at),
        L(f"run{at}", parts("bubble", env([(0, 420), (ms * 0.5, 200), (ms, 0)]), (600, 3000), (6, 24), chirp=5, jitter=14),
          env([(0, 1), (ms, 0)], "linear"), gain - 3, start=at),
    ]
    return patch("", [
        L("heave", noise("pink"), env([(0, 0), (60, 1), (170, 0.3), (280, 0)], "linear"), 1, [hp(250), bp(700 + 80 * k, 0.45)]),
        L("slosh", noise("brown"), env([(0, 0), (70, 1), (240, 0)], "linear"), -5, [hp(250), lp(600, slope=24)]),
    ] + gush(50, 330, 0, 1900 + 150 * k) + gush(second, 420, -4, 2400 + 150 * k) + [
        L("drips", parts("bubble", env([(0, 9), (400, 6), (900, 0)]), (900, 3200), (8, 26), chirp=7, jitter=8),
          env([(0, 1), (1000, 0)], "linear"), -9, start=second + 150),
    ], seed=366 + i, master=[rev(0.2, 0.1, 340)], duration=1500 + 60 * i)


@group("jelly_bounce", 3, -19)
def _(i, k):
    # A body landing on a sky jellyfish's bell: a rubbery skin taking the weight and springing back. After CC0 jelly
    # recordings (freesound 463590, 882278, 542195): the note is low (110-130 Hz with its overtones, almost nothing
    # above 500 Hz), it dips and comes back as the bell does, and it is over in half a second. A wet squish over it,
    # under a swell and not a hit, keeps it from being the cartoon spring
    wobble = env([(0, 2.5), (55, -3), (140, 1.5), (240, -1.2), (350, 0.6), (480, 0)], "linear")
    return patch("", [
        L("skin", modal("membrane", 0.74 + 0.03 * k, 0.25, 0.12, modes=14), gain=0,
          fx=[{"type": "pitch", "semitones": wobble}, lp(900)]),
        L("belly", modal("hollow", 0.8, 0.2, 0.3, modes=10), gain=-6, fx=[{"type": "pitch", "semitones": wobble}, lp(600)]),
        thud(210, 90, -4),
        L("squish", noise("pink"), env([(0, 0), (35, 1), (120, 0.5), (260, 0)], "linear"), -3,
          [bp({"random": {"rate_hz": 30, "depth": 420}, "base": 950 + 100 * k}, 0.7), flutter(70, 12)]),
        L("film", parts("bubble", env([(0, 700), (120, 300), (280, 0)]), (1600, 5200), (2, 9), chirp=5, jitter=14),
          env([(0, 0.4), (40, 1), (300, 0)], "linear"), -12),
        L("jiggle", parts("bubble", env([(0, 26), (300, 10), (480, 0)]), (260, 620), (25, 60), chirp=-4, jitter=6, spread=0.3),
          env([(0, 1), (500, 0)], "linear"), -13, start=60),
    ], seed=611 + 20 + i, master=[rev(0.12, 0.06, 180)])


# ---------------------------------------------------------------- landings
def settle():
    """What follows the feet: the clothes and the body catching up, a soft rustle for a fifth of a second. Without
    it a landing is one dry hit, which reads as a punch or a drum (the CC0 landings, freesound 540272, 572459,
    536766, all trail off over 300 ms)."""
    return [
        L("clothes", noise("pink"), env([(0, 0), (40, 1), (120, 0.5), (260, 0)], "linear"), -9,
          [bp({"random": {"rate_hz": 18, "depth": 600}, "base": 2200}, 0.5), flutter(60, 9)], start=20),
        L("weight", noise("brown"), env([(0, 0), (12, 1), (180, 0)]), -5, [hp(70), lp(260, slope=24)]),
    ]


def feet(layers_at, gap):
    """A landing is two feet a few hundredths apart: the second a little softer."""
    return layers_at(0, 0.0) + layers_at(gap, -4.0)


@group("land_soft", 2, -20)
def _(i, k):
    # After CC0 landings on earth (freesound 646661, 540272, 572459, 819656): a thud at 250-450 Hz, the slap of the
    # soles, and the ground's grit kicked out; nothing rings
    foot = lambda at, g: [
        thud(200 + 20 * k, 130, -3 + g, f"thud{at}", start=at),
        L(f"slap{at}", noise("pink"), env([(0, 0), (5, 1), (60, 0)]), 0 + g, [bp(420, 0.6)], start=at),
    ]
    return patch("", feet(foot, 34 + 8 * i) + settle() + [
        L("grit", parts("burst", env([(0, 320), (180, 0)]), (800, 5500), (3, 20), q=2), env([(0, 1), (220, 0)]), -4),
    ], seed=181 + i, master=[rev(0.12, 0.06, 170)])


@group("land_stone", 2, -20)
def _(i, k):
    # Hard ground gives nothing back: the same body thud, a sharper slap of the soles at 1-2 kHz, a dry knock of the
    # stone and a little grit (CC0 rock impacts, freesound 385938)
    foot = lambda at, g: [
        thud(220 + 20 * k, 110, -3 + g, f"thud{at}", start=at),
        L(f"slap{at}", noise("pink"), env([(0, 0), (3, 1), (34, 0)]), -1 + g, [bp(1100 + 100 * k, 0.6)], start=at),
        L(f"knock{at}", modal("stone", 0.55, 0.6, 0.5, modes=18), gain=-3 + g, start=at),
    ]
    return patch("", feet(foot, 34 + 8 * i) + settle() + [
        L("scuff", noise(), env([(0, 1), (40, 0)]), -11, [bp(4200, 0.6)]),
        L("grit", parts("click", env([(0, 110), (120, 0)]), (1500, 5500), (1, 5)), env([(0, 1), (140, 0)]), -15),
    ], seed=186 + i, master=[rev(0.14, 0.07, 200)])


@group("land_wood", 2, -20)
def _(i, k):
    # Boards boom: after CC0 landings on a wooden floor (freesound 795898, 447922, 449949) most of it is the floor's
    # own low knock at 90-200 Hz with wood at 350-1000 Hz over it, and a board creaks as it takes the weight
    foot = lambda at, g: [
        L(f"board{at}", modal("wood", 0.74 + 0.04 * k, 0.6, 0.45, modes=26), gain=-3 + g, start=at,
          fx=[{"type": "eq", "low_db": 3, "high_db": -1}]),
        L(f"knock{at}", noise("pink"), env([(0, 0), (3, 1), (45, 0)]), -3 + g, [bp(330, 0.9)], start=at),
        L(f"slap{at}", noise("pink"), env([(0, 1), (24, 0)]), -3 + g, [bp(1100, 0.8)], start=at),
    ]
    return patch("", feet(foot, 34 + 8 * i) + settle() + [creak("creak", 50, 170, -8, 30, 70, (300, 1100)),
                                               L("scuff", noise(), env([(0, 1), (30, 0)]), -12, [bp(4200, 0.6)])],
                 seed=191 + 5 + i, master=[trans(3), rev(0.16, 0.08, 220)])


@group("land_metal", 2, -20)
def _(i, k):
    # A plate takes the weight: after CC0 jumps on metal (freesound 421139) a dull clank at 500-600 Hz and 1.8 kHz,
    # held short by the feet standing on it, over the body's thud, and something loose rattling after
    foot = lambda at, g: [
        L(f"plate{at}", modal("metal", 0.7 + 0.04 * k, 0.6, 0.9, modes=30), gain=-7 + g, start=at),
        thud(190, 110, 2 + g, f"thud{at}", start=at),
        L(f"slap{at}", noise("pink"), env([(0, 1), (22, 0)]), -7 + g, [bp(1500, 0.8)], start=at),
    ]
    return patch("", feet(foot, 34 + 8 * i) + settle() + [
        L("rattle", parts("ping", env([(20, 60), (220, 0)]), (1500, 5200), (6, 30), jitter=12), env([(0, 1), (260, 0)], "linear"), -18),
    ], seed=201 + 5 + i, master=[shaper(5), rev(0.16, 0.08, 240)])


# ---------------------------------------------------------------- camel
# A camel's voice is a deep, wet groan: a rough buzz at 100-170 Hz through an open "o" mouth, its level bubbling
# 15-25 times a second (the gurgle of the soft palate it blows out) and sliding down at the end. Its throat is a set of
# broad bands rather than a vowel: a vowel's narrow first formant rang as one pure tone
THROAT = [(380, 1.2, 0), (850, 1.6, -3), (2300, 2.5, -9)]


def groan(at, hz, ms, glide, gain, id="groan", gurgle=8):
    layers = voice(f"{id}{at}", hz * 1.3, ms, glide, "a", -6, gain, start=at, rough=0.1, breath=-7, tilt=3000, drive=8)
    for layer in layers:
        layer["fx"].append({"type": "gain", "db": {"random": {"rate_hz": 22, "depth": gurgle * 0.7}, "base": 0}})
    return layers


@group("camel_hit", 3, -17)
def _(i, k):
    # A struck camel: a startled double bellow, the second lower, each sagging away at its end (a short groan alone,
    # or one with a slap of the blow under it, read as a buzzer)
    return patch("", groan(0, 136 + 8 * k, 400, [(0, -1), (110, 1), (300, 0), (400, -5)], 0)
                 + groan(450 + 20 * i, 124 + 8 * k, 380, [(0, -1), (110, 1), (280, 0), (380, -5)], -2, id="again"),
                 seed=641 + i, master=[hp(80), rev(0.14, 0.07, 220)])


@group("camel_death", 2, -16)
def _(i, k):
    # Three groans, each lower and weaker and the last giving out, then the heavy body going down
    fall = 1700 + 40 * i
    return patch("", groan(0, 136 + 8 * k, 420, [(0, -1), (130, 1), (420, -2)], 0)
                 + groan(500, 126 + 8 * k, 460, [(0, 0), (150, 1), (460, -2)], -2, id="more")
                 + groan(1040, 116 + 8 * k, 600, [(0, 0), (200, 1), (600, -5)], -4, id="sink", gurgle=10) + [
        thud(200, 160, -4, "fall", start=fall),
        L("fallslap", noise("pink"), env([(0, 1), (40, 0)]), -10, [bp(650, 0.9)], start=fall),
    ], seed=651 + i, master=[hp(70), rev(0.18, 0.1, 320)])


@group("camel_ambient", 3, -21)
def _(i, k):
    # A camel muttering: one to two slow, gurgling groans, the second lower
    count = [1, 2, 2][i]
    layers = []
    for n in range(count):
        layers += groan(n * (620 + 40 * i), (128 + 8 * k) * 0.9 ** n, 560 - 60 * n,
                        [(0, -1), (150, 1), (400, 0), (560 - 60 * n, -5)], -3 * n)
    return patch("", layers, seed=661 + i, master=[hp(70), rev(0.16, 0.08, 260)])


# ---------------------------------------------------------------- cow and buffalo
# A moo is a dark, slow swell: three throats a little apart (one an octave down) in the muzzle's own resonances, nearly all of
# it under 1.2 kHz, rising into the call and sagging as the breath gives out. A single bright buzz read as an error
# buzzer, a fast jitter in its pitch as a fly; the judge hears "moo" and "cattle" in this one
MUZZLE = [(230, 1.6, 3), (640, 2.2, 0), (1150, 3, -8), (2400, 4, -16)]


def moo(at, hz, ms, gain, peak=1.5, id="moo"):
    glide = [(0, -5), (ms * 0.2, -1), (ms * 0.5, peak), (ms * 0.8, 0), (ms, -7)]
    amp = env([(0, 0), (ms * 0.15, 0.5), (ms * 0.4, 1), (ms * 0.75, 0.75), (ms, 0)], "linear")
    mouth = {"type": "formant", "shift_semitones": 0, "mix": 0.85, "bands": [{"hz": h, "q": q, "gain_db": db} for h, q, db in MUZZLE]}
    return [L(f"{id}{at}_{n}", {"type": "osc", "shape": "saw", "hz": {"random": {"rate_hz": 9, "depth": hz * 0.01}, "base": hz},
                                "pitch_semitones": env([(t, v + apart) for t, v in glide], "linear")},
              amp, gain + down, [shaper(4), mouth, lp(1200), {"type": "gain", "db": {"random": {"rate_hz": 17, "depth": 2.5}, "base": 0}}],
              start=at, seed=5 + n) for n, (apart, down) in enumerate(((0, 0), (0.18, -5), (-12, -9)))] + [
        L(f"{id}{at}_air", noise("pink"), amp, gain - 14, [mouth, lp(1800)], start=at)]


@group("cow_hit", 3, -17)
def _(i, k):
    # A struck cow: one short, loud, startled bellow
    return patch("", moo(0, 188 + 10 * k, 620 + 40 * i, 0, peak=3), seed=1201 + i, master=[hp(60), rev(0.14, 0.07, 220)])


@group("cow_death", 2, -17)
def _(i, k):
    # A long bellow that runs out of breath, then the body going down
    fall = 1450 + 60 * i
    return patch("", moo(0, 176 + 8 * k, 800, 0, peak=2.5) + moo(720, 146 + 8 * k, 900, -2, peak=0, id="last") + [
        thud(190, 170, -4, "fall", start=fall), L("fallslap", noise("pink"), env([(0, 1), (42, 0)]), -10, [bp(620, 0.9)], start=fall),
    ], seed=1211 + i, master=[hp(60), rev(0.18, 0.1, 320)])


@group("cow_ambient", 3, -21)
def _(i, k):
    # A cow with nothing to complain about: one long moo
    return patch("", moo(0, [170, 184, 158][i], [1400, 1150, 1650][i], 0), seed=1221 + i, master=[hp(60), rev(0.16, 0.08, 300)])


# ---------------------------------------------------------------- panda
# A panda bleats, higher and softer than its size: a short nasal call through a small mouth, broken by a quick flutter
# like a lamb's, over a breath of air
BLEAT = [(520, 1.6, 2), (1250, 2.4, 2), (2500, 3.5, -7)]


def bleat(at, hz, ms, gain, peak=1.5, id="bleat"):
    glide = [(0, -3), (ms * 0.15, peak), (ms * 0.6, 0.5), (ms, -4)]
    # The flutter is drawn into the loudness beat by beat, a little uneven, so it stays a voice's and never a buzzer's
    swell = lambda t: t / (ms * 0.12) if t < ms * 0.12 else 1 - 0.25 * (t - ms * 0.12) / (ms * 0.53) if t < ms * 0.65 else 0.75 * (ms - t) / (ms * 0.35)
    beats, t = [(0, 0)], 26
    while t < ms - 30:
        n = len(beats)
        beats.append((t, round(swell(t) * (1 if n % 2 else 0.12), 3)))
        t += 27 + n * 7 % 5
    amp = env(beats + [(ms, 0)], "linear")
    mouth = {"type": "formant", "shift_semitones": 0, "mix": 0.88, "bands": [{"hz": h, "q": q, "gain_db": db} for h, q, db in BLEAT]}
    return [L(f"{id}{at}", {"type": "osc", "shape": "saw", "hz": {"random": {"rate_hz": 14, "depth": hz * 0.015}, "base": hz},
                            "pitch_semitones": env(glide, "linear")}, amp, gain, [shaper(3), mouth, lp(3800)], start=at),
            L(f"{id}{at}_air", noise("pink"), amp, gain - 13, [mouth, lp(4600)], start=at)]


@group("panda_hit", 3, -18)
def _(i, k):
    # A short, high yelp with a huff behind it
    return patch("", bleat(0, 400 + 25 * k, 230 + 20 * i, 0, peak=4) + [
        L("huff", noise("pink"), env([(0, 0), (25, 1), (150, 0)]), -10, [bp(800, 0.8)], start=170)], seed=1301 + i, master=[hp(110), rev(0.12, 0.06, 200)])


@group("panda_death", 2, -18)
def _(i, k):
    # Two bleats, the second sinking, then the soft weight of it going down
    fall = 1050 + 50 * i
    return patch("", bleat(0, 340 + 20 * k, 420, 0, peak=2) + bleat(480, 285 + 20 * k, 620, -2, peak=0, id="last") + [
        thud(150, 190, -4, "fall", start=fall)], seed=1311 + i, master=[hp(80), rev(0.16, 0.08, 280)])


@group("panda_ambient", 3, -24)
def _(i, k):
    # A contented bleat, or two
    calls = [[(0, 330, 460)], [(0, 355, 300), (380, 325, 420)], [(0, 305, 620)]][i]
    layers = [layer for at, hz, ms in calls for layer in bleat(at, hz, ms, 0)]
    return patch("", layers, seed=1321 + i, master=[hp(110), rev(0.16, 0.08, 280)])


# A buffalo grunts more than it lows. Its voice is the dire boar's recorded grunts, slowed to a chest twice as deep, as
# the moss boar's is: a synthesized one read as a zap
def grumble(clip, at, down, gain):
    return L(f"grumble{at}", {"type": "sample", "file": f"../../OpenGLTest/assets/sfx/dire_boar_ambient_{clip}.wav", "pitch_semitones": down},
             gain=gain, start=at, fx=[shaper(4)])


def snort_out(at, ms, gain):
    """Air blown hard through wet nostrils."""
    return L(f"snort{at}", noise("pink"), env([(0, 0), (25, 1), (ms * 0.5, 0.5), (ms, 0)]), gain, [bp(780, 0.8), flutter(34, 11)], start=at)


@group("buffalo_hit", 3, -17)
def _(i, k):
    # Struck: a deep, angry grunt and the breath blown out after it
    return patch("", [grumble([5, 3, 1][i], 0, -6 - i * 0.5, 0), snort_out(260 + 20 * i, 260, -11)], seed=1231 + i,
                 master=[hp(45), rev(0.14, 0.07, 240)])


@group("buffalo_death", 2, -16)
def _(i, k):
    fall = 1500 + 60 * i
    return patch("", [grumble(5 - i, 0, -6, 0), grumble(1 + i, 560, -9, -2), thud(150, 240, -1, "fall", start=fall),
                      L("fallslap", noise("pink"), env([(0, 1), (60, 0)]), -8, [bp(480, 0.8)], start=fall)], seed=1241 + i,
                 master=[hp(45), rev(0.2, 0.1, 380)])


@group("buffalo_ambient", 3, -21)
def _(i, k):
    # Grumbling at the snow: one or two slow grunts, or one and a snort
    second = [grumble(4, 620, -9, -3), snort_out(640, 320, -12), grumble(3, 700, -8, -4)][i]
    return patch("", [grumble([5, 2, 1][i], 0, -8, 0), second], seed=1251 + i, master=[hp(45), rev(0.16, 0.08, 280)])


# A moose croaks: a short, hollow "ough" through a very long nose, said again and again. The boar's recorded throat once more,
# higher than the buffalo's and through a nose that rings at 330 and 900 Hz; only the long call is a throat of its own
MOOSE_NOSE = {"type": "formant", "shift_semitones": 0, "mix": 0.6, "bands": [{"hz": 330, "q": 2.5, "gain_db": 4},
                                                                          {"hz": 900, "q": 3, "gain_db": -3}, {"hz": 2100, "q": 3, "gain_db": -12}]}


def ough(at, clip, down, ms, gain):
    amp = env([(0, 0), (18, 1), (ms * 0.45, 0.8), (ms, 0)], "linear")
    return L(f"ough{at}", {"type": "sample", "file": f"../../OpenGLTest/assets/sfx/dire_boar_ambient_{clip}.wav", "pitch_semitones": down},
             amp, gain, [shaper(4), MOOSE_NOSE, lp(2400)], start=at)


@group("moose_hit", 3, -17)
def _(i, k):
    # Struck: one hard croak and the wind knocked out of it
    return patch("", [ough(0, [5, 3, 1][i], -4 + k, 420, 0), snort_out(190 + 20 * i, 240, -9)], seed=1261 + i,
                 master=[hp(50), rev(0.16, 0.08, 260)])


@group("moose_death", 2, -16)
def _(i, k):
    down = 1650 + 60 * i
    return patch("", [ough(0, 5 - i, -4, 460, 0)] + moo(420, 150 + 8 * k, 1050, -14, peak=1, id="moan") + [
        ough(480, 2 + i, -7, 950, -2), snort_out(560, 850, -9),
        thud(150, 240, -1, "fall", start=down), L("fallslap", noise("pink"), env([(0, 1), (60, 0)]), -8, [bp(480, 0.8)], start=down),
        # The rack strikes the ground after the body
        L("rack", modal("wood", 0.7, 0.5, 0.3), None, -12, start=down + 90)], seed=1271 + i, master=[hp(45), rev(0.2, 0.1, 380)])


@group("moose_ambient", 3, -21)
def _(i, k):
    # Two croaks, three quick ones, or the long rising call that carries through the wood
    if i == 2:
        # The boar's throat breaks up under the call, or it reads as one pure tone
        return patch("", moo(0, 212, 1700, -4, peak=4, id="call") + [ough(40, 2, -6, 900, -1), ough(800, 4, -7, 800, -4), snort_out(200, 1300, -10)], seed=1283, master=[hp(70), rev(0.4, 0.16, 700)])
    calls = [[(0, 5), (760, 2)], [(0, 1), (520, 5), (1040, 3)]][i]
    return patch("", [ough(at, clip, -5, 400, -2 * n) for n, (at, clip) in enumerate(calls)], seed=1281 + i,
                 master=[hp(55), rev(0.34, 0.13, 600)])


@group("moose_threat", 2, -18)
def _(i, k):
    # The warning: a blast through the nose, a growl under it, and the forefoot tearing at the ground (0.52 and 0.98 s)
    scrape = lambda at: L(f"scrape{at}", noise("pink"), env([(0, 0), (60, 1), (210, 0)]), -9, [bp(620, 0.7), flutter(60, 9)], start=at)
    return patch("", [snort_out(60, 420, -2), ough(90, [1, 4][i], -8, 900, 0), scrape(430), scrape(890)], seed=1291 + i,
                 master=[hp(45), rev(0.16, 0.08, 280)])


@group("milk_squirt", 3, -23)
def _(i, k):
    # One pull: a thin jet hissing against the pail's side and into what is in it already
    return patch("", [
        L("jet", noise("pink"), env([(0, 0), (35, 1), (150, 0.7), (270 + 20 * i, 0)], "linear"), 0,
          [bp(env([(0, 2600 + 200 * k), (270, 1700 + 150 * k)]), 1.1), flutter(48, 5)]),
        L("froth", parts("bubble", env([(0, 120), (120, 420), (300, 0)]), (900, 3600), (4, 16), chirp=5, jitter=12),
          env([(0, 0), (60, 1), (330, 0)], "linear"), -5),
        L("pail", noise("pink"), env([(0, 0), (30, 1), (230, 0)], "linear"), -7, [bp(620 + 60 * k, 2.2)]),
    ], seed=1261 + i, master=[hp(280), rev(0.12, 0.06, 160)])


# ---------------------------------------------------------------- dinosaurs
def rumble(clip, at, down, gain):
    return L(f"rumble{at}", {"type": "sample", "file": f"../../OpenGLTest/assets/sfx/dire_boar_ambient_{clip}.wav", "pitch_semitones": down},
             gain=gain, start=at, fx=[shaper(5)])


def rattle(id, at, ms, gain, low=26, high=44, hz=(420, 1700)):
    """A crocodile's throat: separate clicks run into a growl."""
    return creak(id, at, ms, gain, low, high, hz)


# Short, two-register pack calls. The first dry clacks carry at a distance, then the throat opens.
def rasp(at, ms, pitch, gain, clip=3):
    return recorded(f"rasp{at}", f"dire_boar_hit_{clip}", at, pitch, gain, ms,
                    [hp(220), lp(4600), shaper(8), flutter(39, 6)], skip=210, attack=8)


@group("jungle_raptor_call", 3, -18)
def _(i, k):
    gap = [285, 215, 340][i]
    return patch("", [
        rattle("clicks", 0, 160, -3, 16, 38, (900, 3300)),
        rasp(12, gap - 10, 4 + k, -2, 2), rasp(gap, 480, 1 + k, 0, 3 + i % 2),
        recorded("bark", "crow_hit_1", gap, -8 + k, -3, 400, [hp(620), shaper(4)]),
        breath("hiss", gap + 180, 370, 1300, 2600, -11, .7, (44, 6)),
    ], seed=1801 + i, master=[hp(150), rev(.24, .09, 460)])


@group("jungle_raptor_hit", 3, -17)
def _(i, k):
    return patch("", [rasp(5, 295, 3 + k, 1, [4, 2, 3][i]), thud(240 + 20*k, 90, -4),
                      rattle("snarl", 110, 205, -6, 68, 37), breath("air", 10, 235, 950, 2400, -9)],
                 seed=1811 + i, master=[hp(125), rev(.13, .06, 190)])


@group("jungle_raptor_death", 2, -17)
def _(i, k):
    return patch("", [rasp(0, 380, 1 + k, 0), recorded("choke", f"dire_boar_death_{1+i}", 220, -3, -2, 810,
                      [hp(170), shaper(6), flutter(28, 8)], 180), rattle("last", 590, 570, -6, 42, 14),
                      breath("hiss", 665, 610, 540, 1500, -9)] + fall(1050, 210, -4),
                 seed=1821+i, master=[hp(95), rev(.21, .09, 350)])


# A single long open cry over the whistle of air, with the same rasp in the dive and the calls.
def shriek(at, ms, down, gain, clip):
    return recorded(f"cry{at}", f"crow_death_{clip}", at, down, gain, ms,
                    [hp(420), shaper(6), flutter(56, 4)], skip=30)


@group("pterodactyl_call", 3, -20)
def _(i, k):
    return patch("", [shriek(0, 830, -4 + k, 0, 1 + i % 2), shriek(110, 840, -9 + k, -4, 1),
                      breath("whistle", 0, 970, 1500, 3400, -9, 1.8, (48, 5)),
                      rattle("beak", 790, 200, -12, 16, 34, (1100, 3000))],
                 seed=1831+i, master=[hp(310), rev(.44, .17, 920)])


@group("pterodactyl_dive", 2, -17)
def _(i, k):
    return patch("", [shriek(0, 660, 3+k, 0, 1), shriek(275, 810, -4+k, -2, 2),
                      breath("wind", 0, 1270, 310, 1600, -4, .6, (19, 3), .73),
                      breath("pass", 670, 490, 650, 3200, -7, .8, (36, 4), .43)],
                 seed=1841+i, master=[hp(160), rev(.32, .11, 660)])


@group("pterodactyl_hit", 3, -17)
def _(i, k):
    return patch("", [shriek(0, 340, 4+2*k, 0, 1+i%2), thud(290+20*k, 80, -6),
                      breath("wing", 45, 210, 510, 1350, -5, .6, (28, 10), .16)],
                 seed=1851+i, master=[hp(170), rev(.18, .07, 260)])


@group("pterodactyl_death", 2, -17)
def _(i, k):
    return patch("", [shriek(0, 735, -1+k, 0, 1), shriek(370, 850, -8+k, -2, 2),
                      breath("tumble", 420, 940, 330, 1050, -5, .55, (12, 10)),
                      breath("wings", 1160, 360, 240, 730, -4, .6, (25, 9), .1)] + fall(1160, 190, -4),
                 seed=1861+i, master=[hp(115), rev(.27, .12, 530)])


# A low, resonant nasal call that breaks into a much rougher open bellow on a charge.
def frill_voice(i, ms, hz, gain):
    # Keep the recorded onset and throat dominant. The quiet low underneath only carries the last breath.
    return moo(0, hz, ms, gain - 18, peak=2) + [
        recorded("chest", f"dire_boar_hit_{3 + i % 2}", 0, -10 + i, 4, ms,
                 [hp(60), lp(2700), shaper(5)], 110, 24),
        breath("nose", ms * .44, ms * .72, 450, 1650, -5, .7, (18, 3), .45)]


@group("triceratops_ambient", 3, -22)
def _(i, k):
    ms = [870, 1080, 1230][i]
    return patch("", frill_voice(i, ms, 86 + 6*k, -2) + [rumble(2+i, 0, -8, 0), snort_out(ms-60, 390, -8)],
                 seed=1871+i, master=[hp(48), lp(1900), rev(.25, .1, 460)])


@group("triceratops_roar", 2, -15)
def _(i, k):
    return patch("", frill_voice(i, 1390, 122 + 6*k, 0) + [
        rumble(3-i, 0, -8, -4), rasp(215, 1030, -6+k, 1), snort_out(1230, 450, -7)],
        seed=1881+i, master=[shaper(4), hp(46), rev(.36, .14, 820)])


@group("triceratops_step", 3, -22)
def _(i, k):
    return patch("", [earth(0, i+1, -6+k, -3, 215), thud(148+9*k, 170, -4),
                      thump(175, 245, -2), clods("grit", 55, 165, 155, -8)],
                 seed=1891+i, master=[hp(46), rev(.14, .06, 210)])


@group("triceratops_hit", 3, -17)
def _(i, k):
    return patch("", frill_voice(i, 430, 125 + 7*k, -3) + [
        rumble([3, 5, 1][i], 0, -5+k, 1), thud(190+12*k, 110, -4), snort_out(190, 270, -8)],
        seed=1901+i, master=[shaper(4), hp(50), rev(.2, .08, 340)])


@group("triceratops_death", 2, -16)
def _(i, k):
    return patch("", frill_voice(i, 1450, 88+4*k, 0) + [rumble(3-i, 0, -8, 0),
        recorded("groan", f"dire_boar_death_{1+i}", 790, -12, -1, 1360, [hp(50), lp(1300)], 210),
        snort_out(1720, 630, -8), earth(2040, i+1, -10, -3), thump(155, 300, -7)] + fall(2050, 145, -3),
        seed=1911+i, master=[shaper(4), hp(40), rev(.35, .14, 820)])


# The T-rex is a crocodile the size of a house, not cattle: nothing in it holds or glides a note. `croc` is the closed mouth's
# bellow, a throat opening some thirty times a second and never twice at the same interval, so it is heard as beats and not as a
# pitch; `torn` is the scream over it, grains out of the dire boar's recorded squeal at a bigger size, each at a pitch of its own
def croc(id, at, ms, hz, gain, top=1500, swell=0.25):
    chest = {"type": "formant", "mix": 0.9, "bands": [{"hz": h, "q": q, "gain_db": db} for h, q, db in
                                                        ((115, 1.2, -5), (250, 1.3, 0), (520, 1.4, 1), (980, 1.6, -2))]}
    return L(id, {"type": "osc", "shape": "saw", "hz": {"random": {"rate_hz": 24, "depth": hz * 0.3}, "base": hz}},
             env([(0, 0), (ms * swell, 1), (ms * 0.7, 0.75), (ms, 0)], "linear"), gain,
             [shaper(12), hp(85), chest, lp(top), flutter(11, 4)], start=at)


def torn(id, at, ms, down, gain, low, high, clip="dire_boar_hit_3", span=(0.12, 0.6), beat=31, swell=0.12, wild=3.0):
    return L(id, {"type": "granular", "file": f"../../OpenGLTest/assets/sfx/{clip}.wav", "grain_ms": 70, "density_hz": 46,
                  "position": env([(0, span[0]), (ms, span[1])], "linear"), "position_jitter": 0.06, "pitch_semitones": down,
                  "pitch_jitter": wild, "spread": 0.3},
             env([(0, 0), (ms * swell, 1), (ms * 0.6, 0.8), (ms, 0)], "linear"), gain,
             [shaper(12), hp(low), lp(high), flutter(beat, 6)], start=at)



@group("trex_roar", 2, -13)
def _(i, k):
    # The bellow opens into a scream torn over it, both beating roughly; then the scream gives out and the throat rattles on
    # by itself under the last of the breath
    return patch("", [
        recorded("roar", f"dire_boar_hit_{3+i}", 0, -14+k, 3, 2160, [hp(58), shaper(7), lp(2800)], 150, 45),
        croc("bellow", 0, 2470, 27 + 2 * k, -7), rattle("throat", 60, 2750, -1, 34, 24, (110, 900)),
        torn("body", 40, 2200, -15 + 0.5 * k, 1, 90, 1500, "dire_boar_hit_4" if i else "dire_boar_hit_3", beat=27),
        torn("scream", 145, 1740, -5 + 0.7 * k, 3, 700, 6000, span=(0.15, 0.55), beat=37),
        torn("shriek", 380, 1320, -7 + k, 1, 900, 6000, "crow_death_1", (0.1, 0.45), 43, 0.2, 4.0),
        breath("air", 80, 2700, 900, 2650, -3, 0.5, (29, 8), 0.2),
        L("chest", noise("brown"), env([(0, 0), (200, 1), (1700, 0.8), (2800, 0)], "linear"), -5, [bp(88, 0.8), flutter(17, 10)]),
    ], seed=1921 + i, master=[shaper(4), hp(34), rev(0.42, 0.18, 1300)])


@group("trex_snore", 2, -21)
def _(i, k):
    # In: the slack throat dragging at the air. Out: a long low purr with the breath through it. The recorded grunts, slowed to
    # a third, are the flesh of it; clicks alone are a zipper
    out = 1260 + 110 * i
    return patch("", [rumble([2, 5][i], 0, -17 + 0.5 * k, 1), rumble([4, 1][i], 520, -16 + 0.5 * k, 0), croc("draw", 0, 1180, 14 + k, -13, 1000, 0.6),
                      breath("inair", 0, 1240, 220, 610, -2, 0.6, (14, 7), 0.65),
                      rumble([5, 2][i], out, -19 + 0.5 * k, -3), croc("purr", out, 1730, 21 + k, -5, 800, 0.2), breath("outair", out, 1900, 295, 590, -5, 0.5, (20, 5), 0.2)],
                 seed=1931 + i, master=[shaper(3), hp(40), rev(0.24, 0.1, 500)])


@group("trex_stir", 2, -20)
def _(i, k):
    # Half awake: a closed-mouth growl that swells and sinks, and air drawn in through the nose before it is over
    return patch("", [rumble([5, 2][i], 0, -12 + k, 0), rumble([1, 4][i], 330, -14 + k, -1), croc("growl", 0, 920, 23 + 2 * k, -4, 1100, 0.45),
                      breath("air", 60, 1000, 420, 760, -9, 0.6, (24, 7), 0.4), breath("sniff", 760 + 50 * i, 470, 510, 1060, -4, 0.8, (30, 5), 0.6)],
                 seed=1941 + i, master=[shaper(3), hp(40), rev(0.24, 0.1, 460)])


@group("trex_step", 3, -19)
def _(i, k):
    # Tons set down: a blow the ground answers low, a little earth, no ring
    return patch("", [earth(12, i+1, -12+k, -1, 405), thud(103 + 8 * k, 165, -5), L("sole", noise("pink"), env([(0, 0), (34, 1), (210, 0)]), 1, [bp(300 + 25 * k, 0.4)]),
                      L("ground", noise("brown"), env([(0, 0), (40, 1), (460, 0)]), 0, [hp(38), lp(170, slope=24)]),
                      L("earth", parts("burst", env([(0, 300), (300, 0)]), (420, 3400), (4, 18), q=2), env([(0, 1), (340, 0)], "linear"), 1)],
                 seed=1951 + i, master=[rev(0.2, 0.09, 380)])


@group("trex_bite", 2, -16)
def _(i, k):
    # A hiss of breath behind the lunge, then the jaws shut: bone on bone, heavy and dry, and a growl held in the closed mouth
    shut = 45 + 8 * i
    return patch("", [breath("lunge", 0, shut + 70, 700, 1300, -7, 0.6, (36, 6), 0.7), rumble([1, 5][i], 0, -8 + k, -3), rumble([5, 2][i], shut + 60, -13 + k, -3),
                      recorded("teeth", f"hit_wood_{i+1}", shut, -1, 3, 155, [hp(190), shaper(6)], 44, 1),
                      recorded("crack", f"skeleton_hit_{(1, 6)[i]}", shut+16, -9, -1, 130, [hp(370)], 6, 1), thud(150 + 10 * k, 150, 1, "jaw", start=shut),
                      L("close", noise("pink"), env([(0, 1), (60, 0)]), -6, [bp(1300, 0.7)], start=shut),
                      croc("held", shut + 40, 520, 31 + 2 * k, -11, 1200, 0.15)],
                 seed=1961 + i, master=[shaper(4), hp(42), rev(0.18, 0.08, 300)])


@group("trex_hit", 3, -17)
def _(i, k):
    # A snarl through the teeth over the blow: short, harsh, and it ends in the throat's rattle
    return patch("", [rasp(0, 460, -14+k, 2, 2+i), click(3700, 52, -5), thud(150 + 10 * k, 130, -3), croc("growl", 0, 560 + 40 * i, 36 + 3 * k, -4, 1500, 0.08), rattle("snarl", 60, 620, -2, 46, 26, (180, 1300)),
                      torn("bark", 0, 460 + 40 * i, -11 + 1.2 * k, 1, 260, 5000, ["dire_boar_hit_3", "dire_boar_hit_4", "dire_boar_hit_2"][i], (0.15, 0.4), 38, 0.06),
                      breath("air", 0, 520, 900, 1500, -9, 0.6, (34, 8), 0.12)],
                 seed=1971 + i, master=[shaper(5), hp(38), rev(0.2, 0.09, 380)])


@group("trex_death", 2, -14)
def _(i, k):
    # The roar breaks: the scream cracks off early, the beats of the throat come slower and slower, and the last is only air.
    # The fall itself is the slam its body makes
    return patch("", [
        recorded("collapse", f"dire_boar_death_{1+i}", 0, -16+k, 3, 2300, [hp(48), shaper(6), lp(2500)], 110),
        torn("scream", 0, 970, -6 + 0.7 * k, 3, 600, 5500, span=(0.15, 0.5), beat=35, swell=0.08),
        torn("body", 0, 1700, -16 + 0.5 * k, 1, 80, 1400, "dire_boar_hit_4", beat=25, swell=0.08),
        croc("bellow", 0, 1500, 32 + 2 * k, -2, swell=0.1), croc("failing", 1150, 1400, 19 + k, -2, 1000, 0.2),
        rattle("last", 700, 2100, -1, 30, 11, (120, 850)), breath("air", 0, 1700, 600, 1300, -7, 0.5, (26, 8), 0.12),
        breath("out", 1660, 1320, 250, 520, -4, 0.7, (13, 8), 0.2),
    ], seed=1981 + i, master=[shaper(6), hp(34), rev(0.36, 0.16, 1000)])


# ---------------------------------------------------------------- garden bosses
# The Old Bloom is wood and wet leaves: it creaks, tears and moans through a hollow stalk. The Antlered One is a stag as
# big as a house: a red deer's rough, falling roar rather than an elk's bugle, since any call that climbs in pitch read
# as a power-up jingle
HOLLOW = [(420, 0.9, 0), (980, 1.2, -2), (2500, 1.8, -7)]


def splinter(id, at, ms, rate, gain, hz=(500, 2600)):
    """Wood giving way: uneven dry cracks, dense at first."""
    return L(id, parts("burst", env([(0, rate), (ms, 0)]), hz, (5, 32), q=3, jitter=14),
             env([(0, 1), (ms, 0)]), gain, [bp(1100, 0.5)], start=at)


def rustle(id, at, ms, gain, hz=2600):
    """Big leaves dragged over each other."""
    return L(id, noise("pink"), env([(0, 0), (ms * 0.3, 1), (ms, 0)]), gain,
             [bp(hz, 0.7), {"type": "gain", "db": {"random": {"rate_hz": 28, "depth": 9}, "base": -3}}], start=at)


def moan(at, hz, ms, glide, gain, id="moan"):
    """The Old Bloom's voice: a slow breath through a hollow stalk."""
    return voice(f"{id}{at}", hz, ms, glide, HOLLOW, 0, gain, start=at, rough=0.12, breath=3, tilt=2400, drive=8)


@group("old_bloom_hit", 3, -17)
def _(i, k):
    # A blow into a living heart: a wet slap on something heavy, sap spattering, fibers snapping. No voice: a short
    # moan under a blow read as a buzzer
    return patch("", [
        thud(210 + 15 * k, 130, 0),
        L("slap", noise("pink"), env([(0, 1), (55, 0)]), -4, [bp(900 + 90 * k, 0.8)]),
        L("spray", noise(), env([(0, 1), (30, 0)]), -12, [bp(5200, 0.7)]),
        splinter("fibers", 15, 190, 90, -3, (900, 5200)),
        L("spatter", parts("burst", env([(0, 240), (260, 0)]), (420, 1900), (8, 34), q=4, chirp=5), env([(0, 1), (300, 0)]), -5, start=25),
    ],
        seed=701 + i, master=[hp(60), shaper(6), rev(0.22, 0.1, 380)])


@group("old_bloom_death", 1, -16)
def _(i, k):
    # Three moans, each lower, while the stalk creaks; then it gives and the whole flower comes down
    return patch("", moan(0, 210, 800, [(0, 0), (260, 3), (800, -3)], 0)
                 + moan(980, 180, 900, [(0, 0), (260, 2), (900, -5)], -2, id="more")
                 + moan(2100, 150, 1300, [(0, 0), (300, 1), (1300, -9)], -3, id="sink") + [
        creak("strain", 500, 900, -4, 16, 44),
        creak("give", 2500, 1300, -1, 20, 70),
        splinter("snap", 3700, 420, 170, 0),
        rustle("leaves", 3500, 1000, -5),
        thud(150, 380, 3, "fall", start=3950),
        rustle("settle", 4100, 900, -10, 1800),
    ], seed=711, master=[hp(45), rev(0.34, 0.16, 900)])


@group("bloom_cry", 2, -16)
def _(i, k):
    # Its roar: air forced out through a hollow stalk, sagging as it goes, all its leaves shivering and its wood straining
    return patch("", moan(0, 142 + 8 * k, 1500, [(0, 1), (300, 2), (1000, -1), (1500, -7)], -2) + [
        L("gale", noise("pink"), env([(0, 0), (160, 1), (900, 0.8), (1500, 0)], "linear"), 0,
          [{"type": "formant", "shift_semitones": 0, "mix": 0.9,
            "bands": [{"hz": hz, "q": q * 2, "gain_db": db} for hz, q, db in HOLLOW]}, flutter(30, 6)]),
        rustle("shiver", 120, 1500, -4, 3200),
        creak("stalk", 60, 900, -3, 22, 60),
    ], seed=721 + i, master=[hp(60), rev(0.34, 0.16, 850)])


@group("bloom_peel", 1, -19)
def _(i, k):
    # The guard leaves let go one by one: long wet creaks, a pop at each, leaves dragging open. Nothing sharp: a rest
    pops = [L(f"pop{n}", noise("pink"), env([(0, 1), (45, 0)]), -4 - n, [bp(520 + 70 * n, 1.2)], start=at)
            for n, at in enumerate((20, 560, 980, 1400))]
    return patch("", pops + [
        creak("first", 0, 780, 0, 24, 58),
        creak("second", 700, 900, -2, 16, 50, (220, 900)),
        rustle("open", 200, 1000, -7, 2100),
        rustle("lie", 1100, 1000, -9, 1700),
    ] + moan(1300, 130, 900, [(0, 0), (300, 1), (900, -4)], -9, id="sigh"), seed=731, master=[hp(60), rev(0.26, 0.12, 520)])


@group("bloom_shrug", 3, -20)
def _(i, k):
    # A blow a guard leaf shrugs off: a dull slap on something thick and wet that gives, then the leaf swinging back
    # and forth, each swing a shorter, softer brush against its neighbors. No sap, no crack: nothing was hurt
    swings = [rustle(f"swing{n}", at, 170 - 14 * n, -3 - 4 * n, 1500 + 130 * k - 120 * n)
              for n, at in enumerate((45, 185, 330, 480))]
    return patch("", [
        L("slap", noise("pink"), env([(0, 0), (3, 1), (70, 0)]), 0, [bp(430 + 40 * k, 0.9), lp(1300, slope=24)]),
        thud(165 + 12 * k, 90, -3),
        L("give", noise("brown"), env([(0, 0), (30, 1), (190, 0)]), -4, [bp(300 + 25 * k, 1.1)], start=20),
        creak("stem", 60, 330, -7, 22, 48),
    ] + swings, seed=736 + i, master=[hp(70), lp(4200), rev(0.2, 0.08, 320)])


@group("root_burst", 3, -18)
def _(i, k):
    # A root through the floor: soil thrown up, the heave under it, wood cracking as it stops
    return patch("", [
        thud(170 + 12 * k, 170, 1),
        L("soil", noise("brown"), env([(0, 0), (6, 1), (180, 0)]), -1, [hp(90), lp(900, slope=24)]),
        L("clods", parts("burst", env([(0, 360), (260, 0)]), (500, 3400), (4, 24), q=2), env([(0, 1), (300, 0)]), -4),
        splinter("crack", 55 + 10 * i, 170, 120, -2, (700, 5600)),
        L("spray", noise(), env([(0, 0), (8, 1), (120, 0)]), -17, [bp(5000, 0.6)]),
    ], seed=741 + i, master=[shaper(3), rev(0.2, 0.09, 320)])


def bellow(at, hz, ms, glide, gain, id="bellow"):
    """A stag's roar: a rough throat, as much breath as voice, shaking all through."""
    layers = voice(f"{id}{at}", hz, ms, glide, THROAT, 0, gain, start=at, rough=0.14, breath=2, tilt=2600, drive=10)
    for layer in layers:
        layer["fx"].append({"type": "gain", "db": {"random": {"rate_hz": 38, "depth": 8}, "base": -2}})
    return layers


@group("antlered_one_hit", 3, -17)
def _(i, k):
    # A blow on a bark hide: a dull knock of wood on something heavy, chips flying, a snort of breath behind it
    return patch("", [
        L("bark", modal("wood", 0.8 + 0.06 * k, 0.5, 0.35, modes=24), None, -2),
        thud(190 + 14 * k, 120, 0),
        L("tick", noise(), env([(0, 1), (16, 0)]), -12, [bp(5200, 0.7)]),
        splinter("chips", 8, 110, 90, -6, (900, 5200)),
        L("snort", noise("pink"), env([(0, 0), (40, 1), (90, 0.5), (240, 0)]), -8, [bp(760 + 60 * k, 0.8)], start=70),
    ], seed=751 + i, master=[hp(60), shaper(9), rev(0.2, 0.09, 340)])


@group("antlered_one_death", 1, -16)
def _(i, k):
    # A last roar that breaks, a long breath as its legs fold, then the trees on its head come down with it
    return patch("", bellow(0, 118, 1000, [(0, 1), (250, 2), (1000, -5)], 0)
                 + bellow(1100, 92, 1000, [(0, 0), (1000, -7)], -3, id="sink") + [
        creak("lean", 1700, 800, -3, 18, 60),
        thud(140, 420, 3, "fall", start=2550),
        splinter("boughs", 2560, 520, 170, -1),
        rustle("crowns", 2520, 1100, -5),
    ], seed=761, master=[hp(45), rev(0.34, 0.16, 900)])


@group("antlered_roar", 2, -16)
def _(i, k):
    # Two roars run together, the second longer and lower, over a chest that rumbles under both
    return patch("", bellow(0, 124 + 7 * k, 620, [(0, -1), (120, 2), (620, -3)], -1)
                 + bellow(560, 112 + 7 * k, 1250, [(0, 0), (200, 2), (800, 0), (1250, -7)], 0, id="long") + [
        L("chest", noise("brown"), env([(0, 0), (90, 1), (1300, 0.7), (1800, 0)], "linear"), 0,
          [bp(150, 0.7), {"type": "gain", "db": {"random": {"rate_hz": 24, "depth": 8}, "base": 0}}]),
        rustle("crowns", 500, 1200, -9, 3000),
    ], seed=771 + i, master=[hp(55), rev(0.36, 0.17, 950)])


# ---------------------------------------------------------------- the Lost Garden: gates and keys
def rub(id, at, ms, rate, gain, tune=1.0, top=3000, grain=(0.1, 0.6)):
    """Stone dragged over stone: grains ringing the stones, no hiss (see the quern)."""
    return L(id, {"type": "friction", "rate_hz": {"random": {"rate_hz": 9, "depth": rate * 0.5}, "base": rate},
                  "roughness": 1, "grain_ms": list(grain), "cascade": 0.6, "gain_jitter_db": 12},
             env([(0, 0), (ms * 0.12, 1), (ms * 0.75, 0.8), (ms, 0)], "linear"), gain,
             [hp(170), stone_body(tune), lp(top), flutter(16, 4)], start=at)


def dry_leaves(id, at, ms, rate, gain, hz=(1500, 7000)):
    """A wall of leaves shaken: hundreds of tiny dry flakes, no steady hiss."""
    return L(id, parts("burst", env([(0, rate), (ms * 0.4, rate * 0.6), (ms, 0)]), hz, (2, 14), q=2, jitter=15),
             env([(0, 0.5), (ms * 0.12, 1), (ms, 0)], "linear"), gain, start=at)


# The gates' locks are old bronze set in wood: a clank that is gone at once, never a bell
BRONZE = [(560, -2, 70), (845, 0, 85), (1290, -3, 70), (1870, -6, 55), (2740, -9, 40)]


@group("garden_unlock", 2, -19)
def _(i, k):
    # The key goes in, turns past two wards, the bolt falls and the loose plate shakes in its leaves
    ward = lambda at, gain: modes(f"ward{at}", BRONZE, gain, at, 1.5 + 0.05 * k)
    return patch("", [
        L("slide", {"type": "friction", "rate_hz": 190, "roughness": 0.9, "grain_ms": [0.05, 0.3], "cascade": 0.5, "gain_jitter_db": 10},
          env([(0, 0), (30, 1), (170, 0)], "linear"), -8,
          [hp(600), {"type": "resonator", "material": "metal", "size": 0.25, "damping": 0.8, "mix": 0.7}]),
        ward(230 + 10 * i, -9), ward(330, -7),
        modes("bolt", BRONZE, 2, 520, 0.78 + 0.03 * k),
        thud(210, 110, 1, "seat", 520),
        L("snap", noise(), env([(0, 1), (9, 0)]), -9, [bp(2800, 0.8)], start=520),
        L("loose", parts("ping", env([(0, 30), (300, 0)]), (800, 2600), (14, 45), jitter=12), env([(0, 1), (340, 0)], "linear"), -11, start=590),
        dry_leaves("leaves", 560, 380, 320, -9),
    ], seed=801 + i, master=[shaper(4), rev(0.24, 0.11, 460)])


@group("garden_rattle", 3, -21)
def _(i, k):
    # Shaken and still shut: the plate jars in its frame a handful of times, unevenly, dry leaves with it
    jars = [(0, 0), (62 + 6 * i, -5), (128, -2), (196 + 9 * i, -7), (250, -4), (338 + 12 * i, -9)]
    return patch("", [modes(f"lock{at}", BRONZE, gain - 1, at, 1.2 + 0.05 * k + (at % 5) * 0.03, fx=[lp(4200)]) for at, gain in jars]
                 + [L(f"frame{at}", modal("wood", 0.4, 0.85, 0.5, modes=16), gain=gain - 4, start=at + 6) for at, gain in jars]
                 + [creak("hinge", 0, 380, -9, 40, 80, (400, 1500)), dry_leaves("shake", 0, 430, 480, -3), dry_leaves("rest", 380, 460, 180, -10)],
                 seed=811 + i, master=[rev(0.14, 0.07, 220)])


@group("garden_vines", 2, -20)
def _(i, k):
    # Thorn vines pulling tight: two long creaks of green wood, leaves dragged along, a twig or two giving
    return patch("", [
        creak("pull", 0, 460, 0, 30, 85, (260, 1100)),
        creak("tighten", 360, 560, -1, 24, 70 + 8 * i, (200, 850)),
        rustle("drag", 0, 900, -8, 2300),
        dry_leaves("leaves", 40, 860, 260, -5),
        splinter("twig", 300 + 60 * i, 90, 70, -9, (900, 4200)),
        splinter("knot", 700, 120, 60, -8, (700, 3600)),
    ], seed=821 + i, master=[hp(90), rev(0.2, 0.09, 360)])


@group("garden_rustle", 2, -21)
def _(i, k):
    # A wall of leaves withers: a long dry fall that thins out to single leaves ticking down
    return patch("", [
        dry_leaves("fall", 0, 1100, 620, 0, (1300, 6500)),
        L("sweep", noise("pink"), env([(0, 0), (140, 1), (500, 0.4), (1200, 0)], "linear"), -9,
          [bp(env([(0, 3000), (1100, 1500 + 150 * k)]), 0.7), flutter(26, 8)]),
        L("ticks", parts("click", env([(0, 40), (900, 22), (1650, 3)]), (1200, 4500), (1, 6), jitter=14),
          env([(0, 0.4), (500, 1), (1700, 0)], "linear"), -8),
        creak("stems", 80, 420, -10, 18, 40), dry_leaves("last", 700, 1300, 150, -9, (1300, 5200)),
    ], seed=831 + i, master=[rev(0.34, 0.14, 700)])


def glass(id, hz, notes, gain=0.0, ring=0.35):
    """The garden's flowers sing: a soft mallet on a glass cup with a breath of air in it."""
    seq = [{"at_ms": at, "semitones": st, "gain_db": db} for at, st, db in notes]
    cup = L(id, modal("glass", 0.45, 0.55, ring, hz=hz, modes=12), gain=gain - 2, fx=[lp(6200)])
    lid = L(id + "_lid", modal("glass", 0.3, 0.7, min(0.8, ring + 0.2), hz=hz * 2.76, modes=10), gain=gain - 6)
    hum = L(id + "_hum", {"type": "osc", "shape": "saw", "hz": hz, "unison": 5, "detune_cents": 16},
            env([(0, 0), (22, 1), (240, 0.45), (820, 0)], "linear"), gain - 6, [lp(env([(0, 2600), (700, 900)]))])
    fifth = L(id + "_fifth", {"type": "osc", "shape": "triangle", "hz": hz * 1.5, "unison": 3, "detune_cents": 12},
              env([(0, 0), (40, 1), (300, 0.3), (700, 0)], "linear"), gain - 10)
    air = L(id + "_air", noise("pink"), env([(0, 0), (8, 1), (60, 0.5), (420, 0)]), gain - 4, [bp(hz * 5, 0.8), flutter(18, 5)])
    knock = L(id + "_knock", modal("wood", 0.16, 0.6, 0.7, modes=10), gain=gain - 6)
    layers = [cup, lid, hum, fifth, air, knock]
    for layer in layers:
        layer["notes"] = seq
    return layers


# A pentatonic scale on G, so that any order of the flowers sounds like a tune
NOTES = {"red": 0, "yellow": 2, "blue": 4, "white": 7, "violet": 9, "orange": 12}
G4 = 392.0


def flower_note(color, step):
    @group(f"garden_note_{color}", 1, -19)
    def _(i, k):
        return patch("", glass("note", G4, [(0, step, 0)]) + [dry_leaves("petal", 0, 150, 420, -9)],
                     seed=841 + step, master=[rev(0.3, 0.16, 700)])


for color, step in NOTES.items():
    flower_note(color, step)


@group("garden_flowers_close", 1, -20)
def _(i, k):
    # A wrong one: three notes sinking off the scale, muffled as the petals fold over them
    layers = glass("sink", G4, [(0, 7, 0), (170, 3, -1), (380, -2, -1)], ring=0.6)
    for layer in layers:
        layer["fx"].append(lp(env([(0, 2600), (900, 500)])))
    return patch("", layers + [rustle("fold", 120, 700, -8, 2000), dry_leaves("leaves", 200, 560, 260, -8)],
                 seed=861, master=[rev(0.26, 0.12, 560)])


@group("garden_puzzle_solved", 1, -18)
def _(i, k):
    # The same flowers, all of them, climbing to the octave over leaves stirring
    return patch("", glass("rise", G4, [(0, 0, -3), (110, 4, -2), (220, 7, -1), (330, 12, 0), (460, 16, -1), (590, 19, -3)], ring=0.2) + [
        rustle("stir", 0, 1100, -12, 2800),
        L("glint", parts("ping", env([(0, 6), (420, 46), (1200, 0)]), (2600, 6500), (20, 80), jitter=14), env([(0, 0.4), (600, 1), (1300, 0)], "linear"), -17),
    ], seed=863, master=[rev(0.42, 0.2, 1100)])


@group("garden_bloom", 1, -20)
def _(i, k):
    # A bud or a carved sigil waking: petals pulling apart and two quiet notes swelling out of them
    swell = env([(0, 0), (420, 1), (900, 0.5), (1500, 0)], "linear")
    tone = lambda st, gain: L(f"tone{st}", {"type": "osc", "shape": "triangle", "hz": round(G4 * 2 ** (st / 12), 2), "unison": 5, "detune_cents": 14},
                              swell, gain, [lp(env([(0, 500), (500, 2600), (1400, 700)])), {"type": "chorus", "rate_hz": 0.6, "depth_ms": 3, "delay_ms": 14, "mix": 0.4}])
    return patch("", [tone(-12, -6), tone(-5, -5), tone(4, -9), rustle("petals", 0, 700, -5, 2300), dry_leaves("open", 40, 620, 240, -6),
                      creak("stem", 0, 380, -12, 16, 40)]
                 + glass("wake", G4, [(330, 7, -4), (520, 12, -5)], -4), seed=865, master=[hp(110), rev(0.36, 0.18, 900)])


@group("garden_chord", 1, -18)
def _(i, k):
    # The way is open: plucked low strings of wood under a slow warm swell, the flowers on top
    swell = env([(0, 0), (300, 1), (1300, 0.55), (2800, 0)], "linear")
    pad = lambda st, gain: L(f"pad{st}", {"type": "osc", "shape": "triangle", "hz": round(G4 * 2 ** (st / 12), 2), "unison": 5, "detune_cents": 12},
                             swell, gain, [lp(env([(0, 600), (500, 1900), (2600, 500)])), {"type": "chorus", "rate_hz": 0.5, "depth_ms": 3, "delay_ms": 16, "mix": 0.4}])
    string = L("string", {"type": "pluck", "hz": round(G4 / 4, 2)}, gain=-3, fx=[lp(2400)])
    string["notes"] = [{"at_ms": 0, "semitones": 0}, {"at_ms": 70, "semitones": 7, "gain_db": -1}, {"at_ms": 140, "semitones": 12, "gain_db": -2},
                       {"at_ms": 210, "semitones": 16, "gain_db": -3}]
    return patch("", [pad(-24, -5), pad(-17, -6), pad(-12, -7), pad(-8, -8), string] + glass("crown", G4, [(300, 7, -2), (440, 12, -4)], -5),
                 seed=867, master=[hp(70), rev(0.5, 0.24, 1500)])


@group("garden_key", 1, -20)
def _(i, k):
    # A small old key lifted off: it clinks twice in the hand, one flower answers
    clink = lambda at, tune, gain: modes(f"clink{at}", [(1450, 0, 120), (2310, -3, 100), (3720, -6, 70), (5150, -10, 45)], gain, at, tune)
    return patch("", [clink(0, 1, 0), clink(75, 1.13, -3), clink(190, 0.96, -9), L("grip", noise("pink"), env([(0, 0), (10, 1), (90, 0)]), -11, [bp(1300, 0.6)])]
                 + glass("answer", G4, [(120, 12, 0)], -3), seed=869, master=[rev(0.26, 0.13, 560)])


# ---------------------------------------------------------------- the Lost Garden: puzzles
@group("garden_dial_turn", 1, -20)
def _(i, k):
    return patch("", [rub("grate", 0, 210, 260, 0, 1.15), L("stop", modal("stone", 0.4, 0.7, 0.4, modes=20), gain=-3, start=195), thud(320, 50, -6, "seat", 195)],
                 seed=871, master=[shaper(3), rev(0.12, 0.06, 180)])


@group("garden_pull_stone", 1, -19)
def _(i, k):
    # The stone sinks into its foot and knocks home; something behind it answers with a clank
    return patch("", [rub("sink", 0, 330, 190, 0, 0.85, 2300, (0.2, 1.0)), L("home", modal("stone", 0.62, 0.6, 0.35, modes=26), gain=0, start=320), thud(180, 130, 0, "weight", 320),
                      modes("catch", BRONZE, -13, 400, 0.7),
                      L("dust", parts("burst", env([(0, 300), (220, 0)]), (1200, 5000), (2, 12), q=2), env([(0, 1), (240, 0)], "linear"), -13, start=330)],
                 seed=873, master=[shaper(4), rev(0.2, 0.09, 340)])


@group("garden_scratching", 1, -24)
def _(i, k):
    # Claws at the other side of an earth wall: short strokes in twos and threes, each a run of dry ticks in packed earth
    stroke = lambda at, ms, gain: [
        L(f"claw{at}", parts("click", env([(0, 60), (ms * 0.5, 190), (ms, 40)]), (500, 2600), (2, 9), jitter=12), env([(0, 0.3), (ms * 0.4, 1), (ms, 0)], "linear"), gain, start=at),
        L(f"earth{at}", parts("burst", env([(0, 260), (ms, 120)]), (400, 2400), (3, 14), q=1.5, jitter=14), env([(0, 0), (ms * 0.3, 1), (ms + 40, 0)], "linear"), gain - 2, start=at)]
    return patch("", stroke(0, 110, 0) + stroke(150, 90, -2) + stroke(290, 120, -1) + stroke(700, 100, -2) + stroke(850, 130, 0) + [
                      L("trickle", parts("burst", env([(0, 30), (500, 90), (1250, 0)]), (500, 2200), (3, 14), q=2, jitter=14), env([(0, 0.4), (400, 1), (1300, 0)], "linear"), -8)],
                 seed=875, master=[lp(2600), rev(0.16, 0.08, 260)])


@group("garden_channel_turn", 1, -20)
def _(i, k):
    return patch("", [rub("grind", 0, 380, 230, 0, 0.95, 2700, (0.15, 0.8)), L("settle", modal("stone", 0.52, 0.6, 0.4, modes=22), gain=-2, start=365), thud(240, 80, -4, "seat", 365)],
                 seed=877, master=[shaper(3), rev(0.14, 0.07, 220)])


@group("garden_channel_flow", 1, -21)
def _(i, k):
    # Water let on into dry stone: it runs in with a swell, gurgles round the bend and settles
    return patch("", [
        L("run", noise("pink"), env([(0, 0), (180, 1), (600, 0.7), (1300, 0)], "linear"), -5, [hp(250), bp({"random": {"rate_hz": 7, "depth": 260}, "base": 900}, 0.5)]),
        L("patter", parts("burst", env([(0, 260), (300, 620), (1250, 0)]), (500, 2600), (5, 22), q=0.9, jitter=12), env([(0, 0.4), (260, 1), (1290, 0)], "linear"), -6),
        L("gurgle", parts("bubble", env([(0, 40), (300, 130), (1250, 0)]), (260, 1100), (18, 60), chirp=1.5, jitter=12), env([(0, 0.4), (300, 1), (1300, 0)], "linear"), -1),
    ], seed=879, master=[rev(0.2, 0.1, 340)])


@group("garden_tile_light", 1, -21)
def _(i, k):
    # A leaf tile takes the foot and lights: a soft pat of leaves under one high flower
    return patch("", glass("light", G4, [(0, 16, 0)], ring=0.45) + [dry_leaves("pat", 0, 130, 420, -7), thud(330, 60, -9)], seed=881, master=[rev(0.24, 0.12, 460)])


@group("garden_tile_fall", 1, -19)
def _(i, k):
    # It gives way: twigs snap one after another, then the leaves go down the pit
    return patch("", [splinter("snap", 0, 130, 110, 0, (800, 4600)), splinter("second", 120, 180, 70, -3, (600, 3800)), creak("strain", 0, 160, -6, 40, 90),
                      thud(230, 90, -4, "drop", 60), dry_leaves("leaves", 90, 560, 480, -2), rustle("away", 160, 560, -8, 1700)],
                 seed=883, master=[rev(0.28, 0.14, 560)])


# ---------------------------------------------------------------- the Lost Garden: the waterfall
@group("garden_petrified_crack", 1, -19)
def _(i, k):
    tick = lambda at, size, gain: L(f"tick{at}", modal("stone", size, 0.95, 0.5, modes=18), gain=gain, start=at)
    return patch("", [tick(0, 0.3, -2), tick(95, 0.22, -7), tick(170, 0.26, -5), tick(330, 0.42, 0),
                      splinter("run", 0, 420, 60, -4, (900, 4800)), rub("shift", 200, 200, 160, -8, 1.1), thud(260, 70, -5, "give", 330),
                      L("grit", parts("burst", env([(0, 260), (200, 0)]), (1400, 5600), (2, 12), q=2), env([(0, 1), (230, 0)], "linear"), -10, start=330)],
                 seed=885, master=[shaper(12), rev(0.24, 0.12, 380)])


@group("garden_petrified_restored", 1, -18)
def _(i, k):
    # The stone bursts off it, shards patter down, and the thing under it is alive again
    return patch("", [L("burst", modal("stone", 0.48, 0.95, 0.25, modes=32), gain=-1), thud(230, 110, -2), splinter("shell", 0, 260, 140, -2, (800, 5200)),
                      L("shards", parts("burst", env([(0, 420), (420, 0)]), (900, 4600), (3, 20), q=3), env([(0, 1), (460, 0)], "linear"), -7), dry_leaves("leaves", 160, 700, 320, -7)]
                 + glass("alive", G4, [(150, 4, -2), (260, 7, -1), (370, 12, 0), (500, 16, -3)], 0, ring=0.25), seed=887, master=[shaper(3), rev(0.38, 0.18, 950)])


@group("garden_falls_murmur", 1, -25)
def _(i, k):
    # Four seconds of a small fall into a pool. WaterfallEffects lays the next one over its last second, so it fades
    # in and out over just that second
    whole = env([(0, 0), (1000, 1), (3000, 1), (4000, 0)], "linear")
    return patch("", [
        L("sheet", noise("pink"), whole, -3, [hp(260), bp({"random": {"rate_hz": 5, "depth": 380}, "base": 1300}, 0.35), flutter(22, 4)]),
        L("plunge", noise("brown"), whole, -5, [hp(120), lp(520, slope=24), flutter(12, 5)]),
        L("patter", parts("burst", 420, (700, 3600), (4, 18), q=1.0, jitter=12), whole, -9),
        L("bubbles", parts("bubble", 170, (350, 1500), (10, 36), chirp=5, jitter=14), whole, -6),
    ], seed=889, master=[], duration=4000)


# ---------------------------------------------------------------- the Lost Garden: its room mobs
@group("statue_wake", 2, -17)
def _(i, k):
    # A stone man stirs: his joints grind loose, a crack runs through him, moss and grit fall
    return patch("", [rub("joint", 0, 720, 120 + 15 * i, 0, 0.62, 1900, (0.3, 1.8)), rub("neck", 380, 460, 190, -5, 0.85),
                      L("crack", modal("stone", 0.6 + 0.04 * k, 0.95, 0.3, modes=32), gain=-3, start=60), splinter("run", 60, 380, 70, -6, (700, 3800)),
                      L("weight", noise("brown"), env([(0, 0), (200, 1), (760, 0)], "linear"), -6, [hp(60), lp(200, slope=24), flutter(14, 5)]),
                      L("grit", parts("burst", env([(0, 120), (400, 260), (950, 0)]), (900, 4600), (3, 18), q=2), env([(0, 0.5), (400, 1), (980, 0)], "linear"), -9)],
                 seed=891 + i, master=[shaper(4), rev(0.26, 0.11, 520)])


@group("statue_step", 3, -19)
def _(i, k):
    return patch("", [thud(150 + 12 * k, 150, 1), L("sole", modal("stone", 0.7 + 0.04 * k, 0.5, 0.5, modes=26), gain=-2), rub("joint", 60, 190, 150, -6, 0.7, 1900, (0.3, 1.5)),
                      L("floor", noise("brown"), env([(0, 0), (6, 1), (190, 0)]), -4, [hp(60), lp(240, slope=24)]),
                      L("grit", parts("burst", env([(0, 260), (170, 0)]), (900, 4200), (3, 14), q=2), env([(0, 1), (190, 0)], "linear"), -11)],
                 seed=901 + i, master=[shaper(6), rev(0.18, 0.08, 300)])


@group("statue_slam", 2, -15)
def _(i, k):
    return patch("", [thud(140 + 10 * k, 260, 2), L("fists", modal("stone", 0.78, 0.8, 0.3, modes=34), gain=0), L("snap", noise(), env([(0, 1), (22, 0)]), -5, [bp(2200, 0.7)]),
                      L("ground", noise("brown"), env([(0, 0), (6, 1), (420, 0)]), 0, [hp(55), lp(260, slope=24)]),
                      L("debris", parts("burst", env([(0, 520), (160, 180), (620, 0)]), (500, 4200), (4, 28), q=3), env([(0, 1), (300, 0.5), (660, 0)], "linear"), -6),
                      L("stones", modal("stone", 0.3, 0.8, 0.5, modes=16), gain=-11, start=270 + 30 * i)],
                 seed=911 + i, master=[shaper(8), rev(0.3, 0.12, 620)])


# A thornling's throat is a split twig: high, dry, more scrape than voice
TWIG = [(1500, 2.2, 0), (2700, 3, -2), (4100, 3, -8)]


@group("thornling_burst", 2, -18)
def _(i, k):
    # Out of its bush: leaves thrown up, earth, and a dry angry screech
    return patch("", voice("screech", 330 + 30 * k, 330, [(0, -2), (70, 3), (330, -6)], TWIG, 0, -3, start=50, rough=0.2, breath=2, tilt=6000, drive=10) + [
        dry_leaves("leaves", 0, 380, 720, 0), splinter("twigs", 0, 240, 120, -2, (900, 5000)), thud(260, 90, -4),
        L("clods", parts("burst", env([(0, 260), (220, 0)]), (500, 2800), (4, 22), q=2), env([(0, 1), (260, 0)], "linear"), -7),
    ], seed=921 + i, master=[rev(0.16, 0.08, 280)])


@group("thornling_leap", 2, -20)
def _(i, k):
    # Leaves torn at the push, twigs cracking and a short dry rasp of breath through them
    return patch("", [
        dry_leaves("leaves", 0, 300, 900, 0), splinter("push", 0, 120, 160, 0, (700, 3800)), creak("limb", 20, 170, -5, 60, 110, (420, 1700)),
        L("hiss", noise("pink"), env([(0, 0), (25, 1), (120, 0.6), (240, 0)], "linear"), -5, [bp(2300 + 200 * k, 1.1), flutter(70, 9)], start=20),
        dry_leaves("trail", 200, 260, 260, -7), thud(260, 60, -8)], seed=931 + i, master=[rev(0.12, 0.06, 200)])


@group("spitter_spit", 2, -20)
def _(i, k):
    # A wet pop out of a flower's throat, the seed leaving on a puff of air
    return patch("", [L("puff", noise("pink"), env([(0, 0), (12, 1), (60, 0.5), (200, 0)]), 0, [bp(env([(0, 1500 + 150 * k), (190, 600)]), 0.8), flutter(60, 8)]),
                      L("pop", parts("bubble", env([(0, 160), (60, 20), (120, 0)]), (420, 1300), (12, 34), chirp=7, jitter=8), env([(0, 1), (130, 0)], "linear"), -2),
                      L("spray", parts("burst", env([(0, 700), (160, 0)]), (1600, 5600), (2, 9), q=2), env([(0, 1), (180, 0)], "linear"), -9), thud(330, 60, -6)],
                 seed=941 + i, master=[rev(0.14, 0.07, 220)])


@group("spitter_shut", 2, -20)
def _(i, k):
    # Thick petals clapping shut one after the other
    clap = lambda at, gain: [L(f"clap{at}", noise("pink"), env([(0, 0), (3, 1), (60, 0)]), gain, [bp(760 + 70 * k, 0.9)], start=at), dry_leaves(f"leaf{at}", at, 110, 420, gain - 3)]
    return patch("", clap(0, -4) + clap(60 + 6 * i, -2) + clap(125 + 8 * i, 0) + [creak("stem", 0, 220, -7, 30, 60, (260, 900)), rustle("fold", 0, 240, -8, 1900)],
                 seed=951 + i, master=[rev(0.12, 0.06, 190)])


@group("boar_paw", 2, -21)
def _(i, k):
    # A hoof raking turf back, twice: roots tear, earth flies and falls
    rake = lambda at, gain: [
        L(f"rake{at}", parts("burst", env([(0, 300), (90, 1100), (230, 200)]), (450, 3200), (3, 16), q=1.2, jitter=15), env([(0, 0), (70, 1), (150, 0.8), (250, 0)], "linear"), gain, start=at),
        L(f"drag{at}", noise("brown"), env([(0, 0), (70, 1), (230, 0)], "linear"), gain - 3, [bp(420 + 30 * k, 0.6), flutter(38, 10)], start=at),
        splinter(f"roots{at}", at + 30, 150, 60, gain - 7, (700, 3000)),
        L(f"clods{at}", parts("burst", env([(0, 160), (240, 0)]), (350, 1800), (5, 24), q=2, jitter=14), env([(0, 1), (260, 0)], "linear"), gain - 7, start=at + 210)]
    return patch("", rake(0, 0) + rake(370 + 25 * i, -2), seed=961 + i, master=[hp(90), rev(0.12, 0.06, 190)])


@group("moss_boar_bellow", 2, -16)
def _(i, k):
    # Before the charge. A synthesized throat reads as a zap, so the voice is the dire boar's own recorded grunts, slowed
    # to a bigger chest and run into each other; the breath, the turf and the moss on its back are made here
    grunt = lambda clip, at, down, gain: L(f"grunt{at}", {"type": "sample", "file": f"../../OpenGLTest/assets/sfx/dire_boar_ambient_{clip}.wav", "pitch_semitones": down},
                                           gain=gain, start=at, fx=[shaper(5)])
    return patch("", [grunt(3, 0, -3 + i, -5), grunt(1 + i, 210, -5, -2), grunt(5 - 3 * i, 520, -7 + i, 0), grunt(4, 860, -6, -4),
                      L("breath", noise("pink"), env([(0, 0), (220, 0.5), (560, 1), (1200, 0)], "linear"), -13, [bp(900 + 80 * k, 0.7), flutter(30, 8)]),
                      L("chest", noise("brown"), env([(0, 0), (520, 1), (1150, 0)], "linear"), -10, [bp(150, 0.9), flutter(24, 8)]),
                      dry_leaves("moss", 420, 760, 260, -13)], seed=971 + i, master=[hp(55), rev(0.2, 0.08, 380)])


@group("spore_shoot", 2, -21)
def _(i, k):
    # A lit seed let go: a soft puff and one tiny flower note, a little off each time
    return patch("", glass("seed", G4, [(0, 19 + 2 * i, 0)], -1, ring=0.6) + [
        L("puff", noise("pink"), env([(0, 0), (18, 1), (190, 0)]), -1, [bp(env([(0, 1700), (180, 900)]), 0.7)]), dry_leaves("fluff", 0, 200, 420, -4, (3000, 9000))],
        seed=981 + i, master=[rev(0.26, 0.13, 480)])


@group("spore_pop", 2, -20)
def _(i, k):
    # The seed head bursts: a dry papery crack, a breath let go, fluff ticking down
    return patch("", [splinter("shell", 0, 70, 150, 0, (1200, 6000)), thud(300 + 40 * k, 60, -5),
                      L("breath", noise("pink"), env([(0, 0), (8, 1), (90, 0.4), (420, 0)]), -3, [bp(env([(0, 1900 + 200 * k), (400, 700)]), 0.8), flutter(30, 6)]),
                      dry_leaves("fluff", 30, 620, 260, -4, (2600, 9000))], seed=985 + i, master=[rev(0.2, 0.09, 380)])


@group("orb_vent", 2, -20)
def _(i, k):
    # A crystal orb's stopper turned: a glass tick, then its gas hissing out and running thin
    hiss = env([(0, 0), (30, 1), (260, 0.6), (900, 0)], "linear")
    return patch("", [L("stopper", modal("glass", 0.22, 0.8, 0.6, hz=1850, modes=12), gain=-7), rub("twist", 0, 90, 260, -8, 0.3),
                      L("hiss", noise("pink"), hiss, 0, [hp(1200), bp(3600 + 300 * k, 0.4)], start=60),
                      L("sputter", parts("burst", env([(0, 200), (500, 90), (900, 0)]), (1400, 6000), (3, 14), q=1, jitter=12), env([(0, 0.6), (600, 1), (920, 0)], "linear"), -9, start=80)],
                 seed=997 + i, master=[rev(0.16, 0.08, 280)])


@group("orb_infuse", 1, -20)
def _(i, k):
    # An orb table set going: its valve turned, gas let into the glass, the crystal answering
    return patch("", [rub("valve", 0, 150, 240, -7, 0.4), L("inrush", noise("pink"), env([(0, 0), (180, 1), (520, 0.35), (760, 0)]), 0, [hp(500), bp(env([(0, 900), (420, 2300)]), 0.6)], start=70),
                      L("crystal", modal("glass", 0.5, 0.45, 0.3, hz=1180, modes=9), gain=-11, start=240)],
                 seed=1001 + i, master=[rev(0.2, 0.1, 380)])


@group("orb_bubble", 3, -26)
def _(i, k):
    # Gas bubbling up through a filling orb: a few round blips behind glass
    blips = [L(f"blip{n}", {"type": "osc", "shape": "sine", "hz": env([(0, 330 + 70 * ((n * 2 + i) % 4)), (70, 620 + 90 * ((n + i) % 3))])},
               env([(0, 0), (10, 1), (85, 0)]), -2 * (n % 2), start=n * 105 + (25 * ((n + i) % 3) if n else 0)) for n in range(4)]
    return patch("", blips + [L("hiss", noise("pink"), env([(0, 0), (120, 1), (460, 0)]), -14, [bp(2600 + 200 * k, 0.6)])],
                 seed=1003 + i, master=[lp(3400), rev(0.16, 0.08, 260)])


@group("orb_full", 1, -19)
def _(i, k):
    # The orb full: the gas shut off and the whole crystal ringing
    return patch("", [L("ring", modal("glass", 0.7, 0.7, 0.35, hz=1560, modes=11), gain=-2), L("over", modal("glass", 0.8, 0.5, 0.35, hz=2340, modes=8), gain=-9, start=70),
                      rub("shut", 0, 70, 300, -10, 0.3)],
                 seed=1007 + i, master=[rev(0.28, 0.14, 620)])


@group("orb_pop", 2, -20)
def _(i, k):
    # A filled orb hops off its cradle: the claws let go, a puff, the glass touching brass
    return patch("", [thud(260 + 40 * k, 70, -4), L("puff", noise("pink"), env([(0, 0), (12, 1), (120, 0)]), -4, [bp(env([(0, 1700 + 200 * k), (110, 700)]), 0.8)]),
                      L("glass", modal("glass", 0.28, 0.7, 0.5, hz=2050 + 140 * k, modes=9), gain=-8, start=16)],
                 seed=1009 + i, master=[rev(0.16, 0.08, 260)])


# ---------------------------------------------------------------- the Lost Garden: blows, hurts and ends of its mobs
def swing(id, at, ms, low, high, gain, q=0.9):
    """Something heavy through the air: its rush rises to the middle of the swing and falls off after it."""
    return L(id, noise("pink"), env([(0, 0), (ms * 0.45, 1), (ms, 0)], "linear"), gain,
             [bp(env([(0, low), (ms * 0.45, high), (ms, low * 0.8)]), q), flutter(40, 4)], start=at)


@group("statue_swing", 2, -21)
def _(i, k):
    # A stone arm comes round: the shoulder grinds, then the slow weight of it through the air
    return patch("", [swing("arm", 60, 380, 240, 780 + 60 * k, 0), swing("edge", 90, 300, 700, 1900, -11), rub("shoulder", 0, 260, 170, -5, 0.7, 1900, (0.3, 1.5)),
                      L("grit", parts("burst", env([(0, 60), (200, 160), (420, 0)]), (1200, 4600), (3, 12), q=2), env([(0, 0.4), (200, 1), (440, 0)], "linear"), -14, start=60)],
                 seed=1101 + i, master=[rev(0.14, 0.06, 240)])


@group("thornling_swipe", 2, -22)
def _(i, k):
    return patch("", [swing("claw", 0, 190, 900, 2600 + 250 * k, 0), dry_leaves("sleeve", 0, 220, 520, -4), splinter("snap", 70, 70, 120, -7, (1400, 5600))],
                 seed=1105 + i, master=[rev(0.1, 0.05, 160)])


@group("boar_gore", 2, -20)
def _(i, k):
    # The head thrown up: a snort, the turf it tears, the tusks past your ear
    return patch("", [swing("tusks", 30, 240, 420, 1500 + 120 * k, 0), L("snort", noise("pink"), env([(0, 0), (30, 1), (110, 0.5), (230, 0)]), -3, [bp(620 + 50 * k, 1.1), flutter(45, 9)]),
                      L("turf", parts("burst", env([(0, 420), (160, 0)]), (450, 2800), (3, 18), q=1.5), env([(0, 1), (200, 0)], "linear"), -7), thud(230, 70, -6)],
                 seed=1109 + i, master=[hp(80), rev(0.12, 0.05, 190)])


@group("boar_crash", 2, -16)
def _(i, k):
    # Tusks first into the garden's wall: wood on stone, stones jarred loose, a grunt knocked out of it
    return patch("", [thud(170 + 12 * k, 200, 2), L("skull", modal("wood", 0.85, 0.7, 0.4, modes=24), gain=-3), L("wall", modal("stone", 0.7 + 0.04 * k, 0.8, 0.35, modes=30), gain=-3),
                      L("smack", noise(), env([(0, 1), (24, 0)]), -8, [bp(2400, 0.7)]), splinter("moss", 10, 240, 90, -7, (800, 4200)),
                      L("rubble", parts("burst", env([(0, 380), (180, 120), (640, 0)]), (500, 3600), (4, 26), q=3), env([(0, 1), (300, 0.5), (680, 0)], "linear"), -6),
                      L("wind", noise("pink"), env([(0, 0), (50, 1), (300, 0)]), -8, [bp(env([(0, 820), (280, 380)]), 1.2), flutter(38, 8)], start=110)],
                 seed=1113 + i, master=[shaper(6), rev(0.24, 0.1, 460)])


@group("statue_hit", 3, -17)
def _(i, k):
    # A blade on mossy stone: a dull chip off it, no ring, the crumbs after
    return patch("", [L("chip", modal("stone", 0.44 + 0.05 * k, 0.9, 0.45, modes=30), gain=0), thud(260 + 20 * k, 80, -2), click(3300 + 300 * k, 9, -9),
                      L("moss", noise("pink"), env([(0, 0), (3, 1), (80, 0)]), -6, [bp(1300, 0.6)]), rub("shift", 20, 120, 200, -9, 0.6),
                      L("crumbs", parts("burst", env([(0, 380), (200, 0)]), (900, 4800), (2, 14), q=2), env([(0, 1), (240, 0)], "linear"), -8, start=15)],
                 seed=1121 + i, master=[shaper(14), rev(0.16, 0.07, 260)])


@group("statue_death", 1, -16)
def _(i, k):
    # It cracks through, the joints let go one after another and the stones lie down
    fall = lambda n, at, size, gain: [L(f"stone{n}", modal("stone", size, 0.7, 0.45, modes=26), gain=gain, start=at), thud(300 - 400 * (size - 0.4), 140, gain + 1, f"land{n}", at)]
    return patch("", [L("crack", modal("stone", 0.55, 1.0, 0.3, modes=36), gain=0), splinter("run", 20, 360, 110, -3, (700, 4200)), rub("slide", 160, 620, 210, -3, 0.65, 2100, (0.3, 1.6))]
                 + fall(1, 380, 0.55, -3) + fall(2, 620, 0.7, 0) + fall(3, 800, 0.45, -5) + fall(4, 1010, 0.36, -9) + [
                     L("dust", noise("pink"), env([(0, 0), (300, 1), (1300, 0)], "linear"), -14, [bp(900, 0.5)], start=400),
                     L("grit", parts("burst", env([(0, 160), (500, 420), (1300, 0)]), (700, 4400), (3, 20), q=2), env([(0, 0.6), (500, 1), (1350, 0)], "linear"), -9, start=100)],
                 seed=1127, master=[shaper(5), rev(0.28, 0.12, 560)])


@group("thornling_hit", 3, -18)
def _(i, k):
    # A bundle of twigs struck: it snaps, leaves fly, a short dry squeak out of it
    return patch("", voice("squeak", 420 + 40 * k, 130, [(0, 2), (130, -4)], TWIG, 0, -7, start=25, rough=0.2, breath=3, tilt=6000, drive=8) + [
        splinter("twigs", 0, 110, 210, 0, (800, 5000)), dry_leaves("leaves", 0, 240, 700, -3), thud(290 + 25 * k, 70, -2),
        L("slap", noise("pink"), env([(0, 1), (36, 0)]), -4, [bp(1100, 0.9)])], seed=1131 + i, master=[shaper(3), rev(0.12, 0.06, 180)])


@group("thornling_death", 2, -18)
def _(i, k):
    return patch("", voice("rasp", 380 + 30 * k, 420, [(0, 2), (120, 0), (420, -9)], TWIG, 0, -4, start=30, rough=0.22, breath=3, tilt=5600, drive=9) + [
        splinter("break", 0, 320, 190, 0, (600, 4600)), thud(260, 90, -2), creak("give", 120, 340, -6, 60, 24, (300, 1500)),
        dry_leaves("fall", 200, 700, 420, -3), thud(320, 70, -8, "drop", 470)], seed=1135 + i, master=[rev(0.16, 0.08, 280)])


@group("spitter_hit", 3, -18)
def _(i, k):
    # A thick green stem hit: a wet slap, sap, petals shaken
    return patch("", [thud(300 + 25 * k, 80, 0), L("slap", noise("pink"), env([(0, 1), (48, 0)]), -1, [bp(1050 + 100 * k, 0.8)]),
                      L("sap", parts("bubble", env([(0, 260), (90, 40), (170, 0)]), (420, 1500), (8, 26), chirp=5, jitter=10), env([(0, 1), (180, 0)], "linear"), -6),
                      splinter("fibers", 8, 90, 100, -7, (900, 4200)), dry_leaves("petals", 10, 260, 380, -5)], seed=1141 + i, master=[shaper(3), rev(0.12, 0.06, 190)])


@group("spitter_death", 2, -18)
def _(i, k):
    # The stem gives, the head droops onto the floor and its sap runs out
    return patch("", [splinter("stem", 0, 260, 130, -1, (500, 3600)), creak("droop", 60, 460, -2, 44, 14, (240, 1100)), L("slap", noise("pink"), env([(0, 1), (60, 0)]), -3, [bp(900, 0.8)]),
                      L("sigh", noise("pink"), env([(0, 0), (120, 1), (620, 0)], "linear"), -7, [bp(env([(0, 1300 + 120 * k), (600, 480)]), 1.1), flutter(26, 6)], start=120),
                      thud(250, 110, 0, "head", 560), rustle("petals", 500, 520, -5, 2200),
                      L("sap", parts("bubble", env([(0, 60), (300, 130), (820, 0)]), (300, 1100), (12, 36), chirp=4, jitter=12), env([(0, 0.4), (320, 1), (860, 0)], "linear"), -8, start=200)],
                 seed=1145 + i, master=[rev(0.16, 0.08, 300)])


def boar_clip(id, clip, at, down, gain, ms):
    """The game's own recorded dire boar, slowed to the moss boar's bigger chest (see moss_boar_bellow), its first `ms`."""
    return L(id, {"type": "sample", "file": f"../../OpenGLTest/assets/sfx/{clip}.wav", "pitch_semitones": down}, env([(0, 1), (ms * 0.6, 0.8), (ms, 0)], "linear"), gain, start=at, fx=[shaper(4)])


@group("moss_boar_hit", 3, -17)
def _(i, k):
    # A blow into the moss on its back: soaked turf and bark over the squeal
    return patch("", [boar_clip("squeal", f"dire_boar_hit_{1 + i % 2}", 20, -4 - i, 0, 430), thud(200 + 15 * k, 110, 0), L("moss", noise("pink"), env([(0, 0), (4, 1), (110, 0)]), -4, [bp(620, 0.6)]),
                      splinter("bark", 5, 120, 110, -7, (800, 4200)), dry_leaves("tuft", 0, 260, 340, -9)], seed=1151 + i, master=[hp(60), shaper(4), rev(0.16, 0.07, 260)])


@group("moss_boar_death", 1, -16)
def _(i, k):
    return patch("", [boar_clip("squeal", "dire_boar_death_1", 0, -5, 0, 1200), boar_clip("breath", "dire_boar_ambient_3", 900, -8, -7, 900), thud(150, 320, 2, "fall", 1050), L("ground", noise("brown"), env([(0, 0), (8, 1), (420, 0)]), -3, [hp(60), lp(320, slope=24)], start=1050),
                      splinter("bark", 1060, 360, 110, -5), dry_leaves("moss", 1040, 1300, 300, -6), rustle("settle", 1150, 1200, -9, 1500)], seed=1157, master=[hp(50), rev(0.34, 0.16, 900)])


@group("spore_hit", 2, -21)
def _(i, k):
    # Hardly anything there: a papery knock and fluff shaken off
    return patch("", [splinter("shell", 0, 50, 170, 0, (1300, 5600)), thud(380 + 40 * k, 50, -3), L("pat", noise("pink"), env([(0, 0), (3, 1), (70, 0)]), -3, [bp(1500, 0.8)]), dry_leaves("fluff", 5, 260, 420, -4, (2600, 9000))],
                 seed=1161 + i, master=[rev(0.14, 0.07, 240)])


# ---------------------------------------------------------------- the Lost Garden: its bosses' blows
@group("garden_slam", 2, -14)
def _(i, k):
    # Its whole weight on the hall's floor: soil and stone, the roots under it straining, clods coming down
    return patch("", [thud(120 + 10 * k, 380, 3), L("ground", noise("brown"), env([(0, 0), (8, 1), (700, 0)]), 1, [hp(45), lp(240, slope=24)]), L("smack", noise("pink"), env([(0, 1), (60, 0)]), -3, [bp(900, 0.7)]),
                      L("floor", modal("stone", 0.85, 0.75, 0.35, modes=32), gain=-3), splinter("roots", 40, 460, 120, -3, (400, 3000)), creak("strain", 120, 620, -7, 30, 12, (200, 900)),
                      L("clods", parts("burst", env([(0, 200), (320, 420), (1100, 0)]), (350, 2800), (5, 30), q=2.5), env([(0, 0.6), (320, 1), (1150, 0)], "linear"), -5)],
                 seed=1171 + i, master=[shaper(8), rev(0.36, 0.15, 900)])


@group("garden_fall", 1, -14)
def _(i, k):
    # The end of a boss: it comes down in two heaves and everything that grew on it after it
    return patch("", [thud(110, 460, 3), L("ground", noise("brown"), env([(0, 0), (12, 1), (900, 0)]), 1, [hp(42), lp(220, slope=24)]), splinter("trunk", 0, 700, 150, -1, (350, 3200)), thud(150, 300, 0, "second", 420),
                      splinter("boughs", 430, 620, 110, -4), rustle("crown", 200, 1500, -5, 2200), dry_leaves("leaves", 700, 1700, 220, -9),
                      L("clods", parts("burst", env([(0, 200), (500, 380), (1500, 0)]), (350, 2600), (5, 30), q=2.5), env([(0, 0.5), (500, 1), (1550, 0)], "linear"), -7)],
                 seed=1177, master=[shaper(6), rev(0.42, 0.18, 1200)])


@group("vine_lash", 2, -18)
def _(i, k):
    # A vine as thick as a leg round the hall: a long wet rush with leaves in it
    return patch("", [swing("vine", 0, 760, 260, 1050 + 90 * k, 0), swing("tip", 180, 480, 800, 2700, -9), creak("root", 0, 420, -6, 26, 52, (220, 1000)), rustle("leaves", 80, 700, -5, 2700)],
                 seed=1181 + i, master=[hp(70), rev(0.26, 0.11, 520)])


@group("antler_sweep", 2, -18)
def _(i, k):
    # Two trees swung sideways: a deep rush, boughs creaking, twigs rattling on each other
    return patch("", [swing("boughs", 0, 560, 200, 840 + 70 * k, 1), swing("twigs", 40, 460, 900, 2400, -8), creak("bend", 0, 380, -4, 40, 70, (300, 1300)), splinter("rattle", 160, 330, 90, -5, (900, 4200)), rustle("crowns", 120, 520, -8, 3000)],
                 seed=1185 + i, master=[hp(60), rev(0.24, 0.1, 460)])


@group("antlered_leap", 2, -16)
def _(i, k):
    # Tons of stag leaving the floor: a grunt of breath, both hind hooves tearing out the soil, then the rush of it all
    return patch("", [
        L("grunt", noise("pink"), env([(0, 0), (30, 1), (120, 0.7), (300, 0)]), -4, [bp(420 + 40 * k, 1.1), flutter(34, 6)]),
        thud(150 + 12 * k, 200, 2, "shove", 40),
        L("soil", noise("brown"), env([(0, 0), (6, 1), (260, 0)]), 0, [hp(80), lp(900, slope=24)], start=40),
        L("clods", parts("burst", env([(0, 380), (380, 0)]), (420, 3000), (4, 26), q=2.5), env([(0, 1), (420, 0)]), -4, start=45),
        swing("rush", 90, 620, 160, 700 + 60 * k, 0), rustle("crowns", 120, 620, -6, 2800), creak("boughs", 80, 420, -7, 40, 18, (260, 1100)),
    ], seed=1187 + i, master=[shaper(5), hp(55), rev(0.3, 0.12, 640)])


@group("antler_ram", 2, -14)
def _(i, k):
    # Antlers into the pillar at full run: a tree breaking on a rock
    return patch("", [L("trunk", modal("wood", 0.95, 0.85, 0.35, modes=30), gain=0), L("rock", modal("stone", 0.8 + 0.04 * k, 0.9, 0.3, modes=34), gain=-1), thud(140 + 10 * k, 320, 3), L("snap", noise(), env([(0, 1), (28, 0)]), -5, [bp(2100, 0.7)]),
                      splinter("boughs", 15, 520, 210, 0, (450, 4200)), creak("stuck", 420, 620, -6, 34, 14, (260, 1200)),
                      L("rubble", parts("burst", env([(0, 460), (260, 200), (1000, 0)]), (450, 3800), (4, 30), q=3), env([(0, 1), (400, 0.5), (1050, 0)], "linear"), -5)],
                 seed=1191 + i, master=[shaper(13), rev(0.36, 0.15, 850)])


@group("heart_burst", 1, -16)
def _(i, k):
    # A glowing heart goes dark: it bursts, its sap falls about and its light runs down after it
    return patch("", glass("light", G4, [(0, 12, 0), (110, 7, -3), (240, 3, -5), (400, 0, -7)], -7, ring=0.8) + [
        thud(190, 200, 1), L("burst", noise("pink"), env([(0, 0), (4, 1), (150, 0)]), 0, [bp(780, 0.6)]), splinter("fibers", 10, 260, 130, -4, (700, 4200)),
        L("sap", parts("bubble", env([(0, 420), (160, 160), (900, 0)]), (260, 1300), (10, 40), chirp=4, jitter=13), env([(0, 1), (300, 0.6), (950, 0)], "linear"), -2, start=20),
        L("spatter", parts("burst", env([(0, 90), (300, 260), (900, 0)]), (420, 2000), (8, 30), q=3), env([(0, 0.4), (320, 1), (940, 0)], "linear"), -7, start=80)],
                 seed=1197, master=[shaper(4), rev(0.34, 0.15, 850)])


# ---------------------------------------------------------------- the leaf glider
@group("glider_open", 1, -19)
def _(i, k):
    # A leaf as big as a door catching the air: ribs crack straight, the blade claps full, a gust runs under it
    return patch("", [splinter("ribs", 0, 150, 90, -4, (600, 3200)), creak("stem", 0, 180, -4, 40, 90),
                      L("clap", noise("pink"), env([(0, 0), (6, 1), (110, 0)]), 1, [bp(620, 0.6)], start=110), thud(210, 120, -2, "full", 110),
                      L("gust", noise("pink"), env([(0, 0), (140, 1), (520, 0)], "linear"), -3, [bp(env([(0, 700), (160, 1900), (500, 800)]), 0.8), flutter(24, 6)], start=90),
                      dry_leaves("rim", 100, 420, 300, -8)], seed=991, master=[rev(0.14, 0.07, 240)])


@group("glider_fold", 1, -21)
def _(i, k):
    return patch("", [rustle("crumple", 0, 420, -2, 2100), dry_leaves("creases", 0, 420, 520, 0), creak("ribs", 40, 260, -5, 50, 25, (260, 950)),
                      L("lay", noise("pink"), env([(0, 0), (10, 1), (120, 0)]), -4, [bp(540, 0.7)], start=330)], seed=995, master=[rev(0.1, 0.05, 160)])


# The wind past the open leaf, a seamless loop the game opens and closes with a low-pass by the speed (GlideWind): a broad
# rush under gusts that never keep time, and the blade's edge humming in the strongest of them
@group("ambience/glide_wind", 1, -20)
def _(i, k):
    gust = lambda rate, depth, base: {"type": "gain", "db": {"random": {"rate_hz": rate, "depth": depth}, "base": base}}
    p = patch("", [L("rush", noise("pink"), None, 0, [hp(90), lp(1500), gust(0.7, 4, -2)]),
                   L("air", noise("pink"), None, -7, [bp({"random": {"rate_hz": 0.9, "depth": 900}, "base": 2600}, 0.7), gust(1.6, 7, -3)]),
                   L("body", noise("brown"), None, -3, [hp(60), lp(260), gust(0.5, 5, -2)]),
                   L("edge", noise("pink"), None, -14, [bp({"random": {"rate_hz": 0.6, "depth": 140}, "base": 760}, 7), gust(0.8, 9, -4)])],
              seed=1201, master=[], duration=12000)
    p["master"]["loop"] = True
    return p


# ---------------------------------------------------------------- the pharaoh's rise
@group("pyramid_slab", 1, -16)
def _(i, k):
    # A slab of three blocks square let down through its slot in the lintel: tons of sandstone dragging on sandstone in
    # slow heaves, the wall round it shuddering, sand running out of the crack all the while
    heave = {"type": "gain", "db": {"lfo": {"hz": 3.4, "depth": -7, "shape": "saw"}, "base": 0}}
    long = env([(0, 0), (90, 1), (1150, 0.9), (1420, 0)], "linear")
    return patch("", [
        L("drag", {"type": "friction", "rate_hz": {"random": {"rate_hz": 7, "depth": 90}, "base": 420}, "roughness": 1,
                   "grain_ms": [0.3, 1.6], "cascade": 0.6, "gain_jitter_db": 12}, long, 0, [hp(130), stone_body(0.62, 0.85), lp(1900), heave, flutter(13, 4)]),
        rub("face", 0, 1400, 520, -3, 0.8, 2600, (0.1, 0.6)),
        L("knock", {"type": "friction", "rate_hz": 34, "roughness": 1, "grain_ms": [4, 12], "cascade": 0.3, "gain_jitter_db": 10}, long, -4, [hp(55), lp(260, slope=24)]),
        L("wall", noise("brown"), long, -5, [hp(50), lp(170, slope=24), flutter(8, 5)]),
        L("sand", parts("burst", env([(0, 90), (400, 520), (1500, 0)]), (1600, 5200), (1, 6), q=1.6, jitter=14), env([(0, 0.3), (500, 1), (1650, 0)], "linear"), -17),
    ], seed=1301, master=[shaper(5), rev(0.4, 0.16, 950)])


@group("pyramid_slab_land", 1, -14)
def _(i, k):
    # It lands on the threshold: one blow of the whole weight, the stone answering dead and short, grit skipping away
    return patch("", [
        thud(105, 420, 3), L("ground", noise("brown"), env([(0, 0), (6, 1), (620, 0)]), 1, [hp(44), lp(210, slope=24)]),
        L("face", modal("stone", 0.95, 0.7, 0.5, modes=34), gain=0), L("bounce", modal("stone", 0.85, 0.6, 0.55, modes=26), gain=-9, start=120),
        L("smack", noise("pink"), env([(0, 1), (55, 0)]), -4, [bp(820, 0.7)]),
        L("grit", parts("burst", env([(0, 700), (260, 260), (1000, 0)]), (900, 4600), (2, 14), q=2, jitter=14), env([(0, 1), (1050, 0)], "linear"), -8),
    ], seed=1307, master=[shaper(8), rev(0.46, 0.2, 1300)])


@group("pharaoh_stir", 1, -20)
def _(i, k):
    # Two wicks catching behind a gold mask: a breath drawn in through dry cloth, the flames taking, the mask humming
    return patch("", [
        L("breath", noise("pink"), env([(0, 0), (420, 1), (560, 0.2), (900, 0)], "linear"), -2, [bp(env([(0, 480), (420, 1500), (900, 620)]), 1.3), flutter(21, 5)]),
        L("catch", noise(), env([(0, 0), (12, 1), (160, 0)]), -3, [bp(env([(0, 700), (150, 2600)]), 0.8)], start=430),
        L("catch2", noise(), env([(0, 0), (14, 1), (300, 0)]), -5, [bp(env([(0, 600), (280, 1700)]), 0.8)], start=590),
        L("flame", noise("pink"), env([(0, 0), (90, 1), (900, 0)], "linear"), -9, [bp(420, 0.8), flutter(26, 8)], start=600),
        modes("mask", BRONZE, -13, 440, 0.5),
    ], seed=1311, master=[shaper(3), rev(0.5, 0.24, 1500)])


@group("pharaoh_rise", 1, -15)
def _(i, k):
    # A dead king's voice through gold: no throat left to buzz, so it is a rattle of slow dry pulses and the breath under
    # it, both through the chest, climbing and opening as he throws his arms wide; his regalia rings against itself and the
    # dust of his seat comes down
    chest = lambda shift: {"type": "formant", "mix": 0.92, "bands": [{"hz": 260, "q": 4, "gain_db": 0}, {"hz": 610, "q": 5, "gain_db": -2},
                                                                   {"hz": 1150, "q": 5, "gain_db": -8}, {"hz": 2500, "q": 6, "gain_db": -15}], "shift_semitones": shift}
    swell = env([(0, 0), (140, 0.6), (900, 0.7), (1150, 1), (1500, 0.8), (1900, 0)], "linear")
    return patch("", [
        L("rattle", {"type": "friction", "rate_hz": env([(0, 26), (700, 38), (1150, 62), (1900, 22)], "linear"), "roughness": 0.75, "grain_ms": [3, 11], "cascade": 0.25, "gain_jitter_db": 7},
          swell, 1, [hp(70), chest(-2), lp(2600), shaper(8)]),
        L("breath", noise("pink"), swell, 0, [chest(1), flutter(19, 7), lp(3400)]),
        L("low", noise("brown"), swell, -5, [bp(env([(0, 90), (1150, 170), (1900, 90)]), 1.6), flutter(27, 6)]),
        L("cloth", noise("pink"), env([(0, 0), (520, 0.4), (760, 1), (1300, 0)], "linear"), -8, [bp(env([(0, 380), (760, 1100), (1300, 480)]), 0.8), flutter(14, 6)]),
        modes("collar", BRONZE, -12, 620, 0.62), modes("crook", BRONZE, -15, 1130, 0.8),
        L("dust", parts("burst", env([(0, 60), (700, 420), (1900, 0)]), (900, 4200), (2, 10), q=2, jitter=14), env([(0, 0.2), (700, 1), (1950, 0)], "linear"), -13),
    ], seed=1319, master=[shaper(4), rev(0.52, 0.22, 1700)])


# ---------------------------------------------------------------- the pharaoh's fight
SAND_BED = lambda id, at, ms, gain, low=(900, 5200): L(id, parts("burst", env([(0, 60), (ms * 0.4, 620), (ms, 0)]), low, (1, 7), q=1.6, jitter=14),
                                                      env([(0, 0.2), (ms * 0.4, 1), (ms, 0)], "linear"), gain, start=at)


@group("khopesh_sweep", 2, -18)
def _(i, k):
    # A long bronze sickle through dry air: a broad low rush, the edge singing after it, cloth dragged along
    return patch("", [swing("blade", 0, 340, 320, 1500 + 160 * k, 0), swing("edge", 60, 260, 1500, 4600, -9),
                      L("ring", modal("metal", 0.5, 0.35, 0.5, hz=640 + 40 * k, modes=18), gain=-17, start=110),
                      L("cloth", noise("pink"), env([(0, 0), (120, 1), (420, 0)], "linear"), -8, [bp(620, 0.8), flutter(17, 6)])],
                 seed=1401 + i, master=[hp(80), shaper(3), rev(0.34, 0.13, 700)])


@group("khopesh_throw", 1, -17)
def _(i, k):
    # Let go flat and spinning: a chop at every turn, fading as it goes out and swelling as it comes home
    ms = 1700
    turns = {"type": "gain", "db": {"lfo": {"hz": 9, "depth": -16, "shape": "sine"}, "base": 0}}
    away = env([(0, 1), (750, 0.35), (1050, 0.35), (ms - 60, 1), (ms, 0)], "linear")
    return patch("", [swing("let_go", 0, 240, 420, 1900, 0),
                      L("spin", noise("pink"), away, 0, [bp(env([(0, 1500), (750, 820), (ms, 1700)]), 1.1), turns]),
                      L("edge", noise(), away, -13, [bp(env([(0, 4200), (750, 2600), (ms, 4600)]), 1.6), turns]),
                      L("catch", modal("metal", 0.42, 0.6, 0.6, modes=22), gain=-7, start=ms - 20), thud(330, 70, -7, "palm", ms - 20)],
                 seed=1411, master=[hp(90), shaper(3), rev(0.36, 0.13, 800)])


@group("sand_dissolve", 1, -17)
def _(i, k):
    # A body lets go of its shape: bandages slacken, then all of it pours down and runs off over the floor
    return patch("", [L("sigh", noise("pink"), env([(0, 0), (90, 1), (360, 0)], "linear"), -5, [bp(env([(0, 900), (360, 320)]), 1.2), flutter(23, 6)]),
                      L("pour", noise(), env([(0, 0), (160, 1), (420, 0.7), (1150, 0)], "linear"), -3, [bp(env([(0, 1500), (300, 3000), (1150, 1100)]), 0.7), flutter(31, 4)]),
                      SAND_BED("grains", 40, 1150, -2), thud(170, 160, -3, "slump", 120),
                      L("run", noise("brown"), env([(0, 0), (260, 1), (1000, 0)], "linear"), -4, [hp(90), lp(420, slope=24), flutter(12, 5)], start=140)],
                 seed=1421, master=[shaper(3), rev(0.34, 0.14, 800)])


@group("sand_form", 1, -16)
def _(i, k):
    # The same backward and faster: grains rush together out of the floor and set with a dry clap
    return patch("", [L("rush", noise(), env([(0, 0), (330, 1), (380, 0)], "linear"), -1, [bp(env([(0, 700), (360, 3600)]), 0.8), flutter(29, 4)]),
                      SAND_BED("grains", 0, 420, -2, (1200, 5600)), thud(210, 150, 1, "set", 340),
                      L("clap", noise("pink"), env([(0, 0), (4, 1), (130, 0)]), -2, [bp(760, 0.7)], start=345),
                      SAND_BED("shed", 360, 700, -8)], seed=1427, master=[shaper(4), rev(0.36, 0.15, 850)])


@group("crook_cast", 1, -16)
def _(i, k):
    # A hook of light flung the length of the hall and hauled home: a cracking rush out, a hollow tone bending back
    return patch("", [swing("cast", 0, 260, 380, 2400, 1), L("snap", noise(), env([(0, 1), (30, 0)]), -5, [bp(1900, 0.8)], start=150),
                      L("ghost", {"type": "osc", "shape": "triangle", "hz": 196, "unison": 5, "detune_cents": 24,
                                  "pitch_semitones": env([(0, 7), (170, 0), (700, -5)], "linear")}, env([(0, 0), (60, 1), (300, 0.6), (820, 0)], "linear"), -7,
                        [lp(1500), flutter(19, 5)], start=120),
                      L("haul", noise("pink"), env([(0, 0), (260, 1), (560, 0)], "linear"), -3, [bp(env([(0, 520), (300, 1500), (560, 700)]), 1.1), flutter(27, 5)], start=300)],
                 seed=1433, master=[hp(70), shaper(4), rev(0.5, 0.2, 1200)])


@group("curse_cast", 2, -18)
def _(i, k):
    # Something rotten breathed out of the crook: a hiss with a throat in it and wet green bubbles after
    mouth = {"type": "formant", "mix": 0.85, "bands": [{"hz": 420 + 40 * k, "q": 5, "gain_db": 0}, {"hz": 980, "q": 5, "gain_db": -4}, {"hz": 2300, "q": 6, "gain_db": -10}]}
    return patch("", [L("breath", noise("pink"), env([(0, 0), (50, 1), (520, 0)], "linear"), 0, [mouth, flutter(33, 7)]),
                      swing("throw", 0, 240, 300, 1300, -4),
                      L("moan", {"type": "osc", "shape": "saw", "hz": 98 + 7 * k, "unison": 3, "detune_cents": 30, "pitch_semitones": env([(0, 3), (500, -4)], "linear")},
                        env([(0, 0), (60, 1), (520, 0)], "linear"), -8, [lp(900), mouth, flutter(24, 6)]),
                      L("rot", parts("bubble", env([(0, 90), (500, 0)]), (240, 900), (10, 40), chirp=-4, jitter=12), env([(0, 1), (560, 0)], "linear"), -8, start=60)],
                 seed=1441 + i, master=[hp(60), shaper(4), rev(0.44, 0.18, 1000)])


@group("obelisk_rise", 2, -16)
def _(i, k):
    # A pillar of granite driven up through a stone floor: the floor breaks, the shaft drags past it, chips rain
    return patch("", [thud(125 + 12 * k, 300, 2), L("break", modal("stone", 0.9, 0.85, 0.35, modes=34), gain=0),
                      L("drag", {"type": "friction", "rate_hz": 360 + 40 * k, "roughness": 1, "grain_ms": [0.4, 2], "cascade": 0.6, "gain_jitter_db": 11},
                        env([(0, 0), (30, 1), (260, 0.8), (420, 0)], "linear"), -2, [hp(130), lp(2100), flutter(17, 4)]),
                      L("stop", modal("stone", 0.98, 0.5, 0.5, modes=26), gain=-6, start=240),
                      L("rain", parts("burst", env([(0, 420), (260, 240), (1000, 0)]), (520, 3900), (3, 24), q=3), env([(0, 0.8), (1050, 0)], "linear"), -6, start=60)],
                 seed=1451 + i, master=[shaper(6), hp(48), rev(0.44, 0.18, 1100)])


@group("sun_beam", 1, -21)
def _(i, k):
    # A ray of sunlight as solid as a bar: it strikes up and hums, a warm fifth with a sizzle where it lies on the stone
    burn = env([(0, 0), (60, 1), (500, 0.6), (4500, 0.55), (5100, 0)], "linear")
    ray = lambda st, gain: L(f"ray{st}", {"type": "osc", "shape": "saw", "hz": round(110 * 2 ** (st / 12), 2), "unison": 5, "detune_cents": 16,
                                          "pitch_semitones": env([(0, 5), (200, 0), (4500, 0), (5100, -3)], "linear")}, burn, gain,
                             [lp(env([(0, 5200), (500, 1500), (5100, 500)])), flutter(9, 2)])
    return patch("", [ray(0, 0), ray(7, -5), ray(19, -13), L("sizzle", noise(), burn, -14, [bp(4200, 0.9), flutter(38, 6)])],
                 seed=1457, master=[hp(60), rev(0.4, 0.16, 900)])


@group("scarab_swarm", 2, -20)
def _(i, k):
    # Hundreds of hard little feet and wing cases over stone, in waves
    crowd = env([(0, 0), (220, 1), (900, 0.85), (1500, 0)], "linear")
    return patch("", [L("feet", parts("burst", 520, (1700, 5200), (1, 5), q=4, jitter=13), crowd, 0, [flutter(8 + 2 * k, 6)]),
                      L("shells", parts("burst", 120, (700, 1900), (4, 14), q=6, jitter=12), crowd, -5),
                      L("wings", noise("pink"), crowd, -9, [bp(420 + 60 * k, 3), flutter(47, 9)])],
                 seed=1461 + i, master=[hp(180), rev(0.24, 0.1, 420)])


@group("locust_buzz", 2, -24)
def _(i, k):
    # A small cloud of locusts, one pass of it: wings heard as beaten air, each a rasp of noise chopped at a rate of its own
    # that never holds still, thin whines wavering over them, and dry wing cases ticking. Steady low saws under it read as
    # an engine and an error buzzer. It is played over and over while a swarm is about, so it swells in and sinks away
    cloud = env([(0, 0), (260, 1), (950, 0.9), (1400, 0)], "linear")
    wings = [L("wing%d" % n, {"type": "osc", "shape": "saw",
                              "hz": {"random": {"rate_hz": 24 + 7 * n, "depth": hz * 0.14}, "base": hz + 9 * k}},
               cloud, gain, [hp(700, slope=24), lp(5200), flutter(19 + 6 * n, 12)], pan=pan)
             for n, (hz, gain, pan) in enumerate(((214, -4, -0.5), (243, -5, 0.45), (287, -7, 0.1), (331, -9, 0.7)))]
    beaten = [L("beat%d" % n, noise(), cloud, gain, [bp(hz, 1.6), flutter(rate, 16)], pan=pan)
              for n, (hz, rate, gain, pan) in enumerate(((2300 + 200 * k, 62, -3, -0.3), (3700, 78, -5, 0.4), (5600, 95, -9, 0.0)))]
    return patch("", [*wings, *beaten, L("cases", parts("burst", 160, (3000, 7500), (1, 4), q=4, jitter=13), cloud, -8,
                                         [flutter(12, 6)])],
                 seed=1491 + i, master=[hp(420), rev(0.2, 0.06, 260)])


@group("sand_storm", 2, -17)
def _(i, k):
    # One gust of a storm shut up in a hall: a wall of wind leaning in and off again with sand hissing along the stone
    gust = env([(0, 0), (900, 1), (1500, 0.8), (2700, 0)], "linear")
    return patch("", [L("wind", noise("pink"), gust, 0, [bp(env([(0, 260), (1000, 620 + 80 * k), (2700, 280)]), 1.0), flutter(6, 4)]),
                      L("howl", noise("pink"), gust, -8, [bp(env([(0, 520), (1100, 980 + 120 * k), (2700, 560)]), 7), flutter(5, 3)]),
                      L("body", noise("brown"), gust, -3, [hp(50), lp(210, slope=24), flutter(9, 4)]),
                      L("sand", noise(), gust, -10, [bp(env([(0, 2600), (1000, 5200), (2700, 3000)]), 0.8), flutter(23, 6)]),
                      SAND_BED("grit", 100, 2500, -12, (2200, 7000))], seed=1471 + i, master=[shaper(3), rev(0.4, 0.14, 900)])


@group("sun_charge", 1, -19)
def _(i, k):
    # The disc under the ceiling draws light in for two and a half seconds; the flare cuts it off
    full = 2400
    swell = env([(0, 0), (300, 0.12), (1500, 0.42), (full - 30, 1), (full, 0)], "linear")
    tone = lambda st, gain: L(f"tone{st}", {"type": "osc", "shape": "saw", "hz": round(110 * 2 ** (st / 12), 2), "unison": 7, "detune_cents": 18,
                                            "pitch_semitones": env([(0, 0), (full, 5)], "linear")}, swell, gain, [lp(env([(0, 300), (full, 3600)]))])
    return patch("", [tone(0, 0), tone(7, -5), tone(12, -9), modes("gold", BRONZE, -14, 220, 0.6),
                      L("air", noise("pink"), swell, -8, [bp(env([(0, 420), (full, 4200)]), 1.4), flutter(15, 4)])],
                 seed=1481, master=[hp(55), rev(0.46, 0.18, 900)])


@group("sun_flare", 1, -14)
def _(i, k):
    # All of it at once: a blow of light on stone, the hall ringing like a struck gong, dust seared off the floor
    return patch("", [thud(140, 340, 1), L("flash", noise(), env([(0, 0), (4, 1), (420, 0)]), 0, [bp(env([(0, 5200), (420, 700)]), 0.6)]),
                      modes("gong", BRONZE, -3, 165, 1.0), L("roar", noise("brown"), env([(0, 0), (10, 1), (900, 0)]), -1, [hp(50), lp(520, slope=24), flutter(21, 5)]),
                      L("sear", noise("pink"), env([(0, 0), (120, 1), (1200, 0)], "linear"), -10, [bp(3600, 0.8), flutter(36, 7)], start=60)],
                 seed=1487, master=[shaper(6), rev(0.55, 0.24, 1700)])


@group("sand_ward", 1, -17)
def _(i, k):
    # Sand drawn up off the floor into a turning wall
    turn = {"type": "gain", "db": {"lfo": {"hz": 3.2, "depth": -8, "shape": "sine"}, "base": 0}}
    rise = env([(0, 0), (520, 1), (1100, 0.7), (1900, 0)], "linear")
    return patch("", [L("wall", noise(), rise, 0, [bp(env([(0, 700), (600, 2300), (1900, 1300)]), 0.8), turn]), L("deep", noise("brown"), rise, -2, [hp(60), lp(300, slope=24), turn]),
                      SAND_BED("grains", 0, 1700, -4), modes("collar", BRONZE, -16, 494, 0.6)], seed=1493, master=[shaper(3), rev(0.4, 0.16, 900)])


@group("mask_crack", 1, -15)
def _(i, k):
    # Beaten gold gives way: a split that runs, the plate torn off ringing and gone across the floor
    return patch("", [L("split", modal("metal", 0.62, 0.95, 0.35, modes=30), gain=0), L("snap", noise(), env([(0, 1), (24, 0)]), -3, [bp(2600, 0.8)]),
                      L("tear", {"type": "friction", "rate_hz": 240, "roughness": 1, "grain_ms": [0.6, 3], "cascade": 0.5, "gain_jitter_db": 10}, env([(0, 0), (20, 1), (260, 0)], "linear"), -4, [bp(1500, 0.7)], start=30),
                      L("drop", modal("metal", 0.4, 0.7, 0.4, modes=24), gain=-7, start=560), L("skip", modal("metal", 0.38, 0.5, 0.4, modes=20), gain=-12, start=760)],
                 seed=1499, master=[shaper(5), hp(110), rev(0.46, 0.18, 1200)])


@group("pharaoh_scream", 1, -14)
def _(i, k):
    # The dead face behind the mask: the dry rattle of his rise torn wide open, high and long, the dust shaken off the walls
    throat = [(520, 4, 0), (1180, 5, -1), (2700, 6, -7)]
    chest = {"type": "formant", "mix": 0.9, "bands": [{"hz": hz, "q": q, "gain_db": db} for hz, q, db in throat]}
    swell = env([(0, 0), (90, 1), (800, 0.85), (1350, 0)], "linear")
    return patch("", voice("howl", 176, 1350, [(0, -7), (170, 4), (800, 2), (1350, -10)], throat, 0, 1, rough=0.2, breath=2, tilt=3600, drive=10) + [
                      L("rattle", {"type": "friction", "rate_hz": 58, "roughness": 1, "grain_ms": [3, 10], "cascade": 0.25, "gain_jitter_db": 7}, swell, -9, [hp(120), chest]),
                      L("breath", noise("pink"), swell, 0, [chest, flutter(27, 7)]), L("low", noise("brown"), swell, -5, [bp(170, 1.4), flutter(23, 6)]),
                      thud(150, 240, -2), SAND_BED("dust", 200, 1500, -11)], seed=1511, master=[shaper(6), rev(0.55, 0.24, 1700)])


def PHARAOH_GRUNT(i, at, ms, gain, shift=0):
    """The dead king struck: a dry gust and a few slow pulses through the chest of `pharaoh_rise`."""
    chest = {"type": "formant", "mix": 0.4, "bands": [{"hz": 260, "q": 4, "gain_db": 0}, {"hz": 610, "q": 5, "gain_db": -2}, {"hz": 1150, "q": 5, "gain_db": -6}, {"hz": 2500, "q": 6, "gain_db": -12}], "shift_semitones": 2 + shift + (0, 1.5, -1.5, 0.7)[i]}
    return recorded("grunt", f"mummy_groan_{(1, 2, 3, 1)[i]}", at, -1 + shift + (0, 1, -2, 2)[i], gain, ms, [hp(150), lp(3000), chest], (120, 160, 90, 260)[i])


@group("pharaoh_hit", 4, -17)
def _(i, k):
    # A blade through dry linen into old bone: the crack of it first, fibers tearing, a puff of dust and a short dry breath in
    # the voice of his rise. The gold is one dead tap of the collar, there and gone, never a ring
    return patch("", [recorded("bone", f"skeleton_hit_{(2, 5, 3, 4)[i]}", 0, -3 + k, 1, 260, [hp(260)], (5, 7, 18, 8)[i], 1), sticks("crack", 5205 + i, [(0, 0), (19 + 4 * i, -5), (52, -9)], -6, 420, 2600, 900, (3, 12), 12),
                      recorded("wraps", f"hit_grass_{(1, 3, 4, 5)[i]}", 0, -3, -2, 200, attack=1), rub("linen", 6, 190, 1500, -4, 0.8, 4600, (0.1, 0.7)), breath("dust", 20, 330, 900, 3200, -13, 0.7, (31, 5), 0.15), PHARAOH_GRUNT(i, 45, 330, -4),
                      hits("collar", noise(), [(3, 0)], -13, env([(0, 1), (4, 0.4), (30, 0)]), [bp(1500 + 160 * k, 1.8)])], seed=5201 + i, master=[hp(170), shaper(8), rev(0.24, 0.08, 460)])


@group("pharaoh_hit_bare", 3, -17)
def _(i, k):
    # His mask gone: no gold left to touch, the bone nearer and louder, the breath torn and longer out of an open dead mouth
    return patch("", [recorded("bone", f"skeleton_hit_{(5, 2, 4)[i]}", 0, -1 + k, 1, 300, [hp(260)], (7, 5, 8)[i], 1), sticks("crack", 5215 + i, [(0, 0), (14 + 5 * i, -3), (41, -6), (88, -10)], -5, 420, 2800, 950, (3, 12), 12),
                      recorded("wraps", f"hit_grass_{(4, 1, 3)[i]}", 0, -1, -4, 200, attack=1), rub("linen", 6, 170, 1700, -7, 0.8, 5000, (0.1, 0.7)), PHARAOH_GRUNT(i, 35, 480, -2, 3), breath("gasp", 50, 460, 700, 2100 + 150 * k, -6, 1.0, (33, 9), 0.3)],
                 seed=5211 + i, master=[hp(180), shaper(9), rev(0.26, 0.09, 500)])


@group("pharaoh_death", 1, -15)
def _(i, k):
    # The last breath of his rise let go: the rattle sinks and slows until it is single clicks, the wrappings slacken, the
    # bones come down inside them and three thousand years of dust run out over the floor
    chest = {"type": "formant", "mix": 0.92, "bands": [{"hz": 300, "q": 4, "gain_db": 0}, {"hz": 680, "q": 5, "gain_db": -2}, {"hz": 1250, "q": 5, "gain_db": -7}, {"hz": 2600, "q": 6, "gain_db": -13}]}
    sink = env([(0, 0), (50, 1), (700, 0.7), (1500, 0.35), (1900, 0)], "linear")
    return patch("", [recorded("blow", "skeleton_hit_5", 0, -6, -4, 320, [hp(130), lp(3600)], 7, 1), recorded("groan", "dire_boar_ambient_4", 20, -13, -3, 1000, [hp(140), lp(1900), chest]),
                      L("rattle", {"type": "friction", "rate_hz": env([(0, 54), (700, 34), (1500, 13), (1900, 7)], "linear"), "roughness": 0.8, "grain_ms": [3, 11], "cascade": 0.25, "gain_jitter_db": 8}, sink, -1, [hp(80), chest, lp(2800), shaper(7)]),
                      L("breath", noise("pink"), sink, 1, [chest, flutter(21, 8), lp(3600)]), splinter("bones", 1050, 620, 90, -4, (500, 3000)),
                      recorded("wraps", "hit_grass_3", 1120, -7, -2, 300), SAND_BED("dust", 1000, 1500, 0, (900, 4600))], seed=5221, master=[hp(90), shaper(4), rev(0.42, 0.17, 1300)])


# ---------------------------------------------------------------- the battle tower's end
D3 = 146.83  # the altar's note; the film above it sings the same chord


@group("altar_charge", 1, -19)
def _(i, k):
    # An altar of old stone filling with light for three seconds: a low chord that swells and climbs a fifth, air drawn in
    # past the listener, and the motes ringing ever closer together. It stops dead where the beam breaks loose
    full = 3250
    swell = env([(0, 0), (120, 0.1), (600, 0.14), (1800, 0.34), (full - 40, 1), (full, 0)], "linear")
    climb = env([(0, 0), (1600, 1.5), (full, 7)], "linear")
    tone = lambda st, gain, shape="saw": L(f"tone{st}", {"type": "osc", "shape": shape, "hz": round(D3 * 2 ** (st / 12), 2), "unison": 7,
                                                         "detune_cents": 18, "pitch_semitones": climb},
                                           swell, gain, [lp(env([(0, 260), (1800, 900), (full, 4200)])),
                                                         {"type": "chorus", "rate_hz": 0.8, "depth_ms": 3, "delay_ms": 13, "mix": 0.4}])
    return patch("", [
        tone(-12, -5), tone(0, -8), tone(7, -10), tone(12, -12, "triangle"),
        L("drawn", noise("pink"), swell, -9, [bp(env([(0, 380), (1800, 1100), (full, 5200)]), 1.4), flutter(14, 4)]),
        L("motes", parts("ping", env([(0, 4), (1500, 16), (full - 150, 95), (full, 0.5)]), (1500, 6200), (40, 190), chirp=3, jitter=10), swell, -9),
        L("grit", parts("burst", env([(0, 10), (full, 60)]), (300, 1400), (8, 30)), swell, -17),
    ], seed=1301, master=[hp(55), rev(0.5, 0.2, 900)])


@group("altar_beam", 1, -16)
def _(i, k):
    # The light breaks loose: a crack of air, then a wide steady ray that hums and hisses for as long as it burns, with the
    # film ringing where it is struck, and thins away at the end
    burn = env([(0, 0), (12, 1), (320, 0.62), (3600, 0.5), (5000, 0)], "linear")
    ray = lambda st, gain: L(f"ray{st}", {"type": "osc", "shape": "saw", "hz": round(D3 * 2 ** (st / 12), 2), "unison": 7, "detune_cents": 26,
                                          "pitch_semitones": env([(0, 9), (170, 0), (3600, 0), (5000, -2)], "linear")},
                             burn, gain, [lp(env([(0, 9000), (420, 2600), (3600, 1800), (5000, 500)])), flutter(17, 2.5),
                                          {"type": "chorus", "rate_hz": 1.1, "depth_ms": 4, "delay_ms": 15, "mix": 0.45}])
    # One strike, no tune: several notes made it a power-up
    film = L("film", modal("glass", 0.7, 0.5, 0.25, hz=D3 * 4, modes=16), gain=-13, start=150)
    return patch("", [
        L("crack", noise(), env([(0, 0), (2, 1), (60, 0.35), (420, 0)]), 4, [bp(env([(0, 5200), (420, 700)]), 0.6)]),
        ray(-12, -3), ray(0, -6), ray(7, -9),
        L("hiss", noise("pink"), burn, -12, [hp(2400), flutter(23, 3)]),
        L("sizzle", parts("ping", env([(0, 160), (400, 40), (5000, 10)]), (3200, 9800), (8, 40), chirp=-2, jitter=12), burn, -14),
        film,
    ], seed=1303, master=[hp(50), shaper(2), rev(0.55, 0.2, 1300)])


@group("dome_fade", 1, -20)
def _(i, k):
    # A sheet of light coming apart: glassy flecks by the hundred that thin out and climb as they go, over a held chord that
    # loses its notes one by one. No crash: nothing of it falls
    thin = env([(0, 0), (260, 1), (2200, 0.7), (4300, 0)], "linear")
    held = lambda st, ms, gain: L(f"held{st}", {"type": "osc", "shape": "triangle", "hz": round(D3 * 2 ** (st / 12), 2), "unison": 5, "detune_cents": 14},
                                  env([(0, 0), (400, 1), (ms, 0)], "linear"), gain,
                                  [lp(env([(0, 2600), (ms, 900)])), {"type": "chorus", "rate_hz": 0.6, "depth_ms": 4, "delay_ms": 16, "mix": 0.5}])
    return patch("", [
        L("flecks", parts("ping", env([(0, 30), (500, 130), (2400, 75), (4200, 3)]), (1900, 7400), (50, 260), chirp=4, jitter=14), thin, -3),
        L("dust", noise("pink"), thin, -16, [bp(env([(0, 2600), (4300, 7600)]), 0.9), flutter(9, 4)]),
        held(12, 2200, -10), held(19, 3100, -11), held(24, 4200, -13),
    ], seed=1305, master=[hp(180), rev(0.6, 0.3, 1900)])


@group("tower_rumble", 3, -20)
def _(i, k):
    # A tower of brick about to go: its weight shifting deep in the walls, joints grinding on each other and grit running
    # down. No blow in it anywhere, nothing has fallen yet. Swells in and out, so one laid over the next is one long rumble
    full = 3000
    roll = env([(0, 0), (900, 1), (1900, 0.9), (full, 0)], "linear")
    return patch("", [
        L("weight", noise("brown"), roll, 0, [lp(150 + 15 * k), flutter(7 + k, 6)]),
        L("walls", noise("pink"), roll, -9, [bp(env([(0, 210), (1500, 330 + 30 * k), (full, 230)]), 1.1), flutter(11 + k, 7)]),
        L("joints", parts("burst", env([(0, 6), (1400, 26 + 4 * k), (full, 5)]), (160, 620), (18, 70), jitter=6), roll, -8),
        L("grit", parts("burst", env([(0, 14), (1500, 90), (full, 20)]), (900, 3600), (3, 16), jitter=8), roll, -19),
    ], seed=1307 + i, master=[hp(38), rev(0.45, 0.14, 700)])


# ---------------------------------------------------------------- the bosses' attacks
# Three sounds a blow: the wind-up a player learns to move by, the blow through the air and what it does where it lands.
# A boss keeps one material and one voice through all of its moves. Knocks with a pitch and nothing under or after them read
# as cardboard, so every landing here is a recorded clip far down, a weight under it, a slap that is only noise, and debris that falls
# unevenly after it
def heft(at, ms, gain, top=240, low=42):
    """What the ground does under a landing: felt more than heard, and gone slowly."""
    return L(f"heft{at}", noise("brown"), env([(0, 0), (7, 1), (ms * 0.25, 0.5), (ms, 0)]), gain, [hp(low), lp(top, slope=24)], start=at)


def smack(at, hz, ms, gain):
    """The broad slap of two surfaces meeting, no pitch in it."""
    return L(f"smack{at}", noise("white"), env([(0, 0), (1.5, 1), (ms * 0.3, 0.35), (ms, 0)]), gain + 2, [bp(hz * 1.35, 0.4)], start=at)


def loose(id, r, clips, at, ms, count, gain, down, length=420, fx=None, fade=9):
    """`count` recorded pieces dropped over `ms`, each its own clip, size and moment, the late ones softer."""
    out = []
    for n in range(count):
        when = ms * ((n + r.random()) / count) ** 1.25
        out.append(recorded(f"{id}{at}_{n}", r.choice(clips), round(at + when), round(down + 5 * r.random(), 1),
                            round(gain - fade * when / ms - 4 * r.random(), 1), length, fx or [hp(80), shaper(3)], 0, 1))
    return out


def tumble(id, at, ms, rate, gain, hz=(320, 3200)):
    """Broken stone running out: dense at once, then thinner and thinner."""
    return L(id, parts("burst", env([(0, rate), (ms * 0.3, rate * 0.4), (ms, 1)]), hz, (4, 30), q=1.6, jitter=16),
             env([(0, 0.8), (ms * 0.15, 1), (ms, 0)], "linear"), gain, start=at)


BONES = [f"skeleton_hit_{n}" for n in range(1, 9)]
STONES = ["break_stone_1", "break_stone_2", "break_stone_3", "hit_gravel_1", "hit_gravel_3"]
beast = lambda id, clip, at, down, gain, ms, top=2600, skip=0, attack=50: recorded(id, clip, at, down, gain, ms, [hp(62), shaper(7), lp(top * 2), {"type": "eq", "low_db": -2, "high_db": 5}, flutter(23, 4)], skip, attack)


# --- the Skeleton King: dry bone as thick as a post, a club of it on flagstones, cold air through an empty ribcage
hollow_breath = lambda id, at, ms, low, high, gain, peak: breath(id, at, ms, low, high, gain, 0.8, (19, 7), peak)


@group("king_raise", 2, -20)
def _(i, k):
    # The club goes up: joint after joint takes the load, air is drawn into the ribs, and it stops at the top
    r = random.Random(6000 + i)
    return patch("", [recorded("joints", f"skeleton_rattle_{1 + i}", 0, -11 + k, 0, 1150, [hp(90), lp(3800), shaper(4)], 0, 160),
                      hollow_breath("in", 60, 1080, 190, 760 + 50 * k, 0, 0.85), strain("shoulder", 0, 980, 16, 60, -8, 0.7),
                      L("load", noise("brown"), env([(0, 0), (850, 1), (1080, 0)], "linear"), -4, [hp(50), lp(210, slope=24), flutter(11, 5)])]
                 + loose("click", r, BONES, 120, 820, 5, -7, -9, 260, fade=-5), seed=6000 + i, master=[hp(48), rev(0.34, 0.13, 800)])


@group("king_brace", 2, -19)
def _(i, k):
    # Before the charge: the club dragged back over the flags, a heel set, and a huff through the teeth
    return patch("", [rub("drag", 0, 720, 85 + 12 * i, 0, 0.6, 1700, (0.4, 2.2)), rub("tip", 90, 560, 200, -8, 0.95),
                      earth(0, 1 + 2 * i, -5, 1, 760), L("floor", noise("brown"), env([(0, 0), (260, 1), (760, 0)], "linear"), -2, [hp(50), lp(230, slope=24), flutter(15, 6)]),
                      thud(140, 150, -2, "heel", 700), smack(700, 800, 70, -9), beast("huff", f"dire_boar_ambient_{4 - i}", 640, -13, -11, 420, 2300), breath("blow", 600, 560, 1500, 500, -1, 0.5, (33, 9), 0.12),
                      recorded("ribs", f"skeleton_rattle_{3 + i}", 420, -8, -7, 620, [hp(120), shaper(3)], 0, 60)], seed=6004 + i, master=[hp(46), shaper(3), rev(0.32, 0.12, 700)])


@group("king_swing", 2, -19)
def _(i, k):
    # A tree of bone comes down through the air
    return patch("", [swing("club", 0, 380, 130, 620 + 50 * k, 2, 0.7), swing("knobs", 50, 300, 520, 1700, -8, 0.7), recorded("air", f"swoosh_{1 + i}", 40, -14, -3, 420, [hp(70)], 0, 30),
                      recorded("rattle", f"skeleton_rattle_{2 + i}", 0, -6, -11, 460, [hp(160)], 0, 40)], seed=6008 + i, master=[hp(48), rev(0.26, 0.1, 520)])


@group("king_slam", 2, -15)
def _(i, k):
    # Bone on flagstone with everything he has: the flag breaks, his own arm rattles to the shoulder, shards skip away
    r = random.Random(6012 + i)
    return patch("", [recorded("stone", f"hit_rock_{1 + i}", 0, -14, 1, 300, [shaper(6)], (24, 0)[i], 1), recorded("flag", f"break_stone_{1 + i}", 4, -10, 0, 720, [hp(60), shaper(5)], 0, 1), recorded("club", f"skeleton_hit_{(4, 7)[i]}", 0, -11, 0, 520, [hp(70), shaper(6)], 0, 1),
                      thud(105 + 8 * k, 300, 2), smack(0, 950, 90, -3), heft(0, 900, 2), tumble("shards", 60, 1100, 210, -5)]
                 + loose("bone", r, BONES, 160, 780, 6, -6, -6), seed=6012 + i, master=[hp(38), shaper(6), rev(0.42, 0.15, 1100)])


@group("king_gather", 2, -20)
def _(i, k):
    # Loose bones run together into his hand, faster and faster
    r = random.Random(6016 + i)
    runs = [recorded(f"run{n}", r.choice(BONES), round(760 * (1 - (1 - n / 11) ** 1.7)), round(-14 + 5 * r.random(), 1), round(-9 + 0.8 * n - 3 * r.random(), 1), 380, [hp(130), shaper(3)], 0, 1) for n in range(11)]
    return patch("", runs + [rub("sweep", 0, 740, 120, -3, 0.75, 2200), hollow_breath("in", 0, 860, 210, 690 + 40 * k, -5, 0.88),
                             L("floor", noise("brown"), env([(0, 0), (680, 1), (860, 0)], "linear"), -6, [hp(60), lp(260, slope=24)])], seed=6016 + i, master=[hp(60), rev(0.3, 0.12, 640)])


@group("king_volley", 2, -18)
def _(i, k):
    # Seven bones let go one after another over half a second, end over end
    r = random.Random(6020 + i)
    out = []
    for n in range(6):
        at = round(n * 92 + 22 * r.random())
        out += [swing(f"bone{n}", at, 190, 420 + 90 * r.random(), 1500 + 600 * r.random(), -2 - n * 0.6, 0.8),
                recorded(f"tick{n}", r.choice(BONES), at, round(-5 + 5 * r.random(), 1), -7 - n * 0.6, 170, [hp(170)], 0, 1)]
    return patch("", out + [thud(190, 110, -4, "arm"), recorded("arm_air", f"swoosh_{2 + i}", 0, -12, -2, 420, None, 0, 20)], seed=6020 + i, master=[hp(60), rev(0.3, 0.11, 620)])


@group("king_invoke", 2, -19)
def _(i, k):
    # He calls to what lies under the stones: a dead throat with no breath behind it, and the floor hums along
    return patch("", [beast("throat", f"dire_boar_ambient_{(2, 5)[i]}", 0, -20, -2, 900, 1700, 0, 120), beast("word", f"dire_boar_ambient_{(3, 1)[i]}", 420, -18, 0, 900, 2100, 0, 90),
                      hollow_breath("air", 0, 1350, 480, 1500 + 60 * k, 1, 0.55), recorded("jaw", f"skeleton_rattle_{2 + 2 * i}", 160, -10, -7, 1000, [hp(110), lp(3600)], 0, 120),
                      L("floor", noise("brown"), env([(0, 0), (700, 1), (1450, 0)], "linear"), -2, [hp(44), lp(150, slope=24), flutter(8, 6)])], seed=6024 + i, master=[hp(42), shaper(3), rev(0.52, 0.2, 1500)])


@group("king_summon", 2, -17)
def _(i, k):
    # The stones over a grave part and hands come through: earth, then bones standing up out of it
    r = random.Random(6028 + i)
    return patch("", [recorded("lid", f"break_stone_{2 + i}", 0, -11, 0, 760, [hp(55), shaper(5)], 0, 1), earth(30, 2, -12, 0, 860), earth(330, 4, -9, -4, 700), rub("part", 40, 760, 95, -3, 0.62, 1800, (0.4, 2.2)),
                      heft(0, 1000, 0), clods("soil", 120, 1500, 75, -4), recorded("stand", f"skeleton_rattle_{1 + 2 * i}", 520, -7 + k, -2, 1000, [hp(100), shaper(3)], 0, 90),
                      hollow_breath("sigh", 420, 1150, 210, 720, -6, 0.4)] + loose("bone", r, BONES, 560, 900, 7, -6, -6, fade=3), seed=6028 + i, master=[hp(40), shaper(3), rev(0.44, 0.16, 1200)])


@group("king_burst", 3, -19)
def _(i, k):
    # One spike of bone up through a flag: short, for a whole line of them runs by
    return patch("", [recorded("flag", f"break_stone_{1 + i}", 0, -7 + k, 0, 380, [hp(70), shaper(5)], 0, 1), recorded("spike", BONES[(1, 4, 6)[i]], 6, -9, -1, 300, [hp(80), shaper(4)], 0, 1),
                      thud(135 + 12 * k, 170, 0), smack(0, 1200, 60, -6), heft(0, 330, -2), tumble("chips", 30, 420, 170, -6, (420, 3600))], seed=6032 + i, master=[hp(50), shaper(4), rev(0.26, 0.1, 460)])


@group("king_cage", 2, -15)
def _(i, k):
    # A whole ring of spikes at once, a hair apart, and they knock together over whoever is inside
    r = random.Random(6036 + i)
    return patch("", loose("flag", r, STONES[:3], 0, 130, 4, 0, -11, 620, [hp(55), shaper(5)], 2) + loose("spike", r, BONES, 10, 150, 6, -1, -11, 420, [hp(70), shaper(4)], 2) + [
        thud(112 + 8 * k, 300, 2), smack(0, 900, 100, -3), heft(0, 850, 2), tumble("chips", 60, 1000, 230, -4)] + loose("knock", r, BONES, 260, 640, 6, -7, -5),
        seed=6036 + i, master=[hp(40), shaper(5), rev(0.4, 0.14, 1000)])


@group("king_rain", 2, -17)
def _(i, k):
    # Bones out of the sky: half a second of them falling, then they come down all over the roof
    r = random.Random(6040 + i)
    return patch("", [breath("fall", 0, 760, 1500, 520, -5, 0.6, (26, 9), 0.5), recorded("air", f"swoosh_{3 + i % 2}", 160, -13, -5, 560, None, 0, 60)] + loose("bone", r, BONES, 560, 620, 12, 0, -9, 420, [hp(70), shaper(5)], 5)
                 + loose("flag", r, STONES, 580, 520, 5, -5, -8) + [thud(150, 180, -1, "first", 565), thud(130, 200, -2, "more", 790), heft(570, 900, -1), tumble("skip", 700, 1100, 150, -7)],
                 seed=6040 + i, master=[hp(44), shaper(3), rev(0.42, 0.15, 1100)])


@group("king_charge", 2, -16)
def _(i, k):
    # A second of him at a run: each foot breaks grit out of the roof, all his bones shaken, the breath roaring through
    r = random.Random(6044 + i)
    out = []
    for n, at in enumerate((0, 235, 455, 665, 880)):
        out += [thud(118 + 10 * r.random(), 170, 0 - n * 0.4, f"foot{n}", at), recorded(f"grit{n}", f"hit_gravel_{1 + n % 4}", at, -8, -5, 300, [hp(70), shaper(4)], 0, 2), heft(at, 260, -3)]
    return patch("", out + [recorded("ribs", f"skeleton_rattle_{1 + i}", 0, -8, -2, 900, [hp(110), shaper(4)], 0, 20), recorded("ribs2", f"skeleton_rattle_{3 + i}", 420, -9, -2, 900, [hp(110), shaper(4)], 0, 40),
                            beast("bellow", f"dire_boar_hit_{3 + i}", 0, -15, -8, 1150, 2400, 100, 90), hollow_breath("rush", 0, 1250, 420, 1700, 0, 0.4)], seed=6044 + i, master=[hp(42), shaper(4), rev(0.36, 0.13, 900)])


@group("king_whirl", 2, -17)
def _(i, k):
    # The club all the way round, low: it comes past, goes behind him and comes past again
    return patch("", [swing("round", 0, 420, 130, 720 + 50 * k, 2, 0.7), swing("again", 300, 460, 120, 600, 0, 0.7), swing("knobs", 60, 340, 560, 1900, -7, 0.7), swing("knobs2", 370, 340, 500, 1500, -9, 0.7), recorded("air", f"swoosh_{2 + i}", 60, -15, -1, 520, None, 0, 40),
                      rub("scrape", 90, 480, 120, -7, 0.7, 1900, (0.3, 1.8)), recorded("ribs", f"skeleton_rattle_{4 - i}", 0, -7, -8, 760, [hp(130)], 0, 50), beast("grunt", f"dire_boar_ambient_{1 + i}", 0, -15, -4, 560, 1900)],
                 seed=6048 + i, master=[hp(46), rev(0.34, 0.13, 800)])


@group("king_roar", 1, -14)
def _(i, k):
    # His second form: a roar with no lungs behind it. The boar's longest squeals two octaves down through empty ribs, every bone of him shaking
    return patch("", [beast("roar", "dire_boar_hit_3", 0, -16, 1, 2300, 2700, 100, 110), beast("under", "dire_boar_death_2", 60, -21, 0, 2500, 1600, 120, 140), beast("over", "dire_boar_death_1", 260, -11, -7, 1500, 3800, 230, 120),
                      hollow_breath("gale", 0, 2500, 260, 1150, 0, 0.3), recorded("ribs", "skeleton_rattle_1", 180, -10, -4, 1400, [hp(100), shaper(4)], 0, 120), recorded("ribs2", "skeleton_rattle_4", 1000, -11, -5, 1500, [hp(100), shaper(4)], 0, 120),
                      L("floor", noise("brown"), env([(0, 0), (300, 1), (1700, 0.7), (2700, 0)], "linear"), 0, [hp(38), lp(160, slope=24), flutter(12, 6)])], seed=6052, master=[hp(38), shaper(4), rev(0.55, 0.2, 1900)])


# --- the forest ent: the same timber, gravel and grass as the rest of him (see below)
@group("ent_heave", 2, -20)
def _(i, k):
    # A limb as thick as a trunk goes up: the load climbs through the wood, one small fiber lets go, leaves slide off it
    return patch("", [strain("lift", 0, 1050, 14 + 3 * i, 76, 0, 0.78), strain("elbow", 220, 760, 30, 96, -7, 1.35), boughs(80, 2 + i, -6, -4, 720), boughs(480, 5 - i, -5, -6, 640),
                      L("body", noise("brown"), env([(0, 0), (760, 1), (1080, 0)], "linear"), -5, [hp(48), lp(210, slope=24), flutter(9, 5)]), dry_leaves("fall", 200, 900, 90, -9)]
                 + timber(620 + 90 * i, 0.8, -8, 0.6), seed=6060 + i, master=[hp(46), rev(0.3, 0.12, 700)])


@group("ent_lean", 1, -18)
def _(i, k):
    # The call before a tree comes down: the whole trunk goes over, slowly, and more of it snaps the farther it leans
    return patch("", [strain("trunk", 0, 1350, 10, 110, 0, 0.7), strain("over", 420, 930, 34, 130, -5, 1.2), beast("groan", "dire_boar_ambient_2", 60, -22, -3, 1300, 1700, 0, 160), boughs(300, 4, -6, -3, 860), boughs(760, 2, -4, -1, 760),
                      dry_leaves("crown", 300, 1200, 170, -7), L("weight", noise("brown"), env([(0, 0), (1150, 1), (1400, 0)], "linear"), -3, [hp(42), lp(190, slope=24), flutter(8, 5)])]
                 + timber(330, 0.8, -9, 0.6) + timber(690, 1.0, -5, 0.8) + timber(910, 0.7, -7, 0.5) + timber(1090, 1.3, -2), seed=6064, master=[hp(40), rev(0.36, 0.14, 900)])


@group("ent_swing", 2, -18)
def _(i, k):
    # An arm full of leaves swept round: slow deep air, the crown of it hissing through after
    return patch("", [swing("arm", 0, 560, 110, 560 + 40 * k, 2, 0.65), swing("twigs", 70, 470, 600, 1900, -8, 0.6), boughs(30, 1 + i, -7, 1, 560), boughs(190, 4 + i % 2, -5, 0, 560), dry_leaves("leaves", 80, 760, 210, -7),
                      strain("elbow", 0, 380, 50, 90, -9, 0.9)], seed=6068 + i, master=[hp(48), rev(0.28, 0.11, 560)])


@group("ent_rake", 2, -18)
def _(i, k):
    # Where the arm passes the ground: turf torn along, twigs broken off
    return patch("", [earth(0, 2 + i, -8, 1, 560), earth(110, 4 - i, -6, -2, 520), boughs(20, 3 + i, -5, -1, 520), thud(150 + 10 * k, 170, 0), heft(0, 360, -2), clods("turf", 30, 720, 110, -4)] + timber(25, 0.7, -6, 0.7),
                 seed=6072 + i, master=[hp(48), shaper(3), rev(0.24, 0.09, 460)])


@group("ent_pound", 2, -15)
def _(i, k):
    # A fist of oak into soft ground: a dead blow with no knock to it, the soil heaved up, clods coming down for a second after
    return patch("", [thud(96 + 7 * k, 320, 2), heft(0, 900, 4, 200), smack(0, 620, 110, -2), earth(0, 1 + i, -13, 3, 860), earth(90, 3 + i, -10, -2, 760), boughs(20, 5 - i, -6, -6, 620), clods("rain", 140, 1300, 95, -3)] + timber(3, 1.4, -5, 1.2) + timber(130, 0.8, -11, 0.6),
                 seed=6076 + i, master=[hp(36), shaper(5), rev(0.32, 0.12, 800)])


@group("ent_acorn", 3, -19)
def _(i, k):
    # An acorn the size of a barrel: its shell cracks on the turf and the halves roll off
    return patch("", [recorded("shell", f"hit_wood_{1 + i}", 0, -9 + k, -1, 300, [hp(80), lp(3600), shaper(5)], 0, 1), earth(0, 1 + i, -8, 0, 420), thud(150 + 12 * k, 170, 1), smack(0, 1100, 60, -6), heft(0, 330, -2), clods("bits", 60, 620, 80, -7)] + timber(14, 0.75, -4, 0.8),
                 seed=6080 + i, master=[hp(48), shaper(3), rev(0.22, 0.08, 400)])


# --- the sandworm: wet meat in horn plates, sand running off it
@group("worm_growl", 2, -19)
def _(i, k):
    # Its throat before a lunge: low, wet, and it climbs a little
    return patch("", [beast("throat", f"dire_boar_ambient_{(1, 4)[i]}", 0, -21, 0, 760, 1500, 0, 90), beast("again", f"dire_boar_ambient_{(5, 2)[i]}", 300, -18, 0, 700, 1900, 0, 80), breath("air", 0, 880, 420, 1700 + 90 * k, 0, 0.5, (22, 9), 0.75),
                      L("bile", parts("bubble", env([(0, 12), (700, 42), (880, 0)]), (110, 480), (24, 80), chirp=4, jitter=10), env([(0, 0.4), (700, 1), (900, 0)], "linear"), -3),
                      L("chest", noise("brown"), env([(0, 0), (640, 1), (900, 0)], "linear"), 0, [hp(40), lp(170, slope=24), flutter(17, 7)]), sand("grains", 60, 900, 120, -13)], seed=6100 + i, master=[hp(38), shaper(4), rev(0.3, 0.11, 700)])


@group("worm_rear", 2, -19)
def _(i, k):
    # The length of it goes up: plate slides over plate, sand pours off, and it hangs there
    r = random.Random(6104 + i)
    return patch("", [rub("plates", 0, 860, 70 + 10 * i, -2, 0.75, 1900, (0.4, 2.4)), strain("horn", 80, 820, 24, 70, -4, 1.1), sand("pour", 0, 1300, 330, -3, (900, 5600), 0.25), breath("air", 0, 950, 150, 520 + 40 * k, 0, 0.7, (12, 6), 0.7),
                      L("mass", noise("brown"), env([(0, 0), (520, 1), (1100, 0)], "linear"), 0, [hp(40), lp(190, slope=24), flutter(8, 5)])] + loose("plate", r, ["hit_wood_1", "hit_wood_2", "hit_wood_3"], 80, 680, 6, -9, -14, 260, [hp(90), lp(2400)], -4),
                 seed=6104 + i, master=[hp(40), rev(0.28, 0.1, 620)])


@group("worm_chomp", 2, -16)
def _(i, k):
    # Six petals and two rings of teeth shut on each other: a wet clap of meat with horn in it, air driven out
    return patch("", [recorded("meat", f"squish_{3 + 2 * i}", 0, -12, 2, 520, [hp(60), lp(2600), shaper(6)], 0, 1), recorded("teeth", f"skeleton_hit_{(2, 6)[i]}", 8, -12, -2, 380, [hp(90), lp(3800), shaper(5)], 0, 1), recorded("horn", f"hit_wood_{2 + i}", 0, -13, -3, 300, [hp(70), lp(2200), shaper(5)], 0, 1),
                      thud(108 + 8 * k, 240, 2), smack(0, 700, 110, -1), heft(0, 480, 0), breath("out", 40, 520, 800, 380, -5, 0.6, (28, 8), 0.1), sand("grit", 30, 640, 200, -11)], seed=6108 + i, master=[hp(40), shaper(5), rev(0.28, 0.1, 600)])


@group("worm_spew", 3, -20)
def _(i, k):
    # A third of a second of the stream, laid end over end while it lasts: thick stuff under pressure
    return patch("", [breath("jet", 0, 460, 480, 1250 + 110 * k, 0, 0.45, (37, 9), 0.4), recorded("gob", f"squish_{1 + 2 * i}", 0, -7 + 2 * k, 0, 420, [hp(90), lp(3200), shaper(4)], 0, 40), L("low", noise("brown"), env([(0, 0), (140, 1), (460, 0)], "linear"), 0, [hp(55), lp(300, slope=24), flutter(24, 8)]),
                      L("wet", parts("bubble", env([(0, 60), (460, 40)]), (190, 900), (14, 50), chirp=4, jitter=11), env([(0, 0), (90, 1), (460, 0)], "linear"), -2)], seed=6112 + i, master=[hp(50), shaper(4), rev(0.2, 0.07, 380)])


@group("worm_gulp", 2, -19)
def _(i, k):
    # Something comes up the pipe: three swallows the wrong way, each nearer the mouth
    out = []
    for n, at in enumerate((0, 370, 700)):
        out += [recorded(f"squeeze{n}", f"squish_{1 + (n + 3 * i) % 8}", at, -14 + 2 * n, -2 + n, 420, [hp(60), lp(1500 + 300 * n), shaper(4)], 0, 50),
                L(f"lump{n}", noise("brown"), env([(0, 0), (90, 1), (300, 0)]), 1, [bp(env([(0, 110 + 20 * n), (190, 250 + 40 * n + 15 * k), (300, 140)]), 1.1)], start=at)]
    return patch("", out + [beast("gag", f"dire_boar_ambient_{2 + i}", 620, -17, -3, 620, 1700)], seed=6116 + i, master=[hp(44), rev(0.28, 0.1, 560)])


@group("worm_splat", 2, -18)
def _(i, k):
    # A glob as big as a cart lands, spreads and sinks in
    return patch("", [recorded("splat", f"squish_{4 + 3 * i}", 0, -9, 2, 480, [hp(70), lp(3000), shaper(5)], 0, 1), recorded("sand", f"hit_sand_{1 + i}", 0, -7, 1, 620, [hp(70), shaper(4)], 0, 1), thud(130 + 10 * k, 200, 1), smack(0, 820, 100, -3), heft(0, 380, -1),
                      L("soak", parts("bubble", env([(0, 60), (900, 3)]), (170, 760), (18, 64), chirp=4, jitter=11), env([(0, 1), (950, 0)], "linear"), -5, start=60), sand("rain", 120, 900, 160, -11)], seed=6120 + i, master=[hp(46), shaper(3), rev(0.22, 0.08, 440)])


# --- the Magma Elemental: half-set rock that breaks as it moves, melt under pressure behind it (his other sounds are further down)
@group("magma_heave", 2, -19)
def _(i, k):
    # An arm out of the lake: the crust on it cracks as it bends, melt runs off, and it holds up there
    r = random.Random(6200 + i)
    return patch("", [rub("joint", 0, 900, 62 + 8 * i, 0, 0.5, 1500, (0.5, 2.8)), rub("crust", 160, 620, 150, -8, 0.8, 2200), L("rock", noise("brown"), env([(0, 0), (720, 1), (1050, 0)], "linear"), 1, [hp(40), lp(190, slope=24), flutter(11, 6)]), seethe("heat", 80, 1000, -12, 1900),
                      beast("chest", f"dire_boar_ambient_{(2, 4)[i]}", 120, -23, -2, 1000, 1300, 0, 160)] + molten("run", 100, 950, -4) + loose("crack", r, STONES[:3], 120, 700, 4, -6, -12, 360, [hp(60), lp(3200), shaper(4)], -4), seed=6200 + i, master=[hp(38), shaper(3), rev(0.4, 0.13, 1000)])


@group("magma_charge", 2, -18)
def _(i, k):
    # Pressure: the lake tightens round him, hisses out of every crack, and climbs until it has to go somewhere
    return patch("", [L("press", noise("brown"), env([(0, 0), (900, 1), (1150, 0.5), (1250, 0)], "linear"), 2, [hp(40), lp(env([(0, 130), (1000, 420)]), slope=24), flutter(18, 7)]), breath("jets", 0, 1200, 480, 1900 + 120 * k, -3, 0.5, (33, 9), 0.85), breath("vent", 260, 900, 900, 2700, -10, 0.6, (45, 9), 0.8),
                      L("boil", parts("bubble", env([(0, 14), (950, 90), (1200, 0)]), (110, 560), (26, 90), chirp=4, jitter=10), env([(0, 0.3), (950, 1), (1230, 0)], "linear"), 0), rub("crust", 200, 850, 130, -7, 0.6, 1800, (0.3, 2))], seed=6204 + i, master=[hp(38), shaper(4), rev(0.4, 0.13, 1000)])


@group("magma_spit", 3, -18)
def _(i, k):
    # A gob leaves him: a cough of gas under it and the drips it trails
    return patch("", [breath("cough", 0, 420, 900 + 80 * k, 330, 1, 0.5, (30, 8), 0.06), recorded("gob", f"squish_{2 + 2 * i}", 0, -11, 0, 420, [hp(65), lp(2600), shaper(5)], 0, 4), thud(125 + 10 * k, 210, 2), heft(0, 380, 0), seethe("trail", 40, 560, -8, 2700)] + molten("drips", 60, 520, -5),
                 seed=6208 + i, master=[hp(44), shaper(5), rev(0.32, 0.11, 720)])


@group("magma_lance", 2, -16)
def _(i, k):
    # A jet the width of a door the length of the hall: it cracks out of him and roars on until the pressure is gone
    return patch("", [recorded("crack", f"break_stone_{1 + 2 * i}", 0, -10, 0, 560, [hp(60), shaper(5)], 0, 1), thud(118, 260, 2), breath("jet", 0, 1500, 420, 1700 + 120 * k, 2, 0.4, (41, 8), 0.12), breath("body", 0, 1600, 140, 520, 2, 0.6, (23, 7), 0.15), seethe("spray", 60, 1500, -7, 3400),
                      L("low", noise("brown"), env([(0, 0), (40, 1), (900, 0.7), (1600, 0)], "linear"), 2, [hp(42), lp(260, slope=24), flutter(19, 6)])] + molten("fall", 700, 1100, -6), seed=6212 + i, master=[hp(42), shaper(6), rev(0.42, 0.13, 1100)])


@group("magma_slump", 1, -18)
def _(i, k):
    # Spent: the fire goes out of him, he sags and the crust closes. The sound of an opening
    r = random.Random(6216)
    return patch("", [beast("sigh", "dire_boar_death_1", 0, -17, -9, 1500, 1900, 230, 90), breath("out", 0, 1700, 1900, 420, 1, 0.6, (15, 8), 0.1), rub("sag", 120, 900, 58, -1, 0.5, 1500, (0.5, 2.8)), smack(780, 480, 160, 0), heft(780, 600, -6), recorded("down", "break_stone_2", 780, -14, 2, 900, [hp(55), shaper(5)], 0, 1), seethe("cool", 300, 1700, -4, 3000)]
                 + molten("run", 500, 1200, -5) + loose("crust", r, STONES[:3], 760, 700, 5, -5, -11, 420, [hp(60), lp(3400), shaper(3)]), seed=6216, master=[hp(38), shaper(3), rev(0.42, 0.14, 1100)])


# --- the pharaoh: linen and dust round an old throat, bronze on him, granite under him
@group("pharaoh_brace", 2, -21)
def _(i, k):
    # Before the blade: a short dry breath in, linen drawn tight, the collar shifting
    return patch("", [recorded("throat", f"mummy_groan_{1 + i}", 0, -3, -3, 520, [hp(90), lp(2600)], 0, 60), breath("in", 0, 460, 420, 1250 + 90 * k, 0, 0.7, (26, 8), 0.8), recorded("linen", f"hit_sand_{1 + i}", 60, -5, -3, 420, [hp(160)], 0, 90), rub("edge", 120, 300, 260, -10, 1.3, 3600),
                      modes("collar", BRONZE, -21, 180, 0.8), L("cloth", noise("pink"), env([(0, 0), (240, 1), (460, 0)], "linear"), -6, [bp(560, 0.7), flutter(17, 7)])], seed=6300 + i, master=[hp(70), rev(0.42, 0.16, 1000)])


@group("pharaoh_chant", 2, -19)
def _(i, k):
    # Before a spell: words nobody has said for a long time, from the bottom of a stone room, dust moving with them
    return patch("", [beast("word", f"dire_boar_ambient_{(3, 5)[i]}", 0, -12, -8, 520, 2300, 0, 80), beast("word2", f"dire_boar_ambient_{(1, 2)[i]}", 360, -13, -8, 620, 2100, 0, 80), recorded("dry", f"mummy_groan_{2 + i}", 0, -4, 2, 1000, [hp(80), lp(4200), shaper(3)], 0, 90), breath("air", 0, 1150, 600, 1900 + 60 * k, -1, 0.7, (14, 7), 0.6),
                      SAND_BED("dust", 100, 1100, -4), L("hall", noise("brown"), env([(0, 0), (620, 1), (1200, 0)], "linear"), -12, [hp(60), lp(260), flutter(7, 5)])], seed=6304 + i, master=[hp(50), shaper(3), rev(0.6, 0.24, 1800)])


@group("crook_strike", 2, -16)
def _(i, k):
    # The butt of the crook on the floor of the tomb: stone answers all the way down, dust falls from the roof
    return patch("", [recorded("butt", f"hit_rock_{1 + i}", 0, -11, 0, 280, [shaper(6)], (24, 0)[i], 1), recorded("flag", f"break_stone_{3 - i}", 0, -12, -2, 640, [hp(50), lp(2800), shaper(4)], 0, 1), thud(112 + 8 * k, 280, 1), smack(0, 1000, 70, -5), heft(0, 1100, 3, 200), modes("bronze", BRONZE, -17, 4, 0.6),
                      SAND_BED("dust", 260, 1300, -9), tumble("grit", 60, 700, 110, -10)], seed=6308 + i, master=[hp(38), shaper(4), rev(0.6, 0.2, 1800)])


@group("pharaoh_slam", 2, -16)
def _(i, k):
    # The blade let into the floor along its whole length: granite splits, bronze bites and is torn out, sand jumps
    return patch("", [recorded("granite", f"break_stone_{1 + i}", 0, -9, 1, 640, [hp(60), shaper(6)], 0, 1), recorded("bite", f"hit_metal_{1 + i}", 0, -13, -8, 260, [hp(90), lp(3000)], 0, 1), thud(120 + 9 * k, 260, 1), smack(0, 1250, 80, -2), heft(0, 700, 1), recorded("sand", f"hit_sand_{2 + i % 2}", 10, -6, 0, 700, [hp(80), shaper(4)], 0, 2),
                      rub("out", 180, 360, 210, -9, 0.9, 3000), tumble("chips", 50, 900, 200, -5, (380, 3800)), SAND_BED("settle", 200, 1000, -9)], seed=6312 + i, master=[hp(42), shaper(4), rev(0.46, 0.16, 1200)])


@group("pharaoh_stagger", 2, -17)
def _(i, k):
    # He is thrown back: the breath knocked out of old lungs, dust out of the linen, the crook caught on the floor
    return patch("", [recorded("cry", f"mummy_hit_{1 + i}", 0, -5, 1, 700, [hp(70), shaper(4)], 0, 4), breath("out", 0, 620, 1500, 420, -2, 0.55, (31, 9), 0.06), smack(0, 700, 110, 0), heft(0, 320, -4), recorded("dust", f"hit_sand_{3 - i}", 0, -6, -1, 620, [hp(110)], 0, 2), recorded("crook", f"hit_rock_{1 + i}", 430, -7, -6, 200, None, (24, 0)[i], 1),
                      modes("ring", BRONZE, -24, 436, 0.7), SAND_BED("fall", 80, 900, -4)], seed=6316 + i, master=[hp(54), shaper(3), rev(0.5, 0.18, 1400)])


# --- the Old Bloom: wet stalk, thick leaves, roots under the floor
@group("bloom_rear", 2, -19)
def _(i, k):
    # The stalk bends back and fills: green wood under load, a long wet breath in, all the leaves lifting
    return patch("", [strain("stalk", 0, 1080, 16 + 4 * i, 64, -1, 0.95), creak("wet", 80, 940, -4, 22, 60, (170, 820)), breath("in", 0, 1120, 200, 690 + 50 * k, 1, 0.75, (15, 8), 0.82), boughs(60, 1 + i, -7, -3, 820), boughs(520, 4 + i % 2, -6, -2, 700), recorded("sap", f"squish_{2 + 3 * i}", 260, -13, -7, 720, [hp(60), lp(1500)], 0, 160),
                      L("mass", noise("brown"), env([(0, 0), (850, 1), (1150, 0)], "linear"), -3, [hp(44), lp(200, slope=24), flutter(9, 6)])], seed=6400 + i, master=[hp(44), rev(0.36, 0.14, 900)])


@group("bloom_stir", 2, -19)
def _(i, k):
    # Something runs along under the floor toward you: soil parting, small roots tearing, the flags shifting over it
    return patch("", [earth(0, 1 + i, -13, 0, 640), earth(260, 3 + i, -11, 1, 640), earth(520, 2 - i, -9, 2, 560), L("run", noise("brown"), env([(0, 0), (640, 1), (940, 0)], "linear"), 2, [hp(42), lp(220, slope=24), flutter(21, 8)]), rub("flags", 80, 780, 90, -6, 0.6, 1700, (0.4, 2.2)), splinter("roots", 160, 700, 46, -6, (300, 2400)), clods("soil", 120, 820, 60, -6)],
                 seed=6404 + i, master=[hp(40), shaper(3), rev(0.32, 0.11, 720)])


@group("bloom_seed", 3, -19)
def _(i, k):
    # A seed with thorns as long as a hand buries itself in the floor
    return patch("", [recorded("husk", f"hit_wood_{1 + i}", 0, -6 + k, -3, 240, [hp(90), lp(4200), shaper(5)], 0, 1), recorded("wet", f"squish_{1 + 2 * i}", 0, -6, -2, 340, [hp(80), lp(3000)], 0, 1), earth(0, 1 + i, -7, 0, 380), thud(165 + 12 * k, 140, 1), smack(0, 1400, 55, -4), heft(0, 260, -3), splinter("thorns", 8, 240, 110, -5, (700, 4400))],
                 seed=6408 + i, master=[hp(52), shaper(3), rev(0.28, 0.1, 520)])


@group("bloom_spit", 2, -17)
def _(i, k):
    # The flower throws its seeds: a cough out of a wet pipe, a dozen heavy things leaving at once
    r = random.Random(6412 + i)
    return patch("", [breath("cough", 0, 520, 1150, 300, 2, 0.45, (24, 8), 0.06), recorded("flesh", f"squish_{3 + 4 * i}", 0, -10, 1, 460, [hp(60), lp(2600), shaper(5)], 0, 2), thud(122 + 8 * k, 230, 2), heft(0, 420, 0), boughs(10, 2 + i, -5, 0, 520), strain("back", 90, 420, 70, 22, -8, 0.95)]
                 + [swing(f"seed{n}", round(20 + 170 * r.random()), 260, 300 + 200 * r.random(), 1000 + 900 * r.random(), -8, 0.7) for n in range(5)], seed=6412 + i, master=[hp(46), shaper(4), rev(0.36, 0.13, 850)])


@group("bloom_close", 1, -17)
def _(i, k):
    # The guard leaves shut again, one over the other, wet and thick, and hold
    out = []
    for n, at in enumerate((60, 230, 350, 520)):
        out += [boughs(at, 1 + n, -8, -1, 420), thud(150 - 8 * n, 170, -1 + 0.5 * n, f"leaf{n}", at + 60), smack(at + 60, 620, 90, -5), recorded(f"wet{n}", f"squish_{1 + 2 * n}", at + 55, -11, -5, 360, [hp(70), lp(2200)], 0, 1)]
    return patch("", out + [strain("stem", 0, 760, 40, 80, -7, 0.9), heft(580, 420, -1)], seed=6416, master=[hp(48), rev(0.3, 0.12, 700)])


# --- the Antlered One: tons of stag on flagstones, breath like a bellows, boughs for antlers
@group("antlered_snort", 2, -19)
def _(i, k):
    # Head down, and the air goes out through a nose as wide as a bucket; the antlers creak as it sets its neck
    return patch("", [breath("blow", 0, 520, 760 + 60 * k, 300, 2, 0.6, (42, 11), 0.14), breath("in", 480, 480, 260, 840, -4, 0.8, (31, 8), 0.7), beast("chest", f"dire_boar_ambient_{(4, 2)[i]}", 0, -15, 0, 620, 2000, 0, 30), beast("again", f"dire_boar_ambient_{(1, 5)[i]}", 430, -17, -3, 620, 1700), strain("neck", 120, 760, 24, 74, -7, 1.1),
                      boughs(260, 3 + i, -5, -8, 560), L("body", noise("brown"), env([(0, 0), (80, 1), (620, 0)]), -3, [hp(50), lp(220, slope=24)])], seed=6500 + i, master=[hp(48), shaper(3), rev(0.34, 0.13, 800)])


@group("antlered_hoof", 3, -17)
def _(i, k):
    # A hoof like an anvil set down on purpose: horn on a flag that gives, grit scraped back
    return patch("", [recorded("flag", f"hit_rock_{1 + i % 2}", 0, -10 + k, 0, 240, [shaper(6)], (24, 0)[i % 2], 1), recorded("horn", f"hit_wood_{1 + i}", 0, -12, -2, 260, [hp(70), lp(2300), shaper(5)], 0, 1), thud(120 + 9 * k, 230, 2), smack(0, 1000, 60, -5), heft(0, 480, 0), earth(110, 1 + i, -7, 0, 520), rub("scrape", 110, 340, 170, -5, 0.8, 2600, (0.2, 1.4))],
                 seed=6504 + i, master=[hp(44), shaper(4), rev(0.34, 0.12, 780)])


@group("antlered_step", 3, -22)
def _(i, k):
    # The same hoof at a walk or a gallop: no scrape
    return patch("", [recorded("flag", f"hit_rock_{1 + i % 2}", 0, -7 + k, 0, 200, [lp(5200)], (24, 0)[i % 2], 1), thud(125 + 10 * k, 170, 1), heft(0, 300, 0), recorded("grit", f"hit_gravel_{1 + i}", 8, -4, 0, 300, [hp(80)], 0, 2)], seed=6508 + i, master=[hp(46), rev(0.3, 0.1, 620)])


@group("antlered_kick", 2, -16)
def _(i, k):
    # Both hind hooves out behind it: a rush, a crack where they pass and stone thrown across the hall
    r = random.Random(6512 + i)
    return patch("", [swing("legs", 0, 300, 200, 1100 + 80 * k, 0, 0.6), recorded("flag", f"break_stone_{1 + i}", 90, -9, 1, 620, [hp(60), shaper(5)], 0, 1), recorded("hooves", f"hit_rock_{1 + i}", 88, -9, 0, 220, [shaper(6)], (24, 0)[i], 1), recorded("second", f"hit_rock_{2 - i}", 124, -11, -2, 220, [shaper(5)], (0, 24)[i], 1), thud(116, 260, 2, "blow", 90), smack(90, 900, 90, -3), heft(90, 620, 1),
                      tumble("thrown", 130, 900, 190, -4)] + loose("stone", r, STONES, 260, 620, 4, -5, -7), seed=6512 + i, master=[hp(42), shaper(4), rev(0.38, 0.13, 950)])


@group("antlered_free", 1, -17)
def _(i, k):
    # Antlers wrenched out of the wall: they grind, one bough goes, and the stones that held them drop
    r = random.Random(6516)
    return patch("", [rub("grind", 0, 620, 80, 0, 0.6, 1800, (0.4, 2.4)), strain("boughs", 0, 640, 40, 120, -1, 0.95), beast("grunt", "dire_boar_hit_4", 120, -14, -2, 800, 2100, 200), heft(600, 700, 0), thud(130, 210, 0, "out", 600), tumble("rubble", 610, 1000, 220, -3)] + timber(590, 1.3, -1, 1.2) + loose("stone", r, STONES[:3], 640, 700, 5, -4, -10),
                 seed=6516, master=[hp(42), shaper(3), rev(0.38, 0.13, 950)])


@group("antlered_skid", 1, -18)
def _(i, k):
    # Four hooves braced on flagstones and tons still moving
    return patch("", [rub("hoof", 0, 760, 190, 0, 0.8, 2700, (0.2, 1.6)), rub("hoof2", 90, 640, 110, -1, 0.6, 1900, (0.4, 2.2)), earth(0, 2, -9, 1, 640), earth(260, 4, -7, -1, 620), L("mass", noise("brown"), env([(0, 0), (60, 1), (780, 0)], "linear"), 1, [hp(44), lp(230, slope=24), flutter(19, 8)]), breath("blow", 420, 480, 700, 300, -5, 0.7, (36, 10), 0.15), tumble("grit", 60, 900, 150, -7)],
                 seed=6520, master=[hp(44), shaper(3), rev(0.34, 0.12, 800)])


@group("antlered_weak", 2, -16)
def _(i, k):
    # A blow on the one soft place, the heart behind its ribs: a wet crack that goes deep, and it cries out. Nothing like its hide
    return patch("", timber(0, 1.1, -3, 0.9) + [recorded("heart", f"squish_{3 + 3 * i}", 0, -8, 2, 460, [hp(70), lp(3200), shaper(5)], 0, 1), thud(140 + 10 * k, 200, 1), smack(0, 1100, 80, -3), heft(0, 360, -1), beast("cry", f"dire_boar_hit_{1 + i}", 40, -12, -7, 700, 2400, 0, 30), breath("air", 40, 700, 1300, 420, -3, 0.5, (30, 8), 0.12), splinter("give", 10, 420, 90, -4, (350, 3800))],
                 seed=6524 + i, master=[hp(50), shaper(4), rev(0.36, 0.13, 900)])


# --- the T-rex: `croc` and torn breath (see its own section), and more weight than the ground wants to carry
@group("trex_growl", 3, -19)
def _(i, k):
    # Before a blow: the throat opens and the beats of it quicken
    return patch("", [croc("growl", 0, 760 + 50 * i, 26 + 3 * k, 0, 1300, 0.6), beast("flesh", f"dire_boar_ambient_{(2, 5, 1)[i]}", 0, -14 + k, -1, 640, 1800), beast("more", f"dire_boar_ambient_{(4, 1, 3)[i]}", 260, -12 + k, -3, 560, 2100), breath("in", 60, 720, 700, 2100, 0, 0.5, (27, 8), 0.75), L("chest", noise("brown"), env([(0, 0), (520, 1), (800, 0)], "linear"), -2, [hp(42), lp(170, slope=24), flutter(21, 8)])],
                 seed=6600 + i, master=[hp(40), shaper(4), rev(0.26, 0.1, 560)])


@group("trex_windup", 2, -17)
def _(i, k):
    # A foot raked back through the dirt, twice, while the growl fills: whoever stands before it should not
    return patch("", [croc("growl", 0, 1500, 26 + 2 * k, -5, 1500, 0.6), beast("flesh", f"dire_boar_ambient_{(5, 2)[i]}", 240, -16, -1, 760, 1700), beast("rise", f"dire_boar_ambient_{(1, 4)[i]}", 860, -12, 0, 700, 2300), breath("nose", 900, 640, 700, 2300, 1, 0.6, (33, 9), 0.7)]
                 + [layer for n, at in enumerate((60, 760)) for layer in (earth(at, 1 + n + 2 * i, -11, 2, 760), thud(118, 200, 0, f"plant{n}", at), heft(at, 460, 0), clods(f"dirt{n}", at + 60, 620, 90, -4))], seed=6604 + i, master=[hp(38), shaper(4), rev(0.3, 0.11, 700)])


@group("trex_tail", 2, -17)
def _(i, k):
    # Five blocks of tail come round: nothing but slow air and mass, and the dirt it drags up
    return patch("", [swing("tail", 0, 620, 85, 470 + 40 * k, 4, 0.6), swing("tip", 120, 420, 380, 1500, -6, 0.6), recorded("air", f"swoosh_{1 + 2 * i}", 80, -17, 1, 620, None, 0, 60), L("mass", noise("brown"), env([(0, 0), (280, 1), (640, 0)], "linear"), 1, [hp(40), lp(200, slope=24)]), earth(250, 2 + i, -9, -4, 560), clods("dirt", 300, 620, 70, -8)],
                 seed=6608 + i, master=[hp(38), rev(0.28, 0.1, 620)])


@group("trex_stomp", 2, -14)
def _(i, k):
    # All of it on one foot: the ground goes down and comes back, and earth rains for a second
    return patch("", [thud(84 + 6 * k, 380, 3), heft(0, 1100, 5, 190, 36), heft(130, 700, 0, 150), smack(0, 540, 130, -1), earth(0, 1 + i, -14, 3, 980), earth(120, 3 + i, -11, -1, 860), recorded("rock", f"break_stone_{1 + i}", 0, -14, -3, 720, [hp(45), lp(2300), shaper(5)], 0, 1), clods("rain", 180, 1400, 100, -3)],
                 seed=6612 + i, master=[hp(34), shaper(6), rev(0.34, 0.12, 950)])


@group("trex_ram", 2, -14)
def _(i, k):
    # Its skull into rock: bone and stone both crack, and the wall comes loose in pieces
    r = random.Random(6616 + i)
    return patch("", [recorded("wall", f"hit_rock_{1 + i}", 0, -15, 1, 340, [shaper(6)], (24, 0)[i], 1), recorded("split", f"break_stone_{2 + i}", 0, -12, 2, 860, [hp(45), shaper(6)], 0, 1), recorded("skull", f"skeleton_hit_{(4, 7)[i]}", 0, -15, -3, 480, [hp(60), lp(2400), shaper(5)], 0, 1), thud(92 + 7 * k, 340, 3), smack(0, 800, 120, -1), heft(0, 1000, 4, 200, 36),
                      beast("grunt", f"dire_boar_hit_{3 + i}", 30, -15, -3, 900, 1900, 150, 20), tumble("rubble", 120, 1700, 260, -3, (240, 2800))] + loose("stone", r, STONES[:3], 240, 1200, 7, -2, -13, 620), seed=6616 + i, master=[hp(34), shaper(5), rev(0.42, 0.14, 1200)])


@group("trex_thrash", 1, -16)
def _(i, k):
    # Something in its jaws shaken left and right, a snarl through shut teeth at every turn, then thrown (1.72 s in)
    out = []
    for n, at in enumerate((0, 400, 790, 1190)):
        out += [croc(f"snarl{n}", at, 420, 33 + 3 * (n % 2), -1, 1500, 0.3), beast(f"flesh{n}", f"dire_boar_ambient_{1 + n}", at, -11 - n % 2, 0, 400, 2300, 0, 20), swing(f"side{n}", at + 60, 330, 130, 700, -1, 0.6), recorded(f"cloth{n}", f"hit_grass_{1 + n}", at + 90, -8, -7, 320, [hp(120)], 0, 40)]
    return patch("", out + [swing("throw", 1600, 460, 140, 1150, 2, 0.6), torn("bark", 1620, 560, -11, -1, 220, 4200, "dire_boar_hit_3", (0.15, 0.45), 34, 0.12), L("mass", noise("brown"), env([(0, 0), (200, 1), (1700, 0.9), (2100, 0)], "linear"), -3, [hp(42), lp(190, slope=24), flutter(5, 9)])], seed=6620, master=[hp(40), shaper(4), rev(0.28, 0.1, 620)])


# --- the goblin chieftain: his own kind's throat a size bigger, a glass blade and a plank shield
goblin = lambda id, clip, at, down, gain, ms, skip=0: recorded(id, clip, at, down, gain, ms, [hp(85), shaper(4)], skip, 6)


@group("chieftain_swing", 2, -19)
def _(i, k):
    return patch("", [goblin("grunt", f"goblin_hit_{1 + 2 * i}", 0, -6 + k, 0, 460), swing("blade", 90, 230, 380, 1700 + 120 * k, 0, 0.7), recorded("air", f"swoosh_{2 + i}", 80, -5, -2, 280, None, 0, 20), recorded("gear", f"hit_wood_{2 + i}", 40, -5, -11, 200, [hp(120), lp(2600)], 0, 4)], seed=6700 + i, master=[hp(75), rev(0.16, 0.07, 280)])


@group("chieftain_guard", 2, -19)
def _(i, k):
    # The shield comes up and he beats the blade on it once: planks, a boss, a snarl over the rim
    return patch("", [recorded("planks", f"hit_wood_{1 + i}", 110, -5, 1, 300, [hp(90), lp(6000), shaper(5)], 0, 1), recorded("boards", f"hit_wood_{3 - i}", 134, -8, -3, 300, [hp(80), lp(4200)], 0, 1), thud(175 + 12 * k, 130, 0, "arm", 110), smack(110, 900, 60, -5), heft(110, 260, -4), swing("up", 0, 190, 240, 800, -5, 0.7),
                      goblin("snarl", f"goblin_death_{1 + i}", 160, -8, -3, 620)], seed=6708 + i, master=[hp(60), shaper(3), rev(0.18, 0.07, 340)])


@group("chieftain_break", 2, -16)
def _(i, k):
    # The guard is beaten down: planks split, he is knocked off his feet and yells. Now
    return patch("", timber(0, 0.9, -1, 1.0) + [recorded("planks", f"break_wood_{1 + i}", 0, -7, 1, 520, [hp(65), shaper(5)], 0, 1), thud(140 + 10 * k, 200, 1), smack(0, 900, 90, -3), heft(0, 420, 0), goblin("yell", f"goblin_death_{2 - i}", 70, -5 + k, 1, 1000), recorded("drop", f"hit_wood_{2 + i}", 480, -9, -5, 320, [hp(75), lp(2400)], 0, 1), earth(470, 2 + i, -6, -6, 420)],
                 seed=6712 + i, master=[hp(55), shaper(3), rev(0.22, 0.08, 460)])


# --- the spider broodmother: no lungs, so nothing sings: breath through slits, chitin, wet
@group("brood_hiss", 3, -19)
def _(i, k):
    # Fangs open: it comes all at once, because her bite does
    return patch("", [breath("hiss", 0, 520, 2300 + 200 * k, 1100, 0, 0.5, (52, 12), 0.12), breath("low", 0, 480, 640, 300, 1, 0.6, (37, 10), 0.12), rattle("throat", 0, 460, -4, 48, 30, (160, 900)), recorded("legs", f"scarab_click_{1 + i}", 20, -8, -4, 420, [hp(120)], 0, 6), recorded("wet", f"squish_{2 + i}", 30, -8, -5, 360, [hp(80), lp(2400)], 0, 20),
                      L("body", noise("brown"), env([(0, 0), (40, 1), (420, 0)]), -2, [hp(60), lp(260, slope=24), flutter(33, 8)])], seed=6750 + i, master=[hp(60), shaper(3), rev(0.3, 0.11, 640)])


@group("brood_bite", 2, -17)
def _(i, k):
    # Two fangs as long as an arm shut through whatever is there
    return patch("", [recorded("fangs", f"scarab_snap_{1 + i}", 0, -7, 0, 320, [hp(80), shaper(5)], 0, 1), recorded("flesh", f"squish_{5 + i}", 6, -8, 1, 420, [hp(65), lp(3200), shaper(5)], 0, 1), recorded("shell", f"hit_wood_{1 + i}", 0, -9, -5, 220, [hp(80), lp(2300)], 0, 1), thud(165 + 12 * k, 150, 1), smack(0, 1100, 70, -3), heft(0, 280, -2)],
                 seed=6754 + i, master=[hp(55), shaper(4), rev(0.24, 0.09, 480)])


@group("brood_web", 2, -18)
def _(i, k):
    # A rope of wet silk thrown from the back of her: it squirts, then whips out
    return patch("", [recorded("squirt", f"squish_{1 + 6 * i}", 0, -4 + k, 1, 340, [hp(90), lp(4200), shaper(4)], 0, 2), swing("rope", 40, 380, 420, 1900 + 150 * k, 1, 0.6), breath("thread", 50, 460, 1500, 3400, -8, 0.6, (61, 10), 0.3), thud(170, 110, -1), recorded("air", f"swoosh_{1 + i}", 40, -4, -4, 300, None, 0, 10)], seed=6758 + i, master=[hp(65), rev(0.28, 0.1, 560)])


# --- the King Crab: a shell as big as a boat, wet sand, froth
@group("king_crab_threat", 2, -18)
def _(i, k):
    # Both claws up and shut on nothing, three times, froth boiling at its mouth
    out = []
    for n, at in enumerate((120, 470, 790 + 40 * i)):
        out += [recorded(f"claw{n}", f"hit_wood_{1 + (n + i) % 3}", at, -5 + n % 2, -1, 280, [hp(75), lp(6400), shaper(5)], 0, 1), recorded(f"edge{n}", BONES[(n + 3 * i) % 8], at + 5, -9, -4, 300, [hp(100), lp(4200)], 0, 1), thud(160 + 10 * n, 110, -9, f"shut{n}", at), smack(at, 1200, 45, -7)]
    return patch("", out + [L("froth", parts("bubble", env([(0, 30), (500, 130), (1300, 0)]), (330, 1700), (6, 28), chirp=5, jitter=13), env([(0, 0.3), (400, 1), (1350, 0)], "linear"), -6), breath("air", 0, 1200, 480, 1100, -7, 0.6, (29, 10), 0.4), rub("shell", 0, 900, 90, -7, 0.7, 1900, (0.3, 2))], seed=6800 + i, master=[hp(55), rev(0.18, 0.07, 360)])


@group("king_crab_snap", 3, -17)
def _(i, k):
    # One claw shuts: a boulder of a nutcracker
    return patch("", [recorded("claw", f"hit_wood_{1 + i}", 0, -6 + k, 1, 320, [hp(90), shaper(6)], 0, 1), recorded("edge", BONES[(0, 3, 6)[i]], 4, -8, 1, 340, [hp(80), shaper(5)], 0, 1), recorded("grit", f"hit_gravel_{1 + i}", 0, -8, -5, 260, [hp(90)], 0, 1), thud(140 + 10 * k, 160, -6), smack(0, 1000, 70, -1), heft(0, 300, -5)],
                 seed=6804 + i, master=[hp(50), shaper(4), rev(0.2, 0.07, 380)])


@group("king_crab_rear", 2, -19)
def _(i, k):
    # The claws go up over it: plates slide, wet sand runs off, it blows
    return patch("", [rub("plates", 0, 760, 74 + 10 * i, 0, 0.65, 1900, (0.4, 2.4)), strain("joint", 60, 720, 26, 84, -6, 1.2), sand("run", 40, 1000, 260, -6, (900, 5200), 0.25), breath("air", 0, 850, 230, 780 + 50 * k, -2, 0.7, (24, 9), 0.75), L("froth", parts("bubble", env([(0, 20), (700, 90), (860, 0)]), (260, 1300), (8, 34), chirp=5, jitter=12), env([(0, 0.4), (700, 1), (880, 0)], "linear"), -7),
                      L("mass", noise("brown"), env([(0, 0), (620, 1), (900, 0)], "linear"), -3, [hp(48), lp(200, slope=24), flutter(10, 6)])], seed=6808 + i, master=[hp(46), rev(0.2, 0.08, 420)])


@group("king_crab_slam", 2, -15)
def _(i, k):
    # Both claws into wet sand: it takes the blow, throws it up and lets it rain
    return patch("", [recorded("sand", f"hit_sand_{1 + i}", 0, -10, 3, 860, [hp(50), shaper(5)], 0, 1), recorded("shell", f"hit_wood_{2 + i}", 0, -9, -1, 340, [hp(60), lp(4000), shaper(5)], 0, 1), recorded("shell2", f"hit_wood_{1 + i}", 34, -7, -4, 320, [hp(65), lp(4400), shaper(5)], 0, 1), thud(118 + 7 * k, 260, 1), smack(0, 900, 120, 2), heft(0, 640, -1), sand("up", 20, 760, 380, 0, (900, 5600)), sand("rain", 420, 1100, 190, -11, (1500, 7000), 0.2)],
                 seed=6812 + i, master=[hp(40), shaper(5), rev(0.24, 0.08, 560)])


@group("king_crab_guard", 2, -19)
def _(i, k):
    # The claws close before its face like two doors
    return patch("", [recorded("left", f"hit_wood_{1 + i}", 90, -8, 0, 340, [hp(60), lp(4400), shaper(5)], 0, 1), recorded("right", f"hit_wood_{3 - i}", 165, -7, -1, 340, [hp(60), lp(4800), shaper(5)], 0, 1), thud(150 + 9 * k, 140, -9, "one", 90), thud(138, 150, -9, "two", 165), smack(165, 1100, 80, 0), heft(165, 260, -12), rub("plates", 0, 420, 100, -3, 0.65, 2000, (0.3, 2)), rub("lock", 190, 300, 160, -7, 0.8)],
                 seed=6816 + i, master=[hp(48), shaper(3), rev(0.18, 0.07, 360)])


# ---------------------------------------------------------------- the forest ent
# Its first sounds were a throat made of noise and saws over a soft crackle, level for a second and a half: a drone, not
# wood. A big tree giving way is the opposite of level: silence and strain, single snaps with an edge of a millisecond and a
# body at 100-400 Hz, each setting off a run of small ones, and none of them evenly spaced. Soil and leaves are the game's own
# recorded gravel and grass, his voice the dire boar's far down, under wood under strain
TIMBER = [(112, -15, 40), (173, -8, 36), (258, -2, 30), (391, 0, 25), (610, -1, 19), (940, -3, 13), (1480, -7, 9)]


def strain(id, at, ms, low, high, gain, tune=1.0):
    """A trunk leaning: fibers catching and letting go, faster as the load comes on, heard through the whole log."""
    return L(id, {"type": "friction", "rate_hz": env([(0, low), (ms * 0.7, high), (ms, low * 1.3)], "linear"), "roughness": 1,
                  "grain_ms": [0.4, 2.2], "cascade": 0.35, "gain_jitter_db": 11},
             env([(0, 0.15), (ms * 0.3, 0.7), (ms * 0.75, 1), (ms, 0)], "linear"), gain,
             [{"type": "resonator", "mix": 0.85, "modes": [{"hz": round(hz * tune, 1), "gain_db": db, "decay_ms": d} for hz, db, d in TIMBER]},
              hp(130), lp(4200), flutter(9, 5)], start=at)


def timber(at, size, gain, run=1.0):
    """One big fiber bundle letting go: a hard edge, the log's own knock under it and the small splinters it sets off."""
    return [
        L(f"edge{at}", noise(), env([(0, 0), (0.6, 1), (9 * size, 0.3), (46 * size, 0)]), gain, [bp(1900 / size, 0.45)], start=at),
        L(f"log{at}", noise("pink"), env([(0, 0), (1.5, 1), (40 * size, 0.4), (170 * size, 0)]), gain + 3, [bp(210 / size, 0.7)], start=at),
        L(f"run{at}", parts("burst", env([(0, 150), (60, 70), (330 * run, 2)]), (650, 3900), (2, 13), q=2, jitter=16),
          env([(0, 0.9), (330 * run, 0)]), gain - 3, start=at + 8),
    ]


def clods(id, at, ms, rate, gain):
    """Torn soil coming down: lumps, then crumbs."""
    return L(id, parts("burst", env([(0, rate), (ms * 0.5, rate * 0.5), (ms, 1)]), (170, 1500), (5, 34), q=1.4, jitter=16),
             env([(0, 0.6), (ms * 0.2, 1), (ms, 0)], "linear"), gain, start=at)


def earth(at, clip, down, gain, ms=420):
    """Ground torn open, from the recorded gravel."""
    return recorded(f"earth{at}", f"hit_gravel_{clip}", at, down, gain, ms, [hp(45), shaper(4)], attack=2)


def boughs(at, clip, down, gain, ms=420):
    """A bough of leaves dragged through others, from the recorded grass."""
    return recorded(f"boughs{at}", f"hit_grass_{clip}", at, down, gain, ms, [hp(260), lp(8500)], attack=20)


@group("ent_creak", 2, -27)
def _(i, k):
    # A trunk leaning with no wind in it: one long give that quickens and stops dead, a tick, and a short answer
    return patch("", [
        strain("lean", 0, 1250, 9 + 2 * i, 34 + 6 * i, 0, 1 - 0.09 * i),
        strain("answer", 1620 + 90 * i, 430, 16, 40, -5, 1.18),
        L("tick", noise(), env([(0, 0), (0.6, 1), (26, 0)]), -9, [bp(900, 0.7)], start=1190),
    ], seed=1321 + i, master=[hp(60), rev(0.3, 0.14, 700)])


@group("ent_sprout", 1, -17)
def _(i, k):
    # Three seconds of a tree growing (ForestEntConfig.SproutSeconds): the acorn bursts and the ground heaves, then wood under a
    # strain that climbs and snaps its way up, soil running off it, and more and more leaves opening over it
    return patch("", timber(0, 0.8, -7) + [
        earth(20, 1, -9, 0, 620), earth(330, 3, -11, -4, 620), earth(820, 2, -10, -8, 560),
        clods("soil", 60, 2100, 60, -7),
        strain("grow", 120, 2700, 12, 66, -5, 0.92), strain("higher", 900, 2000, 20, 88, -9, 1.45),
    ] + timber(640, 0.8, -4, 0.8) + timber(1330, 0.65, -3, 0.8) + timber(1780, 0.75, -5, 0.8) + timber(2420, 1.0, 0, 1.2) + [
        boughs(1000, 2, -3, -4, 520), boughs(1450, 4, -2, -1, 560), boughs(1850, 1, -4, 1, 560), boughs(2250, 5, -3, 3, 640), boughs(2620, 3, -5, 2, 700),
        dry_leaves("leaves", 1200, 2100, 170, -1),
    ], seed=1325, master=[hp(40), rev(0.32, 0.13, 800)])


@group("ent_split", 1, -16)
def _(i, k):
    # Bark opening down a trunk: strain, a first snap, a breath of nothing, then it rips from top to bottom in uneven snaps
    return patch("", [strain("load", 0, 620, 14, 70, -4)] + timber(410, 0.7, -8, 0.5) + timber(640, 1.35, 0, 1.6) + timber(735, 0.8, -5)
                 + timber(905, 1.1, -3) + timber(1010, 0.7, -9) + timber(1240, 1.2, -6, 1.5) + [
        splinter("rip", 660, 640, 90, -5, (500, 3600)),
        boughs(700, 2, -5, -12, 700), clods("bark", 800, 900, 34, -12),
    ], seed=1331, master=[hp(45), rev(0.32, 0.13, 800)])


@group("ent_uproot", 1, -15)
def _(i, k):
    # Its roots come out of the ground: soil tearing in heaves, roots snapping one after another like ropes, clods raining back
    return patch("", [
        L("heave", noise("brown"), env([(0, 0), (60, 1), (420, 0.5), (1300, 0)]), -1, [bp(95, 0.7), flutter(13, 6)]),
        earth(0, 2, -12, 2, 760), earth(210, 4, -10, 0, 700), earth(520, 1, -13, 0, 760), earth(890, 3, -11, -5, 640),
        strain("roots", 0, 900, 24, 80, -4, 0.8),
    ] + timber(90, 1.3, -2) + timber(270, 0.8, -6, 0.6) + timber(395, 0.95, -5, 0.6) + timber(610, 1.2, -3) + timber(780, 0.7, -8, 0.5) + [
        clods("rain", 380, 1700, 85, -3), boughs(140, 4, -5, -9, 640),
    ], seed=1335, master=[hp(36), rev(0.3, 0.11, 700)])


@group("ent_roar", 2, -16)
def _(i, k):
    # A groan as big as the trunk it comes out of: a real throat an octave and a half down that swells, breaks and falls
    # away, the wood straining under it, snapping where it is loudest, and the crown shaken at the end
    throat = lambda at, clip, down, gain, ms: recorded(f"throat{at}", f"dire_boar_ambient_{clip}", at, down, gain, ms, [hp(75), lp(3400), shaper(9), flutter(21, 5)], attack=70)
    return patch("", [
        throat(0, (2, 5)[i], -17 - i, -5, 760), throat(300, (4, 1)[i], -19 + i, 0, 1050), throat(760, (1, 3)[i], -21, -2, 1150),
        strain("chest", 0, 1750, 22, 74 + 8 * i, -4, 0.8), strain("over", 260, 1100, 40, 104, -10, 1.6),
        boughs(620, 1 + i, -5, -10, 700), boughs(1020, 4 + i, -6, -11, 760),
        dry_leaves("crown", 500, 1500, 130, -7),
    ] + timber(560 + 70 * i, 1.0, -4, 0.9) + timber(980 - 60 * i, 0.8, -5, 0.9), seed=1341 + i, master=[hp(38), rev(0.42, 0.17, 1200)])


@group("ent_rustle", 2, -20)
def _(i, k):
    # A whole crown shaken to and fro: a heavy swish each way, never two alike, loose leaves after it and one bough creaking
    return patch("", [
        boughs(0, 1 + i, -4, 0, 460), boughs(90, 4, -7, -3, 520), boughs(360 + 30 * i, 3 - i, -3, -1, 440), boughs(450, 5, -6, -4, 560),
        boughs(760 + 40 * i, 2 + i, -5, -5, 620),
        dry_leaves("loose", 60, 1500, 170, -8, (1300, 6200)),
        strain("bough", 60, 800, 16, 52, -11, 1.5),
    ], seed=1351 + i, master=[hp(130), rev(0.26, 0.11, 520)])


@group("ent_hit", 3, -17)
def _(i, k):
    # An axe into a living trunk: the bite's edge, a dull knock with no ring, chips, and a grunt of fibers behind it
    return patch("", timber(0, 1.0 + 0.1 * k, 0, 0.5) + [
        thud(150 + 12 * k, 130, -1),
        splinter("chips", 10, 150, 90, -7, (800, 4200)),
        strain("grunt", 50, 260, 40, 74, -9, 0.9 + 0.08 * k),
    ], seed=1361 + i, master=[hp(55), rev(0.2, 0.09, 340)])


@group("ent_topple", 1, -14)
def _(i, k):
    # The whole trunk comes down: the weight of it into soft ground, boughs breaking under it, the crown crashing after,
    # and the leaves and clods that settle last
    return patch("", [
        L("ground", noise("brown"), env([(0, 0), (4, 1), (120, 0.5), (620, 0)]), 3, [bp(82, 0.6)]),
        thud(170, 260, 1, "trunk"), earth(0, 1, -12, 0, 760), earth(130, 4, -10, -4, 640),
    ] + timber(0, 1.6, -1, 1.4) + timber(85, 0.9, -5) + timber(190, 1.2, -5) + timber(420, 0.8, -10, 0.7) + [
        boughs(40, 5, -7, -2, 760), boughs(180, 2, -5, -3, 700), boughs(430, 4, -6, -7, 720),
        dry_leaves("settle", 150, 1700, 200, -8), clods("rain", 160, 1200, 60, -7),
    ], seed=1367, master=[hp(36), rev(0.36, 0.14, 900)])


@group("ent_death", 1, -16)
def _(i, k):
    # The first second and more of its end: a last bellow that breaks and runs out of breath while snaps go off deep inside it.
    # The fall itself is ent_split and ent_topple, played by its clip
    throat = lambda at, clip, down, gain, ms: recorded(f"throat{at}", f"dire_boar_{clip}", at, down, gain, ms, [hp(70), lp(3000), shaper(9), flutter(17, 7)], attack=30)
    return patch("", timber(0, 1.3, -2) + [
        throat(40, "death_1", -16, 0, 1150), throat(620, "ambient_4", -21, -4, 1200), throat(1350, "ambient_1", -24, -9, 1100),
        strain("give", 200, 2300, 60, 14, -5, 0.8),
        boughs(150, 3, -6, -5, 700), dry_leaves("crown", 300, 2200, 110, -7),
    ] + timber(430, 0.8, -4) + timber(1120, 1.1, -2) + timber(1930, 0.7, -5), seed=1371, master=[hp(38), rev(0.4, 0.17, 1200)])


# ---------------------------------------------------------------- the Skeleton King
# The common skeleton's recorded hits are loose crackle at 1.5-4 kHz with next to nothing under 300 Hz, and noise far more
# than tone: a crack is a few broad snaps a hundredth of a second apart. The king's is the same, thicker: lower snaps, a
# body under them, and his own partials only as a color (any louder and the judge heard a beep). His crown and plates
# answer far behind, cold and out of tune with each other, so it is no chime
BONE = [(455, -2, 26), (760, 0, 22), (1180, -1, 18), (1690, -3, 14), (2480, -5, 11)]
CROWN = [(2130, -4, 90), (3370, 0, 130), (4710, -3, 120), (6280, -7, 90)]


def snap(id, at, hz, ms, gain, q=0.55):
    """One break of a dry bone: a broad burst of noise, gone at once."""
    return L(id, noise(), env([(0, 1), (ms, 0)]), gain, [bp(hz, q)], start=at)


@group("skeleton_king_hit", 4, -17)
def _(i, k):
    # One deep crack in three breaks with its splinters, the weight of the ribcage behind it, then a few loose bones
    # settling, each its own size and quieter than the one before
    layers = [
        snap("crack", 0, 1380 + 70 * k, 36, 0),
        snap("second", 15 + (2, 4, 0, 6)[i], 2500 + 150 * k, 22, 0),
        snap("third", 33 + (4, 9, 0, 13)[i], 2050 - 90 * k, 30, -1),
        L("splinters", parts("burst", env([(0, 420), (60, 260), (150, 0)]), (800, 4600), (1, 7), q=1.4, jitter=16),
          env([(0, 1), (160, 0)]), 4, start=4),
        thud(230 + 16 * k, 80, -1.5, "body"),
        modes("bone", BONE, -12, tune=1.0 + 0.06 * k),
        modes("crown", CROWN, -23, start=5, tune=1.0 + 0.02 * k),
    ]
    at = 105 + 9 * i
    for n in range(3 + i % 2):
        size = (1.5, 1.2, 1.75, 1.35)[(n + i) % 4]
        layers += [snap(f"loose{n}", at, 1700 * size, 11, -13 - 2.5 * n),
                   snap(f"catch{n}", at + 9, 2300 * size, 7, -16 - 2.5 * n),
                   modes(f"knock{n}", BONE, -26 - 2.5 * n, start=at, tune=size)]
        at += (62, 41, 74, 50)[(n + 2 * i) % 4]
    return patch("", layers, seed=2901 + i, master=[hp(70), shaper(5), rev(0.2, 0.07, 260)])


# ---------------------------------------------------------------- the sandworm
def sand(id, at, ms, rate, gain, hz=(1400, 6800), swell=0.12):
    """Sand running: a dense hiss of grains with air behind it, in after swell of its time and slowly out."""
    shape = env([(0, 0), (ms * swell, 1), (ms * 0.5, 0.55), (ms, 0)], "linear")
    return L(id, parts("burst", env([(0, rate), (ms, rate * 0.3)]), hz, (2, 11), jitter=9), shape, gain,
             [hp(700)], start=at)


def gullet(at, hz, ms, glide, gain, id="gullet"):
    """The worm's voice: a wide wet pipe with no words in it, fluttering as the petals shake in its breath."""
    layers = voice(f"{id}{at}", hz, ms, glide, HOLLOW, -4, gain, start=at, rough=0.2, breath=5, tilt=1900, drive=12)
    for layer in layers:
        layer["fx"].append({"type": "gain", "db": {"random": {"rate_hz": 24, "depth": 10}, "base": -2}})
    return layers


@group("worm_roar", 2, -15)
def _(i, k):
    # A gust out of a pipe as wide as a door: it drops as it opens, holds and tears off, sand rattling in it
    return patch("", gullet(0, 52 + 4 * k, 1700, [(0, 7), (260, 1), (1200, 0), (1700, -7)], 0)
                 + gullet(90, 83 + 5 * k, 1450, [(0, 4), (300, 0), (1450, -9)], -6, id="over") + [
        L("gust", noise("pink"), env([(0, 0), (180, 1), (1200, 0.7), (1900, 0)], "linear"), -4,
          [bp(env([(0, 260), (300, 900), (1900, 330)]), 0.8), flutter(21, 8)]),
        L("chest", noise("brown"), env([(0, 0), (150, 1), (1300, 0.8), (1900, 0)], "linear"), -1, [lp(130), flutter(13, 6)]),
        sand("grains", 120, 1700, 170, -14),
    ], seed=1401 + i, master=[hp(34), rev(0.45, 0.18, 1300)])


@group("worm_rumble", 3, -24)
def _(i, k):
    # Something long passing under the feet: weight, a slow double heave, grit sifting over it
    full = 1700
    roll = env([(0, 0), (420, 1), (800, 0.6), (1150, 0.9), (full, 0)], "linear")
    return patch("", [
        L("weight", noise("brown"), roll, 0, [lp(120 + 14 * k), flutter(6 + k, 5)]),
        L("push", noise("pink"), roll, -5, [bp(env([(0, 150), (800, 260 + 24 * k), (full, 160)]), 1.0), flutter(9 + k, 6)]),
        sand("sift", 100, 1500, 90, -14, (900, 4200), 0.35),
    ], seed=1411 + i, master=[hp(32), rev(0.25, 0.08, 420)])


@group("worm_breach", 2, -15)
def _(i, k):
    # The ground bursts: a deep blow, a wall of sand thrown up, and it all rains down again
    return patch("", [
        thud(74 + 6 * k, 420, 2),
        thud(120, 160, -3, "crust", start=24),
        L("burst", noise("pink"), env([(0, 0), (10, 1), (150, 0.5), (900, 0)]), 0, [bp(env([(0, 1700), (900, 340)]), 0.6)]),
        sand("up", 20, 900, 420, -5),
        sand("rain", 620, 2100, 210, -10, (1800, 7600), 0.2),
    ], seed=1421 + i, master=[hp(34), shaper(10), rev(0.34, 0.13, 800)], duration=3300)


@group("worm_erupt", 3, -18)
def _(i, k):
    # One spout of sand out of the ground: a cough of air and a handful of grit
    return patch("", [
        thud(128 + 14 * k, 150, 0),
        L("cough", noise("pink"), env([(0, 0), (8, 1), (90, 0.4), (330, 0)]), -3, [bp(env([(0, 1500 + 150 * k), (330, 420)]), 0.7)]),
        sand("spray", 10, 520, 330, -6),
    ], seed=1431 + i, master=[hp(48), shaper(7), rev(0.2, 0.08, 360)])


@group("worm_slam", 2, -15)
def _(i, k):
    # A trunk of meat and plate flat onto sand: one dead blow with no ring, the sand jumping after it
    return patch("", [
        thud(62 + 6 * k, 360, 3),
        L("slap", noise("pink"), env([(0, 1), (85, 0)]), -2, [bp(720 + 60 * k, 0.7)]),
        L("plates", modal("wood", 0.9 + 0.08 * k, 0.4, 0.7, modes=18), None, -8),
        sand("jump", 45, 900, 300, -8),
    ], seed=1441 + i, master=[hp(32), shaper(11), rev(0.3, 0.1, 620)], duration=1500)


@group("worm_dive", 2, -18)
def _(i, k):
    # Head first back under: a heavy push and sand closing over it for a long while
    return patch("", [
        thud(92 + 8 * k, 260, 0),
        L("push", noise("brown"), env([(0, 0), (60, 1), (900, 0)], "linear"), -2, [lp(env([(0, 700), (900, 160)]))]),
        sand("close", 60, 1500, 300, -5, (1100, 5200), 0.2),
    ], seed=1451 + i, master=[hp(38), rev(0.24, 0.09, 500)])


@group("worm_slide", 2, -23)
def _(i, k):
    # Plates dragged over sand: a long scrape in waves, in and out so one runs into the next
    full = 1300
    drag = env([(0, 0), (300, 1), (950, 0.85), (full, 0)], "linear")
    return patch("", [
        L("scrape", noise("pink"), drag, -2, [bp(env([(0, 900), (600, 1500 + 120 * k), (full, 950)]), 0.8), flutter(8 + k, 8)]),
        L("belly", noise("brown"), drag, -3, [lp(210)]),
        sand("wake", 0, full, 240, -7, swell=0.3),
    ], seed=1461 + i, master=[hp(55), rev(0.18, 0.07, 340)])


@group("worm_heave", 2, -17)
def _(i, k):
    # A mouthful of wet sand brought up and out: the throat shuts, then a thick wet cough
    return patch("", gullet(90, 96 + 9 * k, 260, [(0, 5), (260, -8)], -3) + [
        L("gulp", parts("burst", env([(0, 90), (130, 90)]), (180, 700), (18, 50), chirp=5), env([(0, 0), (30, 1), (110, 0.8), (150, 0)], "linear"), -2),
        L("cough", noise("pink"), env([(0, 0), (12, 1), (220, 0)]), 0, [bp(env([(0, 1300), (220, 380)]), 0.7)], start=100),
        L("wet", parts("burst", env([(0, 260), (260, 10)]), (420, 2100), (7, 30), q=4, chirp=5), env([(0, 1), (300, 0)]), -4, start=130),
        thud(140, 120, -3, start=120),
    ], seed=1471 + i, master=[hp(60), shaper(5), rev(0.2, 0.08, 360)])


@group("worm_hiss", 2, -18)
def _(i, k):
    # A throat filling behind shut petals: breath forced past them, rising, with something wet boiling up under it
    return patch("", [
        L("hiss", noise("pink"), env([(0, 0), (240, 0.6), (820, 1), (1050, 0)], "linear"), 0,
          [bp(env([(0, 1500 + 150 * k), (820, 3400 + 200 * k), (1050, 2600)]), 0.9), flutter(27 + 2 * k, 8)]),
        L("bile", parts("burst", env([(0, 14), (850, 60), (1000, 0)]), (240, 900), (18, 60), q=4, chirp=5),
          env([(0, 0.3), (850, 1), (1050, 0)], "linear"), -5),
        L("chest", noise("brown"), env([(0, 0), (500, 1), (1050, 0)], "linear"), -7, [lp(240), flutter(13 + k, 7)]),
    ], seed=1511 + i, master=[hp(70), rev(0.2, 0.08, 420)])


@group("worm_plate", 3, -17)
def _(i, k):
    # A blade turned by a back plate: horn as thick as a fist, a dry skid off it
    return patch("", [
        L("horn", modal("hollow", 0.82 + 0.08 * k, 0.75, 0.6, modes=22), None, -1),
        thud(170 + 12 * k, 90, -5),
        L("skid", noise(), env([(0, 1), (110, 0)]), -9, [bp(env([(0, 4600 + 300 * k), (110, 2300)]), 1.2)]),
        L("tick", noise(), env([(0, 1), (9, 0)]), -8, [bp(6400, 0.7)]),
    ], seed=1481 + i, master=[hp(90), shaper(4), rev(0.16, 0.07, 280)])


@group("worm_hit", 3, -17)
def _(i, k):
    # A blade into the soft of it: a deep wet slap and a short hiss of breath
    return patch("", [
        thud(150 + 12 * k, 140, 0),
        L("slap", noise("pink"), env([(0, 1), (60, 0)]), -3, [bp(820 + 80 * k, 0.8)]),
        L("wet", parts("burst", env([(0, 260), (220, 0)]), (380, 1800), (8, 32), q=4, chirp=5), env([(0, 1), (260, 0)]), -5, start=15),
        L("hiss", noise(), env([(0, 0), (50, 1), (280, 0)]), -14, [bp(2700 + 200 * k, 0.9)], start=50),
    ], seed=1491 + i, master=[hp(58), shaper(6), rev(0.2, 0.09, 360)])


@group("worm_death", 1, -15)
def _(i, k):
    # The last roar goes up, breaks and sinks; the neck comes down, and the sand runs in over all of it
    return patch("", gullet(0, 58, 1700, [(0, 0), (350, 6), (1000, 2), (1700, -10)], 0)
                 + gullet(120, 91, 1300, [(0, 2), (400, 5), (1300, -8)], -6, id="over") + [
        L("gust", noise("pink"), env([(0, 0), (200, 1), (1100, 0.7), (1900, 0)], "linear"), -6,
          [bp(env([(0, 300), (400, 1000), (1900, 260)]), 0.8), flutter(19, 9)]),
        L("breath", noise("pink"), env([(0, 0), (300, 1), (1500, 0)], "linear"), -13, [bp(env([(0, 700), (1500, 240)]), 0.9)], start=2100),
        sand("bury", 2200, 2400, 230, -9, (1000, 5000), 0.3),
    ], seed=1501, master=[hp(34), rev(0.42, 0.18, 1300)])


# ---------------------------------------------------------------- beasts and the walking dead
def breath(id, at, ms, low, high, gain, q=1.0, shake=(28, 6), peak=0.35):
    """Air through a throat or past a wing: rises to `high` at `peak` of its time and sinks again."""
    return L(id, noise("pink"), env([(0, 0), (ms * peak, 1), (ms, 0)], "linear"), gain,
             [bp(env([(0, low), (ms * peak, high), (ms, low * 0.85)]), q), flutter(*shake)], start=at)


def recorded(id, clip, at, down, gain, ms, fx=None, skip=0, attack=12):
    """One of the game's own recorded clips at another size (see moss_boar_bellow): a synthesized throat reads as a laser
    however rough it is, and a dry knock put together from noise as a wet one. `skip` leaves out the clip's slow start;
    `ms` is how long it is heard; a blow wants an `attack` of 1."""
    return L(id, {"type": "sample", "file": f"../../OpenGLTest/assets/sfx/{clip}.wav", "pitch_semitones": down, "start_ms": skip},
             env([(0, 0), (attack, 1), (ms * 0.65, 0.85), (ms, 0)], "linear"), gain, start=at, fx=fx or [shaper(4)])


def fall(at, hz, gain):
    """A body going down: its weight and the slap of it."""
    return [thud(hz, 190, gain, f"fall{at}", at), L(f"slap{at}", noise("pink"), env([(0, 1), (45, 0)]), gain - 6, [bp(700, 0.8)], start=at)]


def ice_bits(id, at, ms, rate, gain, hz=(1600, 6500)):
    """Lumps of ice skittering: dry ticks with a short glassy edge, none of them long enough to ring."""
    return L(id, parts("burst", env([(0, rate), (ms * 0.35, rate * 0.3), (ms, 0)]), hz, (3, 16), q=5, jitter=15),
             env([(0, 1), (ms * 0.5, 0.5), (ms, 0)], "linear"), gain, start=at)


@group("yeti_roar", 2, -15)
def _(i, k):
    # A barrel of a chest under wet fur: the boar's longest squeals an octave down are a roar, its grunts the throat under it
    return patch("", [recorded("roar", f"dire_boar_hit_{3 + i}", 0, -11 + i, 0, 1900, skip=100), recorded("under", "dire_boar_death_2", 60, -13, -3, 1800, skip=120),
                      recorded("grunt", f"dire_boar_ambient_{1 + i}", 0, -10, -2, 620), breath("gust", 60, 1700, 420, 950, -10, 0.6, (26, 8)),
                      L("chest", noise("brown"), env([(0, 0), (240, 1), (1200, 0.8), (1700, 0)], "linear"), -9, [bp(150, 0.8), flutter(22, 7)])],
                 seed=1801 + i, master=[hp(60), rev(0.4, 0.14, 1200)])


@group("yeti_growl", 3, -21)
def _(i, k):
    first, second = ((1, 4), (5, 2), (2, 5))[i]
    return patch("", [recorded("grunt", f"dire_boar_ambient_{first}", 0, -11 + i, 0, 600), recorded("again", f"dire_boar_ambient_{second}", 430 + 60 * i, -13 + i, -2, 640),
                      breath("huff", 500 + 60 * i, 520, 380, 700, -13, 0.8)], seed=1806 + i, master=[hp(60), rev(0.2, 0.08, 380)])


@group("yeti_hit", 3, -17)
def _(i, k):
    return patch("", [recorded("yelp", f"dire_boar_hit_{(1, 3, 4)[i]}", 5, -7 - i, 0, 560, skip=(30, 180, 200)[i]), thud(210 + 14 * k, 90, -7), breath("huff", 80, 380, 420, 850, -14)],
                 seed=1811 + i, master=[hp(65), shaper(4), rev(0.18, 0.08, 320)])


@group("yeti_death", 2, -16)
def _(i, k):
    return patch("", [recorded("cry", f"dire_boar_death_{1 + i}", 0, -7, 0, 1150, skip=(230, 100)[i]), breath("last", 780, 620, 300, 620, -12)] + fall(1000, 150, -3) + [
        L("ground", noise("brown"), env([(0, 0), (8, 1), (420, 0)]), -7, [hp(60), lp(300, slope=24)], start=1000), ice_bits("snow", 1020, 700, 180, -13, (900, 3800))],
        seed=1816 + i, master=[hp(55), rev(0.34, 0.14, 850)])


@group("yeti_swing", 2, -20)
def _(i, k):
    return patch("", [swing("arm", 60, 420, 220, 760 + 60 * k, 0), swing("claws", 110, 300, 800, 2100, -12),
                      recorded("grunt", f"dire_boar_ambient_{3 + i}", 0, -8, -3, 420)], seed=1821 + i, master=[hp(70), rev(0.16, 0.07, 280)])


@group("yeti_slam", 2, -15)
def _(i, k):
    # Both fists into packed snow over rock: a dead blow, stone answering under it, the crust breaking and coming down
    return patch("", [recorded("snow", f"hit_snow_{1 + i}", 0, -9, 0, 620, attack=1), recorded("crust", f"hit_snow_{3 + i}", 130, -3, -5, 600), recorded("rock", f"hit_rock_{1 + i}", 0, -12, -2, 200, skip=(40, 8)[i], attack=1),
                      thud(135 + 10 * k, 240, -2), L("ground", noise("brown"), env([(0, 0), (6, 1), (380, 0)]), -4, [hp(58), lp(260, slope=24)])], seed=1826 + i, master=[shaper(6), rev(0.3, 0.12, 620)])


@group("bear_roar", 2, -15)
def _(i, k):
    # One long open-mouthed roar from a deep chest: the boar's longest cries pitched down, its grunts the rattle that starts it
    return patch("", [recorded("roar", f"dire_boar_hit_{4 - i}", 40, -8 - i, 0, 1450, [lp(3200), shaper(6)], 120, 60), recorded("body", f"dire_boar_death_{1 + i}", 0, -12, -2, 1400, [lp(1900), shaper(5)], 180, 40),
                      recorded("rattle", f"dire_boar_ambient_{4 - i}", 0, -13, -2, 700), breath("gust", 40, 1350, 380, 1050, -11, 0.6, (31, 7)),
                      L("chest", noise("brown"), env([(0, 0), (160, 1), (1000, 0.8), (1450, 0)], "linear"), -10, [bp(130, 0.8), flutter(26, 7)])],
                 seed=2801 + i, master=[hp(55), rev(0.3, 0.12, 900)])


@group("bear_growl", 3, -21)
def _(i, k):
    # A low rumble let out through the nose, then a huff
    first, second = ((3, 1), (4, 3), (1, 5))[i]
    return patch("", [recorded("rumble", f"dire_boar_ambient_{first}", 0, -14 + i, 0, 820, [lp(1700), shaper(5), flutter(23, 6)]), recorded("on", f"dire_boar_ambient_{second}", 520 + 50 * i, -15 + i, -3, 700, [lp(1500), shaper(5)]),
                      breath("huff", 860 + 60 * i, 360, 320, 820, -10, 0.8)], seed=2806 + i, master=[hp(55), rev(0.18, 0.08, 360)])


@group("bear_hit", 3, -17)
def _(i, k):
    return patch("", [recorded("bawl", f"dire_boar_hit_{(4, 1, 3)[i]}", 5, -5 - i, 0, 480, [lp(3400), shaper(5)], (200, 30, 180)[i]), thud(190 + 12 * k, 90, -6), breath("huff", 60, 320, 380, 800, -15)],
                 seed=2811 + i, master=[hp(65), rev(0.18, 0.08, 320)])


@group("bear_death", 2, -16)
def _(i, k):
    # A bawl that sinks, the breath going out of it, then the whole weight on its side
    return patch("", [recorded("bawl", f"dire_boar_death_{2 - i}", 0, -9 + i, 0, 1100, [lp(2600), shaper(5)], (100, 230)[i], 40), breath("last", 720, 640, 260, 560, -10)] + fall(1080, 120, -1) + [
        L("ground", noise("brown"), env([(0, 0), (8, 1), (460, 0)]), -5, [hp(55), lp(280, slope=24)], start=1080)], seed=2816 + i, master=[hp(52), rev(0.3, 0.12, 800)])


@group("bear_swing", 2, -20)
def _(i, k):
    return patch("", [swing("arm", 40, 340, 260, 900 + 70 * k, 0), swing("claws", 80, 240, 1000, 2600, -10),
                      recorded("grunt", f"dire_boar_ambient_{4 - i}", 0, -10, -3, 360)], seed=2821 + i, master=[hp(75), rev(0.14, 0.06, 260)])


@group("bear_slam", 2, -15)
def _(i, k):
    # Two broad paws and the weight behind them on open ground: dull and short, a little earth thrown up after it
    return patch("", [thud(120 + 9 * k, 260, 0), thud(180 + 12 * k, 120, -7, "second", 26), L("ground", noise("brown"), env([(0, 0), (6, 1), (420, 0)]), -3, [hp(55), lp(280, slope=24)]),
                      L("slap", noise("pink"), env([(0, 1), (60, 0)]), -9, [bp(650, 0.7)]), L("earth", parts("burst", env([(0, 260), (380, 40), (620, 0)]), (500, 2600), (4, 16), q=2, jitter=15), env([(0, 0.6), (120, 1), (620, 0)], "linear"), -13, start=60),
                      recorded("grunt", f"dire_boar_ambient_{2 + i}", 0, -12, -7, 420)], seed=2826 + i, master=[hp(48), shaper(5), rev(0.24, 0.1, 520)])


@group("frost_boulder_burst", 3, -16)
def _(i, k):
    # A lump of ice as big as a man: one dull crack, then the pieces, each landing on its own
    r = random.Random(1830 + i)
    layers = [thud(180 + 14 * k, 160, 1), L("crack", noise(), env([(0, 1), (30, 0)]), -1, [bp(1900 + 200 * k, 0.6)]),
              L("split", noise("crackle", env([(0, 4200), (180, 300)])), env([(0, 1), (220, 0)]), -4, [bp(2600, 0.6)]),
              ice_bits("grit", 0, 620, 420, -7)]
    times = shard_times(r, 12, 180, [(230, 7, 70, -5), (420, 5, 90, -10)])
    for n in range(4):
        body = scattered(r, 9, 700 * (1 + 0.35 * n), 6500, (8, 24), 1700 + 500 * n, 3)
        layers.append(hits(f"lump{n}", noise(), times[n::4], 1, env([(0, 1), (3, 0.4), (10, 0)]), [hp(500), lp(8000), ringing(body, 0.8)], pan=round(-0.4 + 0.27 * n, 2)))
    return patch("", layers, seed=1831 + i, master=[shaper(6), rev(0.18, 0.07, 280)])


@group("frost_stalker_snarl", 3, -18)
def _(i, k):
    # A big cat: the boar's squeal with its weight taken out and air hissed over the teeth
    return patch("", [recorded("snarl", f"dire_boar_hit_{(2, 3, 2)[i]}", 0, (-2, -1, -4)[i], 0, 800, [hp(260), shaper(7), flutter(34, 7)], (300, 180, 300)[i]), recorded("throat", f"dire_boar_ambient_{(2, 5, 2)[i]}", 0, (-4, -4, -6)[i], -3, 420, [hp(200), shaper(6)]),
                      breath("teeth", 40, 760, 1500, 3200, -13, 0.7, (48, 10), 0.3)], seed=1841 + i, master=[hp(140), rev(0.18, 0.08, 320)])


@group("frost_stalker_growl", 3, -23)
def _(i, k):
    a, b = ((2, 1), (5, 4), (1, 5))[i]
    return patch("", [recorded("purr", f"dire_boar_ambient_{a}", 0, -7 + i, 0, 520, [hp(120), flutter(27, 9)]), recorded("on", f"dire_boar_ambient_{b}", 340 + 30 * i, -8 + i, -2, 560, [hp(120), flutter(25, 9)]),
                      breath("air", 0, 900, 700, 1300, -15, 0.7, (30, 9), 0.5)], seed=1846 + i, master=[hp(100), rev(0.16, 0.07, 280)])


@group("frost_stalker_hit", 3, -17)
def _(i, k):
    # The snarl cut short by the blow
    return patch("", [recorded("yowl", f"dire_boar_hit_{(2, 3, 2)[i]}", 0, (0, 1, -1.5)[i], 0, 440, [hp(260), shaper(7), flutter(34, 7)], (300, 180, 300)[i]), recorded("throat", f"dire_boar_ambient_{(2, 5, 2)[i]}", 0, -2 - i, -3, 300, [hp(200), shaper(6)]),
                      thud(280 + 20 * k, 70, -8), breath("spit", 60, 300, 1800, 3400, -14, 0.7, (48, 10), 0.3)], seed=1851 + i, master=[hp(140), rev(0.16, 0.07, 260)])


@group("frost_stalker_death", 2, -17)
def _(i, k):
    return patch("", [recorded("yowl", f"dire_boar_death_{1 + i}", 0, 2 - i, 0, 900, [hp(200), shaper(5)], (250, 120)[i]), breath("last", 640, 480, 420, 850, -14)] + fall(760, 220, -6),
                 seed=1856 + i, master=[hp(90), rev(0.2, 0.09, 380)])


# Ice that sings: air through narrow gaps that keep no ratio, each coming and going by itself. No struck glass in it, which is a chime
COLD = [(610, 14, -2), (930, 18, 0), (1430, 20, -3), (2270, 22, -6), (3650, 20, -11)]


@group("frost_wisp_hum", 1, -24)
def _(i, k):
    p = patch("", [L(f"gap{n}", noise("pink"), None, gain + 8, [bp({"random": {"rate_hz": 0.5 + 0.15 * n, "depth": hz * 0.012}, "base": hz}, q), flutter(1.1 + 0.5 * n, 5)], pan=pan)
                   for n, ((hz, q, gain), pan) in enumerate(zip(COLD, (0, -0.3, 0.35, -0.5, 0.5)))]
              + [L("air", noise(), None, -20, [bp(5200, 0.7), flutter(3, 6)]), L("frost", parts("click", 9, (3200, 8200), (1, 4), jitter=16), None, -17)],
              seed=1861, master=[rev(0.3, 0.12, 700)], duration=6000)
    p["master"]["loop"] = True
    return p


@group("frost_wisp_cast", 3, -19)
def _(i, k):
    # Cold let go: a sharp breath, frost cracking along it, ice grains flying off after the bolt
    return patch("", [breath("spit", 0, 420, 900, 3400 + 250 * k, 0, 1.0, (44, 7), 0.16), L("crackle", noise("crackle", env([(0, 3800), (260, 260)])), env([(0, 1), (300, 0)]), -6, [bp(3600, 0.7)]),
                      thud(420, 50, -6), ice_bits("grains", 30, 420, 380, -5, (2200, 7600))], seed=1866 + i, master=[hp(180), rev(0.22, 0.1, 420)])


@group("frost_wisp_hit", 3, -18)
def _(i, k):
    # Thin ice struck: it cracks through and a few flakes drop
    r = random.Random(1870 + i)
    body = scattered(r, 14, 1500, 9500, (10, 30), 3300 + 300 * k, 3)
    return patch("", [hits("crack", noise(), [(0, 0), (22 + 5 * i, -3)], 1, env([(0, 1), (3, 0.5), (12, 0.15), (40, 0)]), [hp(1200), lp(10500), ringing(body, 0.85)]),
                      hits("flakes", noise(), shard_times(r, 9, 170, [(190, 4, 60, -9)]), -1, env([(0, 1), (1.5, 0.35), (5, 0)]), [hp(1800), lp(10500), ringing(body, 0.8)]),
                      breath("gasp", 10, 340, 1300, 2300, -14, 1.2)], seed=1871 + i, master=[hp(220), shaper(4), rev(0.16, 0.05, 240)])


@group("frost_wisp_death", 2, -17)
def _(i, k):
    r = random.Random(1876 + i)
    body, low = scattered(r, 16, 1200, 9000, (12, 34), 2900, 3), scattered(r, 9, 700, 5200, (10, 26), 1700, 3)
    return patch("", [hits("crack", noise(), [(0, 0), (31, -1), (70, -4)], 1, env([(0, 1), (3, 0.5), (14, 0.18), (60, 0)]), [hp(900), lp(10500), ringing(body, 0.85)]),
                      hits("shards", noise(), shard_times(r, 16, 220, [(260, 9, 90, -6), (480, 6, 90, -11)]), 0, env([(0, 1), (2, 0.4), (7, 0)]), [hp(1100), lp(10000), ringing(body, 0.8)]),
                      hits("lumps", noise(), shard_times(r, 5, 260, [(330, 3, 90, -8)]), 0, env([(0, 1), (3, 0.4), (9, 0)]), [hp(500), lp(7000), ringing(low, 0.8)]),
                      breath("sigh", 30, 1000, 700, 1500, -14, 1.2, (18, 7), 0.12)], seed=1877 + i, master=[hp(200), shaper(4), rev(0.24, 0.08, 420)])


@group("vulture_croak", 3, -21)
def _(i, k):
    # A vulture has no song: a bald throat that grunts and hisses. A crow's caw a fifth down is that grunt
    layers, at = [], 0
    for n in range((2, 3, 1)[i]):
        layers += [recorded(f"croak{n}", "crow_caw_1", at, -5 - n + 0.5 * k, -2 * n, 400, [lp(4200), shaper(4)], 95), breath(f"hiss{n}", at, 420, 1500, 2900, -12 - 2 * n, 0.7, (44, 9), 0.2)]
        at += 500 - 40 * n
    return patch("", layers, seed=1881 + i, master=[hp(180), rev(0.2, 0.09, 420)])


@group("vulture_screech", 2, -18)
def _(i, k):
    return patch("", [recorded("screech", f"crow_death_{2 - i}", 0, -3 - i, 0, 720, [hp(400), shaper(9), flutter(52, 7)]), breath("rasp", 0, 700, 1900, 3300, -13, 0.8, (52, 11), 0.2)],
                 seed=1886 + i, master=[hp(260), rev(0.3, 0.12, 700)])


@group("vulture_hit", 3, -18)
def _(i, k):
    return patch("", [recorded("squawk", ("crow_hit_1", "crow_caw_1", "crow_hit_1")[i], 0, (-5, -4, -8)[i], 0, 380, [hp(260), shaper(6)], (0, 45, 0)[i]), thud(330, 50, -10), dry_leaves("feathers", 20, 260, 420, -12, (900, 4200))],
                 seed=1891 + i, master=[hp(180), rev(0.14, 0.06, 220)])


@group("vulture_death", 2, -18)
def _(i, k):
    return patch("", [recorded("squawk", f"crow_death_{1 + i}", 0, -6 - i, 0, 950, [hp(220), shaper(5)]), dry_leaves("feathers", 200, 900, 300, -12, (900, 4200))] + fall(900, 260, -6), seed=1896 + i, master=[hp(140), rev(0.2, 0.09, 420)])


# ---------------------------------------------------------------- ostrich
# The cock booms with his beak shut and his neck blown up: "boo, boo, booo-hoo", round and hollow, nearly all of it under 500 Hz. Its
# second and third harmonics are kept up, or small speakers play nothing. Frightened or hurt it has no boom, only a hiss and a
# guttural bark, the crow's throat an octave down
GULAR = [(190, 1.4, 4), (380, 1.8, 0), (640, 2.4, -7), (1300, 3, -20)]


def boom(at, hz, ms, gain, sag=-3):
    return voice(f"boom{at}", hz, ms, [(0, -4), (ms * 0.2, 0), (ms * 0.7, 0), (ms, sag)], GULAR, 0, gain, start=at, rough=0.03, breath=-15, tilt=1100, drive=7)


@group("ostrich_ambient", 3, -21)
def _(i, k):
    # Two or three short booms and the long one that falls away; the third clip is only the hiss of an uneasy bird
    if i == 2:
        return patch("", [breath("hiss", 0, 620, 1300, 3400, 0, 0.7, (38, 6), 0.25), recorded("throat", "crow_caw_1", 60, -13, -7, 480, [lp(1500), shaper(4)], 60)],
                     seed=2403, master=[hp(110), rev(0.2, 0.08, 320)])
    layers, at = [], 0
    for n in range(2 + i):
        layers += boom(at, 122 + 7 * i + 3 * n, 250, -3)
        at += 390
    return patch("", layers + boom(at, 118 + 7 * i, 980, 0, -6), seed=2401 + i, master=[hp(60), rev(0.34, 0.12, 620)])


@group("ostrich_hit", 3, -17)
def _(i, k):
    return patch("", [recorded("bark", ("crow_hit_1", "crow_caw_1", "crow_hit_1")[i], 0, (-12, -11, -14)[i], 0, 420, [lp(2600), shaper(7)], (0, 45, 20)[i]),
                      breath("hiss", 60, 380, 1400, 3200, -9, 0.7, (40, 8), 0.2), thud(240, 80, -7), dry_leaves("feathers", 20, 260, 380, -13, (800, 3600))],
                 seed=2411 + i, master=[hp(90), rev(0.14, 0.06, 240)])


@group("ostrich_death", 2, -17)
def _(i, k):
    # A last bark that runs out into a hollow, sinking boom, and the big body going down in its feathers
    return patch("", [recorded("bark", f"crow_death_{1 + i}", 0, -12 - i, 0, 900, [lp(2400), shaper(6)])] + boom(560, 128 - 6 * i, 900, -4, -9)
                 + [breath("hiss", 420, 900, 900, 2600, -11, 0.7, (30, 8), 0.2), dry_leaves("feathers", 900, 900, 320, -12, (800, 3600))]
                 + fall(1250, 190, -3), seed=2421 + i, master=[hp(60), rev(0.2, 0.09, 420)])


@group("scarab_click", 3, -23)
def _(i, k):
    # Jaws and leg joints ticking, in uneven runs: a knuckle of bone at the size of a beetle's leg
    r, at, ticks = random.Random(1901 + i), 0, []
    for run in range(2 + i % 2):
        for n in range(3 + r.randrange(3)):
            ticks.append(recorded(f"tick{len(ticks)}", f"skeleton_hit_{(1, 6, 7)[r.randrange(3)]}", round(at), 5 + 3 * r.random(), -7 * r.random(), 60, [hp(500)], 6, 1))
            at += 60 + 40 * r.random()
        at += 170 + 120 * r.random()
    return patch("", ticks, seed=1902 + i, master=[hp(300), rev(0.16, 0.06, 240)])


@group("scarab_brace", 2, -20)
def _(i, k):
    # Before the charge: feet raking sand, the wing cases rattled against each other, harder and harder
    return patch("", [recorded("feet", f"hit_sand_{1 + 2 * i}", 0, -2, -5, 450), recorded("feet2", "hit_sand_2", 420, -1, -4, 420),
                      recorded("cases", f"skeleton_rattle_{1 + i}", 0, 5, -5, 480, [hp(420)]), recorded("cases2", f"skeleton_rattle_{4 - i}", 400, 7, 0, 560, [hp(420)], 55)],
                 seed=1906 + i, master=[hp(180), rev(0.18, 0.07, 300)])


@group("scarab_snap", 2, -18)
def _(i, k):
    return patch("", [recorded("jaws", f"skeleton_hit_{(1, 7)[i]}", 0, 1, 0, 200, [hp(200)], 5, 1), recorded("horn", f"hit_wood_{1 + i}", 0, 6, -3, 160, [hp(240)], (56, 45)[i], 1),
                      recorded("second", "skeleton_hit_6", 46 + 8 * i, 5, -5, 160, [hp(300)], 6, 1)], seed=1911 + i, master=[hp(220), rev(0.14, 0.06, 220)])


@group("scarab_hit", 4, -17)
def _(i, k):
    # A blow on the shell: horn as thick as a thumb, a hard dry knock, the plates and legs clattering after it
    return patch("", [recorded("shell", f"hit_wood_{1 + i % 3}", 0, 3 + k, 0, 220, [hp(200)], (56, 45, 52, 56)[i], 1), recorded("plates", f"skeleton_hit_{(1, 6, 7, 2)[i]}", 4, 2 + k, -2, 260, [hp(260)], 5, 1),
                      recorded("stone", f"hit_rock_{1 + i % 2}", 0, 3, -6, 90, [hp(300)], (42, 9)[i % 2], 1)], seed=1916 + i, master=[hp(200), rev(0.14, 0.06, 220)])


@group("scarab_death", 2, -16)
def _(i, k):
    # The shell splits, the legs fold up one after another, and it rolls onto its back
    return patch("", [recorded("split", f"hit_wood_{1 + i}", 0, 0, 0, 260, [hp(150)], (56, 45)[i], 1), recorded("crack", f"skeleton_hit_{(2, 3)[i]}", 0, 0, -1, 460, [hp(200)], (5, 18)[i], 1), recorded("legs", f"skeleton_death_{(1, 3)[i]}", 180, 3, -2, 780, [hp(300)], 6),
                      recorded("back", "hit_wood_3", 760, -3, -5, 280, skip=52, attack=1), recorded("sand", "hit_sand_3", 760, -2, -9, 440)], seed=1921 + i, master=[hp(120), shaper(10), rev(0.2, 0.08, 380)])


@group("raptor_screech", 3, -17)
def _(i, k):
    # An eagle as big as a cart, heard across the clouds: the crow's long cries drawn out, one an octave under the other
    return patch("", [recorded("scream", f"crow_death_{(2, 1, 2)[i]}", 0, (-5, -4, -7)[i], 0, 1050, [hp(320), shaper(6)]), recorded("under", f"crow_death_{(1, 2, 1)[i]}", 30, -11 + i, -5, 1200, [lp(2600), shaper(6)]),
                      breath("rasp", 0, 900, 1800, 2900, -15, 0.7, (50, 9), 0.2)], seed=1931 + i, master=[hp(200), rev(0.5, 0.18, 1500)])


@group("raptor_gust", 2, -17)
def _(i, k):
    # Both wings thrown forward: the clap of the feathers, then a wall of air
    return patch("", [L("clap", noise("pink"), env([(0, 0), (8, 1), (150, 0)]), 0, [bp(480 + 40 * k, 0.6)]), thud(190, 160, -2),
                      breath("wall", 20, 1050, 340, 1500 + 120 * k, 1, 0.7, (22, 7), 0.22), breath("whistle", 60, 820, 1500, 3200, -12, 1.4, (30, 8), 0.25),
                      L("push", noise("brown"), env([(0, 0), (120, 1), (900, 0)], "linear"), -3, [hp(70), lp(320, slope=24), flutter(12, 5)])], seed=1936 + i, master=[hp(60), rev(0.3, 0.1, 700)])


@group("raptor_feathers", 3, -19)
def _(i, k):
    # Quills let fly: the wing flicked and several shafts gone past one behind the other (the bow's gust, thinner)
    r = random.Random(1941 + i)
    layers = [dry_leaves("vanes", 0, 260, 520, -8, (1300, 5200)), swing("wing", 0, 300, 420, 1100, -2, 0.8)]
    for n in range(4):
        ms = 300 + 50 * r.random()
        layers.append(swing(f"quill{n}", 40 + 62 * n + 20 * r.random(), ms, 700, 1700 + 500 * r.random(), -1.5 * n, 2.1))
    return patch("", layers, seed=1942 + i, master=[hp(180), rev(0.18, 0.07, 300)])


@group("raptor_hit", 3, -17)
def _(i, k):
    return patch("", [recorded("cry", ("crow_caw_1", "crow_hit_1", "crow_caw_1")[i], 0, (-7, -9, -5)[i], 0, 460, [hp(200), shaper(6)], (40, 0, 40)[i]), thud(260 + 18 * k, 80, -7), dry_leaves("feathers", 0, 360, 420, -12, (900, 4600))],
                 seed=1946 + i, master=[hp(130), rev(0.2, 0.08, 380)])


@group("raptor_death", 2, -16)
def _(i, k):
    return patch("", [recorded("cry", f"crow_death_{1 + i}", 0, -8, 0, 1300, [hp(200), shaper(6)]), recorded("sink", f"crow_death_{2 - i}", 620, -13, -4, 1300, [lp(2600), shaper(5)]),
                      dry_leaves("feathers", 300, 1500, 280, -13, (900, 4600)), breath("wings", 800, 700, 320, 800, -10)], seed=1951 + i, master=[hp(110), rev(0.5, 0.18, 1500)])


@group("boulder_burst", 3, -16)
def _(i, k):
    # A rock dropped from the clouds breaking up on the island: no ring, all weight and rubble
    return patch("", [thud(150 + 12 * k, 220, 2), L("crack", modal("stone", 0.66 + 0.05 * k, 0.95, 0.25, modes=36), gain=-1), L("snap", noise(), env([(0, 1), (28, 0)]), -3, [bp(2100 + 200 * k, 0.6)]),
                      L("rubble", parts("burst", env([(0, 620), (160, 190), (760, 0)]), (420, 3400), (5, 30), q=3), env([(0, 1), (320, 0.5), (800, 0)], "linear"), -3),
                      L("stones", modal("stone", 0.34 + 0.05 * k, 0.8, 0.5, modes=18), gain=-9, start=230 + 40 * i), L("ground", noise("brown"), env([(0, 0), (6, 1), (320, 0)]), -2, [hp(60), lp(260, slope=24)])],
                 seed=1956 + i, master=[shaper(8), rev(0.26, 0.1, 520)])


@group("mummy_groan", 3, -21)
def _(i, k):
    # Wrapped jaws and lungs of dust: a boar's grunt drawn out into a long hollow rattle, the wraps straining, and dry breath
    first, second = ((1, 4), (2, 5), (4, 1))[i]
    drawn = lambda id, clip, at, down, gain: recorded(id, f"dire_boar_ambient_{clip}", at, down, gain, 900, [hp(130), lp(2200), shaper(4)])
    return patch("", [drawn("groan", first, 120, -13 + i, 0), drawn("on", second, 640, -14 + i, -2), creak("wraps", 0, 700, -8, 22, 60, (380, 1600)), SAND_BED("dust", 0, 1300, -9, (900, 4600))],
                 seed=1961 + i, master=[hp(90), rev(0.34, 0.13, 800)])


@group("mummy_swing", 3, -20)
def _(i, k):
    return patch("", [recorded("effort", f"dire_boar_ambient_{(1, 4, 2)[i]}", 0, -12 + i, 0, 420, [hp(140), lp(1900), shaper(4)]), swing("arm", 80, 340, 320, 850 + 80 * k, -4), dry_leaves("wraps", 40, 340, 300, -9, (900, 3600))],
                 seed=1966 + i, master=[hp(100), rev(0.24, 0.09, 480)])


@group("mummy_rise", 2, -18)
def _(i, k):
    # Out of the sand or the sarcophagus: dust running off, wraps straining, and a long groan as it stands
    return patch("", [SAND_BED("dust", 0, 1400, -2, (900, 4600)), creak("wraps", 0, 700, -7, 22, 60, (380, 1600)), recorded("groan", f"dire_boar_ambient_{1 + i}", 500, -17, 0, 900, [hp(130), lp(1500), shaper(4)]),
                      recorded("on", f"dire_boar_ambient_{4 + i}", 1000, -15, -2, 760, [hp(130), lp(1500), shaper(4)])], seed=1971 + i, master=[hp(90), rev(0.34, 0.13, 800)])


@group("mummy_hit", 3, -17)
def _(i, k):
    # A blade into layers of old linen: dry bone breaking under it, dust, a hollow grunt
    return patch("", [recorded("bone", f"skeleton_hit_{(2, 5, 3)[i]}", 0, -5 + k, 0, 380, [hp(120)], (5, 7, 18)[i], 1), recorded("linen", f"hit_grass_{1 + i}", 0, -4, -4, 240, attack=1), recorded("dust", f"hit_sand_{1 + i}", 30, -1, -9, 400),
                      recorded("grunt", f"dire_boar_ambient_{(1, 4, 5)[i]}", 20, -12, -2, 380, [hp(140), lp(2000)])], seed=1976 + i, master=[hp(110), shaper(8), rev(0.22, 0.08, 420)])


@group("mummy_death", 2, -16)
def _(i, k):
    return patch("", [recorded("groan", f"dire_boar_ambient_{4 + i}", 0, -16, 0, 760, [hp(130), lp(1600), shaper(4)]), recorded("last", "dire_boar_ambient_2", 520, -20, -3, 900, [hp(130), lp(1300), shaper(4)]),
                      splinter("bones", 700, 520, 130, -2, (500, 3200)), SAND_BED("dust", 640, 1100, 0, (900, 4600)), thud(220, 140, -5, "fall", 820)], seed=1981 + i, master=[hp(90), rev(0.34, 0.13, 800)])


@group("jelly_pulse", 3, -25)
def _(i, k):
    # A bell as wide as a room drawing shut: water pushed out in one soft gulp, all of it low and round
    return patch("", [L("push", noise("pink"), env([(0, 0), (170, 1), (560, 0)], "linear"), 0, [bp(env([(0, 260), (180, 620 + 60 * k), (560, 240)]), 1.0), flutter(20, 5)]),
                      L("gulp", parts("bubble", env([(0, 10), (170, 46), (420, 0)]), (190, 620), (30, 80), chirp=5, jitter=9), env([(0, 0.4), (170, 1), (460, 0)], "linear"), -5, start=30),
                      L("film", parts("bubble", env([(0, 60), (200, 200), (520, 0)]), (900, 2600), (5, 20), chirp=5, jitter=14), env([(0, 0.3), (200, 1), (540, 0)], "linear"), -13)],
                 seed=1986 + i, master=[hp(110), rev(0.34, 0.14, 700)])


@group("jelly_hit", 3, -19)
def _(i, k):
    # Struck jelly: a slap that sinks in and wobbles back
    return patch("", [L("slap", noise("pink"), env([(0, 0), (4, 1), (90, 0)]), 0, [bp(720 + 70 * k, 0.7)]), thud(240 + 15 * k, 110, -1),
                      L("wobble", noise("pink"), env([(0, 0), (60, 1), (420, 0)]), -4, [bp(env([(0, 900), (420, 330)]), 1.3), {"type": "gain", "db": {"lfo": {"hz": 11, "depth": 7}, "base": -4}}]),
                      L("wet", parts("bubble", env([(0, 260), (260, 0)]), (380, 1700), (8, 30), chirp=5, jitter=12), env([(0, 1), (300, 0)], "linear"), -6)], seed=1991 + i, master=[hp(100), rev(0.2, 0.08, 380)])


@group("jelly_death", 2, -18)
def _(i, k):
    # The bell gives way and runs out: one slack wet collapse after another, with no edge to them
    return patch("", [recorded("sag", f"squish_{1 + i}", 0, -9, 0, 700, [lp(3200)], 25), recorded("fold", f"squish_{4 + i}", 260, -7, -3, 600, [lp(3600)], 25), recorded("out", f"squish_{6 + i}", 600, -5, -7, 520, [lp(4200)], 30),
                      L("run", parts("bubble", env([(0, 200), (500, 140), (1150, 0)]), (260, 1500), (10, 44), chirp=2, jitter=13), env([(0, 0.5), (300, 1), (1200, 0)], "linear"), -8)], seed=1996 + i, master=[hp(90), rev(0.32, 0.13, 700)])


# ---------------------------------------------------------------- the grappling hook
@group("grapple_throw", 2, -21)
def _(i, k):
    # Swung once and let go: the hook's weight past the ear, then rope slapping off its coil, loop after loop
    layers, at = [swing("hook", 0, 330, 380, 1050 + 90 * k, 0, 1.0), rustle("rope", 140, 620, -4, 1500)], 170
    for n in range(8):
        layers.append(L(f"loop{n}", noise("pink"), env([(0, 0), (8, 1), (48, 0)]), -3 - 1.1 * n, [bp(900 + 110 * (n % 3), 0.8)], start=round(at)))
        at += 46 + 7 * n
    return patch("", layers, seed=2001 + i, master=[hp(130), rev(0.16, 0.06, 260)])


@group("grapple_bite", 3, -18)
def _(i, k):
    # Iron claws into whatever was there: a hard clank with an edge on it, the claws scraping as they seat
    return patch("", [L("claws", modal("metal", 0.36 + 0.04 * k, 0.95, 0.82, modes=36), gain=0), modes("iron", IRON, -2, tune=1.3 + 0.07 * k), click(4600 + 300 * k, 6, -3), thud(290, 60, -8),
                      rub("seat", 30, 190, 420, -5, 1.4, 5200, (0.05, 0.4)), modes("second", IRON, -10, start=62 + 9 * i, tune=1.5)], seed=2006 + i, master=[hp(180), shaper(5), rev(0.18, 0.07, 280)])


@group("grapple_reel", 1, -23)
def _(i, k):
    # Rope hauled in over a wooden block: the pawl ticking over, the rope creaking between
    p = patch("", [L("pawl", parts("click", 13, (1500, 4200), (2, 6), reg=0.93, jitter=5, spread=0.2), None, 0, [{"type": "resonator", "material": "wood", "size": 0.16, "damping": 0.7, "mix": 0.5}]),
                   L("strain", parts("burst", {"random": {"rate_hz": 4, "depth": 22}, "base": 52}, (400, 1700), (4, 14), q=1.6, reg=0.6, jitter=9), None, 2),
                   L("rope", noise("pink"), None, -9, [bp(1500, 0.7), {"type": "gain", "db": {"lfo": {"hz": 4, "depth": 6}, "base": -2}}])], seed=2011, master=[hp(220), rev(0.1, 0.04, 160)], duration=3000)
    p["master"]["loop"] = True
    return p


@group("rope_creak", 3, -24)
def _(i, k):
    return patch("", [creak("strands", 0, 780 + 60 * i, 0, 17 + i, 42 + 4 * i, (260, 1100)), creak("twist", 180, 440, -5, 48, 20, (600, 1900)),
                      L("rub", noise("pink"), env([(0, 0), (250, 1), (760, 0)], "linear"), -13, [bp(1190 + 60 * k, 0.8), flutter(18, 8)])], seed=2018 + 7 * i, master=[shaper(3), rev(0.12, 0.06, 220)])


# ---------------------------------------------------------------- crates
@group("crate_pry", 3, -17)
def _(i, k):
    # A lid levered off: nails squealing out of dry pine in two pulls, boards splitting, the lid clattering down
    nail = lambda at, ms, gain: L(f"nail{at}", {"type": "friction", "rate_hz": env([(0, 210 + 20 * k), (ms, 480)], "linear"), "roughness": 0.45, "grain_ms": [0.2, 1.2], "cascade": 0.4, "gain_jitter_db": 9},
                                  env([(0, 0), (20, 1), (ms, 0)], "linear"), gain, [hp(500), {"type": "resonator", "material": "wood", "size": 0.3, "damping": 0.7, "mix": 0.6}, lp(4200)], start=at)
    drop = 330 + 30 * i
    return patch("", [nail(0, 130, -4), nail(140 + 10 * i, 110, -6), creak("lever", 0, 260, -2, 40, 95, (300, 1200)), splinter("boards", 210, 190, 210, 0, (600, 4000)),
                      L("crack", modal("wood", 0.5 + 0.05 * k, 0.95, 0.35, modes=30), gain=-1, start=215), thud(240, 90, -2, "give", 215),
                      L("lid", modal("wood", 0.62 + 0.04 * k, 0.7, 0.55, modes=22), gain=-5, start=drop), thud(220, 90, -5, "lidthud", drop), L("lid2", modal("wood", 0.55, 0.6, 0.6, modes=18), gain=-12, start=drop + 85)],
                 seed=2021 + i, master=[hp(100), shaper(4), rev(0.18, 0.07, 300)])


@group("crate_lid", 2, -21)
def _(i, k):
    # The loose lid slid aside, or back on
    return patch("", [rub("slide", 0, 260, 170, -4, 0.9, 2400), creak("board", 0, 250, 0, 45, 80, (260, 1100)), L("knock", modal("wood", 0.55 + 0.05 * k, 0.65, 0.55, modes=20), gain=0, start=235),
                      thud(230, 80, -4, "rest", 235)], seed=2026 + i, master=[hp(110), shaper(3), rev(0.16, 0.06, 240)])


# ---------------------------------------------------------------- the pyramid's traps
@group("trap_click", 2, -20)
def _(i, k):
    # A slab gives a finger's width under the foot, stone on stone, and something behind the wall lets go
    return patch("", [rub("sink", 0, 210, 330, 0, 0.8, 2800), recorded("seat", f"hit_rock_{1 + i}", 180, -3, 0, 130, skip=(42, 9)[i], attack=1), L("grit", parts("burst", env([(0, 260), (330, 0)]), (900, 4200), (2, 12), q=2), env([(0, 1), (360, 0)], "linear"), -8),
                      recorded("catch", f"hit_rock_{2 - i}", 300 + 15 * i, 6, -4, 80, [hp(500)], (9, 42)[i], 1)], seed=2031 + i, master=[hp(140), rev(0.3, 0.1, 520)])


@group("trap_dart", 3, -20)
def _(i, k):
    # Breath down a stone pipe and a reed gone past
    return patch("", [recorded("reed", f"swoosh_{1 + i}", 20, 4 + k, 0, 200, [hp(400)], 30), L("pipe", noise("pink"), env([(0, 0), (12, 1), (130, 0)]), -3, [bp(820 + 60 * k, 1.2)]),
                      L("air", noise(), env([(0, 0), (90, 1), (300, 0)], "linear"), -20, [hp(3000), lp(9000)])], seed=2036 + i, master=[hp(200), rev(0.3, 0.1, 500)])


@group("trap_plate", 2, -19)
def _(i, k):
    # The spikes' tile sinking under a foot: a thick plate grinding down between its neighbors, slower and slower, until it
    # drops onto its catch with a dull click. All stone: loose bronze points shivering in their holes, as it was, rang like glass
    seat = 340 + 25 * i
    return patch("", [rub("sink", 0, seat + 40, 210, 1, 0.55, 1500, (0.5, 2.6)), L("weight", noise("brown"), env([(0, 0), (60, 1), (seat, 0.7), (seat + 60, 0)], "linear"), -7, [bp(170, 0.8), flutter(21, 8)]),
                      recorded("seat", f"hit_rock_{1 + i}", seat, -8, 0, 150, [lp(1500)], (42, 9)[i], 1), thud(165 + 10 * k, 110, -1, "drop", seat),
                      L("catch", noise("pink"), env([(0, 1), (16, 0)]), -3, [bp(720 + 60 * k, 1.0)], start=seat + 95)],
                 seed=2041 + i, master=[hp(70), lp(2600), rev(0.28, 0.09, 420)])


@group("trap_spikes", 3, -17)
def _(i, k):
    # Out all at once: thick iron dragged up through stone, stopped dead by its collar. The iron is a few low partials gone in
    # a few hundredths of a second; anything that rings, or any partial over 2 kHz, turns it into glass
    stop = 105 + 8 * i
    iron = [{"hz": round(hz * (1 + 0.05 * k)), "gain_db": db, "decay_ms": ms} for hz, db, ms in
            ((236, -2, 60), (391, 0, 52), (583, -1, 44), (847, -3, 36), (1190, -6, 28), (1630, -10, 20))]
    return patch("", [rub("stone", 0, stop + 30, 420, 1, 0.95, 4200, (0.15, 1.0)),
                      L("iron", {"type": "friction", "rate_hz": 620, "roughness": 1, "grain_ms": [0.2, 1.0], "cascade": 0.6, "gain_jitter_db": 12},
                        env([(0, 0.3), (stop, 1), (stop + 25, 0)], "linear"), 0, [ringing(iron, 0.7), lp(4200)]),
                      L("collar", noise("pink"), env([(0, 1), (14, 0)]), 3, [ringing(iron, 0.8), lp(2600)], start=stop),
                      recorded("block", f"hit_rock_{1 + i % 2}", stop, -7 - i, 1, 170, [lp(1700)], (42, 9)[i % 2], 1),
                      thud(140 + 10 * k, 170, 1, "stop", stop), rub("settle", stop + 60, 230, 150, -9, 0.55, 1500, (0.5, 2.2))],
                 seed=2046 + i, master=[shaper(5), hp(60), lp(4200), rev(0.3, 0.1, 520)])


@group("trap_crumble", 2, -19)
def _(i, k):
    # The floor deciding: a crack runs through it, grit trickles, small pieces drop into the dark
    return patch("", [splinter("run", 0, 420, 110, 0, (600, 3400)), L("crack", modal("stone", 0.5 + 0.05 * k, 0.9, 0.45, modes=28), gain=-3), rub("shift", 80, 620, 130, -2, 0.75, 2200, (0.3, 1.6)),
                      L("grit", parts("burst", env([(0, 60), (500, 380), (850, 0)]), (900, 4400), (2, 13), q=2), env([(0, 0.2), (500, 1), (880, 0)], "linear"), -6)], seed=2051 + i, master=[hp(100), shaper(4), rev(0.32, 0.11, 620)])


@group("trap_floor_fall", 2, -16)
def _(i, k):
    # It goes: the slabs slide off their ledge, knock against each other on the way down and land a good way below
    layers = [rub("slide", 0, 420, 120, 0, 0.7, 2000, (0.4, 2.2)), L("rubble", parts("burst", env([(0, 120), (260, 520), (520, 200), (1200, 0)]), (420, 3000), (6, 32), q=3), env([(0, 0.3), (260, 1), (700, 0.5), (1250, 0)], "linear"), -1),
              breath("dust", 200, 1100, 300, 600, -12)]
    for n, at in enumerate((170, 330 + 30 * i, 560, 740 + 20 * i)):
        layers += [L(f"slab{n}", modal("stone", 0.5 + 0.1 * (n % 3), 0.65, 0.5, modes=26), gain=-5 - 1.2 * n, start=at), thud(160 + 20 * (n % 2), 150, -7 - n, f"land{n}", at)]
    return patch("", layers, seed=2056 + i, master=[hp(70), shaper(6), rev(0.42, 0.13, 950)])


@group("trap_sand", 2, -19)
def _(i, k):
    # A slot in the ceiling grinds open and sand comes down on sand; laid end to end for as long as it pours
    pour = env([(0, 0), (350, 1), (1300, 1), (1800, 0)], "linear")
    return patch("", [L("grains", parts("burst", 1500, (1100, 5600), (1, 7), q=1.4, jitter=14), pour, 0), L("weight", noise("brown"), pour, -7, [hp(110), lp(520, slope=24), flutter(11, 4)]),
                      L("sheet", noise("pink"), pour, -9, [bp(1500 + 100 * k, 0.5), flutter(24, 4)]), rub("slot", 0, 520, 130, -5, 0.75, 2000)], seed=2061 + i, master=[hp(90), rev(0.34, 0.1, 620)])


@group("trap_boulder_loose", 1, -16)
def _(i, k):
    # Its chock breaks and the first half turn is the slowest
    return patch("", [L("chock", modal("wood", 0.6, 0.95, 0.35, modes=26), gain=-4), splinter("split", 0, 200, 180, -4, (500, 3400)), rub("turn", 120, 900, 90, 0, 0.55, 1700, (0.4, 2.4)), thud(140, 260, 1, "drop", 560),
                      L("weight", noise("brown"), env([(0, 0), (500, 1), (1050, 0)], "linear"), -1, [hp(55), lp(220, slope=24), flutter(9, 6)]), SAND_BED("grit", 200, 900, -9)], seed=2066, master=[hp(55), shaper(6), rev(0.42, 0.14, 950)])


@group("trap_boulder_roll", 3, -17)
def _(i, k):
    # One stretch of the roll, a little under a second: the low spots knock, the skin grinds. They run on from each other
    turn = env([(0, 0), (160, 1), (620, 0.95), (900, 0)], "linear")
    layers = [L("skin", {"type": "friction", "rate_hz": {"random": {"rate_hz": 8, "depth": 60}, "base": 170}, "roughness": 1, "grain_ms": [0.4, 2.4], "cascade": 0.7, "gain_jitter_db": 11}, turn, 0, [hp(120), stone_body(0.6), lp(2000)]),
              L("weight", noise("brown"), turn, 0, [hp(55), lp(230, slope=24), flutter(11, 7)]), L("gravel", parts("burst", 120, (600, 3000), (4, 20), q=2, jitter=14), turn, -7)]
    for n, at in enumerate((110, 330 + 25 * i, 560)):
        layers.append(thud(125 + 14 * ((n + i) % 3), 170, -2, f"knock{n}", at))
    return patch("", layers, seed=2071 + i, master=[hp(50), shaper(6), rev(0.4, 0.12, 700)])


# ---------------------------------------------------------------- fire on blocks
@group("fire_crackle", 1, -23)
def _(i, k):
    # Wood alight: a low breathing body, small dry ticks all the time and a pop now and then. No steady hiss, which is rain
    p = patch("", [L("body", noise("brown"), None, 0, [hp(90), lp(480), flutter(5, 5)]), L("lick", noise("pink"), None, -9, [bp({"random": {"rate_hz": 3, "depth": 260}, "base": 700}, 0.8), flutter(8, 8)]),
                   L("ticks", parts("click", {"random": {"rate_hz": 2, "depth": 14}, "base": 18}, (1300, 6500), (1, 6), jitter=18), None, 0),
                   L("pops", parts("burst", 2.6, (600, 2200), (8, 26), q=2, jitter=10), None, 3), L("embers", parts("click", 60, (3000, 9000), (0.5, 2), jitter=20), None, -11)],
              seed=2081, master=[rev(0.1, 0.04, 160)], duration=8000)
    p["master"]["loop"] = True
    return p


@group("fire_collapse", 3, -18)
def _(i, k):
    # A burned block falling in on itself: charred wood giving bit by bit, embers thrown up, a soft heap of ash
    return patch("", [splinter("give", 0, 420, 200, 1, (600, 3800)), recorded("beam", f"hit_wood_{1 + i}", 150 + 15 * i, -7, -5, 280, [lp(2600)], 40), L("char", noise("crackle", env([(0, 900), (150, 3000), (520, 200)])), env([(0, 0.4), (150, 1), (560, 0)], "linear"), -3, [bp(1700 + 60 * k, 0.5)]),
                      L("ash", noise("pink"), env([(0, 0), (70, 1), (460, 0)], "linear"), -11, [bp(620, 0.6), flutter(20, 7)], start=150),
                      L("embers", parts("click", env([(0, 260), (900, 0)]), (1500, 7500), (1, 7), jitter=16), env([(0, 1), (950, 0)], "linear"), 1, start=60)], seed=2086 + i, master=[hp(120), shaper(3), rev(0.16, 0.06, 280)])


# ---------------------------------------------------------------- the giant wasp
# Wings as long as an arm beat 150 times a second, twice as slow as a small wasp's: a saw's full row of harmonics, since a
# wing pushes air sharply on the way down, whose rate trembles all the time (a rate held steady is an engine or an error buzzer)
# and wanders as the body turns, and the air itself beaten along with it
def wings(id, hz, gain, tremble=0.05, top=3200, wander=0.7, glide=None, amp=None, start=0, pan=None):
    pitch = env(glide, "linear") if glide else {"random": {"rate_hz": 1.7, "depth": wander}, "base": 0}
    return L(id, {"type": "osc", "shape": "saw", "hz": {"random": {"rate_hz": 60, "depth": hz * tremble}, "base": hz}, "pitch_semitones": pitch},
             amp, gain, [hp(hz * 2.6), {"type": "eq", "low_db": -4, "high_db": 5}, lp(top), shaper(3), flutter(13, 3)], start=start, pan=pan)


def burst_of_wings(hz, gain, amp, glide, start=0):
    """A stretch of the angry loop's whole sound: both pairs and the air they tear. One saw this short is only a rude noise."""
    return [wings("fore", hz, gain, 0.09, 6500, glide=glide, amp=amp, start=start), wings("hind", hz * 1.05, gain - 2, 0.1, 6500, glide=glide, amp=amp, start=start),
            L("air", noise("pink"), amp, gain - 1, [bp(2600, 0.5), flutter(90, 11)], start=start)]


def hum_of_wings(layers, seed):
    p = patch("", layers, seed=seed, master=[rev(0.12, 0.04, 180)], duration=5200)
    p["master"]["loop"] = True
    return p


@group("wasp_buzz", 1, -22)
def _(i, k):
    # About its nest: a deep, lazy drone that swells and sinks as it turns
    return hum_of_wings([wings("fore", 148, 0, 0.06, 2600, pan=-0.15), wings("hind", 151, -4, 0.07, 2000, pan=0.15),
                         L("air", noise("pink"), None, -9, [bp(1100, 0.7), flutter(70, 8), flutter(2.4, 3)])], 2201)


@group("wasp_buzz_angry", 1, -19)
def _(i, k):
    # After somebody: faster, harsher, and it surges
    return hum_of_wings([{**layer, "fx": layer["fx"] + [flutter(5, 4)]} for layer in (
        wings("fore", 196, 0, 0.07, 5200, 1.3, pan=-0.15), wings("hind", 203, -3, 0.08, 4200, 1.3, pan=0.15),
        L("air", noise("pink"), None, -6, [bp(1900, 0.6), flutter(80, 10)]))], 2202)


@group("wasp_sting", 2, -19)
def _(i, k):
    # The wings whine up into the thrust, and the point goes in: a short dry prick with a little wet behind it
    stab = 130 + 10 * i
    return patch("", burst_of_wings(330 + 14 * k, -5, env([(0, 0), (stab, 1), (stab + 70, 0)], "linear"), [(0, 0), (stab, 4)]) + [
        L("prick", noise(), env([(0, 1), (5, 0.5), (24, 0)]), 5, [bp(2500, 0.7)], start=stab), thud(320, 60, 0, "jab", stab),
        recorded("wet", f"squish_{2 + i}", stab + 6, 3, 1, 170, [hp(300), lp(5000)], 0, 1)], seed=2206 + i, master=[hp(110), rev(0.12, 0.05, 180)])


@group("wasp_hit", 3, -17)
def _(i, k):
    # A blow on a hard, hollow shell with something soft in it, and the wings knocked out of their beat behind it
    return patch("", [L("shell", noise("pink"), env([(0, 1), (30, 0)]), 3, [bp(820 + 70 * k, 1.0)]), thud(270 + 20 * k, 80, 1),
                      L("crack", parts("burst", env([(0, 900), (110, 0)]), (1100, 5600), (1, 9), q=2), env([(0, 1), (130, 0)]), 3),
                      recorded("wet", f"squish_{3 + i}", 6, 1, 1, 260, [hp(250), lp(5000)], 0, 1)]
                 + burst_of_wings(262 + 16 * k, -9, env([(0, 0), (70, 1), (150, 0.4), (210, 0.8), (330 + 20 * i, 0)], "linear"), [(0, -2), (90, 2), (330, 1)], 30),
                 seed=2211 + i, master=[shaper(3), hp(110), rev(0.14, 0.06, 220)])


@group("wasp_death", 2, -17)
def _(i, k):
    # The shell gives, the wings catch three times, each shorter, weaker and slower, and a light hard body drops
    drop, layers = 980 + 60 * i, []
    for n, (at, ms, down) in enumerate(((20, 330, 0), (430, 210, -3), (720, 150, -6))):
        layers += [{**layer, "id": layer["id"] + str(n)} for layer in burst_of_wings((250 + 12 * k) * 2 ** (down / 12), -6 - 3 * n, env([(0, 0), (25, 1), (ms * 0.6, 0.7), (ms, 0)], "linear"), [(0, 1), (ms, -1.5)], at)]
    return patch("", layers + [L("shell", noise("pink"), env([(0, 1), (34, 0)]), 3, [bp(720, 1.0)]), thud(260, 90, 1),
                      L("crack", parts("burst", env([(0, 900), (180, 0)]), (900, 5200), (1, 11), q=2), env([(0, 1), (210, 0)]), 3), recorded("wet", f"squish_{6 + i}", 8, -1, 2, 380, [hp(220), lp(5000)], 0, 1),
                      thud(230, 80, -3, "drop", drop), L("limbs", parts("burst", env([(0, 300), (160, 0)]), (900, 4200), (1, 8), q=2), env([(0, 1), (190, 0)]), -2, start=drop)],
                 seed=2216 + i, master=[shaper(3), hp(100), rev(0.18, 0.08, 300)])


@group("dragonfly_wings", 1, -23)
def _(i, k):
    # Four wings of dry film as long as an arm: separate beats, some thirty a second, each a papery slap of air, the hind pair
    # a little out of step with the fore. Nothing in it holds a note, which is what keeps it from being the wasp
    beat = lambda id, hz, color, fx, gain, pan: L(id, noise(color), {"lfo": {"hz": hz, "depth": 0.5, "shape": "saw"}, "base": 0.5}, gain, fx, pan=pan)
    return machine([beat("fore", 30, "pink", [bp(620, 0.6), lp(3400), flutter(9, 4)], 0, -0.2), beat("hind", 27.5, "pink", [bp(460, 0.6), lp(2800), flutter(7, 4)], -3, 0.2),
                    beat("film", 30, "white", [bp(2300, 0.7), lp(4200), flutter(14, 7)], -15, 0),
                    L("rustle", parts("burst", 60, (900, 3200), (2, 8), q=0.9, reg=0.6, jitter=9), None, -12, [hp(300), lp(3800)])], 5321, 5200)


# ---------------------------------------------------------------- the attacks of the common mobs, by family
# Named by an entity file's `voice.clips`, one group for a whole family and the file's `pitch` for the size. They are heard all
# through a fight, so they lie under the hits (-19 to -24), and each is made of three things: the effort, the air, and what closes
def jaws(at, i, down, gain):
    """Teeth meeting: a dry clack with the flesh of the mouth round it, no ring and nothing glassy."""
    return [recorded(f"teeth{at}", f"hit_wood_{1 + i % 3}", at, down, gain, 120, [hp(210), lp(4200), shaper(5)], (56, 45, 52)[i % 3], 1),
            recorded(f"bone{at}", f"skeleton_hit_{(1, 6, 7)[i % 3]}", at + 7, down - 5, gain - 4, 90, [hp(300), lp(3800)], 6, 1),
            thud(230 + 14 * K[i], 95, gain - 2, f"jaw{at}", at), recorded(f"wet{at}", f"squish_{2 + i}", at + 12, -3, gain - 5, 190, [hp(180), lp(3000)], 0, 2)]


@group("rodent_bite", 3, -23)
def _(i, k):
    # A rat: a thin chatter let out on the leap, then two nips of small teeth in fur
    nip = 120 + 12 * i
    return patch("", [recorded("chitter", f"dire_boar_hit_{(2, 3, 4)[i]}", 0, 6 + k, -4, 170, [hp(500), lp(3600), flutter(46, 9)], (300, 190, 210)[i]),
                      breath("huff", 0, 170, 900, 2300, -7, 0.8, (44, 8), 0.5),
                      recorded("nip", f"skeleton_hit_{(1, 6, 7)[i]}", nip, 2, 0, 65, [hp(400), lp(3200)], 6, 1), recorded("again", f"skeleton_hit_{(7, 1, 6)[i]}", nip + 58 + 9 * i, 1, -5, 60, [hp(400), lp(3200)], 6, 1),
                      thud(340 + 20 * k, 60, 4, "body", nip), recorded("fur", f"squish_{3 + i}", nip + 8, 2, -5, 130, [hp(300), lp(3600)], 0, 2)],
                 seed=5101 + i, master=[hp(150), lp(4600), rev(0.12, 0.05, 180)])


@group("fang_hiss", 3, -24)
def _(i, k):
    # Something with too many legs rears up: air through bristles, breaking up, and the legs shifting under it
    r, legs, at = random.Random(5110 + i), [], 0
    for n in range(5):
        legs.append(recorded(f"leg{n}", f"skeleton_hit_{(1, 6, 7)[r.randrange(3)]}", round(at), 3 + 4 * r.random(), -9 - 5 * r.random(), 50, [hp(450), lp(5000)], 6, 1))
        at += 24 + 42 * r.random()
    return patch("", legs + [breath("hiss", 0, 330 + 30 * i, 900, 2300 + 150 * k, 0, 0.8, (52, 13), 0.45), breath("body", 0, 300, 420, 900, -4, 0.8, (31, 9), 0.4),
                             recorded("bristle", "hit_plant_2", 20, 3, -8, 240, [hp(500), lp(5200)])], seed=5111 + i, master=[hp(200), lp(6000), rev(0.14, 0.06, 220)])


@group("fang_bite", 3, -21)
def _(i, k):
    # Two fangs driven in together: a short dry crunch of shell, then wet
    return patch("", [recorded("fangs", f"skeleton_hit_{(6, 1, 7)[i]}", 0, -1 + k, -1, 90, [hp(220), lp(3200)], 6, 1), recorded("other", f"skeleton_hit_{(1, 7, 6)[i]}", 17 + 4 * i, -4, -3, 95, [hp(220), lp(3000)], 6, 1),
                      thud(270 + 18 * k, 90, 3), L("shell", parts("burst", env([(0, 700), (80, 0)]), (600, 2600), (2, 10), q=1.6), env([(0, 1), (95, 0)]), -4),
                      recorded("wet", f"squish_{4 + i}", 16, -1, 0, 250, [hp(200), lp(3400)], 0, 2), breath("spit", 60, 190, 700, 1700, -11, 0.8, (40, 9), 0.3)],
                 seed=5121 + i, master=[hp(120), shaper(3), rev(0.13, 0.05, 200)])


@group("claw_pinch", 3, -21)
def _(i, k):
    # A claw thrown out and shut: horn on horn, dull and hollow in the shell, the joint creaking just before
    shut = 62 + 6 * i
    return patch("", [creak("joint", 0, shut, -9, 70, 130, (500, 2100)), swing("arm", 0, 150, 420, 1200, -9), recorded("claw", f"hit_wood_{1 + i}", shut, -1 + k, 0, 140, [hp(170), lp(3600)], (56, 45, 52)[i], 1),
                      recorded("edge", f"skeleton_hit_{(7, 1, 6)[i]}", shut + 9, -6, -4, 100, [hp(180), lp(2800)], 6, 1), thud(260 + 16 * k, 80, -1, "shell", shut),
                      recorded("legs", f"skeleton_hit_{(1, 6, 7)[i]}", shut + 95 + 14 * i, -2, -12, 70, [hp(250), lp(3200)], 6, 1)], seed=5131 + i, master=[hp(140), shaper(3), rev(0.13, 0.05, 200)])


@group("tail_sting", 3, -21)
def _(i, k):
    # The tail comes over like a whip with a weight on it, and the point goes in
    stab = 120 + 8 * i
    return patch("", [swing("tail", 0, 210, 380, 1500 + 110 * k, 0, 1.1), swing("lash", 40, 130, 1100, 2600, -9), creak("plates", 0, 120, -9, 60, 140, (480, 2000)),
                      thud(300 + 20 * k, 70, 1, "jab", stab), recorded("point", f"skeleton_hit_{(1, 7, 6)[i]}", stab, -6, -3, 100, [hp(180), lp(2800)], 6, 1),
                      recorded("wet", f"squish_{2 + i}", stab + 8, 1, -1, 190, [hp(260), lp(3800)], 0, 2)], seed=5141 + i, master=[hp(130), rev(0.13, 0.05, 200)])


@group("jaw_snap", 3, -20)
def _(i, k):
    # A mouth of teeth the size of a dog's or a crocodile's: breath behind the lunge, then shut
    shut = 78 + 9 * i
    return patch("", [breath("lunge", 0, shut + 70, 480, 1250, -5, 0.7, (37, 7), 0.75), recorded("throat", f"dire_boar_ambient_{(2, 5, 1)[i]}", 0, -4 + k, -6, 300, [hp(140), lp(2600), shaper(4)])] + jaws(shut, i, -3 + k, 0),
                 seed=5151 + i, master=[hp(100), shaper(4), rev(0.14, 0.06, 240)])


@group("tusk_threat", 3, -20)
def _(i, k):
    # Head down, one hoof back: a blown snort, a grunt that rises, turf dragged
    first, second = ((3, 1), (5, 2), (4, 3))[i]
    return patch("", [breath("snort", 0, 210, 420, 1150, -1, 0.8, (45, 10), 0.2), recorded("grunt", f"boar_ambient_{first}", 130, -3 + k, 0, 420, [hp(90), shaper(4)]), recorded("on", f"boar_ambient_{second}", 520 + 40 * i, -1 + k, -1, 460, [hp(90), shaper(4)]),
                      L("drag", parts("burst", env([(0, 200), (110, 900), (280, 120)]), (400, 2600), (3, 16), q=1.3, jitter=14), env([(0, 0), (90, 1), (300, 0)], "linear"), -7, start=330),
                      breath("puff", 900 + 40 * i, 190, 360, 820, -6, 0.8, (36, 8), 0.2)], seed=5161 + i, master=[hp(75), rev(0.15, 0.06, 280)])


@group("jungle_raptor_snarl", 3, -20)
def _(i, k):
    # Between the calls of the pack: teeth bared, the throat clattering under a short tearing breath
    return patch("", [rasp(10, 330 + 30 * i, 2 + k, 0, (3, 2, 4)[i]), rattle("clatter", 0, 390, -4, 44, 26, (360, 2200)), breath("teeth", 20, 420, 900, 2300, -7, 0.7, (43, 9), 0.25),
                      recorded("chest", f"dire_boar_ambient_{(5, 1, 2)[i]}", 0, -3, -5, 360, [hp(130), lp(1800), shaper(5)])], seed=5171 + i, master=[hp(120), lp(6000), rev(0.16, 0.07, 280)])


@group("beak_peck", 3, -23)
def _(i, k):
    # A beak as hard as a knuckle, once into cloth and once more for luck
    return patch("", [swing("neck", 0, 100, 600, 1500, -8), recorded("beak", f"hit_wood_{1 + i}", 46, 6 + k, 0, 75, [hp(330), lp(4800)], (56, 45, 52)[i], 1), thud(330 + 20 * k, 60, 1, "knock", 46),
                      recorded("tip", f"skeleton_hit_{(6, 7, 1)[i]}", 128 + 13 * i, 4, -6, 60, [hp(420), lp(4800)], 6, 1), dry_leaves("feathers", 40, 210, 340, -11, (900, 4200))],
                 seed=5181 + i, master=[hp(170), rev(0.12, 0.05, 180)])


@group("wing_rush", 3, -21)
def _(i, k):
    # Something with wings goes past your head: the air ahead of it, the feathers, one hard beat to pull out
    return patch("", [breath("rush", 0, 430 + 20 * i, 320, 1250 + 90 * k, 0, 0.7, (24, 6), 0.55), breath("edge", 70, 330, 1000, 2700, -11, 0.8, (38, 8), 0.5), L("beat", noise("pink"), env([(0, 0), (30, 1), (150, 0)]), -3, [bp(360 + 25 * k, 0.6)], start=310 + 14 * i),
                      dry_leaves("feathers", 150, 330, 380, -11, (900, 4200))], seed=5191 + i, master=[hp(90), rev(0.18, 0.07, 320)])


@group("bone_swing", 3, -21)
def _(i, k):
    # A dry arm and what it holds brought round: joints catch up with the swing a moment late, loosely
    r = random.Random(5200 + i)
    joints = [recorded(f"joint{n}", f"skeleton_hit_{(1, 6, 7, 2)[r.randrange(4)]}", at, -8 + 3 * r.random(), -5 - 2 * n, 110, [hp(130), lp(2600)], 6, 1) for n, at in enumerate((20, 96 + 10 * i, 225 + 14 * i, 290 + 9 * i))]
    return patch("", joints + [recorded("rattle", f"skeleton_rattle_{1 + i}", 0, -7 + k, -4, 360, [hp(150), lp(2800)], 40), swing("arm", 40, 270, 340, 1150 + 90 * k, 0), swing("blade", 90, 190, 900, 2300, -9)],
                 seed=5201 + i, master=[hp(110), rev(0.18, 0.07, 320)])


@group("bow_draw", 3, -23)
def _(i, k):
    # A mob's bow bent: the string dragged back over the wood in catches that come faster, a creak at full draw
    return patch("", [creak("limbs", 0, 470, 0, 22, 74, (240, 1300)), creak("string", 60, 400, -6, 46, 110, (700, 2800)), breath("sleeve", 0, 420, 420, 900, -9, 0.7, (17, 6), 0.7),
                      recorded("nock", f"hit_wood_{1 + i}", 0, 5, -7, 60, [hp(300), lp(4200)], (56, 45, 52)[i], 1), thud(270 + 15 * k, 60, -9, "grip", 6)], seed=5211 + i, master=[hp(130), rev(0.13, 0.05, 220)])


@group("heavy_swing", 3, -20)
def _(i, k):
    # A fist or a blade as heavy as a man: slow to start, broad, and gone past with its own weight
    return patch("", [swing("mass", 0, 440, 170, 560 + 45 * k, 0, 0.7), swing("air", 70, 320, 420, 1250 + 80 * k, -4), L("push", noise("brown"), env([(0, 0), (210, 1), (430, 0)], "linear"), -4, [hp(60), lp(260, slope=24), flutter(15, 5)]),
                      breath("trail", 230, 330, 700, 1100, -12, 0.7, (27, 8), 0.2)], seed=5221 + i, master=[hp(60), rev(0.18, 0.07, 320)])


@group("brute_grunt", 3, -21)
def _(i, k):
    # The effort of something big before its blow lands: breath in, then a grunt pressed out of the chest
    return patch("", [breath("in", 0, 170, 300, 760, -8, 0.8, (24, 6), 0.6), recorded("grunt", f"dire_boar_ambient_{(1, 4, 3)[i]}", 120, -9 + k, 0, 430, [hp(75), lp(2600), shaper(5)]), recorded("chest", f"dire_boar_ambient_{(5, 2, 1)[i]}", 140, -14 + k, -3, 460, [hp(60), lp(1300), shaper(5)]),
                      breath("out", 290, 330, 320, 700, -9, 0.7, (29, 9), 0.25)], seed=5231 + i, master=[hp(60), rev(0.18, 0.07, 340)])


@group("goblin_effort", 3, -21)
def _(i, k):
    # A small wiry thing putting its shoulder into it: its own recorded yelp, shorter and lower, through the teeth
    return patch("", [recorded("yip", f"goblin_hit_{(2, 4, 2)[i]}", 0, (-3, -6, -7)[i], -2, 230, [hp(130), lp(2600), shaper(4)]), recorded("chest", f"boar_ambient_{(1, 4, 2)[i]}", 0, 1 - k, -3, 230, [hp(130), lp(1900), shaper(4)]), breath("teeth", 20, 230, 700, 1700, -10, 0.7, (38, 8), 0.3), swing("arm", 110, 210, 450, 1450 + 100 * k, -2),
                      recorded("sleeve", f"hit_plant_{1 + i}", 90, -4, -13, 200, [hp(300), lp(3200)])], seed=5241 + i, master=[hp(130), rev(0.14, 0.06, 240)])


@group("shard_throw", 3, -21)
def _(i, k):
    # A splinter of rock wrenched out of its own arm and flung: grit, a dull break, and the thing turning in the air
    return patch("", [recorded("wrench", f"hit_rock_{1 + i % 2}", 0, -2 + k, -1, 150, [hp(200), lp(4000)], (42, 9)[i % 2], 1), rub("grind", 0, 150, 210, -5, 0.8, 2200, (0.3, 1.4)), thud(240 + 15 * k, 80, -2),
                      L("grit", parts("burst", env([(0, 520), (260, 0)]), (700, 3600), (2, 13), q=1.8), env([(0, 1), (280, 0)], "linear"), -6, start=10), swing("arm", 60, 290, 420, 1350 + 100 * k, 1), swing("spin", 200, 230, 700, 1700, -7)],
                 seed=5251 + i, master=[hp(110), rev(0.18, 0.07, 320)])


@group("fire_gather", 3, -23)
def _(i, k):
    # Fire called into a hand: a draft drawn in that gets louder and never quite roars, coals ticking in it
    full = 380 + 15 * i
    return patch("", [L("draft", noise("pink"), env([(0, 0), (full * 0.8, 1), (full, 0)], "linear"), 0, [bp(env([(0, 260), (full * 0.8, 980 + 60 * k), (full, 700)]), 0.8), flutter(26, 9)]),
                      L("body", noise("brown"), env([(0, 0), (full * 0.8, 1), (full, 0)], "linear"), -3, [hp(80), lp(420), flutter(13, 6)]),
                      L("coals", parts("click", env([(0, 15), (full, 170)]), (1500, 5200), (1, 6), jitter=15), env([(0, 0.3), (full * 0.85, 1), (full, 0)], "linear"), -5)], seed=5261 + i, master=[hp(90), rev(0.16, 0.07, 280)])


@group("venom_gurgle", 3, -23)
def _(i, k):
    # A throat filling before it spits
    return patch("", [recorded("glot", f"squish_{(6, 7, 8)[i]}", 0, -8 + k, 0, 330, [hp(110), lp(1900)], 0, 20), recorded("throat", f"dire_boar_ambient_{(2, 5, 4)[i]}", 30, -5, -5, 330, [hp(130), lp(1700), flutter(23, 11)]),
                      L("bubbles", parts("bubble", env([(0, 18), (300, 58), (380, 0)]), (210, 760), (18, 55), chirp=4, jitter=10), env([(0, 0.4), (280, 1), (390, 0)], "linear"), -5), breath("in", 60, 330, 380, 900, -9, 0.8, (31, 10), 0.8)],
                 seed=5271 + i, master=[hp(100), lp(3600), rev(0.14, 0.06, 240)])


@group("venom_spit", 3, -21)
def _(i, k):
    # Let go: a hard wet hawk, a gob that tears as it flies, drops behind it
    return patch("", [recorded("hawk", f"squish_{2 + i}", 0, -2 + k, 1, 210, [hp(180), lp(4200)], 0, 1), breath("blow", 0, 240, 620, 1700 + 100 * k, 0, 0.8, (47, 9), 0.18), thud(280 + 18 * k, 75, -1), recorded("throat", f"dire_boar_hit_{(2, 3, 4)[i]}", 0, -6, -9, 170, [hp(200), lp(2600), shaper(5)], (300, 190, 210)[i]),
                      L("drops", parts("bubble", env([(0, 90), (260, 0)]), (420, 1500), (8, 26), chirp=4, jitter=12), env([(0, 0.4), (90, 1), (290, 0)], "linear"), -8, start=60), swing("gob", 70, 260, 520, 1300, -4)],
                 seed=5281 + i, master=[hp(120), lp(6200), rev(0.15, 0.06, 260)])


@group("guard_raise", 3, -23)
def _(i, k):
    # Arms or a shield brought up and braced: the weight of them through the air, two dull contacts, the feet set
    return patch("", [swing("up", 0, 170, 280, 850 + 60 * k, -2), recorded("brace", f"hit_wood_{1 + i}", 105, -7 + k, 0, 130, [hp(120), lp(2400)], (56, 45, 52)[i], 1), thud(200 + 14 * k, 110, 1, "set", 105), recorded("grip", f"skeleton_hit_{(6, 1, 7)[i]}", 150 + 9 * i, -5, -8, 90, [hp(200), lp(3000)], 6, 1),
                      recorded("feet", f"step_dirt_{1 + i}", 130, -5, 0, 230, [hp(90), lp(3000)])], seed=5291 + i, master=[hp(80), rev(0.15, 0.06, 260)])


@group("guard_break", 3, -19)
def _(i, k):
    # The guard knocked open: a crack through it, the arms flung wide, and a heavy step back to stay up
    step = 330 + 25 * i
    return patch("", [recorded("crack", f"hit_wood_{1 + i}", 0, -6 + k, 1, 200, [hp(110), lp(3800), shaper(6)], (56, 45, 52)[i], 1), splinter("split", 5, 130, 150, -4, (500, 3400)), thud(170 + 12 * k, 170, 2), recorded("bone", f"skeleton_hit_{(2, 3, 6)[i]}", 12, -7, -3, 170, [hp(150), lp(3200)], (5, 18, 6)[i], 1),
                      swing("arms", 60, 330, 230, 760, -3), recorded("grunt", f"dire_boar_ambient_{(4, 3, 1)[i]}", 90, -9, -7, 380, [hp(80), lp(2000), shaper(4)]), thud(150 + 10 * k, 150, -3, "step", step), recorded("scuff", f"step_gravel_{1 + i}", step, -6, 0, 260, [hp(90), lp(2800)])],
                 seed=5301 + i, master=[hp(65), shaper(4), rev(0.19, 0.08, 360)])


@group("slime_slap", 3, -20)
def _(i, k):
    # The whole body of it against yours: a broad wet slap that sticks and pulls off
    return patch("", [recorded("slap", f"slime_hit_{1 + i}", 0, -3 + k, 0, 260, [hp(90), lp(4200)], 0, 1), recorded("body", f"squish_{(5, 7, 8)[i]}", 0, -6, -1, 280, [hp(90), lp(2800)], 0, 1), thud(190 + 14 * k, 120, 1), L("sheet", noise("pink"), env([(0, 1), (50, 0)]), -5, [bp(900, 0.6)]),
                      recorded("peel", f"squish_{(3, 4, 2)[i]}", 150 + 15 * i, -4, -7, 260, [hp(140), lp(2400)], 0, 25)], seed=5311 + i, master=[hp(80), rev(0.13, 0.05, 220)])


# ---------------------------------------------------------------- electric machines
def mains(id, hz, gain, top, wobble=0.004):
    """The hum of iron in a changing field: a hundred times a second and its overtones, never quite steady."""
    return L(id, {"type": "osc", "shape": "saw", "hz": {"random": {"rate_hz": 3, "depth": hz * wobble}, "base": hz}, "unison": 3, "detune_cents": 9}, None, gain, [hp(80), lp(top, slope=24), flutter(4, 2)])


def machine(layers, seed, ms=4000):
    p = patch("", layers, seed=seed, master=[rev(0.14, 0.06, 240)], duration=ms)
    p["master"]["loop"] = True
    return p


@group("dynamo_hum", 1, -25)
def _(i, k):
    # A heavy rotor turning at its ease: hum, the air it drags round, brushes ticking over the segments
    return machine([mains("coils", 100, 0, 520), L("air", noise("pink"), None, -8, [bp(420, 0.8), {"type": "gain", "db": {"lfo": {"hz": 7, "depth": 3}, "base": 0}}]),
                    L("bearing", noise("brown"), None, -4, [bp(210, 1.0), flutter(9, 4)]), L("brushes", parts("burst", 42, (1500, 4200), (1, 4), reg=0.85, jitter=7, spread=0.2), None, -15)], 2101)


@group("motor_hum", 1, -25)
def _(i, k):
    # The same iron turning faster: a smoother, higher whirr
    return machine([mains("coils", 100, -3, 700), L("rotor", noise("pink"), None, 1, [bp({"random": {"rate_hz": 2, "depth": 12}, "base": 380}, 5), flutter(12, 3)]), L("whirr", noise("pink"), None, -5, [bp(980, 2.2), flutter(18, 4)]),
                    L("fan", noise("pink"), None, -9, [bp(1900, 0.7), {"type": "gain", "db": {"lfo": {"hz": 13, "depth": 3}, "base": 0}}])], 2106)


@group("electric_furnace_hum", 1, -25)
def _(i, k):
    # Elements glowing: a hum with no movement in it, warm air, metal ticking as it swells
    return machine([mains("coils", 100, 0, 380), mains("bars", 200, -9, 900), L("heat", noise("brown"), None, -5, [bp(260, 0.7), flutter(3, 4)]), L("ticks", parts("ping", 1.1, (1700, 3600), (4, 14), jitter=9), None, -8)], 2111, 6000)


# ---------------------------------------------------------------- the sky people's bell
# A big cast bell struck with wood. Its partials are a tuned bell's (hum, prime, minor third, fifth, nominal and the ones
# above it); the hum rings longest and the top is gone in a second. Every low partial is a pair a hertz or so apart, as in
# a bell no founder gets quite round, so the ring throbs as it dies
def bell_partials(prime):
    ring = []
    for ratio, db, ms, beat in [(0.5, -7, 13000, 0.4), (1.0, -5, 9000, 0.6), (1.19, -1, 9000, 0.7), (1.5, -12, 5000, 0),
                                (2.0, 0, 7000, 0.9), (2.51, -9, 3600, 0), (2.66, -10, 3200, 0), (3.0, -2, 4200, 0),
                                (4.17, -4, 2800, 0), (5.43, -7, 1900, 0), (6.8, -10, 1300, 0), (8.2, -13, 900, 0)]:
        ring.append((prime * ratio, db, ms))
        if beat:
            ring.append((prime * ratio + beat, db - 9, ms * 0.9))
    return ring


@group("bronze_bell", 2, -17)
def _(i, k):
    return patch("", [
        {**modes("ring", bell_partials(233 * (1 - 0.012 * k)), 0), "amp": env([(0, 1), (4200, 1), (5950, 0)], "linear")},
        # The beam that strikes it: a soft wooden knock, no click of metal
        L("beam", modal("wood", 0.75, 0.35, 0.5, hz=150, modes=10), env([(0, 1), (110, 0)]), -9),
        L("contact", noise("pink"), env([(0, 1), (28, 0)]), -14, [bp(700, 0.8)]),
    ], seed=1601 + i, master=[hp(50), rev(0.4, 0.14, 1500)], duration=6000)


# ---------------------------------------------------------------- whips
# A plaited lash is worked leather: it strains slowly as the arm goes back, hums past the ear on its way round, and its tip
# breaks the sound barrier, which is a pressure step of a few milliseconds with nothing tonal in it, then the open air
@group("whip_creak", 2, -25)
def _(i, k):
    return patch("", [
        creak("plait", 0, 420 + 40 * k, 0, 16, 44 + 6 * i, (240, 950)),
        creak("grip", 130, 260, -6, 48, 22, (420, 1500)),
        L("rub", noise("pink"), env([(0, 0), (120, 1), (380, 0)], "smooth"), -13, [bp(env([(0, 700), (380, 1300)]), 0.9)]),
    ], seed=1701 + i, master=[shaper(4), rev(0.12, 0.07, 240)])


@group("whip_swish", 2, -23)
def _(i, k):
    peak = 210 + 30 * i
    air = env([(0, 0), (peak, 1), (peak + 210, 0)], "smooth")
    return patch("", [
        L("air", noise("pink"), air, 0, [bp(env([(0, 300), (peak, 1250 + 160 * k), (peak + 210, 380)]), 1.9)]),
        L("lash", noise("white"), env([(60, 0), (peak + 20, 1), (peak + 130, 0)], "smooth"), -14,
          [bp(env([(60, 1400), (peak + 20, 3900), (peak + 130, 1800)]), 2.2)]),
        L("weight", noise("brown"), air, -6, [lp(420)]),
    ], seed=1711 + i, master=[rev(0.18, 0.06, 260)])


@group("whip_crack", 3, -19.5)
def _(i, k):
    return patch("", [
        # The last of the lash rolling over, cut off by the crack: short, or the crack would come after the tip
        L("rush", noise("pink"), env([(0, 0), (11, 1), (18, 0)], "exp"), -13, [bp(env([(0, 900), (16, 4200)]), 1.3)]),
        L("snap", noise("white"), env([(0, 1), (2, 0.75), (9, 0.12), (34, 0)], "exp"), 3, [hp(900), bp(2600 + 260 * k, 0.45)], start=14),
        L("step", {"type": "impulse"}, None, 0, [lp(5200)], start=14),
        L("clap", noise("pink"), env([(0, 1), (14, 0.3), (60, 0)], "exp"), -4, [bp(1150 + 90 * k, 0.8)], start=14),
        # Thrown back by whatever stands about, once
        L("echo", noise("pink"), env([(0, 0), (6, 1), (120, 0)], "exp"), -20, [bp(1500, 0.7)], start=102 + 11 * i),
    ], seed=1721 + i, master=[shaper(5), trans(5), rev(0.32, 0.09, 420)])


@group("whip_hit", 3, -17)
def _(i, k):
    return patch("", [
        L("rush", noise("pink"), env([(0, 0), (9, 1), (14, 0)], "exp"), -15, [bp(env([(0, 800), (14, 2800)]), 1.3)]),
        # Leather laid flat on hide: a slap with its top off and a body under it
        L("slap", noise("pink"), env([(0, 1), (12, 0.45), (75, 0)], "exp"), 2, [bp(980 + 80 * k, 0.75), lp(4200)], start=10),
        L("edge", noise("white"), env([(0, 1), (10, 0)], "exp"), -7, [bp(2500, 0.8)], start=10),
        L("body", noise("brown"), env([(0, 1), (90, 0)], "exp"), 1, [bp(260 + 20 * k, 0.8)], start=11),
        creak("bite", 30, 110, -17, 60, 30, (300, 1100)),
    ], seed=1731 + i, master=[shaper(6), rev(0.12, 0.05, 170)])


# ---------------------------------------------------------------- footsteps
# Made as the first four were (grass, gravel, sand, snow): the block's own hit clips pitched down, their top taken off and
# cut short, over the soft weight of a foot. Heard for hours, so quiet, dry and with nothing in them that rings
def footfall(clip, down, top, ms, gain=0.0, skip=0, low=90):
    return recorded("sole", clip, 0, down, gain, ms, [hp(low), lp(top)], skip, 3)


weight = lambda hz, gain: L("weight", noise("brown"), env([(0, 0), (6, 1), (75, 0)]), gain, [bp(hz, 0.8)])


@group("step_dirt", 4, -35)
def _(i, k):
    # Soft ground giving: the foot sinks in rather than knocks
    return patch("", [recorded("sole", f"hit_grass_{(1, 3, 4, 5)[i]}", 0, -8 - i % 2, 0, 200, [hp(160), lp(1500)], 0, 14), L("give", noise("brown"), env([(0, 0), (18, 1), (110, 0)]), -4, [bp(260 + 20 * k, 0.7)]),
                      L("crumbs", parts("burst", env([(0, 260), (150, 0)]), (450, 2300), (4, 14), q=1.8), env([(0, 0.3), (30, 1), (170, 0)], "linear"), 0, start=8)],
                 seed=4001 + i, master=[hp(110), lp(2600)])


@group("step_stone", 4, -34)
def _(i, k):
    # A sole on rock: a short flat knock with a gritty scrape after it
    return patch("", [footfall(f"hit_rock_{1 + i % 2}", (-3, -1, -5, 1)[i], 2600, 110, 0, (24, 0)[i % 2], 140), L("knock", noise("pink"), env([(0, 0), (2, 1), (34, 0)]), 0, [bp(560 + 50 * k, 1.0)]),
                      weight(190 + 12 * k, -3), L("grit", parts("burst", env([(0, 220), (90, 0)]), (1300, 3800), (1, 6)), env([(0, 0.6), (30, 1), (110, 0)], "linear"), -9, start=18)],
                 seed=4011 + i, master=[hp(110), lp(3600)])


@group("step_wood", 4, -34)
def _(i, k):
    # A board under a shoe: a dry knock, the heel and then the toe
    toe = 58 + 8 * i
    return patch("", [sticks("heel", 4020 + i, [(0, 0), (toe, -5)], 2, 420, 2600, 720 + 40 * k, (4, 13), 14), L("board", noise("pink"), env([(0, 0), (3, 1), (38, 0)]), -3, [bp(410 + 30 * k, 1.6)]),
                      L("sole", noise("pink"), env([(0, 0), (12, 1), (110, 0)], "linear"), -13, [bp(1500, 0.7)], start=6)], seed=4021 + i, master=[hp(180), lp(3400)])


@group("step_leaves", 3, -36)
def _(i, k):
    # Leaves pressed and springing back
    return patch("", [recorded("sole", f"hit_plant_{1 + i}", 0, -4, -3, 210, [hp(400), lp(5200)], 0, 10), dry_leaves("crush", 0, 130, 420, 2, (1200, 5600)), dry_leaves("back", 90, 140, 200, -5, (1700, 6400))],
                 seed=4031 + i, master=[hp(320), lp(6000)])


@group("step_glass", 3, -36)
def _(i, k):
    # A hard smooth pane: heel and toe, small dry ticks with a trace of the pane in them and no ring
    r = random.Random(4041 + i)
    return patch("", [hits("tick", noise(), [(0, 0), (52 + 7 * i, -5)], 0, env([(0, 1), (3, 0.4), (14, 0)]), [ringing(scattered(r, 12, 900, 4600, (6, 20), 2100, 3), 0.85)]),
                      L("sole", noise("pink"), env([(0, 0), (4, 1), (45, 0)]), -5, [bp(820 + 60 * k, 1.0)])], seed=4041 + i, master=[hp(300), lp(5200)])


# ---------------------------------------------------------------- pottery
def sherds(seed, at, count, span, gain, tune=1.0):
    """Pieces of fired clay landing: duller and lower than glass (scattered partials around 1.3 kHz), dead in a few hundredths."""
    r = random.Random(seed)
    return hits(f"sherds{seed}", noise(), [(round(at + ms, 1), db) for ms, db in shard_times(r, count, span, [(span, count // 2, 70, -8)])], gain,
                env([(0, 1), (3, 0.4), (10, 0)]), [hp(420), lp(6200), ringing(scattered(r, 12, 620 * tune, 5200 * tune, (9, 27), 1350 * tune, 3.4), 0.85)])


@group("hit_pottery", 3, -19)
def _(i, k):
    # Knuckles on an empty jar: a dry clack of fired clay, hardly any hollow under it
    r = random.Random(4100 + i)
    return patch("", [hits("clack", noise(), [(0, 0), (17 + 4 * i, -9)], 2, env([(0, 1), (3, 0.35), (14, 0)]), [hp(600), lp(7800), ringing(scattered(r, 16, 900, 6200, (10, 32), 1900 + 120 * k, 3.2), 0.85)]),
                      L("hollow", noise("pink"), env([(0, 1), (55, 0)]), -6, [bp(620 + 40 * k, 2.2)])], seed=4101 + i, master=[hp(300), shaper(4), rev(0.1, 0.05, 160)])


@group("break_pottery", 3, -17)
def _(i, k):
    return patch("", [hits("crack", noise(), [(0, 0), (24 + 7 * i, -3)], 2, env([(0, 1), (4, 0.5), (16, 0.15), (50, 0)]), [hp(350), lp(6500), ringing(scattered(random.Random(4110 + i), 18, 480, 5600, (12, 34), 1150, 3), 0.82)]),
                      L("hollow", noise("pink"), env([(0, 1), (80, 0)]), 1, [bp(430 + 30 * k, 1.6)]), thud(240, 90, -3), sherds(4111 + i, 14, 14, 190, 1), sherds(4121 + i, 200, 7, 200, -5, 1.25),
                      L("dust", noise("pink"), env([(0, 0), (30, 1), (260, 0)]), -17, [bp(1700, 0.6)])], seed=4111 + i, master=[shaper(6), rev(0.14, 0.06, 240)])


# ---------------------------------------------------------------- fishing
@group("fishing_cast", 2, -22)
def _(i, k):
    # The rod whips over, the line runs off the reel and slows as the lure falls
    return patch("", [swing("rod", 0, 210, 700, 2500 + 200 * k, 0, 1.2), L("line", noise("pink"), env([(0, 0), (60, 1), (520, 0.35), (900, 0)], "linear"), -8, [bp(env([(0, 3400), (900, 1900)]), 1.6), flutter(46, 6)], start=130),
                      L("spool", parts("click", env([(0, 95), (850, 16)]), (1500, 4300), (1, 4), jitter=6, reg=0.85), env([(0, 0), (50, 1), (850, 0)], "linear"), -5, start=140)],
                 seed=4201 + i, master=[hp(220), rev(0.12, 0.05, 200)])


@group("fishing_bite", 2, -20)
def _(i, k):
    # The lure is pulled under with a gulp, and the line snaps tight
    return patch("", [L("gulp", parts("bubble", env([(0, 50), (190, 14), (320, 0)]), (260, 820), (30, 90), chirp=6, jitter=7), env([(0, 1), (330, 0)], "linear"), 1),
                      L("slap", noise("pink"), env([(0, 0), (4, 1), (90, 0)]), 2, [bp(1050 + 90 * k, 0.6)]), L("spray", parts("burst", env([(0, 420), (260, 0)]), (1700, 6500), (2, 11), q=1.6), env([(0, 1), (300, 0)], "linear"), -8),
                      creak("line", 90, 190, -5, 70, 34, (700, 2300)), thud(230, 80, -5)], seed=4206 + i, master=[hp(120), shaper(4), rev(0.16, 0.08, 280)])


@group("fishing_reel", 1, -25)
def _(i, k):
    # A small brass reel wound under load: one pawl clicking over evenly, a turn of the handle swelling through it
    clicks = [(n * 80 + (0, 3, -2, 1)[n % 4] + 10, 3 * math.cos(n * math.tau / 10) - 3) for n in range(50)]
    p = patch("", [hits("pawl", noise(), clicks, 2, env([(0, 1), (2, 0.4), (9, 0)]), [hp(700), lp(7000), ringing([{"hz": hz, "gain_db": db, "decay_ms": ms} for hz, db, ms in ((1720, 0, 22), (2890, -3, 16), (4310, -6, 11), (930, -4, 18))], 0.9)]),
                   L("line", noise("pink"), None, -17, [bp({"random": {"rate_hz": 1.4, "depth": 200}, "base": 1300}, 4)])], seed=4211, master=[hp(320), rev(0.08, 0.04, 140)], duration=4000)
    p["master"]["loop"] = True
    return p


# ---------------------------------------------------------------- a felled tree comes down
# The first take was cardboard tubes: `break_wood` rings 17 to 24 dB over its surroundings at 470-610 Hz, the knocks were alike and
# everything was over in 100 ms. A trunk is wet and solid and does not ring: only broad noise here (no resonator, no q over 0.8), a
# real low end, no two moments alike and seconds of tail. Lows alone are lost on small speakers, so 90-250 Hz carries every weight too
def uneven(r, ms, step, low, high, fade=0.0):
    """An envelope that jumps between `low` and `high` (by ratio) about every `step` ms; `fade` is how much of it dies away by the end."""
    points, at = [], 0.0
    while at < ms:
        points.append((round(at, 1), round(low * (high / low) ** r.random() * (1 - fade * at / ms), 3)))
        at += step * (0.35 + 1.3 * r.random())
    return env(points + [(ms, 0 if fade else low)], "linear")


def crack(id, at, size, gain, low=0.0, dry=1.0):
    """A trunk's fibers parting in one go: the edge of it, the rip it opens, the splinters flying off that (without them it is
    a gunshot), its body and the weight under it. `low` lifts the last two against the rest, `dry` shortens the rip."""
    return [
        L(f"{id}_edge", noise(), env([(0, 0), (0.4, 1), (6, 0.42), (44 * size, 0)]), gain, [hp(420), lp(8200)], start=at),
        L(f"{id}_rip", noise("pink"), env([(0, 0), (2, 1), (70 * size * dry, 0.5), (300 * size * dry, 0)]), gain - 1,
          [bp(env([(0, 1500 / size), (240 * size, 430 / size)]), 0.35), flutter(64, 10)], start=at + 2),
        L(f"{id}_split", parts("burst", env([(0, 1500), (60 * size, 520), (420 * size * dry, 25)]), (420 / size, 5200), (1.5, 17), q=0.6, jitter=22),
          env([(0, 1), (110 * size, 0.7), (420 * size * dry, 0)]), gain + 9, start=at + 1),
        L(f"{id}_body", noise("pink"), env([(0, 0), (3, 1), (120 * size, 0.45), (430 * size, 0)]), gain + 5 + low, [hp(85), lp(270 / size, slope=24), flutter(23, 5)], start=at),
        L(f"{id}_low", noise("brown"), env([(0, 0), (6, 1), (520 * size, 0)]), gain + 3 + low, [hp(34), lp(105, slope=24)], start=at),
    ]


def tearing(id, r, at, ms, rate, gain, hz=(240, 3600), amp=None):
    """Fibers tearing one bundle after another: broad dull snaps in uneven gushes, none with a pitch."""
    return L(id, parts("burst", uneven(r, ms, 75, rate * 0.12, rate * 1.6, 0.7), hz, (3, 34), q=0.6, jitter=20),
             amp or env([(0, 0.8), (ms * 0.3, 1), (ms, 0)], "linear"), gain, start=at)


@group("tree_give", 3, -15)
def _(i, k):
    # The hinge lets go: a crack like a gunshot, one or two later and lesser ones, then long fibers tearing as the trunk starts to lean
    r = random.Random(4310 + i)
    second, third = round(210 + 170 * r.random()), round(620 + 260 * r.random())
    return patch("", crack("shot", 0, 1.25 + 0.1 * k, 0, 1) + crack("second", second, 0.9, -8) + crack("third", third, 1.05, -11, 2)
                 + [tearing("fibers", r, 60, 1700, 130, 1, (200, 2900)), tearing("strands", r, 300, 1500, 60, -5, (900, 5200)),
                    L("lean", {"type": "friction", "rate_hz": uneven(r, 1700, 160, 13, 46), "roughness": 0.9, "grain_ms": [2, 8], "cascade": 0.3, "gain_jitter_db": 14},
                      env([(0, 0), (350, 1), (1100, 0.8), (1700, 0)], "linear"), 3, [hp(60), lp(520)], start=140)],
                 seed=4311 + i, master=[hp(32), shaper(5), rev(0.55, 0.12, 1300)])


@group("tree_fall", 1, -19)
def _(i, k):
    # The stump's last wood bending under the whole tree, held: slow heavy slips, never two alike, over the ground taking the load.
    # The game plays it faster as the tree picks up speed
    r = random.Random(4320)
    p = patch("", [L("groan", {"type": "friction", "rate_hz": uneven(r, 6000, 260, 10, 44), "roughness": 0.85, "grain_ms": [3, 13], "cascade": 0.3, "gain_jitter_db": 15}, uneven(r, 6000, 330, 0.25, 1), 4, [hp(48), lp(330)]),
                   L("fibers", {"type": "friction", "rate_hz": uneven(r, 6000, 210, 14, 70), "roughness": 1, "grain_ms": [0.8, 4], "cascade": 0.5, "gain_jitter_db": 16}, uneven(r, 6000, 270, 0.12, 1), -1, [bp(430, 0.4)]),
                   L("snaps", parts("burst", uneven(r, 6000, 240, 1.5, 30), (220, 2600), (4, 40), q=0.6, jitter=20), None, -3),
                   L("load", noise("brown"), uneven(r, 6000, 420, 0.3, 1), -5, [hp(34), lp(120, slope=24)])], seed=4321, master=[hp(32), shaper(4), rev(0.4, 0.1, 800)], duration=6000)
    p["master"]["loop"] = True
    return p


@group("tree_rush", 1, -17)
def _(i, k):
    # A crown swept through the air: a roar of wind with thousands of leaves tearing at it
    r = random.Random(4330)
    p = patch("", [L("leaves", parts("burst", uneven(r, 5000, 260, 700, 1500), (900, 7000), (2, 12), q=0.8, jitter=15), uneven(r, 5000, 300, 0.6, 1), -1, [hp(500)]),
                   L("air", noise("pink"), uneven(r, 5000, 340, 0.6, 1), 1, [bp({"random": {"rate_hz": 1.5, "depth": 150}, "base": 480}, 0.4), flutter(8, 4)]),
                   L("roar", noise("brown"), uneven(r, 5000, 380, 0.55, 1), 1, [hp(45), lp(210, slope=24), flutter(5, 4)])], seed=4331, master=[hp(38)], duration=5000)
    p["master"]["loop"] = True
    return p


@group("tree_break", 4, -15)
def _(i, k):
    # A length of trunk snapped across, each clip another way: clean through; torn first and then gone; thick and slow; and one
    # that splinters all along the grain
    r = random.Random(4340 + i)
    if i == 0:
        layers = crack("snap", 0, 1.15, 0, 1, 0.7) + [tearing("bits", r, 40, 520, 90, -6)]
    elif i == 1:
        layers = [tearing("strain", r, 0, 130, 420, 3, (300, 3000), env([(0, 0.3), (95, 1), (130, 0)], "linear"))] + crack("snap", 90, 1.0, 0) + [tearing("bits", r, 130, 700, 70, -3, (500, 5000))]
    elif i == 2:
        layers = crack("snap", 0, 1.7, 0, 4) + [tearing("fibers", r, 90, 1000, 110, -1, (170, 1900))]
    else:
        layers = crack("snap", 0, 0.85, 0, 0) + crack("again", 74, 1.2, -3, 2) + [tearing("grain", r, 20, 850, 300, 1, (500, 5600)), tearing("bits", r, 500, 700, 28, -4, (900, 5200))]
    return patch("", layers, seed=4341 + i, master=[hp(34), shaper(6), rev(0.5, 0.1, 1000)])


@group("tree_crash", 3, -15)
def _(i, k):
    # The trunk and its crown on the ground: a heavy blow, a hundred boughs snapping for most of a second under it, then branches,
    # soil and leaves raining down and settling. The ground's own boom is tree_boom, played with it by size
    r = random.Random(4300 + i)
    late = sorted(round(130 + 720 * r.random()) for _ in range(4))
    layers = crack("trunk", 25, 1.6, 0, 3)
    for n, at in enumerate(late):
        layers += crack(f"bough{n}", at, 0.55 + 0.5 * r.random(), -7 - 4 * r.random())[:-1]  # no weight under a bough
    return patch("", layers + [
        tearing("boughs", r, 0, 1000, 420, 4, (200, 4200), env([(0, 0.5), (90, 1), (520, 0.75), (1000, 0)], "linear")),
        L("crush", noise("pink"), uneven(r, 1150, 60, 0.2, 1, 0.95), 0, [bp(env([(0, 1500), (1100, 520)]), 0.35)]),
        boughs(0, 1 + i, -9, 6, 700), boughs(240, 4 - i, -7, 5, 640), boughs(560, 5 - i, -10, 4, 800),
        earth(40, 1 + i, -10, 2, 800), clods("soil", 260, 1700, 120, 0),
        tearing("debris", r, 700, 2300, 46, 7, (170, 2600), env([(0, 0.4), (250, 1), (1400, 0.35), (2300, 0)], "linear")),
        dry_leaves("crown", 0, 1500, 700, 0, (800, 5600)), dry_leaves("settle", 700, 2900, 420, 4, (1100, 6000)),
    ], seed=4301 + i, master=[hp(34), shaper(5), rev(0.6, 0.12, 1500)])


@group("tree_boom", 2, -19)
def _(i, k):
    # The ground under a big trunk, felt more than heard: 30-90 Hz for a second and a half, a dense 90-250 Hz body for speakers that
    # have no lows, and the trunk's one heavy bounce
    bounce = 330 + 120 * i
    ground = lambda id, at, ms, gain: [L(f"{id}_deep", noise("brown"), env([(0, 0), (14, 1), (ms * 0.35, 0.5), (ms, 0)]), gain + 6, [hp(28), lp(88, slope=24), flutter(7, 3)], start=at),
                                       L(f"{id}_body", noise("pink"), env([(0, 0), (6, 1), (ms * 0.2, 0.45), (ms * 0.7, 0)]), gain + 2, [hp(90), lp(235, slope=24), flutter(17, 5)], start=at)]
    return patch("", ground("blow", 0, 1900, 0) + ground("bounce", bounce, 1300, -7), seed=4351 + i, master=[hp(26), shaper(6), rev(0.7, 0.14, 1700)])


# ---------------------------------------------------------------- status effects
@group("effect_harm", 2, -23)
def _(i, k):
    # Something takes hold: a dull swell that sinks, nothing musical in it
    return patch("", [breath("swell", 0, 520, 900, 380, 0, 1.4, (17, 6), 0.2), L("body", noise("brown"), env([(0, 0), (60, 1), (460, 0)]), -1, [bp(env([(0, 330), (460, 170)]), 1.4)]),
                      L("prickle", parts("burst", env([(0, 160), (380, 0)]), (900, 3600), (2, 10), q=2), env([(0, 1), (400, 0)], "linear"), -10)], seed=4401 + i, master=[hp(90), rev(0.2, 0.1, 380)])


@group("effect_boon", 2, -23)
def _(i, k):
    # The same swell the other way up, with a soft glassy fifth in it
    return patch("", [breath("lift", 0, 560, 480, 1500, -2, 1.3, (15, 4), 0.55), *glass("low", 392, [(90, 0, 0)], -6, 0.5), *glass("high", 587, [(190, 0, 0)], -8, 0.5)], seed=4406 + i, master=[hp(160), rev(0.28, 0.16, 700)])


@group("effect_end", 2, -27)
def _(i, k):
    return patch("", [breath("sigh", 0, 460, 900 + 80 * k, 520, 0, 1.0, (12, 4), 0.15), L("dust", parts("burst", env([(0, 90), (330, 0)]), (1500, 5200), (2, 8), q=2), env([(0, 1), (360, 0)], "linear"), -12)],
                 seed=4411 + i, master=[hp(180), rev(0.2, 0.1, 380)])


@group("effect_tick", 3, -29)
def _(i, k):
    # A small sick pulse, like a heartbeat with a sting in it: two soft beats, no blow
    beat = env([(0, 0), (14, 1), (95, 0)])
    return patch("", [hits("beat", noise("brown"), [(0, 0), (150 + 8 * i, -4)], 0, beat, [bp(170 + 12 * k, 1.4)]), breath("sting", 10, 260, 900, 1700 + 120 * k, -11, 1.4, (30, 7), 0.2)],
                 seed=4416 + i, master=[hp(80), lp(3200), rev(0.12, 0.06, 200)])


@group("effect_burn", 3, -28)
def _(i, k):
    # A lick of flame
    return patch("", [breath("lick", 0, 330, 420, 1050 + 90 * k, 0, 0.8, (24, 8), 0.25), L("ticks", parts("click", env([(0, 70), (300, 6)]), (1400, 6200), (1, 5), jitter=14), env([(0, 1), (330, 0)], "linear"), -3)],
                 seed=4421 + i, master=[hp(150), rev(0.1, 0.04, 160)])


@group("respawn", 1, -20)
def _(i, k):
    # Breath coming back: a long rise out of the dark, a warm chord opening at its top
    return patch("", [breath("rise", 0, 1500, 240, 1500, -1, 0.8, (9, 3), 0.72), L("deep", noise("brown"), env([(0, 0), (800, 1), (1500, 0)], "linear"), -4, [bp(170, 1.0)]),
                      *glass("root", 294, [(820, 0, 0)], -5, 0.8), *glass("fifth", 440, [(960, 0, 0)], -6, 0.8), *glass("top", 587, [(1120, 0, 0)], -8, 0.9)], seed=4431, master=[hp(80), rev(0.45, 0.24, 1500)])


# ---------------------------------------------------------------- the shaft-driven machines
# One loop a kind of work, played faster and slower with the speed of the shaft (AudioConfig.MachinePitch*). All of them low and
# soft-edged: a workshop runs for hours
@group("machine_gears", 1, -26)
def _(i, k):
    # Wooden cogs meshing and an axle turning in its greased bearing
    return machine([L("cogs", parts("burst", 11, (330, 1200), (7, 20), q=2.2, reg=0.93, jitter=5, spread=0.2), None, 0, [{"type": "resonator", "material": "wood", "size": 0.4, "damping": 0.75, "mix": 0.5}]),
                    L("axle", noise("brown"), None, 0, [bp(230, 1.0), {"type": "gain", "db": {"lfo": {"hz": 1, "depth": 3}, "base": 0}}]), creak("bearing", 900, 420, -14, 24, 40, (300, 1000))], 4501, 4000)


@group("machine_saw", 1, -25)
def _(i, k):
    # A frame saw going through a log: two strokes a second, the teeth heard as grain and never as a whine
    strokes = {"type": "gain", "db": {"lfo": {"hz": 2, "depth": 9}, "base": -5}}
    return machine([L("teeth", parts("burst", 150, (700, 3400), (2, 9), q=1.7, reg=0.35, jitter=9), None, 0, [strokes]), L("cut", noise("pink"), None, -4, [bp(1250, 0.8), flutter(34, 6), strokes]),
                    L("frame", noise("brown"), None, -2, [bp(210, 1.0), {"type": "gain", "db": {"lfo": {"hz": 2, "depth": 4}, "base": 0}}])], 4506, 4000)


@group("machine_stamp", 1, -24)
def _(i, k):
    # Stamps let fall in turn on ore: three uneven dull blows a turn, stone giving under each
    beats = [(n * 500 + (0, 22, -14, 9)[n % 4] + 30, (0, -3, -1.5, -4)[n % 4]) for n in range(8)]
    return machine([hits("blow", noise("pink"), beats, 2, env([(0, 0), (3, 1), (90, 0)]), [bp(260, 0.8)]), hits("stone", noise("pink"), beats, -2, env([(0, 1), (46, 0)]), [stone_body(0.8)]),
                    hits("grit", parts("burst", 420, (900, 3600), (2, 9)), beats, -9, env([(0, 0.4), (20, 1), (170, 0)])), L("axle", noise("brown"), None, -6, [bp(200, 1.0), flutter(5, 3)])], 4511, 4000)


@group("machine_wash", 1, -26)
def _(i, k):
    # Water carried up in paddles and falling back
    return machine([L("run", noise("pink"), None, -3, [bp({"random": {"rate_hz": 2, "depth": 180}, "base": 820}, 0.6), {"type": "gain", "db": {"lfo": {"hz": 1, "depth": 4}, "base": 0}}, flutter(9, 4)]),
                    L("bubbles", parts("bubble", 46, (320, 1700), (9, 42), chirp=5, jitter=12), None, 1), L("deep", noise("brown"), None, -4, [bp(240, 0.9), flutter(2, 4)]),
                    L("drips", parts("bubble", 9, (1200, 3000), (6, 18), chirp=6, jitter=10), None, -8)], 4516, 6000)


@group("machine_steam", 1, -25)
def _(i, k):
    # A slow engine: a soft puff out and a duller one in, its piston rod knocking between
    puffs = [(n * 500 + 20, 0 if n % 2 == 0 else -6) for n in range(8)]
    return machine([hits("puff", noise("pink"), puffs, 0, env([(0, 0), (30, 1), (110, 0.4), (330, 0)]), [bp(900, 0.6), lp(2600)]), hits("chest", noise("brown"), puffs, 0, env([(0, 0), (16, 1), (190, 0)]), [bp(210, 0.9)]),
                    hits("rod", noise("pink"), [(at + 235, db - 4) for at, db in puffs], -5, env([(0, 1), (24, 0)]), [bp(640, 1.4)]), L("boil", noise("brown"), None, -10, [bp(320, 0.8), flutter(11, 4)])], 4521, 4000)


@group("machine_sails", 1, -27)
def _(i, k):
    # Canvas going round overhead: a slow whoosh a blade, the cloth trembling, the post creaking once a turn
    round_ = {"type": "gain", "db": {"lfo": {"hz": 0.75, "depth": 7}, "base": -2}}
    return machine([L("sail", noise("pink"), None, 0, [bp({"lfo": {"hz": 0.75, "depth": 170}, "base": 520}, 0.8), round_]), L("cloth", noise("pink"), None, -10, [bp(1500, 0.7), flutter(15, 8), round_]),
                    creak("post", 2100, 700, -8, 14, 26, (220, 800))], 4526, 8000)


# ---------------------------------------------------------------- fire and lava
@group("campfire_crackle", 1, -25)
def _(i, k):
    # A few sticks burning: single dry snaps with rests between them over the softest breath of flame
    r, snaps, at = random.Random(4601), [], 60
    while at < 8900:
        snaps.append((round(at), -11 * r.random()))
        at += 22 + (1 if r.random() < 0.35 else 11) * 60 * r.random() ** 1.6
    p = patch("", [sticks("snaps", 4602, snaps, 0, 700, 5200, 1700, (3, 12), 12), L("ticks", parts("click", {"random": {"rate_hz": 1.1, "depth": 5}, "base": 5}, (2000, 6500), (1, 5), jitter=18), None, -5),
                   L("flame", noise("brown"), None, -8, [bp({"random": {"rate_hz": 1.6, "depth": 90}, "base": 330}, 0.8), flutter(5, 7)])], seed=4601, master=[shaper(6), rev(0.08, 0.04, 140)], duration=9000)
    p["master"]["loop"] = True
    return p


@group("lava_simmer", 1, -27)
def _(i, k):
    # A lake of rock on the boil: a low slow roll, the skin crackling as it cools, thick bubbles far down. Its hiss is kept under it
    p = patch("", [L("roll", noise("brown"), None, 0, [hp(60), lp(300), flutter(0.9, 5)]), L("swell", noise("pink"), None, -7, [bp({"random": {"rate_hz": 0.7, "depth": 110}, "base": 400}, 0.9), flutter(1.6, 6)]),
                   L("skin", parts("burst", {"random": {"rate_hz": 0.8, "depth": 9}, "base": 13}, (700, 2900), (3, 14), q=1.8, jitter=14), None, -5), L("glop", parts("bubble", 3.2, (120, 420), (40, 110), chirp=4, jitter=9), None, 0),
                   L("hiss", noise("pink"), None, -20, [bp(2400, 0.6), flutter(1.2, 7)])], seed=4606, master=[lp(4200), rev(0.2, 0.08, 400)], duration=11000)
    p["master"]["loop"] = True
    return p


# ---------------------------------------------------------------- the Charred province's beasts and the sea jellyfish
@group("scorchback_roll", 1, -23)
def _(i, k):
    # A ball of plates over cinder ground
    return machine([L("weight", noise("brown"), None, 0, [hp(60), lp(260, slope=24), flutter(7, 6)]), L("plates", parts("burst", 26, (420, 1900), (5, 18), q=2, reg=0.6, jitter=9), None, -1, [stone_body(0.9, 0.6)]),
                    L("cinder", parts("burst", 120, (1100, 4200), (1, 7), jitter=13), None, -9)], 4701, 3000)


@group("scorchback_impact", 3, -16)
def _(i, k):
    return patch("", [recorded("plates", f"hit_rock_{1 + i % 2}", 0, -7 + i, 0, 200, None, (24, 0)[i % 2], 1), L("shell", noise("pink"), env([(0, 1), (70, 0)]), 2, [stone_body(0.75 + 0.05 * k)]), thud(150 + 12 * k, 190, 1),
                      L("chips", parts("burst", env([(0, 420), (320, 0)]), (700, 3900), (3, 16), q=2), env([(0, 1), (350, 0)], "linear"), -6, start=20)], seed=4706 + i, master=[hp(60), shaper(6), rev(0.22, 0.09, 420)])


@group("scorchback_bask", 2, -20)
def _(i, k):
    # Content on hot ground: a long low rumble out of a heavy chest, stone shifting on stone as it settles
    return patch("", [recorded("bellow", f"dire_boar_ambient_{2 + 2 * i}", 0, -14, 0, 1300), recorded("again", f"dire_boar_ambient_{1 + i}", 780, -16, -4, 1100), breath("air", 500, 1100, 300, 560, -12, 0.8),
                      rub("plates", 120, 900, 90, -10, 0.8, 1700)], seed=4711 + i, master=[hp(55), rev(0.26, 0.1, 600)])


@group("salamander_hiss", 3, -19)
def _(i, k):
    # Reared up: a wet throat opening, then the breath forced through it, breaking up at the end
    return patch("", [recorded("throat", f"dire_boar_ambient_{1 + i}", 0, 4, -1, 330, [bp(1100, 0.8), shaper(5)]), breath("hiss", 60, 640, 1100, 2700 + 200 * k, 1, 1.9, (27, 11), 0.3), breath("mouth", 40, 600, 600, 1250, -1, 2.6, (27, 9), 0.35),
                      rattle("rattle", 330, 330, -3, 38, 24, (500, 1900))], seed=4716 + i, master=[hp(220), lp(6200), rev(0.16, 0.07, 280)])


@group("fire_wisp_crackle", 1, -26)
def _(i, k):
    # A flame that hovers: a breathy flutter and sparse dry ticks, higher than wood alight and without its pops
    p = patch("", [L("flame", noise("pink"), None, 0, [bp({"random": {"rate_hz": 2.2, "depth": 210}, "base": 640}, 1.0), flutter(9, 9)]), L("draft", noise("brown"), None, -5, [bp(260, 0.9), flutter(5, 6)]),
                   L("ticks", parts("click", {"random": {"rate_hz": 1.7, "depth": 9}, "base": 11}, (2200, 7800), (1, 4), jitter=17), None, -2)], seed=4721, master=[rev(0.16, 0.07, 280)], duration=6000)
    p["master"]["loop"] = True
    return p


@group("firebolt_cast", 3, -19)
def _(i, k):
    return patch("", [breath("whoof", 0, 460, 320, 1500 + 120 * k, 1, 0.7, (33, 8), 0.2), thud(260, 90, -3), L("spit", noise("crackle", env([(0, 3200), (320, 200)])), env([(0, 1), (360, 0)]), -5, [bp(2300, 0.7)]),
                      L("sparks", parts("click", env([(0, 220), (420, 0)]), (2000, 7600), (1, 5), jitter=14), env([(0, 1), (440, 0)], "linear"), -6)], seed=4726 + i, master=[hp(120), rev(0.18, 0.08, 340)])


@group("firebolt_impact", 3, -18)
def _(i, k):
    return patch("", [L("burst", noise("pink"), env([(0, 0), (3, 1), (150, 0)]), 2, [bp(env([(0, 1300 + 90 * k), (150, 420)]), 0.6)]), thud(190 + 14 * k, 130, 0), L("spit", noise("crackle", env([(0, 4200), (420, 260)])), env([(0, 1), (460, 0)]), -3, [bp(1900, 0.6)]),
                      L("embers", parts("click", env([(0, 240), (700, 0)]), (1500, 7200), (1, 6), jitter=16), env([(0, 1), (740, 0)], "linear"), -3, start=20), breath("gone", 60, 620, 900, 420, -11, 0.7)],
                 seed=4731 + i, master=[hp(90), shaper(4), rev(0.22, 0.09, 420)])


@group("jellyfish_sting", 3, -21)
def _(i, k):
    # Under water: tentacles lashing round, a prickle of stings and a few bubbles
    return patch("", [breath("lash", 0, 240, 420, 1500 + 120 * k, 0, 1.0, (40, 6), 0.4), recorded("wet", f"squish_{2 + i}", 90, -3, -1, 260, [hp(220), lp(3200)], 0, 2),
                      L("prickle", parts("burst", env([(0, 700), (220, 0)]), (1700, 5600), (1, 6), q=2.4), env([(0, 1), (240, 0)]), -3, start=95), L("bubbles", parts("bubble", env([(0, 55), (420, 0)]), (420, 1500), (12, 44), chirp=6), env([(0, 1), (440, 0)], "linear"), -4, start=110)],
                 seed=4736 + i, master=[hp(150), lp(6000), rev(0.2, 0.1, 340)])


# ---------------------------------------------------------------- weather and caves
@group("thunder_near", 2, -15)
def _(i, k):
    # Overhead: a dry crack along the stroke, then the roll of its far ends for seconds
    r = random.Random(4800 + i)
    rolls = [L(f"roll{n}", noise("brown"), env([(0, 0), (190, 1), (1000 + 400 * r.random(), 0)]), 2 - 1.6 * n, [hp(45), lp(420 - 34 * n, slope=24), flutter(6, 6)], start=round(120 + 500 * n + 160 * r.random())) for n in range(8)]
    return patch("", [L("crack", noise("pink"), env([(0, 0), (12, 0.8), (110, 0.5), (190, 1), (420, 0.35), (900, 0)]), 0, [bp(620 + 60 * k, 0.4), flutter(19, 7)]),
                      L("boom", noise("brown"), env([(0, 0), (60, 1), (1500, 0)]), 4, [hp(45), lp(300, slope=24), flutter(8, 5)])] + rolls, seed=4801 + i, master=[hp(40), shaper(4), rev(0.8, 0.26, 3000)])


@group("thunder_far", 3, -20)
def _(i, k):
    # Beyond the hills: the same stroke with its crack worn off, swell running into swell and dying away
    r = random.Random(4810 + i)
    rolls = [L(f"roll{n}", noise("brown"), env([(0, 0), (240, 1), (1300 + 500 * r.random(), 0)]), 1 - 1.5 * n - 2 * r.random(), [hp(45), lp(330 - 24 * n, slope=24), flutter(6, 6)], start=round((420 + 90 * r.random()) * n)) for n in range(9)]
    return patch("", [L("stroke", noise("pink"), env([(0, 0), (60, 1), (500, 0.4), (1400, 0)]), -9, [bp(380 + 30 * k, 0.5), flutter(13, 7)]), L("boom", noise("brown"), env([(0, 0), (120, 1), (1900, 0)]), 3, [hp(45), lp(230, slope=24), flutter(7, 5)])] + rolls,
                 seed=4811 + i, master=[hp(40), rev(0.85, 0.3, 3400)])


def blowing(layers, seed, ms):
    p = patch("", layers, seed=seed, master=[], duration=ms)
    p["master"]["loop"] = True
    return p


gusts = lambda rate, depth, base=0: {"type": "gain", "db": {"random": {"rate_hz": rate, "depth": depth}, "base": base}}


@group("ambience/wind", 1, -21)
def _(i, k):
    # Wind over open country: long swells, a hollow moan coming and going, never the steady hiss of rain
    return blowing([L("body", noise("pink"), None, 0, [hp(80), lp({"random": {"rate_hz": 0.25, "depth": 260}, "base": 620}), gusts(0.22, 7, -2)]), L("moan", noise("pink"), None, -3, [bp({"random": {"rate_hz": 0.3, "depth": 90}, "base": 370}, 4.5), gusts(0.3, 9, -3)], pan=-0.25),
                    L("high", noise("pink"), None, -9, [bp({"random": {"rate_hz": 0.35, "depth": 160}, "base": 740}, 5), gusts(0.4, 11, -5)], pan=0.3), L("air", noise("pink"), None, -17, [bp(2100, 0.6), gusts(0.5, 9, -3)])], 4821, 16000)


@group("ambience/cave_wind", 1, -24)
def _(i, k):
    # Air drawn through deep passages: the rock's own low notes, swelling one after another
    return blowing([L(f"hall{n}", noise("pink"), None, -2.5 * n, [bp({"random": {"rate_hz": 0.2, "depth": hz * 0.04}, "base": hz}, 6), gusts(0.17 + 0.05 * n, 10, -3)], pan=pan) for n, (hz, pan) in enumerate(((148, 0), (221, -0.4), (334, 0.45), (497, -0.2)))]
                   + [L("dark", noise("brown"), None, -3, [hp(55), lp(190), gusts(0.2, 5)]), L("breath", noise("pink"), None, -17, [bp(900, 0.7), gusts(0.3, 9, -3)])], 4826, 16000)


@group("cave_drip", 4, -25)
def _(i, k):
    # One drop into a shallow pool in a big hollow place, once with a second behind it
    hz = (980, 1240, 820, 1420)[i]
    drop = lambda at, tune, gain: [L(f"drop{at}", {"type": "osc", "shape": "sine", "hz": env([(0, hz * tune), (18, hz * tune * 0.84), (70, hz * tune * 1.5)])}, env([(0, 0), (3, 1), (34, 0.4), (90, 0)]), gain, start=at),
                                   L(f"tick{at}", noise("pink"), env([(0, 1), (9, 0)]), gain - 1, [bp(2900, 0.8)], start=at)]
    return patch("", drop(0, 1, 0) + (drop(210, 1.22, -8) if i % 2 else []), seed=4831 + i, master=[hp(300), rev(0.75, 0.34, 1900)])


# ---------------------------------------------------------------- the Magma Elemental
def molten(id, at, ms, gain, hz=(130, 620)):
    """Lava thrown and falling back: thick slow bubbles in a low wash."""
    return [L(id, parts("bubble", env([(0, 48), (ms * 0.4, 22), (ms, 0)]), hz, (34, 120), chirp=4, jitter=9), env([(0, 1), (ms, 0)], "linear"), gain, start=at),
            L(id + "_wash", noise("brown"), env([(0, 0), (ms * 0.12, 1), (ms, 0)]), gain + 1, [bp(env([(0, 260), (ms * 0.3, 470), (ms, 210)]), 0.7), flutter(13, 6)], start=at)]


def seethe(id, at, ms, gain, hz=2300):
    return L(id, noise("pink"), env([(0, 0), (ms * 0.12, 1), (ms, 0)]), gain, [bp(env([(0, hz), (ms, hz * 0.6)]), 0.6), flutter(21, 6)], start=at)


@group("magma_roar", 2, -14)
def _(i, k):
    # A mountain opening its mouth: the boar's squeals an octave and a half down through rock, lava boiling in the throat
    return patch("", [recorded("roar", f"dire_boar_hit_{3 + i}", 0, -17 + i, 0, 2300, skip=100), recorded("under", "dire_boar_death_2", 80, -19, -2, 2300, skip=120), L("rock", noise("brown"), env([(0, 0), (260, 1), (1700, 0.7), (2300, 0)], "linear"), -3, [bp(140, 0.8), flutter(19, 8)]),
                      rub("jaw", 0, 700, 110, -9, 0.6, 1500), seethe("heat", 200, 2000, -13)] + molten("throat", 250, 1900, -7), seed=4901 + i, master=[hp(45), shaper(5), rev(0.5, 0.16, 1600)])


@group("magma_slam", 3, -15)
def _(i, k):
    # A fist of half-set rock: a dead weight, its crust breaking, melt thrown out of the cracks
    return patch("", [thud(115 + 8 * k, 300, 2), recorded("rock", f"hit_rock_{1 + i % 2}", 0, -13, 0, 260, None, (24, 0)[i % 2], 1), recorded("crust", f"break_stone_{1 + i}", 10, -7, -3, 520, attack=1),
                      L("ground", noise("brown"), env([(0, 0), (8, 1), (460, 0)]), -2, [hp(50), lp(240, slope=24)]), seethe("spit", 40, 560, -11)] + molten("melt", 60, 700, -7), seed=4906 + i, master=[hp(45), shaper(6), rev(0.34, 0.12, 800)])


@group("magma_surge", 2, -17)
def _(i, k):
    # A wave of lava rushing by
    return patch("", [breath("rush", 0, 1200, 180, 720 + 60 * k, 1, 0.6, (14, 7), 0.4), L("low", noise("brown"), env([(0, 0), (380, 1), (1200, 0)], "linear"), 0, [hp(50), lp(280, slope=24), flutter(9, 5)]), seethe("heat", 120, 1000, -9, 1900)] + molten("roll", 160, 1000, -5),
                 seed=4911 + i, master=[hp(50), shaper(3), rev(0.32, 0.11, 700)])


@group("magma_erupt", 2, -16)
def _(i, k):
    # A column let go under pressure
    return patch("", [thud(140, 220, 0), breath("jet", 0, 1100, 300, 1500 + 120 * k, 1, 0.5, (36, 8), 0.14), L("low", noise("brown"), env([(0, 0), (30, 1), (900, 0)]), 1, [hp(50), lp(320, slope=24), flutter(16, 6)]),
                      L("gobs", parts("burst", env([(200, 0), (420, 150), (1300, 0)]), (260, 1500), (9, 34), q=1.6), env([(0, 0), (300, 1), (1350, 0)], "linear"), -3)] + molten("fall", 500, 900, -6), seed=4916 + i, master=[hp(48), shaper(5), rev(0.34, 0.12, 850)])


@group("magma_bomb", 2, -17)
def _(i, k):
    # A gob of melt lands and spreads, spitting
    return patch("", [recorded("splat", f"squish_{5 + i}", 0, -10, 1, 420, [hp(90), lp(2600)], 0, 1), thud(170 + 14 * k, 150, 1), seethe("spit", 25, 800, -7, 2600), L("bits", parts("burst", env([(0, 260), (420, 0)]), (500, 2600), (4, 18), q=1.8), env([(0, 1), (450, 0)], "linear"), -5)]
                 + molten("spread", 30, 480, -4), seed=4921 + i, master=[hp(60), shaper(5), rev(0.24, 0.09, 480)])


@group("magma_gurgle", 3, -18)
def _(i, k):
    # The lake opening or closing over something huge
    return patch("", [L("gulp", noise("brown"), env([(0, 0), (120, 1), (700, 0)]), 1, [bp(env([(0, 130), (300, 320 + 30 * k), (700, 160)]), 1.2)])] + molten("glug", 40, 1250, 0, (95, 430)) + [seethe("breath", 200, 1100, -13, 1500)],
                 seed=4926 + i, master=[hp(48), lp(3200), rev(0.32, 0.12, 750)])


@group("magma_melt", 1, -17)
def _(i, k):
    # Its death: four seconds of a body running down into the lake, long thick hisses and one last glug
    return patch("", [seethe("hiss", 0, 3600, -5, 2500), seethe("hiss2", 900, 2600, -8, 1600), L("sag", noise("brown"), env([(0, 0), (900, 1), (2800, 0.7), (4100, 0)], "linear"), -1, [bp(env([(0, 260), (4100, 120)]), 0.9), flutter(6, 6)]),
                      recorded("groan", "dire_boar_death_1", 100, -20, -5, 2600, skip=230)] + molten("run", 200, 3300, -2, (110, 520)) + molten("glug", 3300, 900, 2, (80, 260)), seed=4931, master=[hp(45), shaper(3), rev(0.4, 0.14, 1200)])


# ---------------------------------------------------------------- the Codex Arcana
def leaf_of_paper(at, ms, gain, top=4200):
    """A stiff page moved: a light sweep of air with the paper's own crinkle on it."""
    return [L(f"sweep{at}", noise("pink"), env([(0, 0), (ms * 0.45, 1), (ms, 0)], "linear"), gain, [bp(env([(0, 1300), (ms * 0.6, top), (ms, 2100)]), 0.9), flutter(38, 7)], start=at),
            L(f"crinkle{at}", parts("burst", env([(0, 60), (ms * 0.5, 260), (ms, 0)]), (1500, 6500), (1, 6), q=2, jitter=13), env([(0, 0.5), (ms * 0.5, 1), (ms, 0)], "linear"), gain - 3, start=at)]


@group("quill_scratch", 1, -28)
def _(i, k):
    # A nib on rough paper: short strokes with lifts between them, none as long as the last
    r, strokes, at = random.Random(4951), [], 40
    while at < 5500:
        ms = 70 + 210 * r.random()
        strokes.append(L(f"stroke{len(strokes)}", {"type": "friction", "rate_hz": env([(0, 240 + 160 * r.random()), (ms, 430 + 200 * r.random())], "linear"), "roughness": 0.6, "grain_ms": [0.1, 0.7], "cascade": 0.3, "gain_jitter_db": 9},
                         env([(0, 0), (12, 1), (ms * 0.8, 0.7), (ms, 0)], "linear"), -5 * r.random(), [hp(900), bp(2700 + 900 * r.random(), 0.7)], start=round(at)))
        at += ms + 40 + (260 if r.random() < 0.2 else 70) * r.random()
    p = patch("", strokes, seed=4951, master=[lp(6500), rev(0.06, 0.03, 120)], duration=6000)
    p["master"]["loop"] = True
    return p


@group("page_turn", 3, -25)
def _(i, k):
    return patch("", leaf_of_paper(0, 300 + 30 * i, 0, 4000 + 300 * k) + [thud(420, 45, -9, "settle", 290 + 30 * i)], seed=4956 + i, master=[hp(250), rev(0.08, 0.04, 140)])


@group("book_open", 1, -22)
def _(i, k):
    # A thick leather cover laid back, then its pages falling after it
    return patch("", [creak("spine", 0, 260, -4, 34, 62, (320, 1300)), thud(230, 120, 1, "cover", 210), L("board", noise("pink"), env([(0, 1), (50, 0)]), -3, [bp(620, 1.0)], start=210)] + leaf_of_paper(250, 330, -5), seed=4961, master=[hp(90), rev(0.12, 0.06, 220)])


@group("book_close", 1, -21)
def _(i, k):
    return patch("", leaf_of_paper(0, 190, -6) + [thud(200, 150, 2, "cover", 170), L("board", noise("pink"), env([(0, 1), (60, 0)]), -1, [bp(540, 0.9)], start=170), L("puff", noise("pink"), env([(0, 0), (30, 1), (200, 0)]), -14, [bp(1100, 0.6)], start=175), creak("clasp", 270, 110, -11, 60, 40, (500, 1900))],
                 seed=4962, master=[hp(85), rev(0.12, 0.06, 220)])


@group("study_note", 2, -24)
def _(i, k):
    # A thing written down: a last flourish of the nib and two small glass notes
    return patch("", [L("flourish", {"type": "friction", "rate_hz": env([(0, 260), (230, 620)], "linear"), "roughness": 0.6, "grain_ms": [0.1, 0.7], "cascade": 0.3, "gain_jitter_db": 8}, env([(0, 0), (20, 1), (230, 0)], "linear"), 2, [hp(900), bp(3000, 0.7)]),
                      *glass("note", (392, 440)[i], [(230, 0, 0), (330, 7, -4)], -8, 0.6), breath("air", 180, 520, 700, 1500, -13, 0.8)], seed=4966 + i, master=[hp(200), rev(0.3, 0.16, 700)])


@group("aspect_learned", 1, -20)
def _(i, k):
    # Three soft glass notes rising, the last left to ring, over a breath of the gas itself
    return patch("", [*glass("a", 392, [(0, 0, 0)], -3, 0.7), *glass("b", 587, [(170, 0, 0)], -3, 0.8), *glass("c", 880, [(350, 0, 0)], -5, 1.0), breath("air", 0, 1300, 700, 2300, -12, 0.8, (10, 4), 0.4)], seed=4971, master=[hp(160), rev(0.45, 0.22, 1500)])


# ---------------------------------------------------------------- the arcana works
@group("alembic_simmer", 1, -26)
def _(i, k):
    # A slow boil in copper under glass: round bubbles of every size and the steam feeding it
    return machine([L("boil", parts("bubble", {"random": {"rate_hz": 1.3, "depth": 9}, "base": 21}, (240, 950), (18, 62), chirp=4, jitter=10), None, 0), L("fine", parts("bubble", 30, (900, 2400), (6, 20), chirp=5, jitter=12), None, -9),
                    L("copper", noise("brown"), None, -3, [bp(270, 1.4), flutter(5, 4)]), L("steam", noise("pink"), None, -18, [bp(2600, 0.7), flutter(3, 5)])], 4981, 7000)


@group("alembic_stir", 2, -22)
def _(i, k):
    # A rod round the inside of the glass: gas swirling, and the glass answering once or twice
    return patch("", [breath("swirl", 0, 900, 620, 1700 + 120 * k, 0, 1.6, (7, 5), 0.4), breath("back", 300, 800, 900, 1300, -5, 2.0, (6, 6), 0.5), *glass("touch", 1180 + 90 * i, [(60, 0, 0), (520, 0, -5)], -8, 0.3),
                      L("mist", parts("bubble", env([(0, 24), (800, 0)]), (700, 2000), (10, 30), chirp=6), env([(0, 1), (850, 0)], "linear"), -9)], seed=4986 + i, master=[hp(200), rev(0.26, 0.14, 620)])


@group("gas_hiss", 3, -28)
def _(i, k):
    # A breath of gas through a narrow pipe
    return patch("", [breath("hiss", 0, 760 + 60 * i, 1500, 2500 + 200 * k, 0, 0.8, (18, 4), 0.3), breath("pipe", 0, 700, 420, 520, -4, 4.0, (9, 4), 0.35)], seed=4991 + i, master=[hp(200), rev(0.12, 0.06, 220)])


# ---------------------------------------------------------------- oil
@group("oil_fill", 2, -22)
def _(i, k):
    # Thick stuff let into a bucket: a few slow deep glugs that rise as it fills
    glugs = [(0, 0), (190 + 12 * i, -1), (360, -3), (510 + 14 * i, -6)]
    return patch("", [L(f"glug{n}", noise("brown"), env([(0, 0), (34, 1), (165, 0)]), db + 3, [bp(env([(0, 170 + 22 * n), (150, 330 + 40 * n + 20 * k)]), 2.4)], start=at) for n, (at, db) in enumerate(glugs)]
                 + [L("glop", parts("bubble", env([(0, 26), (650, 0)]), (170, 560), (30, 95), chirp=5, jitter=8), env([(0, 1), (680, 0)], "linear"), -2), L("bucket", noise("pink"), env([(0, 1), (40, 0)]), -9, [bp(760, 1.6)])],
                 seed=5001 + i, master=[hp(80), lp(2400), rev(0.12, 0.06, 220)])


@group("oil_pour", 2, -22)
def _(i, k):
    # One heavy rope of it folding onto itself
    return patch("", [L("rope", noise("brown"), env([(0, 0), (90, 1), (700, 0.6), (1000, 0)], "linear"), 1, [bp({"random": {"rate_hz": 5, "depth": 70}, "base": 300 + 20 * k}, 1.3), flutter(8, 6)]),
                      L("fold", parts("bubble", env([(0, 12), (400, 26), (1000, 0)]), (180, 640), (28, 90), chirp=4, jitter=9), env([(0, 0.5), (300, 1), (1020, 0)], "linear"), 0), L("lap", noise("pink"), env([(0, 0), (60, 1), (420, 0)]), -10, [bp(700, 0.7)], start=80)],
                 seed=5006 + i, master=[hp(80), lp(2400), rev(0.12, 0.06, 220)])


@group("oil_splash", 3, -20)
def _(i, k):
    # A body into oil: a flat heavy slap, the stuff closing over it, no spray
    return patch("", [L("slap", noise("pink"), env([(0, 0), (6, 1), (120, 0)]), 2, [bp(430 + 40 * k, 0.7)]), thud(170, 180, 1), L("close", noise("brown"), env([(0, 0), (150, 1), (620, 0)]), 1, [bp(env([(0, 150), (330, 360 + 30 * k), (620, 200)]), 1.6)], start=70),
                      L("glop", parts("bubble", env([(0, 34), (800, 0)]), (150, 620), (34, 110), chirp=5, jitter=9), env([(0, 1), (840, 0)], "linear"), 0, start=90)], seed=5011 + i, master=[hp(65), lp(2200), rev(0.18, 0.08, 340)])


@group("oil_exit", 2, -22)
def _(i, k):
    # Pulled out again: it stretches, lets go with a sticky pop and drips
    return patch("", [recorded("stretch", f"squish_{3 + i}", 0, -7, -3, 330, [hp(100), lp(1900)], 0, 20), L("pop", {"type": "osc", "shape": "sine", "hz": env([(0, 130 + 14 * k), (80, 330 + 30 * k)])}, env([(0, 0), (12, 1), (90, 0)]), -11, start=230),
                      L("lip", noise("pink"), env([(0, 0), (4, 1), (60, 0)]), 0, [bp(560, 0.8)], start=232), L("drips", parts("bubble", env([(0, 11), (700, 0)]), (240, 780), (24, 70), chirp=5, jitter=9), env([(0, 1), (740, 0)], "linear"), -2, start=280)],
                 seed=5016 + i, master=[hp(80), lp(2400), rev(0.14, 0.07, 260)])


only = set(sys.argv[1:])
for name, builders in G.items():
    if only and name not in only:
        continue
    for i, build in enumerate(builders):
        p = build()
        clip = p["name"]
        os.makedirs(os.path.dirname(os.path.join(OUT, clip)), exist_ok=True)
        with open(os.path.join(OUT, clip + ".json"), "w", encoding="utf-8", newline="\r\n") as f:
            json.dump(p, f, indent=2)
            f.write("\n")
        print("wrote", clip)
