"""Shared pieces of the arcana art generators (generate-arcana-*.py): the aspect color table, the per-aspect
shade ramps, the ASCII pixel-map reader and the PNG writer.

The main colors are the design's table (the code uses the same one); every ramp is built around its aspect's main
color with fixed steps, never blended at draw time, so a sprite only ever holds its ramp's swatches.
"""
import colorsys
import os

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TEXTURES = os.path.join(ROOT, "OpenGLTest", "assets", "textures")

ASPECTS = {
    "fire": "FF6A1F", "frost": "8FD8FF", "water": "2F7BE6", "earth": "A8743F", "air": "DDF3E4",
    "growth": "5FBF3A", "storm": "F5E14A", "void": "5B2A8C", "light": "FFF3B8", "blood": "B3122E",
    "time": "C9A24B", "gravity": "7A6CFF", "mirror": "C7D3DE", "hunger": "7E8F1E", "echo": "3FD0B8",
    "metal": "7F8A96", "soul": "E58AD8",
}
FUSED = {
    "steam": "D9DEE3", "magma": "E0401A", "mud": "6B5136", "blizzard": "BFE3F5", "plasma": "FF4FA0",
    "tempest": "6FA6C9", "crystal": "A6F0E8", "rot": "6E5A24", "eclipse": "2A1220", "prism": "F2B8FF",
}
ALL = {**ASPECTS, **FUSED}

# The ink every glyph and orb is outlined with: one near-black shared by the whole family.
INK = (24, 18, 30, 255)


def rgb(hex_color):
    return tuple(int(hex_color[i:i + 2], 16) for i in (0, 2, 4))


def _shade(color, value_scale, sat_scale, hue_shift):
    h, s, v = colorsys.rgb_to_hsv(*(c / 255 for c in color))
    h = (h + hue_shift) % 1.0
    s = min(1.0, max(0.0, s * sat_scale))
    v = min(1.0, max(0.0, v * value_scale))
    return tuple(round(c * 255) for c in colorsys.hsv_to_rgb(h, s, v)) + (255,)


def _lift(color, amount):
    """Moves a color toward white by amount (0..1), for the light end of a ramp."""
    return tuple(round(c + (255 - c) * amount) for c in color) + (255,)


def ramp(name):
    """The five swatches of an aspect: k (deep shade), d (shade), m (the main color), l (light), w (glint).

    Shades cool toward blue-violet and lights lift toward white, so the steps stay apart on every hue. The few
    aspects whose main color is nearly black or nearly white get hand-set ends instead.
    """
    main = rgb(ALL[name])
    hand = RAMP_OVERRIDES.get(name, {})
    swatches = {
        "k": _shade(main, 0.38, 1.10, 0.03),
        "d": _shade(main, 0.66, 1.08, 0.015),
        "m": main + (255,),
        "l": _lift(main, 0.42),
        "w": _lift(main, 0.80),
    }
    for key, value in hand.items():
        swatches[key] = rgb(value) + (255,)
    return swatches


RAMP_OVERRIDES = {
    # pale aspects: the shade steps carry the form, each with its own cast so the four stay apart
    "air": {"k": "5E8F86", "d": "9CCDB6", "w": "FFFFFF"},
    "light": {"k": "B8862F", "d": "E8C56A", "l": "FFF9DC", "w": "FFFFFF"},
    "mirror": {"k": "4A5A72", "d": "8496AC", "l": "E6EDF3", "w": "FFFFFF"},
    "steam": {"k": "6C7284", "d": "A5ACB8", "l": "EEF1F4", "w": "FFFFFF"},
    "blizzard": {"k": "4E7FA8", "d": "86B8DC", "w": "FFFFFF"},
    "frost": {"k": "2F6FB0", "d": "55A6E6", "w": "F2FBFF"},
    "crystal": {"k": "2E8C8C", "d": "62C8C2", "w": "F4FFFD"},
    "prism": {"k": "8650A8", "d": "C583E0", "w": "FFF2FF"},
    # dark aspects: the light end is what reads on a dark panel
    "void": {"k": "241040", "d": "3D1B66", "l": "A970E0", "w": "DDB8FF"},
    "eclipse": {"k": "12060E", "d": "1C0B16", "l": "C4465A", "w": "FFB36B"},
    "mud": {"k": "2E2118", "d": "4A3725", "l": "8F7250", "w": "B89A73"},
    "rot": {"k": "2C2410", "d": "4B3D18", "l": "9A8436", "w": "C8B45A"},
    "blood": {"k": "4A0A1C", "d": "7C0E25", "l": "E0405A", "w": "FF9AA2"},
    "storm": {"k": "9A6A12", "d": "D9A520", "l": "FFF39A", "w": "FFFFFF"},
    "metal": {"k": "353C4A", "d": "566070", "l": "A9B4C0", "w": "E4EAF0"},
    "earth": {"k": "4A2F22", "d": "7A5230", "l": "C99A62", "w": "E8C99A"},
    "time": {"k": "5C4018", "d": "94702A", "l": "E6C878", "w": "FFF0B8"},
    "hunger": {"k": "2E3A10", "d": "566418", "l": "A8BC3A", "w": "DCE88A"},
}


def parse(rows, width=None):
    """Checks an ASCII pixel map (a list of equal-length strings) and returns it."""
    width = width or len(rows[0])
    for i, row in enumerate(rows):
        if len(row) != width:
            raise ValueError("row %d is %d wide, expected %d: %r" % (i, len(row), width, row))
    return rows


def paint(rows, swatches, outline=True, ink=INK):
    """Paints an ASCII map with a swatch table; '.' is empty. With outline, every empty texel that touches a painted
    one by an edge becomes ink, so the contour is exactly one texel thick with no doubled corners."""
    height, width = len(rows), len(rows[0])
    image = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    px = image.load()
    for y, row in enumerate(rows):
        for x, key in enumerate(row):
            if key == ".":
                continue
            px[x, y] = ink if key == "o" else swatches[key]
    if not outline:
        return image
    filled = [[rows[y][x] != "." for x in range(width)] for y in range(height)]
    for y in range(height):
        for x in range(width):
            if filled[y][x]:
                continue
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nx, ny = x + dx, y + dy
                if 0 <= nx < width and 0 <= ny < height and filled[ny][nx]:
                    px[x, y] = ink
                    break
    return image


def save(image, path, check):
    """Writes the PNG, or with check compares it to the file on disk. Returns True when the file is as generated."""
    if check:
        if not os.path.exists(path):
            return False
        return list(Image.open(path).convert("RGBA").getdata()) == list(image.getdata()) \
            and Image.open(path).size == image.size
    os.makedirs(os.path.dirname(path), exist_ok=True)
    image.save(path, optimize=True)
    return True
