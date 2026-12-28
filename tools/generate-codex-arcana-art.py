"""Deterministic generator of the Codex Arcana's 3D art: the open book held in the hand, the loose page its page turn flips
and the menu's spread. The book's flat picture is the hand-drawn sprite textures/items/codex_arcana.png, which this
script never writes; everything here is painted in that sprite's own colors so the open book is the same book.

Writes, under OpenGLTest/assets:
  models/item/codex_arcana.bbmodel + codex_arcana.png   the open book in the hand, thrown and dropped (Item.HeldModel)
  textures/arcana/book/page.png               one written page (36x48 in a 64x64 sheet), the turning page's two sides
  textures/arcana/book/menu.png               the menu's open book (240x156 in a 256x256 sheet), drawn behind its pages

The UV, PNG and JSON machinery is the hell mobs' generator's (tools/generate-hell-mob-models.py), loaded from that
file: no randomness and no image library, so re-running reproduces every file byte for byte. Run from the repo root:
    python -I tools/generate-codex-arcana-art.py           (writes the files)
    python -I tools/generate-codex-arcana-art.py --check   (exit 1 if any file differs)

The book lies open in the model's XY plane, its pages facing +Z, the spine along Y, at twice the texel density of the
other held models (one model unit is one texel, 128 to the block in the hand: Magic/Book/BookPose.cs holds the same
numbers), so the ink the game draws on a page (the 32x32 picture) lands texel on texel:
  pages   x 2..38 (left: -38..-2), y -24..24, top at z 4
  covers  x 2..42, y -26..26, z -2..0; the spine between them
The left page keeps its upper 32x32 square (PICTURE) free of ink: the scanned thing's picture is drawn there.
"""
import importlib.util
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

HERE = os.path.dirname(os.path.abspath(__file__))


def _load(name, file):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, file))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


hell = _load("hell_mobs", "generate-hell-mob-models.py")
hash2 = hell.hash2

ASSETS = os.path.join(hell.ROOT, "OpenGLTest", "assets")

# ---- palette: the sprite's own colors (textures/items/codex_arcana.png) ---------------------------------

# Leather: the outline, then dark to light
LEATHER = [(0x44, 0x29, 0x23), (0x6C, 0x3E, 0x2F), (0x8A, 0x4E, 0x3A), (0xA2, 0x61, 0x4B)]
# The page block's two tones, which checker its cut edge on the sprite
PAGE_DARK = (0xC2, 0xBC, 0xAB)
PAGE_LIGHT = (0xE0, 0xD6, 0xBA)
PAPER = [PAGE_DARK, PAGE_DARK, PAGE_LIGHT, PAGE_LIGHT]
# The emblem: its lilac rim, the dark violet ring, the violet body and the pink heart
EMBLEM_RIM = (0xE8, 0x9D, 0xFF)
EMBLEM_RING = (0x90, 0x39, 0xB2)
EMBLEM_BODY = (0xDC, 0x72, 0xFF)
EMBLEM_HEART = (0xFF, 0x9E, 0xF9)
# Ink is the leather's outline and its dark tone
INK = LEATHER[0]
INK_FADED = LEATHER[1]

PAGE_W, PAGE_H = 36, 48
# The square of the left page the scanned thing's picture is drawn in: left, top, side (texels from the page's top left)
PICTURE = (2, 3, 32)


def words(row, width, seed, left=3, right=3):
    """The ink runs of one written line: word-long dashes with gaps, a short last word."""
    cells = set()
    x = left
    n = 0
    while x < width - right:
        length = 2 + hash2(row, n, seed) % 5
        end = min(width - right, x + length)
        if hash2(row, n, seed + 1) % 9 != 0:
            cells.update(range(x, end))
        x = end + 1 + hash2(row, n, seed + 2) % 2
        n += 1
    return cells


def paper(x, y, inner):
    """The page under its ink: darker into the gutter (inner is the distance from it), a faint speckle."""
    if inner == 0:
        return PAPER[0]
    if inner <= 2:
        return PAPER[1]
    if hash2(x, y, 7) % 13 == 0:
        return PAPER[3]
    return PAPER[2]


def right_page(x, y):
    """A written page: a title, its rule, a drop cap and lines of text."""
    inner = x
    if y == 4 and 8 <= x <= 26 and hash2(x, 0, 21) % 6 != 0:
        return INK
    if y == 6 and 5 <= x <= 30:
        return INK_FADED
    if 10 <= y <= 14 and 3 <= x <= 6:
        return INK if (x in (3, 6) or y in (10, 14) or (x + y) % 2 == 0) else INK_FADED
    if y >= 10 and y <= 44 and y % 4 == 2:
        left = 8 if y <= 14 else 3
        if x in words(y, PAGE_W, 31, left):
            return INK if hash2(x, y, 33) % 5 != 0 else INK_FADED
    return paper(x, y, inner)


def left_page(x, y):
    """The picture page: corner ticks round the free square, a caption under it."""
    inner = PAGE_W - 1 - x
    px, py, side = PICTURE
    lx, ly = x - (px - 1), y - (py - 1)
    last = side + 1
    if lx in (0, last) and (ly in range(0, 4) or ly in range(last - 3, last + 1)):
        return INK_FADED
    if ly in (0, last) and (lx in range(0, 4) or lx in range(last - 3, last + 1)):
        return INK_FADED
    if y in (40, 44) and x in words(y, PAGE_W, 41, 5, 5):
        return INK if hash2(x, y, 43) % 5 != 0 else INK_FADED
    return paper(x, y, inner)


def page_block(surface):
    def paint(face, x, y, w, h, ax, ay):
        if face == "south":
            return surface(x, y)
        # The block's cut edges: the sprite's checker of the two page tones
        across = x if face in ("west", "east") else y
        along = y if face in ("west", "east") else x
        return PAGE_LIGHT if (across + along) % 2 == 0 else PAGE_DARK
    return paint


# The covers' leather, one digit per sprite-sized pixel (two texels a side, so the 3D book's pixels are as large as the
# sprite's at the same book size): the index into LEATHER. Drawn after the sprite: a broad ragged light patch along the
# top edge, smaller ones lower down, the dark tone stepping in toward the bottom and one corner, the outline cutting
# each corner. The two covers differ.
LEATHER_FRONT = [
    "00000000000000000000",
    "00123333333333322100",
    "01233333333333332210",
    "02333333333333322210",
    "02333333333322222110",
    "02233333332222222110",
    "02223333222223322110",
    "02222332222233322110",
    "02222222222222221110",
    "01222222222222221110",
    "01122222222222211110",
    "01122222222222111110",
    "01222222222222111110",
    "02233222222222211110",
    "02333322222222211110",
    "02333332222222111110",
    "02233332222221111110",
    "01223322222221111110",
    "01122222222211111110",
    "01112222221111111110",
    "01111222211111221110",
    "01111122111112221110",
    "01111111111111211110",
    "01111111111111111100",
    "00111111111111111100",
    "00000000000000000000",
]
LEATHER_BACK = [
    "00000000000000000000",
    "00223333333322111100",
    "02333333333332211110",
    "02333333333333221110",
    "02233333333333222110",
    "02222333333332222110",
    "01222223333322222110",
    "01122222332222222110",
    "01122222222222222110",
    "01222222222222221110",
    "02223322222222221110",
    "02233332222222211110",
    "02233333222222211110",
    "02223333222222111110",
    "01222332222233211110",
    "01122222222333321110",
    "01122222222333221110",
    "01112222222232211110",
    "01111222222222111110",
    "01111122222221111110",
    "01122112222211111110",
    "01222111221111111110",
    "01122111111111111110",
    "01111111111111111100",
    "00111111111111111100",
    "00000000000000000000",
]
# The spine's leather down its length, by the same pixels
LEATHER_SPINE = "01223332222122211111122110"
PIXEL = 2
assert all(len(row) == 20 for row in LEATHER_FRONT + LEATHER_BACK) and len(LEATHER_FRONT) == len(LEATHER_BACK) == 26
assert len(LEATHER_SPINE) == 26


# The sprite's emblem straightened (its light rim, the dark pinwheel arms, the bright heart), in the leather's pixels;
# one string per row, . for bare leather
EMBLEM = [
    "...eeeee...",
    "..eeffgee..",
    ".eefffigee.",
    "eeffggigfee",
    "eggiiiiggfe",
    "efggiiiigge",
    "eefgiggffee",
    ".eegifffee.",
    "..eegffee..",
    "...eeeee...",
]
EMBLEM_COLORS = {"e": EMBLEM_RIM, "f": EMBLEM_RING, "g": EMBLEM_BODY, "i": EMBLEM_HEART}


def cover(leather, emblem):
    """A cover: the sprite's leather outside (with the emblem in the middle of the front cover), dull leather inside."""
    def paint(face, x, y, w, h, ax, ay):
        if face == "south":
            edge = min(x, y, w - 1 - x, h - 1 - y)
            return LEATHER[0] if edge == 0 else LEATHER[1]
        if face != "north":
            return LEATHER[0]
        px, py = x // PIXEL, y // PIXEL
        if emblem:
            ex, ey = px - (w // PIXEL - len(EMBLEM[0])) // 2, py - (h // PIXEL - len(EMBLEM)) // 2
            if 0 <= ey < len(EMBLEM) and 0 <= ex < len(EMBLEM[0]) and EMBLEM[ey][ex] != ".":
                return EMBLEM_COLORS[EMBLEM[ey][ex]]
        return LEATHER[int(leather[py][px])]
    return paint


def spine(face, x, y, w, h, ax, ay):
    """The spine: the covers' leather running down its length."""
    along = (y if h > w else x) // PIXEL
    return LEATHER[int(LEATHER_SPINE[min(along, len(LEATHER_SPINE) - 1)])]


BOOK = {
    "name": "codex_arcana",
    "uuid": 0xB0,
    "skin": 256,
    "group": "Book",
    "cubes": [
        # The reader's left hand holds the front cover, which carries the emblem
        ("cover_left", (-42, -26, -2), (-2, 26, 0), cover(LEATHER_FRONT, True)),
        ("cover_right", (2, -26, -2), (42, 26, 0), cover(LEATHER_BACK, False)),
        ("spine", (-2, -26, -3), (2, 26, -1), spine),
        ("pages_left", (-38, -24, 0), (-2, 24, 4), page_block(left_page)),
        ("pages_right", (2, -24, 0), (38, 24, 4), page_block(right_page)),
    ],
}


def cubes_rig(rig):
    return {
        "name": rig["name"],
        "uuid": rig["uuid"],
        "skin": rig["skin"],
        "origins": {rig["group"]: (0, 0, 0)},
        "cubes": [(name, rig["group"], frm, to, paint) for name, frm, to, paint in rig["cubes"]],
    }


def project(rig):
    flat = cubes_rig(rig)
    places = hell.pack(flat)
    return {
        "meta": {"format_version": "4.0", "model_format": "free", "box_uv": False},
        "name": rig["name"],
        "resolution": {"width": rig["skin"], "height": rig["skin"]},
        "textures": [{
            "id": "0",
            "name": rig["name"] + ".png",
            "source": rig["name"] + ".png",
            "width": rig["skin"],
            "height": rig["skin"],
            "uv_width": rig["skin"],
            "uv_height": rig["skin"],
            "particle": False,
            "use_as_default": False,
            "render_mode": "default",
        }],
        "elements": [hell.element(flat, i, c, places) for i, c in enumerate(flat["cubes"])],
        "outliner": [{
            "name": rig["group"],
            "origin": [0, 0, 0],
            "color": 0,
            "uuid": hell.uuid(flat, 0x100),
            "export": True,
            "mirror_uv": False,
            "isOpen": True,
            "locked": False,
            "visibility": True,
            "autouv": 0,
            "rotation": [0, 0, 0],
            "children": [hell.uuid(flat, i + 1) for i in range(len(flat["cubes"]))],
        }],
        "animations": [],
    }


def page_sheet(x, y):
    """The loose page: the written page in the sheet's top left, clear elsewhere."""
    if x >= PAGE_W or y >= PAGE_H:
        return (0, 0, 0, 0)
    return right_page(x, y) + (255,)


MENU_W, MENU_H = 240, 156


def menu_leather(x, y):
    """The menu cover's rim in the sprite's manner: light along the top, dark toward the foot and the right, the
    middle tone between, each breaking into the next in uneven runs."""
    run = hash2((x + 2 * y) // 7, 0, 41) % 3 == 0
    if y < 6:
        return 2 if run else 3
    if x > MENU_W - 8 or y > MENU_H - 7:
        return 2 if run else 1
    if y < MENU_H // 2:
        return 3 if run else 2
    return 1 if run else 2


def menu_sheet(x, y):
    """The menu's open book, the held one seen from straight above: the plain leather cover round two bare pages,
    the page block's checkered edges at the sides and the foot, and the gutter down the middle."""
    if x >= MENU_W or y >= MENU_H:
        return (0, 0, 0, 0)
    edge = min(x, y, MENU_W - 1 - x, MENU_H - 1 - y)
    corner = min(x, MENU_W - 1 - x) + min(y, MENU_H - 1 - y)
    if corner < 3:
        return (0, 0, 0, 0)
    inside = 6 <= x <= 233 and 5 <= y <= 150
    if not inside:
        if edge == 0 or corner < 5:
            return LEATHER[0] + (255,)
        return LEATHER[menu_leather(x, y)] + (255,)
    gutter = abs(x - 119.5)
    if gutter < 1:
        return LEATHER[0] + (255,)
    # The page block's cut edges: the sprite's checker
    if x <= 9 or x >= 230 or y >= 147:
        return (PAGE_LIGHT if (x + y) % 2 == 0 else PAGE_DARK) + (255,)
    if gutter < 5 or y == 5 or x in (10, 229):
        return PAGE_DARK + (255,)
    return PAGE_LIGHT + (255,)


def outputs():
    text = hell.inline_number_arrays(json.dumps(project(BOOK), indent=4)) + "\n"
    return [
        (os.path.join(ASSETS, "models", "item", "codex_arcana.bbmodel"), text.encode("utf-8"), True),
        (os.path.join(ASSETS, "models", "item", "codex_arcana.png"), hell.skin(cubes_rig(BOOK)), False),
        (os.path.join(ASSETS, "textures", "arcana", "book", "page.png"), hell.png_bytes(64, page_sheet), False),
        (os.path.join(ASSETS, "textures", "arcana", "book", "menu.png"), hell.png_bytes(256, menu_sheet), False),
    ]


if __name__ == "__main__":
    hell.main(outputs)
