"""Placeholder sprite of the cinnabar mineral (see USER_TODO.md, "Cinnabar"): items/cinnabar.png, 32x32.

A cluster of four blocky vermilion crystals in the build of the hand-drawn ore chunks (items/galena_ore.png,
items/gold_ore.png): a one-texel outline in the ramp's darkest shade, light from the top left, no host rock. Each crystal
shows three flat faces, the top the brightest, the left lit and the right in shade, with a short stepped glint on the
top face and a lit rim along the left face's upper edge. The ramp is the eight shades of blocks/cinnabar_ore.png, darkest
first, and nothing outside it is drawn.

Run from anywhere: python tools/generate-cinnabar-sprite.py. Delete this script once real art replaces its output.
"""
import os

from PIL import Image, ImageDraw

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "OpenGLTest", "assets", "textures", "items",
                   "cinnabar.png")
SIZE = 32


def ramp(text):
    return [tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) + (255,) for h in text.split()]


# blocks/cinnabar_ore.png's own shades: purple-red shadows up to warm orange-red lights
RAMP = ramp("361825 521e2b 722532 932e36 b63e39 d55242 eb7354 f8a274")

# One crystal: its top face's four corners (back, right, front, left as seen on the sprite) and how far its sides drop.
# Listed back to front, so a nearer crystal covers a farther one.
CRYSTALS = [
    {"top": [(15, 4), (23, 7), (17, 12), (8, 9)], "drop": 10, "glint": [(13, 6, 4), (12, 7, 3)]},
    {"top": [(25, 11), (29, 14), (25, 17), (20, 15)], "drop": 8, "glint": [(23, 13, 3)]},
    {"top": [(6, 14), (11, 17), (8, 20), (2, 18)], "drop": 6, "glint": [(5, 16, 3)]},
    {"top": [(16, 18), (21, 21), (16, 24), (10, 22)], "drop": 5, "glint": [(14, 20, 3), (13, 21, 2)]},
    {"top": [(24, 21), (27, 23), (24, 25), (21, 23)], "drop": 3, "glint": [(23, 22, 2)]},
]


def mask(points):
    image = Image.new("1", (SIZE, SIZE), 0)
    ImageDraw.Draw(image).polygon(points, fill=1, outline=1)
    return image.load()


def draw_crystal(pixels, owner, index, crystal):
    back, right, front, left = crystal["top"]
    drop = crystal["drop"]
    down = lambda p: (p[0], p[1] + drop)
    faces = [
        # (mask, shade by rows under the face's upper edge)
        (mask([left, front, down(front), down(left)]), lambda depth: 4 if depth < 2 else 3 if depth < drop - 1 else 2),
        (mask([front, right, down(right), down(front)]), lambda depth: 2 if depth < drop // 2 else 1),
        (mask([back, right, front, left]), lambda depth: 6 if depth < 2 else 5),
    ]
    for face, (inside, shade) in enumerate(faces):
        for x in range(SIZE):
            top = next((y for y in range(SIZE) if inside[x, y]), None)
            if top is None:
                continue
            for y in range(top, SIZE):
                if not inside[x, y]:
                    continue
                pixels[x, y] = RAMP[shade(y - top)]
                owner[x][y] = (index, face)
    # The glint: short stepped runs on the top face, never a lone pixel
    top_face = faces[2][0]
    for x0, y, length in crystal["glint"]:
        for x in range(x0, x0 + length):
            if top_face[x, y]:
                pixels[x, y] = RAMP[7]


def main():
    image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    pixels = image.load()
    owner = [[None] * SIZE for _ in range(SIZE)]
    for index, crystal in enumerate(CRYSTALS):
        draw_crystal(pixels, owner, index, crystal)

    # Edges between two faces or two crystals: the darker neighbor's side takes a deep shade, one texel thick
    edged = []
    for x in range(SIZE):
        for y in range(SIZE):
            here = owner[x][y]
            if here is None:
                continue
            for nx, ny in ((x + 1, y), (x, y + 1)):
                there = owner[nx][ny] if nx < SIZE and ny < SIZE else None
                if there is None or there == here:
                    continue
                # Two faces of one crystal meet in a ridge (left untouched where the top face meets a side: the lit
                # rim is already there); two crystals meet in a shadow line on the farther one
                if there[0] != here[0]:
                    edged.append((x, y) if here[0] < there[0] else (nx, ny))
    for x, y in edged:
        pixels[x, y] = RAMP[1]

    # The outline: every transparent texel touching the cluster, in the darkest shade
    outline = [(x, y) for x in range(SIZE) for y in range(SIZE) if owner[x][y] is None and any(
        0 <= x + dx < SIZE and 0 <= y + dy < SIZE and owner[x + dx][y + dy] is not None
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)))]
    for x, y in outline:
        pixels[x, y] = RAMP[0]

    image.save(OUT)
    print(f"cinnabar.png: {len({c for _, c in image.getcolors(1024) if c[3]})} colors")


if __name__ == "__main__":
    main()
