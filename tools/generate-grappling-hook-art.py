"""Placeholder art for the grappling hook (USER_TODO.md "Grappling hook").

Writes, relative to the repo root:
  OpenGLTest/assets/textures/items/iron_hook.png        32x32 sprite: a four-pronged iron grapnel with its rope ring
  OpenGLTest/assets/textures/items/grappling_hook.png   32x32 sprite: the grapnel tied to a coil of rope
  OpenGLTest/assets/models/item/grappling_hook.bbmodel  + .png: the small 3D grapnel drawn in flight and at the anchor
  OpenGLTest/assets/models/item/grapple_rope.bbmodel    + .png: one block of twisted rope, the rope is drawn from

The iron is the six-shade ramp of the hand-drawn iron tools (iron_pickaxe.png, iron_striker.png) with their dark
outline, the rope the four shades of blocks/rope.png. Tubes are shaded by where a pixel sits across its stroke against
a light from the top left: no blends, no lone highlight pixels. Run from the repo root: python -I tools/generate-grappling-hook-art.py
Delete it once the art is redrawn by hand; never re-run it over hand-edited tiles.
"""
import json
import math
import os
import sys

from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
TEX = os.path.join(ROOT, "OpenGLTest", "assets", "textures", "items")
MOD = os.path.join(ROOT, "OpenGLTest", "assets", "models", "item")

OUTLINE = (24, 28, 36, 255)
IRON = [(40, 44, 52), (57, 62, 72), (85, 91, 103), (132, 140, 154), (169, 177, 189), (196, 204, 215)]
ROPE_OUTLINE = (58, 42, 34, 255)
ROPE = [(88, 64, 34), (128, 98, 54), (176, 142, 84), (214, 184, 122)]
UUIDS = iter(range(1, 1000))
LIGHT = (-0.70710678, -0.70710678)  # toward the top left, image y down


def closest(p, a, b):
    ax, ay = a
    bx, by = b
    dx, dy = bx - ax, by - ay
    length2 = dx * dx + dy * dy
    t = 0.0 if length2 == 0 else max(0.0, min(1.0, ((p[0] - ax) * dx + (p[1] - ay) * dy) / length2))
    return (ax + dx * t, ay + dy * t), t, math.sqrt(length2)


class Stroke:
    """A tube along a polyline of (x, y) pixel centers, radius r."""

    def __init__(self, points, r):
        self.points = points
        self.r = r

    def sample(self, p):
        best = None
        along = 0.0
        for a, b in zip(self.points, self.points[1:]):
            c, t, seg = closest(p, a, b)
            d = math.hypot(p[0] - c[0], p[1] - c[1])
            if best is None or d < best[0]:
                best = (d, c, along + t * seg)
            along += seg
        return best


def arc(cx, cy, rx, ry, a0, a1, n=24):
    return [(cx + rx * math.cos(math.radians(a0 + (a1 - a0) * i / n)), cy + ry * math.sin(math.radians(a0 + (a1 - a0) * i / n)))
            for i in range(n + 1)]


def paint(img, strokes, ramp, outline, twist=False):
    """Fills the strokes' union with tube shading and rings it with the outline, over what img holds."""
    w, h = img.size
    inside = {}
    for y in range(h):
        for x in range(w):
            p = (x + 0.5, y + 0.5)
            best = None
            for s in strokes:
                d, c, along = s.sample(p)
                if d <= s.r and (best is None or d / s.r < best[0]):
                    best = (d / s.r, (p[0] - c[0]) / s.r, (p[1] - c[1]) / s.r, along)
            if best:
                inside[(x, y)] = best
    px = img.load()
    for (x, y) in inside:
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            q = (x + dx, y + dy)
            if 0 <= q[0] < w and 0 <= q[1] < h and q not in inside:
                px[q] = outline
    top = len(ramp) - 1
    for (x, y), (_, ox, oy, along) in inside.items():
        lit = ox * LIGHT[0] + oy * LIGHT[1]  # +1 on the lit rim, -1 on the shadowed one
        level = (lit + 1.0) * 0.5 * (top - 0.01)
        index = int(level)
        if twist and int(along + (ox - oy) * 1.5) % 3 == 0:
            index = max(0, index - 1)
        if not twist and lit > 0.8:
            index = top
        elif not twist:
            index = min(index, top - 1)
        px[x, y] = ramp[index] + (255,)


def grapnel(cx, top, bottom, spread, r):
    """A grapnel seen from the side: the ring at the top, the shank, two side prongs curling up and a front one."""
    ring = Stroke(arc(cx, top, 2.2, 2.2, 0, 360), 0.95)
    shank = Stroke([(cx, top + 2.2), (cx, bottom)], r)
    left = Stroke([(cx, bottom)] + arc(cx - spread * 0.55, bottom - 0.5, spread * 0.55, 2.6, 0, 180, 10)[1:]
                  + [(cx - spread * 1.1, bottom - 4.5)], r * 0.85)
    right = Stroke([(cx, bottom)] + arc(cx + spread * 0.55, bottom - 0.5, spread * 0.55, 2.6, 180, 0, 10)[1:]
                   + [(cx + spread * 1.1, bottom - 4.5)], r * 0.85)
    front = Stroke([(cx, bottom), (cx, bottom + 2.4)], r * 0.95)
    return [left, right, shank, front, ring]


def sprite_iron_hook():
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    paint(img, grapnel(16, 6.5, 22.5, 7.5, 1.6), IRON, OUTLINE)
    return img


def sprite_grappling_hook():
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    coil = [Stroke(arc(11, 12, 7.5, 5.5, 0, 360, 40), 1.5)]
    paint(img, coil, ROPE, ROPE_OUTLINE, twist=True)
    inner = [Stroke(arc(11, 12, 4.2, 2.6, 200, 340, 12), 1.1)]
    paint(img, inner, ROPE, ROPE_OUTLINE, twist=True)
    lead = [Stroke([(17.5, 15.5), (20, 17), (22, 15.5)], 1.2)]
    paint(img, lead, ROPE, ROPE_OUTLINE, twist=True)
    paint(img, grapnel(22.5, 14.5, 26.5, 5.5, 1.3), IRON, OUTLINE)
    return img


def face(uv):
    return {"uv": uv, "texture": 0}


def cube(name, frm, to, swatches):
    """A cube whose faces sample a swatch each: up light, north/west mid-light, south/east mid-dark, down dark."""
    up, side_lit, side_dark, down = swatches
    return {
        "name": name, "box_uv": False, "rescale": False, "locked": False, "from": frm, "to": to, "autouv": 0,
        "color": 0, "origin": [0, 0, 0], "rotation": [0, 0, 0], "type": "cube",
        "uuid": "6a7e0000-0000-4000-8000-%012d" % next(UUIDS),
        "faces": {"north": face(side_lit), "west": face(side_lit), "south": face(side_dark), "east": face(side_dark),
                  "up": face(up), "down": face(down)},
    }


def project(name, texture, size, elements):
    return {
        "meta": {"format_version": "4.0", "model_format": "free", "box_uv": False},
        "name": name, "resolution": {"width": size, "height": size},
        "textures": [{"id": "0", "name": texture, "source": texture, "width": size, "height": size, "uv_width": size,
                      "uv_height": size, "particle": False, "use_as_default": False, "render_mode": "default"}],
        "elements": elements,
        # The loader wants every element in a part group: one group holds the whole rigid piece
        "outliner": [{"name": name, "origin": [0, 0, 0], "uuid": "6a7e0000-0000-4000-8000-%012d" % next(UUIDS),
                      "export": True, "isOpen": True, "visibility": True, "rotation": [0, 0, 0],
                      "children": [e["uuid"] for e in elements]}],
    }


def prong(dx, dz, near, far, y0, y1):
    """The from/to corners of a box reaching from near to far along (dx, dz), one unit wide across it."""
    a, b = sorted([near * (dx + dz), far * (dx + dz)])
    if dx:
        return [a, y0, -0.5], [b, y1, 0.5]
    return [-0.5, y0, a], [0.5, y1, b]


def hook_model():
    # The skin: four 2x2 swatches across the iron ramp (light, mid-light, mid-dark, dark) and the ring's darker pair
    tex = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
    for i, shade in enumerate([IRON[4], IRON[3], IRON[2], IRON[1], IRON[3], IRON[1]]):
        for y in range(2):
            for x in range(2):
                tex.putpixel((i * 2 + x, y), shade + (255,))
    sw = [[0, 0, 2, 2], [2, 0, 4, 2], [4, 0, 6, 2], [6, 0, 8, 2]]
    ring = [[8, 0, 10, 2], [8, 0, 10, 2], [10, 0, 12, 2], [10, 0, 12, 2]]
    # Authored upright: the rope's ring toward +Y, the prongs at -Y curling back up, 16 units to the block
    e = [cube("shank", [-0.5, -3, -0.5], [0.5, 3, 0.5], sw),
         cube("ring_top", [-1.5, 5, -0.5], [1.5, 6, 0.5], ring),
         cube("ring_left", [-1.5, 3, -0.5], [-0.5, 5, 0.5], ring),
         cube("ring_right", [0.5, 3, -0.5], [1.5, 5, 0.5], ring),
         cube("crown", [-1, -4, -1], [1, -3, 1], sw)]
    for name, (dx, dz) in {"east": (1, 0), "west": (-1, 0), "south": (0, 1), "north": (0, -1)}.items():
        e.append(cube(f"arm_{name}", *prong(dx, dz, 1, 3.5, -4, -3), sw))
        e.append(cube(f"tip_{name}", *prong(dx, dz, 2.5, 3.5, -3, -0.5), sw))
    return project("grappling_hook", "grappling_hook.png", 16, e), tex


def rope_model():
    # One block of rope along +Y from its base: two pixels thick, its twist a diagonal of the four rope shades
    tex = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
    for y in range(16):
        for x in range(4):
            tex.putpixel((x, y), ROPE[(y + x) % 4 if (y + x) % 4 != 3 else 2] + (255,))
    strip = [[0, 0, 2, 16], [0, 0, 2, 16], [2, 0, 4, 16], [2, 0, 4, 16]]
    el = cube("rope", [-1, 0, -1], [1, 16, 1], [[0, 0, 2, 2], strip[0], strip[2], [2, 0, 4, 2]])
    return project("grapple_rope", "grapple_rope.png", 16, [el]), tex


def main():
    sprite_iron_hook().save(os.path.join(TEX, "iron_hook.png"))
    sprite_grappling_hook().save(os.path.join(TEX, "grappling_hook.png"))
    for build, name in ((hook_model, "grappling_hook"), (rope_model, "grapple_rope")):
        model, tex = build()
        tex.save(os.path.join(MOD, name + ".png"))
        with open(os.path.join(MOD, name + ".bbmodel"), "w", newline="\r\n") as f:
            json.dump(model, f, indent=4)
            f.write("\n")
    print("wrote the grappling hook art", file=sys.stderr)


if __name__ == "__main__":
    main()
