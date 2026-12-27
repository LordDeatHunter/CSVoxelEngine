"""Placeholder art for the climate gear (USER_TODO.md "Climate gear"): the HUD's two thermometer icons, drawn here,
and the rimesteel ingot, a recolor of magmasteel's that maps each opaque pixel's luminance rank onto a small fixed ramp,
so it keeps the source's shading in separated steps with no blends. The ore, shard, refined metal, amulet and rimesteel
armor art is the prog-art sessions' own: this script never writes it.

Run from the repository root: python tools/generate-climate-gear-art.py
"""
import os

from PIL import Image

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets")

# Dark to light
RIMESTEEL = [(29, 49, 64), (52, 90, 110), (88, 141, 163), (148, 198, 211), (213, 242, 246), (255, 255, 255)]


def luma(c):
    return 0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2]


def recolor(image, ramp):
    """Maps every opaque pixel onto `ramp` by its luminance rank."""
    image = image.convert("RGBA")
    pixels = image.load()
    w, h = image.size
    targets = [(x, y) for y in range(h) for x in range(w) if pixels[x, y][3] > 0]
    levels = sorted({round(luma(pixels[x, y])) for x, y in targets})
    if not levels:
        return image
    out = image.copy()
    o = out.load()
    for x, y in targets:
        rank = levels.index(round(luma(pixels[x, y])))
        step = rank * len(ramp) // len(levels)
        r, g, b = ramp[min(step, len(ramp) - 1)]
        o[x, y] = (r, g, b, pixels[x, y][3])
    return out


def path(*parts):
    return os.path.join(ROOT, *parts)


def ingot_sprite():
    """rimesteel_ingot: magmasteel's ingot recolored steely ice."""
    recolor(Image.open(path("textures", "items", "magmasteel_ingot.png")), RIMESTEEL).save(
        path("textures", "items", "rimesteel_ingot.png"))


OUTLINE = (26, 22, 32, 255)
GLASS = (196, 206, 220, 255)
GLASS_SHADE = (138, 150, 170, 255)


def thermometer(fluid_dark, fluid_light, level_top):
    """A 32x32 thermometer: an outlined glass tube over a bulb, the fluid up to `level_top`, ticks on the right."""
    image = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    p = image.load()
    cx, cy, radius = 15.5, 24.5, 5.2
    for y in range(32):
        for x in range(32):
            dx, dy = x - cx, y - cy
            in_bulb = dx * dx + dy * dy <= radius * radius
            in_tube = 13 <= x <= 18 and 3 <= y <= 22
            if not (in_bulb or in_tube):
                continue
            edge_bulb = in_bulb and dx * dx + dy * dy > (radius - 1.2) ** 2
            edge_tube = in_tube and (x in (13, 18) or y == 3)
            if (edge_bulb and not (in_tube and 14 <= x <= 17 and y < 21)) or (edge_tube and not in_bulb):
                p[x, y] = OUTLINE
            elif in_bulb or (14 <= x <= 17 and y >= level_top):
                p[x, y] = fluid_light if (x <= 14 or (in_bulb and dx < -1.5 and dy < -0.5)) else fluid_dark
            else:
                p[x, y] = GLASS if x <= 15 else GLASS_SHADE
    for y in (6, 10, 14, 18):
        p[19, y] = OUTLINE
        p[20, y] = OUTLINE
    return image


def climate_icons():
    cold = thermometer((40, 104, 196, 255), (150, 214, 255, 255), 13)
    p = cold.load()
    flake = (214, 240, 255, 255)
    # A small snowflake at the top left: a plus with diagonal tips
    for d in range(-3, 4):
        p[6 + d, 7] = flake
        p[6, 7 + d] = flake
    for x, y in ((4, 5), (8, 5), (4, 9), (8, 9)):
        p[x, y] = flake
    p[6, 7] = (255, 255, 255, 255)
    cold.save(path("textures", "ui", "climate_cold.png"))

    heat = thermometer((178, 34, 22, 255), (255, 132, 52, 255), 8)
    p = heat.load()
    sun, ray = (255, 196, 64, 255), (236, 120, 30, 255)
    # A small sun at the top left: a disc with four rays
    for y in range(4, 11):
        for x in range(3, 10):
            if (x - 6) ** 2 + (y - 7) ** 2 <= 5:
                p[x, y] = sun
    for x, y in ((6, 2), (6, 12), (1, 7), (11, 7), (2, 3), (10, 3), (2, 11), (10, 11)):
        p[x, y] = ray
    heat.save(path("textures", "ui", "climate_heat.png"))


if __name__ == "__main__":
    ingot_sprite()
    climate_icons()
    print("climate gear art written")
