"""Placeholder saddle icon: items/saddle.png, 32x32, a leather saddle from its side (pommel left, cantle right) on a red-brown
cloth, with a bronze buckle and a bronze stirrup. The leather is the leather armor icons' ramp, the cloth and metal those of
the saddles on the models (generate-saddle-art.py); light from the top left, no blends.

Drawn as a grid, one letter a texel. Deterministic. Run from the repo root: python tools/generate-saddle-icon.py (--check
compares). Replace with hand-drawn art, then delete this script (USER_TODO.md).
"""
import io
import sys
from pathlib import Path

from PIL import Image

TARGET = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "items" / "saddle.png"

# 0-7 leather, a-e cloth, x-z its hem, p-t bronze; each dark to light
INK = dict(zip("01234567abcdexyzpqrst", (
    "291c1a 301c19 49291f 633626 80492e 995f3c b07a4e c99565 "
    "3b1119 5e1b20 842b27 aa432f cb6640 "
    "9a6a2c dba650 f3d58e "
    "4b2a0f 7f541e b37b2f d9a550 ffe0a0").split()))

GRID = """
................................
................................
....0000................0000....
...077650.............0077750...
...0765430..........007766540...
...0554320........00776655430...
....003200......0077665544320...
....06540.....007766554443320...
....076540000077665554443320....
....076554777766555444433220....
...006555666655555444433320.....
..06506555555555444443332020....
..0654065555555444443332023320..
..0655406666666666666602333320..
..0544420000000000000022222220..
...00000765554444443320000000...
..acddc0765554444443330cbbcbba..
..addcc0765554444443330cbbcbba..
..addcc0765554444443330cbbcbba..
..addcc0765554pttsq4330cbbcbba..
..addcc0765554s00rq4330cbbcbba..
..acbbb0665554s65rq3320bbabbaa..
..axzyx0065554pttsq3320yxzyxya..
..acbbba006555065033200bbabbaa..
...aaaaa.00000065000000aaaaaaa..
..............0650..............
.............0ptsq0.............
.............ptsssrq............
............pts...rqp...........
............pt.....rp...........
............psttsssrp...........
.............ppppppp............
"""


def main():
    rows = GRID.strip("\n").split("\n")
    assert len(rows) == 32 and all(len(row) == 32 for row in rows), [(n, len(r)) for n, r in enumerate(rows) if len(r) != 32]
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    for y, row in enumerate(rows):
        for x, c in enumerate(row):
            if c != ".":
                img.putpixel((x, y), tuple(bytes.fromhex(INK[c])) + (255,))
    png = io.BytesIO()
    img.save(png, "PNG")
    if "--check" in sys.argv:
        same = TARGET.exists() and TARGET.read_bytes() == png.getvalue()
        print("%s: %s" % (TARGET.name, "ok" if same else "differs"))
        return 0 if same else 1
    TARGET.write_bytes(png.getvalue())
    print("%s: %d colors" % (TARGET.name, len([c for _, c in img.getcolors() if c[3]])))
    return 0


if __name__ == "__main__":
    sys.exit(main())
