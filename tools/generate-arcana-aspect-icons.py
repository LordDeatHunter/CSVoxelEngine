"""Deterministic generator of the 27 aspect glyphs of the magic system (17 aspects, 10 fused).

Writes OpenGLTest/assets/textures/arcana/aspects/<name>.png, 16x16 each. Every glyph is a hand-placed pixel map
below (no noise, no scaling): a body of at most 14x14 texels in its aspect's five-swatch ramp
(arcana_art_common.ramp), lit from the top left, inside one shared one-texel ink contour, so the family has one
line weight, one light and one pixel size, and each glyph has its own silhouette.

Map keys: '.' empty, k/d/m/l/w the ramp from deep shade to glint, 'o' an ink line inside the body, any other
letter an extra swatch named in the glyph's own table.

Run from the repo root:
    python -I tools/generate-arcana-aspect-icons.py           (writes the 27 glyphs)
    python -I tools/generate-arcana-aspect-icons.py --check   (exit 1 if any file differs)
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import arcana_art_common as art  # noqa: E402

OUT_DIR = os.path.join(art.TEXTURES, "arcana", "aspects")
SIZE = 16

GLYPHS = {}
EXTRA = {}

# ---- everyday -------------------------------------------------------------------------------------------------

GLYPHS["fire"] = [  # a flame with a side lick
    "................",
    "........m.......",
    ".......mm.......",
    ".......mlm......",
    "......mllm......",
    ".....mmllmm.....",
    "..m..mlllmm.m...",
    "..mm.mllwlmmm...",
    "..mmmmlwwllmm...",
    "..mmllwwwwlmd...",
    "..dmllwwwwlmd...",
    "..dmmlwwwwlmd...",
    "...ddmlwwlmd....",
    "....dddmmdd.....",
    "................",
    "................",
]

GLYPHS["frost"] = [  # a snowflake: four thick arms, four thin, barbs
    "................",
    ".......lm.......",
    ".....l.lm.m.....",
    "...l..llmm..m...",
    "....l..lm..m....",
    "..l..l.lm.m..m..",
    "...l..lwwm..m...",
    ".lllllwwwwmmmmm.",
    ".mmmmmwwwwddddd.",
    "...m..mwwd..d...",
    "..m..m.md.d..d..",
    "....m..md..d....",
    "...m..mmdd..d...",
    ".....m.md.d.....",
    ".......md.......",
    "................",
]

GLYPHS["water"] = [  # a drop
    "................",
    ".......l........",
    ".......lm.......",
    "......llmm......",
    "......lmmm......",
    ".....llmmmd.....",
    "....llmmmmmd....",
    "....lwmmmmmd....",
    "...llwmmmmmdd...",
    "...lwwmmmmmdd...",
    "...lmmmmmmmdd...",
    "...mmmmmmmddd...",
    "....mmmmmddd....",
    ".....dddddd.....",
    "................",
    "................",
]

GLYPHS["earth"] = [  # a boulder: lit top, front and shaded side
    "................",
    "................",
    ".....wwwll......",
    "...wwlllllll....",
    "..wlllllllllmd..",
    ".wllllllmmmmddd.",
    ".lmmmmmmdddddkk.",
    ".lmmmmmmmdddddk.",
    ".mmmmmmmmdddddk.",
    ".mmmmkmmmddddkk.",
    ".mmmkmmmmdddkkk.",
    ".dmmmmmmddddkk..",
    "..ddddddkkkkk...",
    "................",
    "................",
    "................",
]

GLYPHS["air"] = [  # three gusts that end in curls
    "................",
    "................",
    ".........ww.....",
    "........w..l....",
    "...........l....",
    ".wwlllllllll....",
    "................",
    "...llllmmmmmm...",
    ".............m..",
    ".mmmmmm......m..",
    ".......d...dd...",
    ".....d.d........",
    "......d.........",
    "................",
    "................",
    "................",
]

GLYPHS["growth"] = [  # a sprout: two leaves on a stem
    "................",
    "................",
    "..mmm...........",
    ".mlllm....mmmm..",
    ".mlwllm..mlllm..",
    ".mmlwlm.mllwlm..",
    "..mmllmmmlwlmm..",
    "...mmmmdmllmm...",
    ".....ddddmmm....",
    "......kd........",
    "......kd........",
    "......kdd.......",
    ".....kkdd.......",
    "................",
    "................",
    "................",
]

# ---- forces ---------------------------------------------------------------------------------------------------

GLYPHS["storm"] = [  # a lightning bolt
    "................",
    ".......mllll....",
    "......mlwll.....",
    ".....mlwll......",
    "....mlwll.......",
    "...mlwwllllll...",
    "...mmmmwwwlm....",
    "......mwwlm.....",
    ".....mwwld......",
    ".....mwld.......",
    "....mwld........",
    "....mld.........",
    "...mmd..........",
    "...md...........",
    "..dd............",
    "................",
]

GLYPHS["void"] = [  # a vortex: rings winding into a hole
    "................",
    ".....wwwwlll....",
    "...wwlllllllll..",
    "..wllkkkkkkkmml.",
    "..wlkkwwwllkkmm.",
    ".wlkkwldddmlkkm.",
    ".wlkwldkkkdmkkm.",
    ".llkwldkkkdmkmm.",
    ".llklmddkddmkmd.",
    ".lmkkmmdddmmkmd.",
    "..mmkkmmmmmkmdd.",
    "..dmmkkkkkkmdd..",
    "...ddmmmmmmdd...",
    ".....ddddddd....",
    "................",
    "................",
]

GLYPHS["light"] = [  # a sun: a disc and eight rays
    "................",
    ".......ll.......",
    "..l....ll....m..",
    "...l........m...",
    "......llll......",
    ".....lwwwwlm....",
    "....lwwwwwlm....",
    ".ll.lwwwwllm.mm.",
    ".ll.lwwwllmd.md.",
    "....lwlllmmd....",
    ".....mlmmmd.....",
    "......dddd......",
    "...m........d...",
    "..m....md....d..",
    ".......md.......",
    "................",
]

GLYPHS["blood"] = [  # a soaked edge that drips
    "................",
    ".mllllllllmmmmm.",
    ".mlwwllmmmmmmmd.",
    ".mmmmmmmmmmmddd.",
    "..mlm.mlmm.mdd..",
    "..mlm.mlmm.mdd..",
    "..mmm.mlmm..d...",
    "...m..mlmm......",
    "......mlmd..m...",
    "......mmmd.mld..",
    ".......md..mdd..",
    "............d...",
    ".......ml.......",
    ".......md.......",
    "................",
    "................",
]

# ---- oddities -------------------------------------------------------------------------------------------------

GLYPHS["time"] = [  # an hourglass, sand running
    "................",
    "..lllllllllllm..",
    "..dmmmmmmmmmdd..",
    "...lwwwwwwwwd...",
    "...lmmmmmmmmd...",
    "....lmmmmmmd....",
    ".....lmmmmd.....",
    "......lmmd......",
    "......lwmd......",
    ".....lwwmwd.....",
    "....lwwwmwwd....",
    "...lwwmmmmwwd...",
    "...lmmmmmmmmd...",
    "..lllllllllllm..",
    "..dmmmmmmmmmdd..",
    "................",
]

GLYPHS["gravity"] = [  # a weight pressing down on a line
    "................",
    "......lmmd......",
    "......lmmd......",
    "......lmmd......",
    "......lmmd......",
    "......lmmd......",
    "..llllwmmddddd..",
    "...lwwmmmmddd...",
    "....lmmmmmdd....",
    ".....lmmmdd.....",
    "......mmdd......",
    ".......dd.......",
    "................",
    ".lmmmmmmmmmmddd.",
    ".dddddddddddddk.",
    "................",
]

GLYPHS["mirror"] = [  # a framed pane with a glint across it
    "................",
    ".....dddddd.....",
    "....dllllllk....",
    "...dlwwlllmmk...",
    "...dwwlllmmlk...",
    "...dwlllmmlwk...",
    "...dlllmmlwwk...",
    "...dllmmlwwmk...",
    "...dlmmlwwmmk...",
    "...dmmlwwmmmk...",
    "...dmlwwmmmmk...",
    "...dlwwmmmmmk...",
    "...dwwmmmmmmk...",
    "....dmmmmmmk....",
    ".....kkkkkk.....",
    "................",
]

GLYPHS["hunger"] = [  # a ragged maw from the front: two rows of teeth around the dark
    "................",
    "...mm...mm..m...",
    ".mmllmmmllmmmm..",
    ".mllmmmmmmmmmmd.",
    ".mmmmmmmmmmmmdd.",
    ".mwwmwwmwwmwwmd.",
    ".owwowwowwowwod.",
    ".oowoowoowoowoo.",
    ".oooooooooooooo.",
    ".owoowoowoowooo.",
    ".mwwowwowwowwod.",
    ".mwwmwwmwwmwwdd.",
    ".mmmmmmmmmmdddd.",
    "..dmmddmmdddd.d.",
    "...dd..dd..d....",
    "................",
]

# ---- worldly --------------------------------------------------------------------------------------------------

GLYPHS["echo"] = [  # a source and three rings leaving it
    "................",
    "......mm...dd...",
    ".......mm...dd..",
    "........mm..dd..",
    "...ll...mm...dd.",
    "....ll...mm..dd.",
    ".....ll..mm..dd.",
    ".ww..ll..mm..dd.",
    ".ww..ll..mm..dd.",
    ".....ll..mm..dd.",
    "....ll...mm..dd.",
    "...ll...mm...dd.",
    "........mm..dd..",
    ".......mm...dd..",
    "......mm...dd...",
    "................",
]

GLYPHS["metal"] = [  # an anvil
    "................",
    "................",
    "................",
    ".wwwlllllllll...",
    ".lmmmmmmmmmmmmm.",
    "..mmmmmmmmmmdd..",
    "...dmmmmmmdd....",
    ".....lmmmd......",
    ".....lmmmd......",
    ".....lmmmd......",
    "....llmmmdd.....",
    "..wllmmmmmddd...",
    "..mmmmmmmmdddk..",
    "..dddddddddkkk..",
    "................",
    "................",
]

GLYPHS["soul"] = [  # a wisp with eyes and a curling tail
    "................",
    ".....mmmmm......",
    "....mlllllm.....",
    "...mlwwllllm....",
    "...mlwllllmmm...",
    "...mloolooomm...",
    "...mloolooomd...",
    "...mmllllmmmd...",
    "....mmllmmmdd...",
    ".....mmmmmdd....",
    "......mmmddd....",
    ".......mddd..d..",
    "........dddddd..",
    "..........dd....",
    "................",
    "................",
]

# ---- fused ----------------------------------------------------------------------------------------------------

GLYPHS["steam"] = [  # three plumes rising
    "................",
    "..ww...ww...ll..",
    "..wl...wl...lm..",
    ".wl...wl...lm...",
    ".wl...wl...lm...",
    ".ll...ll...mm...",
    "..ll...ll...mm..",
    "..lm...lm...md..",
    "...lm...lm...md.",
    "...mm...mm...dd.",
    "..mm...mm...dd..",
    "..md...md...dd..",
    ".md...md...dk...",
    ".dd...dd...kk...",
    "................",
    "................",
]

GLYPHS["magma"] = [  # a cone that spits
    "................",
    "......w...w.....",
    "....w..ww.......",
    "......wllw.w....",
    "......lmml......",
    ".....kdlmdk.....",
    ".....kdmlkk.....",
    "....kddlmkkk....",
    "....kdmlmkkk....",
    "...kddmlkkmkk...",
    "...kdmlmkklmk...",
    "..kddmlkkkkmlk..",
    "..kdmlmkkkklmk..",
    ".kkkkkkkkkkkkkk.",
    "................",
    "................",
]
EXTRA["magma"] = {"k": "3A1C1C", "d": "6E2A22", "l": "FF8A2A", "w": "FFD75A"}

GLYPHS["mud"] = [  # a splat with a flung clot
    "................",
    "................",
    "......l.....m...",
    ".....lmd........",
    "......d...l.....",
    "....wllmm.......",
    "..wllmmmmmmm.m..",
    ".wlmmlmmmmmmmmd.",
    ".lmmmmmmmkkmmdd.",
    ".mmmkkmmmmmmddd.",
    "..dmmmmmmmdddd..",
    "...ddd.dddd.d...",
    "....d...dd......",
    "................",
    "................",
    "................",
]

GLYPHS["blizzard"] = [  # a snow cloud shedding flakes
    "................",
    ".....lll........",
    "...llwwwl.mmm...",
    "..lwwwwwwmllmm..",
    ".lwwwlllllllmmd.",
    ".llllllmmmmmmdd.",
    "..mmmmmmmdddd...",
    "................",
    "...w.....w......",
    "..wlw...wlw.....",
    "...w..w..w...w..",
    ".....wlw....wlw.",
    "......w......w..",
    "................",
    "................",
    "................",
]

GLYPHS["plasma"] = [  # a core throwing crooked arcs
    "................",
    ".m.........l....",
    ".lm.......lm....",
    "..lm......m.....",
    "...lm....lm.....",
    "....lmllmm...mm.",
    ".....lwwlm.mml..",
    ".mm..lwwwlmm....",
    "..lmmlwwwl......",
    ".....mlwwlm.....",
    "....mm.mm.lm....",
    "...ml...m..lm...",
    "..ml....lm..mm..",
    "..m......m...m..",
    ".........m......",
    "................",
]

GLYPHS["tempest"] = [  # a funnel
    "................",
    ".wwlllllllllmm..",
    ".lmmmmmmmmmmdd..",
    "................",
    "...wlllllllmm...",
    "...lmmmmmmmdd...",
    "................",
    ".....wllllmm....",
    ".....lmmmmdd....",
    "................",
    ".......wlmm.....",
    ".......lmdd.....",
    "................",
    ".........lm.....",
    ".........md.....",
    "................",
]

GLYPHS["crystal"] = [  # three shards on a base
    "................",
    ".......lm.......",
    "......lwmm......",
    "......lwmd......",
    "......lwmd......",
    "..l...lwmd..m...",
    ".llm..lwmd.lmm..",
    ".lwmm.lwmd.lwmd.",
    ".lwmd.lwmd.lwmd.",
    "..lwmdlwmdlwmd..",
    "..lwmdlwmdlwmd..",
    "...lmmlwmdlmd...",
    "...kkdmmmddkk...",
    "....kkkkkkkk....",
    "................",
    "................",
]

GLYPHS["rot"] = [  # a toadstool
    "................",
    ".....mmmmmm.....",
    "...mmllllmmmm...",
    "..mllwwlmmwwmm..",
    ".mllwwlmmmwwmdd.",
    ".mlllmmwwmmmddd.",
    ".mmmmmmwwmmdddd.",
    ".dddddddddddddk.",
    "....kkwllmkk....",
    "......wllm......",
    "......wlmm......",
    "......wlmm......",
    ".....wllmmd.....",
    ".....llmmdd.....",
    "................",
    "................",
]

GLYPHS["eclipse"] = [  # a dark disc with a burning edge
    "................",
    ".......ww.......",
    ".l...wwwwll..l..",
    "...wwwmmmmlll...",
    "..wwmmmmmmmmll..",
    "..wmmmmmmmmmml..",
    ".wwmmmmmmmmmkll.",
    ".wwmmmmmmmmkkll.",
    ".wlmmmmmmmkkkll.",
    ".llmmmmmmkkkkll.",
    "..lmmmmmkkkkkl..",
    "..llmmkkkkkkll..",
    "...lllkkkklll...",
    ".l...llllll..l..",
    ".......ll.......",
    "................",
]

GLYPHS["prism"] = [  # a prism splitting a beam
    "................",
    "......ww........",
    "......wm........",
    ".....wlmd.......",
    ".....wlmd.......",
    "....wllmmd......",
    "....wlmmmd..aa..",
    "...wllmmmmdaa...",
    ".wwwlmmmmmdbbbb.",
    "..wllmmmmmmdcc..",
    "..wlmmmmmmmd.cc.",
    ".wllmmmmmmmmd...",
    ".wddddddddddd...",
    "................",
    "................",
    "................",
]
EXTRA["prism"] = {"a": "FFE36A", "b": "6FE0C8", "c": "6FA8FF"}


def build(name):
    swatches = art.ramp(name)
    for key, value in EXTRA.get(name, {}).items():
        swatches[key] = art.rgb(value) + (255,)
    return art.paint(art.parse(GLYPHS[name], SIZE), swatches)


def main():
    check = "--check" in sys.argv
    missing = [name for name in art.ALL if name not in GLYPHS]
    if missing:
        raise SystemExit("no glyph for: " + ", ".join(missing))
    stale = [name for name in art.ALL if not art.save(build(name), os.path.join(OUT_DIR, name + ".png"), check)]
    if stale:
        print("differs: " + ", ".join(stale))
        sys.exit(1)
    print(("checked" if check else "wrote") + " %d glyphs in %s" % (len(art.ALL), OUT_DIR))


if __name__ == "__main__":
    main()
