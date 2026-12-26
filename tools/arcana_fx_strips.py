"""How the spell effect strips are written: draw functions rendered frame by frame into a strip of equal square
frames, with the JSON a reader needs beside it. Shared by generate-arcana-fx.py and generate-spell-shapes.py.

A strip's JSON: {"frameSize": 32, "frames": 8, "secondsPerFrame": 0.08, "loop": true, "blend": "glow"}
blend is "alpha" (a solid thing), "glow" (solid, and it lights the glow buffer) or "additive" (light only).
"""
import json
import os
import sys

import numpy as np
from PIL import Image

import arcana_art_common as art
from arcana_fx_kit import grid

OUT_DIR = os.path.join(art.TEXTURES, "arcana", "fx")


def palette(colors):
    """The swatches a frame's indices name: 0 empty, then the colors from the dark edge on."""
    return [(0, 0, 0, 0)] + [art.rgb(color) + (255,) for color in colors]


def meta(size, frames, seconds, loop, blend):
    return {"frameSize": size, "frames": frames, "secondsPerFrame": seconds, "loop": loop, "blend": blend}


def tiles_along(draw, img, t, X, Y, axis, extra):
    """Whether a frame repeats along an axis (0 = y, 1 = x): drawn again on a grid moved half a frame along
    it, it must come out as the same frame rolled by half. Anything cut off at the frame's edge fails this."""
    half = img.shape[axis] // 2
    moved = draw(t, X - half, Y, *extra) if axis == 1 else draw(t, X, Y - half, *extra)
    return np.array_equal(moved, np.roll(img, half, axis=axis))


def render(name, draw, size, frames, swatches, loop, per_frame=False, tiles=()):
    """The strip of a draw function: t runs over [0, 1) for a loop, and to an empty last frame for a one-shot."""
    X, Y = grid(size)
    strip = Image.new("RGBA", (size * frames, size), (0, 0, 0, 0))
    lut = np.array(swatches, np.uint8)
    for frame in range(frames):
        t = frame / frames if loop else frame / (frames - 1)
        extra = (frame,) if per_frame else ()
        if not loop and frame == frames - 1:
            continue
        img = draw(t, X, Y, *extra)
        if img.max() >= len(swatches):
            raise ValueError("%s uses a swatch its palette does not have" % name)
        for axis in tiles:
            if not tiles_along(draw, img, t, X, Y, axis, extra):
                raise ValueError("%s frame %d does not tile along axis %d" % (name, frame, axis))
        strip.paste(Image.fromarray(lut[img], "RGBA"), (frame * size, 0))
    return strip


def write(jobs, check):
    """Writes every (name, strip, meta), or with check compares them to the files and exits 1 when one differs."""
    stale, count = [], 0
    for name, strip, info in jobs:
        count += 1
        if not art.save(strip, os.path.join(OUT_DIR, name + ".png"), check):
            stale.append(name + ".png")
        path = os.path.join(OUT_DIR, name + ".json")
        if check:
            if not os.path.exists(path) or json.load(open(path, encoding="utf-8")) != info:
                stale.append(name + ".json")
        else:
            with open(path, "w", encoding="utf-8", newline="\r\n") as handle:
                handle.write(json.dumps(info, indent=2) + "\n")
    if stale:
        print("differs: " + ", ".join(stale))
        sys.exit(1)
    print(("checked" if check else "wrote") + " %d strips in %s" % (count, OUT_DIR))
