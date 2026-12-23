"""Dynamic ground cover: the poppy, buttercup and
cornflower clumps, the two-tall sunflower and the gray (grass-tinted) cliff vine. 32x32, a small fixed
palette per tile with separated ramps and no blends. Deterministic: rerunning rewrites the same pixels.

Run from the repo root:  python tools/generate-ground-cover-art.py
"""
import math
import random
from PIL import Image, ImageColor

OUT = "OpenGLTest/assets/textures/blocks/"
SIZE = 32

def new():
    return Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))


def put(im, x, y, c):
    if 0 <= x < SIZE and 0 <= y < SIZE:
        im.putpixel((x, y), c + (255,) if len(c) == 3 else c)


def sunflower(top):
    """A continuous stalk across the two tiles and a scalloped ring of ray florets."""
    im = new()
    green = [bytes.fromhex(h) for h in "29462e 396037 55803e 789e46 a7bd5d".split()]
    for y in range(17 if top else 0, SIZE):
        for x, shade in [(15, 1), (16, 3)]:
            put(im, x, y, tuple(green[shade]))
    blade = [".....44433...", "...34333223..", "..3322221113.", ".223334432112",
             "1223222232111", "112211112221.", "...11001112..", ".......001..."]
    for y, direction in ([(26, 1)] if top else [(2, -1), (11, 1), (21, -1)]):
        for j, row in enumerate(blade):
            for i, c in enumerate(row):
                if c != ".":
                    put(im, (16 if direction > 0 else 15) + direction * (1 + i), y + j - 2,
                        tuple(green[int(c)]))
    if not top:
        return im

    gold = "ab5423 cc7520 e89923 f5b934 fcd958 ffed91".split()
    brown = "492b27 613728 80492b a26132 c8843c".split()
    for y in range(24):
        for x in range(4, 28):
            dx, dy = x - 15.5, y - 11.5
            r = math.hypot(dx, dy)
            ridge = math.cos(14 * math.atan2(dy, dx) + 0.45)
            if r > 9.4 + 1.7 * ridge:
                continue
            shade = (r > 6) + (r > 7.5) + (ridge > 0) + (ridge > .72) + (dy < 1)
            put(im, x, y, tuple(bytes.fromhex(gold[shade])))
    for y, row in enumerate(["...23332..", "..3422342.", ".32121123.", "2311011123", "3211212012",
                             "2102011121", "1210110121", ".12101211.", ".01212110.", "..001100.."]):
        for x, c in enumerate(row):
            if c != ".":
                put(im, x + 11, y + 7, tuple(bytes.fromhex(brown[int(c)])))
    return im


def cliff_vine():
    """A curtain of hanging strands, each a dark stem with offset leaf clusters, in four grays (mean near 98,
    the tint tiles' convention)."""
    rng = random.Random(7)
    grays = [(56, 56, 56), (88, 88, 88), (124, 124, 124), (164, 164, 164)]
    im = new()
    for sx in [1, 6, 11, 16, 21, 26, 30]:
        bottom = rng.randint(14, 31)
        x = sx + rng.randint(-1, 1)
        for y in range(0, bottom + 1):
            if rng.random() < 0.2:
                x += rng.choice([-1, 1])
            put(im, x, y, grays[0])
            if (y + sx) % 4 == 0:
                side = 1 if (y // 3 + sx) % 2 == 0 else -1
                lx = x + side
                put(im, lx, y, grays[2])
                put(im, lx + side, y, grays[1])
                put(im, lx, y + 1, grays[1])
                put(im, lx + side, y - 1, grays[3])
                put(im, lx + side, y + 1, grays[2])
                put(im, lx + 2 * side, y, grays[1])
                put(im, lx + 2 * side, y + 1, grays[0])
                put(im, lx + 2 * side, y + 2, grays[1])
    return im


def meadow_flower(kind):
    """Distinct petal and leaf silhouettes on a shared branching scaffold."""
    img = new()
    greens = ["#304929", "#416135", "#547939", "#729443", "#91ac51", "#aec466"]
    petals = (["#391f2b", "#702133", "#a32b37", "#c63937", "#e3513c", "#f5724c", "#ff9970"]
              if kind == "poppy" else ["#9b4f18", "#bd7119", "#db9420", "#efb829", "#f8d542", "#ffe870", "#fff3a2"])

    def paint(x, y, rows, palette=greens, mirror=False):
        for j, row in enumerate(rows):
            for i, pixel in enumerate(row[::-1] if mirror else row):
                if pixel != ".":
                    img.putpixel((x + i, y + j), ImageColor.getrgb(palette[int(pixel)]))

    def shoot(top, bends):
        for y in range(top, 32):
            x = next(x for bottom, x in bends if y <= bottom)
            paint(x, y, ["31" if y < 25 else "20"])

    shoot(9, [(13, 15), (20, 16), (26, 15), (31, 14)])
    shoot(17, [(19, 7), (21, 8), (24, 9), (27, 10), (31, 11)])
    shoot(14, [(19, 24), (21, 23), (23, 22), (25, 21), (28, 20), (31, 19)])
    if kind == "cornflower":
        # Jagged ray florets, a violet center and slender lance-shaped leaves.
        petals = ["#252347", "#383674", "#4054aa", "#496ed1", "#608eea", "#83b1f6", "#b3d5ff"]
        leaf_rows = ["5.......", "44......", ".43.....", "..32....", "...32...", "....321.", "......11"]
        paint(9, 2, [
            "...5..4..5....", ".5.64.54.55.4.", ".445424423445.", "54333311233455",
            ".443211001232.", "..23200001234.", "54332100123445", "..4322112334..",
            ".54.343344.45.", "...45.33.5....", "...4..2.......",
        ], petals)
        paint(3, 11, [".5..5..4.", ".44.4354.", "543323345", ".3210123.", ".4321234.", "..32223..", "...121..."], petals)
        paint(21, 10, ["..4.54.5", ".544434.", "44321345", ".321123.", ".432234.", "...12..."], petals)
        paint(6, 18, ["2332", ".21."])
        paint(23, 16, ["2342", ".21."])
    elif kind == "poppy":
        # Deeply lobed leaves and a downturned unopened bud on a hooked stem.
        leaf_rows = ["45......", "344.....", ".244.4..", "443323..", ".23323..", "...1211.", ".....101"]
        paint(5, 12, ["..344", ".3312", "331..", "321..", "210..", "..2.."])
        paint(2, 14, ["..45.", ".3432", "43321", "2321.", ".10.."])
        paint(2, 17, [".32", "234", ".2."], petals)
        paint(9, 2, [
            "....455..455..",
            "..45444334454.",
            ".5544332333444",
            "65443221223454",
            "54432000002343",
            "34321001001332",
            "23321000012332",
            ".234432123432.",
            "..1234444321..",
            "....122221....",
        ], petals)
        paint(20, 10, ["..54..45.", ".54333454", "543212343", "342101232",
                       ".3321232.", "..23432..", "...121..."], petals)
        paint(13, 12, ["13221", "..21."])
    else:
        # Five scalloped lobes on the open flower, a half-open cup and a smaller side bloom.
        leaf_rows = ["..45....", "45443...", "34332...", ".223234.", "...1233.", "....1211", "......10"]
        paint(10, 4, [
            "....5665....",
            "....5444....",
            ".6554334556.",
            "554432234455",
            "443321123344",
            ".3321001233.",
            "..44211244..",
            ".5544334455.",
            ".4433223344.",
            "..332..233..",
        ], petals)
        paint(2, 13, ["55..54.55", "454545454", "343323343", ".4321234.", ".3433343.",
                      "..23332..", "....1...."], petals)
        paint(22, 10, ["..55..4.", ".5443445", "64423344", "4321123.", ".331234.",
                      ".543344.", ".33.23.."], petals)
    paint(9, 15, leaf_rows)
    paint(17, 18, leaf_rows, mirror=True)
    paint(3, 22, leaf_rows)
    paint(21, 22, leaf_rows, mirror=True)
    paint(7, 25, leaf_rows)
    paint(15, 25, leaf_rows, mirror=True)
    paint(14, 25, ["..4.", ".43.", ".32.", ".21.", "21..", "10..", "10.."])
    return img


def main():
    for kind in ("poppy", "buttercup", "cornflower"):
        meadow_flower(kind).save(OUT + kind + ".png")
    sunflower(True).save(OUT + "sunflower_top.png")
    sunflower(False).save(OUT + "sunflower_bottom.png")
    cliff_vine().save(OUT + "cliff_vine.png")


if __name__ == "__main__":
    main()
