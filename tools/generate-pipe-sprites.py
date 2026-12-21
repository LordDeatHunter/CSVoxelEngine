"""Native 32x32 pipe tiles. PipeShape samples the central twelve rows and columns as a cross."""
import os

from PIL import Image

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures", "blocks")

def ramp(values):
    return [tuple(bytes.fromhex(value)) + (255,) for value in values.split()]


# Blue-gray iron, worn brass and dark glass. The two pipes share the same iron ferrules.
IRON = ramp("343a45 414956 505a67 606b78 737e8b 8994a1 a4adb6")
BRASS = ramp("604531 745539 866445 997650 ac8a5f bf9f73 d4b989")
GLASS = ramp("28454c 345963 406d77 50828b 659b9e 82b4b0 a7ccc1")

# Each row is a slice of the round tube from its joint to its socket. The broken
# reflection crosses the bright shoulder and dies in the shadow under the collar.
BARREL = (
    "1121111100",
    "3333233221",
    "4444344332",
    "4555445543",
    "5544544443",
    "4443443332",
    "3333332321",
    "3323222221",
    "2222221110",
    "2111211110",
    "1111111100",
    "0000100000",
)
SLEEVE = (
    "111233332111",
    "234455554322",
    "123344443221",
    "011122221110",
)

# The dots in the octagonal iron socket expose the brass cap or sight glass.
SOCKET = (
    "112344443211",
    "134555544321",
    "246432222431",
    "3541....1232",
    "342......132",
    "342......132",
    "342......132",
    "342......132",
    "2431....1221",
    "124333333421",
    "112222222211",
    "001111111100",
)
CAP = ("..3432..", ".345432.", ".453322.", ".332221.", ".322121.", "..2111..")
PORT = ("..2221..", ".354221.", ".432111.", ".222221.", ".344332.", "..4432..")


def tile(fluid):
    pipe = IRON if fluid else BRASS
    center = GLASS if fluid else BRASS
    face = PORT if fluid else CAP

    def joint(x, y):
        mark = SOCKET[y][x]
        if mark == ".":
            return center[int(face[y - 3][x - 2])]
        return IRON[int(mark)]

    def tube(u, v):
        if 5 <= v <= 8:
            return IRON[int(SLEEVE[v - 5][u])]
        return pipe[int(BARREL[u][v])]

    im = Image.new("RGBA", (32, 32))
    for y in range(32):
        for x in range(32):
            row, col = 10 <= y <= 21, 10 <= x <= 21
            if row and col:
                pixel = joint(x - 10, y - 10)
            elif row:
                pixel = tube(y - 10, min(x, 31 - x))
            elif col:
                pixel = tube(x - 10, min(y, 31 - y))
            else:
                continue
            im.putpixel((x, y), pixel)
    return im


if __name__ == "__main__":
    tile(False).save(os.path.join(OUT, "item_pipe.png"))
    tile(True).save(os.path.join(OUT, "fluid_pipe.png"))
