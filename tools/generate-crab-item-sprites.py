"""Deterministic generator of the crab's drop sprites (placeholder art).

Writes, under OpenGLTest/assets/textures/items:
  crab_claw.png           a raw claw off a beach crab: a dull orange shell with its dark-tipped pincer
  cooked_crab_claw.png    the same claw off the campfire, gone bright red, the white meat showing at the break
  sharp_crab_claw.png     a rare claw worn to a blade: one long hooked finger, its edge pale and its point dark

Each sprite is drawn at half resolution, one string per row and one character per 2x2 texels of the 32x32 image,
with its own small palette: ' ' is transparent and '#' the outline. The PNG encoder and the write/--check routine
are the hell mobs' generator's (tools/generate-hell-mob-models.py), so re-running reproduces every file byte for
byte. Run from the repo root:
    python -I tools/generate-crab-item-sprites.py           (writes the files)
    python -I tools/generate-crab-item-sprites.py --check   (exit 1 if a file differs)
"""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

SIZE = 32

# A claw standing upright: the open pincer on top, the arm's broken end (m: meat) at the bottom
CLAW = [
    "          ###   ",
    "    ###  #SS#   ",
    "   #hSS# #sSS#  ",
    "  #hSSS#  #sS#  ",
    "  #SSSs#  #sS#  ",
    "  #SSSs#  #SS#  ",
    "  #SSSss##sSS#  ",
    "  #sSSSSSSSSs#  ",
    "   #sSSSSSSs#   ",
    "    #ssSSss#    ",
    "     #dssd#     ",
    "     #dssd#     ",
    "     #ddsd#     ",
    "     #mMmm#     ",
    "     #mmmm#     ",
    "      ####      ",
]

# A single hooked finger lying diagonally like a knife: the point top right, the edge (e) on its inner curve, the
# knuckle at the bottom left held as the grip
SHARP_CLAW = [
    "             ## ",
    "            #t# ",
    "           #ts# ",
    "          #sSe# ",
    "         #sSe#  ",
    "        #sSSe#  ",
    "       #sShe#   ",
    "      #sShSe#   ",
    "     #sShSe#    ",
    "    #sSSSe#     ",
    "   #dsSSe#      ",
    "  #ddsss#       ",
    " #dddd##        ",
    " #ddd#          ",
    "  ###           ",
    "                ",
]

SPRITES = [
    ("crab_claw", CLAW,
     {"#": (58, 34, 26), "s": (168, 92, 52), "S": (206, 124, 66), "h": (236, 176, 112), "d": (120, 62, 38),
      "m": (196, 170, 150), "M": (226, 206, 188)}),
    ("cooked_crab_claw", CLAW,
     {"#": (78, 20, 16), "s": (196, 48, 30), "S": (232, 82, 44), "h": (250, 160, 110), "d": (150, 34, 24),
      "m": (236, 226, 214), "M": (252, 248, 240)}),
    ("sharp_crab_claw", SHARP_CLAW,
     {"#": (52, 24, 20), "s": (176, 74, 40), "S": (220, 112, 56), "h": (248, 182, 120), "e": (250, 232, 206),
      "d": (112, 46, 30), "t": (40, 22, 22)}),
]


def texel_of(rows, palette):
    def texel(x, y):
        c = rows[y // 2][x // 2]
        if c == " ":
            return (0, 0, 0, 0)
        return palette[c] + (255,)
    return texel


def outputs():
    return [(os.path.join(hell.ITEM_DIR, name + ".png"), hell.png_bytes(SIZE, texel_of(rows, palette)), False)
            for name, rows, palette in SPRITES]


if __name__ == "__main__":
    hell.main(outputs)
