"""Deterministic generator of the chest-only and crafted ring sprites (placeholder art, listed in USER_TODO.md).

Every ring is the hand-drawn base ring (items/tin_ring.png, read here and never written): its seven shades are
repainted by rank with a metal's seven-step ramp, so the band's shape and shading stay exactly as drawn, and a small
stone, a row of studs or an engraving is stamped on top. The family's grammar: one big stone = a pool (+HP, +mana),
three studs = a trickle (regen), and a crafted ring wears the big stone of one parent flanked by the studs of the
other. Each stone has its own four-step ramp; nothing is blended.

Run from the repo root:
    python -I tools/generate-chest-ring-sprites.py           (writes the sprites)
    python -I tools/generate-chest-ring-sprites.py --check   (exit 1 if any file differs)
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

METALS = {
    "tin": "202832 3b4550 4b5560 606974 7c848e a0a7ae d1d5d8",
    "bronze": "2e1909 4b2a0f 683c16 935c25 be7c34 eeb662 ffecb2",
    "copper": "2a0000 4a0000 731900 9f3200 d1650b ffa848 ffe399",
    "iron": "202020 3c3c3c 4c4c4c 616161 7d7d7d a1a1a1 d2d2d2",
    "gold": "3c2408 6e460a 8e5e10 aa7814 dcaa28 f6d250 fff096",
    "silver": "2a2e3a 4a505e 5a606c 8c94a0 bac0ca dce0e8 f8faff",
    "electrum": "3e300e 5c4818 786028 aa9246 d4be6e ecdc96 fcf2c4",
    "blackened": "0e0c10 1c1a20 28262c 38343a 4c464a 6a6062 968a86",
}

# Stones: o (setting, the stone's own deep shade), d, m, l, w (glint).
STONES = {
    "ruby": "4a0a1c 8e1428 d42c34 f8705c ffd2b4",
    "emerald": "0c3420 187a3a 34b84e 86e872 dcffb8",
    "sapphire": "101a54 1c3aa0 2c6ee0 62b0f8 d4f0ff",
    "aqua": "0e3c50 148a96 30d0c8 96f4e0 ecfff8",
    "topaz": "5a3a08 b07a10 f0c428 ffe878 fffbd8",
    "quartz": "5a2a44 b86a8c f0aac0 ffdce4 ffffff",
    "ember": "400a04 a02408 f06410 ffb030 fff2a0",
    "pearl": "3a5860 86aeb0 c2e0da eaf8f0 ffffff",
}

ROUND = (
    "..ooo..",
    ".ollmo.",
    "olwlmmo",
    "ollmmdo",
    "ommmddo",
    ".omddo.",
    "..ooo..",
)
OCTAGON = (
    ".ooooo.",
    "ollmmmo",
    "olwlmdo",
    "ollmmdo",
    "ommmddo",
    "omddddo",
    ".ooooo.",
)
RHOMBUS = (
    "...o...",
    "..olo..",
    ".olwmo.",
    "olwlmdo",
    ".ommdo.",
    "..odo..",
    "...o...",
)
HEART = (
    ".oo.oo.",
    "olwolmo",
    "ollmmdo",
    "olmmmdo",
    ".ommdo.",
    "..odo..",
    "...o...",
)
DROP = (
    "...o...",
    "..olo..",
    "..olo..",
    ".olwmo.",
    "olwlmdo",
    "ollmmdo",
    ".ommdo.",
    "..ooo..",
)
STUD = (
    ".ooo.",
    "olwmo",
    "ollmo",
    "ommdo",
    ".ooo.",
)
SMALL_STUD = (
    ".oo.",
    "olmo",
    "omdo",
    ".oo.",
)

# Where things sit on the base ring (texels from the top-left). The big stone rides the band's upper-left shoulder,
# where the focus ring wears its gem; the studs follow the band's center line around that shoulder.
BIG_AT = (6, 5)
STUDS_AT = ((4, 11), (8, 6), (14, 3))
FLANKS_AT = ((4, 13), (14, 3))

# Engravings cut into the wide front of the band: (x, y) texels repainted with the metal's darkest shade.
SPEED_LINES = ((6, 24), (7, 23), (8, 22), (9, 21), (10, 25), (11, 24), (12, 23), (13, 22),
               (15, 25), (16, 24), (17, 23), (18, 22))
CLAW_MARKS = ((6, 20), (6, 21), (7, 22), (7, 23), (7, 24), (10, 22), (10, 23), (11, 24), (11, 25), (11, 26),
              (14, 23), (14, 24), (15, 25), (15, 26))
EMBER_CRACKS = ((8, 22), (9, 23), (10, 23), (13, 25), (14, 24), (15, 24), (18, 23), (22, 12), (23, 13), (23, 16))


def swatches(stone):
    return art.keyed("odmlw", STONES[stone])


def band(metal):
    return art.recolor(art.load(art.ITEMS, "tin_ring"), art.ramp(METALS[metal]))


def engrave(image, texels, color):
    px = image.load()
    for x, y in texels:
        px[x, y] = color


def ring(metal, big=None, studs=None, flanks=None, engraving=None, engraving_color=None):
    """One ring: the recolored band, then its engraving, studs and big stone, in that order."""
    image = band(metal)
    if engraving:
        engrave(image, engraving, engraving_color or art.ramp(METALS[metal])[0])
    for at in (STUDS_AT if studs else ()):
        art.stamp(image, STUD, swatches(studs), at)
    for at in (FLANKS_AT if flanks else ()):
        art.stamp(image, SMALL_STUD, swatches(flanks), at)
    if big:
        shape, stone = big
        art.stamp(image, shape, swatches(stone), BIG_AT)
    return image


def rings():
    ember = art.rgba("f06410")
    return {
        "ring_of_vitality": ring("gold", big=(ROUND, "ruby")),
        "ring_of_mending": ring("copper", studs="emerald"),
        "ring_of_the_heart": ring("gold", big=(HEART, "ruby"), flanks="emerald"),
        "ring_of_wells": ring("silver", big=(ROUND, "sapphire")),
        "ring_of_springs": ring("tin", studs="aqua"),
        "ring_of_the_deep_well": ring("silver", big=(OCTAGON, "sapphire"), flanks="aqua"),
        "ring_of_the_hare": ring("bronze", big=(RHOMBUS, "quartz"), engraving=SPEED_LINES),
        "ring_of_the_mole": ring("iron", big=(OCTAGON, "topaz"), engraving=CLAW_MARKS),
        "ring_of_cinders": ring("blackened", big=(ROUND, "ember"), engraving=EMBER_CRACKS, engraving_color=ember),
        "ring_of_dew": ring("electrum", big=(DROP, "pearl")),
    }


def outputs():
    return [(os.path.join(art.ITEMS, name + ".png"), image) for name, image in rings().items()]


if __name__ == "__main__":
    sys.exit(art.run(outputs(), sys.argv))
