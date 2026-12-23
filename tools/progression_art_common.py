"""Shared pieces of the progression art generators (generate-progression-*.py, generate-chest-ring-sprites.py):
texture paths, hex ramps, the ASCII pixel-map painter, the luminance-rank recolor and the PNG writer.

Every sprite these scripts write holds only swatches from fixed ramps: nothing is blended at draw time.
"""
import os

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TEXTURES = os.path.join(ROOT, "OpenGLTest", "assets", "textures")
ITEMS = os.path.join(TEXTURES, "items")
BLOCKS = os.path.join(TEXTURES, "blocks")

CLEAR = (0, 0, 0, 0)


def rgba(hex_color):
    return tuple(int(hex_color[i:i + 2], 16) for i in (0, 2, 4)) + (255,)


def ramp(text):
    """A ramp from a string of space-separated hex colors, darkest first."""
    return [rgba(part) for part in text.split()]


def keyed(keys, text):
    """A swatch table: the i-th character of keys names the i-th color of the ramp."""
    colors = ramp(text)
    if len(keys) != len(colors):
        raise ValueError("%d keys for %d colors" % (len(keys), len(colors)))
    return dict(zip(keys, colors))


def load(folder, name):
    return Image.open(os.path.join(folder, name + ".png")).convert("RGBA")


def luma(color):
    return 0.299 * color[0] + 0.587 * color[1] + 0.114 * color[2]


def recolor(image, colors, keep=None):
    """Repaints every opaque texel with the ramp swatch at its color's luminance rank among the image's own colors
    (the darkest source color takes colors[0], the lightest colors[-1]). keep(color) -> True leaves a texel as is and
    out of the ranking."""
    src = image.load()
    width, height = image.size
    shades = sorted({src[x, y] for y in range(height) for x in range(width)
                     if src[x, y][3] > 0 and not (keep and keep(src[x, y]))}, key=luma)
    last = max(1, len(shades) - 1)
    table = {shade: colors[round(i * (len(colors) - 1) / last)] for i, shade in enumerate(shades)}
    out = image.copy()
    px = out.load()
    for y in range(height):
        for x in range(width):
            if src[x, y] in table:
                px[x, y] = table[src[x, y]]
    return out


def paint(rows, swatches, size=32, at=(0, 0)):
    """Paints an ASCII map ('.' is empty) with a swatch table onto a clear size x size canvas, its top-left at `at`."""
    width = len(rows[0])
    image = Image.new("RGBA", (size, size), CLEAR)
    px = image.load()
    for y, row in enumerate(rows):
        if len(row) != width:
            raise ValueError("row %d is %d wide, expected %d: %r" % (y, len(row), width, row))
        for x, key in enumerate(row):
            if key != ".":
                px[at[0] + x, at[1] + y] = swatches[key]
    return image


def stamp(image, rows, swatches, at):
    """Paints an ASCII map over an existing image; '.' leaves the texel below as it is."""
    px = image.load()
    for y, row in enumerate(rows):
        for x, key in enumerate(row):
            if key != ".":
                px[at[0] + x, at[1] + y] = swatches[key]


def outline(image, ink):
    """Inks every clear texel that touches a painted one by an edge: a contour exactly one texel thick."""
    width, height = image.size
    src = image.copy().load()
    px = image.load()
    for y in range(height):
        for x in range(width):
            if src[x, y][3] > 0:
                continue
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nx, ny = x + dx, y + dy
                if 0 <= nx < width and 0 <= ny < height and src[nx, ny][3] > 0:
                    px[x, y] = ink
                    break
    return image


def save(image, path, check):
    """Writes the PNG, or with check compares it to the file on disk. Returns True when the file is as generated."""
    if check:
        if not os.path.exists(path):
            return False
        old = Image.open(path).convert("RGBA")
        return old.size == image.size and old.tobytes() == image.tobytes()
    image.save(path, optimize=True)
    return True


def run(outputs, argv):
    """The generators' shared main: writes every (path, image) pair, or with --check reports the stale ones."""
    check = "--check" in argv
    stale = [path for path, image in outputs if not save(image, path, check)]
    if check and stale:
        print("stale or missing:")
        for path in stale:
            print("  " + os.path.relpath(path, ROOT))
        return 1
    print(("checked" if check else "wrote") + " %d files" % len(outputs))
    return 0
