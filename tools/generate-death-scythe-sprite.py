"""Deterministic generator of the Death Scythe's sprite.

The user's own 16x16 drawing, redrawn by hand at 32x32: the same pose, silhouette and colors (its six colors, plus one
step between the two middle grays, one in the shaft and one for the brightest streak of the edge). A thin bright edge
runs along the outside of the blade, the inside is dark; the shaft is worn pale in the middle and wrapped below it.

Run from the repo root:
    python -I tools/generate-death-scythe-sprite.py           (writes the sprite)
    python -I tools/generate-death-scythe-sprite.py --check   (exit 1 if the file differs)
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import progression_art_common as art  # noqa: E402

# k j (outlines), i h f (shaft, the blade's dark side), t d (the face), b a (the edge)
SWATCHES = art.keyed("kjihftdba", "15121a 1c1921 2a2833 383845 5a5e66 747a7f 8d9596 c8cccb e4e9e4")

SCYTHE = (
    ".............ffffffh............",
    ".........ffffbbaaabbhhh.........",
    ".......ffdbbbbbbbbbbbddhh.......",
    "......fbbbddddddddbbbbbdthh.....",
    ".....fbbbddtffffftdddbbbddtj....",
    ".....fbbbdtffffffttdddbbdddtj...",
    "....fbbdtffhhhffffttdddbdddfdj..",
    "....fbbthhh...hhjfftdddddtftddj.",
    "....hdth.........jfftdddtfhfttj.",
    "....hhh...........jftddtfhhhhfj.",
    "...................kfttfhhhkkkk.",
    "....................kttfhkk.....",
    "...................jdttfhk......",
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
