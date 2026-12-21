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


IRON = ramp("242931 323943 424b56 535e69 697681 86929a a6b0af")
COPPER = ramp("54392e 704a35 895e41 a17452 b98d64 cfa879 e2c798")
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


def strap(colors):
    def sample(x, y):
        u, v = x % 16, y % 8
        if 6 <= u < 10 and 2 <= v < 6:
            return colors[rivet(u - 6, v - 2)]
        return colors[max(0, (5, 4, 3, 3, 3, 2, 1, 0)[v] + wear(x, y))]
    return sample


def plate(x, y):
    a, b = min(x, 31 - x), min(y, 31 - y)
    if 2 <= a <= 5 and 2 <= b <= 5:
        return IRON[rivet((x - 2) % 24, (y - 2) % 24)]
    if min(a, b) == 0:
        return IRON[0]
    if min(a, b) == 1:
        return IRON[5 if x == 1 or y == 1 else 2]
    return IRON[3 + wear(x, y) + (x + y < 15) - (x + y > 46)]


def beam(x, y):
    grain = noise(x // 2, (y + x // 3) // 8, 11)
    return WOOD[3 + (grain > 170) - (grain < 80) + (noise(x // 5, y // 14, 5) > 175)]


def frame(x, y):
    if y < 8 or y >= 24:
        return iron_band(x, y)
    return WOOD[0] if x % 8 == 7 else beam(x, y)


def fitting(x, y, gauge):
    # Each entry is a crop in texels (left, top, diameter), not a scaled copy.
    # The 16px tuyere shares the 20px inlet's bezel. Smaller sockets get their own rings.
    dials = ((0, 0, 16), (18, 2, 10), (20, 16, 8))
    sockets = ((0, 0, 20), (20, 0, 12), (20, 12, 10), (0, 20, 8), (8, 20, 6))
    for left, top, size in dials if gauge else sockets:
        if not (left <= x < left + size and top <= y < top + size):
            continue
        u = x - left + 0.5 - size / 2
        v = y - top + 0.5 - size / 2
        radius = max(abs(u), abs(v), (abs(u) + abs(v)) * 0.72)
        rim = 8 if size == 20 else size / 2
        if radius > rim:
            return IRON[2]
        if radius > rim - (2 if size >= 12 else 1):
            return COPPER[5 if u + v < 0 else 3]
        if not gauge:
            return IRON[1 if radius > rim - 3 else 0]
        if max(abs(u), abs(v)) < 1 or (u > 0 and abs(u + v) < 1):
            return IRON[0]
        if size >= 12 and radius >= rim - 3 and (u == 0.5 or v == 0.5):
            return IRON[3]
        return COPPER[6]
    return IRON[2]


iron_band = strap(IRON)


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
    ("alloy_band", opaque(strap(COPPER))),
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
