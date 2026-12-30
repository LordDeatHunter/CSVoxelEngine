"""Builds the structure templates of the sky people's homes: OpenGLTest/assets/data/structures/sky_*.json.

The JSON files are what the game loads and may be edited by hand; this script is how they were drawn, because a hipped
roof or a round wall is a rule and not a picture. Every building stands on a floor (its groundLayer is the first layer over
it), its way in faces south, and the cells of its lowest layer are what the world builds a skystone foot under
(WorldGen/Sky/Homes). A space in a layer leaves the world alone, a dot clears it.

Run from anywhere: python -I tools/build-sky-homes.py [name ...]
"""
import json
import math
import sys
from pathlib import Path

OUT = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "data" / "structures"

N, S, W, E = "north", "south", "west", "east"
SIDES = {N: (0, -1), S: (0, 1), W: (-1, 0), E: (1, 0)}
OPPOSITE = {N: S, S: N, W: E, E: W}

FOOT = "cobbled_skystone"
BRICK = "skystone_bricks"
TILE = "skystone_tiles"
PLANK = "windcedar_planks"
CARVED = "carved_windcedar"
ROOF = "slate_roof_tiles"
POST = "windcedar_beam"
ALONG_Z = ("windcedar_beam", 1)
ALONG_X = ("windcedar_beam", 2)
PLASTER = "framed_plaster"
STUD = "framed_plaster_post"
CROSS = "framed_plaster_crossed"
RISE = ("framed_plaster_diagonal", 0)   # a brace rising to the right, seen from outside
FALL = ("framed_plaster_diagonal", 1)
SCREEN = "paper_screen"
HUNG = ("paper_lantern", 0)
STOOD = ("paper_lantern", 1)
FENCE = "windcedar_fence"
AIR = "."


class Building:
    """Cells by (x, y, z); a cell is a block name, (name, stage) or (name, facing). y counts from the floor: 0 is the first
    cell over it, -1 the floor itself."""

    def __init__(self, name, size, comment):
        self.name, self.size, self.comment = name, size, comment
        self.c = size // 2
        self.cells = {}
        self.stand = 0  # the height of its way in: the layer that stands on the ground
        self.entrance = None  # the column (x, z) its path begins at, right outside the way in
        self.foot_layer = None  # the height of the layer its foot is built under, the lowest unless told

    def put(self, x, y, z, cell):
        assert 0 <= x < self.size and 0 <= z < self.size, (self.name, x, y, z, cell)
        self.cells[x, y, z] = cell

    def at(self, x, y, z):
        return self.cells.get((x, y, z))

    def box(self, x0, x1, y0, y1, z0, z1, cell):
        for x in range(x0, x1 + 1):
            for y in range(y0, y1 + 1):
                for z in range(z0, z1 + 1):
                    self.put(x, y, z, cell)

    def ring(self, x0, x1, y0, y1, z0, z1, cell):
        """The four sides of a box, open at the top and bottom."""
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                self.put(x, y, z0, cell)
                self.put(x, y, z1, cell)
            for z in range(z0, z1 + 1):
                self.put(x0, y, z, cell)
                self.put(x1, y, z, cell)

    def plate(self, x0, x1, y, z0, z1):
        """A ring of timbers lying along the walls."""
        for z in range(z0, z1 + 1):
            self.put(x0, y, z, ALONG_Z)
            self.put(x1, y, z, ALONG_Z)
        for x in range(x0, x1 + 1):
            self.put(x, y, z0, ALONG_X)
            self.put(x, y, z1, ALONG_X)

    def posts(self, columns, y0, y1, cell=POST):
        for x, z in columns:
            for y in range(y0, y1 + 1):
                self.put(x, y, z, cell)

    def wall(self, side, line, a0, a1, y, rows):
        """Rows of a wall, top row first, each a list of cells along it from the west or north; None leaves a cell."""
        for up, row in enumerate(reversed(rows)):
            assert len(row) == a1 - a0 + 1, (self.name, side, len(row), a1 - a0 + 1)
            for a, cell in zip(range(a0, a1 + 1), row):
                if cell is None:
                    continue
                x, z = (a, line) if side in (N, S) else (line, a)
                self.put(x, y + up, z, cell)

    def door(self, x, y, z, facing):
        self.put(x, y, z, ("windcedar_door", facing))
        self.put(x, y + 1, z, ("windcedar_door_upper", facing))

    def bed(self, x, y, z, head):
        """A floor bed whose pillow lies toward head."""
        dx, dz = SIDES[head]
        self.put(x, y, z, ("sky_quilt_pillow", head))
        self.put(x - dx, y, z - dz, ("sky_quilt", head))

    def roof_row(self, x0, x1, y, z0, z1, stairs=ROOF + "_stairs", corner=ROOF + "_slab"):
        """One row of a hipped roof: stairs rising inward on the four sides, slabs on the hips."""
        for x in range(x0 + 1, x1):
            self.put(x, y, z0, (stairs, S))
            self.put(x, y, z1, (stairs, N))
        for z in range(z0 + 1, z1):
            self.put(x0, y, z, (stairs, E))
            self.put(x1, y, z, (stairs, W))
        for x in (x0, x1):
            for z in (z0, z1):
                self.put(x, y, z, corner)

    def eaves(self, x0, x1, y, z0, z1):
        """The upturned edge round a hipped roof, corners of their own."""
        for x in range(x0 + 1, x1):
            self.put(x, y, z0, ("slate_roof_eave", S))
            self.put(x, y, z1, ("slate_roof_eave", N))
        for z in range(z0 + 1, z1):
            self.put(x0, y, z, ("slate_roof_eave", E))
            self.put(x1, y, z, ("slate_roof_eave", W))
        for x, z, facing in [(x1, z1, N), (x1, z0, W), (x0, z0, S), (x0, z1, E)]:
            self.put(x, y, z, ("slate_roof_eave_corner", facing))

    def hip(self, x0, x1, y, z0, z1, rows=99, eaves=True):
        """A hipped roof whose lowest row of stairs is the given ring, its eaves one cell out and down; returns the
        rectangle and height the next row would take."""
        if eaves:
            self.eaves(x0 - 1, x1 + 1, y - 1, z0 - 1, z1 + 1)
        while rows > 0 and x1 - x0 >= 2 and z1 - z0 >= 2:
            self.roof_row(x0, x1, y, z0, z1)
            x0, x1, z0, z1, y, rows = x0 + 1, x1 - 1, z0 + 1, z1 - 1, y + 1, rows - 1
        return x0, x1, y, z0, z1

    def skirt(self, x0, x1, y, z0, z1, rows):
        """The shallow lower roof of a tiered building: half a cell up for each cell in, its eaves one cell out."""
        self.eaves(x0 - 1, x1 + 1, y - 1, z0 - 1, z1 + 1)
        for row in range(rows):
            self.ring(x0 + row, x1 - row, y + row // 2, y + row // 2, z0 + row, z1 - row, ROOF if row % 2 else ROOF + "_slab")

    def gable_x(self, x0, x1, y, z0, z1, wall0, wall1, eaves=True, fill=PLASTER):
        """A roof with its ridge along x over the rows z0..z1 (its lowest stairs); wall0 and wall1 are the gable walls."""
        if eaves:
            for x in range(x0, x1 + 1):
                self.put(x, y - 1, z0 - 1, ("slate_roof_eave", S))
                self.put(x, y - 1, z1 + 1, ("slate_roof_eave", N))
        while z1 - z0 >= 2:
            for x in range(x0, x1 + 1):
                self.put(x, y, z0, (ROOF + "_stairs", S))
                self.put(x, y, z1, (ROOF + "_stairs", N))
            for x in (wall0, wall1):
                for z in range(z0 + 1, z1):
                    self.put(x, y, z, fill)
            z0, z1, y = z0 + 1, z1 - 1, y + 1
        for x in range(x0, x1 + 1):
            for z in range(z0, z1 + 1):
                self.put(x, y, z, ROOF if z0 == z1 else (ROOF + "_slab"))
            if z0 == z1:
                self.put(x, y + 1, z0, ROOF + "_slab")
        return y

    def clear(self):
        """Air wherever a building's own columns hold nothing between its floor and its roof."""
        tops, floors = {}, {}
        for (x, y, z), cell in self.cells.items():
            tops[x, z] = max(tops.get((x, z), -99), y)
            floors[x, z] = min(floors.get((x, z), 99), y)
        for (x, z), top in tops.items():
            for y in range(min(0, floors[x, z]) if floors[x, z] < 0 else 0, top):
                self.cells.setdefault((x, y, z), AIR)

    def write(self):
        self.clear()
        low = min(y for _, y, _ in self.cells)
        high = max(y for (_, y, _), cell in self.cells.items() if cell != AIR)
        palette, keys = {}, {}
        letters = iter("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789#%&*+=~<>/|!?$@^_:;")

        def key(cell):
            if cell in (None, AIR):
                return " " if cell is None else "."
            if cell not in keys:
                keys[cell] = next(letters)
                if isinstance(cell, str):
                    palette[keys[cell]] = cell
                elif isinstance(cell[1], int):
                    palette[keys[cell]] = {"block": cell[0], "stage": cell[1]}
                else:
                    palette[keys[cell]] = {"block": cell[0], "facing": cell[1], **({"cell": list(cell[2])} if len(cell) > 2 else {})}
            return keys[cell]

        layers = [["".join(key(self.at(x, y, z)) for x in range(self.size)) for z in range(self.size)]
                  for y in range(low, high + 1)]
        lines = ["{"] + [f"  // {c}" for c in self.comment] + ["  // Drawn by tools/build-sky-homes.py."]
        lines += ['  "kind": "skyHome",', f'  "groundLayer": {self.stand - low},', f'  "foot": "{FOOT}",']
        if self.foot_layer is not None:
            lines.append(f'  "footLayer": {self.foot_layer - low},')
        if self.entrance:
            lines.append(f'  "entrance": {json.dumps(self.entrance)},')
        lines.append('  "palette": {')
        lines += [",\n".join(f'    "{k}": {json.dumps(v)}' for k, v in palette.items()), "  },", '  "layers": [']
        lines.append(",\n".join("    [\n" + ",\n".join(f'      "{row}"' for row in layer) + "\n    ]" for layer in layers))
        lines += ["  ]", "}"]
        (OUT / f"{self.name}.json").write_bytes(("\r\n".join("\n".join(lines).split("\n")) + "\r\n").encode())
        print(f"wrote {self.name}: {self.size} wide, {high - low + 1} high, {len(palette)} palette entries")


def lodge():
    """Round, one room: a plaster drum in a ring of posts under one deep tent of a roof, a smoke lantern on its top."""
    b = Building("sky_lodge", 19, ["The round lodge: one round room in a ring of posts, its roof swept up like a tent to a smoke lantern, the hearth",
                                   "right under it."])
    c = b.c
    far = lambda x, z: math.hypot(x - c, z - c)
    eave = 3

    def half_rows(d, reach=9.3, slope=0.8, sweep=0.115):
        s = max(reach - d, 0)
        return int(round(slope * s + sweep * s * s)) - 1

    def cone(x, z, base, reach, slope, sweep):
        """A column of a round roof: whole and half tiles from its neighbors' lowest top up to its own."""
        d = far(x, z)
        top = half_rows(d, reach, slope, sweep)
        if d > reach or top < 0:
            return
        low = min(half_rows(far(x + dx, z + dz), reach, slope, sweep) for dx in (-1, 0, 1) for dz in (-1, 0, 1))
        for h in range(max(low, 0) // 2, top // 2 + 1):
            b.put(x, base + h, z, ROOF if top > 2 * h else ROOF + "_slab")

    cells = [(x, z) for x in range(b.size) for z in range(b.size)]
    for x, z in cells:
        d = far(x, z)
        if d <= 8.3:
            b.put(x, -1, z, PLANK if d <= 5.3 else TILE if d <= 7.4 else BRICK)
        if d > 2.3:
            cone(x, z, eave, 9.3, 0.8, 0.115)
    # The smoke lantern: a ring of paper with a cap of its own
    for x, z in cells:
        d = far(x, z)
        if 1.5 < d <= 2.3:
            for y in range(7, 11):
                b.put(x, y, z, POST if abs(x - c) == abs(z - c) or y == 10 else SCREEN if y == 9 else PLASTER)
        cone(x, z, 11, 3.7, 1.0, 0.1)
    # The drum: a stone course, plaster and a plate, the timbers where it turns
    for x, z in cells:
        if not 5.3 < far(x, z) <= 6.4:
            continue
        corner = abs(x - c) >= 3 and abs(z - c) >= 3
        b.put(x, 0, z, POST if corner else BRICK)
        along = ALONG_X if abs(z - c) > abs(x - c) else ALONG_Z
        for y in range(1, 9):
            if b.at(x, y, z) is not None:
                break
            b.put(x, y, z, POST if corner else along if y == 3 else STUD if y == 2 else PLASTER)
    for a in (c - 2, c + 2):
        for wall in (c - 6, c + 6):
            b.put(a, 1, wall, SCREEN)
            b.put(wall, 1, a, SCREEN)
            b.put(a, 2, wall, SCREEN)
            b.put(wall, 2, a, SCREEN)
    for wall in (c - 6, c + 6):
        b.put(wall, 1, c, CROSS)
        b.put(c, 1, c - 6, CROSS)
    # Eight veranda posts on stone feet
    for x, z in [(c + i * p, c + j * q) for p, q in ((3, 7), (7, 3)) for i in (-1, 1) for j in (-1, 1)]:
        b.put(x, 0, z, BRICK + "_wall")
        for y in range(1, 9):
            if b.at(x, y, z) is not None:
                break
            b.put(x, y, z, POST)
    b.door(c, 0, c + 6, N)
    for x in (c - 1, c, c + 1):
        b.put(x, 2, c + 6, CARVED)
    for x in (c - 1, c + 1):
        b.put(x, 0, c + 6, BRICK)
        b.put(x, 1, c + 6, STUD)
    for x in (c - 2, c + 2):
        b.put(x, 2, c + 7, HUNG)
    # Inside: the hearth on stone in the middle, mats round it, beds along the back, stores by the door
    b.box(c - 1, c + 1, -1, -1, c - 1, c + 1, TILE)
    b.put(c, 0, c, "kettle_hearth")
    for dx, dz, facing in [(-2, 0, W), (-2, 1, W), (2, 0, E), (2, -1, E), (0, 2, S), (1, 2, S), (0, -2, N), (-1, -2, N)]:
        b.put(c + dx, 0, c + dz, ("straw_mat", facing))
    b.bed(c - 1, 0, c - 5, N)
    b.bed(c + 1, 0, c - 5, N)
    b.put(c, 0, c - 5, ("sky_home_chest", S))
    b.put(c - 3, 0, c - 4, "clay_urn")
    b.put(c - 4, 0, c - 3, "clay_pot")
    b.put(c + 3, 0, c - 4, ("provision_crate", S))
    b.put(c + 4, 0, c - 3, ("wooden_crate", W))
    for z in (c - 1, c + 1):
        b.put(c + 5, 1, z, ("windcedar_shelf", W))
        b.put(c - 5, 1, z, ("windcedar_shelf", E))
    b.put(c - 4, 0, c + 2, "tea_table")
    b.put(c - 3, 0, c + 3, ("straw_mat", N))
    b.put(c + 4, 0, c + 2, "low_table")
    for dx, dz in [(-3, -3), (3, -3), (-3, 3), (3, 3)]:
        y = min(y for y in range(3, 14) if b.at(c + dx, y, c + dz) is not None)
        b.put(c + dx, y - 1, c + dz, HUNG)
    b.entrance = (c, 18)
    return b


def hall():
    """Three roofs over each other, each storey smaller than the one below it; open inside up to the second."""
    b = Building("sky_hall", 25, ["The tiered hall: a wide ground floor in a ring of posts, a gallery over it and a small lantern room on top, each",
                                  "under a roof of its own. An heirloom chest stands in the gallery; another lies under the carved tile behind the hearth."])
    c = b.c
    # The podium, the way up on the south side
    b.box(c - 10, c + 10, -2, -2, c - 9, c + 9, FOOT)
    b.box(c - 10, c + 10, -1, -1, c - 9, c + 9, BRICK)
    b.box(c - 9, c + 9, -1, -1, c - 8, c + 8, TILE)
    b.box(c - 7, c + 7, -1, -1, c - 6, c + 6, PLANK)
    for x in range(c - 2, c + 3):
        b.put(x, -2, c + 10, FOOT)
        b.put(x, -1, c + 10, (BRICK + "_stairs", N))
    # Veranda: posts on stone feet, a beam over them, rails between
    columns = [(x, z) for x in (c - 9, c - 6, c - 3, c + 3, c + 6, c + 9) for z in (c - 8, c + 8)]
    columns += [(x, z) for x in (c - 9, c + 9) for z in (c - 4, c, c + 4)]
    b.ring(c - 9, c + 9, 0, 0, c - 8, c + 8, FENCE)
    b.box(c - 2, c + 2, 0, 0, c + 8, c + 8, AIR)
    b.posts(columns, 0, 0, BRICK)
    b.posts(columns, 1, 3)
    b.plate(c - 9, c + 9, 4, c - 8, c + 8)
    for x in range(c - 2, c + 3):
        b.put(x, 3, c + 8, CARVED)
    # Ground floor walls, 15 by 13
    x0, x1, z0, z1 = c - 7, c + 7, c - 6, c + 6
    b.ring(x0, x1, 0, 0, z0, z1, BRICK)
    P, T, X, G, R, F = PLASTER, STUD, CROSS, SCREEN, RISE, FALL
    side = [[P, T, P, P, T, P, T, P, T, P, P, T, P],
            [X, T, G, G, T, F, T, R, T, G, G, T, X],
            [F, T, G, G, T, R, T, F, T, G, G, T, R]]
    b.wall(W, x0, z0, z1, 1, side)
    b.wall(E, x1, z0, z1, 1, side)
    b.wall(N, z0, x0, x1, 1, [[P, T, P, P, T, P, T, P, T, P, T, P, P, T, P],
                              [X, T, G, G, T, F, T, X, T, R, T, G, G, T, X],
                              [F, T, G, G, T, R, T, X, T, F, T, G, G, T, R]])
    b.wall(S, z1, x0, x1, 1, [[P, T, P, P, T, CARVED, CARVED, CARVED, CARVED, CARVED, T, P, P, T, P],
                              [X, T, G, G, T, POST, AIR, AIR, AIR, POST, T, G, G, T, X],
                              [R, T, G, G, T, POST, AIR, AIR, AIR, POST, T, G, G, T, F]])
    b.posts([(x0, z0), (x1, z0), (x0, z1), (x1, z1)], 0, 3)
    b.plate(x0, x1, 4, z0, z1)
    for x in (c - 2, c + 2):
        b.put(x, 0, z1, POST)
    b.box(c - 1, c + 1, 0, 0, z1, z1, AIR)
    # The first roof runs shallow from past the veranda in to the gallery's walls
    b.skirt(c - 10, c + 10, 5, c - 9, c + 9, 5)
    # Gallery floor: planks round an open middle, on beams
    b.box(c - 6, c + 6, 4, 4, c - 5, c + 5, PLANK)
    b.box(c - 2, c + 2, 4, 4, c - 2, c + 2, AIR)
    for a in range(-3, 4):
        for s in (-3, 3):
            b.put(c + a, 4, c + s, ALONG_X)
            b.put(c + s, 4, c + a, ALONG_Z)
            b.put(c + a, 5, c + s, FENCE)
            b.put(c + s, 5, c + a, FENCE)
    b.posts([(c - 3, c - 3), (c + 3, c - 3), (c - 3, c + 3), (c + 3, c + 3)], 0, 11)
    # Second storey, 11 by 9, its walls standing out of the first roof
    u0, u1, v0, v1 = c - 5, c + 5, c - 4, c + 4
    b.ring(u0, u1, 5, 8, v0, v1, PLASTER)
    for y, row, short in [(9, [T, G, T, G, G, G, T, G, T], [T, G, T, G, T, G, T]), (8, [T, G, T, R, T, F, T, G, T], [T, G, T, X, T, G, T])]:
        b.wall(S, v1, u0 + 1, u1 - 1, y, [row])
        b.wall(N, v0, u0 + 1, u1 - 1, y, [row])
        b.wall(W, u0, v0 + 1, v1 - 1, y, [short])
        b.wall(E, u1, v0 + 1, v1 - 1, y, [short])
    b.posts([(u0, v0), (u1, v0), (u0, v1), (u1, v1)], 5, 9)
    b.plate(u0, u1, 10, v0, v1)
    b.skirt(u0 - 1, u1 + 1, 11, v0 - 1, v1 + 1, 3)
    # The lantern room, 7 by 5, and the top roof: hipped below, gabled above
    t0, t1, w0, w1 = c - 3, c + 3, c - 2, c + 2
    b.ring(t0, t1, 11, 12, w0, w1, PLASTER)
    for y in (13, 14):
        b.wall(S, w1, t0 + 1, t1 - 1, y, [[G, T, CARVED if y == 14 else G, T, G]])
        b.wall(N, w0, t0 + 1, t1 - 1, y, [[G, T, CARVED if y == 14 else G, T, G]])
        b.wall(W, t0, w0 + 1, w1 - 1, y, [[G, T, G]])
        b.wall(E, t1, w0 + 1, w1 - 1, y, [[G, T, G]])
    b.posts([(t0, w0), (t1, w0), (t0, w1), (t1, w1)], 11, 14)
    b.plate(t0, t1, 15, w0, w1)
    b.hip(t0 - 1, t1 + 1, 16, w0 - 1, w1 + 1, rows=1)
    top = b.gable_x(t0, t1, 17, w0, w1, t0 + 1, t1 - 1, eaves=False, fill=CARVED)
    for x in (t0, t1):
        b.put(x, top + 1, c, (ROOF + "_stairs", W if x == t0 else E))
    # Tie beams over the open middle, a lantern down from them on each
    for x in (c - 2, c + 2):
        for z in range(v0 + 1, v1):
            b.put(x, 10, z, ALONG_Z)
        b.put(x, 9, c, HUNG)
    b.put(c, 15, c, ALONG_X)
    for x in range(t0 + 1, t1):
        b.put(x, 15, c, ALONG_X)
    b.put(c, 14, c, HUNG)
    # Inside: the great hearth in the open middle, tables and mats down both sides, a stair to the gallery along the back
    b.box(c - 1, c + 1, -1, -1, c - 1, c + 1, TILE)
    b.put(c, 0, c, "kettle_hearth")
    for x in (c - 1, c + 1):
        b.put(x, 0, c, "everburning_hearth")
    for x, facing in [(c - 5, W), (c + 5, E)]:
        for z in range(c - 2, c + 3):
            b.put(x, 0, z, "tea_table" if z == c else "low_table")
            for dx in (-1, 1):
                b.put(x + dx, 0, z, ("straw_mat", facing))
    for y in range(0, 5):
        x = c + 1 + y
        b.put(x, y, c - 5, (PLANK + "_stairs", E))
        if y:
            b.put(x, y - 1, c - 5, PLANK)
        if y < 4:
            b.box(x, x, max(y + 1, 4), 5, c - 5, c - 5, AIR)
    b.put(c + 4, 0, c - 5, ("provision_crate", S))
    b.put(c + 5, 0, c - 5, ("wooden_crate", S))
    b.put(c + 6, 0, c - 5, "clay_urn")
    for x, cell in [(c - 6, ("provision_crate", S)), (c - 5, ("wooden_crate", S)), (c - 4, ("provision_crate", S)), (c - 2, ("sky_home_chest", S))]:
        b.put(x, 0, c - 5, cell)
    b.put(c - 6, 1, c - 5, "clay_pot")
    for x in (c - 3, c - 1):
        b.put(x, 1, c - 5, ("windcedar_shelf", S))
    for z in (c - 4, c + 4):
        b.put(c - 6, 1, z, ("windcedar_shelf", E))
        b.put(c + 6, 1, z, ("windcedar_shelf", W))
    for x in (c - 5, c + 5):
        b.put(x, 0, c + 5, "clay_urn")
        for z in (c - 4, c + 4):
            b.put(x, 3, z, HUNG)
    # Lanterns along the veranda
    for x in (c - 4, c + 4):
        for z in (c - 7, c + 7):
            b.put(x, 4, z, ALONG_Z)
            b.put(x, 3, z, HUNG)
    for z in (c - 2, c + 2):
        for x in (c - 8, c + 8):
            b.put(x, 4, z, ALONG_X)
            b.put(x, 3, z, HUNG)
    # The gallery: beds under its eaves on the west side, the heirloom chest at its far end
    b.bed(c - 4, 5, c - 2, N)
    b.bed(c - 4, 5, c + 1, N)
    b.put(c - 4, 5, c + 3, ("sky_heirloom_chest", E))
    b.put(c + 4, 5, c + 3, "low_table")
    b.put(c + 4, 5, c + 1, ("straw_mat", N))
    b.put(c + 4, 5, c + 2, ("straw_mat", N))
    # Under the carved tile behind the hearth
    b.put(c, -1, c - 3, "carved_skystone")
    b.put(c, -2, c - 3, ("sky_heirloom_chest", S))
    b.stand, b.entrance = -1, (c, 23)
    return b


def mill():
    """A stone and plaster tower with a windmill on its west wall, turning the quern on its upper floor; the miller's
    room leans against its south side."""
    b = Building("sky_home_mill", 17, ["The miller's home: a windmill on the tower's west wall turns the quern upstairs through a shaft, the kitchen leans",
                                       "against the south side."])
    x0, x1, z0, z1 = 5, 11, 2, 8
    P, T, X, G, R, F = PLASTER, STUD, CROSS, SCREEN, RISE, FALL
    b.box(x0, x1, -1, -1, z0, z1 + 4, BRICK)
    b.box(x0 + 1, x1 - 1, -1, -1, z0 + 1, z1 + 3, PLANK)
    b.ring(x0, x1, 0, 2, z0, z1, FOOT)
    b.posts([(x0, z0), (x1, z0), (x0, z1), (x1, z1)], 0, 2, BRICK)
    for z in (4, 6):
        b.put(x1, 1, z, G)
        b.put(x0, 1, z, G)
    b.put(8, 1, z0, G)
    # Upper floor
    b.box(x0 + 1, x1 - 1, 3, 3, z0 + 1, z1 - 1, PLANK)
    b.plate(x0, x1, 3, z0, z1)
    for side, line in [(N, z0), (S, z1)]:
        b.wall(side, line, x0, x1, 4, [[P, T, P, T, P, T, P], [X, T, G, T, G, T, X], [X, T, G, T, G, T, X], [F, T, P, T, P, T, R]])
    for side, line in [(W, x0), (E, x1)]:
        b.wall(side, line, z0, z1, 4, [[P, T, P, T, P, T, P], [R, T, G, T, G, T, F], [X, T, G, T, G, T, X], [F, T, P, T, P, T, R]])
    b.posts([(x0, z0), (x1, z0), (x0, z1), (x1, z1)], 4, 7)
    b.plate(x0, x1, 8, z0, z1)
    b.hip(x0 - 1, x1 + 1, 9, z0 - 1, z1 + 1, rows=2)
    top = b.gable_x(x0 + 1, x1 - 1, 11, z0 + 1, z1 - 1, x0 + 2, x1 - 2, eaves=False)
    for x in (x0 + 1, x1 - 1):
        b.put(x, top + 1, 5, (ROOF + "_stairs", W if x == x0 + 1 else E))
    # The machine: hub, shaft through the wall, quern on its stone
    b.put(4, 5, 5, ("windmill", E))
    b.put(5, 5, 5, ("shaft", E))
    b.put(6, 5, 5, "quern")
    b.put(6, 4, 5, BRICK)
    b.box(4, 4, 3, 7, 3, 7, AIR)
    b.put(4, 5, 5, ("windmill", E))
    b.box(x0 + 1, x1 - 1, 8, 8, 5, 5, ALONG_X)
    b.put(8, 7, 5, HUNG)
    b.put(10, 4, 3, ("provision_crate", S))
    b.put(9, 4, 3, ("provision_crate", S))
    b.put(10, 5, 3, "clay_pot")
    b.put(10, 4, 7, ("wooden_crate", W))
    b.put(10, 4, 6, ("wooden_crate", W))
    b.put(6, 4, 7, "clay_urn")
    # A ladder between the floors
    b.posts([(6, 3)], 0, 3, ("windcedar_ladder", S))
    # The kitchen against the south wall: its roof falls away from the tower
    k1 = z1 + 4
    b.ring(x0, x1, 0, 0, z1 + 1, k1, BRICK)
    b.box(x0 + 1, x1 - 1, 0, 0, z1 + 1, k1 - 1, AIR)
    b.wall(S, k1, x0, x1, 1, [[POST, CROSS, CARVED, CARVED, CARVED, CROSS, POST], [POST, G, T, AIR, T, G, POST]])
    for x in (x0, x1):
        b.put(x, 0, k1, POST)
        for z in range(z1 + 1, k1):
            b.box(x, x, 1, 2 + k1 - z, z, z, P)
        b.put(x, 1, z1 + 2, G)
        b.put(x, 2, z1 + 2, T)
        for z in range(z1 + 1, k1 + 1):
            b.put(x, 3, z, ALONG_Z)
    for i, z in enumerate(range(k1, z1, -1)):
        for x in range(x0 - 1, x1 + 2):
            b.put(x, 3 + i, z, (ROOF + "_stairs", N))
    for x in range(x0 - 1, x1 + 2):
        b.put(x, 2, k1 + 1, ("slate_roof_eave", N))
    b.door(8, 0, k1, N)
    b.box(7, 9, 0, 1, z1, z1, AIR)
    b.box(7, 9, 2, 2, z1, z1, ALONG_X)
    b.put(8, -1, k1 + 1, (BRICK + "_stairs", N))
    # Rooms: the hearth and the table in the kitchen, the bed and the chest in the tower
    b.put(6, 0, z1 + 2, "kettle_hearth")
    b.put(6, -1, z1 + 2, TILE)
    b.put(10, 0, z1 + 2, "tea_table")
    b.put(10, 0, z1 + 1, ("straw_mat", N))
    b.put(10, 0, z1 + 3, ("straw_mat", N))
    b.put(8, 2, z1 + 2, HUNG)
    b.put(8, 3, z1 + 2, ALONG_X)
    for x in (6, 7, 9, 10):
        b.put(x, 3, z1 + 2, ALONG_X)
    b.bed(10, 0, 3, N)
    b.put(9, 0, 3, ("sky_home_chest", S))
    b.put(8, 1, 3, ("windcedar_shelf", S))
    b.put(10, 0, 6, "clay_urn")
    b.put(10, 0, 7, ("provision_crate", W))
    b.put(6, 0, 6, "clay_pot")
    b.put(8, 0, 5, ("straw_mat", W))
    b.put(8, 2, 5, HUNG)
    b.stand, b.entrance = -1, (8, 14)
    return b


def potter():
    """A long house under one ridge: the west half closed to live in, the east half open on posts, with the kiln."""
    b = Building("sky_home_potter", 17, ["The potter's home: a room to live in and an open workshop under one long roof, a mud brick kiln, a potter's table",
                                         "and the last wares set out to dry."])
    x0, xm, x1, z0, z1 = 2, 8, 14, 4, 11
    P, T, X, G, R, F = PLASTER, STUD, CROSS, SCREEN, RISE, FALL
    b.box(x0, x1, -1, -1, z0, z1, BRICK)
    b.box(x0 + 1, xm - 1, -1, -1, z0 + 1, z1 - 1, PLANK)
    b.box(xm + 1, x1 - 1, -1, -1, z0 + 1, z1, TILE)
    b.ring(x0, xm, 0, 0, z0, z1, BRICK)
    b.wall(S, z1, x0, xm, 1, [[POST, X, T, CARVED, T, X, POST], [POST, G, T, AIR, T, G, POST]])
    b.wall(N, z0, x0, xm, 1, [[POST, T, G, T, G, T, POST], [POST, R, X, T, X, F, POST]])
    b.wall(W, x0, z0, z1, 1, [[POST, T, G, X, X, G, T, POST], [POST, R, G, T, T, G, F, POST]])
    b.wall(E, xm, z0, z1, 1, [[POST, P, T, P, P, T, P, POST], [POST, P, T, R, F, T, AIR, POST]])
    b.posts([(x0, z0), (x0, z1), (xm, z0), (xm, z1)], 0, 2)
    b.box(xm, xm, 0, 1, z1 - 1, z1 - 1, AIR)
    # The workshop: a stone back wall, posts in front
    b.box(xm + 1, x1, 0, 1, z0, z0, FOOT)
    b.box(xm + 1, x1, 2, 2, z0, z0, SCREEN)
    b.box(x1, x1, 0, 0, z0, z0 + 3, FOOT)
    b.posts([(x1, z0), (x1, z0 + 3), (x1, z1), (11, z1)], 0, 2)
    b.put(x1, 0, z1 - 1, FENCE)
    b.put(x1, 0, z1 - 2, FENCE)
    b.put(x1, 0, z1 - 3, FENCE)
    b.plate(x0, x1, 3, z0, z1)
    for z in range(z0, z1 + 1):
        b.put(xm, 3, z, ALONG_Z)
    b.gable_x(x0 - 1, x1 + 1, 4, z0, z1, x0, x1)
    for x in (x0, x1):
        b.box(x, x, 4, 4, z0 + 2, z1 - 2, CROSS)
        b.put(x, 5, 7, G)
        b.put(x, 5, 8, G)
    # A stove pipe of stone out through the roof behind the kiln
    b.posts([(12, z0)], 0, 9, FOOT)
    b.put(12, 10, z0, FOOT + "_wall")
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                b.put(11 + dx, dy, z0 + 1 + dz, ("mud_brick_kiln", S, (dx, dy, dz)))
    b.put(13, 0, z0 + 4, "potters_table")
    b.put(xm + 1, 1, z0 + 2, ("windcedar_shelf", E))
    b.put(xm + 1, 1, z0 + 3, ("windcedar_shelf", E))
    b.put(xm + 1, 0, z0 + 1, "clay_urn")
    b.put(xm + 2, 0, z0 + 1, "clay_pot")
    b.put(xm + 1, 0, z0 + 2, "clay_pot")
    b.put(xm + 1, 0, z0 + 3, "clay_urn")
    b.put(13, 0, z0 + 1, "clay_urn")
    b.put(12, 0, z1 - 1, "low_table")
    b.put(13, 0, z1 - 1, "low_table")
    for x in range(xm + 1, x1):
        b.put(x, 3, 8, ALONG_X)
    b.put(10, 2, 8, HUNG)
    b.put(13, 2, 8, HUNG)
    # The room
    b.door(5, 0, z1, N)
    b.put(5, -1, z1 + 1, (BRICK + "_stairs", N))
    for x in range(x0 + 1, xm):
        b.put(x, 3, 8, ALONG_X)
    b.put(5, 2, 8, HUNG)
    b.put(5, -1, 7, TILE)
    b.put(5, 0, 7, "kettle_hearth")
    b.put(4, 0, 7, ("straw_mat", W))
    b.put(6, 0, 7, ("straw_mat", E))
    b.put(5, 0, 8, ("straw_mat", N))
    b.bed(3, 0, 5, N)
    b.bed(4, 0, 5, N)
    b.put(6, 0, 5, ("sky_home_chest", S))
    b.put(7, 0, 5, ("provision_crate", S))
    b.put(5, 1, 5, ("windcedar_shelf", S))
    b.put(3, 0, 9, "tea_table")
    b.put(3, 0, 10, ("straw_mat", N))
    b.put(7, 0, 7, ("wooden_crate", W))
    b.stand, b.entrance = -1, (5, 13)
    return b


def crops(b, x0, x1, z0, z1, water, kinds):
    """A bed of wet farmland round a channel along x, a crop to each row, its growth uneven. A tea bush has its fresh tips
    up (stage 0) or is picked (1); a crop counts up to ripe at 3."""
    for x in range(x0, x1 + 1):
        for z in range(z0, z1 + 1):
            if z == water:
                b.put(x, -1, z, "water")
                b.put(x, 0, z, AIR)
                continue
            b.put(x, -1, z, ("farmland", 1))
            kind, behind = kinds[(z - z0) % len(kinds)], (x * 7 + z * 5) % 5 // 3
            b.put(x, 0, z, (kind, behind if kind == "tea_bush" else 3 - behind))


def gardener():
    """A small hipped house at the back of its own walled garden."""
    b = Building("sky_home_gardener", 17, ["The gardener's home: a small house under a hipped roof, two watered beds before it inside a low wall."])
    P, T, X, G, R, F = PLASTER, STUD, CROSS, SCREEN, RISE, FALL
    x0, x1, z0, z1 = 4, 12, 2, 7
    # The garden: gravelly paths of cobble, a low wall with a way in, two beds
    b.box(1, 15, -1, -1, 8, 15, FOOT)
    b.box(7, 9, -1, -1, 8, 15, TILE)
    b.ring(1, 15, 0, 0, 8, 15, FOOT + "_wall")
    b.box(2, 14, 0, 0, 8, 8, AIR)
    b.box(7, 9, 0, 0, 15, 15, AIR)
    for x in (6, 10):
        b.put(x, 0, 15, BRICK)
        b.put(x, 1, 15, STOOD)
    crops(b, 2, 5, 10, 14, 12, ["millet_crop", "millet_crop", "", "tea_bush", "tea_bush"])
    crops(b, 11, 14, 10, 14, 12, ["tea_bush", "wheat_crop", "", "millet_crop", "millet_crop"])
    # Beside the beds, out from under the eaves, where the sky can dry what hangs on it
    b.put(6, 0, 12, ("windcedar_drying_rack", E))
    # The house
    b.box(x0, x1, -1, -1, z0, z1, BRICK)
    b.box(x0 + 1, x1 - 1, -1, -1, z0 + 1, z1 - 1, PLANK)
    b.ring(x0, x1, 0, 0, z0, z1, BRICK)
    b.wall(S, z1, x0, x1, 1, [[POST, T, X, T, CARVED, T, X, T, POST], [POST, G, G, T, AIR, T, G, G, POST]])
    b.wall(N, z0, x0, x1, 1, [[POST, R, T, G, G, G, T, F, POST], [POST, X, T, P, X, P, T, X, POST]])
    b.wall(W, x0, z0, z1, 1, [[POST, T, X, X, T, POST], [POST, R, G, G, F, POST]])
    b.wall(E, x1, z0, z1, 1, [[POST, T, X, X, T, POST], [POST, R, G, G, F, POST]])
    b.posts([(x0, z0), (x1, z0), (x0, z1), (x1, z1)], 0, 2)
    b.plate(x0, x1, 3, z0, z1)
    # The roof reaches out over a porch along the garden side
    b.posts([(x0 - 1, z1 + 2), (8 - 2, z1 + 2), (8 + 2, z1 + 2), (x1 + 1, z1 + 2)], 0, 2)
    for x in range(x0 - 1, x1 + 2):
        b.put(x, 3, z1 + 2, ALONG_X)
    b.hip(x0 - 1, x1 + 1, 4, z0 - 1, z1 + 2, rows=2)
    b.gable_x(x0 + 1, x1 - 1, 6, z0 + 1, z1, x0 + 2, x1 - 2, eaves=False)
    b.door(8, 0, z1, N)
    b.put(5, 2, z1 + 1, HUNG)
    b.put(11, 2, z1 + 1, HUNG)
    b.put(5, 3, z1 + 1, ALONG_Z)
    b.put(11, 3, z1 + 1, ALONG_Z)
    b.put(4, 0, z1 + 1, ("provision_crate", S))
    b.put(12, 0, z1 + 1, ("wooden_crate", S))
    b.put(5, 0, z1 + 1, "clay_pot")
    # Inside
    for x in range(x0 + 1, x1):
        b.put(x, 3, 5, ALONG_X)
    b.put(8, 2, 5, HUNG)
    b.put(8, -1, 4, TILE)
    b.put(8, 0, 4, "kettle_hearth")
    b.put(7, 0, 4, ("straw_mat", W))
    b.put(9, 0, 4, ("straw_mat", E))
    b.put(8, 0, 5, ("straw_mat", N))
    b.bed(5, 0, 3, N)
    b.bed(6, 0, 3, N)
    b.put(8, 0, 3, "clay_urn")
    b.put(10, 0, 3, ("sky_home_chest", S))
    b.put(11, 0, 3, ("provision_crate", S))
    b.put(11, 1, 5, ("windcedar_shelf", W))
    b.put(11, 0, 6, "tea_table")
    b.put(10, 0, 6, ("straw_mat", N))
    b.put(5, 0, 6, "clay_pot")
    b.entrance = (8, 16)
    return b


def tea_house():
    """One open room on stone feet: paper on the two weather sides, rails on the two that look out."""
    b = Building("sky_home_tea", 15, ["The tea house: a floor raised on stone feet, paper walls on two sides and the view on the other two."])
    c, x0, x1, z0, z1 = b.c, 2, 12, 2, 12
    P, T, X, G = PLASTER, STUD, CROSS, SCREEN
    for x, z in [(x, z) for x in (x0, c, x1) for z in (z0, c, z1)] + [(x, z) for x in (x0, x1) for z in (z0, z1)]:
        b.put(x, -2, z, FOOT)
    b.box(x0 + 1, x1 - 1, -2, -2, z0 + 1, z1 - 1, FOOT)
    b.box(x0, x1, -1, -1, z0, z1, PLANK)
    b.ring(x0, x1, -1, -1, z0, z1, BRICK)
    b.ring(x0, x1, 0, 0, z0, z1, FENCE)
    b.wall(N, z0, x0, x1, 0, [[POST, G, G, T, G, G, G, T, G, G, POST], [POST, G, G, X, G, G, G, X, G, G, POST], [POST] + [BRICK] * 9 + [POST]])
    b.wall(W, x0, z0, z1, 0, [[POST, G, G, T, G, G, G, T, None, None, POST], [POST, G, G, X, G, G, G, X, None, None, POST],
                              [POST] + [BRICK] * 7 + [None, None, POST]])
    b.posts([(x, z) for x in (x0, x1) for z in (z0, z1)] + [(c - 2, z1), (c + 2, z1), (x1, c - 2), (x1, c + 2)], 0, 2)
    b.box(c - 1, c + 1, 0, 0, z1, z1, AIR)
    b.plate(x0, x1, 3, z0, z1)
    b.skirt(x0 - 1, x1 + 1, 4, z0 - 1, z1 + 1, 3)
    r0, r1 = x0 + 2, x1 - 2
    b.ring(r0, r1, 5, 6, r0, r1, SCREEN)
    b.posts([(r0, r0), (r1, r0), (r0, r1), (r1, r1), (c, r0), (c, r1), (r0, c), (r1, c)], 5, 6)
    b.plate(r0, r1, 7, r0, r1)
    b.hip(r0 - 1, r1 + 1, 8, r0 - 1, r1 + 1, rows=4)
    b.put(c, 12, c, ROOF)
    b.put(c, 13, c, ROOF + "_slab")
    for x in range(r0 + 1, r1):
        b.put(x, 7, c, ALONG_X)
    b.put(c, 6, c, HUNG)
    for x, z in [(x0 + 1, z1 - 1), (x1 - 1, z1 - 1), (x1 - 1, z0 + 1)]:
        b.put(x, 3, z, ALONG_Z)
        b.put(x, 2, z, HUNG)
    for x in range(c - 1, c + 2):
        b.put(x, -1, z1 + 1, (BRICK + "_stairs", N))
        b.put(x, -2, z1 + 1, FOOT)
    # The hearth and four tables round it
    b.put(c, -1, c, TILE)
    b.put(c, 0, c, "kettle_hearth")
    for dx, dz, way in [(-3, 0, W), (3, 0, E), (0, -3, N)]:
        b.put(c + dx, 0, c + dz, "tea_table")
        for s in (-1, 1):
            b.put(c + dx + (s if dz else 0), 0, c + dz + (s if dx else 0), ("straw_mat", way))
    for dx, dz, way in [(-1, 1, S), (1, 1, S), (0, 2, S)]:
        b.put(c + dx, 0, c + dz, ("straw_mat", way))
    b.put(x0 + 1, 0, z0 + 1, ("sky_tea_chest", S))
    b.put(x0 + 2, 0, z0 + 1, "clay_urn")
    b.put(x0 + 1, 0, z0 + 2, "clay_pot")
    b.put(x1 - 1, 0, z0 + 1, ("provision_crate", S))
    b.put(x1 - 2, 1, z0 + 1, ("windcedar_shelf", S))
    b.put(x0 + 4, 1, z0 + 1, ("windcedar_shelf", S))
    b.put(x0 + 1, 1, z0 + 5, ("windcedar_shelf", E))
    b.put(x1 - 1, 0, z1 - 1, "bronze_kettle")
    b.stand, b.entrance = -1, (c, 14)
    return b


def cliff_house():
    """Hangs off a rim, its back in the rock: down a ladder from a roofed landing, out onto a balcony over nothing."""
    b = Building("sky_cliff_house", 17, ["The cliff house: a roofed landing on the rim (north), a ladder down through the rock, a room on beams and brackets over",
                                         "the drop and a balcony on its south side. Its groundLayer is the landing's, not the room's."])
    P, T, X, G, R, F = PLASTER, STUD, CROSS, SCREEN, RISE, FALL
    c, x0, x1, z0, z1, rim = b.c, 3, 13, 5, 11, 7
    # Brackets: long beams out of the rock under the floor, a stepped strut under each
    for x in (x0, c, x1):
        for z in range(1, z1 + 3):
            b.put(x, -2, z, ALONG_Z)
        for k in range(7):
            b.put(x, -3 - k, z1 - k, POST)
            b.put(x, -4 - k, z1 - k, POST)
    for x in range(x0 - 1, x1 + 2):
        b.put(x, -2, z1 + 1, ALONG_X)
    # Room and balcony
    b.box(x0, x1, -1, -1, z0, z1, BRICK)
    b.box(x0 + 1, x1 - 1, -1, -1, z0 + 1, z1 - 1, PLANK)
    b.box(x0 - 1, x1 + 1, -1, -1, z1 + 1, z1 + 3, PLANK)
    b.ring(x0 - 1, x1 + 1, 0, 0, z1 + 1, z1 + 3, FENCE)
    b.box(x0, x1, 0, 0, z1 + 1, z1 + 2, AIR)
    b.ring(x0, x1, 0, 0, z0, z1, BRICK)
    b.wall(S, z1, x0, x1, 1, [[POST, T, X, T, CARVED, CARVED, CARVED, T, X, T, POST], [POST, G, G, T, G, AIR, G, T, G, G, POST]])
    b.wall(N, z0, x0, x1, 0, [[BRICK] * 11] * 3)
    for side, line in [(W, x0), (E, x1)]:
        b.wall(side, line, z0, z1, 1, [[POST, T, X, T, X, T, POST], [POST, R, G, G, G, F, POST]])
    b.posts([(x0, z1), (x1, z1)], 0, 2)
    b.door(c, 0, z1, N)
    b.plate(x0, x1, 3, z0, z1)
    b.gable_x(x0 - 1, x1 + 1, 4, z0, z1, x0, x1)
    b.posts([(x0 - 1, z1 + 3), (x1 + 1, z1 + 3)], 0, 1)
    for x in (x0 - 1, x1 + 1):
        b.put(x, 2, z1 + 3, STOOD)
    # The shaft up to the landing
    b.ring(c - 1, c + 1, -1, rim - 1, 1, 3, BRICK)
    b.box(c - 1, c + 1, -1, -1, 1, 4, BRICK)
    b.box(c - 1, c + 1, 0, 3, 4, 4, BRICK)
    b.box(c, c, 0, rim - 1, 2, 2, ("windcedar_ladder", S))
    b.box(c, c, 0, 1, 3, z0, AIR)
    # The landing, its roof and rails
    b.box(c - 4, c + 4, rim - 1, rim - 1, 0, 4, BRICK)
    b.box(c - 3, c + 3, rim - 1, rim - 1, 0, 3, TILE)
    b.put(c, rim - 1, 2, ("windcedar_ladder", S))
    for x in range(c - 4, c + 5):
        b.put(x, rim, 4, FENCE)
    for z in range(1, 4):
        b.put(c - 4, rim, z, FENCE)
        b.put(c + 4, rim, z, FENCE)
    b.posts([(c - 2, 1), (c + 2, 1), (c - 2, 4), (c + 2, 4)], rim, rim + 2)
    b.plate(c - 2, c + 2, rim + 3, 1, 4)
    b.eaves(c - 3, c + 3, rim + 3, 0, 5)
    b.gable_x(c - 2, c + 2, rim + 4, 1, 4, c - 2, c + 2, eaves=False, fill=CARVED)
    b.put(c + 1, rim + 2, 3, HUNG)
    b.put(c + 1, rim + 3, 3, ALONG_X)
    # Inside
    for x in range(x0 + 1, x1):
        b.put(x, 3, 8, ALONG_X)
    b.put(c - 3, 2, 8, HUNG)
    b.put(c + 3, 2, 8, HUNG)
    b.put(c + 2, -1, 8, TILE)
    b.put(c + 2, 0, 8, "kettle_hearth")
    b.put(c + 1, 0, 8, ("straw_mat", W))
    b.put(c + 3, 0, 8, ("straw_mat", E))
    b.put(c + 2, 0, 9, ("straw_mat", N))
    b.bed(x0 + 1, 0, 6, N)
    b.bed(x0 + 2, 0, 6, N)
    b.put(x0 + 3, 0, 6, ("sky_heirloom_chest", S))
    b.put(x1 - 1, 0, 6, ("provision_crate", S))
    b.put(x1 - 2, 0, 6, ("wooden_crate", S))
    b.put(x1 - 3, 1, 6, ("windcedar_shelf", S))
    b.put(x0 + 1, 0, 10, "tea_table")
    b.put(x0 + 2, 0, 10, ("straw_mat", N))
    b.put(x1 - 1, 0, 10, "clay_urn")
    b.put(x1 - 1, 1, 8, ("windcedar_shelf", W))
    b.stand, b.foot_layer = rim, rim - 1
    return b


def pavilion():
    """Four posts, a bell and a double roof on a stepped base; something lies under the middle stone."""
    b = Building("sky_pavilion", 13, ["The bell pavilion: a bronze bell between four posts under a double roof, a carved stone below it that is not only a stone."])
    c = b.c
    b.box(c - 4, c + 4, -2, -2, c - 4, c + 4, BRICK)
    b.box(c - 3, c + 3, -1, -1, c - 3, c + 3, TILE)
    b.ring(c - 3, c + 3, -1, -1, c - 3, c + 3, BRICK)
    for a in (-1, 0, 1):
        for s, way_x, way_z in [(-4, E, S), (4, W, N)]:
            b.put(c + a, -1, c + s, (BRICK + "_stairs", way_z))
            b.put(c + s, -1, c + a, (BRICK + "_stairs", way_x))
            b.put(c + a, -2, c + s + s // 4, (BRICK + "_stairs", way_z))
            b.put(c + s + s // 4, -2, c + a, (BRICK + "_stairs", way_x))
    corners = [(c + i, c + j) for i in (-2, 2) for j in (-2, 2)]
    b.posts(corners, 0, 0, BRICK)
    b.posts(corners, 1, 3)
    b.plate(c - 2, c + 2, 4, c - 2, c + 2)
    for z in (c - 2, c + 2):
        b.put(c, 3, z, CARVED)
    for x in (c - 2, c + 2):
        b.put(x, 3, c, CARVED)
    for x in range(c - 1, c + 2):
        b.put(x, 4, c, ALONG_X)
    b.put(c, 3, c, "bronze_bell")
    b.skirt(c - 3, c + 3, 5, c - 3, c + 3, 2)
    b.ring(c - 1, c + 1, 5, 7, c - 1, c + 1, SCREEN)
    b.posts([(c + i, c + j) for i in (-1, 1) for j in (-1, 1)], 5, 7)
    b.box(c, c, 5, 7, c, c, AIR)
    b.hip(c - 2, c + 2, 8, c - 2, c + 2)
    b.put(c, 10, c, ROOF)
    b.put(c, 11, c, BRICK + "_wall")
    for x, z in [(c - 3, c - 3), (c + 3, c - 3), (c - 3, c + 3), (c + 3, c + 3)]:
        b.put(x, 0, z, STOOD)
    b.put(c, -1, c, "carved_skystone")
    b.put(c, -2, c, ("sky_heirloom_chest", S))
    b.stand, b.entrance = -2, (c, 12)
    return b


def gate():
    """Two posts, two beams and a narrow roof over the path, a rail to each side."""
    b = Building("sky_gate", 11, ["The gate: two heavy posts, two beams across them and a narrow roof over the path."])
    c = b.c
    b.box(c - 1, c + 1, -1, -1, c - 2, c + 2, TILE)
    b.box(c - 4, c - 2, -1, -1, c - 1, c + 1, FOOT)
    b.box(c + 2, c + 4, -1, -1, c - 1, c + 1, FOOT)
    for s in (-1, 1):
        x = c + 2 * s
        b.put(x, 0, c, BRICK)
        b.posts([(x, c)], 1, 5)
        for z in (c - 1, c + 1):
            b.put(x, 0, z, FOOT + "_wall")
        b.put(x + s, 0, c, FENCE)
        b.put(x + 2 * s, 0, c, BRICK + "_wall")
        b.put(x + 2 * s, 1, c, STOOD)
        b.put(c + s, 3, c, HUNG)
    for x in range(c - 3, c + 4):
        b.put(x, 4, c, ALONG_X)
    b.put(c, 5, c, CARVED)
    for x in (c - 1, c + 1):
        b.put(x, 5, c, PLASTER)
    for x in range(c - 4, c + 5):
        b.put(x, 6, c, ALONG_X)
        b.put(x, 6, c - 1, ("slate_roof_eave", S))
        b.put(x, 6, c + 1, ("slate_roof_eave", N))
        b.put(x, 7, c, ROOF + "_slab")
    b.put(c - 4, 7, c, (ROOF + "_stairs", W))
    b.put(c + 4, 7, c, (ROOF + "_stairs", E))
    b.entrance = (c, 8)
    return b


def garden():
    """A bed for a hamlet: two rows of each crop round a channel, a rail about it."""
    b = Building("sky_garden", 9, ["A hamlet's growing bed: crops to both sides of a channel inside a rail."])
    b.box(0, 8, -1, -1, 0, 8, FOOT)
    b.ring(0, 8, 0, 0, 0, 8, FENCE)
    b.box(3, 5, 0, 0, 8, 8, AIR)
    for x, z in [(0, 0), (8, 0), (0, 8), (8, 8), (2, 8), (6, 8)]:
        b.put(x, 0, z, BRICK + "_wall")
    b.put(2, 1, 8, STOOD)
    crops(b, 1, 7, 1, 6, 4, ["tea_bush", "millet_crop", "millet_crop", "", "barley_crop", "millet_crop"])
    b.put(1, 0, 7, ("windcedar_drying_rack", S))
    b.entrance = (4, 9)
    return b


def yard():
    """The middle of a hamlet's yard: a hearth that still burns, a bench to each side of it, a lantern at each corner."""
    b = Building("sky_yard", 7, ["The middle of a hamlet's yard: a fire in the open, a bench to each side, lanterns at the corners."])
    c = b.c
    b.box(0, 6, -1, -1, 0, 6, TILE)
    b.ring(1, 5, -1, -1, 1, 5, BRICK)
    for x, z in [(0, 0), (6, 0), (0, 6), (6, 6)]:
        del b.cells[x, -1, z]
    b.box(c - 1, c + 1, -1, -1, c - 1, c + 1, "carved_skystone")
    b.put(c, 0, c, "everburning_hearth")
    for a in (-1, 0, 1):
        for x, z in [(c + a, 1), (c + a, 5), (1, c + a), (5, c + a)]:
            b.put(x, 0, z, PLANK + "_slab")
    for x, z in [(1, 1), (5, 1), (1, 5), (5, 5)]:
        b.put(x, 0, z, BRICK + "_wall")
        b.put(x, 1, z, STOOD)
    return b


def lantern():
    b = Building("sky_lantern", 1, ["A lantern on a stone post, along a hamlet's paths."])
    b.put(0, -1, 0, BRICK)
    b.put(0, 0, 0, BRICK + "_wall")
    b.put(0, 1, 0, FENCE)
    b.put(0, 2, 0, STOOD)
    return b


BUILDINGS = [lodge, hall, mill, potter, gardener, tea_house, cliff_house, pavilion, gate, garden, yard, lantern]

if __name__ == "__main__":
    for make in BUILDINGS:
        building = make()
        if len(sys.argv) < 2 or building.name in sys.argv[1:]:
            building.write()
