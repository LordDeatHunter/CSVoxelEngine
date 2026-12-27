"""Deterministic generator of the metal plate sprites.

One hand-drawn plate (a flat riveted sheet: a calm face in clean diagonal bands, a bright rim, a thin fading streak)
is repainted per metal: each of its shades takes one swatch of that metal's ramp, so shape and shading are the same
texel for texel on every plate. The map below is that drawing; the ramps come from each metal's ingot, ring, chain or
armor sprites, with the two extra steps a five-shade ramp needs set between its own neighbors. Iron's is a lighter
neutral gray of its own.

Run from the repo root:
    python -I tools/generate-metal-plate-sprites.py           (writes the sprites)
    python -I tools/generate-metal-plate-sprites.py --check   (exit 1 if any file differs)
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

# a b c (the outline, darkest at the bottom), d (dark line, rivet), e (the sheet), f (the shine), g (rim, streak)
METALS = {
    "copper": "2a0000 4a0000 731900 9f3200 d1650b f58635 ffe399",
    "tin": "2e333b 485363 677383 778494 9aa7b7 bdc8d3 e8eef4",
    "lead": "2c303c 393e4c 464c5c 555c6d 646c7e 848c9e a8b0c0",
    "silver": "5a606c 727a88 8c94a0 a4aab6 bac0ca dce0e8 f8faff",
    "gold": "6e460a 8e5a0c aa7814 c68c18 dcaa28 f6d250 fff096",
    "bronze": "311309 45240e 5f3c15 906023 b37b2f cf9c49 f0c468",
    "pewter": "464a48 565c58 686e6a 7a827a 8c928c acb2aa ccd0c8",
    "electrum": "786028 8e7c3a aa9246 bcaa5e d4be6e ecdc96 fcf2c4",
    "sterling": "646264 807a7c 969496 b0aaa8 c4c2c2 e4e2e0 fcfaf6",
    "iron": "2c2c2f 535356 757578 8f8f92 bcbcbd d6d6d6 fcfcfc",
    "steel": "253142 344456 485d70 647d90 88a0ae b2c6ca d9e3de",
    "hot_steel": "78140a be320f eb6e1e f38e2c faaf3c fdcd68 ffeb96",
    "rimesteel": "1c2236 3a475e 5c6e86 8296ac a8bccc 86e4fa e4fcff",
    "magmasteel": "181014 2e1a1c 4e221e 682820 802e1c c45424 faa048",
    "vulcanite": "290f22 501838 762438 a02a3f c94149 ed6b5e ffb08e",
}

# x is the tone between d and e, y the one between f and g
PLATE = (
    "................................",
    "................................",
    "...cccccccccccccccccccccccccc...",
    "..cgggggggggggggggfffffeeeeeec..",
    "..cgeeeeeeffffffffffffxxeeeexc..",
    "..cgeeeeeffffffffffffxxeeeeexc..",
    "..cgeeddffffffyfffffxxeeddeexc..",
    "..cgeedcgffffyfffffxxeeedcgexc..",
    "..cgeefggfffgfffffdxeeeeeggexc..",
    "..cgeffffffgfffffdxeeeeeeeeexc..",
    "..bgffffffgfffffdxeeeeeeeeeexb..",
    "..bgfffffgfffffdxeeeeeeeeeefxb..",
    "..bgffffgfffffdxeeeeeeeeeeffxb..",
    "..bgfffgfffffdxeeeeeeeeeeffffb..",
    "..bgffyfffffdxeeeeeeeeeefffffb..",
    "..bgfyfffffdxeeeeeeeeeeffffefb..",
    "..bgffffffdxeeeeeeeeeeffyfeefb..",
    "..bgfffffdxeeeeeeeeeeffyfeeefb..",
    "..bfffffdxeeeeeeeeeeffyfeeeefb..",
    "..bffffxxeeeeeeeeeeffyfeeeeefb..",
    "..bfffxxeeeeeeeeeeffyfeeeeeefb..",
    "..bffxxeeeeeeeeeeffyfeeeeeeegb..",
    "..afxxddeeeeeeeeffyfeeeeddeega..",
    "..aexedcgeeeeeeffyfeeeeedcgxga..",
    "..aeeeeggeeeeeffffeeeeeeeggxga..",
    "..aeeeeeeeeeeffffeeeeeeeexxxga..",
    "..aexxxxxxxffffffffgggggggggga..",
    "..abbbbbbbbbbbbbbbbbbbbbbbbbba..",
    "...aaaaaaaaaaaaaaaaaaaaaaaaaa...",
    "................................",
    "................................",
    "................................",
)


def between(first, second):
    return tuple((a + b) // 2 for a, b in zip(first, second))


def swatches(colors):
    table = art.keyed("abcdefg", colors)
    return {**table, "x": between(table["d"], table["e"]), "y": between(table["f"], table["g"])}


def outputs():
    return [(os.path.join(art.ITEMS, metal + "_plate.png"), art.paint(PLATE, swatches(colors)))
            for metal, colors in METALS.items()]


if __name__ == "__main__":
    sys.exit(art.run(outputs(), sys.argv))
