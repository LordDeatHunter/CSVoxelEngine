"""Deterministic generator of the spell effect strips of the magic system.

Writes OpenGLTest/assets/textures/arcana/fx/<name>.png and <name>.json:
  <aspect>_body.png    the flying or held body of the aspect's form, a 32 px loop (17; arcana_fx_bodies.py)
  <aspect>_impact.png  its hit, a 64 px one-shot whose last frame is empty (17; arcana_fx_impacts.py)
  gas.png              the alembic gas: a 64 px tile that repeats both ways and rolls slowly, in grays (the game tints it)
  gas_top.png          the surface of a gas layer: the same tile cut to a wispy top edge, with alpha
  scan.png             the research scan: ink lines with a light edge that draw themselves in and fade, a one-shot
  tip_glow.png         the staff tip glow, a loop in grays (the game tints it)

A strip is equal square frames side by side. The JSON beside it is what a reader needs:
  {"frameSize": 32, "frames": 8, "secondsPerFrame": 0.08, "loop": true, "blend": "additive"}

A frame is drawn on the texel grid in the aspect's five swatches, ink and at most two extras (smoke, dust, bone):
hard alpha, no blending, no lone texels, at most eight colors a strip. The rolling detail of flame, smoke, foam,
dust and vapor is cut from two gray noise fields made in Pixel Composer (tools/arcana-fx-src: build-fields.py
builds the graph and exports, pack-fields.py packs the committed vapor.png and flame.png); everything else is
shapes, hashes and periodic noise, so no run is random. A strip that claims to tile is checked at its seam.

Run from the repo root:
    python -I tools/generate-arcana-fx.py           (writes every strip and JSON)
    python -I tools/generate-arcana-fx.py --check   (exit 1 if any file differs)
"""
import json
import math
import os
import sys

import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import arcana_art_common as art  # noqa: E402
import arcana_fx_bodies as bodies  # noqa: E402
import arcana_fx_impacts as impacts  # noqa: E402
from arcana_fx_kit import (TAU, blank, clean, dashes, disc, grid, hash01, looped, pnoise, ring, seg, settle,  # noqa: E402
                           soften, tiled, wrapped)

OUT_DIR = os.path.join(art.TEXTURES, "arcana", "fx")

# The strips' own ramps where the icon ramp is too close in value to step clearly in motion (deep shade -> glint).
FX_RAMPS = {
    "fire": ("8A1E08", "D2410E", "FF7A1F", "FFC23A", "FFF6C2"),
    "light": ("9A6A20", "D9A93E", "FFD86A", "FFF3B8", "FFFFFF"),
    "air": ("4E7F78", "86BCA6", "BFE3CF", "E4F6EA", "FFFFFF"),
    "blood": ("4A0A16", "8C1428", "C8283C", "EE5A64", "FFC4C0"),
}
# Two more swatches a strip may use beside its ramp and ink (X1, X2).
FX_EXTRAS = {
    "fire": ("6A565A", "3A2E34"),      # smoke
    "earth": ("CDBB98", "8E7B62"),     # dust
    "growth": ("FF9AD0", "FFE36A"),    # a bud
    "gravity": ("9A948A", "5E5A54"),   # pebbles
    "mirror": ("8FC4EA", "4A5A72"),    # sky in the glass
    "hunger": ("F2EED0", "6A1428"),    # bone, gullet
    "metal": ("FFD36A", "E8862A"),     # sparks
}
# Light that adds to the scene; the rest are solid things and cover it. Ink and smoke never show in these.
ADDITIVE_BODIES = {"fire", "storm", "light", "echo", "time"}
ADDITIVE_IMPACTS = {"storm", "light", "echo", "time"}

GRAYS = [(0, 0, 0, 0), (96, 96, 96, 255), (150, 150, 150, 255), (205, 205, 205, 255), (255, 255, 255, 255)]
VAPOR = [(0, 0, 0, 0), (138, 138, 138, 255), (172, 172, 172, 255), (206, 206, 206, 255), (240, 240, 240, 255)]
SCAN = [(0, 0, 0, 0), (42, 26, 16, 255), (122, 92, 60, 255), (255, 236, 176, 255), (126, 232, 208, 255)]


def sheet_palette(name):
    swatches = art.ramp(name)
    ramp = [art.rgb(value) + (255,) for value in FX_RAMPS[name]] if name in FX_RAMPS else [swatches[k] for k in "kdmlw"]
    extras = [art.rgb(value) + (255,) for value in FX_EXTRAS.get(name, ())]
    return [(0, 0, 0, 0)] + ramp + [art.INK] + extras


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

def tiles_along(draw, img, t, X, Y, axis, extra):
    """Whether a frame repeats along an axis (0 = y, 1 = x): drawn again on a grid moved half a frame along
    it, it must come out as the same frame rolled by half. Anything cut off at the frame's edge fails this."""
    half = img.shape[axis] // 2
    moved = draw(t, X - half, Y, *extra) if axis == 1 else draw(t, X, Y - half, *extra)
    return np.array_equal(moved, np.roll(img, half, axis=axis))


def render(name, draw, size, frames, palette, loop, per_frame=False, tiles=()):
    X, Y = grid(size)
    strip = Image.new("RGBA", (size * frames, size), (0, 0, 0, 0))
    lut = np.array(palette, np.uint8)
    for frame in range(frames):
        t = frame / frames if loop else frame / (frames - 1)
        extra = (frame,) if per_frame else ()
        img = draw(t, X, Y, *extra)
        if img.max() >= len(palette):
            raise ValueError("%s uses a swatch its palette does not have" % name)
        if not loop and frame == frames - 1 and img.any():
            raise ValueError("%s: a one-shot must end on an empty frame" % name)
        for axis in tiles:
            if not tiles_along(draw, img, t, X, Y, axis, extra):
                raise ValueError("%s frame %d does not tile along axis %d" % (name, frame, axis))
        strip.paste(Image.fromarray(lut[img], "RGBA"), (frame * size, 0))
    return strip


def jobs(only=None):
    """Yields (name, strip, meta) for every strip, or for the one named."""
    for aspect, draw in bodies.BODIES.items():
        name = aspect + "_body"
        if only not in (None, name):
            continue
        frames = bodies.FRAMES.get(aspect, 8)
        yield (name, render(name, draw, bodies.SIZE, frames, sheet_palette(aspect), True, draw in bodies.PER_FRAME,
                            (1,) if aspect in bodies.TILES_X else ()),
               {"frameSize": bodies.SIZE, "frames": frames, "secondsPerFrame": bodies.SECONDS.get(aspect, 0.08),
                "loop": True, "blend": "additive" if aspect in ADDITIVE_BODIES else "alpha"})
    for aspect, draw in impacts.IMPACTS.items():
        name = aspect + "_impact"
        if only not in (None, name):
            continue
        frames = impacts.FRAMES.get(aspect, 12)
        yield (name, render(name, draw, impacts.SIZE, frames, sheet_palette(aspect), False, draw in impacts.PER_FRAME),
               {"frameSize": impacts.SIZE, "frames": frames, "secondsPerFrame": 0.05, "loop": False,
                "blend": "additive" if aspect in ADDITIVE_IMPACTS else "alpha"})
    tinted = (("gas", gas, 64, 16, VAPOR, True, 0.25, "alpha", (0, 1)),
              ("gas_top", gas_top, 64, 16, VAPOR, True, 0.25, "alpha", (1,)),
              ("tip_glow", tip_glow, 32, 8, GRAYS, True, 0.1, "additive", ()),
              ("scan", scan, 48, 14, SCAN, False, 0.07, "alpha", ()))
    for name, draw, size, frames, palette, loop, seconds, blend, tiles in tinted:
        if only not in (None, name):
            continue
        yield (name, render(name, draw, size, frames, palette, loop, tiles=tiles),
               {"frameSize": size, "frames": frames, "secondsPerFrame": seconds, "loop": loop, "blend": blend})


def main():
    check = "--check" in sys.argv
    stale, count = [], 0
    for name, strip, meta in jobs():
        count += 1
        if not art.save(strip, os.path.join(OUT_DIR, name + ".png"), check):
            stale.append(name + ".png")
        text = json.dumps(meta, indent=2) + "\n"
        path = os.path.join(OUT_DIR, name + ".json")
        if check:
            if not os.path.exists(path) or json.load(open(path, encoding="utf-8")) != meta:
                stale.append(name + ".json")
        else:
            with open(path, "w", encoding="utf-8", newline="\r\n") as handle:
                handle.write(text)
    if stale:
        print("differs: " + ", ".join(stale))
        sys.exit(1)
    print(("checked" if check else "wrote") + " %d strips in %s" % (count, OUT_DIR))


if __name__ == "__main__":
    main()
