"""The chests of the upgrade ladder, each with a shape of its own: what every one is built of, box by box."""
from chest_model_kit import Chest, boards, hammered, lining, metal, ramp, riveted, sunken

COPPER = ramp("3a120c 5e2413 8a3d1c b0562a cc7038 e39455 f6c08a")
PATINA = ramp("16302c 24504a 37706a 4c9088 66aea2 8cc8b8 bfe4d2")
BRONZE = ramp("311a09 4f2f12 74491a 966525 b3822f cf9f4c edc877")
LACQUER = ramp("2a0c10 48141a 681e22 86292a a03a34 b85244 d07a60")
PEWTER = ramp("34383a 4c5254 646a6b 7e8582 989e98 b4bab0 d4d8cc")
IRON = ramp("1a1b20 30323a 4a4d57 656974 838892 a6abb3 d2d6da")
BRASS = ramp("3a2408 63430f 8c6418 b08526 cda33c e4c260 f8e6a0")
STEEL = ramp("16202e 2a3a4c 435a6e 5e7a8e 7e9bac a6bfc8 d8e6e8")
RIME = ramp("16283a 284c66 3e6e8c 5a92b0 80b4cc aed6e4 e4f6fa")
ICE = ramp("2a6a96 3f8cb8 62aed2 8acce4 b0e2f0 d2f2f8 ffffff")
DEEP_ICE = ramp("0e1a28 16283a 21394f")
MAGMA = ramp("120c12 22161e 36212a 4e2d34 683a3c 864a42 b0603e")
LAVA = ramp("6e160e a62c12 d44a16 f07222 fc9e38 ffca5e fff0a4")
OAK = ramp("4a3320 6a4d30 856240 9e794c ac8656 bd9864")
DARK_WOOD = ramp("24180f 33231a 432f20")
DARK_METAL = ramp("14161b 20242b 2c313a")
EMBERS = ramp("1c0c0c 34120e 5a1c10")

KEYHOLE = (".11.", "1001", ".00.", ".00.")


def with_motif(paint, rows, colors, dy=0):
    """A material with a motif stamped on its middle."""
    def painted(w, h, face, seed):
        c = paint(w, h, face, seed)
        c.motif(rows, colors, cy=h // 2 + dy)
        return c
    return painted


def mirrored(chest, part, lo, hi, paint, axes="x", **more):
    """A box and its mirror images over the given axes (x, z or both)."""
    flips = [(1, 1)] + [(-1, 1)] * ("x" in axes) + [(1, -1)] * ("z" in axes) + [(-1, -1)] * (axes == "xz")
    for fx, fz in flips:
        xs = sorted((lo[0] * fx, hi[0] * fx))
        zs = sorted((lo[2] * fz, hi[2] * fz))
        chest.box(part, (xs[0], lo[1], zs[0]), (xs[1], hi[1], zs[1]), paint, **more)


def copper():
    """A strapped oak trunk under a barrel lid of copper sheet, its ribs and corners gone green."""
    sheet, green = metal(COPPER), riveted(PATINA)
    c = Chest("copper", (8, 6), sheet)
    c.tub("Base", (-7, 0, -6), (7, 8, 6), boards(OAK, 5), lining(DARK_WOOD), wall=2)
    mirrored(c, "Base", (5.5, 0, 4.5), (7.5, 7.5, 6.5), green, "xz", skip="d")
    mirrored(c, "Base", (-5.5, 0, 6), (5.5, 1.5, 6.5), green, "z", skip="dwe")
    mirrored(c, "Base", (7, 0, -4.5), (7.5, 1.5, 4.5), green, "x", skip="dns")
    c.tub("Lid", (-7, 8, -6), (7, 10, 6), sheet, lining(DARK_WOOD), lid=True)
    c.box("Lid", (-7, 10, -5), (7, 11.5, 5), sheet, skip="d")
    c.box("Lid", (-7, 11.5, -3.5), (7, 12.5, 3.5), sheet, skip="d")
    for x in (-5.5, 3.5):
        c.box("Lid", (x, 8, -6.5), (x + 2, 10, -6), green, skip="su")
        c.box("Lid", (x, 8, 6), (x + 2, 10, 6.5), green, skip="nu")
        c.box("Lid", (x, 10, -6.5), (x + 2, 10.5, 6.5), metal(PATINA))
        c.box("Lid", (x, 10.5, -5.5), (x + 2, 12, 5.5), metal(PATINA), skip="d")
        c.box("Lid", (x, 12, -4), (x + 2, 13, 4), metal(PATINA), skip="d")
    c.box("Lid", (-1.5, 6.5, -7), (1.5, 10, -6), metal(COPPER),
          faces={"north": with_motif(metal(COPPER), KEYHOLE, (COPPER[0], COPPER[2]), 1)})
    return c


MEANDER = ("111111.", "1....1.", "1.11.1.", "1.1..1.", "1.1111.", "1......", "1111111")


def bronze():
    """An altar coffer: columns at the corners of a red lacquered shrine, under a stepped lid with a boss on top."""
    cast = hammered(BRONZE)

    def frieze(w, h, face, seed):
        c = metal(LACQUER)(w, h, face, seed)
        for x in range(w):
            for y in (0, h - 1):
                c.put(x, y, BRONZE[2 if y else 4])
        for x in range(1, w, 7):
            for dy, row in enumerate(MEANDER):
                for dx, mark in enumerate(row):
                    if mark == "." and x + dx < w - 1:
                        c.put(x + dx, (h - 7) // 2 + dy, BRONZE[5 if dy < 3 else 4])
        return c

    c = Chest("bronze", (8.5, 6), cast)
    c.box("Base", (-7, 0, -6), (7, 1.5, 6), cast)
    c.box("Base", (-6.5, 1.5, -5.5), (6.5, 2.5, 5.5), metal(BRONZE, -1), skip="d")
    c.tub("Base", (-6, 2.5, -5), (6, 7, 5), frieze, lining(LACQUER))
    mirrored(c, "Base", (5.5, 2.5, 4.5), (7, 7, 6), cast, "xz", skip="ud")
    mirrored(c, "Base", (-7, 7, 5), (7, 8.5, 6), cast, "z", inner="u", lined=lining(LACQUER))
    mirrored(c, "Base", (6, 7, -5), (7, 8.5, 5), cast, "x", skip="ns", inner="u", lined=lining(LACQUER))
    c.tub("Lid", (-7, 8.5, -6), (7, 10, 6), cast, lining(LACQUER), lid=True)
    c.box("Lid", (-5.5, 10, -4.5), (5.5, 11.5, 4.5), cast, skip="d")
    c.box("Lid", (-4, 11.5, -3), (4, 12.5, 3), sunken(BRONZE, 2, LACQUER, 0), skip="d")
    c.box("Lid", (-1, 12.5, -1), (1, 14, 1), metal(BRONZE, 1), skip="d")
    mirrored(c, "Lid", (5.5, 10, 4.5), (7, 12, 6), cast, "xz", skip="d")
    c.box("Lid", (-1.5, 6, -6.5), (1.5, 9.5, -6), cast, faces={"north": with_motif(cast, (
        ".1111.", "100001", "1.11.1", "1.00.1", "100001", ".1111."), (BRONZE[1], BRONZE[6]))})
    return c


def pewter():
    """An eight-sided casket like a lidded tankard, on ball feet, with a carrying handle on top."""
    smooth = metal(PEWTER)

    def engraved(w, h, face, seed):
        c = sunken(PEWTER, 2)(w, h, face, seed)
        for x in range(4, w - 4):
            wave = (0, 1, 2, 1)[(x // 2) % 4]
            c.put(x, h // 2 - 2 + wave, PEWTER[1])
            c.put(x, h // 2 - 1 + wave, PEWTER[5])
        return c

    c = Chest("pewter", (7.5, 6), smooth)
    c.tub("Base", (-6, 1, -6), (6, 7.5, 6), smooth, lining(DARK_METAL))
    c.tub("Lid", (-6, 7.5, -6), (6, 9.5, 6), smooth, lining(DARK_METAL), lid=True)
    for part, low, high, art in (("Base", 1.5, 7, engraved), ("Lid", 7.5, 9.5, smooth)):
        mirrored(c, part, (-4, low, 6), (4, high, 7), art, "z")
        mirrored(c, part, (6, low, -4), (7, high, 4), art, "x")
        for x in (-5.75, 5.75):
            for z in (-5.75, 5.75):
                c.box(part, (x - 2, low, z - 0.5), (x + 2, high, z + 0.5), smooth,
                      turn=("y", 45 if x * z > 0 else -45, (x, 0, z)))
    mirrored(c, "Base", (4, 0, 4), (6.5, 1.5, 6.5), metal(PEWTER, -1), "xz")
    c.box("Lid", (-5, 9.5, -5), (5, 10.5, 5), smooth, skip="d")
    c.box("Lid", (-3.5, 10.5, -3.5), (3.5, 11.5, 3.5), smooth, skip="d")
    mirrored(c, "Lid", (1.5, 11.5, -0.5), (2.5, 13, 0.5), metal(PEWTER, -1), "x", skip="ud")
    c.box("Lid", (-2.5, 13, -1), (2.5, 14, 1), smooth)
    mirrored(c, "Lid", (1.5, 5.5, -7.5), (3, 8.5, -7), metal(BRASS), "x")
    return c


def iron():
    """A strongbox: thick riveted plate in a frame of corner posts, a sunk lid, two straps and a brass padlock."""
    plate, frame = metal(IRON), riveted(IRON, 12, tone=-1)
    c = Chest("iron", (9, 6.5), metal(IRON))
    c.tub("Base", (-7, 0, -6.5), (7, 9, 6.5), plate, lining(DARK_METAL), wall=2)
    mirrored(c, "Base", (5.5, 0, 5), (7.5, 8.5, 7), frame, "xz", skip="d")
    mirrored(c, "Base", (-5.5, 3.5, 6.5), (5.5, 5, 7), frame, "z", skip="we")
    mirrored(c, "Base", (7, 3, 2), (8, 6, 3), metal(IRON, -1), "xz")
    mirrored(c, "Base", (7.5, 2.5, -2), (8, 3.5, 2), metal(IRON, 1), "x", skip="ns")
    c.tub("Lid", (-7, 9, -6.5), (7, 12, 6.5), plate, lining(DARK_METAL), lid=True)
    mirrored(c, "Lid", (-7.5, 11.5, 5), (7.5, 13, 7), frame, "z")
    mirrored(c, "Lid", (5.5, 11.5, -5), (7.5, 13, 5), frame, "x", skip="ns")
    for x in (-4.5, 2.5):
        c.box("Lid", (x, 5.5, -7.5), (x + 2, 11.5, -6.5), frame, skip="s")
        c.box("Lid", (x, 12, -5), (x + 2, 12.5, 5), frame, skip="dns")
    c.box("Lid", (-1, 8, -7.5), (1, 11.5, -6.5), metal(IRON, 1), skip="s")
    c.box("Base", (-2, 5, -8), (2, 8, -7), metal(BRASS),
          faces={"north": with_motif(metal(BRASS), KEYHOLE, (BRASS[0], BRASS[2]))})
    return c


def steel():
    """A vault: finned sides, a chamfered armored lid, brass bolts across the seam and a hand wheel on the door."""
    panel, plate = sunken(STEEL, 2), metal(STEEL)
    c = Chest("steel", (9, 6.5), plate)
    c.tub("Base", (-7, 1, -6.5), (7, 9, 6.5), panel, lining(DARK_METAL))
    mirrored(c, "Base", (4, 0, 3.5), (6.5, 1, 6), metal(STEEL, -2), "xz", skip="u")
    for z in (-5, -0.5, 4):
        mirrored(c, "Base", (7, 2, z), (7.5, 8.5, z + 1), metal(STEEL, -1), "x")
    c.box("Base", (-3.5, 2, -7), (3.5, 8.5, -6.5), metal(STEEL, -1), skip="s")
    for number, angle in enumerate((0, 90, 45, -45)):
        near = -7.5 - 0.1 * (number % 2) - 0.2 * (number // 2)
        c.box("Base", (-2.5, 4.5, near), (2.5, 5.5, -7), metal(BRASS), skip="s", turn=("z", angle, (0, 5, 0)))
    c.box("Base", (-1, 4, -8), (1, 6, -7), metal(STEEL, 1), skip="s")
    c.tub("Lid", (-7, 9, -6.5), (7, 12, 6.5), plate, lining(DARK_METAL), lid=True)
    c.box("Lid", (-6, 12, -5.5), (6, 13, 5.5), panel, skip="d")
    c.box("Lid", (-2, 13, -4.5), (2, 14, 4.5), metal(STEEL, -1), skip="d")
    mirrored(c, "Lid", (4, 9.5, -7.5), (6.5, 11.5, -6.5), metal(STEEL, -1), "x", skip="s")
    mirrored(c, "Lid", (4.5, 7, -7.5), (6, 9.5, -7), metal(BRASS), "x")
    mirrored(c, "Lid", (3, 8, 6.5), (6, 10, 7.5), metal(STEEL, -1), "x")
    return c


def rimesteel():
    """A frozen reliquary: a pitched roof over cold blue panels, ice grown up the corners and along the ridge."""
    panel, plate, ice = sunken(RIME, 2, tone=-2), metal(RIME), metal(ICE)
    c = Chest("rimesteel", (8, 6), plate)
    c.tub("Base", (-6.5, 0, -6), (6.5, 8, 6), panel, lining(DEEP_ICE), wall=2)
    for x in (-6.5, 6.5):
        for z in (-6, 6):
            c.box("Base", (x - 1, 0, z - 1), (x + 1, 6, z + 1), ice, skip="d", turn=("y", 45, (x, 0, z)))
            c.box("Base", (x - 0.5, 6, z - 0.5), (x + 0.5, 7.5, z + 0.5), ice, skip="d", turn=("y", 45, (x, 0, z)))
    c.box("Base", (-5, 0, -6.5), (5, 1.5, -6), plate, skip="ds")
    c.box("Base", (-5, 0, 6), (5, 1.5, 6.5), plate, skip="dn")
    c.tub("Lid", (-7, 8, -6), (7, 9.5, 6), plate, lining(DEEP_ICE), lid=True)
    c.box("Lid", (-6, 9.5, -4.5), (6, 10.5, 4.5), plate, skip="d")
    c.box("Lid", (-6, 10.5, -2), (6, 11.5, 2), plate, skip="d")
    c.box("Lid", (-6.5, 9, -6.5), (6.5, 10, 0.5), plate, turn=("x", -22.5, (0, 9.5, -6)))
    c.box("Lid", (-6.5, 9, -0.5), (6.5, 10, 6.5), plate, turn=("x", 22.5, (0, 9.5, 6)))
    for x, half, top, lean in ((-4.5, 1, 15.5, 22.5), (-2, 0.75, 14, 0), (0.5, 1.25, 16, 0), (3, 0.75, 14.5, -22.5),
                               (5, 1, 15, -22.5)):
        c.box("Lid", (x - half, 11, -half), (x + half, top - 1.5, half), ice, skip="d", turn=("z", lean, (x, 11, 0)))
        c.box("Lid", (x - 0.5, top - 1.5, -0.5), (x + 0.5, top, 0.5), ice, skip="d", turn=("z", lean, (x, 11, 0)))
    for x, low in ((-6, 6), (-4.5, 7), (-3, 5), (2.5, 6.5), (4, 5), (5.5, 7)):
        c.box("Lid", (x, low, -6.5), (x + 1, 8.5, -6), ice, skip="s")
    c.box("Lid", (-1.5, 5.5, -7), (1.5, 8.5, -6.5), metal(ICE, -1), turn=("z", 45, (0, 7, 0)))
    c.box("Lid", (-1, 6, -7.5), (1, 8, -7), metal(ICE, 1), skip="s", turn=("z", 45, (0, 7, 0)))
    return c


def magmasteel():
    """A molten core in cracked armor: heavy dark plates that do not quite meet, clawed feet and a horned lid."""
    def molten(w, h, face, seed):
        c = metal(LAVA)(w, h, face, seed)
        for y in range(h):
            for x in range(w):
                bend = (0, 1, 2, 2, 1, 0, -1, -1)[(x + seed) % 8]
                flow = (y + bend + x // 5) % 8
                c.put(x, y, LAVA[(5, 4, 4, 3, 3, 2, 3, 4)[flow]])
        return c

    plate, dark = metal(MAGMA), metal(MAGMA, -1)
    c = Chest("magmasteel", (8, 5.5), plate)
    c.tub("Base", (-6.5, 0.5, -5.5), (6.5, 8, 5.5), molten, lining(EMBERS))
    c.tub("Lid", (-6.5, 8, -5.5), (6.5, 10.5, 5.5), molten, lining(EMBERS), lid=True)
    # The front: four plates around the lit heart of the lock
    for x0, y0, x1, y1 in ((-7.5, 0, -1, 3), (-0.5, 0, 7.5, 2.5), (-7.5, 3.5, -3, 7.5), (3, 3, 7.5, 7.5)):
        c.box("Base", (x0, y0, -6.5), (x1, y1, -5.5), plate, skip="s")
    for x0, y0, x1, y1 in ((-7.5, 0, 1.5, 3.5), (2, 0, 7.5, 4), (-7.5, 4, -2, 7.5), (-1.5, 4.5, 7.5, 7.5)):
        c.box("Base", (x0, y0, 5.5), (x1, y1, 6.5), plate, skip="n")
    for z0, y0, z1, y1 in ((-5.5, 0, 0.5, 3), (1, 0, 5.5, 3.5), (-5.5, 3.5, -1.5, 7.5), (-1, 4, 5.5, 7.5)):
        mirrored(c, "Base", (6.5, y0, z0), (7.5, y1, z1), plate, "x")
    mirrored(c, "Base", (5, 0, 4.5), (8, 1.5, 7), dark, "xz", skip="d")
    # The lid: a plated rim, three slabs over the top and a horn at each corner
    mirrored(c, "Lid", (1.5, 8.5, -6.5), (7.5, 11, -5.5), plate, "x", skip="su")
    mirrored(c, "Lid", (0.5, 8.5, 5.5), (7.5, 11, 6.5), plate, "x", skip="nu")
    mirrored(c, "Lid", (6.5, 8.5, -5.5), (7.5, 11, -0.5), plate, "x", skip="u")
    mirrored(c, "Lid", (6.5, 8.5, 0), (7.5, 11, 5.5), plate, "x", skip="u")
    mirrored(c, "Lid", (2.5, 11, -6.5), (7.5, 12, 0), plate, "x")
    mirrored(c, "Lid", (2.5, 11, 0.5), (7.5, 12, 6.5), plate, "x")
    c.box("Lid", (-2, 11, -6.5), (2, 12.5, 6.5), dark)
    for z in (-4, 0, 4):
        c.box("Lid", (-1, 12.5, z - 1), (1, 13.5, z + 1), plate, skip="d")
    for x, lean in ((-6.5, 22.5), (6.5, -22.5)):
        for z in (-5.5, 5.5):
            c.box("Lid", (x - 1, 12, z - 1), (x + 1, 13.5, z + 1), dark, skip="d")
            c.box("Lid", (x - 0.5, 13, z - 0.5), (x + 0.5, 15.5, z + 0.5), metal(MAGMA, 1), turn=("z", lean, (x, 13, z)))
    c.box("Lid", (-2, 5, -7), (2, 9.5, -5.5), dark, faces={"north": with_motif(dark, (
        "0....0", "10..01", "210012", ".2332.", "..33..", "..22..", "..11.."), (LAVA[2], LAVA[3], LAVA[4], LAVA[5]))})
    return c


LADDER = (copper, bronze, pewter, iron, steel, rimesteel, magmasteel)
