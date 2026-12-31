# TODO: gameplay roadmap

> Guide: plans/README.md

## Status

Gameplay and content only: performance is in `PERF.md`, tree residue in `TREES.md`, and
architecture, content schema and threading rules in `AGENTS.md`. Last updated 2026-12-31.
**Current priority:** the Act I survival floor (persistence, metal tiers, forge, armor) and the
first dungeon slice have shipped; next is one slice per remaining arc along the one shared road.
No food/hunger system is planned. Worldgen work (`BIOMEGEN.md` phase E is parked) happens only
where gameplay needs it. The engine is far ahead of the content; the next wins are content and
progression, not systems.

## In progress

Nothing.

## Open

### 1. Progression

#### Act I — the shared primitive-tech spine

- [ ] **`P-9` · Character progression (shared RPG spine)** — P2, L.
  XP from gathering/crafting/killing; perks that feed both Arc A and Arc B (`P-15`).
- [ ] **`P-30` · Universal mining tool (power glove / drill)** — P3, S–M.
  A tool that passes every block's `tools` gate no matter its kind (a powered glove or drill),
  built on the tool-tag gating. Also an Arc B -> Arc A crossover (`P-53`).

#### Survival basics

- [ ] **`P-12` · Farming** — P2, M.
  Tilling with a hoe, farmland moisture, wheat, barley and cotton with growth stages, seeds and wild crops shipped
  (`content-blocks-items.md` "Farming"), and the grain bakes into bread: quern, water, campfire or kiln
  (`content-blocks-items.md` "Bread"). Open: wheat and barley are the same crop twice (one flour, and both feed animals;
  barley needs a use
  of its own, such as a brew) and a dedicated bread oven if the campfire and kiln feel wrong for it.
  Cross-links `P-38`, `P-45`.
- [ ] **`P-29` · Death-mitigation gear** — P2, M.
  Counter a death-drop rule (a death currently drops nothing): a **backpack** that expands inventory and drops as one
  item on death; **binding** enchantments that keep an enchanted item through death. Ties into
  `P-18`.
- [ ] **`P-38` · Animal husbandry & butchering** — P2, L.
  Taming, milking, meat, leather and cloud wool shipped (`entities.md` "Taming and mounts"). Open: breeding
  farm animals (`F-2`).
- [ ] **`P-39` · Leatherworking & clothing** — P2, M.
  Hides, the barrel (tannin), the leather table and leather armor (the first defense layer before metal) shipped
  (`recipes-and-metalworks.md`). Open: warm cloth clothing woven from `fabric` (the climate's cold and the items' `warmth`
  are there; leather and
  fur already give it).
- [ ] **`P-45` · Food spoilage & preservation** — P3, M. *(taste call; can be dropped)*
  Salting and drying shipped (the drying rack). Open: food that spoils, smoking and an ice box. Vintage Story
  depth; only worth it if survival is meant to be a long act.
- [ ] **`P-46` · Research / tech-tree unlock** — P2, L.
  Factorio-style unlock progression: some recipes are discovered rather than free. Shared spine —
  an RPG can find schematics in dungeons (`P-55`) where an automation player researches them.

#### Arc A — magicraft adventure RPG

- [ ] **`P-14` · Magic system core** — P2, L. **Tracked in `MAGIC.md` (`MG-*`).**
  Mana, staffs, status effects, the Codex Arcana and the spell circle shipped (`docs/agents/arcana.md`).
  Open: `MAGIC.md`'s later items, including removing what is left of the rune parts.
- [ ] **`P-15` · Skill tree / character build** — P2, L.
  Spend XP (`P-9`) across branches; informs both combat and non-combat perks. Needs `U-12`.
- [ ] **`P-18` · Enchanting / item magic** — P3, L.
  Spell effects bound to gear; a crafting-station cousin of the magic system. Cross-links `P-29`,
  `P-48`.

#### Arc B — expert automation

- [ ] **`P-20` · Logistics: belts / pipes / carts** — P2, L.
  Move items and fluids between machines. Machines pull from and push to the chests against them by per-side roles, item
  pipes carry items between them, fluid pipes carry fluid sources to outlets and barrels, and the wrench sets each side (recipes-and-metalworks.md "Machine side roles", "Item
  pipes and the wrench", "Fluid pipes"); item pipes feed and empty every station with an inventory through its named
  ports. Minecarts and chest carts shipped (`railway.md`). Left: belts, and loading a stopped chest cart from pipes.
- [ ] **`P-21` · Machine chains & processing** — P2, L.
  The sawmill (steel tier, a forged steel saw blade) and mechanical
  bellows shipped (recipes-and-metalworks.md "Powered machines"); the sawmill works every saw recipe by the recipe its
  wrench picked; the ore washer turns crushed ore into washed ore and a trace metal's flecks (a two-step chain with a
  byproduct); the stamp mill is the powered crusher, an iron-tier multiblock (the quern turns by a shaft's end against it), and the trip hammer lands an anvil's hits by
  itself, and the assembler crafts a picked workbench recipe out of the chests feeding it. Left: a
  powered smeltery (pipes feed the smeltery already; a machine that lights and runs it is left), and longer chains
  whose byproducts feed the next machine.
- [ ] **`P-59` · Bloomery automation** — P3, M.
  The mechanical bellows shipped with `P-21`, and item pipes feed its ore and fuel ports and take its blooms out
  (`P-20`). Left: lighting a smelt without a hand, so one can run unattended end to end.
- [ ] **`P-22` · Electronics / logic (redstone-ish)** — P2, L.
  Scheduled-tick logic on top of the `FluidManager` pattern: sensors, gates, moving collision
  (pistons).
- [ ] **`P-23` · Late game: chemistry -> reactors -> fusion** — P3, XL.
  Tiered energy and processing; fusion as the automation endgame. Depends on `P-31`–`P-35`.
- [ ] **`P-31` · Storage & logistics network** — P2, L.
  Chests, barrels and item pipes shipped. Open: mass storage and a routed inventory network; the substrate that
  makes automation legible.
- [ ] **`P-32` · Chemistry & materials** — P3, L.
  Acids, plastics, composites; byproduct chains (`P-21`) that feed tools, armor and machines.
- [ ] **`P-33` · Oil & refining** — P3, L.
  Pumped/refined fuel as the bridge from steam to electric; lights, plastics, lubricant. Oil pools already lie in
  the desert and an `oil_bucket` scoops them; `recipes/plastic_bar_from_oil.json` (oil bucket + coal -> 4 plastic bars
  at the workbench, the bucket back) is **temporary**: replace it with the refinery's plastic and delete it. Burning
  oil would need a `flammable`/burning-fluid rule in `FireRules` and `BlockFires` (a fire that spreads along a fluid
  surface and consumes it), a sim-side way to light a fluid cell, smoke and glow for burning oil, and the wire's
  fire mirror to carry it.
- [ ] **`P-34` · Electronics & circuits** — P3, L.
  Circuit-board tier sitting above `P-22` and the low-voltage machines (`docs/agents/electricity.md`); gates control systems
  and later machines.
- [ ] **`P-35` · Robotics & drones** — P3, XL.
  Mobile automation: drones for mining/farming/defense, and golem-style workers (`P-54`).
- [ ] **`P-36` · Space, stations & other worlds** — P3, XL.
  On top of `P-27`: launch vehicles, orbital stations, planetfall, per-planet resource sets.
  The automation endgame's destination.
- [ ] **`P-37` · Terraforming & off-world bases** — P3, XL.
  Shape a hostile world into a habitable one; combines `P-36` and worldgen control.

#### Cross-pollination — the hybrid spine

The section that makes the game *this* game rather than "Minecraft plus mods." Every entry here
follows the shared-road contract below: adventure and automation are one progression and may gate
each other, so an entry may be mandatory for every player.

- [ ] **`P-47` · Shared exotic resource** — P2, M.
  One rare crystal/reagent that is both a spell reagent and a reactor/machine component (and a
  potion base). The single most important cross-link; gate it behind `P-52` (no manual fallback
  needed since the shared-road contract).
- [ ] **`P-48` · Enchanting via automation** — P3, M.
  A machine-run imbuing/enchanting station that mass-produces the blanks a mage hand-makes
  slowly (`P-18`), so a factory player can gear an RPG character faster.
- [ ] **`P-49` · Mana as power** — P3, L.
  Arcane generators convert mana/reagents into rotation or electricity, and machines back-feed
  spell charging. The deepest magic <-> tech fusion.
- [ ] **`P-50` · Magical logistics** — P3, L.
  Portals, teleport belts and rune-routed item flow as a late alternative to `P-20` belts (waystones already
  cover fast travel).
- [ ] **`P-51` · Automation of RPG consumables** — P3, M.
  Production lines for potions, ammo, food and gear, so a factory trivializes the RPG's supply grind — the intended
  "dabbling helps" payoff. The assembler already makes workbench gear, and the quern, kiln and pipes cover parts of bread.
  Open: arrows, bandages and mana draughts (station-less recipes the assembler does not take) and the steps still done by
  hand (wetting dough, the kettle hearth's teas and cordials).
- [ ] **`P-52` · Dungeons as gated resource nodes** — P2, M.
  The station parts that gate bronze, iron and steel shipped. Open: the same for later tiers, such as a reactor
  catalyst or a blueprint (`P-55`) that drops **only** in POIs.
- [ ] **`P-53` · Tech-enhanced adventuring** — P3, M.
  Mining drill (`P-30`), jetpack/flight assist, powered armor. The
  automation player's answer to a dungeon.
- [ ] **`P-54` · RPG-enhanced tech** — P3, L.
  Enchanted machines, summoned helpers, golem/drone labor (`P-35`), wards that protect a base.
  The magic player's answer to a factory.
- [ ] **`P-55` · Blueprint / schematic economy** — P3, M.
  Tech trees learned by research (`P-46`) or found as dungeon schematics; the portable
  knowledge that ties exploration to construction.

#### Exploration & world content

- [ ] **`P-24` · Biomes** — P1, M.
  Grass, leaves and spruce leaves are already climate-tinted through the `biomeTint` block field.
  Open: flowers and water can opt into `biomeTint`'s `tile` form.
  Terrain relief (highlands, ranges, massifs, lone peaks) is in `BIOMEGEN.md` §6.
- [ ] **`P-27` · Second dimension + portals** — P3, XL.
  Separate seed/noise sets on the same chunk pipeline. Base for `P-36`.
- [ ] **`P-64` · Realm depth (hell and sky)** — P3, L.
  The layers shipped (`docs/agents/layers-and-structures.md`); ideas left, to discuss before building: a hell fortress
  (`PLACES.md` `PL-8`), low gravity and void hazards aloft, natural passages between the realms, a bottom to hell or deeper
  themes.
- [ ] **`P-28` · Caves as destinations** — P2, M.
  The cave biomes landed (`docs/agents/biomes.md` "Cave biomes"): larger caverns, frozen and desert echo
  caves, crystal, fungal and magma-touched sub-biomes with their own atmosphere, exclusive ores
  (amethyst, jade, cinnabar), cave mobs and biome loot. Still open: **hazard zones** (gas pockets,
  unstable ceilings, flooding passages).
- [ ] **`P-61` · Beach crabs, the rest** — P3, S.
  The crab ships (`Entities/Wildlife/Crab.cs`): a neutral beach mob that spawns on shore sand beside water, raises its
  claws when hurt, scuttles after its attacker on its forward `walk` and pinches; it drops a claw a campfire cooks.
  Still open: the sideways `scuttle` (the body turned a quarter off its heading, the clip played backwards to go left),
  ambient sounds, a `sleep` clip, burrowing into sand.
  *Hook:* `Crab`, `WildlifeConfig.Crab*`.
- [ ] **`P-63` · Giant centipede, the physical body** — P3, L.
  The centipede ships (`Entities/Wildlife/Centipede.cs`): a jungle hunter that runs a player down and bites with
  venom, spawned by the jungle's wildlife rule. Its head is the one simulated body and crawls every surface like the
  spiders (`CrawlDrive`); the body is a chain that trails the head's path (`CentipedeSpine`), so it turns and climbs
  segment by segment, and a blow lands on any segment.
  Still open: the segments as collision bodies (they pass through blocks the head went round), inverse kinematics
  for twenty legs (`LegIk.Solve` and the hold probing of `CrawlerLegs`, generalized from four legs a side on one
  body to one pair per segment, in the segment's space), the metachronal stepping order the `walk` clip shows, and
  the chain on the wire (a mirror rebuilds it from the head it is sent). Also open: a rearing threat clip and length variants (the segments
  are identical).
  *Hook:* `Entities/Crawlers/` (`CrawlerRig`, `CrawlerLegs`, `LegIk`), the sandworm's chain (`plans/SANDWORM.md`).
- [ ] **`P-56` · Ocean & island content** — P3, M.
  Deep-sea POIs, to make the ocean a destination rather than a border (islands, reefs and beached shipwrecks
  shipped). Ties `F-19`.
- [ ] **`P-57` · World events** — P2, M.
  Blood moons, raids, meteors, wandering bosses, seasonal changes; gives the
  base a reason to be defended (`P-54`).
- [ ] **`P-58` · Landmarks & navigation** — P3, S–M.
  Rare named landmarks and obelisks as exploration goals (waypoints and the dungeon maps shipped).

### 2. Fun

- [ ] **`F-2` · Mobs — friendly / neutral (farm animals)** — P2, L.
  Ground sheep and chickens, breeding, leads (cows, buffaloes, goats, ostriches and the sky's cloud sheep shipped
  with their drops). Needs `P-38`.
- [ ] **`F-3` · Mobs — hostiles (night / caves)** — P2, XL.
  A large hostile roster shipped (`docs/agents/entities.md`, `realm-mobs.md`). Still open: **voxel pathing** for
  walkers (they go straight at the player and only route round harm such as lava and drops; crawlers already path),
  and spawners (`M-17`).
- [ ] **`F-8` · Sandbox toys — bounce, launch pads, fans** — P3, M.
  The slime block bounces a landing body (`bounce`). Open: launch pads and fans.
- [ ] **`F-10` · Boats** — P3, L.
  A boat: moving collision on water and passenger handling (minecarts shipped, `docs/agents/railway.md`).
- [ ] **`F-11` · Ambience moments** — P2, S.
  Wind and cave drips (the day and night ambience and animal calls shipped); ties into `M-2`.
- [ ] **`F-12` · Mounts** — P3, L.
  Camels, dragonflies, triceratops, ostriches and sky mantas ride, with stamina ("Taming and mounts" in
  `entities.md`). Still open: horses and mount armor.
- [ ] **`F-13` · Taming & companions** — P3, M.
  Taming by feeding (a `tame` block), ownership, stay/follow and saddles landed ("Taming and mounts" in
  `entities.md`). Still open: companions that fight for their owner, breeding; a non-tech combat support for Arc A.
- [ ] **`F-14` · Villages & NPC traders** — P2, L.
  Generated villages with static NPCs and barter/shops; the RPG's social layer and an item sink.
- [ ] **`F-15` · Factions & reputation** — P3, L.
  Standing with groups that gates quests, prices and safe zones; fed by `F-14`, `F-16`.
- [ ] **`F-16` · Quests / bounty board** — P2, L.
  Radiant quests and a bounty board (fetch, hunt, clear a dungeon) as session direction, on top of the
  data-driven quest graphs and the [P] quest book (see "Quests (U-15)" in `docs/agents/player-systems.md`).
- [ ] **`F-17` · Music & instruments** — P3, S–M.
  Playable instruments, biome/day-night music layers, jukebox-style discs.
- [ ] **`F-18` · Village raids & defense** — P3, L.
  Hostile waves against player bases/villages; gives `P-54` wards and `F-3` a purpose.
- [ ] **`F-19` · Ocean life & hazards** — P3, M.
  The sea's animals are wired (`docs/agents/entities.md` "Sea life": cod, salmon, tuna, shark, jellyfish: swimming,
  schools, spawn, loot, wire kinds). Still to build: currents, and sea hazards, a boat to
  meet them from (pairs `P-56`), the jellyfish drawing translucent, and uses for a caught fish beyond cooking and
  eating (the fishing rod shipped).

### 3. UI

- [ ] **`U-8` · Key rebinding + controller** — P2, M.
- [ ] **`U-26` · Keep a client's map per server** — P3, S–M. A singleplayer world saves its explored map in `map.bin`
  (`MapSaveCodec`); a multiplayer client's map lasts only the session. Keep it in a local cache keyed by the server
  (address, plus something that changes when the server's world is replaced, such as a world id the hello carries).
- [ ] **`U-11` · Help screen** — P2, S.
  Key list plus a short "how to survive your first night".
- [ ] **`U-12` · Skill / perk tree UI** — P3, L. For `P-15`/`P-9`.
- [ ] **`U-13` · Spell wheel / magic hotbar** — P3, M. For `P-14`; the selection options live in `MAGIC.md` `MG-15`.
- [ ] **`U-14` · Tech / research tree UI** — P3, L. For `P-46`, Factorio-style.
- [ ] **`U-18` · Storage network UI** — P3, M. For `P-31`'s routed network (the chest screen, quick stack and chest
  search shipped).
- [ ] **`U-19` · Dedicated station UIs** — P3, M. Furnace and kiln, and enchanting (`P-18`); the anvil, smeltery
  metal list and powered machine screens shipped.
- [ ] **`U-20` · Accessibility options** — P2, M.
  The GUI scale and the field of view are settings now. Open: color-blind palettes, subtitles, motion toggles,
  difficulty assists.
- [ ] **`U-21` · Crafting grid (optional)** — P3, M.
  Decide whether a shaped grid is ever wanted; the current system is deliberately shapeless.
  Parked, not planned — revisit only if content demands it.
- [ ] **`U-23` · `/locate` ruins and waystones** — P3, S–M.
  `/locate` finds battle towers, volcanoes, spider dens, the underground jungle, outposts and basalt ruins (`StructureLocator.TryFind*`); the other ruins and the waystones are missing. *Hook:* a nearest-site
  search per kind over `RuinPlacement.TryRollRuin` plus each realm's site rule and
  `WaystonePlacement.TryFind*`. Their site verdicts are not cached and ruin cells are 128 blocks, so
  the ring scan needs a wider cap and the tower's sorted-by-roll-distance order. Hell needs a layer
  and the sky is island-based, and the landing must avoid the paired ruin and waystone footprints.
- [ ] **`U-27` · Film the UI pages the gallery misses** — P3, S.
  The UI polish batch (bevel widgets, body font, overflow rule) was filmed through `visual-examples/ui-gallery.json`
  and the inventory, station and quest scenarios, but a few pages were never seen on screen: the group card (needs a
  connected server), the Tab player list (a server session), the pickup feed, a quest requirement long enough to wrap
  in the tracker, and the chest card in the side panel's place (blocked by `U-28`). *Hook:* `ui-gallery.json` plus a
  scenario op that fakes a group state and a player list, `give` for pickups, and a quest with a long requirement line.
- [ ] **`U-28` · Fix the chests scenario** — P2, S.
  `visual-examples/chests.json` stops at step 26 (`chestrow`): "Chest row 1 is not listed (0 rows)" — the ruin chest it
  opens lists nothing. Already failing before the UI batch (checked on 8170a1b0), and still failing on 2026-12-31. *Hook:*
  `ScenarioUi.PickChestRow`,
  the ruin chest's loot roll for that cell, or the scenario's coordinates.

### 4. Visual & particles

- [ ] **`V-7` · Sunrise/sunset color grading** — P2, M.
- [ ] **`V-8` · Post-processing: heal flash** — P2, S.
  Bloom (`rendering.md` "Bloom and the glow buffer"), the path-aware underwater fog and the damage flash with its
  chromatic fringe shipped. Open: a heal flash.
- [ ] **`V-13` · Machine & station animation** — P3, M.
  The power blocks' moving parts shipped (`animation.md` "Machine motion"), and a lit boiler smokes from its flue. Open:
  belts, steam particles on the boiler and steam engine, and running lights; for `P-20`–`P-22`.
- [ ] **`V-14` · Held-weapon models** — P3, M.
  Worn armor shipped (`INVENTORY.md` `I-3` keeps its residue). Open: held-weapon meshes; swords, axes and the other
  blades are still flat sprites (the javelin, arrows, fishing rod, whips, staffs and books have held models).
- [ ] **`V-16` · Weather depth** — P3, M. The dynamic weather has landed (`rendering.md` "Weather": the seeded
  cycle, `/weather`, rain/snow/dust, overcast and storm skies, gray clouds, mist, lightning flashes, the rain loop).
  Still open: visible lightning bolts, a wet-surface look, and the wind and thunder sounds (a thunder clap a moment
  after each `Lightning.Flash`).
- [ ] **`V-18` · Block & environment detail pass** — P3, M.
  Connected textures, more material atlas entries, flickering variants of the emissive textures (`rendering.md`
  "Emissive textures").
- [ ] **`V-19` · Item drop presentation & quality tiers** — P3, M.
  The quality tier shipped as item rarity (`Rarities`, rarity chrome on rows and tooltips, `rendering.md` "Rarity
  chrome"). Open: a faint glow or pulse on a dropped item of a rarer tier.

### 5. Misc / foundations

- [ ] **`M-2` · Gameplay SFX** — P1, M.
  Blocks (hit, place, break by material), mobs (hit and death by family, `hitSfx`/`deathSfx`), the player (hurt,
  death), item uses, explosions, doors, stations, waystones, splashes and the interface all sound, synthesized from
  `tools/sfx-patches/`. Still open: **ambient mob voices** for the mobs without one (the scorchback's roll rumble, lunge
  impact and bask
  bellow, the fire salamander's hiss, the fire wisp's crackle, the firebolt's cast and impact, the sea jellyfish's sting;
  through `WildlifeCallSet` or an entity file's `voice`), **fishing** (cast, bite, reel), a **felled tree's** crash,
  **status effects** (gained, ticking, worn off), the shaft-driven **power machines'** running loops (`WorldSounds.Hold`,
  as the electric ones), a lit **campfire's** crackle, **lava** sizzle and a **respawn** cue. The **clay pot and urn** (the cave
  breakables) knock with `hit_rock` until a pottery shatter group exists (a clip set and `"sfx"` on
  `blocks/furniture/clay_pot.json`/`clay_urn.json`). Note: audio decodes with NAudio.Core + NLayer and plays through
  Silk.NET.OpenAL (`AudioOutput`).
- [ ] **`M-25` · Mining sound pitch by hardness** — P3, S. *(reconsider before doing)*
  Pitch the block-hit sound a little lower on harder blocks so stone sounds heavier than dirt;
  one multiplier in `SfxManager`. Open question: whether per-hardness pitch beats authoring
  distinct hit groups (`sfx` on the block JSON), and how it interacts with random variants.
- [ ] **`M-26` · Footstep sounds by surface** — P2, S.
  Shipped: every footfall of the player and of walking mobs plays the `stepSfx` group of the block underfoot
  (`Footsteps`, `FootstepSfx`), silent while sneaking, flying or swimming; `step_grass`, `step_sand`, `step_gravel` and
  `step_snow` have clips (the `hit_*` clips pitched down, low-passed and cut short, so the rest can be made the same way).
  **Needed from you:** step clips in `assets/sfx/` for the groups with none: `step_dirt` (also mud), `step_stone` (stone,
  cobblestone, sandstone, ores, bricks), `step_wood` (logs, planks), `step_leaves` and `step_glass` (glass, panes, ice);
  then set `stepSfx` on those blocks (a block without one is silent). Named `<group>_<n>.wav`, 2-4 variants, 16-bit PCM,
  stereo, 44100 Hz, about 0.1-0.3 s and starting on the transient (`SfxManager` skips any other format).
- [ ] **`M-3` · Keep content JSON-only** — ongoing.
  New blocks/items/recipes/structures stay data, not code, per AGENTS.md. Add schema fields as
  the systems above need them (tool, station, harvest tier, food, spell, machine...).
- [ ] **`M-4` · Multiplayer hardening** — P3, L.
  The headless server, streaming, intents and prediction exist (`docs/agents/multiplayer.md` "Multiple players and
  chat"). Still open: authentication and encryption (players are keyed by name) and the known gaps listed there.
- [ ] **`M-5` · World options on new game** — P2, S.
  The seed picker landed with the create-world page; still open: **world type, difficulty, and a
  survival/creative choice** (the old main-menu/seed-entry item landed).
- [ ] **`M-6` · Per-world config + game rules** — P2, S.
  World name/seed/timestamps/format already live in `world.json`, and player settings persist.
  Still open: per-world game rules and difficulty (`M-5`, `M-18`).
- [ ] **`M-7` · Localization / text pipeline** — P3, M.
- [ ] **`M-8` · Fix: falling blocks do not slide off a single block** — P2, S. Carried from the
  old TODO.
- [ ] **`M-9` · Mod / data-pack behavior hooks** — P3, XL.
  Data packs already exist; consider a scripting/behavior hook (`M-21`).
- [ ] **`M-28` · Great-lake gaps** — P3, M.
  The great-lake tier (`BIOMEGEN.md` §6 great lakes, `WorldGen/GreatLakes.cs`) leaves three gaps: an
  elevated great lake (surface above `SeaLevel`) mirrors against the single sea-level reflection
  plane (`RenderManager.WaterPlaneY`), like an elevated pond; an elevated lake's shore (and its
  stepped ramp rivers) gets no beach sand, since `IsBeachHeight` keys on `SeaLevel`; and a hot
  spring placed on a great-lake shore or inside a river ramp overrides the stored water level there
  (`TerrainGenerator.Compute` applies hot springs after the lake carve and the ramp's bank raise),
  which the column tests skip, so a leak there would go unflagged.
- [ ] **`M-14` · Wide-trunk residue** — P3, M.
  Cutting a wide core while its shells stand strands the crown for reactive growth (undecided
  behavior: bridge the gap in `TreeGraph.FromWorld`, or fell the tree). Felling never leaves it
  floating (tested); only reactive growth is affected. Mirrored in `TREES.md`.
- [ ] **`M-15` · Structure templates / schematic system** — P2, L.
  A loadable, placeable blueprint format (jigsaw or simple offsets) that the ruins and dungeons
  (`PLACES.md`), `F-14` and `P-37` all build on. Prerequisite for all generated POIs.
  Done: the simple-offsets format (`data/structures`, `StructureRegistry`, `StructureStamper`, four quarter turns with a
  facing remap) and four ruin placements on it (`RuinPlacement`, see docs/agents/layers-and-structures.md "Structure
  templates and ruins"). Room sets also assemble by their doors (`RoomLayoutBuilder`). Left:
  ruin templates larger than 17 blocks (rooms go to 33, sky homes to 25), non-square footprints, a spawner marker
  (`M-17`), and placing templates by a command or from a scenario op.
- [ ] **`M-16` · Loot table depth** — P2, M.
  Done: nested tables (`"table"` entries, cycles refused), a seedable `LootTable.Roll(ctx, list, Random)` and
  `RollStacks`, gear entries with a rarity range, pools limited to a world-Y band (`minY`/`maxY`), and the four
  `ruin_*` realm tables (`INVENTORY.md`). Left: biome, luck and held-tool conditions, and guaranteed pools.
- [ ] **`M-17` · Spawner block / entity** — P2, M.
  A placeable spawner the dungeon and structure generators can seed; keyed by light/time and
  mob kind. Needed by the dungeons and `F-3`.
- [ ] **`M-18` · Difficulty & game rules** — P2, M.
  Peaceful/normal/hard, mob multiplier, day-night length, keep-inventory, weather toggles;
  per-world (`M-6`).
- [ ] **`M-20` · Photo mode / screenshot tools** — P3, S.
  Free camera, HUD hide (the screenshot op already supports `hideHud`), filters; helps marketing.
- [ ] **`M-21` · Scripting / behavior hook API** — P3, XL. Extends `M-9`; the real mod story.
- [ ] **`M-22` · Save migration & versioning** — P2, M.
  `world.json` carries a format version; add migration paths so old saves survive schema growth
  (critical now that `stations.json` exists).
- [ ] **`M-24` · Data-driven AI behaviors** — P3, L.
  Compose mob behaviors (goals, tasks, senses) from JSON so new hostiles need no C#; backs
  `F-3`, `F-13`, `F-14`.

## Reference

### North star

One world, three acts.

**Act I — Primitive-tech survival** (Minecraft x Vintage Story): knap flint, build a fire,
grind ore, cook food, survive weather and the dark. This is the shared foundation for both
endgames, so it is built first and built to serve both.

From that foundation the game grows two arcs that live in the same world and, since 2026-12-23,
form one road: each may gate the other (a station part found in a dungeon, a machine that makes
adventure gear), so a player climbs both together:

- **Arc A — Magicraft adventure RPG** (Skyrim-flavored): dungeons, towers, spellcraft,
  skills, boss encounters.
- **Arc B — Expert automation** (modded-Minecraft "expert" pack x Factorio): power,
  logistics, machine chains, up to fusion reactors and off-world colonies.

### The shared-road contract (design rule)

This replaces the old dual-identity contract, whose rule that neither arc gates the other and that a
pure single-arc player can always finish alone no longer holds (the user's decision, 2026-12-23).
The two arcs share a world and **progress in one opens the other** — not two games glued together.
The reference for where each step sits is the progression ladder in
`docs/agents/recipes-and-metalworks.md` ("Progression pacing"). Keep these four rules in mind
whenever adding content:

1. **Shared inputs.** Some resource must matter to both arcs (a crystal that is a spell
   reagent *and* a machine/reactor component; food that is both survival and a potion base).
2. **Cross-tools.** Each arc should build something the other wants: magic that moves/mines/
   smelts mass material, and automation that mass-produces RPG consumables (potions, ammo,
   enchanted blanks, gear).
3. **Gated destinations.** Dungeons are the place to gate an automation input (a station part,
   a reactor catalyst, a blueprint), so an adventure run feeds the next metal tier, and a machine
   build opens deeper adventure content. Shipped gates: the saddle (dungeon chests) and the King's Jaw (battle
   tower), the alloy crucible (tower treasure, the alloy furnace), the T-rex's windpipe (underground
   jungle, the bloomery), the sealed retort (pyramid, the smeltery), frostburn ore (frost lands,
   cooling gear) and magmasteel (the volcano).
4. **Crossover is expected.** A gate needs no manual fallback; it must sit where the ladder puts
   its zone, reachable with the kit that zone is made for.
