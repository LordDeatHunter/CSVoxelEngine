"""Native 32px station materials. Run with --check to verify the committed tiles."""
import os
import struct
import sys
import zlib

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BLOCK_DIR = os.path.join(ROOT, "OpenGLTest", "assets", "textures", "blocks")
SIZE = 32


def png_bytes(width, height, texel):
    """Minimal RGBA8 PNG: IHDR, one IDAT (filter 0 on every row, zlib level 9), IEND."""

    def chunk(tag, data):
        body = tag + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    rows = []
    for y in range(height):
        row = bytearray()
        for x in range(width):
            row += bytes(texel(x, y))
        rows.append(b"\x00" + bytes(row))
    png = b"\x89PNG\r\n\x1a\n"
    png += chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(b"".join(rows), 9))
    png += chunk(b"IEND", b"")
    return png


def noise(x, y, salt):
    """An integer hash of a texel, 0..255, the same on every run."""
    h = (x * 374761393 + y * 668265263 + salt * 1274126177) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1103515245) & 0xFFFFFFFF
    return (h ^ (h >> 16)) & 0xFF


def ramp(colors):
    return tuple(tuple(bytes.fromhex(color)) for color in colors.split())


# Cooler plate steel and worn brass follow the pipe fittings.
IRON = ramp("343a45 414956 505a67 606b78 737e8b 8994a1 a4adb6")
BRASS = ramp("604531 745539 866445 997650 ac8a5f bf9f73 d4b989")
ENAMEL = ramp("89715a ac9471 c7b18d e0cda6")
CLAY = ramp("573a31 714b3c 875948 9d6d56 b28267 c79978 dcaf8a")
SOOT = ramp("201d20 30292a 423633 52453c 665448")
WOOD = ramp("583e27 694c30 7b5b39 8b6840 9e794c ac8656 b8915e")


def wear(x, y):
    # Cluster chips along a surface, keeping broad areas of the base color.
    mark = noise(x // 3, (y + x // 6) // 2, 6)
    return (mark > 207) - (mark < 46) if noise(x, y, 2) > 32 else 0


def masonry(colors, height, width):
    def sample(x, y):
        row = y // height
        u = (x + row * (width // 2)) % SIZE
        a, b = u % width, y % height
        shade = 3 + (noise(u // width, row, 7) % 3 - 1)
        if b == height - 1 or a == width - 1:
            return colors[0]
        if b == 0 or a == 0:
            shade += 1
        elif b == height - 2 or a == width - 2:
            shade -= 1
        return colors[max(1, min(len(colors) - 1, shade + wear(x, y)))]
    return sample


def plaster(x, y):
    # Sun-dried slip with branching shrinkage cracks and trowel marks.
    u = (x - y // 4) % SIZE
    if y < 13 and (u == 6 + (y // 5) or (6 <= y <= 10 and u == 13 - y)):
        return CLAY[2]
    if y > 24 and x == 24 - (y // 3) % 3:
        return CLAY[3]
    return CLAY[4 + wear(x, y) + (noise(u // 7, y // 4, 9) > 195)]


def rivet(x, y):
    return ((1, 2, 1, 0), (2, 6, 5, 0), (1, 4, 3, 0), (0, 0, 0, 0))[y][x]


def iron_band(x, y):
    u, v = x % 16, y % 8
    if 6 <= u < 10 and 2 <= v < 6:
        return IRON[rivet(u - 6, v - 2)]
    # Short reflections roll over the shoulder and stop at the fastener.
    shoulder = (x + (y % 8) // 2) % 16
    shade = (2, 4, 5, 4, 3, 2, 1, 0)[v]
    if 1 <= v <= 4:
        shade -= 5 <= shoulder <= 10 or shoulder == 14
        shade += v == 1 and shoulder in (2, 3, 12)
    return IRON[shade]


def brass_band(x, y):
    # The narrowest flywheel and strap faces expose only the middle rows.
    u, v = x % 16, y % 8
    if 6 <= u <= 9 and 2 <= v <= 5:
        return BRASS[int(("2332", "3651", "2431", "1110")[v - 2][u - 6])]
    shoulder = (x + y // 2) % 16
    shade = (3, 4, 4, 3, 3, 2, 1, 0)[v]
    if 1 <= v <= 4:
        shade += (shoulder in (1, 2, 5, 6)) - (9 <= shoulder <= 12)
    return BRASS[shade]


def plate(x, y):
    # A folded lip and flush fasteners frame broad, staggered reflections.
    a, b = min(x, 31 - x), min(y, 31 - y)
    if 2 <= a <= 5 and 2 <= b <= 5:
        return IRON[rivet((x - 2) % 24, (y - 2) % 24)]
    if min(a, b) == 0:
        return IRON[0]
    if min(a, b) == 1:
        return IRON[4 if x == 1 or y == 1 else 1]
    if b == 2 or a == 2:
        return IRON[3 if x == 2 or y == 2 else 1]
    sweep = (x + y // 2 + (y // 4) % 2) % 32
    shade = 2 + (sweep < 15) + (4 <= sweep <= 7 or sweep == 11)
    if 5 <= b <= 8 and sweep in (5, 6, 7):
        shade += 1
    if min(a, b) <= 4 or y >= 26:
        shade -= 1
    return IRON[shade]


def beam(x, y):
    grain = noise(x // 2, (y + x // 3) // 8, 11)
    return WOOD[3 + (grain > 170) - (grain < 80) + (noise(x // 5, y // 14, 5) > 175)]


def frame(x, y):
    if y < 8 or y >= 24:
        return iron_band(x, y)
    return WOOD[0] if x % 8 == 7 else beam(x, y)


def dial(u, v, size, depth):
    # Recess the dial under the bezel. Preserve the needle on the eight-texel crop.
    if abs(u) < 1 and abs(v) < 1:
        return IRON[1]
    if u > 0 and abs(u + v) < 1 and depth > 0:
        return IRON[0]
    if size >= 10 and 1 <= depth < 2 and (u == 0.5 or v == 0.5 or u == v):
        return BRASS[1]
    return ENAMEL[1 if depth < 1 else 2 if v < 0 else 3]


def fitting(x, y, gauge):
    # Atlas crops are in native texels. The 16px tuyere shares the 20px inlet.
    dials = ((0, 0, 16), (18, 2, 10), (20, 16, 8))
    sockets = ((0, 0, 20), (20, 0, 12), (20, 12, 10), (0, 20, 8), (8, 20, 6))
    for left, top, size in dials if gauge else sockets:
        if not (left <= x < left + size and top <= y < top + size):
            continue
        u = x - left + 0.5 - size / 2
        v = y - top + 0.5 - size / 2
        radius = max(abs(u), abs(v), (abs(u) + abs(v)) * 0.72)
        depth = min(size / 2, 8) - radius
        if depth < 0:
            return IRON[2]
        lit = u + v < 0
        if depth < 1:
            return BRASS[5 if lit else 2]
        if size >= 12:
            if depth < 2:
                return BRASS[3 if lit else 1]
            depth -= 1
        if gauge:
            return dial(u, v, size, depth - 1)
        # A shadow under the rim, a reflected lower wall and a dark bore.
        if depth < 2:
            return IRON[1 if lit else 4]
        if depth < 3 and size >= 10:
            return IRON[0 if lit else 2]
        return IRON[0 if v < 1 or size < 10 else 1]
    return IRON[2]


def opaque(sample):
    return lambda: lambda x, y: sample(x, y) + (255,)


TILES = (
    ("bloomery_bricks", opaque(masonry(ramp("51342d 693f32 7d4c3b 915d46 a97155 bf8969"), 8, 16))),
    ("alloy_bricks", opaque(masonry(ramp("4c3a30 644b3a 7d6048 967457 ad8a66 c5a77e"), 8, 16))),
    ("kiln_soot", opaque(masonry(SOOT, 8, 16))),
    ("kiln_daub", opaque(plaster)),
    ("kiln_earth", opaque(masonry(CLAY[:5], 8, 16))),
    ("kiln_firebrick", opaque(masonry(CLAY, 8, 16))),
    ("bloomery_band", opaque(iron_band)),
    ("alloy_band", opaque(brass_band)),
    ("boiler_plating", opaque(plate)),
    ("mill_beam", opaque(beam)),
    ("stamp_mill_frame", opaque(frame)),
    ("boiler_gauge", opaque(lambda x, y: fitting(x, y, True))),
    ("bloomery_tuyere", opaque(lambda x, y: fitting(x, y, False))),
)


def main():
    check = "--check" in sys.argv[1:]
    differs = False
    for name, make in TILES:
        data = png_bytes(SIZE, SIZE, make())
        path = os.path.join(BLOCK_DIR, name + ".png")
        if check:
            with open(path, "rb") as f:
                same = f.read() == data
            if not same:
                print("differs: " + path)
                differs = True
            continue
        with open(path, "wb") as f:
            f.write(data)
        print("wrote " + path)
    sys.exit(1 if differs else 0)


if __name__ == "__main__":
    main()
