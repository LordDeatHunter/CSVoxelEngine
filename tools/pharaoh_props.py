"""The things of the pharaoh's fight that stand and move about his hall, as groups of his own rig, each about its pivot at
the origin (generate-pharaoh-model.py adds them, PharaohProps poses them): an obelisk with carved signs down each side
under a gold cap and those signs again as light, one group a row, a scarab, the sun disc that hangs under the ceiling
with its face down, and the head of the spectral crook, lying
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

# The obelisk: fine dark granite on steps of the pyramid's own sandstone (its bricks' and pillars' shades)
GRANITE = ramp("1b1a22 2a2933 3a3944 4d4b55 66636b 85807f")
SANDSTONE = ramp("624535 87633c a88655 bfa172 d0b98a eddbb2")
SUN = ramp("d9822a f5b13a ffd968 fff3bd")
SHELL = ramp("10182b 182d55 21528a 358fa9 9eedd8")
SPECTER = ramp("1f7a4c 3fbf74 86ef9a dcffc8")
GOLD = mob.load("desert_undead_art").GOLD
GLOW = SUN[1:] + SPECTER[1:]

OBELISK_HEIGHT = 62.4
# Its shaft: from the steps to the collar, and half its width at either end
SHAFT = (8.0, 52.4)
SHAFT_HALF = (8.0, 6.0)
CHAMFER, FRAME = 2, 5          # texels in from the edge: the lit corner, the sunk frame
SIGN_ROWS = 4
SIGN_PITCH, SIGN_FOOT = 20, 8  # texels from one sign's foot to the next, and from the shaft's foot to the first

# Invented signs, 11 by 15, their strokes two texels wide: none of them is a real hieroglyph
SIGNS = [row.split("/") for row in (
    # a stair wound into itself; a fork over two drops; a broken gate; a bolt between bars
    "###########/###########/##.......##/##.......##/##..###..##/##..###..##/##...##..##/##...##..##/####.##..##/####.##..##/"
    ".....##..##/.....##..##/#######..##/#######..##/.........##",
    "##...##..##/##...##..##/##...##..##/##...##..##/.##..##.##./.########../..######.../....##...../....##...../..######.../"
    "..######.../.........../.##.....##./.##.....##./.##.....##.",
    "####...####/####...####/##.......##/##.......##/##..###..##/##..###..##/....###..../....###..../##..###..##/##..###..##/"
    "##.......##/##.......##/##.......##/####...####/####...####",
    "###########/###########/.........../......###../.....###.../....###..../...######../...######../.....###.../....###..../"
    "...###...../...##....../.........../###########/###########",
    # hills over a bar; crossed hooks; a comb and its step; a hook over two drops
    "....###..../...#####.../..###.###../.###...###./###.....###/##..###..##/...#####.../..###.###../.###...###./###.....###/"
    "##.......##/.........../###########/###########/...........",
    "###.....###/####...####/..##...##../..###.###../...#####.../....###..../....###..../...#####.../..###.###../..##...##../"
    "..##...##../####...####/###.....###/.........../....###....",
    "##.##.##.##/##.##.##.##/##.##.##.##/##.##.##.##/###########/###########/....##...../....##...../....######./....######./"
    "........##./........##./...########/...########/...........",
    "...########/...########/...##....../...##....../...######../...######../........##./........##./##......##./##......##./"
    "##########./##########./.........../..##...##../..##...##..")]
# The signs of each side from its foot up: no two alike on two sides seen together
ORDER = ((1, 6, 3, 0), (4, 5, 2, 7), (6, 0, 1, 3), (2, 7, 5, 4))
for _sign in SIGNS:
    assert len(_sign) == 15 and all(len(_row) == 11 for _row in _sign), _sign


def half_at(y):
    return SHAFT_HALF[0] + (SHAFT_HALF[1] - SHAFT_HALF[0]) * (y - SHAFT[0]) / (SHAFT[1] - SHAFT[0])


def on_shaft(t):
    """Where a texel lies on a side of the shaft: how many texels right of its middle (from 0) and over the shaft's foot,
    how many in from the nearer edge, which narrows upward, and which of the four sides it is."""
    side = (0 if t.nz < 0 else 2) if abs(t.nz) > abs(t.nx) else 1 if t.nx > 0 else 3
    across = (-t.px, -t.pz, t.px, t.pz)[side] * 2
    up = (t.py - SHAFT[0]) * 2
    return math.floor(across), math.floor(up), int(2 * half_at(t.py) - abs(across)), side


def signed(across, up, side):
    """Whether a texel of a side is cut by a sign."""
    row, foot = divmod(up - SIGN_FOOT, SIGN_PITCH)
    column = across + 5
    if not (0 <= row < SIGN_ROWS and foot < 15 and 0 <= column < 11):
        return False
    return SIGNS[ORDER[side][row]][14 - foot][column] == "#"


# Worn places: the side, how far up the shaft, on which edge, and how big
CHIPS = [(0, 71, 1, 5), (0, 20, -1, 4), (1, 6, 1, 6), (1, 54, -1, 3), (2, 40, -1, 5), (2, 82, 1, 3), (3, 12, -1, 4), (3, 63, 1, 6)]


def obelisk(t):
    """Dark granite, lit on its left: a pale worn corner, a frame cut round each side and the signs cut within it."""
    across, up, inward, side = on_shaft(t)
    top = int((SHAFT[1] - SHAFT[0]) * 2)
    ends = min(up, top - 1 - up)
    lit = across < 0
    shade = 1 if side in (0, 2) else 0
    for where, height, edge, size in CHIPS:
        if where == side and lit == (edge < 0):
            out = abs(up - height) + inward * 1.3 + hash2(up, inward, 7) % 2
            if out < size:
                return GRANITE[0 if out < size - 2 else 1] if up < height else GRANITE[3 if out < size - 2 else 5]
    near = min(inward, ends)
    if near < CHAMFER:
        if inward < CHAMFER and hash2(up // 3, side, 3) % 7 == 0:
            return GRANITE[3]
        return GRANITE[(5 if inward == 0 else 4) if lit or ends < inward else 2 if inward == 0 else 3]
    # The step down into the frame: the upper and left lips dark, the lower and right ones catching the light
    if near == FRAME - 1:
        shadowed = lit if inward <= ends else up > top // 2
        return GRANITE[0 if shadowed else 4]
    if near == FRAME - 2:
        return GRANITE[2 + shade]
    if near < FRAME:
        return GRANITE[2 + shade - (1 if hash2(across // 2, up // 3, 11) % 6 == 0 else 0)]
    if signed(across, up, side):
        # Cut and gilded once, dull now: dark under each stroke's upper edge
        return GOLD[0] if not signed(across, up + 1, side) else GOLD[1]
    if signed(across, up + 1, side) or signed(across - 1, up, side) and not signed(across, up - 1, side):
        return GRANITE[3 + shade]
    grain = hash2(across // 2 + 40, (up + across // 2 * 3) // 3, 5 + side) % 11
    return GRANITE[1 + (1 if grain < 2 else 0)]


def sign_light(row):
    """One row of the signs as light, and nothing between them."""
    def paint(t):
        across, up, _, side = on_shaft(t)
        if (up - SIGN_FOOT) // SIGN_PITCH != row or not signed(across, up, side):
            return None
        edge = not (signed(across, up + 1, side) and signed(across - 1, up, side))
        return SUN[3 if edge else 2]
    return paint


def add_light(rig, bone, row):
    """A row's signs on all four sides, a little proud of the stone, no wider than a sign to spare the skin."""
    low, high = (SHAFT[0] + (SIGN_FOOT + row * SIGN_PITCH + up) / 2 for up in (0, 15))
    points, faces = [], []
    for nx, nz in ((0, -1), (1, 0), (0, 1), (-1, 0)):
        first = len(points)
        for y, end in ((low, -1), (low, 1), (high, 1), (high, -1)):
            # Eleven texels, the middle one's left edge at the middle of the side as one looks at it
            aside, out = 0.25 + end * 2.75, half_at(y) + 0.12
            points.append([nz * aside + nx * out, y, -nx * aside + nz * out])
        faces.append(("side", list(range(first, first + 4)), (0, 1, 0), (0, (low + high) / 2, 0)))
    rig.mesh("obelisk_signs%d" % row, bone, points, faces, sign_light(row))


def cap(t):
    """The gilded point: bright along its four edges and its foot, a darker bevel within, the shaded sides a step down."""
    aside = abs(t.px if abs(t.nz) > abs(t.nx) else t.pz)
    half = 6.4 * (OBELISK_HEIGHT - t.py) / 9
    inward, up = int((half - aside) * 2), int((t.py - (OBELISK_HEIGHT - 9)) * 2)
    shade = 0 if abs(t.nz) > abs(t.nx) else -1
    if inward < 1 or up < 1:
        return GOLD[4]
    if inward < 2 or up < 2:
        return GOLD[1]
    return GOLD[3 + shade] if hash2(int(aside * 2) // 2, up // 2, 4) % 6 else GOLD[2 + shade]


def collar(t):
    return GOLD[4 if t.ny > 0.7 or t.py > SHAFT[1] + 0.5 else 1]


def steps(t):
    """Sandstone steps, each with a lit lip, a shadow at its foot and joints here and there."""
    if t.ny > 0.7:
        return SANDSTONE[5 if (int(t.px * 2) + int(t.pz * 2)) % 9 else 4]
    aside = int((t.px if abs(t.nz) > abs(t.nx) else t.pz) * 2 + 60)
    up, tall = int((t.py - t.low) * 2), int((t.high - t.low) * 2)
    if up >= tall - 1:
        return SANDSTONE[5 if hash2(aside // 3, tall, 2) % 7 else 3]
    if up == 0:
        return SANDSTONE[0]
    if (aside + tall * 2) % 15 == 0:
        return SANDSTONE[1]
    return SANDSTONE[(3 if abs(t.nz) > abs(t.nx) else 2) + (1 if hash2(aside // 2, up // 2, 9) % 5 == 0 else 0)]


def shell(t):
    """Wing cases of dark lapis, lit from above, a seam down the middle."""
    if t.ny < -0.5:
        return SHELL[0]
    if abs(t.px) < 0.3 and t.ny > 0.2:
        return SHELL[0]
    tone = 3 if t.ny > 0.7 else 2 if t.ny > 0.2 else 1
    return SHELL[tone + 1 if t.y == 0 or t.ny > 0.7 and 0.6 < abs(t.px) < 1.25 else tone]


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
    # Only the rim of a step's top shows, so only that is skinned (a ledge needs a hair of height to have a way up)
    for n, (low, high, half, inner) in enumerate(((0, 3, 9.8, 9.1), (3, 6, 9.1, 8.5), (6, 8, 8.5, 7.9))):
        rig.loft("obelisk_step%d" % n, "Obelisk_1", [quad((0, y, 0), wide, wide) for y, wide in
                                                     ((low, half), (high, half), (high + 0.01, inner))], steps, caps=(False, False))
    rig.loft("obelisk_shaft", "Obelisk_1", [quad((0, y, 0), half, half) for y, half in zip(SHAFT, SHAFT_HALF)], obelisk,
             caps=(False, False))
    rig.loft("obelisk_collar", "Obelisk_1", [quad((0, y, 0), wide, wide) for y, wide in
                                              ((SHAFT[1] - 0.01, 5.9), (SHAFT[1], 6.8), (OBELISK_HEIGHT - 9, 6.8),
                                               (OBELISK_HEIGHT - 8.99, 6.3))], collar, caps=(False, False))
    rig.loft("obelisk_cap", "Obelisk_1", [quad((0, OBELISK_HEIGHT - 9, 0), 6.4, 6.4), quad((0, OBELISK_HEIGHT, 0), 0, 0)], cap,
             caps=(False, False))
    rig.repeat("Obelisk_1", ["Obelisk_%d" % n for n in range(2, obelisks + 1)])
    for row in range(SIGN_ROWS):
        rig.bone("Signs%d_1" % (row + 1), (0, 0, 0))
        add_light(rig, "Signs%d_1" % (row + 1), row)
        rig.repeat("Signs%d_1" % (row + 1), ["Signs%d_%d" % (row + 1, n) for n in range(2, obelisks + 1)])

    rig.bone("Scarab_1", (0, 0, 0))
    rig.box("scarab_shell", "Scarab_1", (-2.45, 0.7, -2.75), (2.45, 2.45, 3.9), shell)
    mob.box_pair(rig, "wing_case", "Scarab_1", (0.12, 2.35, -1.4), (2.1, 3.4, 3.4), shell)
    rig.box("scarab_collar", "Scarab_1", (-2.53, 1.8, -2.65), (2.53, 3.0, -1.55), horn)
    rig.box("scarab_head", "Scarab_1", (-1.5, 0.8, -4.4), (1.5, 2.3, -2.6), shell)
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
