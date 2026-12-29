"""The steel look: rolled plate, square cut, with gussets and straps riveted over every joint."""
import numpy as np

import ui_look_kit as kit
from ui_look_kit import FRAME_ROOM, Relief, hexes, molten, over, shade_under

RAMP = hexes("121824 1d2534 2a3b50 42576c 5b7388 7a92a4 9bb4bf bacdd1 e2ece7")
BED = hexes("151c27 1d2734 24313f 32455a")
WELL = hexes("05070b 10161f 141c27")


def bed(n, inset, start):
    """The panel's floor: dark sheets of 46 pixels with flush rivets along their seams."""
    yy, xx = np.mgrid[0:n, 0:n]
    y, x = (yy - start) % 46, (xx - start) % 46
    i = np.where((y == 0) | (x == 0), 0, np.where((y == 1) | (x == 1), 2, 1))
    for at in (11, 34):
        i = np.where(((y == 4) & (x == at)) | ((x == 4) & (y == at)), 3, i)
        i = np.where(((y == 5) & (x == at + 1)) | ((x == 5) & (y == at + 1)), 0, i)
    out = np.zeros((n, n, 4), np.uint8)
    out[inset:n - inset, inset:n - inset, :3] = np.array(BED)[i][inset:n - inset, inset:n - inset]
    out[inset:n - inset, inset:n - inset, 3] = 255
    return out


def sheen(r, start, every=46):
    """Broken slanting glints, as on the metal blocks, repeating with the runs."""
    k = (r.x + r.y - start) % every
    r.add += np.where(((k < 4) | (np.abs(k - 7) < 1)) & r.on, 1, 0)


def lapped(r, inside, base=5):
    """A second plate laid over the first where inside is positive, with the line of shadow round it."""
    r.lay(inside > 0, np.minimum(inside, 1.6) * 1.4 + 2, base)
    r.add = np.where((inside <= 0) & (inside > -1) & r.on, r.add - 2, r.add)


def frame():
    """A flat bar, 14 thick, riveted down along its middle, with a three-riveted gusset over each corner."""
    n, m, size = 140, FRAME_ROOM, 20
    r = Relief(n, n, 4, RAMP)
    d = r.inside(m, m, n - m, n - m)
    r.lay((d > 0) & (d <= 14), np.interp(d, [0, 2, 11, 12, 14], [0, 2, 2, 2, 0]))
    sheen(r, 24)
    for along in (35, 58, 81, 104):
        for across in (m + 6.5, n - m - 7.5):
            r.rivet(along, across, base=5)
            r.rivet(across, along, base=5)
    for left in (True, False):
        for top in (True, False):
            u = r.x - (m - 2) if left else n - m + 1 - r.x
            v = r.y - (m - 2) if top else n - m + 1 - r.y
            lapped(r, np.minimum.reduce([u + 1, v + 1, size - u, size - v, (27 - u - v) * .7]))
            for a, b in ((5, 5), (15, 5), (5, 15)):
                r.rivet(a + m - 2 if left else n - m + 1 - a, b + m - 2 if top else n - m + 1 - b, base=5)
    floor = bed(n, m + 4, 24)
    shade_under(floor, m + 14)
    return over(floor, r.draw())


def slim():
    """The thin frame: a flat bar, 8 thick, with a square riveted plate on each corner."""
    n = 70
    r = Relief(n, n, 4, RAMP)
    d = r.inside(0, 0, n, n)
    r.lay((d > 0) & (d <= 8), np.interp(d, [0, 2, 6, 8], [0, 2, 2, 0]))
    sheen(r, 12)
    for x in (0, n - 11):
        for y in (0, n - 11):
            lapped(r, r.inside(x, y, x + 11, y + 11))
            r.rivet(x + 5, y + 5, 2.6, 6)
    floor = bed(n, 3, 12)
    shade_under(floor, 8)
    return over(floor, r.draw())


def strap(w, h):
    """The plate over the butt joint in the middle of a big frame's side, a rivet at each end."""
    r = Relief(w, h, 5, RAMP)
    d = r.inside(0, 0, w, h)
    r.lay(d > 0, np.minimum(d, 2) * 1.2 + 2)
    for s in (-8, 8):
        r.rivet((w - 1) / 2 + (s if w > h else 0), (h - 1) / 2 + (0 if w > h else s), 2.7, 5)
    return r.draw()


def slot(lit):
    """A square punched socket: one thin bright edge, a point of light on each corner."""
    out, near, _ = kit.slot((RAMP[8], RAMP[6]) if lit else (RAMP[5], RAMP[4]), WELL, hexes("2f3f50")[0], 0, lit)
    n = 28
    for y, x in ((0, 0), (0, n - 1), (n - 1, 0), (n - 1, n - 1)):
        for k in range(3):
            out[y, abs(x - k), :3] = out[abs(y - k), x, :3] = RAMP[8 if lit else 7]
    return out


def plate(base, sunk=False, w=128, h=44):
    """A square plate with a rivet in every corner, glints repeating every 116 pixels along it; a small one has no room for
    either. Corners of 6."""
    r = Relief(w, h, base, RAMP)
    d = r.inside(0, 0, w, h)
    r.lay(d > 0, 3 + (-1 if sunk else 1) * np.minimum(d, 1.6) * 1.2)
    if w < 60:
        return r.draw(1.5)
    k = (r.x + r.y) % 116
    face = (r.x > 5) & (r.x < w - 6) & (r.y > 1) & (r.y < h - 6)
    for at, wide in ((22, 5), (31, 2), (96, 4), (103, 1)):
        r.add += np.where((np.abs(k - at) < wide) & face, 1, 0)
    for x in (3, w - 4):
        for y in (3, h - 4):
            r.rivet(x, y, 1.5, base + 1)
    return r.draw(1.5)


def mold():
    """The button that cannot be pressed: the hole its plate would cover, the four rivet holes waiting."""
    w, h = 128, 44
    im = np.zeros((h, w, 4), np.uint8)
    im[...] = (*WELL[2], 255)
    im[[0, -1], :, :3] = im[:, [0, -1], :3] = RAMP[0]
    im[[1, -2], 1:-1, :3] = im[1:-1, [1, -2], :3] = RAMP[2]
    im[2, 2:-2, :3] = WELL[0]
    for y in (3, h - 5):
        for x in (3, w - 5):
            im[y:y + 2, x:x + 2, :3] = RAMP[3]
            im[y, x, :3] = WELL[0]
    return im


def bar(length, thick, start):
    """A flat bar lying along x with raised flanges and a rivet every 23 pixels of its run."""
    r = Relief(length, thick, 4, RAMP)
    d = r.inside(0, 0, length, thick)
    r.lay(d > 0, np.interp(d, [0, 1.5, 3, 4, 5], [0, 2.4, 2.4, 1.2, 1.2]))
    sheen(r, start, 23)
    for x in range(start + 11, length - start, 23):
        r.rivet(x, (thick - 1) / 2, 2.2, 5)
    return r.draw(1.4)


def branch():
    im = np.zeros((20, 62, 4), np.uint8)
    im[4:16] = bar(62, 12, 8)
    return im


def joint():
    """The square plate that holds a branch to the stem."""
    r = Relief(16, 16, 5, RAMP)
    d = r.inside(0, 0, 16, 16)
    r.lay(d > 0, np.minimum(d, 2) * 1.2 + 2)
    for x in (4, 11):
        for y in (4, 11):
            r.rivet(x, y, 1.7, 6)
    return r.draw()


def pieces():
    # An upright bar is lit from the left where a lying one is from the top, which the transpose does
    return {"frame": frame(), "slim": slim(), "slot": slot(False), "slot_lit": slot(True), "strap": strap(30, 16),
            "strap_side": strap(16, 30), "plate": plate(3), "hover": plate(4), "lit": plate(6), "pressed": plate(3, sunk=True),
            "mold": mold(), "entry": plate(3, h=62), "entry_lit": plate(6, h=62), "stem": bar(62, 18, 8).transpose(1, 0, 2),
            "small": plate(3, w=28, h=28), "small_hover": plate(4, w=28, h=28), "small_lit": plate(6, w=28, h=28),
            "small_pressed": plate(3, sunk=True, w=28, h=28), "branch": branch(), "joint": joint(), "stem_metal": molten(10, 58, True), "branch_metal": molten(58, 10, False)}
