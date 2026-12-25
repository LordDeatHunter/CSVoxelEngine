"""The green of the Lost Garden's plants, taken from the meadow's: the ramp and leaf fans of the bush (generate-shrubs.py), the
stalk and leaf of the sunflower and the leaves of the buttercup (generate-ground-cover-art.py), the close steps of the grass
top. Every garden generator and those two draw their greenery from here, so a plant of the garden looks grown in the same
world. A library: running it writes nothing.
"""


def ramp(hexes):
    return [tuple(bytes.fromhex(h)) + (255,) for h in hexes.split()]


# The bush, dark to light: its shadows lean to a cold blue green, its lights to olive
BUSH_HEX = ["#263f32", "#31553a", "#426939", "#57803d", "#719844", "#91ae54", "#b1c568"]
BUSH = ramp(" ".join(h[1:] for h in BUSH_HEX))
# One step under the bush, for a hedge that stands in the dark
DEEP = ramp("1b302a") + BUSH[:5]
# The sunflower's stalk and leaf
STALK_HEX = "29462e 396037 55803e 789e46 a7bd5d"
STALK = ramp(STALK_HEX)
# A sward: the four steps of the grass top, warmed a little toward the bush since the garden's grass takes no tint, and the
# lit step of its upper edge
SWARD = ramp("3a723b 458041 508d48 5c9b51 6eaa5a")


def bush(*steps):
    """A ramp of some of the bush's steps, 0 the darkest."""
    return [BUSH[i] for i in steps]


# Leaves as rows of ramp steps, '.' clear. Broad leaves in a fan, a curled one and a tip: the bush
FAN = ["...45....", "..453..34", "..343.453", "43.22343.", "3542222..", ".3431143.", "..214543.", "...1332..", "....1...."]
CURL = ["..4554.", ".45332.", "3432.34", "22.3543", ".23232.", "..121..", "...1..."]
TIP = ["...45", ".4543", "3432.", "232..", ".1..."]
# The sunflower's one broad leaf, growing to the right from its first column
BLADE = [".....44433...", "...34333223..", "..3322221113.", ".223334432112", "1223222232111", "112211112221.", "...11001112..", ".......001..."]
# The buttercup's toothed leaf, growing up to the left from its last column
SPRIG = ["..45....", "45443...", "34332...", ".223234.", "...1233.", "....1211", "......10"]


def lay(put, rows, x, y, colors, flip=False, shade=0):
    """Lays a leaf with its first row and column at x, y: put(x, y, color) for each of its texels."""
    for dy, row in enumerate(rows):
        for dx, step in enumerate(row[::-1] if flip else row):
            if step != ".":
                put(x + dx, y + dy, colors[max(0, min(len(colors) - 1, int(step) + shade))])
