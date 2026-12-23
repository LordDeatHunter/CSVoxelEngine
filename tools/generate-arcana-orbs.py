"""Deterministic generator of the orb item sprites of the magic system.

Writes, under OpenGLTest/assets/textures:
  items/orb_empty.png, items/orb_<name>.png for the 27 aspects (17 and 10 fused)
  items/greater_orb_empty.png, items/greater_orb_<name>.png for the 17 aspects
  items_emissive/<same file names>.png for every filled orb (white = glows, black = does not)
  arcana/orb_fill.png: 5 frames of 32x32 side by side, a gray gas that rises in the empty orb (the game tints it)

An orb is one shared glass shell (a 22-texel disc in a one-texel ink contour, a lit rim, a glint) around a 20x20
interior that is a hand-placed pixel map per aspect, never a recolor: fire licks, void swallows a ring of light, time
has a hand going round. A greater orb is the same shell held in a brass claw setting, with the interior's ground
lifted, a glowing band inside the glass and a bright heart.

Interior map keys: '.' the orb's ground color, k/d/m/l/w the aspect's ramp, 'o' ink, other letters the orb's own
extra swatches. Only the 20-texel disc of a map is used; its corners are cut by the glass.

Run from the repo root:
    python -I tools/generate-arcana-orbs.py           (writes every file)
    python -I tools/generate-arcana-orbs.py --check   (exit 1 if any file differs)
"""
import os
import sys

from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import arcana_art_common as art  # noqa: E402

ITEM_DIR = os.path.join(art.TEXTURES, "items")
MASK_DIR = os.path.join(art.TEXTURES, "items_emissive")
FILL_PATH = os.path.join(art.TEXTURES, "arcana", "orb_fill.png")
SIZE = 32
INNER = 20  # the interior disc's diameter

GLASS = {"1": art.rgb("3B4A66") + (255,), "2": art.rgb("6C86A8") + (255,), "3": art.rgb("A9C4DC") + (255,),
         "4": art.rgb("F4FAFF") + (255,)}
BRASS = {"K": art.rgb("3A2A14") + (255,), "D": art.rgb("7A5A22") + (255,), "M": art.rgb("B8902E") + (255,),
         "L": art.rgb("E6C45A") + (255,), "W": art.rgb("FFF0A8") + (255,)}
# The glint over the interior, in interior coordinates: a short stepped cluster, never a lone pixel.
GLINT = {(5, 3): "4", (6, 3): "4", (4, 4): "4", (5, 4): "4", (4, 5): "4", (4, 6): "3", (7, 3): "3"}

ORBS = {}    # name -> 20 rows
GROUND = {}  # name -> hex of the '.' color
EXTRA = {}   # name -> {key: hex}
GLOW_EXTRA = {}  # name -> extra keys that glow
HEART = {}   # name -> (x, y) of a greater orb's 2x2 heart, or None for no heart

ORBS["empty"] = [
    "....................",
    "....................",
    "....................",
    "....................",
    "....................",
    "....................",
    "....................",
    "...................a",
    "..................aa",
    "..................ab",
    ".................aab",
    ".................abb",
    "................aabb",
    "...............aabbc",
    "..............aabbc.",
    "............aaabbcc.",
    "..........aaaabbcc..",
    ".......aaaaabbbcc...",
    ".....aaaabbbbccc....",
    ".......bbbccc.......",
]
GROUND["empty"] = "2A3550"
EXTRA["empty"] = {"a": "38476A", "b": "50648C", "c": "7E98BC"}

ORBS["fire"] = [  # flames licking up the glass
    "....................",
    "....................",
    "....................",
    "..........m.........",
    ".........mm...mm....",
    ".........mlm...m....",
    "....m....mlm........",
    "....mm..mllm...m....",
    "....mlm.mllmm..m....",
    "...mmlm.mlwlm.mm....",
    "...mllmmmlwlmmmlm...",
    "..mmlwlmllwwlmllm...",
    "..mllwlllwwwllwlmm..",
    ".mmlwwwllwwwwlwwlm..",
    ".mllwwwwwwwwwwwwllm.",
    ".mllwwwwwwwwwwwwwlm.",
    "..mlwwwwwwwwwwwwlm..",
    "...mllwwwwwwwwllm...",
    ".....mmllllllmm.....",
    ".......mmmmmm.......",
]
GROUND["fire"] = "3A0E0A"
HEART["fire"] = (9, 14)

ORBS["frost"] = [  # ice growing in from the glass
    "....................",
    "....................",
    ".........l..........",
    "........lwl.........",
    ".........l..........",
    "...............l....",
    "..l...........lwl...",
    "..ll...........l....",
    "..lwl......l........",
    "..lwl......ll.......",
    ".llwwl.....lw.....l.",
    ".lmwwl....llwl...ll.",
    ".lmwwll...lmwl..lwl.",
    ".lmmwwl..llmwwl.lwl.",
    ".lmmwwwl.lmmwwlllwm.",
    ".mmmwwwlllmmwwwlwwm.",
    "..mmmwwwlmmmwwwwwm..",
    "...mmmwwwmmmmwwwm...",
    ".....mmmmmmmmmm.....",
    ".......mmmmmm.......",
]
GROUND["frost"] = "123A6E"
HEART["frost"] = (9, 7)

ORBS["water"] = [  # a swell with a bubble above it
    "....................",
    "....................",
    "....................",
    "....................",
    ".............ll.....",
    "............lwwl....",
    "............lwwl....",
    ".............ll.....",
    "...ll.........ll....",
    ".llwwll.....llwwll..",
    "lwwllwwll.llwwllwwll",
    "wllmmllwwlwwllmmllww",
    "lmmmmmmllwllmmmmmmll",
    "mmmmmmmmmlmmmmmmmmmm",
    "mmmmlmmmmmmmmmdmmmmm",
    "mmmlwlmmmmmmmdddmmmm",
    ".mmmlmmmmmdmmmdmmmm.",
    "..mmmmmmmdddmmmmmd..",
    "....mmmmmmdmmmmd....",
    ".......dddddd.......",
]
GROUND["water"] = "0C1E4A"
HEART["water"] = (9, 14)

ORBS["earth"] = [  # strata below, stones adrift above
    "....................",
    "....................",
    "....................",
    "........mm..........",
    ".......mlmd.....m...",
    ".......mmdd....mld..",
    "........dd......d...",
    "...ll...............",
    "..lmmd.......lll....",
    "..mmdd......lmmmd...",
    "...dd.......mmmdd...",
    ".............ddd....",
    "llllll........llllll",
    "mmmmmmlllllllllmmmmm",
    "mmdmmmmmmmmmmmmmmdmm",
    "dddddmmmdddddmmmdddd",
    ".ddddddddwwdddddddd.",
    "..dddkkddddddkkddd..",
    "....kkkkkkkkkkkk....",
    ".......kkkkkk.......",
]
GROUND["earth"] = "2A1A16"
HEART["earth"] = (9, 9)

ORBS["air"] = [  # two gusts coiling
    "....................",
    "....................",
    "........llll........",
    ".......l....l.......",
    "......l..ww..l......",
    "......l.w..w.l......",
    "......l.w....l......",
    ".......l.wwww.......",
    "..lll...l...........",
    ".l...l...llllllll...",
    ".l.w..l..........l..",
    ".l..w.l...www.....l.",
    "..l...l..w...w....l.",
    "...lll..w..l..w..l..",
    "........w.l.l.w.....",
    "........w..ll.w.....",
    ".........w....w.....",
    "..........wwww......",
    "....................",
    "....................",
]
GROUND["air"] = "3E6E68"
HEART["air"] = (10, 12)

ORBS["growth"] = [  # a shoot unfolding four leaves
    "....................",
    "....................",
    ".........mmm........",
    "........mllm........",
    "....mm..mlwm..mm....",
    "...mllm.mllm.mllm...",
    "...mlwlm.mm.mlwlm...",
    "...mllwm.dd.mwllm...",
    "....mmlmddddmlmm....",
    "......mmdddmmm......",
    ".........dd.........",
    "..mmm....dd...mmm...",
    ".mlllm...dd..mlllm..",
    ".mlwllm..dd.mllwlm..",
    "..mllwmm.ddmmwllm...",
    "...mmmmmdddmmmmm....",
    "........dddd........",
    ".......ssssss.......",
    "......sstssstt......",
    ".......tttttt.......",
]
GROUND["growth"] = "0E2A12"
EXTRA["growth"] = {"s": "6A4A2A", "t": "4A3020"}
HEART["growth"] = (9, 9)

ORBS["storm"] = [  # a thunderhead and its bolt
    "....................",
    "....................",
    "......CCCC..........",
    "....CCCCCCCC.CCC....",
    "...CCcCCCCCCCCCCC...",
    "..CCccCCCcCCCCCcCC..",
    "..CcccccCccCCCcccC..",
    "..cccccccccccccccc..",
    "...cccccwwlccccc....",
    "........wwl.........",
    ".......wwl..........",
    "......wwl...........",
    ".....wwwwwwl........",
    ".......wwwl.........",
    "......wwl....m......",
    ".....wwl....mm......",
    ".....wl....mlm......",
    "....wl......m.......",
    "....l...............",
    "....................",
]
GROUND["storm"] = "1E1A38"
EXTRA["storm"] = {"c": "4A4668", "C": "6E6A90"}
HEART["storm"] = (8, 12)

ORBS["void"] = [  # a hole swallowing a ring of light
    "....................",
    "....................",
    ".......d............",
    "........d.....m.....",
    "..m......d...m......",
    "...m.....mmmm.......",
    "....m..mmlllmm......",
    "......mllwwwllm.....",
    ".....mllwooowlm..d..",
    ".....mlwoooooll.d...",
    "....mmlwooooolmd....",
    "...d.mlwoooowlm.....",
    "..d..mllwooowlm.....",
    "......mllwwwllm.m...",
    "......mmlllllm...m..",
    ".......mmmmmm.....m.",
    ".....m....d.........",
    "....m......d........",
    "....................",
    "....................",
]
GROUND["void"] = "0C0612"
HEART["void"] = None

ORBS["light"] = [  # a core that rays out to the glass
    "....................",
    ".........ll.........",
    ".........ll.........",
    "...l.....ll.....l...",
    "....l....ll....l....",
    ".....l..llll..l.....",
    "......llwwwwll......",
    ".....llwwwwwwll.....",
    ".....lwwwwwwwwl.....",
    ".llllwwwwwwwwwwllll.",
    ".llllwwwwwwwwwwllll.",
    ".....lwwwwwwwwl.....",
    ".....llwwwwwwll.....",
    "......llwwwwll......",
    ".....l..llll..l.....",
    "....l....ll....l....",
    "...l.....ll.....l...",
    ".........ll.........",
    ".........ll.........",
    "....................",
]
GROUND["light"] = "C89A3A"
HEART["light"] = None

ORBS["blood"] = [  # a pool, and runs down the inside of the glass
    "....................",
    ".......mmmmm........",
    ".....mmmlmmmmm......",
    "....mmlmmmmmdmm.....",
    "...mm.ml..md..mm....",
    "...m..ml..md...m....",
    "......ml...d...m....",
    "......mm.......d....",
    ".......m............",
    "....................",
    "..ll............ll..",
    "llwwllll....llllwwll",
    "mllllwwllllllwwllllm",
    "mmmmmllllllllllmmmmm",
    "mmlmmmmmmmmmmmmmmdmm",
    "mlwlmmmmmmmmmmmdddmm",
    ".mlmmmmmmmmmmmmdddd.",
    "..mmmmmmmdddddddd...",
    "....mmdddddddddd....",
    ".......dddddd.......",
]
GROUND["blood"] = "24060E"
HEART["blood"] = (9, 15)

ORBS["time"] = [  # a dial: twelve marks, a hand and where it just was
    "....................",
    ".........ll.........",
    ".....m...ll...m.....",
    "......m......m......",
    "....................",
    "..m.........d....m..",
    "...m.......dd...m...",
    "..........dd..ww....",
    ".........dd.wwl.....",
    ".ll.....mwwwl....ll.",
    ".ll.....mwwm.....ll.",
    ".........mm.........",
    "....................",
    "...m............m...",
    "..m..............m..",
    "....................",
    "......m......m......",
    ".....m...ll...m.....",
    ".........ll.........",
    "....................",
]
GROUND["time"] = "2A1C0C"
HEART["time"] = (9, 9)

ORBS["gravity"] = [  # motes falling onto a dense body in its well
    "....................",
    "....................",
    ".....d........d.....",
    ".....d...m....d.....",
    ".....m...m....m.....",
    "..d..m...l....m..d..",
    "..d......l.......d..",
    "..m...d.....d....m..",
    "..m...d.....d....m..",
    "......m.....m.......",
    ".d....l.....l.....d.",
    ".d.......ww.......d.",
    ".m.....wwwwww.....m.",
    ".l....wwwlllww....l.",
    ".....wwllllmmmm.....",
    ".....wllllmmmmd.....",
    "ll...wlllmmmmdd...ll",
    ".lll..lmmmmmdd..lll.",
    "...llll.mmdd.llll...",
    ".......llllll.......",
]
GROUND["gravity"] = "14102E"
HEART["gravity"] = (9, 14)

ORBS["mirror"] = [  # panes that each catch a different light
    "dddddddddlllllllllll",
    "ddddddddlllllllllllm",
    "dddwwddlllllllllllmm",
    "ddwwdddlllllwwlllmmm",
    "dwwdddllllllwwllmmmm",
    "dddddkkkkkllllkkmmmm",
    "mmmmkllllkkkkkmmmmmm",
    "mmmklllllllkmmmmmmww",
    "mmkwwlllllkmmmmmmwwm",
    "mmkwwllllkmmmmmmmwmm",
    "mkllllllkdddddmmmmmm",
    "kkkkkllkdddddddkkkkk",
    "ddddkkkdddddddkmmmmm",
    "dddddkddddwwdkmmmmmm",
    "ddddddkdddwwkmmmmmlm",
    "dddddddkdddkmmmmmllm",
    "ddddddddkkkmmmmmllmm",
    "dddddddddkmmmmmmmmmm",
    "ddddddddddkmmmmmmmmm",
    "dddddddddddkmmmmmmmm",
]
GROUND["mirror"] = "4A5A72"
HEART["mirror"] = (9, 8)

ORBS["hunger"] = [  # jaws closing on the dark
    "....................",
    "....mmmmmmmmmmmm....",
    "..mmmlllmmmmmmmmmm..",
    ".mmllmmmmmmmmmmmmdd.",
    ".mmmmmmmmmmmmmmmddd.",
    ".mwwmwwmwwmwwmwwmdd.",
    "..ww.ww.ww.ww.ww....",
    "..w..w..w..w..w.....",
    "....................",
    "....................",
    "....................",
    "....w..w..w..w..w...",
    "...ww.ww.ww.ww.ww...",
    ".mmwwmwwmwwmwwmwwmd.",
    ".mmmmmmmmmmmmmmmddd.",
    ".mmlmmmmmmmmmmmdddd.",
    "..mmmmmmmmmmdddddd..",
    "....ddddddddddddd...",
    ".......dddddd.......",
    "....................",
]
GROUND["hunger"] = "141A06"
HEART["hunger"] = (9, 9)

ORBS["echo"] = [  # rings leaving a struck point
    "....................",
    "......mmmmmmmm......",
    "....mmm......mmm....",
    "...mm..........mm...",
    "..mm............mm..",
    "..m....llllll....m..",
    ".mm...ll....ll...mm.",
    ".m...ll......ll...m.",
    ".m...l...ww...l...m.",
    ".m...l..wwww..l...m.",
    ".m...l..wwww..l...m.",
    ".m...l...ww...l...m.",
    ".m...ll......ll...m.",
    ".mm...ll....ll...mm.",
    "..m....llllll....m..",
    "..mm............mm..",
    "...mm..........mm...",
    "....mmm......mmm....",
    "......mmmmmmmm......",
    "....................",
]
GROUND["echo"] = "06241E"
HEART["echo"] = None

ORBS["metal"] = [  # shards crossed in a heap
    "....................",
    "..........w.........",
    ".........wl....w....",
    "....w....wl...wl....",
    "....wl..wlm...wl....",
    ".....wl.wlm..wlm....",
    ".....wllwlm..wlm....",
    "......wlwlmd.wlm....",
    "..ww...wwlmdwlmd....",
    "..wllll.wlmdwlmd.ww.",
    "...mmmllwlmwlmdllm..",
    ".....mmmwlmlmdlmm...",
    "........wlmmdmm.....",
    "....wwllllmmd.......",
    "..wwllmmmmwlmd......",
    "...mmmm...wlmd......",
    "..........wlmd......",
    "...........wmd......",
    "............d.......",
    "....................",
]
GROUND["metal"] = "161A22"
HEART["metal"] = (9, 10)

ORBS["soul"] = [  # a wisp looking out
    "....................",
    "....................",
    ".......llll.........",
    "......lwwwwl........",
    ".....lwwwwwwl.......",
    ".....lwowwowl.......",
    ".....lwowwowl..m....",
    ".....lwwwwwwl...m...",
    "......lwwwwwl...m...",
    "......llwwwll..mm...",
    ".......lllwwlmmm....",
    "........mllllmm.....",
    "...m.....mmmm.......",
    "..m.m...............",
    "...m.......mm.......",
    "..........m..m......",
    "...........mm.......",
    "....................",
    "....................",
    "....................",
]
GROUND["soul"] = "2A1030"
HEART["soul"] = (8, 7)

ORBS["steam"] = [  # puffs breaking off a roil
    "....................",
    ".......lll..........",
    "......lwwwl...ll....",
    "......lwwwl..lwwl...",
    ".......lll...lwwl...",
    "..............ll....",
    "....lll.............",
    "...lwwwl.....lll....",
    "..lwwwwwl...lwwwl...",
    "..lwwwwwl...lwwwl...",
    "...lwwwl.....lll....",
    "....lll....ll.......",
    "..........lwwl......",
    ".....mmm..lwwl......",
    "....mllllm.ll.mmm...",
    "...mllwwllmmmmlllm..",
    "..mllwwwwllllllwwlm.",
    "..mlllwwlllmllwwllm.",
    "...mmlllllmmmlllmm..",
    ".....mmmmm...mmm....",
]
GROUND["steam"] = "3A3E4C"

ORBS["magma"] = [  # a crust split over a pool
    "....................",
    "....................",
    "....kkkkk..kkkkk....",
    "...kkckkkmmkkckkk...",
    "..kkcckkmllmkkcckk..",
    "..kckkkmlmkkkkkkck..",
    ".kkkkkmlmkkkckkkkkk.",
    ".kkckkmlmmkkkkkmmkk.",
    ".kkkkmllkmmkkkmllmk.",
    ".kckmlmkkkmmmmlmkmk.",
    ".kkmlmkkckkmllmkkkk.",
    ".kkmlmkkkkkkmlmkckk.",
    ".kkkmlmkkkkkkmlmkkk.",
    ".kckkmlmmkkckkmlmkk.",
    ".kkmmmllmmmmmmmllmm.",
    ".mmllllwwllllllwwll.",
    "..llwwwwwwwwwwwwwl..",
    "...lwwwwwwwwwwwwl...",
    ".....lwwwwwwwwl.....",
    ".......llllll.......",
]
GROUND["magma"] = "1A0C0C"
EXTRA["magma"] = {"k": "3A1C1C", "c": "6E2A22", "l": "FF8A2A", "w": "FFD75A"}

ORBS["mud"] = [  # a thick fill that blisters
    "....................",
    "....................",
    "....................",
    "....................",
    "........mm..........",
    ".......mlmd.........",
    "........dd..........",
    "....................",
    ".....lll.....mm.....",
    "...llwwmll..mlmd....",
    "..llmmmmmmllmmmdll..",
    "llmmmmmmmmmmmmmmmmll",
    "mmmmkkmmmmmmmmmmmmmm",
    "mmmkllkmmmmmmkkmmmmm",
    "mmmkmmkmmmmmkmlkmmdd",
    "mmmmkkmmmmmmmkkmmddd",
    ".dmmmmmmmdmmmmmdddd.",
    "..ddmmmddddddddddd..",
    "....dddddddddddd....",
    ".......dddddd.......",
]
GROUND["mud"] = "1A1410"

ORBS["blizzard"] = [  # snow driven aslant
    "....................",
    ".........w......l...",
    "...l....www....l....",
    "..l......w....l.....",
    ".l...........l..w...",
    ".......l.......www..",
    "......l....w....w...",
    ".....l....www.......",
    "....l......w...l....",
    "..w...........l.....",
    ".www....l....l......",
    "..w....l....l...w...",
    "......l........www..",
    ".....l...w......w...",
    "....l...www.........",
    ".......l.w...l......",
    "......l.....l.......",
    ".....l.....l........",
    "....................",
    "....................",
]
GROUND["blizzard"] = "2C5078"

ORBS["plasma"] = [  # arcs crawling from a core to the glass
    "....................",
    ".....m........l.....",
    ".....lm......lm.....",
    "......lm.....l......",
    ".......l....lm......",
    ".......lm..ml.......",
    "........mllm....mm..",
    ".mm....lwwwwl.mml...",
    "..lmm.lwwwwwwlm.....",
    "....mllwwwwwwl......",
    "......lwwwwwwlm.....",
    "......lwwwwwwl.mm...",
    ".....ml.wwww.....lm.",
    "....ml..mllm......m.",
    "...ml...l..lm.......",
    "..mm...ml...l.......",
    ".......l....lm......",
    "......ml.....m......",
    "......m.............",
    "....................",
]
GROUND["plasma"] = "2A0A2A"

ORBS["tempest"] = [  # a funnel and what it has picked up
    "....................",
    "..wwlllllllllllmm...",
    "..lmmmmmmmmmmmmdd...",
    "....................",
    "....wlllllllllmm....",
    "....lmmmmmmmmmdd.mm.",
    ".mm.................",
    "......wllllllmm.....",
    "......lmmmmmmdd.....",
    "....................",
    "..mm....wllllmm.....",
    "........lmmmmdd.....",
    "....................",
    ".........wllmm..mm..",
    ".........lmmdd......",
    "....................",
    "..........wlm.......",
    "..........lmd.......",
    "...........ld.......",
    "....................",
]
GROUND["tempest"] = "14283A"

ORBS["crystal"] = [  # shards grown up from the glass
    "....................",
    ".........l..........",
    "........lwm.........",
    "........lwm.........",
    ".......llwmm........",
    ".......lwwmd........",
    "...l...lwwmd....l...",
    "..lwm..lwwmd...lwm..",
    "..lwm..lwwmd...lwm..",
    ".llwmm.lwwmd..llwmm.",
    ".lwwmd.lwwmd..lwwmd.",
    ".lwwmd.lwwmd..lwwmd.",
    ".lwwmdllwwmdm.lwwmd.",
    ".lwwmdlwwwmdmllwwmd.",
    "..lwmdlwwwmdmlwwmd..",
    "..lwmmlwwwmddlwmmd..",
    "...dmmmmmmmdddmmd...",
    "....dddddddddddd....",
    "......dddddddd......",
    "....................",
]
GROUND["crystal"] = "0E3A3C"

ORBS["rot"] = [  # toadstools on a dark bed, spores adrift
    "....................",
    "....................",
    "...ww.........ww....",
    "...w...........w....",
    "......mmmmmm........",
    "....mmllllmmmm......",
    "...mllwwlmmwwmm.ww..",
    "..mllwwlmmmwwmdd.w..",
    "..mlllmmwwmmmddd....",
    "..mmmmmmwwmmdddd....",
    "...dddddddddddd.....",
    ".......wlm..........",
    ".ww....wlm.....mm...",
    ".w.....wlm....mlwm..",
    ".......wlm...mmmmmd.",
    ".......wlmm....wl...",
    ".kkk..wwlmmk...wl.k.",
    "kkdkkkkkkkkkkkkkkkkk",
    ".kkkkkdkkkkkkdkkkkk.",
    "....kkkkkkkkkkkk....",
]
GROUND["rot"] = "16120A"

ORBS["eclipse"] = [  # a black disc inside its corona
    "....................",
    "....................",
    ".........l..........",
    "......llllllll......",
    "....lllwwwwwwlll....",
    "...llwwoooooowwll...",
    "...lwwoooooooowwl...",
    "..llwoooooooooowll..",
    "..lwwoooooooooowwl..",
    ".llwoooooooooooowl..",
    "..lwoooooooooooowll.",
    "..lwwoooooooooowwl..",
    "..llwoooooooooowll..",
    "...lwwoooooooowwl...",
    "...llwwoooooowwll...",
    "....lllwwwwwwlll....",
    "......llllllll......",
    "..........l.........",
    "....................",
    "....................",
]
GROUND["eclipse"] = "3A0E1C"

ORBS["prism"] = [  # a beam split into bands
    "....................",
    "....................",
    ".........ww.........",
    ".........wm.........",
    "........wlmd........",
    "........wlmd........",
    ".......wllmmd.......",
    ".......wlmmmd...aaa.",
    "......wllmmmmdaaa...",
    "wwwwwwwlmmmmmdbbbbbb",
    "......wllmmmmmdbbbbb",
    ".....wllmmmmmmdccc..",
    ".....wlmmmmmmmmd.ccc",
    "....wllmmmmmmmmd....",
    "....wlmmmmmmmmmmd...",
    "...wddddddddddddd...",
    "....................",
    "....................",
    "....................",
    "....................",
]
GROUND["prism"] = "2A1238"
EXTRA["prism"] = {"a": "FFE36A", "b": "6FE0C8", "c": "6FA8FF"}
GLOW_EXTRA["prism"] = "abc"

GLOW_KEYS = "mlw"


def in_disc(x, y, cx, cy, diameter):
    """A texel of the pixel disc of an even diameter centered on the corner (cx, cy)."""
    dx, dy = x + 0.5 - cx, y + 0.5 - cy
    return dx * dx + dy * dy <= (diameter / 2) ** 2 - diameter * 0.18


def swatches_of(name):
    table = {} if name == "empty" else art.ramp(name)
    for key, value in EXTRA.get(name, {}).items():
        table[key] = art.rgb(value) + (255,)
    table["o"] = art.INK
    table["."] = art.rgb(GROUND[name]) + (255,)
    return table


def greater_interior(name):
    """The greater orb's interior: the ground lifted to the deep shade, a band of the main color against the glass
    and a 2x2 glint heart ringed by the light swatch."""
    if name == "empty":
        return ORBS[name]
    rows = [list(row) for row in ORBS[name]]
    center = INNER / 2
    for y in range(INNER):
        for x in range(INNER):
            dx, dy = x + 0.5 - center, y + 0.5 - center
            dist2 = dx * dx + dy * dy
            if rows[y][x] == "." and dist2 > 8.4 ** 2:
                rows[y][x] = "l" if dx + dy < -6 else "m"
    heart = HEART[name]
    if heart:
        hx, hy = heart
        for y in range(hy - 1, hy + 3):
            for x in range(hx - 1, hx + 3):
                corner = x in (hx - 1, hx + 2) and y in (hy - 1, hy + 2)
                if corner:
                    continue
                inner = x in (hx, hx + 1) and y in (hy, hy + 1)
                rows[y][x] = "w" if inner else ("l" if rows[y][x] != "w" else "w")
    return ["".join(row) for row in rows]


def claw_setting():
    """The brass setting of a greater orb as {(x, y): key}: two side claws that hug the glass and hook over it, a
    front claw and a tapering socket. Keys are BRASS swatches or 'o' for an ink edge on the glass."""
    cells = {}
    left = [(24, 9), (23, 8), (22, 7), (21, 6), (20, 5), (19, 4), (18, 4), (17, 3), (16, 3), (15, 3), (14, 4),
            (13, 5), (12, 6)]
    for y, x in left:
        cells[(x, y)] = "L"
        cells[(x + 1, y)] = "M"
        cells[(SIZE - 1 - x, y)] = "D"
        cells[(SIZE - 2 - x, y)] = "M"
        if y <= 15:  # the hooked tip lies on the glass: edge it
            cells[(x + 2, y)] = "o"
            cells[(SIZE - 3 - x, y)] = "o"
    cells[(6, 11)] = cells[(7, 11)] = cells[(8, 12)] = "o"
    cells[(25, 11)] = cells[(24, 11)] = cells[(23, 12)] = "o"
    cells[(6, 12)] = "W"
    for y in range(18, 25):
        cells[(14, y)] = cells[(17, y)] = "o"
        cells[(15, y)] = "L"
        cells[(16, y)] = "D"
    cells[(15, 17)] = cells[(16, 17)] = "o"
    cells[(15, 18)] = "W"
    socket = {25: (10, 21, "L"), 26: (9, 22, "M"), 27: (10, 21, "D"), 28: (12, 19, "M"), 29: (13, 18, "D")}
    for y, (x0, x1, key) in socket.items():
        for x in range(x0, x1 + 1):
            cells[(x, y)] = key
        cells[(x0, y)] = "L" if key != "D" else "M"
        cells[(x1, y)] = "K"
    cells[(11, 25)] = cells[(12, 25)] = "W"
    return cells


def build(name, greater=False):
    """Returns (sprite, emissive mask or None)."""
    rows = art.parse(greater_interior(name) if greater else ORBS[name], INNER)
    table = swatches_of(name)
    cx, cy = SIZE / 2, SIZE / 2 - (2 if greater else 0)
    ox, oy = int(cx - INNER / 2), int(cy - INNER / 2)
    sprite = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    mask = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 255))
    px, mk = sprite.load(), mask.load()
    glow = GLOW_KEYS + GLOW_EXTRA.get(name, "")
    for y in range(SIZE):
        for x in range(SIZE):
            if not in_disc(x, y, cx, cy, INNER + 2):
                continue
            if in_disc(x, y, cx, cy, INNER):
                key = rows[y - oy][x - ox]
                px[x, y] = table[key]
                if key in glow and name != "empty":
                    mk[x, y] = (255, 255, 255, 255)
                continue
            lit = -((x + 0.5 - cx) + (y + 0.5 - cy)) / (INNER / 2 + 1)
            px[x, y] = GLASS["3"] if lit > 0.45 else GLASS["1"] if lit < -0.45 else GLASS["2"]
    for (gx, gy), key in GLINT.items():
        px[ox + gx, oy + gy] = GLASS[key]
        mk[ox + gx, oy + gy] = (0, 0, 0, 255)
    if greater:
        for (x, y), key in claw_setting().items():
            px[x, y] = art.INK if key == "o" else BRASS[key]
            mk[x, y] = (0, 0, 0, 255)
    outlined = sprite.copy()
    out = outlined.load()
    for y in range(SIZE):
        for x in range(SIZE):
            if px[x, y][3]:
                continue
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nx, ny = x + dx, y + dy
                if 0 <= nx < SIZE and 0 <= ny < SIZE and px[nx, ny][3]:
                    out[x, y] = art.INK
                    break
    return outlined, (None if name == "empty" else mask)


def build_fill():
    """Five frames: the gas at 1/5 .. 5/5 of the interior's height, in four flat grays with a billowing top, laid on the
    plain orb's interior disc. The glint texels stay clear so the glass still shines over the tinted gas."""
    grays = {"s": 255, "b": 200, "m": 150, "d": 105}
    bumps = [0, 0, 1, 1, 2, 1, 1, 0, 0, 1, 2, 2, 1, 0, 0, 1, 1, 2, 1, 0]
    sheet = Image.new("RGBA", (SIZE * 5, SIZE), (0, 0, 0, 0))
    px = sheet.load()
    origin = int(SIZE / 2 - INNER / 2)
    for level in range(5):
        top_base = INNER - (level + 1) * INNER // 5
        for x in range(INNER):
            top = top_base + (0 if level == 4 else bumps[(x + level * 3) % INNER])
            for y in range(max(top, 0), INNER):
                if not in_disc(origin + x, origin + y, SIZE / 2, SIZE / 2, INNER) or (x, y) in GLINT:
                    continue
                depth = y - top
                if depth == 0 and level < 4:
                    key = "s"
                elif depth <= 2:
                    key = "b"
                elif (x + 0.5 - INNER / 2) + (y + 0.5 - INNER / 2) > 7:
                    key = "d"
                else:
                    key = "m"
                value = grays[key]
                px[level * SIZE + origin + x, origin + y] = (value, value, value, 255)
    return sheet


def main():
    check = "--check" in sys.argv
    missing = [name for name in art.ALL if name not in ORBS]
    if missing:
        raise SystemExit("no orb for: " + ", ".join(missing))
    jobs = [("orb_empty", "empty", False), ("greater_orb_empty", "empty", True)]
    jobs += [("orb_" + name, name, False) for name in art.ALL]
    jobs += [("greater_orb_" + name, name, True) for name in art.ASPECTS]
    stale = []
    for file_name, name, greater in jobs:
        sprite, mask = build(name, greater)
        if not art.save(sprite, os.path.join(ITEM_DIR, file_name + ".png"), check):
            stale.append(file_name)
        if mask and not art.save(mask, os.path.join(MASK_DIR, file_name + ".png"), check):
            stale.append("items_emissive/" + file_name)
    if not art.save(build_fill(), FILL_PATH, check):
        stale.append("orb_fill")
    if stale:
        print("differs: " + ", ".join(stale))
        sys.exit(1)
    print(("checked" if check else "wrote") + " %d orbs, their masks and the fill sheet" % len(jobs))


if __name__ == "__main__":
    main()
