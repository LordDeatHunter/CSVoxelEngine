"""The designs of the chests that belong to one place each, painted by generate-chest-textures.py.

A design is a body material, a binding, a lock ramp, a 12 x 12 emblem (on the lid between the raised straps, and on the
front under the lock) and an optional dressing (snow, webs, barnacles...). A side is painted as one 28 x 28 picture,
rows 0-7 the lid and 8-27 the base, so nothing breaks at the seam. Every ramp is six shades, dark to light."""

SIDE = 28


def ramp(hexes):
    return tuple(tuple(bytes.fromhex(value)) for value in hexes.split())


def noise(x, y, salt=0):
    """A fixed hash of a texel, 0..255."""
    n = (x * 374761393 + y * 668265263 + salt * 1274126177) & 0xFFFFFFFF
    n = (n ^ (n >> 13)) * 1274126177 & 0xFFFFFFFF
    return (n ^ (n >> 16)) & 0xFF


# ---- body materials: (x, y, salt, grain) -> shade 0..5 ---------------------------------------------

def planks(x, y, salt, grain):
    return grain[y % 32][(x + 7 * salt) % 32]


def staves(x, y, salt, grain):
    return grain[(x + 1) % 32][(y + 7 * salt) % 32]


def bricks(x, y, salt, grain):
    row = y // 7
    u, v = (x + (row % 2) * 7 + salt * 3) % 14, y % 7
    if v == 6 or u == 13:
        return 0
    if v == 0 or u == 0:
        return 4
    return 2 if v == 5 or u == 12 else 3 - (noise(x // 2, y // 2, salt) < 45)


def slab(x, y, salt, grain):
    chip = noise(x // 3, y // 2, salt)
    return 2 if chip < 60 else 4 if chip > 225 else 3


def plate(x, y, salt, grain):
    if y % 14 == 13:
        return 0
    if y % 14 == 0:
        return 4
    shine = (x + y // 2 + salt * 5) % 28
    return 2 + (shine < 8) + (shine in (1, 2, 6))


def ice(x, y, salt, grain):
    a, b = (x + 2 * y + salt * 5) % 23, (3 * x - y + salt * 7) % 31
    return 5 if a == 0 else 4 if a in (1, 2) or b == 0 else 2 if a > 15 else 3


def weave(x, y, salt, grain):
    over = (x // 4 + y // 4) % 2
    along, across = (x % 4, y % 4) if over else (y % 4, x % 4)
    return 1 if across == 3 else (4 if across == 0 else 3) - (along == 3)


def canvas(x, y, salt, grain):
    fold = (y + (x + salt * 5) // 9) % 9
    return (4, 4, 3, 3, 3, 3, 2, 2, 1)[fold]


def columns(x, y, salt, grain):
    u = (x + salt * 3) % 7
    joint = (y + ((x + salt * 3) // 7) * 5) % 13
    return 0 if u == 6 or joint == 0 else 4 if u == 0 or joint == 1 else 2 if u == 5 else 3


def scraps(x, y, salt, grain):
    w, h = 9, 7
    row = y // h
    u, v = (x + row * 4 + salt * 3) % w, y % h
    if u == 0 or v == 0:
        return 0
    if (u, v) in ((2, 2), (7, 2)):
        return 5
    return 1 + noise((x + row * 4 + salt * 3) // w, row, salt) % 4


def lacquer(x, y, salt, grain):
    return 4 if (x - y + salt * 9) % 37 in (0, 1) else 3 if y % 14 == 0 else 1 if y % 14 == 13 else 2


# ---- bindings: (across 0..4, along) -> shade 0..5 --------------------------------------------------

def metal_band(e, i):
    if e == 2 and i % 9 in (3, 4):
        return 5 if i % 9 == 3 else 0
    return (4, 3, 3, 2, 1)[e]


def rope(e, i):
    return (1, 4, 3, 2)[(e + i) % 4] if 0 < e < 4 else (0, 3, 2, 1)[(e + i) % 4]


def bone_band(e, i):
    k = i % 10
    if k == 9:
        return 0
    if e in (0, 4):
        return 3 if k in (0, 1, 7, 8) else 0
    return (5, 4, 2)[e - 1]


def leather(e, i):
    return (1, 3, 3, 2, 0)[e] if i % 3 else (1, 5, 3, 5, 0)[e]


def inlay(e, i):
    if e in (0, 4):
        return 5 if e == 0 else 2
    return (0, 4, 0, 0, 1, 1)[(i + abs(e - 2)) % 6]


def studs(e, i):
    k = i % 5
    if 1 <= e <= 3 and 1 <= k <= 3:
        return ((5, 4, 2), (4, 3, 1), (2, 1, 0))[k - 1][e - 1]
    return 1 if e < 4 else 0


def silk(e, i):
    return (2, 4, 5, 4, 2)[(e + (i // 3) % 2) % 5]


# ---- dressings: painted over a side or a lid ------------------------------------------------------

SNOW = ramp("7f9fb8 9dbacd b9d1de d2e3ea e6f1f4 f8fcfc")
SILK = ramp("77747f 918f99 aaa8b0 c2c1c6 d8d7da eeedee")
LICHEN = ramp("6b4a22 8d6228 b07f33 c99c47 dbb865 ead28d")
FERN = ramp("263f32 31553a 426939 57803d 719844 91ae54")
EMBER = ramp("5c1c14 8e2a17 c4451c e8702a f7a441 ffd97a")
SHELL = ramp("5d6660 7f8a80 a0a99b bec4b2 d6d9c8 ecebdd")
LAPIS = ramp("1c2c5c 24407e 2f59a3 3f77c0 63a0d6 9accea")
CORNER_WEB = ("#..#..#.#", ".#.#.#.#.", "..###.#..", "#######..", "..#.##...", ".##..#...", "#....#...", ".####....", "#........")


def snow(put, face, lid):
    for x in range(SIDE):
        if lid:
            for y in range(SIDE):
                edge = min(x, y, 27 - x, 27 - y) + noise(x // 3, y // 3, 5) % 3
                if edge < 4:
                    put(x, y, SNOW[5 if edge < 2 else 4 if edge < 3 else 2])
        else:
            deep = (3, 4, 6, 4, 3, 2, 3, 5, 3)[(x + face * 4) % 9]
            for y in range(deep):
                put(x, y, SNOW[2 if y == deep - 1 else 5 if y < 2 else 4])


def webs(put, face, lid):
    for y, row in enumerate(CORNER_WEB):
        for x, c in enumerate(row):
            if c == "#":
                shade = SILK[5 if (x + y) % 3 else 3]
                put(x, y, shade)
                put(27 - x, 27 - y if lid else y, shade)


def wrapped(put, face, lid):
    for y in range(SIDE):
        for x in range(SIDE):
            a, b = (2 * x + 3 * y + face * 5) % 31, (3 * x - 2 * y + face * 7) % 37
            if a < 3 or b < 3:
                put(x, y, SILK[5 if a == 0 or b == 0 else 3])


def lichen(put, face, lid):
    for i in range(5):
        cx, cy = noise(i, face, 3) % 28, noise(i, face, 4) % 28
        for dy in range(-2, 3):
            for dx in range(-2, 3):
                if abs(dx) + abs(dy) < 3 and noise(cx + dx, cy + dy, 6) > 70:
                    put(cx + dx, cy + dy, LICHEN[4 if dx + dy < 0 else 2])


def moss(put, face, lid):
    for x in range(SIDE):
        deep = (2, 3, 5, 4, 2, 1, 2, 3, 1, 1)[(x + face * 3) % 10]
        for y in range(deep):
            shade = FERN[2 if y == deep - 1 else 4 if (x + y) % 3 else 5]
            put(x, y, shade)
            if lid:
                put(27 - x, 27 - y, shade)


def barnacles(put, face, lid):
    for i in range(6):
        cx = noise(i, face, 11) % 25
        cy = noise(i, face, 12) % 25 if lid else 15 + noise(i, face, 12) % 10
        for dy, row in enumerate(((3, 5, 2), (5, 0, 3), (2, 3, 1))):
            for dx, s in enumerate(row):
                put(cx + dx, cy + dy, SHELL[s])
    if not lid:
        for x in range(SIDE):
            for y in range(27 - (2, 4, 3, 1, 2, 5, 3)[(x + face) % 7], 28):
                put(x, y, FERN[2 if (x + y) % 3 else 3])


def embers(put, face, lid):
    x, y = 2 + face * 5 % 9, 0
    for i in range(34):
        put(x, y, EMBER[4 if i % 5 < 2 else 3])
        put(x + 1, y, EMBER[1])
        y += 1 if i % 4 else 0
        x += (1, 0, 1, 1, 0, -1)[(i + face) % 6]
        if y > 27:
            break


def lapis_rows(put, face, lid):
    if lid:
        return
    for x in range(SIDE):
        for y, s in ((1, 4), (2, 2), (24, 4), (25, 2)):
            put(x, y, LAPIS[s] if x % 4 < 3 else LICHEN[4])


def cross_brace(put, face, lid):
    if lid:
        return
    white = ramp("6f6a62 8e887d ada698 c9c2b2 ddd7c8 efebdf")
    for y in range(9, 27):
        at = (y - 9) * 27 // 17
        for dx in range(-1, 2):
            put(at + dx, y, white[(5, 4, 2)[dx + 1]])
            put(27 - at + dx, y, white[(5, 4, 2)[dx + 1]])


def ribs(put, face, lid):
    bone = ramp("6d5a43 8f7a5c b09a78 cbb794 dfcfb0 f0e6cf")
    for x in range(1, SIDE, 6):
        for y in range(0 if lid else 9, 28):
            if not lid and y > 22 + (x % 4):
                continue
            put(x, y, bone[5])
            put(x + 1, y, bone[4])
            put(x + 2, y, bone[1])


def runes(put, face, lid):
    glyphs = ("#.#", "##.", "#.."), (".#.", "###", "#.#"), ("##.", ".#.", ".##"), ("#.#", ".#.", "#.#")
    if lid:
        return
    for i in range(7):
        for dy, row in enumerate(glyphs[(i + face) % 4]):
            for dx, c in enumerate(row):
                if c == "#":
                    put(1 + i * 4 + dx, 23 + dy, EMBER[4 if dy < 2 else 3])


def arches(put, face, lid):
    gold = ramp("6b4a1c 8f6724 b88a32 d6ac4a ecca70 fbe7a4")
    if lid:
        return
    for x in range(SIDE):
        u = min(x % 7, 6 - x % 7)
        top = 14 - 2 * min(u, 2)
        for y in range(top, 26):
            if u == 0 or y == top:
                put(x, y, gold[4 if x % 7 < 3 else 2])


def stitches(put, face, lid):
    thread = ramp("3a2d1e 54432e 7a6546 a08a63 c5b188 e6d8b4")
    for x in range(0, SIDE):
        if x % 4 < 2:
            put(x, 10 if not lid else 1, thread[5])
            put(x, 25 if not lid else 26, thread[5])


def clouds(put, face, lid):
    gold = ramp("6b4a1c 8f6724 b88a32 d6ac4a ecca70 fbe7a4")
    curl = ("..###...", ".#...#..", ".#.#.###", "..##...#", "########")
    for ox, oy in ((0, 1), (20, 21)) if lid else ((0, 19), (20, 19), (9, 1)):
        for dy, row in enumerate(curl):
            for dx, c in enumerate(row):
                if c == "#":
                    put(ox + dx, oy + dy, gold[4 if dy < 3 else 3])


# ---- emblems, 12 x 12 -----------------------------------------------------------------------------

EMBLEMS = {
    "igloo": ".....##.....|.#...##...#.|..#.####.#..|...#.##.#...|..#.####.#..|############|############|..#.####.#..|...#.##.#...|..#.####.#..|.#...##...#.|.....##.....",
    "igloo_hoard": "..##....##..|..##.##.##..|.....##.....|##...##...##|##.######.##|..########..|.##########.|.##########.|.##########.|..########..|...##..##...|............",
    "pillar": ".....##.....|#....##....#|.#..####..#.|..########..|...#.##.#...|..##.##.##..|############|..##.##.##..|...######...|..#..##..#..|.#...##...#.|#....##....#",
    "barrow": "...######...|..##....##..|.##......##.|##...###..##|##..#..##..#|##..#.#.#..#|##..##..#..#|##......#..#|.##....##..#|..######..##|........###.|...#####....",
    "campsite": ".....##.....|....####....|....####....|...##.###...|...##.###...|..##...###..|..##...###..|.##.....###.|.##.....###.|##.......###|############|............",
    "farmstead": ".....##.....|....####....|.##.####.##.|.###.##.###.|..###..###..|.##.####.##.|.###.##.###.|..###..###..|....####....|.....##.....|.....##.....|.....##.....",
    "fossil": "...######...|..########..|.###....###.|##...##...##|##.#######.#|##.##...##.#|##.##.#.##.#|##.##.###..#|.##.##....##|.###.######.|..##########|...#######..",
    "stones": ".....##.....|.#...##...#.|..#......#..|....####....|...##..##...|##.##..##.##|##.##..##.##|...##..##...|....####....|..#......#..|.#...##...#.|.....##.....",
    "watchtower": "##.##..##.##|############|.##########.|...######...|...##..##...|...##..##...|...######...|...######...|...##..##...|...##..##...|..###..###..|.##########.",
    "shipwreck": "....####....|....#..#....|....####....|.....##.....|..########..|.....##.....|.....##.....|#....##....#|##...##...##|###..##..###|.##########.|...######...",
    "catacomb": "..########..|.##########.|############|##...##...##|##...##...##|############|.####..####.|..########..|..#.#..#.#..|..#.#..#.#..|..########..|...######...",
    "den": "#....##....#|.#..####..#.|.##.####.##.|..########..|##.######.##|.##########.|...######...|.##########.|##.######.##|#..######..#|..#.####.#..|.#...##...#.",
    "pyramid": "....####....|...##..##...|...##..##...|...##..##...|....####....|.##########.|.##########.|.....##.....|.....##.....|.....##.....|.....##.....|....####....",
    "shrine": "..#######...|.##.....##..|.##.##...##.|.##.......##|..########..|.......####.|..########..|.####.......|##..........|.##......##.|..########..|...######...",
    "tower": "#..........#|##........##|.##......##.|..##....##..|...##..##...|....####....|.....##.....|....####....|##.##..##.##|.###....###.|.###....###.|##.##..##.##",
    "citadel": "##........##|###......###|####.##.####|#####..#####|.####..####.|#####..#####|.####..####.|..###..###..|.####..####.|...##..##...|..##....##..|............",
    "citadel_vault": ".....##.....|.....##.....|....####....|....####....|..########..|############|############|..########..|....####....|....####....|.....##.....|.....##.....",
    "forge_vault": "............|############|.###########|...########.|.....####...|.....####...|.....####...|....######..|...########.|..##########|..##########|............",
    "reliquary": "........##..|........###.|.......#####|......######|.....####.#.|....####....|...####.....|.#.###......|#####.......|#####.......|.###........|..##........",
    "forge_hall": "..########..|.##########.|.##########.|..########..|.....##.....|.....##.....|.....##.....|.....##.....|.....##.....|.....##.....|....####....|....####....",
    "hideout_stash": "............|#..######..#|###########.|############|.##.####.##.|..#..##..#..|..########..|..########..|..#.#..#.#..|...######...|....####....|............",
    "hideout": "##........##|###......###|.###....###.|..###..###..|...######...|....####....|....####....|...######...|..###..###..|.###....###.|###......###|##........##",
    "outpost": "...#####....|..#######...|.......###..|......#####.|.....###.##.|....###..###|...###....##|..###.....##|.###......##|###.......#.|##..........|............",
    "basalt": ".....#......|.....##.....|....###..#..|.#..####.#..|.##.#######.|.##########.|###########.|####.#######|###...##.###|.##...##.##.|..##....##..|...######...",
    "sky_heirloom": "....#..#....|...##..##...|.##.####.##.|.####..####.|...##..##...|####.##.####|####.##.####|...##..##...|.####..####.|.##.####.##.|...##..##...|....#..#....",
    "sky_tea": ".........###|......#####.|....#######.|...####.###.|..####.####.|..###.#####.|.###.#####..|.##.######..|.#.#####....|..##........|.##.........|##..........",
}


def emblem(put, name, colors, x0, y0):
    """The emblem lit from the upper left, with a one-texel shadow so it stands off any material."""
    rows = EMBLEMS[name].split("|")

    def solid(x, y):
        return 0 <= x < 12 and 0 <= y < 12 and rows[y][x] == "#"
    for y in range(13):
        for x in range(13):
            if solid(x, y):
                lit, shade = not solid(x, y - 1) or not solid(x - 1, y), not solid(x, y + 1) or not solid(x + 1, y)
                put(x0 + x, y0 + y, colors[4 if lit and shade else 5 if lit else 3 if shade else 4])
            elif solid(x - 1, y - 1) or solid(x, y - 1) or solid(x - 1, y):
                if x < 12 and y < 12:
                    put(x0 + x, y0 + y, colors[0])


# ---- the designs ----------------------------------------------------------------------------------

def design(material, body, band, trim, latch, crest=None, dressing=None):
    latch = ramp(latch)
    return dict(material=material, body=ramp(body), band=band, trim=ramp(trim), latch=latch,
                crest=ramp(crest) if crest else latch, dressing=dressing)


GOLD = "6b4a1c 8f6724 b88a32 d6ac4a ecca70 fbe7a4"
IRON = "393e48 454b56 555b67 6b737f 848c9a a9b1bd"
BONE = "6d5a43 8f7a5c b09a78 cbb794 dfcfb0 f0e6cf"
COPPER = "5e2f22 7f4230 a35a3e c0764f d69768 ecbd8c"

DESIGNS = {
    # surface
    "igloo": design(planks, "5b5550 756d65 8e857a a49b8e b8b0a2 cdc6b8", leather, "3f3c4a 565365 6f6c80 8b889b a7a5b4 c9c7d0", BONE, "3f6a94 558ab4 72a8cb 95c4dd bbdeec e2f4f8", snow),
    "igloo_hoard": design(ice, "2f5f86 4179a1 5a96ba 7bb3cf a3d0e1 d3eef3", leather, "2e211b 46332a 60473a 7c5f4e 9a7d68 bfa48b", BONE, "2b3a52 e2f4f8 e2f4f8 cfe6ee f0fafb ffffff"),
    "pillar": design(planks, "3f3a36 544d47 6a6159 80766c 958b80 aca297", metal_band, "5a3423 74452c 8f5a38 a87148 bf8b5e d6a87c", COPPER, "77747f 918f99 aaa8b0 c2c1c6 d8d7da eeedee", webs),
    "barrow": design(slab, "3c4540 505a53 667067 7b867a 929c8e adb5a5", bone_band, "4a5148 667060 87917c a5ae97 bfc6af d8dcc8", "6e5a2a 8d7636 a99148 c0aa5e d3c17c e6d9a3", "2b322e d5dcc6 b9c2aa a3ad96 cbd3bb e6ead8"),
    "campsite": design(canvas, "7a6540 96804f b19a62 c6b179 d7c592 e8dab0", leather, "46271a 623824 7f4c31 9b6442 b58159 cfa27b", IRON, "2c4f3c 38694a 48845a 5f9e6c 80b985 abd5a7", stitches),
    "farmstead": design(staves, "5a1f1a 772a22 93382c a94a39 bd604b d07d64", metal_band, "6f6a62 8e887d ada698 c9c2b2 ddd7c8 efebdf", IRON, GOLD, cross_brace),
    "fossil": design(planks, "7a4a2c 965f38 b07747 c48d58 d5a36d e5bd8a", bone_band, BONE, "4d3b33 6a5246 876b5b a38673 bca28d d6c0ab", "5a4431 8f7a5c b09a78 d8c7a6 ebdfc4 fbf5e4", ribs),
    "stones": design(slab, "4a4a52 5f5f68 76767e 8c8c92 a2a2a6 bcbcbe", studs, "35353e 4a4a55 61616d 797985 93939d b1b1b8", "2a4a5c 356579 458498 5da3b4 83c2cd b4e0e4", None, lichen),
    "watchtower": design(staves, "1f2c44 2b3d5b 3a5074 4b658b 5f7ba0 7b96b7", studs, IRON, "7a2420 9b2f28 b94236 d05c49 e07f67 f0a88d", "555b67 848c9a a9b1bd c3cad3 dbe0e6 f2f5f7"),
    "shipwreck": design(planks, "24403f 335552 456b65 5a8178 71978b 8fb0a2", metal_band, "4c2418 6b3420 8c492b a9613a c17e52 d8a077", COPPER, "3a2a22 c9a58a d8a077 b98560 e2bd98 f3dcc0", barnacles),
    # underground
    "catacomb": design(planks, "1e1a26 2c2636 3c3448 4e445b 61566f 7a6f88", bone_band, BONE, "4a2a63 64397f 814f9d 9d6cb6 b98ecd d6b7e3", BONE),
    "den": design(planks, "1c1320 2b1d31 3d2a45 50395a 654b70 80648b", silk, "77747f 918f99 aaa8b0 c2c1c6 d8d7da eeedee", "56121c 781a25 9e2733 c03d44 d9625f eb928a", "240d14 781a25 9e2733 b93039 d2484c ef7f78", wrapped),
    "pyramid": design(bricks, "8a6a3c a7844c c09d60 d3b377 e2c78e f0dcad", inlay, "1c2c5c 24407e 2f59a3 d6ac4a ecca70 fbe7a4", GOLD, "17254d 24407e 2f59a3 2f59a3 3f77c0 63a0d6", lapis_rows),
    "shrine": design(bricks, "35403a 47554b 5b6a5c 70806d 879680 a3b098", studs, "14463f 1c6154 28806c 3da088 65bfa3 9edcc2", "14463f 1c6154 28806c 3da088 65bfa3 9edcc2", None, moss),
    "tower": design(bricks, "33302f 454140 595452 6d6764 827b77 9b948f", metal_band, "4a141a 681c24 872a31 a53e42 bd5a58 d58079", IRON, "2b2a30 848c9a a9b1bd c3cad3 dbe0e6 f2f5f7"),
    # sky
    "citadel": design(bricks, "8d97a6 a9b3bf c2cad2 d6dce1 e6eaec f6f8f8", inlay, GOLD, "1f3a73 2a5196 3a6cb5 568acd 7fabdf b0cfef", None),
    "citadel_vault": design(plate, "17244d 203468 2c4786 3b5ea3 5179bb 7599d0", inlay, GOLD, "7f9fb8 9dbacd b9d1de d2e3ea e6f1f4 f8fcfc", GOLD),
    "sky_heirloom": design(lacquer, "140f16 211924 302533 433546 5b4a5e 7d6a80", inlay, GOLD, "8d4a55 aa6069 c57d82 db9d9e eabfbd f7dedb", None, clouds),
    "sky_tea": design(weave, "6d6a35 878444 a19d56 b9b46c cfc987 e4dfa9", rope, "4f2a1c 6b3b27 885036 a36849 bd8562 d6a684", COPPER, "1f4a2c 2b6338 3d7f46 579b57 7cb670 aad195"),
    # forge, goblins, miners, basalt, relics
    "forge_hall": design(staves, "211e1f 302b2b 413a39 534a48 675c59 80736f", metal_band, COPPER, GOLD, IRON),
    "forge_vault": design(plate, "24262d 32353e 434751 565b67 6c727f 8a919e", studs, "1d1e24 2b2d35 3c3f49 51555f 6a6f7b 8c929d", COPPER, "5c1c14 8e2a17 c4451c e8702a f7a441 ffd97a", runes),
    "reliquary": design(lacquer, "4a0f1c 651626 822133 9c3042 b34654 cb686f", metal_band, GOLD, "8f7a5c b09a78 cbb794 dfcfb0 f0e6cf fbf7ea", None, arches),
    "hideout": design(planks, "4a3a22 63502f 7c673e 937d4e a99461 c1ad7b", rope, "33461f 486029 5f7b36 789548 93ae61 b3c886", BONE, "3a1712 8a2c20 a83a2a b94632 c95a43 dd8169"),
    "hideout_stash": design(scraps, "2f3a35 4b4a40 5d6b5c 7d6a4c 8d9079 b9b594", leather, "3f2b1d 5a3f2a 76553a 916d4d ab8866 c6a786", GOLD, "24361a 3d5a26 527a30 6c983d 8bb553 b2d27c"),
    "outpost": design(planks, "7a5426 9a6d31 b8873f cd9e52 deb469 eccc8b", metal_band, IRON, "393e48 454b56 555b67 6b737f 848c9a a9b1bd", "2b2520 3a322b 4a4038 4a4038 5c5046 6f6257"),
    "basalt": design(columns, "15161b 22242b 31343d 42464f 555a64 717782", studs, "1a1a20 292930 3b3b44 50505a 696974 88888f", "5c1c14 8e2a17 c4451c e8702a f7a441 ffd97a", None, embers),
}


class Picture:
    def __init__(self, width, height, color):
        self.rows = [[color(x, y) for x in range(width)] for y in range(height)]

    def put(self, x, y, color):
        if 0 <= y < len(self.rows) and 0 <= x < len(self.rows[0]):
            self.rows[y][x] = color


def straps(pal, picture, face):
    for y in range(SIDE):
        for e in range(5):
            color = pal["trim"][pal["band"](e, y)]
            picture.put(3 + e, y, color)
            picture.put(20 + e, y, color)
        for x in (8, 25):   # the shadow a strap throws
            picture.put(x, y, pal["body"][0 if y % 28 else 1])


def side(pal, name, face, grain):
    """One 28 x 28 side: face 1 the front, 2 the back, 3 and 4 the walls."""
    def boards(x, y):
        shade = pal["material"](x, y, face, grain)
        return pal["body"][max(0, shade - (x in (0, 27)))]
    picture = Picture(SIDE, SIDE, boards)
    if pal["dressing"] in (ribs, cross_brace, arches, lapis_rows):   # built in, under the bindings
        pal["dressing"](picture.put, face, False)
    if face <= 2:
        straps(pal, picture, face)
    else:
        for y in range(13, 19):
            for x in range(8, 20):
                if y in (13, 18) or x in (8, 9, 18, 19):
                    picture.put(x, y, pal["trim"][1 if y == 18 else 4 if y == 13 else 3])
        for x in range(SIDE):
            if min(x, 27 - x) < 3:
                for y in (*range(2, 5), *range(22, 26)):
                    picture.put(x, y, pal["trim"][4 if y in (2, 22) else 1 if y in (4, 25) else 3])
    if pal["dressing"] and pal["dressing"] not in (ribs, cross_brace, arches, lapis_rows):
        pal["dressing"](picture.put, face, False)
    if face == 1:
        emblem(picture.put, name, pal["crest"], 8, 14)
        for y in range(4, 14):   # the lock plate
            for x in range(10, 18):
                if y in (4, 13) and x in (10, 17):
                    continue
                picture.put(x, y, pal["trim"][4 if y == 4 or x == 10 else 1 if y == 13 or x == 17 else 2])
    for x in range(SIDE):
        picture.put(x, 8, pal["body"][0])
        if not (face == 1 and 8 <= x < 20):
            picture.put(x, 27, pal["body"][1])
    return picture.rows


def lid(pal, name, grain):
    picture = Picture(SIDE, SIDE, lambda x, y: pal["body"][pal["material"](x, y, 5, grain)])
    if pal["dressing"] is ribs:
        ribs(picture.put, 5, True)
    straps(pal, picture, 5)
    if pal["dressing"] and pal["dressing"] is not ribs:
        pal["dressing"](picture.put, 5, True)
    emblem(picture.put, name, pal["crest"], 8, 8)
    return picture.rows


def strip(pal):
    """The corner shoes, belts and side pulls of the model, five texels wide and ten tall."""
    return [[pal["trim"][pal["band"](e, y)] for e in range(5)] for y in range(10)]
