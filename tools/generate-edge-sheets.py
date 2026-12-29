"""Grows the 3x3 edge sheets (blocks' "edgeSheet", see "Top spread" in docs/agents/meshing-and-chunks.md) of raw stones
and planks out of their own 32x32 tiles. The middle tile is always kept as it is, so a redrawn one only needs a rerun: save it as
a plain 32x32 png or as the middle of the 96x96 sheet.

  cobbles            finished sheets with their own stone outlines, included only in the preview
  raw stones         the repeat broken off along an angular line, the sandstones in ledges along their beds
  planks             whole boards, each row from joint to joint, with one more row on either side, as oak_planks.png is drawn

Usage: python tools/generate-edge-sheets.py [preview.png]
"""
import os
import random
import sys

from PIL import Image

BLOCKS = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
                      "OpenGLTest", "assets", "textures", "blocks")
N = 32
COBBLES = ["cobblestone", "mossy_cobblestone", "cobbled_sandstone", "cobbled_red_sandstone", "cobbled_basalt",
           "cobbled_charred_stone", "cobbled_frost_stone", "cobbled_hellrock", "cobbled_skystone"]
BROKEN = ["stone", "sandstone", "limestone", "frost_stone", "charred_stone", "skystone", "weathered_skystone", "basalt",
          "hellrock", "scorched_hellrock", "overgrown_stone"]
BEDDED = ["red_sandstone", "orange_sandstone", "dark_red_sandstone", "cream_sandstone"]
PLANKS = ["duskfig_planks", "treated_planks", "windcedar_planks"]
CLEAR = (0, 0, 0, 0)


def path_of(name):
    return os.path.join(BLOCKS, "wood" if name in PLANKS else "stone", name + ".png")


def middle(name):
    image = Image.open(path_of(name)).convert("RGBA")
    return image.crop((N, N, 2 * N, 2 * N)) if image.width == 3 * N else image


def light(color):
    return 0.3 * color[0] + 0.59 * color[1] + 0.11 * color[2]


def repeat(tile):
    sheet = Image.new("RGBA", (3 * N, 3 * N))
    for x in range(3):
        for y in range(3):
            sheet.paste(tile, (x * N, y * N))
    return sheet


def boards(name):
    tile = middle(name)
    dark = min((c for _, c in tile.getcolors()), key=light)
    seams = [y for y in range(N) if sum(tile.getpixel((x, y)) == dark for x in range(N)) > N * 0.7]
    assert seams[-1] == N - 1, f"{name}: a row of boards has to end with the tile"
    sheet, out = repeat(tile), Image.new("RGBA", (3 * N, 3 * N), CLEAR)
    rows = list(zip([-1] + seams, seams))
    for top, bottom in [(a - N, b - N) for a, b in rows[-1:]] + rows + [(a + N, b + N) for a, b in rows[:1]]:
        ys = range(N + top + 1, N + bottom + 1)
        joint = max(range(N), key=lambda x: sum(sheet.getpixel((x, y)) == dark for y in ys))
        # The two boards that meet at the joint, whole: the joint's own column closes the right one
        box = (joint + 1, ys.start, joint + 1 + 2 * N, ys.stop)
        out.paste(sheet.crop(box), box)
    return out


def angular(rng, low, high):
    """How far the stone reaches past an edge at each of its texels: straight runs between a few corners, some of them
    sheer breaks, ending as it began so a row of blocks joins up."""
    knots, at = [0], 0
    while (at := at + rng.randint(4, 8)) < N - 3:
        knots.append(at)
    heights = [rng.randint(low, high) for _ in knots]
    knots.append(N)
    heights.append(heights[0])
    reach = []
    for (a, b), (start, end) in zip(zip(knots, knots[1:]), zip(heights, heights[1:])):
        sheer = rng.random() < 0.4
        reach += [start if sheer else round(start + (end - start) * (i - a) / (b - a)) for i in range(a, b)]
    # No spikes a single texel wide
    return [sorted((reach[i - 1], reach[i], reach[(i + 1) % N]))[1] for i in range(N)]


def ledges(rng, low, high):
    reach = []
    while len(reach) < N:
        reach += [rng.randint(low, high)] * rng.randint(2, 5)
    reach = reach[:N]
    reach[-2:] = [reach[0]] * 2
    return reach


def broken(name, bedded):
    rng = random.Random(name)
    sheet = repeat(middle(name))
    ramp = sorted({c for _, c in middle(name).getcolors() if c[0] < 200 or name in BEDDED + ["sandstone", "limestone"]}, key=light)
    sides = [ledges(rng, 2, 9) if bedded else angular(rng, 3, 8) for _ in range(2)]
    ends = [angular(rng, 2, 5) if bedded else angular(rng, 3, 8) for _ in range(2)]

    def solid(x, y):
        dx = N - x if x < N else x - 2 * N + 1 if x >= 2 * N else 0
        dy = N - y if y < N else y - 2 * N + 1 if y >= 2 * N else 0
        side, end = sides[x >= N], ends[y >= N]
        if dx and dy:  # the corner is cut off straight between the two edges' ends
            return dx / (side[0] + 1) + dy / (end[0] + 1) <= 1
        return dx <= side[y - N] if dx else dy <= end[x - N] if dy else True

    out = Image.new("RGBA", sheet.size, CLEAR)
    for x in range(3 * N):
        for y in range(3 * N):
            if not solid(x, y):
                continue
            color = sheet.getpixel((x, y))
            inside = N <= x < 2 * N and N <= y < 2 * N
            # The broken face: a shade darker where it turns from the light at the upper left, lighter where it meets it
            if not inside and color in ramp:
                step = -1 if not solid(x + 1, y) or not solid(x, y + 1) else 1 if not solid(x - 1, y) or not solid(x, y - 1) else 0
                color = ramp[max(0, min(len(ramp) - 1, ramp.index(color) + step))]
            out.putpixel((x, y), color)
    return out


def main():
    sheets = {name: broken(name, name in BEDDED) for name in BROKEN + BEDDED}
    sheets |= {name: boards(name) for name in PLANKS}
    for name, sheet in sheets.items():
        assert sheet.crop((N, N, 2 * N, 2 * N)).tobytes() == middle(name).tobytes(), name
        sheet.save(path_of(name))
    if len(sys.argv) > 1:
        preview = Image.new("RGB", (6 * 260, 5 * 260), (96, 140, 70))
        cobbles = [Image.open(path_of(name)).convert("RGBA") for name in COBBLES]
        for i, sheet in enumerate([*cobbles, *sheets.values()]):
            big = sheet.resize((256, 256), Image.NEAREST)
            preview.paste(big, (i % 6 * 260, i // 6 * 260), big)
        preview.save(sys.argv[1])
    print(f"{len(sheets)} sheets")


if __name__ == "__main__":
    main()
