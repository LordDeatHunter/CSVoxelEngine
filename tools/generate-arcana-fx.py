"""Deterministic generator of the spell effect strips of the magic system.

Writes OpenGLTest/assets/textures/arcana/fx/<name>.png and <name>.json:
  <aspect>_body.png    the flying or held body of the aspect's form, a 32 px loop (17; arcana_fx_bodies.py)
  <aspect>_impact.png  its hit, a 64 px one-shot whose last frame is empty (17; arcana_fx_impacts.py)
  gas.png              the alembic gas: a 64 px tile that repeats both ways and rolls slowly, in grays (the game tints it)
  gas_top.png          the surface of a gas layer: the same tile cut to a wispy top edge, with alpha
  scan.png             the research scan: ink lines with a light edge that draw themselves in and fade, a one-shot
  tip_glow.png         the staff tip glow, a loop in grays (the game tints it)

A strip is equal square frames side by side, with a JSON beside it that says how to play it (arcana_fx_strips.py).

A frame is drawn on the texel grid in the aspect's own swatches, at most twelve a strip: hard alpha, no blending, a
dark edge of the aspect's hue round every shape so it holds against a bright sky and grass alike. The rolling detail of flame, smoke, foam,
dust and vapor is cut from two gray noise fields made in Pixel Composer (tools/arcana-fx-src: build-fields.py
builds the graph and exports, pack-fields.py packs the committed vapor.png and flame.png); everything else is
shapes, hashes and periodic noise, so no run is random. A strip that claims to tile is checked at its seam.

Run from the repo root:
    python -I tools/generate-arcana-fx.py           (writes every strip and JSON)
    python -I tools/generate-arcana-fx.py --check   (exit 1 if any file differs)
"""
import math
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import arcana_fx_bodies as bodies  # noqa: E402
import arcana_fx_impacts as impacts  # noqa: E402
import arcana_fx_strips as strips  # noqa: E402
from arcana_fx_kit import (TAU, blank, clean, dashes, disc, grid, hash01, looped, pnoise, ring, seg, settle,  # noqa: E402
                           soften, tiled, wrapped)

# Each aspect's swatches, from the dark edge to the glint, then the ones its other matter needs (smoke, a flower, glass,
# bone). They are the aspect icons' colors, so a spell looks like its icon.
PALETTES = {
    "void": ("12062A", "2A1154", "4A1C8C", "7A2CC8", "B04CEE", "DC8CFF",
        "FBE4FF"),
    "water": ("0E1B4A", "17357E", "2060B0", "3390D0", "62C2E4", "A8E6F0",
        "F2FFFB"),
    "earth": ("33190F", "5A331F", "7E4E2B", "A8743F", "C9985E", "E6C08A",
        "3F6E28", "6BA136", "6E625C", "A89C8E"),
    "metal": ("1C2130", "353E50", "566275", "7E8CA0", "AAB7C6", "D6DFE6",
        "FFFFFF"),
    "fire": ("4A0D16", "8C1A1A", "C9311C", "F0641E", "FB9A2C", "FFCF52",
        "FFF4C0", "3A2E34", "5E4E54", "8A7A7C"),
    "frost": ("1D3F8A", "2C6FC2", "58AEEA", "8FD8FF", "C9F0FF", "FFFFFF"),
    "air": ("5A5670", "8C86A0", "C2B8C0", "E8DCCB", "FFFFFF"),
    "growth": ("17351F", "24592B", "3A7D33", "5AA43C", "86C84F", "B9E07A",
        "7A2450", "D85A9A", "FF9AD0", "FFE36A"),
    "storm": ("5C2E10", "9A5A14", "D98E1C", "F6BE34", "FFE468", "FFF6B4",
        "FFFFFF"),
    "light": ("7A3410", "B85E18", "E88E22", "FBBB3C", "FFDC70", "FFF2AE",
        "FFFEEE"),
    "blood": ("2E0614", "560A1E", "86132A", "B3182E", "D93A3C", "F07A62",
        "FFC9B0"),
    "time": ("2A160E", "4A2A14", "7A4C24", "AE7834", "DCA850", "F8DC96",
        "FFF6CC", "2E444E", "48646E", "7EA2A6", "B2D2CC"),
    "gravity": ("150B3E", "2F2190", "4334B4", "5242CC", "7A6CFF", "ADA4FF",
        "EAE6FF", "3A363E", "6E6870", "A8A0A0"),
    "mirror": ("26334E", "4B5B78", "7E90AC", "B4C3D3", "DEE7EF", "FFFFFF",
        "4F92D0", "86C4EA", "C6EEFC"),
    "hunger": ("171B0C", "2E3812", "4E5E1C", "7A8C28", "A8B640", "D4D878",
        "12060C", "5A1424", "92283A", "8F7A4E", "C4AE78", "EADFB2"),
    "echo": ("0A3038", "12605C", "1F978A", "3FD0B8", "8FEBD8", "E2FFF6",
        "5A300C", "D99632", "F6C85A"),
    "soul": ("2A0E42", "5A2478", "9244A8", "C573C8", "EAA8E4", "FCDCF6"),
}
# Hits that need other matter than their body: dust for moss and gravel, and sparks
IMPACT_PALETTES = {
    "earth": ("33190F", "5A331F", "7E4E2B", "A8743F", "C9985E", "E6C08A",
        "8E7B62", "BFA984", "E4D5B2"),
    "metal": ("1C2130", "353E50", "566275", "7E8CA0", "AAB7C6", "D6DFE6",
        "FFFFFF", "FFD36A", "E8862A", "A8401A"),
}
# Solid things that also light the glow buffer
GLOWING = {"fire", "storm", "light", "echo", "time"}

GRAYS = [(0, 0, 0, 0), (96, 96, 96, 255), (150, 150, 150, 255), (205, 205, 205, 255), (255, 255, 255, 255)]
VAPOR = [(0, 0, 0, 0), (138, 138, 138, 255), (172, 172, 172, 255), (206, 206, 206, 255), (240, 240, 240, 255)]
SCAN = [(0, 0, 0, 0), (42, 26, 16, 255), (122, 92, 60, 255), (255, 236, 176, 255), (126, 232, 208, 255)]


# ---- the tinted grays and the scan ------------------------------------------------------------------------------

def _vapor(t, X, Y):
    """Vapor density at the grid's texels, repeating every 64 both ways: two lying layers whose waves travel
    one lap a loop, their edges broken up by the Pixel Composer field (a 32 px tile of it, stretched sideways)."""
    wide = np.repeat(tiled(looped("vapor", t, 16.0), 0), 2, axis=1)[:, :64]
    detail = wrapped(soften(tiled(wide, 1), 2), X, Y)
    swell = 0.09 * np.sin(TAU * (X / 64 + t)) + 0.05 * np.sin(TAU * (2 * X / 64 - t + 0.3))
    broad = 0.5 + 0.5 * np.sin(TAU * (Y / 64 * 2 + swell))
    return broad * 0.42 + detail * 0.58


def _gas_levels(v):
    img = np.ones(v.shape, np.int64)
    img[v > 0.36] = 2
    img[v > 0.52] = 3
    img[v > 0.7] = 4
    return img


def gas(t, X, Y):
    lattice = grid(64)
    return wrapped(settle(_gas_levels(_vapor(t, *lattice))), X, Y)


def gas_top(t, X, Y):
    """The gas tile with its upper part cut away along a slow swell: a lit rim, and flat wisps lifting off it."""
    img = gas(t, X, Y)
    v = _vapor(t, X, Y)
    surface = 30 + (pnoise(X / 16, Y * 0 + t * 4, 4, 4, 83) - 0.5) * 14 + (v - 0.5) * 8
    lift = pnoise(X / 10.6666667 + t * 6, Y / 4, 6, 16, 84)
    wisp = (lift > 0.62) & (Y > surface - 14) & (Y < surface - 2) & (Y > 4)
    out = np.where(Y > surface, img, 0)
    out[(Y > surface) & (Y < surface + 1.8)] = 4
    out[wisp & (out == 0)] = 3
    out[wisp & (out == 3) & (lift > 0.72)] = 4
    out[np.floor(Y).astype(np.int64) % 64 == 63] = img[np.floor(Y).astype(np.int64) % 64 == 63]
    return clean(clean(out, 3, wrap=True), 3, wrap=True)


def tip_glow(t, X, Y):
    img = blank(32)
    pulse = 0.5 - 0.5 * math.cos(t * TAU)
    cx = cy = 16.0
    ax, ay = np.abs(X - cx), np.abs(Y - cy)
    reach = 9 + 5 * pulse
    img[ring(X, Y, cx, cy, 8.5 + 3 * pulse, 1.5) & dashes(X, Y, cx, cy, 8, 0.55, t / 8 + 0.03)] = 1
    img[(ax * ay < 3.2) & (ax < reach) & (ay < reach)] = 2
    img[(ax + ay) < 6.5 + pulse * 1.5] = 2
    img[(ax * ay < 1.4) & (ax < reach - 3) & (ay < reach - 3)] = 3
    img[disc(X, Y, cx, cy, 3.4 + pulse)] = 3
    img[disc(X, Y, cx, cy, 2.0 + pulse * 0.6)] = 4
    return img


def scan(t, X, Y):
    """Corner brackets stroke themselves in, a glowing line sweeps down leaving lines of writing, then it all
    breaks up. Every ink stroke carries a one-texel light edge, so it reads on the page and on a dark block."""
    img = blank(48)
    if t >= 0.999:
        return img
    draw = min(1.0, t / 0.3)
    sweep = (t - 0.2) / 0.45
    gone = max(0.0, (t - 0.68) / 0.32)
    ink = 1 if gone < 0.5 else 2
    length = max(3.0, 12 * draw)
    for sx, sy in ((1, 1), (-1, 1), (1, -1), (-1, -1)):
        x0, y0 = 24 - sx * 19, 24 - sy * 19
        img[seg(X, Y, x0, y0, x0 + sx * length, y0) < 1.1] = ink
        img[seg(X, Y, x0, y0, x0, y0 + sy * length) < 1.1] = ink
    if draw >= 1:
        for sx, sy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            img[seg(X, Y, 24 + sx * 20, 24 + sy * 20, 24 + sx * 22.5, 24 + sy * 22.5) < 1.1] = ink
    edge = None
    if sweep >= 0:
        edge = 8 + 32 * min(1.0, sweep)
        for row in range(6):
            y = 11 + row * 5
            if y > edge - 1:
                continue
            start = 9 + hash01(91, row) * 6
            width = 10 + hash01(92, row) * 18
            grown = min(1.0, (edge - y) / 9)
            img[(np.abs(Y - y) < 1.1) & (X > start) & (X < start + width * grown)] = 2 if row % 2 else ink
    if gone > 0:
        img[pnoise(X / 6, Y / 6, 8, 8, 93) < gone * 1.05] = 0
    for _ in range(3):  # what the break-up leaves must still be strokes, not specks
        img = clean(img, 2)
    solid = np.pad(img > 0, 1)
    near = (solid[:-2, 1:-1] | solid[2:, 1:-1] | solid[1:-1, :-2] | solid[1:-1, 2:]) & (img == 0)
    img[near] = 3
    if edge is not None and sweep < 1:
        img[(np.abs(Y - edge) < 1.1) & (np.abs(X - 24) < 18)] = 4
        img[(np.abs(Y - edge + 1.6) < 0.6) & (np.abs(X - 24) < 18) & (img == 0)] = 3
    return img


# ---- sheets -----------------------------------------------------------------------------------------------------

def jobs():
    """Yields (name, strip, meta) for every strip."""
    for aspect, (draw, frames, seconds, *by_frame) in bodies.BODIES.items():
        name = aspect + "_body"
        swatches = strips.palette(PALETTES[aspect])
        yield (name, strips.render(name, draw, bodies.SIZE, frames, swatches, True, any(by_frame)),
               strips.meta(bodies.SIZE, frames, seconds, True, "glow" if aspect in GLOWING else "alpha"))
    for aspect, (draw, frames, *by_frame) in impacts.IMPACTS.items():
        name = aspect + "_impact"
        swatches = strips.palette(IMPACT_PALETTES.get(aspect, PALETTES[aspect]))
        yield (name, strips.render(name, draw, impacts.SIZE, frames, swatches, False, any(by_frame)),
               strips.meta(impacts.SIZE, frames, 0.05, False, "glow" if aspect in GLOWING else "alpha"))
    tinted = (("gas", gas, 64, 16, VAPOR, True, 0.25, "alpha", (0, 1)),
              ("gas_top", gas_top, 64, 16, VAPOR, True, 0.25, "alpha", (1,)),
              ("tip_glow", tip_glow, 32, 8, GRAYS, True, 0.1, "additive", ()),
              ("scan", scan, 48, 14, SCAN, False, 0.07, "alpha", ()))
    for name, draw, size, frames, swatches, loop, seconds, blend, tiles in tinted:
        yield (name, strips.render(name, draw, size, frames, swatches, loop, tiles=tiles),
               strips.meta(size, frames, seconds, loop, blend))


if __name__ == "__main__":
    strips.write(jobs(), "--check" in sys.argv)
