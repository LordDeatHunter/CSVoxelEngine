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

G = {}  # group -> list of patch builders (one per variant)


def group(name, count, lufs):
    def deco(fn):
        G[name] = [(lambda i=i: with_lufs(fn(i, K[i]), lufs, f"{name}_{i + 1}" if count > 1 else name)) for i in range(count)]
        return fn
    return deco


# ---------------------------------------------------------------- blocks: place
@group("place_stone", 3, -19)
def _(i, k):
    return patch("", [
        L("body", modal("stone", 0.5 + 0.05 * k, 0.7, 0.12, modes=32), fx=[{"type": "eq", "low_db": 3, "high_db": 1}]),
        click(3000 + 400 * k, 10, -8),
        thump(190, 110, 2),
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
          [lp(env([(0, 1100 + 150 * k), (100, 180)]), 0.8)]),
        thump(260, 100, -6, "pink"),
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
        thump(170, 160, 2),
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
        L("puff", noise("pink"), env([(0, 0), (3, 1), (170, 0)]), 0, [lp(env([(0, 1800 + 200 * k), (150, 220)]), 0.8)]),
        thump(120, 150, -1),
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
        thump(230 + 20 * k, 140, 0, "pink"),
        L("slap", noise("pink"), env([(0, 1), (40, 0)]), -2, [bp(600, 0.8)]),
        L("scuff", noise(), env([(0, 1), (60, 0)]), -12, [bp(4200, 0.8)]),
        L("grit", parts("burst", env([(0, 300), (110, 0)]), (800, 5500), (3, 20), q=2), env([(0, 1), (140, 0)]), -8),
    ], seed=181 + i, master=[shaper(3), rev(0.12, 0.06, 170)])


# ---------------------------------------------------------------- mobs
@group("mob_hit", 3, -17)
def _(i, k):
    return patch("", [
        L("slap", noise("pink"), env([(0, 1), (46, 0)]), 0, [bp(950 + 120 * k, 0.8)]),
        thump(230, 100, 0, "pink"),
        L("cloth", parts("burst", env([(0, 300), (60, 0)]), (700, 3000), (3, 14), q=2), env([(0, 1), (70, 0)]), -9),
        L("smack", noise(), env([(0, 1), (22, 0)]), -9, [bp(3800, 0.8)]),
    ], seed=191 + i, master=[trans(4), shaper(4), rev(0.1, 0.05, 150)])


@group("mob_death", 2, -16)
def _(i, k):
    return patch("", [
        thump(160, 220, 0),
        L("slap", noise("pink"), env([(0, 1), (50, 0)]), -4, [bp(800, 0.9)]),
        L("smack", noise(), env([(0, 1), (24, 0)]), -9, [bp(3600, 0.8)]),
        L("breath", noise("pink"), env([(0, 0), (60, 1), (420, 0)]), -7,
          [bp(env([(0, 900 + 80 * k), (400, 260)]), 1.6)], start=40),
        L("fall", noise("brown"), env([(0, 0), (3, 1), (130, 0)]), -3, [lp(240, slope=24)], start=260 + 30 * i),
        L("fallslap", noise("pink"), env([(0, 1), (30, 0)]), -9, [bp(700, 0.9)], start=260 + 30 * i),
    ], seed=201 + i, master=[shaper(4), rev(0.16, 0.09, 300)])


@group("rock_mob_hit", 2, -17)
def _(i, k):
    return patch("", [
        L("body", modal("stone", 0.62 + 0.05 * k, 0.85, 0.2, modes=36)),
        click(2600, 12, -8),
        thump(170, 140, 2),
        L("knock", noise("pink"), env([(0, 1), (50, 0)]), 0, [bp(480, 1.2)]),
        L("grit", parts("burst", env([(0, 320), (140, 0)]), (900, 4500), (3, 22)), env([(0, 1), (170, 0)]), -11),
    ], seed=211 + i, master=[shaper(8), rev(0.16, 0.08, 240)])


@group("rock_mob_death", 1, -16)
def _(i, k):
    p = recipe("crumble", seed=221, length_ms=800, size=0.55, density=0.6, brightness=0.5)
    p["layers"].append(thump(170, 260, 4))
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
    return L("squeak", {"type": "osc", "shape": "triangle", "hz": hz, "unison": 3, "detune_cents": 18,
                        "pitch_semitones": env([(0, 0), (ms * 0.3, up), (ms, down)], "linear")},
             env([(0, 0), (6, 1), (ms * 0.6, 0.7), (ms, 0)], "linear"), gain,
             [bp(hz * 1.4, 2.5), {"type": "gain", "db": {"random": {"rate_hz": 60, "depth": 3}, "base": 0}}])


@group("small_hit", 2, -19)
def _(i, k):
    return patch("", [
        squeak(1500 + 250 * k, 110, 5, -4, -6),
        L("pat", noise(), env([(0, 1), (28, 0)]), 0, [bp(2600, 0.7)]),
        thump(280, 70, -3),
    ], seed=251 + i, master=[rev(0.1, 0.05, 150)])


@group("small_death", 1, -19)
def _(i, k):
    return patch("", [
        squeak(1700, 260, 3, -12, -5),
        L("pat", noise(), env([(0, 1), (28, 0)]), 0, [bp(2400, 0.7)]),
        thump(260, 90, -3),
    ], seed=261, master=[rev(0.12, 0.06, 200)])


@group("fish_hit", 2, -19)
def _(i, k):
    return recipe("gore", seed=271 + i, kind="splat", size=0.22 + 0.05 * k, viscosity=0.3, weight=0.3, crunch=0, brightness=0.55)


# ---------------------------------------------------------------- player
@group("player_hurt", 3, -16)
def _(i, k):
    return patch("", [
        thump(210, 110, 0, "pink"),
        L("slap", noise("pink"), env([(0, 1), (36, 0)]), 0, [bp(1250 + 150 * k, 0.9)]),
        L("smack", noise(), env([(0, 1), (22, 0)]), -6, [bp(4000, 0.8)]),
        L("breath", noise("pink"), env([(0, 0), (14, 1), (150, 0)]), -7, [bp(env([(0, 620 + 40 * k), (140, 380)]), 2.6)],
          start=12),
        L("crunch", parts("click", env([(0, 220), (60, 0)]), (900, 3500), (1, 6)), env([(0, 1), (70, 0)]), -12),
    ], seed=281 + i, master=[trans(4), shaper(4), rev(0.1, 0.05, 150)])


@group("player_death", 1, -15)
def _(i, k):
    return patch("", [
        thump(190, 320, 0, "pink"),
        L("slap", noise("pink"), env([(0, 1), (45, 0)]), -2, [bp(900, 0.9)]),
        L("smack", noise(), env([(0, 1), (26, 0)]), -8, [bp(3800, 0.8)]),
        L("fall", {"type": "osc", "shape": "saw", "hz": 165, "unison": 7, "detune_cents": 35,
                   "pitch_semitones": env([(0, 0), (700, -14)], "linear")},
          env([(0, 0), (20, 1), (400, 0.5), (750, 0)], "linear"), -13, [lp(env([(0, 1400), (700, 260)]), 1.4), shaper(6)]),
        L("air", noise("pink"), env([(0, 0), (120, 1), (800, 0)]), -12, [bp(env([(0, 1200), (780, 300)]), 1.5)]),
        L("drop", noise("brown"), env([(0, 0), (3, 1), (160, 0)]), -2, [lp(230, slope=24)], start=520),
        L("dropslap", noise("pink"), env([(0, 1), (34, 0)]), -8, [bp(650, 0.9)], start=520),
    ], seed=291, master=[shaper(4), rev(0.3, 0.16, 700)])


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
        L("wet", noise("pink"), env([(0, 0), (30, 0.7), (420, 0)]), -9,
          [bp({"random": {"rate_hz": 9, "depth": 900}, "base": 2600}, 1.2)]),
        L("lips", parts("bubble", 30, (1800, 5200), (4, 14), chirp=5), env([(0, 1), (400, 0)], "linear"), -12),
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
    # After CC0 references (freesound 737233, 829677): a splash swells over ~50 ms, is bright (centroid near 10 kHz
    # falling to ~4 kHz), comes as two or three irregular bursts and has almost no low end
    def burst(at, ms, gain, top):
        return L(f"wash{at}", noise(), env([(0, 0), (ms * 0.22, 1), (ms, 0)]), gain,
                 [hp(1600), lp(env([(0, top), (ms, 3200 + 300 * k)]), 0.8),
                  {"type": "gain", "db": {"random": {"rate_hz": 25, "depth": 3}, "base": 0}}], start=at)
    return patch("", [
        burst(0, 260, 0, 13000),
        burst(170 + 20 * i, 200, -5, 9000),
        burst(330 + 25 * i, 180, -9, 7000),
        L("drops", parts("burst", env([(0, 500), (200, 900), (560, 0)]), (3000, 12000), (4, 22), q=1.2, jitter=12),
          env([(0, 0), (40, 1), (600, 0)], "linear"), -9),
        L("bubbles", parts("bubble", env([(60, 90), (600, 0)]), (500, 2600), (10, 40), chirp=8),
          env([(0, 1), (650, 0)], "linear"), -6, start=60),
        L("plunge", noise("pink"), env([(0, 0), (30, 1), (160, 0)]), -12, [lp(600)]),
    ], seed=341 + i, master=[rev(0.2, 0.1, 380)])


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
    return patch("", [
        L("flint", modal("stone", 0.14, 1.0, 0.6, modes=20), gain=-4),
        click(5200, 5, -6),
        L("sparks", parts("click", env([(0, 300), (90, 0)]), (3000, 9000), (1, 4)), env([(0, 1), (110, 0)]), -9),
        L("whoomp", noise("pink"), env([(0, 0), (60, 1), (380, 0)]), 0,
          [lp(env([(0, 300), (70, 1700 + 200 * k), (360, 380)]), 0.9)], start=55),
        L("crackle", parts("click", env([(0, 60), (200, 140), (420, 0)]), (1200, 6000), (1, 8)),
          env([(0, 1), (440, 0)], "linear"), -6, start=80),
        L("flare", noise(), env([(0, 0), (50, 1), (300, 0)]), -12, [hp(4500)], start=55),
    ], seed=391 + i, master=[shaper(3), rev(0.14, 0.07, 240)])


@group("strike", 2, -21)
def _(i, k):
    return patch("", [
        L("flint", modal("stone", 0.14 + 0.02 * k, 1.0, 0.6, modes=20), gain=-2),
        click(5200 + 400 * k, 5, -4),
        L("scrape", noise(), env([(0, 0), (4, 1), (55, 0)]), -8, [bp(env([(0, 3000), (50, 6500)]), 1.2)]),
        L("sparks", parts("click", env([(0, 320), (110, 0)]), (3000, 9500), (1, 4)), env([(0, 1), (130, 0)]), -8),
    ], seed=396 + i, master=[rev(0.1, 0.05, 150)])


@group("plop", 2, -22)
def _(i, k):
    return patch("", [
        L("blip", parts("bubble", 14, (420 + 60 * k, 900), (30, 70), chirp=9, reg=0.9, jitter=3, spread=0.2),
          env([(0, 1), (110, 1), (150, 0)], "linear"), 0),
        L("drops", noise(), env([(0, 0), (10, 1), (120, 0)]), -9, [hp(1800), lp(env([(0, 9000), (110, 3500)]))]),
        L("tail", parts("bubble", env([(40, 40), (300, 0)]), (700, 2400), (10, 30), chirp=7), env([(0, 1), (320, 0)], "linear"), -9),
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
@group("ui_click", 2, -26)
def _(i, k):
    return recipe("ui", seed=481 + i, kind="click", pitch_semitones=2 * i, brightness=0.5, wetness=0.08)


@group("ui_open", 1, -26)
def _(i, k):
    return recipe("ui", seed=491, kind="toggle", pitch_semitones=3, brightness=0.5, wetness=0.1)


@group("ui_close", 1, -26)
def _(i, k):
    return recipe("ui", seed=501, kind="back", pitch_semitones=0, brightness=0.45, wetness=0.1)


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
    p = recipe("magic", seed=521, kind="shimmer", length_ms=1100, pitch_semitones=0, darkness=0.05, brightness=0.65, wetness=0.4)
    p["layers"].append({"id": "chime", "source": modal("bell", 0.2, 0.7, 0.1, hz=523.25, modes=8), "gain_db": -2, "fx": [],
                        "notes": [{"at_ms": 0, "semitones": 0}, {"at_ms": 90, "semitones": 7}, {"at_ms": 180, "semitones": 12},
                                  {"at_ms": 270, "semitones": 19, "gain_db": 1}]})
    return p


@group("waystone_travel", 1, -17)
def _(i, k):
    p = recipe("magic", seed=531, kind="cast", length_ms=750, pitch_semitones=-2, darkness=0.15, brightness=0.6, wetness=0.4)
    w = recipe("whoosh", seed=532, length_ms=600, peak=0.6, speed=0.6, tonal=0.2, pan_sweep=0.3, brightness=0.5)
    for layer in w["layers"]:
        layer["id"] = "whoosh_" + str(layer.get("id", "x"))
        layer["gain_db"] = layer.get("gain_db", 0) - 4
        p["layers"].append(layer)
    return p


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
