"""The lids of the player's eyes: the half and the shut art of every pair that is drawn open, for a blink and for an eye kept
closed (generate-player-faces.py writes them beside the open paint).

An eye is the same texel art as there: rows of letters from its outer corner to the nose. The lids are derived from it. Everything
round the opening (brow, bags, tears) stays; in each column the lash line comes down over the opening, to its middle or to its lower
edge, so a shut eye keeps the outline of its own lower lid; above it the lid is skin, with the fold where the lashes were. What the
rule draws badly is drawn by hand in HALF and SHUT.
"""

# What shows between the lids: the white, the iris and the glints
OPENING = set("wsdig1234")
LASH = "l"
FOLD, LID, UNDER = "=", "0", "-"

# style: (first row, the art), one for both eyes
HALF = {
    "almond": (9, """
...bbbb
..n...bbb


..=====
.l00000==
..lllllll
....sgggs
.....---"""),
    "lashes": (8, """
.....bbb
...bb...b

....====
...-0000=
.l.000000
..lllllll
.llwwigiw
...lsgggs
....----"""),
    "cat": (9, """
..bbb
....bbbb


.l=======
..lllllll
..lgglggl
...iilii
....---"""),
    "dots": (10, """
....nnn


....---
....lll
....did
....iii
....---"""),
}
SHUT = {
    "almond": (9, """
...bbbb
..n...bbb


..=====
.l00000==
..ll00000
...llllll
.....---"""),
    "lashes": (8, """
.....bbb
...bb...b

....====
...-0000=
...000000
...000000
.ll00000l
...lllll-
.ll.l.l-
...l"""),
    "cat": (9, """
..bbb
....bbbb


...=====
..-00000-
.ll00000l
...lllll
....---"""),
    "dots": (10, """
....nnn



....---
....lll
....---"""),
}


def lids(style, first, art):
    """The half and the shut version of an eye: each its first row and its art."""
    return HALF.get(style) or lowered(first, art, 0.5), SHUT.get(style) or lowered(first, art, 1)


def lowered(first, art, share):
    """The eye with its upper lid over share of the opening."""
    rows = [list(line) for line in art.strip("\n").split("\n")]
    width = max(map(len, rows))
    for row in rows:
        row.extend("." * (width - len(row)))
    columns = {}
    for r, row in enumerate(rows):
        for c, letter in enumerate(row):
            if letter in OPENING:
                columns.setdefault(c, []).append(r)
    top, bottom = min(c[0] for c in columns.values()), max(c[-1] for c in columns.values())
    lashes = {c: min(top + int((bottom - top) * share), column[-1]) for c, column in columns.items()}
    if share == 1 and len(set(lashes.values())) == 1:
        # A line without a corner of its own curls up at the outer one
        lashes[min(lashes)] -= 1
    for c, column in columns.items():
        upper = column[0]
        while upper > 0 and rows[upper - 1][c] == LASH:
            upper -= 1
        for r in range(upper, column[-1] + 1):
            if r < lashes[c]:
                folded = upper > 0 and rows[upper - 1][c] == FOLD
                rows[r][c] = FOLD if r == upper and not folded else LID
            elif r == lashes[c]:
                rows[r][c] = LASH
            elif share == 1:
                rows[r][c] = UNDER
    return first, "\n" + "\n".join("".join(row).rstrip(".") for row in rows)
