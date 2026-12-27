"""Deterministic generator of the Death Scythe's sprite.

The user's own 16x16 drawing, redrawn by hand at 32x32: the same pose, silhouette and colors, with
steps between their grays. The blade is shaded along its curve: a honed edge on the outside with two glints, the dark line
where it was ground, a face with one slanted glint and a dark inner side; the shaft is worn pale in the middle and
wrapped below it.

Run from the repo root:
    python -I tools/generate-death-scythe-sprite.py           (writes the sprite)
    python -I tools/generate-death-scythe-sprite.py --check   (exit 1 if the file differs)
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

# 0-9 the blade from its outline to the brightest glint; k j (outlines), i h f t d the shaft
SWATCHES = art.keyed("0123456789", "15121a 2a2833 383845 4b4f5a 5f646d 767d82 8d9596 abb2b0 c8cccb eef2ec")
SWATCHES.update(art.keyed("kjihftd", "15121a 1c1921 2a2833 383845 5a5e66 747a7f 8d9596"))

SCYTHE = (
    ".............2222111............",
    ".........22227899872111.........",
    ".......227889887778876211.......",
    "......278877665556678765411.....",
    ".....27876543333345678754310....",
    ".....288643455444334678654310...",
    "....28964343222345543578655430..",
    "....2885321...11035654357646760.",
    "....2752.........04665435535650.",
    "....211...........0576533322340.",
    "...................057542100000.",
    "....................0654210.....",
    "...................1786420......",
    "..................jfjjdtfk......",
    ".................jfhhijjk.......",
    "................jfhhik..........",
    "...............jffhik...........",
    "..............jtfhik............",
    ".............jtfhik.............",
    "............jdfhik..............",
    "...........jjfhik...............",
    "..........jthjik................",
    ".........jjffhk.................",
    "........jthjhk..................",
    ".......jjffhk...................",
    "......jthjhk....................",
    ".....jjffhk.....................",
    "...jfthhik......................",
    "..jftfhhik......................",
    "..jffhhik.......................",
    "..jhhhik........................",
    "...kkkk.........................",
)

if __name__ == "__main__":
    sys.exit(art.run([(os.path.join(art.ITEMS, "death_scythe.png"), art.paint(SCYTHE, SWATCHES))], sys.argv))
