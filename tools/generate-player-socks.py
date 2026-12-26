"""The socks and tights a player's character can wear: a data file, a paint and, where the knit stands off the leg, a model.

Writes, for every style in STYLES:
  OpenGLTest/assets/data/look/socks/<id>.json          its name, its place in the list and the colors it comes in
  OpenGLTest/assets/models/player/socks/<id>.png       the knit laid on the skin, in the body's UV layout
  OpenGLTest/assets/models/player/socks/<id>.bbmodel   a cuff or folds, with their texture <id>_model.png beside it

Grays take the player's sock color (LookTint: 160 is the color itself), pure blues the accent. A paint is laid on the skin, under
the pants and the shoes, and the skin shows through by its alpha (sheer tights). Only what a shoe leaves free is drawn of
a model (SockFit): an element that begins below the shoe's top goes, so a cuff or a fold is an element of its own.
A sock ends low on the calf or right at the knee: the rows between are painted on the joint too, and would show again on
top of a bent knee. Recorded in USER_TODO.md.
Run: python tools/generate-player-socks.py [--check]
"""
import io
import json
import sys
from pathlib import Path

from PIL import Image

from player_pants_kit import FACE, LEG_H, RAMP, body_sheet, bump, noise, paint_hips, paint_leg
from player_shoe_kit import Ramp, Shoe, bbmodel, body_faces, flicker, texture
from player_shoe_kit import noise as patches

ASSETS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets"
ART = ASSETS / "models" / "player" / "socks"
DATA = ASSETS / "data" / "look" / "socks"

KNIT = Ramp(RAMP)
TRIM = Ramp((0, 0, shade) for shade in RAMP)
KNEE, INSTEP = 24, 40           # rows down from the hip, four a unit; the top of the foot is painted from the instep's two
WAIST = 5                       # how many rows of the torso tights cover


# ---- paint ----

def accent(level):
    return TRIM.at(level)


def form(x, y, m):
    """The volume of a leg in shades: lit from the viewer's upper left, the inner side and the hollows of the joints darker."""
    side, across = m // FACE, x % FACE
    level = 0.8 * bump(across, 8, 4) - 0.8 * (across < 2) - 0.35 * (y > KNEE)
    if side == 2:
        level -= 0.9
    if side == 1:
        level += 0.8 * bump(y, 25, 4) * bump(across, 6.5, 5) - 0.7 * bump(y, 30, 3)
    if side == 3:
        level += 0.8 * bump(y, 32, 7) * bump(across, 6.5, 6) - 0.9 * bump(y, 24, 2.5)
    return level + 0.55 * noise(x, y, 5, 6, "knit")


def foot(x, y, m):
    """Which part of the foot a texel is on: "heel", "toe" or None."""
    side = m // FACE
    # The sides of the leg run from front to back on +X and from back to front on -X
    back = x % FACE if x < FACE else FACE - 1 - x % FACE
    if side == 3 and y >= 42 or side in (0, 2) and y >= 43 and back >= 9:
        return "heel"
    return "toe" if side == 1 and y >= 43 or side in (0, 2) and y >= 43 and back <= 1 else None


def rib(x):
    """Upright ribs, three texels each."""
    return (0.8, 0.0, -0.9)[x % 3]


def hosiery(top, texel, bottom=LEG_H):
    """A sheet with a sock from the row top down on both legs. texel(x, y, m) gives a shade or a color: m counts x so that 0..11
    is the outer side, 12..23 the front, 24..35 the inner side and 36..47 the back."""
    image = body_sheet()

    def of_leg(turn):
        def paint(x, y):
            if not top <= y < bottom:
                return None
            return texel(x, y, turn(x))
        return paint
    paint_leg(image, "R", of_leg(lambda x: x))
    paint_leg(image, "L", of_leg(lambda x: (35 - x) % 48))
    return image


def tights(texel, hips):
    """Hosiery up to the waist; hips(x, y) paints the lowest rows of the torso."""
    image = hosiery(0, texel)
    paint_hips(image, hips, WAIST)
    return image


def plain(x, y, m, base=4.0):
    level = base + form(x, y, m)
    if m // FACE == 1 and y in (39, 40, 41):
        level -= 0.8            # it wrinkles where the foot bends
    return level


def smooth_knit(x, y, m):
    """Fine knit drawn tight, with no light spots: on a dark color they would be pale patches."""
    return min(4.0, plain(x, y, m, 3.4))


def veil(image, cover):
    """Makes the painted texels see-through: cover, 0..255, by the row and column of the sheet."""
    pixels = image.load()
    for y in range(image.height):
        for x in range(image.width):
            if pixels[x, y][3]:
                pixels[x, y] = (*pixels[x, y][:3], cover(x, y))
    return image


# ---- cloth that stands off the leg ----

def ring(sock, name, levels, paint, shift=(0, 0), inset=0.035):
    """A band round the leg from the bottom up: (height, how far it stands off), moved a little to one side. On the inner side it
    ends inset from the body's middle, or a pair would meet there and flicker, and two bands that overlap at different insets."""
    dx, dz = shift
    sock.rising(name, [(y, inset, 3.12 + off + dx, -1.54 - off + dz, 1.54 + off + dz) for y, off in levels],
                paint, cut=0.25)


FACING = {"top": 0.6, "front": 0, "out": 0, "in": -0.8, "back": -0.4, "bottom": -2}


def ribbed(ramp, base=4, seed=1):
    def paint(t):
        across = t.x if t.side in ("front", "back") else t.z
        step = base + FACING[t.side] + (0 if t.side in ("top", "bottom") else (0.7, 0, -0.9)[int((across + 9) * 4) % 3])
        return ramp.at(step + 0.6 * (patches(t.point, (1.6, 1.2, 1.6), seed) > 0.6) - 0.6 * (t.down < 0.25))
    return paint


def folded(ramp, base=4, seed=1):
    """A soft roll: light where it bulges, dark under it."""
    def paint(t):
        patch = patches(t.point, (1.5, 0.8, 1.5), seed)
        level = base + FACING[t.side] + 0.9 * (t.slope > 0.1) - 1.1 * (t.slope < -0.1)
        return ramp.at(level + (patch > 0.62) - (patch < 0.38))
    return paint


# ---- the styles ----

def ankle_socks():
    return hosiery(36, lambda x, y, m: plain(x, y, m) + (rib(x) if y < 39 else -1.2 if foot(x, y, m) else 0) - (y == 39)), None


def crew_socks():
    def texel(x, y, m):
        level = plain(x, y, m)
        if foot(x, y, m):
            return accent(level)
        return level + (rib(x) if y < 39 else 0) - (y == 39)

    sock = Shoe()
    ring(sock, "Cuff", ((2.72, 0.1), (2.85, 0.16), (3.6, 0.18)), ribbed(KNIT, seed=2))
    return hosiery(34, texel), sock


def tube_socks():
    def texel(x, y, m):
        level = plain(x, y, m) + (rib(x) * 0.8 if y < 34 else -1 if foot(x, y, m) else 0)
        return accent(level) if y in (26, 27, 30, 31) else level
    return hosiery(KNEE, texel), None


def striped_socks():
    def texel(x, y, m):
        level = plain(x, y, m)
        return accent(level) if (y - KNEE) // 3 % 2 or y >= 45 else level
    return hosiery(KNEE, texel), None


def argyle_socks():
    def texel(x, y, m):
        level, across, row = plain(x, y, m), x % FACE - 5.5, (y - 28) % 12 - 5.5
        if y < 28:
            return level + rib(x)
        if y >= 40:
            return accent(level) if foot(x, y, m) else level
        # A diamond a side, crossed by a fine line that runs on into the next
        if abs(across) + abs(row) < 5.5:
            return accent(level)
        return level + (2.2 if abs(abs(abs(across) - 5.5) - abs(row)) < 0.6 and (x + y) % 2 else 0)
    return hosiery(KNEE, texel), None


def knee_socks():
    def texel(x, y, m):
        level = smooth_knit(x, y, m)
        if y < 28:
            return level + rib(x) + 0.5 * (y == KNEE) - 1.2 * (y == 27)
        return level - (1.1 if foot(x, y, m) else 0.8 if x % 4 == 1 and y < INSTEP else 0)
    return hosiery(KNEE, texel), None


def thigh_highs():
    top = 17

    def texel(x, y, m):
        level = smooth_knit(x, y, m)
        return accent(level + rib(x)) if y < top + 4 else level - 1.2 * (y == top + 4)

    sock = Shoe()
    ring(sock, "Band", ((6.85, 0.12), (7.0, 0.2), (7.8, 0.22)), ribbed(TRIM, seed=5), inset=0.2)
    return hosiery(top, texel), sock


def slouch_socks():
    sock = Shoe()
    for number, (low, high, off, shift) in enumerate(((1.58, 2.78, 0.5, (0.05, -0.06)), (2.68, 3.42, 0.38, (0, 0.05)),
                                                      (3.32, 4.02, 0.3, (0.04, -0.04)))):
        heart = (low + high) / 2
        ring(sock, f"Fold {number}", ((low, off - 0.22), (heart - 0.18, off), (heart + 0.12, off), (high, off - 0.24)),
             folded(KNIT, seed=7 + number), shift, 0.105 - 0.035 * number)
    ring(sock, "Cuff", ((3.95, 0.12), (4.05, 0.2), (4.6, 0.22)), ribbed(KNIT, seed=10), inset=0.105)
    return hosiery(33, lambda x, y, m: plain(x, y, m) - (1.2 if foot(x, y, m) else 0)), sock


def leg_warmers():
    sock = Shoe()

    def knit(t):
        # Ribs that run on over the bulges, darker where it bunches
        across = t.x if t.side in ("front", "back") else t.z
        level = 4 + FACING[t.side] + (0.5 if (across + 9) % 0.75 < 0.5 else -0.8) + 1.6 * t.slope
        return KNIT.at(level + 0.6 * (patches(t.point, (2, 1, 2), 12) > 0.6))

    ring(sock, "Hem", ((1.2, 0.56), (1.75, 0.6), (1.8, 0.5)), ribbed(TRIM, seed=11), inset=0.18)
    ring(sock, "Flare", ((1.65, 0.5), (2.15, 0.5), (2.5, 0.36), (2.78, 0.3)), knit, inset=0.07)
    ring(sock, "Warmer", ((2.68, 0.34), (2.95, 0.46), (3.35, 0.44), (3.65, 0.32), (4.0, 0.28)), knit)
    ring(sock, "Warmer top", ((3.95, 0.3), (4.1, 0.42), (4.4, 0.4), (4.72, 0.24)), knit, inset=0.07)
    ring(sock, "Cuff", ((4.56, 0.28), (4.7, 0.34), (5.3, 0.36)), ribbed(TRIM, seed=14), inset=0.105)
    return hosiery(33, lambda x, y, m: plain(x, y, m, 3) + rib(x), bottom=39), sock


def hips(x, y):
    """The top of tights: a band round the waist, a seam down the middle."""
    level = 3.6 + 0.5 * noise(x, y, 6, 4, "hips", 96)
    return level + (0.9 if y == 0 else -1.2 if y == 1 else 0) - (1.2 if y > 1 and x in (31, 80) else 0)


def opaque_tights():
    return tights(smooth_knit, hips), None


def sheer_tights():
    image = tights(smooth_knit, hips)
    soles = body_sheet()
    paint_leg(soles, "R", lambda x, y: cover(x, y, x))
    paint_leg(soles, "L", lambda x, y: cover(x, y, (35 - x) % 48))
    paint_hips(soles, lambda x, y: (225,) * 3, WAIST)
    return veil(image, lambda x, y: soles.getpixel((x, y))[0]), None


def cover(x, y, m):
    """How much of the skin sheer tights hide: more toward the edges of the leg, at the top and where the foot is reinforced."""
    across = min(x % FACE, FACE - 1 - x % FACE)
    share = 215 if y < 5 or foot(x, y, m) else 172 if across == 0 else 150 if across < 3 else 128
    return (share,) * 3


def striped_tights():
    def texel(x, y, m):
        level = smooth_knit(x, y, m)
        return accent(level) if y // 4 % 2 else level
    return tights(texel, hips), None


STYLES = [      # id, name, how it is made, the color it comes in, its accent's color and what the page calls it
    ("none", "None", None),
    ("ankle_socks", "Ankle Socks", ankle_socks, "#DAD5CB"),
    ("crew_socks", "Crew Socks", crew_socks, "#8E939C", "#B4503C", "Heels and Toes"),
    ("slouch_socks", "Slouch Socks", slouch_socks, "#C8BCA6"),
    ("tube_socks", "Tube Socks", tube_socks, "#E2DED4", "#A83A34", "Stripes"),
    ("knee_socks", "Knee Socks", knee_socks, "#38425A"),
    ("striped_socks", "Striped Socks", striped_socks, "#3E6153", "#DDCFAE", "Stripes"),
    ("argyle_socks", "Argyle Socks", argyle_socks, "#6E4A3A", "#C39A5A", "Diamonds"),
    ("leg_warmers", "Leg Warmers", leg_warmers, "#A85F4C", "#DCC09A", "Cuffs"),
    ("thigh_highs", "Thigh-Highs", thigh_highs, "#34323C", "#7E3846", "Bands"),
    ("tights", "Tights", opaque_tights, "#3A3844"),
    ("sheer_tights", "Sheer Tights", sheer_tights, "#3A302E"),
    ("striped_tights", "Striped Tights", striped_tights, "#3C3148", "#8C6CA0", "Stripes"),
]
ON_THIGHS = {"thigh_highs"}


# ---- files ----

def png(image):
    buffer = io.BytesIO()
    image.save(buffer, "PNG")
    return buffer.getvalue()


def lines(text):
    return text.replace("\n", "\r\n").encode("utf-8")


def files():
    """Every file by its path."""
    made, wrong = {}, []
    for order, (style, name, make, *colors) in enumerate(STYLES):
        entry = {"name": name, "order": order * 10}
        paint, sock = make() if make else (None, None)
        if paint:
            entry |= {"paint": True} | ({"model": True} if sock else {})
            entry |= dict(zip(("color", "accent", "accentName"), colors))
            made[ART / f"{style}.png"] = png(paint)
        if sock:
            wrong += [f"{style}: {one} and {two} share a plane ({side}, {at})"
                      for one, two, side, at in flicker(sock, body_faces())]
            sheet = texture(sock)
            made[ART / f"{style}_model.png"] = png(sheet)
            made[ART / f"{style}.bbmodel"] = lines(bbmodel(style, sock, sheet, "Thigh" if style in ON_THIGHS else "Shin"))
        made[DATA / f"{style}.json"] = lines(json.dumps(entry, indent=2) + "\n")
    if wrong:
        sys.exit("\n".join(wrong))
    return made


def main():
    made = files()
    if "--check" in sys.argv[1:]:
        stale = [path.name for path, data in made.items() if not path.exists() or path.read_bytes() != data]
        sys.exit(f"stale: {', '.join(stale)}" if stale else 0)
    ART.mkdir(parents=True, exist_ok=True)
    for path, data in made.items():
        path.write_bytes(data)
    print(f"{len(STYLES)} styles, {len(made)} files")


if __name__ == "__main__":
    main()
