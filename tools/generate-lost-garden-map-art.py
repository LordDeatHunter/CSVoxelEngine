"""Placeholder art for the Lost Garden's map marks (logged in USER_TODO.md; replace the PNGs, then delete this script).

Writes two 32x32 sprites:
  OpenGLTest/assets/textures/ui/map/lost_garden.png      the map pin: a grassy hill, lit left and shaded right like the
                                                         pyramid's, with an arched doorway in its foot under a wreath of
                                                         leaves and amber blossoms, a dark outline round it
  OpenGLTest/assets/textures/items/lost_garden_map.png   the item: the tower map's parchment (read from
                                                         items/tower_map.png, so the maps share a sheet), its ink scrubbed
                                                         off, the same hill drawn small and the red X before its door

Limited palette, hard pixels, no blends. Run from the repo root:  python tools/generate-lost-garden-map-art.py [--check]
--check only compares the files on disk with what the script would write.
"""
import sys
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
TEXTURES = ROOT / "OpenGLTest" / "assets" / "textures"

CLEAR = (0, 0, 0, 0)
INKS = {
    "o": (52, 34, 20, 255),     # outline
    "D": (40, 26, 16, 255),     # doorway
    "L": (177, 197, 104, 255), "l": (145, 174, 84, 255), "m": (113, 152, 68, 255),    # the hill's lit side
    "s": (87, 128, 61, 255), "d": (66, 105, 57, 255),                                # its shaded side
    "V": (49, 85, 58, 255), "v": (38, 63, 50, 255),                                 # the wreath
    "a": (255, 184, 58, 255), "A": (232, 141, 27, 255),                             # blossoms
    "e": (121, 89, 54, 255), "E": (80, 55, 34, 255),                                # bare earth beside the door
}
RED = [(216, 32, 53, 255), (177, 26, 57, 255), (138, 20, 55, 255)]
PARCHMENT = {(226, 204, 150, 255), (192, 169, 122, 255), (159, 134, 95, 255), (134, 108, 74, 255), (117, 90, 61, 255)}
PARCHMENT_FILL = (192, 169, 122, 255)

PIN = (
    "............LLLL................",
    "..........LLLlllls..............",
    ".........LLlllllmsss............",
    "........LLllllllmssss...........",
    ".......LLlllLllmmsssss..........",
    "......LLlllllllmmssssss.........",
    ".....LLlllllllmmmsssdsss........",
    ".....LlllLllllmmmssssssss.......",
    "....LLllllllVVVVVVssssssss......",
    "...LLlllllVVVaVVaVVVssssss......",
    "...LlllLlVVaVVVVVVaVVsdssss.....",
    "..LLllllVVVVvDDDDvVVVVssssss....",
    "..LlllllVaVvDDDDDDvVaVssssss....",
    ".LLllllVVVvDDDDDDDDvVVVssdsss...",
    ".LlllLlVVvDDDDDDDDDDvVVssssss...",
    "LLlllllVaeDDDDDDDDDDEaVsssssss..",
    "LlllllmVVeDDDDDDDDDDEVVssssdss..",
    "LllLllmmVeDDDDDDDDDDEVssssssss..",
    "lllllmmmeeDDDDDDDDDDEEsssdssss..",
    "mlmmmmmmeeDDDDDDDDDDEEssssssdd..",
)
SMALL = (
    "......LLll......",
    "....LLlllmss....",
    "...LllllmssSs...",
    "..LlllVVVVsss...",
    "..LllVaVVaVsss..",
    ".LlllVDDDDVsss..",
    ".LllVaDDDDaVsss.",
    "LlllVDDDDDDVssss",
    "lllmeDDDDDDEsssd",
    "lmmmeDDDDDDEssdd",
)


def draw(img, rows, x0, y0):
    """The picture at a place, with the outline round every pixel of it."""
    shape = {(x0 + x, y0 + y): INKS[c if c != "S" else "s"]
             for y, row in enumerate(rows) for x, c in enumerate(row) if c != "."}
    px = img.load()
    for (x, y), color in shape.items():
        px[x, y] = color
        for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1)):
            if (x + dx, y + dy) not in shape and 0 <= x + dx < 32 and 0 <= y + dy < 32:
                px[x + dx, y + dy] = INKS["o"]


def map_pin():
    img = Image.new("RGBA", (32, 32), CLEAR)
    draw(img, PIN, 1, 6)
    return img


def item_sprite():
    base = Image.open(TEXTURES / "items" / "tower_map.png").convert("RGBA")
    img = base.copy()
    px = img.load()
    # The tower and the X go: every pixel that is neither parchment nor clear takes the sheet's mottle from its mirror
    # across the middle (or plain parchment where that is ink too)
    for y in range(32):
        for x in range(32):
            c = px[x, y]
            if c == CLEAR or c in PARCHMENT:
                continue
            mirror = base.getpixel((31 - x, y))
            px[x, y] = mirror if mirror in PARCHMENT else PARCHMENT_FILL
    draw(img, SMALL, 8, 9)
    # The red X before the door, each stroke pixel with a darker one to its right, so it reads at the hotbar's size
    for i in range(5):
        for x in {13 + i, 17 - i}:
            y = 21 + i
            px[x, y] = RED[0] if i == 2 else RED[1]
            if px[x + 1, y] not in RED:
                px[x + 1, y] = RED[2]
    return img


def main():
    check = "--check" in sys.argv[1:]
    outputs = {TEXTURES / "ui" / "map" / "lost_garden.png": map_pin(),
               TEXTURES / "items" / "lost_garden_map.png": item_sprite()}
    differ = False
    for path, img in outputs.items():
        if check:
            same = path.exists() and Image.open(path).convert("RGBA").tobytes() == img.tobytes()
            print(f"{'same' if same else 'DIFFERS'}: {path.relative_to(ROOT)}")
            differ |= not same
        else:
            img.save(path)
            print(f"wrote {path.relative_to(ROOT)}")
    sys.exit(1 if differ else 0)


if __name__ == "__main__":
    main()
