"""Draws the art of cotton worked into cloth (32x32, small fixed palettes, no blends):

items/   cotton (one picked, open boll in its dry husk), yarn (a wound ball), fabric (a folded cloth)
blocks/  cotton_lint (loose lint on the spinning wheel's distaff), yarn_warp (threads side by side: the loom's warp, the
         wheel's bobbin), woven_cloth (the cloth growing on the loom)

    python -I tools/generate-cotton-yarn-art.py [--out DIR] [name ...]

Without names it writes all six; name the ones to redraw, so one edited by hand is never lost. --out writes them flat into
another folder, to look at first. Placeholders, recorded in USER_TODO.md."""
import math
import os
import sys

from PIL import Image

N = 32
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures")

# Each ramp runs from its outline to its brightest shade
LINT = ["7d8088", "a6a8ad", "c6c8c9", "dfe0dc", "eff0ea", "fbfbf6"]
HUSK = ["3a271b", "553a26", "735034", "936c45", "b08a5b"]
YARN = ["7c6448", "a48a66", "c2ab84", "d8c5a0", "e9dbbd", "f6edd8"]


def color(code):
    return tuple(int(code[i:i + 2], 16) for i in (0, 2, 4)) + (255,)


def grain(x, y):
    """A fixed share, 0..1, for a texel: the only noise in the set."""
    return ((x * 37 + y * 57 + (x * y) % 7 * 11) % 23) / 22


def shade(ramp, light):
    """The ramp's shade for a light of 0..1, never its outline."""
    return ramp[1 + min(len(ramp) - 2, max(0, int(light * (len(ramp) - 1))))]


def outlined(body, ramp_of):
    """Turns every texel of a body that borders the outside into its own ramp's outline."""
    rim = [(x, y) for x, y in body if any((x + i, y + j) not in body for i, j in ((1, 0), (-1, 0), (0, 1), (0, -1)))]
    for cell in rim:
        body[cell] = ramp_of[cell][0]


def puff(body, ramp_of, cx, cy, r, squash=1.0):
    """One round tuft lit from the upper left, with a soft dark foot where it meets the tufts under it."""
    for y in range(N):
        for x in range(N):
            dx, dy = (x - cx) / r, (y - cy) / (r * squash)
            d = dx * dx + dy * dy
            if d > 1:
                continue
            z = math.sqrt(1 - d)
            light = 0.40 - 0.34 * dx - 0.42 * dy + 0.30 * z + (grain(x, y) - 0.5) * 0.10
            body[x, y] = shade(LINT, light)
            ramp_of[x, y] = LINT


def segment(body, ramp_of, base, tip, width):
    """One dry husk segment: a leaf from its base to a pointed tip, its left half lit, a dark vein down its middle."""
    (bx, by), (tx, ty) = base, tip
    length = math.hypot(tx - bx, ty - by)
    ux, uy = (tx - bx) / length, (ty - by) / length
    for y in range(N):
        for x in range(N):
            along = ((x - bx) * ux + (y - by) * uy) / length
            across = (x - bx) * -uy + (y - by) * ux
            if not 0 <= along <= 1:
                continue
            half = width * math.sin(math.pi * (0.32 + 0.68 * along)) ** 0.8
            if abs(across) > half:
                continue
            lit = 0.55 - 0.30 * (across * -uy / max(half, 1)) - 0.25 * along + (grain(x, y) - 0.5) * 0.22
            body[x, y] = HUSK[1] if abs(across) < 0.5 and along < 0.75 else shade(HUSK, lit)
            ramp_of[x, y] = HUSK


def cotton():
    body, ramps = {}, {}
    # The husk's far segments, sprung open to both sides behind the lint
    for tip, width in (((1.6, 19.5), 2.3), ((29.6, 19.5), 2.3)):
        leaf, leaf_ramps = {}, {}
        segment(leaf, leaf_ramps, (15.6, 26), tip, width)
        outlined(leaf, leaf_ramps)
        body.update(leaf)
    lint, lint_ramps = {}, {}
    for cx, cy, r in ((15.6, 14, 4.5), (15.4, 8.2, 6.2), (8.4, 13.6, 6.0), (22.8, 13.2, 6.0), (11.4, 19.4, 5.2), (20.2, 19.2, 5.2)):
        tuft, tuft_ramps = {}, {}
        puff(tuft, tuft_ramps, cx, cy, r, 0.95)
        # A tuft in front rests on the one behind with a shadow a texel wide, never an outline
        for x, y in tuft:
            for cell in ((x, y - 1), (x - 1, y), (x + 1, y)):
                if cell in lint and cell not in tuft:
                    lint[cell] = LINT[2]
        lint.update(tuft)
        lint_ramps.update(tuft_ramps)
    outlined(lint, lint_ramps)
    body.update(lint)
    # The near segments, bent well open under it
    for tip, width in (((6.4, 22.6), 1.9), ((24.8, 22.6), 1.9), ((15.6, 17.4), 2.3)):
        leaf, leaf_ramps = {}, {}
        segment(leaf, leaf_ramps, (15.6, 28), tip, width)
        outlined(leaf, leaf_ramps)
        body.update(leaf)
    # The dry stub it was picked by
    for x, code in ((14, HUSK[0]), (15, HUSK[3]), (16, HUSK[2]), (17, HUSK[0])):
        body[x, 28], body[x, 29] = code, HUSK[0]
    return body


def yarn():
    body, ramps = {}, {}
    cx, cy, r = 14.5, 14.0, 11.8
    for y in range(N):
        for x in range(N):
            dx, dy = (x - cx) / r, (y - cy) / r
            if dx * dx + dy * dy > 1:
                continue
            # Three laps of thread: one over the middle, the two under it wound across it
            lap = (dx + dy) * 0.707 + 0.10 * (dx - dy) ** 2
            middle = -0.28 < lap < 0.42
            tone = 3.9 - 1.5 * dx - 1.7 * dy - (0 if middle else 0.35)
            groove = ((x + y) if middle else (x - y)) % 4
            if groove == 0:
                tone -= 1.3
            elif groove == 2 and middle:
                tone += 0.35
            if -0.36 < lap <= -0.28 or 0.42 <= lap < 0.50:
                tone -= 1.4
            body[x, y] = YARN[min(5, max(1, int(round(tone))))]
            ramps[x, y] = YARN
    outlined(body, ramps)
    # The loose end, trailing off to the lower right in one bend
    trail = [(21, 23), (22, 24), (23, 25), (24, 26), (25, 27), (26, 27), (27, 26), (28, 25), (29, 25)]
    tail = {cell: YARN[4 if i % 3 else 3] for i, cell in enumerate(trail)}
    for x, y in trail:
        for cell in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if cell not in tail and cell not in body:
                body[cell] = YARN[0]
    body.update(tail)
    return body


def fabric():
    """A cloth folded over twice, seen from its near corner: the flat top and its three layers down both sides."""
    body, ramps = {}, {}
    # Per column: the top's far and near edge (two texels across to one down) and the layers under the near one
    for x in range(2, 30):
        off = abs(x - 15.5) - 0.5
        far, near = 5 + int(off // 2), 18 - int(off // 2)
        left = x < 16
        for y in range(far, near + 1):
            u, v = (x - 2) / 27, (y - far) / max(1, near - far)
            tone = 5 if u + v * 0.6 < 0.62 else 4
            # A hem stitched round it, a little in from every edge
            inset = min(y - far, near - y)
            if inset == 3 or (inset > 3 and x in (7, 8, 23, 24)):
                tone = 3 if (x // 2) % 3 else 4
            body[x, y] = YARN[tone]
            ramps[x, y] = YARN
        for layer in range(3):
            for step in range(3):
                y = near + 1 + layer * 3 + step
                tone = (4, 3, 1)[step] if left else (3, 2, 1)[step]
                body[x, y] = YARN[tone]
                ramps[x, y] = YARN
    outlined(body, ramps)
    return body


def cotton_lint():
    """Tufts packed side by side, wrapping round the tile's edges."""
    tufts = [(5, 5, 6), (16, 3, 6), (27, 7, 6), (10, 13, 6), (21, 14, 7), (0, 17, 6), (31, 17, 6), (6, 23, 7), (16, 24, 6),
             (27, 26, 7), (11, 32, 6), (22, 33, 6)]
    body = {}
    for y in range(N):
        for x in range(N):
            best = None
            for order, (cx, cy, r) in enumerate(tufts):
                dx = (x - cx + N / 2) % N - N / 2
                dy = (y - cy + N / 2) % N - N / 2
                d = (dx * dx + dy * dy) / (r * r)
                if d <= 1.3:
                    height = 1.3 - d + order * 0.02
                    if best is None or height > best[0]:
                        best = (height, 0.60 - 0.30 * dx / r - 0.36 * dy / r - 0.24 * d)
            light = 0.2 if best is None else best[1]
            body[x, y] = shade(LINT, light + (grain(x, y) - 0.5) * 0.10)
    return body


def yarn_warp():
    """Threads running up the tile, three texels lit and a dark gap to each, with a twist climbing every thread."""
    body = {}
    for y in range(N):
        for x in range(N):
            thread, place = x // 4, x % 4
            twist = (y + thread * 3 + place) % 6
            code = (YARN[0], YARN[4], YARN[3], YARN[2])[place]
            if place == 1 and twist == 0:
                code = YARN[3]
            if place == 2 and twist < 2:
                code = YARN[2]
            if place == 1 and twist == 3:
                code = YARN[5]
            body[x, y] = code
    return body


def woven_cloth():
    """A plain weave of two-texel threads, over and under in turn, with a few thicker threads laid across."""
    body = {}
    for y in range(N):
        for x in range(N):
            column, row = x // 2, y // 2
            over = (column + row) % 2 == 0
            code = YARN[4] if over else YARN[3]
            if over and x % 2 == 0 and y % 2 == 0:
                code = YARN[5] if (column * 5 + row * 3) % 7 < 2 else YARN[4]
            if not over and y % 2 == 1:
                code = YARN[2]
            if row in (4, 11) and over:
                code = YARN[3]
            if row in (4, 11) and not over:
                code = YARN[2]
            body[x, y] = code
    return body


SPRITES = {"cotton": ("items", cotton), "yarn": ("items", yarn), "fabric": ("items", fabric),
           "cotton_lint": ("blocks", cotton_lint), "yarn_warp": ("blocks", yarn_warp),
           "woven_cloth": ("blocks", woven_cloth)}


def main():
    names = sys.argv[1:]
    out = None
    if "--out" in names:
        at = names.index("--out")
        out = names[at + 1]
        del names[at:at + 2]
    for name in names or SPRITES:
        folder, draw = SPRITES[name]
        image = Image.new("RGBA", (N, N), (0, 0, 0, 0))
        for (x, y), code in draw().items():
            if 0 <= x < N and 0 <= y < N:
                image.putpixel((x, y), color(code))
        target = out or os.path.join(ROOT, folder)
        image.save(os.path.join(target, name + ".png"))
        print(name, len({c for _, c in image.getcolors() if c[3]}), "colors")


if __name__ == "__main__":
    main()
