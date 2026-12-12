"""Placeholder inner-wood tiles for the logs that have no hollow log of their own (see USER_TODO.md, "Split log faces").

The cut face of a log split on a stump wears its species' hollow-log inner tile (the block's `splitFace`). Only oak,
spruce and stone pine have hollow logs, so this copies hollow_oak_log_inner.png and swaps its four-shade ramp for the
matching four shades of each other log's own end tile (darkest to lightest, rank for rank): the pattern stays oak's,
the palette becomes the log's, and no blended color is introduced.

Writes, under OpenGLTest/assets/textures/blocks/:
  hollow_baobab_log_inner.png, hollow_mahogany_log_inner.png, hollow_mangrove_log_inner.png,
  hollow_swamp_oak_log_inner.png, hollow_magic_stalk_log_inner.png
Run from anywhere: python tools/generate-log-inner-tiles.py. Delete this script once real art replaces its output.
"""
import os

from PIL import Image

BLOCKS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures", "blocks")


def rgb(hex_color):
    return tuple(int(hex_color[i:i + 2], 16) for i in (0, 2, 4))


# Each species' four shades, darkest first, taken from its <species>_log_top.png. Oak's inner tile uses the four
# lightest of oak's five end shades, so a five-shade end drops its darkest (the ring line); the magic stalk drops its
# pale core instead and keeps the green ramp, the way its side tile does.
RAMPS = {
    "baobab": ["523122", "673e26", "7a4d30", "8e5d3a"],
    "mahogany": ["341814", "4e241a", "683222", "80422c"],
    "mangrove": ["3a221e", "54322a", "6c4638", "845e4a"],
    "swamp_oak": ["22241c", "323426", "444432", "585640"],
    "magic_stalk": ["244a16", "3c7a22", "5ea830", "92d44c"],
}


def luminance(color):
    return 0.299 * color[0] + 0.587 * color[1] + 0.114 * color[2]


def main():
    oak = Image.open(os.path.join(BLOCKS, "hollow_oak_log_inner.png")).convert("RGBA")
    shades = sorted({c[:3] for _, c in oak.getcolors(1024)}, key=luminance)
    if len(shades) != 4:
        raise SystemExit(f"hollow_oak_log_inner.png has {len(shades)} shades; this script expects four")

    for species, ramp in RAMPS.items():
        swap = {old: rgb(new) for old, new in zip(shades, ramp)}
        tile = Image.new("RGBA", oak.size)
        source, target = oak.load(), tile.load()
        for y in range(oak.height):
            for x in range(oak.width):
                pixel = source[x, y]
                target[x, y] = swap[pixel[:3]] + (pixel[3],)
        name = f"hollow_{species}_log_inner.png"
        tile.save(os.path.join(BLOCKS, name))
        print(f"{name}: {len({c for _, c in tile.getcolors(1024)})} colors")


if __name__ == "__main__":
    main()
