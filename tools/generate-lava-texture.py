"""Generates the lava texture: blocks/lava.png (the spritesheet the lava block declares: 32 frames
at 8 fps, each a pattern SPAN x SPAN blocks wide that the world shader lays out by world position),
its source blocks/lava.aseprite (two layers per frame: the melt and the rocks) and
blocks/lava_still.png (the one-block tile the molten metals tint).

The look is the Magma Elemental's old puddle, in two separate steps:

  1. The melt, complete on its own: Worley (Voronoi) plates in bright and dark orange, parted by
     veins that run yellow and widen into pools where it is hottest. The plates are cells of seeds
     that circle slowly, a few large, many medium, and small fragments gathered in clumps.
  2. The rocks, laid over it: floating pieces of near-black crust with their own outlines (never
     Worley cells colored dark): large slabs, slabs broken into shards with glowing cracks, and
     small chips. Each drifts and bobs a little on its own, with a glowing rim where it touches
     the melt. Thin them out or repaint them alone on the "rocks" layer of lava.aseprite.

Everything lives on a torus (the pattern tiles on all four sides in every frame) and every motion
is a whole number of turns per loop, so the last frame runs into the first.

The world shader does not show the lava as stored: test-fragment.glsl's lava branch (LavaGlow is
its C# twin) doubles the texels that are redder than they are green or blue and adds an orange
floor. The picture is therefore drawn in DISPLAY colors (the puddle's palette) and lava.png stores,
for each of them, the color the shader turns into it (stored_color solves the formula backwards).
That is why lava.png looks dark and brown in an image viewer and like the puddle in the game.
lava_still.png is drawn by the station passes without that glow, so it keeps the display colors.

    python tools/generate-lava-texture.py                 writes the three files
    python tools/generate-lava-texture.py --preview DIR   also writes enlarged previews to DIR
"""
import argparse
import math
import struct
import zlib
from pathlib import Path
from random import Random

import numpy as np
from PIL import Image
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

TILE = 32
SPAN = 4            # blocks the pattern spans each way (blocks/fluids/lava.json's spritesheet.span)
FRAMES = 32
COLS = 6
ROWS = 6
FRAME_MS = 125      # 8 fps, as blocks/fluids/lava.json declares
BLOCKS = Path(__file__).resolve().parent.parent / "OpenGLTest" / "assets" / "textures" / "blocks"


def rgb(hex_color):
    return tuple(int(hex_color[i:i + 2], 16) for i in (1, 3, 5))


# The puddle's palette, as the game should show it. The melt runs up the first four, the rocks use
# the last four. A picture is an array of indices into it; CLEAR is a rock-layer pixel with no rock.
PALETTE = [rgb(c) for c in ("#9d3320", "#c75624", "#f98a14", "#ffc928", "#241f28", "#37303a", "#4c3d42", "#605050")]
EMBER, DARK, BRIGHT, YELLOW, ROCK_CORE, ROCK_BODY, ROCK_LIT, ROCK_EDGE = range(8)
CLEAR = 255

# The sheet's alpha is not opacity (lava is opaque) but a key the world shader reads to vary the lake over many
# blocks (LavaLookup; LavaPatches is its GL-free twin): what a texel belongs to and that thing's rank, so a whole
# plate or a whole rock changes at once. A bright plate may cool one palette step where the lake runs cool, a dark
# one heat a step where it runs hot, a rock sink; veins never change.
KEY_VEIN = 255
KEY_BRIGHT, KEY_DARK, KEY_ROCK = 160, 190, 220      # first value of each band
KEY_PLATE_STEPS, KEY_ROCK_STEPS = 29, 34            # the rank is spread over this many values above it

# test-fragment.glsl, lava branch (LavaGlow.Shown): col = mix(a, a * 2 + GLOW_FLOOR, molten) * shimmer,
# with molten = clamp((a.r - max(a.g, a.b)) * 4, 0, 1) and the shimmer swinging over 0.8..1.
GLOW_FLOOR = (0.55, 0.13, 0.01)
MEAN_SHIMMER = 0.9


def shown_color(stored):
    """What the world shader shows for a stored lava texel at the middle of its shimmer (0..1 floats)."""
    a = [c / 255.0 for c in stored]
    molten = min(max((a[0] - max(a[1], a[2])) * 4.0, 0.0), 1.0)
    return tuple(min((a[i] + molten * (a[i] + GLOW_FLOOR[i])) * MEAN_SHIMMER, 1.0) for i in range(3))


def stored_color(display):
    """The texel the shader shows as `display`: shown_color solved backwards by bisection on molten."""
    target = [c / 255.0 / MEAN_SHIMMER for c in display]

    def texel(molten):
        return [max((target[i] - molten * GLOW_FLOOR[i]) / (1.0 + molten), 0.0) for i in range(3)]

    def excess(molten):
        a = texel(molten)
        return min(max((a[0] - max(a[1], a[2])) * 4.0, 0.0), 1.0) - molten

    lo, hi = 0.0, 1.0
    if excess(lo) <= 0.0:
        hi = 0.0
    elif excess(hi) >= 0.0:
        lo = 1.0
    for _ in range(40):
        mid = (lo + hi) / 2.0
        if excess(mid) > 0.0:
            lo = mid
        else:
            hi = mid
    return tuple(min(round(c * 255.0), 255) for c in texel((lo + hi) / 2.0))


def wrap(delta, size):
    return delta - size * np.round(delta / size)


def scatter(random, size, count, taken, tries=20):
    """`count` points on the torus, each the candidate farthest from `taken` and those before it."""
    points = []
    for _ in range(count):
        best = None
        for _ in range(tries):
            candidate = (random.uniform(0, size), random.uniform(0, size))
            gap = min((math.hypot(wrap(candidate[0] - x, size), wrap(candidate[1] - y, size))
                       for x, y in taken + points), default=size)
            if best is None or gap > best[0]:
                best = (gap, candidate)
        points.append(best[1])
    return points


class Heat:
    """A smooth field over the torus, 0 (cool) to 1 (hottest): a few standing waves, some of which
    travel one wavelength per loop so the hot places breathe and shift."""

    def __init__(self, random, size):
        self.size = size
        self.waves = []
        for kx, ky in ((1, 0), (0, 1), (1, 1), (1, -1), (2, 1), (1, -2), (2, -1), (1, 2)):
            travel = random.choice((0, 0, 1, -1)) if abs(kx) + abs(ky) > 1 else 0
            self.waves.append((kx, ky, random.uniform(0.0, math.tau), random.uniform(0.6, 1.0), travel))
        self.scale = 1.7 / sum(w[3] for w in self.waves)

    def at(self, x, y, turn):
        total = 0.0
        for kx, ky, phase, gain, travel in self.waves:
            total = total + gain * np.cos(math.tau * ((kx * x + ky * y) / self.size + travel * turn) + phase)
        return np.clip(0.5 + total * self.scale, 0.0, 1.0)


class Melt:
    """Step 1: the molten surface, complete without any rock."""

    # Per 32x32 pixels of pattern: large, medium and small plates (small ones come in clumps)
    LARGE, MEDIUM, CLUMPS = 0.6, 6.0, 1.2
    ORBIT = (1.0, 1.6)          # how far a plate's seed circles its rest position (pixels)
    WARP = 1.1                  # how far the plate borders are bent out of straight (pixels)

    def __init__(self, size, layout_seed):
        random = Random(layout_seed)
        self.size = size
        area = (size / 32.0) ** 2
        large = scatter(random, size, max(1, round(self.LARGE * area)), [])
        medium = scatter(random, size, round(self.MEDIUM * area), large)
        small = []
        for cx, cy in scatter(random, size, max(1, round(self.CLUMPS * area)), large):
            for _ in range(random.randint(3, 5)):
                angle, reach = random.uniform(0.0, math.tau), random.uniform(1.5, 5.0)
                small.append((cx + reach * math.cos(angle), cy + reach * math.sin(angle)))
        points = large + medium + small
        # Power-diagram weights: a heavier seed claims a larger plate
        weights = ([random.uniform(60.0, 110.0) for _ in large] + [random.uniform(-12.0, 14.0) for _ in medium]
                   + [random.uniform(-26.0, -14.0) for _ in small])
        self.rest = np.array(points, dtype=np.float64)
        self.weight = np.array(weights)[:, None, None]
        count = len(points)
        self.orbit = np.array([random.uniform(*self.ORBIT) for _ in range(count)])
        self.phase = np.array([random.random() for _ in range(count)])
        self.heat = Heat(random, size)
        self.warp = [(random.randint(5, 8) * size // 64, random.uniform(0.0, math.tau)) for _ in range(4)]
        # A plate is bright or dark for the whole loop (a plate changing color would jump): the
        # warmer half is bright orange. Its lit edge faces the nearest heat.
        warmth = np.array([float(self.heat.at(x, y, 0.0)) + random.uniform(-0.18, 0.18) for x, y in points])
        self.body = np.where(warmth > np.quantile(warmth, 0.48), BRIGHT, DARK)
        step = 1.5
        gx = np.array([float(self.heat.at(x + step, y, 0.0) - self.heat.at(x - step, y, 0.0)) for x, y in points])
        gy = np.array([float(self.heat.at(x, y + step, 0.0) - self.heat.at(x, y - step, 0.0)) for x, y in points])
        norm = np.maximum(np.hypot(gx, gy), 1e-6)
        self.toward_heat = np.stack([gx / norm, gy / norm], axis=1)
        # Some of the larger plates have a cooler heart: dark orange in a bright plate, and the
        # ember red (kept a small accent) in a dark one
        self.heart = np.array([random.random() < 0.45 for _ in range(count)])
        # Each plate's rank in the key (its own generator: the art must not move when the key changes)
        ranks = Random(layout_seed * 31 + 7)
        self.rank = np.array([ranks.random() for _ in range(count)])
        self.key = None
        ys, xs = np.mgrid[0:size, 0:size]
        self.x, self.y = xs + 0.5, ys + 0.5

    def draw(self, frame):
        """One frame as palette indices; the frame's key is left in self.key."""
        size, turn = self.size, frame / FRAMES
        angle = math.tau * (turn + self.phase)
        seeds_x = self.rest[:, 0] + self.orbit * np.cos(angle)
        seeds_y = self.rest[:, 1] + 0.7 * self.orbit * np.sin(angle)
        # Bend the borders: look the plates up at a slightly displaced point
        (fa, pa), (fb, pb), (fc, pc), (fd, pd) = self.warp
        x = self.x + self.WARP * (np.sin(math.tau * fa * self.y / size + pa) + 0.6 * np.sin(math.tau * fb * self.x / size + pb))
        y = self.y + self.WARP * (np.sin(math.tau * fc * self.x / size + pc) + 0.6 * np.sin(math.tau * fd * self.y / size + pd))
        dx = wrap(x[None] - seeds_x[:, None, None], size)
        dy = wrap(y[None] - seeds_y[:, None, None], size)
        power = dx * dx + dy * dy - self.weight
        order = np.argsort(power, axis=0)[:3]

        def take(field, rank):
            return np.take_along_axis(field, order[rank][None], axis=0)[0]

        plate = order[0]
        vx, vy = take(dx, 0), take(dy, 0)
        # Distance from the pixel to its plate's nearest border, and to the next one (a junction is
        # where both are small)
        to_border = (take(power, 1) - take(power, 0)) / (2.0 * np.maximum(np.hypot(vx - take(dx, 1), vy - take(dy, 1)), 1e-6))
        to_second = (take(power, 2) - take(power, 0)) / (2.0 * np.maximum(np.hypot(vx - take(dx, 2), vy - take(dy, 2)), 1e-6))
        heat = self.heat.at(self.x, self.y, turn)

        body = self.body[plate]
        picture = body.copy()
        # How deep each plate reaches this frame: only a roomy plate gets a heart
        deepest = np.zeros(len(self.rest))
        np.maximum.at(deepest, plate, to_border)
        roomy = deepest[plate]
        heart = self.heart[plate] & (roomy > 4.0) & (to_border > 0.55 * roomy + 0.6)
        picture[heart] = body[heart] - 1
        # The lit edge: the band just inside the veins on the side facing the heat, one step hotter
        facing = (vx * self.toward_heat[plate, 0] + vy * self.toward_heat[plate, 1]) > 0.35 * np.hypot(vx, vy)
        lit = facing & (roomy > 2.6) & np.where(body == DARK, to_border < 2.1, (to_border < 1.3) & (heat > 0.72))
        picture[lit] = body[lit] + 1

        # Veins: one crisp pixel everywhere, two and three where it is hot, pools at hot junctions
        thin = (plate != np.roll(plate, -1, axis=1)) | (plate != np.roll(plate, -1, axis=0))
        wide = (to_border < 1.0) & (heat > 0.68)
        wider = (to_border < 1.5) & (heat > 0.86)
        pool = (to_second < (heat - 0.6) * 6.0) & (to_border < 2.2)
        vein = thin | wide | wider | pool
        # A vein runs yellow unless both its banks are dark plates in a cool place
        other = self.body[order[1]]
        yellow = (heat > 0.55) | ((body == BRIGHT) & (other == BRIGHT))
        picture[vein] = np.where(yellow[vein], YELLOW, BRIGHT)
        key = np.where(body == BRIGHT, KEY_BRIGHT, KEY_DARK) + np.round(self.rank[plate] * KEY_PLATE_STEPS)
        key[vein] = KEY_VEIN
        self.key = key.astype(np.uint8)
        return picture.astype(np.uint8)


class Rocks:
    """Step 2: the floating crust, its own layer over the melt. Each rock is an irregular convex
    slab (a handful of straight edges), some of them broken by cracks into shards."""

    DRIFT = (1.2, 2.4)          # how far a rock circles its rest position (pixels)
    # Kinds: radius range (pixels), cracks, and how many per 32x32 pixels of pattern. Together they
    # cover about a sixth of the surface, as the puddle's crust did.
    KINDS = [
        ((10.0, 13.5), 0, 0.2),    # large slabs, a third to half a block across
        ((9.0, 12.0), 2, 0.25),     # slabs broken into shards
        ((4.5, 6.5), 0, 0.45),      # medium pieces
        ((4.5, 6.0), 1, 0.3),       # medium pieces split in two
        ((1.8, 2.8), 0, 0.9),       # chips
    ]

    def __init__(self, size, layout_seed, heat):
        random = Random(layout_seed * 7919 + 1)
        self.size = size
        area = (size / 32.0) ** 2
        self.rocks = []
        centers = []
        for (low, high), cracks, density in self.KINDS:
            for _ in range(max(1, round(density * area))):
                radius = random.uniform(low, high)
                center = self.place(random, heat, centers, radius)
                centers.append(center + (radius,))
                turns = sorted(random.uniform(0.0, math.tau) for _ in range(random.randint(4, 7)))
                planes = [(math.cos(a), math.sin(a), radius * random.uniform(0.5, 1.0)) for a in turns]
                # Close the slab against a regular ring of far edges so no corner runs away
                planes += [(math.cos(a), math.sin(a), radius * 1.12) for a in np.linspace(random.random(), random.random() + math.tau, 7)[:-1]]
                # A break is a straight crack: its direction and how far off the middle it runs. The
                # second one stops at the first (a T, each slab a different one), never a cross.
                first = random.uniform(0.0, math.pi)
                breaks = [(first + number * random.uniform(0.9, 2.2), random.uniform(-0.45, 0.45) * radius)
                          for number in range(cracks)]
                self.rocks.append({
                    "center": center, "radius": radius, "planes": planes, "breaks": breaks,
                    "drift": random.uniform(*self.DRIFT), "phase": random.random(),
                    "sway": random.uniform(0.03, 0.07) * random.choice((-1, 1)), "open": random.random(),
                })
        ranks = Random(layout_seed * 31 + 8)
        for rock in self.rocks:
            rock["key"] = KEY_ROCK + round(ranks.random() * KEY_ROCK_STEPS)
        self.key = None
        ys, xs = np.mgrid[0:size, 0:size]
        self.x, self.y = xs + 0.5, ys + 0.5

    def place(self, random, heat, centers, radius):
        """A free spot for a rock of this radius, in the coolest of a few candidates."""
        best = None
        for _ in range(60):
            x, y = random.uniform(0, self.size), random.uniform(0, self.size)
            clear = min((math.hypot(wrap(x - cx, self.size), wrap(y - cy, self.size)) - cr - radius
                         for cx, cy, cr in centers), default=self.size)
            score = min(clear, 4.0) - 6.0 * float(heat.at(x, y, 0.0))
            if best is None or score > best[0]:
                best = (score, (x, y))
        return best[1]

    def draw(self, frame):
        """One frame of the rock layer as palette indices, CLEAR where no rock lies. The glowing rim
        round each rock belongs to this layer too. The frame's key is left in self.key (0 off the rocks)."""
        size, turn = self.size, frame / FRAMES
        picture = np.full((size, size), CLEAR, dtype=np.uint8)
        key = np.zeros((size, size), dtype=np.uint8)
        for rock in self.rocks:
            angle = math.tau * (turn + rock["phase"])
            cx = rock["center"][0] + rock["drift"] * math.cos(angle)
            cy = rock["center"][1] + 0.6 * rock["drift"] * math.sin(angle)
            lean = rock["sway"] * math.sin(angle + 1.3)
            px, py = wrap(self.x - cx, size), wrap(self.y - cy, size)
            near = np.hypot(px, py) < rock["radius"] * 1.2 + 3.0
            lx = px * math.cos(lean) + py * math.sin(lean)
            ly = -px * math.sin(lean) + py * math.cos(lean)
            # Depth inside the slab and which way its nearest edge faces
            outside = np.full(px.shape, -1e9)
            face_x, face_y = np.zeros(px.shape), np.zeros(px.shape)
            for nx, ny, reach in rock["planes"]:
                d = lx * nx + ly * ny - reach
                closer = d > outside
                outside = np.where(closer, d, outside)
                face_x, face_y = np.where(closer, nx, face_x), np.where(closer, ny, face_y)
            # Cracks open and close once per loop; inside one the melt glows through
            gap = 0.55 + 0.9 * (0.5 - 0.5 * math.cos(math.tau * (turn + rock["open"])))
            crack = np.zeros(px.shape, dtype=bool)
            stem = None
            for tilt, offset in rock["breaks"]:
                nx, ny = math.cos(tilt), math.sin(tilt)
                across = lx * nx + ly * ny - offset
                d = gap - np.abs(across)
                if stem is None:
                    stem = across
                else:
                    d = np.where(stem > 0.0, d, -1e9)
                crack |= (d > 0.0) & (outside < 0.0)
                closer = d > outside
                outside = np.where(closer, d, outside)
                side = np.sign(across)
                face_x, face_y = np.where(closer, -nx * side, face_x), np.where(closer, -ny * side, face_y)
            depth = -outside
            inside = near & (depth > 0.0)
            lit = face_x + face_y < -0.25           # the edge faces up and left
            small = rock["radius"] < 3.5
            # The dark core sits toward the lower right, away from the lit edges
            core = depth > (1.9 if small else 2.6) + 0.22 * (-(lx + ly))
            shade = np.full(px.shape, ROCK_BODY, dtype=np.uint8)
            shade[core] = ROCK_CORE
            if not small:
                shade[(depth < 2.3) & lit] = ROCK_LIT
            shade[(depth < 1.15) & lit] = ROCK_EDGE
            shade[(depth < 1.15) & ~lit & (face_x + face_y > 0.5)] = ROCK_CORE
            rim = near & (depth <= 0.0) & (depth > -1.1) & ~crack
            # The glowing rim: brighter under the rock's lower right, where the melt wells up
            glow = np.where(face_x + face_y > 0.2, YELLOW, BRIGHT).astype(np.uint8)
            free = rim & (picture == CLEAR)
            picture[free] = glow[free]
            picture[near & crack] = YELLOW if gap > 1.0 else BRIGHT
            picture[inside] = shade[inside]
            key[free | (near & crack) | inside] = rock["key"]
        self.key = key
        return picture


def composite(melt, rocks):
    return np.where(rocks == CLEAR, melt, rocks)


def to_image(picture, colors):
    table = np.zeros((256, 4), dtype=np.uint8)
    for index, color in enumerate(colors):
        table[index] = tuple(color) + (255,)
    return Image.fromarray(table[picture], "RGBA")


def write_aseprite(path, layers, size, palette):
    """A minimal .aseprite: named RGBA layers (bottom first), one zlib cel per layer and frame."""
    def chunk(kind, data):
        return struct.pack("<IH", len(data) + 6, kind) + data

    def text(value):
        raw = value.encode("utf-8")
        return struct.pack("<H", len(raw)) + raw

    colors = b"".join(struct.pack("<H4B", 0, *color, 255) for color in palette)
    setup = [chunk(0x2019, struct.pack("<III8x", len(palette), 0, len(palette) - 1) + colors)]
    setup += [chunk(0x2004, struct.pack("<HHHHHHB3x", 3, 0, 0, 0, 0, 0, 255) + text(name)) for name, _ in layers]
    body = b""
    frame_count = len(layers[0][1])
    for number in range(frame_count):
        chunks = list(setup) if number == 0 else []
        for index, (_, frames) in enumerate(layers):
            chunks.append(chunk(0x2005, struct.pack("<HhhBHh5xHH", index, 0, 0, 255, 2, 0, size, size)
                                + zlib.compress(frames[number].tobytes())))
        data = b"".join(chunks)
        body += struct.pack("<IHHH2xI", len(data) + 16, 0xF1FA, len(chunks), FRAME_MS, len(chunks)) + data
    header = struct.pack("<IHHHHHIH8xB3xHBBhhHH84x", len(body) + 128, 0xA5E0, frame_count, size, size, 32,
                         1, FRAME_MS, 0, len(palette), 1, 1, 0, 0, TILE, TILE)
    path.write_bytes(header + body)


def write_previews(folder, melt_frames, rock_frames):
    """Views to judge the art by, in display colors: the melt, the rocks and both; a lake's worth
    of repeats; and the loop."""
    folder.mkdir(parents=True, exist_ok=True)
    size = melt_frames[0].shape[0]
    both = [composite(m, r) for m, r in zip(melt_frames, rock_frames)]
    backdrop = PALETTE + [(48, 48, 56)] * (256 - len(PALETTE))
    for name, image in (("melt", to_image(melt_frames[0], PALETTE)), ("rocks", to_image(rock_frames[0], backdrop)),
                        ("both", to_image(both[0], PALETTE))):
        image.resize((size * 4, size * 4), Image.NEAREST).save(folder / f"{name}.png")
    tile = to_image(both[0], PALETTE)
    lake = Image.new("RGBA", (size * 5, size * 5))
    for ty in range(5):
        for tx in range(5):
            lake.paste(tile, (tx * size, ty * size))
    lake.save(folder / "lake.png")
    shots = [to_image(picture, PALETTE).resize((size * 3, size * 3), Image.NEAREST) for picture in both]
    shots[0].save(folder / "loop.gif", save_all=True, duration=FRAME_MS, loop=0, append_images=shots[1:])
    strip = Image.new("RGBA", (size * 2 * 4, size * 2 * 2))
    for number, frame in enumerate(range(0, FRAMES, 4)):
        strip.paste(to_image(both[frame], PALETTE).resize((size * 2, size * 2), Image.NEAREST),
                    ((number % 4) * size * 2, (number // 4) * size * 2))
    strip.save(folder / "frames.png")


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--preview", type=Path, help="folder for enlarged preview images")
    args = parser.parse_args()

    stored = [stored_color(color) for color in PALETTE]
    for color, kept in zip(PALETTE, stored):
        back = tuple(round(c * 255.0) for c in shown_color(kept))
        print("display #%02x%02x%02x  stored #%02x%02x%02x  shader shows #%02x%02x%02x" % (color + kept + back))

    size = TILE * SPAN
    melt = Melt(size, layout_seed=11)
    rocks = Rocks(size, layout_seed=11, heat=melt.heat)
    melt_frames, rock_frames, keys = [], [], []
    for frame in range(FRAMES):
        melt_frames.append(melt.draw(frame))
        rock_frames.append(rocks.draw(frame))
        keys.append(np.where(rock_frames[-1] == CLEAR, melt.key, rocks.key))
    cover = np.mean([np.isin(frame, (ROCK_CORE, ROCK_BODY, ROCK_LIT, ROCK_EDGE)).mean() for frame in rock_frames])
    print("rocks cover %.1f%% of the surface" % (cover * 100.0))

    sheet = Image.new("RGBA", (size * COLS, size * ROWS), (0, 0, 0, 0))
    for number, (m, r, key) in enumerate(zip(melt_frames, rock_frames, keys)):
        cell = to_image(composite(m, r), stored)
        cell.putalpha(Image.fromarray(key, "L"))
        sheet.paste(cell, ((number % COLS) * size, (number // COLS) * size))
    sheet.save(BLOCKS / "lava.png", optimize=True)
    rock_cels = []
    for picture in rock_frames:
        cel = to_image(picture, stored + [(0, 0, 0)] * (256 - len(stored)))
        cel.putalpha(Image.fromarray(np.where(picture == CLEAR, 0, 255).astype(np.uint8), "L"))
        rock_cels.append(cel)
    write_aseprite(BLOCKS / "lava.aseprite",
                   [("melt", [to_image(m, stored) for m in melt_frames]), ("rocks", rock_cels)], size, stored)
    # The molten metals tint this one and draw it without the lava glow: one block of melt alone,
    # tiling by itself, in display colors
    to_image(Melt(TILE, layout_seed=5).draw(0), PALETTE).save(BLOCKS / "lava_still.png")
    print("wrote lava.png (%d frames of %dx%d), lava.aseprite, lava_still.png" % (FRAMES, size, size))

    if args.preview:
        write_previews(args.preview, melt_frames, rock_frames)


if __name__ == "__main__":
    main()
