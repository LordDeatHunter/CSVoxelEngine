"""Author of the sfx patches in this folder: builds every <clip>.json from the recipes and layers below.

    SFXER_HOME=<sfxer checkout> python -I tools/sfx-patches/make_patches.py [group ...]

Needs the sfxer checkout (built with `bun run build`) only for the groups that start from one of its recipes.
Running it overwrites the named groups' patches (all of them without names), so a patch that was tuned by hand in
its JSON is lost: tune here instead, or leave that group out. Then render with render.py."""
import json, os, subprocess, sys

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
    if isinstance(rate, dict):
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


@group("break_glass", 3, -17)
def _(i, k):
    # After CC0 references (freesound 540451, 566448): the energy sits at 2-8 kHz (centroid ~5 kHz, little above
    # 10 kHz), it is part tonal, and shards land again and again over the half second after the crash
    shard = lambda at, size, gain: L(f"shard{at}", modal("glass", size, 0.95, 0.45, modes=24), gain=gain, start=at)
    return patch("", [
        L("crash", modal("glass", 0.42 + 0.04 * k, 1.0, 0.3, modes=48), gain=-2),
        L("burst", noise(), env([(0, 0), (1.5, 1), (30, 0.4), (130, 0)]), 0, [bp(4600 + 300 * k, 0.5)]),
        L("crunch", noise("crackle", env([(0, 5000), (320, 400)])), env([(0, 0), (2, 1), (340, 0)]), -3, [bp(5200, 0.5)]),
        shard(120 + 15 * i, 0.26, -6), shard(215 + 10 * i, 0.34, -8), shard(330 - 12 * i, 0.22, -10), shard(430, 0.3, -13),
        L("shards", parts("burst", env([(0, 1200), (90, 500), (480, 0)]), (2200, 8000), (3, 18), q=7, jitter=14),
          env([(0, 0), (2, 1), (300, 0.6), (540, 0)], "linear"), -4),
        L("tinkle", parts("ping", env([(40, 140), (500, 0)]), (2800, 7500), (6, 40), jitter=16),
          env([(0, 1), (540, 0)], "linear"), -11),
    ], seed=111 + i, master=[shaper(4), rev(0.2, 0.1, 380)])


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
    return patch("", [
        L("body", modal("glass", 0.34 + 0.04 * k, 0.85, 0.36, modes=32)),
        click(5600, 5, -8),
        thump(230, 60, -11),
    ], seed=141 + i, master=[rev(0.16, 0.08, 240)])


@group("hit_anvil", 3, -17)
def _(i, k):
    return patch("", [
        L("ring", modal("bell", 0.3 + 0.02 * k, 0.9, 0.72, modes=28), gain=-3),
        L("mass", modal("metal", 0.62, 0.85, 0.85, modes=32)),
        click(4800, 6, -6),
        thump(160, 110, -5),
    ], seed=151 + i, master=[shaper(5), rev(0.18, 0.09, 320)])


# ---------------------------------------------------------------- explosions, fuse, landing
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


@group("land", 2, -20)
def _(i, k):
    return patch("", [
        thud(220 + 20 * k, 100, -1),
        L("slap", noise("pink"), env([(0, 1), (40, 0)]), -2, [bp(600, 0.8)]),
        L("scuff", noise(), env([(0, 1), (60, 0)]), -9, [bp(3600, 0.6)]),
        L("grit", parts("burst", env([(0, 300), (110, 0)]), (800, 5500), (3, 20), q=2), env([(0, 1), (140, 0)]), -3),
    ], seed=181 + i, master=[shaper(3), rev(0.12, 0.06, 170)])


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


@group("bow_shoot", 2, -19)
def _(i, k):
    return patch("", [
        L("string", {"type": "pluck", "hz": 175 + 14 * k, "decay_ms": 190, "brightness": 0.75, "position": 0.12}),
        click(3200, 5, -8),
        L("air", noise("pink"), env([(0, 0), (25, 1), (170, 0)]), -8, [bp(env([(0, 1400), (160, 3800)]), 1.3)], start=8),
        thump(240, 60, -8),
    ], seed=361 + i, master=[trans(3), rev(0.1, 0.05, 150)])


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
    return recipe("door", seed=431 + i, kind="close", material="wood", size=0.5 + 0.05 * k, force=0.45, wetness=0.15)


@group("forge_done", 1, -18)
def _(i, k):
    return patch("", [
        L("ding", modal("bell", 0.2, 0.85, 0.42, hz=1318.5, modes=12)),
        L("fifth", modal("bell", 0.2, 0.7, 0.45, hz=1975.5, modes=8), gain=-6, start=70),
        click(5200, 5, -8),
        L("sparkle", parts("ping", env([(0, 60), (350, 0)]), (3500, 9000), (15, 70)), env([(0, 1), (420, 0)], "linear"), -16),
        thump(220, 70, -10),
    ], seed=441, master=[rev(0.22, 0.12, 520)])


@group("quench", 2, -20)
def _(i, k):
    return patch("", [
        L("hiss", noise(), env([(0, 0), (12, 1), (200, 0.5), (750, 0)]), 0,
          [bp(env([(0, 6500), (700, 2600 + 300 * k)]), 0.8),
           {"type": "gain", "db": {"random": {"rate_hz": 40, "depth": 4}, "base": 0}}]),
        L("boil", parts("bubble", env([(0, 160), (500, 0)]), (500, 2600), (8, 30), chirp=6), env([(0, 1), (560, 0)], "linear"), -8),
        L("plunge", noise("pink"), env([(0, 1), (80, 0)]), -5, [lp(900)]),
    ], seed=451 + i, master=[rev(0.18, 0.09, 320)])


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


only = set(sys.argv[1:])
for name, builders in G.items():
    if only and name not in only:
        continue
    for i, build in enumerate(builders):
        p = build()
        clip = p["name"]
        with open(os.path.join(OUT, clip + ".json"), "w", encoding="utf-8", newline="\r\n") as f:
            json.dump(p, f, indent=2)
            f.write("\n")
        print("wrote", clip)
