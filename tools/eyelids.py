"""Eyelids for a mob that sleeps, added to its finished Blockbench project: the one helper of every model generator that has
a sleeper, for its own rigs (lowpoly_kit.py, through mob_rig_kit.save) and for generate-hell-mob-models.py's alike. Writes
nothing by itself.

A lid is a box a little larger than the eye, in a group of its own (LidR, LidL) that turns about the middle of the eye. At
rest it is half that size, so it lies inside the eyeball: no clip but the one it sleeps in has to know about it. That clip
scales it to its full size, which covers the eye from every side. While one clip blends into the other the lid grows out of
the eye itself, so it never floats before the face, and a waking animal's eyes are open well before it is on its feet.
"""
import base64
import io
import math
import uuid

SHUT = 2.0  # the scale of a shut lid; at rest it is modeled that much smaller

# Corner bits (x, y, z) of each face, clockwise from its top left as seen from outside
FACES = {"north": ((1, 1, 0), (0, 1, 0), (0, 0, 0), (1, 0, 0)), "south": ((0, 1, 1), (1, 1, 1), (1, 0, 1), (0, 0, 1)),
         "east": ((1, 1, 1), (1, 1, 0), (1, 0, 0), (1, 0, 1)), "west": ((0, 1, 0), (0, 1, 1), (0, 0, 1), (0, 0, 0)),
         "up": ((0, 1, 0), (1, 1, 0), (1, 1, 1), (0, 1, 1)), "down": ((0, 0, 1), (1, 0, 1), (1, 0, 0), (0, 0, 0))}


def close(project, lo, hi, colors, margin=0.1, density=2, bone="Head", clip="sleep", roll=0.0):
    """Gives both eyes a lid the clip shuts, and returns the texels of its paint: {(x, y): (r, g, b)}. An embedded skin is
    painted here; a skin in a file of its own is the caller's to paint.

    lo, hi: the box of the right eye (+X) in model space, drawn on into the head where the eye is only a thin plate, for
    the lid grows from its middle. colors: the lash line, then the fur round the eye from dark to light, four hex colors.
    density: texels to a model unit. roll: the degrees the right eye is turned about Z, as the eye's own box is."""
    middle = [(a + b) / 2 for a, b in zip(lo, hi)]
    half = [(b - a) / 2 + margin for a, b in zip(lo, hi)]
    assert all(h / SHUT < h - margin for h in half), project["name"] + ": the open lid would stand out of the eye"
    sizes = {face: (_texels(half[2 if face in ("east", "west") else 0], density),
                    _texels(half[2 if face in ("up", "down") else 1], density)) for face in FACES}
    places, texels = _paint(project, sizes, [tuple(bytes.fromhex(c)) for c in colors.split()])

    groups = {g["uuid"]: g for g in project.get("groups", [])}
    parent = _find(project["outliner"], groups, bone)
    animators = next(a for a in project["animations"] if a["name"] == clip)["animators"]
    length = next(a for a in project["animations"] if a["name"] == clip)["length"]
    for side, s in (("R", 1), ("L", -1)):
        name = "Lid" + side
        assert _find(project["outliner"], groups, name) is None, project["name"] + " has a " + name + " already"
        origin = [round(middle[0] * s, 4), round(middle[1], 4), round(middle[2], 4)]
        element, node = _id(project, name, "element"), _id(project, name, "bone")
        project["elements"].append(_box(element, origin, half, s, roll, places))
        group = {"name": name, "origin": origin, "color": 0, "uuid": node, "export": True, "mirror_uv": False,
                 "isOpen": False, "locked": False, "visibility": True, "autouv": 0, "rotation": [0, 0, 0]}
        if groups:
            project["groups"].append(group)
            parent["children"].append({"uuid": node, "isOpen": False, "children": [element]})
        else:
            parent["children"].append({**group, "children": [element]})
        animators[node] = {"name": name, "type": "bone", "keyframes": [
            {"channel": "scale", "data_points": [dict.fromkeys("xyz", "%g" % SHUT)], "uuid": _id(project, name, clip, n),
             "time": time, "color": -1, "interpolation": "linear"} for n, time in enumerate((0, length))]}
    return texels


def _id(project, *key):
    return str(uuid.uuid5(uuid.NAMESPACE_URL, "voxelengine/%s/%s" % (project["name"], "/".join(map(str, key)))))


def _texels(half, density):
    return max(1, math.ceil(half * 2 * density - 1e-6))


def _find(nodes, groups, name):
    for node in nodes:
        if isinstance(node, dict):
            if groups.get(node["uuid"], node).get("name") == name:
                return node
            found = _find(node["children"], groups, name)
            if found:
                return found
    return None


def _box(element, origin, half, s, roll, places):
    vertices = {}
    for corner in range(8):
        bits = corner & 1, corner >> 1 & 1, corner >> 2
        vertices[str(corner)] = [round((2 * bit - 1) * h / SHUT, 5) for bit, h in zip(bits, half)]
    faces = {}
    for face, corners in FACES.items():
        # The left lid is the right one seen in a mirror, on the same texels
        if s < 0:
            corners = [(1 - x, y, z) for x, y, z in corners]
            face = {"east": "west", "west": "east"}.get(face, face)
        x, y, w, h = places[face if s > 0 else {"east": "west", "west": "east"}.get(face, face)]
        ids = [str(a + 2 * b + 4 * c) for a, b, c in corners]
        uv = dict(zip(ids, ([x, y], [x + w, y], [x + w, y + h], [x, y + h])))
        faces[face] = {"vertices": ids if s > 0 else ids[::-1], "uv": uv, "texture": 0}
    return {"name": "lid", "uuid": element, "type": "mesh", "origin": origin, "rotation": [0, 0, roll * s],
            "vertices": vertices, "faces": faces}


def _paint(project, sizes, colors):
    """Finds the lid room among the texels no face shows and paints it there: {face: (x, y, w, h)} and the texels."""
    width, height = project["resolution"]["width"], project["resolution"]["height"]
    taken = set()
    for element in project["elements"]:
        for face in element.get("faces", {}).values():
            uv = face["uv"]
            points = list(uv.values()) if isinstance(uv, dict) else [uv[:2], uv[2:]]
            (x0, x1), (y0, y1) = ((math.floor(min(axis)), math.ceil(max(axis))) for axis in zip(*points))
            taken.update((x, y) for y in range(y0, y1) for x in range(x0, x1))
    texture = project["textures"][0]
    image = None
    if texture["source"].startswith("data:"):
        from PIL import Image
        image = Image.open(io.BytesIO(base64.b64decode(texture["source"].split(",", 1)[1]))).convert("RGBA")
        pixels = image.load()
        taken.update((x, y) for y in range(height) for x in range(width) if pixels[x, y][3])

    w, h = sum(size[0] for size in sizes.values()), max(size[1] for size in sizes.values())
    left, top = next((x, y) for y in range(height - h + 1) for x in range(width - w + 1)
                     if all((x + i, y + j) not in taken for j in range(h) for i in range(w)))
    places, texels = {}, {}
    for face, (fw, fh) in sizes.items():
        places[face] = left, top, fw, fh
        for y in range(fh):
            for x in range(fw):
                texels[left + x, top + y] = colors[_tone(face, x, y, fh)]
        left += fw
    if image:
        for at, color in texels.items():
            pixels[at] = (*color, 255)
        png = io.BytesIO()
        image.save(png, "PNG")
        texture["source"] = "data:image/png;base64," + base64.b64encode(png.getvalue()).decode("ascii")
    return places, texels


def _tone(face, x, y, h):
    """0 the lash line along the lower edge, 3 the fold the light falls on along the upper one, soft fur between."""
    if face == "down" or face != "up" and y == h - 1 and h > 1:
        return 0
    if face == "up" or y == 0:
        return 3 if (x + y) % 3 else 2
    return 1 if y == h - 2 and h > 3 or (x * 5 + y * 3) % 7 == 0 else 2
