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


iron = ramp("151924 252b37 363e49 4b5661 66737b 899799 bbc5bd e1e3d6")
brass = ramp("381f22 63312a 924632 bd6437 de8949 fab764 ffe69c")
hide = ramp("271721 48212a 6b302d 944336 bb623b e18b51 f6bd75")
cloth = ramp("5f4031 896446 a9835a caa676 e4c896 f5e5bb fff9dc")
water = ramp("193746 245467 357789 50a7ab 85d5ca c4f1d8")


def leather(x, y):
    fold = (5, 4, 3, 3, 2, 2, 1, 0)[y % 8]
    fleck = noise(x // 2, y // 3, 1)
    return hide[max(0, fold + (fleck < 30) - (fleck > 215))]


def valve(x, y):
    u, v = abs(x - 15.5), abs(y - 15.5)
    r = max(u, v, (u + v) * 0.72)
    if r < 6:
        return iron[0 if x % 4 < 3 else 3]
    if r < 9:
        return brass[2 + (x + y < 31) * 2 + (r < 8)]
    if r < 11:
        return hide[0]
    if r < 12 and (x + y) % 4 < 2:
        return cloth[4]
    return leather(x, y // 8 + 2)


def gear(x, y):
    u, v = x - 15.5, y - 15.5
    r = math.hypot(u, v)
    a = math.atan2(v, u)
    if r < 3:
        return iron[1 if r < 2 else 4]
    if r < 5 or 9 <= r < 12 or (r < 15 and math.cos(12 * a) > 0) or (r < 9 and abs(math.sin(3 * a)) < 0.35):
        return brass[3 + (x + y < 31) + (int(r) in (4, 10, 12)) - (int(r) in (9, 14))]
    return iron[0 if r < 14 else 2]


def sail(x, y):
    if x in (0, 31) or y in (0, 31):
        return cloth[2]
    if x in (2, 29) and y % 4 < 2:
        return cloth[1]
    if y in (5, 6, 9):
        return hide[3 if y == 6 else 4]
    shade = 4 + (noise(x // 3, y // 9, 3) > 128)
    return cloth[shade + (noise(x, y, 7) > 233) - (x % 8 == 0)]


def steel(x, y):
    a = (x - y // 2) % 32
    return iron[4 + (a < 12) + (a < 5) + (noise(x // 2, y // 3, 5) > 205)]


def wash(x, y):
    ripple = noise((x + y // 3) // 6, y // 2, 7)
    return water[1 + (ripple > 55) + (ripple > 144) + (ripple > 220) + (ripple > 242 and y % 2 == 0)]


TILES = (("bellows_side", leather), ("bellows_top", valve), ("machine_gear", gear),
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
