# USER_TODO — placeholder art to replace

> Every stand-in asset an agent adds goes here: the file, what made it, and what a replacement has
> to keep. Tick an entry and delete it once the real art is in. If a `tools/` generator wrote the
> file, remove or repoint that generator in the same change, or a re-run puts the placeholder back.
> Current list as of 2026-11-14. Sound features still missing wait in `plans/TODO.md` (`M-26`); synthesized
> stand-in clips are listed under "Sounds".

## Blocks

- [ ] **Lava** — `blocks/lava.png` (6x6 sheet of 128x128 frames, 32 used: each frame is a 4x4-block pattern),
  `blocks/lava.aseprite` (layers `melt` and `rocks`) and `blocks/lava_still.png`, all from
  `tools/generate-lava-texture.py`, after the Magma Elemental's old puddle. A replacement keeps: the frame size and
  count `lava.json`'s `spritesheet` declares (or changes them there), every frame tiling on all four sides and the
  loop closing; `lava.png` in *stored* colors (the shader brightens red-dominant texels, see `LavaGlow`: paint in
  the generator's stored palette, or the lake turns yellow); `lava.png`'s alpha as the key the shader reads (`LavaPatches`: 255 on veins, a band and rank per plate and per rock;
  not opacity) and the four melt colors of `LAVA_RAMP`; `lava_still.png` 32x32,
  tiling alone, in display colors. Hand edits are lost on a re-run of the generator: retire it then.

- [ ] **Electricity** — tiles `blocks/{nickel_sheet,nickel_fins,nickel_coils,insulator,machine_magnet,lead_sheet,utility_pole,
  battery_case,lithium_case,battery_gauge,lithium_gauge,heating_element,heating_element_hot}.png`, the bulbs
  `blocks/electric_bulb_{off,dim,half,bright}.png` with their `blocks_emissive/` twins, the strands
  `textures/wires/*.png` (tile along x) and the icon `ui/effect_electrocuted.png`, all from
  `tools/generate-electric-art.py`; the models `models/block/{wire_connector,utility_pole*,dynamo,electric_motor,
  electric_furnace,battery_0..4,lithium_battery_0..4,electric_lamp_*}.json` from `tools/generate-electric-models.py`. A
  replacement keeps the dynamo's and motor's turning parts on their part, the wire points where the blocks' `electric.attach`
  says, one gauge step a battery model, and the furnace's opening and bed where `KilnLayout.Electric` has them. Retire the
  generators then.

- [ ] **Beach** — tiles `blocks/{coconut_log_side,coconut_log_top,coconut_leaves,coconut_husk,beach_shells,starfish,driftwood,
  dried_seaweed,palm_frond,beach_grass,sea_oats}.png` and icons `items/{coconut,coconut_half}.png`, all from
  `tools/generate-beach-art.py`. A replacement keeps: `beach_shells.png`'s regions where the three shell models crop it, the
  cutouts' alpha (starfish, seaweed, frond, grass, oats, leaves), the bark tiling up the trunk. Retire the generator then.

- [ ] **Giant wasps** — model `models/entity/giant_wasp.bbmodel` with its clips, icons `items/{wasp_stinger,wasp_wing,wasp_paper,
  wasp_honey}.png` and `ui/effect_honeyed.png`, tiles `blocks/{wasp_nest_paper,wasp_nest_dark,wasp_comb}.png` and the shaped
  blocks `models/block/{wasp_nest,wasp_nest_mouth,wasp_nest_neck,wasp_nest_tip}.json`, all from `tools/generate-wasp-art.py`. A
  replacement keeps the bones and clips named at the head of that script, the `impact` event on `sting`, wings of 3 or 4
  sides a face, the opening on the north side and a paper tile that repeats. Its sounds (`wasp_buzz`, `wasp_buzz_angry`,
  both loops, `wasp_sting`, `wasp_hit`, `wasp_death`) are sfxer patches nobody has listened to. Retire the generator then.

- [ ] **Jungle rivers** — tiles `blocks/{fire_lily,river_orchid,blue_ginger,taro,fan_palm_bottom,fan_palm_top,water_hyacinth,
  water_hyacinth_leaves,mossy_mahogany_log_side,hollow_mahogany_log_end}.png` and icons
  `items/{taro_root,roasted_taro,orchid_tea}.png`, all from `tools/generate-jungle-river-art.py`. A replacement keeps: the
  cutouts' alpha, the fan palm's stem meeting between its two tiles, the regions of the hyacinth's tiles its model crops, the
  log's hollow end lining up with the `hollow_log` model. Retire the generator then.

- [ ] **Water wheel** — `models/block/water_wheel.json`, the three-block wheel, written by
  `tools/generate-water-wheel-model.py` from existing tiles (`mill_beam`, `oak_planks`, `alloy_band`,
  `bloomery_tuyere`), no new art. A replacement keeps: front facing north, turning about z through [8, 8, 8], every element
  on the `rotor` part, and nothing further than 24 from the axle or out of 0..16 in z, so a turning paddle stays in the
  wheel's own cells. Retire the generator then.

## Items

- [ ] **Insulated wires** — `items/insulated_{copper,silver,sterling,gold,electrum}_wire.png` from
  `tools/generate-electric-art.py`. A replacement keeps the metal readable at the cut end of the rubber.

- [ ] **Arid strata** — `blocks/ochre_clay.png`.

- [ ] **Red sandstone** — `blocks/red_sandstone.png` is a generated 32x32 opaque stand-in. Keep the rust-colored stone seamless and distinct from ochre clay.

- [ ] **Desert strata** — `blocks/orange_sandstone.png`, `blocks/cream_sandstone.png` and `blocks/dark_red_sandstone.png` (the desert rock formations' extra beds, `tools/generate-desert-strata-tiles.py`: five-shade wavy laminae per hue with single-pixel grains). Replace with hand-drawn 32x32 opaque, seamless sandstone tiles whose hues stay distinct from `red_sandstone` and `sandstone` beside them in a band (salmon orange, pale pinkish cream, deep maroon), then delete the generator.

- [ ] **Death Scythe** — `items/death_scythe.png` is your 16x16 drawing redone at 32x32 by `tools/generate-death-scythe-sprite.py`. Touch it up as you like: keep it 32x32 and in the pose of the other scythes (blade at the top, grip at the lower left), and remove the generator once you edit it.
- [ ] **Everfuels** — `items/everfuel.json` (Eternal Everfuel) and `items/fragile_everfuel.json` both reuse `items/coal.png`; give each its own 32x32 sprite (the fragile one visibly cracked or brittle) so the two read apart from coal and from each other.
- [ ] **Stumps** — `blocks/<species>_stump.json` reuse each log's side and end tiles on `models/block/stump.json`; give them their own cut-wood tile if the ring should differ from a log's end.
- [ ] **Jungle** — `blocks/jungle_mud.png` is the dirt tile darkened (generated once in PowerShell; no generator to remove), and `jungle_log`, `jungle_leaves`, `jungle_stump` and the distinct `jungle_giant_*` blocks reuse the oak log/leaf tiles; give them their own jungle art (a mossy mud, a darker bark, broad glossy leaves). Keep `jungle_mud.png` 32x32.
- [ ] **Swamps and mangroves** — `tools/generate-swamp-mangrove-art.py` recolors existing tiles into `blocks/swamp_oak_log_side.png`/`_top.png` (dark gray-green bark), `mangrove_log_side.png`/`_top.png` (gray-red bark), `mangrove_leaves.png` + `mangrove_leaves_textureless.png` (the oak leaf tile and its gray tint mask turned a quarter; the mask must stay gray at the tint gain's mean), `hanging_moss.png` (the jungle vine sprite in gray-olive, a cutout cross), and draws `mangrove_roots.png` (a cutout tangle of root bands, seamless) and `items/mangrove_propagule.png` (a green pod with a brown cap). The swamp oak reuses the oak's leaf tiles. Draw real ones (32x32, small palettes, cutout where noted) and delete the script.
- [ ] **Jungle rework** — `tools/generate-jungle-rework-art.py` recolors existing tiles into `blocks/mahogany_log_side.png`/`_top.png`, `mahogany_leaves.png` + `mahogany_leaves_textureless.png` (oak tiles to a red-brown bark and darker leaves), `jungle_vine.png` (the sky vine in deep greens), `overgrown_stone.png` and `mossy_cobblestone.png` (stone/cobblestone with hashed moss patches). Draw real ones (32x32, small palettes) and delete the script.
- [ ] **Arrow model** — `models/item/arrow.bbmodel` (the arrow nocked on a bow, in flight, stuck where it hit and lying as a drop; built in Blockbench over MCP: six cubes, a shaft, a three-tier flint head and crossed fletching, an 11-color 16x16 skin taken from `items/flint_arrow.png` embedded). Reshape the stepped head and repaint the skin; keep it upright (tip +Y), centered on the origin, cubes unrotated and inside a group. The hand and the inventory keep the sprite.
- [ ] **Fishing rod and bobber** — `models/item/fishing_rod.bbmodel` + `fishing_rod.png` (13 cubes: cork grip, reel, wrapped blank, guides, tip), `models/item/fishing_bobber.bbmodel` + `fishing_bobber.png` (a red and white float) are generated by `tools/generate-fishing-art.py` (the Blockbench MCP server was down). Rebuild them in Blockbench: keep the rod upright (tip +Y, its highest cube top is where the line leaves), centered on the origin, cubes unrotated inside one group; keep the bobber's water line at y = 0. Delete the script once replaced.
- [ ] **Flight models** — `models/item/ember_shard.bbmodel` (a jagged four-sided splinter with one side spike: dark crust over the tail, plates along the middle, a bare hot point; 25 faces) and `models/item/bone.bbmodel` (a waisted shaft with a pair of knobs leaning apart at each end; 64 faces), the shapes the `ember_shard` and `bone` items fly as (`throwModel`); written by `tools/generate-projectile-models.py` (over `tools/lowpoly_kit.py`) with a 64x64 skin embedded at two texels a unit, in the swatches of `items/ember_shard.png` and `items/bone.png`. Reshape and repaint freely; keep each upright (tip +Y), centered on the origin, about 18 units long (16 units are the flying sprite's side), skin embedded, and the ember's crust dark and core bright: its glow is its skin's brightness. Remove or repoint the generator when replacing them.
- [ ] **Javelin model** — `models/item/javelin.bbmodel` (the first 3D item, built in Blockbench over MCP: nine cubes, a generated 32x32 skin embedded). Reshape the blocky stone head and repaint the skin; keep it upright (tip +Y), centered on the origin, cubes unrotated.
- [ ] **Leaf fringe tiles** — `blocks/<species>_leaves_fringe_textureless.png` (oak, spruce, baobab, stone pine, mahogany) and `blocks/sky_oak_leaves_fringe.png` are cut from the leaf tiles by `tools/generate-leaf-fringe-textures.py` (the leaf texels kept inside ~26 seeded jagged clumps). Draw real sparse leaf-clump tiles (32x32, seamless, roughly a third covered, the tinted ones gray at a mean near 98), then delete the generator.
- [ ] **Hanging grass** — `blocks/grass_side_long_textureless.png` (`tools/generate-grass-skirt-texture.py`: the bottom middle tile of your `grass_top_textureless.png` sheet with six more rows of turf and its blades shifted sideways) and `blocks/sky_grass_side_long_textureless.png` (its palette swap, `tools/generate-sky-soil-art.py`). Draw a real one if you like (32x32, gray at a mean near 98, cutout, only the top 18 rows used, seamless sideways), then delete the generator.
- [ ] **Railway** — `tools/generate-railway-art.py` draws the track piece's skins `textures/railway/track_new.png` and `track_old.png` (iron rails on oak sleepers; rusty rails on gray wood), the minecart's 128x128 skin `textures/railway/minecart.png`, the item sprites `items/rail.png`, `items/minecart.png` and `items/chest_minecart.png`, the tiles `blocks/track_drive_side.png`/`_top.png` and `blocks/buffer_stop_side.png`/`_top.png`, and writes the models `models/railway/track_piece.bbmodel` (one half-block piece: a sleeper and two rail bars, stretched along the curve; group `Piece`) and `models/railway/minecart.bbmodel` (groups `Body`, `Wheels`, `Chest`). Draw real ones (32x32 tiles and sprites in the iron plates' palette, small fixed palettes) and remodel the cart in Blockbench; keep the group names, the piece centered on the origin along +X, then delete the generator.
- [ ] **Sawdust** — `items/sawdust.png` is a generated placeholder (`tools/generate-sawdust-sprite.py`, four colors);
  delete the script once it is replaced.
- [ ] **Armor models** — Review the individual wearable models and skeleton outfits in `assets/models/armor/`.

- [ ] **Wire, springs and the wirecutter** — `items/<metal>_wire.png` and `items/<metal>_spring.png` (one drawing each,
  repainted in the plates' ramps for all fifteen metals, the steel spring's old stand-in replaced), `items/wirecutter.png`
  and the spring coiler's `blocks/wound_wire.png` come from `tools/generate-wire-sprites.py`; the models
  `models/block/spring_coiler.json` and `cutter.json` are hand-written boxes over the other machines' tiles. Redraw or
  remodel what you want better, and drop what you replace from the script.
- [ ] **Washed ores** — `items/washed_<copper|tin|lead|silver|gold|nickel>.png` (the crushed sprite with clean glints) and
  `items/<copper|tin|lead|silver>_flecks.png` (a pinch of grains in the crushed colors) are placeholders from
  `tools/generate-washed-ore-sprites.py`. Delete the script once hand-drawn art replaces them.
- [ ] **Ground cover** — `tools/generate-ground-cover-art.py` draws `blocks/poppy.png`, `buttercup.png` and `cornflower.png` (three-head flower clumps), `sunflower_bottom.png`/`sunflower_top.png` (the two-tall sunflower's leafy stem and head) and `cliff_vine.png` (hanging strands in four grays, tinted by the grass color; keep its mean gray near 98) from fixed palettes. Draw real ones (32x32, small palettes) and delete the script.
- [ ] **Plant tint tiles** — `blocks/bush_textureless.png`, `fern_textureless.png`, `tall_fern_bottom_textureless.png` and `tall_fern_top_textureless.png` are generated from their colored twins (`tools/generate-plant-textureless.py`, four grays). Hand-shade them if the quartile cut reads noisy; keep the twins' alpha masks and a mean gray near 98, then delete the generator.

Paths are under `OpenGLTest/assets/textures/items/`. All sprites are 32x32 RGBA unless noted, with
transparency around the shape.

### Armor (all pieces)

- [ ] **Leather set** — `leather_cap.png`, `leather_tunic.png`, `leather_pants.png`, `leather_boots.png`, `leather_gloves.png`.
- [ ] **Bronze set** — `bronze_cap.png`, `bronze_tunic.png`, `bronze_pants.png`, `bronze_boots.png`, `bronze_gloves.png`.
- [ ] **Iron set** — `iron_cap.png`, `iron_tunic.png`, `iron_pants.png`, `iron_boots.png`, `iron_gloves.png`.
- [ ] **Spring boots** — the icon `items/spring_boots.png` and the worn model `models/armor/spring_boots.bbmodel` (its
  128x128 skin is embedded), both written by `tools/generate-spring-boots-art.py` from the leather boots' art plus steel
  coils. A replacement icon stays 32x32 in the other boots' pose; a replacement model keeps the groups `ShinL` and
  `ShinR` with the player's pivots and a full-color skin. Delete the script when either file is hand-made.
- [ ] **Grippy gloves** — the icon `items/grippy_gloves.png` and the worn model `models/armor/grippy_gloves.bbmodel`
  (its 64x64 skin is embedded), both written by `tools/generate-grippy-gloves-art.py` from texel grids: leather with a
  silk-stitched cuff, a silk wrist wrap and slime on the palm and fingertips. A replacement icon stays 32x32 in the other
  gloves' pose and outline; a replacement model keeps the groups `ForearmL` and `ForearmR` with the player's pivots and a
  full-color skin. Delete the script when either file is hand-made, or a re-run overwrites it.

### Player character

- [ ] **Shoe styles** — `models/player/shoes/<id>.bbmodel` with `<id>_model.png` (the shoe) and `<id>.png` (the foot under it, in
  the body's UV layout) for sneakers, high_tops, loafers, moccasins, sandals, ankle_boots, work_boots and high_boots, and
  `none.png` (bare feet), all from `tools/generate-player-shoes.py`. A replacement keeps the groups `ShinL` and `ShinR` with the
  player's pivots, grays where the chosen color goes, a flat underside at y 0 in the color of the paint's sole, and pure green
  where the skin shows, and pure blues where the accent goes. Delete the script once they are hand-made, or a re-run overwrites
  them (`tools/player_shoe_kit.py` is shared with the socks).
- [ ] **Socks and tights** — `models/player/socks/<id>.png` (the knit laid on the skin, 224x176 in the body's UV layout) for every
  style of `data/look/socks` but `none`, and `<id>.bbmodel` with `<id>_model.png` for `crew_socks`, `slouch_socks`, `leg_warmers`
  and `thigh_highs`, all from `tools/generate-player-socks.py`. A replacement keeps grays for the chosen color and pure blues for
  the accent, the alpha of the sheer tights, the groups `ShinL`/`ShinR` or `ThighL`/`ThighR` with the player's pivots, and an
  element per band (a shoe hides the ones it reaches). Delete the script once they are hand-made.

### Accessories

- [ ] **Charms** — `bone_charm.png`, `ember_charm.png`, `feather_charm.png`, `fire_charm.png`,
  `frost_charm.png`, `gill_charm.png`, `magnet_charm.png`, `reserve_charm.png`. Each should read
  as its own ability (bone, ember, feather, fire, frost, gill, lodestone, reserves).
- [ ] **Amulet of vigor** — `amulet_of_vigor.png`.
- [ ] **Wisp charm, wisp ember and firebolt** — `wisp_charm.png` (an ember in a copper ring on a leather cord),
  `wisp_ember.png` (a flame with a second small tongue, the fire wisp's drop) and `firebolt.png` (a fireball whose
  flames swirl round its core, only ever seen flying as the fire wisp's missile), all generated by
  `tools/generate-fire-wisp-sprites.py`: 32x32, drawn at full resolution from shapes in flat outlined bands of one
  twelve-color palette (a six-step fire ramp, three coppers, two leathers, the charm's outline; no sprite uses more
  than eleven). All three glow: rerun
  `tools/generate-emissive-masks.py` after repainting one (its `items_emissive` mask is derived from the sprite).
- [ ] **Volcanic boulder** — `volcanic_boulder.json` reuses `charred_stone_pebble.png` as its sprite; it only shows in
  the creative catalog (in the world the boulder flies as a magma cube), so a sprite of its own is optional.
- [ ] **Sky boulder and raptor feather** — `sky_boulder.json` (the rock a galeraptor drops) reuses `stone_pebble.png`
  and `raptor_feather.json` (its volley) reuses `feather.png`, both unchanged; they show only in the creative catalog
  (in the world the boulder flies as a cobblestone cube and the feather as the feather sprite), so sprites of their
  own are optional. A slimmer, darker flight feather would read better in the air than the drop's sprite.
- [ ] **Galeraptor clips** — `rake`, `skid`, `grounded`, `takeoff`, `volley`, `gust` and the reworked `dive` in
  `galeraptor.bbmodel` are generated by `tools/generate-sky-mob-models.py` (which no longer writes the skin): first-pass
  poses to refine in Blockbench.

- [ ] **Goggles** — `goggles.png`.
- [ ] **Night Vision Visor** — `items/night_vision_goggles.png` and its glow mask `items_emissive/night_vision_goggles.png`, from
  `tools/generate-night-vision-goggles-sprite.py`. A replacement keeps 32x32, the slim band of black glass with two green slits of the worn
  model (`player/eyewear/night_vision.bbmodel`) and a mask over the eyes alone; remove the generator then.

### Staffs

- [ ] **Living staff** — the icon `living_staff.png` with its `items_emissive/` mask, and `models/item/living_staff.bbmodel`
  with its skin and `.glow.png`, from `tools/generate-garden-reward-art.py` (see "Lost Garden rewards"). A replacement
  model follows the staff rules below and keeps every petal in a group of its own named `petal_*`, its origin on the
  petal's hinge: code tips each away from the staff's axis while the staff casts (`HeldModel.Petals`).
- [ ] **Staff models** — `models/item/wooden_staff.bbmodel` (a crooked branch bound with cord, a veined stone wedged in
  its fork, a bone-and-feather charm) and `models/item/crystal_staff.bbmodel` (a dark turned shaft, gold bands and
  claw, a floating crystal mesh), both built in Blockbench over MCP with a generated 64x64 skin embedded. A replacement
  keeps the model upright (head toward +Y), the grip at the origin with the long foot of the shaft below it, 16 units
  to the block, and a locator named `tip` where the magic leaves (without one the highest point on the axis is used).
  What glows is `<name>_staff.glow.png` beside the model, laid out like its skin: redraw it with the skin. Keep
  the crystal staff visually above the wooden one (the `advanced` tier).
- [ ] **Crystal staff icon** — `crystal_staff.png` and its `items_emissive/` mask, from
  `tools/generate-staff-sprites.py` (32x32, the same staff as the model, head to the top right; the mask marks the
  crystal). Remove the generator when it is hand-drawn. The wooden staff's icon is hand-drawn already: leave it.

### Consumables

- [ ] **Mana draught** — `mana_draught.png`.
- [ ] **Ember heart** — `ember_heart.png`.

- [ ] **Dragonfly wing** — `items/dragonfly_wing.png` is a generated placeholder from `tools/generate-wildlife-item-sprites.py`. Preserve the translucent membrane and crisp veins when redrawing it.
- [ ] **Royal silk** — `items/royal_silk.png` (32x32, 4 colors), made by `tools/generate-brood-item-sprites.py`.
  Replace with hand-drawn art and delete the generator.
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
  5 colors), `blocks/tattered_canvas.png` (the abandoned campsite's tent cloth, 8 colors), 32x32 opaque,
  made by `tools/generate-poi-ruin-tiles.py`. Redraw at single-texel detail with 4-8 well-separated shades per hue (the bone
  reads on every face, since ribs run every way). Keep the generator for the bedrolls.
- [ ] **Forgefather's Signet** — `items/forgefathers_signet.png` (the deep forge hall's relic, 32x32, 10 colors: a gold
  signet ring, an ember anvil on its black stone), made by `tools/generate-forge-relic-sprite.py`. Redraw, then delete the
  generator. The `forge_hall_chest` wears the bronze chest's skin and the `forge_vault_chest` the iron chest's.
- [ ] **Violet oak leaves** — `blocks/violet_oak_leaves.png` (the oak leaf tile's four greens remapped to a four-step violet ramp; untinted, cutout, swaying). Draw a real bold-foliage leaf tile (32x32, seamless, limited palette, no flat fills) so the rare `violet_oak` (Dynamic forests) reads like the references' purple trees.
- [ ] **Apple tree** — `blocks/apple_leaves.png` (the sky oak's leaf tile with three 11-texel apples set in) and
  `blocks/hanging_apple.png` (the apple at half size on a stem), made by `tools/generate-apple-tree-tiles.py` from the
  user's `items/apple.png` (committed art). Redraw both (the leaves keep the sky oak's teal), then delete the generator.
- [ ] **Dates** — `items/date.png` (three glossy dates on an orange stalk) and `blocks/hanging_dates.png` (a cutout cross
  tile, the cluster hanging from the top edge), 32x32, 7 date browns and 4 stalk oranges, from
  `tools/generate-date-art.py`. Keep the stalk on the tile's top edge, then delete the generator.
- [ ] **Wooden bucket** — `items/wooden_bucket.png` (32x32), recolored from your `iron_bucket.png` (browns of the plank,
  stave seams, vine hoops and handle) by `tools/generate-wooden-bucket-art.py`. Redraw it, then delete the generator.
  Its water is your `bucket_fluid_3.png`, so keep the opening where it is.
- [ ] **Bucket liquid colors** — your three `bucket_fluid` sprites are recolored at load. The four shades of each liquid are
  numbers, not art: `ramp` in `data/molten/*.json` (the metals, glass, latex) and in `lava_bucket.json` and
  `oil_bucket.json`. The metals' are first guesses: tune to taste.
- [ ] **Magnifying glass** — `items/magnifying_glass.png` (32x32: a copper rim around teal glass on a wooden handle pointing
  down and left), made by `tools/generate-magnifying-glass-art.py`. Redraw, then delete the generator.
- [ ] **Papyrus and waystone scroll** — `blocks/papyrus_plant.png` and `blocks/papyrus_plant_picked.png` (cutout cross tiles,
  rooted at the bottom edge: the grown stand and its cut stubs), `items/papyrus.png`, `items/papyrus_paper.png` and
  `items/waystone_scroll.png` (that paper rolled up, a waystone's cyan rune on its band), all 32x32, from
  `tools/generate-papyrus-art.py`. Redraw them, then delete the generator.
- [ ] **Windwalker's Pendant** — `items/windwalkers_pendant.png` (the sky citadel's relic, 32x32, 8 colors: a crystal
  teardrop in a silver cap on a chain), made by `tools/generate-citadel-relic-sprite.py`. Redraw, then delete the generator.
  The `citadel_chest` wears the sky ruin chest's skin and the `citadel_vault_chest` the iron chest's.
- [ ] **Saint's Knucklebone** — `items/saints_knucklebone.png` (the catacombs' relic, 32x32, 10 colors: a gold-bound
  knucklebone on a red cord), made by `tools/generate-catacomb-relic-sprite.py`. Redraw, then delete the generator. The
  `catacomb_chest` wears the miner's chest skin and the `reliquary_chest` the iron chest's until they have their own.

### Tools and weapons

- [ ] **Shields** — `wooden_shield.png`, `copper_shield.png`, `bronze_shield.png`, `iron_shield.png`,
  `steel_shield.png` (`tools/generate-shield-sprites.py`: a heater shield of vertical planks
  with a metal rim and boss, 7 colors each). Keep the face pointing at the viewer (the held display shows it head-on
  while guarding), then delete the generator.
- [ ] **Saddle icon** — `items/saddle.png` (32x32, a side view on a red-brown cloth with a bronze buckle and stirrup, in the
  leather armor icons' browns), from `tools/generate-saddle-icon.py`. Redraw, then delete the generator.
- [ ] **Flint and steel** — `flint_and_steel.png`, `iron_striker.png`.
- [ ] **Bronze handsaw** — `bronze_handsaw.png`, `bronze_saw_blade.png` and the blade's silhouette `mold_saw.png` (`tools/generate-handsaw-sprites.py`: a toothed bronze blade on a wooden loop grip, 5-9 colors). Keep `mold_saw.png` a black silhouette of the blade and re-run `tools/generate-mold-models.ps1` after changing it, then delete the generator.
- [ ] **Workbench upgrades** — `items/kings_jaw.png` (the Skeleton King's jawbone with a gold band and a gold-capped fang, 6 bone and 5 gold shades), `models/block/workbench_saw.json`, `workbench_wirecutter.json` and `workbench_side_jaw.json` (the plain bench halves plus the hung handsaw, the wirecutter lying on the top and the clamped jaw) and their tiles `blocks/workbench_saw_blade.png`, `workbench_saw_grip.png`, `workbench_jaw_bone.png`, `workbench_jaw_fittings.png` (gold in the upper half, iron in the lower), `workbench_cutter_grip.png` (the wirecutter's wooden grips; its blades use the saw blade's tile), all from `tools/generate-workbench-upgrade-art.py` (`wirecutter` as its argument writes only the wirecutter's two files). A replacement keeps the bench's own elements first and unchanged (the bake adds up what follows them), everything inside the cell and, but for the wirecutter, below the table top, clear of the other tools, and each face's UV span equal to its size. Re-run the script after editing `workbench.json` or `workbench_side.json`, or delete it once the art is redrawn.
- [ ] **Slingshot** — `items/slingshot.png` (32x32, a forked branch with a leather-wrapped handle, 6 colors), made by `tools/generate-slingshot-sprite.py` from `bow.png`'s and `leather.png`'s colors. The band is drawn by code between the prong tips `slingshot.json`'s `bow.string.top`/`bottom` name (texels (8, 4) and (24, 4)) and the hand holds `grip` (16, 24): keep them there, or update those texels. Replace with hand-drawn art, then delete the generator.
- [ ] **Stone pebbles** — `<stone>_pebble.png` for stone, sandstone, red_sandstone, frost_stone, charred_stone, basalt and hellrock, the `blocks/cobbled_<stone>.png` tiles (all but stone, whose cobble is cobblestone) and `blocks/flint.png` (the flint pile's stones) (`tools/generate-stone-pebble-art.py`: the flint sprite, cobblestone and stone tiles recolored onto four steps of each stone's palette). Replace with hand-drawn art; keep the tiles seamless and opaque, then delete the generator.
- [ ] **Bow** — `bow.png`. The painted string was cut out of the sprite (the string is drawn by code between the
  limb tips the item's `bow.string.top`/`bottom` name, texels from the top-left); a redrawn bow keeps no string and
  updates those two texels to its own limb tips.

- [ ] **Metal hoes** — `items/<metal>_hoe.png` and `items/<metal>_hoe_head.png` for copper, tin, bronze, gold, silver,
  lead, steel, magmasteel and vulcanite: the hand-drawn `iron_hoe.png`
  and `iron_hoe_head.png` with the six iron shades swapped for the metal's own ramp (the haft kept), by a one-off script
  that is not in the repo. Redraw them per metal, or recolor again after changing the iron hoe; keep them 32x32.

### Ingot piles


### Drops

- [ ] **Blooms** — `items/bloom.png` and `steel_bloom.png`, drawn by hand pixel by pixel: a slag-pitted lump of raw iron with
  hammered faces, and the denser, bluer steel one. Two runner-up designs each are in `OpenGLTest/visual/hot-metal/blooms.png`.

- [ ] **Spider silk and scorpion stinger** — `spider_silk.png`, `scorpion_stinger.png`.
- [ ] **Wildlife drops** — `raw_boar_meat.png`, `cooked_boar_meat.png`, `hide.png`, `feather.png`, `boar_tusk.png`, `dire_tusk.png`.
- [ ] **Sea animal drops** — `raw_cod.png`, `cooked_cod.png`, `raw_salmon.png`, `cooked_salmon.png`, `raw_tuna.png`, `cooked_tuna.png`, `shark_tooth.png`.
- [ ] **Trout and catfish** — `models/entity/trout.bbmodel`, `models/entity/catfish.bbmodel` and `items/raw_trout.png`, `cooked_trout.png`, `raw_catfish.png`, `cooked_catfish.png` (32x32), all from `tools/generate-fish-art.py`. A replacement model keeps the salmon's groups (`Body` > `Head` > `Jaw`, `DorsalFin`, `FinR`, `FinL`, `Tail` > `TailFin`) and clips (`idle`, `swim`, `dart`, `flop`, `hurt`, `death`); the catfish's `WhiskerR`, `WhiskerL` and `WhiskerC` are its own. Delete the script once all six are redrawn.
- [ ] **Crab drops** — `crab_claw.png`, `cooked_crab_claw.png`.
- [ ] **King crab** — `models/entity/king_crab.bbmodel` (embedded 256 px skin), from `tools/generate-king-crab-model.py`. A replacement keeps the crab's groups (`Body` > `EyeL/R`, `ArmL/R` > `ClawL/R` > `PincerL/R`; `LegL1..4`, `LegR1..4` and their `Lower` halves) and the clips `idle`, `walk`, `scuttle` (toward +X), `threaten`, `pinch` (event `impact`), `hurt`, `slam` (event `impact`), `guard` (loop) and `death` (1.7 s: the mob's `DeathSeconds` has to be at least that long to show it). Then delete the script.
- [ ] **Yeti** — `models/entity/yeti.bbmodel` (embedded 384 px skin) and `textures/entities_emissive/yeti.png` (the eyes), from `tools/generate-yeti-model.py`. A replacement keeps the groups (`Torso` > `Head` > `Jaw`, `ArmL/R` > `ForearmL/R`; `LegL/R` > `ShinL/R`), the locators `hand_r`, `hand_l` and `boulder`, and the clips `idle`, `walk`, `run`, `melee` (event `impact`), `swipe` (`impact`), `roar` (`roar`), `throw` (`grab`, `release`), `hurt`, `death` (`thud`) and `spawn`. Then delete the script.
- [ ] **Forest ent** — `models/entity/forest_ent.bbmodel` (embedded 1024 px skin) and `textures/entities_emissive/forest_ent.png` (eyes and mouth), from `tools/generate-forest-ent-model.py`. A replacement keeps the groups `Body`, `Crown`, `Root_1..16` and `Boulder_1..12` (its acorns), the groups `TellFace` and `TellRoot`, all that is drawn of it asleep, on the lowest three blocks of a real oak's trunk, and the leaf groups `LeavesArmR/L` and `Beard` (with `Crown` listed in `forest_ent.json`'s `foliage`, painted in its `paint` green), and the clips `dormant` (a bare trunk on the block grid, its face to -Z), `rise` (`split`, `tear`, `roar`), `settle` (`wilt`), `idle`, `walk`, `slam`, `grasp`, `stomp` and `topple` (`impact`), `quake` (`impact`, `pound`), `sweep` and `backhand` (`lash`, `impact`), `shake` (`rustle`), `rage` (`roar`), `hurt` and `death` (`wilt`, `knee`, `fall`; it ends lying, and `EntDeathConfig` runs the scene after it). Then delete the script.
- [ ] **Suspicious acorn** — `items/suspicious_acorn.png` (32x32), your acorn with the ent's two knots and split on it, from `tools/generate-suspicious-acorn-sprite.py`.
- [ ] **Heartwood Cudgel** — `items/heartwood_cudgel.png` (32x32), from `tools/generate-heartwood-cudgel.py`.
- [ ] **Sandworm** — `models/entity/sandworm.bbmodel` with `sandworm.png` (768 px skin), from `tools/generate-sandworm-model.py`. A replacement keeps the groups `Head` (with its children `Jaw`, the inner teeth, and `Petal0..5`, each hinged at its pivot on the lip and pointing ahead when shut), `Body` (with its children `Plate0..7`, each hinged at its pivot on the edge toward the head and lying flat when shut) and `Tail`, all facing -Z about the origin, and the clips `idle`, `bite` (`impact`), `hurt`, `roar`, `spit` and `slam` (`impact`). Then delete the script (it also draws `sandworm_fang.png`).
- [ ] **Sandworm sounds** — `worm_roar_1..2`, `worm_rumble_1..3`, `worm_breach_1..2`, `worm_erupt_1..3`, `worm_slam_1..2`, `worm_dive_1..2`, `worm_slide_1..2`, `worm_heave_1..2`, `worm_hiss_1..2`, `worm_plate_1..3`, `worm_hit_1..3` and `worm_death` in `assets/sfx/`, from `tools/sfx-patches/`. Never listened to.
- [ ] **Forest ent sounds** — `ent_creak_1..2`, `ent_sprout`, `ent_split`, `ent_uproot`, `ent_topple`, `ent_roar_1..2`, `ent_rustle_1..2`, `ent_hit_1..3` and `ent_death` in `assets/sfx/`, from `tools/sfx-patches/`. Never listened to.
- [ ] **Skeleton King hit sound** — `skeleton_king_hit_1..4` in `assets/sfx/`, from `tools/sfx-patches/`. Never listened to.
- [ ] **Mummy** — `models/entity/mummy.bbmodel` (embedded 192 px skin) and `textures/entities_emissive/mummy.png` (the one eye), from `tools/generate-mummy-model.py` with `tools/desert_undead_art.py`. A replacement keeps the humanoid groups, the strip groups (`StripHead`, `StripBack`, `StripChest`, `StripArmR`, `StripArmL`), the locators `hand_r` and `hand_l` and the clips `idle`, `walk`, `melee` (`impact`), `lunge` (`leap`, `impact`), `spawn` (`burst`), `rise` (`sit`, `stand`), `hurt` and `death` (`dust`, `settle`). Then delete the script.
- [ ] **Pharaoh** — `models/entity/pharaoh.bbmodel` (embedded 256 px skin) and `textures/entities_emissive/pharaoh.png` (the eyes behind the mask, the props' light), from `tools/generate-pharaoh-model.py` with `tools/desert_undead_art.py` and `tools/pharaoh_props.py`. A replacement keeps the humanoid groups plus `MaskShard`, `Apron`, `Cloak`, `Khopesh` and `Crook`, the locators `cast`, `blade_tip`, `hand_r` and `hand_l`, his fight's props (the groups `Obelisk_1`..`4`, their signs as light `Signs1_1`..`Signs4_4` (row, then obelisk), `Scarab_1`..`18`, `Sun_1`, `Hook_1`, posed by the game, `PharaohProps`), and the clips `idle`, `walk`, `throne_idle`, `stand` (`rise`), `combo` (three `impact`s), `summon` (`summon`), `curse` (`release`), `stagger`, `phase` (`crack`, `burst`), `combo_spin` (three `impact`s), `sand_step` (`dissolve`, `form`, `impact`), `pull` (`impact`), `throw` (`release`, `catch`), `obelisks`, `scarabs`, `storm` and `judgment` (`impact`), `ward` (`raise`), `hurt` and `death` (`collapse`, `settle`). Then delete the scripts (and `tools/mob_rig_kit.py` once the yeti's is gone too).
- [ ] **Lost Garden statue figure (woken statue)** — `models/entity/garden_statue.bbmodel` (embedded 192 px skin) and `textures/entities_emissive/garden_statue.png` (the eyes), from `tools/generate-garden-mob-models.py` with `tools/garden_mob_art.py`. Any statue of the garden may use it, so a replacement keeps the player's proportions and joints (`Torso` > `Head` > `Eyes`, `Torso` > `ArmR/L` > `ForearmR/L`, `LegR/L` > `ShinR/L`), the locators `hand_r` and `hand_l` and the clips `sleep` (the statue's pose, the eyes shut), `idle`, `walk`, `wake` (`crack`, `step`), `melee` (`impact`), `slam` (`impact`), `hurt`, `death` (`crack`, `settle`) and `spawn`.
- [ ] **Lost Garden room mobs** — `models/entity/thornling.bbmodel`, `spitter_bloom.bbmodel`, `moss_boar.bbmodel` and `drift_spore.bbmodel` with their masks under `textures/entities_emissive/`, and the seeds they shoot, `items/bloom_seed.png` and `items/drift_seed.png` (mask `items_emissive/drift_seed.png`), from the same script. Replacements keep the thornling's `Torso` > `Crown`, `ArmR/L` and `LegR/L` with `sleep` (sunk to its tuft), `wake` (`burst`), `melee` (`impact`) and `leap` (`leap`); the bloom's `Stem` > `Neck` > `Head` > `Throat` and `Petal0`..`Petal5` rooted at y = 0, the head facing -Z, with `closed`, `spit` (`release`) and `snap` (`impact`); the boar's `Torso` > `Head` > `Jaw`, `EarR/L`, `Torso` > `Tail`, `ArmR/L` > `ArmLowerR/L`, `LegR/L` > `LegLowerR/L` with `run`, `paw` (three `paw`), `stun` and `gore` (`impact`); the spore's `Torso` > `LeafR/L`, `RootA/B` and `Crown` > `Stalk`, `Fluff0`..`Fluff8` with `fly` and `spit` (`release`); and every mob's `idle`, `hurt`, `death` and `spawn`. Then delete both scripts.
- [ ] **Lost Garden mob sounds** — sfxer patches `statue_wake`, `statue_step`, `statue_slam`, `thornling_burst`, `thornling_leap`, `spitter_spit`, `spitter_shut`, `boar_paw`, `moss_boar_bellow` (built on the `dire_boar_ambient` clips), `spore_shoot` and `spore_pop`. Hits and most deaths still use the shared `rock_mob_*`, `brush_*`, `hit_plant`/`break_plant` and `dire_boar_*` groups; the statue's swing and the boar's crash play `swoosh` and `land_stone`. Wanted: a wetter spit and a small shriek for the thornling.
- [ ] **Player facial hair** — `models/player/beard/*.bbmodel` (embedded skins) and `models/player/beard/stubble.png` (a see-through paint in the body skin's layout), from `tools/generate-player-beards.py`. A replacement is painted in grays (160 is the chosen color), hangs its group `Head` at the player's pivot and what falls below the chin in a group `Beard` at (0, 22.6, -3.6), and leaves the mouth free.
- [ ] **Rimesteel and centipede worn armor** — `models/armor/rimesteel_{cap,tunic,pants,boots,gloves}.bbmodel` and `models/armor/centipede_{cap,tunic,pants,boots,gloves}.bbmodel` (embedded 128 px skins), from `tools/generate-frost-centipede-armor.py`. A replacement keeps each slot's groups and the player's pivots. Then delete the script.
- [ ] **Pharaoh's Mask** — the worn model `models/armor/pharaohs_mask.bbmodel` (embedded 192 px skin, four texels a unit) and the
  icon `items/pharaohs_mask.png` (32x32), both from `tools/generate-pharaohs-mask.py`. A replacement keeps the one group `Head` at
  the player's pivot, the hood closed round the head, and everything but the lappets, the beard and the queue above y 21.6. Then delete the script.
- [ ] **Leather works** — `salt.png`, `salted_hide.png`, `leather.png`, `bark.png`, `blocks/rock_salt.png`.
- [ ] **Bone** — `bone.png`.
- [ ] **Duck drops** — `raw_duck.png`, `cooked_duck.png`.
- [ ] **Hare and goat drops** — `raw_hare.png`, `cooked_hare.png`, `raw_goat.png`, `cooked_goat.png`.
- [ ] **Camel drops** — `raw_camel.png`, `cooked_camel.png`.

### Tin (everything but the ring)

- [ ] **Tin ingot** — `tin_ingot.png`.
- [ ] **Cassiterite ore (item)** — `cassiterite_ore.png` (the raw ore chunk, not the block tile below).
- [ ] **Tin tool heads** — `tin_axe_head.png`, `tin_pickaxe_head.png`.
- [ ] **Tin tools** — `tin_axe.png`, `tin_pickaxe.png`, 32x32. Keep the tool-family silhouettes so tin reads
  as the same tools in a weaker metal.

### Large swords and daggers

Made by `tools/generate-blade-sprites.py` (blade and hilt picked by the user from drafts): one drawing in a ramp per metal,
the swords 42x42 (their own canvas), the daggers 32x32. Re-running writes only missing files; naming a metal overwrites that metal's
(`--check` compares), so drop a metal from the script with its replacement.

- [ ] **Swords and blades** — `<metal>_sword.png` and `<metal>_sword_head.png` for iron, steel, tin, lead, silver, gold,
  bronze, rimesteel and magmasteel. Keep the blade alone the same blade as the sword's.
- [ ] **Metal daggers** — `<metal>_dagger.png` for copper, tin, lead, bronze, silver, gold, iron, steel,
  rimesteel and magmasteel. One shape, so they read as one family, but for rimesteel's: the broader special dagger with the oval guard and a gem.
- [ ] **Dagger heads** — `<metal>_dagger_head.png` for the same metals but iron: your
  `iron_dagger_head.png` (final art, not a placeholder) recolored shade for shade. Keep each the same blade as its dagger's.
- [ ] **Vulcanite dagger head** — `vulcanite_dagger_head.png` (32x32), placed by hand, no script: the blade of your
  `vulcanite_dagger.png` with a short tang, in that sprite's own colors. Keep it the karambit's blade.

### Vulcanite (the heads and the sword)

Made by `tools/generate-vulcanite-sprites.py` as palette swaps of the iron sprites (the gray metal
repainted with the six shades of the committed `vulcanite_shard.png`, the wooden haft kept): re-running
puts the placeholders back (`--check` compares), so remove or repoint that generator with the replacement.
The shard, `vulcanite_ingot.png` (refined vulcanite), `vulcanite_pickaxe.png` and `vulcanite_axe.png` are
committed art and not listed. The Bleeding Edge head (`bleeding_edge_head.png`) is hand-drawn art at 32x32 and is not generated; the other heads are 32x32.

- [ ] **Vulcanite tool heads** — `vulcanite_pickaxe_head.png`, `vulcanite_axe_head.png`.

### Chain armor and the copper hammer

Made by `tools/generate-gear-recipes-sprites.py` as palette swaps (re-running puts them back, so remove or repoint that
generator with the replacement). All 32x32.

- [ ] **Copper hammer** — `copper_hammer.png` and `copper_hammer_head.png`: the bronze hammer and head with the metal
  repainted in the copper ingot's shades. Keep them distinct from bronze at a glance.

### Magmasteel (the volcano dungeon's tier)

Made by `tools/generate-magmasteel-sprites.py` as palette swaps of the iron sprites (the gray metal repainted with a
fixed six-shade ramp from black steel to an ember glow, the wooden haft kept): re-running puts the placeholders back
(`--check` compares), so remove or repoint that generator with the replacement. All 32x32.

- [ ] **Magmasteel ingot** — `magmasteel_ingot.png`.
- [ ] **Magmasteel armor** — `magmasteel_cap.png`, `magmasteel_tunic.png`, `magmasteel_pants.png`, `magmasteel_boots.png`, `magmasteel_gloves.png`.

- [ ] **Magmasteel tools and heads** — `magmasteel_axe.png`, `magmasteel_pickaxe.png`,
  `magmasteel_axe_head.png`, `magmasteel_pickaxe_head.png`.

### Progression rework

Made by `tools/generate-progression-sprites.py` as palette swaps of existing sprites and tiles (each repainted with a
fixed five-shade ramp by luminance rank): re-running puts the placeholders back (`--check` compares), so remove the
replaced entry from its `SPRITES` list with the replacement.

- [ ] **Mudball** — `items/mudball.png`: a splat of mud, 32x32, hard alpha. Redraw by hand; no script writes it.
- [ ] **Fireclay ball** — `items/fireclay_ball.png`: a splat like the mudball's in another shape, 32x32, five fireclay colors.
  Redraw by hand; no script writes it.
- [ ] **Lead, silver and gold ores** — `blocks/galena_ore.png` (the coal tile's cobbles in lead gray),
  `blocks/argentite_ore.png` (the hematite tile's specks in silver), and their chunk items `items/galena_ore.png`, `items/argentite_ore.png`, `items/gold_ore.png` and
  `items/crushed_lead.png`, `crushed_silver.png`, `crushed_gold.png` (tin's, recolored).
- [ ] **Lead, silver and gold tools** — `items/<metal>_pickaxe.png`, `_axe.png` and their `_head` sprites
  for lead, silver and gold (tin's, the metal recolored, the haft kept).
- [ ] **Ingot and ring icons** — `items/<metal>_ingot.png` and `items/<metal>_ring.png` for lead, silver, gold, pewter, sterling and electrum (tin’s, recolored); nickel has the ingot (`items/nickel_ingot.png`) and its pile tile `blocks/nickel_ingot_block.png`. The decorative gold block still uses the placeholder gold tile.
- [ ] **Lead and silver armor** — `items/<metal>_cap.png`, `_tunic.png`, `_pants.png`, `_boots.png`, `_gloves.png`.
- [ ] **Steel armor** — Review the steel cap, tunic, pants, boots and gloves.

- [ ] **Steel** — the finished parts `items/steel_pickaxe_head.png`, `_axe_head`,
  and the tools `steel_pickaxe.png`, `_axe` (iron's, recolored blue-gray).
- [ ] **Hammers above bronze** — `items/{iron,steel,magmasteel}_hammer.png`, their and vulcanite's `_hammer_head.png`,
  made by `tools/generate-hammer-sprites.py` (the bronze hammer's seven head shades
  swapped for each metal's ramp, the haft kept; re-running puts the placeholders back, `--check` compares).
- [ ] **Rimesteel tools** — `items/rimesteel_{pickaxe,axe,hoe,scythe,hammer}.png` and their `_head.png` (32x32), made by
  `tools/generate-rimesteel-tool-sprites.py`: steel's silhouettes (the hammer's head your vulcanite one's) with a shading of their
  own in the rimesteel ingot's pale blue. Keep them apart from steel, silver and iron at a glance; re-running overwrites them, so
  drop a tool from the script with its replacement.
- [ ] **Sandworm venom** — `items/venom_gob.png` (32x32) and the particle strips `particles/venom_drip.png` and `venom_bubble.png`
  (16 px frames side by side), from `tools/generate-sandworm-venom-sprites.py`. A replacement keeps the frame sizes.
- [ ] **Sandworm uniques** — `items/wormscale_tunic.png`.
- [ ] **Volcano map** — `items/volcano_map.png` from `tools/generate-volcano-map-art.py`: the tower map's parchment
  (read from `tower_map.png`) with its edge scorched and a basalt cone with a glowing vent and a lava run over the middle.
  Keep it the tower map's sheet at a glance but clearly the other map; the script also writes the volcano map pin below,
  so delete it once both are replaced.
- [ ] **Pyramid map** — `items/pyramid_map.png` from `tools/generate-pyramid-map-art.py`: the tower map's parchment
  (read from `tower_map.png`) with a stepped pyramid in the pyramid pin's colors and the tower map's red X at its door.
  Keep it the same sheet as the other two maps; then delete the generator. Its pin is the pyramid map icon below.
- [ ] **Den map** — `items/den_map.png` (the tower map's parchment, read from `tower_map.png`, with a small purple spider and
  the red X under it) and its pin `ui/map/den.png` (32x32, a spider from above in the den emblem's purples), both from
  `tools/generate-den-map-art.py`. The pin is drawn at half size, so keep it bold; then delete the generator.
- [ ] **Sandworm dagger** — `items/fang_dagger.png` (32x32), from `tools/generate-fang-dagger-sprite.py`: a hooked fang with
  barbs and venom on it, two fangs for a guard, a leather grip. A replacement lies on the same diagonal, tip top right, or moves
  `blade.grip` and `edge` in `fang_dagger.json` with it. Then delete the script.

### Progression overhaul (frostburn, centipede gear, chains, station parts, chest rings, frost and desert finds)

All 32x32, crisp alpha, generated stand-ins. Redraw, then delete the generator named with each entry (and
`tools/progression_art_common.py` once the last of them is gone).

- [ ] **Chest and crafted rings** — `items/ring_of_mending.png`, `ring_of_springs.png`, `ring_of_vitality.png`,
  `ring_of_wells.png`, `ring_of_the_hare.png`, `ring_of_the_mole.png`, `ring_of_cinders.png`, `ring_of_dew.png`,
  `ring_of_the_heart.png`, `ring_of_the_deep_well.png` (`tools/generate-chest-ring-sprites.py`: the hand-drawn
  `tin_ring.png` band repainted by rank with a seven-step metal ramp, plus a stone, three studs or an engraving). Keep
  the base ring's band untouched under the stones, and the family's grammar: one big stone = a pool (+HP ruby on gold,
  +mana sapphire on silver), three studs = regen (emeralds on copper, aquas on tin), and each crafted ring wears one
  parent's big stone flanked by the other's studs.
- [ ] **Ring of Plenty** — `items/ring_of_plenty.png` (`tools/generate-ring-of-plenty-sprite.py`: the hand-drawn
  `tin_ring.png` band repainted in a brass ramp with a sprout-green grain on the upper-left shoulder). 32x32, crisp alpha;
  keep the base ring's band and the found rings' one-stone grammar, and read as food and harvest next to the others.
- [ ] **Frostburn items** — `items/frostburn_shard.png`, `refined_frostburn.png` (the refined vulcanite ingot
  repainted), `rime_amulet.png` (`tools/generate-frostburn-sprites.py`). Keep the cold-fire ramp: violet-black
  through deep blue to an icy cyan-white, hot at the tip.
- [ ] **Rimesteel armor** — `items/rimesteel_cap.png`, `_tunic.png`, `_pants.png`, `_boots.png`, `_gloves.png` (same
  generator: the steel icons repainted pale, their rivets glowing as gems, with a few cracks spreading from each gem,
  an icy core inside a violet-blue rim). Keep the steel set's silhouettes and stay paler than the silver set.
- [ ] **Rimesteel ingot and climate HUD icons** — `items/rimesteel_ingot.png` (yours now; every other rimesteel
  sprite takes its colors, so keep them in step) and `ui/climate_cold.png`, `ui/climate_heat.png` (the HUD gauge icons beside the hearts: a snowflake and
  a flame, 16x16 on transparency) from `tools/generate-climate-gear-art.py`. Then delete the script.
- [ ] **Centipede hide, leather and armor** — `items/centipede_hide.png`, `salted_centipede_hide.png`,
  `centipede_leather.png`, `centipede_cap.png`, `_tunic.png`, `_pants.png`, `_boots.png`, `_gloves.png`
  (`tools/generate-centipede-gear-sprites.py`: the armor is the leather armor's outlines filled with overlapping
  arched plates and domes lit from the top left, spurs for legs; the leather is a folded piece with scale rows; the
  hide is the hide icon in drooping segments). Keep the centipede skin's swatches (dark red-brown plates, amber only
  on some lit plate edges, near-black gaps) and plates that read as overlapping armor at 1x, never as plain leather.
- [ ] **Metal chains** — `items/lead_chain.png`, `bronze_chain.png`, `silver_chain.png`, `iron_chain.png`,
  `steel_chain.png`, `rimesteel_chain.png`, `magmasteel_chain.png` (`tools/generate-metal-chain-sprites.py`: one shape,
  five shades from each metal's ingot, steel's and rimesteel's from their armor).
- [ ] **Master's tuyere** — `items/masters_tuyere.png` (`tools/generate-progression-loot-sprites.py`): aged bronze,
  verdigris in the low places and a maker's mark (a spoked wheel). The sealed retort beside it is chosen and final
  (`items/sealed_retort.png`, no generator writes it).
- [ ] **Yeti, mummy and pharaoh finds** — `items/yeti_fur.png` (the hide icon repainted pale), `yeti_claw.png` (the
  sandworm fang mirrored and repainted), `mummy_wrap.png`, `pharaohs_khopesh.png` (same
  generator). The khopesh is drawn grip bottom-left, point up, like the swords: a straight shaft, then a broad bronze
  blade that bulges outward and hooks at the tip, gold on its outer cutting edge.
- [ ] **Frost tiles** — `blocks/frostburn_ore.png` (the stone tile with crystal clusters), `igloo_bricks.png`,
  `igloo_lamp.png` (`tools/generate-progression-block-tiles.py`). Opaque and seamless; the igloo tiles keep the snow
  tile's whites, the lamp's flame the frostburn ramp. Their glow masks, `blocks_emissive/igloo_lamp.png` (the flame)
  and `blocks_emissive/frostburn_ore.png` (the crystals), come from `tools/generate-emissive-masks.py`: redraw them
  with the tiles.
- [ ] **Frost lands finds** — `blocks/fur_pelt.png` (shaggy fur combed one way, in the yeti's gray-blue ramp; the
  floor pelt and the drying rack's hide both use it, and the rack's posts borrow `oak_planks`), and the item sprites
  `yeti_claw_dagger.png` (the copper dagger's shape in claw colors, no longer made by the script) and `hearth_stone.png` (a dark river stone with a
  flame rune), all from `tools/generate-frost-lands-art.py`. Then delete the script.
- [ ] **Yeti fur gear** — the worn models `models/armor/yeti_fur_hood.bbmodel`, `yeti_fur_cloak.bbmodel` and
  `snow_boots.bbmodel` (skins embedded) and their icons `items/yeti_fur_hood.png`, `yeti_fur_cloak.png` and
  `snow_boots.png` (32x32), all from `tools/generate-fur-gear-art.py`: leather under rows of white-gray fur locks. A
  replacement keeps the groups and pivots each slot asks for (Head; Torso and both UpperArms; both Shins), the hood open
  over the face, the cloak's back ending at the hips, and no two faces on one plane; icon and model share the two ramps.
- [ ] **Frost stalker and frost wisp** — `models/entity/frost_stalker.png` (the jungle stalker's skin with its ranks
  reversed onto a gray winter pelt, ice-blue eyes), the skin embedded in `models/entity/frost_wisp.bbmodel` and its
  glow mask `entities_emissive/frost_wisp.png` (the fire wisp's, on the frostburn ramp) and `items/frost_bolt.png` (the
  firebolt on that ramp), all repaints from `tools/generate-frost-lands-art.py`: both mobs want a skin drawn for them
  (the stalker's coat is noisy where the jungle's leaf dapple was), and better a shape of their own.
- [ ] **Lost Garden walls and floor** — `blocks/garden_earth.png`, `garden_loose_earth.png`, `garden_stony_earth.png`,
  `garden_cobble.png`, `garden_turf_top.png`, `garden_turf_side.png`, `garden_leaves.png` (cutout) with
  `garden_leaves_fringe.png`, `garden_root_side.png` and `garden_root_end.png`, all from
  `tools/generate-garden-blocks-art.py`. Keep them seamless, the four earth and stone tiles on one shared earth and close in
  brightness so they mix cell by cell, the greens those of `tools/garden_greens.py` (the bush's and the grass top's; nothing tints them), and the loose earth the plain one with a tell.
- [ ] **Lost Garden gates and emblems** — `blocks/garden_gate_leaves.png` (a cutout, eroded by alpha when a gate opens),
  `garden_gate_lock.png`, `_bud.png`, `_thorn.png`, `_symbol.png`, `garden_emblem_bloom.png`, `garden_emblem_antler.png` and
  `garden_carved_stone.png` (same generator). A center must say at a glance what opens its gate, an emblem read from ten
  blocks away. The bud, the symbol and the emblems have glow masks of the same name in `blocks_emissive/`.
- [ ] **Lost Garden small key** — `blocks/garden_key.png` (the skin of `models/block/garden_key.json`, a bronze key with a
  leafy bow that floats in its room and turns in the gate's lock), `ui/garden_key.png` (32x32, the key of the HUD strip), both
  from `tools/generate-garden-key-art.py`; then delete the generator. The pedestal
  (`models/block/garden_key_pedestal.json`) reuses the garden's cobble, statue stone and carved stone.
- [ ] **Dungeon strip icons** — `ui/dungeons/`: ten 32x32 emblems (one a dungeon, shown in a dark well at their own size),
  `pieces.png` (16x16 cells: whole, cracked and broken; rows skeleton bone, mummy, sleeper, egg sac, volcano guard, garden
  leaf, yeti, chest), `bosses.png` (24x24 cells: asleep, stirring, awake, slain; rows Skeleton King, pharaoh, Magma Elemental,
  broodmother, garden boss) and `doors.png` (a lock shut and open), all from `tools/generate-dungeon-strip-art.py`. Keep the
  cell order and make whole and broken differ in outline, not only in color. Then delete the script.
- [ ] **Lost Garden lights** — `blocks/amber_bellflower.png`, `glowfruit_vine.png` (meets itself top to bottom),
  `honey_mushroom.png` (cutouts) and `honey_mushroom_cap.png`, `_rim.png` (the pad shows its top 8 rows), `_gills.png`,
  `_stem.png` (same generator), with glow masks for all but the gills and the stem.
- [ ] **Thorns** — `blocks/garden_thorns.png` and `garden_poison_thorns.png` (same generator): one tangle in two palettes,
  cutouts that go on across the cell's edges; keep the poison one's violet tips.
- [ ] **Lost Garden statue rubble** — `blocks/garden_statue_stone.png` and `garden_statue_face.png` (same generator; the
  face is the 16x18 crop at texel 8,7 that `models/block/broken_statue.json` draws).
- [ ] **Lost Garden statue plinths, button and tuft** — `blocks/garden_plinth_top.png`, `garden_plinth_side.png`,
  `garden_plinth_moon.png`, `_sun.png`, `_star.png` (the side with a carved sign that must read from across a room),
  `garden_button.png` (seen from above: the plate is the middle 24 texels, the knob the middle 12, its sides the top four rows,
  the plate's the last two; `models/block/garden_button.json` and `_down`) and `garden_tuft.png` (a cutout), all from `tools/generate-garden-statue-art.py`. The figure itself is
  `models/entity/garden_statue.bbmodel`; keep plinth, figure and rubble in one weathered cool gray stone
  (`tools/garden_stone.py`).
- [ ] **Lost Garden statue as a block** — `models/block/garden_statue_figure.json`, `garden_statue_figure_upper.json` and
  `blocks/garden_statue_figure.png` (chest, face and skirt), from `tools/generate-garden-figure-model.py`: the figure of boxes
  a player's `garden_statue_figure*` wears over two cells. Should look like `models/entity/garden_statue.bbmodel`; the hitboxes
  of the eight block files are its elements (`--boxes`).
- [ ] **Lost Garden singing flowers** — `blocks/garden_flower_stem.png` and `garden_flower_{red,yellow,blue,white,violet,orange}_closed.png`
  and `_open.png` (32x32 cutouts, the blossom's stalk meeting the stem at x 14 to 17), with glow masks for the open ones, all from
  `tools/generate-garden-puzzle-art.py`. Each needs a color and a shape no other has, told apart from six blocks and still when closed.
- [ ] **Lost Garden puzzle icons** — `textures/garden/puzzle_icons.png` (same generator): one row of 45 frames of 32x32 in the
  order of `GardenIcon`, painted in relief by `tools/garden_icon_art.py`. A flower's icon must show the open flower.
- [ ] **Lost Garden puzzle stones** — `blocks/garden_mural.png`, `_left.png`, `_middle.png`, `_right.png` (one frame running over
  up to three blocks, its field dark and plain behind the icons), `garden_dial.png` (the number stands in the middle 22 texels),
  `garden_dial_top.png` and `garden_pull_knob.png` (same generator).
- [ ] **Lost Garden great plants, vines and crumbs** — `blocks/garden_great_clover.png`, `garden_great_lily.png`,
  `garden_curtain.png` (nearly opaque, amber specks with a glow mask) and `garden_crumbs.png` (same generator).
- [ ] **Lost Garden waterfall** — `blocks/restoring_water.png` (tiles in every direction; the shader adds the milk and the
  moving light), `garden_wet_rock.png`, `garden_pool_bed.png` (glowing pebbles, with a glow mask) and `petrified_key.png` (the
  key's stone skin on `models/block/garden_petrified_key.json`), all from `tools/generate-garden-falls-art.py`.
- [ ] **Turf edges** — the outer eight tiles of the 96x96 sheets `blocks/{garden_turf,petrified_turf,frost_grass}_top.png`
  (what the turf lays on the blocks beside it) and the hanging blades `blocks/{garden_turf,petrified_turf,frost_grass}_side_long.png`
  (32x32, cutout, only the top 18 rows), your grass sheet's shapes in each turf's own colors
  (`tools/generate-turf-sheets.py`). The middle tiles are the old tops, unchanged.
- [ ] **Petrified garden blocks** — `blocks/petrified_{turf_top,turf_side,earth,stony_earth,loose_earth,cobble,leaves,leaves_fringe,root_side,root_end,vine,grass,fern,bush,bush_spray,flower,mushroom}.png`
  (32x32, `tools/generate-garden-falls-art.py`): the garden's own tiles in a cold slate ramp, cracked; the waterfall room beyond
  the water's reach.
- [ ] **Petrified things** — `items/petrified_key.png`, `petrified_apple.png`, `petrified_flask.png`, `petrified_orb.png`,
  `petrified_hummingbird.png` and `petrified_bulb.png` (32x32, same generator): one cold gray stone ramp for all, cracked,
  each told by its outline alone.
- [ ] **Lost Garden root channels** — `blocks/garden_channel_slab.png`, `_wall.png`, `_bed.png`, `_bed_wet.png`, `_gold.png`,
  `_arrows.png` (lies flat over a tile, clear but for the arrows) and `garden_root_bark.png`, with the block models
  `garden_channel_*`, `garden_spring_*`, `garden_root_basin_*`, `garden_root_planter`, `garden_root_bare` and
  `garden_root_alive`, all from `tools/generate-garden-channel-art.py` (the water follows the heights of its grooves); the
  root's crowns `garden_root_withered.png` and `garden_root_green.png` from `tools/generate-garden-floor-art.py`.
- [ ] **Lost Garden leaf floor and climb** — `blocks/garden_leaf_tile.png`, `_withering.png`, `_lit.png` (with a glow mask; whole
  tiles must all look alike, so none gives the way away), `garden_start_stone.png` (two footprints), `garden_moss.png`
  (seamless) and `garden_crown_flower_closed.png`, `_open.png` (with a glow mask), from the same script.
- [ ] **Pyramid mural** — `blocks/pyramid_mural_top_left.png`, `_top_right.png`, `_bottom_left.png`, `_bottom_right.png`, one 64 x 64
  painting (a sandworm rearing at a dragonfly) cut in four by `tools/generate-pyramid-mural-tiles.py`; `python
  tools/generate-pyramid-mural-tiles.py sheet.png` writes it whole, 10 times enlarged. The tiles are
  stored mirrored, as a block's side shows them. Keep the bevel round the outside only,
  the carved bricks' shades and the invented signs.
- [ ] **Pyramid tiles** — `blocks/pyramid_bricks.png`, `pyramid_bricks_carved_1.png`..`_3.png`, `pyramid_tiles.png`,
  `pyramid_pillar.png`, `pyramid_pillar_top.png`, `dart_trap.png`, `spike_trap.png`, `spike_trap_spikes.png` (a cutout
  on a clear ground, for a cross or plane model) and the sarcophagus faces `sarcophagus_top.png`, `sarcophagus_foot_top.png`, `_side.png`,
  `_front.png`, `_bottom.png` (same generator). The two top tiles are one 32 x 64 lid painting over the coffin's two
  cells (a figure from headcloth to feet), each written with its rows back to front because a model's top face
  mirrors v; the raised mask's top crops painting texels 9..22 by 5..18 and the feet's 11..20 by 52..59, the side tile
  repeats along both cells and the front tile caps both ends, so keep their bands at the same rows. Opaque and seamless but for the spikes; keep the sandstone tile's
  shades so the pyramid sits in the desert, the signs invented (no real hieroglyphs), and the carved, trap and plain
  bricks sharing their edge bevel so they mix in one wall.
- [ ] **Pyramid trap and door tiles** — `blocks/pyramid_pressure_tile.png`, `pyramid_cracked_tiles.png`,
  `pyramid_false_wall.png`, `pyramid_sand_hatch.png`, `pyramid_seal.png` and `spike_trap_armed.png`, from
  `tools/generate-pyramid-trap-tiles.py` over the committed brick and tile art. Keep each a readable tell next to the
  plain tile it sits among (a plate with a carved eye, cracks, a hatch, the seal's gold on blue, the spike tips risen),
  except the false wall, which only a close look gives away. Delete the generator when they land.
- [ ] **Burial chamber slab** — `blocks/pyramid_slab_middle{_low,,_high}.png` and `pyramid_slab_edge{_low,,_high}.png`, one
  winged scarab in relief over three by three blocks, from `tools/generate-pyramid-slab-tiles.py`. The edge tiles are the right
  column as one looks at it and are mirrored for the left, so the picture must be symmetric. Delete the generator when they land.
- [ ] **Cracked pyramid bricks** — `blocks/pyramid_bricks_cracked.png`, the mineable plug in front of a sealed tomb,
  from `tools/generate-pyramid-cracked-bricks.py`: `pyramid_bricks.png` with two hairline cracks in its dusk shade and
  one brick's highlights a step darker. Keep it subtle (it must pass for the wall unless looked at closely), the same
  five shades and bevel as `pyramid_bricks.png`, and unlike `pyramid_false_wall.png`. Delete the generator when it lands.
- [ ] **Sandstone Waystone** — `blocks/waystone_pyramid_stone.png`, `waystone_pyramid_runes.png` and
  `waystone_pyramid_runes_upper.png` (the desert pyramid's one waystone, `blocks/waystone_pyramid.json`), from
  `tools/generate-pyramid-waystone-tiles.py`: the committed Mossy Waystone tiles recolored shade for shade to ochre
  sandstone, a lapis crystal chamber and gold runes (the runes' glyphs are still the mossy one's). Keep the shared
  waystone model's tile layout, the stone a step darker than `pyramid_bricks.png` so it reads against the hall's walls,
  and the runes bright enough for the emissive masks (`tools/generate-emissive-masks.py`, red >= 210); an Egyptian-feeling
  invented sign (no real hieroglyph) would suit it. Delete the generator when it lands.
- [ ] **Desert Waystone** — `blocks/waystone_desert_stone.png`, `waystone_desert_runes.png` and
  `waystone_desert_runes_upper.png` (the desert's surface waystone, `blocks/waystone_desert.json`), from
  `tools/generate-desert-waystone-tiles.py`: the committed Mossy Waystone tiles recolored shade for shade to terracotta, a
  lagoon-blue crystal chamber and turquoise runes, with a sign of its own (the sun over the dunes). Keep the shared
  waystone model's tile layout, the stone darker and redder than the shrine's pale sandstone, and the runes bright enough
  for the emissive masks (`tools/generate-emissive-masks.py`, green >= 180). Delete the generator when it lands.
- [ ] **Bow of the Eighth Plague and its insects** — `items/plague_bow.png` (32x32: dark wood, gold bands, grip and barbed caps)
  and the small models `models/swarm/locust.bbmodel` and `scarab.bbmodel`, from `tools/generate-swarm-art.py`. Keep the bow's limb
  tips and grip where `plague_bow.json`'s `string` names them; the locust's groups `Body`, `WingR` and `WingL` (hinged at the body,
  facing -Z) and the scarab's `Body` with its feet at y 0.
- [ ] **Pharaoh's Khopesh, redrawn** — `items/pharaohs_khopesh.png` is now written by
  `tools/generate-pharaohs-khopesh.py` (after the blade in the pharaoh model's hand), which replaces the khopesh of the
  loot-sprite generator above; delete it along with that entry.

### Grappling hook

- [ ] **Iron hook and grappling hook** — `items/iron_hook.png`, `items/grappling_hook.png` (32x32, the iron ramp of
  the newest iron items, a coil of `blocks/rope.png`'s rope around the grappling hook's shank), and the 3D hook in flight
  and at the anchor, `models/item/grappling_hook.bbmodel` + `.png` (shank, ring, crown, four prongs), and the rope
  segment `models/item/grapple_rope.bbmodel` + `.png` (2 px thick, 16 long, its texture repeats along the rope), all
  from `tools/generate-grappling-hook-art.py`. Redraw, then delete the generator.

### Lost Garden rewards

All from `tools/generate-garden-reward-art.py`, which draws them from four shared ramps (bark, leaf, antler, amber). Delete
it when the last of them is hand-drawn, and never run it over a hand-edited file.

- [ ] **Antler bow** — `items/antler_bow.png` (32x32): an antler beam with five tines, a vine wound round the grip. Keep the
  limb tips and the grip where `antler_bow.json`'s `string` names them, or move the texels there too.
- [ ] **Vine whip** — `items/vine_whip.png`, and what it throws: `models/item/vine_whip.bbmodel` (a seed pod with four
  hooked thorns, the vine's end toward +Y) and `models/item/vine_whip_rope.bbmodel` (one block of vine along +Y), each
  with its `.png` skin.
- [ ] **Leaf glider** — `items/leaf_glider.png` (a lobed leaf over a trapeze) and the open leaf
  `models/item/leaf_glider.bbmodel` + `.png` (a cambered mesh of torn, dried-rimmed lobes, two texels to the unit, its tip
  toward -Z, 16 units to the block, over a frame of branches). The origin is the point between the two fists: the wrapped
  grips lie at height 0, 5.2 units to each side.
- The living staff is listed with the staffs above.

### Jungle shrines

All from `tools/generate-jungle-shrine-art.py`; delete it when they land. 32x32, one weathered gray-green limestone ramp with moss and jade.

- [ ] **Shrine stone** — `blocks/shrine_stone.png`, `_cracked`, `_mossy`, `_face`, `_serpent` and `_serpent_mirrored` (the carved
  blocks; the mirrored head keeps the light from the upper left), `_fret`, and
  `shrine_pillar.png` with `_top`. They tile with each other, so keep the joints where they are.
- [ ] **Traps and floor** — `shrine_tile.png`, `shrine_pressure_tile.png`, `shrine_spike_trap.png`, `shrine_spike_trap_armed.png`,
  `shrine_spikes.png`, `shrine_dart_mask.png`. The pressure tile has to be told from the plain one at a careful look.
- [ ] **The puzzle** — `shrine_legend.png` (says without words that a stone goes from one bowl to the next), `shrine_tablet_<number>.png`
  (a dot is one, a bar is five; easy to read), `shrine_door.png`, `shrine_pebble.png` and the models `models/block/shrine_bowl_<0..12>.json` (each stone
  stays countable from above).
- [ ] **The door bolt** — `shrine_door_bolt_back.png`, `shrine_door_bolt_bar.png` and the models `models/block/shrine_door_bolt_<0..5>.json` (the
  bar one notch higher in each; it has to read as something to heave up by hand).
- [ ] **Serpent Waystone** — `waystone_jungle_stone.png`, `waystone_jungle_runes.png`, `waystone_jungle_runes_upper.png`, their emissive masks
  from `tools/generate-emissive-masks.py` (green >= 170).
- [ ] **Strangler root** — `strangler_root.png`, hung flat on walls.
- [ ] **Map icon** — `ui/map/jungle_shrine.png`.

### Giant banana peel

- [ ] **Giant banana peel** — `items/giant_banana_peel.png` (32x32, the peel open over its stem) and the open peel
  `models/item/giant_banana_peel.bbmodel` (five drooping flaps of triangles and quads, yellow above and pale below, two
  texels to the unit, 16 units to the block, its skin embedded), from `tools/generate-banana-peel-art.py`. The origin is
  the point between the two fists on the stem (about 2 units thick there), -Z ahead, with a gap between two flaps
  straight ahead so the first person view stays open. Redraw, then delete the generator.

### Whips

All from `tools/generate-whip-art.py`, one ramp per material. Delete it when the last of them is hand-drawn, and never run it
over a hand-edited file.

- [ ] **Icons** - `items/hide_whip.png`, `bone_whip.png`, `barbed_whip.png`, `rimesteel_whip.png`, `magmasteel_whip.png`,
  `stormlash.png` (32x32): the lash coiled up, its handle to the lower left.
- [ ] **Models** - `models/item/<whip>.bbmodel` (the handle, upright, about 20 units long, its `tip` locator where the lash
  leaves), `<whip>_segment.bbmodel` (one piece of the lash: y 0 to 16 and about a block wide, squeezed thin in the game, so
  texels are painted wide and short), `<whip>_knot.bbmodel` (not on the hide and bone whips; centered on the origin) and
  `<whip>_tip.bbmodel` (base at the origin, point toward +Y), each with its `.png` skin.

### Rubber

- [ ] **Rubber bar, rubber tree seed** - `items/rubber_bar.png` (a cool charcoal, matte bar in the ingots' loaf
  shape and view, soft sheen instead of a metal ridge) and `items/rubber_tree_seed.png` (a glossy marbled seed about
  as large as the acorn's body), both 32x32. They are hand-placed pixel maps, not
  yours and with no generator behind them: redraw or keep. Keep the 32x32 canvas, a one-texel outline.
  The sap extractor (`items/sap_extractor.png`) is chosen and final.

### Quicksand and deep mud

- [ ] **Quicksand, deep mud** - `blocks/quicksand.png` (your `sand.png` grain on a darker, wetter ramp of six under one slow
  swirl) and `blocks/deep_mud.png` (your `mud.png` grain two steps darker with a dull wet sheen and three slow bubbles), 32x32
  from `tools/generate-mire-art.py`. Redraw, then delete the script. Keep both opaque and tiling on both axes, and the quicksand
  close enough to the sand that only a careful look tells them apart.

### Oil and plastic

- [ ] **Oil, tar sand, plastic bar** - `blocks/oil_still.png` (the oil fluid's tile: close near-black
  swirl shades with a brown step and a muted violet sheen crest; the shader adds the edge, sheen and film), 32x32 from
  `tools/generate-oil-art.py`. Redraw, then delete the script. `blocks/tar_sand.png`
  (your `sand.png` grain on a darker soaked ramp, under tar stains of mixed sizes that run over the tile's borders:
  a brown edge, a dark body, a near-black core; opaque, tiling on both axes, midway between the sand and the oil)
  and `items/plastic_bar.png` (a molded slab in your box ingots' view and light, in seven milky seafoam shades with
  a pale rim and a stepped gloss, so it never reads as silver, tin or iron) are not yours and have no generator
  behind them (the bar is a hand-placed pixel map, the stains were laid out by a one-off script that was not kept):
  redraw or keep. Keep the 32x32 canvas and the bar's one-texel outline.

## Blocks

Paths are under `OpenGLTest/assets/textures/blocks/`. All tiles are 32x32; no `tools/` generator
writes them, so replace the PNG directly. Opaque `cube_all` tiles are greedy-merged and must stay
fully opaque and tileable on both axes.

- [ ] **Fireclay** — `blocks/fireclay.png`.

### Arcana works

- [ ] **Alembic, orb table and gas pipe tiles** — `blocks/alembic_bronze.png` (the belly), `alembic_rim.png` (the deck round
  the glass), `alembic_band.png` (the frieze), `alembic_cap.png` (the lid), `alembic_glass.png` (mostly clear: a faint
  pane and two short glints, so the gas layers read through it), `arcana_port.png` (the pipe ports of both), `orb_table_top.png`,
  `orb_table_side.png` (its frieze) and `blocks/gas_pipe.png`, written by `tools/generate-arcana-works-tiles.py` in the
  spell table's slate, brass and teal; the models also wear your `oak_log_side`, `station_brass` and `spell_prism` (the gas pipe is
  the item pipe's drawing in copper with a violet window). Replace them by hand and stop re-running the script for the
  ones you drew. Keep the ports the middle twelve texels (the pipe's width) and the friezes' eight-texel repeat.

### Volcano dungeon masonry

- [ ] **Charred bricks** — `blocks/charred_bricks.png`, the brick of the volcano dungeon's halls (`tools/generate-charred-bricks-tile.py`: the tower brick's courses recolored onto the charred stone's ramp, with a few ember pixels in the joints). Replace with hand-drawn art; keep it a seamless, opaque 32x32 tile on the charred palette, then delete the generator.

- [ ] **Brazier** — `blocks/brazier.png`, the coal baskets that light the volcano dungeon (`tools/generate-brazier-tile.py`: coals in four fire shades behind a black iron cage). Replace with hand-drawn art; keep it a 32x32 opaque tile that reads the same on all six faces, bright enough to look lit, then delete the generator.
- [ ] **Chain** — `blocks/chain.png`, the chains the volcano arena's decks hang on (`tools/generate-chain-texture.py`: a strand of links in five iron shades). Replace with hand-drawn art; keep it a 32x32 cutout drawn on a cross model that tiles vertically, then delete the generator.

### Rubber tree

- [ ] **Rubber log, tapped bark, leaves and latex** - `blocks/rubber_log_side.png` (smooth pale gray-green bark: soft
  light bands, a few long creases, sparse lenticel scars; five shades), `rubber_log_top.png` (your oak rings in pale
  wood inside that bark's rim), `rubber_log_tapped.png` (the same bark, pixel for pixel, plus two healed cuts, the
  fresh diagonal cut, latex along its lower lip and a run down to a bead, all inside the center 12 texels so the
  thinnest tapped trunk shows it whole), `rubber_tree_leaves.png` and its gray twin
  `rubber_tree_leaves_textureless.png` (broad glossy drooping leaves, four shades, the same holes in both, the gray
  one's mean at the tint gray), and `latex_still.png` (your water tile's layout in three creams). Hand-placed pixel
  maps, not yours and with no generator behind them: redraw or keep. `rubber_tree_leaves_fringe_textureless.png`
  comes from `tools/generate-leaf-fringe-textures.py` and follows the leaf tile, so re-run that one after redrawing
  the leaves.

### Sky ground

- [ ] **Skysoil, skystone, sky grass** — `blocks/skysoil.png`, `blocks/skystone.png`, `blocks/sky_grass_top.png`, `blocks/sky_grass_side.png` (colored icons) and the gray tint sheet `blocks/sky_grass_top_textureless.png` (3x3 tiles, your grass sheet's palette swap) (`tools/generate-sky-soil-art.py`: dirt, stone and grass recolored onto grayish teal ramps). Replace with hand-drawn art; keep them 32x32 (the sheet 96x96, a cutout around its middle tile), the textureless one gray around sRGB 98 (the tint gain's gray), then delete the generator.

- [ ] **Balancing stones** â€” `blocks/pale_gravel.png`, `raked_gravel.png`, `raked_gravel_falling.png`, `raked_gravel_across.png`,
  `raked_gravel_rising.png`, `weathered_skystone.png`, `dwarf_pine_log_side.png`, `dwarf_pine_log_top.png`, `dwarf_pine_leaves.png`
  and `dwarf_pine_leaves_fringe.png` (`tools/generate-balancing-stones-art.py`: gravel, skystone and leaf tiles recolored, the rake lines drawn
  over the gravel). Keep the four raked tiles' lines running east-west, down the diagonal, north-south and up the diagonal, tiling on every side,
  or the rings round the stones break.
- [ ] **Calmer sky flora** â€” `blocks/sky_oak_leaves.png`, `sky_oak_leaves_fringe.png`, `crystal_leaves.png`, `crystal_log_side.png`,
  `crystal_log_top.png` and the leaves of `apple_leaves.png`: the same drawings on quieter palettes (`tools/calm-sky-flora-tiles.py`, run once).

### Underground jungle

Generated by `tools/generate-under-jungle-art.py` over fixed ramps. Replace with hand-drawn 32x32 art, then delete the generator.

- [ ] **Duskfig** — `blocks/duskfig_log_side.png`, `_log_top`, `_leaves`, `_leaves_fringe`, `_planks`, `_door_bottom`, `_door_top`, `_trapdoor`, `hollow_duskfig_log_inner.png` (the split log's face) and `items/duskfig.png`.
- [ ] **Ground and plants** — `blocks/deep_moss.png`, `giant_leaf.png`, `giant_leaf_blade.png` (stalk at the bottom), `hanging_root.png` (repeats downward), `lampbell.png` and `lumen_cluster.png` (hangs from its top edge), the last two with their glow in `blocks_emissive/`.
- [ ] **Tar** — `blocks/tar.png` (opaque, tiles on both axes) and `particles/tar_bubble.png` (nine 16x16 frames side by side: swells, then pops).

### Sky people's building blocks

Generated by `tools/generate-sky-stone-tiles.py`, `generate-windcedar-art.py` and `generate-sky-home-art.py` over the ramps in
`tools/sky_building_kit.py`. Replace with hand-drawn 32x32 art, then delete the generator that made it.

- [ ] **Stone** — `blocks/cobbled_skystone.png`, `skystone_bricks.png`, `carved_skystone.png`, `skystone_tiles.png`.
- [ ] **Windcedar** — `blocks/windcedar_log_side.png`, `_log_top`, `_leaves`, `_leaves_fringe`, `_planks`, `_beam_side`, `_beam_end`, `_door_bottom`, `_door_top`, `_ladder`, `carved_windcedar.png`, `hollow_windcedar_log_inner.png` (the split log's face) and `items/windcedar_cone.png`.
- [ ] **Roof and walls** — `blocks/slate_roof_tiles.png`, `slate_roof_eave.png`, `white_plaster.png`, `framed_plaster.png` and its `_diagonal`, `_diagonal_back`, `_crossed`, `_post` (keep the shared rim, or neighbors stop joining), `items/raw_roof_tile.png`, `items/roof_tile.png`.
- [ ] **Fittings** — `blocks/paper_screen.png`, `paper_lantern.png` (with its glow in `blocks_emissive/`), `straw_mat.png`, `bronze_bell.png`, `bronze_bell_top.png`, `bronze_bell_inside.png`.
- [ ] **Furniture** — `blocks/hearth_embers.png` (with its glow in `blocks_emissive/`), `hearth_curb.png`, `bronze_kettle.png`, `bronze_kettle_top.png`, `lacquer_table.png`, `glazed_ware.png`, `sky_quilt.png`, `sky_quilt_pillow.png`, `sky_quilt_side.png`, the chest skin `chests/chest_sky_home.png` and its six `blocks/chest_sky_home_*.png` (`tools/generate-sky-furniture.py`; keep the chest's faces the same as its skin).
- [ ] **Sky harvest plants** — `blocks/millet_stage0..3.png`, `wild_millet.png`, `tea_bush_leaves.png` (tiles), `tea_bush_spray.png`, `tea_bush_flush.png` (tips on the tile's bottom edge), `tea_bush_flush_top.png`, `lantern_pod_ripe.png` (with its glow in `blocks_emissive/`) and `lantern_pod_unripe.png` (stalk on the top edge), from `tools/generate-sky-harvest-art.py`.
- [ ] **Sky harvest icons** — `items/millet.png`, `millet_seeds.png`, `tea_leaves.png` and `dried_tea.png` (stems at the bottom: the drying rack hangs them upside down), `lantern_pod.png`, `millet_cake.png`, `pod_dumpling.png`, `cloud_tea.png`, `pod_cordial.png`, `tea_cup.png` (the same cup, empty), `raw_tea_cup.png`, from the same script. The drying rack itself wears the windcedar tiles.
- [ ] **Bell sound** — `bronze_bell_1..2` in `assets/sfx/`, from `tools/sfx-patches/`. Judged by spectra and a classifier only, never listened to.

### Sea floor sediment

- [ ] **Silt, shell sand, sea clay** — `blocks/silt.png`, `blocks/shell_sand.png`, `blocks/sea_clay.png`.

### Sea plants

- [ ] **Kelp and seagrass** — `blocks/kelp.png`, `blocks/seagrass.png`, `items/kelp.png`.

### Ice

- [ ] **Ice** — `blocks/ice.png` keeps its old pattern recolored by `tools/generate-ice-translucent-tile.py` for the
  translucent pass: a deeper blue ramp with partial alpha (body ~0.4, frost streaks ~0.7). Draw a real see-through ice
  tile (32x32, seamless, a clear low-alpha body with a few paler, more opaque cracks and streaks) and delete the script.

### Rock towers

- [ ] **Limestone** — `blocks/limestone.png` (the rock towers' pale bedded faces) is generated by
  `tools/generate-limestone-tile.py` from the stone tile's values on a pale warm-gray ramp. Draw a real pale limestone
  (32x32, seamless, opaque, horizontal bedding) and delete the script.

### Palm

- [ ] **Palm trunk and fronds** — `blocks/palm_log_side.png` (tan bark of diamond leaf-base scars, rows offset by half a
  scale), `blocks/palm_log_top.png` (a fibrous ring end) and `blocks/palm_leaves.png` (an untinted cutout of leaflets in a
  herringbone on their rachises), generated by `tools/generate-palm-tiles.py`. The palm stump wears the log tiles and the
  split face is still the oak's `hollow_oak_log_inner`. Draw real ones (32x32, small palettes; the side tiles top to
  bottom, the leaves cutout) and delete the script.

### Desert life

- [ ] **Desert flora and red sand** — `blocks/red_sand.png`, `blocks/barrel_cactus_side.png`, `blocks/barrel_cactus_top.png`,
  `blocks/agave.png`, `blocks/desert_shrub.png`, `blocks/globemallow.png` (orange), `blocks/lupine.png` (blue),
  `blocks/desert_marigold.png` (yellow) and `blocks/dry_grass.png`, 32x32, generated by
  `tools/generate-desert-flora-tiles.py`. Red sand must read as a warmer, redder twin of `sand.png`; the plants sit on the
  cross/rosette planes, foot at the tile's bottom.

### Hell and sky realms

- [ ] **Scorched hell rock** — `scorched_hellrock.png`.
- [ ] **Charred log** — `charred_log_side.png`, `charred_log_top.png`. The Ashlands' leafless tree;
  keep the side and end reads of a burnt log.
- [ ] **Fungal tree** — `fungal_log_side.png`, `fungal_log_top.png`, `fungal_cap.png`. The cap is
  the tree's leaves (opaque tile, teal glow). `fungal_soil.png` and `fungal_moss.png` are confirmed
  fine and are **not** placeholders.
- [ ] **Crystal tree** — `crystal_log_side.png`, `crystal_log_top.png`, `crystal_leaves.png`.
  The leaves are cutout and glow pale cyan.
- [ ] **Basalt ruin chest** — the basalt ruins' `ruin_chest_basalt` reuses the charred chest's skin; give it its own
  if it should read differently.
- [ ] **Split log faces** — `blocks/hollow_baobab_log_inner.png`, `hollow_mahogany_log_inner.png`,
  `hollow_mangrove_log_inner.png` and `hollow_swamp_oak_log_inner.png`: the inner wood a
  log of those species shows on its cut face while an axe splits it on a stump (`splitFace`), made by
  `tools/generate-log-inner-tiles.py` as oak's `hollow_oak_log_inner.png` with its four shades swapped for each log's own end
  tile ramp (4 colors each). Draw each species' own inner wood (a future hollow log of that species reuses it); delete the
  generator in the same change.
- [ ] **Sky oak leaves** — `sky_oak_leaves.png`. Cutout and swaying; untinted (the sky has no
  climate of its own), so keep transparent holes and a canopy silhouette.

### Building

- [ ] **Cloud block** — `cloud_block.png`. A soft white mottle whose alpha is about 0.7; keep the
  alpha, since it is drawn in the translucent pass.
- [ ] **Slime block** — `slime_block.png`. Opaque, green gel in 4x4-texel cells with rims and
  glints; tileable on both axes (greedy-merged faces repeat it).

### Coke oven

- [ ] **Coke oven** - `blocks/fire_bricks.png`, `bronze_plating.png`, `coke_oven_sheet.png`, `coke_oven_band.png` (its bronze
  sheet and bands), `creosote_still.png` and `treated_planks.png`, 32x32, tileable, from `tools/generate-coke-oven-art.py`;
  `models/block/coke_oven.json` from `tools/generate-coke-oven-model.py`. A replacement keeps the firebox, trough and vent
  where `CokeOvenLayout` puts them, the front on north and every element inside 32x64x32. The oven borrows the kiln's sounds.

### Crates

- [ ] **Crates and the barrel** - `blocks/crate_wooden_side.png`, `crate_wooden_front.png`, `crate_wooden_top.png` (the
  supply crate: framed oak boards with a diagonal brace, an arrow burned into the front), `crate_tool_side.png`,
  `crate_tool_front.png`, `crate_tool_top.png` (dark upright boards under two pale battens, crossed tools on the front),
  `crate_reinforced_side.png`, `crate_reinforced_top.png` (iron straps and rivets), `barrel_side.png`, `barrel_top.png`
  (staves and two hoops), `crate_ore_side.png` (the open ore box) and `crate_inside.png` (the dark inside), all from
  `tools/generate-crate-tiles.py`: 32x32, the oak planks tile's browns and the iron ingot's grays only. A replacement
  keeps the windows the models crop: a crate side shows columns 2..29 and rows 0..31 (rows 0..7 the lid's edge), the
  ore box rows 16..31, a top columns and rows 2..29 (`models/block/crate.json`, `crate_ajar.json`, `barrel.json`,
  `ore_crate.json`, `ore_crate_low.json`; the models themselves are stand-ins too). Delete the script with the last tile.
- [ ] **Ore heaps** - `blocks/ore_heap_copper.png`, `_tin`, `_lead`, `_silver`, `_iron`, `_gold`, `_coal`: the raw ore in
  an ore crate, lumps drawn by `tools/generate-crate-tiles.py` in the six most used shades of each ore's own chunk
  sprite (`items/malachite_ore.png` and so on). 32x32, seamless; the heap's boxes crop small windows anywhere in it.

### Other

- [ ] **Cassiterite ore block** — `cassiterite_ore.png` (the block tile; the item sprite above is a separate file
  with the same name). Opaque and tileable.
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
- [ ] **Farmed cotton** — `blocks/cotton_stage0.png` (a seedling), `cotton_stage1.png` (a leafy young plant), `cotton_stage2.png`
  (grown, in yellow flower and green boll) and `items/cotton_seeds.png` (dark brown seeds, a tuft of lint on each), 32x32, made
  by `tools/generate-cotton-crop-art.py`. Keep the stem and lower leaves where `cotton_plant.png` has them: it is the ripe stage.
- [ ] **Cotton, yarn and fabric** — `items/cotton.png` (one open boll, white lint in a dry brown husk), `items/yarn.png` (a wound
  ball, its end loose) and `items/fabric.png` (a cloth folded in three layers), and the tiles of the spinning wheel and the loom:
  `blocks/cotton_lint.png`, `blocks/yarn_warp.png` (opaque threads side by side) and `blocks/woven_cloth.png`, all 32x32, made by
  `tools/generate-cotton-yarn-art.py` (name the ones to redraw, so an edited one is kept). The models
  `models/block/spinning_wheel.json` and `loom.json` are written by hand from the wood tiles of the other machines and were never
  opened in Blockbench. Their sounds are borrowed (`SfxLibrary.WheelTurnGroup` and the three after it): a wheel's whirr and a
  loom's clack of their own would be better.
- [ ] **Flour, dough and bread** — `items/flour.png` (an open cloth sack heaped with flour, 8 colors), `items/dough.png`
  (a pale slumped ball with a folded seam, 6 colors) and `items/bread.png` (a golden loaf with three scored cuts, 8
  colors), all 32x32 with a transparent background, one generator each: `tools/generate-flour-sprite.py`,
  `tools/generate-dough-sprite.py`, `tools/generate-bread-sprite.py`. Keep the bread clearly lighter and more golden
  than the cooked meats (`cooked_venison.png` is a dark loaf shape) and the flour unlike `salt.png`'s white heap.
  Replace with hand-drawn art, then delete the generators.

### Battle tower locks and altar

The gate and altar top are made by `tools/generate-tower-lock-textures.py`: re-running puts the placeholders back
(`--check` compares), so remove or repoint that generator with the replacement.

- [ ] **Tower gate** — `tower_door.png`. 32x32 RGBA, a cutout with binary alpha (fully clear gaps,
  fully opaque iron): a `cube_all` portcullis seen through from both sides, with two cells stacked in
  each stairwell, so its frame should still read where the cells meet.
- [ ] **Tower altar top** — `tower_altar_top.png`. 32x32, fully opaque: the top face of the
  `tower_altar` (a `cube_bottom_top` whose sides and bottom are `stone_bricks`), so keep its rim in
  the stone-brick grays where it meets the sides. The block glows (light 7), so a crystal or rune
  center that reads as lit fits.
- [ ] **Tower forcefield** — `tower_forcefield.png`, made by `tools/generate-forcefield-texture.py`
  (its own script, so re-running it touches nothing else). 32x32 RGBA, mostly transparent (alpha
  ~10%, edges ~45%): the roof dome's `cube_all` block draws translucent, and in the game the world
  shader replaces its color and alpha with its own shimmer, so this tile only shows where that term
  is off (the DevStudio). Keep it faint and seamless; it needs no detail.

- [ ] **Skeleton pile** — `skeleton_pile.png`.
- [ ] **Tower lamps** — `tower_lamp.png`, `tower_lamp_sandstone.png`, `tower_lamp_frost.png`, each with a glow mask of the
  same name in `blocks_emissive/`, made by `tools/generate-tower-lamp-textures.py` (its own script). 32x32, fully opaque: a
  barred, arched window with a fire behind it (a cold blue one in the frosted brick), set in the matching `tower_bricks`
  tile so its courses run on into the bricks round it. A `cube_all`, so it is seen from the room and from the stair; the
  mask must cover the glass alone.

### Battle tower chest

- [ ] **Tower chest** — `chests/chest_tower.png` (the skin) and `chest_tower_{front,back,left,right,top,bottom}.png`. The worldgen-only `tower_chest` (BT-5) currently reuses the underground ruin chest's skin
  (`chest.skin`: `chest_ruin_underground`) and its `chest_ruin_underground_*` tiles; same layouts as the other chests
 . Repoint `tower_chest.json`'s `chest.skin` and textures when they land.

### Lost Garden chests

- [ ] **Garden and treasury chests** — `chests/chest_garden.png`, `chest_garden_treasury.png` and their six
  `blocks/chest_garden*_*.png` tiles each, two variants of `tools/generate-chest-textures.py` (damp boards bound in vine; red
  heartwood bound in amber; roots and moss over both). Same layouts as the other chests; drop the variants when they land.

### Desert pyramid chest

- [ ] **Pyramid chest** — `chests/chest_pyramid.png` and `chest_pyramid_{front,back,left,right,top,bottom}.png`. The
  worldgen-only `pyramid_chest` reuses the underground ruin chest's skin and tiles; repoint `pyramid_chest.json`'s
  `chest.skin` and textures when they land (sandstone, gold and the sarcophagi's blue would suit).

### Cave biome ores

The crystal blocks and the crystals growing out of them come from `tools/generate-crystals.py` (plain Python), approved
by the user on 2026-12-26: the gems share one tile of crystal points, colored per gem, ember has its own split mass. Each
must stay 32x32, fully opaque and tileable (a `cube_all` block), and its own tile: the block's reflective `material` is
keyed per tile, so a shared tile would share it. Every tile has a glow mask of the same name under `blocks_emissive/`,
brightest on the lit edges.

- [ ] **Crystal blocks** — `sapphire_crystal.png`, `amethyst_crystal.png`, `jade_crystal.png`, `ember_crystal.png`.
- [ ] **Crystal spikes** — `sapphire_crystal_spikes.png`, `amethyst_crystal_spikes.png`, `jade_crystal_spikes.png` and
  `ember_crystal_spikes.png`: the faces of the crystals growing out of those blocks. Keep them 32x32 and fully
  opaque, in four strips of 8 texels (lit, half lit, half dark, in shadow) with the tip at the top; only the middle four to
  six texels of a strip show. When all of these are redrawn by hand, delete the generator in the same change.
- [ ] **Ore rocks** — `blocks/<ore>_ore_rocks.png` for argentite, cassiterite, cinnabar, coal, frostburn, galena, gold,
  graphite, hematite, malachite, pentlandite and vulcanite, and frostburn's glow mask of the same name, from `tools/generate-ore-rocks.py`: the faces
  of the flat-topped rocks sitting in those ores. Keep them 32x32 and fully opaque: the upper half is two 16x16 patches of a
  rock's flat top (lit, and one shade darker), of which only the middle 13 texels show, the lower half four strips of 8 texels
  (lit, half lit, half dark, in shadow) with the top's edge in their first row. Delete the generator in the same change.
- [ ] **Cinnabar ore** — `cinnabar_ore.png`, the magma-touched deep's exclusive ore (red).
- [ ] **Cinnabar** — `items/cinnabar.png` (32x32), the mineral the ore drops, from `tools/generate-cinnabar-sprite.py`: a
  cluster of five blocky crystals in the build of the ore chunks (`items/galena_ore.png`), one-texel outline in the
  darkest shade, light from the top left, drawn only in `blocks/cinnabar_ore.png`'s eight shades. Keep it reading as
  the same red as the ore tile; delete the generator in the same change.

### Emissive masks

Block masks are under `OpenGLTest/assets/textures/blocks_emissive/`, one per glowing tile, same name and size as the
tile (32x32): white where the texel glows, black where it does not (the engine reads the red channel,
so grays dim a texel's glow). All picked from the tile's own texels by a rule in
`tools/generate-emissive-masks.py` (bright and warm for flames and cracks, a hue for gems and glyphs):
re-running puts them back (`--check` compares), so remove a hand-painted mask's entry from that
generator's `MASKS`. A tile that glows whole needs no mask (glow fern, fungal glow, crystal
leaves); how strongly each glows is the block's `emissive` JSON.

- [ ] **Glow mushroom cap** — `glow_mushroom.png`.
- [ ] **Glow moss and fungal cap specks** — `glow_moss.png`, `fungal_cap.png`.
- [ ] **Ember bloom head** — `ember_bloom.png`.
- [ ] **Crystal streaks** — `crystal_log_side.png`, `crystal_log_top.png`.
- [ ] **Magma cracks** — `magma_block.png`.
- [ ] **Charred log embers** — `charred_log_side.png`, `charred_log_top.png` (the red cracks).
- [ ] **Tower altar gems** — `tower_altar_top.png`.
- [ ] **Burning lantern glass** — `lantern_burning.png`. Its tile, `blocks/lantern_burning.png`, is a copy of `lantern.png` so
  only a lantern with fuel in it glows: repaint both together.
- [ ] **Item masks** — under `OpenGLTest/assets/textures/items_emissive/`, laid out like the sprite:
  `ember_heart.png`, `ember_shard.png`, `ember_charm.png`, `fire_charm.png` (the flames, not the gold) (the staffs' masks are generated with their icons, see "Staffs").
- [ ] **Magma Elemental foot** — `foot_1..3` (three tiers of melt under the skirt, widest at the lava) and `waist_core` in
  `magma_elemental.bbmodel`, with their sides in the skin's lower right corner (from x 48, y 190) and in the emissive mask,
  cut from the skirt's own plates by `tools/build-magma-elemental-foot.py` (re-runnable; it clears and repaints that corner).
  A sculpted, rounder foot with drips and rock plates of its own would read better than stepped squares.
- [ ] **Breaking deck tiles** — `blocks/cracking_basalt.png`, `blocks/breaking_basalt.png` and
  `blocks_emissive/breaking_basalt.png`: the cobbled basalt tile with drawn cracks (dull red, then wide and glowing), by
  `tools/generate-breaking-basalt-art.py`. The ribs' half blocks (`cracking_basalt_slab`, `breaking_basalt_slab`) use them too.
- [ ] **Magma Elemental fight clips** — `magma_elemental.bbmodel`'s `under`, `entrance`, `emerge`, `submerge`, `slam_r/l`,
  `crush`, `sweep_r/l`, `smash`, `surge`, `erupt`, `spit`, `lance`, `barrage`, `geyser`, `slump`, `spent`, `enrage` and `death` are keyed by
  `tools/generate-magma-elemental-clips.py` (never re-run it over hand-edited clips: it replaces them by name). Each
  strike's `impact` event time is the moment its ground mark lands, so keep it where the fists land. The model's puddle (`Pool`, `Bubble1..4`) is gone: its foot was sunk 8 px under y = 0 and its puddle texels blanked in the skin and the mask by a one-off script, so the base of the column is worth a look by hand.
- [ ] **Entity masks** — under `OpenGLTest/assets/textures/entities_emissive/`, the size of the model's skin
  (an entity's mask is required, so a removed mask means removing its `emissive` too; repaint it whenever the
  skin is repainted): `magma_elemental`, `magmaborn`, `ashcaller`, `cinder_knight`, `cinderwitch`, `scorchback`,
  `hellbrute` (eyes), `cloudgolem` (cyan inlays), `fire_salamander` (blotches, plates, eyes), `fire_wisp` (all but the eyes), `skeleton`, `skeleton_warrior`, `skeleton_king`, `spider` (eyes),
  `spider_broodmother` (eyes and marks), `shardling` (crystals), `sporeling` (spots), `jellyfish` (bands).

- [ ] **Lost Garden bosses** — `old_bloom.bbmodel` and `antlered_one.bbmodel` (models, embedded skins, clips) and their masks in
  `entities_emissive/`, by `tools/generate-garden-boss-models.py` over `tools/garden_boss_kit.py` (never re-run it over a
  hand-edited model: it replaces all of it). A replacement keeps: every clip and its events (an `impact`, `release`, `go`,
  `leave` or `bare` is the moment its ground mark lands or is laid), the parts `Heart_1..3` and `HeartDead_1..3`, the leaves
  `Guard_1..3`, `GuardTip_1..3` and `Sepal_1..3`, and the props `Root_n`,
  `Boulder_n`, `Thorn_n`, `Seed_n` and `Vine_n` (24 links: three arms of eight), each modeled standing on the origin. The Old
  Bloom's `recover` loop (cowering after a dead heart) is a placeholder nobody has seen in motion yet.

### Minerals (sulfur, saltpeter, magnetite, charcoal, black powder)

- [ ] **Mineral tiles and sprites** — `blocks/sulfur_block.png`, `blocks/saltpeter_crust.png`, `blocks/magnetite.png`
  (32x32, opaque, tileable on both axes) and `items/sulfur.png`, `items/saltpeter.png`, `items/magnetite_pebble.png`,
  `items/charcoal.png`, `items/black_powder.png` (32x32, one-texel dark colored outline), all generated by
  `tools/generate-mineral-art.py` (an output path as its argument writes a 1x/8x contact sheet). Drawn to final quality
  but by a script: charcoal must keep reading apart from `items/coal.png` (a brown-gray stick with grain and broken
  ends, not a black lump). Their blocks and items are added by other changes.
- [ ] **Nickel, graphite and lithium** — `blocks/pentlandite_ore.png` (bronze-yellow crystals in the stone tile's rock),
  `blocks/graphite_ore.png`, `blocks/salt_flat.png`, `blocks/lithium_crust.png` (32x32, opaque, tileable on both axes; the crust's
  model `models/block/lithium_crust.json` crops its tile onto three low slabs) and `items/pentlandite_ore.png`,
  `items/crushed_nickel.png`, `items/graphite.png`, `items/lithium_salt.png` (32x32, a dark outline of their own hue), all from
  `tools/generate-electric-ore-art.py`. Keep pentlandite duller than gold and graphite grayer than coal. Drop what you
  replace from the script's `ART`.
- [ ] **Charred log** — `blocks/charcoal_heap_side.png` and `blocks/charcoal_heap_top.png` (32x32, opaque, tileable on
  both axes; a `cube_column` like a log), the block every log of a smoldered charcoal pile turns into. Placeholder art
  written by `tools/generate-charcoal-heap-tiles.py` (seven charcoal shades: cracked black grain on the side, cracked
  rings on the end). It must read as a log burnt through, darker than `charred_log_*` and apart from coal ore.

## Entity models

Paths are under `OpenGLTest/assets/models/entity/`. Every model is a Blockbench `.bbmodel` with its
skin PNG beside it; the `tools/` generator writes both, so replace them by editing that generator
(or remove it in the same change), or a re-run puts the placeholder back (`--check` compares).

- [ ] **Player hair, short and medium** - `OpenGLTest/assets/models/player/hair/{short,messy,side_part,slicked_back,spiky,mop,
  crew_cut,buzz_cut,flat_top,undercut,mohawk,curly,afro}.bbmodel` (skins embedded, 96 to 256 px, 4 texels a unit, 7 grays),
  generated by `tools/generate-player-hair.py`. A replacement keeps the group `Head` at 0, 22, 0, gray texels (they take the
  hair color, gray 160 = the color itself) and the tips on the neck as elements of their own below 24.5 units, which show under
  a cap. Take a hand-made style out of the script.
- [ ] **Pants and skirts of the character** — `models/player/pants/<id>.png` (paint over the body, 224x176 in the UV layout of
  `player.bbmodel`) and `<id>.bbmodel` (waistbands, pockets, loose legs, skirts; skin embedded, 4 texels a unit), all from
  `tools/generate-player-pants.py`. Repaint or reshape freely; keep gray (R = G = B) for whatever takes the player's color, 160
  being the color itself, pure blue (R = G = 0) on the same scale for the accent, and off-gray for the rest; keep the groups at the body's pivots and a skirt's cloth in the group `Skirt`
  with its rows, its column at x = 0 and its distance off the legs. Delete the script when a file is hand-made.
- [ ] **Player body** — `../player/player.bbmodel` and `../player/skin.png` (224x176), both from
  `tools/generate-player-body.py`. Repaint the hands, feet and the tank top and shorts at will. Keep: grays for the skin
  (160 is the skin color itself, 5 to 9 clear shades), everything else slightly off gray; a head without features; every
  face's rectangle, since the clothes are painted in the same layout; the part pivots, the forearm's lowest point and the
  joint heads that keep elbows, knees, hips and neck closed.
- [ ] **Player faces** — `../player/eyes/<id>.png` and `../player/mouth/<id>.png` (paints on the head, 224x176 in the body skin's
  layout), `../player/nose/<id>.bbmodel` with `<id>.png` (the shadow under it) and `../player/ears/<id>.bbmodel` (skins embedded,
  5 texels a unit), all from `tools/generate-player-faces.py`. Keep: grays for the skin color, pure blues for the iris and the
  lips, everything else off gray; the group `Head` at 0, 22, 0; a nose's bridge within z -4.2 and its underside near y 24.5.
  Eyes drawn open also have `<id>_half.png` and `<id>_shut.png` (`tools/player_eye_lids.py`), the same eyes blinking, and the wink
  `wink_wink.png`: no white or blue texel may be left in a shut one.
- [ ] **Player scars** — `../player/scars/<id>.png` (paints in the body skin's layout, 224x176), from
  `tools/generate-player-scars.py`. Keep: opaque grays only (160 is the skin color itself); a scar of one side on that side; a
  texel of plain skin between scars of different places; nothing in the top seven rows of a forearm or shin, which
  are drawn again on the joint.
- [ ] **Player eyewear** — `../player/eyewear/<id>.bbmodel` (skins embedded, 5 texels a unit), from
  `tools/generate-player-eyewear.py`. Keep: grays for the frame or cloth, pure blues for the accent (lenses, strap, chain),
  everything else off gray; lenses as single sheets with their see-through alpha (above 0.1); the group `Head` at 0, 22, 0;
  one-eyed pieces on the right eye (+X); what shows under a cap in elements that end before z -3 and under y 27.05.
- [ ] **Training dummy** — `training_dummy.bbmodel` (built in Blockbench over MCP, no generator: 16 meshes, an embedded 192x192
  skin at two texels a unit) and its item sprite `textures/items/training_dummy.png` (32x32). Keep the bone names (`Torso`,
  `Head`, `ArmL`, `ArmR`, `Sign`), the `idle` and `hurt` clips, the front at -Z and a flat, light, empty board on the front of
  `Sign`: the game writes the number there. It borrows the `place_wood`, `break_wood` and `brush` sounds.
- [ ] **Sky manta, cloud sheep and shrine fox** — `sky_manta.bbmodel`, `cloud_sheep.bbmodel`, `shrine_fox.bbmodel` (embedded
  skins) and the glow layers `textures/entities_emissive/sky_manta.png` and `shrine_fox.png`, generated by
  `tools/generate-sky-fauna-models.py`. Keep the bone names the clips key, the sheep's `Fleece` and `Tail` as the only
  wool that is shorn off, the manta's `saddle` and `saddle2` (its two seats, hidden until it is saddled; the riders sit at
  0, 16, 0 and 0, 15, 14.5), the clip names, the fox's events (`dig` `unearth`, `vanish` `gone`), and the body sizes in
  `SkyMantaConfig`, `CloudSheepConfig` and `ShrineFoxConfig`. Their item icons `cloud_wool.png`, `raw_mutton.png` and
  `cooked_mutton.png` (32x32) come from `tools/generate-sky-fauna-item-sprites.py`. They have no sounds of their own.
- [ ] **Cow and buffalo** — `cow.bbmodel`, `buffalo.bbmodel` (embedded skins), generated by `tools/generate-livestock-models.py`.
  Keep the bone names the clips key, the clip names (the buffalo's `gore` with its `impact` event), the body sizes in
  `WildlifeConfig.CowTuning`/`BuffaloTuning` and the udder where the entity files' `milk.udder` says. Their voices
  (`cow_*`, `buffalo_*`, `milk_squirt_*`) are synthesized from `tools/sfx-patches/`.
- [ ] **Dairy, beef and dried meat** — item icons (32x32) `cheese.png`, `soft_cheese_slice.png`, `dried_meat.png` (hangs upside down on the rack), `raw_beef.png`,
  `cooked_beef.png`, `raw_buffalo_meat.png`, `cooked_buffalo_meat.png`, and the block tiles `fresh_cheese`,
  `cheese_rind` (each with a `_side`), `fresh_cheese_cut`, `cheese_cut` and `milk_still` (32x32), from `tools/generate-livestock-item-sprites.py`.
  The cheese models (`models/block/cheese*.json`) crop the side tiles to their lower 7 of 16 units.
- [ ] **Dinosaurs** — `raptor.bbmodel`, `pterodactyl.bbmodel`, `triceratops.bbmodel` (embedded skins), generated by
  `tools/generate-dinosaur-models.py`. Keep the group names the clips key (the triceratops' `saddle`, `saddle2` and `chests` under
  `Torso`; its seats and chest boxes are in `triceratops.json`), the clip names and their events (`call` `call`, `crouch` and `windup`
  `release`, `bite`, `strike`, `gore` and `ram` `impact`, `flap` `beat`) and the body sizes in their configs. Icons (32x32)
  `raw_dinosaur_meat.png`, `cooked_dinosaur_meat.png` from `tools/generate-dinosaur-item-sprites.py`. Their voices (`jungle_raptor_*`,
  `pterodactyl_*`, `triceratops_*`) are made in `tools/sfx-patches/` from the crow's and the dire boar's clips, judged only by sfxer.
- [ ] **T-rex** — icons (32x32) `trex_tooth.png`, `jaw_blade.png` (its `blade.grip` and `edge` in `jaw_blade.json` follow the drawing),
  `tooth_necklace.png` and `particles/blood_drop.png` from `tools/generate-trex-item-sprites.py`; the `cave_boulder` reuses the stone
  pebble's. Its voices (`trex_*`) are made in `tools/sfx-patches/`, judged only by sfxer. The model `trex.bbmodel` is hand-made in
  Blockbench: edit it there, keeping the clip names and their events (`impact`, `throw`, `roar`, `release`, `thud`).
- [ ] **Fossils and museum pedestals** — the skeletons `raptor_skeleton`, `pterodactyl_skeleton`, `triceratops_skeleton` and `trex_skeleton`
  (`.bbmodel`, embedded skins), generated by `tools/generate-fossil-models.py`: keep one group for each part, named as its item. The parts'
  icons (32x32, `items/<dinosaur>_<part>.png`, drawn from those models), `items/bone_meal.png` and the tiles `old_bone`, `fossil` and
  `pedestal_brass` from `tools/generate-fossil-sprites.py`; the plinths' models from `tools/generate-museum-pedestal-models.py`.
  A bone going in borrows the wood insert sound: a dull, dry knock of bone on iron would suit it.
- [ ] **Vulture and giant scarab** — `vulture.bbmodel`, `giant_scarab.bbmodel` (embedded skins), generated by
  `tools/generate-desert-fauna-models.py`. Keep the bone names the clips key (vulture: `Torso`, `Neck`, `Head`, `Jaw`,
  `ArmR/L`, `WingMidR/L`, `WingTipR/L`, `Tail`, `LegR/L`, `FootR/L`; scarab: `Torso`, `Head`, `JawR/L`,
  `Leg{F,M,B}{R,L}` with a `Shin...` child), the clip names and their events (`feed` `tear`, `peck`/`rake`/`snap`
  `impact`, `windup` `release`, `burrow` `gone`), and the body sizes in `VultureConfig`/`GiantScarabConfig`.
- [ ] **Camel** — `camel.bbmodel` (built in Blockbench over MCP, no generator: 25 tapered 8-vertex meshes, a 10-color
  128x128 skin painted and embedded in the file, clips `idle walk run graze alert sleep hurt death spawn`). Reshape and
  repaint freely; keep the groups `Torso` (root) > `Neck` > `Head`, `Tail`, `ArmR/ArmL/LegR/LegL` (+X is right, the head
  faces -Z) each with its `...Low` shin child (the `sleep` clip folds the legs at both joints), the deer kin clip names
  (`Deer.ValidateContent`), and the hump top near 2.1 blocks (`WildlifeConfig.CamelTuning` height).
- [ ] **Saddles on the mounts** — the `saddle` group (under `Torso`) of `models/entity/camel.bbmodel` and
  `models/entity/dragonfly.bbmodel`, and the camel saddle's rear seat `saddle2` behind the hump, from
  `tools/generate-saddle-art.py`; the rest of both models is not its work. Its texels are in the skins' lower rows (the
  camel's embedded skin from row 136, `dragonfly.png` from row 112). A replacement keeps the groups' names (the code shows
  and hides them with the saddle), stays clear of the legs, wings, tail and both riders in every clip, and keeps the
  seats near (0, 34.9, 2.4) and (0, 29.6, 9.6) on the camel and (0, 15.3, 0) on the dragonfly, in model units (the
  entity files' `seats`). Then delete the script.
- [ ] **Player shirts** - `OpenGLTest/assets/models/player/shirt/` (`<id>.png` the cloth painted on the body, `<id>.bbmodel` what
  stands off it, texture embedded): T-shirt, long sleeve, tank top, button shirt, hoodie, sweater, turtleneck, scarf, vest, jacket,
  overalls, tunic, gi and poncho, all from `tools/generate-player-shirts.py`. Gray texels take the shirt color (160 is the color
  itself), pure blue ones the accent on the same scale, anything meant to keep its own color is off gray. Keep the group names and pivots of the body's parts.
- [ ] **Player belts and sashes** - `OpenGLTest/assets/models/player/waist/` (`<id>.bbmodel`, texture embedded): leather, wide, studded,
  crossed, utility, rope and chain belt, sash, gi belt, obi and waist cincher, from `tools/generate-player-waist.py`. Model them on the bare torso
  (its surface at x 4 and z 2: the game moves them out over the clothes), `Torso` for the band and `Skirt` for what hangs, with
  a row of points every unit or so. Gray texels take the main color, pure blue ones the accent (buckle, pouches, fringe).
- [ ] **Player underwear** - `OpenGLTest/assets/models/player/shirt/none_female.png` (the cropped top) and
  `pants/underwear.png`, `pants/underwear_female.png`, from `tools/generate-player-underwear.py`: paint in the body's UV layout
  (224x176), gray for the main color, pure blue for the trim and the waistband. The top must keep covering the whole chest:
  it is worn under every shirt.
- [ ] **Earthworm drop** — `worm.png` (32x32, 5 colors) from `tools/generate-worm-sprite.py`.
- [ ] **Plague effect** — The plague effect has no HUD icon yet.

### Player hair

- [ ] **Long hairstyles** - `OpenGLTest/assets/models/player/hair/` `bob`, `long_straight`, `long_wavy`, `half_up`, `ponytail`,
  `high_ponytail`, `bun`, `pigtails`, `braid`, `twin_braids` and `dreadlocks` `.bbmodel` (skins embedded), from
  `tools/generate-player-long-hair.py`. Keep the groups and their origins (`Head`, and `HairBack`, `HairL`, `HairR` with their
  `End` links), pure grays for whatever takes the hair color (160 is the color itself), pure blues for the hair ties and four texels a unit.

## UI

- [ ] **Codex Arcana in the hand and its menu** - `models/item/codex_arcana.bbmodel` with its skin `models/item/codex_arcana.png`
  (the open 3D book: plain leather covers in the Codex Arcana sprite's four browns, the sprite's emblem straightened on
  the front cover, checkered page edges), `textures/arcana/book/page.png` (the two open pages with dashes for writing)
  and `textures/arcana/book/menu.png` (the menu's open book), all written by `tools/generate-codex-arcana-art.py` in the
  sprite's palette. The inventory sprite is the hand-drawn `items/codex_arcana.png` and is final. Redraw the skin, the
  page or the menu sheet by hand and take it out of the generator.
- [ ] **Field Guide** - the inventory sprite `items/field_guide.png`, the open book `models/item/field_guide.bbmodel` with its skin
  `models/item/field_guide.png` and the menu's book `textures/arcana/book/guide.png`, all from
  `tools/generate-field-guide-art.py`: the Codex Arcana's shapes in olive bark with vine cords and a green leaf. Redraw any
  of them by hand and take it out of the generator. Keep the sizes, and the menu sheet's page places (the text is laid on them).
- [ ] **Aspect icons** — `arcana/aspects/<name>.png` (27 files, 32x32, hard alpha), drawn in
  `tools/generate-arcana-aspect-icons.py` (brush: `tools/arcana_emblem_brush.py`). Redraw any of them by hand and
  delete its function from the generator. Keep: 32x32 at real 32x32 detail, a body of about 28x28 that may touch the
  outermost texels only with a tip, one plain idea shaded like the item sprites (ingots, copper tools, coal, plank; matte,
  hardly any white), light from the top left, the aspect's main color dominant, a silhouette of its own,
  and a contour in a dark tone of the icon's own color (lighter on the lit side, never black) that reads on both the
  book's paper (`#DECDAC`) and the dark panels (`#26222C`).
- [ ] **Orbs** — `items/orb_empty.png`, `items/orb_<name>.png` (27), `items/greater_orb_empty.png`,
  `items/greater_orb_<name>.png` (17), their masks under `items_emissive/` and `arcana/orb_fill.png` (5 frames of
  32x32), all from `tools/generate-arcana-orbs.py` (interiors are pixel maps in the script). Redraw by hand and
  delete the map from the generator. Keep: 32x32, the shared glass shell at the same place (22-texel disc centered
  on the sprite; two texels higher on the greater orbs, in a brass setting that leaves the interior clear), a mask per filled orb that is
  white only on what glows, and the fill frames registered on `orb_empty.png` with the glint left clear.
- [ ] **Circle screen** - `textures/arcana/circle/table.png` (608x344: the slate table with the orb pack's wells
  on the left, the brass circle with its heart and four ring seats in the middle, the staff slot tray under it and
  the paper note on the right), `slot.png`, `slot_medium.png` and `slot_narrow.png` (58, 40 and
  30x60: one staff slot's frame and well, for up to four, five or six, and seven or eight slots) and `closed.png` (44x44: the brass
  shutter over a ring place the staff lacks), all written by `tools/generate-circle-screen-art.py` in the spell
  dial's slate, brass and teal and the Codex Arcana's paper and ink. Redraw them by hand and delete the generator. Keep:
  the canvas sizes and every position `UI/Circle/CircleScreenLayout` reads (the 4x9 grid of 32-texel pack
  wells with the fused rows under the divider, the circle centered at texel (304, 128) with the ring seats 78
  texels from it, the slot tray row, the note page and the two buttons' strip at its foot), hard alpha, and the
  seats, wells and note left plain: the orbs, arcs, glows, shutters and text are drawn over them by the game.
- [ ] **Orb table screen** - `textures/arcana/orb_table/table.png` (448x320: the slate table with the gas tray on the left,
  the brass cradle and its gauge ring at the top right, the INFUSE recess and the orb shelf under it), `gas.png` and
  `orb.png` (34x34: one gas's and one orb's well), written by `tools/generate-orb-table-screen-art.py` in the circle
  screen's slate, brass and teal. Redraw them by hand and delete the generator. Keep: the canvas sizes, every position
  `UI/OrbTable/OrbTableLayout` reads and hard alpha; glyphs, orbs, bubbles, buttons and text are drawn over them by the game.
- [ ] **Spell shape strips** — `arcana/fx/shape_spike|vine|arc|lance|shard|thread|patch|ice|gust|jet|orb.png`, each
  with its `.json`, from `tools/generate-spell-shapes.py`: what the bodies of the spikes, vines, chain, lance, volley,
  gust and jet forms, of the leech, linger, cloud and encase traits and of a charge's orbs are drawn with. Keep: grays
  only (the game tints them with the spell's color), equal frames side by side as the `.json` beside each says, hard
  alpha, and each shape's long axis where the generator puts it. `shape_jet` is a flowing loop: its frames slide the
  stream up the frame and the strip tiles along y; `shape_lance` and `shape_shard` must stay bold enough to read at
  ten blocks (a full-width head, a thick shaft; the lance is the blood arrow, so its point is soft).
- [ ] **Sprite particles** — the 30 strips named by `assets/data/particles/*.json` in `assets/textures/particles/` (`air_*`,
  `silk_*`, `verdant_*`, `stone_burst`, `flint_chip`, `ritual_*`, `soul_*`, `bone_dust`, `crystal_mote`, `fungal_spore`,
  `metal_glint`, `static_arc`, `drift_fluff`, `wither_dust`, `garden_petal`), all from `tools/generate-particle-sprites.py`. Replace a strip with drawn frames
  and take it out of the generator. Keep: square frames side by side at 32 texels a block, no lone white pixels, grays for
  `stone_burst` and `flint_chip` (tinted by the game), the frame counts of `ritual_rune` and `ritual_tablet` (8, one per tablet)
  and `ritual_halo` (4 drawing in, then the loop), the quarter circles of `ritual_halo` and `ritual_shock` about the frame's lower
  left corner, `soul_column` tiling upward, and streaks, wisps and `ritual_wave` heading up the frame.
- [ ] **Spell effect strips** — `arcana/fx/<aspect>_body.png` and `<aspect>_impact.png` (17 each), `gas.png`,
  `gas_top.png`, `scan.png`, `tip_glow.png`, each with its `.json`, all from `tools/generate-arcana-fx.py` (noise
  fields from `tools/arcana-fx-src/`). Replace a strip with drawn frames and take it out of the generator's tables.
  Keep: equal square frames side by side, hard alpha, the JSON beside it in step with the PNG, loops that close,
  one-shots that end on an empty frame, `gas` seamless in x, y and time
  and in grays, `gas_top` seamless in x with the gas tile's bottom row, `tip_glow` in grays. `mirror_body` keeps its
  glass open (a pane cast close fills the view), and every strip keeps a dark edge so it reads against a bright sky.

Paths are under `OpenGLTest/assets/textures/ui/`. The quest book's are made by `tools/generate-quest-node-textures.py` and the
map's by their own generators named below: replace the PNGs and remove that generator in the same change, or a re-run puts
the placeholders back (`--check` compares).

- [ ] **Volcano map icon** — `map/volcano.png` (32x32, a basalt cone with a glowing crater, a lava run and a smoke
  plume, 12 colors) from `tools/generate-volcano-map-art.py`, the pin a volcano map marks. Drawn at half size on the
  minimap, so keep it bold and unlike the gray tower; then delete the generator (with the item sprite above).

- [ ] **Pyramid map icon** — `map/pyramid.png` (32x32, a stepped pyramid, lit left face and shaded right, a dark
  doorway) from `tools/generate-pyramid-map-icon.py`, the mark a found pyramid, or one marked with a pyramid map, leaves on the map. Drawn at half size,
  so keep it bold and unlike the tower and the volcano; then delete the generator.

- [ ] **Lost Garden map art** — `map/lost_garden.png` (32x32, a grassy hill with a leafed doorway) and the item sprite
  `items/lost_garden_map.png` (the tower map's parchment, read from `tower_map.png`, the same hill and the red X), both from
  `tools/generate-lost-garden-map-art.py`. The pin is drawn at half size, so keep it bold; then delete the generator.

- [ ] **Tamed animal map icon** — `map/tamed.png` (32x32, a rose paw print, 5 colors) from
  `tools/generate-tamed-map-icon.py`. Drawn at half size, so keep it bold; then delete the generator.
- [ ] **Waypoint, death and spawn icons** — `map/waypoint.png` (32x32, a map pin in five grays, tinted with the waypoint's
  color, so keep it gray), `map/death.png` (a red skull) and `map/spawn.png` (a house with a light-blue roof, the compass's
  mark of the world spawn), drawn from 16 to 24 pixels; from `tools/generate-waypoint-icons.py`.
- [ ] **Icon button glyphs** — `icons/pencil.png` (rename), `icons/cross.png` (delete) and `icons/share.png` (share in the
  chat), 32x32, flat white since the UI tints them; from the same `tools/generate-waypoint-icons.py`.
- [ ] **Quest book nodes** — `quest_node_circle.png` (a non-root quest's frame) and `quest_node_hex.png` (a root's, a
  pointy-top hexagon), 64x64: a dark fill inside a light rim, near gray, since `QuestBookRenderer` tints them by state
  (open, complete, hovered, the gold selection ring). Keep the item icon's room in the middle (about the inner 60%).
- [ ] **Quest check badge** — `quest_check.png`, 64x64, a green disc with a white check, drawn untinted at the top-right
  of a complete quest's node.
- [ ] **Pyramid darts** — the dart trap's darts fly as `flint_arrow` (`PyramidTraps.DartItemId`). Wanted: a short
  bronze-tipped dart; add it as an item and repoint that id.
- [ ] **The pharaoh's fight** — `items/cursed_orb.png` with its glow mask `items_emissive/cursed_orb.png` (32x32: a violet orb,
  one ring, a curl of curse green) and the particle strips `particles/sand_puff.png` (32 px frames), `sand_streak.png` (64),
  `sun_mote.png` (16: dot, plus, ring), `sun_flare.png` (64) and `curse_wisp.png` (16), from
  `tools/generate-pharaoh-fight-sprites.py`. A replacement keeps the frame sizes, square frames side by side.
- [ ] **Featherfall effect icon** — `effect_featherfall.png`, 32x32, a white feather on a diagonal (5 colors), the HUD
  icon of the fall immunity a collapsing battle tower grants. Drawn by a one-off script (not kept); match the other
  `effect_*.png` icons' framing.
- [ ] **Self-cast effect icons** — fourteen 32x32 HUD icons for the lasting effects of casting a spell on yourself, drawn
  by a one-off script (not kept), 4-6 colors each on the `effect_*.png` framing: `effect_stone_skin.png` (a gray
  cracked stone fist), `effect_iron_skin.png` (a steel breastplate), `effect_weightless.png` (a boot over rising
  arrows), `effect_sinking.png` (a weight over falling arrows), `effect_anchored.png` (an anchor),
  `effect_static_charge.png` (a yellow zigzag spark), `effect_radiant.png` (a pale sun), `effect_verdant.png` (a
  green sprout), `effect_quickened.png` (an hourglass with speed lines), `effect_soaked.png` (a blue drop),
  `effect_hidden.png` (a closed eye), `effect_ice_shell.png` (a pale ice cube), `effect_spirit_bond.png` (a small
  soul wisp) and `effect_mirror_ward.png` (a silver pane).

## Sounds

Synthesized from the patches in `tools/sfx-patches/` (`make_patches.py` groups, rendered by `render.py`). Replace a
group's wavs and delete its `@group` and patch JSONs in the same change, or a re-render puts the placeholders back.
Keep the format (16-bit PCM, stereo, 44100 Hz, starting on the transient) and the level (README.md's loudness table).

- [ ] **Yeti** - `yeti_roar_1..2`, `yeti_growl_1..3`, `yeti_hit_1..3`, `yeti_death_1..2`, `yeti_swing_1..2`, `yeti_slam_1..2` and
  `frost_boulder_burst_1..3`, sfxer patches; the voice is the game's recorded dire boar pitched down. Nobody has listened to
  any sound of this and the next eleven entries, only sfxer's judge has. Weak: the slam (the judge hears a gunshot).
  Wanted: a real bear's roar.
- [ ] **Frost stalker** - `frost_stalker_snarl_1..3`, `frost_stalker_growl_1..3`, `frost_stalker_hit_1..3`, `frost_stalker_death_1..2`,
  the dire boar again, thinner. Weak: the hit (a splat to the judge). Wanted: a recorded lynx or puma.
- [ ] **Frost wisp** - `frost_wisp_hum` (a loop), `frost_wisp_cast_1..3`, `frost_wisp_hit_1..3`, `frost_wisp_death_1..2`, sfxer patches.
- [ ] **Vulture** - `vulture_croak_1..3`, `vulture_screech_1..2`, `vulture_hit_1..3`, `vulture_death_1..2`, the recorded crow
  re-pitched. Wanted: a real vulture's hiss and grunt.
- [ ] **Giant scarab** - `scarab_click_1..3`, `scarab_brace_1..2`, `scarab_snap_1..2`, `scarab_hit_1..4`, `scarab_death_1..2`, cut from the
  game's wood, rock and bone clips. Weak: all of them; the judge hears a wet splat (its other model a crack). Wanted:
  a hard shell knocked and cracked, and beetle legs ticking.
- [ ] **Galeraptor** - `raptor_screech_1..3`, `raptor_gust_1..2`, `raptor_feathers_1..3`, `raptor_hit_1..3`, `raptor_death_1..2` and
  `boulder_burst_1..3` (shared with the pyramid's boulder); the voice is the recorded crow. Weak: the feathers (a laser or a splat). Wanted: a real eagle.
- [ ] **Mummy** - `mummy_groan_1..3`, `mummy_swing_1..3`, `mummy_rise_1..2`, `mummy_hit_1..3`, `mummy_death_1..2`, the dire boar drawn
  out, with dust and bone. Weak: the swing and the hit (a splat). Wanted: a dry human groan.
- [ ] **Sky jellyfish** - `jelly_pulse_1..3`, `jelly_hit_1..3`, `jelly_death_1..2`, sfxer patches
  (the death from the game's squish clips).
- [ ] **Grappling hook** - `grapple_throw_1..2`, `grapple_bite_1..3`, `grapple_reel` (a loop), `rope_creak_1..3`, sfxer patches. Weak:
  the bite (a beep), the reel (rain or a drum) and two of the creaks (a drum). Wanted: a real winch and a rope under load.
- [ ] **Crates** - `crate_pry_1..3` (breaking one) and `crate_lid_1..2` (its lid knocked), sfxer patches. Weak: the lid (a drum).
  Wanted: a nailed crate levered open.
- [ ] **The pyramid's traps** - `trap_click_1..2`, `trap_dart_1..3`, `trap_plate_1..2`, `trap_spikes_1..3`, `trap_crumble_1..2`,
  `trap_floor_fall_1..2`, `trap_sand_1..2`, `trap_boulder_loose`, `trap_boulder_roll_1..3`, sfxer patches. Weak: the click (a buzzer)
  and one of the sands (a drum). The plate and the spikes were redone without anything that rings; nobody has listened to them yet.
- [ ] **Fire and electric machines** - `fire_crackle` (a loop), `fire_collapse_1..3`, `dynamo_hum`, `motor_hum` and `electric_furnace_hum`
  (loops), sfxer patches. Weak: the third collapse (a laser) and the dynamo (a car engine).
- [ ] **Lost Garden gates and keys** - `garden_unlock`, `garden_bloom`, `garden_vines`, `garden_rattle`, `garden_rustle`,
  `garden_chord` and `garden_key`, sfxer patches. The weak ones are the metal: the judge still hears a drum in the shaken
  gate and the turning lock. Wanted: a real old lock and a rattled wooden gate.
- [ ] **Shut chest's rattle** - `chest_locked` (a chest that stays shut, shaken by a hand), two sfxer patches nobody has
  listened to or judged yet. Wanted: a recorded wooden chest shaken against its hasp.
- [ ] **Magma Elemental** - its fight borrows `explosion` (roar, smash), `hit_rock` (slam, crush, a
  boulder landing), `swoosh` (sweep), `quench` (eruption, bomb, the lava closing over it) and `splash` (surfacing, each melt of its death). Wanted: a roar, a heavy
  molten fist impact, a lava surge rush, an eruption burst, a bomb splat, a melt/surface gurgle and, for its melting death, a long thick hiss and glug (about 4 s) in place of the borrowed splashes.
- [ ] **Leaf glider** - `glider_open`, `glider_fold` and the wind past it (`ambience/glide_wind.wav`, a seamless loop) are
  sfxer patches. Wanted: a recorded rush of wind.
- [ ] **Garden bosses** - `old_bloom_hit`, `old_bloom_death`, `bloom_cry`, `bloom_peel`, `bloom_shrug`, `antlered_one_hit`,
  `antlered_one_death`, `antlered_roar` and `root_burst` are synthesized. The voices are the weak part: sfxer's judge still
  hears a whir or a zap in the cry and the roar. Wanted: a real stag's roar pitched down, and a creaking, breathy moan.
  Their blows (`garden_slam`, `garden_fall`, `vine_lash`, `antler_sweep`, `antler_ram`, `antlered_leap`, `heart_burst`) are
  patches too. Their ends borrow `heart_burst` and `sand_dissolve` (the Bloom), and `ent_rustle`, `garden_rustle`,
  `garden_bloom` and `garden_chord` (the stag). Wanted: a long dry sigh for the dust, and a soft rise for the spirit.
- [ ] **The pharaoh's rise** - `pyramid_slab` (the slab grinding), `pyramid_slab_land`, `pharaoh_stir` (its eyes catching) and
  `pharaoh_rise`, sfxer patches. The judge hears an explosion in the slab's two and a magic spell in the pharaoh's.
  Wanted: a recorded heavy stone drag and thud, and a dry, breathy groan.
- [ ] **The pharaoh's fight** - `khopesh_sweep`, `khopesh_throw`, `sand_dissolve`, `sand_form`, `crook_cast`, `curse_cast`,
  `obelisk_rise`, `sun_beam`, `scarab_swarm`, `sand_storm`, `sun_charge`, `sun_flare`, `sand_ward`, `mask_crack` and
  `pharaoh_scream`, sfxer patches nobody has listened to yet. The judge hears a magic spell in most and a laser in part of the
  curse. Wanted: a dry human scream, a recorded sandstorm and the skitter of many small legs.
- [ ] **Locust swarm** - `locust_buzz_1..2`, sfxer patches nobody has listened to yet; the judge hears a fly and a mosquito.
  Wanted: a recorded small swarm, about 1.4 s, that overlaps itself without a seam.
- [ ] **Boss music** - `OpenGLTest/assets/sfx/music/` `old_bloom`, `antlered_one`, `skeleton_king`, `pharaoh`,
  `magma_elemental` and `sandworm` (.mp3): scores written in code (`tools/sfx-patches/scores/`) for recorded CC0 instruments.
  Nobody has listened to them: they were checked by measurement and sfxer's `judge` alone. Wanted: a composer's ear on
  the tunes and the balance, and real players, above all for the solo viola (a violin played low), the pharaoh's cor
  anglais (an oboe played low) and qanun (a dan tranh), and the brass's slurs. To replace one, put `<track>.mp3` there, running on at
  least a second past its loop, and its loop's length in `tracks.json`, and delete its score and patch.
- [ ] **Lost Garden room mobs** - `statue_swing`, `statue_hit`, `statue_death`, `thornling_swipe`, `thornling_hit`,
  `thornling_death`, `spitter_hit`, `spitter_death`, `boar_gore`, `boar_crash`, `moss_boar_hit`, `moss_boar_death` and
  `spore_hit`, sfxer patches (the boar's voice is the dire boar's recording, slowed). The judge hears a drum or a shot in the
  statue's hits and a crow in the thornling's. Wanted: recorded stone knocks and a small dry shriek.
- [ ] **Lost Garden puzzles** - `garden_note_<color>` (six, a pentatonic scale), `garden_flowers_close` (a sad falling chord,
  also for wrong dials), `garden_dial_turn`, `garden_pull_stone`, `garden_puzzle_solved`, `garden_scratching`,
  `garden_channel_turn`, `garden_channel_flow`, `garden_tile_light` and `garden_tile_fall`, sfxer patches. Wanted: real
  stone dragging and water let into a channel.
- [ ] **Lost Garden waterfall** - `garden_petrified_crack` (stone cracking, also the pedestal's), `garden_petrified_restored`
  (the stone falls off, a bright chord) and `garden_falls_murmur` (a murmur played over itself every three seconds), sfxer
  patches. Wanted: a recorded waterfall.
- [ ] **Battle tower's end** - `altar_charge` (the altar gathering light), `altar_beam` (the beam's strike and hum),
  `dome_fade` (the forcefield's shimmer dying away) and `tower_rumble_1..3` (the tower trembling before it falls), sfxer
  patches never listened to, only judged by sfxer. Wanted: a layered energy charge, a deep, recorded-sounding discharge and
  recorded stone groaning under weight.
- [ ] **Codex Arcana** - the book borrows `ui_open`/`ui_close` for its menu, the pickup sound for a newly studied thing and
  the quest-complete sound for a learned aspect. Wanted: a quill scratch loop while the ink draws, a paper page turn, a
  soft chime for a learned aspect and a leathery thump for opening and closing the book.
- [ ] **Arcana works** - the alembic borrows the item insert sounds and `swoosh` for a stir. Wanted: a bubbling simmer loop while an alembic smelts, a glassy swirl
  for the stir and a soft hiss as a gas pipe moves gas. The orb table's own (`orb_infuse`, `orb_bubble_*`, `orb_full`,
  `orb_pop_*`) are synthesized placeholders from `tools/sfx-patches`, not listened to yet.
- [ ] **Oil** - the oil bucket borrows every bucket's fill and pour sounds, and a body going into oil is silent
  (splashes are water's alone). Wanted: a thick glug for the scoop and pour, a heavy, muffled plunge in and out of
  oil, and a slow sticky bubble pop for surfacing out of it.
- [ ] **Whips** - `whip_creak_1..2`, `whip_swish_1..2`, `whip_crack_1..3` and `whip_hit_1..3`, sfxer patches
  (`tools/sfx-patches/make_patches.py`) judged only by sfxer, never listened to: it hears the crack as half a hand clap and
  the hit as a punch. Wanted: a recorded bullwhip crack and a leather creak.
- [ ] **Guard blocks** - `OpenGLTest/assets/sfx/shield_block_1..3.wav` (a wooden shield's dull knock, ~140 ms),
  `shield_block_metal_1..3.wav` (a metal shield's short clang, ~550 ms) and `blade_parry_1..3.wav` (a sword's ringing
  scrape, ~650 ms), named by the items' `guard.sound`. Never listened to: judged only by sfxer's `judge`.

## Particles

- [ ] **Footprint** - `OpenGLTest/assets/textures/particles/footprint.png`, 16x16, a placeholder boot print (white shape
  on transparent, toe at the top, drawn left-footed and mirrored for the right); `FootprintRenderer` tints it dark.

## Spare sprites

Finished sprites the user set aside for something later, in `tools/spare-sprites/` (nothing loads them there):

- `goggles.png` (32x32, with `goggles_emissive.png`, its glow mask): black goggles with two round green lenses, first drawn for the
  night vision visor. Not the diving goggles' icon, `OpenGLTest/assets/textures/items/goggles.png`.
