"""Exports grain.png, the brushed streaks on the clock's and compass's cases, from Pixel Composer.

One 64x64 anisotropic noise. tools/generate-dial-sprites.py wraps it round the rim itself: the app's own polar node
turns the streaks into rays instead of rings.

Needs Pixel Composer with the Remote Terminal addon and the pixel-composer-mcp package:
    <pixel-composer-mcp>/.venv/Scripts/python tools/dial-src/build-grain.py <work dir without spaces>
"""
import sys
from pathlib import Path

from pixel_composer_mcp.app import Instance
from pixel_composer_mcp.graph import Graph, new_project

SIZE = 64

work = Path(sys.argv[1])
work.mkdir(parents=True, exist_ok=True)
inst = Instance()
try:
    graph = Graph(inst, new_project(work / "grain.pxc", SIZE, SIZE, 1, 12))
    graph.add({"grain": ("Node_Noise_Aniso", 0, 0), "out": ("Node_Export", 160, 0)})
    # 1 and 5 are the streaks across and down
    graph.dim("grain", 0, [SIZE, SIZE]).set("grain", 1, 6).set("grain", 5, 32)
    graph.link("grain", "out", 0).set("out", 1, f"{work.as_posix()}/grain.png")
    graph.apply()
    print(graph.export(timeout=200))
finally:
    inst.close()
