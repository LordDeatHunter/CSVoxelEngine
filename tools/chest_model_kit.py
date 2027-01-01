"""Builds a chest that has a model of its own (block JSON ``chest.model``) out of painted boxes.

A chest is a list of boxes in model pixels: x and z run -8..8 around the middle of the cell, y stands on 0, the front is
-Z. Every visible face gets a canvas of two texels per pixel, painted by the material the box is made of, and the canvases
are packed into 32 x 32 squares of one skin without crossing a square's edge. That one packing serves both forms a chest
is drawn in: the Blockbench model of the world chest (groups Base and Lid, the clips of the shared chest model) reads the
skin, and the static twin of the icon, the held block and the drops reads the same squares as block tiles.
"""
import base64
import io
import json
import uuid

from PIL import Image

FACES = ("north", "south", "west", "east", "up", "down")
SIDES = ("north", "south", "west", "east")
TILE = 32


def ramp(text):
    return [tuple(int(c[i:i + 2], 16) for i in (0, 2, 4)) + (255,) for c in text.split()]


class Canvas:
    """One face's texels; writes outside it are dropped, so a motif may hang over the edge."""

    def __init__(self, width, height, color):
        self.w, self.h = width, height
        self.img = Image.new("RGBA", (width, height), color)

    def put(self, x, y, color):
        if 0 <= x < self.w and 0 <= y < self.h:
            self.img.putpixel((int(x), int(y)), color)

    def rect(self, x0, y0, x1, y1, color):
        for y in range(y0, y1):
            for x in range(x0, x1):
                self.put(x, y, color)

    def motif(self, rows, colors, cx=None, cy=None):
        """Stamps rows of digits (indices into colors, '.' is clear), centered on the canvas unless placed."""
        width, height = len(rows[0]), len(rows)
        left = (self.w - width) // 2 if cx is None else cx - width // 2
        top = (self.h - height) // 2 if cy is None else cy - height // 2
        for y, row in enumerate(rows):
            for x, mark in enumerate(row):
                if mark != ".":
                    self.put(left + x, top + y, colors[int(mark)])


# --- Materials: each takes a canvas size, the face and a seed, and returns the painted canvas ---

def metal(pal, tone=0):
    """Rolled plate: a broad midtone with short stepped reflections, a lit top and left edge, a shaded bottom and right."""
    def paint(w, h, face, seed):
        c = Canvas(w, h, pal[4 + tone])
        for y in range(h):
            for x in range(w):
                band = (x + y // 2 + seed * 7) % 26
                run = (y // 3 + seed) % 4
                shade = 4
                if band < 5 and run != 3:
                    shade = 5
                elif 13 <= band < 17 and run != 1:
                    shade = 3
                c.put(x, y, pal[max(0, min(6, shade + tone))])
        edge(c, pal, tone)
        return c
    return paint


def hammered(pal, tone=0):
    """Beaten metal: an even midtone dented by the hammer, each dent dark on its lit side and bright below."""
    def paint(w, h, face, seed):
        c = Canvas(w, h, pal[4 + tone])
        for y in range(h):
            for x in range(w):
                row = (y + seed) // 5
                dx, dy = (x + row * 3 + seed * 2) % 6, (y + seed) % 5
                if (dx, dy) in ((1, 1), (2, 1)):
                    c.put(x, y, pal[3 + tone])
                elif (dx, dy) in ((2, 3), (3, 3), (3, 2)):
                    c.put(x, y, pal[5 + tone])
        edge(c, pal, tone)
        return c
    return paint


def edge(c, pal, tone=0):
    """The bevel of a plate; a strip too thin for one keeps only its lit top and dark foot."""
    lit, dark = pal[max(0, min(6, 6 + tone))], pal[max(0, 2 + tone)]
    for x in range(c.w):
        if c.h > 1:
            c.put(x, c.h - 1, dark)
        if c.h > 2:
            c.put(x, 0, lit)
    if c.w > 5 and c.h > 2:
        for y in range(1, c.h - 1):
            c.put(0, y, pal[max(0, min(6, 5 + tone))])
            c.put(c.w - 1, y, dark)


def rivet(c, x, y, pal):
    c.put(x, y, pal[6])
    c.put(x + 1, y, pal[4])
    c.put(x, y + 1, pal[3])
    c.put(x + 1, y + 1, pal[1])


def riveted(pal, step=8, tone=0):
    """A plate with a rivet in each corner and along its long edges."""
    base = metal(pal, tone)

    def paint(w, h, face, seed):
        c = base(w, h, face, seed)
        if w < 7 or h < 5:
            if h >= 10:
                for y in (3, h - 5):
                    rivet(c, w // 2 - 1, y, pal)
            elif w >= 10:
                for x in (3, w - 5):
                    rivet(c, x, h // 2 - 1, pal)
            return c
        count = max(1, round((w - 6) / step))
        for i in range(count + 1):
            x = 2 + round(i * (w - 6) / count)
            rivet(c, x, 2, pal)
            if h >= 9:
                rivet(c, x, h - 4, pal)
        return c
    return paint


def sunken(pal, border=3, field=None, tone=-1):
    """A raised frame around a sunk field, which may be of another ramp."""
    frame = metal(pal)
    field = field or pal
    inner = metal(field, tone)

    def paint(w, h, face, seed):
        c = frame(w, h, face, seed)
        iw, ih = w - 2 * border, h - 2 * border
        if iw < 4 or ih < 3:
            return c
        c.img.paste(inner(iw, ih, face, seed + 1).img, (border, border))
        for x in range(border, w - border):
            c.put(x, border, pal[1])
            c.put(x, h - border - 1, field[max(0, 5 + tone)])
        for y in range(border, h - border):
            c.put(border, y, pal[1])
            c.put(w - border - 1, y, field[max(0, 5 + tone)])
        return c
    return paint


def boards(pal, height=6, upright=False):
    """Planks: a dark seam between boards, a lit upper arris, grain in long broken streaks and a joint here and there."""
    def paint(w, h, face, seed):
        along, across = (h, w) if upright else (w, h)
        c = Canvas(w, h, pal[3])
        for v in range(across):
            board, line = divmod(v, height)
            for u in range(along):
                grain = (u + board * 11 + seed * 5) % 19
                shade = 3
                if line == height - 1:
                    shade = 0
                elif line == 0:
                    shade = 5
                elif line == 2 and grain < 9:
                    shade = 2
                elif line == 3 and 11 <= grain < 16:
                    shade = 4
                elif line == 1 and 4 <= grain < 8:
                    shade = 4
                if (u - board * 9 - seed * 3) % 23 == 7 and line != height - 1:
                    shade = 1
                c.put(*((v, u) if upright else (u, v)), pal[shade])
        return c
    return paint


def lining(pal):
    """The inside of a chest: dark, with a faint seam."""
    def paint(w, h, face, seed):
        c = Canvas(w, h, pal[1])
        for y in range(h):
            for x in range(w):
                if y % 6 == 5:
                    c.put(x, y, pal[0])
                elif (x * 3 + y * 7 + seed) % 17 < 2:
                    c.put(x, y, pal[2])
        return c
    return paint


# --- The chest ---

class Chest:
    """The boxes of one chest. ``hinge`` is where its lid turns: the height of the seam and the back edge."""

    def __init__(self, name, hinge, fill):
        self.name, self.hinge, self.fill = name, hinge, fill
        self.boxes = []

    def box(self, part, lo, hi, paint, skip="", inner="", lined=None, turn=None, faces=None):
        """One box. ``skip`` names faces nobody sees, ``inner`` those only an open lid shows (first letters: n s w e u d),
        ``turn`` is (axis, degrees, origin), ``faces`` paints single faces with something else."""
        self.boxes.append({"part": part, "lo": lo, "hi": hi, "paint": paint, "skip": skip, "inner": inner, "lined": lined,
                           "turn": turn, "faces": faces or {}, "seed": len(self.boxes)})

    def tub(self, part, lo, hi, paint, lined, wall=1, lid=False, faces=None, cap=None):
        """A hollow box open at the top (the body) or, for ``lid``, at the bottom."""
        (x0, y0, z0), (x1, y1, z1) = lo, hi
        faces = faces or {}
        rim = "d" if lid else "u"
        shut = "u" if lid else "d"
        w0, w1 = (y0, y1 - wall) if lid else (y0 + wall, y1)
        slab = (lo, (x1, y0 + wall, z1)) if not lid else ((x0, y1 - wall, z0), hi)
        # The slab: the floor of the body or the top of the lid
        self.box(part, *slab, cap or paint, inner="d" if lid else "u", lined=lined)
        for name, a, b, inward, hidden in (
                ("north", (x0, w0, z0), (x1, w1, z0 + wall), "s", shut),
                ("south", (x0, w0, z1 - wall), (x1, w1, z1), "n", shut),
                ("west", (x0, w0, z0 + wall), (x0 + wall, w1, z1 - wall), "e", shut + "ns"),
                ("east", (x1 - wall, w0, z0 + wall), (x1, w1, z1 - wall), "w", shut + "ns")):
            self.box(part, a, b, paint, skip=hidden, inner=inward + rim, lined=lined,
                     faces={name: faces[name]} if name in faces else None)

    # Every face to draw: (box, face, canvas, whether only an open lid shows it)
    def _faces(self):
        for box in self.boxes:
            size = [round(2 * (box["hi"][i] - box["lo"][i])) for i in range(3)]
            for face in FACES:
                if face[0] in box["skip"]:
                    continue
                w, h = {"n": (0, 1), "s": (0, 1), "w": (2, 1), "e": (2, 1), "u": (0, 2), "d": (0, 2)}[face[0]]
                hidden = face[0] in box["inner"]
                paint = box["lined"] if hidden else box["faces"].get(face, box["paint"])
                yield box, face, paint(max(1, size[w]), max(1, size[h]), face, box["seed"]), hidden

    def build(self):
        """Packs the faces. Returns the skin, the squares the static twin uses and both models' element lists."""
        faces = list(self._faces())
        squares, placed = [], {}

        def place(canvas, first):
            key = (canvas.w, canvas.h, canvas.img.tobytes())
            if key in placed:
                return placed[key]
            for index in range(first, len(squares) + 1):
                if index == len(squares):
                    squares.append({"img": self._backing(), "shelves": []})
                square = squares[index]
                at = self._shelf(square["shelves"], canvas.w, canvas.h)
                if at is None:
                    continue
                square["img"].paste(canvas.img, at)
                placed[key] = (index, *at)
                return placed[key]

        spots = {}
        shown = sorted((f for f in faces if not f[3]), key=lambda f: (-f[2].h, -f[2].w))
        for box, face, canvas, _ in shown:
            spots[id(box), face] = (*place(canvas, 0), canvas)
        tiles = len(squares)
        for box, face, canvas, _ in sorted((f for f in faces if f[3]), key=lambda f: (-f[2].h, -f[2].w)):
            spots[id(box), face] = (*place(canvas, 0 if (canvas.w, canvas.h, canvas.img.tobytes()) in placed else tiles), canvas)

        rows = 4 if len(squares) <= 16 else 8
        assert len(squares) <= 4 * rows, f"{self.name} needs {len(squares)} squares"
        skin = Image.new("RGBA", (4 * TILE, rows * TILE))
        for index, square in enumerate(squares):
            skin.paste(square["img"], (index % 4 * TILE, index // 4 * TILE))
        return Built(self, skin, [s["img"] for s in squares[:tiles]], spots, {(id(b), f): h for b, f, _, h in faces})

    # An unused corner of a square wears the chest's own metal: break debris shows whole squares
    def _backing(self):
        return self.fill(TILE, TILE, "north", 3).img.copy()

    @staticmethod
    def _shelf(shelves, w, h):
        for shelf in shelves:
            if h <= shelf["h"] and shelf["x"] + w <= TILE:
                at = shelf["x"], shelf["y"]
                shelf["x"] += w
                return at
        top = shelves[-1]["y"] + shelves[-1]["h"] if shelves else 0
        if top + h > TILE or w > TILE:
            return None
        shelves.append({"y": top, "h": h, "x": w})
        return 0, top

    def bounds(self):
        """The block's hitbox in blocks: the boxes that stand straight, held inside the cell."""
        straight = [b for b in self.boxes if b["turn"] is None]
        lo = [min(b["lo"][i] for b in straight) + (8 if i != 1 else 0) for i in range(3)]
        hi = [max(b["hi"][i] for b in straight) + (8 if i != 1 else 0) for i in range(3)]
        return [max(0, v / 16) for v in lo], [min(1, v / 16) for v in hi]


class Built:
    """A packed chest and the files it becomes."""

    def __init__(self, chest, skin, tiles, spots, inner):
        self.chest, self.skin, self.tiles, self.spots, self.inner = chest, skin, tiles, spots, inner

    def _id(self, *what):
        return str(uuid.uuid5(uuid.NAMESPACE_URL, "/".join(["voxelite-chest", self.chest.name, *map(str, what)])))

    def bbmodel(self, shared):
        """The Blockbench project. ``shared`` is the parsed shared chest model, whose three clips it plays."""
        elements, children = [], {"Base": [], "Lid": []}
        for number, box in enumerate(self.chest.boxes):
            faces = {}
            for face in FACES:
                spot = self.spots.get((id(box), face))
                if spot is None:
                    faces[face] = {"uv": [0, 0, 0, 0], "texture": None}
                    continue
                index, x, y, canvas = spot
                u, v = (index % 4 * TILE + x) / 2, (index // 4 * TILE + y) / 2
                faces[face] = {"uv": [u, v, u + canvas.w / 2, v + canvas.h / 2], "texture": 0}
            element = {"name": f"{box['part'].lower()}_{number}", "box_uv": False, "type": "cube", "from": list(box["lo"]),
                       "to": list(box["hi"]), "origin": [0, 0, 0], "faces": faces, "uuid": self._id("box", number)}
            if box["turn"]:
                axis, angle, origin = box["turn"]
                element["origin"] = list(origin)
                element["rotation"] = [angle if axis == a else 0 for a in "xyz"]
            elements.append(element)
            children[box["part"]].append(element["uuid"])

        base, lid = self._id("Base"), self._id("Lid")
        old = {g["name"]: g["uuid"] for g in shared["groups"]}
        renamed = json.dumps(shared["animations"]).replace(old["Base"], base).replace(old["Lid"], lid)
        height, back = self.chest.hinge
        groups = [{"name": "Base", "uuid": base, "origin": [0, 0, 0], "rotation": [0, 0, 0]},
                  {"name": "Lid", "uuid": lid, "origin": [0, height, back], "rotation": [0, 0, 0]}]
        png = io.BytesIO()
        self.skin.save(png, "PNG")
        name = f"chest_{self.chest.name}.png"
        return {"meta": {"format_version": "5.0", "model_format": "free", "box_uv": False}, "name": f"chest_{self.chest.name}",
                "resolution": {"width": self.skin.width // 2, "height": self.skin.height // 2}, "elements": elements,
                "groups": groups,
                "outliner": [{"uuid": base, "isOpen": True,
                              "children": [{"uuid": lid, "isOpen": True, "children": children["Lid"]}, *children["Base"]]}],
                "textures": [{"name": name, "id": "0", "width": self.skin.width, "height": self.skin.height,
                              "uv_width": self.skin.width // 2, "uv_height": self.skin.height // 2, "uuid": self._id("skin"),
                              "source": "data:image/png;base64," + base64.b64encode(png.getvalue()).decode()}],
                "animations": json.loads(renamed)}

    def tile_name(self, index):
        return f"chest_{self.chest.name}_{index}"

    def twin(self):
        """The static block model: the shut chest, without the faces only an open lid shows."""
        elements = []
        for box in self.chest.boxes:
            faces = {}
            for face in FACES:
                spot = self.spots.get((id(box), face))
                if spot is None or self.inner[id(box), face]:
                    continue
                index, x, y, canvas = spot
                faces[face] = {"uv": [x / 2, y / 2, (x + canvas.w) / 2, (y + canvas.h) / 2], "texture": f"#{index}"}
            if not faces:
                continue
            element = {"from": [box["lo"][0] + 8, box["lo"][1], box["lo"][2] + 8],
                       "to": [box["hi"][0] + 8, box["hi"][1], box["hi"][2] + 8], "faces": faces}
            if box["turn"]:
                axis, angle, origin = box["turn"]
                element["rotation"] = {"axis": axis, "angle": angle, "origin": [origin[0] + 8, origin[1], origin[2] + 8]}
            elements.append(element)
        textures = {str(i): self.tile_name(i) for i in range(len(self.tiles))}
        return {"textures": {"particle": "#0", **textures}, "elements": elements}
