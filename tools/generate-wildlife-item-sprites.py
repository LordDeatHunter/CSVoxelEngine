"""Generate the native 32x32 dragonfly wing with translucent film.

Run python -I tools/generate-wildlife-item-sprites.py [--check] from the repository root.
"""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

SIZE = 32

WING = [
    "                                ",
    "                                ",
    "                                ",
    "                          ####  ",
    "                        ##moob# ",
    "                      ##mooaat# ",
    "                    ##mooaattv# ",
    "                  ##lbbvamttvt# ",
    "                 #lbbmhmvtvvtv# ",
    "               ##lbvhhmmvvdvvt# ",
    "              #vbbhvmmmvddtvt#  ",
    "            ##lbhhmvmvddttvhv#  ",
    "           #lbbvmmmvvdtvttht#   ",
    "          #vblvmmvvddttvtvt#    ",
    "         #lbhlvvvddtttttvt#     ",
    "        #lbhlvvddmtvttvvtv#     ",
    "       #lbhlvvdmmttvtvttt#      ",
    "      #lbhvvddvmtttvvttt#       ",
    "     #vbhvvdmmvttvvtvtt#        ",
    "     #bvvvdmmmtvvtttt##         ",
    "    #lbvddmmmvvvtttt#           ",
    "    #bvdmmvvvtttvtt#            ",
    "   #lbdmmmvtttttv##             ",
    "   #bdmdmvtvttt##               ",
    "   #mddbvttv###                 ",
    "  #mdmbmt###                    ",
    "  #dmbm##                       ",
    "  #dbm#                         ",
    " #dbmt#                         ",
    "  ####                          ",
    "                                ",
    "                                ",
]

SPRITES = [
    ("dragonfly_wing", WING,
     {"#": (17, 33, 52), "d": (29, 66, 86), "v": (53, 104, 128), "b": (64, 156, 177),
      "t": (93, 181, 208, 174), "m": (151, 219, 236, 186), "l": (197, 243, 246, 208),
      "h": (239, 255, 255), "o": (226, 130, 39), "a": (255, 204, 87)}),
]


def texel_of(rows, palette):
    assert len(rows) == SIZE and all(len(row) == len(rows) for row in rows)

    def texel(x, y):
        c = rows[y][x]
        if c == " ":
            return (0, 0, 0, 0)
        color = palette[c]
        return color if len(color) == 4 else color + (255,)
    return texel


def outputs():
    return [(os.path.join(hell.ITEM_DIR, name + ".png"), hell.png_bytes(SIZE, texel_of(rows, palette)), False)
            for name, rows, palette in SPRITES]


if __name__ == "__main__":
    hell.main(outputs)
