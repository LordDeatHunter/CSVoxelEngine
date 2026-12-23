"""Placeholder art for the volcano map (logged in USER_TODO.md; replace the PNGs, then delete this script).

Writes two 32x32 sprites:
  OpenGLTest/assets/textures/items/volcano_map.png  the item: the tower map's parchment (read from items/tower_map.png,
                                                    so the two maps share a sheet), its edge scorched, a basalt cone with a
                                                    glowing vent and a lava run drawn over where the tower and the X were
  OpenGLTest/assets/textures/ui/map/volcano.png     the map pin: a basalt cone with a glowing crater and one lava run, in
                                                    the bold outlined style of the other pins

Limited palette, hard pixels, no blends. Run from the repo root:  python tools/generate-volcano-map-art.py [--check]
--check only compares the files on disk with what the script would write.
"""
import sys
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
TEXTURES = ROOT / "OpenGLTest" / "assets" / "textures"

CLEAR = (0, 0, 0, 0)
OUTLINE = (36, 22, 20, 255)
# Basalt, dark to light
ROCK = [(52, 44, 46, 255), (76, 64, 62, 255), (104, 88, 80, 255), (134, 114, 100, 255)]
# Lava, hot to cool
LAVA = [(255, 232, 128, 255), (255, 168, 48, 255), (222, 84, 28, 255), (150, 36, 22, 255)]
SMOKE = [(150, 146, 148, 255), (112, 108, 112, 255)]
# The scorched edge of the parchment, outer to inner
SCORCH = [(58, 36, 26, 255), (96, 64, 42, 255)]
PARCHMENT_FILL = (192, 169, 122, 255)


def cone_rows(top, bottom, top_half, bottom_half, cx):
    """Each row of a cone from its crater row down: (y, left, right), widening evenly."""
    rows = []
    for y in range(top, bottom + 1):
        t = (y - top) / max(1, bottom - top)
        half = round(top_half + (bottom_half - top_half) * t)
        rows.append((y, cx - half, cx + half - 1))
    return rows


def draw_cone(px, rows, vent_rows, lava_run):
    """Fills the cone: lit on the left, shaded on the right, bands of rock, a vent glowing at its top and a lava run."""
    for y, left, right in rows:
        width = right - left + 1
        for x in range(left, right + 1):
            f = (x - left) / max(1, width - 1)
            # Two-pixel bands of strata, offset per band, so the flank reads as layered rock, never noise
            band = ((y // 2) + (x // 3)) % 3 == 0
            if f < 0.34:
                shade = ROCK[3] if band else ROCK[2]
            elif f < 0.7:
                shade = ROCK[2] if band else ROCK[1]
            else:
                shade = ROCK[1] if band else ROCK[0]
            px[x, y] = shade
        px[left, y] = OUTLINE
        px[right, y] = OUTLINE
    top_y, top_left, top_right = rows[0]
    for x in range(top_left, top_right + 1):
        px[x, top_y] = OUTLINE
    # The vent: a glowing bowl just under the rim, hottest in the middle
    for i, (y, left, right) in enumerate(vent_rows):
        for x in range(left, right + 1):
            edge = x in (left, right)
            px[x, y] = LAVA[2] if edge else (LAVA[0] if i == 0 else LAVA[1])
    # The run: a lava streak down the lit flank, cooling as it goes
    for i, (x, y) in enumerate(lava_run):
        px[x, y] = LAVA[1] if i < 2 else (LAVA[2] if i < len(lava_run) - 2 else LAVA[3])
    bottom_y, left, right = rows[-1]
    for x in range(left, right + 1):
        px[x, bottom_y] = OUTLINE


def map_pin():
    img = Image.new("RGBA", (32, 32), CLEAR)
    px = img.load()
    rows = cone_rows(top=8, bottom=26, top_half=5, bottom_half=14, cx=16)
    vent = [(9, 12, 19), (10, 13, 18)]
    run = [(14, 11), (13, 12), (13, 13), (12, 14), (12, 15), (11, 16), (11, 17), (10, 18), (10, 19), (9, 20)]
    # Two wide, so it holds at the minimap's size
    run = [p for x, y in run for p in ((x, y), (x + 1, y))]
    draw_cone(px, rows, vent, run)
    # A plume leaning off the vent: a small puff, then a bigger one up and right, outlined
    plume = {(16, 6): SMOKE[1], (17, 6): SMOKE[1], (17, 5): SMOKE[1], (18, 5): SMOKE[0], (18, 4): SMOKE[0],
             (19, 4): SMOKE[0], (19, 3): SMOKE[0], (20, 3): SMOKE[0], (20, 4): SMOKE[1], (18, 3): SMOKE[0],
             (19, 2): SMOKE[0], (21, 3): SMOKE[1]}
    for (x, y), shade in plume.items():
        if px[x, y] == CLEAR:
            px[x, y] = shade
    for y in range(32):
        for x in range(32):
            if px[x, y] != CLEAR:
                continue
            near = [px[nx, ny] for nx, ny in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)) if 0 <= nx < 32 and 0 <= ny < 32]
            if any(c in SMOKE for c in near):
                px[x, y] = OUTLINE
    return img


def item_sprite():
    base = Image.open(TEXTURES / "items" / "tower_map.png").convert("RGBA")
    img = base.copy()
    px = img.load()
    parchment = {(226, 204, 150, 255), (192, 169, 122, 255), (159, 134, 95, 255), (134, 108, 74, 255), (117, 90, 61, 255)}
    # The tower and the X go: every pixel that is neither parchment nor clear takes the sheet's mottle from its mirror
    # across the middle (or plain parchment where that is ink too)
    for y in range(32):
        for x in range(32):
            c = px[x, y]
            if c == CLEAR or c in parchment:
                continue
            mirror = base.getpixel((31 - x, y))
            px[x, y] = mirror if mirror in parchment else PARCHMENT_FILL
    # A scorched edge: the parchment's outer ring burns dark, the ring inside it brown
    def edge_depth(x, y):
        for d in (1, 2):
            for nx, ny in ((x - d, y), (x + d, y), (x, y - d), (x, y + d)):
                if not (0 <= nx < 32 and 0 <= ny < 32) or base.getpixel((nx, ny)) == CLEAR:
                    return d
        return 0
    for y in range(32):
        for x in range(32):
            if px[x, y] == CLEAR:
                continue
            depth = edge_depth(x, y)
            if depth == 1:
                px[x, y] = SCORCH[0]
            elif depth == 2 and (x // 3 + y // 3) % 2 == 0:
                # Burned in runs of three along the edge, never a checker
                px[x, y] = SCORCH[1]
    # The cone over the middle, drawn in warm ink, with its vent and run
    rows = cone_rows(top=10, bottom=22, top_half=3, bottom_half=9, cx=16)
    vent = [(11, 14, 17)]
    run = [(15, 12), (14, 13), (14, 14), (13, 15), (13, 16), (12, 17), (12, 18), (11, 19)]
    run = [p for x, y in run for p in ((x, y), (x + 1, y))]
    draw_cone(px, rows, vent, run)
    # Smoke from the vent, a short puff leaning right
    for (x, y), shade in {(16, 9): SMOKE[1], (16, 8): SMOKE[1], (17, 8): SMOKE[1], (17, 7): SMOKE[0], (18, 7): SMOKE[0],
                          (18, 6): SMOKE[0], (19, 6): SMOKE[1], (17, 6): SMOKE[0]}.items():
        px[x, y] = shade
    return img


def main():
    check = "--check" in sys.argv[1:]
    outputs = {
        TEXTURES / "items" / "volcano_map.png": item_sprite(),
        TEXTURES / "ui" / "map" / "volcano.png": map_pin(),
    }
    differ = False
    for path, img in outputs.items():
        if check:
            same = path.exists() and list(Image.open(path).convert("RGBA").getdata()) == list(img.getdata())
            print(f"{'same' if same else 'DIFFERS'}: {path.relative_to(ROOT)}")
            differ |= not same
        else:
            img.save(path)
            print(f"wrote {path.relative_to(ROOT)}")
    sys.exit(1 if differ else 0)


if __name__ == "__main__":
    main()
