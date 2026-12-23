"""Builds fields.pxc in Pixel Composer and exports the gray noise fields the effect strips are cut from.

Two animated 64x64 fields, FRAMES frames each, written as image sequences into the work folder:
  vapor  broad simplex noise warped by flow noise: large soft shapes (the alembic gas, smoke, dust)
  flame  tall simplex noise scrolling upward, warped by flow noise (fire tongues, flame balls, streaks)

Pixel Composer only supplies the noise and the warp. tools/arcana-fx-src/pack-fields.py packs the sequences
into the strips beside this script (vapor.png, flame.png); tools/generate-arcana-fx.py reads those, crossfades
them into loops, cuts them with shapes and does the hard-alpha and palette pass.

Needs a running Pixel Composer with the Remote Terminal addon and the pixel-composer-mcp package:
    <pixel-composer-mcp>/.venv/Scripts/python tools/arcana-fx-src/build-fields.py <work dir without spaces>
"""
import sys
from pathlib import Path

from pixel_composer_mcp.app import Instance
from pixel_composer_mcp.graph import Graph, new_project

SIZE, FRAMES, FPS = 64, 32, 12

work = Path(sys.argv[1])
inst = Instance()
path = new_project(work / "fields.pxc", SIZE, SIZE, FRAMES, FPS)
g = Graph(inst, path)
g.add({
    "slow": ("Node_Noise_Simplex", 0, 0), "flow": ("Node_Flow_Noise", 0, 160), "vapor": ("Node_Displace", 160, 0),
    "tall": ("Node_Noise_Simplex", 0, 320), "lick": ("Node_Flow_Noise", 0, 480), "flame": ("Node_Displace", 160, 320),
    "out_vapor": ("Node_Export", 320, 0), "out_flame": ("Node_Export", 320, 320),
})
# A generator without a fixed dimension renders black when driven this way.
for key in ("slow", "flow", "tall", "lick"):
    g.dim(key, 0, [SIZE, SIZE])

# Both fields are one recipe at their own scale: a simplex layer (1 position in tiles, 2 scale: smaller is
# broader, 3 iteration, 14 seed, 18 level in) warped by flow noise (2 scale, 3 progress, 4 detail) through
# Displace (0 surface, 1 map, 3 strength, 4 mid value, 7 oversample: 2 = repeat).
g.set("slow", 2, [1.2, 1.2]).set("slow", 3, 2).set("slow", 14, 7).set("slow", 18, [0.25, 0.75])
g.anim("slow", 1, [(0, [0, 0]), (FRAMES, [0.5, 0.2])])
g.set("flow", 2, [2, 2]).set("flow", 4, 2).anim("flow", 3, [(0, 0), (FRAMES, 0.8)])
g.link("slow", "vapor", 0).link("flow", "vapor", 1).set("vapor", 3, 3).set("vapor", 4, 0.5).set("vapor", 7, 2)

g.set("tall", 2, [2, 0.8]).set("tall", 3, 2).set("tall", 14, 21).set("tall", 18, [0.25, 0.75])
g.anim("tall", 1, [(0, [0, 0]), (FRAMES, [0, 4.5])])
g.set("lick", 2, [3, 3]).set("lick", 4, 2).anim("lick", 3, [(0, 0), (FRAMES, 1.0)])
g.link("tall", "flame", 0).link("lick", "flame", 1).set("flame", 3, 3).set("flame", 4, 0.5).set("flame", 7, 2)

# Export: 1 path, 2 name template, 3 type (1 = image sequence). A Render Spritesheet node set to Horizontal
# packing exported an empty sheet here (Grid packing worked), so frames leave as a sequence and are packed outside.
for key in ("vapor", "flame"):
    g.link(key, "out_" + key, 0).set("out_" + key, 1, f"{work.as_posix()}/{key}.png")
    g.set("out_" + key, 3, 1).set("out_" + key, 2, "%d%n_%f")
g.apply()
print(g.export(timeout=240))
