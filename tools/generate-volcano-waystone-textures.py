"""Paint the five waystone palettes, carved panels and crystals at two texels per model unit."""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("hell_mobs", os.path.join(HERE, "generate-hell-mob-models.py"))
hell = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hell)

BLOCK_DIR = os.path.join(HERE, "..", "OpenGLTest", "assets", "textures", "blocks")

# The five glyphs are a sprout, a pick, wings, a split flame and a caldera.
REALMS = {
    "surface": ("333931 474d40 5d6552 747c61 909475 aaa88a", "224c49 318478 56c6a5 91efcd",
                ("..#..", "#.#.#", ".###.", "..#..", ".###.", "#.#.#", "..#..")),
    "underground": ("272535 383449 4b435a 60566c 776a7c 928492", "6f4730 bc8244 ecc16e ffe4a0",
                    (".###.", "#..##", "...#.", "..#..", ".#...", "#....", ".#...")),
    "sky": ("4a5b73 62758b 8093a4 9cabb5 bbc7c9 d6dbd6", "264361 36678b 5ca6c4 afddec",
            ("..#..", "#...#", "##.##", ".###.", "..#..", ".#.#.", "..#..")),
    "hell": ("301f26 48282a 5c3432 75413a 93584a ac7258", "732f24 b74e2d e77d44 ffc17b",
             ("..#..", ".##..", ".#..#", "#.#.#", "#...#", ".#.#.", "..#..")),
    "volcano": ("201e25 302b33 403741 514551 655665 81727a", "804121 c16932 ed9e47 ffda87",
                ("#.#.#", ".#.#.", ".....", ".###.", ".#.#.", "#...#", "#####"))
}


def ramp(colors):
    return [tuple(bytes.fromhex(c)) + (255,) for c in colors.split()]


def paint(realm, part):
    base, light, glyph = REALMS[realm]
    stone, glow = ramp(base), ramp(light)

    def texel(x, y):
        # The crystal's 10 by 10 sides and the 12 by 20 shaft are centered horizontally.
        if part == "runes_upper":
            u, v = x - 11, y - 16
            edge = min(u, 9 - u, v, 9 - v)
            if edge < 1:
                return glow[0]
            if edge == 1:
                return glow[2 if u + v < 10 else 1]
            return glow[3 if abs(2*u-9) + abs(2*v-9) <= 6 else 1]
        mark = (17 * (x // 4) + 7 * (y // 3) + x // 7 * (y // 2)) % 11
        shade = 3 + (mark < 3) - (mark > 7)
        if part == "runes":
            u, v = x - 11, y - 5
            if 0 <= u < 10 and 0 <= v < 14 and glyph[v // 2][u // 2] == "#":
                return glow[2 + ((u + v) % 3 == 0)]
            return stone[0 if x in (11, 20) or y in (3, 20) else 1]
        if y % 8 == 7:
            return stone[1]
        if y % 8 == 0:
            shade += 1
        if x in (7, 24) and y % 8 in (2, 3, 4):
            shade -= 1
        return stone[shade]
    return texel


def outputs():
    return [(os.path.join(BLOCK_DIR, f"waystone_{realm}_{part}.png"), hell.png_bytes(32, paint(realm, part)), False)
            for realm in REALMS for part in ("stone", "runes", "runes_upper")]


if __name__ == "__main__":
    hell.main(outputs)
