"""The things of the pharaoh's fight that stand and move about his hall, as groups of his own rig, each about its pivot at
the origin (generate-pharaoh-model.py adds them, PharaohProps poses them): an obelisk covered in lit glyphs under a gold
cap, a scarab, the sun disc that hangs under the ceiling with its face down, and the head of the spectral crook, lying
flat with its mouth forward (-Z). Writes nothing by itself.
"""
import importlib.util
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("mob_rig_kit", HERE / "mob_rig_kit.py")
mob = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mob)
ramp, hash2, pick, quad, frame = mob.ramp, mob.hash2, mob.pick, mob.quad, mob.frame

STONE = ramp("5c352c 7d4a3b 9c614d b87c62 d39c7f")
SUN = ramp("d9822a f5b13a ffd968 fff3bd")
SHELL = ramp("101a33 1c2f5e 2a4f8c 3f86b8 7fd0cf")
SPECTER = ramp("1f7a4c 3fbf74 86ef9a dcffc8")
GOLD = mob.load("desert_undead_art").GOLD
GLOW = SUN[1:] + SPECTER[1:]

OBELISK_HEIGHT = 62.4

GLYPHS = [row.split("/") for row in (
    # an ankh, the eye, the sun over water, a reed, a scarab, a bird
    "...###.../..#...#../..#...#../...#.#.../....#..../#########/....#..../....#..../....#..../....#..../....#....",
    "..#####../.#.....#./#..###..#/#..###..#/.#.....#./..#####../...#...../..#..##../.#....#../......#../.....#...",
    "...###.../..#...#../..#.#.#../..#...#../...###.../........./.#...#.../#.#.#.#.#/...#...#./#.#.#.#.#/.#...#...",
    "....#..../...###.../..##.##../...###.../....#..../..#.#.#../...###.../....#..../....#..../....#..../..#####..",
    "#.......#/.#.###.#./..#####../#.#.#.#.#/.#.###.#./..#.#.#../##..#..##/..#.#.#../.#.###.#./#..###..#/...###...",
    "..##...../.#.#...../####...../..###..../..#####../...#####./...######/....#..#./....#..../....#..../...###...")]


def obelisk(t):
    """Rose granite in tall courses, a sunk frame down each side and in it a column of glyphs that glow."""
    if abs(t.ny) > 0.7:
        return STONE[4 if t.ny > 0 else 0]
    shade = 0 if abs(t.nz) > 0.5 else -1
    x, up = t.x - t.w // 2, int((t.py - t.low) * 2)
    across = abs(x if x >= 0 else x + 1)
    if across >= t.w // 2 - 1:
        return pick(STONE, 4 + shade if x < 0 else 1)
    if across in (9, 10):
        return pick(STONE, (1 if x < 0 else 4) + shade if across == 9 else 3 + shade)
    if across < 9:
        glyph = GLYPHS[(up // 15 + (0 if abs(t.nz) > 0.5 else 3)) % len(GLYPHS)]
        row, column = 12 - up % 15, x // 1 + 4
        for dy, dx, swatch in ((0, 0, None), (-1, -1, STONE[0])):
            r, c = row + dy, column + dx
            if 0 <= r < 11 and 0 <= c < 9 and glyph[r][c] == "#":
                return swatch or SUN[2 if (r + c) % 4 else 3]
        return pick(STONE, 2 + shade)
    seam = up % 26
    if seam == 0:
        return STONE[0]
    if seam == 25:
        return pick(STONE, 4 + shade)
    grain = hash2(t.x // 3, up // 2, 5) % 9
    return pick(STONE, 3 + shade + (1 if grain == 0 else -1 if grain == 1 else 0))


def cap(t):
    """The gilded point, lit along its edges."""
    if t.x in (0, t.w - 1):
        return GOLD[4]
    return GOLD[3 if abs(t.nz) > 0.5 else 2] if (t.y + t.x // 3) % 5 else GOLD[4 if abs(t.nz) > 0.5 else 3]


def base(t):
    if t.ny > 0.7:
        return STONE[4]
    if t.y == 0:
        return GOLD[4]
    if t.y <= 2:
        return GOLD[2 if t.y == 2 else 3]
    return STONE[1 if hash2(t.x // 3, t.y // 2, 9) % 4 == 0 else 2]


def shell(t):
    """Wing cases of dark lapis, lit from above, a seam down the middle."""
    if t.ny < -0.5:
        return SHELL[0]
    if abs(t.px) < 0.3 and t.ny > 0.2:
        return SHELL[0]
    tone = 3 if t.ny > 0.7 else 2 if t.ny > 0.2 else 1
    return SHELL[tone + 1 if (t.x + 2 * t.y) % 7 == 0 else tone]


def leg(t):
    return SHELL[2 if t.ny > 0.3 else 0]


def horn(t):
    return GOLD[3 if t.ny > 0.3 else 2]


def disc(t):
    """Seen from below: a pale heart, rings of gold round it, a beaded rim."""
    if t.ny > 0.7:
        return SUN[0]
    if t.ny > -0.7:
        return SUN[1 if t.x % 4 else 2]
    out = math.hypot(t.px, t.pz)
    turn = math.atan2(t.pz, t.px)
    if out < 4.6:
        return SUN[3]
    if out < 5.4:
        return SUN[1]
    if out < 10.2:
        return SUN[2 if math.floor(turn / math.tau * 32) % 2 else 1] if out > 6.4 else SUN[2]
    if out < 11:
        return SUN[0]
    return SUN[3 if math.floor(turn / math.tau * 40) % 2 else 1]


def ray(t):
    if abs(t.ny) < 0.7:
        return SUN[1]
    return SUN[3 if math.hypot(t.px, t.pz) < 15 else 2]


def specter(t):
    """Bands of green light along the crook, the lit side pale."""
    if t.ny < -0.3:
        return SPECTER[0]
    return SPECTER[3 if t.ny > 0.5 and t.y % 5 else 1 if t.y % 5 == 0 else 2]


def add(rig, obelisks, scarabs):
    """The props' groups, so many of each."""
    rig.bone("Obelisk_1", (0, 0, 0))
    rig.loft("obelisk_base", "Obelisk_1", [quad((0, 0, 0), 9.8, 9.8), quad((0, 5, 0), 9.8, 9.8)], base, caps=(False, True))
    rig.loft("obelisk_shaft", "Obelisk_1", [quad((0, 5, 0), 8.2, 8.2), quad((0, OBELISK_HEIGHT - 9, 0), 6.0, 6.0)], obelisk,
             caps=(False, False))
    rig.loft("obelisk_cap", "Obelisk_1", [quad((0, OBELISK_HEIGHT - 9, 0), 6.6, 6.6), quad((0, OBELISK_HEIGHT, 0), 0, 0)], cap,
             caps=(True, False))
    rig.repeat("Obelisk_1", ["Obelisk_%d" % n for n in range(2, obelisks + 1)])

    rig.bone("Scarab_1", (0, 0, 0))
    rig.loft("scarab_shell", "Scarab_1", [quad((0, 0.7, 0.6), 2.5, 3.4), quad((0, 2.2, 0.7), 2.3, 3.1), quad((0, 3.4, 0.9), 1.0, 1.7)],
             shell)
    rig.box("scarab_head", "Scarab_1", (-1.5, 0.8, -4.4), (1.5, 2.3, -2.6), shell, top=0.75)
    for s in (-1, 1):
        rig.plate("scarab_jaw", "Scarab_1", [(0.4 * s, 1.3, -4.2), (1.7 * s, 1.3, -5.2), (0.7 * s, 1.3, -6.4)], 0.25, horn, axis=1)
        for n, (z, reach) in enumerate(((-2.0, -1.6), (0.6, 0.2), (3.0, 1.9))):
            rig.plate("scarab_leg%d" % n, "Scarab_1", [(2.2 * s, 1.4, z - 0.5), (4.6 * s, 1.0, z + reach), (2.2 * s, 1.4, z + 0.5)],
                      0.3, leg, axis=1)
    rig.repeat("Scarab_1", ["Scarab_%d" % n for n in range(2, scarabs + 1)])

    rig.bone("Sun_1", (0, 0, 0))
    ring = [(math.cos(math.tau * (n + 0.5) / 16) * 13, math.sin(math.tau * (n + 0.5) / 16) * 13) for n in range(16)]
    rig.loft("sun_disc", "Sun_1", [[[x, -1.2, z] for x, z in ring], [[x, 0.8, z] for x, z in ring]], disc, caps=(True, False))
    for n in range(8):
        a = math.tau * n / 8
        tip = 23 if n % 2 == 0 else 19
        points = [(math.cos(a + turn) * out, -0.2, math.sin(a + turn) * out) for turn, out in ((-0.17, 13.4), (0, tip), (0.17, 13.4))]
        rig.plate("sun_ray%d" % n, "Sun_1", points, 0.5, ray, axis=1)

    rig.bone("Hook_1", (0, 0, 0))
    path = [((-7.5, 0, 13), (0, 0, -1), 0.6)]
    path += [((-7.5, 0, -2), (0, 0, -1), 1.5)]
    path += [((-7.5 * math.cos(a), 0, -2 - 7.5 * math.sin(a)), (math.sin(a), 0, -math.cos(a)), 1.7 - a * 0.25)
             for a in (0.7, 1.4, 2.1, 2.8, 3.5)]
    path += [((5.4, 0, 2.6), (-0.9, 0, 0.4), 0.0)]
    rig.loft("hook", "Hook_1", [frame(c, along, (0, 1, 0), half, half) for c, along, half in path], specter, caps=(True, False))
