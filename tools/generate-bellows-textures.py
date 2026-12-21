"""Generate the 32px bellows and machine materials. Run with --check to verify the committed tiles."""
import math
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
    return tuple(bytes.fromhex(c) + b"\xff" for c in colors.split())


iron = ramp("343a45 414956 505a67 606b78 737e8b 8994a1 a4adb6")
brass = ramp("604531 745539 866445 997650 ac8a5f bf9f73 d4b989")
hide = ramp("422f2b 573b32 6c493e 805748 966854 ac7e64 c59978")
sail_trim = ramp("865342 9a624b")
cloth = ramp("685040 826a52 9f8465 b69d7d cab696 dfceaf efe4ca")
water = ramp("263e45 365761 4c747a 699397 94b7b1 bcd5c8")


def leather(x, y):
    # Raised folds sample rows 0..2, their recessed returns sample rows 4..5.
    u = min(x, 31 - x)
    fold = (4, 4, 3, 2, 1, 0, 1, 2)[y % 8]
    if u in (3, 4) and y % 8 < 3:
        return hide[2 if u == 3 else 5]
    worn = (x + y // 2) % 13
    return hide[max(0, fold + (worn < 3) - (worn in (7, 8)))]


def valve(x, y):
    u, v = x - 15.5, y - 15.5
    r = max(abs(u), abs(v), (abs(u) + abs(v)) * 0.72)
    if r < 6:
        # Recessed intake slots with the lit edge on the same side.
        return iron[(0, 1, 4, 2)[x % 4] if v > -4 else 0]
    if r < 7:
        return brass[1 if u + v < 0 else 4]
    if r < 9:
        if min(abs(u), abs(v)) == 0.5 and 7 < r < 8:
            return iron[2]
        return brass[5 if u + v < 0 else 3]
    if r < 10:
        return hide[1]
    if 11 < r < 12 and (x + y) % 4 < 2:
        return hide[6]
    patch = noise(x // 4, (y + x // 4) // 3, 1)
    return hide[3 + (patch > 200) - (patch < 70) - (r > 14)]


# Each quadrant is drawn at the actual pinion size so even a cropped face
# keeps the rim attached to its teeth. Mirror the shape, then light it once.
QUADRANTS = {
    11: ("....tt", ".tt.tt", "..rrrr", "..r..r", "ttr.hh", "ttrrho"),
    12: ("....tt", ".tt.tt", ".trrrr", "..rr.r", "ttr.hh", "ttrrho"),
    13: (".....tt", ".tt..tt", ".trrrrr", "..rr..r", "..r..hh", "ttr.hhh", "ttrrhoo"),
    14: (".....tt", ".tt..tt", ".trrrrr", "..rr..r", "..r..hh", "ttr.hhh", "ttrrrho"),
}


def pinion(x, y, size):
    u, v = min(x, size - 1 - x), min(y, size - 1 - y)
    region = QUADRANTS[size][v][u]
    lit = x + y < size
    if region == ".":
        return iron[2 if min(u, v) <= 1 else 0]
    if region == "o":
        return iron[1]
    if region == "h":
        return iron[5 if lit else 3]
    return brass[(5 if region == "t" else 4) if lit else (3 if region == "t" else 2)]


def gear(x, y):
    # The gearbox has room for a full 25-texel wheel with six spokes.
    u, v = x - 12, y - 12
    r = math.hypot(u, v)
    angle = math.atan2(v, u)
    lit = u + v < 0
    if r < 3:
        if r < 1.5:
            return iron[1]
        return iron[5 if lit else 3]
    if r > 12.5 or r > 10 and math.cos(12 * angle) < 0:
        return iron[2]
    if r > 10:
        return brass[5 if lit else 3]
    if r >= 8 or r < 4.5 or abs(math.sin(3 * angle)) * r < 1.55:
        return brass[4 if lit else 2]
    return iron[0 if lit else 1]


def pinions(x, y):
    for left, top, size in ((0, 0, 14), (16, 0, 13), (0, 16, 12), (16, 16, 11)):
        if left <= x < left + size and top <= y < top + size:
            return pinion(x - left, y - top, size)
    return iron[1]


def sail(x, y):
    x %= 16  # An eight-unit sail is sixteen texels wide.
    if x in (0, 15) or y in (0, 31):
        return cloth[2]
    if x in (2, 13) and y % 4 < 2:
        return cloth[1]
    if y in (5, 6, 9):
        return sail_trim[0 if y == 6 else 1]
    shade = 4 + (noise(x // 3, y // 9, 3) > 128)
    return cloth[shade + (noise(x, y, 7) > 233) - (x % 8 == 0)]


def steel(x, y):
    # Polished cutting edges and piston faces share a stepped reflection.
    sweep = (x - y // 2 + (y // 3) % 2) % 16
    shade = (3, 4, 5, 5, 4, 4, 3, 3, 3, 2, 2, 2, 2, 3, 3, 3)[sweep]
    if sweep in (2, 3) and y % 11 in (1, 2, 6):
        shade += 1
    return iron[shade]


def wash(x, y):
    ripple = noise((x + y // 3) // 6, y // 2, 7)
    return water[1 + (ripple > 55) + (ripple > 144) + (ripple > 220) + (ripple > 242 and y % 2 == 0)]


TILES = (("bellows_side", leather), ("bellows_top", valve), ("machine_gear", gear),
         ("machine_pinions", pinions),
         ("windmill_canvas", sail), ("mill_steel", steel), ("washer_bath", wash))


def main():
    check = "--check" in sys.argv[1:]
    differs = False
    for name, make in TILES:
        data = png_bytes(SIZE, SIZE, make)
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
