"""Draw the moss mats, mushroom skin, gills and hanging light of the Fungal Grove."""
import math
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[1] / "OpenGLTest/assets/textures"
MOSS = "142f38 1b4243 245753 306e5e 40896e 5cab84 78dca8 b9ffce"
CAP = "193744 23505b 2e6b70 3c877f 51a48e 74c3a2 a1e4bb e1ffe0"
GLOW = "123b49 1c555e 297478 389486 50b998 72d9ad 9eefbf d6ffdb"


def dab(field, x, y, rows, offset=0, flip=False):
    for j, row in enumerate(rows):
        for i, c in enumerate(row[::-1] if flip else row):
            if c != ".":
                field[(y+j) % 32][(x+i) % 32] = max(0, int(c, 16) + offset)


def export(name, field, palette, emission=None):
    colors = [tuple(bytes.fromhex(c)) for c in palette.split()]
    img = Image.new("RGB", (32, 32))
    img.putdata([colors[i] for row in field for i in row])
    img.save(ROOT / "blocks" / (name + ".png"))
    if emission is None:
        return
    mask = Image.new("L", img.size)
    mask.putdata([emission[i] for row in field for i in row])
    mask.convert("RGB").save(ROOT / "blocks_emissive" / (name + ".png"))


def moss():
    # Shingled fronds, with the luminous tips clustered at different heights.
    field = [[1] * 32 for _ in range(32)]
    fronds = [
        ["...44..", ".34332.", "2321233", "1123212", ".21211.", "..101.."],
        ["..443...", ".3332.3.", "23212332", "1223212.", "211211..", ".101...."],
        ["..34..", ".43223", "322132", "21221.", ".110.."],
    ]
    rows = [[-1, 6, 12, 17, 24], [2, 8, 15, 21, 27], [0, 5, 11, 18, 25],
            [3, 10, 16, 22, 29], [1, 7, 13, 19, 26], [4, 10, 17, 23, 29],
            [0, 6, 12, 18, 25]]
    for j, starts in enumerate(rows):
        for i, x in enumerate(starts):
            y = (0, 5, 10, 14, 19, 24, 28)[j] + (x + j) % 3 - 1
            dab(field, x, y, fronds[(i + j * 2) % 3], (i * 3 + j) % 5 // 2 - 1, x % 2)
    mat = [row[:] for row in field]
    for x, y in [(1, 7), (10, 2), (19, 15), (3, 24), (25, 5), (15, 27), (28, 19)]:
        dab(mat, x, y, ["..45..", ".5345.", "435234", "342321", ".2311."], flip=x % 2)
    export("fungal_moss", mat, "183638 204742 2a574f 346961 458471 61a48a")
    for x, y, flip in [(1, 3, 0), (15, 0, 1), (24, 9, 0), (9, 15, 1), (19, 22, 0), (29, 26, 1)]:
        dab(field, x, y, ["...5..", ".467.4", "563.54", "32.63.", "..32.."], flip=flip)
    for x, y in [(7, 6), (13, 11), (2, 19), (6, 27), (27, 1), (30, 14), (22, 18), (16, 27)]:
        dab(field, x, y, [".6", "43"])
    export("glow_moss", field, MOSS, [0, 0, 0, 0, 0, 38, 168, 255])


def cap():
    # Overlapping lobes and raised veil remnants. The side curls over a pale ribbed underside.
    field = [[2] * 32 for _ in range(32)]
    lobe = ["....44444...", "..444433334.", ".44333333333", "433333323332",
            "333332222222", "332222222212", ".2222221111.", "..11111....."]
    for j, starts in enumerate([(0, 10, 21), (4, 15, 26), (1, 11, 22), (6, 17, 27), (1, 12, 24)]):
        for i, x in enumerate(starts):
            dab(field, x, (0, 6, 13, 19, 26)[j] + x % 3, lobe, (i + j) % 2, flip=i == 1)
    for x, y, rows in [
        (2, 3, ["..56.", ".6776", "67765", "56542", ".221."]),
        (23, 19, [".666.", "67776", "57665", ".442.", "..1.."]),
        (14, 13, [".56.", "6765", "5542", ".21."]),
        (19, 30, [".66", "675", "542"]),
        (29, 6, ["65", "54"]),
        (5, 22, ["56.", "765", "42."]),
        (10, 1, ["64", "3."]), (27, 15, ["65", "42"]), (15, 26, ["56", "42"]),
        (11, 17, ["5"]), (24, 3, ["5"]), (18, 10, ["65"]), (1, 20, ["6"])
    ]:
        dab(field, x, y, rows)
    light = [0, 0, 0, 0, 0, 18, 100, 228]
    export("fungal_cap", field, CAP, light)
    gills = []
    for y in range(32):
        drift = (0, 1, 2, 2, 1, 0, -1, -1)[y // 4]
        gills.append([int("12354312443123454123431234543234"[(x + drift) % 32]) for x in range(32)])
    for x, y in [(1, 2), (10, 17), (19, 9), (26, 26), (4, 22), (14, 30)]:
        dab(gills, x, y, [".4...", ".53..", ".451.", "..541", "..453", "...54", "...45", "....4"], flip=x % 2)
    export("fungal_gills", gills, CAP, light)
    for x, depth in enumerate([23, 24, 24, 25, 25, 25, 25, 24, 24, 23, 23, 22, 22, 21, 21, 21,
                               22, 22, 23, 24, 25, 25, 26, 26, 26, 25, 25, 24, 23, 23, 23, 23]):
        for y in range(32):
            if y < 4:
                field[y][x] = max(4 if y < 2 else 3, field[y][x])
            elif y >= depth:
                field[y][x] = gills[y][x] if y > depth+1 else (1 if y == depth else 0)
            elif y >= depth - 2:
                field[y][x] = 2 if y == depth - 2 else 1
    export("fungal_cap_side", field, CAP, light)


def light():
    # Soft luminous sacs held in a continuous dark web. Stagger their centers across tile seams.
    field = [[0] * 32 for _ in range(32)]
    large = ["....23332....", "..23455432...", ".2345666542..", ".34566776542.",
             "2345677776542", "2456677776542", "3456777766542", "3456666665432",
             "2345666554431", ".23455444321.", "..123333221..", "....12211...."]
    small = ["..232...", ".34542..", "2456653.", "35677642", "34566542", "23455431", ".233321.", "..121..."]
    for x, y in [(0, 0), (16, 4), (7, 16), (24, 21)]:
        dab(field, x, y, large, flip=x == 16)
    for x, y in [(10, 10), (26, 12), (16, 25), (30, 13), (11, 29), (20, 15)]:
        dab(field, x, y, small, flip=y % 2)
    for x, y in [(2, 23), (7, 12), (26, 1), (19, 0), (8, 28), (29, 8), (22, 22)]:
        dab(field, x, y, [".32", "364", "231"])
    export("fungal_glow", field, GLOW, [0, 0, 16, 40, 88, 155, 222, 255])


def soil():
    field = [[1] * 32 for _ in range(32)]
    clods = [
        ["...43333..", ".33333223.", "3222322222", "2222221121", ".21111011.", "...1000..."],
        ["..3443..", ".3332332", "32222222", "22221112", ".211100.", "..100..."],
        ["..33332....", ".332223332.", "32221222222", "21122221111", ".10011110.."],
    ]
    for j, starts in enumerate([(0, 7, 16, 24), (4, 13, 21, 28), (1, 8, 17, 25),
                                (3, 11, 20, 28), (1, 10, 17, 24), (5, 12, 21, 29), (2, 10, 18, 26)]):
        for i, x in enumerate(starts):
            dab(field, x, (0, 5, 9, 13, 18, 23, 28)[j] + x % 3,
                clods[(i + j) % 3], -int((x + i) % 3 == 0), j % 2)
    # Hairline mycelium forks just below the surface.
    branch = ["...5.....", "...65..5.", "....6.56.", ".55.675..", "...576...", "....56...",
              "......65.", ".....5.65", "....5...5"]
    for x, y in [(1, 6), (19, 19), (14, -3)]:
        dab(field, x, y, branch, flip=x == 19)
    for x, y in [(26, 6), (11, 18), (1, 26), (16, 9), (7, 22), (26, 12)]:
        dab(field, x, y, ["43", "1."])
    export("fungal_soil", field, "261e2b 322534 3e2e40 49364a 5a4658 3c5158 457370 66a78c")


def log():
    # Long fibers bend around scars in the stipe and gather into bundles at the cut end.
    palette = "796779 907c8d a492a2 b6a6b3 c9bbc3 dcd2d0 efe6da 536676 588a89 77b8a5 a3debd"
    field, end = [], []
    bands = "12344323432123454322343212343232"
    for y in range(32):
        side, cut = [], []
        for x in range(32):
            bend = math.sin(math.tau * y / 32 + x * .18)
            side.append(int(bands[(x + round(bend)) % 32]))
            dx, dy = x - 15.5, y - 15.5
            angle = math.atan2(dy, dx)
            r = (abs(dx)**3 + abs(dy)**3)**(1/3) + .55 * math.sin(7 * angle)
            fiber = math.cos(17 * angle + r * .17)
            if r >= 14:
                shade = 2 if r < 15 else 1
            elif r > 8 + math.sin(5 * angle):
                shade = 2 + (fiber > -.65) + (fiber > 0) + (fiber > .7)
            else:
                shade = 5 if r < 6.5 else 4
            cut.append(shade)
        field.append(side)
        end.append(cut)
    for x, y in [(3, 8), (14, 20), (25, 1), (29, 24), (9, 30), (21, 12)]:
        dab(field, x, y, ["..2.", ".12.", ".02.", "124.", "134.", "24..", "3...", "3..."], flip=x % 2)
    for x, y in [(5, 3), (21, 18), (29, 10)]:
        dab(field, x, y, [".2...", ".17..", "4188.", ".5899", "..5a8", "...57", "....4"], flip=y == 18)
    for x, y in [(11, 12), (16, 10), (15, 16), (20, 15), (11, 18), (17, 21)]:
        dab(end, x, y, [".43", "436", "66."])
    dab(end, 6, 4, ["..78.", ".7899", ".8a5.", "49...", "5...."])
    dab(end, 24, 20, ["..78", ".89.", "49..", "5..."])
    export("fungal_log_side", field, palette)
    export("fungal_log_top", end, palette)


if __name__ == "__main__":
    soil()
    log()
    moss()
    cap()
    light()
