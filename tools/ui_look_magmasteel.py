"""The magmasteel look: near-black slabs, cut at the corners, with the heat still showing in the seams between them."""
import numpy as np

import ui_look_kit as kit
from ui_look_kit import FRAME_ROOM, HOT, Relief, hexes, molten, over, shade_under

RAMP = hexes("0c080b 170f1d 301724 4e2025 762d22 9c3c22 ca5625 fa872a ffca65")
BED = hexes("0e080e 180f17 22131c 3c1a22")
WELL = hexes("030203 110a10 160d14")


def bed(n, inset, start):
    """The panel's floor: dark slabs of 46 by 23, every other course shifted by half, a cooling spot in some joints."""
    yy, xx = np.mgrid[0:n, 0:n]
    y, x = (yy - start) % 46, (xx - start) % 46
    course = y % 23
    joint = np.where(y < 23, 12, 35)
    i = np.where((course == 0) | (x == joint), 0, np.where((course == 1) | (x == (joint + 1) % 46), 2, 1))
    i = np.where((course == 0) & (np.abs(x - joint) < 4), 3, i)
    out = np.zeros((n, n, 4), np.uint8)
    out[inset:n - inset, inset:n - inset, :3] = np.array(BED)[i][inset:n - inset, inset:n - inset]
    out[inset:n - inset, inset:n - inset, 3] = 255
    return out


def glow(im, heat, along):
    """Lights the seams: heat is each pixel's distance to one, along what runs beside it (the hottest color breaks up)."""
    on = im[..., 3] > 0
    for limit, color in ((3.2, RAMP[3]), (2.1, HOT[0]), (1.3, HOT[1]), (.72, HOT[3])):
        im[on & (heat < limit), :3] = color
    im[on & (heat < .72) & (along % 23 < 6), :3] = HOT[2]
    return im


def frame():
    """Slabs 14 thick with stepped joints, a mitred block at each cut corner, and a hot line along the inner edge."""
    n, m = 140, FRAME_ROOM
    r = Relief(n, n, 2, RAMP)
    d = r.inside(m, m, n - m, n - m)
    u, v = np.minimum(r.x - m, n - m - 1 - r.x), np.minimum(r.y - m, n - m - 1 - r.y)
    cut = np.minimum(d, (u + v - 5) * .7)
    ring = (cut > 0) & (d <= 14)
    r.lay(ring, np.interp(cut, [0, 2, 6, 11, 14], [0, 2.2, 3, 2, 0]))
    heat = np.full((n, n), 99.0)
    seam = lambda q: np.minimum(heat, np.where((cut > .9) & ring, q, 99), out=heat)
    near, far = np.minimum(u, v), np.maximum(u, v)
    seam(np.where(far < 14, np.abs(u - v) * .7, 99))  # the mitre
    seam(np.abs(far + near * .25 - 16.5))  # the corner block's joint
    for a, b, inner in ((r.x, v, u), (r.y, u, v)):
        for k, step in ((44, 5), (66, -5), (96, 5)):  # stepped joints between the slabs of a run
            at = k + np.where(b < 7, 0, step)
            low, high = min(k, k + step), max(k, k + step)
            tread = np.where((a >= low) & (a <= high), np.abs(b - 6.6), 99)
            seam(np.where((b < 14) & (inner > 14), np.minimum(np.abs(a - at), tread), 99))
    seam(np.where(near >= 12, np.abs(d - 13.4) + np.where((np.where(v < u, r.x, r.y) - 24) % 46 < 34, 0, 1), 99))
    floor = bed(n, m + 4, 24)
    shade_under(floor, m + 14)
    return over(floor, glow(r.draw(), heat, r.x + r.y - 24))


def slim():
    """The thin frame: one slab, 8 thick, with cut corners, a hot mitre in each and a hot inner line."""
    n = 70
    r = Relief(n, n, 2, RAMP)
    d = r.inside(0, 0, n, n)
    u, v = np.minimum(r.x, n - 1 - r.x), np.minimum(r.y, n - 1 - r.y)
    cut = np.minimum(d, (u + v - 3) * .7)
    ring = (cut > 0) & (d <= 8)
    r.lay(ring, np.interp(cut, [0, 2, 5, 8], [0, 2.4, 2.4, 0]))
    heat = np.where(ring & (cut > .9) & (np.maximum(u, v) < 8), np.abs(u - v) * .8, 99.0)
    heat = np.where(ring & (np.minimum(u, v) >= 6), np.minimum(heat, np.abs(d - 7.5) + .4), heat)
    floor = bed(n, 3, 12)
    shade_under(floor, 8)
    return over(floor, glow(r.draw(), heat, r.x + r.y - 12))


def slot(lit):
    """A cut socket: one thin dull red edge, hot where it is cut at the corners; the selected one's is hot all round."""
    out, near, cut = kit.slot((HOT[3], HOT[2]) if lit else (RAMP[5], RAMP[4]), WELL, hexes("2c1820")[0], 2, lit)
    if not lit:
        out[(cut >= 2) & (cut < 4) & ((near < 1) | (cut < 3)), :3] = HOT[2]
    return out


def plate(base, edge, sunk=False, h=44):
    """A slab with cut corners inside a hot edge of (color, color where it breaks up). Corners of 6."""
    w = 128
    r = Relief(w, h, base, RAMP)
    cut = np.minimum(r.inside(0, 0, w, h), (np.minimum(r.x, w - 1 - r.x) + np.minimum(r.y, h - 1 - r.y) - 2) * .8)
    r.lay(cut > 0, 3 + (-1 if sunk else 1) * np.minimum(cut, 2))
    k = (r.x + r.y) % 116
    face = (r.x > 3) & (r.x < w - 6) & (r.y > 2) & (r.y < h - 6)
    for at, wide in ((30, 6), (41, 2), (98, 4)):
        r.add += np.where((np.abs(k - at) < wide) & face, 1, 0)
    im = r.draw(1.3)
    rim = (cut > 1) & (cut <= 2)
    im[rim, :3] = edge[0]
    im[rim & ((r.x + r.y) % 29 < 7), :3] = edge[1]
    return im


def mold():
    """The button that cannot be pressed: a cold cut hollow."""
    w, h = 128, 44
    y, x = np.mgrid[0:h, 0:w]
    near = np.minimum(np.minimum(x, w - 1 - x), np.minimum(y, h - 1 - y))
    cut = np.minimum(near, np.minimum(x, w - 1 - x) + np.minimum(y, h - 1 - y) - 2)
    im = np.zeros((h, w, 4), np.uint8)
    im[cut >= 0] = (*WELL[2], 255)
    im[cut == 0, :3] = RAMP[0]
    im[cut == 1, :3] = RAMP[3]
    im[(cut == 2) & (y < h // 2), :3] = WELL[0]
    return im


def bar(length, thick, start, ends=True):
    """A slab lying along x, cut at its ends, with a hot joint across it every 23 pixels of its run."""
    r = Relief(length, thick, 3, RAMP)
    u, v = np.minimum(r.x, length - 1 - r.x), np.minimum(r.y, thick - 1 - r.y)
    cut = np.minimum(v + 1, np.minimum(u + 1, (u + v - 3) * .8) if ends else 99)
    r.lay(cut > 0, np.interp(cut, [0, 2, 4, 9], [0, 2.4, 3, 3]))
    step = np.where(r.y < thick / 2, 0, 3)
    q = np.abs((r.x - start - 10 - step + 11) % 23 - 11)
    heat = np.where((cut > 1) & (u >= 6), q, 99.0)
    return glow(r.draw(1.4), np.where(heat > 1.3, 99, heat), r.y + 9)


def branch():
    im = np.zeros((20, 62, 4), np.uint8)
    im[4:16] = bar(62, 12, 8, ends=False)
    return im


def joint():
    """The eight-sided block a branch leaves the stem from, hot at its heart."""
    r = Relief(16, 16, 3, RAMP)
    u, v = np.minimum(r.x, 15 - r.x), np.minimum(r.y, 15 - r.y)
    cut = np.minimum(np.minimum(u, v) + 1, (u + v - 3) * .8)
    r.lay(cut > 0, np.minimum(cut, 3) * 1.2)
    return glow(r.draw(), np.maximum(np.abs(r.x - 7.5), np.abs(r.y - 7.5)) - .5, r.y + 12)


def pieces():
    dull, warm, hot = (HOT[0], HOT[1]), (HOT[1], HOT[2]), (HOT[3], HOT[4])
    return {"frame": frame(), "slim": slim(), "slot": slot(False), "slot_lit": slot(True), "plate": plate(2, dull),
            "hover": plate(3, warm), "lit": plate(5, hot), "pressed": plate(2, warm, sunk=True), "mold": mold(),
            "entry": plate(2, dull, h=62), "entry_lit": plate(5, hot, h=62), "stem": bar(62, 18, 8).transpose(1, 0, 2),
            "branch": branch(), "joint": joint(), "stem_metal": molten(10, 58, True), "branch_metal": molten(58, 10, False)}
