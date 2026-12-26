"""Draws what the player's character wears under everything else, and alone when no clothes are picked: the shirt style "none"
(nothing on a male character, a cropped top on a female one) and the pants style "underwear" (boxer shorts, or briefs on a
female one). All of it is paint over the body's skin, so it fits under every garment and armor.

    python tools/generate-player-underwear.py            writes the paints and the style files
    python tools/generate-player-underwear.py --check    compares them with what is there

Gray is cloth in the main color, pure blue the accent (the trim, the waistband); 160 is either color itself."""

import json
import sys
from pathlib import Path

from player_pants_kit import (FACE, LEG_H, RAMP, TEXELS, TORSO_H, TORSO_W, body_sheet, bump, noise, paint, paint_hips,
                              paint_leg, png, smooth)

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"
TORSO_TOP = 22
# The unrolled torso's front and back start here, the top of the shoulders lies apart in the sheet
FRONT, BACK, WIDE = 16, 64, 32
SHOULDERS = (64, 48, 32, 16)

# The top's outline, in units: its lower edge, the neck in front and behind, the straps, the arm holes
TOP_LOW, NECK_FRONT, NECK_BACK, ARM_HOLE = 15.5, 19.4, 19.9, 18.6
STRAP = (2.0, 3.25)
BAND = 0.75


def accent(level):
    return 0, 0, RAMP[min(len(RAMP) - 1, max(0, int(level + 0.5)))]


# ---- the top ------------------------------------------------------------------------------------------------------------

def torso_place(x):
    """The side of the body a column of the unrolled torso is on, and how far from its middle, in units."""
    for side, left in (("front", FRONT), ("back", BACK)):
        if left <= x < left + WIDE:
            return side, abs(x - left - (WIDE - 1) / 2) / TEXELS
    return "side", 0.0


def in_top(side, across, height):
    if height < TOP_LOW:
        return False
    if side == "side":
        return height < ARM_HOLE - 0.4
    neck = (NECK_FRONT if side == "front" else NECK_BACK) + 1.8 * min(1, across / STRAP[0]) ** 3
    arm = STRAP[1] + 0.75 * smooth((ARM_HOLE + 0.6 - height) / 1.2)
    return across < arm and (across > STRAP[0] or height < neck)


def crop_top():
    image = body_sheet()
    step = 1 / TEXELS

    def texel(x, y):
        side, across = torso_place(x)
        height = TORSO_TOP - (y + 0.5) * step
        if not in_top(side, across, height):
            return None
        column = (x - FRONT) % WIDE if side != "side" else 0
        light = 0.5 * bump(column, 9, 12) - 0.7 * smooth((column - 22) / 10) if side != "side" else -0.5
        if height < TOP_LOW + BAND:
            return accent(3.9 + light + (0.9 if height > TOP_LOW + BAND - step else -1.3 if height < TOP_LOW + step else 0))
        # A sewn edge along the neck and the arm holes
        beside = ((across - step, height + step), (across + step, height + step), (across, height + step))
        if side == "side" and height > ARM_HOLE - 0.4 - step or side != "side" and height < TORSO_TOP - step \
                and any(not in_top(side, max(0, a), h) for a, h in beside):
            return accent(4.6 + light)
        level = 4.1 + light + 0.6 * noise(x, y, 6, 5, "top", TORSO_W)
        # Soft gathers run up from the band
        level += 0.8 * noise(x, y * 0.3, 3, 4, "gather", TORSO_W) * smooth((17.6 - height) / 1.4)
        return level - (0.9 if height < TOP_LOW + BAND + step else 0)
    paint(image, 0, 64, TORSO_W, TORSO_H, texel)

    def shoulder(x, y):
        across = abs(x - (WIDE - 1) / 2) / TEXELS
        if not STRAP[0] < across < STRAP[1]:
            return None
        return accent(5) if across < STRAP[0] + step or across > STRAP[1] - step else 5
    paint(image, *SHOULDERS, shoulder)
    return image


# ---- the shorts ---------------------------------------------------------------------------------------------------------

def leg_level(x, y, m, seed):
    across = x % FACE
    level = 4.1 + 0.5 * bump(across, 3, 4) - 0.8 * smooth((across - 8) / 3) - (0.9 if 24 <= m < 36 else 0)
    level += 0.55 * noise(x, y, 5, 5, seed, 48)
    # A soft fold or two from the hip toward the inner leg
    if FACE <= m < 2 * FACE:
        off = y - (5 + 0.45 * (m - FACE))
        level += 0.7 * bump(off, -1.2, 1.4) - 0.9 * bump(off, 0.2, 1.2)
    return level


def shorts(low_edge, waist, seed):
    """Shorts whose legs end at low_edge(m), in rows below the hip, under a waistband of so many rows."""
    image = body_sheet()
    for side in "RL":
        def leg(x, y, side=side):
            m = x if side == "R" else (35 - x) % 48
            low = low_edge(m)
            if y > low:
                return None
            # The hem: a lit edge over its seam
            return leg_level(x, y, m, seed) + (0.8 if y > low - 1 else -1.2 if y > low - 2 else 0)
        paint_leg(image, side, leg, LEG_H // 2)

    def hips(x, y):
        side, across = torso_place(x)
        light = 0.5 * bump(across, 1, 3) if side != "side" else -0.4
        if y >= waist:
            return 3.0 + light
        return accent(4.4 + light + (0.7 if y == 0 else -1.1 if y == waist - 1 else 0.35 * noise(x, y, 5, 3, seed, TORSO_W)))
    paint_hips(image, hips, waist + 1)
    return image


def boxers():
    return shorts(lambda m: 17, 4, "boxers")


def briefs():
    def low(m):
        side, across = divmod(m, FACE)
        # High on the hip, lower toward the inner leg, fuller behind
        return (5, 5 + across * 0.35, 9, 10 - across * 0.35)[side]
    return shorts(low, 3, "briefs")


# ---- files --------------------------------------------------------------------------------------------------------------

STYLES = {
    "shirt/none": {"name": "No Shirt", "order": 0, "female": {
        "name": "Underwear", "paint": True, "color": "#8A5C74", "accent": "#DCC3CC", "accentName": "Trim"}},
    "pants/underwear": {
        "name": "Underwear", "order": 100, "paint": True, "color": "#4A5D7C", "accent": "#C3CAD4", "accentName": "Waistband",
        "female": {"name": "Underwear", "paint": True, "color": "#8A5C74", "accent": "#DCC3CC", "accentName": "Waistband"}},
}
PAINTS = {"shirt/none_female": crop_top, "pants/underwear": boxers, "pants/underwear_female": briefs}


def files():
    made = {ASSETS / "models" / "player" / f"{name}.png": png(make()) for name, make in PAINTS.items()}
    for name, style in STYLES.items():
        text = json.dumps(style, indent=2) + "\n"
        made[ASSETS / "data" / "look" / f"{name}.json"] = text.replace("\n", "\r\n").encode()
    return made


def main():
    made = files()
    if "--check" in sys.argv:
        stale = [path.name for path, data in made.items()
                 if not path.exists() or path.read_bytes().replace(b"\r\n", b"\n") != data.replace(b"\r\n", b"\n")]
        if stale:
            raise SystemExit("differs: " + ", ".join(stale))
        return
    for path, data in made.items():
        path.write_bytes(data)
    print(f"{len(made)} files")


if __name__ == "__main__":
    main()
