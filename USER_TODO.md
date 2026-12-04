# USER_TODO — placeholder art to replace

> Every stand-in asset an agent adds goes here: the file, what made it, and what a replacement has
> to keep. Tick an entry and delete it once the real art is in. If a `tools/` generator wrote the
> file, remove or repoint that generator in the same change, or a re-run puts the placeholder back.
> Current list as of 2026-11-14. Sound is not tracked here: features that need it wait in
> `plans/TODO.md` (`M-26`).

## Items

- [ ] **Arid strata** — `blocks/red_sandstone.png` and `blocks/ochre_clay.png` are generated 32x32 opaque stand-ins. Replace with hand-drawn rust and warm ochre stone tiles; keep seamless cube faces, opaque pixels and distinct band colors.

- [ ] **Everfuels** — `items/everfuel.json` (Eternal Everfuel) and `items/fragile_everfuel.json` both reuse `items/coal.png`; give each its own 32x32 sprite (the fragile one visibly cracked or brittle) so the two read apart from coal and from each other.
- [ ] **Stumps** — `blocks/<species>_stump.json` reuse each log's side and end tiles on `models/block/stump.json`; give them their own cut-wood tile if the ring should differ from a log's end.
- [ ] **Jungle** — `blocks/jungle_mud.png` is the dirt tile darkened (generated once in PowerShell; no generator to remove), and `jungle_log`, `jungle_leaves`, `jungle_stump` and the distinct `jungle_giant_*` blocks reuse the oak log/leaf tiles; give them their own jungle art (a mossy mud, a darker bark, broad glossy leaves). Keep `jungle_mud.png` 32x32.
- [ ] **Jungle rework** — `tools/generate-jungle-rework-art.py` recolors existing tiles into `blocks/mahogany_log_side.png`/`_top.png`, `mahogany_leaves.png` + `mahogany_leaves_textureless.png` (oak tiles to a red-brown bark and darker leaves), `jungle_vine.png` (the sky vine in deep greens), `overgrown_stone.png` and `mossy_cobblestone.png` (stone/cobblestone with hashed moss patches). Draw real ones (32x32, small palettes) and delete the script.
- [ ] **Arrow model** — `models/item/arrow.bbmodel` (the arrow nocked on a bow, in flight, stuck where it hit and lying as a drop; built in Blockbench over MCP: six cubes, a shaft, a three-tier flint head and crossed fletching, an 11-color 16x16 skin taken from `items/flint_arrow.png` embedded). Reshape the stepped head and repaint the skin; keep it upright (tip +Y), centered on the origin, cubes unrotated and inside a group. The hand and the inventory keep the sprite.
- [ ] **Javelin model** — `models/item/javelin.bbmodel` (the first 3D item, built in Blockbench over MCP: nine cubes, a generated 32x32 skin embedded). Reshape the blocky stone head and repaint the skin; keep it upright (tip +Y), centered on the origin, cubes unrotated.
- [ ] **Leaf fringe tiles** — `blocks/<species>_leaves_fringe_textureless.png` (oak, spruce, baobab, stone pine, mahogany) and `blocks/sky_oak_leaves_fringe.png` are cut from the leaf tiles by `tools/generate-leaf-fringe-textures.py` (the leaf texels kept inside ~26 seeded jagged clumps). Draw real sparse leaf-clump tiles (32x32, seamless, roughly a third covered, the tinted ones gray at a mean near 98), then delete the generator.
- [ ] **Power blocks** — `models/block/shaft.json`, `hand_crank.json`, `water_wheel.json`, `clutch.json` (a rod and a
  plank collar), `gearbox.json` (a plank casing, its north face, the fast end, a log end; drawn standing still by the
  chunk), `power_hub.json` (a plank casing with three crossing `oak_log_side` axles, a log-end stub out of every face;
  drawn standing still by the chunk) and `windmill.json` (a hub and four spars with plank blades reaching 2 cells round it) are hand-written JSON
  boxes wearing `oak_log_side` and `oak_planks`. Replace with Blockbench models
  authored along Z about the cell's center axis (the power pass spins them about it); keep each axle end to end so a run
  reads as one shaft, and keep the hitbox boxes equal to the model's parts.
- [ ] **Powered machines** — `models/block/sawmill.json` and `mechanical_bellows.json` are hand-written
  one-box placeholders wearing `stone_bricks`/`cobblestone`, `oak_planks`/`anvil` and the hand bellows' tiles (the
  Blockbench MCP server was down that session). Replace with Blockbench models authored along Z (north and south are the
  ends a shaft meets), no face covering a whole cell side, with the hitbox boxes equal to the model's parts.
- [ ] **Sawdust** — `items/sawdust.png` is a generated placeholder (`tools/generate-sawdust-sprite.py`, four colors);
  delete the script once it is replaced.
- [ ] **Armor models** — `models/armor/{helmet,chestplate,leggings,boots,gloves}.bbmodel` were built through the Blockbench
  MCP with a generated 32x32 grayscale plate texture (plate, chain, trim and visor tiles) that each piece's color tints.
  Restyle in Blockbench as wanted: keep each group named and pivoted like the player model's part, every cube over its
  part, and the texture grayscale (the piece color multiplies it).
- [ ] **Pipes** — `blocks/item_pipe.png` and `blocks/fluid_pipe.png` are generated placeholders
  (`tools/generate-pipe-sprites.py`, EnderIO conduit palettes): the pipe shows the tile's middle 12 px band (rows and columns
  10..21) as a cross. `models/block/pipe_inventory.json` is a hand-written icon (the Blockbench MCP server was down).
  Delete the script once hand-drawn tiles replace them. `models/block/fluid_outlet.json` is a hand-written two-box
  placeholder (housing and nozzle); keep its hitbox boxes equal to the model's parts.
- [ ] **Steel gear and spring** — `items/steel_gear.png`, `hot_steel_gear.png`, `steel_spring.png` and
  `hot_steel_spring.png` are generated 32x32 five-color stand-ins (`tools/generate-steel-part-sprites.py`; delete it once
  they are replaced). Keep the hot pair in the glowing ramp the other hot steel parts use.
- [ ] **Boiler and steam engine** — `models/block/boiler.json` is the mud brick kiln's model retiled (stone bricks, an
  anvil-tiled dome; it must keep `KilnLayout.Kiln`'s mouth and bowl), `boiler_plating` wears `stone_bricks`, and
  `models/block/steam_engine.json` is a rod and an iron flywheel. Draw a riveted iron boiler and a beam engine.
- [ ] **Assembler** — `models/block/assembler.json` is a one-box placeholder (plank sides, anvil ends).
- [ ] **Windmill icon** — the windmill's inventory icon and recipe-grid cell draw its whole 5-cell sail span, far past
  the slot; it wants an icon model of its own (the hub and stubs of the sails).
- [ ] **Trip hammer** — `models/block/trip_hammer.json` is a one-box placeholder (log sides, anvil ends); it wants a frame
  with a cam-lifted hammer over the station below, the hitbox equal to its parts.
- [ ] **Stamp mill** — `models/block/stamp_mill.json` (a plank floor, a cobble mortar, log posts and beams, three anvil-tiled
  stamps) is a hand-written 2x2x2 placeholder, and `stamp_mill_frame` wears plain `oak_planks`. Keep the model inside
  0..32 with no face covering a whole cell plane and its `multiblock.boxes` around it.
- [ ] **Washed ores** — `items/washed_<copper|tin|lead|silver|gold>.png` (the crushed sprite with clean glints) and
  `items/<copper|tin|lead|silver>_flecks.png` (a pinch of grains in the crushed colors) are placeholders from
  `tools/generate-washed-ore-sprites.py`; `models/block/ore_washer.json` is a one-box placeholder (planks, cobblestone
  ends). Delete the script once hand-drawn art replaces them.
- [ ] **Machine parts** — `items/wooden_gear.png`, `bronze_gear.png`, `steel_saw_blade.png` and `hot_steel_saw_blade.png`
  are generated 32x32 five-color stand-ins (`tools/generate-machine-part-sprites.py`; delete it once they are replaced).
  `items/mold_gear.png` is a copy of the bronze gear, the silhouette input of `tools/generate-mold-models.ps1`: keep it a
  silhouette of the gear and re-run that script after changing it.
- [ ] **Plant tint tiles** — `blocks/bush_textureless.png`, `fern_textureless.png`, `tall_fern_bottom_textureless.png` and `tall_fern_top_textureless.png` are generated from their colored twins (`tools/generate-plant-textureless.py`, four grays). Hand-shade them if the quartile cut reads noisy; keep the twins' alpha masks and a mean gray near 98, then delete the generator.

Paths are under `OpenGLTest/assets/textures/items/`. All sprites are 32x32 RGBA unless noted, with
transparency around the shape.

### Armor (all pieces)

- [ ] **Leather set** — `leather_cap.png`, `leather_tunic.png`, `leather_pants.png`,
  `leather_boots.png`, `leather_gloves.png`.
- [ ] **Bronze set** — `bronze_cap.png`, `bronze_tunic.png`, `bronze_pants.png`,
  `bronze_boots.png`, `bronze_gloves.png`.
- [ ] **Iron set** — `iron_cap.png`, `iron_tunic.png`, `iron_pants.png`, `iron_boots.png`,
  `iron_gloves.png`.

A set's five pieces share one silhouette and bevel, dressed per material (stitching on leather,
rivets on metal), so keep a replacement consistent with its set. A worn piece's shell is tinted by
the **mean color of its sprite** (`ArmorLook.ColorOf`), so replacing one also changes the color the
body wears.

### Accessories

- [ ] **Charms** — `bone_charm.png`, `ember_charm.png`, `feather_charm.png`, `fire_charm.png`,
  `frost_charm.png`, `gill_charm.png`, `magnet_charm.png`, `reserve_charm.png`. Each should read
  as its own ability (bone, ember, feather, fire, frost, gill, lodestone, reserves).
- [ ] **Amulet of vigor** — `amulet_of_vigor.png`.
- [ ] **Goggles** — `goggles.png` (generated by `tools/generate-goggles-sprite.py`): a leather strap
  with two glass lenses.
- [ ] **Wisp charm, wisp ember and firebolt** — `wisp_charm.png` (an ember in a copper ring on a leather cord),
  `wisp_ember.png` (a flame with a second small tongue, the fire wisp's drop) and `firebolt.png` (a fireball whose
  flames swirl round its core, only ever seen flying as the fire wisp's missile), all generated by
  `tools/generate-fire-wisp-sprites.py`: 32x32, drawn at full resolution from shapes in flat outlined bands of one
  twelve-color palette (a six-step fire ramp, three coppers, two leathers, the charm's outline; no sprite uses more
  than eleven). All three glow: rerun
  `tools/generate-emissive-masks.py` after repainting one (its `items_emissive` mask is derived from the sprite).
- [ ] **Volcanic key** — `volcanic_key.png` (generated by `tools/generate-volcanic-key-sprite.py`): an obsidian key
  with a glowing magma bow.
- [ ] **Ember heart** — `ember_heart.png` (generated by `tools/generate-ember-heart-sprite.py`): a cracked obsidian
  heart with a molten core, thrown into the volcano arena's lava to summon its boss.
- [ ] **Volcanic boulder** — `volcanic_boulder.json` reuses `charred_stone_pebble.png` as its sprite; it only shows in
  the creative catalog (in the world the boulder flies as a magma cube), so a sprite of its own is optional.

### Staffs

- [ ] **Crystal staff** — `crystal_staff.png`. Keep it visually above the wooden staff (the
  `advanced` tier).

### Consumables

- [ ] **Mana draught** — `mana_draught.png`.
- [ ] **Broodmother drops** — `items/broodmother_fang.png`, `royal_silk.png`, `brood_dagger.png` and `webshot_bow.png`
  (32x32, 4-8 colors each), made by `tools/generate-brood-item-sprites.py` (the webshot bow is `bow.png` recolored, so
  its limb tips stay where `webshot_bow.json`'s `bow.string` names them; keep them there, or update those texels).
  Replace with hand-drawn art and delete the generator.
- [ ] **Spider egg sac** — `models/block/spider_egg_sac.json` (four boxes, built in Blockbench through the MCP and
  exported with the Java block codec) and its tile `blocks/spider_egg_sac.png` (32x32, 5 colors, painted procedurally in
  the same session). Reshape or repaint in Blockbench; keep the block's four hitboxes on the model's elements.
- [ ] **Clay pots** — `models/block/clay_pot.json` and `clay_urn.json` (six and seven stacked boxes stepping in and out,
  hand-written in the Java block format) and their tiles `blocks/clay_pot_side.png`, `clay_urn_side.png` and
  `clay_pot_top.png` (32x32, painted once by a throwaway script, no generator to remove: terracotta, glaze and slip
  ramps, each element shaded across its own columns, painted bands, cracks, a rim chip, grime). The side faces carry
  no `uv`, so each crops its side tile at its own rows and columns: a repainted tile keeps its parts on the elements
  (pot: rim rows 10-11, neck 12-15, shoulder 16-17, belly 18-27, lower belly 28-29, foot 30-31; urn: rim 2-3, neck
  4-9, shoulder 10-11, upper belly 12-15, belly 16-25, lower body 26-29, foot 30-31; each element's columns are twice
  its model x range), and the top tile's opening stays inside px 12-19. A reshaped model keeps the blocks' hitboxes on
  its elements.
- [ ] **Bone pile** — `blocks/bone_pile.png` (32x32, the pebble renderer cuts a den floor's bone chips from it), made by
  `tools/generate-bone-pile-texture.py` (ivory with a darker grain, 4 colors). Replace with hand-drawn art and delete the
  generator. The den's `den_chest` wears the miner's chest skin (`chest_ruin_underground`) until it has its own.
- [ ] **Cobweb** — `blocks/cobweb.png` (32x32 cutout, drawn on a cross model), made by `tools/generate-cobweb-texture.py`
  (an orb web of 1 px threads, 3 colors). Replace with hand-drawn art and delete the generator.
- [ ] **Rope** — `blocks/rope.png` (32x32 cutout, drawn on a cross model), made by `tools/generate-rope-texture.py`
  (a 4 px twisted strand down the middle, 4 colors, tiling vertically every 8 px). Keep the strand centered and
  vertically tileable. Replace with hand-drawn art and delete the generator. The
  `oak_support_beam` wears the oak log's tiles and the `outpost_chest` the wooden chest's skin until they have their own.
- [ ] **Places of interest tiles** — `blocks/bone_block.png` (Giant Bone, the desert ribcage's ribs and skull,
  5 colors), `blocks/tattered_canvas.png` (the abandoned campsite's tent cloth, 8 colors), `blocks/goblin_bedroll.png`
  and `blocks/chieftain_bedroll.png` (the goblin hideout's mats, a straw-headed hide and a red-trimmed fur), 32x32 opaque,
  made by
  `tools/generate-poi-ruin-tiles.py`. Redraw at single-texel detail with 4-8 well-separated shades per hue (the bone
  reads on every face, since ribs run every way), then delete the generator.
- [ ] **Goblin hideout map pin** — `ui/map/hideout.png` (32x32, 9 colors: a grassy mound with a plank door and two
  red eyes in the doorway, outlined like the other pins), made by `tools/generate-dungeon-map-icons.py`. Redraw (it sits
  low in contrast on forest green), then delete the generator.
- [ ] **Forgefather's Signet** — `items/forgefathers_signet.png` (the deep forge hall's relic, 32x32, 10 colors: a gold
  signet ring, an ember anvil on its black stone), made by `tools/generate-forge-relic-sprite.py`. Redraw, then delete the
  generator. The `forge_hall_chest` wears the bronze chest's skin and the `forge_vault_chest` the iron chest's.
- [ ] **Apple tree** — `blocks/apple_leaves.png` (the sky oak's leaf tile with three 11-texel apples set in) and
  `blocks/hanging_apple.png` (the apple at half size on a stem), made by `tools/generate-apple-tree-tiles.py` from the
  user's `items/apple.png` (committed art). Redraw both (the leaves keep the sky oak's teal), then delete the generator.
- [ ] **Windwalker's Pendant** — `items/windwalkers_pendant.png` (the sky citadel's relic, 32x32, 8 colors: a crystal
  teardrop in a silver cap on a chain), made by `tools/generate-citadel-relic-sprite.py`. Redraw, then delete the generator.
  The `citadel_chest` wears the sky ruin chest's skin and the `citadel_vault_chest` the iron chest's.
- [ ] **Saint's Knucklebone** — `items/saints_knucklebone.png` (the catacombs' relic, 32x32, 10 colors: a gold-bound
  knucklebone on a red cord), made by `tools/generate-catacomb-relic-sprite.py`. Redraw, then delete the generator. The
  `catacomb_chest` wears the miner's chest skin and the `reliquary_chest` the iron chest's until they have their own.
- [ ] **Spider silk and scorpion stinger** — `spider_silk.png`, `scorpion_stinger.png` (32x32, drawn at half
  resolution, small palettes). Made by
  `tools/generate-crawler-item-sprites.py`: replace them by editing that generator (or remove it in the same change), or a
  re-run puts the placeholder back.
- [ ] **Wildlife drops** — `raw_venison.png`, `cooked_venison.png`, `raw_boar_meat.png`, `cooked_boar_meat.png`,
  `hide.png`, `feather.png`, `boar_tusk.png`, `dire_tusk.png`, `dragonfly_wing.png` (32x32, drawn at half
  resolution, small palettes; the wing's film is half transparent). Made by
  `tools/generate-wildlife-item-sprites.py`: replace them by editing that generator (or remove it in the same
  change), or a re-run puts the placeholders back.
- [ ] **Sea animal drops** — `raw_cod.png`, `cooked_cod.png`, `raw_salmon.png`, `cooked_salmon.png`, `raw_tuna.png`,
  `cooked_tuna.png` and `shark_tooth.png` (32x32, drawn at half resolution, 3 to 6 colors each; `jellyfish_gel.png` is
  hand-drawn art now and no longer generated). Made by `tools/generate-sea-item-sprites.py`: replace them by editing that generator (or remove
  it in the same change), or a re-run puts the placeholders back.
- [ ] **Crab drops** — `crab_claw.png` and `cooked_crab_claw.png` (32x32, drawn at half resolution, 7 colors each: an
  upright open pincer, dull orange raw, bright red cooked, white meat at the break) and `sharp_crab_claw.png` (a single
  hooked finger lying like a knife, a pale edge and a dark point, 7 colors). Made by
  `tools/generate-crab-item-sprites.py`: replace them by editing that generator (or remove it in the same change), or a
  re-run puts the placeholders back.
- [ ] **Leather works** — `salt.png`, `salted_hide.png`, `leather.png`, `bark.png` (32x32, drawn at
  half resolution, small palettes) and the `rock_salt.png` block tile (a hashed speckle). Made by
  `tools/generate-leather-sprites.py`: replace them by editing that generator (or remove it in the same change), or a
  re-run puts the placeholders back. The fleshing beam, leather table and tanning vat models
  (`models/block/fleshing_beam.json`, `leather_table.json`, `tanning_vat.json`) are plain boxes wearing the oak tiles.
- [ ] **Codex Arcana** — `codex_arcana.png`, a closed leather book with a rune circle on its cover
  (`tools/generate-codex-sprite.py`: replace it by editing that generator, or remove the generator in the
  same change, or a re-run puts the placeholder back).

### Tools and weapons

- [ ] **Shields** — `wooden_shield.png`, `copper_shield.png`, `bronze_shield.png`, `iron_shield.png`,
  `steel_shield.png`, `hot_steel_shield.png` (`tools/generate-shield-sprites.py`: a heater shield of vertical planks
  with a metal rim and boss, 7 colors each). Keep the face pointing at the viewer (the held display shows it head-on
  while guarding), then delete the generator.
- [ ] **Flint and steel** — `flint_and_steel.png` and `iron_striker.png` (`tools/generate-flint-and-steel-sprite.py`: a C-shaped striker over a flint chip, 9 colors, and the striker alone). Replace with hand-drawn art and delete the generator.
- [ ] **Bronze handsaw** — `bronze_handsaw.png`, `bronze_saw_blade.png` and the blade's silhouette `mold_saw.png` (`tools/generate-handsaw-sprites.py`: a toothed bronze blade on a wooden loop grip, 5-9 colors). Keep `mold_saw.png` a black silhouette of the blade and re-run `tools/generate-mold-models.ps1` after changing it, then delete the generator.
- [ ] **Slingshot** — `items/slingshot.png` (32x32, a forked branch with a leather-wrapped handle, 6 colors), made by `tools/generate-slingshot-sprite.py` from `bow.png`'s and `leather.png`'s colors. The band is drawn by code between the prong tips `slingshot.json`'s `bow.string.top`/`bottom` name (texels (8, 4) and (24, 4)) and the hand holds `grip` (16, 24): keep them there, or update those texels. Replace with hand-drawn art, then delete the generator.
- [ ] **Stone pebbles** — `<stone>_pebble.png` for stone, sandstone, red_sandstone, frost_stone, charred_stone, basalt and hellrock, the `blocks/cobbled_<stone>.png` tiles (all but stone, whose cobble is cobblestone) and `blocks/flint.png` (the flint pile's stones) (`tools/generate-stone-pebble-art.py`: the flint sprite, cobblestone and stone tiles recolored onto four steps of each stone's palette). Replace with hand-drawn art; keep the tiles seamless and opaque, then delete the generator.
- [ ] **Bow** — `bow.png`. The painted string was cut out of the sprite (the string is drawn by code between the
  limb tips the item's `bow.string.top`/`bottom` name, texels from the top-left); a redrawn bow keeps no string and
  updates those two texels to its own limb tips.

- [ ] **Hoes** — `items/primitive_hoe.png`, `items/iron_hoe.png` and `items/iron_hoe_head.png` (32x32, a thin blade
  set across the end of a wooden haft, a flint blade lashed with vine and an iron one; 5-7 colors per ramp), made by
  `tools/generate-farming-textures.py`. Keep the blade at the top-left and the haft running down to the bottom-right,
  like the other tools. Replace with hand-drawn art, then drop the sprites from the generator.

### Ingot piles

- [ ] **Ingot cube tiles** — `blocks/<metal>_ingot_block.png` (copper, tin, bronze, vulcanite) are flat generated 32x32 tiles squashed onto the ingots of a pile; replace with hand-drawn metal faces.

### Drops

- [ ] **Bone** — `bone.png`. Made by `tools/generate-skeleton-model.py`.
- [ ] **Bloom** — `bloom.png`. The bloomery output.
- [ ] **Sandworm fang** — `sandworm_fang.png`. Made by `tools/generate-sandworm-model.py`.

### Tin (everything but the ring)

- [ ] **Tin ingot** — `tin_ingot.png`.
- [ ] **Cassiterite ore (item)** — `cassiterite_ore.png` (the raw ore chunk, not the block tile below).
- [ ] **Tin tool heads** — `tin_axe_head.png`, `tin_pickaxe_head.png`, `tin_sword_head.png`
  (the sword head is 42x42).
- [ ] **Tin tools** — `tin_axe.png`, `tin_pickaxe.png`, `tin_sword.png`. The sword is 42x42 (the
  large-sword exception); everything else is 32x32. Keep the tool-family silhouettes so tin reads
  as the same tools in a weaker metal.

### Vulcanite (the heads and the sword)

Made by `tools/generate-vulcanite-sprites.py` as palette swaps of the iron sprites (the gray metal
repainted with the six shades of the committed `vulcanite_shard.png`, the wooden haft kept): re-running
puts the placeholders back (`--check` compares), so remove or repoint that generator with the replacement.
The shard, `vulcanite_ingot.png` (refined vulcanite), `vulcanite_pickaxe.png` and `vulcanite_axe.png` are
committed art and not listed. The Bleeding Edge head (`bleeding_edge_head.png`) is hand-drawn art at 32x32 and is not generated; the other heads are 32x32.

- [ ] **Vulcanite tool heads** — `vulcanite_pickaxe_head.png`, `vulcanite_axe_head.png`.

### Magmasteel (the volcano dungeon's tier)

Made by `tools/generate-magmasteel-sprites.py` as palette swaps of the iron sprites (the gray metal repainted with a
fixed six-shade ramp from black steel to an ember glow, the wooden haft kept): re-running puts the placeholders back
(`--check` compares), so remove or repoint that generator with the replacement. All 32x32 but the sword, which keeps
the iron sword's canvas. Worn armor is drawn in the mean color of its sprite (`ArmorLook.ColorOf`), so keep the
pieces dark red-black.

- [ ] **Magmasteel ingot** — `magmasteel_ingot.png`.
- [ ] **Magmasteel armor** — `magmasteel_cap.png`, `magmasteel_tunic.png`, `magmasteel_pants.png`,
  `magmasteel_boots.png`, `magmasteel_gloves.png`.
- [ ] **Magmasteel tools and heads** — `magmasteel_sword.png`, `magmasteel_axe.png`, `magmasteel_pickaxe.png`,
  `magmasteel_sword_head.png`, `magmasteel_axe_head.png`, `magmasteel_pickaxe_head.png`.

### Progression rework

Made by `tools/generate-progression-sprites.py` as palette swaps of existing sprites and tiles (each repainted with a
fixed five-shade ramp by luminance rank): re-running puts the placeholders back (`--check` compares), so remove the
replaced entry from its `SPRITES` list with the replacement.

- [ ] **Fireclay ball** — `items/fireclay_ball.png` (a recolored mudball).
- [ ] **Fireclay** — `blocks/fireclay.png` (a pale cream clay tile; a recolored sea clay).
- [ ] **Faucet** — `blocks/faucet.png` (the smeltery faucet's fire-brick tile; a recolored mud brick) and its model
  `models/block/faucet.json` (a channel from the back of the cell to a spout turned down at its middle; keep the spout's
  underside at `CastingRenderer.FaucetSpoutY` and centered).
- [ ] **Lead, silver and gold ores** — `blocks/galena_ore.png` (the coal tile's cobbles in lead gray),
  `blocks/argentite_ore.png` (the hematite tile's specks in silver), and their chunk items `items/galena_ore.png`, `items/argentite_ore.png`, `items/gold_ore.png` and
  `items/crushed_lead.png`, `crushed_silver.png`, `crushed_gold.png` (tin's, recolored).
- [ ] **Lead, silver and gold tools** — `items/<metal>_pickaxe.png`, `_axe.png`, `_sword.png` and their `_head` sprites
  for lead, silver and gold (tin's, the metal recolored, the haft kept).
- [ ] **Ingots, rings and ingot pile faces** — `items/<metal>_ingot.png`, `items/<metal>_ring.png` and
  `blocks/<metal>_ingot_block.png` for lead, silver, gold, pewter, sterling and electrum (tin's, recolored); the gold
  block reuses `gold_ingot_block`.
- [ ] **Lead and silver armor** — `items/<metal>_cap.png`, `_tunic.png`, `_pants.png`, `_boots.png`, `_gloves.png`
  (bronze's, recolored). Worn armor is drawn in the mean color of its sprite.
- [ ] **Steel** — `items/steel_bloom.png`, the finished parts `items/steel_pickaxe_head.png`, `_axe_head`, `_sword_head`,
  `_cap`, `_tunic`, `_pants`, `_boots`, `_gloves`, the tools `steel_pickaxe.png`, `_axe`, `_sword`, and the glowing hot
  parts `items/hot_steel_<part>.png` (iron's, recolored blue-gray and ember-red).
- [ ] **Sandworm uniques** — `items/wormscale_tunic.png` (the bronze tunic in sandy brown scale) and
  `items/fang_dagger.png` (the copper dagger in bone ivory).

## Blocks

Paths are under `OpenGLTest/assets/textures/blocks/`. All tiles are 32x32; no `tools/` generator
writes them, so replace the PNG directly. Opaque `cube_all` tiles are greedy-merged and must stay
fully opaque and tileable on both axes.

### Sea floor sediment

- [ ] **Silt, shell sand, sea clay** — `blocks/silt.png` (pale gray-brown ooze), `blocks/shell_sand.png`
  (light sand with shell flecks) and `blocks/sea_clay.png` (smooth blue-gray clay), generated by
  `tools/generate-sediment-textures.py`. All three tile on every side.

### Sea plants

- [ ] **Kelp and seagrass** — `blocks/kelp.png` (a stalk with fronds, must tile top to bottom: cells
  stack), `blocks/seagrass.png` (short blades from the tile's foot) and `items/kelp.png`, generated
  by `tools/generate-sea-plant-textures.py`.

### Hell and sky realms

- [ ] **Scorched hell rock** — `scorched_hellrock.png`.
- [ ] **Charred log** — `charred_log_side.png`, `charred_log_top.png`. The Ashlands' leafless tree;
  keep the side and end reads of a burnt log.
- [ ] **Fungal tree** — `fungal_log_side.png`, `fungal_log_top.png`, `fungal_cap.png`. The cap is
  the tree's leaves (opaque tile, teal glow). `fungal_soil.png` and `fungal_moss.png` are confirmed
  fine and are **not** placeholders.
- [ ] **Crystal tree** — `crystal_log_side.png`, `crystal_log_top.png`, `crystal_leaves.png`.
  The leaves are cutout and glow pale cyan.
- [ ] **Magic stalk** — `blocks/magic_stalk_log_side.png`, `magic_stalk_log_top.png`, `magic_stalk_leaves.png` (also the
  climbing spiral's `magic_stalk_pad` tile) and `items/magic_bean.png`, made by `tools/generate-magic-stalk-art.py`
  (4-5 colors each). Draw a vivid beanstalk bark (vertical fibers), a ringed end, broad cutout leaves (keep the
  transparent gaps) and a glinting bean; delete the generator in the same change. The basalt ruins'
  `ruin_chest_basalt` reuses the charred chest's skin; give it its own if it should read differently.
- [ ] **Sky oak leaves** — `sky_oak_leaves.png`. Cutout and swaying; untinted (the sky has no
  climate of its own), so keep transparent holes and a canopy silhouette.

### Building

- [ ] **Oak trapdoor tile** — `oak_trapdoor.png`. Fully opaque (holes would need `cutout: true` on
  `oak_trapdoor.json`); the models crop it with default UVs.
- [ ] **Anvil** — `anvil.png`. The model crops it with default UVs across the base, waist, top and
  horn, so every part must read on its own. Keep it symmetric.
- [ ] **Bellows** — `bellows_side.png`, `bellows_top.png` on a plain cube (`blocks/bellows.json`); the block wants a
  real model (boards and a pleated bag) later. Made by `tools/generate-bellows-textures.py`.
- [ ] **Bloomery tuyere** — `bloomery_tuyere.png`, the end of the clay nozzle standing out of each side wall of the
  bloomery (`models/block/bloomery.json`), drawn as a full tile on an 8x8-unit quad. Made by
  `tools/generate-bellows-textures.py`.
- [ ] **Multiblock model tiles** — made by `tools/generate-furnace-textures.py` for the kiln, bloomery and alloy
  furnace models: `kiln_soot.png` (the floor and inner walls of a flue, throat or chimney well), `kiln_daub.png` (the
  mud brick kiln's dome plaster), `bloomery_band.png` (the iron hoops round the bloomery's stack) and
  `alloy_band.png` (the copper course and the firemouth header of the alloy furnace): both straps repeat every 4
  rows, because a 2-unit band samples whichever rows its height lands on.
- [ ] **Cloud block** — `cloud_block.png`. A soft white mottle whose alpha is about 0.7; keep the
  alpha, since it is drawn in the translucent pass.
- [ ] **Slime block** — `slime_block.png`. Opaque, green gel in 4x4-texel cells with rims and
  glints; tileable on both axes (greedy-merged faces repeat it).

### Chests

Every chest is drawn in the world with one shared Blockbench model, `assets/models/block/chest.bbmodel` (a hollow
base, a hinged lid with a latch, the `open`, `close` and `wobble` clips), and differs only in its skin: a 128x128 PNG
under `assets/textures/chests/`, laid out like the model's own texture (open the model in Blockbench and paint on it,
or over a copy of `chest_wooden.png`; the model embeds the wooden skin). The inventory icon, the held block, drops and
break particles use the static `block/chest` model instead: 32x32 tiles, one per face (front, back, left, right, top, bottom), which should match the
skin. All of it is generated placeholder art from `tools/generate-chest-textures.py` (a skin's faces are cut into its
three tiles); do not re-run the script once a file is hand-painted.

- [ ] **Chest model** — `chest.bbmodel`: the shape and the three clips are a first pass (the open swing, the close
  slam with its bounce, the locked rattle); retune freely in Blockbench, the group names `Base` and `Lid` and the
  clip names must stay.
- [ ] **Wooden chest** — `chests/chest_wooden.png` (also embedded in the model); `chest_wooden_{front,back,left,right,top,bottom}.png`.
- [ ] **Iron chest** — `chests/chest_iron.png`; `chest_iron_{front,back,left,right,top,bottom}.png`.
- [ ] **Bronze chest** — `chests/chest_bronze.png`; `chest_bronze_{front,back,left,right,top,bottom}.png`.
- [ ] **Volcanic chest** — `chests/chest_volcanic.png`; `chest_volcanic_{front,back,left,right,top,bottom}.png`
  (obsidian plates under magma bands, a gold lock: the volcano dungeon's locked chest).
- [ ] **Ruin chests** — `chests/chest_ruin_surface.png`, `chest_ruin_underground.png`, `chest_ruin_sky.png`,
  `chest_ruin_hell.png`; `chest_ruin_surface_*`, `chest_ruin_underground_*`, `chest_ruin_sky_*`, `chest_ruin_hell_*`
  (front, side and top each).

The model crops each face with default UVs, and the front tile's lock plate lands across the seam
between lid and body, so keep the plate centered on that seam.

### Waystones

Each realm has a stone tile and a lower/upper rune tile.

- [ ] **Surface waystone** — `waystone_surface_stone.png`, `waystone_surface_runes.png`,
  `waystone_surface_runes_upper.png`.
- [ ] **Underground waystone** — `waystone_underground_stone.png`,
  `waystone_underground_runes.png`, `waystone_underground_runes_upper.png`.
- [ ] **Hell waystone** — `waystone_hell_stone.png`, `waystone_hell_runes.png`,
  `waystone_hell_runes_upper.png`.
- [ ] **Sky waystone** — `waystone_sky_stone.png`, `waystone_sky_runes.png`,
  `waystone_sky_runes_upper.png`.
- [ ] **Volcanic waystone** — `waystone_volcano_stone.png`, `waystone_volcano_runes.png`,
  `waystone_volcano_runes_upper.png` (recolored from the deep waystone's by
  `tools/generate-volcano-waystone-textures.py`): charred stone with ember runes, in the volcano dungeon's waystone room.

The lower shaft crops the rune tile's columns 10..21, rows 0..21; the upper shaft crops rows 12..31,
so the upper tile must continue the lower one across the cell seam. The stone tile dresses the
plinth and cap; both models are symmetric.

### Other

- [ ] **Cassiterite ore block** — `cassiterite_ore.png` (the block tile; the item sprite above is a separate file
  with the same name). Opaque and tileable.
- [ ] **Lily pad** — `lily_pad.png`. Cutout; the model crops the whole tile on top and a one-texel
  edge on the sides.
- [ ] **Hollow log ends** — `hollow_oak_log_end.png`, `hollow_spruce_log_end.png`,
  `hollow_stone_pine_log_end.png`. The end tile's default UVs
  crop its outer 3/16 band, so keep a readable cross-section ring. The outside bark is the species'
  own log tile and is not listed here.

### Farming

- [ ] **Farmland and crops** — `blocks/farmland_dry.png`, `blocks/farmland_wet.png` (opaque, tileable: furrowed tilled
  soil, the wet one darker), `blocks/wheat_stage0..3.png`, `blocks/barley_stage0..3.png` (cutout cross tiles from
  sprouts to ripe golden ears, the bare stalks rooted at the bottom edge), `blocks/wild_wheat.png`,
  `blocks/wild_barley.png` (a sparse wild tuft of the ripe plant), `blocks/cotton_plant_picked.png` (`cotton_plant.png`
  with the bolls picked off, the burrs open and empty) and the items `wheat_seeds.png`, `barley_seeds.png`, `wheat.png`,
  `barley.png` (32x32), all made by `tools/generate-farming-textures.py`. Keep the crop stages growing visibly taller
  stage by stage, then delete the generator.

### Battle tower locks and altar

All three made by `tools/generate-tower-lock-textures.py`: re-running puts the placeholders back
(`--check` compares), so remove or repoint that generator with the replacement.

- [ ] **Tower gate** — `tower_door.png`. 32x32 RGBA, a cutout with binary alpha (fully clear gaps,
  fully opaque iron): a `cube_all` portcullis seen through from both sides, with two cells stacked in
  each stairwell, so its frame should still read where the cells meet.
- [ ] **Skeleton pile** — `skeleton_pile.png`. 32x32 RGBA, fully opaque. The `skeleton_pile` model
  crops it with default UVs: the base's sides take rows 26..31 across columns 4..27, its top the
  square rows/columns 4..27; the skull's sides take rows 18..25 across columns 10..21 (the sockets
  sit there) and its top the square rows/columns 10..21.
- [ ] **Tower altar top** — `tower_altar_top.png`. 32x32, fully opaque: the top face of the
  `tower_altar` (a `cube_bottom_top` whose sides and bottom are `stone_bricks`), so keep its rim in
  the stone-brick grays where it meets the sides. The block glows (light 7), so a crystal or rune
  center that reads as lit fits.
- [ ] **Tower forcefield** — `tower_forcefield.png`, made by `tools/generate-forcefield-texture.py`
  (its own script, so re-running it touches nothing else). 32x32 RGBA, mostly transparent (alpha
  ~10%, edges ~45%): the roof dome's `cube_all` block draws translucent, and in the game the world
  shader replaces its color and alpha with its own shimmer, so this tile only shows where that term
  is off (the DevStudio). Keep it faint and seamless; it needs no detail.

### Battle tower chest

- [ ] **Tower chest** — `chests/chest_tower.png` (the skin) and `chest_tower_{front,back,left,right,top,bottom}.png`. The worldgen-only `tower_chest` (BT-5) currently reuses the underground ruin chest's skin
  (`chest.skin`: `chest_ruin_underground`) and its `chest_ruin_underground_*` tiles; same layouts as the other chests
  (see "Chests"). Repoint `tower_chest.json`'s `chest.skin` and textures when they land.

### Cave biome ores

All three made by `tools/generate-cave-ore-textures.py` as palette swaps of `malachite_ore.png` (its
brown matrix kept, its six green mineral shades repainted by luminance rank, the way `cassiterite_ore.png`
recolors it): re-running puts the placeholders back (`--check` compares), so remove or repoint that
generator with the replacement. Each must stay 32x32, fully opaque and tileable (a `cube_all`
block), and its own tile: the block's reflective `material` is keyed per tile, so a shared tile
would share it.

- [ ] **Amethyst ore** — `amethyst_ore.png`, the crystal caves' exclusive ore (violet).
- [ ] **Jade ore** — `jade_ore.png`, the fungal caves' exclusive ore (pale green).
- [ ] **Cinnabar ore** — `cinnabar_ore.png`, the magma-touched deep's exclusive ore (red).

### Emissive masks

Block masks are under `OpenGLTest/assets/textures/blocks_emissive/`, one per glowing tile, same name and size as the
tile (32x32): white where the texel glows, black where it does not (the engine reads the red channel,
so grays dim a texel's glow). All picked from the tile's own texels by a rule in
`tools/generate-emissive-masks.py` (bright and warm for flames and cracks, a hue for gems and glyphs):
re-running puts them back (`--check` compares), so remove a hand-painted mask's entry from that
generator's `MASKS`. A tile that glows whole needs no mask (glow fern, fungal glow, ember crystal,
crystal leaves); how strongly each glows is the block's `emissive` JSON.

- [ ] **Torch flame** — `torch.png` (the flame texels of the torch sheet).
- [ ] **Lamp panes** — `lantern_lit.png` (the lamp and the blue lamp share it).
- [ ] **Glow mushroom cap** — `glow_mushroom.png`.
- [ ] **Glow moss and fungal cap specks** — `glow_moss.png`, `fungal_cap.png`.
- [ ] **Ember bloom head** — `ember_bloom.png`.
- [ ] **Crystal shards and streaks** — `crystal_block.png`, `crystal_log_side.png`, `crystal_log_top.png`.
- [ ] **Magma cracks** — `magma_block.png`.
- [ ] **Charred log embers** — `charred_log_side.png`, `charred_log_top.png` (the red cracks).
- [ ] **Tower altar gems** — `tower_altar_top.png`.
- [ ] **Waystone glyphs** — `waystone_<realm>_runes.png` and `waystone_<realm>_runes_upper.png` for the
  surface, hell, sky, underground and volcano waystones.
- [ ] **Item masks** — under `OpenGLTest/assets/textures/items_emissive/`, laid out like the sprite:
  `ember_heart.png`, `ember_shard.png`, `ember_charm.png`, `fire_charm.png` (the flames, not the gold),
  `crystal_staff.png`, `wooden_staff.png` (the heads), `lava_bucket.png`.
- [ ] **Entity masks** — under `OpenGLTest/assets/textures/entities_emissive/`, the size of the model's skin
  (an entity's mask is required, so a removed mask means removing its `emissive` too; repaint it whenever the
  skin is repainted): `magma_elemental`, `magmaborn`, `ashcaller`, `cinder_knight`, `cinderwitch`, `scorchback`,
  `hellbrute` (molten veins), `fire_salamander` (blotches, plates, eyes), `fire_wisp` (all but the eyes), `skeleton`, `skeleton_warrior`, `skeleton_king`, `spider` (eyes),
  `spider_broodmother` (eyes and marks), `shardling` (crystals), `sporeling` (spots), `jellyfish` (bands).

## Entity models

Paths are under `OpenGLTest/assets/models/entity/`. Every model is a Blockbench `.bbmodel` with its
skin PNG beside it; the `tools/` generator writes both, so replace them by editing that generator
(or remove it in the same change), or a re-run puts the placeholder back (`--check` compares).

- [ ] **Goblin Chieftain** — `goblin_chieftain.json` draws the goblin's own `goblin.bbmodel` and skin, only grown
  (`scale`) with an obsidian dagger and a wooden shield in hand (CB-12). A model of its own (a feathered
  headdress or crown, bone armor) would set the camp leader apart; it needs the humanoid groups and the goblin clips plus
  `guard` and `guard_break` (`tools/generate-goblin-clips.py` writes them for the goblin).
- [ ] **Skeleton Archer and Skeleton Warrior** — `skeleton.bbmodel`/`skeleton.png` (lanky and tall, 32 px, a bow
  under `ArmL`) and `skeleton_warrior.bbmodel`/`skeleton_warrior.png` (shorter and bulkier, 28 px, a copper dagger
  under `ArmR`), 64x64 skins in the bone palette. Made by `tools/generate-skeleton-model.py`. Keep the humanoid groups
  (head and arms under the torso), the clips (`idle`, `walk`, `melee` with `impact`, `shoot` with `release`, `hurt`,
  `death`, `spawn`) that `Skeleton.ValidateContent` checks, and whole `Head`/`Torso`/`LegL`/`LegR` parts: the armor
  shells (`SkeletonOutfit`) cover them.
- [ ] **Skeleton King** — `skeleton_king.bbmodel` and `skeleton_king.png` (128x128 skin, small
  palette: the skeleton's bone shades, gold, purple, red eyes). Made by
  `tools/generate-skeleton-king-model.py`. Keep the humanoid groups (`Torso`, `Head`, `ArmL`, `ArmR`,
  `LegL`, `LegR`, with the head and arms under the torso), the clip names (`idle`, `walk`, `slam`,
  `volley`, `summon`, `hurt`, `death`, `spawn`) and their events (`impact` on `slam`, `release` on
  `volley`, `summon` on `summon`), which `SkeletonKing.ValidateContent` checks at startup, and a
  height near 3 blocks (`MobConfig.SkeletonKingHeight`).
- [ ] **Jungle Stalker and Venom Spitter** — `jungle_stalker.bbmodel`/`.png` (a black jungle cat with yellow eyes,
  128x128) and `venom_spitter.bbmodel`/`.png` (a teal, yellow-spotted toad, 64x64), made by
  `tools/generate-jungle-mob-models.py`. Keep the humanoid six (forelegs `ArmL`/`ArmR`), the clips `idle`, `walk`, the
  stalker's `run`, `crouch` and `pounce` (event `impact`), the spitter's `spit` (event `release`), `hurt`, `death`, `spawn`.
- [ ] **Bleached skull** — `blocks/bleached_bone.png` and `blocks/bleached_skull_face.png` (32x32, six colors, made by
  `tools/generate-bleached-skull-art.py`) dress `models/block/bleached_skull.json`, a six-box ox skull. Repaint both; the
  face tile is mapped whole onto the cranium's front (its bottom three sevenths hide behind the snout), so keep the
  sockets in its upper half. Delete the generator once the art is hand-made.
- [ ] **Critters** — `firefly.bbmodel`/`.png` (a dark beetle with a glowing lantern; its mask
  `textures/entities_emissive/firefly.png` is white on the lantern cube), `butterfly.bbmodel`/`.png` (orange wings veined
  and edged black), `beetle.bbmodel`/`.png` (a green-bronze scarab) and `frog.bbmodel`/`.png`, all 64x64 skins. Made by
  `tools/generate-small-critter-models.py`; authored four times too big and drawn at their entity files' `scale`. Keep the
  six humanoid group names (wings and front legs are `ArmL`/`ArmR`), everything nested under `Torso`, the clips `idle`,
  `fly` (firefly, butterfly) or `walk` (beetle, frog), `hurt`, `death` and `spawn`, and the firefly's mask matching its
  skin's layout. Delete the generator once the art is hand-made.
- [ ] **Squirrel** — `squirrel.bbmodel` (the mouse's rig in red-brown with a pale belly, tufted ears and a bushy
  upright tail on the `Tail` group; clips `idle`, `walk`, `climb` (nose up, belly to the bark), `hurt`, `death`,
  `spawn`), an embedded 64x64 skin, built in Blockbench through its MCP plugin from a throwaway session script.
- [ ] **Earthworm and tumbleweed** — `earthworm.bbmodel` (four pink segments: `Head` the front, `LegR`/`LegL` the
  back and the tail; clips `idle`, `walk` (the wriggle), `hurt`, `death`, `spawn`) and `tumbleweed.bbmodel` (three
  crossed twig hoops round a core, every group under `Torso`, whose `walk` clip is one full roll), embedded 64x64
  skins of 9 colors, built in Blockbench through its MCP plugin from a throwaway session script. Item sprite
  `worm.png` (32x32, 5 colors) from `tools/generate-worm-sprite.py`.
- [ ] **Duck and water strider** — `duck.bbmodel` (a mallard: green head, white ring, brown chest, blue wing patch;
  the shy birds' rig and clips) and `water_strider.bbmodel` (a thin body on four long legs: `ArmR`/`ArmL` the mid
  pair, `LegR`/`LegL` the hind pair; clips `idle`, `walk` (the stroke), `hurt`, `death`, `spawn`), embedded 64x64
  skins, built in Blockbench through its MCP plugin from a throwaway session script. Item sprites `raw_duck.png` and
  `cooked_duck.png`: the venison sprites palette-swapped by `tools/generate-game-meat-sprites.py duck`.
- [ ] **Small flyers** — `bat.bbmodel` and `cave_bat.bbmodel` (one rig; brown, and slate gray; clips `idle`, `fly`,
  `hang` (upside down, wings wrapped), `hurt`, `death`, `spawn`), `hummingbird.bbmodel` (green, red throat, long
  beak; `idle` and `fly` are both the wing blur) and `wind_seed.bbmodel` (a husk on a stalk under a white tuft; the
  tuft arms are `ArmR`/`ArmL`/`LegR`/`LegL`), embedded 64x64 skins of 12-14 colors, built in Blockbench through its
  MCP plugin from a throwaway session script. Keep the six humanoid group names under `Torso`.
- [ ] **Shy birds** — `owl.bbmodel` (brown barred, pale face disc, amber eyes with the emissive mask
  `textures/entities_emissive/owl.png`), `seagull.bbmodel` (white, gray back, black wing tips, yellow beak) and
  `parrot.bbmodel` (red, blue and yellow wings, long tail), embedded 64x64 skins of 13-14 colors, built in Blockbench
  through its MCP plugin from a throwaway session script. Keep the six humanoid group names (`ArmR`/`ArmL` are the
  wings, authored spread) and `Tail` under `Torso`, and the clips `idle` (wings folded), `fly`, `takeoff`, `land`,
  `hurt`, `death` and `spawn`. No bird calls yet.
- [ ] **Rats** — `cave_rat.bbmodel` and `plague_rat.bbmodel` (the mouse's rig with a snout, teeth and a `Tail` group;
  gray, and sickly green with yellow sores and red eyes), embedded 64x64 skins of 6-7 colors, built in Blockbench
  through its MCP plugin from a throwaway session script. Keep the six humanoid group names under `Torso` and the
  clips `idle`, `walk`, `bite` (with its `impact` event), `hurt`, `death` and `spawn`. The plague effect has no HUD
  icon yet.
- [ ] **The deer's kin** — `mountain_goat.bbmodel` (white, horned, bearded), `snow_hare.bbmodel` and `penguin.bbmodel`,
  embedded 64x64 skins of 5-6 colors, built in Blockbench through its MCP plugin from a throwaway session script.
  Keep the six humanoid group names and `Tail` under `Torso` and the clips `idle`, `walk`, `run` (the penguin's is its
  belly slide), `graze` (the penguin preens), `alert`, `sleep`, `hurt`, `death` and `spawn`. Item sprites
  `raw_hare.png`, `cooked_hare.png`, `raw_goat.png`, `cooked_goat.png`: the venison sprites palette-swapped by
  `tools/generate-game-meat-sprites.py` (delete it once they are drawn). `feather.png` is still the crow's dark
  feather, now shared by every bird.
- [ ] **Skittish critters and the dart frog** — `mouse.bbmodel`, `lizard.bbmodel`, `jerboa.bbmodel` (each with an
  extra `Tail` group), `grasshopper.bbmodel` (`LegL`/`LegR` the big hind legs) and `dart_frog.bbmodel` (blue with
  black spots and yellow eyes), embedded 64x64 skins of 5-7 colors. Built in Blockbench through its MCP plugin from
  a throwaway session script. Keep the six humanoid group names under `Torso` and the clips `idle`, `walk` (a hop
  cycle for the grasshopper, the jerboa and the frog), `hurt`, `death` and `spawn`.
- [ ] **Shell critters** — `snail.bbmodel`, `crystal_snail.bbmodel` (groups `Torso` > `Head` > `ArmL`/`ArmR` the eye
  stalks, `LegL`/`LegR` the two halves of the foot, `Shell`), `hermit_crab.bbmodel` and `skull_crab.bbmodel`
  (`Head` the eyes, `ArmL`/`ArmR` the claws, `LegL`/`LegR` two legs a side, `Shell`), embedded 64x64 skins of 6-7
  colors, and the mask `textures/entities_emissive/crystal_snail.png` (the shard). Built in Blockbench through its
  MCP plugin from a throwaway session script. Keep the group names and the clips `idle`, `walk`, `hide` (a looping
  pose: everything but the shell scaled and drawn in), `hurt`, `death` and `spawn`.
- [ ] **Beetle kin and the ember fly** — `scarab.bbmodel`, `cinder_beetle.bbmodel`, `dung_beetle.bbmodel`,
  `ladybug.bbmodel` (the beetle's eight groups; the dung beetle's body faces +Z behind a `Ball` group that its `walk`
  clip spins) and `ember_fly.bbmodel` (the firefly's rig with its `Lantern` group), embedded 64x64 skins of 4-7
  colors, and the masks `textures/entities_emissive/scarab.png`, `cinder_beetle.png` and `ember_fly.png`. Built in
  Blockbench through its MCP plugin from a throwaway session script. Keep the group names, the clips `idle`, `walk`
  (`fly` for the ember fly), `hurt`, `death` and `spawn`, and each mask matching its skin's layout.
- [ ] **Moths** — `moth.bbmodel`, `ember_moth.bbmodel`, `frost_moth.bbmodel`, `ash_moth.bbmodel` (one rig, four embedded
  64x64 skins of 6-8 colors: brown with eye-spots, charcoal with ember marks, pale blue, ash gray) and the masks
  `textures/entities_emissive/ember_moth.png` and `frost_moth.png` (the wing bands, spots and, on the ember moth, the
  abdomen rings). Built in Blockbench through its MCP plugin from a throwaway session script (no generator in
  `tools/`), authored four times too big and drawn at the entity files' `scale`. Keep the six humanoid group names
  (the wings are `ArmL`/`ArmR`), everything nested under `Torso`, the clips `idle`, `fly`, `hurt`, `death` and `spawn`,
  and each mask matching its skin's layout.
- [ ] **Dragonfly, Crow and Deer** — `dragonfly.bbmodel`/`.png` (man-sized, 128x128 skin: green thorax, banded blue
  abdomen, red eyes, cutout wing cells), `crow.bbmodel`/`.png` (64x64, blue-black, cutout feather tips) and
  `deer.bbmodel`/`.png` (a spotted stag, 128x128). Made by `tools/generate-critter-models.py`. All three are wired in, and
  each class checks the clips it plays at startup (`Deer`, `Crow` and `Dragonfly.ValidateContent`). Keep the six humanoid group names each rig carries among its own
  bones (wings and forelegs are `ArmL`/`ArmR`), everything nested under `Torso`, the clip names listed in the
  generator's header, the `impact` event on `bite`, `peck`, `swoop` and `butt`, a `hurt` clip that starts and ends at
  the identity (it is added on top of other clips), and the `.bbmodel`'s UV layout.
- [ ] **Giant Spider and Broodmother** — `spider.bbmodel` (a brown cave spider, 64x64 skin, red eyes) and
  `spider_broodmother.bbmodel` (the den's miniboss: near black with crimson markings, green eyes, bone spikes, 128x128
  skin). Built and saved in Blockbench 5 through its MCP plugin, so there is **no generator and no PNG beside them**
  (the skin is embedded): edit them in Blockbench. Both are the one `Spider` class (`Spider.ValidateContent` and
  `CrawlerRig` check the contract). Keep `Body` with `Head` (and `FangL`/`FangR`) and `Abdomen` under it, and the eight
  legs as **top-level** groups `LegR1..4` (+X) and `LegL1..4` (-X) with a child `...Lower` each: no rest rotations, the
  leg's cubes running straight out along X from the hip origin and the lower group's origin (the knee) straight out
  from it, since the game folds the legs itself (the legs lie flat in the editor; the `idle` clip poses them for
  viewing). Keep the clips `idle`, `walk`, `bite` (with `impact`), `hurt` (starts and ends at the identity), `death`
  (it curls every leg and must outlast the 0.8 s death) and `spawn`, and per-face UVs.
- [ ] **Giant Scorpion** — `scorpion.bbmodel` (an amber desert scorpion, 64x64 skin, darker claws, a dark barb).
  Built and saved in Blockbench 5 through its MCP plugin like the spiders (no generator, the skin embedded). It is the
  `Scorpion` class (`Scorpion.ValidateContent`). Keep the spiders' leg contract (eight top-level `LegR1..4`/`LegL1..4`
  with a `...Lower` child, lying flat along X, no rest rotations), `Body` > `Abdomen` > `Tail1` > `Tail2` > `Tail3` >
  `Tail4` > `Stinger`, the claws `ArmL/R` > `ClawL/R` > `PincerL/R` under `Body`, the clips `idle`, `walk`, `pinch` and
  `sting` (each with `impact`), `hurt` (starts and ends at the identity), `death` (must outlast the 0.8 s death) and
  `spawn`, and per-face UVs.
- [ ] **Crab, Corpse Bloom and Giant Centipede** — `crab.bbmodel` (an orange beach crab about a block across,
  64x32 skin), `corpse_bloom.bbmodel` (a carrion flower: four two-part petals round a spadix, 128x32 skin) and
  `centipede.bbmodel` (ten dark segments with yellow legs, a red head and tail, 128x80 skin). Built and saved in
  Blockbench 5 through its MCP plugin (no generator, the skin embedded, flat speckled colors packed face by face):
  edit them in Blockbench. All three are wired (`Crab`, `CorpseBloom`, `Centipede`, checked at startup); the group and
  clip names they ask for are in `docs/agents/entities.md`.
  No rest rotations anywhere (the loader has none): the legs, petals, antennae and tail prongs lie flat along an
  axis and the `idle` clip poses them.
- [ ] **Shark, Cod, Salmon, Tuna and Jellyfish** — `shark.bbmodel` (a slate-backed, white-bellied shark about 3.5
  blocks long, 128x64 skin), `cod.bbmodel` (olive-brown, speckled, a chin barbel, 32x16), `salmon.bbmodel` (silver with
  a pink flank band, 32x32), `tuna.bbmodel` (navy back, yellow finlets, a crescent tail, 64x32) and
  `jellyfish.bbmodel` (a violet bell, pink oral arms, banded tentacles, 64x32). Built and saved in Blockbench 5
  through its MCP plugin (no generator, the skin embedded, a fixed palette of 7 to 9 colors per skin, packed face by
  face): edit them in Blockbench. All five are wired (`plans/TODO.md` `F-19`); the group and clip names to keep are in
  `docs/agents/entities.md` "Sea life" (the three fish share one contract). No rest rotations anywhere:
  the pectoral fins lie flat along X and the clips pose them, swept fins are stepped cubes, and per-face UVs.
- [ ] **Scorchback** — `scorchback.bbmodel` (a rhino-like beast of basalt plates over molten cracks, 128x128 skin in
  11 flat colors: a 4-step basalt ramp, a 4-step molten ramp, 3 yellows for the eye and claws). Built and saved in
  Blockbench 5 through its MCP plugin (no generator in the repo, the skin embedded): edit it in Blockbench. Wired as
  `Scorchback` (`Scorchback.ValidateContent`). Keep the groups `Torso` > `Chest` > (`Head` > `Jaw`, `Horns`; `ArmL`/`ArmR`
  with `ArmLower...`) and `Torso` > `Rump` > (`Tail`; `LegL`/`LegR` with `LegLower...`): the `ball` pose folds `Chest`,
  `Head`, `Rump` and `Tail` about their top edges and slides the legs and `Horns` inside, so those pivots and the
  legs fitting inside the chest and rump matter. Clips: `idle`, `walk`, `bask`, `curl` (ends in the ball pose), `ball`
  (the held pose, looping), `uncurl`, `launch` (with `release`), `hurt` (starts and ends at the identity), `death`
  and `spawn`; per-face UVs, no rest rotations. The molten cracks do not glow: the entity pass has no emissive
  path yet.
- [ ] **Fire Salamander** — `fire_salamander.bbmodel` (a low sprawling lizard, black with molten blotches and three
  glowing back plates, 128x128 skin at two texels to the model unit, twice the other mobs' density, in 10 flat colors:
  a 4-step charcoal ramp, a 5-step molten ramp, a belly red). Built and saved in Blockbench 5 through its MCP plugin
  (no generator for the model); its embedded skin is repainted in place by `tools/paint-fire-mob-skins.py`, so remove
  the salamander from that script when a hand-painted skin replaces it. Wired as
  `FireSalamander` (`FireSalamander.ValidateContent`). Keep `Torso` > (`Head` > `Jaw`; `ArmL`/`ArmR` and `LegL`/`LegR`
  with their `...Lower` halves, the upper legs lying out sideways; `Tail` > `Tail2` > `Tail3`), the clips `idle`,
  `walk`, `run`, `bite` (with `impact`), `threat`, `bask`, `sleep` (looping, belly on the ground), `hurt` (starts and
  ends at the identity), `death` and `spawn`, per-face UVs and no rest rotations. Repainted, rerun
  `tools/generate-emissive-masks.py`.
- [ ] **Sky Jellyfish** — `sky_jellyfish.bbmodel` (the jellyfish model at three times the size, 3.75 blocks tall,
  with eight cloud puff cubes added to the bell, `puff_*` and `crown_*`; a 192x96 embedded skin in 7 flat colors,
  three whites and four blues: a cloud bell with pale arcs, a blue-shaded rim and underside, banded blue arms and
  tentacles; the `sting` clip became `pulse` with a `thrust` event, `idle`, `swim` and `pulse` slowed for its
  size). Derived from `jellyfish.bbmodel` by a one-off script (no generator in `tools/`): edit it in Blockbench.
  The group and clip names to keep are in `docs/agents/entities.md` "Sky jellyfish". No sounds yet.
- [ ] **Fire Wisp** — `fire_wisp.bbmodel` (a small flame spirit: a glowing core with two dark eyes, a three-step
  flame crown, ember motes circling it, three flame tails; 128x64 skin at two texels to the model unit, in 7 flat
  colors: a 6-step fire ramp and the eye). Built and saved in Blockbench 5 through its MCP plugin (no generator for
  the model); its embedded skin is repainted in place by `tools/paint-fire-mob-skins.py`, so remove the wisp from
  that script when a hand-painted skin replaces it. Wired as `FireWisp`
  (`FireWisp.ValidateContent`, the flyer's contract). Keep the humanoid group names (`Head` is the crown with
  `Crown2` > `Crown3`, `ArmL`/`ArmR` and `Orbit` the motes, all three pivoted at the core's center so a yaw circles
  them, `LegL`/`LegR` with `LegTip...` and `Tail` > `TailTip` the flame tails), the clips `idle`, `fly`, `cast` (with
  `release`), `hurt`, `death` (shrinks to nothing) and `spawn` (grows from nothing), and no `sleep` clip: it never
  sleeps. Repainted, rerun `tools/generate-emissive-masks.py`.
- [ ] **Boar and Dire Boar** — `boar.bbmodel` (a wild boar, 64x64 skin) and `dire_boar.bbmodel` (the oversized
  miniboss: charcoal hide, scars, bone spikes, red eyes, 128x128 skin). Built and saved in Blockbench 5 through its
  MCP plugin, so there is **no generator and no PNG beside them** (the skin is embedded): edit them in Blockbench.
  Both are wired in as the one `Boar` class (`Boar.ValidateContent` checks the clips below). Keep the deer's group names (`Torso`, `Head`,
  `ArmL`/`ArmR` forelegs and `LegL`/`LegR` hind legs with their `...Lower` halves, plus `Jaw`, `EarL`/`EarR`, `Tail`),
  everything nested under `Torso`, the clips `idle`, `walk`, `run`, `root`, `threat`, `gore` (with `impact`), `hurt`
  (starts and ends at the identity), `death` and `spawn`, per-face UVs and no rest rotations.
- [ ] **Shardling** — `shardling.bbmodel` and `shardling.png` (64x64 skin, small palette: pale violet
  body, white-to-lilac faceted crystal spikes and shard hands, white eyes). Made by
  `tools/generate-cave-mob-models.py`. Keep the humanoid groups (`Torso`, `Head`, `ArmL`, `ArmR`, `LegL`,
  `LegR`, with the head and arms under the torso), the clip names (`idle`, `walk`, `throw`, `hurt`,
  `death`, `spawn`) and the `release` event on `throw`, which `Shardling.ValidateContent` checks at
  startup, and the `.bbmodel`'s UV layout (every cube face has its own rectangle of the skin).
- [ ] **Sporeling** — `sporeling.bbmodel` and `sporeling.png` (64x64 skin, small palette: brown stem
  body, a teal mushroom cap with pale spots, glowing teal eyes). Made by
  `tools/generate-cave-mob-models.py`. Keep the humanoid groups (as above), the clip names (`idle`,
  `walk`, `melee`, `hurt`, `death`, `spawn`) and the `impact` event on `melee` (its spore burst), which
  `Sporeling.ValidateContent` checks at startup, and the `.bbmodel`'s UV layout.
- [ ] **Magmaborn** — `magmaborn.bbmodel` and `magmaborn.png` (128x128 skin, small palette: black
  cooled rock split by orange glowing cracks, ember eyes and mouth). Made by
  `tools/generate-cave-mob-models.py`. Keep the humanoid groups (as above), the clip names (`idle`,
  `walk`, `melee`, `hurt`, `death`, `spawn`) and the `impact` event on `melee`, which
  `Magmaborn.ValidateContent` checks at startup, and the `.bbmodel`'s UV layout.
- [ ] **Cinder knight** — `cinder_knight.bbmodel` and `cinder_knight.png` (128x128 skin, small palette: obsidian plate
  with glowing cracks, an ember visor and crest). Made by `tools/generate-volcano-mob-models.py`. Keep the humanoid groups,
  the clip names (`idle`, `walk`, `melee`, `hurt`, `death`, `spawn`) and the `impact` event on `melee`
  (`CinderKnight.ValidateContent`), and the `.bbmodel`'s UV layout.
- [ ] **Ashcaller** — `ashcaller.bbmodel` and `ashcaller.png` (64x64 skin, small palette: an ember-red robe under an ash
  hood with glowing eyes, ember hands). Made by `tools/generate-volcano-mob-models.py`. Keep the humanoid groups, the clip
  names (`idle`, `walk`, `throw`, `hurt`, `death`, `spawn`) and the `release` event on `throw`
  (`Ashcaller.ValidateContent`), and the `.bbmodel`'s UV layout.
- [ ] **Magma Elemental** — `magma_elemental.bbmodel` (the volcano dungeon's boss: a legless, 6-block
  living-magma torso with a toothed maw and two long clawed arms rising out of a molten puddle; 512x256 skin in 9 flat
  colors: a 4-step crust ramp, a 4-step molten ramp and a white-yellow for the throat, eyes and hottest core). Built and
  saved in Blockbench 5 through its MCP plugin (no generator in the repo, the skin embedded): edit it in Blockbench.
  The group, clip and event names to keep are in `docs/agents/entities.md` "Modeled, not wired" and
  `MagmaElemental.ValidateContent`. No rest
  rotations (the arms lie flat along X and every clip poses them), per-face UVs. The molten parts do not glow: the
  entity pass has no emissive path yet.

## UI

Paths are under `OpenGLTest/assets/textures/ui/`. The quest book's are made by `tools/generate-quest-node-textures.py` and the
map's by `tools/generate-map-icons.py`: replace the PNGs and remove that generator in the same change, or a re-run puts the
placeholders back (`--check` compares).

- [ ] **Quest book nodes** — `quest_node_circle.png` (a non-root quest's frame) and `quest_node_hex.png` (a root's, a
  pointy-top hexagon), 64x64: a dark fill inside a light rim, near gray, since `QuestBookRenderer` tints them by state
  (open, complete, hovered, the gold selection ring). Keep the item icon's room in the middle (about the inner 60%).
- [ ] **Map icons** — `map/pin_arrow.png` (an arrowhead pointing up: a white fill inside a dark outline, since
  `MapRenderer` tints the fill per pin kind and turns it to the heading), `map/waystone.png` (an obelisk on a plinth with
  a rune line, drawn untinted) and `map/tower.png` (a battle tower marked with a tower map), 32x32, made by
  `tools/generate-map-icons.py`. Keep the arrow pointing straight up and near white, and every icon centered.
- [ ] **Quest check badge** — `quest_check.png`, 64x64, a green disc with a white check, drawn untinted at the top-right
  of a complete quest's node.
- [ ] **Featherfall effect icon** — `effect_featherfall.png`, 32x32, a white feather on a diagonal (5 colors), the HUD
  icon of the fall immunity a collapsing battle tower grants. Drawn by a one-off script (not kept); match the other
  `effect_*.png` icons' framing.

## Particles

- [ ] **Footprint** - `OpenGLTest/assets/textures/particles/footprint.png`, 16x16, a placeholder boot print (white shape
  on transparent, toe at the top, drawn left-footed and mirrored for the right); `FootprintRenderer` tints it dark.
