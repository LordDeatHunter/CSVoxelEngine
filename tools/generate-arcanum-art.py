"""Deterministic generator of the Arcanum's art (placeholder art): the open book held in the hand, its inventory icon
and the loose page its page turn flips.

Writes, under OpenGLTest/assets:
  models/item/arcanum.bbmodel + arcanum.png   the open book in the hand, thrown and dropped (Item.HeldModel)
  textures/items/arcanum.png                  the 32x32 inventory icon
  textures/arcana/book/page.png               one written page (36x48 in a 64x64 sheet), the turning page's two sides
  textures/arcana/book/menu.png               the menu's open book (240x156 in a 256x256 sheet), drawn behind its pages

The UV, PNG and JSON machinery is the hell mobs' generator's (tools/generate-hell-mob-models.py), loaded from that
file: no randomness and no image library, so re-running reproduces every file byte for byte. Run from the repo root:
    python -I tools/generate-arcanum-art.py           (writes the files)
    python -I tools/generate-arcanum-art.py --check   (exit 1 if any file differs)

The book lies open in the model's XY plane, its pages facing +Z, the spine along Y, at twice the texel density of the
other held models (one model unit is one texel, 128 to the block in the hand: Magic/Book/BookPose.cs holds the same
numbers), so the ink the game draws on a page (a 32x32 icon, the 16x16 aspect glyphs) lands texel on texel:
  pages   x 2..38 (left: -38..-2), y -24..24, top at z 4
  covers  x 2..42, y -26..26, z -2..0; the spine between them; the ribbon in the gutter, hanging below the cover
The left page keeps its upper 32x32 square (PICTURE) free of ink: the scanned thing's picture is drawn there.
"""
import importlib.util
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))


def _load(name, file):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, file))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


hell = _load("hell_mobs", "generate-hell-mob-models.py")
hash2 = hell.hash2

ASSETS = os.path.join(hell.ROOT, "OpenGLTest", "assets")

# ---- palette: three separated ramps and two inks, dark to light ---------------------------------------

LEATHER = [(44, 24, 18), (70, 40, 26), (98, 58, 36), (128, 82, 50), (160, 112, 72)]
PAPER = [(172, 146, 104), (198, 176, 132), (220, 204, 164), (236, 224, 190)]
RIBBON = [(96, 18, 26), (138, 28, 34), (180, 46, 46), (214, 82, 68)]
INK = (52, 36, 28)
INK_FADED = (104, 78, 56)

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
        # The block's edges: the stacked leaves, light and dark by turns across the thickness
        across = x if face in ("west", "east") else y
        return PAPER[1] if across % 2 == 0 else PAPER[0]
    return paint


def leather(face, x, y, w, h, ax, ay):
    """Worn leather: a mottled middle shade, scuffed light at the edges and corners, a stitched border and a
    diamond tooled into the outside."""
    edge = min(x, y, w - 1 - x, h - 1 - y)
    if face == "south":
        return LEATHER[1] if hash2(x, y, 51) % 5 else LEATHER[0]
    if face == "north" and w > 8:
        if edge == 3 and (x + y) % 3 != 0:
            return LEATHER[0]
        cx, cy = abs(x - w // 2), abs(y - h // 2)
        if cx + cy in (9, 10) and cx <= 9:
            return LEATHER[4] if hash2(x, y, 52) % 4 else LEATHER[3]
    if edge == 0 and hash2(x, y, 53) % 3 == 0:
        return LEATHER[4]
    if edge <= 1 and hash2(x, y, 54) % 4 == 0:
        return LEATHER[3]
    return LEATHER[2 + (hash2(x // 2, y // 2, 55) % 5 == 0) - (hash2(x, y, 56) % 7 == 0)]


def spine(face, x, y, w, h, ax, ay):
    """The spine: darker leather with raised bands."""
    if face in ("north", "south") and y % 12 in (5, 6):
        return LEATHER[3]
    return LEATHER[1] if hash2(x, y, 57) % 4 else LEATHER[0]


def ribbon(face, x, y, w, h, ax, ay):
    light = {"south": 2, "up": 3, "west": 1, "east": 1, "north": 0, "down": 0}[face]
    return RIBBON[max(0, min(3, light + (hash2(x, y, 58) % 6 == 0)))]


BOOK = {
    "name": "arcanum",
    "uuid": 0xB0,
    "skin": 256,
    "group": "Book",
    "cubes": [
        ("cover_left", (-42, -26, -2), (-2, 26, 0), leather),
        ("cover_right", (2, -26, -2), (42, 26, 0), leather),
        ("spine", (-2, -26, -3), (2, 26, -1), spine),
        ("pages_left", (-38, -24, 0), (-2, 24, 4), page_block(left_page)),
        ("pages_right", (2, -24, 0), (38, 24, 4), page_block(right_page)),
        ("ribbon", (-1, -33, -1), (1, 25, 1), ribbon),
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


def menu_sheet(x, y):
    """The menu's open book, the held one seen from straight above: the leather cover round two bare pages, the
    page block's edges at the sides and the foot, the gutter down the middle and the ribbon over it."""
    if x >= MENU_W or y >= MENU_H:
        return (0, 0, 0, 0)
    edge = min(x, y, MENU_W - 1 - x, MENU_H - 1 - y)
    corner = min(x, MENU_W - 1 - x) + min(y, MENU_H - 1 - y)
    if corner < 2:
        return (0, 0, 0, 0)
    # The ribbon down the gutter, its forked tail hanging out at the foot
    if 118 <= x <= 121:
        if y >= 154 and x in (119, 120):
            return (0, 0, 0, 0)
        return RIBBON[1 if x in (118, 121) else 2 + (hash2(x, y, 71) % 6 == 0)] + (255,)
    inside = 6 <= x <= 233 and 5 <= y <= 150
    if not inside:
        if edge == 0:
            return LEATHER[0] + (255,)
        if edge == 3 and (x + y) % 3 != 0:
            return LEATHER[0] + (255,)
        if edge == 1 and hash2(x, y, 73) % 3 == 0:
            return LEATHER[4] + (255,)
        if edge <= 2 and hash2(x, y, 74) % 5 == 0:
            return LEATHER[3] + (255,)
        return LEATHER[2 + (hash2(x // 2, y // 2, 75) % 5 == 0) - (hash2(x, y, 76) % 7 == 0)] + (255,)
    # The page block's cut edges: the sheets seen end on
    if x <= 9 or x >= 230:
        return PAPER[(x % 2) if 7 <= x <= 232 else 0] + (255,)
    if y >= 147:
        return PAPER[y % 2 if y < 150 else 0] + (255,)
    gutter = abs(x - 119.5)
    if gutter < 1:
        return LEATHER[0] + (255,)
    if gutter < 3:
        return PAPER[0] + (255,)
    if gutter < 6:
        return PAPER[1] + (255,)
    if y == 5 or x in (10, 229):
        return PAPER[1] + (255,)
    return paper(x, y, 9) + (255,)


# The icon at half resolution, one string per row; each character covers 2x2 texels of the 32x32 sprite, like the
# hand-made item sprites. L leather (l its light scuff, d its shadow), P paper (p its shade, q the gutter), i ink,
# R ribbon (r its shadow).
ICON = [
    "                ",
    "                ",
    "                ",
    "  lLLLLL  LLLLLl",
    " LpPPPPPqqPPPPPpL"[:16],
    " LPiiiPPqqPiiiPPL"[:16],
    " LPPPPPPqqPPPPPPL"[:16],
    " LPi  iPqqPiiiiPL"[:16],
    " LPi  iPqqPPPPPPL"[:16],
    " LPiiiiPqqPiiiPPL"[:16],
    " LPPPPPPqqPPPPPPL"[:16],
    " LPiiiPPqqPiiiiPL"[:16],
    " LpPPPPPqqPPPPPpL"[:16],
    " dLLLLLLRRLLLLLLd"[:16],
    "  ddddddRrdddddd",
    "        Rr      ",
]
ICON_COLORS = {
    "L": LEATHER[2], "l": LEATHER[4], "d": LEATHER[0], "P": PAPER[2], "p": PAPER[1], "q": PAPER[0],
    "i": INK, "R": RIBBON[2], "r": RIBBON[0],
}


def icon_texel(x, y):
    row = ICON[y // 2]
    ch = row[x // 2] if x // 2 < len(row) else " "
    if ch == " ":
        # The square left free on the left page shows paper too
        if 3 <= y // 2 <= 12 and 1 <= x // 2 <= 14:
            return PAPER[3] + (255,)
        return (0, 0, 0, 0)
    color = ICON_COLORS[ch]
    # A dithered second shade keeps the flat cells from reading as vector art
    if ch == "L" and hash2(x, y, 61) % 5 == 0:
        color = LEATHER[3]
    if ch == "P" and hash2(x, y, 62) % 9 == 0:
        color = PAPER[3]
    if ch == "i" and (x + y) % 2 == 1 and hash2(x, y, 63) % 2 == 0:
        color = INK_FADED
    return color + (255,)


def outputs():
    text = hell.inline_number_arrays(json.dumps(project(BOOK), indent=4)) + "\n"
    return [
        (os.path.join(ASSETS, "models", "item", "arcanum.bbmodel"), text.encode("utf-8"), True),
        (os.path.join(ASSETS, "models", "item", "arcanum.png"), hell.skin(cubes_rig(BOOK)), False),
        (os.path.join(ASSETS, "textures", "items", "arcanum.png"), hell.png_bytes(32, icon_texel), False),
        (os.path.join(ASSETS, "textures", "arcana", "book", "page.png"), hell.png_bytes(64, page_sheet), False),
        (os.path.join(ASSETS, "textures", "arcana", "book", "menu.png"), hell.png_bytes(256, menu_sheet), False),
    ]


if __name__ == "__main__":
    hell.main(outputs)
