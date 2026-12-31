# Layers: hell below, sky above; structure templates

The realm layers map, structure templates, ruins and waystone satellites.

## Layers: hell below, sky above

Two realms share the one world with the overworld as vertical layers, a Nether-like hell under it and an
Aether-like sky over it: no dimensions, no portals. This is the map; each part has its own section, named
in quotes. The ideas left for later are `P-64` in `plans/TODO.md`.

- **Bands** (`WorldGenerationConfig`, their order held by `LayerBandTests`): the overworld, whose caves wear
  their "Cave biomes" (a frozen or desert echo down to a wavy line near `CaveEchoBottomY` -200, then crystal,
  fungal or the magma-touched deep under a wavy line near `CaveDeepTopY` -264), down to the
  barrier band `BarrierTopY..BarrierBottomY` (-500..-600, a gapless core `BarrierFullTopY..BarrierFullBottomY`,
  -530..-570, between patchy ramps); hell from `HellTopY` (-601) down forever in layers (`HellLayers`) 96 blocks tall at the top and 16
  taller each layer down to 192, each a cavern pocket over a 16-block hellrock slab; above the Legacy peak ceiling
  (`ReliefCeilingHeight` 148), the Dynamic terrain ceiling (186) and the drawn cloud layer (160),
  the solid cloud slab `CloudSlabBottomY..CloudSlabTopY` (198..203), which only the great ranges pierce (ceiling 286, see
  "Trailed ranges" in `biomes.md`); the cloud sea
  (`SkyConfig.SkyCloudSeaHeight`, `SkyCloudSeaThickness`: 290..301); the sky islands
  `SkyIslandBottomY..SkyIslandTopY` (320..1120: the first band to 520, then in a Dynamic world four overlapping
  storeys up to 1120, see "Sky storeys"), tuned in `SkyIslandConfig` and `SkyIslandBodyConfig`: islands of many forms and sizes at every height, and continents shattered into plates at different heights, rarer the higher up.
- **Getting there**: dig down or build up. The barrier and hell's slabs (`basalt`, `hellrock`) need the
  `iron_pickaxe` (power 3, forged from blooms smelted in the bloomery, see "The bloomery and the anvil"), see "The barrier". The sky has no gate: the
  solid clouds and the cloud sea catch a fall (`softLanding`, and `sink` holds the player half a block deep,
  "Sink and soft-landing flags"); hell has no bottom and its falls hurt as usual.
- **Worldgen**, a pure function of position like the rest (each chunk alone, the point query equal to the
  stamp; the write rules are in the worldgen invariants under "Architecture"): "The barrier"
  (`WorldGen/Features/Underground/BarrierGenerator.cs`, stamped last but for the "Vulcanite" veins over its and hell's
  basalt, densest by the lava); "Hell", "Hell biomes" (Ashlands,
  Magma Caverns, Fungal Grove) and "Hell flora" (vines, plants, the `fungal_tree` and `charred_tree` through
  `HellTrees`) under `WorldGen/Hell/`, where a chunk wholly in hell skips the overworld pipeline; "Solid
  clouds", "Sky islands" (with the cloud sea) and "Sky biomes" (meadow and frost highland, their flora and the
  `sky_oak` and `crystal_tree` through `SkyTrees`) under `WorldGen/Sky/`, where a chunk in the sky takes a
  short path that stamps only the sky. Both realms' trees are `GenerationalCache` sites cleared by
  `WorldSeed.Apply`. An island's palette is one lookup, `SkyBiomes.PaletteOfColumn` (the stamp and its trees share it): a **lake island** (see "Sky islands") always wears a lush meadow palette whatever the climate (flowers and bushes among the tall grass every
  `LakePlantRate` cells, a tree in nearly every cell), and its tree cells try `LakeRootTries` root points while each misses
  the land, so the shore is wooded all round. A **floating orchard** (`SkyOrchards`: a rolled feature
  of a Dynamic world's meadow islands, a hashed share of a Legacy world's) wears the orchard palette: the
  `apple_tree` (`trees/apple_tree.json`, the sky oak's wood under plain `apple_tree_leaves` with a scattered minority of
  fruiting `apple_leaves`, red apples set into the leaf tile (its `fruitLeaves`), and `hanging_apple`s hung under those as
  its one-cell "vines"; both fruiting blocks drop the `apple`, a small heal) in nearly
  every tree cell over a carpet of flowers, round a square irrigation pool `OrchardPoolHalf` wide on level ground, its level the
  middle column's top and ringed by a curb raised to it.
  `visual-examples/sky-orchards.json` (`VOXEL_TIME=147`) films an orchard and a lake island.
- **Look**: "Realm layer fog" (`Effects/Sky/LayerClimate.cs`: red fog and no sky in hell, a pale cyan
  haze aloft that deepens downward, and a floor of light under the islands). Hell is lit by a dim ember glow on every surface
  (`LayerClimate.HellGlow`, the world shader's `uRealmGlow`), and over it by lava and its glowing blocks, in
  the ember and fungal teal block-light colors; the sky's `crystal_leaves` add pale cyan (six of the eight
  `BlockLightPalette` slots used).
- **Mobs**: "Hell mobs" (the hellbrute and the fire-casting cinderwitch) and "Sky mobs" (the diving
  galeraptor and the slamming cloud golem), all `RealmMob`s run by a `RealmMobManager` (`HellMobManager`,
  `SkyMobManager`) under the world's shared mob caps, each spawning only in its own realm
  (`MobSpawner.TryFindHellSpawn`, `TryFindSkySpawn`); "Flying mobs" is the flight every mob kind can opt
  into. The overworld's cave sub-biomes have their own ("Cave mobs", scaled by a depth tier). **Difficulty** grows with depth and zone: `LayerDifficulty` (`1 + layer *
  MobConfig.LayerDifficultyPerLayer`, capped at `LayerDifficultyMaxMultiplier`) by the hell layer and
  `SkyDifficulty` (`1 + tier * MobConfig.SkyDifficultyPerTier`) by the island zone's tier scale health,
  damage, a caster's rate and the pack, read from where the mob spawned, so a save restore and a client mirror
  agree. On a server every realm mob rides `EntityList` and is mirrored with its attack clips ("A mirror's
  attack clip"); all four realm kinds and the three cave mobs (shardling, sporeling, magmaborn) are saved in
  `entities.json`.
- **Far LOD**: hell never shows at distance (the far LOD scanner records only the band around the surface and the sky-island layer) and the clouds pop in within the
  load sphere (`plans/LOD.md` `L-7`). The sky islands show as their real blocks at cell resolution, because the scanner records their layer.
- **Budgets**: content ids are `ushort` (up to 65,535 shared by blocks and items), so they are no longer a
  budget; entities take no id. Status effects: 3 of the 8 slots (`burning`, `frostburn`, `spore`). Seed offsets
  162 (barrier ramps), 163 (hell caverns), 164 and 165 (hell biomes and pools), 166 and 167 (cloud patches),
  168 to 171 (sky zones and islands), 172 and 173 (cloud sea), 174 (sky biomes), 175 to 178 (sky landmasses),
  221 to 223 (landmass plates and Legacy island lobes), 227 to 229 (organic islands), 234 to 237 (Dynamic plate land), 241 to 245 (the sky's woods, windcedars, balancing stones, plain grass and neglect), 179 to 181
  (cave biomes), 182 (cave shape scale), 183 to 185 (cave ores) and 224 (hell halls); the whole table is in
  `plans/BIOMEGEN.md`.
- **Visual checks** (each with `VOXEL_TIME=147`): `barrier.json`, `cave-biomes.json`, `cave-mobs.json`, `hell.json`, `hell-flora.json`,
  `hell-mobs.json`, `layers-fog.json`, `clouds-solid.json`, `sky-islands.json`, `sky-density.json`, `sky-chaos.json`, `sky-giants.json`,
  `sky-biomes.json`, `sky-ground.json`, `sky-wonders.json`, `sky-caves.json`, `hanging-platforms.json`, `sky-waystone-terrace.json`, `sky-mobs.json`, and `waystones.json` (a waystone structure in each realm); `sky-look.json`
  (`VOXEL_TIME=280`, the sky ground's green-to-frost blend) and `sky-look-light.json` (870 sunset, 1470 night).

### Spider dens

A **spider den** is a webbed cavern deep underground (`WorldGen/Dens/`, tuning `SpiderDenConfig`), the giant spiders'
home and the broodmother's lair (`realm-mobs.md` "Spiders"). `SpiderDenSites` decides where, a pure function of (cell,
seed): a 2^`CellShift`-block cell (256) rolls `Chance` for one den, its center jittered `CellMargin` inside the cell at a
hashed depth between `BarrierMargin` over the barrier and `Cover` under the ground at its center; a column too shallow, a
volcano's owned box or a desert pyramid's reach refuses it (about one den per 256x256 blocks). A depth whose warped cavern
would meet a chamber cave (`Caves/ChamberClearance`) gives way to the next one the hash picks, so the den's floor never hangs
over a chamber's air; its cracks still wander into a chamber they meet. The cavern (`DenSite`) is an oval of hashed radii
(`MinRadius..MaxRadius`, a second axis `MinAspect..MaxAspect` of the first, `HeightShare` of it upward) whose shell distance
(`SpiderDenSites.ShellDistance`) a smooth hashed value-noise lattice pushes in and out by `WarpAmplitude`, cut flat at its
floor (`FloorShare` of the height under the center). `MinCracks..MaxCracks` **cracks** leave it low on its wall, spread round
it, and wander out `MinCrackLength..MaxCrackLength` blocks as narrowing worm tunnels (`CaveNode`s carved by
`WormCarver.CarveNode`, so they keep the worm margin under the ground), so the den opens into the caves and tunnels around and
its spiders are never shut in. The sites are cached per cell (`GenerationalCache`, reset by `WorldSeed.Apply`).

**Extra dens** (`ExtraDens`, Dynamic worlds only). The cells that roll past `Chance` but under `Chance + ExtraChance`
(`SpiderDenSites.IsExtra`) hold a den too, added later to worlds that already existed, so they give way twice. An extra den
within `OutpostConfig.DenClearance` of an outpost is refused (`OutpostSites.NearOutpost`), where a first den refuses the
outpost, so no outpost or railway moved. And one whose cavern or cracks reach into a chunk the world had already saved is
withheld for good: `Simulation/Dens/WithheldDenSave` works the list out the first time such a world opens (before any worker
starts, from `ChunkSaveStore.IndexedChunks`), writes it at once as `dens.json`, and only reads it from then on, so a chunk
edited later never takes a den away. Land that was seen but never edited is not saved, so a den can appear there.
`ExtraDenTests`.

`SpiderDenStamp` (stage `SpiderDens`, after the cave palette and the volcano and before the underground ruins, whose sealed
rooms keep their walls where they meet a den; band `WriteBand`: above the barrier, under the tallest ground in reach) digs a
chunk's share of every den in reach (`SpiderDenConfig.Reach`): the cracks, then every shell cell cleared and dressed by its own
hash: a cobweb (`blocks/nests/cobweb.json`) at `InteriorWebChance` in the middle rising to `WallWebChance` past `WallWebFrom` of the
way to the wall, more under the roof and less on the floor (`WebChance`), a bone pile (`blocks/furniture/bone_pile.json`, drawn by the
pebble renderer) on `BoneChance` of the floor cells, webs strung across the first `CrackWebNodes` blocks of each crack, and the
**heart chest** (`blocks/storage/den_chest.json`, the `spider_den` loot table: silk, ingots, ore, arrows, a bandage, now and then an
uncommon charm or a bow) on the floor under the center, the cells within `HeartClearRadius` of it left open. `/locate den`, or `/locate spider_den` (`StructureLocator.TryFindDen`, within `LocateRings` cells) names the nearest den's heart and links a
teleport onto its floor beside the chest; `SpiderDenSites.TryFindAt` finds the den a point lies in. `SpiderDenTests`, a
`StampGateTests` row; `visual-examples/spider-den.json` (`VOXEL_TIME=4947`, past the miniboss grace) films the den nearest
the spawn and its broodmother rising.

Round the heart the floor holds **egg sacs** (`blocks/nests/spider_egg_sac.json`, a Blockbench-built element model, at
`EggSacChance` within `EggSacRadiusShare` of the radii). A block's `hatch` (`HatchProfile`: an entity and a min..max count,
checked against the entities at load) makes it hatch whenever it breaks, by any path: `BlockEditor.RemoveBlock` calls
`SpiderDenManager.Hatch` on the authoritative side, which spreads that many of the entity round the cell at its depth's tier (a sac's brood is 3-6 spiderlings, see "Spiders" in `realm-mobs.md`). The
**living den** (`Simulation/Dens/SpiderDenManager`, built by `World` as `World.Landmarks.Dens`, ticked by `MobDirector` after the cave
mobs, null on a client) bursts sacs three ways, each through the block-edit path so every hook runs: a body landing on one
from `SacTrampleDrop` or more (`World.Landmarks.TrampleEggSacs`, from both the local landing and a server's accepted state), and every
`CheckSeconds` for each non-immune player standing in a den, every sac within `SacBurstRadius` of its feet on a
`SacBurstChance` roll. The same check raises the den's **broodmother** by its heart (`BroodmotherHeartOffset`) when none of
its own lives (one already standing in it, a save's, is adopted), its last death is `BroodmotherRespawnSeconds` (two days)
behind, its floor is loaded and `MobCaps.AllowsMiniboss` agrees; her death is kept per den cell (`StationSaveData.Dens`,
`Capture`/`Restore` with the stations). `SpiderDenManagerTests`; the loopback `GameServerTests` case
`AnEggSacARemotePlayerBreaksHatchesSpidersEveryClientSees`.

### Abandoned outposts

An **abandoned outpost** is a mining camp carved into the caves (`WorldGen/Outposts/`, tuning `OutpostConfig`, Dynamic
worlds only). Some are reached from the surface down a collapsed mineshaft's rope (see "Buried dungeons": OutpostShafts). `OutpostSites` decides where, a cheap pure function of (cell, seed): a 2^`CellShift`-block cell (256) rolls
`Chance`, its center jittered `CellMargin` inside the cell, its hall's roof `Cover` under the ground and its depth hashed up
to `DepthRange` below that (never within `BarrierMargin` of the barrier); a volcano's owned box, a spider den's center
within `DenClearance` (an extra den gives way to the outpost instead) or a desert pyramid within its `Reach` refuses it. A depth whose hall would meet a chamber cave
(`Caves/ChamberClearance`; the station depth first for a railway lead) gives way to the next one the hash picks, so its huts
never stand over a chamber's air; its galleries still bridge a chamber they cross (the plan reads it like any cave). The **hall** (`OutpostSite`) is the den's shape, a warped oval cut flat at its floor (the
shared `WorldGen/Caves/WarpedOval` over a `ValueLattice`, which the dens' `ShellDistance` now calls too), roomier and lower.
A site also rolls `MinHuts..MaxHuts` **huts** (templates of kind `outpost`: `outpost_hut`, `outpost_lean_to`,
`outpost_store`, `outpost_smithy` (an anvil and a heap of coal ore behind a low cobblestone wall), `outpost_bunks` (two
tiers of slab bunks), some holding an `outpost_chest`, which rolls `loot/outpost`; stood round the center off the gallery
lanes), two to four **galleries** (`OutpostGallery`): straight corridors three wide and `GalleryHeight` (4) high leaving the center along the
axes at floor level for `MinGalleryLength..MaxGalleryLength` blocks past the wall, and `MinCracks..MaxCracks` **cracks**:
worm tunnels off the hall's floor on the diagonals, between the galleries, wandering `MinCrackLength..MaxCrackLength`
blocks out into the caves round it (`WallCracks`, the dens' crack builder, drawn to `OutpostConfig.Crack*`: a heading
held within `CrackMaxDrift` of its diagonal so it never meets a gallery, started `CrackStartShare` of the way to the wall
so it opens off the floor), so a hall in solid rock is not met only through its galleries.

`OutpostStamp` (stage `Outposts`, after the spider dens and before the underground ruins, band `WriteBand`, a
`StampGateTests` row) writes a chunk's share. The hall is cleared and propped: upright `oak_support_beam` columns on a
`PostGrid` from the floor to the roof (only where the column's foot is the hall's own floor), a horizontal `oak_support_beam` either
side of each post's head, a standing lantern at some feet, cobwebs under the shell, and `oak_planks` wherever the floor
lies over open cave, so a hall over a cavern is a plank platform. A gallery gets a post-beam-post frame every `FrameStep` (the lintel beam is the corridor's top row),
a hanging lantern under the lintel at every `LanternEveryFrames`th and cobwebs under its roof; where its floor is open cave the cell's
own content makes it a plank deck. The huts are `StructureStamper` stamps on the floor.

**What an outpost leads to** (`OutpostSite.Lead`, `OutpostLead`, rolled by `OutpostSites.RollLead` off the site's hash):
`RailTunnelConfig.OutpostStationShare` of the sites lead to an underground railway, `OutpostWaystoneShare` hold a
waystone, the rest neither (in a world with the `RailTunnels` switch off, only the waystone share is rolled). A station
roll pulls the hall's floor to the railway level (`RailLevel.BedAt`) when that lies inside its depth range, and one of
its galleries (`RailNodes.Spot(...).Gallery`) runs out to the station's platform instead of ending at a chest or a rope
(see "Underground railways" below). A waystone roll replaces the first hut with the `outpost_waystone` shrine (a
satellite template of kind `outpost`: a slab dais under a roof on four posts with two lanterns;
`OutpostStamp.ShrineOf`), so the waystone is always there; it registers, takes its name and is discovered like every
other waystone (see "Waystones" in `player-systems.md`). A station roll whose station cannot be built (no feasible link)
holds the waystone instead, so a rolled outpost always leads somewhere: over the 8 rings round seed 1337's origin about a
quarter of the sites end with a station and a third with a waystone. The cracks are carved first
(`WormCarver.CarveNode`, as the dens' are), so the hall's own dressing wins where they meet.

**Bridges need the terrain.** A chunk generates alone, so what a gallery meets comes from one plan per site
(`OutpostPlans`, an `OutpostBridge` per gallery, cached per cell): where the floor under each lane is open (fence rails
on a bridge's edges), how far under a bridge's frames the ground lies (props down to it when within `MaxPillarDrop`, none
over a deeper gap), a rope off the first bridge's side from a beam stub down to the cave floor (the frame's post on that
side left out), and past the end either a rope down into the cave it opens on or, in rock, a chest at the face
(`DeadEndChestChance`). The plan reads finished terrain through `CaveTerrainProbe`, which generates chunks without cave
life or outposts, so it cannot read itself; it costs about 0.14 s a site, so only the stamp asks for it (a search for
sites never does), and `ChunkTerrainFill` builds the plans in reach before a chunk's own fill starts
(`OutpostSites.Prepare`), never from inside a stage. Only a chunk inside the site's `OutpostPlans.GalleryBand` (the
deck under the floor, the lane, the deepest prop and rope under it) builds or reads the plan, so the chunks over and
under an outpost never wait on it (PERF G20; `stampGates: false` digs the galleries everywhere, and
the two fills must stay identical). Generated lanterns are stocked with a fragile everfuel like every
structure's (see "Fragile everfuel" in `player-systems.md`), so an outpost is lit when found.

**Ore crates** (`OutpostCrates`, tuning `CrateConfig`, switch `Crates`). What the miners dug stands in open boxes
heaped with raw ore, one block per ore (`ore_crate_copper`, `_tin`, `_lead`, `_iron`, `_silver`, `_gold`, `_coal`;
see "Crates" in `content-blocks-items.md`). A site works **one ore** (`SiteOre`: a metal whose veins lie at the hall's
floor, by weight among the generators' own Y bands, `OresAt`; copper lies everywhere) and `SiteOreShare` of its crates
hold it, the rest coal (`CoalShare`) or another ore of the depth, `LowHeapShare` of them filled only to the rim
(`CrateAt`, a pure function of the site and the cell). They stand in three places: round the feet of the hall's props
nearest the center (`HallHolds`: `HallOreChance` of the floor cells beside a prop within `HallPropReach` of the center,
never on the lanes that cross it), in a gallery's bays (`GallerySide`: `GalleryOreChance` of the steps right after a
timber frame, on one side lane and only on solid floor, never a bridge's deck, so two lanes stay clear), and wherever a
hut's template stands one: a template names `ore_crate_coal` for "an ore crate here" and `MatchOres` turns it into the
site's after the hut is stamped (`outpost_store` holds two beside a wooden crate stack and a provision crate; the
smithy holds a tool crate and the hut a wooden crate). Over three seeds an outpost holds 4 to 12 ore crates, about 15 to
50 raw ore chunks in all (a stray one none). The collapsed mineshaft's rooms hold a few
crates too (`mineshaft_vein` a coal and a tin crate at its face, `mineshaft_landing` a wooden crate and a provision
crate), and the goblin hideout's store one of each.
`/locate outpost` (`StructureLocator.TryFindOutpost`, within `LocateRings` cells) names the nearest hall and links a
teleport onto its floor's center. `OutpostTests` (a pure site under its cover, every post standing on something, every
rope and lantern held, the cracks opening off the hall and never crossing a gallery's lane, none in a Legacy world), the
outpost lantern case in `ChestServerTests` (its hanging and standing lanterns reach a client lit);
`visual-examples/outposts.json` (`VOXEL_TIME=147`).

### Underground railways

Old railway lines run through the rock between small stations (`WorldGen/RailTunnels/`, tuning `RailTunnelConfig`,
switch `RailTunnels`, Dynamic worlds only). Everything is a pure function of position and seed over the outpost grid
(`OutpostSites.CellShift`), so each chunk stamps only its own part:

- **Stations** (`RailNodes`, `RailNode`). Each cell holds at most one station spot: an outpost whose lead is a station
  puts it past the end of its station gallery, across the gallery's heading, at the hall's floor; any other cell rolls
  `StationChance` for a lone station at the railway level (`RailLevel.BedAt`, a gentle lattice round `LevelBaseY`),
  jittered `StationMargin` inside the cell, turned along X or Z by which neighbors rolled, and kept only where it lies
  `StationCover` under the ground, off the barrier, a volcano's box, every dungeon, a desert pyramid's columns, a den and the
  underground jungle, and clear of outposts.
- **Links** (`RailLinks`, `RailLink`, `RailPath`). Two neighboring spots (4-neighbors) are linked when the line between
  them is feasible and `LinkChance` rolls, decided by `RailNodes.Linked` from either end with the same key
  (`RailLinks.KeyOf`, the lesser cell). An outpost's station is first given one forced link to a feasible neighbor, so
  it never stands alone. Feasible: the course (a Hermite curve between the two stations' ports with a slow sideways
  wander of up to `MaxWander`) is long enough, its grade under `MaxGrade` (0.08: a rider can push a cart up it), and
  every `CheckStepBlocks` of it lies `LinkCover` under the ground and off volcanoes, dungeons (`DungeonPlacement.Meets`), desert pyramids' columns, dens, the underground jungle and outpost halls. A
  spot with no link builds nothing. The track is cut into `SpanBlocks` spans of `GeneratedSpan`s (`TrackLook.Old`);
  `RollBreaks` collapses a stretch now and then (`CollapseChance`: a short span missing and the tunnel choked with
  cobblestone and gravel, a couple of rails to mend) and drops a single span (`GapChance`); `DeadChance` of the links
  are dead lines (no lanterns, more webs).
- **Track** (`RailTrackLayout.SpansAt`, set as `TrackGenerator.Layout` by `WorldSeed.Apply`) hands the railway the spans
  that start in a column: a link's spans (not the missing ones) and every station's (`StationLayout.Spans`: the main
  line, a passing siding on S-bends with its switches, and at a terminus a dead end into the rich vein), a cart stood on
  some (`GeneratedSpan.Cart`: `StationCartChance`, `TerminusCartChance`, `LineCartChance`, `ChestCartShare` of them
  chest carts).
- **The tunnel** (`RailTunnelStamp`, stage `RailTunnels`, after the buried dungeons, band `WriteBand`). A chunk writes
  the bore (`TunnelHalfWidth` x `TunnelHeight`) along the link samples that meet it, the shell round it turns fluids to
  cobblestone (no lava or lake pours in), the floor is cobblestone in rock and `oak_planks` over open cave, with fence
  rails on its edges. A timber frame stands every `FrameStep` (posts, lintel, a hanging lantern every
  `LanternEveryFrames`th on a live line), and over a cave the frame's legs go down to the ground (`RailPlans`: a probe
  read per link like `OutpostPlans`, built in `ChunkTerrainFill` before the fill), so a line over a cavern is a trestle.
  `RailTarget` keeps the cart's lane clear: no dressing writes into the cells a span needs.
- **Stations** (`StationStamp`). A hall `HalfLength` x `HalfDepth` with a plank platform beside the track, posts and
  beams, lanterns, and goods along the back wall: ore crates of the depth's ores (`OutpostCrates.OresAt`), coal, wooden
  crates, provision crates, a tool crate and one `outpost_chest` (`loot/outpost`). Unused ports get buffer stops; a
  terminus (a lone station with one link) ends in a buffer at a face of ore blocks and ore crates (`VeinShare`).

`/locate railway` (`StructureLocator.TryFindRailway`, within `LocateRings` cells) names the nearest built station and
links a teleport onto its platform. Over seeds 1337 and 1 to 4 the nearest station lies 60 to 670 blocks from the
origin, about 15 systems (connected lines) lie within 8 cells, a system holds a median of 3 to 4 stations and 370 to 780
blocks of line, the longest several kilometers (`RailNetworkTests` prints them). The stage costs about 0.3 to 0.8 ms a
chunk on the chunks a line crosses and nothing elsewhere; a link's plan about 0.15 to 0.3 s, only near it.
`RailNetworkTests` (links agree from either end, every rolled outpost connects or holds its waystone, the spans of every
column join into unbroken track inside the limits whichever order the columns are asked in), `RailServerTests` (a generated span and its cart reach a
client); `visual-examples/rail-tunnels.json` (`VOXEL_TIME=147`).

### Igloos

An **igloo** is a domed hall of `igloo_bricks` on the snow of the frozen wasteland, and now and then on the taiga's
(`WorldGen/Igloos/`, tuning `IglooConfig`, switch `Igloos`). `IglooSites` decides where, a pure function of (cell, seed):
one hashed 176-block cell holds at most one, its single chance roll set by the biome of the tried center
(`FrozenChance`, `TaigaChance`; a taiga site also needs snow on it), and up to `SiteAttempts` hashed centers are tried
until one fits: dry, under the clouds (`SurfaceClearance`), every sampled column of the hall's disc within `MaxStep` of
its center (which keeps it off water, steep ground and the frost cracks, whose cuts `RuinPlacement.HeightAt` already
holds), a tunnel mouth at the hall's level on one of the four sides, clear of `FeatureExclusion`, of every hot
spring's bowl (`HotSpringGenerator.Meets` over the whole footprint box) and of every other
surface structure (`SurfaceStructureFootprints.MeetsOthers`; `SurfaceStructureFootprints.Meets` counts igloos in turn,
so trees stand clear of them). A center keeps `Reach` from its cell's edges, so a chunk reads only its own cells'
sites. An `IglooSite` records the hall's radius (7..10, so 15..21 across), the tunnel's way and length, a side dome on
either hand (each needs its own level ground), a cellar (halls of radius 8 up) and whether it is **lived in**.

`IglooBlueprint` builds a site's cells once, in a local volume round the center (`Keep` where it writes nothing): the
dome is a one-brick shell on the pixel-circle rule `d² <= r² + r` over a brick floor and foundation, with a smoke hole
over the fire; a side dome is the same shape raised against the hall, its cleared room cutting its own doorway, with a
lamp, a plain chest and a pot; the **crawl tunnel** is one wide and two high, walled and roofed, with the ground beyond
its mouth cleared; the cellar is a brick room under the back of the hall down three steps through the floor, with a
lamp, a chest, an urn and a pot; four `igloo_lamp`s sit in the hall's wall, one per quarter (`MountLamp` takes the
brick beside the diagonal where the round wall steps past it); the **fire pit** is a `brazier` on a 3x3 hearth of
`cobbled_frost_stone`, which is what keeps a player warm (the brazier's `warms`; the lamps give light only). A lived-in
hall holds the **hoard** (`igloo_hoard_chest`) at the back between a pot and an urn, `fur_pelt`s round the fire, two
`drying_rack`s and bone piles by the door; an abandoned one keeps a plain `igloo_chest` among bones and a skull, bricks
fallen out of its upper dome and snow drifted over the floor. Both chests are the Weathered Chest with their own loot
tables (`igloo`, `igloo_hoard`; sealed by `LootChestSeal`); the hearth stone drops from them only.
`IglooSites.Stamp` (stage `Igloos`, right after the towers, band `IglooSites.Band`) copies the part of each blueprint
that lies in the chunk and nothing else, so no igloo writes across a chunk border. `/locate igloo`
(`StructureLocator.TryFindIgloo`) lands on the doorstep.

**The dweller** (`Simulation/Igloos/IglooDwellers`, built by `World` as `World.Landmarks.Igloos` on authoritative worlds, ticked
by `MobDirector` after the wildlife): every `DwellerCheckSeconds`, a player who can be hunted within
`DwellerWakeBlocks` of a lived-in hall gets its one yeti stood behind the fire (a yeti already in the hall is adopted
instead). The yeti is an ordinary wildlife yeti, so clients see it as any other; it cannot follow through the tunnel,
but its boulder and roar reach down it. Its death is remembered per igloo for `DwellerRespawnSeconds`
(`StationSaveData.Igloos`, `Capture`/`Restore` with the stations).

Measured over seeds 1337, 7, 42 and 2024 (Dynamic): 36..46% of frozen cells hold an igloo against 8..12% of taiga
cells, and from a random point of the wasteland the nearest is a median 110..126 blocks away (90th percentile
230..326), well under a few minutes' walk. `IglooTests` (determinism, level dry ground, each chunk generating its part
of the one blueprint, the fire, lamps, chest and open way in, frozen against taiga), `IglooDwellersTests`, a
`StampGateTests` row; `visual-examples/igloo.json` (`VOXEL_TIME=147` and `1494`); `frost-loot.json` films the fur gear and the
hearth stone worn and the claw dagger held.

### Shipwrecks

Half a wooden ship run aground on a wide beach (`WorldGen/Coast/Wrecks/`, tuning `ShipwreckConfig`, switch `Shipwrecks`,
Dynamic only; see "Wide beaches" in `biomes.md`). `ShipwreckSites` holds at most one per hashed 192-block cell (salt
`0x5E8B`), if one of `SiteAttempts` centers lies on `Biome.Beach` low by the tide line, on dry sand level within `MaxStep`
under the whole hull, off every river mouth and every other surface structure (`SurfaceStructureFootprints`, which counts
wrecks in turn). The whole end points inland, the break toward the sea.
`ShipHull` is the ship as a function of a point: a round-bilged hull narrowing to its keel and to its stem (or its
transom), strakes broken off at uneven lengths, two bare ribs in the break, a holed deck, all turned back through the
site's roll and pitch and `Sunk` into the sand. `ShipwreckBlueprint` samples it eight times a cell and lays the cube, slab or
stairs that fill best (oak planks, dark wales, keel and ribs of treated planks), clears the hold down to the sand, then adds the
mast's stump, one `shipwreck_chest` (loot `shipwreck`, sealed), rope ends off the leaning side and loose planks, spars and
driftwood on level sand. Stage `Shipwrecks` copies each chunk's own part. `/locate shipwreck`. Seed 1337 has 13 in a
10.2 km square, about one per 8 km2, the nearest at (-72, -3127), (446, -2972) and (-20, -2552). `ShipwreckTests` (each chunk
generates its part of the one ship, with its one chest); `visual-examples/beaches.json`.

### Structure templates and ruins

A structure is a hand-authored template under `assets/data/structures/<name>.json`, loaded after the blocks by
`StructureLoader` into `StructureRegistry` (`Content/Structures/`; errors name the file): `kind` (`surface`, `underground`,
`hell`, `sky`; `outpost` is a hut of an abandoned outpost, `entrance` the surface building over a buried dungeon's shaft
(see "Buried dungeons") and `citadel` a sky citadel's keep or tower (see "Sky citadels") and `skyHome` a building of the
sky people (see "The sky people's homes") and `nest` a paper wasp nest, hung by its top layer (see "Giant Wasp" in `entities.md`), none ever a ruin), `weight`, optional `biomes` (surface only), `groundLayer` (the layer standing on the anchor floor level;
the layers under it are dug in), a `palette` (a key to a block name, or `{"block", "facing"}`, or `{"block", "stage"}` for a block with `stages`: the
state byte the cell is written in, below the block's stage count and never with a facing, or `{"block": anchor, "facing", "cell": [x, y, z]}` for one cell of a
multiblock, counted from its lowest corner) and `layers`, bottom first, each
an array of rows north to south of palette keys west to east (a space writes nothing, `.` writes air). A footprint is square, at
most `StructureRegistry.MaxSize` (17) wide (a `room` template `MaxRoomSize`, 33, a `skyHome` `MaxHomeSize`, 25) and `MaxHeight` (24) tall. A compiled cell is an `int` packed by
`Content/Structures/StructureCell` (the block id in bits 0-15, the state byte in 16-23, never negative; `StructureCell.None`,
-1, writes nothing), the one encoding the templates, `StructureStamper`, `TowerShell`, `TowerGenerator`, `TowerRuin` and
`TowerCollapse` share; a stateless cell is the bare block id. A template precomputes its four clockwise quarter turns,
mapping (x, z) to (size - 1 - z, x) and turning each cell's state through `StructureTurn`: a facing by its table (the engine
north/south/west/east order is not cyclic), a squared timber (`axisFromFace` stages) from along Z to along X and back, a
block whose stages are quarter turns on to the next, a multiblock's cells about its volume. A diagonal brace of framed
plaster keeps its stage: a full cube wears one tile on all four sides, so it leans the same way from outside on any wall. Ruin loot chests are ordinary palette entries (`ruin_chest_<kind>`), so there are
no marker keys and no id cost. `StructureStamper.Stamp` writes a template part inside one chunk, clipped at the border and to a
world-y window, so every chunk a footprint crosses agrees with no cross-chunk writes. In a Dynamic world it also clears any cave
formation part from the box cells the template leaves as they are (`StructureCell.None`), so no stalactite hangs into a ruin's
paths or entrance (see "Cave formations" in `biomes.md`).

For Dynamic surface sites, `SurfaceClearance` admits only a top cell at or below Y 195, leaving two
air cells before the cloud slab at Y 198. Surface ruin and waystone templates use their actual
`Height - GroundLayer` above the anchor; towers use `MaxHeightAboveGround`. Trees use each
species' raster reach, ice spikes their rolled main-spike height (`IceSpikeMaxHeight`, its satellites are shorter), and pillars their rolled 1..4
height. Cairns need four cells, while wells, boulders and fallen logs need one. Snow and
small flora reach only one cell above the terrain ceiling of 186. The gate is applied at
the placement decision shared by each chunk crossing a footprint; Legacy admits sites by
its previous rules. Future Dynamic surface writers must pass this same gate with their
actual maximum reach.

`RuinPlacement` (`WorldGen/Structures/`) decides where: a hashed cell of `RuinCellShift` blocks per kind rolls its chance, its
site (jittered), its template and its turn from the hash, a pure function of (cell, seed). **Surface** ruins (stage
`RuinsSurface`, after the wells) need a land biome, dry ground and a footprint within `RuinSurfaceMaxStep` of level; a
template's own `maxStep` (surface ruins only) allows rougher ground and sits it on the footprint's lowest column, so higher
ground buries part of it and none of it hangs in the air (`fossil_ribcage` in the dunes). Eight ship: `ruined_hall` and
`watch_pillars` anywhere, `abandoned_campsite` (forest, taiga, steppe: a collapsed `tattered_canvas` tent, a cold fire ring),
`standing_stones` (steppe, forest, frozen: a menhir ring round an altar), `abandoned_farmstead` (forest, steppe, savanna: a
roofless cottage; a fenced field of wet `farmland` either side of a water channel, its wheat and barley at every stage
(the farmland's random tick grows them on once the chunk is near a player), a feral edge of wild wheat, wild barley and
ripe and picked cotton; a two-deep well; its chest's `ruin_farmstead` table holds crops, seeds and sometimes a hoe), `collapsed_watchtower` (every wooded or grass biome: a 5x5 shell
fallen east), `fossil_ribcage` (desert: `bone_block` ribs and skull half sunk in the sand, its chest buried under them) and
`burial_barrow` (taiga, frozen, steppe: a grassy mound over a sunken stone chamber, entered down four steps each roofed three
cells over its tread so it can be walked down and up, holding a bier with a skull on the floor before it,
cobwebs and a few `spider_egg_sac`s, which hatch only when broken or landed on: the den's proximity burst is the den's own).
A ruin may carry its realm's `ruin_chest_<kind>` or a chest of its own (`ruin_chest_campsite`, `_farmstead`,
`_watchtower`, `_stones`, `_fossil`, `_barrow`: each with its own skin and a `loot/ruin_<place>` table nesting `ruin_surface` plus a
flavor pool); `StructureTests` holds every ruin to some loot chest. `visual-examples/places-of-interest.json`
(`VOXEL_TIME=147`, Dynamic) films the nearest of the six, the barrow inside and out.
**Underground** rooms (`RuinsUnderground`) sit at a hashed depth between the barrier and `RuinUndergroundCover` under the
ground at their center and are sealed by their own walls; a depth whose room would meet a chamber cave
(`Caves/ChamberClearance.Meets`: a room's or a passage's box) gives way to the next one the hash picks, up to
`ChamberClearance.Tries`, so a room never hangs in a chamber's air nor walls off its way (a waystone crypt alike); they (and their waystone chambers) are stamped after the geodes, the
cave life, the gravel pockets and the pools, so none of those is left inside a room. Their `ruin_chest_underground` is a
tiered chest (`chest.tiers` in `CaveBiome` ordinal order: `ruin_underground` for plain, then `_frozen`, `_desert`, `_crystal`,
`_fungal`, `_magma`, each nesting `ruin_underground` plus a flavor pool and one uncommon..rare charm or ring): the stamp ORs the
chest cell's own cave biome into its state as the tier (`StructureStamper.Stamp(..., chestBiomes:)`, fed the chunk's
`CaveBiomeMap` through `RuinPlacement.StampUnderground(..., caves)`; a null map is all plain, tier 0), so opening and breaking
unopened roll the same table and nothing reads worldgen at open time (`CaveChestTests`). **Hell** ruins (`RuinsHell`, hooked into both the wholly-hell early
path and the straddle path through `StampHellRuins`) stand on the first solid pocket floor scanning down from a hashed row,
per layer, with the whole footprint level and clear above, and their cells stay inside their layer. **Sky** ruins (`RuinsSky`,
inside `StampSky` after the sky trees) take at most one per island, on its center top when the top is within
`RuinSkyMaxStep` of level across the footprint. The one sky ruin is `sky_ruin` (a small skystone house's back wall, rafters and
a scrap of roof over its `ruin_chest_sky`, which is always there; it replaced the hovering `crystal_ring` and `cloud_pavilion`): its floor lies
flush in the top of its center column over as many foundation layers as the ground may step (`groundLayer` 3), so no part of it hangs in the air. Every placement has a band (`SurfaceBand`, `UndergroundBand`, `SkyBand`, hell
`HellGenerator.WriteBand`) and a `StampGateTests` row; `StructureTests` holds the template, seam and site rules, and `visual-examples/ruins.json` (`VOXEL_TIME=147`) frames a surface ruin. A new ruin is a JSON file. Two more kinds, `towerFloor` and `towerAltar`, are never ruins: they dress a battle
tower's rooms and roof (`TowerGenerator`), and the loader holds them to an odd size, `groundLayer` 0,
no satellite or waystone, at most a floor's or the altar's height, and an empty altar cell at the altar template's center;
a `tower_bricks` cell is swapped for the site's palette brick.

**Room sets.** A template of kind `room` is one room of a named `set`, never a ruin: layer 0 is its floor and its top layer its
ceiling (at least 4 layers, `groundLayer` 0), `doors` lists its door cells as `{ "side", "offset" }` on the wall line (never a
corner, at least one), optional `doorWidth` (odd, default 1: the wall cells a door opens, centered on its cell, none a corner
or shared with another door) and `doorHeight` (default 2, under the ceiling), and optional `stairsUp` lists `[x, z]` inner cells whose ceiling opens to a room above (its own steps
climb through them). Every room of one set shares a height, so floors stack on one rhythm, and a door size
(`StructureLoader.ValidateRoomSets`);
`RoomSpec` holds the set, doors and stairs for the four turns, and `StructureRegistry.RoomsOf(set)` lists a set.
`RoomLayoutBuilder.Build(set, hash, RoomLayoutOptions)` (`WorldGen/Structures/Rooms/`) is the generic, pure layout any structure
can reuse: one room centered on the origin (`RoomLayoutOptions.FirstRoom` when given, a dungeon's heart, else a weighted
pick), then again and again an open door picks a template and turn with a door on the
facing wall, placed so the two doors share one wall cell, kept when it stays inside `MaxExtent` and overlaps no room of its floor
(wall to wall is allowed). Rooms of different sizes leave gaps, so a layout is irregular, not a grid; a placed room's door that
meets another room's facing door opens too (a loop), and a door with no partner stays wall. A higher floor starts with a room
whose inside covers every stair hole cell of a stair room below and keeps only rooms standing wholly on rooms below; those
holes are cut in its floor. `RoomLayout.CellAt` is the one cell rule (a shared layer is the upper room's floor where one stands,
else the lower room's ceiling; a linked door opens the set's door width along the wall and its door height over the floor). `RoomLayoutTests`. The `basalt_ruin` set
(`structures/basalt_ruin_*.json`) builds the basalt ruins (see "Basalt ruins").

**Basalt ruins** (`WorldGen/Hell/BasaltRuins/`, stage `RuinsBasalt`, last of the hell stamps on both the wholly-hell and the
straddle path, so a ruin stands whole over the template ruins, waystones and trees). `BasaltRuinPlacement` hashes one
`BasaltRuinCellShift` (128-block) cell per hell layer (salt 0x5E81, `TryRoll`): `BasaltRuinChance` rolls, the center is kept a footprint's
reach inside the cell, and the site stands only in a hall's core (`HellHalls.InCore`, see "Halls" under "Hell"). The hash rolls
1-3 floors and 4..8 ground rooms and grows the `basalt_ruin` set's layout (`RoomLayoutBuilder`, extent
`BasaltRuinMaxExtent` 34, so at most 69 wide; the rooms run 8 to 20 cells across); the ground floor's floor replaces the first cavern floor under a hashed row at the
center, a dry floor or a lava pool's surface. `BasaltRuinGenerator.CellAt` is the one cell rule the stamp and the point query
share: the layout's cells as `BasaltRuinDecay` leaves them, over a basalt foundation that fills each ground floor room column
down through open cavern (air or a pool) to the first solid cell, at most `BasaltRuinFoundationDepth` rows. The collapse keeps
each column only up to a smooth hashed height (`BasaltRuinCollapseLattice`, skewed low by `BasaltRuinCollapseExponent`, never
under `BasaltRuinMinKeepRows` over the ground floor), so the top floor is mostly gone; 2x2 patches of every higher slab and
ceiling fall in; some wall basalt weathers to cobbled basalt; and an inside air cell over a standing full-block floor now and
then holds cobbled basalt or a basalt pebble pile. A ground floor chest always survives (the collapse never reaches its row).
The rooms are basalt, cobbled basalt and scorched hellrock lit by magma floor cells and wall veins; their `ruin_chest_basalt`
rolls `loot/ruin_basalt`: the hell ruin's table and, now and then, a few mana draughts or ember shards more. Hell trees (`HellTrees`)
keep a tree cell clear of every ruin's footprint, and no new mobs come with them. Cached per site
(`BasaltRuinCacheCapacity`), cleared by `WorldSeed.Apply`. `BasaltRuinTests`, the `RuinsBasalt` `StampGateTests` row;
`visual-examples/basalt-ruins.json` (`VOXEL_TIME=147`) films three on the default seed. About 7% of a layer's cells hold one
(45 in the 25x25 cells round the origin, the nearest some 350 blocks out). `/locate basalt_ruin`
(`StructureLocator.TryFindBasaltRuin`, `BasaltRuinLocateRings` cells, the feet's own hell layer or layer 0 from above
hell) names the nearest one, judged nearest first from the cells' rolls, and links a teleport into its first room
(`BasaltRuinLanding`: the first inside cell out from the room's center that the collapse left clear two high over a
standing floor).

**Waystone satellites (W-4).** A template with `"satellite": true` is a waystone site, never a ruin: `StructureLoader` refuses
a satellite that does not hold exactly one waystone block (a lower half; every two-cell block in a template must stand whole, its
upper half right above it) and a ruin that holds any, and `StructureRegistry.Of(kind)` lists ruins
only while `SatellitesOf(kind)` lists satellites (`TryPick(..., satellite: true)`). Five ship, one per realm and a second surface one for the desert, each its own layout:
`waystone_pavilion` (surface, 5x5 and 10 layers: four wall-post pillars on a stone-brick platform under a stepped cobblestone
roof, a lantern over the waystone; its `biomes` list every land biome but the desert, so a new biome has to join it), `waystone_desert_shrine`
(surface, the desert only: a domed sandstone shrine on four banded pillars holding the Desert Waystone, `waystone_desert`; as wide
and deep as the pavilion, so the two take the same sites), `waystone_crypt` (underground: a sealed stone-brick chamber with wall lamps, the waystone on a slab dais),
`waystone_ember_ring` (hell: a basalt disc ringed by basalt pillars crowned with ember crystal, on a two-layer hellrock foundation)
and `waystone_sky_arch` (sky: a frost-stone plaza under a crystal-keyed arch, flush in the ground over two foundation layers like the sky ruin). `WaystonePlacement` (`WorldGen/Structures/`) places
them beside ruins and, on the surface, out from a battle tower's entrance (`TryFindTower`: each tower rolls `WaystoneTowerChance` from its own hash, then up to `WaystoneSiteTries` spots straight out of the entrance strips, within `WaystoneTowerSpreadRadians` and `WaystoneTowerExtraDistance`, through the same `TrySurfaceGround`): every placed ruin's hash, mixed with salt `0x5E7E` (`SatelliteHash`), rolls `WaystoneSatelliteChance`, the
template and its turn, and up to `WaystoneSiteTries` distances (`WaystoneMinDistance..MaxDistance` between centers) and directions,
each pushed out until the two footprints keep `WaystoneRuinGap` empty columns apart; the first try whose site passes the realm's
rule wins. The rules are the ruins' own, shared through `RuinPlacement`: surface `TrySurfaceGround` (a land biome, dry, within
`RuinSurfaceMaxStep`; the template is picked by the ruin's biome), underground `TryUndergroundOrigin` (its own sealed chamber at
a hashed depth, never under a desert pyramid's reach, which holds its own one waystone), hell `TryHellFloor` in the ruin's layer, scanned from the pocket top and level within the template's
`groundLayer` (its foundation fills dips that deep and the next layers write over or carve bulges; the ruins keep step 0, strictly
level), sky `TrySkyTop` on the ruin's own island, the distance rolled across the room the island's disc leaves. A chunk checks the
ruin cells within `MaxCenterDistance` plus `RuinPlacement.Reach` of it and rolls the cheap hashes (and whether any try's ray can
reach it) before searching a site, so a chunk off every satellite pays only hashes; the sky reuses the ruins' island collection,
since a sky waystone stays inside its island's disc. Stages `WaystonesSurface`, `WaystonesUnderground`, `WaystonesSky` and
`WaystonesHell` follow their ruins' stages, with the ruins' bands. `WaystonePlacement.TryFindSurface`/`TryFindUnderground`/
`TryFindHell`/`TryFindSky` return the ruin and its waystone as `PlacedStructure`s; `RuinPlacement.SkyRuinOwns` counts a sky
waystone's cells too. Measured over the default seed (3600 ruin cells a kind): a satellite beside 24% of surface ruins, 27% of
underground rooms, about 35% of the (rare) hell ruins and 11% of sky ruins (islands are often too small or uneven), at a mean
center distance of 20-22 blocks (10 on islands). `WaystonePlacementTests`; `visual-examples/waystones.json` (`VOXEL_TIME=147`)
films the nearest satellite of each realm on the default seed, `visual-examples/desert-waystone.json` the nearest desert shrine. Every world also has one **spawn waystone**
(`WaystonePlacement.TryFindSpawn`, stamped with the surface ones by `StampSurface` for chunks within its reach of the
origin): a pure function of the seed (salt `0x5A57`) that tries `WaystoneSpawnSiteTries` hashed angles round the origin, the
distance stepping out from `WaystoneSpawnMinDistance` to `WaystoneSpawnMaxDistance`, the first site passing `TrySurfaceGround`
winning with a surface satellite of that site's biome. It is worldgen, so an older save gains it only in chunks it never
saved. The site is found once per seed and profile (reset by `WorldSeed.Apply`), and no tree roots where its crown reach
meets the footprint (`WaystonePlacement.SpawnIntersects`, read by `TreeGenerator.TryGetTree`): the stamp runs after the
trees and would otherwise cut one, leaving its trunk on a slab. In a Dynamic world the same holds for every surface
structure stamped after the trees (`SurfaceStructureFootprints`: the surface ruins and their waystones, the towers and
theirs, the dungeons' shaft entrances and adit tunnels, the headframes over linked outposts; see "Footing" in `trees.md`); a Legacy world keeps the cut trees.

### Sky citadels

A **sky citadel** (`WorldGen/Structures/Citadels/`, tuning `WorldFeatureConfig.Citadel*`, stage `Citadels` last in the sky
path) is a ruined keep and one or two towers on neighboring sky islands joined by plank bridges. `SkyCitadels` hashes one
1,024-block cell (`CitadelCellShift`, salt 0x5E86), rolls `CitadelChance` and a point; the keep (`structures/citadel_keep.json`,
15 wide, kind `citadel`, stood unturned) takes the biggest usable island (ordinary, not a lake, an orchard, a sky ruin's or a
waystone's, at least `CitadelMinKeepRadius`) within `CitadelSearchRadius` of the point with level ground for it
(`SkyIslandGround.TryFindLevel`); a tower (`citadel_tower`, 9 wide, on islands of `CitadelMinTowerRadius` or more) takes each of
the nearest usable islands within `CitadelLinkMaxDistance` whose bridge would climb no more than `CitadelMaxSlope` (half a
row) per column and runs through no other island, up to `CitadelMaxTowers`; a site with no tower is refused. A bridge (`CitadelBridge`) runs from the cell
outside the keep's door on the side facing the tower to the cell outside the tower's door facing back: a three-wide plank
deck along the longer axis, its height rounded to the half-row grid (a half slab where it stands halfway, so it climbs in
half steps), head room cleared over it, fence rails on both sides missing `CitadelRailGapShare`. The keep and the tower are
stone-brick shells with a doorway in the middle of every wall, crystal-crowned corner turrets, blue lamps and walls fallen
toward their middles; `citadel_chest`s (`loot/ruin_citadel`, nesting `ruin_sky`) stand in each,
and the keep's dais holds the `citadel_vault_chest` (`loot/citadel_vault`): always the **Windwalker's Pendant**, an
epic-to-legendary accessory (move speed, more mana) found nowhere else. `SkyCitadels.CellAt` is the one cell rule the stamp
and any point query share (a building's footprint is its own, then the bridges, clipped to the sky's band). Cached per cell;
on the default seed 40 stand within about 5,000 blocks of spawn, counting every storey, the nearest in the first band with its keep at
(264, 402, -2698); `SkyCitadelTests`, a
`StampGateTests` row; `visual-examples/sky-citadel.json` (`VOXEL_TIME=147`) films the keep, a bridge and the vault.

### The sky people's homes

The people who built on the sky islands are gone, and their homes still work: a hearth burns, a windmill turns, beds
grow. Nothing explains it and nobody lives there. `WorldGen/Sky/Homes/` (tuning `SkyHomeConfig`, stage `Homes` after the Lost Gardens, switch
`SkyHomes`, Dynamic worlds only, cached, reset by `WorldSeed.Apply`).

**Buildings** are `skyHome` templates (`structures/sky_*.json`), drawn by `tools/build-sky-homes.py`, which knows the roofs:
the round `sky_lodge`, the three-tiered `sky_hall`, four small homes (`sky_home_mill`, `_potter`, `_gardener`, `_tea`), the
`sky_cliff_house`, the `sky_pavilion` with its bell, the `sky_gate`, and a hamlet's `sky_garden`, `sky_yard` and
`sky_lantern`. The way in is on the south side. Beside the usual fields one names its `foot` (the block built down to the land
under every solid cell of `footLayer`, default the lowest) and its `entrance` (`[x, z]`, the column its path begins at), kept
in `HomeSpec`. The beds of `sky_garden` and `_gardener` grow foxtail millet and tea beside a little wheat and barley, each
with a drying rack under the open sky. The
tea house's `sky_tea_chest` always holds dried tea (`loot/sky_tea.json`). Every other home holds a `sky_home_chest`; the hall and the cliff house a `sky_heirloom_chest`, and two more are
hidden: under the carved tile behind the hall's hearth and under the stone below the bell. The mill is the only powered
set: a windmill, a shaft and a quern, found running because `PowerManager` sweeps loaded chunks.

**Cells.** `SkyHomes` gives every column cell of `HomeCellBlocks` one lone site (`SkyLoneHomes`: by `ShrineShare`,
`CliffShare`, `HallShare` and `LodgeShare` a pavilion and its gate, a cliff house, a hall or a lodge first, else a small home)
and every cell of `HamletCellBlocks` one hamlet (`SkyHamlets`), on any island at any height. A site lies whole inside its cell,
so a column asks one cell of each kind. A search tries rolled spots on the islands in a rolled order, so nearly every cell is
filled. `SkyHomeSearch.IsFree` keeps a site clear of ruins, waystones, citadels and gardens; islands with a lake or an orchard
are passed over, and a lone home yields to a hamlet.

**Ground.** `SkyHomeLand` reads the bare island (a landmass too), never its flora. `SkyHomeBuilder.TryStand` puts a building on
the highest land under it, at most `MaxFoot` over the lowest, and never where land beside it is higher than its floor.
Paths change height one block at a time with a brick stair at each climb, built up over falling land and cut into rising
land; the first column outside a door never climbs. A hamlet is a paved yard round an open fire, a gate on one side with the pavilion beyond it, three to five homes facing
the yard from the height of their own land (`HamletMaxRise`), beds and lantern posts. `SkyCliffHouses` walks to a rim whose top
holds the landing, with rock behind the back wall (`CliffBackShare`) and only air under and before the room.

**One rule.** `SkyHomeSite.CellAt` answers the stamp and any point query: a building's own cell, else its foot, else the path.
`SkyHomes.Covers` keeps plants, vines (`SkyIslandGenerator`) and trees and balancing stones (`SkyTreeSpace`) out, `SkyHomes.Meets` the clouds. The sites read
only islands and other structures, never flora, so nothing asks in a circle.

`/locate sky_home` and `/locate sky_hamlet` (`StructureLocator.TryFindSkyHome`) land on the path and in the yard. A shrine fox is
tried at a pavilion or gate near the player first (`FoxPlace.TryAtShrine`). Tests: `SkyHomesTests`. Every
chest, hearth and bed is reached on foot. `visual-examples/sky-homes.json` films
every building on a test stage, `sky-hamlet.json` the ones in the world.

### Strange islands

The reason to climb up there: an island that is **hollow**, one with a **grove hanging** under it, one whose pond **spills over
the rim**, one with **platforms** the sky people hung under it, a large one with a wide **waystone terrace**. `WorldGen/Sky/Wonders/` (tuning `SkyWonderConfig`), Dynamic worlds only. Each is a feature of an organic island
(`SkyIslandFeature.Hollow/Grove/Falls/Platform/Terrace`, see "Sky islands" in `content-blocks-items.md`), so an island has at most one and none
stands on an island with a home, a citadel, an orchard or a lake; one that rolls a sky ruin refuses it too. Of the islands of
reach 32 and more about one in eight is hollow and one in eight bears a grove; about one in six of the islands with water on top
spills it. Of those of reach 28 (`HangingPlatformConfig.MinReach`) and more about one in seven has platforms, half of those of `SecondMinReach` two.

**Land first, growth after.** What changes the land goes into the body like any feature (`SkyIslandFeatures.Build`): the room of
a hollow and its openings, the pond and the bed of the stream. Everything else, plants, trees, roots, ledges, water, is a
`SkyGrowth`: a list of cells built whole from the finished land on first use, cached by `SkyGrowths` and stamped right after the
islands over anything not solid. The order is what keeps it from asking in a circle: a body reads only plans, a growth may read
the bodies of other islands, and the homes and clouds may read growths. A growth stays inside its plan's `Radius` in plan and
its `Hang` below, which every query for a box's islands counts in.

- **Hollow** (`HollowCarver`): a room of a few fused ellipses with a level floor, a flared mouth through the flank (never longer than
  `MouthMaxLength`, or it is a tunnel), often a hole in the roof that lets a shaft of light down, sometimes one through the
  belly, and a pool. `SkyRoom` keeps its floor and ceiling, `HollowFloor` dresses it (turf, glowing moss, ferns, mushrooms; in the frost
  its own plants), `HollowGarden` hangs vines, glowing fruit and bellflowers and at `CacheChance` hides a `sky_heirloom_chest`
  behind ferns and vines at the wall farthest from the mouth. A chest is a generated block like any other, so its loot rolls on the
  authoritative side.
- **Grove** (`HangingGrove`): trees of the surface's species grown in the mirrored air (`GroveSpace.Mirror`), their links turned over,
  so felling and leaf decay treat them as any tree; great roots, curtains of climbable vines, lights. A root climbs over the rim with
  strands beside it down to a ledge, and root bridges with steps of at most a block lead on from ledge to ledge.
  Its pods are the wild harvest's own (`SkyHarvest.LanternPod`), so they are picked and ripen again;
  they light nothing, which bellflowers and glowfruit do.
- **Waterfall** (`FallDigger`, `SkyFall`): the pond stands at the lowest ground round it, the stream's bed never climbs, and of
  the places tried the one with the longest free drop wins. The pond is ordinary water, stream and fall are `skyfall`, a still
  fluid that frays (`flow.frays`): nothing spreads, whatever is broken beside it. The fall ends `FallClearance` blocks over any
  land below. Its look is in "Fraying falls" in `rendering.md`.
- **Hanging platforms** (`Platforms/`, tuning `HangingPlatformConfig`): what the sky people built of cedar, slate and skystone brick, held by
  ropes or chains. `HangingSiteSearch` looks on the finished land for a `HangingSite` (kept with the body, `SkyIslandBody.Platforms`): a
  floor in the open air with rock over all four corners and at most `MaxStrand` blocks over it, and a way down. The way is a rope from a
  jetty's gallows past the rim to a landing at the floor's edge, or one through a shaft of one column with a well head
  (`PlatformWay`). The shaft is the only land it digs. `HangingStyle` lists the nine designs: plank deck, brick terrace with beds, tea pavilion,
  hut with a bed, two decks joined by a stair, round dais with a fire, mooring with a crane, a broken deck, and the three by three
  lookout where nothing bigger fits. `PlatformKit` lays the cells in the site's own (u, v); its strands climb from a post to the rock
  they meet, so they follow whatever the underside is, and it cuts the island's vines short of what is built. Lanes (`KeepLane`) keep the
  way in and a chest's front free. A chest stands on about two in five, the sky homes' own tables, a few the heirlooms'. Clouds and trees
  keep out of them (`HangingPlatforms.KeepsClear`), islands below are spaced from them by the plan's `Low`, and hostile
  sky mobs rarely spawn near them, as near a home. **To add a design**: a `HangingStyle` before `Lookout`, its size in `HangingMeasure.Of`, a
  builder in `HangingPlatforms.Build`. A stage that builds a new body after `SkyIslandFeatures.Build` has to carry `Platforms` over.
- **Waystone terrace** (`Platforms/Terrace/`, the terrace section of `HangingPlatformConfig`): one wide place of the same people under an
  island of `TerraceMinReach` and more, a `HangingSite` of the style `WaystoneTerrace` found, hung and reached like the platforms. It is rolled
  (`TerraceChance`) only where the shared feature roll gave nothing, so it takes no other feature's island, and not at all with the
  waystones switched off; an island that refuses it stays plain. `TerraceRoom` moves the floor to a row that keeps both halves of the
  waystone in one chunk and finds the `TerraceWing`s, two or three smaller decks (tea, lookout, garden, sleeping nook) on their own
  levels, a stair or bridge away from every side but the way's; one holds the terrace's only chest. `TerraceDeck` lays the main deck, its
  hung posts, beams and gate, `TerraceWings` the smaller ones, `TerraceShrine` the shrine: a slim one with a lantern room and a second roof,
  or a broad one under a single roof, on a stone base with the waystone (`waystone_sky`) in the middle and the ground round it free,
  so `WaystoneArrival` always finds its floor. The waystone is an ordinary one: discovered, named, mapped and broken like any other. No cave opens
  beside a terrace (`SkyCaveConfig.TerraceClearance`), and no hostile mob spawns on one (`HangingPlatforms.IsOnTerrace`).

`/locate hollow_island`, `hanging_grove`, `sky_waterfall`, `hanging_platform` and `waystone_terrace` (`SkyWonderSites`, the distance counted in
height too) land in the mouth, on the first ledge, on the bank beside the lip, on the floor and before the waystone. Tests: `SkyWonderTests`;
`visual-examples/sky-wonders.json` films the first three (`VOXEL_TIME=294`, and 1494 for the night in the hollow),
`hanging-platforms.json` five platforms, `sky-waystone-terrace.json` two terraces.

### Sky caves

Most great islands and some of the middle ones have caves, `WorldGen/Sky/Caves/` (tuning `SkyCaveConfig`), Dynamic worlds only.
They are no feature: `SkyIslandBodies` carves them last (`SkyCaveCarver.Carve`), out of the finished land, whatever that carries, so
all sizes are asked of the built body and none is assumed. `Body.Caves` (`SkyCaves`) keeps every floor and ceiling.

- **What rock they take** (`SkyCaveRock`): a lattice of the places a floor may lie at, with `Base` rock under it and `Roof` over its
  headroom, the biggest joined part of it. The final cut (`SkyCaveCuts.Split`) keeps `Roof` over every cave but at an opening, so
  whatever stands on the island keeps its ground, and no way out comes near water. An island too thin has no caves.
- **The system**: one to three chambers by reach, set far apart and at different depths, joined by winding ways
  (`SkyCavePaths`), with mouths in the flank, often a way that climbs out onto the land, a hole in the belly (not where something
  hangs under the island) and one in the roof. By hash and biome it is a `WindTube`, a `Fissure` (high, narrow, closing upward), a
  `Cavern` (low and wide, with pillars) or a `CrystalPocket`; a chamber of another kind may be a pocket. **Every floor is walked before
  the caves are kept** (`SkyCaveWalk`): a chamber not reached from the mouth in steps of a block refuses them, and another
  try is made (`Attempts`).
- **What is in them**: `SkyCaveFloor` dresses the floor (turf where daylight reaches in, bare skystone with rubble, gravel or smooth stone, glowing
  moss, ice and frost stone in the frost highland) and `SkyCaveGarden`, a `SkyGrowth` joined to the feature's, hangs vines and
  a few lights, sets sapphire in the pockets and at `CacheChance` a `sky_heirloom_chest` in the deepest chamber. Pools stand
  at the lowest floor round them. Sapphire is the only gem: the sky has no ore.
- **Nothing spawns in them**: "Spawning" of the sky mobs in `realm-mobs.md`. No tree roots on a cave's floor either.

`/locate sky_cave` lands just inside a mouth. Tests: `SkyCaveTests`; `visual-examples/sky-caves.json` films them.

### The sky's wild harvest

`SkyHarvest` (tuning `SkyHarvestConfig`, Dynamic worlds only) is asked by `SkyCover` at two cells of an island column: over
turf (never bare rock, gravel or water), before the other plants, for a clump of `wild_millet` (centers in the meadow) or a knot of `tea_bush` (any
biome), both `PlantClumps`; and right under a bottom where no vine hangs, for a `hanging_lantern_pod` on one column in `PodRate`.
What the plants give: "The sky's harvest" in `content-blocks-items.md`.

### Buried dungeons

A **buried dungeon** is a room-set layout sunk under the ground and reached down a rope shaft from a building on the surface
or through a tunnel from a door in a slope, one kind per `assets/data/dungeons/<name>.json` (`DungeonLoader` into `DungeonRegistry`, `Content/Dungeons/`, after the
structures; errors name the file): `set` (a room set, see "Room sets"), optional `heart` (a room of the set laid first at the
bottom floor's center: the relic chamber), `cellShift` and `chance`, optional `biomes`, `floors` `[min, max]`, `maxRooms` per
floor (bottom first), `maxExtent`, `cover` `[min, max]` (rows of ground over the top ceiling at the way in) and its access
(`Content/Dungeons/DungeonAccess`): a **shaft** (`ShaftAccess`: `entrance`, a template of kind `entrance`, odd and level like a
surface ruin, whose center column holds a solid cell over open rows above its ground layer, the rope's anchor, the
`shaftWall` and `shaftRope` blocks, and an optional `linkOutposts` share of the abandoned outposts the same shaft also drops
into, see below) or, given an `adit` object, an **adit** (`AditAccess`: `maxLength`, `lining`, `beam`, an
optional half-block `step` that makes the tunnel climb a row every two cells, a two-cell `door`, and an optional odd `width`
(1..7, default 1) and `height` (3..8, default 3) of its passage), and optionally a `mapIcon` (`assets/textures/ui/map/<icon>.png`, refused
when missing) with its `mapLabel`: a place to be conquered, marked on a player's map once they come near (see "Dungeon
marks" in `player-systems.md`), and optionally a `banner` (`title`, `icon`: `assets/textures/ui/dungeons/<icon>.png`, refused
when missing, `color` [r, g, b]): how the HUD's strip shows it to a player inside; without one it has none (see "Dungeon
strip" in `player-systems.md`). `DungeonPlacement` (`WorldGen/Structures/Dungeons/`,
tuning `WorldFeatureConfig.Dungeon*`, stage `Dungeons` after the underground ruins and their waystones, before the snow)
hashes one cell per kind (salt: a stable hash of the file name), rolls the floors and grows the layout
(`RoomLayoutBuilder`, the heart first, refusing a layout under its minimum floors); the way in leads into the **entry room**,
the top floor's room farthest from the heart (so it never opens into the heart while another room stands on that floor),
whose inside center must lie under an allowed biome. A shaft drops over that center, and the site stands only where the
entrance finds a surface ruin's ground there (`RuinPlacement.TrySurfaceGround`). An adit needs dry ground there and a tunnel
(`AditTunnel`): from the middle of one of the room's walls straight out at its floor, climbing with a step, to the first
column whose ground lies at or under the floor of the mouth cell before it (so the door opens flush onto the surface, never into a ground cell), within `maxLength`, crossing no room with its passage or side
walls and opening onto dry ground, the shortest of the four directions (`DungeonSite.Tunnel`). So an adit dungeon stands only
under a slope. Every sampled
column over the rooms keeps
`DungeonMinCover` rows of ground over the top ceiling (no room breaks out of a hillside), the bottom stays
`DungeonBarrierMargin` over the barrier and no owned volcano box meets it. A cover whose rooms (and the rock up to the
ground) would meet a chamber cave (`Caves/ChamberClearance`) gives way to the next one the hash picks in the kind's range,
so a dungeon stays sealed in rock. `DungeonGenerator.CellAt` is the one cell rule the
stamp and any point query share: the tunnel's cells first (its `width` by `height` passage lined on every side, posts and a
cross beam every four cells, a half step across each odd cell of a climbing one, the room wall cut across the passage as high as
the set's doors, the mouth a door on its axis in a lined front), then the rope down the shaft's center from the anchor to the lowest open cell of the room under it, the
entrance's own cell and the lining ringing the shaft from the top ceiling to the ground, else the layout's cell. A shaft-reached
set's rooms should keep their center column clear, since the shaft may drop into any of them. Cached per (kind, cell); worldgen
only (`DungeonTests`, a `StampGateTests` row).

The **sunken catacombs** (`dungeons/catacombs.json`, cell 512, chance 0.5, two to four floors) are the first: the `catacombs`
set (`catacomb_niche_hall`, `_ossuary`, `_crypt`, `_stairs`, `_crossing` and the heart `catacomb_reliquary`, six rows each)
under `catacomb_entrance`, a small stone crypt house; stone-brick halls of bone niches, bone banks and slab-lidded sarcophagi,
`catacomb_chest`s (`loot/ruin_catacomb`, nesting `ruin_underground`) in the crypts, and in the reliquary, lit by four lanterns
on its dais, the `reliquary_chest` (`loot/catacomb_reliquary`): always the **Saint's Knucklebone**, an
epic-to-legendary accessory (more health, more damage to the undead) found nowhere else, over two crypt hauls. About one in
eight 512-block cells holds them on the default seed, the nearest 300 blocks out; `visual-examples/catacombs.json`
(`VOXEL_TIME=147`) films the four-floor one at (-654, 13, 398): the entrance, the top room under the rope and the reliquary.

The **deep forge hall** (`dungeons/deep_forge_hall.json`, cell 512, chance 0.6 of the cells under the scorchlands (`charred`) and the frozen lands, its only biomes, one or two floors) is the smith-folk's
halls 30 to 48 rows under `forge_hall_gate`, a squat stone gatehouse banded in slag brick, reached down a long rope in a
stone-brick shaft: the `forge_hall` set (seven rows tall: `forge_hall_great`, a pillared great hall with lanterns and two long
tables; `_smithy`, two cold bloomery shells and two real anvils; `_store`, piles of copper, bronze and tin ingots in the corners (see "Ingot piles" in `content-blocks-items.md`); `_passage`;
`_stairs`; and the heart `forge_hall_vault`) in stone brick with slag-brick floors and bands. `forge_hall_chest`s (
`loot/ruin_forge_hall`: `ruin_underground`, ingots and coke, now and then a bronze tool head) stand in
the smithies and stores, and the vault's `forge_vault_chest` (on a plinth set with a gold, an iron, a copper and a tin block) (`loot/forge_vault`) always holds the **Forgefather's Signet**,
an epic-to-legendary ring (more damage and mining speed) found nowhere else. Every room is webbed (cobwebs in the ceiling
corners and along the top row) and holds spider egg sacs on the floor corners (`spider_egg_sac`, which hatch spiderlings
when broken, landed on or lingered beside, see "Spider dens"). About 15 to 20 stand within 7,000 blocks of the origin, the default seed's nearest at (-836, -1269); `visual-examples/forge-hall.json` (`VOXEL_TIME=147`) films its gate, the room its rope drops into and
the vault.

The **goblin hideout** (`dungeons/goblin_hideout.json`, cell 256, chance 0.6, one floor, under forest, taiga, steppe,
savanna, jungle or frozen hills) is an adit: the `hideout` set (`hideout_bunks`, `_den`, `_store`, `_passage` and the heart
`hideout_stash`, six rows each, so four open rows, seven to thirteen wide, joined by 3x3 doors: dirt walls flecked with
cobblestone, plank floors, corner posts, lanterns overhead) reached through a three-wide, four-high climbing plank tunnel from an
oak door in the slope (`oak_planks_slab` steps). Its bedrolls are soft (`solid: false`) sleeper beds
(see "Sleepers" in `entities.md`): bunks and the den hold `goblin_bedroll`s (a goblin each), the stash three
`chieftain_bedroll`s (a chieftain each) round the `hideout_stash_chest` (`loot/hideout_stash`: two hideout hauls,
copper and gold, half the time a chieftain's piece, one in ten an `alloy_crucible`); the other chests are `hideout_chest`s (`loot/ruin_hideout`, nesting
`ruin_surface`). About a third of its rolled cells hold one on the default seed, the nearest some 250 blocks out;
It is mapped (`mapIcon` `hideout`, a mound with a door, `tools/generate-dungeon-map-icons.py`).

The **collapsed mineshaft** (`dungeons/collapsed_mineshaft.json`, cell 256, chance 0.35, one floor of up to five rooms, any
land biome) is a shaft: the `mineshaft` set (`mineshaft_landing`, `_drift`, `_bend`, `_cavein` and `_vein`, seven
wide and six rows (four of them the timbered passage, the top one the lintel beams), each a block of stone with its timbered passage carved through it: framed drifts, a gravel cave-in with a
crawl over it, and the vein face of coal, hematite and tin with the miners' `outpost_chest`) under `mineshaft_headframe`, four
timber posts over the shaft's hole in a plank deck, a beam frame resting on their tops and crossed beams from its sides to the center plank block, the shaft lined with planks. No ladder block exists, so
the rope is its ladder. Its `linkOutposts` (0.4) lends the same shaft to the abandoned outposts (**OutpostShafts**,
`WorldGen/Structures/Dungeons/`, stamped in the dungeons' stage after the outposts, Dynamic worlds only): an outpost rolling
it (salt 0x5E83) gets the shaft halfway out from its hall's center, in the first of eight hashed directions whose column
(with its ring) keeps off the huts and timber props, the rope hung from the headframe to the hall's floor, the lining run
through the rock over the hall's ceiling and never across its open air (`DungeonGenerator.ShaftCell`, shared with the
dungeons' own shafts), and none when the headframe finds no surface ruin's ground or the hall's top lies deeper than
`DungeonOutpostShaftMaxDepth` (60) under it. About half the rolled cells hold a mineshaft (the nearest some 220 blocks from
spawn) and an outpost link lies 160 blocks out; `visual-examples/mineshafts.json` (`VOXEL_TIME=147`) films a headframe, the
drift at the foot of its rope, a linked headframe and its rope hanging into the outpost's hall.
`visual-examples/goblin-hideout.json` (`VOXEL_TIME=147`) films the one at (-122, -337): the door, its pin on the [M] map,
the tunnel, the stash's chieftains asleep and then waking to a player on foot.

### Jungle shrines

A **jungle shrine** is the short dungeon that leads from the jungle down into the underground jungle (Dynamic worlds only): a stepped
shrine on the surface, stairs and three to five rooms, and a lower shrine with a waystone that opens onto a hall's floor. Everything is in
`WorldGen/Shrines` (stage `JungleShrines`, tuning `Config/JungleShrineConfig`) and `Simulation/Shrines`.

**Placement.** One shrine at most to a square of `CellHalls` halls to a side (1,440 blocks), about one to a jungle of normal size.
`ShrinePlanner` plans from the bottom up: a place in a hall's wall with open, walkable floor before it (`ShrineGate.PlacesIn`), from its back
door the way up (`ShrineRoute`), and the surface shrine over the end of it. `ShrineRoute` climbs flight by flight toward a level, dry place
found beforehand (`ShrineLand.LevelPlaces`), asks for the ground of every piece as it lays it (`ShrineLand.Holds`: rock that no hall opens,
`Cover` blocks of it under the ground and under the bed of any river, lake or gorge, clear of every other piece) and steps back when it is
stuck. So a finished way is whole, and a square where no way finishes has no shrine. Both ends must be in the Jungle biome itself: the halls reach
under Charred land too. A plan costs about 0.7 s and up to 5 s, once a square, in whichever worker asks first.

**It is asked first.** The verdict reads the land's own pure functions only (`LandHeight`, `RavineDepthAt`, `TerrainCanyons.DepthUnheld`,
`WaterBodies.PotentialLevel`), never a finished column or anything that asks `FeatureExclusion`: those ask for the shrine, and the question
would never end. Everything else gives way to it: `FeatureExclusion`, `ChamberClearance.Meets` (dens, outposts, ruins, dungeons), the
railways, the canyons, the lava lakes and the jungle's trees below. The land is leveled under the temple through `TerrainGenerator`
(`JungleShrinePlacement.Shape`), so the far LOD agrees.

**One plan, cut at the chunk borders.** `ShrineCanvas` holds the cells of the whole shrine, walls first and then what is open in them, and
`Freeze` packs them by chunk; `JungleShrineSite.Stamp` copies a chunk's part. Every open cell has a locked wall round it, whatever the way
runs through.

**Looks.** One to three tiers (`ShrineTempleShape`), a closed chamber or an open one on pillars, about half of them with one corner fallen in.
Blocks: `shrine_stone` with its cracked, mossy, carved and fret kinds, stairs, slab and pillar, all craftable from stone bricks and a vine
(recipes `shrine_*`), and `strangler_root` and vines hung over them. The block tiles in `textures/blocks/shrine/` are hand-painted.
`tools/generate-jungle-shrine-art.py` generates the strangler root, jungle waystone tiles, bowl and bolt models and map icon. The carved stone has masks on
two sides and serpents on the other two; its stage is the way it is turned (`stageFromLook`: a serpent toward whoever places it), and
`shrine_stone_carved_mirrored` has the serpents looking the other way. `ShrineCarvings` turns every one worldgen sets, the same for all four
facings: a mask in the middle of a row, the serpents beside it looking in to it, so the two at the foot of the stairs look at each other.

**The way down.** Up to three rooms of dart masks, spikes or a nest (`ShrineRooms`), then the puzzle room, the doors, the treasure room, doors again
and the waystone's room in the lower shrine. The doors on both sides of the treasure open together.

**Forcing it from below** (`Simulation/Shrines/DoorBolt`). The middle of the lower door holds a bolt (`shrine_door_bolt`, `ShrineFeatures.Bolt`). A
click heaves it up a notch (its stage), at most one every `HeaveSeconds`, and past the last notch the shrine opens just as the bowls open it. Only the
lower door has one, so it is reached from the lower shrine alone. A shut door from a chunk saved before there were bolts gets one when a player comes
into the shrine (`DoorBolt.Fit`).

**The puzzle** (`ShrineNumbers`, `Simulation/Shrines/ShrineBowls`). Three offering bowls stand in a row, each under a tablet with its number (a
dot is one, a bar is five). A click on a bowl passes one stone to the next bowl, a sneaking click to the one before. Stones never enter or leave the room and there are as
many as the numbers add up to, so it can be solved from any state. The carved legend on the wall across from them shows the rule without a word. If
a bowl's cell was changed by anything else, the count is put right before the next stone moves.

**Living side.** `JungleShrineManager` (built by `World`, ticked from `MobDirector` on authoritative worlds) keeps a `JungleShrineRecord` per
shrine somebody came near. It passes the stones, runs the dart masks and spike tiles by the pyramids' rules (`Simulation/Traps`,
`TrapConfig`), raises a nest's beasts once when a player comes within `WakeBlocks`, and when all bowls are right or the bolt is up marks the shrine opened and
sinks its doors row by row (a chunk that was not loaded then is caught up when it is). **The lock:** every `siteLocked` block of it is
unbreakable until then, its waystone too, which works for travelers all the same. Records are saved (`StationSaveData.JungleShrines`: opened, woken
nests) and the opened shrines' boxes ride the station snapshot (protocol 268), kept by `OpenedSites`, which the pyramids use too. A client only
claims the click on a bowl or the bolt (`TryUse`); the server's replay of it decides, and the bowls' and the bolt's states come back as ordinary cells. No hostile mob
spawns inside by itself (`MobCaps.AllowsNaturalSpawnAt`), and no dinosaur within `DinosaurSpawnConfig.ShrineClearBlocks` of the lower building.

**Loot.** `shrine_room` in the side rooms and `shrine_treasure` in the treasure room: gold, gems, an orb or a focus ring, a rare trinket, the
jungle's seeds and food, and one time in twenty-five the giant banana peel. The step under its chest is laid with blocks of one metal a shrine
(`ShrinePalette.HoardMetals`: gold, silver, copper or bronze). Urns and pots hold little (`shrine_rubble`).

**Finding one.** `/locate jungle_shrine` (`StructureLocator.TryFindShrine`, in the background) and the map mark (see "Dungeon marks" in
`player-systems.md`). Tests: `JungleShrineTests` (the way can be walked, and only through the doors; whole in its chunks),
`JungleShrineManagerTests`. Scenarios: `visual-examples/jungle-shrine.json` and
`jungle-shrine-bolt.json` (the carved pairs and the bolt; both `VOXEL_TIME=147`, seed 1337).

### Desert pyramids

A **desert pyramid** is the desert's landmark dungeon (Dynamic worlds only): a stepped pyramid 80-110 blocks across,
half sunk in a dune bank on one side, a pillared portico before its entrance, and a generated dungeon inside.
`WorldGen/Pyramids/PyramidPlacement` (stage `Pyramids`, tuning `Config/PyramidConfig`) hashes one candidate per
`CellBlocks` cell (salt `0x5E88`) and judges the site once (cached, `WorldSeed.Apply` resets it): outside the spawn
clear, the footprint all desert and dry land, its apron (`ApronCheckBlocks`) mostly so, the ground spread within
`MaxGroundSpread`, the summit under the cloud slab, clear of ergs and volcano guards, reading only
`TerrainGenerator.LandHeight`. Every other surface writer (battle towers, wells, skeleton camps, ruins, water) keeps off a
site through `FeatureExclusion`, and nothing underground stands anywhere under its reach box at any depth: the underground
ruins and their waystone crypts (`RuinPlacement.TryUndergroundOrigin`), the outposts (their whole `OutpostConfig.Reach`),
the railway's stations and lines and the spider dens all ask `PyramidPlacement.Meets`, so the pyramid's own waystone is the
only one in or under its box and nothing cuts into its rooms. The order is one way. The pyramid's mass shapes the column heights, so the far LOD
draws it. `PyramidShape` is the stepped mass, the gatehouse (a solid front up to the lintel behind the porch, so no ground shows in the entrance of a sunken pyramid), the dunes and the portico; `PyramidCells` the one cell function the chunk
stamp and every point query share (the stamp tests only the rooms and links whose footprint meets the chunk;
`PyramidLayoutTests` checks the two agree across every seam).

**Dungeon.** `PyramidLayoutBuilder` lays out three upper levels of a 3 x 3 grid of rooms as a randomized spanning tree
(Kruskal, horizontal links first, one spiral stair, `PyramidStair`, per pair of levels) plus `ExtraLoops` spare links;
the main path climbs from the entry, crosses the first floor and comes back down the long stair to the crypt: the
antechamber, the burial chamber with the pharaoh's throne, its sarcophagi and braziers by the doorway and the dais, and the treasury behind a seal. Room kinds
(`PyramidRoomKind`, cells in `PyramidRoomCells`): entry hall (with the waystone, below), pillar hall, tombs with sarcophagus pairs and a chest,
collapsed passage with sand piles, gallery over a pit, treasure niche behind a false wall (`pyramid_false_wall`, "Hollow
Pyramid Bricks", a hidden link), false burial chamber on a dais, and the trap rooms (dart hall, spike hall, crumbling floor over spikes, sand trap,
boulder run), each dealt once, on the main path first. The grafted side tombs are **sealed off**: a `Plugged` link
(`PyramidLinkKind`) leaves its passage open but walls the mouth in the host room's wall with one 3 x 3 layer of
`pyramid_bricks_cracked`, a look-alike of the wall with hairline cracks that is not `siteLocked`, so a pickaxe opens it
while the pharaoh lives; it drops a plain brick (`loot/pyramid_brick_rubble`), and the trap tiles likewise drop plain
bricks or tiles, so none of them is an item of its own. **Sarcophagi** are one block two cells long (`sarcophagus` and its
`sarcophagus_foot`, a `sideHalf` pair with `sideHalfBehind`, see `content-blocks-items.md`): `PyramidRoomCells.SarcophagusAt`
writes the head and the foot together or neither (a doorway lane never takes one cell of a coffin), both with the facing
that puts the foot behind the head, and the false burial chamber's empty coffin on its dais is such a pair too
(`DaisSarcophagus`). `PyramidFeatures` finds the sarcophagi with a mummy (stand cells by
`PyramidRoomCells.SarcophagusStandA`; their order is the save id of `PyramidRecord.Risen` and did not change with the
second cell), every coffin's head and foot cells (`Coffins`, a `PyramidCoffin` each), the throne's feet and the seal cells. Chests are `pyramid_chest` sealed by
`LootChestSeal`, tiers `pyramid_tomb`, `pyramid_reward` and `pyramid_treasury` (one guaranteed `sealed_retort` a
pyramid, in the treasury; the desert ring pool `loot/pyramid_rings.json`, mostly the Ring of Dew, see "Chest rings" in
`player-systems.md`, rolls in every treasury and in a fifth of the reward chests). Metal blocks stand beside a treasure niche's chest and in the treasury's
corners: gold by the treasury's chest, elsewhere each pair rolls one of `PyramidPalette.HoardMetals` (gold, electrum, silver, bronze, copper).
`PyramidLayoutTests`: every coffin is a head and a foot joined in whichever of the four directions it lies, every mummy stands at an end of its own coffin, the main path walks through open ways only, every room is reachable, the treasury only through the
seal, several levels, a layout is a pure function of its site, every room off the open ways (but the treasury) opens
through a mineable plug or a false wall and holds a chest, the plug one layer deep with no locked block before it, every mummy and the pharaoh stand in open air on floor,
exactly one retort.

**The waystone.** Every pyramid holds exactly one waystone and no waystone room: `PyramidWaystone` stands a Sandstone
Waystone (`waystone_pyramid`, see "Waystones" in `player-systems.md`) in the middle of the entry hall, straight down the
entrance tunnel, so it is seen from the doorway and its gold runes glow down the dark tunnel to the portico. It stands on a
low dais of carved bricks three wide with a brazier set flush into each corner (nothing in front of the stone hides it),
between two colonnades that run along the tunnel (the entry hall's pillars stand only there, `PyramidWaystone.IsColonnade`,
leaving a lane two wide either side of the dais, so a body two wide, a mob's included, walks round it to every doorway).
Both halves face the way on into the dungeon, toward the doorway the main path leaves the hall by (`PyramidWaystone.WayOn`:
the main path's next room is a grid neighbor of the entry hall, ahead or to one side), which is where a traveler arriving
by it looks, landing beside the dais on that side (`WaystoneArrival`'s look) instead of staring at a blank wall. The dais is one row tall, or two where the
stone on one row would have its halves in two chunks stacked one on the other (`DaisRows`), so one chunk always writes the
whole stone: a world that kept an older chunk of the hall (only edited chunks are saved; an untouched one regenerates
with the new hall) never gets half a stone, and since a waystone is registered only on its first right-click while both
halves stand, no waystone is ever registered that has no block. Neither half is an item and both are `siteLocked`, so
the lock covers the stone like the bricks while the pharaoh lives; after that a pickaxe breaks it into stone bricks and its
record turns lost, as for every generated waystone. Teleporting out of it leaves from the dungeon's start only, and
teleporting in lands there: it shortcuts past no trap, the pharaoh or the seal. No save keys anything to the entry hall,
so the sarcophagus indices, trap records, main path and room order are unchanged. `PyramidFeatures.Waystone` is its lower
cell. `visual-examples/pyramid-entrance.json` films it.

**The mural.** `PyramidMural` sets one painting two blocks wide and two high into the antechamber's far wall beside
the doorway to the burial chamber, in place of that end's brazier and a plain brick clear of the opening: a sandworm rearing out of the dunes at a dragonfly, the hint that a dragonfly's wing calls
it (see "Sandworm" in `tower-and-bosses.md`; the worm comes after the pharaoh on the ladder). Its quarters are four plain
`siteLocked` cubes, `pyramid_mural_top_left` and so on, each showing its quarter on all four sides; which stands where follows
from the site's facing. Mirror each quarter horizontally for the side UVs after splitting the 64 × 64 painting.
`visual-examples/pyramid-mural.json` films it.

**Finding one.** `/locate pyramid` and the pyramid map (see "Tower, volcano and pyramid maps" in `player-systems.md`)
share `StructureLocator.TryFindPyramid` over `PyramidPlacement.TryFindNearest` (within `PyramidConfig.LocateRings` cells,
nearest first, skipping what an imported map covers). It names the mouth of the entrance tunnel and lands on the approach
before it; both search in the background and refuse outside Dynamic worlds.

**Living side.** `Simulation/Pyramids/PyramidManager` (built by `World`, ticked from `MobDirector` on authoritative
worlds) keeps a `PyramidRecord` per visited pyramid: raises the pharaoh on its throne, wakes sarcophagi as players come
near, runs the traps (`PyramidTraps`: dart, spike, crumble, sand, boulder; each with a tell, set off by a player's step,
hurting mobs caught in them too; writes through a `TowerBlockWriter`; every stage sounds through
`PharaohFightHooks.PlaySound`, the `trap_*` groups and `boulder_burst`, sent to the players near) and their darts, and on the pharaoh's death marks
the pyramid conquered and clears the seal.

**The fight for the burial chamber** (`PharaohFight`, one per record while it runs, tuning `PharaohFightConfig`). It begins
when a living player not in flight stands in the chamber clear of its doorway, or strikes the seated pharaoh (which only provokes it) from
elsewhere indoors. Everybody else living inside the pyramid (`BurialChamber.IsIndoors`: a room or a passage, not the steps)
is a fighter too. All of them watch one scene (`PharaohSceneShots` on `World.Stage`, see "Scenes" in `player-systems.md`):
the slab coming down, the push along the hall to the dark throne, the rise from low before the dais. In its first black
moment they are brought beside the one who entered (`PlayerCarrier`) and the slab shuts the doorway; then its eyes light
(`Pharaoh.Stir`) and it rises (`Pharaoh.Wake`). Until nobody watches any more it is held (`Pharaoh.IsHeld`); once
everybody skipped, what is left happens at once. While the slab is down `KeepApart` puts a fighter who got out (a waystone,
a respawn elsewhere) back in and anybody else who got in (a late joiner) out into the antechamber, and `/tp` over it is
refused (`PyramidManager.RefusesTeleport`). A player in flight passes through walls and is neither taken in nor held. The
fight ends with the pharaoh's death, or `EmptySeconds` after the last fighter died or left: the pharaoh is then set aside and raised
whole on its throne, and the next step in starts it all over; sarcophagi its crook woke stay risen.
*The slab* (`ChamberSeal`): nine `pyramid_slab_*` cells in the middle of the three-deep doorway, written at once and kept
standing, opened row by row as the slab is seen to rise. The six textures form one symmetric 96 × 96 scarab.
Store its left column in `pyramid_slab_edge*` with the wing tips on the left. The near and far models mirror
the edge UVs so the wings join the middle from either side of both doorway orientations.
It never reaches a save: `Chunk.TakeSnapshot` writes a `fightSeal`
block as air (`FightSealFilter`), and the fight is not saved either, so a player who loads inside starts it again. Its
slide, sand, dust and jolt (`Effects/Pyramid/ChamberSealEffects`, drawn by `SealSlabPass`) follow from the cell changes alone,
on a client from the journal; its cells are in `SwingingCells` meanwhile. Tests: `PharaohFightTests`,
`PharaohFightServerTests`; film `visual-examples/pyramid-pharaoh-rise.json` (`VOXEL_TIME=147`).

**Worlds from before the two-cell coffin** hold two head halves back to back
in chunks generated then: `PyramidManager.JoinLooseHalves` turns the second into the foot the first time a player comes
near the pyramid (through the `TowerBlockWriter`, so it is journaled and reaches clients; only a cell pair still exactly
as generated is touched, so a coffin a player placed there is never mistaken), after which it breaks and drops as one.
A lone head half a player placed by hand before the change stays a short coffin and drops one sarcophagus
(`SarcophagusTests`). **The lock:** every `siteLocked` block (the pyramid's bricks, tiles,
pillars, sarcophagi, seal, hatches and trap blocks) is unbreakable while its pharaoh lives
(`ChunkManager.SiteLock` = `PyramidManager.IsLocked`, read by `ChunkManager.IsUnbreakableAt` and the look label, which
reads red), except one a player placed there (see "The rules until it is conquered" under "Lost Gardens"), decided by the
record, never by rewriting blocks. The treasury's chest is barred as long (see "Barred chests" in `player-systems.md`); the
tombs' and the reward rooms', which nothing locked guards, never are. Records are saved (`StationSaveData.Pyramids`: conquered,
sprung traps, risen sarcophagi) and the conquered pyramids' boxes ride the station snapshot, so a client (which has no
seed) is locked everywhere outside a mirrored conquered box (`PyramidManagerTests`,
`GameServerTests.AConqueredPyramidOpensForEveryClientIncludingOneThatJoinsLater`). Natural spawns are refused inside a
pyramid (`MobCaps.AllowsNaturalSpawnAt`); only its own mummies live there (ambient cave bats still flit through). The mobs
are in "Desert pyramid mobs" in `realm-mobs.md`; the map mark in "Dungeon marks" in `player-systems.md`. Scenarios
(`VOXEL_TIME=147`, seed 1337): `visual-examples/pyramid-rooms.json` (the pyramid from afar, each room kind, each trap going
off), `visual-examples/pyramid-plug.json` (a cracked-brick plug beside the wall, mined open while the pharaoh lives, and
the wall beside it holding) and `visual-examples/pyramid-fight.json` (the floor refusing a pickaxe, the pharaoh risen after its scene, its
combo, cracking mask and death, then the floor mined), `visual-examples/sarcophagus-tomb.json` (a tomb's coffins, one from
above, the false burial's, mummies rising) and `visual-examples/sarcophagus.json` (one set down by hand on a test floor:
its pop, every side, in hand and in the inventory, the cracks from either half, the one drop). `visual-examples/pyramid-entrance.json` films the
waystone: the portico with the runes' glow down the tunnel, the view from the doorway, the hall entering and from its far
end, the dais, its discovery and the map, then a second pyramid's north face, its stone and a trip back with the arrival
view; `pyramid-entrance-east.json` (`VOXEL_SEED=7`) and `pyramid-entrance-west.json` (`VOXEL_SEED=271828`) film the other
two faces and a doorway.

### Lost Gardens

A **Lost Garden** is the sky's hardest dungeon (Dynamic worlds only): a wooded hill some 140 blocks across and 30 to 45
tall that runs out into the island's own slopes, on about every second great sky landmass, and an abandoned, overgrown dungeon of three
floors inside it. `WorldGen/Garden/` lays it out and stamps it, `Simulation/Garden/GardenManager` keeps its rules, tuning
`Config/GardenConfig`. Its own blocks are the `garden_*` set, resolved once in `GardenPalette`.

**Site.** `GardenPlacement` (stage `Gardens`, salt `0x5E89`, cached, reset by `WorldSeed.Apply`) rolls each landmass cell and
set once (`Chance`; a cell that rolls none costs that one hash), then judges up to `SpotTries` hashed spots on the landmass:
meadow in the middle and on a ring round it, `CoastClearBlocks` in from the coast, on a natural plate whose base leaves room
in the band for the hill above and the boss hall below (the ground may move `MaxBaseShift` rows). The order is one way: a
site reads the landmass's natural columns only (`SkyLandmasses.TryGetNaturalColumn`), and everything else asks the garden.
Drifting islands keep off through `SkyLandmasses.Crowds`, sky
ruins and their waystones through `Covers`, and a citadel drops a bridge that would meet one (`Meets`). The
ordinary sky trees grow on the hill, as a forest, and keep clear of its mouth and bare rock (`TreeChanceAt`). The mouth faces the
first hashed side whose land the garden is merged with.

**It brings its own land.** A natural plate's peaks are far too low, so `GardenShape.ShapeColumn` puts a round plate of its
own (rim 72 to 79 blocks out, a keel `KeelDepth` deep under the dungeon) and the hill over the landmass's columns inside
`SkyLandmasses.TryGetColumn`. That is the one place, so the stamp, the point queries, the flora and the far LOD all see it,
and a landmass without a garden is unchanged. The hill is a broad back with hashed knolls (`KnollsOf`) whose slopes
run out to a wandering foot, and from `ReliefFromBlocks` out the natural plate's own relief carries them, so hill and island
are one land; any plate at another height keeps an open rift (`MergeBaseRows`). The mouth lies in a level dell. Hill and
keel never lie **under** their least, so `LeastHillRows` and `KeelDepth` hold for
every seed; keep it that way, the cover rule below stands on it.

**Layout.** `GardenLayoutBuilder` is a pure function of the site's hash and ground row, in the garden's own frame (`u` runs
in from the mouth, `v` across; `GardenSite.ToLocal` / `ToWorld`). Floor 1 lies at ground level, floor 2 `SecondFloorDrop`
rows down, the boss's floor `BossFloorDrop`. An upper floor is a hub with the symbol gate over a spiral stair
(`GardenStair`), two to four halls and five to seven rooms, some behind others: always a tree, never a ring. One room of
floor 1 may be a tall climb room (`IsTall`). The boss's floor is a short approach, the hall (38 square, 17 high, six or
eight root pillars) and the treasury. **Nothing may peek out:** a space is laid only where the least hill (or the flat keel)
covers its two shell cells with `CoverBlocks` more on every side; the mouth is the one opening. What later systems read:

- `GardenLayout.Spaces` (`GardenSpace`: `Index`, `Floor`, `Kind`, `Box`, `FloorY`, `CeilingY`, `Purpose`, `GivesKey`,
  `FreeArea`, the floor furniture may stand on), `RoomsOf(floor)`, `HubOf(floor)`, `BossHall`, `Treasury`, `Entrance`,
  `Pillars`, `IsCeilingOpen(u, v)` (where a boulder can fall from) and `Boss` (`GardenBossKind`, told by the emblem beside
  the mouth).
- `GardenLayout.Links` (`GardenLink`: `A` on the mouth's side, `B` behind it, `Kind`, `Facing`, `GateCells`). A gate is
  three by three `garden_gate_leaves` with its kind's heart in the middle (`GardenPalette.GateBlock`). `Puzzle` and `Fight`
  gates open when the room before them (`A`) is done, `Key` takes any small key, `Symbol` every room of the floor, `Boss`
  the boss's death (see "Playing one" below).
- **Keys.** A floor hands out **exactly as many small keys as it has key gates**, at least one. The keys are one shared ring,
  any key opens any lock, so `GardenKeyDeal` locks only a set of doorways that no order of spending can strand the players
  before (`IsSolvable`, every order); purposes that leave none are dealt again. A room hands out its key when `GivesKey`:
  every key room, now and then a puzzle or a fight. `GardenFallsDeal` then hides the key of some floors: it turns a key room
  into a `Falls` room, whose key is petrified until the room's waterfall restores it. Its doorways stay what they were, open
  or locked, so it opens no gate of its own. `GardenSpace.HoldsPuzzle` asks for both kinds of furnished room.

**Cells.** `GardenCells.CellAt` is the one cell function of the chunk stamp and every point query. Walls are earth with
patches of stony earth and cobble and stretches of leaves (`GardenWalls`), two locked cells thick; floors are full turf;
`GardenDressing` adds vines, moss and plants and leaves a puzzle room's middle bare.
`GardenRelief` breaks the flat faces up inside the open space: one surface rule asked at half blocks (swelling, leaning walls,
corners and ceilings rounded into them, low turf mounds, rocks, a root in some corners and across some ceilings), and each
cell takes the nearest of the whole block, slab, step or panel, either way up (`GardenReliefShapes`; the part blocks
`garden_earth_*`, `garden_cobble_*`, `garden_turf_*`). Rock takes the two columns along a wall (one in a puzzle
room and in narrow spaces), so `FreeArea` stays walkable; a puzzle room's and the boss hall's floor stays level, and it keeps
off doorway lanes, torches, a nook's patch, and furniture and statues with the cells beside them. Set a body down in a room
through `GardenRelief.RiseAt`.
`GardenLights` spaces bellflower lamps (`LampSpacing`) and torches (`TorchSpacing`) so that no turf cell is dark; the boss
hall's pillars are strung with glowing fruit (`PillarStringAt`), and lamps hang from its ceiling close under it and low over the
floor by turns (`CeilingLampAt`), over an arena bare but for honey mushrooms. No garden
light may ask for a new light color: `BlockLightPalette` is full. `GardenMouth` is the mossy rock, the leafy arch, the
emblem, the short lit path and the one sky waystone (`WaystoneCell`, both halves always in one chunk).

**Statues.** One stone figure of a player's proportions on a low plinth, reused wherever a garden wants one. Where it stands
and how it was carved is a pure function of the site: `GardenSite.Statues`, part of the furniture (see "Puzzles" below),
lists its `GardenStatueSpot`s (cell, body yaw, head yaw and pitch, `Holds` for arms held out, the `StatueSign` on the
plinth), whose cells are furniture like any other. `QuietStatue` stands one in a `Rest` room, watching its doorway, off the
bench and never before a nook's patch (a room without such a place goes without); **a puzzle adds its own with
`GardenRoomSketch.Stand`**, or `AddStatue` for one that is a piece. No mural is hung behind a statue.
- *Solid by blocks.* A statue is two `unbreakable` blocks, `garden_statue` (or `_moon`, `_sun`, `_star`: the plinth it
  draws) under the undrawn `garden_statue_upper`; the figure is drawn over them (`StatuePasses`, `StatueModel`,
  `StatueLook`). So players, mobs, arrows and clicks meet it, nothing can push it, and saves, the journal and the lock need
  nothing new. It stands exactly as long as its lower cell holds its block.
- *The arms* (`StatuePose.Arms`) run from 0 (hanging) to 1 (held out). Along the whole way each forearm turns about its own
  length, eased, until the palms are up and the thumbs point away from the body; a gift lies on the palms (`Hands`). In the
  world a statue is carved at one end or the other (`Holds`), so nothing about its arms is saved or sent.
- *In the world* `Simulation/Garden/GardenStatues` (`World.Landmarks.Statues`) keeps what changed: `Of(site)` (in the site's order),
  `TryGetAt(x, y, z)` (either half), `SetHeld`, `Seal` (hands closed for good), `TurnHead` (grinds round at `HeadTurnRate`),
  `TryGaze(statue, out origin, out direction)` (from between the eyes, `StatueBody.Gaze`), and the event `Used`
  (`StatueUse`: which statue, who, which item was given or 0). Change them on the authoritative side only.
- *Giving* (`StatueInteraction`, before the stump in `RightClickAction`): a right-click lays one plain unit of the held item
  into empty hands that are held out, the next takes it back; tools and gear are never taken, a bare hand on any statue only
  raises `Used`, and every other click passes through to the held item. It is the ordinary `Use` intent; a client claims the
  click and predicts nothing.
- *A player's statue* is another block, `garden_statue_figure` (`content-blocks-items.md`): it neither wakes, gives nor crumbles.
- *The end.* Once the garden is conquered its statues tremble and crack (`TremorSeconds`) and break one after another, the
  nearest a player first, all within `BreakSpreadSeconds`: the pair becomes one `broken_statue` through its
  `TowerBlockWriter`, the gift drops, and `StatueCrumbleEffects` plays the falling pieces, chips and jolt (from the writer's
  hook, or the journal on a client). It is asked of the cells and not remembered: one in an unloaded chunk crumbles when that
  loads, one farther than `ShowBlocks` from everybody at once and unseen.
- *Two puzzles' layouts.* `HoldingStatues.Lay(layout, room, hash)`: three statues under a moon, a sun and a star and `Wanted`,
  three different `Offerings` (plants of one block). `WatchingStatues.Lay(...)`: three or four whose gazes cross at `Button`,
  with `Decoys` that look just like it (all `garden_button`) and `Tufts` between them (`garden_tuft`).
  Every gaze meets the button past the other statues, two cross at `ClearAngle` or more, and no cell but the
  button's own neighbors, so no decoy either, lies within `ClearOfGazes` of all of them. Up to three to five decoys by the
  room's size, as far from each other and the button as leaves three, never fewer than `LeastDecoys`; a cramped room lays them
  nearer its walls, statues and doorways (`DecoysOf`) rather than lose the puzzle. The decoys come from a random stream of
  their own, after the statues and the button. **Which rooms the puzzle fits, its statues and its button must stay as they
  are**: another answer of `Fits` deals the puzzles of saved gardens anew. It is null in a few nine by nine rooms with four
  doorways or more. The kinds `StatueGifts` and `WatchedButton` host them.

What changed is saved (`StationSaveData.GardenStatues`) and sent (see "Garden statues" in `multiplayer.md`), tuning
`Config/GardenStatueConfig`. The DevStudio's STATUES tab poses the figure, `visual-examples/garden-statues.json` films it.

**The rules until it is conquered.** `GardenManager` (built by `World`, ticked from `MobDirector` on authoritative worlds)
keeps a `GardenRecord` per garden a player came near.
- The lock: `siteLocked` cells inside `GardenSite.Holds` are unbreakable. `ChunkManager.SiteLock` is now `SiteLocks.Of`,
  which asks the pyramids and the gardens (either locks on the authoritative side; a client counts a cell as open only where
  one of the two told it so). `garden_loose_earth` is not locked: it closes the nooks (below). A locked plant stands even
  when the block under it goes (every support pop asks `IsUnbreakableAt`).
- The conquest frees the blocks themselves: each is mined for itself and placed anywhere (see "Lost Garden blocks" in
  `content-blocks-items.md`). A garden block a player puts down is no part of any puzzle, gate or fight, here or elsewhere:
  those read their own cells, and the rooms refuse placing until the conquest, after which every puzzle rests.
- The chests: one behind a gate that has not opened yet, wherever on the way in the gate stands, is barred
  (`GardenManager.IsChestBarred`, a nook's with its room; see "Barred chests" in `player-systems.md`).
- What a player placed is never locked, whatever its id: `ChunkManager.IsUnbreakableAt` lets go of a cell the player-placed
  index names (`PlayerPlacedIndex`, saved with the chunk), so garden turf set down in a hub comes out again, for any player
  and before the conquest, here and in a pyramid. The mark goes when the cell changes, and a state change of a site-locked
  block (`Chunk.SetStateAt`) never sets it. Clients are told of it for site-locked blocks only (protocol 202,
  `PlacedSiteBlockServerTests`). Unbreakable blocks (the towers') have no such rule: no player can place one in survival.
- The placing rule: `RefusesPlacing` refuses every block in a room, a nook, the boss hall, the treasury and a gate's cells, but for
  one with the `sitePlaceable` flag (torches). Hubs, halls and stairs allow building. Every path that places for a player
  asks it: `BlockPlacer.RefusedByGarden` (hands, both halves of a pair), `WorldItemUse.PourFluidCell` and `PlantTree`,
  `RailwaySystem.IsRefused` (the ghost too) and `TempWebs.Refused`. A new way of placing must ask it as well.
- Nothing spawns naturally in its volume, the hill included, conquered or not: `MobCaps.IsClosedToNature`, asked at the spot
  of every body (hostile ring spawns through `AllowsNaturalSpawnAt`, animals, critters and boosts through
  `WildlifeManager.SpawnNaturally`, a pack's mates each). Forced spawns (garrisons, bosses, adds, restored things, a player's)
  land there. A flyer that only drifts, and any wild flying animal, is stopped at the threshold of the dungeon from outside
  (`RiggedMob.StaysOutdoors`, `FlightSteering.KeepOutdoors`); a kept one follows its owner in, a chasing sky mob its prey.
- `Conquer(record)` lifts lock and rule, finishes every room, ends the fights, sends the boss and the garrisons away, raises
  `Conquered` and opens every gate still standing. The boss's death calls it (`BossDefeated`), and `/conquer lost_garden`,
  for the garden the player stands by.

**Playing one.** Tuning `GardenPlayConfig`; everything is decided by the authoritative side and shared by everyone.
- *Progress.* `GardenRecord.Progress` (`GardenProgress`, three bit masks): finished rooms, keys taken, gates opened, each
  once and for good. Other systems call `FinishRoom(spaceIndex)` (idempotent), `IsFinished`, `HasOpened(linkIndex)` and
  listen to `RoomFinished`; the bud and thorn gates behind a finished room open by themselves. `KeysOn(floor)` is keys taken
  less key gates opened there.
- *Gates.* `GardenGates` keeps a gate's nine blocks solid while it opens (`GateOpenSeconds`), then sweeps them to air through
  `TowerBlockWriter`. A click reaches `GardenManager.UseGate` through the right-click chain (`BlockInteractions`, blocks with
  the `withers` flag): it spends a key, or the gate rattles and `GardenGateToast` says what it waits for.
- *Rooms.* `GardenRoomPieces` puts the pedestal and a `garden_chest` in a key room, the `garden_treasury_chest` in the treasury
  and a sitting place in a rest room.
  `GardenRooms` finishes a rest room that is walked into and hands a floating key (`GardenKeys.SpotOf`, a key room's from the
  start, another `GivesKey` room's once it is finished) to whoever comes near. A key nobody takes waits. A puzzle room is
  finished by whoever calls `FinishRoom`.
- *Fights.* `GardenFights` starts one when a living, walking player is well inside an unfinished fight room and nobody
  stands in its doorway: thorn vines fill the doorway layer behind the gate's, then two or three waves (`GardenWaves`, from the
  site's hash and the players inside). Nobody living left inside calls it off (mobs fade, vines fall, it starts over); beating
  the last wave finishes the room. The mobs come from `World.Populations.GardenMobs`
  (`TrySpawnAwake`) through two hooks, `SpawnMob` and `LivingMobs`. A mob that got out of the room fades, and no save keeps one
  `Owns(mob)` answers for.
- *Who lives there.* `GardenLife.Connect` hands the garden the world's mobs and bosses. `GardenGarrisons` posts a few room mobs
  in every unfinished key, puzzle and waterfall room somebody comes near (`GardenGarrison`, a pure rule of site and room: two or
  three of any kind for a key, one or two small ones for a puzzle or a waterfall, only spores where things are counted, none on the safe path
  or the climb), on free ground (`GardenSpots`). One that was beaten
  stays gone, one let go because everybody left comes back, a finished room gets none; rest and fight rooms,
  hubs and halls have none. The thornlings a wrong flower or a decoy button calls are its own as well. `GardenHalls` raises the hall's boss (`BossOf`) once somebody is within `BossRaiseBlocks` and lets it
  go beyond `BossLetGoBlocks`; its death conquers the garden, which opens the treasury. Neither body is ever saved: both are raised
  again after a load, but the beaten posts of unfinished rooms and a fighting boss's wounds are (`GardenData.Beaten`,
  `BossWounds`). All of it is asked on the authoritative side and needs loaded chunks.
- *The floor scene.* `GardenScenes`: a beat after a floor's last room every living player inside watches its symbol gate open,
  on the world's `SceneStage` (see "Scenes" in `player-systems.md`). `IMobTarget.InScene` spares them: no damage (`PlayerHealth.Spared`), no hit, shove or push, no mob notices them, and a server
  takes only a letting go or `SceneSkip` from them. The clock alone ends it; a skip, a death or a leaving ends it for that
  player. With nobody inside the gate just opens. Not saved: a finished floor with a shut gate plays it on the next visit.
- *What is seen.* Everything that moves is one `GardenShow` (`GardenManager.Shown`), played by `Effects/Garden/GardenEffects`
  on every side with a screen: a `GardenGateShow` takes the cells out of the chunk mesh (`SwingingCells`) and `GardenPass`
  draws them from their own block models, the heart cut out of its tile (`GardenHeartShapes`, `GardenHeartMotion`), the
  leaves browning and shrinking ring by ring (`GardenWither`). The scene's shot is
  `GardenSceneShot`'s, which stays short of the first block in its way.

What was done is saved with the conquests (`StationSaveData.Gardens`; a running fight or opening is not: opened gates are
swept and vines cleared on load). The station snapshot carries every tracked garden as the few numbers its site is built from
and its progress (`WriteNet`), so a client lays the same rooms out and predicts the rules, the ring and the gates.
The layout itself is never saved. **When the deal of rooms, gates or keys changes for gardens already in a world, raise
`GardenDealUpgrade.Version`** (`StationSaveData.GardenDeal`): a save of an older deal has every floor of an unconquered garden
that was begun, or that has a saved chunk on its rooms, finished and opened as it is loaded, since its old gates and the new keys
need not suit each other; other floors are as new. `GardenGates.ClearFloor` sweeps old gates out of an opened floor's doorways
on every load, whatever kind the layout names there now.

**Nooks.** `GardenNookBuilder` hides up to `NooksPerFloor` tiny spaces behind the rooms' walls of each upper floor
(`GardenLayout.Nooks`, `NookOf(room)`; at most one a room, puzzle rooms first), under the same cover and apart rules as a
room, drawn from their own stream so the layout is what it was. A nook is no `GardenSpace` and no `GardenLink`: a patch of
`garden_loose_earth`, one or two columns wide, two rows high and both shell cells deep, is its only way in. Every nook is
furnished alike (`GardenNookFurnisher`): crumbs before its patch, a honey mushroom and a small chest inside. On a floor whose
puzzle asks for a hidden wall, one of them is easier to see: its patch is set a block back (only the inner shell cell is loose
earth) at the end of a small ragged clearing of `garden_earth` (none on the climb room's moss). `NooksOf(floor)` lists a
floor's.

**Puzzles.** `WorldGen/Garden/Puzzles/` lays them out, `Simulation/Garden/Puzzles/` plays them. What a garden holds is
`GardenSite.Furniture` (`GardenFurnisher`, lazy, once a site): a pure function of the layout and the hash, never of the
world's noise, so a client builds the same one. Its cells win over dressing, walls and nook insides in `GardenCells`.
`GardenPuzzleDeal` deals every puzzle room of both floors a kind from `GardenPuzzleKinds.All` at once, as a matching: as many
different kinds as there are rooms wherever they fit, none twice while an unused one would fit that room, and the tall room
always the kind that `TakesTallRoom`. The waterfall is not in that pool: it furnishes the `Falls` rooms
(`GardenPuzzleKinds.Falls`) and is otherwise one of `Furniture.Puzzles`, with a living part, saves and mirrors like any.

- **A new kind** is an `IGardenPuzzle` (stateless: `Name`, `Fits`, `Furnish`, `Wake`) with its `LivePuzzle` and a line in
  `GardenPuzzleKinds.All`. `Furnish` gets a `GardenRoomSketch`: `PickColumns` and `IsFree` (the open floor off the door lanes
  and the middle), `Put`, `Clear`, `AddPiece` (cells players click or step on), `AddPanel` (a picture on its own stones),
  `Answer`, `WantHint` (a mural elsewhere) and `Rng`; an answer drawn from `FloorRng` is the same for every room of the kind on
  a floor, so no mural is wrong for one of them. `WantGridHint` asks for a mural that is a grid, `Stand` and `AddStatue` set a
  statue, `HashOf(salt)` is for a layout `Fits` and `Furnish` must agree on, and `Dig(box)` (ask `CanDig` first) opens a
  `GardenPit` under the floor: two open rows, their own two locked cells of wall and bottom, never where a space or another
  pit lies too close. What covers it is the kind's to set. `LaysFirst` furnishes it before the others (it needs a wall to
  itself), `LaysLast` after them, `IsOncePerFloor` caps it. `KeyOver` moves the room's small
  key over a cell of its own (a pool), out of which it rises; `PutState` writes a block with its state byte (a fluid).
- **The living part** takes `Use(piece, sneaking, stage)`, `Step`, `Tick` and `TakeKey` (a petrified key restored on a piece
  that `WantsKey`), may `stage.Drop` an item, calls `Solve()`, and says what its cells show
  (`Looks`: block states, which `GardenPuzzles` writes) and what a panel shows (`FaceOf`). `CaptureOwn`/`RestoreOwn` are its few
  bytes, the same in a save and on the wire; empty means as laid out, and a moment's state (a flower's sulk) stays out. A wrong
  try only ever sets it back to its start. A look only changes a block's state unless `MayReplace` allows another block, and a
  solid one never closes round a body. A piece that is a statue is used whenever `GardenStatues.Used` is raised for it;
  `IPuzzleStage` tells what one holds and seals its hands, and hides, wakes and lets go of thornlings.
- **`GardenPuzzles`** (`World.Landmarks.Puzzles`, ticked after the gardens) wakes them lazily, runs those within `PuzzleRadiusBlocks` of a
  player, and reports a solved room to `RoomsOf(record)`, an `IGardenRooms` (`FinishRoom`, `IsFinished`), as often as that
  forgets it: the garden's `GardenProgress`, which opens the gates behind it.
  A conquered garden's puzzles rest. Right-clicks come through `RightClickAction` before the crouched placement, once a press.
- **Hints.** `GardenHintPlacer` hangs each mural in a room, a hall or the hub of the same floor that is sure to be
  reached first (`GardenReach`: behind open doorways, fights and puzzles furnished earlier, never behind a key's lock), about
  every second one behind `garden_curtain`, which cuts like a vine and glimmers. A mural is one to three `garden_mural*` blocks;
  its icons (`GardenGlyph`: a `GardenIcon` and its dots), in a row or a grid (`GardenPicture.Columns`), are drawn by
  `GardenPanelPass`, not in the blocks.
- **Flowers** (`FlowerSequence`): four singing flowers on floor 1, five or six on floor 2, touched in the mural's order.
  A wrong one closes them all, and a thornling jumps out from under every flower: `GardenGarrisons.HideThornling` sets it in
  the ground, held, as the flowers begin to sulk, `WakeThornling` calls it out when they close, so a client has seen it hidden
  before it plays its `wake` clip. A flower whose last one still lives hides no other; no save keeps them.
  **Hidden wall** (`HiddenWall`): an empty room; digging a hole through to **any nook of the floor**, or standing in one,
  finishes it, before anybody came to the room too (`GardenPuzzleRoom.Nooks`; the living part reads the patches' cells, so
  nothing is saved for it). It fits where a nook is sure to be reached first, and that one, the room's own if it has one, is the
  one made easier to see. **Counting dials** (`CountingDials`): two dials on floor 1, three on floor 2, each under a picture; the
  answer is how many of that thing stand on the floor, and the pull stone checks it. Its things (`GardenPuzzleBlocks.Things`,
  and the singing flowers) are all `siteLocked`, the count is a census of the furniture's own cells, and they stand only
  where they are reached first. Statues are counted too, but never set out for it (`GardenThing.IsSetOut`): only where the
  floor has some that are all in reach.
- **Holding statues** (`StatueGifts`): each statue wants the plant its mural shows beside its sign. `GiftCopies` of each wanted
  plant grow along the walls of places reached before the room. A wrong gift can be taken back; three right ones seal the
  hands. **Watching statues** (`WatchedButton`): press the button all of them stare at.
  Every button goes in with the same click; the right one stays in. A decoy calls two or three thornlings out of the free ground
  round it (hidden first, awake after `DecoyTellSeconds`) and comes up after `DecoyDownSeconds`. It calls no more while one of
  its last lives, they drop no loot (`GardenMob.DropsLoot`; the flowers' do), and a solved room lets go of any still hidden. A
  garden saved before the decoys has a `garden_button_hidden` in the right cell and tufts or nothing in the others:
  `LiveWatchedButton.MayReplace` lets the buttons take their places the first time somebody is near.
- **Root channels** (`RootChannels`, rule in `ChannelGrid`): a grid of tiles, three by three on floor 1 and up to five by four
  on floor 2, between a spring and a withered root. A click turns one a quarter, a crouched one back. Laid from a random way,
  so it can always be solved, and never solved at first; no mural. The spring's one outlet looks at the first row; the root
  stands in a planter of the same stone and gold over a dry basin, whose inlet looks at the last. Nothing grows in the two
  columns round them and the tiles (`GardenRoomSketch.KeepBare`). Basin, planter and raised root are written after the rest of
  the garden (`PutLast`), which stays laid out round the root's old place, so gardens in saved worlds keep every other cell;
  there `LiveRootChannels.MayReplace` raises the root the first time somebody is near.
  - *The water runs* (`ChannelFlow`): a tile fills from the side the water comes in by (`ChannelFillSeconds`) and only then
    feeds the next, one that is cut off drains, one that turns lets nothing through. **The room is solved when the root's
    basin is full**, not at the last click. It steps at a fixed rate from the turns alone, so nothing of it is saved or sent:
    a puzzle that wakes has its water where `ChannelGrid.Flood` ends, a client's copy runs its own (`LivePuzzle.Mirror`,
    `GardenPuzzles.UpdateMirror`). A wet tile's block only darkens its bed; the water itself is drawn.
  - *What is seen* (`Effects/Garden/ChannelEffects`, a `ChannelView` a room, on every side with a screen): a turning tile
    leaves the chunk mesh (`movesInPlace`, `SwingingCells`) and is drawn rising and turning, with dust; water that runs
    against stone spurts; arrows lie on the tile under the crosshair, the other way round for a crouched player; the root
    shivers, then springs up green among leaves, stars and a warm light. `ChannelPass` draws it (water: `rendering.md`).
- **Safe path** (`SafePath`): leaf tiles over a pit of thorns, with a strip of steps back up beside them. Only the next tile of
  the mural's way holds when stepped on; any other gives way after `TileHoldSeconds` and grows back after `TileRegrowSeconds`,
  so jumping, gliding or walking round to the last tile does nothing. The lit way goes out `PathLapseSeconds` after
  everybody left it. Flying players step on nothing.
- **Climb** (`TallClimb`): the tall room's kind, once round its walls by two vines, ledges of moss and a bouncing mushroom pad
  to the ledge that solves it. The floor is all moss (`softLanding`), and nothing else in the room can be climbed.
- **Waterfall** (`Waterfall`, in a `Falls` room, at most one a floor; no puzzle of a gate but a hidden key): restoring water falls down a cliff of `garden_wet_rock`
  three wide into a pool behind a rim one block high, its bed (`garden_pool_bed`, the light of it) in place of the turf. It
  hangs no mural: **the room is the hint** (`PetrifiedRoom`). Within `GardenConfig.RestoredBlocks` of the basin (a ragged edge)
  it is green and thick with flowers; beyond, turf, walls, vines and plants are their `petrified_*` twins, and no torch burns,
  since its orange light would make the stone look like earth. `GardenCells` passes the dressing's and the shell's cells
  through `PetrifiedRoom.Turned`, which swaps the block and keeps shape and state; only the wall layer the room shows turns.
  The key lies on a pedestal (`garden_petrified_key`) by a wall of a
  place sure to be reached first (`SpotsAlongWalls`); a right-click drops it as the item `petrified_key`. Thrown into the
  water it finishes the room, and the floor's small key rises over the pool to be taken and spent like any other. **It cannot
  lock**: the pedestal's key grows back after `PetrifiedKeySeconds` whatever became of the item, any garden's petrified key
  will do, and a spare one is only a stone.

**Restoring water.** A still fluid (`flow.still`, `flow.restores`; see the block schema in `content-blocks-items.md`): it never
spreads, drains or mixes, no bucket or pipe takes it, and a pool dug open after the conquest stays where it is.
`PetrifiedRestorer` (authoritative, owned by `MobDirector`) finds the drops with a `petrified` form lying in it
(`PetrifiedSoak`), keeps them from being collected, and after `RestoreSeconds` uses up **one** of the pile: an item leaps to
dry ground (`DryGround`), a mob stands on it (a garden mob through `GardenMobManager.TrySpawnAwake`; with no room for one the
stone keeps soaking), a flyer comes up over the water where its stone broke, a key goes to its room (`GardenPuzzles.TakeKey`).
The bird climbs slowly, hangs a moment and only then flies off (`Hummingbird.RiseFromStone`, `GardenPlayConfig.Restored*`), and
keeps no hours. Nothing of the show is sent: a client reads the same `PetrifiedSoak` off its mirrored drops
(`PetrifiedEffects`: the shaking, the chips, the burst, and the lights off a flyer of that kind near the break). `garden_room` chests hold a
petrified thing now and then. Their descriptions only hint ("far too lifelike for a carving"): no text says what to do with
them, and a new one keeps to that.

Saved in `StationSaveData.GardenPuzzles`, sent as `NetMessage.GardenPuzzles` (see `multiplayer.md`).
`GardenPuzzleEffects` reads its stars, dust and scratching off the cells and the mirrored state, so none of it is sent.

**Finding one.** `/locate lost_garden`, the discovered mark and the lost garden map (see `player-systems.md`) all name the
column before the mouth (`GardenSite.Mouth`).

Tests: `GardenLayoutTests` (cover, one tree, a key for every key gate and none to spare, key orders), `GardenCellsTests` (whole locked walls, a walk to every room, no
dark turf), `GardenWorldTests` (stamp equals point query, one waystone, nothing else on the hill),
`StatuePuzzleTests` (gazes meet, no statue hides anything), `GardenStatuesTests` (giving, sealing, crumbling once, save and
wire), `GardenFurnitureTests` (every
room furnished, no kind twice without need, hints reached first, the mural's order and the census right, nooks all alike, one easy to see where a puzzle asks), `FloorPuzzleTests`
(channels, path, climb and gifts can be done, one outlet to the spring, nothing growing by the root, nobody stuck in a pit), `WaterfallTests` (the pool held in, stone beyond the ring, the petrified key before every gate a key or a puzzle opens, the
restored one in reach), `LivePuzzleTests`, `GardenPuzzlesTests`, `PetrifiedRestorerTests` (one at a time, only in this water),
`GardenPuzzleServerTests` (clients solving flowers, buttons, channels and the path, a wall opened in another room), `GardenWaterfallServerTests` (a client throwing the key in gives the floor its key), `GardenManagerTests`,
`GardenProgressTests` (any order of rooms and keys), `GardenDealUpgradeTests` (an older save never locks a floor), `GardenPlayTests` (gates, fights, scenes, the save),
`GardenGateServerTests` (loopback) and `GameServerTests.AConqueredGarden...` / `AGardensProgress...`.
`visual-examples/lost-garden.json` films the place, `lost-garden-puzzles.json` and `lost-garden-puzzles-b.json` the
puzzles, `garden-watching-statues.json` the buttons and what a decoy calls, `garden-channels.json` the root channels dry, turning, filling and solved, `garden-falls.json` the waterfall and everything petrified, `lost-garden-gates.json` every gate, a key, a fight and the scene.

Issue #10 translates the entire barrier band and hell entry down exactly 200 blocks. The existing magma-deep entry stays at -264, extending the overworld deep band by 200 blocks; cave/ore bands, ruins, mob spawns, fog, difficulty and waystone realms all read these shared bounds. Hell noise remains world-aligned; newly generated terrain changes, while modified saved chunks keep their snapshots.
