"""The oak look: round logs with their bark on, lashed at the corners, and split boards tied down with rope."""
import random

import numpy as np

import ui_look_kit as kit
from ui_look_kit import FRAME_ROOM, hexes, over, shade_under, streaks

RAMP = hexes("1d1210 2f1e1a 3f281e 4f3322 5e3f2b 7a5638 9a7148 b98d5c")
ROPE = hexes("3a2917 584022 806236 b08e54 d6b87a")
ROPE_EDGE = (20, 12, 9)
BED = hexes("150e0b 1f1611 271c15 31241a")
LIT = hexes("d2a977")  # what only a lit board reaches
WELL = hexes("080504 17100c 1c130e")
NOTHING = np.zeros((1, 1, 4), np.uint8)  # wood does not run: the menu's stem stays as it is


def strand(im, x0, y0, x1, y1, width=3):
    """One laid rope from end to end: light on its upper side, a twist mark every four pixels, dark along both edges."""
    h, w = im.shape[:2]
    n = max(abs(x1 - x0), abs(y1 - y0))
    steep = abs(y1 - y0) > abs(x1 - x0)
    ropes = set(ROPE)
    for i in range(n + 1):
        cx, cy = round(x0 + (x1 - x0) * i / n), round(y0 + (y1 - y0) * i / n)
        for k in range(-1, width + 1):
            x, y = (cx + k, cy) if steep else (cx, cy + k)
            if not (0 <= x < w and 0 <= y < h):
                continue
            if k in (-1, width):
                if im[y, x, 3] and tuple(int(c) for c in im[y, x, :3]) in ropes:
                    continue
                color = ROPE_EDGE
            else:
                twist = (i + k) % 4
                color = ROPE[1] if twist == 0 else ROPE[(3, 2, 1)[min(k, 2)]] if twist == 1 else ROPE[(4, 3, 2)[min(k, 2)]]
            im[y, x] = (*color, 255)


def log(length, thick, start, run, seed, ends=True):
    """A round of oak lying along x, darker toward its underside, its bark closing on itself every run pixels from start on;
    cut faces with their rings at both ends."""
    bark = streaks(run, thick, random.Random(seed))
    out = np.zeros((thick, length, 4), np.uint8)
    out[..., 3] = 255
    for t in range(thick):
        q = (t + .5) / thick
        round_ = 2 if q < .2 else 1 if q < .42 else 0 if q < .66 else -1 if q < .86 else -2
        shade = np.clip(3 + round_ + bark[t, (np.arange(length) - start) % run], 1, 7)
        out[t, :, :3] = np.array(RAMP)[shade]
    out[0, :, :3] = out[-1, :, :3] = RAMP[0]
    if ends:
        for t in range(1, thick - 1):
            q = abs((t + .5) / thick - .5) * 2
            bulge = round(4 * max(0, 1 - q * q) ** .5)
            for k in range(bulge + 1):
                color = RAMP[4] if q > .8 else RAMP[3] if k == bulge else RAMP[7] if (k + t) % 3 else RAMP[5]
                out[t, k, :3] = out[t, length - 1 - k, :3] = color
        out[:, 0, :3] = out[:, -1, :3] = RAMP[0]
    return out


def upright(lying):
    return lying.transpose(1, 0, 2).copy()


def put(im, art, x, y):
    h, w = art.shape[:2]
    im[y:y + h, x:x + w] = over(im[y:y + h, x:x + w], art)


def bed(n, inset, start, run):
    """The panel's floor: dark boards of 23 pixels with a butt joint each, over the box inset pixels in."""
    grain = streaks(run, 46, random.Random(11), 7, 22)
    yy, xx = np.mgrid[0:n, 0:n]
    y, x = (yy - start) % 46, (xx - start) % run
    i = 1 + np.where(grain[y, x] > 0, 1, 0)
    i = np.where(y % 23 == 0, 0, np.where(y % 23 == 1, 2, i))
    joint = np.where(y < 23, 15, run - 14)
    i = np.where(x == joint, 0, i)
    i = np.where((np.abs(x - joint) == 3) & (y % 23 == 5), 3, i)  # the nail beside it
    out = np.zeros((n, n, 4), np.uint8)
    out[inset:n - inset, inset:n - inset, :3] = np.array(BED)[i][inset:n - inset, inset:n - inset]
    out[inset:n - inset, inset:n - inset, 3] = 255
    return out


def frame():
    """Four logs, 14 thick, whose ends stick out past the corners, each joint crossed with rope and each log bound beside it."""
    n, m, th = 140, FRAME_ROOM, 14
    im = bed(n, m + 4, 24, 92)
    shade_under(im, m + th)
    far = n - m - th
    put(im, upright(log(n, th, 24, 92, 3)), m, 0)
    put(im, upright(log(n, th, 24, 92, 11)), far, 0)
    put(im, log(n, th, 24, 92, 5), 0, m)
    put(im, log(n, th, 24, 92, 17), 0, far)
    for at, turn in ((m, m + th), (far, far - 3)):
        for other in (m, far):
            strand(im, turn, other - 1, turn, other + th)
            strand(im, other - 1, turn, other + th, turn)
    for cx in (m, far):
        for cy in (m, far):
            lashing(im, cx, cy, th - 1, (-5, 0, 5))
    return im


def lashing(im, x, y, size, turns):
    """Rope crossed both ways over the square joint."""
    for k in turns:
        strand(im, x + max(0, k) - 1, y + max(0, -k) - 1, x + size - 1 + min(0, k), y + size - 1 - max(0, k))
    for k in turns:
        strand(im, x + size - 1 + min(0, k), y + max(0, k) - 1, x + max(0, k) - 1, y + size - 1 + min(0, k))


def slim():
    """The thin frame: peeled branches, 8 thick, tied at the corners."""
    n, th = 70, 8
    im = bed(n, 3, 12, 46)
    shade_under(im, th)
    for y, seed in ((0, 23), (n - th, 29)):
        put(im, upright(log(n, th, 12, 46, seed + 1, ends=False)), y, 0)
    for y, seed in ((0, 23), (n - th, 29)):
        put(im, log(n, th, 12, 46, seed, ends=False), 0, y)
    for turn in (th, n - th - 3):
        for other in (0, n - th):
            strand(im, turn, other, turn, other + th - 1, 3)
            strand(im, other, turn, other + th - 1, turn, 3)
    for cx in (0, n - th):
        for cy in (0, n - th):
            lashing(im, cx + 1, cy + 1, th - 1, (0,))
    for y, x in ((0, 0), (0, n - 1), (n - 1, 0), (n - 1, n - 1)):
        im[y, x] = 0
    return im


def slot(lit):
    """A hewn socket: one thin wooden edge, bound with a turn of cord near each corner."""
    out, near, cut = kit.slot((LIT[0], RAMP[7]) if lit else (RAMP[5], RAMP[4]), WELL, hexes("3f281e")[0], 1, lit)
    n, rim = 28, near < (2 if lit else 1)
    y, x = np.mgrid[0:n, 0:n]
    along = np.maximum(np.minimum(x, n - 1 - x), np.minimum(y, n - 1 - y))
    for a, color in ((4, ROPE[4] if lit else ROPE[3]), (5, ROPE[2]), (6, ROPE[4] if lit else ROPE[3])):
        out[rim & (along == a), :3] = color
    return out


def plate(base, sunk=False, w=128, h=44):
    """A split board, ragged at its ends and tied down by a cord at each; a small one is only the board. Corners of 6."""
    run = w - 12
    grain = streaks(run, h, random.Random(h + 5), run // 13 + 2, run // 4 + 2)
    i = base + np.array([grain[y, (np.arange(w) - 6) % run] for y in range(h)])
    i[1] += -1 if sunk else 1
    i[-2] += 1 if sunk else -1
    i[-3] += 0 if sunk else -1
    i = np.clip(i, 1, len(RAMP) if base > 6 else 7)
    i[0] = i[-1] = 0
    im = np.zeros((h, w, 4), np.uint8)
    im[..., :3] = np.array(RAMP + LIT)[i]
    im[..., 3] = 255
    for y in range(h):
        ragged = (0, 1, 0, 0)[y % 4]
        im[y, ragged, :3] = im[y, w - 1 - ragged, :3] = RAMP[0]
        im[y, :ragged, 3] = im[y, w - ragged:, 3] = 0
    for x in (2, w - 5) if w > 60 else ():
        strand(im, x, 0, x, h - 1)
    return im


def mold():
    """The button that cannot be pressed: the gap in the boards where its own would lie."""
    w, h = 128, 44
    im = np.zeros((h, w, 4), np.uint8)
    im[...] = (*WELL[2], 255)
    im[1:3, :, :3] = WELL[0]
    im[:, [0, -1], :3] = RAMP[0]
    im[0, :, :3] = RAMP[0]
    im[-1, :, :3] = RAMP[3]
    im[:, [1, -2], :3] = RAMP[2]
    for y in range(3, h - 3, 4):  # splinters of the neighbors
        im[y, [2, -3], :3] = RAMP[3]
    return im


def stem():
    return upright(log(62, 18, 8, 46, 41))


def branch():
    im = np.zeros((20, 62, 4), np.uint8)
    put(im, log(62, 12, 8, 46, 43, ends=False), 0, 4)
    return im


def joint():
    """The lashing that holds a branch to the stem."""
    im = np.zeros((16, 16, 4), np.uint8)
    lashing(im, 1, 1, 14, (-4, 0, 4))
    return im


def pieces():
    return {"frame": frame(), "slim": slim(), "slot": slot(False), "slot_lit": slot(True), "plate": plate(2), "hover": plate(3),
            "lit": plate(7), "pressed": plate(2, sunk=True), "mold": mold(), "entry": plate(2, h=62), "entry_lit": plate(7, h=62),
            "stem": stem(), "branch": branch(), "joint": joint(), "small": plate(2, w=28, h=28), "small_hover": plate(3, w=28, h=28), "small_lit": plate(7, w=28, h=28),
            "small_pressed": plate(2, sunk=True, w=28, h=28), "stem_metal": NOTHING, "branch_metal": NOTHING}
