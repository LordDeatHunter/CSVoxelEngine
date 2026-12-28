"""
Writes the emissive masks: OpenGLTest/assets/textures/blocks_emissive/<tile>.png, items_emissive/<sprite>.png
and entities_emissive/<model>.png (an entity's skin is the first texture of its .bbmodel, embedded or beside it),
one per texture listed in MASKS below. A mask is white where the texel glows
and black where it does not; the engine reads its red channel (TextureAtlas.BuildEmissive). Each is picked
from the texture's own texels by a simple rule (warm and bright for flames and molten cracks, a hue for
gems and glyphs, brightness for specks), so it is placeholder art: logged in USER_TODO.md, and a mask the
user repaints by hand should be removed from MASKS so a rerun never overwrites it. A texture that glows
whole needs no mask at all (no file means all of it glows), so it is not listed.

Deterministic, standard library only (the PNG codec is inline). --check compares instead of writing and
exits 1 on any difference.
"""
import base64
import json
import os
import struct
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texture_folders  # a flat texture path finds the file in its group folder

HERE = os.path.dirname(os.path.abspath(__file__))
TEXTURES = os.path.join(HERE, "..", "OpenGLTest", "assets", "textures")
ENTITY_MODELS = os.path.join(HERE, "..", "OpenGLTest", "assets", "models", "entity")


def read_png(path):
    """The texels of an 8-bit non-interlaced PNG (RGBA, RGB, gray or palette) as rows of RGBA tuples."""
    with open(path, "rb") as f:
        data = f.read()
    pos, idat, plte, trns = 8, b"", None, None
    while pos < len(data):
        length, tag = struct.unpack(">I4s", data[pos:pos + 8])
        body = data[pos + 8:pos + 8 + length]
        if tag == b"IHDR":
            width, height, depth, color, _, _, interlace = struct.unpack(">IIBBBBB", body)
            assert depth == 8 and interlace == 0, path
        elif tag == b"PLTE":
            plte = body
        elif tag == b"tRNS":
            trns = body
        elif tag == b"IDAT":
            idat += body
        pos += 12 + length
    bpp = {6: 4, 2: 3, 3: 1, 4: 2, 0: 1}[color]
    raw = zlib.decompress(idat)
    stride = width * bpp
    prev = bytearray(stride)
    rows = []
    for y in range(height):
        kind = raw[y * (stride + 1)]
        line = bytearray(raw[y * (stride + 1) + 1:(y + 1) * (stride + 1)])
        for i in range(stride):
            left = line[i - bpp] if i >= bpp else 0
            up = prev[i]
            corner = prev[i - bpp] if i >= bpp else 0
            if kind == 1:
                line[i] = (line[i] + left) & 255
            elif kind == 2:
                line[i] = (line[i] + up) & 255
            elif kind == 3:
                line[i] = (line[i] + (left + up) // 2) & 255
            elif kind == 4:
                p = left + up - corner
                pa, pb, pc = abs(p - left), abs(p - up), abs(p - corner)
                line[i] = (line[i] + (left if pa <= pb and pa <= pc else up if pb <= pc else corner)) & 255
        row = []
        for x in range(width):
            px = line[x * bpp:(x + 1) * bpp]
            if color == 6:
                row.append(tuple(px))
            elif color == 2:
                row.append((px[0], px[1], px[2], 255))
            elif color == 0:
                row.append((px[0], px[0], px[0], 255))
            elif color == 4:
                row.append((px[0], px[0], px[0], px[1]))
            else:
                index = px[0]
                alpha = trns[index] if trns and index < len(trns) else 255
                row.append((plte[index * 3], plte[index * 3 + 1], plte[index * 3 + 2], alpha))
        rows.append(row)
        prev = line
    return rows


def read_texels(data):
    """read_png over bytes already in memory (an embedded skin)."""
    import tempfile
    with tempfile.NamedTemporaryFile(suffix=".png", delete=False) as f:
        f.write(data)
    try:
        return read_png(f.name)
    finally:
        os.remove(f.name)


def entity_skin(name):
    """The skin of assets/models/entity/<name>.bbmodel: its first texture with a source, a data URI or a file
    beside the model, as BbmodelLoader reads it."""
    with open(os.path.join(ENTITY_MODELS, name + ".bbmodel"), encoding="utf-8") as f:
        project = json.load(f)
    source = next(t["source"] for t in project["textures"] if t.get("source"))
    if source.startswith("data:"):
        return read_texels(base64.b64decode(source.split(",", 1)[1]))
    return read_png(os.path.join(ENTITY_MODELS, source))


def png_bytes(rows):
    """Minimal RGBA8 PNG: IHDR, one IDAT (filter 0 on every row, zlib level 9), IEND."""
    height, width = len(rows), len(rows[0])

    def chunk(tag, body):
        return struct.pack(">I", len(body)) + tag + body + struct.pack(">I", zlib.crc32(tag + body) & 0xFFFFFFFF)

    raw = b"".join(b"\x00" + bytes(c for texel in row for c in texel) for row in rows)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def luma(r, g, b):
    return 0.2126 * r + 0.7152 * g + 0.0722 * b


def saturation(r, g, b):
    hi, lo = max(r, g, b), min(r, g, b)
    return 0.0 if hi == 0 else (hi - lo) / hi


# The rules: each takes the texel's (r, g, b) and returns whether it glows.
def warm(min_luma, min_warmth=60):
    """Flames, embers, molten cracks: bright, and far more red than blue."""
    return lambda r, g, b: luma(r, g, b) >= min_luma and r >= g and r - b >= min_warmth


def bright(min_luma):
    """Specks and panes: anything at least this bright."""
    return lambda r, g, b: luma(r, g, b) >= min_luma


def vivid(min_saturation, min_luma):
    """Glyphs and gems on a gray ground: saturated and bright enough."""
    return lambda r, g, b: saturation(r, g, b) >= min_saturation and luma(r, g, b) >= min_luma


def fiery(min_red, max_green):
    """A flame among gold: strongly red, with too little green to be the gold around it."""
    return lambda r, g, b: r >= min_red and g <= max_green and r - b >= 80


def bluish(min_lead, min_luma):
    """Blue and cyan gems and caps: blue leads red by at least min_lead."""
    return lambda r, g, b: b - r >= min_lead and luma(r, g, b) >= min_luma


# (folder, texture, rule). Blocks name their atlas tile; items their sprite.
# Restrict the charms to their luminous inlays so brass, leather and chain stay unlit.
CHARM_FIRE = {(224, 92, 59), (255, 147, 80), (255, 215, 123), (255, 245, 200)}


def charm_fire(r, g, b):
    return (r, g, b) in CHARM_FIRE


RED_EYES = fiery(150, 80)

MASKS = [
    ("blocks", "torch", lambda r, g, b: r >= 230),
    ("blocks", "lantern_lit", bright(150)),
    # The glass of the burning lantern, whose tile is a copy of lantern.png
    ("blocks", "lantern_burning", bright(170)),
    ("blocks", "glow_mushroom", bluish(40, 90)),
    # Grove masks and glow moss are painted alongside the tiles.
    ("blocks", "ember_bloom", warm(110)),
    ("blocks", "crystal_log_side", bright(150)),
    ("blocks", "crystal_log_top", bright(150)),
    ("blocks", "charred_log_side", vivid(0.6, 40)),
    ("blocks", "charred_log_top", vivid(0.6, 40)),
    ("blocks", "magma_block", warm(120, 90)),
    ("blocks", "tower_altar_top", bluish(60, 90)),
    # The lit facets of the crystals only, never their dark outline or the stone
    ("blocks", "frostburn_ore", bluish(20, 120)),
    # The cold flame, not the pane behind it
    ("blocks", "igloo_lamp", lambda r, g, b: (r, g, b) in ((58, 156, 240), (134, 228, 250), (228, 252, 255))),
    ("blocks", "waystone_surface_runes", lambda r, g, b: g >= 130),
    ("blocks", "waystone_surface_runes_upper", lambda r, g, b: g >= 130),
    ("blocks", "waystone_hell_runes", lambda r, g, b: r >= 180),
    ("blocks", "waystone_hell_runes_upper", lambda r, g, b: r >= 180),
    ("blocks", "waystone_sky_runes", lambda r, g, b: b >= 190),
    ("blocks", "waystone_sky_runes_upper", lambda r, g, b: b >= 190),
    ("blocks", "waystone_underground_runes", lambda r, g, b: r >= 160),
    ("blocks", "waystone_underground_runes_upper", lambda r, g, b: r >= 160),
    ("blocks", "waystone_volcano_runes", lambda r, g, b: r >= 180),
    ("blocks", "waystone_volcano_runes_upper", lambda r, g, b: r >= 180),
    ("blocks", "waystone_pyramid_runes", lambda r, g, b: r >= 210),
    ("blocks", "waystone_pyramid_runes_upper", lambda r, g, b: r >= 210),
    ("blocks", "waystone_desert_runes", lambda r, g, b: g >= 180),
    ("blocks", "waystone_desert_runes_upper", lambda r, g, b: g >= 180),
    ("blocks", "waystone_jungle_runes", lambda r, g, b: g >= 170),
    ("blocks", "waystone_jungle_runes_upper", lambda r, g, b: g >= 170),
    ("items", "ember_heart", warm(140)),
    ("items", "ember_shard", warm(120)),
    ("items", "ember_charm", charm_fire),
    ("items", "fire_charm", charm_fire),
    ("items", "firebolt", warm(60)),
    ("items", "wisp_ember", warm(60)),
    ("items", "wisp_charm", charm_fire),
    ("items", "crystal_staff", bluish(40, 120)),
    ("items", "wooden_staff", bright(185)),
    ("entities", "magma_elemental", warm(150)),
    ("entities", "magmaborn", warm(130)),
    ("entities", "ashcaller", warm(140)),
    ("entities", "cinder_knight", lambda r, g, b: r >= 244 and g >= 120),
    ("entities", "cinderwitch", warm(140)),
    ("entities", "scorchback", lambda r, g, b: r == 255 and g >= 160),
    ("entities", "fire_salamander", warm(50)),
    ("entities", "fire_wisp", warm(50)),
    ("entities", "crystal_snail", lambda r, g, b: g >= 155 and b > r + 80 and g > r + 50),
    ("entities", "cloudgolem", lambda r, g, b: g - r >= 80 and b > 200),
    ("entities", "hellbrute", lambda r, g, b: r == 255 and b < 120),
    ("entities", "shardling", bright(190)),
    ("entities", "sporeling", lambda r, g, b: g > r and g >= 230),
    ("entities", "jellyfish", vivid(0.45, 120)),
    ("entities", "skeleton", fiery(210, 80)),
    ("entities", "skeleton_warrior", fiery(210, 80)),
    ("entities", "skeleton_king", fiery(150, 80)),
    ("entities", "spider", RED_EYES),
    ("entities", "spider_broodmother", lambda r, g, b: RED_EYES(r, g, b) or g >= 180 and g > r),
]

WHITE = (255, 255, 255, 255)
BLACK = (0, 0, 0, 255)


def mask_of(source, rule):
    return [[WHITE if a > 0 and rule(r, g, b) else BLACK for (r, g, b, a) in row] for row in source]


def outputs():
    for folder, name, rule in MASKS:
        source = entity_skin(name) if folder == "entities" else read_png(os.path.join(TEXTURES, folder, name + ".png"))
        rows = mask_of(source, rule)
        lit = sum(texel == WHITE for row in rows for texel in row)
        if lit == 0:
            raise SystemExit(f"{folder}/{name}: the rule picks no texel")
        yield os.path.join(TEXTURES, folder + "_emissive", name + ".png"), png_bytes(rows), lit


def main():
    check = "--check" in sys.argv[1:]
    stale = False
    for path, data, lit in outputs():
        rel = os.path.relpath(path, os.path.join(HERE, ".."))
        if check:
            same = os.path.exists(path) and open(path, "rb").read() == data
            stale |= not same
            print(("ok    " if same else "STALE ") + rel)
            continue
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "wb") as f:
            f.write(data)
        print(f"wrote {rel} ({lit} glowing texels)")
    sys.exit(1 if stale else 0)


if __name__ == "__main__":
    main()
