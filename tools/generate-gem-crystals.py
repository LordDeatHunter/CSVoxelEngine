"""The gems' common crystal block, drawn in Pixel Composer: one pattern of packed crystals, colored per gem.

Writes, for every gem in GEMS, under OpenGLTest/assets/textures:
  blocks/<gem>_crystal.png            the tile, 32x32, seamless, seven shades
  blocks_emissive/<gem>_crystal.png   its glow: a glimmer over every face, brightest at the lit tips
and the graph itself, tools/pixel-composer/gem-crystals.pxc, to open and tune by hand in Pixel Composer.

The graph: a shader node packs five six-sided crystals into a tile that wraps on both axes and gives every texel a
shade index (0 the gap between two crystals, 1 shadow side, 2 front, 3 tip in shadow, 4 lit side, 5 lit tip, 6 the
edge of a lit tip); a Colorize node per gem turns the index into that gem's palette, and one more turns it into the
glow mask. A new gem is a palette here and a block JSON like blocks/sapphire_crystal.json.

Needs Pixel Composer and the pixel-composer-mcp package (its window opens and closes by itself). Run from the repo root
with that package's Python:
    <pixel-composer-mcp>/.venv/Scripts/python tools/generate-gem-crystals.py
"""
import shutil
import tempfile
from pathlib import Path

from pixel_composer_mcp.app import Instance
from pixel_composer_mcp.graph import Graph, gradient, new_project
from pixel_composer_mcp.pxc import Project

ROOT = Path(__file__).resolve().parent.parent
TEXTURES = ROOT / "OpenGLTest" / "assets" / "textures"
PROJECT = ROOT / "tools" / "pixel-composer" / "gem-crystals.pxc"
SIZE = 32

# Seven shades each, darkest first, by shade index
GEMS = {
    "sapphire": "0a1440 14246e 1c3aa0 2a5cd6 4c8cf2 8cc2ff d8f0ff",
    "amethyst": "1e0c3c 38186a 56289a 7a40c8 a066e4 c89af8 f0dcff",
    "jade": "062a20 0e4634 18684a 2a8e62 54b484 92d8a8 dcf6dc",
}
# How much of its color each shade gives off in the dark: a glimmer that keeps the faces apart, brightest on the edges
MASK = "000000 0a0a0a 141414 262626 3c3c3c 707070 d0d0d0"

# (center x, center y, lean to the right in radians, half width, half length), in texels
CRYSTALS = [
    (8, 9, 0.40, 5.5, 12),
    (23, 6, 0.70, 5.0, 11),
    (17, 22, 0.50, 6.0, 12),
    (30, 21, 0.25, 4.5, 10),
    (4, 26, 0.60, 4.5, 9),
]

SHADER = """
float2 p = floor(input.uv * %(size)d.0) + 0.5;
float2 center[%(n)d] = { %(centers)s };
float3 form[%(n)d] = { %(forms)s };
// The crystal a texel belongs to is the one whose outline, grown from its center, reaches the texel first
float best = 1e9, second = 1e9, across = 0.0;
bool tip = false;
for (int i = 0; i < %(n)d; i++)
  for (int ox = -1; ox <= 1; ox++)
    for (int oy = -1; oy <= 1; oy++) {
      float2 d = p - (center[i] + float2(ox, oy) * %(size)d.0);
      float2 up = float2(sin(form[i].x), -cos(form[i].x));
      float a = dot(d, up), b = dot(d, float2(-up.y, up.x));
      float side = abs(b) / form[i].y;
      float top = (a + abs(b) * 0.9) / form[i].z;
      float foot = -a / (form[i].z * 1.1);
      float reach = max(side, max(top, foot));
      if (reach < best) {
        second = best; best = reach; across = b / form[i].y; tip = top > side && top > foot;
      }
      else if (reach < second) second = reach;
    }
float shade;
if (tip) shade = across < -0.05 ? 5.0 : 3.0;
else shade = across < -0.4 ? 4.0 : across < 0.3 ? 2.0 : 1.0;
if (second - best < 0.08) shade = tip && across < 0.0 ? 6.0 : 0.0;
output.color = float4((shade + 0.5).xxx / 7.0, 1.0);
"""


def shader() -> str:
    return SHADER % {
        "size": SIZE,
        "n": len(CRYSTALS),
        "centers": ", ".join(f"float2({x:.2f}, {y:.2f})" for x, y, *_ in CRYSTALS),
        "forms": ", ".join(f"float3({lean:.2f}, {w:.2f}, {h:.2f})" for _, _, lean, w, h in CRYSTALS),
    }


def ramp(palette: str) -> str:
    colors = [tuple(int(c[i:i + 2], 16) for i in (0, 2, 4)) for c in palette.split()]
    return gradient([(i / len(colors), color) for i, color in enumerate(colors)], hard=True)


def main():
    # Pixel Composer cannot take a path with a space, so it works in a temporary folder
    work = Path(tempfile.mkdtemp(prefix="gem-crystals-"))
    app = Instance()
    graph = Graph(app, new_project(work / PROJECT.name, SIZE, SIZE, 1, 12))
    looks = {**GEMS, "mask": MASK}
    specs = {"canvas": ("Node_Solid", 0, 0), "crystals": ("Node_HLSL", 300, 0)}
    for row, look in enumerate(looks):
        specs[look] = ("Node_Colorize", 600, row * 220)
        specs[look + "_file"] = ("Node_Export", 900, row * 220)
    graph.add(specs)
    graph.dim("canvas", 0, [SIZE, SIZE])
    graph.link("canvas", "crystals", 2).set("crystals", 1, shader())
    for look, palette in looks.items():
        graph.link("crystals", look, 0).set(look, 1, ramp(palette))
        graph.link(look, look + "_file", 0).set(look + "_file", 1, (work / f"{look}.png").as_posix())
    graph.apply()
    result = app.export(60)
    app.close()
    if not result.get("ok"):
        raise SystemExit(ascii(result))

    for gem in GEMS:
        shutil.copyfile(work / f"{gem}.png", TEXTURES / "blocks" / f"{gem}_crystal.png")
        shutil.copyfile(work / "mask.png", TEXTURES / "blocks_emissive" / f"{gem}_crystal.png")
        print("wrote", f"{gem}_crystal.png")

    # The kept graph names its files without this machine's folders
    project = Project(work / PROJECT.name)
    for look in looks:
        project.set_input(graph.ids[look + "_file"], 1, f"{look}.png")
    PROJECT.parent.mkdir(exist_ok=True)
    project.save(PROJECT)
    shutil.rmtree(work)


if __name__ == "__main__":
    main()
