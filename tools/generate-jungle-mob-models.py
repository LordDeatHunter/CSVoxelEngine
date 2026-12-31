"""Deterministic generator of both stalkers and the venom spitter: rig, clips and skin.

Writes, under OpenGLTest/assets/models/entity:
  jungle_stalker.bbmodel + jungle_stalker.png    a big dark jungle cat that stalks, crouches and pounces
  frost_stalker.bbmodel + frost_stalker.png      its winter cousin with a deeper ruff and a brush tail
  venom_spitter.bbmodel                           a squat poison toad that hops and spits venom

The UV, PNG, JSON and clip machinery is the critter generator's (tools/generate-critter-models.py, itself on the hell
mobs' generator), loaded from that file: no randomness and no image library, so re-running reproduces the generated files byte
for byte. Run from the repo root:
    python -I tools/generate-jungle-mob-models.py           (keeps the hand-painted toad skin)
    python -I tools/generate-jungle-mob-models.py --check   (exit 1 if any file differs)

Rigs. All face -Z, stand with their feet on y = 0 (16 px = 1 block), and keep the six groups
EntityContract.HumanoidParts asks for (ArmR/ArmL the forelegs, LegR/LegL the hind legs), everything under Torso.
  both stalkers   Neck > Head with EarR/EarL; Tail > TailTip; ArmLowerR/L and LegLowerR/L under the legs.
  venom_spitter   Head with Jaw under it; LegLowerR/L (the long hind feet) under the hind legs.

Clips. All have idle, walk, hurt, death and spawn.
  both stalkers   run, crouch (the telegraph before a pounce, held low), pounce ("impact" where the paws land)
  venom_spitter   spit ("release" as the glob leaves the mouth)
"""
import importlib.util
import os

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("critters", os.path.join(HERE, "generate-critter-models.py"))
critters = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(critters)
hell = critters.hell

Clip, v, hash2 = hell.Clip, hell.v, hell.hash2
pair, sides, both_parents = critters.pair, critters.sides, critters.both_parents
both, hold = critters.both, critters.hold
front_dist = critters.front_dist


# ---- the stalkers --------------------------------------------------------------------------------

# Shared bone names and pivots keep the entire prowl and pounce cycle in sync.
STALKER = {
    "uuid": 0x8C,
    "skin": 256, "texels_per_unit": 2,
    "bones": ("Torso", "Neck", "Head", "EarR", "EarL", "Tail", "TailTip", "ArmR", "ArmL", "ArmLowerR", "ArmLowerL",
              "LegR", "LegL", "LegLowerR", "LegLowerL"),
    "parents": {"Neck": "Torso", "Head": "Neck", "Tail": "Torso", "TailTip": "Tail", **both_parents("Ear", "Head"),
                **both_parents("Arm", "Torso"), **both_parents("ArmLower", "Arm", paired_parent=True),
                **both_parents("Leg", "Torso"), **both_parents("LegLower", "Leg", paired_parent=True)},
    "origins": {"Torso": (0, 12, 0), "Neck": (0, 14, -11), "Head": (0, 16, -14), "Tail": (0, 14, 12),
                "TailTip": (0, 14, 22),
                **sides({"Ear": (2.5, 19, -16.5), "Arm": (3, 10, -9), "ArmLower": (3, 5, -9),
                         "Leg": (3, 10, 9), "LegLower": (3, 5, 9.25)})},
}


def stalker(winter):
    """A lean panther and a winter cat with a high collar, heavier paws and a brush tail."""
    coat = hell.palette("293145 414960 53617b 64748e 798aa1 8e9eb2 a3b3c2 becdd6 d9e4e8" if winter else
                        "101220 191b29 202537 293144 333e52 3e495c 4b596c 607185 8091a4")
    iris = hell.palette("3886c3 75cbf5 c2f5ff" if winter else "c37524 ffb52a ffe564")
    ink = dict(zip("abc", iris), g=(255, 255, 241), t=(215, 216, 202), s=(156, 161, 168))
    marks = ((".111.", "11.02", "1..11", ".21.."), ("12.", "211"), (".11.", "12.1", ".11."))

    def fur(tone=4, *, spots=False, bands=False, panels=None):
        def paint(face, x, y, w, h, ax, ay):
            if panels and face in panels:
                tile = panels[face]
                row = tile[y * len(tile) // h]
                c = row[x * len(row) // w]
                if c != ".":
                    return coat[int(c)] if c.isdigit() else ink[c]

            # Broad runs following the spine, with a soft break to the paler underside.
            u = front_dist(face, x, y, w, h)
            u, v = (x if u is None else u), (x if face in ("up", "down") else y)
            patch = hash2((u + v // 2) // 4, v // 2, h) % 12
            level = tone + (patch >= 10) - (patch < 3)
            if face == "down":
                level -= 1
            elif face == "up":
                level += 1
            elif y >= h - 2:
                level += 1 if spots and h >= 14 else -1
            elif y < h // 4:
                level -= 1

            if bands and face not in ("north", "south"):
                level -= 2 if (u + v // 4) % 9 < 4 else 0
            if spots and face in ("east", "west", "up"):
                # Offset broken rosettes. The winter coat carries more, in a darker slate.
                row, dy = divmod(v, 6)
                col, dx = divmod(u + 4 * row, 8)
                seed = hash2(row, col, w)
                mark = marks[seed % len(marks)]
                dx -= seed % 3
                dy -= seed % 2
                if 0 <= dy < len(mark) and 0 <= dx < len(mark[dy]) and (winter or seed % 4):
                    c = mark[dy][dx]
                    if c != ".":
                        level = tone - (3 if winter else 2) + int(c) + (face == "up")
            return coat[max(0, min(level, len(coat) - 1))]
        return paint

    def mirrored(tile, tone=4, edge=None):
        sides = {"east": edge, "west": edge} if edge else {}
        return [fur(tone, panels={"north": rows, **sides}) for rows in (tile, [row[::-1] for row in tile])]

    # Each paired panel runs from the bridge of the nose to the outside edge.
    eyes = mirrored(("110000", "00aabb", "bg0bcb", "bc0cc2", "123211"), 1,
                    ("00", "aa", "bc", "b1", "11"))
    ears = mirrored(("111111", "125521", "136631", "256651", "245541", "334432"), 2,
                    ("1111", "1221", "1552", "1442", "2222", "1221"))
    pads = mirrored(("45665", "56776", "76467", "67665", "12212"), 6)
    paws = fur(4, panels={"north": ("..5555..", "55655655", "56166165", "34144143")})
    head = fur(panels={"north": (
        "3222343223432223", "4332243223422334", "5453344334433545", "6655443443445566",
        "3211254444521123", "1211124444211121", "2111234554321112", "3222234554322223",
        "4565424554245654", "3145555665555413", "4312444554442134", "5542344554432455",
        "4555555665555554", "3444455555544443")})
    flank = fur(spots=True)
    brush = fur(bands=True)
    ruff = fur(5 if winter else 4, panels=hell.sides((
        "333222233", "444332223", "665544333", "556666544", "345556655", "334445565", "223334455")))
    radius = 1.85 if winter else 1.3
    width = 5.25 if winter else 4.83
    toe = 5.1 if winter else 4.85
    shapes = {
        "body": (.91, 1), "chest": (.82, 1), "neck": (1, .95, 0, -22.5),
        "head": (.93, 1), "ear": (1, .77, -22.5, 0, 0), "ruff": (.72, 1, 0, -22.5, 1),
        "bib": (.68, 1, 0, -22.5, 1), "tail_hook": (1, 1, 0, -22.5),
        "foreleg": (.73, 1), "hind_leg": (.72, 1, 0, 22.5),
        "shin": (.86, 1, 0, -22.5), "hind_leg_lower": (.84, 1, 0, 22.5),
        "forepaw": (1, .9), "hind_paw": (1, .9), "fang": (.62, 1),
    }
    cubes = [
        ("body", "Torso", (-3.85, 9, -9), (3.85, 16.2, 11.8), flank),
        ("neck", "Neck", (-3.8, 10.2, -16.5), (3.8, 17.1, -8.9), fur()),
        ("head", "Head", (-4, 12, -21.7), (4, 19, -14), head),
        ("muzzle", "Head", (-2.35, 11.5, -23.25), (2.35, 13.2, -20.6),
         fur(5, panels={"north": ("000000000", "111111111", "466676664", "455666554")})),
        ("nose", "Head", (-1.2, 14.15, -24.05), (1.2, 15.2, -23.15),
         fur(1, panels={"north": ("23332", "10101", "00000")})),
        *pair("eye", "Head", (.96, 14.95, -21.92), (3.98, 17.45, -20.88), *eyes, shared=True),
        *pair("ruff", "Head", (2.8, 11.2 if winter else 11.9, -20.6), (width, 15.4, -16.15), ruff, shared=True),
        *pair("ear", "Ear", (1.55, 18.4, -18.8), (4.5, 21.35 if winter else 21.65, -16.8), *ears),
        ("tail", "Tail", (-radius, 14-radius, 10.8), (radius, 14+radius, 22.4), brush),
        ("tail_tip", "TailTip", (-radius+.12, 14.12-radius, 21.45), (radius-.12, 13.88+radius, 27.75), brush),
        *pair("foreleg", "Arm", (1.45, 4.55, -11.1), (5.15, 14.6, -6.1), flank),
        *pair("hind_leg", "Leg", (1.1, 6.2, 5.7), (5.25, 15.05, 12.25), flank),
        *pair("foreleg_lower", "ArmLower", (1.6, 1.05, -10.55), (4.4, 5.7, -7.65), fur(3)),
        *pair("hind_leg_lower", "LegLower", (1.58, .85, 8.15), (4.42, 5.75, 10.95), fur(3)),
        *pair("forepaw", "ArmLower", (6-toe, 0, -12.65), (toe, 2.15, -7.9), paws),
        *pair("hind_paw", "LegLower", (6-toe, 0, 5.65), (toe, 2.15, 10.4), paws),
        ("chest", "Torso", (-4.6, 7.25, -12.7), (4.6, 16.95, -2.1), flank),
        ("rump", "Torso", (-4.2, 8.3, 5.2), (4.2, 16.55, 12.4), flank),
        ("bib", "Neck", (-3, 7.6, -14.1), (3, 13.7, -10.4), fur(6 if winter else 5)),
        *pair("shin", "Leg", (1.45, 4.35, 7.2), (4.55, 8.55, 10.5), fur()),
        *pair("whisker_pad", "Head", (.01, 12.9, -23.64), (2.55, 14.86, -21.3), *pads, shared=True),
        *pair("fang", "Head", (1.42, 11.2 if winter else 11.65, -23.48), (2.17, 13.1, -22.65),
              hell.surface([ink["s"]] + [ink["t"]] * 4), shared=True),
        ("bridge", "Head", (-1.06, 14.8, -23.46), (1.06, 15.85, -21.25), fur()),
        ("tail_hook", "TailTip", (-radius+.16, 14.72-radius, 26.98), (radius-.16, 14.4+radius, 30.65), fur(2)),
    ]
    if winter:
        shapes["collar"] = (.78, 1, 0, -22.5, 1)
        cubes.extend(pair("collar", "Neck", (2.6, 9.2, -15.7), (5.04, 16.55, -10.2), ruff, shared=True))
    return dict(STALKER, name="frost_stalker" if winter else "jungle_stalker", shapes=shapes, cubes=cubes)


def stalker_clips():
    idle = Clip("idle", 3.0, "loop", 1)
    # Watching from cover: slow breaths, the head turning to listen, the tail tip curling and flicking.
    idle.pos("Torso", [(0, v()), (1.5, v(0, 0.2)), (3.0, v())])
    idle.rot("Head", [(0, v()), (0.8, v()), (1.1, v(0, 24, 0)), (1.8, v(0, 24, 0)), (2.1, v()), (3.0, v())])
    idle.rot("Tail", [(0, v(-10)), (1.5, v(-14, 10, 0)), (3.0, v(-10))])
    idle.rot("TailTip", [(0, v(-20)), (0.75, v(-30, 0, 12)), (1.5, v(-20)), (2.25, v(-30, 0, -12)), (3.0, v(-20))])
    both(idle, "Ear", [(0, v()), (2.2, v()), (2.28, v(0, 30, 0)), (2.38, v()), (3.0, v())])
    walk = Clip("walk", 1.0, "loop", 2)
    # A low prowl on diagonal pairs, the shoulders rolling, the head held level and still.
    t = [0, 0.25, 0.5, 0.75, 1.0]
    lead, trail = [-22, 0, 22, 4, -22], [22, 4, -22, 0, 22]
    lead_fold, trail_fold = [0, 0, 6, 40, 0], [6, 40, 0, 0, 6]
    for upper, lower, swing, fold in (("ArmR", "ArmLowerR", lead, lead_fold), ("LegL", "LegLowerL", lead, lead_fold),
                                      ("ArmL", "ArmLowerL", trail, trail_fold), ("LegR", "LegLowerR", trail, trail_fold)):
        walk.rot(upper, [(s, v(x)) for s, x in zip(t, swing)])
        walk.rot(lower, [(s, v(x)) for s, x in zip(t, fold)])
    walk.pos("Torso", [(0, v(0, -0.6)), (0.25, v(0, -0.2)), (0.5, v(0, -0.6)), (0.75, v(0, -0.2)), (1.0, v(0, -0.6))])
    walk.rot("Torso", [(0, v(0, 0, 3)), (0.5, v(0, 0, -3)), (1.0, v(0, 0, 3))])
    walk.rot("Neck", hold(walk, v(8)))
    walk.rot("Head", hold(walk, v(-8)))
    walk.rot("Tail", [(0, v(-6, 8, 0)), (0.5, v(-6, -8, 0)), (1.0, v(-6, 8, 0))])
    run = Clip("run", 0.45, "loop", 3)
    # A full gallop: stretched out, then gathered with the hind legs reaching past the forelegs.
    run.pos("Torso", [(0, v(0, 1.6)), (0.225, v(0, -0.8)), (0.45, v(0, 1.6))])
    run.rot("Torso", [(0, v(-6)), (0.225, v(8)), (0.45, v(-6))])
    both(run, "Arm", [(0, v(-60)), (0.225, v(38)), (0.45, v(-60))])
    both(run, "ArmLower", [(0, v(6)), (0.11, v(46)), (0.225, v(30)), (0.34, v(64)), (0.45, v(6))])
    both(run, "Leg", [(0, v(52)), (0.225, v(-50)), (0.45, v(52))])
    both(run, "LegLower", [(0, v(10)), (0.11, v(54)), (0.225, v(24)), (0.34, v(8)), (0.45, v(10))])
    run.rot("Neck", hold(run, v(14)))
    run.rot("Head", hold(run, v(-14)))
    both(run, "Ear", hold(run, v(0, 40, 0)))
    run.rot("Tail", [(0, v(-24)), (0.225, v(-10)), (0.45, v(-24))])
    crouch = Clip("crouch", 0.6, "once", 4)
    # The tell before a pounce: it sinks flat to the ground, the haunches gathered under it, the head low and
    # dead still, the ears flat and the tail lashing.
    crouch.pos("Torso", [(0, v()), (0.25, v(0, -4)), (0.6, v(0, -4))])
    crouch.rot("Torso", [(0, v()), (0.25, v(-6)), (0.6, v(-6))])
    both(crouch, "Arm", [(0, v()), (0.25, v(-34)), (0.6, v(-34))])
    both(crouch, "ArmLower", [(0, v()), (0.25, v(64)), (0.6, v(64))])
    both(crouch, "Leg", [(0, v()), (0.25, v(48)), (0.6, v(48))])
    both(crouch, "LegLower", [(0, v()), (0.25, v(-80)), (0.6, v(-80))])
    crouch.rot("Neck", [(0, v()), (0.25, v(16)), (0.6, v(16))])
    crouch.rot("Head", [(0, v()), (0.25, v(-16)), (0.6, v(-16))])
    both(crouch, "Ear", [(0, v()), (0.2, v(0, 50, -20)), (0.6, v(0, 50, -20))])
    crouch.rot("Tail", [(0, v(-6)), (0.15, v(-10, 24, 0)), (0.3, v(-10, -24, 0)), (0.45, v(-10, 24, 0)), (0.6, v(-10, -24, 0))])
    pounce = Clip("pounce", 0.7, "once", 5)
    # The spring: uncoils from the crouch, flies with the forelegs thrown forward and the claws out, and lands on
    # its prey at the impact (0.35 s), then gathers itself.
    pounce.pos("Torso", [(0, v(0, -4)), (0.12, v(0, 1, -2)), (0.35, v(0, 0, -4)), (0.5, v(0, -1, -2)), (0.7, v())])
    pounce.rot("Torso", [(0, v(-6)), (0.12, v(-16)), (0.35, v(10)), (0.5, v(4)), (0.7, v())])
    both(pounce, "Arm", [(0, v(-34)), (0.12, v(-80)), (0.35, v(-30)), (0.5, v(-10)), (0.7, v())])
    both(pounce, "ArmLower", [(0, v(64)), (0.12, v(-10)), (0.35, v(20)), (0.7, v())])
    both(pounce, "Leg", [(0, v(48)), (0.12, v(70)), (0.35, v(20)), (0.7, v())])
    both(pounce, "LegLower", [(0, v(-80)), (0.12, v(10)), (0.35, v(-20)), (0.7, v())])
    pounce.rot("Head", [(0, v(-16)), (0.12, v(-22)), (0.35, v(12)), (0.7, v())])
    pounce.rot("Tail", [(0, v(-10)), (0.12, v(10)), (0.35, v(-20)), (0.7, v(-6))])
    pounce.event(0.35, "impact")
    hurt = Clip("hurt", 0.4, "once", 6)
    hurt.rot("Torso", [(0, v()), (0.06, v(-6, 0, 6)), (0.2, v(-2, 0, 2)), (0.4, v())])
    hurt.rot("Head", [(0, v()), (0.06, v(-16, 14, 0)), (0.2, v(-4, 4, 0)), (0.4, v())])
    both(hurt, "Ear", [(0, v()), (0.06, v(0, 44, 0)), (0.25, v(0, 20, 0)), (0.4, v())])
    hurt.rot("Tail", [(0, v()), (0.06, v(-40)), (0.25, v(-14)), (0.4, v())])
    death = Clip("death", 0.9, "once", 7)
    # It rolls onto its side as the legs fold, the head sinking and the tail going limp.
    death.pos("Torso", [(0, v()), (0.4, v(0, -4)), (0.9, v(0, -7))])
    death.rot("Torso", [(0, v()), (0.4, v(0, 0, 30)), (0.9, v(0, 0, 76))])
    both(death, "Arm", [(0, v()), (0.4, v(20)), (0.9, v(34))])
    both(death, "ArmLower", [(0, v()), (0.9, v(50))])
    both(death, "Leg", [(0, v()), (0.4, v(-14)), (0.9, v(-30))])
    both(death, "LegLower", [(0, v()), (0.9, v(40))])
    death.rot("Neck", [(0, v()), (0.9, v(30))])
    death.rot("Tail", [(0, v()), (0.9, v(16))])
    spawn = Clip("spawn", 0.45, "once", 8)
    spawn.pos("Torso", [(0, v(0, -3)), (0.2, v(0, 0.8)), (0.45, v())])
    spawn.rot("Head", [(0, v(20)), (0.2, v(-6)), (0.45, v())])
    return [idle, walk, run, crouch, pounce, hurt, death, spawn]


# ---- the venom spitter ---------------------------------------------------------------------------

TOAD_SKIN = hell.palette("081e2b 0d3744 105560 208384 5ab4a1")
VENOM = hell.palette("80511a bd811c eab931 ffde55 fff3a0")
TOAD_HIDE = hell.surface(TOAD_SKIN)
TOAD_EYE = critters.amphibian_eye(TOAD_SKIN)
TOAD_PAD = hell.surface(TOAD_SKIN, {"up": ("44144144", "33133133", "23233232", "22333322", "12222221"),
                                    "north": ("33133133", "11011011")})
TOAD_FACE = hell.surface(TOAD_SKIN, {"north": ("3322333333332233", "2343333443333432", "23..11....11..32",
                                              "32..00....00..23", "3333223333223333", "2yy2333333332yy2",
                                              "1111111111111111", "mmmmmmmmmmmmmmmm")},
                         accents={"y": VENOM[3], "m": (100, 32, 52)})


def poison_marks(face, x, y, w, h, ax, ay):
    """Yellow ocelli on the back and hindquarters, with a dark border and a bright center."""
    if face in ("up", "east", "west"):
        u = x if face == "up" else front_dist(face, x, y, w, h)
        dx, dy = (u + 5 * (y // 9)) % 11 - 5, y % 9 - 4
        radius = dx * dx + dy * dy
        if radius <= 10:
            return TOAD_SKIN[0] if radius > 5 else VENOM[3 if dy <= 0 else 2]
    return TOAD_HIDE(face, x, y, w, h, ax, ay)


SPITTER = {
    "name": "venom_spitter",
    "uuid": 0x90,
    "skin": 192, "texels_per_unit": 2,
    "bones": ("Torso", "Head", "Jaw", "ArmR", "ArmL", "LegR", "LegL", "LegLowerR", "LegLowerL"),
    "parents": {"Head": "Torso", "Jaw": "Head", **both_parents("Arm", "Torso"), **both_parents("Leg", "Torso"),
                **both_parents("LegLower", "Leg", paired_parent=True)},
    "origins": {"Torso": (0, 5, 0), "Head": (0, 8, -5), "Jaw": (0, 6, -6),
                **sides({"Arm": (4, 4, -4), "Leg": (5, 4, 4), "LegLower": (6, 1.5, 7)})},
    "shapes": {
        "body": (1, .83), "head": (1, .88), "jaw": (.83, 1), "sac": (.66, 1),
        "eye": (1, .82), "brow": (.97, .74, 0, 22.5), "gland": (1, .68),
        "foreleg": (.69, 1, 22.5, 0, 1), "palm": (1, .74), "thigh": (.94, .79), "foot": (1, .75),
    },
    "cubes": [
        ("body", "Torso", (-6.1, 2, -5.8), (6.1, 10.5, 7), poison_marks),
        ("head", "Head", (-5.74, 6.86, -12.28), (5.74, 11.17, -4.48), TOAD_FACE),
        *pair("eye", "Head", (2.1, 10.1, -11.58), (5.27, 13.22, -8.74), TOAD_EYE, shared=True),
        *pair("brow", "Head", (2.22, 11.63, -10.14), (5.54, 13.51, -6.12), TOAD_HIDE, shared=True),
        *pair("gland", "Head", (4.59, 7.44, -8.85), (6.33, 10.75, -5.1), hell.surface(VENOM), shared=True),
        ("jaw", "Jaw", (-5.48, 4.8, -12.17), (5.48, 7, -5.53),
         hell.surface(critters.CREAM, {"up": ("1111", "1221", "1221", "1111")})),
        ("sac", "Jaw", (-3.81, 2.62, -11.23), (3.81, 5.71, -5.67),
         hell.surface(VENOM, hell.sides(("22233222", "33344333", "23333332", "11222211")))),
        *pair("foreleg", "Arm", (2.73, .52, -6.32), (5.47, 6.28, -2.39), TOAD_HIDE),
        *pair("palm", "Arm", (4.15, 0, -8.32), (7.94, 1.24, -3.32), TOAD_PAD),
        *pair("thigh", "Leg", (3.47, .9, .54), (8.64, 7.27, 8.24), poison_marks),
        *pair("foot", "LegLower", (4.34, 0, 5.13), (8.58, 1.86, 11.2), TOAD_PAD),
    ],
}


def spitter_clips():
    idle = Clip("idle", 2.4, "loop", 1)
    # Squatting: the throat pumps (the jaw dropping a hair), the body breathes and the head turns.
    idle.pos("Torso", [(0, v()), (1.2, v(0, 0.3)), (2.4, v())])
    idle.rot("Jaw", [(0, v()), (0.3, v(6)), (0.6, v()), (0.9, v(6)), (1.2, v()), (2.4, v())])
    idle.rot("Head", [(0, v()), (1.4, v()), (1.6, v(0, 18, 0)), (2.2, v(0, 18, 0)), (2.4, v()),])
    walk = Clip("walk", 0.6, "loop", 2)
    # A hop: the hind legs kick out straight and the body flies a block, landing on the forelegs.
    walk.pos("Torso", [(0, v()), (0.15, v(0, 3)), (0.3, v(0, 2)), (0.45, v(0, 0.3)), (0.6, v())])
    walk.rot("Torso", [(0, v()), (0.15, v(-12)), (0.45, v(8)), (0.6, v())])
    both(walk, "Leg", [(0, v()), (0.12, v(50)), (0.35, v(20)), (0.6, v())])
    both(walk, "LegLower", [(0, v()), (0.12, v(-30)), (0.35, v(-10)), (0.6, v())])
    both(walk, "Arm", [(0, v()), (0.3, v(-40)), (0.5, v(10)), (0.6, v())])
    spit = Clip("spit", 0.8, "once", 3)
    # Rears up with the throat swelling, then snaps the head forward with the jaw thrown open as the glob leaves
    # the mouth (release, 0.45 s).
    spit.pos("Torso", [(0, v()), (0.3, v(0, 1.2, 1)), (0.45, v(0, 0.4, -1.5)), (0.8, v())])
    spit.rot("Torso", [(0, v()), (0.3, v(-18)), (0.45, v(10)), (0.8, v())])
    spit.rot("Head", [(0, v()), (0.3, v(-14)), (0.45, v(12)), (0.8, v())])
    spit.rot("Jaw", [(0, v()), (0.3, v(10)), (0.4, v(4)), (0.45, v(44)), (0.6, v(30)), (0.8, v())])
    spit.tracks["Jaw"]["scale"] = [(0, v(1, 1, 1)), (.32, v(1.1, 1.28, 1.04)), (.45, v(1, .91, 1)),
                                    (.61, v(1, 1, 1)), (.8, v(1, 1, 1))]
    spit.event(0.45, "release")
    hurt = Clip("hurt", 0.35, "once", 4)
    hurt.pos("Torso", [(0, v()), (0.06, v(0, 1)), (0.35, v())])
    hurt.rot("Torso", [(0, v()), (0.06, v(-8, 0, 6)), (0.35, v())])
    hurt.rot("Jaw", [(0, v()), (0.06, v(24)), (0.35, v())])
    death = Clip("death", 0.8, "once", 5)
    # It flips onto its back, the legs curled up.
    death.pos("Torso", [(0, v()), (0.3, v(0, 3)), (0.8, v(0, 5))])
    death.rot("Torso", [(0, v()), (0.3, v(0, 0, 90)), (0.8, v(0, 0, 178))])
    both(death, "Leg", [(0, v()), (0.8, v(-40))])
    both(death, "Arm", [(0, v()), (0.8, v(-50))])
    death.rot("Jaw", [(0, v()), (0.8, v(20))])
    spawn = Clip("spawn", 0.4, "once", 6)
    spawn.pos("Torso", [(0, v(0, -2)), (0.2, v(0, 1)), (0.4, v())])
    return [idle, walk, spit, hurt, death, spawn]


def outputs():
    files = []
    for rig, clips in ((stalker(False), stalker_clips()), (stalker(True), stalker_clips()),
                       (SPITTER, spitter_clips())):
        files.append((os.path.join(hell.ENTITY_DIR, rig["name"] + ".bbmodel"),
                      critters.project_text(rig, clips).encode("utf-8"), True))
        # Only supply a base coat for the toad if its hand-painted skin is missing.
        skin = os.path.join(hell.ENTITY_DIR, rig["name"] + ".png")
        if rig is not SPITTER or not os.path.exists(skin):
            files.append((skin, hell.skin(rig), False))
    return files


if __name__ == "__main__":
    hell.main(outputs)
