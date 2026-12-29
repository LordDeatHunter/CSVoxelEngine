"""Placeholder sprites of the trinkets, weapons and arrow made from the least used materials.

Writes items/accessories/{stinger_brooch,antivenom_locket,shark_tooth_choker,quicksilver_band,jelly_pendant,
hearth_pendant}.png, items/weapons/{tusk_cleaver,shark_tooth_sword,coil_bow,quill_arrow}.png,
items/mob_drops/raptor_feather.png and models/item/quill_arrow.bbmodel. Rings, cords, bow and arrow start from
the committed sprites they are made of; the rest is drawn from tapered strokes shaded from the upper left.
Run from the repo root: python tools/generate-trinket-art.py [output folder for a preview]
"""
import base64, io, json, math, os, sys
from PIL import Image

ASSETS = 'OpenGLTest/assets/'
ITEMS = ASSETS + 'textures/items/'

def rgb(*hexes): return [tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) for h in hexes]

# Darkest (the outline) to lightest
IVORY = rgb('4a3426', '8a6a4c', 'b99a72', 'dcc59a', 'f3e6c4', 'fffaea')
STING = rgb('2a1520', '4d2a35', '74434a', '9c6152', 'c4875a', 'e8b97c')
WASP = rgb('241710', '4a2f14', '8a5a16', 'c08a24', 'e6b840', 'f8e08a')
LEATHER = rgb('2c1410', '55291b', '7c4026', 'a35b34', 'c67d4c')
ROPE = rgb('3a2618', '6e4c2c', '9a7142', 'c49a60', 'e6c78e')
WOOD = rgb('2b1a12', '523420', '7a5230', 'a07344', 'c4965e')
LEAD = rgb('20232f', '3c4152', '5b6178', '7f869f', 'a9b0c6', 'd6dbe8')
JADE = rgb('0c3022', '14583a', '1f8a52', '3cbc70', '8ae6a0', 'dcffe0')
JELLY = rgb('32163e', '5c2a6c', '8a4596', 'b86cba', 'e2a2d8', 'ffe2f4')
SPARK = rgb('2c4a86', '5aa0e6', 'b4ecff', 'ffffff')
ELECTRUM = rgb('4c3e18', '8a7430', 'baa14e', 'dcc872', 'f6eaa4')
VULCAN = rgb('2c0a18', '6a1428', 'a4243a', 'd8464a', 'ff8a6a')
RUBBER = rgb('0e1014', '1e2228', '32383f', '4c545c', '6e7880')
OBSIDIAN = rgb('0d0818', '1e1434', '382658', '5c4488', '9a80c8', 'dccaf6')
QUILL = rgb('101c2c', '1d3850', '2f5f7c', '4f92a8', '8cc6d0', 'dcf4f4')
CINNABAR = rgb('3c0a14', '7a1620', 'b82a2a', 'e4523c', 'ff9a70')
STONE = rgb('16181f', '2b2f3b', '444a5a', '646c80', '8c96aa')

class Sprite:
    def __init__(self, size=32, base=None):
        self.n = size
        self.p = {}
        if base:
            image = Image.open(ITEMS + base + '.png').convert('RGBA')
            self.p = {(x, y): image.getpixel((x, y))[:3] for x in range(size) for y in range(size) if image.getpixel((x, y))[3]}

    def set(self, x, y, color):
        if 0 <= x < self.n and 0 <= y < self.n: self.p[(x, y)] = color

    def lay(self, cells, line):
        """Lays a shape over the sprite with a one-texel outline of its darkest shade around it."""
        for x, y in cells:
            for ax, ay in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                if (x + ax, y + ay) not in cells: self.set(x + ax, y + ay, line)
        for (x, y), color in cells.items(): self.set(x, y, color)

    def image(self):
        image = Image.new('RGBA', (self.n, self.n))
        for at, color in self.p.items(): image.putpixel(at, color + (255,))
        return image

def bezier(points, steps=80):
    out = []
    for i in range(steps + 1):
        t, level = i / steps, list(points)
        while len(level) > 1:
            level = [tuple(a + (b - a) * t for a, b in zip(p, q)) for p, q in zip(level, level[1:])]
        out.append((level[0][0], level[0][1], t))
    return out

def stroke(points, radius, ramp, bands=0):
    """A round, tapering stroke: radius(t) texels thick at t, lit from the upper left; bands darken it in rings."""
    line, cells, body = bezier(points), {}, ramp[1:]
    xs, ys = [p[0] for p in line], [p[1] for p in line]
    for y in range(int(min(ys)) - 8, int(max(ys)) + 9):
        for x in range(int(min(xs)) - 8, int(max(xs)) + 9):
            px, py, t = min(line, key=lambda p: (p[0] - x) ** 2 + (p[1] - y) ** 2)
            r, dx, dy = radius(t), x - px, y - py
            if dx * dx + dy * dy > r * r: continue
            lit = 0.52 - (dx * 0.6 + dy * 0.8) / max(r, 0.8) * 0.5
            if bands and int(t * bands) % 2: lit -= 0.22
            cells[(x, y)] = body[max(0, min(len(body) - 1, int(lit * len(body))))]
    return cells

def taper(a, b=0.4): return lambda t: a + (b - a) * t

def gem(cx, cy, rx, ry, ramp):
    """A faceted oval stone: a light upper-left facet, a mid table and a dark lower right."""
    cells = {}
    for y in range(int(cy - ry) - 1, int(cy + ry) + 2):
        for x in range(int(cx - rx) - 1, int(cx + rx) + 2):
            u, v = (x - cx) / rx, (y - cy) / ry
            if u * u + v * v > 1: continue
            table = max(abs(u), abs(v)) < 0.45
            cells[(x, y)] = ramp[3] if table else ramp[4] if u + v < -0.35 else ramp[1] if u + v > 0.7 else ramp[2]
    cells[(round(cx - rx * 0.4), round(cy - ry * 0.4))] = ramp[-1]
    return cells

def annulus(cx, cy, r, hole, ramp):
    cells = {}
    for y in range(32):
        for x in range(32):
            d = math.hypot(x - cx, y - cy)
            if not hole < d <= r: continue
            lit = 0.5 - ((x - cx) * 0.6 + (y - cy) * 0.8) / r * 0.42 + (0.12 if d > (r + hole) / 2 else -0.08)
            cells[(x, y)] = ramp[1:][max(0, min(len(ramp) - 2, int(lit * (len(ramp) - 1))))]
    return cells

def cord(sprite, ramp):
    sprite.lay(stroke([(5, 1), (9, 5), (14, 7)], lambda t: 0.75, ramp, 9), ramp[0])
    sprite.lay(stroke([(26, 1), (22, 5), (17, 7)], lambda t: 0.75, ramp, 9), ramp[0])

def tooth(x, y, length, width, lean=0.0): return stroke([(x, y), (x + lean * 0.4, y + length * 0.5), (x + lean, y + length)], taper(width, 0.3), IVORY)

def stinger_brooch():
    s = Sprite()
    s.lay(annulus(15.5, 16.5, 12, 8, rgb('5a3208', '98620e', 'd09a1e', 'f4c93c', 'fff08a')), rgb('5a3208')[0])
    s.lay(stroke([(7, 25), (19, 25), (25, 16), (18, 7)], taper(4.0, 0.4), STING, 9), STING[0])
    return s

def antivenom_locket():
    s = Sprite()
    cord(s, LEAD)
    s.lay(stroke([(9, 26), (2, 22), (3, 12)], taper(2.6), WASP, 7), WASP[0])
    s.lay(stroke([(22, 26), (29, 22), (28, 12)], taper(2.6), STING, 7), STING[0])
    s.lay(annulus(15.5, 18.5, 9, 5.5, LEAD), LEAD[0])
    s.lay(gem(15.5, 18.5, 4.6, 5.6, JADE), JADE[0])
    return s

def shark_tooth_choker():
    s = Sprite()
    for x, y, length, width in ((6, 14, 7, 2.2), (25, 14, 7, 2.2), (10.5, 19, 8, 2.7), (20.5, 19, 8, 2.7), (15.5, 20, 10, 3.0)):
        s.lay(tooth(x, y, length, width, (15.5 - x) * 0.12), IVORY[0])
    s.lay(stroke([(3, 2), (4, 23), (27, 23), (28, 2)], lambda t: 1.4, ROPE, 26), ROPE[0])
    return s

def quicksilver_band():
    s = Sprite(base='metals/electrum_ring')
    channel = stroke([(10, 25), (2, 22), (11, 5), (24, 5)], lambda t: 0.8, rgb('5c6472', '8c98a8', 'b8c6d4', 'e4eef6', 'ffffff'))
    for at, color in channel.items():
        if at in s.p: s.set(*at, color)
    s.lay(gem(9.5, 9.5, 4.6, 4.6, CINNABAR), CINNABAR[0])
    for at in ((26, 20), (22, 25)): s.lay({at: (228, 238, 246)}, (92, 100, 114))
    return s

def jelly_pendant():
    s = Sprite()
    cord(s, ELECTRUM)
    for x, sway in ((10, -3), (13.5, 2), (17.5, -2), (21, 3)):
        s.lay(stroke([(x, 19), (x + sway, 23), (x - sway * 0.4, 26), (x + sway * 0.5, 29)], taper(1.1, 0.5), JELLY), JELLY[0])
    dome = {}
    for (x, y), color in gem(15.5, 16.5, 9, 7.5, JELLY).items():
        if y <= 19: dome[(x, y)] = color
    s.lay(dome, JELLY[0])
    for i in range(3): s.lay(stroke([(12, 6 + i * 2), (15.5, 7 + i * 2), (19, 6 + i * 2)], lambda t: 0.7, ELECTRUM), ELECTRUM[0])
    for at, shade in (((14, 14), 2), ((15, 15), 3), ((14, 16), 3), ((15, 17), 2), ((16, 16), 1), ((19, 14), 2), ((18, 15), 3), ((19, 16), 1)): s.set(*at, SPARK[shade])
    return s

def hearth_pendant():
    s = Sprite()
    cord(s, LEATHER)
    s.lay(annulus(15.5, 18.5, 11, 8, rgb('20282e', '4a565e', '78858c', 'a6b1b6', 'd2dadc')), rgb('20282e')[0])
    s.lay(gem(15.5, 18.5, 7.6, 7.2, STONE), STONE[0])
    s.lay(stroke([(15.5, 22), (12, 17), (16.5, 13)], taper(3.2, 0.5), rgb('7a1c0c', 'c23a10', 'f0701a', 'ffae38', 'ffe28a')), rgb('7a1c0c')[0])
    for at in ((15, 21), (16, 21), (15, 20)): s.set(*at, (255, 246, 200))
    return s

def tusk_cleaver():
    s = Sprite()
    for i in range(3):
        x, y = 15.5 + i * 4.6, 21.5 - i * 5.6
        s.lay(stroke([(x, y), (x + 5, y + 2.5), (x + 6.5, y - 2)], taper(2.5, 0.3), IVORY), IVORY[0])
    s.lay(stroke([(9, 22), (19, 16), (25, 9), (25, 2)], lambda t: 4.3 - 3.7 * t ** 2.2, IVORY), IVORY[0])
    stain = rgb('6e2a26', '96413a')
    for (x, y), color in stroke([(20, 13), (24, 8), (25, 2)], taper(1.6, 0.5), [stain[0], stain[0], stain[1]]).items():
        if s.p.get((x, y)) not in (None, IVORY[0]): s.set(x, y, color)
    s.lay(stroke([(3, 28.5), (11, 20.5)], lambda t: 1.7, LEATHER, 9), LEATHER[0])
    return s

def shark_tooth_sword():
    s = Sprite()
    for i in range(4):
        x, y = 13.5 + i * 4.2, 18.5 - i * 4.2
        s.lay(stroke([(x - 1, y - 1), (x - 6, y - 3.6)], taper(2.5, 0.3), IVORY), IVORY[0])
        s.lay(stroke([(x + 1, y + 1), (x + 3.6, y + 6)], taper(2.5, 0.3), IVORY), IVORY[0])
    s.lay(stroke([(11, 20.5), (28, 3.5)], lambda t: 2.5 if t < 0.94 else 1.8, WOOD), WOOD[0])
    for i in range(12): s.set(14 + i, 18 - i, WOOD[1 if i % 4 else 2])
    s.lay(stroke([(3.5, 28), (11, 20.5)], lambda t: 1.5, ROPE, 9), ROPE[0])
    return s

def coil_bow():
    s = Sprite(base='weapons/bow')
    tones = sorted(set(s.p.values()), key=sum)
    s.p = {at: RUBBER[min(4, tones.index(c))] for at, c in s.p.items()}
    solid = [at for at, c in s.p.items() if c != RUBBER[0]]
    for x, y in solid:
        # The way along the limb: up the lower one, across the upper one
        along = x if x > 13 and y < 13 else y if y > 13 else None
        if along is None or along > 27: continue
        k = (along + (y if x > 13 else x)) % 4
        if k < 2: s.set(x, y, VULCAN[4 if k == 0 and (x + y) % 3 == 0 else 3 - k])
        elif k == 2: s.set(x, y, VULCAN[1])
    return s

def remap(cells, ramp):
    """The cells in ramp's shades, by how bright each was among them."""
    tones = sorted({c for c in cells.values()}, key=sum)
    return {at: ramp[round(tones.index(c) / max(1, len(tones) - 1) * (len(ramp) - 1))] for at, c in cells.items()}

def quill_arrow():
    s = Sprite(base='weapons/flint_arrow')
    s.p.update(remap({at: c for at, c in s.p.items() if at[0] - at[1] >= 13}, [OBSIDIAN[i] for i in (0, 1, 1, 2, 2, 3, 4)]))
    s.p.update(remap({at: c for at, c in s.p.items() if at[1] - at[0] >= 13}, QUILL[:5]))
    return s

def raptor_feather():
    s = Sprite(base='mob_drops/feather')
    shaft = {at: c for at, c in s.p.items() if c[0] > c[2]}
    s.p = remap(s.p, QUILL)
    s.p.update(remap(shaft, IVORY[1:]))
    for (x, y), c in list(s.p.items()):
        if (x - y) in (8, 9, 17, 18) and c != QUILL[0] and (x, y) not in shaft: s.set(x, y, QUILL[1])
    return s

def quill_arrow_model():
    model = json.load(open(ASSETS + 'models/item/arrow.bbmodel', encoding='utf-8'))
    skin = model['textures'][0]
    image = Image.open(io.BytesIO(base64.b64decode(skin['source'].split(',')[1]))).convert('RGBA')
    cells = {(x, y): image.getpixel((x, y))[:3] for x in range(16) for y in range(16) if image.getpixel((x, y))[3]}
    for box, ramp in (((6, 0, 12, 4), OBSIDIAN), ((6, 6, 12, 9), QUILL)):
        part = {at: c for at, c in cells.items() if box[0] <= at[0] < box[2] and box[1] <= at[1] < box[3]}
        for at, color in remap(part, ramp[1:4]).items(): image.putpixel(at, color + (255,))
    out = io.BytesIO()
    image.save(out, 'PNG')
    skin['source'] = 'data:image/png;base64,' + base64.b64encode(out.getvalue()).decode()
    model['name'] = skin['name'] = 'quill_arrow'
    return json.dumps(model)

SPRITES = {
    'accessories': [stinger_brooch, antivenom_locket, shark_tooth_choker, quicksilver_band, jelly_pendant, hearth_pendant],
    'weapons': [tusk_cleaver, shark_tooth_sword, coil_bow, quill_arrow],
    'mob_drops': [raptor_feather],
}

def main():
    drawn = [(group, draw.__name__, draw().image()) for group, draws in SPRITES.items() for draw in draws]
    if len(sys.argv) > 1:
        sheet = Image.new('RGB', (6 * 264, 2 * 264), (95, 95, 95))
        for i, (_, _, image) in enumerate(drawn):
            big = image.resize((256, 256), Image.NEAREST)
            sheet.paste(big, (i % 6 * 264, i // 6 * 264), big)
        sheet.save(os.path.join(sys.argv[1], 'trinkets.png'))
        return
    for group, name, image in drawn: image.save(f'{ITEMS}{group}/{name}.png')
    with open(ASSETS + 'models/item/quill_arrow.bbmodel', 'w', encoding='utf-8', newline='\n') as file: file.write(quill_arrow_model())

main()
