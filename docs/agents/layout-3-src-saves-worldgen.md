# Layout, part 3: Railway through WorldGen

File tree of `OpenGLTest/src/` (part 3 of 4): Railway, Saves, Simulation, Status, UI, VisualTest, WorldGen.

```
    Railway/                   # freely laid track and the carts on it (see railway.md); GL-free but RailwaySystem's wiring
      RailwaySystem.cs         # World.Railway: the graph, carts, watch, clicks, riding and generated track; laying, breaking,
                               #   switching, carts set, hit, ridden and steered on the authoritative side; the client's apply
      RailClicks.cs            # a player's clicks: the start of a span and its second click, the wheel's turn of either, carts
                               #   set on track, carts and switches right-clicked, strikes on carts; the ghost of the next span
      RailItems.cs             # the lowest-id item of each RailRole (the rails a broken span gives back, a broken cart's item)
      RailWorld.cs             # ICartWorld over the chunks: loaded points, track drives under or beside a point, buffer stops
      CartBodies.cs            # players and mobs in a cart's way: pushed aside, hurt by its speed
      CartSeat.cs              # Camera.Seat: the rider's keys (W push, S brake, A/D steer, Ctrl off) and the eye on the seat
      CartRiding.cs            # who sits where: seating, leaving, tipping out; the local rider's steer intents, the server's
                               #   held riders, remote riders pinned to their carts
      TrackGraph.cs            # nodes and spans, the cells and columns each span passes, picking a span on a ray, the journal
      TrackNode.cs, TrackSpan.cs  # a node (position, yaw, grade, the spans off each side, the switch) and a span between two
      TrackCurve.cs            # a span's cubic curve with its arc-length table: points, directions, radius and grade
      TrackHeading.cs          # the sixteen headings and yaw helpers
      TrackPlanner.cs          # a click's start (a new point or a track end) and the plan to an end point; laying a plan
      TrackSection.cs, TrackCut.cs  # a stretch of a span (a rail and its neighbors), and cutting it out: the stubs left
      TrackMining.cs, TrackBlow.cs  # one player's blows on a section: damage, pace, mending; what a blow came to
      TrackMark.cs             # the section the local player points out, as the renderer draws it
      TrackPlan.cs, TrackEnd.cs, TrackVerdict.cs  # a planned span, its ends, and why the rules refuse it (the ghost's reason)
      TrackRules.cs            # the laying rules: length, radius, grade, clearance and support (short gaps bridged)
      TrackLimits.cs, TrackLimitsLoader.cs  # the rules' numbers (data/railway/track.json)
      TrackTerrain.cs          # the solid-cell view the rules read (chunks, or a stub in tests)
      TrackLook.cs             # New (iron on oak) or Old (rusty, worldgen's)
      TrackChange.cs, TrackChangeKind.cs  # a journal entry the server streams to its clients
      TrackWatch.cs            # cell writes under or through track (CellWriteHook.Track): spans to judge, sections cut when unheld
      TrackGenerator.cs        # worldgen's entry point: a pure per-chunk-column Layout of GeneratedSpan (empty until set)
      GeneratedSpan.cs, TrackGeneration.cs  # one generated span (and its cart); laying them once per column as chunks load
      Carts/                   # the carts: Cart (span, distance, speed, rider, load), CartMotion (the fixed step: slope,
                               #   friction, drives, switches, the end of track), CartClock (60 Hz), CartManager (the set,
                               #   its mirror easing on a client), CartSnapshot, CartInput, CartDrive, CartKind, ICartWorld
      Net/                     # RailNetCodec (spans, journal changes and cart snapshots on the wire) and RailSessions (the
                               #   server's journal pump, a column's spans for a ColumnRequest, carts at entity pace)
      Saves/                   # RailSaveData (stations.json's Railway) and RailSaves (capture and restore, bad entries skipped)
    Saves/                     # GL-free world saves: stores, codecs, names, world sources (see "Saves")
      ChunkSaveCodec.cs        # the chunk file format (v3): block-name palette + Deflate body of byte/ushort indices,
                               #   written from a dense decode of the storage, read back through ChunkBlocks.FromDense
      CrucibleSaveCodec.cs     # a crucible's metals by name (CrucibleData), shared by player.json, stations.json
                               #   and the inventory snapshot; Import clamps to the capacity
      ChunkSaveStore.cs        # one world's chunk files + side cars: pending map, index, async writer thread
      ChunkSnapshot.cs         # immutable copy of a chunk's ids (a ChunkBlocks clone), state bytes and player-placed cells
      ColumnFileCodec.cs       # an imported column file: magic CVXL, version (2, reads 1), Deflate body of ColumnData
                               #   (heights, bed, water levels, biomes, dirt depth, corner climate)
      EntitySaveCodec.cs       # reads/writes entities.json
      EntitySaveData.cs        # the entities.json shape: mobs (health/facing/velocity/ammo) and drops
      EntitySaveReader.cs      # marks rejected entity JSON for preservation
      InFlightSaves.cs         # saves and resumes primed and falling blocks; throws, lit sticks and falling trees' loot as drops
      ImportedMapWriter.cs     # writes an imported map (columns/*.col + chunks/*.bin); ExportGenerated seeds
                               #   one from any IWorldSource (tool/test use)
      MobSaveCodec.cs          # a live Mob -> its EntitySaveData form (per-kind ammo)
      PlayerSaveCodec.cs       # reads/writes player.json
      PlayerSaveReader.cs      # marks rejected player JSON for .bad preservation before replacement
      PlayerSaveData.cs        # the player.json shape: pose, modes, health, clock, inventory + hotbar, quests, arcana
      ArcanaSaveData.cs        # the arcana study's save form: scanned keys, learned aspects, discovered spells and names
      QuestSaveData.cs, QuestViewData.cs, QuestPageView.cs  # quest progress by id (completed, counts) and what the quest book
                               #   remembers: the open page, each page's pan and zoom, the seen quests, the equipped one
      SaveNames.cs             # block/ and item/ namespaced content names, so saves never store raw ids
      BarrelSaveCodec.cs       # what is in a barrel by content name, placed or carried; an older save's tanning vat as one
      StationSaveCodec.cs      # reads/writes stations.json
      StationSaveReader.cs     # marks rejected station JSON for preservation before replacement
      ArcanaWorksSaveData.cs   # stations.json's arcana works: alembics (input, progress, gas layers), orb tables, gas pipe roles
      StationSaveData.cs       # the stations.json shape: campfires, querns, kilns, cast molds (content by name), tower locks
      ServerInfo.cs            # one saved server: display name, host, port, last connected (servers.json)
      ServerPlayerSaves.cs     # a hosted world's per-player files: players/<name slug>.json via the store
      ServerStore.cs           # servers.json: list, add, delete, touch (unique names, most recent first)
      WorldInfo.cs             # one listed world: world.json metadata + its folder (slug fixed at creation);
                               #   SourceName = the raw world.json `source` (null when absent), Source = it
                               #   resolved (`generated` when unset), read by the dedicated server only
      WoodDamageCodec.cs       # reads/writes wood-damage.bin: the permanent chop damage of natural trunk cells
      WoodDamageSaveReader.cs  # reads wood damage and marks rejected sidecars for preservation before replacement
      MapSaveCodec.cs          # reads/writes map.bin: the explored map's surface and sky tiles (colors and heights)
      ClientMapCache.cs        # a connected client's explored map, one file per server address and world
      Waypoints/               # the player's waypoints on disk, namespace VoxelEngine.Saves.Waypoints
        WaypointSaveCodec.cs   # reads/writes waypoints.json
        WaypointKeeper.cs      # a world's waypoints between sessions: in its save folder, or beside a server's map cache
      MapSaveReader.cs         # reads map.bin and marks parser-rejected bytes for preservation before replacement
      WorldNames.cs            # name normalizing, the "Unnamed World" default, unique numeric suffix, folder slug
      WorldPersistence.cs      # World component: autosave, FlushAll, the player and entity capture and the
                               #   pending entity restore and the station restore (player.json, entities.json, stations.json)
      WorldSeedParser.cs       # seed field -> seed: empty = random, integer verbatim, else FNV-1a hash
      WorldSources.cs          # the server's named world sources (generated, imported): Create(name, worldDir)
      WorldBackdrop.cs         # a world's backdrop.png (its last view): which world's the menu shows (the latest) and the
                               #   loading screen (the loaded world's own)
      WorldStore.cs            # the saves root: list (most recent first), create, rename, delete, touch (TryTouchLastPlayed only warns);
                               #   writes `source` back only when set, so an unset one never appears
    Settings/                  # GL-free graphics presets and the hardware's recommended one (see "Graphics presets")
      GraphicsOptions.cs       # every option a preset sets, as one comparable record
      GraphicsPreset.cs        # Low, Medium, High, Ultra
      RendererKind.cs          # OpenGl or Vulkan
      WindowMode.cs            # Windowed, Borderless or Fullscreen
      RendererChoice.cs        # which renderer a start uses: VOXEL_RENDERER, the setting, the fallback to OpenGL
      RenderScales.cs          # the Render Scale levels (Auto, then 50%..100%) and the render length at a scale
      ShadowQualities.cs       # the Shadow Quality levels (Low: near cascade only; Medium: a new far map half as often; High);
                               #   AnisotropicCasters (below Ultra the leaf alpha test skips the anisotropy)
      FloraPushLevels.cs       # the Plants Move Away levels: Disabled, Player Only, All Players, All Mobs
      FarDistances.cs          # the Far Distance levels in blocks: the outermost LOD ring's radius and the fog's scale
      GraphicsPresets.cs       # the preset table as data; Shown (the selector's preset or Custom), Matching
      HardwareInfo.cs          # the detected machine: GL renderer and vendor, VRAM, cores, RAM (Unknown; ToString logs it)
      GpuKind.cs               # software, integrated, dedicated or unknown GPU
      PresetRecommender.cs     # the pure classification: KindOf (renderer and vendor patterns), Recommend (GPU tier, core
                               #   and RAM caps)
      RecommendedGraphics.cs   # the startup hardware and its preset: Startup (log; first start applies and saves), Apply
      GraphicsOverride.cs      # the VOXEL_GRAPHICS dev override: presets and option=value tokens applied in order
    Simulation/                # the main-thread simulations World owns: gravity, explosions, tree growth,
                               #   saplings, the stations (campfire, quern, kiln, casting), drops, the mob managers
                               #   and spawner; the fluids are in Fluids/ and leaf decay in LeafDecay/ below
      BoneSpikes.cs            # the shrapnel that came down, stuck in the ground as bone drops: hurts mobs walking through,
                               #   wears out, crumbles
      BoneShrapnel.cs          # the bone fragments a landed hit sprays: spawn spread, flight against the mobs,
                               #   bills each hit through MobStrikes, and appends them to the frame's projectile draw
      AlloyRules.cs            # GL-free vessel rules: which metals may share a vessel (CanMix: one in a crucible, any in a
                               #   smeltery), which melts next (NextToMelt), molten full sets -> the alloy, most sets first (Resolve)
      CampfireManager.cs       # block-entity registry for campfires: lit branch piles with a per-branch burn timer,
                               #   and the burnt branches crumbling into ash
      Milking/                 # milking an animal, namespace VoxelEngine.Simulation.Milking (see "Milking" in entities.md)
        MilkingManager.cs      # the running milkings: a held bucket fills from the animal while the aim stays on it
        MilkInteraction.cs     # the bucket's right-click: starts one, wrongs a wild animal or shows one warning
        MilkingRules.cs        # the animal under a player's crosshair, asked alike by the click, the milking and the stream
        MilkJet.cs             # one pull's jet: how far down it has fallen, or its tail once it is cut off
        MilkStream.cs          # what everybody sees and hears of it: the jet of milk at each pull and its sound
        MilkClick.cs, MilkText.cs # what that click did; its warnings
      Tapping/                 # rubber tapping, namespace VoxelEngine.Simulation.Tapping (see "Rubber trees and tapping" in trees.md)
        TapManager.cs          # the drained holes (latex left per cell, refilled each frame, saved and on the wire) and the running
                               #   taps: a held sap extractor drains its hole into the offhand container while the aim stays on it
        TapInteraction.cs      # the extractor's right-click: judges the cell, the hole and the offhand container, starts a tap or
                               #   shows one warning
        TapClick.cs            # what that click did (none, started, refused)
        TapText.cs             # the tap refusals' wording
        TapDrips.cs            # the latex drops and the soft drip sound under every running tap, the local player's and the others'
      CastingManager.cs        # one cast per mold cell: pour from a held crucible (the metal PourRecipe picks), cool, collect
      DropCollector.cs         # one player a drop may fly to on a multiplayer server
      DropManager.cs           # owns the live item drops: spawns them where blocks break (one pile per kind), bunches them up, pulls nearby ones toward the player
      HotMetalQuench.cs        # dropped hot metal touching water turns into its cold item, crediting its thrower (authoritative)
      DropPickup.cs            # World component: the per-frame drop collection (the local player, or every
                               #   connected player on a server, plus goblin scavenging), its sound and sparkle, and a
                               #   server's queued PickupFx for the broadcast; ShowOwn puts a pickup on the player's HUD
      PickupNote.cs            # one player's own pickup as their HUD shows it (item, count, total, first find, where)
      FallingBlockManager.cs   # owns gravity-affected blocks: topples a falls block
                               #   into a FallingBlock entity when its support goes away
      FallingCascade.cs        # the falls blocks woken by a neighbor's edit or fall: ring by ring, the free-hanging topple too
      FallingCubeShow.cs       # which cubes are drawn while their chunk's mesh is on the workers: none twice, none missing
      FallingBlockStrikes.cs   # a falling cube's blow on the players and mobs under it, by how far it fell
      Fluids/                  # the fluid simulation, namespace VoxelEngine.Simulation.Fluids
        FluidCells.cs          # the tick's cell access: its own ChunkCellCache and the Write hooks
        HotWater.cs            # the hot-water rule: a freezing fluid touching a heatsWater block or within its reach over it
        FluidFlow.cs           # the one definition of which way a fluid flows
        IFluidCellReader.cs    # the cell read seam FluidFlow is generic over (the live world, the mesher's padded snapshot)
        FluidManager.cs        # the fluid tick's composition root and facade: the tick and its slicing, SetCellImmediate,
                               #   TickCell; the schedule, wake and Update entry points
        FluidNeighborhood.cs   # the neighbor reads of the level rules: ComputeState, contact hardening, source count,
                               #   the Horizontals table
        FluidSchedule.cs       # the one set of cells waiting for the next tick and the Enabled gate on the edit paths
        FluidSpread.cs         # downward and sideways spread, the slope search, Flow (washing blocks away, arriving hardened)
        FluidState.cs          # encoding of the per-block state byte for fluid cells (source / falling / level 1-7)
        FluidWakeRules.cs      # pure, worker-thread-safe IsFlowTarget / IsCarvedFlowTarget / IsWakeTarget
        FluidWakeScanner.cs    # waking loaded chunks' water: the worker-found frontier and the border scan
      GoblinManager.cs         # goblins: AI tick, their thrown stones, melee damage at the impact
                               #   event, loot + carried flint on death, ring spawning (night surface; caves by biome weight)
      Arcana/                  # the arcana works, namespace VoxelEngine.Simulation.Arcana (see "The arcana works" in arcana.md):
                               #   ArcanaWorks (owns them, the gas at a table, what keeps it from infusing, save and wire), GasColumn and GasLayer (an
                               #   alembic's layered glass and its stir), StirOutcome, GasLayout (GL-free: the layers' heights
                               #   in the glass, the swirl), GasCodec, AlembicState/AlembicManager (smelting by steam),
                               #   OrbTableState/OrbTableManager (one orb infused per press), InfuseBlock (why it cannot start),
                               #   OrbOutput (the pipe that takes full orbs, or where they pop out), IArcanaWorksOutlet (drops,
                               #   sounds, item pipe sides), GasPipeManager (the gas pipes' transfer)
      Camps/                   # goblin camps, namespace VoxelEngine.Simulation.Camps (see "Goblin camps")
      Dummies/                 # TrainingDummies: the training dummies standing, placing, taking down, their damage numbers
      Discovery/CreatureDiscovery.cs # a creature enters its striker's Field Guide on the first hit; which kinds count
      Discovery/ScanDiscovery.cs # what the codex scans enters the Field Guide, and the page a block without one opens
      Dungeons/                # a dungeon's sleepers, namespace VoxelEngine.Simulation.Dungeons (see "Sleepers")
        DungeonSleepers.cs     # lays sleepers dormant on occupied beds near players, wakes them (near, struck, alarms,
                               #   a chest opened), vacates their beds through the edit path
        SleeperBed.cs          # a sleeper bed's state: VacatedBit, IsOccupied
        SiteWarmup.cs          # asks for the sites near a player in the background, before the scans on them may run
        DungeonDiscovery.cs    # marks the mapped dungeons a player comes near, at their way in
        DungeonMarks.cs        # one player's discovered dungeons (DungeonMark: kind, column), saved and synced
        Readouts/              # what the dungeon strip tells a player, namespace VoxelEngine.Simulation.Dungeons.Readouts
          DungeonReadout.cs    # one player's: theme (DungeonThemeKeys), place, two DungeonRows of a DungeonPiece,
                               #   DungeonDoor, DungeonBoss, keys
          DungeonReadouts.cs   # every dungeon's IDungeonReader asked in turn: TowerReader, PyramidReader, GardenReader,
                               #   VolcanoReader, RoomDungeonReader (the buried ones), DenReader, IglooReader
          DungeonCells.cs      # the chests, egg sacs and sleeper beds of worldgen that are still as they were
        GoblinCamps.cs         # one camp a dark night by chance, far from a player: a lit fire and torch-bearing goblins
                               #   milling round it (MobDirector owns it, pitching the fire through BlockPlacer)
      Fishing/                 # fishing (see "Fishing" in player-systems.md): RodBait (the bait on a rod's stack),
                               #   RodBaiting (the bait menu's rules), AnglerLook (what a player's held rod shows the
                               #   renderer), FishingCast (the wind-up and launch), FishingLure (the cast bobber's
                               #   physics and the one-fish bite), FishingMinigame (the reel bar), FishingOutcome,
                               #   FishingBarState (the bar a client draws, and its wire form), FishingSession (one
                               #   angler's line), FishingManager (the authoritative lures, attraction, fights, catches),
                               #   FishingView (World component: the lures and bar this side shows)
      Lanterns/                # per-instance fuel/storage (LanternState, LanternComponent), target/precedence/access
                               #   (LanternTarget, LanternAccess, LanternInteraction), placed ownership/ticking
                               #   (LanternManager, which also stocks generated lanterns and swaps a cell between the
                               #   dark lantern and its lit block), versioned persistence
                               #   (LanternData, LanternCodec), and FragileFuel (the fuel that vanishes when moved)
      Crucibles/               # a crucible or bucket standing on the ground: StandingCrucibleManager (the vessel's own stack per cell,
                               #   pick-up, stale sweep, save, snapshot), StandingCrucibleData (its save and wire shape),
                               #   MeltRefusal (what a kiln that refuses a melt input tells the player),
                               #   CrucibleCharge (the pieces a pending charge stands for: the kiln's drawn pile, and the
                               #   unmelted charge dropped when a vessel leaves the hearth), PourView (where a pour's stream
                               #   lands and whether the local player's held pour shows)
      Barrels/                 # the barrel, namespace VoxelEngine.Simulation.Barrels (see "Barrel")
        BarrelContents.cs      # what is in one: liquids by the ml, items by kind, the running recipe's progress; immutable
        BarrelFill.cs          # one liquid in it and its ml
        BarrelStack.cs         # one item in it and its count
        BarrelRules.cs         # GL-free: what goes in and why not, what may leave, the running recipe, what its powder goes off as, the look of a mix
        BarrelFuse.cs          # GL-free: the line the fuse of a powder barrel lies along and where it burns
        BarrelManager.cs       # barrels keyed by cell: putting in, taking out, the filled form when one goes, the sweep, save and wire
        BarrelReadout.cs       # GL-free look-at bars and line of a barrel, the tooltip lines of a carried one
      Building/                # building sites (see "Building sites"): BuildingSite (what is in one), SiteFill (which parts a click
                               #   moves), BuildingSiteManager (all of them: save, snapshot, sweep), BuildingSiteData (saved),
                               #   SiteInteraction (set down, fill, finish; World component)
      Charcoal/                # covered log piles smoldering into charcoal (see "Charcoal piles"): CharcoalPileManager
                               #   (light, smolder, burn, fall in, save, snapshot), CharcoalPile and CharcoalPilePhase (one
                               #   pile's logs and clocks), CharcoalPileShape (whole logs, cover blocks, the flood fill and
                               #   open faces, GL-free), CharcoalPileReadout (the look-at label line and bar)
      Fire/                    # blocks on fire (see "Block fires"): BlockFireManager (the burning cells, strike, ignite,
                               #   extinguish, the fire tick, journal, snapshot, mirror), BurningCell, FireChange and FireEnd (one
                               #   start or end), FireRules (reach, spread and douse chances, rain, wetness, GL-free), IFireHost and
                               #   WorldFireHost (burn a block away through the break path, ash or spilled loot, light an explosive),
                               #   FireSaves (the stations-file form); BurningPile (a lit branch pile's sticks and their burn times)
      Ingots/                  # IngotPileManager: the mixed ingots resting in each ingot pile cell (add, spill, stale sweep, save, snapshot),
                               #   GeneratedIngotPiles (fills the piles worldgen placed, near a player)
      Signs/                   # what is written on signs: SignManager (write, forget, save, the client's mirror), SignText (the
                               #   cleaning rules), SignWriting (one sign's lines and SignAlign)
      Stumps/                  # the log standing on a tree stump: StumpManager (placement, pick-up, wobble, save, snapshot),
                               #   StumpLog (one log's spot, turn and wobble), StumpInteraction (right-click place/lift, left-click blow)
      Chests/                  # chest block entities, namespace VoxelEngine.Simulation.Chests (see "Chests (I-4)")
        ChestManager.cs        # the registry by cell: state created on first use (a ruin chest rolls its loot), the
                               #   spill on a break and the stale sweep, the stations.json capture and restore
        ChestState.cs, ChestSlot.cs  # what a chest holds: per slot one stackable or one tool/gear instance
        ChestLoot.cs           # a never-opened chest's contents from its (tier's) loot table, its cell and the seed
        ChestTransfer.cs, ChestMove.cs, ChestAccess.cs  # the conserving moves between an inventory and a chest, the
                               #   move a click or the wire names, and the reach-checked open and apply both sides share
        NearbyChests.cs        # STACK TO NEARBY CHESTS: a quick stack into every used chest around a player, and its toast
        ChestFilter.cs         # the magnifying glass: its term, how gold the matching chests are drawn and how dim the others
        ChestTarget.cs, ChestTargets.cs  # what a chest screen has open (a chest block's cell or a cart's chest) and
                               #   the reach rule for either that singleplayer and the server share
        ChestLids.cs           # GL-free: which chests stand open (at least one viewer) and what each lid plays (open,
                               #   close, the locked wobble), the viewed cells on the wire (the end of StationState)
      Bells/                   # the bells a right-click rings
        BellState.cs           # GL-free: a bell's state byte, the last stroke's push and the bit that turns over with each
        BellSwing.cs           # one bell mid-swing as drawn: cell, id, lean, and its matrix about the hook
        BellSwings.cs          # GL-free: the bells mid-swing on this side, SwingingCells, the Rung event and the final remesh
      Doors/                   # the swinging doors
        WorldOpenables.cs      # World component: the chest lids and search, the doors and the bells, and their frame
        DoorSwings.cs          # GL-free: the doors that are mid-swing (started by the toggle and by a server's block
                               #   change), their eased progress, the reverse midway, SwingingCells and the final remesh
        DoorSwing.cs           # one door mid-swing as reported each tick: lower cell, id, target state, how open, done
        DoorSwingShape.cs      # GL-free geometry: the shut panel turned about its hinge pin (PanelMatrix, for the
                               #   draw) and the box the panel comes to rest in (RestingBox)
        DoorPush.cs            # moves the local player, the mobs and the drops out of the place a swinging door comes to
                               #   rest in, the shortest free way; the turning panel itself moves nobody
        DoorOccupancy.cs       # whether somebody still stands in an arrived door, which stays passable until they are out
      HellMobManager.cs        # the hell mobs: AI tick, the brute's blow at its impact, the casters' fire bolts
                               #   (MobMissiles; damage + burning), loot, despawn, the hell-only ring spawn (packs by layer)
      KilnBakeChamber.cs       # a kiln's bake chamber (and a bloomery's, for metal): loads one bake input or cold metal up to the cap, bakes it while lit, keeps the results
      KilnCarburizer.cs        # a smeltery's carburizer: packed blooms and coke, the bloomery heat model, steel blooms waiting
      KilnSnapshots.cs         # the kiln registry's stations.json and StationState shape (Capture, Restore, Write, Read)
      KilnManager.cs           # kiln block entities keyed by anchor: fuel, ignition, the crucible
                               #   slot and its melt loop, plus the multiblock integrity sweep
      Drying/                  # the drying rack, namespace VoxelEngine.Simulation.Drying (see "Drying rack")
        DryingAir.cs           # what the air at a rack does: Dry, Roofed or Wet
        DryingRackManager.cs   # racks keyed by cell: the right-click, the drying tick, the sweep, save and wire
        DryingReadout.cs       # GL-free look-at line and bar of a rack
        DryingRules.cs         # GL-free: the air at a rack, and each started peg drying on its own clock
        RackPeg.cs             # what hangs on one peg, for how long and the salt in it
        RackState.cs           # one rack: its block, profile and pegs; hanging, salting and taking a piece, what each peg holds now
        RackUse.cs             # what a right-click did to the hand
      Logistics/               # item movement (P-20): SideRole (disabled, input, output, both), SideRoles (six side roles per
                               #   cell with a store's defaults, saved and on the station snapshot), PipeNetworks (the pipe
                               #   walk both kinds share: the pipes of a kind, a network's ends, PipeEnd), PipeManager (the item
                               #   pipes' transfer, Deliver, DeliverFromStation), StationPorts (a station's ports worked for
                               #   the pipes), StationOutput (a quern's, work station's or stump's product to its pipes first),
                               #   PipeSweep (the sweep clock and gone-pipe cleanup every pipe kind shares),
                               #   FluidPipeManager (the fluid pipes: one source a transfer to
                               #   outlets and barrels, tannin from barrel to barrel; a smeltery's molten metal poured into molds), see "Machine side roles", "Item pipes and the wrench", "Fluid pipes"
      Smithing/                # the iron works, namespace VoxelEngine.Simulation.Smithing (see "The bloomery and the anvil")
        BellowsProbe.cs        # GL-free: the bellows cell a landing body came down on (its middle, then its footprint corners)
        BellowsSquash.cs       # display only: how far each bellows is pressed down by the player feet sunk into it, and
                               #   its swelling back; a squashed cell leaves the chunk mesh (SwingingCells)
        BloomeryManager.cs     # bloomeries keyed by anchor: ore, fuel, heat, smelting, bellows presses at the tuyeres, the
                               #   integrity sweep, save and wire
        BloomeryRules.cs       # GL-free heat model: the band, decay, progress rate (backward when cold), landing heat
        CokeOvenManager.cs     # coke ovens keyed by anchor: fuel, load, products, creosote, the integrity sweep
        CokeOvenSnapshots.cs   # their save rows and their part of the station snapshot
        CokeOvenState.cs       # one oven's contents and the batch rules
        SmithingReadout.cs     # GL-free look-at status lines of a bloomery, a coke oven, and a work station
        SmithingStations.cs    # the bloomeries, coke ovens, work stations and barrels as one unit (World.Stations.Smithing): update, save, wire, and
                               #   Select (a recipe pick)
      WorkStations/            # the work station, namespace VoxelEngine.Simulation.WorkStations (see "Work stations")
        WorldStations.cs       # World component: every station and block entity manager, their wiring and their part of the frame
        WorkStationManager.cs  # anvils, fleshing beams and leather tables keyed by cell: a stack of one input (stack, take
                               #   back, the recipes Offered), the picked recipe (TrySelect, or the only one offered) and its
                               #   tool hits (gated by the tool's gap), save and wire
        WorkHitPulses.cs       # cosmetic: when each station was last hit, read off its state as it is drawn (the stack's jolt)
        StationToolManager.cs  # the tools lying on the crafting stations with their wear, keyed by main cell and upgrade: put,
                               #   take, wear, the sweep of what the state bits no longer say, save and wire
      LeafDecay/               # leaf decay and the orphaned-wood crumble, namespace VoxelEngine.Simulation.LeafDecay
        LeafDecayManager.cs    # the composition root and facade: the scheduled cells, the tick and its slicing,
                               #   ScheduleAround/ScheduleBox from every edit path, TickLeaf/TickWood and the removal
        OrphanWoodCheck.cs     # the orphaned-wood test: the parent-chain fast path, the full TreeSupport search, frame memos
        TipHydration.cs        # the leaf hydration rule on world cells: best-first tip offsets, live tips, tip support
      RandomTicks/             # Minecraft-style random ticks, namespace VoxelEngine.Simulation.RandomTicks (see "Random ticks")
        RandomTickManager.cs   # the clock, the palette skip, the random draws per loaded chunk, the behavior table by id,
                               #   the weather draw after them, Speed (the scenario speed-up), ForceTick/ForceSnowfall (test seams)
        RandomTickCells.cs     # a behavior's cell access: cached reads, IsTopCovered, the frame's WeatheringInputs and
                               #   HeatField, Replace (the full edit path)
        IRandomTickBehavior.cs # what one behavior does to one cell
        GrassSpread.cs         # grassSpread: covered grass dies to dirt, else greens one exposed dirt of its 18-neighborhood
        Soak.cs                # soak: dirt under water with enough water around turns to mud
        GrowDown.cs            # growDown: a vine grows into the air below its strand, up to VineMaxHangLength
        GrowCrust.cs           # growCrust: a salt flat now and then grows a lithium crust in the empty cell over it, spread thin
        FarmlandTick.cs        # farmland: moisture stage, grow the crop on wet farmland, dry bare or covered reverts to dirt
        Ripen.cs               # ripen: a harvestable plant (cotton) grows one stage back toward ripe
        Melt.cs                # melt: heat in reach takes snow a layer at a time and ice to air; warm snow thaws in the sun
      Weathering/              # what the weather and heat do to blocks, namespace VoxelEngine.Simulation.Weathering (see "Random ticks")
        WeatherDraw.cs         # the weather's own random draw of column tops near the players, beside the random tick
        IWeatherDrawBehavior.cs # what the weather does to a drawn column top (Active, Chance, Visit)
        Roofs.cs               # whether anything over a cell keeps the weather off it (block fires, drying racks)
        Snowfall.cs            # the draw's snowfall: a first layer on a top that carries snow, a snow cell grows, cap and drift
        ColumnTops.cs          # the exposed top of a column from under the clouds down, air chunks skipped by palette; none
                               #   on a column that stands into the clouds
        SnowCover.cs           # where snow lies: CarriesSnow/ShedsSnow, SnowfallAt (LocalWeather), CapAt, IsCold
        HeatField.cs           # the heat reaching a cell from warms blocks and lit fires: falloff, palette skip, wall line test
        WeatheringInputs.cs    # this frame's weather, daylight and lit fire cells, handed by World to the random tick
      Support/                 # SupportPop: pops what a changed cell no longer holds up (leaf decay, random tick)
      PlayerCarrier.cs         # puts a player somewhere else for the game's reasons, off cart, mount and hook first
      MobDirector.cs           # World component: the per-frame mob job (the targets, the slime and goblin updates and
                               #   their damage, the blast shove, the mob list and its scenario spawn/damage seams,
                               #   the drain of status-effect block actions into the StatusEffectBlockWriter)
      FrostAttacks.cs          # GL-free WildlifeManager component: the yeti's boulders and roar chill, the frost wisp's
                               #   bolts and warmth drain, billed through the manager's hit and IMobTarget.Chill
      MobMissiles.cs           # GL-free: the shared mob missile flight (hell bolts, skeleton arrows, the king's bones and
                               #   shards): launch (gravity share and life per missile), fly, the touch test (targets only,
                               #   never a mob), an immune target spared, the hits of the frame for the owning manager to bill
      SpawnOrigin.cs           # where a ring search is centered and how that center moves (a target's eye and velocity)
      SpawnTurnTimer.cs        # one ring spawner's clock: a turn every interval (sooner under haste) while its cap allows, targets in turn
      WeightedPick.cs          # GL-free: the weighted roll every spawn rule table shares
      RatPack.cs               # GL-free: which rat packs a plague rat leads (by cave depth tier) and how many rats come
      CritterSpawner.cs        # the critters' own spawn clock and budget: surface, cave, hell and sky searches, groups, the lamp turn
      CritterSpawnRules.cs     # GL-free: which critter a cave or hell floor or a sky island spawns for its biome and hour, by weight
      MobSpawner.cs            # the ring spawn searches, leaning toward a running target's heading: dry land surface (never in a tower footprint), dark caves,
                               #   hell floors, sky island tops; none where man-made light reaches (IsLitByManMadeLight)
      RealmMobManager.cs       # the realm mob managers' shared frame: the capped list, forced spawn, mirrors, the update
                               #   loop (target, hazards, loot, attack, shove, despawn), Hit and the spawn turn
      QuernManager.cs          # block-entity registry for querns, spinning wheels and looms: one unit of material per cell, its turn
                               #   by hand or shaft and, for the last two, the whole turns done on it
      Power/                   # the power networks (P-19): PowerNetworks (GL-free joining and keys, PowerCell, PowerNetwork),
                               #   PowerManager (the sweep, cranks and wheels, speeds and angles, the speeds on the wire),
                               #   MachineManager (P-21: stamp mills, sawmills and mechanical bellows worked at their network's speed,
                               #   the picked recipes, the work cycle a machine's parts show), AssemblerStock (what the chests round an
                               #   assembler hold for a recipe, spent all or nothing, a tool in uses), MachineMotion (each machine's shown
                               #   work cycle, eased after the real one), MachineRecipes (each machine kind's recipe list, fixed order; auto and picks),
                               #   MachineWait, MachineStatus (why a machine works or waits), MachineSides (what stands against a side
                               #   of it, SideLink), MachineReport (both with the chests' stock, for its screen), MachineStructures (the machine multiblocks' integrity sweep), SteamSupply (the one rule of
                               #   what a lit, watered boiler steams), SteamPipes (its steam through the gas pipes to an alembic),
                               #   SteamReach (how near steam a machine is)
      SaplingManager.cs        # the saplings planted in the world (an acorn, or any
                               #   ItemUseAction.PlantTree use), GL-free and main thread only
      MinibossOdds.cs          # a count of ordinary mobs killed and the chance it gives the next to be the miniboss (dire boar, T-rex)
      WildlifeManager.cs       # the wild animals: heeded targets only, the boar's gore at its impact, herds spawned
                               #   on dry surface under the wildlife budget, no idle despawn; its critters come from CritterSpawner
      WildlifeSpawnRules.cs    # GL-free: which species a surface spawn becomes for its biome, by weight; the sea species by water depth
                               #   and biome (the ocean's, fresh water's)
      Scavenging.cs            # the carrion list (fresh kills, bites left) and each vulture's brief: its carrion, whom it watches, whether it is crowded
      InsectSpawns.cs          # GL-free: the centipedes' and dragonflies' share of an underground turn in the insects' home
      GiantScarabSpawns.cs     # GL-free: the giant scarab's share of a cave turn, its desert cave floor search, the night surface's room
      Dinosaurs/               # DinosaurSpawns (where dinosaurs turn up and which one comes) and RaptorPacks (the pack hunt: who
                               #   holds, flanks or leaps), DinosaurRoam (groups on foot move on); the T-rex's TRexAttacks (its blows, its hold, the stones), TRexTrample (the way it breaks
                               #   through leaves and thin trees) and DinosaurDread (the others keep away), namespace VoxelEngine.Simulation.Dinosaurs
      SkyFauna/                # the sky islands' animals (see "The sky islands' animals"), namespace VoxelEngine.Simulation.SkyFauna
        SkyFaunaSpawner.cs     # the sky's wildlife turn: mantas, the fox's clock, a herd, else a jellyfish
        SkyMantaSpawns.cs      # a group of mantas on an open ring between the islands
        CloudSheepHerds.cs     # a herd's spawn on a roomy meadow, its middle, its fear of galeraptors, scares passed on
        FoxPlace.cs            # a place a shrine fox may appear round (the player, or a bell pavilion or gate near them), and the try to put one there
        FoxCaches.cs           # lays and fills the chest a fox dug up, through the full edit path
      SpawnBoosts/             # the spawn boosts (see "Spawn boosts"), namespace VoxelEngine.Simulation.SpawnBoosts
        SpawnPlace.cs          # the places a player can stand in that a boost keys on (flags: shore, ocean, sandy shore, spider den)
        SpawnBoostRule.cs      # GL-free: one boost's row: places, kinds, interval, headroom, ring, tries, group
        SpawnBoostTable.cs     # GL-free: the rows (fish at a shore or at sea, crabs on a sandy shore, spiders in a den)
        SpawnPlaces.cs         # judges a player's places from a few worldgen columns and cells round them
        SpawnBoostClock.cs     # GL-free: per player, the place rejudged each second and a timer per row; the turns due under headroom
        WildlifeBoosts.cs      # the wild animals' boost turns: schools in the ring's water, groups on ground their land rules give
      RaptorAttacks.cs         # what the galeraptors' attacks do: turns, the rake, feather fan, gust (no stacking), the
                               #   rock in the talons and its fall
      SkyMobManager.cs         # the sky mobs: the galeraptors' attacks (RaptorAttacks), the golem's shockwave at its
                               #   slam impact, the sky-band ring spawn on island tops (tier-scaled packs, big-zone golems)
      SandwormGround.cs        # what the worm reads of the ground: the surface height, sand or not, desert or not
      SandwormManager.cs       # the sandworm boss: one at a time, summoned (by a dragonfly wing), hunts, bites, loot, retreat; client mirrors
      SandwormQuicksand.cs     # GL-free: the pools it left: age, slow or poison whoever stands in one; a client's copy
      SandwormStandBlows.cs    # what it does while it stands: flies the venom, throws the scarabs, bills the bow
      ScarabBrood.cs           # the giant scarabs it called or retched: when more may come, and dismissing them with the worm
      SlimeManager.cs          # slimes: hop AI tick, contact damage, loot, ring spawning (surface, and caves but the magma deep)
      Dens/                    # the living spider dens (see "Spider dens")
        TempWebs.cs            # the webshot bow's temporary webs: strung round a hit, cleared on time, slowing mobs, the
                               #   client's mirror from cells, the drawn spread pose
        SpiderDenManager.cs    # hatches a broken sac, bursts trampled and nearby sacs, raises each den's broodmother
                               #   with her saved respawn cooldown
        WithheldDenSave.cs     # dens.json: which extra dens a saved world goes without, worked out at its first opening
      Garden/                  # the Lost Garden's living side, namespace VoxelEngine.Simulation.Garden
        GardenMobManager.cs    # its room mobs: raising them (TrySpawn, Place), the wake rules, blows, seeds and bolts
      Museum/                  # the museum pedestals (see "Museum pedestals" in content-blocks-items.md); namespace VoxelEngine.Simulation.Museum
        MuseumPedestals.cs     # their space and the bones in its first cells' state bytes: raise, set, take out, take down, the sweep
        Pedestal.cs            # one as its cells had it when read
        PedestalInteraction.cs # the right-click: a part in, crouched all out, the refusals
      Nests/                   # the paper nests (see "Giant Wasp" in entities.md)
        WaspNests.cs           # lets a nest's wasps out, sends them after whoever hurt it, smoke, losses saved with the stations
      Ents/                    # the living forest ents (see "Forest ent" in tower-and-bosses.md)
        ForestEntManager.cs    # raises one, runs and bills its fight, keeps the player out of a sleeper's trunk, reports its death
        EntGrove.cs            # stands one asleep on each site near a player; the slain ones, saved with the stations
      Igloos/                  # the living igloos (see "Igloos")
        IglooDwellers.cs       # stands a lived-in hall's yeti behind its fire when a player nears, with its saved
                               #   respawn cooldown
      Caves/                   # cave spawning by cave biome, namespace VoxelEngine.Simulation.Caves (see "Cave mobs")
        CaveSpawnSearch.cs     # the cave spawn search's parameters: ring radii, tries, heights, light limits, allowed biomes
        CaveBiomeResolver.cs   # the delegate the search asks a standing cell's cave biome through (a test seam)
        CaveSpawnRules.cs      # GL-free: the biome masks, slimes everywhere but the magma deep, the goblin weight per biome,
                               #   the cave mob kind per sub-biome, the spiders' share of every cave and the scorpions'
                               #   of the desert's (KindFor), the scorpion's surface biome and hour
        CaveMobManager.cs      # the cave mobs: the shardlings' shards (MobMissiles; damage + frostburn), the spore burst
                               #   (spore), the magmaborn's burning blow, the spiders' venom bite, the scorpion's pinch
                               #   and sting, loot, despawn, the ring spawn by cave biome, roll and tier, the rare night
                               #   spider on the surface and the desert's scorpions; the volcano dungeon's kinds and bolts
        CaveSurfaceSpawns.cs   # the cave mobs that come up to the surface, each on its own timer under the natural cap:
                               #   the night spider, the desert's scorpions and its mummies, which it also sinks by day
        PharaohCurses.cs       # the pharaohs' cursed orbs in flight: the ones that turn after somebody, stopped by obelisks, gone with him
        VolcanoShaftSpawns.cs  # who spawns in a volcano's dungeon: InComplex, a hall's guards by post and tier, the hall a
                               #   target rouses
        VolcanoGarrisons.cs    # which halls have been roused and how long each stays quiet
        VolcanoBoss.cs         # the boss's summoning: an ember heart in the lava opening raises the Magma Elemental
        VolcanoDeck.cs         # the arena deck's breakable cells: cracked, glowing, fallen by the fight, grown back with none on
        VolcanoRockfall.cs     # the boss's boulders and bombs in flight: launched on a solved arc, gone when their mark lands
      Explosives/              # everything that blows up, namespace VoxelEngine.Simulation.Explosives (see "Explosions" in
                               #   architecture-and-worldgen.md)
        ExplosionManager.cs    # owns what has a lit fuse: lights blocks, takes thrown sticks, sets off what is due within a
                               #   budget a frame, chains what a blast reaches
        Blast.cs               # one blast: center, radius, damage, owner, and the damage at a distance
        BlastCrater.cs         # the hole it makes: clears the sphere, its loot, what lost its support, then the world's hooks
        BlastHarm.cs           # what it does to players and mobs: damage by distance and a shove
      Garden/                  # the Lost Garden's living side, namespace VoxelEngine.Simulation.Garden
        GardenBossManager.cs   # raises a boss in its hall, runs and bills its fight, keeps its room mobs, reports its defeat once
      Pyramids/                # the desert pyramids' living side, namespace VoxelEngine.Simulation.Pyramids (see "Desert
                               #   pyramids" in layers-and-structures.md)
        PyramidManager.cs      # a record per visited pyramid; raises the pharaoh, wakes sarcophagi, runs the traps,
                               #   conquers on the pharaoh's death; the site lock (IsLocked); saves and the client's boxes
        PharaohFight.cs        # one fight for the burial chamber: gathers, seals, times the rise, keeps in and out, ends
        PharaohFightHooks.cs, PharaohFightState.cs  # what it asks of the world; how it stands after a frame
        PharaohSceneShots.cs   # the three camera shots of the pharaoh's rise
        BurialChamber.cs       # the chamber as its fight sees it: who is in it, the doorway, free places to stand
        ChamberSeal.cs, SlabCell.cs  # the doorway's slab: shut, kept standing, opened row by row
        PyramidRecord.cs       # what a world remembers of a pyramid: conquered, risen sarcophagi, sprung traps
        PyramidTraps.cs        # one pyramid's traps on the authoritative side: dart, spike, crumble, sand, boulder, each
                               #   with a tell, set off by a player's step, hurting mobs too; the darts in flight
        PyramidMobRules.cs     # GL-free: when the desert's surface mummies spawn (night, rarely day) and sink (day, outside a
                               #   pyramid, their leave spent)
      Traps/                   # the traps the pyramids and the jungle shrines share, namespace VoxelEngine.Simulation.Traps
        DartRows.cs, TrapDarts.cs  # a row that fires after its tell; the darts in flight and whom they hit
        SpikeTiles.cs, SpikeBlocks.cs  # tiles that warn, thrust and draw back; the blocks a set of them is made of
      Shrines/                 # the jungle shrines' living side (see "Jungle shrines" in layers-and-structures.md), namespace
                               #   VoxelEngine.Simulation.Shrines
        JungleShrineManager.cs # a record per visited shrine; the bowls' clicks, traps, nests, sinking doors, site lock, saves, wire
        JungleShrineRecord.cs, ShrineBowls.cs  # what a world remembers of one; a stone passed from bowl to bowl
        DoorBolt.cs            # the bolt in the lower door, heaved up notch by notch from below
      OpenedSites.cs           # a client's boxes of the conquered or opened sites, as the station snapshot carries them
      Scenes/                  # cutscenes, namespace VoxelEngine.Simulation.Scenes (see "Scenes" in player-systems.md)
        SceneStage.cs, Scene.cs  # takes players to watch camera shots, spares them, gives each back once; one scene's clock
      SiteLocks.cs             # the world's one site lock over the pyramids, Lost Gardens and jungle shrines (ChunkManager.SiteLock) and
                               #   its chest lock over the towers too (ChunkManager.ChestLock)
      Garden/                  # the Lost Gardens' rules, namespace VoxelEngine.Simulation.Garden (see "Lost Gardens" in
                               #   layers-and-structures.md)
        GardenManager.cs       # a record per garden players came near: the lock, the placing rule, a hand on a gate, Conquer, saves,
                               #   the wire; ticks the rest of this folder
        GardenRecord.cs        # what a world remembers of a garden: conquered, its progress, the gate cells still to clear
        GardenProgress.cs      # GL-free rules: finished rooms, the key ring per floor, opened gates; saved and mirrored
        GardenDealUpgrade.cs   # opens the begun floors of a save whose gardens were dealt otherwise
        GardenGates.cs         # opens, rattles and sweeps gates, grows and drops a fight's vines (GardenGateAnswer, GardenGateToast:
                               #   what a shut gate tells the hand on it)
        GardenRooms.cs, GardenKeys.cs  # a rest room finished by walking in, a floating key taken; where a key floats
        GardenFights.cs        # when a fight room's fight starts, resets and is won; the hooks to the garden mobs
        GardenFight.cs, GardenFightState.cs, GardenWaves.cs  # one running fight, how it stands, what each wave sends
        GardenSpots.cs         # free ground for a mob in a room, apart from the others and from the players
        GardenGarrison.cs, GardenGarrisons.cs  # GL-free: who lives in an unfinished key or puzzle room; the ones standing there
        GardenHalls.cs         # raises the hall's boss when somebody comes near, lets it go when all have left
        GardenLife.cs          # wires fights, garrisons and halls to the world's garden mobs and bosses
        GardenScenes.cs        # plays a finished floor's scene and opens its symbol gate in it
        GardenSceneShot.cs     # that scene's shot of the gate, short of the first block in its way
        GardenShow.cs, GardenShowKind.cs  # one thing to show and sound of a garden, for every side with a screen
        GardenStatues.cs       # the gardens' statues: what they hold, sealed hands, turned heads, gazes, the crumbling, saves, the wire
        GardenStatue.cs        # one statue: its spot, cell, body yaw and what changed since it was carved
        StatueChange.cs, StatueUse.cs  # what changed about one (saved and sent); a player's click on one (GardenStatues.Used)
        StatueInteraction.cs   # the right-click on one: give a unit, take it back, touch
        StatuePose.cs          # the figure's IBonePose: head yaw and pitch, arms from hanging to held out, turning wrists, cupped hands
        StatueLook.cs          # how a figure looks at one moment (pose, tremor, cracks) and the matrix of what it holds
        Puzzles/               # the puzzles at play, namespace VoxelEngine.Simulation.Garden.Puzzles
          GardenPuzzles.cs     # World component: wakes, ticks and shows them, uses and steps, finished rooms, saves, mirrors
          GardenPuzzleState.cs # what is remembered of one: garden, room, kind, bytes
          LivePuzzle.cs        # a puzzle's living half: Use, Step, Tick, Looks, FaceOf, its state
          LiveFlowerSequence.cs, LiveHiddenWall.cs, LiveCountingDials.cs, LiveStatueGifts.cs, LiveWatchedButton.cs,
                               #   LiveRootChannels.cs, LiveSafePath.cs, LiveTallClimb.cs, LiveWaterfall.cs: the kinds
          ChannelFlow.cs, ChannelTileFlow.cs  # the root channels' water on its way: filling, draining, turning tiles, leaks
          IPuzzleStage.cs      # the world as a puzzle sees it: a sound, a drop, a cell, a body, a statue's hands
          IGardenRooms.cs, FinishedRooms.cs  # where a solved room is reported; the plain stand-in
        Restoration/           # restoring water at work, namespace VoxelEngine.Simulation.Garden.Restoration
          PetrifiedRestorer.cs # soaks petrified drops and turns one of a pile at a time back (authoritative)
          PetrifiedSoak.cs     # whether a drop is soaking: one rule for the simulation and every side's show
          DryGround.cs         # the standable cell nearest to a cell of water
      Swarms/                  # the insects weapons call, namespace VoxelEngine.Simulation.Swarms (see "Called swarms" in player-systems.md)
        SwarmManager.cs        # World component: calls, caps, hunts, bites; Swarm.cs one swarm's flight and phases
        SwarmPrey.cs           # whom a swarm may bite, and the nearest of them
        SwarmBoard.cs          # the views posted (authoritative) or mirrored (client); SwarmView.cs, SwarmKind.cs, SwarmPhase.cs
        SwarmCall.cs           # what an item calls: a kind and how many
      Tower/                   # the battle tower's simulation, namespace VoxelEngine.Simulation.Tower
        SkeletonManager.cs     # the skeletons: forced spawn only (Spawn(position), under the hard cap), the rake at
                               #   its impact, the arrows (MobMissiles), loot, despawn, client mirrors; no ring spawn; reports a
                               #   bound skeleton's despawn, leash release or idle crumble back to its piles (TakeReleased,
                               #   with where it stood) so its floor owes it a pile there
        TowerManager.cs        # the floor locks (see "Battle tower"): records materialized near a player, the recount, owed
                               #   and leash, the door judgement and the living room it leaves (TakeSummonRoom), the capped sweep,
                               #   ClearFloor, Detail, stations.json and the wire;
                               #   the roof altar: JudgeAltar, BeginRitual, UpdateAltars/SettleAltars, the BossDefeated event;
                               #   a defeated tower's collapse (TowerRules.CollapseDue, saved with the tower)
        TowerCollapse.cs       # the staged, capped, resumable collapse of a defeated tower into its TowerRuin: a top-down
                               #   layer cursor under a scan budget, unloaded chunks waiting, the saved NextY/Waiting/Done
        TowerDomeFalls.cs      # a defeated tower's forcefield on its clock (DomeSeconds): waits for the king to finish dying, takes
                               #   those at the tower to the scene, clears the dome's cells as their film goes; before any collapse
        TowerDomeShape.cs      # GL-free: a record's dome for the scene: altar, hit, base, radius, reach, points on the film
        TowerSceneShots.cs     # the scene's three shots, each from the first spot round the tower with a clear line to the dome
        SkeletonKingManager.cs # the Skeleton King: forced spawn only, one per tower (StatusFor), the slam shockwave and its
                               #   bone shrapnel, the bone volley (both MobMissiles), the summoned minions (capped), the
                               #   empty-server fade, client mirrors
        KingStatus.cs          # None / Alive / Killed (health 0) / Fading (a despawn with health left): what a tower's king is
        TowerAltarState.cs     # Dormant / Ritual / Awake / Defeated: a tower's altar
        AltarVerdict.cs        # Begin / Sealed / Stirring / Awake / Defeated / NoTower: what an altar click comes to
        TowerRecord.cs         # one tower: key, center, radius and a TowerFloorState per floor, the altar state, cell and the
                               #   king's home; Build (explicit data, the test seam), FromSite (the one PileCells/DoorCells scan)
                               #   and Mirror (the client's copy)
        TowerFloorState.cs     # one floor: band, piles, door cells and the ones still to sweep, living, owed, piles left,
                               #   alive and the door bit
        PileState.cs           # one bone pile (an entity-style spot, not a block): free position, raised, alarmed
        OwedSkeleton.cs        # a despawned bound skeleton: its floor and the spot it stood, which becomes a pile
        SkeletonPileManager.cs # a floor's piles: each raises its one skeleton for a non-immune target in range, then is
                               #   gone; owed piles (where skeletons despawned) rise the same way; never writes blocks
        TowerRules.cs          # GL-free: the pile trigger, floor awake, the door rule, spawn points round a pile, the leash,
                               #   the tower's living limit and who counts as near it (LivingLimit, PlayerNear),
                               #   the altar verdict (AltarVerdictOf), the collapse gate (CollapseDue)
        TowerBlockWriter.cs    # the capped writer past `unbreakable` (Chunk.CollapseWriteAt plus every edit-path hook): the
                               #   BT-4 doors and depleted piles (TryClear), BT-8's collapse (TryReplace, which spills a replaced
                               #   chest and tells the replaced hook, the collapse show); TowerWriteResult.cs is its answer
                               #   and TowerWriteResults.cs says when one is settled
        TowerReadout.cs        # the look-at status line of a pile, a sealed door or the altar, and the altar's toasts
      TopplingTree.cs          # a felled tree: the wood TreeSupport finds cut off plus its canopy, meshed on a worker by
                               #   CellBatchMesher (one mesh per chunk it spans), dropped as a rigid body (FellBody), then popped out as drops
      TreeFell.cs              # a fell as the server sends it (blocks, pivot, direction) for clients to replay
      FellContacts.cs          # GL-free: per block, the points that touch the ground (thin wood reaches half its diameter)
      FellSegments.cs          # GL-free: the segments a felled tree breaks into and how a struck piece splits
      FellPart.cs              # one rigid piece of a felled tree: its blocks, FellBody and meshes (a branch snaps off into its own);
                               #   takes in its worker-built mesh on the main thread
      FellBody.cs              # GL-free rigid body of a felled tree: point masses, gravity, stump pin, terrain contacts, settle
      FellTerrain.cs           # the world as a felled tree feels it: what stops it, what snags a branch, what holds the pin
      TreeGrowthResult.cs      # the outcome of one TreeGrowthWriter call: its status,
                               #   the root cell, the added nodes and the written cells
      TreeGrowthStatus.cs      # what one TreeGrowthWriter.Grow call did
      TreeGrowthWriter.cs      # reactive growth on the live world: rebuild a tree from its wood state bytes (found from
                               #   any of its wood cells, or down a column; or plant a sapling), GrowFurther in a
                               #   WorldTreeSpace, write the difference back (wood, shells, leaves, the climbing spiral);
                               #   TreeGrowthResult.cs / TreeGrowthStatus.cs are its result
      Maps/                    # the map items' places, namespace VoxelEngine.Simulation.Maps (see "Tower, volcano, pyramid and lost garden maps")
        MapPlace.cs            # Tower / Volcano / Pyramid / LostGarden / Den: the kinds of place a map marks
        MapPlaces.cs           # each kind's content name (and map icon), label, locate range, worlds and toast texts
        PlaceMarks.cs          # the places of one kind a player marked (columns, marking order; a VersionedSet), saved as [x, z] pairs
        PlaceMarking.cs        # the rules: find the nearest unmarked place (thread-safe), the skip snapshot, forget conquered towers
        MapReadings.cs         # a map's read on the authoritative side: background search, mark and spend, toasts, a tower's fall
      Growing/TreeTending.cs   # World component: the sapling clock and the trees ash, spells and scripts push on
      Landmarks/WorldLandmarks.cs # World component: the managers of the towers, pyramids, shrines, gardens, dens, igloos, nests and ents
      Populations/MobPopulations.cs # World component: every mob manager and its live mobs, and a client's mirror frame
      Waystones/               # the waystone registry and discovery, namespace VoxelEngine.Simulation.Waystones (see "Waystones")
        DiscoveredWaystones.cs # GL-free: one player's discovered waystones (cell + name at discovery) and their version
        WaystoneDiscovery.cs   # what one player's activation came to: the record, may rename, new to the player
        WaystoneManager.cs     # the world's registry keyed by the lower half's cell: lazy records, first discoverer, rename,
                               #   lost marking (break hook + sweep), either half -> its cell, stations.json Capture/Restore
        WaystoneNames.cs       # GL-free: the mod's random name (4 consonant-vowel pairs) and the rename sanitizer
        WaystoneRecord.cs      # one registry row: name, first discoverer id, lost flag
        WaystoneScrollComponent.cs # the waystone a scroll is bound to (cell, name), on its stack
        WaystoneScrolls.cs     # binding paper to a known waystone and reading a scroll, for the local or a server's player
        WaystoneRealm.cs, WaystoneRealms.cs  # surface / underground / hell / sky; GL-free Classify by the bands and the
                                              #   column's surface, and the list's tag
        WaystoneTeleport.cs    # GL-free teleport rule: IsAtWaystone, Judge (current, discovered, registry row, lost, mana over
                               #   half unless free) and TryPay (drains); WaystoneTeleportVerdict.cs its answer
        WaystoneArrival.cs     # GL-free arrival search over IArrivalCells: the nearest free two-cell spot facing away, on top
                               #   of the stone, or Unloaded; ArrivalCell.cs, IArrivalCells.cs, ChunkArrivalCells.cs (the live
                               #   chunks), WaystoneArrivalSpot.cs and WaystoneArrivalStatus.cs are its seam and answer
        WaystoneTravel.cs      # World component: the local trip, holding the camera over an unloaded destination, then landing;
                               #   a client's hold on the spot the server landed it on (BeginLanding)
        WaystoneVisits.cs      # World component: the registry and what players do there: discover, rename, travel
        WaystoneArrivalHold.cs # GL-free: a server player's trip waiting for its destination (HoldEye; Step: the spot once
                               #   loaded, on top after the timeout)
    Startup/                   # what the game loads as it opens, off the main thread (see "Startup order" in content-blocks-items.md)
      FilesAhead.cs            # one kind of file, decoded on a worker before its loader takes it; a plain load when not queued
      StartupContent.cs        # the content tables, block tiles and baked models on a thread of their own; Finish waits for them
      StartupFiles.cs          # queues the JSON, bbmodel, PNG and WAV files in loading order and runs the workers over them
    Status/                    # status effects at run time (MG-4b), see "Status effect schema"
      StatusEffectSet.cs       # GL-free per-target set: apply (refresh, never stack), tick (DoT, block actions), the
                               #   lowest move/attack factor, the client mirror mask, the tint
      StatusEffects.cs         # the one Apply API (a Mob, an IMobTarget, a PlayerHealth), authoritative only
      StatusEffectBlockRule.cs # GL-free: which cell an ignite/freeze/thaw converts, and whether it holds something up
      StatusEffectBlockWriter.cs # the authoritative block writes with every edit hook, capped per pulse and per frame
    UI/                        # UI state, layout and rules, mostly GL-free (UIRenderer's page renderers in Rendering/Overlays draw them): canvas, font, settings
      FontMetrics.cs           # GL-free TrueType bake and CPU glyph layout (printable ASCII, any run length, a cap-box-centered
                               #   layout); MatchCapHeight scales a second font so one draw scale means one cap height in both;
                               #   tests measure the real fonts with it (Support/UiFonts)
      BitmapFont.cs            # FontMetrics plus the baked atlas uploaded as a GL texture
      GlyphInstance.cs         # one laid-out glyph: center, size and atlas UV
      UiFont.cs                # the two faces: Display (kongtext: titles, buttons, tabs, counts) and Body (Pixel Operator, CC0: rows, labels, fields)
      Bevel.cs                 # GL-free twin of ui-fragment.glsl's pixel bevel: Classify (outline, light/dark band, fill, cut corner)
                               #   and Shade per point, For packs the uBevel* uniforms;
                               #   BevelStyle.cs (colors, chamfer, widths, Lerp)
                               #   and BevelBand.cs beside it
      TextBlock.cs             # GL-free overflow rule for a box of text: wrap, shrink to a floor, cut the last line only then (FittedBlock)
      TextAlign.cs             # left, center or right lines in a text block
      HeaderIcons.cs           # the item or block beside each page title and settings section header, by content name
      GameSettings.cs          # player settings with JSON persistence (settings.json; Load reports whether graphics were
                               #   saved), the Graphics options as one record, the picked preset, plus the HOST page's last port and
                               #   UPnP choice (HostPort, HostUpnp; not reset with the settings)
      Primitives.cs            # Vertex-layout mesh factories for simple shapes
      ScrollList.cs            # scrolled equal-height row math: clamp, visible range, row at a point
      TextFit.cs               # GL-free single-line fit: shrink to a floor, then an ellipsis, reporting whether it cut
      TextWrap.cs              # GL-free word wrap against a measure delegate (+ WrapRanges: the same lines as slices of the source)
      UiTheme.cs               # the spacing scale, border widths, text sizes and palette every list-based UI draws with, and
                               #   the look in use (Look; Bevels, Paint, PlateInk, RowRule from it)
      Look/                    # UiLook.cs (one material: its sheet, palette and bevel styles), UiLooks.cs (the four, one an
                               #   age), FrameFitting.cs (a piece on a big frame's edge: sprue, strap), SkinSheet.cs (where each
                               #   piece lies on every look's sheet, how far the frames reach), SkinPiece.cs (one nine-slice)
      RarityStyle.cs           # how a rarity dresses an item: its color and chrome layer strengths (RarityStyleConfig);
                               #   the one table the [E] rows, chest rows and tooltip share; Common has no chrome
      RarityChrome.cs          # GL-free twin of ui-fragment.glsl's rarity chrome: packs the uChrome* uniforms (For)
                               #   and evaluates the border, glow, wash, sheen and sparkles (Shade)
      UiCanvas.cs              # the virtual UI canvas: reference size, uniform scale, scissor rects
      Widgets/                 # GL-free widget layouts the renderers only draw: UiRect, PanelFrameLayout, WidgetState and the
                               #   WidgetStates rule, TabStripLayout, ListRowLayout, SlotMarkers (the corner each slot text marker owns), TextBoxLayout, ScrollViewLayout, TooltipLayout,
                               #   TableArtLayout (a table drawn at a whole scale, its texels as rects, its CLOSE tab: the arcane
                               #   screens), AspectIconLayout (an aspect icon at whole window pixels per texel, or its half), PointerDrag (one press-drag-release carrying a payload: a release in place is a click, elsewhere a
                               #   drop), DropdownState (a drop-down list's open flag, row geometry and click rule, drawn by
                               #   DropdownRenderer); the kit the [E] panel and chest card build on
                               #   (see "List-based UIs" in rendering.md); ScrollbarLayout (a list's thumb and which edges have more
                               #   past them), HoverTweens (a button's eased hover, keyed by its rect), SmoothScroll (a list's eased
                               #   scroll: a target and the shown offset), WheelSteps (wheel deltas, a touchpad's fractions
                               #   included, to whole steps for the hotbar, the staff slot and the Codex Arcana's lists) and SelectionFade
                               #   (a list pick's cross-fade); ColorPickerState, ColorPickerLayout and ColorPickerPart (a color picker, see "The character
                               #   page" in launch-and-saves.md); SearchListLayout and SearchListState (a searched, scrolled list panel:
                               #   the waystones and the waypoints), ButtonIcon (the glyph of a small icon button) and DoubleClick (two
                               #   clicks close in time and place)
      Crafting/                # the crafting page's list, GL-free (see "The crafting list" in recipes-and-metalworks.md)
        CraftChoice.cs, CraftChoices.cs  # a way to make an item (recipe + item per ingredient); the ways a player's inventory keeps
        CraftOptions.cs        # which ways the stock allows now, how many crafts of one, whether there is a choice
        CraftRow.cs, CraftPick.cs, CraftMade.cs  # one item of the list; what a click on it does; the answer after a craft
        CraftList.cs           # the list's state: rows, the open one and its picks, the slip guards
        CraftListLayout.cs, CraftRowLayout.cs, CraftWaysLayout.cs  # geometry of the list, a row, an open row's ways
      Steps/                   # the steps to an item behind a crafting row's [?], GL-free (see "The steps to an item" in recipes-and-metalworks.md)
        StepWay.cs, StepKind.cs  # one way to get a thing: what a run takes and gives, where; how the steps treat it
        StepWays.cs            # every way the content knows, by what it gives: all recipe kinds and the sources
        StepSources.cs         # where a thing comes from in the world: blocks, plants, creatures, chests
        StepResolver.cs        # walks back from an item to one road without loops, and which way it takes where there are several
        StepRoute.cs           # the picked way of each thing, their order and how many of each are needed
        StepPlan.cs, StepRow.cs, StepPart.cs  # the steps on show, one of them, one thing it takes
        RecipeStepsView.cs, RecipeStepsLayout.cs  # the popup's state (item, flips, scroll) and geometry
      AmountMenu/              # the "how many?" popup, GL-free: AmountMenuView (the count rules), AmountMenuLayout,
                               #   StackShares (Shift all, Ctrl asks, else one: every container row and Q in the panel)
      CompassPanel/            # the compass's panel, GL-free: CompassPanelView (a row per kind, the click), CompassPanelLayout
      ChestFilter/             # the magnifying glass's chest search screen, GL-free: ChestFilterView, ChestFilterLayout
      Sign/                    # the sign's edit screen, GL-free: SignView (fields, focused line, alignment), SignLayout
      Machines/                # a machine's screen, GL-free: MachineView, MachineScreenLayout (HitAt), MachineLane, MachineHit,
                               #   MachineStateText (the state line and what to do), MachineScreenTexts
      SideConfig/              # a pipe's side configuration panel, GL-free: SideConfigView, SideConfigLayout (rows, toggles,
                               #   role buttons, CLOSE, HitAt), SideConfigHitKind
      Building/                # the sign beside a building site, GL-free: SiteSign (rows and hint), SiteSignLayout
      StationTools/            # a crafting station's window of tools, GL-free: StationToolsView, StationToolSlot (an upgrade and the
                               #   tool there), StationToolsLayout (panel, slots, CLOSE, SlotAt)
      Fishing/                 # fishing's UI, GL-free (see "Fishing" in player-systems.md; FishingInput drives it)
        BaitMenuView.cs        # the bait menu's state: open flag, the baits held, the hook's bait, hover, the transition
        BaitMenuLayout.cs      # the bait menu's geometry: panel, title, the hook line, bait cards, TAKE OFF, CLOSE; HitAt
        BaitMenuHitKind.cs     # what a point on the bait menu hits
        FishingBarLayout.cs    # the reel minigame bar's geometry: the track, zone, marker, progress and outside strips
      Forge/                   # a work station's recipe list or a smeltery's metal list, GL-free (ForgeRenderer draws it,
                               #   ForgeInput drives it)
        ForgeListKind.cs       # what the list lists: a station's recipes or a smeltery's molten metals
        ForgeView.cs           # open flag, the kind, the station (pool, bare-handed), its name, its stack and the recipes offered for it (or the
                               #   molten metals and the pick), hover, transition
        ForgeLayout.cs         # canvas geometry of the panel, the card grid and CLOSE, and HitAt; ForgeHitKind.cs
      Dungeons/                # the strip of the dungeon the player is in, GL-free (see "Dungeon strip" in player-systems.md)
        DungeonStrip.cs        # it over time: the slide, pieces cracking in turn (DungeonTally), jumps, keys flying in
        DungeonStripLayout.cs  # where everything goes (DungeonStripPlan, DungeonRowPlan), clear of the boss bar
        DungeonThemes.cs       # each dungeon's DungeonTheme: name, emblem, color, its boss's DungeonBossFace
      Hud/                     # HUD widgets: chat, clock, compass, crosshair state,
                               #   toasts, hotbar feedback, look label, tooltips, screenshots
        Passing/HudState.cs    # World component: what the HUD shows for a while (toasts, pickups, damage numbers, hit marker)
        LookAspects.cs         # the look label's aspect line for the Codex Arcana's holder: amounts when studied, else unstudied
        BossBarPieces.cs       # which bars the boss bar shows, how wide and how full: a dead pool's bar closes (HudRenderer)
        BossBarState.cs        # what one frame's boss bar draws: the boss's name, health share and pools (BossSelection)
        Chat.cs                # ChatKind/ChatMessage (with its optional ChatLink and waypoint), ChatView (log/input/history, Suggest, the
                               #   Completion) and ChatLayout (with the completion popup's geometry)
        ChatCompletion.cs      # GL-free command autocomplete of the chat input: Sync, Tab cycling (Cycle), the ghost text
        ChatLink.cs            # a clickable span of a chat line and the command a click suggests (FitsIn)
        ChatLogLayout.cs       # GL-free chat log layout shared by the draw and the click hit-test: the shown messages, their
                               #   wrapped lines, where a link lies on every line it spans (LinkAt) and a shared waypoint's card
                               #   (WaypointAt)
        ChatLogCard.cs         # one laid-out waypoint card: its message, waypoint, box and alpha
        ChatLogLine.cs         # one laid-out log line: its message, text, top, alpha and its part of the link
        Clock.cs               # pure clock math behind the HUD's held-clock readout (see TopStripRenderer.DrawClock)
        ClockFace.cs           # which frame of its sheet a clock item shows: the hands or the sun and moon disc
        Compass.cs             # HUD compass heading math
        DebugInfoLines.cs      # the X overlay's info block lines (biome, light, chunk/local cell, facing), pure
        CrosshairState.cs      # throw charge, break or split progress and hit marker, handed to the UI pass
        DayToast.cs            # the dawn watch behind "Day N"
        HitMarker.cs           # the crosshair's connecting-hit X: its flash clock and fade
        LiquidBar.cs           # GL-free side of ui-fragment.glsl's liquid bar (mana, stamina): For packs the uLiquid*
                               #   uniforms, EdgeStrength, Pulse, StepGhost (the drain ghost);
                               #   LiquidBarStyle.cs (deep and bright color, breath) beside it
        HotbarNameFade.cs      # the selected item's name over the hearts after a switch
        HotbarPickupPop.cs     # the bump a hotbar slot gets when its count rises
        PickupFlyIcons.cs      # GL-free ring of collected-drop icons arcing into their hotbar slots
        HudToast.cs            # one hold-then-fade HUD line (the day toast, a first find, packs full)
        PickupFeed.cs          # bottom-right "+N (total)" rows of recent pickups: same item merges, a row leaves 3 s after its last pickup
        ItemTooltip.cs         # the hover panel's lines, built from the item's own fields; Hover packs them with the rarity
        HoverTooltip.cs        # the tooltip one frame shows: anchor, lines, line colors and the hovered item's rarity
        EntityLookLabel.cs     # the look-at label for a mob: the crosshair-ray pick, name, attitude line, health bar, effect mask
        LookLabel.cs           # the look-at label's rule: name, "Unknown", the mineable flag
        LookLabelState.cs      # what one frame's label draws: text, flags, cell, state byte, light, detail line, station bars
        StationBar.cs          # one progress bar (caption, fraction, fuel/progress/done kind)
        TapReadout.cs          # the bars under a tap hole: the latex it has left or that it is dry, and with an extractor in
                               #   hand the offhand vessel's fill
        StationBars.cs         # GL-free builders of the bars: campfire fuel + cook slots, kiln, bloomery, work station,
                               #   quern, mold
        ArcanaWorksReadout.cs  # GL-free: the look-at label over an alembic (input, gases, why it stopped) or an orb table
        ScreenshotPaths.cs     # where F2's capture lands and what it is called
        StaffSlotIndicator.cs  # GL-free, cached label of the held staff's selected spell slot (StaffSlotText), drawn by
                               #   HudRenderer.DrawStaffSlot right of the hotbar
        StaffSlotText.cs       # what a staff slot holds, in words: a circle's spell name, or empty
      Riding/                  # riding's HUD: MountVitals (what the card shows of the ridden mount), MountCardLayout (its GL-free geometry)
      InventoryPanel/          # inventory, item stacks, hotbar, the [E] panel, crafting rules, creative catalog, search
        CrucibleComponent.cs   # what a crucible holds: one CrucibleMetal per molten material (molten + pending ml),
                               #   immutable, sorted, empty metals dropped; the last charged input
        CrucibleMetal.cs       # one metal in a crucible: material id, molten ml, pending ml
        CreativeCatalog.cs     # GL-free browsable catalog of every item of the shown categories, grouped by category and name-sorted
        InventoryTabs.cs       # GL-free: which category lists an id (TabOf) and what the shown categories list (Entries: stacks and
                               #   instances together, grouped in the filters' order), apart from the storage pool
        HotbarLayout.cs        # hotbar strip geometry shared by the draw, its hit-test and the panel
        HotbarSlot.cs          # one hotbar slot: a stackable id or a tool instance (the default is empty)
        HandScope.cs           # using-scope that points Inventory's Selected* readers at the offhand while a use runs
        Inventory.cs, ItemStack.cs  # the three pools, the hotbar, stacks and their components
        InventoryCategory.cs   # a storage pool, and the panel tab and room an id takes (Blocks, Tools, Misc, Crafting, Gear)
        InventoryCrafting.cs   # GL-free crafting rules behind Inventory's CanCraft/CanCraftBatch/TryCraft forwarders
        InventoryPanelLayout.cs # [E] inventory list geometry: the filter chips, the search field and view switch, the catalog buttons, rows
                               #   and scrollbar hit-testing
        InventoryGridLayout.cs # its grid view's cells: columns, gaps, cell rects and their hit-test
        ListShape.cs           # how many entries the list shows, and as rows or cells
        SidePanelLayout.cs     # the side panel's geometry beside the list and as tall: page buttons, recipe
                               #   search and crafting list, the equipment region; the chest card takes its place
        SidePage.cs            # which page the side panel shows: crafting or equipment
        InventorySaveCodec.cs  # Inventory's player.json mapping (Export/Import forwarders), HandledComponentTypes
        InventorySearch.cs     # GL-free matching behind the two search fields: owned items, and the crafting list's items by
                               #   name or ingredient
        InventoryView.cs       # [E] panel state: the filter chips (multi-toggle, none on = all), the side page, the item and
                               #   recipe searches, picks, scrolls, focus; ResetForNewWorld between worlds
        PanelTabLabels.cs      # the filter chips' titles and counts
        RowEquip.cs            # equipping a listed row: the right-click (gear worn or taken off, a tool or a stackable into
                               #   the selected hotbar slot), a drop onto a hotbar or equipment slot, and whether a row is
                               #   on the hotbar or worn; returns the intent that mirrors a change
        RowDrag.cs             # a pressed [E] row or hotbar slot that lifts into a drag once the pointer leaves the press
        DragTrail.cs           # the sparkle trail behind a lifted drag: spawns along the pointer's path, ages out after the drop
        EquippedMark.cs        # how a listed row shows it is equipped: the hotbar key chip, "worn", the green bar
        StaffComponent.cs      # a staff's selected spell slot
        PanelTransition.cs     # the [E] panel's open/close easing: eased alpha and slide from a self-clocked progress
        SearchFieldState.cs    # a dropdown search field's query, suggestion cursor and scroll
      Menus/                   # main, pause and settings menus, the loading screen, text fields
        LoadingScreen.cs       # LoadingScreenView (eased monotone progress, covered frames, the reveal's clamped clock) +
                               #   LoadingScreenLayout (spinner)
        LoadingMosaic.cs       # GL-free reveal that ends the loading screen: the even tile grid for a canvas, the card's
                               #   fade, when each batch of tiles starts
        MosaicPattern.cs       # GL-free: which tile goes in which batch (each batch scattered over the whole picture), when
                               #   it starts, its state at a progress
        MosaicGrid.cs          # how many tiles the picture is divided into
        MosaicPiece.cs         # one tile at a moment: its scale and flash
        MenuBackdrop.cs        # GL-free backdrop motion: the snapshot's drifting cover
        BackdropImage.cs       # GL-free snapshot work: shrink (box average) for saving, the cut on a world's row, the loading
                               #   screen's light blur; an older pre-blurred snapshot passes through
        Character/             # the main menu's character page, GL-free (namespace VoxelEngine.UI.Menus.Character)
          CharacterCategory.cs, CharacterCategories.cs # the tabs in their two rows, and each one's name, slot, options and tiles' look
          CharacterChoice.cs, CharacterChoices.cs # the rows of buttons over the tiles: body type, bust, which eye, two eye colors, the closed eye; the lines about hidden socks and scars
          ScarPlaces.cs        # what the page calls the place a scar is on
          CharacterParts.cs    # which colors a tab edits with the style worn: the piece's, its accent's, both or none
          PieceColors.cs       # the colors given to each piece during a visit, which come back with it
          CharacterOption.cs   # one tile: a style of a slot, or a color
          CharacterView.cs     # the page's state: tab, saved look and draft, picker, scroll, turntable, popup
          CharacterController.cs # its rules: edits, drags, SAVE / RESET / RANDOMIZE / BACK
          CharacterLayout.cs   # its geometry + HitAt; CharacterHit.cs and CharacterHitKind.cs are what it answers
          ColorPreset.cs, ColorPresets.cs # the ready-made colors: skin tones, eyes, hair, lips, cloth
          FigureShot.cs        # how a character is framed: what is in the middle, how much shows, how it is turned
          RandomLook.cs        # RANDOMIZE's character
          Turntable.cs         # the preview's turn and zoom
        MainMenu.cs            # main-menu pages, hit kinds, fields, keys, actions (ConnectTarget, HostTarget) and MainMenuView
        MainMenuController.cs  # every main-menu page transition, key rule and WorldStore call, the HOST page's port check
                               #   (TryParsePort) and new-world-then-host (tested)
        MainMenuLayout.cs      # the main menu's HitAt for every page, the form card and its fields, the delete popup and every
                               #   fixed button label (Labels)
        MainPageLayout.cs      # the main page's geometry: the title's frame, the stem, branches and plates, how far the metal has run
        MenuListLayout.cs      # the list pages' shared geometry: a panel as tall as its rows, the well, rows (picture, text,
                               #   buttons), the player-name row, the bottom slots, the port field
        PauseMenu.cs           # pause menu pages, hit kinds, view (HostLines while hosting) and PauseMenuLayout
                               #   (RESUME/SETTINGS/SAVE & QUIT, CLOSE SERVER while hosting; StatusTop; the card around them)
        RespawnPrompt.cs       # GL-free death screen rule (shows after the death plays, one respawn request per death) + DeathScreenLayout
        RestartPrompt.cs       # the popup a renderer change opens over the settings page: when, its texts and buttons
        RestartPromptLayout.cs # its geometry
        SettingsMenu.cs        # settings rows (toggle, slider, options, button), their sections, the General and Graphics
                               #   tabs and the two columns each tab's sections sit in; the preset row and Reset to Recommended
        SettingsLayout.cs      # the settings page's geometry + HitAt (shared by both menus): section cards, rows, switch,
                               #   slider track, option arrows (OptionStep: back on the left arrow), tab chips, row buttons, BACK
        SettingsMenuView.cs    # the settings page's open state: the open tab, the slider being dragged
        TextFieldState.cs      # one single-line text field: printable-ASCII (or digits-only) typing rules, length cap, caret
                               #   and selection
        TextFieldEditing.cs    # the editing keys every field shares (arrows, Home/End, Ctrl words, Shift select, Delete, Ctrl+A/C/X/V; Up/Down jump only where the owner asks), over an IClipboard
        WordBoundary.cs        # the word rule of Ctrl+arrows and Ctrl+Backspace/Delete
      Book/                    # the Codex Arcana's menu, GL-free (BookMenuRenderer draws it, BookInput drives it)
        AspectStage.cs         # Unknown, InProgress, Learned
        BookAspectNotes.cs     # an aspect's stage and the lines its page may show at that stage
        BookLine.cs            # one line of a page: text and style
        BookLineStyle.cs       # Heading, Body, Faint
        BookMenuHit.cs         # what a point of the menu hits: kind and index
        BookMenuHitKind.cs     # None, Tab, Close, Aspect, Item, StudyPlate, Spell, Rename, RenameField, Book
        BookMenuLayout.cs      # the book's rects on a canvas (whole art scale), HitAt, scroll clamps
        BookMenuLists.cs       # the lists the pages show: aspects, carried items, discovered spells
        BookMenuTab.cs         # Aspects, Study, Spells, Guide
        BookMenuView.cs        # open flag, tab, chosen aspect and spell, scroll rows, the dragged item, the rename field
      Guide/                   # the Field Guide's pages, in both books, GL-free (GuidePageRenderer draws them, GuideInput drives them)
        GuideSection.cs, GuideEntry.cs # Blocks, Items, Creatures, Multiblocks; one listed thing and whether it is known
        GuideCatalog.cs        # everything the guide can list, by section, the counts, the search
        GuideNotes.cs, GuideLine.cs, GuideLineKind.cs # what an entry's page writes, and the sections' words
        GuideStats.cs, GuideStat.cs # equipment's numbers against the best known of its kind
        GuideSources.cs        # how a thing is made and who leaves it, unknown things only counted
        GuideLore.cs           # the codex's deeper text: written, open, and what opens it
        GuideView.cs           # section, search, list row, chosen entry, the plan's top layer and pose, scroll
        PlanPose.cs            # how a structure's 3D plan is turned and fitted to its room, its front mark
        GuideLayout.cs, GuideHit.cs, GuideHitKind.cs # the pages' rects in the book's texels and their hit test
        DiscoveryNotices.cs    # the one-line toast of what became known
      Circle/                  # the circle screen, GL-free (CircleScreenRenderer draws it, ArcanaInput drives it)
        CircleScreenView.cs    # open flag, transition, chosen slot, the draft circle, the notice, the bind question (asked once)
        CircleScreenLayout.cs  # the 608x344 texel table at a whole scale: pack cells, heart and ring places, slots, note, buttons, HitAt
        CircleScreenHit.cs, CircleScreenHitKind.cs, CirclePlaces.cs # one hit-test result; the heart and pack place numbers
        CircleDragItem.cs, CircleBindStep.cs # the dragged orb and where it came from; Refused / Asked / Bind
        CircleNotes.cs, CircleNoteLine.cs, CircleNoteStyle.cs # the note: a hint until the first cast, then the spell; what a bind lacks
      OrbTable/                # the orb table's screen, GL-free (OrbTableScreenRenderer draws it, OrbTableInput drives it)
        OrbTableView.cs        # the table as last shown: gases in pick order, orbs, gauge, why INFUSE is off, tips
        OrbTableLayout.cs      # the 448x320 texel table: gas tray, cradle, plate, INFUSE, status, orb shelf, HitAt
        OrbTableHit.cs, OrbTableHitKind.cs, OrbTableStack.cs # one hit-test result; one well of the shelf
      Groups/                  # the group card shared by the quest book and the map screen, GL-free (GroupRenderer draws it, GroupInput drives it)
        GroupLayout.cs         # the GROUP button, the card and its controls, the member rows
        GroupView.cs           # open flag, the invite-code field, the notice, the server's word on the player's group
      Map/                     # the [M] map screen and the minimap's layout, GL-free (MapRenderer draws them, MapInput drives the screen)
        MapFrame.cs            # what the UI pass draws the maps from in one frame: the tracker, the pins, the focus, the screen
        MapLayout.cs           # world <-> canvas (north up), the minimap's box and rim clamp, the screen's buttons and lines
        MapScreenView.cs       # open flag, transition, center and zoom, follow-the-player until panned, the press and drag
      Quests/                  # the [P] quest book, GL-free (QuestBookRenderer draws it, QuestBookInput drives it)
        EntityIconLayout.cs    # an entity icon's turn (facing the screen's left, from above) and its fit: the rest pose's turned bounds centered and scaled to a unit span
        QuestBookLayout.cs     # grid <-> canvas, zoom about the pointer, pan by a drag, how far a page pans, the node and link hit tests (also over a plain quest list, for DevStudio), the details panel and its EQUIP button, the page list, tracked row and toast rects, framing a page
        QuestTracker.cs        # the equipped quest: one at a time, open and readable only, unequipped on completion
        QuestBookView.cs       # open flag, transition, the open page and its pan/zoom, going to a quest or through a gateway, the press and drag
        QuestPageList.cs       # the page list's rows: rects, hit test, the next page by key
        QuestPageRow.cs        # what one row says: its tally, whether it is done, its lamp
        QuestPageStatus.cs     # a page's tally and whether it holds a new quest, marking quests as seen
        QuestText.cs           # the fixed strings and the requirement lines
        QuestLabelStyle.cs     # a book label's cap height per size, line step and color
      Waystone/                # the waystone screen, GL-free (WaystoneRenderer draws it, WaystoneInput drives it)
        WaystonePage.cs        # Closed / Discovered (the popup) / Rename (the dialog) / List
        WaystoneView.cs        # the page, the waystone, its name and rename right, the rename field, search, scroll, the cached
                               #   rows and the mana footer state; Confirm, BeginRename, FinishRename, Back (Escape)
        WaystoneRow.cs, WaystoneRows.cs  # one list row (name, realm, distance, lost, current); Build: filter, order
        WaystoneLayout.cs      # canvas geometry of the popup, dialog and list panel, and HitAt; WaystoneHit.cs, WaystoneHitKind.cs
        WaystoneText.cs        # the labels, the mana footer rule and a toast per refused trip
        RealmColors.cs         # the color of each realm's name in the waystone and waypoint lists
      Waypoints/               # the waypoint popup and list over the map screen, GL-free (WaypointRenderer draws them, WaypointInput
                               #   drives them)
        WaypointPage.cs        # Closed / Edit (the popup) / List
        WaypointView.cs        # the page, the popup's name, color and block, the list's search, rows and armed X
        WaypointRow.cs         # one list row: the waypoint, its realm and distance
        WaypointLayout.cs      # canvas geometry of the popup and the list's row buttons, and HitAt; WaypointHit.cs, WaypointHitKind.cs
        WaypointText.cs        # the labels, and the chat line for a shared waypoint that was clicked
    VisualTest/                # the VOXEL_SCRIPT scenario runner: parsed scenario, director, scripted keyboard, PNG capture
      ScriptedKeyboard.cs      # an IKeyboard whose pressed keys are set by code instead of the OS
      VisualCapture.cs         # reads the finished frame back from the GPU and writes it as a PNG
      IScenarioUi.cs           # what a scenario may do to the live UI (panel, tab, search, row, hover, circle screen, waystone, forge, chat, menu)
      CharacterPageStep.cs     # what a menu step does to the character page
      VisualDirector.cs        # runs a VisualScenario inside the live game
      ScenarioAim.cs           # GL-free: the look that faces the nearest live mob (the aim op) and the spot that stands off it (watch)
      ScenarioGarden.cs        # GL-free: the garden op's stand in a space, before a gate, a puzzle or its mural, of the nearest
                               #   Lost Garden, and gardenplay
      ScenarioStatues.cs       # the statue op: a garden statue stood anywhere, posed and holding
      ScenarioRails.cs         # the track, cart, ride and cartspeed ops: spans laid by the player's rules (an embankment
                               #   built under them on request), carts set and ridden
      ScenarioWires.cs         # the wire and charge ops: a wire hung by the player's rules, a battery filled
      ScenarioChannel.cs       # a scenario's channel op: the right button held while the look sweeps, frames saved in a row
      VisualScenario.cs        # a scripted in-game run:
                               #   teleport/look/wait/walk/mine/place/fly/give/spawn/grow/damage/effect/screenshot
                               #   steps loaded from JSON (VOXEL_SCRIPT)
    Weather/                   # GL-free dynamic weather (see "Weather" in rendering.md)
      WeatherKind.cs           # clear, overcast, rain, storm: what a spell can be
      WeatherState.cs          # the world's weather at one moment: cloudiness, precipitation, storm (0..1), a kind's state
      WeatherCycle.cs          # the weather as a pure function of seed and lighting clock: hashed spells, blended transitions
      MistCycle.cs             # the mist weather's drift: hashed calm or misty spells, slow build-ups, thickest in the morning
      WeatherClock.cs          # one world's weather: the cycle plus a /weather hold, or a client's mirror of its server's
      LocalWeather.cs          # the weather at the eye: rain, snow or dust by climate, faded toward the sky islands and in hell
      Lightning.cs             # a storm's flashes as a pure function of the clock (every client flashes together)
      RoofMap.cs               # where falling weather stops around the eye: the floor over the first cover per column
      RainRipples.cs           # rain landing on open water around the eye starts small splash ripples (sampled landings)
    Whips/                     # the whips, GL-free, namespace VoxelEngine.Whips (see "Whips" in entities.md)
      WhipProfile.cs           # an item's whip numbers and models, with the damage of a charge
      WhipCharge.cs            # the hold: wind-up, charge, lash, rest
      WhipAttack.cs            # the local player's whip: feeds the hold, sends it, lands the blow
      WhipAim.cs               # where a lash ends and whom it strikes
      WhipClock.cs             # the server's own clock of a player's hold
      WhipPose.cs              # the body's clock and arm pose
      WhipGuide.cs             # the curves the lash is led along, per phase
      WhipChain.cs             # the lash as springy points, and what is heard of it (WhipCue)
      WhipShape.cs             # lays the segment, knot and tip models along the points
      WhipLash.cs, WhipLashes.cs# one player's lash; everybody's, with their sounds (a World component)
    WorldGen/                  # procedural worldgen: terrain, biomes, caves and worms, the
                               #   tree front end and batches, clouds, the generational cache
      WorldGenProfile.cs      # persisted Legacy/Dynamic generation recipe selector
      Biome.cs                 # stored byte enum, Forest through appended Jungle 7 and Charred 8 (never reordered)
      BiomeClassifier.cs       # the biome climate split: SampleClimate (the one temperature/humidity reader, at the
                               #   ClimateWarp-displaced position), BiomeWeights and FoldedOceanWeight (the island fold over one
                               #   ContinentAt read)
                               #   over the Classify/ColdOf/WarmOf/DryOf/SemiDryOf seams, WetnessOf, ColdWeight, WarmWeight
                               #   and the desert border dither (DitherBiome)
      BiomeTraits.cs           # shared biome yes/no rules the near fill and the drawn depth ask (ShowsBareRock,
                               #   RimsWaterWithSand)
      CaveNode.cs, Worm.cs     # one tunnel sphere (center + radius); a worm's node array plus its AABB
      ChunkTerrainFill.cs      # the worldgen fill of a fresh chunk (column fill, carvers, water, mud, lava, every feature
                               #   stamp, each gated by its StampBand, the fluid frontier scan; behind Chunk.GenerateBlockData)
      DistantTerrainFill.cs    # the cheap fill the outermost LOD ring reads: land, water, canopies, towers and
                               #   islands, nothing small
      CloudField.cs            # the cloud layer as a 2D grid of cells, each holding 0..CloudMaxLevels stacked slabs;
                               #   BuildMesh also returns each cell's index-run start (cells are emitted x-major);
                               #   LevelY, the padded layer heights the mesh and the in-cloud test share
      ColumnData.cs            # per-chunk-column arrays: Heights (ravines cut in), DirtDepth, EntranceWeight,
                               #   CaveIntensity, Biomes, Bed (pre-ravine profile: decides wetness), WaterLevel,
                               #   Land (LandHeight before any carve; the scree slope test reads it; null on a supplied column),
                               #   CornerWarmth/CornerWetness (the climate at the column's tint lattice point),
                               #   Shore (the Dynamic shore kind and coast land biome per column; null off the shore band);
                               #   CarveTop, the depth the carvers and underground stamps measure from (a sealed
                               #   column's ground)
      GenerationalCache.cs     # the shared eviction policy behind the deterministic worldgen caches (PERF_TODO D2);
                               #   joined worker threads share a miss instead of building it twice (point 12, PERF G17)
      GreatLakeLobe.cs         # one disc of a great lake's outline, or its island (Radius 0 = none)
      GreatLakeSite.cs         # one great-lake cell's cached verdict: surface, floor, shore share, river-fed, river
                               #   ramp length, outflow channel, up to three lobes, an island and shore forms (default = no lake)
      GreatLakes.cs            # the second, rare lake tier: hashed lobed sites on TerrainSites, the cached verdict
                               #   (SiteAt/BuildSite: rim walk, interior pass, relief overlap, river ramp and outflow,
                               #   sea-level fallback, island), the per-column Sample (weight, surface, floor, ravine
                               #   guard, river level, bank, outflow), RiverLevelAt, RampRiverBeside, RiverShare,
                               #   NearAnyFootprint
      GroundPoints.cs          # the generated ground of single scattered columns without their chunk column: HeightAt,
                               #   IsAtLeast (a cover test), Covers (the same, never over a mountain passage), for the underground sites' verdicts and the worms
      NoiseCaves.cs            # 3D-noise caves (cheese rooms, wide/narrow spaghetti, deep caverns) on a strided lattice,
                               #   nine channels (the ninth the cave sub-biomes' shape scale, seed offset 182);
                               #   CarvesAt, the exact point twin (tree footing)
      SharedCacheBuilds.cs     # which threads share GenerationalCache misses (the chunk and LOD workers and RunJoined pool jobs join; never main)
      InsectHome.cs            # the one predicate for the underground jungle's cells
      SiteSlots.cs             # one thread's memo of hashed-site cells: the roll at once, the verdict only within its reach
      SplitMix64.cs            # deterministic integer-hash PRNG so worms don't depend on System.Random internals
      TerrainGenerator.cs      # the 2D column build: the palette, LandHeight (with the relief layer, trenches and ravines), Compute ->
                               #   ColumnData, Climate, and the column queries (forwarding to BiomeClassifier, WaterBodies, TerrainNoise);
                               #   ReliefLandHeight (no hashed peaks) and PreFeatureLandHeight (massifs, no lone peaks) for the site tests
      TerrainNoise.cs          # every 2D terrain noise channel, built only by Reseed (static ctor, WorldSeed.Apply); MakeNoise
      TerrainErg.cs            # Dynamic wind dunes and pure cached all-Desert chunk-column core verdict/footprint checks
      TerrainMesas.cs          # cached Dynamic desert mesa sites, flat cap, cliff and sandy apron
      FeatureExclusion.cs     # shared erg and owned-caldera guard footprint rejection for surface writers
      TerrainStrata.cs         # seeded Dynamic bare-arid rock bands; the near fill reads the selector
      CliffStrata.cs           # wavy stone/dirt/clay bands on non-arid exposed rock (bare crests, ravine walls, cliff faces); called from TerrainStrata.Stamp
      TerrainIslands.cs        # the ocean-gated island term folded into BiomeWeights (LandWeight: large and small
                               #   island noise, plus the Dynamic rise budget and offshore fade), the Dynamic island land
                               #   profile (IslandProfile) and the stateless hashed archipelago footprints (TryGetFootprint)
      TerrainPeaks.cs          # massifs and lone peaks: cached hashed sites, a pointed spurred massif, flatness-tested
                               #   lone peaks, the soft relief ceiling (SoftCeiling) under the clouds; sites accepted
                               #   all-or-nothing on the pre-island ocean weight, island sites scaled by island land
      TerrainRelief.cs         # the relief layer: highland weight (ReliefNoise), its lift and hill gain, the linear
                               #   mountain ranges (hashed per-cell direction, spine), the spawn clear
      TerrainSite.cs           # one accepted hashed site (center, radius, height, OnIsland; default = no site)
      TerrainSites.cs          # the shared hashed-site helper used by lakes, massifs, peaks and the sky islands: cell
                               #   range, roll, wobbles, rim samples, lowest-hash spacing (fixed, or by rolled size)
      TreeBatch.cs             # every tree of one 64x64 XZ cell grown together in one VirtualTreeSpace
      TreeBatches.cs           # the grown tree caches: solo shapes (one tree alone, per trunk) and the
                               #   64x64-cell batches grown together (BuildBatch), their profiler counters
      TreeGenerator.cs         # the tree worldgen front end: which columns root which species (worldgen
                               #   rules, TryGetTree), the reach and leaf tables, the cache reset; forwards Stamp
      TreeStamper.cs           # stamping the batch shapes that cross a chunk into its blocks and state bytes
      TreeTrunks.cs            # the trees rooted in each chunk column (TryGetTree once a block column), cached for the
                               #   batches and the neighbor cells that grow against them, the solo shapes and the sticks
      WaterBodies.cs           # the surface-water model: WaterLevelAt (ocean, rivers at their own level, lakes on their own rim), lake bowls,
                               #   river channels and the river valleys they run in (WithRiverValley), IsWaterColumn and the
                               #   desert gate SurfaceWaterGate; lake candidates
                               #   roll through TerrainSites, their verdict held in the per-cell pond verdict cache
                               #   (PondSiteAt); SampleSurfaceWater composes ponds, rivers and great lakes
      WorldgenReads.cs         # test hook: a flag-gated counter of worldgen entries, noted on a ColumnCache
                               #   miss and in TerrainGenerator.Climate (off in production)
      WorldgenStageTimer.cs    # test/probe seam: per-stage wall time of ChunkTerrainFill.GenerateBlockData,
                               #   passed explicitly (null in production)
      RiverCountry/            # the jungle's river country (see "River country"); namespace VoxelEngine.WorldGen.RiverCountry
        JungleRivers.cs        # its weight and line, opened rivers, side arms, fords, islands, bends, shores, what a shore wears
        RiverGround.cs         # what a shore column wears: nothing, bank or mud
        RiverCountryFlora.cs   # its plants: rafts and pads, reeds, taro, flower drifts, fan palms, ferns, grass
      Water/                   # Dynamic big water (see "Big water"); namespace VoxelEngine.WorldGen.Water
        BigRivers.cs           # the big-river grade (mask x climate) and the channel width, valley width, floodplain
                               #   share and bed depth it scales; grade 0 is the ordinary river
        RiverShape.cs          # irregular rivers: width and pool depth along the course, the second meander warp,
                               #   braid islands; the identity in a Legacy world
        RiverMouth.cs          # where a river meets the sea: how its width, mask and carve gather across the coast belt;
                               #   the identity inland and in a Legacy world
        WindingLakes.cs        # winding lakes: the hashed, cached site verdict (laid several ways, the highest flanks
                               #   win), Carve (the land height term), Sample (water, floor, ravine guard), NearFootprint
        WindingLakeSite.cs     # an accepted winding lake: depth, islet threshold, reach, main reach and two arms
        LakeReach.cs           # one meandering reach of a winding or grand lake: its bends, PointAt, the distance to its line
        Grand/                 # grand lakes; namespace VoxelEngine.WorldGen.Water.Grand
          GrandLakes.cs        # Shape (basin, banks, raised sides: a land height term), Sample (water, guard), FormSoil, TryForm,
                               #   NearWater, the verdict cache
          GrandLakeVerdict.cs  # the hashed verdict: the lays, what they are cut and scored by, the forms along the shores
          GrandLakeSite.cs     # an accepted grand lake: line, depth, reach, forms, width along it
          GrandLakeClimate.cs  # the climate and range weights Shape fades its raised sides by
        Shores/                # shore forms; namespace VoxelEngine.WorldGen.Water.Shores
          ShoreFormKind.cs     # calm, knob, tongue, hook, headland, bay, inlet, islands
          ShoreForm.cs         # one form: a chain of discs (ShoreNode) of land or of water, its crest, trees and woodland
          ShoreForms.cs        # a lake's forms and where a column lies against them (Sample)
          ShoreSample.cs       # that answer: distance to land, its rise, the shallows beside it, distance to a bay, its trees
          ShoreFormLayout.cs   # which kind a slot holds and the discs each kind is made of
          LakeHeads.cs         # the trees of knobs, headlands and islands: each one's roll, its woodland in open country
          GreatLakeShores.cs   # the forms round a great lake's lobes, land only, and the floor they give it
        PondCandidate.cs       # a pond candidate's hash, center, nominal radius, size and steep (tarn) flag, as LakeSample rolled it
        LakeIslands.cs         # a larger pond's island: TryGetIsland, the raised floor dome (Floor) and CarveTarget
        WaterfallSite.cs       # an accepted fall: springs, along/across frame, width, slot, level, spring height, Box
        WaterfallProbe.cs      # the verdict's view of real columns (TerrainGenerator.Compute without falls)
        WaterfallSites.cs      # the hashed, cached fall verdict, lowest-hash spacing, ShapeColumn (the Compute hook),
                               #   WriteBand, Meets (trees)
        WaterfallStamp.cs      # the chunk stamp: sealed springs, lips, falling cells and the plugged basin (Stage.Waterfalls)
        HighRivers.cs          # the raised river level: a cached node grid of valley-free land, monotone stepped LevelFor
        WaterSeal.cs           # the Compute hook that banks dry columns up to a raised neighbor
        ElevatedWaterSeal.cs   # Stage.WaterSeal: stone (or obsidian) under and beside raised water and the cascades at its steps, across chunk borders
        ChamberSeaSeal.cs      # FillWater's chamber guard: chamber air stays dry under the sea, the flooded cells beside it turn to rock
      UnderJungle/             # the underground jungle, the cavern land under the jungles (Dynamic only); namespace VoxelEngine.WorldGen.UnderJungle
        UnderJungleLand.cs     # the public pure query: Contains, IsOpenFloor, IsOpenGround, ColumnAt, TryFindNearest; its cave
                               #   biome (IsBiomeAt, ExpandBiome), EyeGlow, MayTouch
        JungleHall.cs, JungleHalls.cs  # a hall, its pockets and ways; one hall per cell where the jungle over it holds
        LandColumn.cs          # one column: floor, roof, water, falls, glow, thicket
        LandBuilder.cs, UnderJungleField.cs  # a column worked out by itself; the noises behind it
        LandChunk.cs, JungleFall.cs  # a chunk's finished columns (banks, terrace falls, springs), cached; the falls from the roof
        UnderJungleStamp.cs, UnderJungleGround.cs, UnderJungleTrees.cs  # digging it; its blocks and plants; its trees
        UnderJungleMires.cs    # its tar and deep mud pits
      Fossils/                 # the dinosaurs' bones in the rock (Dynamic only); namespace VoxelEngine.WorldGen.Fossils
        FossilSites.cs         # where they lie: the underground jungle's floor, walls and tar pits, the desert's rock formations; the stamps
        FossilFind.cs          # one find: the skull and rib cage shapes, small and large, its fossil cells, writing its share of a chunk
      Volcanoes/               # Dynamic cone, owned crater floor, the dungeon shaft and the deep chamber; namespace VoxelEngine.WorldGen.Volcanoes
        VolcanoSite.cs         # immutable accepted site with optional deep integer axis
        VolcanoDeep.cs         # explicit deep-volume data, default none on synthetic surface-only sites
        VolcanoSites.cs        # static cached Q0 verdict, exact crater scan and owned-box exclusion
        VolcanoShape.cs        # pure cone height and the integer crater/shaft/chamber classifier (the point query)
        VolcanoLayout.cs       # a site's entrance side and its levels: throat, gate hall, foundry, vault, boss gate
        VolcanoShaft.cs        # the open shaft: void, the two helical stairs, railings and ember studs, the crater's ring
        VolcanoHalls.cs        # the three authored floors and their side rooms, the antechamber and the gate tunnel
        VolcanoRooms.cs        # each floor's chests (facing, tier, the heart chest) and guard posts
        VolcanoStairwell.cs    # the square half-step stairwells between floors
        VolcanoArena.cs        # the boss arena: lake, shore, gallery, the hanging deck's core, ring, spans and wings, the
                               #   breakable pieces and their ribs, chains and gallows, rising spots, footing and ground queries
        VolcanoArenaZone.cs    # what a column of the arena is: lava, core, span, ring, wing, rib, shore, ramp, gallery
        VolcanoRib.cs          # one rib: the piece it hangs on, its cells and the distance to it
        VolcanoCell.cs         # what an owned cell is stamped as: rock kinds, lava, air, chest, slab, wall, lights, chain
        VolcanoStamp.cs        # normal/probe post-strata owned volume writes and state reset
      Shrines/                 # the jungle shrines (see "Jungle shrines" in layers-and-structures.md); namespace
                               #   VoxelEngine.WorldGen.Shrines
        JungleShrinePlacement.cs  # one shrine a square, the cached verdict, the exclusion questions, SitesNear, TryFindNearest
        JungleShrineSite.cs    # a planned shrine: its frames, pieces and features, its cells by chunk, Front and Exit
        ShrinePlanner.cs       # plans a square from a hall's wall up; raises the parts of a way that holds
        ShrineRoute.cs, ShrineLand.cs  # the climb with its steps back; the rock, ground and water it asks about
        ShrinePiece.cs, ShrinePart.cs, ShrineBox.cs, ShrineFrame.cs  # a room or passage, its kind, a box, a turned local frame
        ShrineTemple.cs, ShrineTempleShape.cs  # the surface shrine: tiers, stair, chamber, what fell in and grew over; its sizes
        ShrineGate.cs          # the lower shrine and its waystone room: where one fits, its walls, the dais
        ShrineRooms.cs         # what stands in each room: traps, bowls and legend, treasure, nest; the doors
        ShrineFeatures.cs, ShrineMask.cs, ShrineLair.cs, ShrineBeast.cs  # what the simulation needs of it: masks, nests, beasts
        ShrineNumbers.cs       # the bowls' numbers and their stones at the start
        ShrineCarvings.cs      # how the carved stones are turned: masks in the middle, serpents looking in to them
        ShrineCanvas.cs, ShrinePalette.cs  # the cells while it is built, packed by chunk; its block ids
      Pyramids/                # the desert pyramids (see "Desert pyramids" in layers-and-structures.md); namespace
                               #   VoxelEngine.WorldGen.Pyramids
        PyramidPlacement.cs    # one hashed candidate per cell, the cached site verdict, SitesNear, the exclusion box
        PyramidSite.cs         # an accepted site: center, base, half-width, steps, entrance face, sunk side, the local
                               #   frame (ToLocal/ToWorld), its layout and features
        PyramidShape.cs        # the stepped mass, the dune bank and the portico, and the column heights the far LOD reads
        PyramidCells.cs        # the one cell function the chunk stamp and every point query share; links, stairs, seals,
                               #   plugs, the crypt shell; the stamp narrowed to the rooms and links that reach a chunk
        PyramidLayout.cs       # the dungeon: rooms, links, the main path
        PyramidLayoutBuilder.cs # the dungeon from the site's hash: a spanning tree over the levels, loops, the crypt,
                               #   room kinds dealt main path first, the plugged side tombs and the hidden niche
        PyramidRoom.cs         # one room: kind, level, grid cell, interior box, floor, the room frame (ToRoom)
        PyramidRoomKind.cs     # the room kinds
        PyramidRoomCells.cs    # what each room kind holds, in the room's own frame (pillars, sarcophagi, sand, the pit,
                               #   the throne, the traps' blocks, chests)
        PyramidLink.cs         # one join of two rooms
        PyramidLinkKind.cs     # door, stair, hidden (false wall), sealed (the treasury), plugged (cracked bricks)
        PyramidStair.cs        # the spiral stair round a pillar between two levels
        PyramidFeatures.cs     # the places the living side needs: sarcophagi, the throne, the seal cells, the waystone,
                               #   a room by cell
        PyramidMural.cs        # the 2x2 painting by the antechamber's doorway (a sandworm and a dragonfly), its quarters by facing
        PyramidWaystone.cs     # the one waystone in the entry hall's middle: its dais, braziers, colonnades, facing
        PyramidSarcophagus.cs  # a sarcophagus with a mummy: room, stand cell, yaw, in the burial chamber
        PyramidCoffin.cs       # a coffin's two cells as generated: head, foot and their shared state
        PyramidPalette.cs      # the blocks a pyramid is built of, resolved once after content loads
      Garden/                  # the Lost Gardens (see "Lost Gardens" in layers-and-structures.md); namespace
                               #   VoxelEngine.WorldGen.Garden
        GardenPlacement.cs     # one roll per sky landmass, the cached site verdict, who keeps off it, Stamp, SitesNear, TryFindNearest
        GardenSite.cs          # an accepted site: cell, middle, ground row, facing, hash, layout, the local frame, Holds, SpaceAt
        GardenShape.cs         # the garden's own plate, keel and hill over the landmass's columns; the least hill the layout trusts
        GardenLayout.cs        # the dungeon: spaces, links, pillars, the boss, the boss hall's open ceiling
        GardenLayoutBuilder.cs # the dungeon from the site's hash: hubs, stairs, halls, rooms, the cover rule, the boss's floor
        GardenKeyDeal.cs       # purposes, gates and keys of a floor: a key for every key gate, solvable in every order (IsSolvable)
        GardenFallsDeal.cs     # turns a key room of some floors into the waterfall room that hides the key
        GardenSpace.cs, GardenSpaceKind.cs, GardenRoomPurpose.cs  # one space: kind, box, rows, purpose, free floor, key
        GardenLink.cs, GardenGateKind.cs  # one doorway: its two spaces, facing, gate cells, what closes it
        GardenNook.cs, GardenNookBuilder.cs  # a hidden space behind a patch of loose earth, and where they fit
        GardenFace.cs          # one wall of a box: columns by depth and across, which way is right
        GardenBox.cs           # a rectangle of columns in the garden's frame
        GardenBossKind.cs      # which boss waits below
        GardenCells.cs         # the one cell function the chunk stamp and every point query share
        GardenDressing.cs      # what fills a space: bulging walls, roots, vines, moss, plants, clear door lanes
        GardenRelief.cs        # the uneven walls, ceilings and ground inside a garden, one surface rule at half blocks
        GardenReliefShapes.cs  # the whole and part blocks a relief cell takes, nearest shape wins
        GardenRoomPieces.cs    # a key room's pedestal and chest, the treasury's chest, a rest room's sitting place
        GardenLights.cs        # where the lamps and torches hang, so no turf is dark
        GardenWalls.cs         # which wall block a cell is
        GardenStair.cs         # the spiral stair round a root
        GardenMouth.cs         # the rock, arch, emblem, path and waystone at the way in
        GardenOutcrop.cs       # a rock outcrop on the hill
        GardenKnoll.cs         # a swell of the hill
        GardenPalette.cs       # the blocks a garden is built of, resolved once after content loads; a gate's blocks
        Statues/               # where a garden's statues stand and look; namespace VoxelEngine.WorldGen.Garden.Statues
          QuietStatue.cs       # the one statue of a quiet room, clear of whatever else is there
          GardenStatueSpot.cs, StatueSign.cs  # one statue as carved, in the garden's frame; the sign on its plinth
          StatueBody.cs        # its measures: plinth, neck, eyes, how far a neck turns, Gaze and LookAt
          StatueRow.cs         # room for statues in a row along a wall, clear of the doorways
          HoldingStatues.cs    # the puzzle of three statues that each want one plant: the layout
          WatchingStatues.cs   # the puzzle of statues whose gazes cross at one button among decoys: the layout
        Puzzles/               # the furniture of the puzzle rooms, namespace VoxelEngine.WorldGen.Garden.Puzzles
          IGardenPuzzle.cs, GardenPuzzleKinds.cs  # a kind of puzzle, and the pool of them
          FlowerSequence.cs, HiddenWall.cs, CountingDials.cs, StatueGifts.cs, WatchedButton.cs, RootChannels.cs, SafePath.cs,
                               #   TallClimb.cs, Waterfall.cs: the kinds
          WaterfallBlocks.cs   # the waterfall's water, bed, rock and pedestal, and the petrified key item
          PetrifiedRoom.cs     # the waterfall's room turned to stone but for a ring round the pool: which block becomes which
          ChannelGrid.cs, ChannelShape.cs  # the root channels' rule: tiles, turns, where the water runs, a solvable grid
          GardenPuzzleDeal.cs  # which room gets which kind, over the whole garden
          GardenFurnisher.cs   # furnishes room by room
          GardenNookFurnisher.cs  # what every hidden nook has in and before it, and the one made easier to see
          GardenPit.cs, GardenGrid.cs  # a shallow pit under a floor with its shell; rows and columns of floor cells
          GardenFurniture.cs   # the result: cells, puzzle rooms, hints, the piece in a cell
          GardenSketch.cs, GardenRoomSketch.cs  # the furniture while it is laid out; what a kind is handed
          GardenPuzzleRoom.cs  # a puzzle laid out: pieces, answer, panels, nooks
          GardenHintPlacer.cs, GardenHint.cs  # where the murals hang; one of them
          GardenReach.cs       # which places are sure to be reached before a puzzle is solved
          GardenPanel.cs, GardenPicture.cs, GardenGlyph.cs, GardenIcon.cs  # a picture on a stone: its cells, its layout
                               #   in a row or a grid, its icons
          GardenPuzzleBlocks.cs, PuzzleFlower.cs, GardenThing.cs  # the blocks, the flowers, the things to count
          GardenCell.cs        # a cell in the garden's frame
      Ocean/                   # generated Dynamic ocean rock and water-closed habitat floors; namespace VoxelEngine.WorldGen.Ocean
        ArchipelagoShelf.cs    # the Dynamic shallow floor under archipelago ellipses (Lift, Weight, TopAt, PastRim)
        OceanHabitatField.cs   # four-corner generated warmth interpolation, fill admission and explicit-input labels
        OceanHabitatBlocks.cs  # one-time name resolution for coral and moss stamp IDs
        OceanFloorMaterial.cs # generated dominant-floor material kind
        OceanFloorMaterials.cs # pure habitat-to-floor choice
        OceanHabitats.cs      # late exact-source-water floor and whole-support coral mound stamp
        OceanFlora.cs          # kelp forests and seagrass meadows: submerged plants stacked into source water from the floor
        OceanRelief.cs         # the deep-floor heightmap raise: hills, warped ridge ranges and seamounts, faded by its admission
        OceanSediment.cs       # the stamp laying the sea floor's soft cover over the base bands; in-chunk slope
        OceanSedimentKind.cs   # sand, shell sand, gravel, clay, mud, silt, rock
        OceanSediments.cs      # the pure cover rule (depth zones, patches, slope, outcrop regions), its blocks
        OceanSeamount.cs       # one hashed seamount: ellipse, roughened outline, peak/guyot/terraced profile
        OceanSeamountKind.cs   # the seamount profile family
        SeaReach.cs            # whether a column, or any column of a disc, is sea: the coast verdict of the oasis and the meteor crater
        OceanFormationCaps.cs  # habitat floor material (or gravel) on formation tops that face open water
        OceanFormations.cs     # the 3D ocean rock in regional patches: lattice-sampled shelves and arches added into source water
      Coast/                   # the Dynamic sea shore and its small offshore features; namespace VoxelEngine.WorldGen.Coast
        WideBeaches.cs         # the wide beach biome's strength, weight, profile and noise shares; TryFindNearest
        BeachProps.cs          # what lies and grows on a wide beach: shells, starfish, driftwood, seaweed, stones, fronds, grass
        Wrecks/                # the shipwrecks (see "Shipwrecks"), namespace VoxelEngine.WorldGen.Coast.Wrecks
          ShipwreckSite.cs     # one wreck: center, ground, the way its whole end points, bow or stern, its blueprint
          ShipwreckSites.cs    # where wrecks lie (a hashed cell, the fit rules); TryGetSite (cached), TryFindNearest, Stamp
          ShipHull.cs          # the tilted half hull as a function of a point: skin, ribs, deck, hold
          HullPart.cs          # what a point of the hull is
          ShipwreckBlueprint.cs # a wreck's cells: the hull in cubes, slabs and stairs, mast, chest, ropes, debris
        ShoreKind.cs           # Sand / Gravel / Rocky / Cliff / Grass / Mud / Icy (None off the shore band)
        ShoreColumn.cs         # a shore column's kind and coast land biome, stored in ColumnData.Shore
        CoastShores.cs         # the kind per biome table and shore noise, the low cliff height hook, the kind's materials
        CoastFeatureKind.cs    # Skerries / Stack / Arch / Islet
        CoastFeatureSite.cs    # one accepted site: center, kind, coast land biome, hash
        CoastFeatureShape.cs   # a site's solid cells (stack with capped drips, arch over a passage, skerry mounds, islet dome)
        CoastFeatures.cs       # hashed shallow-band sites (cached) and the stamp into a chunk's air and source water
      Caves/                   # the overworld cave biomes, namespace VoxelEngine.WorldGen.Caves
        CaveBiome.cs           # Plain / FrozenEcho / DesertEcho / Crystal / Fungal / MagmaDeep, apart from the surface Biome
        CaveCellRole.cs        # Interior / Wall / Floor / Ceiling: where a rock cell sits against the open cave
        BiomeStone.cs          # each biome's own stone where the cave palette left plain rock: the frozen/desert
                               #   echo cover and the Charred crust down to the echo band (material only)
        CaveBiomePalette.cs    # one cave biome's blocks: base stone, floor, ceiling, an accent and its rate
        CaveBiomes.cs          # the field (three 3D noises, seed offsets 179-181, on a stride-8 lattice), the one
                               #   Classify rule, the point query At, Fill (the per-chunk map), the palette pass Stamp
                               #   (stone hosts only) and its band
        CaveBiomeMap.cs        # one chunk's cave biome per cell plus a mask of the biomes present, classified once by
                               #   CaveBiomes.Fill before the carvers and read by every cave consumer
        CaveDressing.cs        # the scattered dressing after the palette (Dynamic only): batched cobwebs in corners,
                               #   vines near the surface, loam faces and plants under grassy land, ice regions in the
                               #   frozen caves; its band
        CaveMinerals.cs        # saltpeter crust on the dry biomes' cave faces in patches and magnetite pebble piles on the deep
                               #   caves' floors (Dynamic only); its band
        ChamberClearance.cs    # whether a box meets a chamber's rooms or passages, and the depth retries of the ruins, crypts,
                               #   dungeons, dens and outpost halls
        ChamberFloors.cs       # the chamber room floors a cave lava lake searches first, and the passages no lake may cover
        CaveCrates.cs          # the crates on cave floors, right after the dressing: lone crates and stacks against a
                               #   wall where the way round stays open, the mix by depth and cave biome
        ValueLattice.cs        # smooth 3D value noise over a hashed lattice: the caverns' shell warp and the
                               #   dressing's clusters
        WarpedOval.cs          # a carved cavern's shell distance (a den, an outpost's hall): an oval warped by the
                               #   value lattice
        WallCracks.cs          # worm cracks off a carved cavern's wall into the caves round it (a den, an outpost's
                               #   hall), drawn to a CrackShape
        CaveShape.cs           # the sub-biomes' cave shape: cheese, tunnel and cavern boosts, the worm radius factor
        EyeCaveBiomeProbe.cs   # the cave biome and the underground jungle's glow at one player's eye over an IWorldSource, memoized per cell (CB-3;
                               #   singleplayer and the server only)
        CaveRichness.cs        # a Y-band ore's threshold shift per cave biome (negative richer)
        CaveOres.cs            # the exclusive ores (amethyst, jade, cinnabar; seeds 183-185): HasOre, the stamp (plain
                               #   stone of its own biome, one merged host scan) and its band
      Chambers/                # the domed cave chambers (Dynamic only), namespace VoxelEngine.WorldGen.Chambers (see
                               #   "Cave chambers" in biomes.md)
        ChamberSites.cs        # the jittered site grid: candidates (cover, barrier, owned boxes), links to near
                               #   neighbors, the built site per cell (GenerationalCache), Gather by box, AnyTouches
        ChamberSite.cs         # one built chamber: cell, main dome, domes, shafts, owned passages, forms, themes, links, box
        ChamberCandidate.cs    # a cell's candidate room before linking: fits, center, floor, radius, height, hash
        ChamberDome.cs         # a dome over a gently tilted, rolling floor with scree at the foot: its signed distance
        ChamberPassage.cs      # a passage between two rooms (arch, slope, squeeze, drop with a lip): its signed distance
        NeighborCells.cs       # a chamber cell's 26 neighbors, enumerated without an allocation
        ChamberPassages.cs     # picks the kinds and sizes of the passages between two linked rooms
        PassageKind.cs         # the passage kinds
        ChamberShaft.cs        # a drifting vertical shaft (the sinkhole's drop into a lower room): its signed distance
        ChamberBox.cs          # an inclusive integer box: around, union, grow, intersects, contains
        ChamberLayout.cs       # builds a site's domes, satellites, themes and forms, and its boxes
        ChamberTheme.cs        # the landform themes a chamber can take
        ChamberThemes.cs       # picks a chamber's themes: the lead by biome, never a neighbor's lead, more in big rooms
        ChamberFurnisher.cs    # places one theme's forms in a chamber through a FormRoom (see "Landforms" in biomes.md)
        ChamberField.cs        # the field: low-frequency warp, wall detail and floor roll, smooth union of the domes,
                               #   shafts and passages near a lattice point
        ChamberCell.cs         # one cell's verdict: rock, open, or kept (landform rock other carvers leave alone)
        ChamberCaves.cs        # the chunk stamp on a stride-4 lattice with the keep mask, and its point twin CellAt
        Forms/                 # the landforms, one class per form with its placer: ChamberForm (the base), FormRoom
                               #   (floor, roof, lanes and free floor), PillarForm and PillarSpec, SpireForm, ShardForm,
                               #   OrganPipeForm, PendantForm, TableRockForm, HeldSlabForm, HillForm, TerraceForm,
                               #   CurtainForm, LedgeForm, BridgeForm, ArchForm, StackForm, BoulderForm, SinkholeDrop
      Desert/                  # the Dynamic desert's life zones, namespace VoxelEngine.WorldGen.Desert
        DesertZones.cs         # the life field (dead, plain, lively shares), red ground, the dune profile and the dead-sand ridges
        DesertSkeletons.cs     # hashed large skeletons on dead sand: spine, rib arcs, skull, stamped into air
        OilPools.cs            # the deep desert's oil pools: the cached BowlPool site per cell, the clearances, Meets, /locate's search
        OilPoolDressing.cs     # an oil pool's tar_sand bed and ragged rim, and the bone pile or dead shrub on a few rims
        SaltFlats.cs           # the desert's salt flats: the cached site per cell, Meets, /locate's search, the stamp of pan and crusts
        SaltFlat.cs            # one flat: its lobed outline, level, bank slope and the fit to the ground
        DesertLandmarks.cs     # what the oil pools and the salt flats keep off: spawn, big features, oases, springs, wells, ruins, skeletons
      Hell/                    # the realm under the barrier band, namespace VoxelEngine.WorldGen.Hell
        HellGenerator.cs       # hell's endless layers: cavern pockets over hellrock slabs on a 3D lattice noise (seed
                               #   offset 163), pools ponding the floors' dips, the biome skins (Classify over the
                               #   open field); BlockAt equals the stamp, which owns every cell at or below HellTopY
        HellLayers.cs          # where each hell layer lies: heights growing with depth to a cap, Top/Bottom/LayerIndex,
                               #   content-free so LayerClimate shares it
        HellBiome.cs           # Ashlands / MagmaCaverns / FungalGrove, apart from the surface Biome enum
        HellBiomePalette.cs    # one hell biome's blocks (surface, soil, wall, ceiling, pool bed, lights), lava share
                               #   and flora (ground plant, vine rate, tree species and chance)
        HellBiomes.cs          # the hell biome of a cell (3D noise, seed 164, on a per-layer 2D lattice, plus a layer
                               #   lean), the pool lava pick (seed 165), the palettes, the salted cell hash
        HellHalls.cs           # hell's halls: a per-layer 2D hall noise (seed 224) whose bias lowers the cavern
                               #   threshold in broad regions (0 outside them), InCore for structure sites
        HellFlora.cs           # the vines and ground plants of a pocket's air cell, part of HellGenerator's one rule
        HellTrees.cs           # hell trees: one per 8x8 cell and layer, a pure function grown in a HellTreeSpace,
                               #   cached, stamped into every chunk it crosses; none near a basalt ruin
        BasaltRuins/           # the basalt ruins in hall cores (see "Basalt ruins"), namespace VoxelEngine.WorldGen.Hell.BasaltRuins
          BasaltRuinLanding.cs # where /locate basalt_ruin lands: a clear cell over a standing floor in the first room
          BasaltRuinPlacement.cs # one hashed 128-block cell per layer (salt 0x5E81, TryRoll), hall-core sites, the cached site, the
                               #   per-chunk stamp, SiteCovering/SiteNear
          BasaltRuinSite.cs    # one accepted ruin: center, layer, floor row, hash, room layout, world bounds
          BasaltRuinGenerator.cs # the one cell rule (CellAt) and the chunk stamp: collapsed rooms over a basalt foundation
          BasaltRuinDecay.cs   # the collapse: smooth hashed keep heights, fallen slab patches, weathering, floor rubble
        HellTreeSpace.cs       # the ITreeSpace a hell tree grows in: its own cell's columns, pocket air only
        IHellField.cs          # the open field, row rules and biome lookups the hell rules read (point or stamp)
      Sky/                     # the realm above the peaks, namespace VoxelEngine.WorldGen.Sky
        CloudLayer.cs          # one solid cloud layer's shape (band, cover and detail noise, threshold, core): the
                               #   column rule and the air-only stamp the cloud patches and the cloud sea share
        CloudPatchGenerator.cs # the solid cloud patches in the CloudSlab band: a CloudLayer over a 2D patch noise
                               #   (seed 166) and a detail noise (seed 167); TryGetColumn is the one rule IsCloud and
                               #   the stamp share; into air only
        CloudSeaGenerator.cs   # the thick, nearly continuous cloud sea under the islands (290..301): a CloudLayer
                               #   over a broad cover noise (seed 172) and a detail noise (seed 173)
        SkyBiome.cs            # the sky biomes (L-13): Meadow, FrostHighland, BalancingStones; apart from the surface Biome enum
        SkyBiomeField.cs       # the content-free sky biome noise (seed 174) and its smoothstepped frost weight, which the
                               #   sky grass's tint and a landmass's flora read; TerrainGenerator stores it per column
        SkyBiomes.cs           # the sky biome at a column (an island takes its center's, a landmass blends per column) and
                               #   each biome's palette (the sky's own ground in a Dynamic world, the old one in Legacy);
                               #   PaletteOfColumn (a lake island's lush meadow, an orchard's, else the biome's); the
                               #   column hash the flora scatters by
        SkyOrchards.cs         # which meadow islands are floating orchards, and their pool and curb columns
        SkyFlora.cs            # an island column's sparkle top, the plant over it and the vine under it: part of the
                               #   one column rule BlockAt and the stamp share
        SkyHarvest.cs          # wild millet, tea bushes and lantern pods, asked by SkyCover at an island column's two ends
        SkyLandmasses.cs       # the great sky landmasses: sites, the warped elliptical coast, the per-plate column rule,
                               #   the zone influence, the plates under a Legacy island's disc (TryFindPlates) and whether an
                               #   organic island stands too close to its land (Crowds)
        SkyPlate.cs            # a landmass's plate at one column: missing or not, border and site distance, its own base
                               #   height, hills, keel, rift, peak, terraces; its closed-form Floor and Ceiling
        SkyPlates.cs           # the Voronoi plates a landmass is shattered into (warped borders, seeds 221-222), each
                               #   plate's shape rolled from its site hash and kept inside the band
        SkyPlateLand.cs        # a Dynamic world's plate land: rounded lumpy hulls, rolling tops (seeds 234-237)
        SkyIsland.cs           # one accepted island: center, bounding radius, base height, its Plan (organic) or its rise,
                               #   underside depth, shape and variant (Legacy), or its aspect, turn and plate spacing (a landmass)
        SkyIslandBuffer.cs     # stack room for the islands of one box
        ISkyIslandSink.cs      # what a walk over a box's islands hands them to
        LegacySkyIslands.cs    # a Legacy world's ordinary islands, frozen: hashed cells and layers in the first band
        SkyIslandShape.cs      # a Legacy world's island forms: Dome, Mesa, Spire, Crater, Terraced, Lobed, Shard, Lake
        SkyIslandShapes.cs     # which shape a Legacy island rolls, how high and deep it makes it, and each shape's column rule
                               #   (lobed outline, seed 223; top profile, underside, stalactites)
        SkyIslandGenerator.cs  # the point queries (TryGetColumn the highest span, CollectSpans every stacked span, BlockAt
                               #   with the flora) and the stamp, which collects a chunk's few islands once; first island
                               #   to fill a cell keeps it
        SkyColumnShapes.cs     # per thread, the island column shapes of the last chunk column stamped, kept across its
                               #   13 sky-band chunks (exact: column, island list and SkyIslands.Generation must match)
        SkyIslandPalette.cs    # what a sky biome builds its islands of: top, soil, core, the sparkle, plants, vine
                               #   rate and tree species
        SkyTrees.cs            # sky trees per 16x16 cell and storey (Dynamic: Ground/SkyStands); Legacy: one rooted on an island's plain top (a cell a lake island
                               #   crosses retries its root point while it misses the land), a pure function grown
                               #   in a SkyTreeSpace and cached (the twelfth GenerationalCache), stamped after the islands
        SkyTreeSpace.cs        # the ITreeSpace a sky tree grows in: its own cell's columns, the band's open sky only,
                               #   clear of every stacked island's span
        SkyIslands.cs          # where the islands are: hashed zones (ZoneAt, TryGetZone, tiers) and the one list of a box's
                               #   islands, organic or Legacy, and landmasses (CollectIslands, Reach, MaxIslandsPerBox); the
                               #   outline/top/stalactite noises
        SkyCloudBatches.cs     # the lobed and worm clouds between the islands and the collars round small ones: one per
                               #   cell and slot, gap from islands and citadels, air only (Dynamic only)
        SkyStoreys.cs          # the sky's storeys: the first band and the overlapping upper bands over it,
                               #   the landmass sets, the storey of a height (OfHeight); Live is 1 in a Legacy world
        SkyZone.cs             # the zone at a point: weight, tier (bigger is rarer; L-15 spawns by it), radius, center
        Ground/                # what a Dynamic world's islands wear and bear (see "What stands on the sky's ground")
          SkyCover.cs          # the one rule of a column: turf, thin soil or bare rock, and the plant over it
          SkyDress.cs          # that rule's answer, and the block it means at each height
          SkySlope.cs          # the farthest drop and rise from a column to its neighbors
          SkyWoods.cs          # the woods and windcedar noises (seeds 241, 242): how wooded a spot is, which tree it bears
          SkyStands.cs         # the trees of one cell, grown one round the other and round the stones
          SkyPonds.cs          # ponds dug into level meadow, sealed all round; cached per landmass cell
          SkyGravel.cs         # raked gravel, its rings and lines, and the neglect (seed 245) that undoes it
          BalancingStones.cs   # where the balancing stones stand: at most one per cell and storey, cached and stamped
          BalancingStone.cs    # one stone: its middle, its foot and its cells
          StoneCarver.cs       # its shape: a boulder on a point, a stack, standing stones or an arch
        Islands/               # a Dynamic world's organic islands (see "Sky islands")
          SkyIslandSites.cs    # where they stand: a 3D cell grid per size tier, bigger tiers and lower hashes first; cached
          SkyIslandPlan.cs     # one island before it is built: place, form, lobes, tubes, drums, bounds, feature roll
          SkyIslandForm.cs     # the forms: Hull, Flat, Tall, Cluster, Crescent, Pierced, Arch, Ledge, Neck, Shard
          SkyIslandForms.cs    # the shares of the forms and how each lays out its lobes and tubes
          SkyIslandKeel.cs     # the deep rounded belly of the larger islands
          SkyLobe.cs           # one lobe: an ellipse with a gentle rise and a rounded hull, tilted
          SkyLobeColumn.cs     # a lobe in one column, what the builder reads its density from
          SkyTube.cs           # a neck or arch of rock, or a hole
          SkyDisc.cs           # the drum round one part, what the spacing is measured by
          SkyIslandBuilder.cs  # builds the land: density on a lattice, spans, the biggest connected body (seeds 227-229, 238)
          SkyCellMask.cs       # the cells of a body while it is built, one bit each
          SkyIslandPockets.cs  # scoops the pockets out of the underside and the low flanks
          SkyPocket.cs         # one pocket's shape
          SkyIslandBody.cs     # the built land: every column's spans, the feature, its platforms' places, the level spots asked for
          SkyIslandBodies.cs   # the cache of built bodies
          SkySpan.cs           # one run of cells of a column, with the water on it
          SkySpanParts.cs      # the biggest connected piece of a set of spans, all that is kept of a body
          SkyIslandFeature.cs  # what an island carries: None, Lake, Orchard, Hollow, Grove, Falls, Platform, Terrace
          SkyIslandFeatures.cs # the feature roll and how each is built into the finished land
          SkyIslandGround.cs   # the queries for what stands on or hangs under an island: TryFindLevel, TryUnderside
        Wonders/               # the strange islands (see "Strange islands"), namespace VoxelEngine.WorldGen.Sky.Wonders
          SkyGrowths.cs        # what a strange island or its caves carry beside the land: cached, point query and stamp
          SkyGrowth.cs         # one island's cells, sorted by chunk, and their box
          SkyWonderSites.cs    # the nearest island with a feature and where a visitor lands on it (/locate)
          HollowCarver.cs      # carves a hollow's room, mouth, roof and belly holes and pool out of the land
          SkyRoom.cs           # the carved room: floor and ceiling per column, middle, mouth
          HollowFloor.cs       # what a room's floor wears
          HollowGarden.cs      # what hangs from its ceiling, and the hidden chest
          HangingGrove.cs      # the grove: the way down and its ledges, the trees, the roots, the vines
          GroveSpace.cs        # the open air it grows in, and the same air upside down for its trees
          NearbyLand.cs        # the islands about a growth, collected once for its many columns
          FallDigger.cs        # digs the pond and the stream's bed to the rim
          SkySpill.cs          # that bed: the stream's columns and the lanes it leaves the land in
          SkyFall.cs           # lays the stream and the fall that frays into spray
          Platforms/           # the platforms hung under islands, namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms
            HangingStyle.cs    # the nine designs and the waystone terrace
            HangingMeasure.cs  # a floor's half sizes, the air over it and the lane of its way, by design and hash
            HangingSite.cs     # one platform's place: floor, turn, way down; its own (u, v) and the room it keeps
            HangingSiteSearch.cs # finds the places on the finished land and digs the shafts
            HangingPlatforms.cs  # builds an island's platforms into its growth; KeepsClear, IsNear
            PlatformKit.cs     # lays cells in (u, v): lanes, strands up to the rock, corners, trimmed vines
            PlatformBlocks.cs  # the blocks they are built of
            PlatformWay.cs     # the jetty and gallows with the landing, or the well head over a shaft
            PlatformRoof.cs    # the hipped slate roof
            PlatformGoods.cs   # rails, stores, benches, chests, flower beds
            WoodenPlatforms.cs # the plank deck, the mooring with its crane, the two tiers, the lookout
            BrokenPlatform.cs  # the deck that lost a corner and sags
            StonePlatforms.cs  # the terrace and the round dais
            RoofedPlatforms.cs # the tea pavilion and the hut
            Terrace/           # the wide terrace with a waystone's shrine, namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms.Terrace
              TerraceRoom.cs   # whether a terrace fits a place, its row, and the search for its smaller decks
              TerraceDeck.cs   # the main deck: posts, beams, rails, gate, balcony, furniture
              TerraceShrine.cs # the waystone's shrine, slim or broad, and where a visitor lands before it
              TerraceWing.cs   # one smaller deck: side, level, own (a, b)
              TerraceWingKind.cs # tea, lookout, garden, nook
              TerraceWings.cs  # builds them, their stairs and bridges, and the chest
              TerraceWingKit.cs # lays cells in a smaller deck's (a, b)
        Caves/                 # the caves in the large islands (see "Sky caves"), namespace VoxelEngine.WorldGen.Sky.Caves
          SkyCaveCarver.cs     # the roll, and the carving: chambers, ways, mouths, holes in roof and belly, pools
          SkyCaveRock.cs       # what rock a cave may take, on a lattice, and how far a mouth has to the open sky
          SkyCaveChambers.cs   # the search for a chamber's place and the shapes of each kind
          SkyCaveChamber.cs    # one chamber: its lobes, height and pillars
          SkyCavePaths.cs      # winding ways between two places in the rock (A*)
          SkyCaveCuts.cs       # the cells taken out, column by column, joined and split into the island's new spans
          SkyCaveWalk.cs       # walks the floors: every chamber is reached from the mouth, or the caves are refused
          SkyCaves.cs          # the finished caves, kept with the body: floors, ceilings, chambers, openings, landing
          SkyCaveSpace.cs      # one cave of a column: its floor and its ceiling
          SkyCaveKind.cs       # WindTube, Fissure, Cavern, CrystalPocket
          SkyCaveFloor.cs      # what a cave's floor wears
          SkyCaveGarden.cs     # what hangs in them, the crystals, the lights and the chest
          SkyCaveSites.cs      # the nearest island with caves (/locate) and whether a cell lies in one (the sky's spawns)
        Homes/                 # the sky people's homes (see "The sky people's homes"), namespace VoxelEngine.WorldGen.Sky.Homes
          SkyHomes.cs          # one lone site and one hamlet per cell, cached: CellAt, Covers, Meets, TryFindNearest, the stamp
          SkyLoneHomes.cs      # the search for a cell's one home, cliff house or pavilion with its gate
          SkyHamlets.cs        # the search for a cell's hamlet: the yard, the gate and pavilion, homes, beds, lanterns
          SkyCliffHouses.cs    # the rims a cliff house can hang from
          SkyHomeSearch.cs     # what the searches share: usable islands, what a site keeps clear of, the gate before a pavilion
          SkyHomeBuilder.cs    # stands templates on the land and lays graded paths with stairs
          SkyHomeLand.cs       # one island's bare top and rock, and the other islands about it
          SkyHomeSite.cs       # a finished site: buildings, paths, bounds; CellAt, Covers
          SkyHomeSiteKind.cs   # Home, Shrine, Hamlet
          SkyHomePath.cs       # one paved column: height, paving, stair
          SkyHomePaving.cs     # what paths and yards are laid with
          SkyHomeTemplates.cs  # the templates by their part in a site
      WorldgenStats.cs         # lock-free worldgen timing from the generation workers,
                               #   drained once a second by FrameProfiler
      WormCarver.cs            # worm-carved tunnels: per-XZ-cell deterministic paths, cached, carved sphere by sphere
                               #   (CarveNode, shared with the dens' cracks; CarvesAt, the exact point twin);
                               #   a node's radius times its center's cave biome factor (RadiusFactorAt)
      Outposts/                # the abandoned cave outposts (see "Abandoned outposts"; Dynamic only)
        OutpostSite.cs         # one outpost: its cell, center, hall radii, flat floor, hash, huts, galleries, cracks and lead; Holds
        OutpostLead.cs         # what an outpost leads to: nothing, a railway station or a waystone
        OutpostHut.cs          # one hut: an outpost template, its turns and origin
        OutpostGallery.cs      # one gallery: heading, first and last step, rope side, chest; the lane-to-column rule
        OutpostBridge.cs       # what the terrain asks of one gallery: open floor per step, prop drops, rope lengths
        OutpostSites.cs        # where the outposts are (cheap, cached per cell), nearest search, Prepare, and
                               #   the hash-only spot (TryPlace) with the lookups that ask it first (TryGetNear, TryGetReaching)
        OutpostPlans.cs        # the bridge plan of a site, read through CaveTerrainProbe and cached per cell
        OutpostStamp.cs        # a chunk's share: the propped hall, the galleries with frames, decks, rails, props
                               #   and ropes, the hut stamps, the waystone shrine (ShrineOf); its band
        OutpostCrates.cs       # the raw ore crates: the ores of a depth, a site's own ore, the crate of a cell, where
                               #   they stand in the hall and the galleries, a hut template's crates turned to the site's
      RailTunnels/             # the old underground railways (see "Underground railways"; Dynamic only)
        RailLevel.cs           # the railway level: the bed height a lone station takes, a gentle lattice
        RailNode.cs            # one station spot: cell, bed, axis, which side its platform lies, its outpost and gallery
        RailNodes.cs           # where the stations are and which neighbors link (symmetric, cached), outpost leads,
                               #   the stations near a chunk
        RailPath.cs            # a link's course: a Hermite curve between two ports with a slow wander, its eased grade
        RailLinks.cs           # a link's key, the feasibility judge (cover, grade, volcano, den, underground jungle, halls), the links near a chunk
        RailLink.cs            # one built link: its spans, collapses, gaps, carts, the samples along the real curves, its box
        RailSample.cs          # a point on a line: position, sideways normal, distance, span; the ground cell under it
        RailPlan.cs, RailPlans.cs  # what the terrain asks of a link: open floor per sample, trestle legs per frame (probe read, cached)
        RailTarget.cs          # a chunk writer that keeps the cart's lane clear of dressing
        RailTunnelStamp.cs     # a chunk's share: the shell, bore, floor, rails, frames, lanterns, legs, rubble, webs; its band
        StationLayout.cs       # a station's shape: footprint, terminus, ports, the main line, siding and dead end spans, carts
        StationStamp.cs        # a station's hall: carve, platform, posts, lanterns, goods, buffers and a terminus vein
        RailTrackLayout.cs     # TrackGenerator.Layout: the link and station spans that start in a chunk column
      Uplands/                 # temperate hill country, Dynamic only (see Biomes, "Double hills", "Earth pillars", "Hill outcrops", "Lifted land" and "Foot shelves")
        DoubleHills.cs         # stacked hills (base swell, back hill, hump) on temperate land: a LandHeight term
        DoubleHillClimate.cs   # the land weights the stacked hills fade out by (sea, desert, arid, jungle, highland, wetland)
        DoubleHillTiers.cs     # one column's three tier shares (base, back hill, hump)
        EarthPillars.cs        # pillar fields and sites (cached verdicts), the column raise, the tree gate
        PillarSite.cs          # one accepted pillar: its leaning, tapering shape (TopAt), stone strata, alcove roll
        EarthPillarStamp.cs    # a chunk's share: the pillar strata and the cobwebbed alcove chest; its band
        HillOutcrops.cs        # outcrop fields and sites (cached verdicts), the trunk/boulder/log clearance gate
        OutcropShape.cs        # one outcrop's rock voxelized whole: tilted rib or rounded stone, support, material, soil cap
        OutcropSite.cs         # one accepted outcrop: its center, ground, reach and every cell with its block
        HillOutcropStamp.cs    # a chunk's share of every outcrop reaching it (air above ground, soil under it); its band
        LiftedLand.cs          # lifted blocks of grass land: cached verdicts, the LandHeight lift term, the rim soil
        LiftedLandSite.cs      # one accepted lifted block: center, radius, reach, lift, tilt, tier, outlines
        FootShelves.cs         # flat grass shelves with a boulder wall: cached verdicts, the LandHeight term, the rock's soil
        FootShelfSite.cs       # one accepted shelf (center, top, outline, wall angle) and FootShelfColumn, its share of a column
      Mires/                   # the quicksand and deep mud pits (see Biomes, "Quicksand and deep mud"; Dynamic only)
        MirePits.cs            # one pit at most per chunk column: roll, patch, bowl, clearances, Meets, /locate's search, the stamp
        MirePatch.cs           # a pit's lobed patch and its bowl, for the surface pits and the underground jungle's
        MirePit.cs             # one pit: kind, level, depth per column, its rim
        MireKind.cs            # quicksand, deep mud or tar
      Karst/                   # the karst islets in the sea and the lakes (see Biomes, "Karst islets"; Dynamic only)
        KarstIslets.cs         # the cached sea and lake cluster verdicts: water gates, scatter, islet shapes; Gather,
                               #   IsletAt and the flora biome of a sea islet's top
        KarstCluster.cs        # one cluster cell's islets
        KarstIslet.cs          # one islet: outline, cap rise, dome, tilt, tier and waterline notch (TryColumn)
        KarstIsletColumns.cs   # Compute's hook: the islets as sealed funky bands with the notch open, soil, land biome
      Frost/                   # the frozen wasteland's land shape (see Biomes, "Frozen wasteland shape"; Dynamic only)
        FrostTerrain.cs        # the zones (rough plains, spiky ranges, blocky massifs) and Apply on the forest profile
        FrostCracks.cs         # the crack network's cut (warped Voronoi edges, branches) and its water clearance
        CrackWaterMemo.cs      # one Compute call's memo of the water samples the crack clearance reads
      Funky/                   # the funky terrain (see Biomes, "Funky terrain")
        FunkyTerrain.cs        # the regional weight, the 3D density build on a coarse lattice (Build, Tidy) and the
                               #   cover-based fill of a funky column (FillColumn)
        FunkyColumns.cs        # one chunk column's funky cells: each column's band base and UInt128 solid mask, and
                               #   the sealed columns (a mega arch's) no carver reaches into, and each band's cover
        BandCover.cs           # what a band wears in place of its column's rule: default, earth (grass on dirt), bare rock,
                               #   turf (the biome's top over the land's rock)
        FunkyCleanup.cs        # the per-chunk-column 3D pass: drops small floating masses, fills hollows deeper
                               #   than the alcove depth (seam-safe: never decides across a chunk side)
        FunkyDrips.cs          # hashed stone drips under overhang undersides that keep the walk-under headroom
      Spires/                  # the funky spires (see Biomes, "Funky spires"; Dynamic only)
        SweptForm.cs           # one sculpted form: an elliptical section swept up a leaning spine, tapered, skirted,
                               #   stretched, ledged and lobed (an ISolidShape: Contains, Bits); shared shape code
        SpireCluster.cs        # one accepted cluster: its center, forms, joint box and the fall horn's direction
        SpireSites.cs          # the cached cluster verdicts: cell roll, land gates, the forms, the water search and
                               #   the fall horn on the bank
        SpireColumns.cs        # Compute's hook: the forms' cells OR-ed into the funky bands, water kept clear, the
                               #   cleanup, the raised heights
        SpireFalls.cs          # the fall off a horn's tip as a WaterfallSite: its cached verdict, slot shape and band
      Monoliths/               # the rock monoliths (see Biomes, "Rock monoliths"; Dynamic only)
        Monolith.cs            # one tower, fin or dome: lobed ellipse, bulge, lean, ribs, clefts, ledges, beds,
                               #   shoulder, talus skirt and boulders; per-level tables, Bits per column, Contains
        MonolithGroup.cs       # one accepted group: its main and lesser monoliths, joint box, Meets and Bits
        MonolithSites.cs       # the cached group verdict per cell: roll, spot tries, land gates, the forms'
                               #   footprints, Clear (landmarks, falls, small water, funky terrain, the sea)
        MonolithColumns.cs     # Compute's hook: the forms' cells OR-ed into sealed funky bands, heights raised
      Prows/                   # the cliff prows (see Biomes, "Cliff prows"; Dynamic only)
        CliffProw.cs           # one prow: its shape record, frame, outline, top and belly per column, the tree gate
        CliffProwSites.cs      # the cached verdict per cell: SiteAt, Gather, Meets, ClearsTree, IsClear (other landmarks)
        CliffProwScan.cs       # where a cell's prow stands: the wall edges ranked, the land and paths it must fit, the land it wears
        CliffProwColumns.cs    # Compute's hook: the rock OR-ed into sealed funky bands, paths and water kept open
      LeaningRocks/            # the giant leaning rocks (see Biomes, "Giant leaning rocks"; Dynamic only)
        LeaningRock.cs         # one wedge: back ramp, crest, sides (flutes, plates), leaning front; one run per column,
                               #   carved once with loose chips dropped; Bits, IsNear
        LeaningRockSite.cs     # one accepted site: the large rock and its companion, joint box
        LeaningRockSites.cs    # the cached verdict per cell: spot tries, open flat grassland, companion, Clear
        LeaningRockColumns.cs  # Compute's hook: the runs OR-ed into sealed funky bands; Stamp lays its stone and cobble last
      DryTowers/               # the dry lands' rows of colossal towers (see Biomes, "Dry towers"; Dynamic only)
        DryTowerKind.cs        # the outlines: flat, blade, rounded, stepped, horned
        DryTowerRock.cs        # the rocks: gray, buff, red, sand
        RockStrips.cs          # uneven strips along a face: columns, flutes, cracks
        DryTowerPlan.cs        # one tower's convex outline and how high its walls let a column rise
        DryTowerCrown.cs       # its top by kind, broken into blocks
        DryTower.cs            # plan and crown at a place; column tops carved once, needles trimmed
        DryTowerSlope.cs       # the scree: lean along the row, lengths, hollow curve, cones out of the clefts
        DryTowerGround.cs      # the tiles of a group's box other landforms hold: Room, what the scree banks down before
        DryTowerGroup.cs       # one accepted row: towers, slope, boulders, box
        DryTowerLayout.cs      # rolls a row: count, kinds, clefts, slope, heights
        DryTowerSites.cs       # the cached verdicts per cell: CandidatesAt, SiteAt, Meeting, IsNear, ClearsTree
        DryTowerCells.cs       # a chunk column's group and what each of its columns is
        DryTowerColumns.cs     # Compute's hook: the scree in the heightmap, towers and boulders as sealed bands; Stamp
        DryTowerPaint.cs       # the block of each rock and scree cell
      Arches/                  # the mega arches (see Biomes, "Mega arches"; Dynamic only)
        MegaArch.cs            # one accepted arch: its legs (SweptForms), the roof slab over them along its row
                               #   (vaults, top profile, leg joints), Contains, Bits, RoofSpan, span crowns, midpoints, box
        MegaArchLayout.cs      # a candidate's rolled layout: size, heading, legs (radius, gaps, wander, lift, slope),
                               #   spans (rise, soffit), top profile, spire leg, vines by climate; Build on the floors
        MegaArchRow.cs         # the row along the axis: leg positions, the roof's wandering center line, the deck's
                               #   lift and slope eased between legs, each span's vault
        MegaArchRoof.cs        # the roof proportions a top profile brings (width, thickness, dome, bumps, rim, taper)
        MegaArchTop.cs         # the five top profiles (rugged, flat, domed, overhang, tapered)
        MegaArchVineKind.cs    # none, moss or jungle vines
        MegaArchVines.cs       # the arch vines stamp: hanging strands under the roof, cliff vines down its walls
        MegaArchSites.cs       # the cached arch verdicts: cell roll, wet or land gates, the floors read on the real
                               #   columns (WaterfallProbe)
        MegaArchColumns.cs     # Compute's hook: the arch cells OR-ed into the funky bands, sealed columns, the raised
                               #   heights
      Scorch/                  # the shattered scorchlands (see Biomes, "Shattered scorchlands"; Dynamic only)
        ScorchStrength.cs      # the 0..1 wreck strength: province ramp, desert, water and volcano fades
        ScorchDistrict.cs      # the eight district kinds
        ScorchDistricts.cs     # the district Voronoi: nearest and second kind with blend weights, KindAt
        ScorchRelief.cs        # the heightmap: plateaus, fissures and lips, craters, ridges, sinkholes, dunes, scars,
                               #   fissure lava, the cover; GroundAt for the forms
        ScorchSurface.cs       # the cover a column wears: none, ash or glass (ColumnData.Scorch)
        ScorchCraters.cs       # hashed blast craters: bowl, rim, apron and the glass floor
        ScorchSinkholes.cs     # the cached sinkhole verdicts and their shaft, ledge, slump and lava pool
        ScorchForms.cs         # the cached form sets per cell: shards, slabs, floating rocks on the wrecked ground
        ScorchFormSet.cs       # one cell's forms, their joint box, Meets and Bits
        ScorchColumns.cs       # Compute's hook (forms into the funky bands, lava headroom, cleanup, seal) and the
                               #   material stamp (obsidian shards, basalt slabs)
      Anomalies/               # the worldgen anomalies (see Biomes, "Worldgen anomalies"; Dynamic only)
        AnomalyKind.cs         # the eight kinds: island, overhang, pillars, needle, sinkhole, slot canyon, mushroom
                               #   rock, hollow hill
        AnomalySites.cs        # the cached verdict per cell: roll, land class, the kind tables, spot tries, Clear
                               #   (spawn, volcanoes, erg, spires, arches, sea cliffs, falls, hot springs, oases,
                               #   funky terrain); Meets
        AnomalySite.cs         # one accepted site: its forms and cuts, box, cover, Cut and Bits
        AnomalyForms.cs        # each kind's builder on the land height (slope, hill, level and dry gates)
        AnomalyColumns.cs      # Compute's hooks: Gather, the heightmap Cut, and Apply (forms into the funky bands,
                               #   pinholes, cleanup, seal, cover, raised heights)
        SinkholeCut.cs         # a sinkhole's shaft, spiral ledge, mounded floor and slumped mouth in the heightmap
        SinkholeStone.cs       # a desert sinkhole's plain stone turned to sandstone round and under its shaft
        SlotCut.cs             # a slot canyon's winding cut, floor ramp from end to end
      DesertRocks/             # the desert rock formations (see Biomes, "Desert rock formations"; Dynamic only)
        DesertRockKind.cs      # the five kinds: butte, slender arch, great arch, wave rock, cave rock
        DesertRockSites.cs     # the cached verdict per cell: roll, kind, spot tries, Deserted, Clear (spawn, erg,
                               #   volcanoes, anomalies, falls, hot springs, oases, sinkholes); Meets
        DesertRockSite.cs      # one accepted site: its bodies, ribs, spires, swell and hollows, box, cover, Bits
        DesertRockForms.cs     # each kind's builder on the land height (dry desert ground, spread, opening clear)
        DesertRockColumns.cs   # Compute's hook: forms into the funky bands, tidy, cleanup, seal, cover, heights
        DesertRockStrata.cs    # the sandstone paint: warm and pale bed palettes, the wave rock's swept laminae,
                               #   the sand drift at the foot
      DesertHollows/           # the desert hollows and their clefts (see Biomes, "Desert hollows"; Dynamic only)
        DesertHollow.cs        # one hollow's rock column by column: plain or range, walls, bench, floor, way out, clefts; GroundAt
        DesertHollowSites.cs   # the cached verdict per cell: the spot search, Fits, IsClear; Meets, At, CoverTop
        DesertHollowColumns.cs # Compute's hook: the rock as sealed funky bands, heights lowered to it
        DesertHollowStrata.cs  # the sandstone paint: caps, beds, the clefts' folded beds, sand, rubble, slabs
        HollowRim.cs           # the smooth outline: lobed, longer than wide
        HollowEdge.cs          # the rim from place to place: tilt, patches of cap, spilled sand, the open side
        HollowRange.cs, HollowPass.cs  # the raised rim some have, a small range; a low place through it
        HollowPlan.cs          # the ground plan inside the rim: clefts with ramp and rooms, way out, gullies, fins, towers, slabs
        HollowPath.cs, HollowPathVertex.cs, HollowPathPoint.cs  # a winding line with width and depth, its nearest spot
        HollowJoint.cs, HollowSpot.cs, HollowGround.cs  # the upright joints; a round thing on the plan; what may grow where
      Shapes/                  # shared shape code for sculpted worldgen forms
        ISolidShape.cs         # a voxel solid: Bounds and Contains
        BandShapes.cs          # any ISolidShape's cells in one column as a funky band mask
        JitteredCells.cs       # a jittered Voronoi: nearest and second cell with hashes and the edge gap
        TiltedSlab.cs          # a thick plate tipped by yaw and pitch, with jagged ends and sides
        FloatingRock.cs        # a flat-domed, keeled, lobed rock mass hanging in the air
        PuffCloud.cs           # a bounded cloud: the union of overlapping puffs, rounded above and below, one body
        CloudPuff.cs           # one puff: an ellipsoid
        CloudForm.cs           # Lobed, Collar or Worm
        LobedCumulus.cs        # grows a lobed cloud: a main lobe and a few smaller ones
        CloudWorm.cs           # grows a worm cloud: a bending chain of puffs, level, arched or hanging at one end
        HollowDome.cs          # a lobed dome shell round a hall, with an oculus, a doorway and a leveling skirt
        LobedOutline.cs        # a hashed lobed outline (three cosine lobes) and the per-column rim jitter
        BowlPool.cs            # a small pool's lobed bowl (or two): level at the lowest rim, bank, shrink-to-fit, ShapeColumn (hot springs, oil)
        BowlPoolShape.cs       # a BowlPool's tuning: radius range and skew, lobing, depth, twin, bank, shrink step, rim salt
        LayeredRock.cs         # a stepped, squarish rock of beds: per-bed set-back and lobes, rounded cap (buttes)
        ArchRib.cs             # a roughened rib swept over half an ellipse from foot to foot (the desert arches)
        RockBore.cs            # a hollow: flat floor, rounded roof, flared mouths, rough walls (tunnels, alcoves)
        WaveSwell.cs           # summed rounded domes less a winding trough: the wave rock's surface
      Passages/                # the mountain passages (see Biomes, "Mountain passages"; Dynamic only)
        MountainPassages.cs    # the cached verdict per cell: SiteAt, Gather, and the box tests other features ask (Meets,
                               #   CoverTop, ClearsTree)
        PassageFinder.cs       # the verdict: the scan's crossings judged on the exact land, sized to the mountain, kept clear
        PassageScan.cs         # the coarse land grid of a cell and the lines across its mountains, best first; PassageLine
        PassageHost.cs         # how far the rock over a passage runs on along its crest: a mountain or a lone block
        MountainPassage.cs     # one passage: bowed axis, mouths, feet, floor, arch; At says what it makes of a column
        PassageCell.cs         # what a passage makes of one column
        PassagePart.cs         # none, wall, open cutting or roofed way
        PassageCover.cs        # what the column wears: the way, broken rock, or nothing
        PassageCells.cs        # one chunk column's cells, kept for the dressing
        PassageColumns.cs      # Compute's hook: cuttings lower the heights, the way is opened in the bands, walls sealed
        PassageDressing.cs     # the cover stamp: turf, gravel and plants on the way, broken stone columns on walls and roof
      Alps/                    # the alpine regions and the high meadows' dress (see Biomes, "Alpine regions")
        AlpineRegions.cs       # the regions (cached verdicts, per-thread window): Sample, HeldAt, IsNear, Owns, and the snow,
                               #   tint, river, cloud, funk and tree hooks
        AlpineVerdict.cs       # where a region may stand, its ridges, horns and trails
        AlpineSite.cs          # one region: frame, rim, floor; AlpineRidge, AlpineHorn, AlpineSpot
        AlpineShape.cs         # the bodies at a spot: ridges, horns, their spurs and joins, valley floor
        AlpineProfile.cs       # the cross section of a flank: foothills, long slope, rock
        AlpineFlank.cs         # the dress of a flank: cliff bands and ledges, ribs, rubble fans, slope
        AlpineTurf.cs          # the high turf's dress on a slope: tongues, ribs, fins, streaks, flower patches
        AlpineSkin.cs          # the sound rock and hanging turf of an alpine face, laid with the cliff strata
        AlpineFlora.cs         # the tufts and flowers on the turf
        AlpineTrailFace.cs     # a ramp as the face a trail is walked up
        AlpineTrailCut.cs      # the ground of an open trail across a ramp
      Ranges/                  # the extreme ranges, the rock towers, the wild massifs, the craggy and the trailed ranges (see
                               #   Biomes, "Extreme ranges", "Rock towers", "Wild massifs", "Craggy ranges", "Trailed ranges")
        ExtremeRanges.cs       # the 0..1 range profile (region, warped spine, wall, dome, crests), the summit, Apply
                               #   (the stepped climb), the bare-rock, scree-foot and funky-share rules
        RockTowers.cs          # the tower sites (cached verdicts, per-thread window), Apply, the bare/scree/kind sample,
                               #   the tree, funk and apron-scree hooks
        RockTowerSite.cs       # RockTowerKind, a site, and TowerLobe: the superellipse distance and the tiered rise
        WildMassifs.cs         # WildColumn (target, fade, bare) and the massif sites (cached verdicts, per-thread window):
                               #   the horns' concave rise, crags and terraces, the tarn, Sample, TarnAt, IsNear, snow/tree/funk hooks
        WildMassifSite.cs      # a massif site, MassifHorn (lobed distance, concave rise and slope) and MassifTarn
        CraggyRanges.cs        # the craggy range sites (cached verdicts, per-thread window): body, ribs, ledges, Sample, IsNear
        CraggyRangeSite.cs     # one craggy range: its bent crest line, summits, widths and ledges
        CraggyRangeVerdict.cs  # where a craggy range may stand: the spots tried and the land each must keep off
        CraggyColumn.cs        # a range's share of a column: target, fade, bare, ledge, hollow, trail floor; Apply
        CraggyHollows.cs       # the band pass that opens the hollows under the ledges and the rooms over carved trails, always
                               #   below a solid roof
        RangeSites.cs          # the hashed mountains as one: IsNear, IsRangeNear, the alpine, craggy or trailed Sample, ShedsSnow
        RangeColumns.cs        # what the ranges leave in one chunk column: on a range, hollowed, trail floors, paths
        TrailRanges.cs         # the great and mid ranges: Sample, IsNear, TakesPlaceOf, HasTrailIn, snow line, cloud gap
        TrailRangeTier.cs      # one class of trailed range: its lattice, size, ceiling, teeth
        TrailRangeLattice.cs   # a class's hashed cells: cached bodies and sites, per-thread window, At, IsNear, Crowds
        TrailRangeVerdict.cs   # where a body may stand, its skyline, which of two neighbors stands, its trails
        TrailRangeSite.cs      # one trailed range: a craggy body and its trails
        ITrailFace.cs          # the smooth face a trail is walked up: a range's flank or an alpine ramp
        CraggyTrailFace.cs     # a craggy body's flank as such a face
        RangeTrail.cs          # a trail's middle line and the lookup of its nearest point
        TrailWalk.cs           # the walk up the smooth face: legs, switchbacks, going back where one leads nowhere
        TrailTracer.cs         # lays a walk out as a trail: moved in or out, rounded, smoothed, graded, checked
        TrailStretches.cs      # which stretches are carved, plain or extruding, and where a rim stands
        TrailShape.cs          # the rock round a trail at one column: floor, wall, shoulder, roof, rim
        TrailRows.cs           # the trail floors of one chunk column
        TrailPaving.cs         # the floors' patches of cobble, gravel, stone and grass, by biome and height
      Coast/                   # the sea cliffs (see Biomes, "Sea cliffs"; Dynamic only)
        SeaCliffs.cs           # the region mask, the cliff height profile (Shape), the headland hook, face distance
        SeaCliffSite.cs        # one site: kind, coast point, inland direction, sizes, side, skylight; Along, Across
        SeaCliffSiteKind.cs    # the four kinds: arch, sea cave, carve-in, passage to a clearing
        SeaCliffSites.cs       # where sites sit (cached per cell), the headland fold, the clearing and skylight cuts
        SeaCliffSiteShapes.cs  # each kind's hollow as a pure per-cell function
        SeaCliffCell.cs        # what a cell becomes: kept, hollowed, rock
        SeaCliffColumns.cs     # one chunk column's strength, distance behind the face and cold flag
        SeaCliffCarver.cs      # the block stage: rock bands, lean, notch, rubble, hollows, the seal, the grotto glow;
                               #   CarvesAt, the point twin
      Wetlands/                # the swamp and mangrove biomes (see Biomes, "Swamps and mangroves"; Dynamic only),
                               #   namespace VoxelEngine.WorldGen.Wetlands
        Wetland.cs             # the wetland weights (province 411, wet, not cold, lowland; mangrove also warm and coastal),
                               #   the sea-level hummock profile (412) and the surface mud (413)
        WetlandFlora.cs        # the wetlands' flora stage: pool lily pads and reeds, bank ferns and grass, mangrove root tangles
      Ents/                    # where the forest ents stand (see "Forest ent" in tower-and-bosses.md; Dynamic only)
        EntSite.cs             # one site: its cell, trunk column, ground and quarter turn
        EntSites.cs            # the hashed cell and the fit rules; TryGetSite (cached), IsNear, TryFindNearest
      Igloos/                  # the igloos of the frost lands (see "Igloos")
        IglooSite.cs           # one igloo: its cell, center, floor, radius, tunnel way and length, side domes, cellar,
                               #   lived-in flag and hash; Doorstep, its lazily built Blueprint
        IglooBlueprint.cs      # an igloo's cells in a local volume: dome, side domes, crawl tunnel, cellar, lamps, the
                               #   fire pit, the dressing and an abandoned hall's decay
        IglooSites.cs          # where igloos stand (a hashed 176-block cell, the fit rules); TryGetSite (cached),
                               #   TryFindAt, TryFindNearest, Meets, TopReaching, Band, Stamp
      Dens/                    # the spider dens (see "Spider dens")
        DenSite.cs             # one den: its cell, center, oval radii, flat floor, hash and cracks; Holds, Encloses, Heart
        ExtraDens.cs           # the dens a Dynamic world has over the first ones, and the ones withheld for its saved chunks
        SpiderDenSites.cs      # where dens sit (a hashed 256-block cell, a hashed depth), the warped shell distance, the
                               #   cracks (WallCracks); TryGetSite (cached), TryFindAt, TryFindNearest
        SpiderDenStamp.cs      # digs and dresses a den's share of a chunk: the cracks, the cavern, webs, bone piles, the
                               #   heart chest
      Structures/              # template placement (see "Structure templates and ruins")
        PlacedStructure.cs     # a template placed in the world: center column, origin y, turns, footprint box
        RuinPlacement.cs       # the ruins of the four realms on hashed cells, and the realm site rules satellites share
        StructureLocation.cs   # where StructureLocator found a structure: its center and ground floor, the landing beside it,
                               #   the distance
        StructureLocator.cs    # /locate: the nearest tower (TowerLocateRings), volcano (VolcanoLocateRings), pyramid, Lost Garden, sky home or hamlet, den, outpost, railway station, grove or oil pool from worldgen,
                               #   exact by roll distance, and the landing beside it; pure, never on a client
        StructureSearches.cs   # runs structure searches on the thread pool, completed on the main thread (World.Searches)
        StructureStamper.cs    # writes a template part inside one chunk, clipped at its border and to a y window; WriteCell,
                               #   the one id + state cell write every packed-cell stamp shares
        Citadels/              # the sky citadels (see "Sky citadels"), namespace VoxelEngine.WorldGen.Structures.Citadels
          SkyCitadels.cs       # per cell: the keep's island, the towers' islands, the bridges; cached; CellAt and the stamp
          CitadelSite.cs       # one accepted citadel: its keep, towers and bridges and the bounds it writes
          CitadelBuilding.cs   # a keep or tower: its template, center column and origin row; FloorY
          CitadelBridge.cs     # a bridge from one door's outside cell to the other's, deck rows at both ends; Steps
        Dungeons/              # the buried dungeons (see "Buried dungeons"), namespace VoxelEngine.WorldGen.Structures.Dungeons
          DungeonPlacement.cs  # per kind: hashed cells, the layout (heart first), the entry room (farthest from the heart),
                               #   the shaft's ground or the adit's tunnels (TryTunnel), cover, burial and barrier checks;
                               #   cached; the band and the stamp
          DungeonGenerator.cs  # the one cell rule (tunnels, rope, entrance, shaft lining, rooms) and the per-chunk stamp
          DungeonSite.cs       # one accepted dungeon: layout origin, floor row, its shaft opening or tunnels; bounds
          ShaftOpening.cs      # a shaft's column, ground, entrance turn and rope bottom; the entrance and anchor rows
          AditTunnel.cs        # one tunnel: wall cell, heading, floor (FloorAt when it climbs), length, hidden; Local
          SleeperCells.cs      # a site's sleeper beds from its layout (cells whose block names a sleeper), world coords
          OutpostShafts.cs     # a linking dungeon's shaft dropped into a share of the outposts' halls; cached; its stamp
        LootChestSeal.cs       # seals every loot chest a chunk generated (ChestProfile.SealedBit), and on a save's restore the
                               #   ones no player placed, so only a generated chest rolls its loot
        Rooms/                 # the generic room layout (see "Room sets"), namespace VoxelEngine.WorldGen.Structures.Rooms
          PlacedRoom.cs        # one room of a layout: template, turn, west-north corner, floor; Covers, Overlaps
          RoomLayout.cs        # the joined rooms of one set on 1+ floors; CellAt (doors opened, stair holes cut), RoomAt
          RoomLayoutBuilder.cs # grows a layout from a set, a hash and options: rooms attached door to door, loops,
                               #   higher floors over stair rooms; pure
          RoomLayoutOptions.cs # floors, max rooms per floor, extent, attempts, an optional fixed first room (a heart)
          RoomLink.cs          # an opened door: the two rooms and the shared wall cell
        WaspNestPlacement.cs   # paper nests under the ceilings and crowns of the insects' home, each inside its own chunk
        WaystonePlacement.cs   # a waystone satellite a short walk from a placed ruin, by the ruin's realm rule
        SurfaceStructureFootprints.cs  # whether a box meets a footprint stamped after the trees (ruins, waystones,
                               #   towers, dungeon ways in): the Dynamic tree footing's structure half
        TowerPlacement.cs      # the battle towers: 1536-block hashed cells (salt 0x5E7F), the cached
                               #   site verdict, the band, the per-chunk stamp, TryGetSite/TryFindAt/Meets/TopReaching
        TowerSite.cs           # one accepted tower: center, ground, radius, floors, palette, dressing picks, and the BT-4/6/8
                               #   hooks (FloorY, RoofY, Tier, TreasureTier, DoorCells, PileCells, AltarCell, BottomY/TopY,
                               #   chunk range)
        TowerShell.cs          # GL-free pure shell geometry: the rings, the helical half-step stair, doorways, slabs, parapet,
                               #   the closed tower_door cells (IsDoorStep, closed-form)
        TowerDome.cs           # GL-free pure geometry of the roof's forcefield dome: a half spheroid on the parapet's top,
                               #   its 6-tight shell (Holds), BaseY/TopY
        TowerGenerator.cs      # merges the shell with the floor and altar templates and the dome's forcefield; the point
                               #   query CellAt, StampSite and PileCells (a floor template's skeleton piles),
                               #   ChestCells/AltarChestCells (the tower chests, each carrying its floor's tier in its state)
        TowerLights.cs         # GL-free, pure: which wall cells of a tower's rooms and stair hold its palette's light block
        TowerPalette.cs        # the biome palette swap: tower_bricks / _sandstone (desert) / _frost (frozen, taiga), the step
                               #   slab, the light, the door, pile, chest, altar and forcefield blocks
        TowerRing.cs           # Outside / Apron / OuterWall / Corridor / InnerWall / Room
        TowerRubble.cs         # what a tower crumbles into by its biome (dressed stone, cobble, loose ground, slab, wall)
        TowerRuin.cs           # GL-free, pure: what BT-8's collapse leaves of a tower cell (RuinAt: hashed wall stumps, brick
                               #   rubble, floor 0's dressing kept, gravel and cobblestone piles on the ground slab; salt 0x5E80)
      Features/                # every surface feature generator (see "Biomes"); the underground ones below
        BigBoulders.cs         # Dynamic big lone boulders: hashed cluster sites (cached verdicts), biome share, the trunk/log/
                               #   small-boulder clearance gate (IsNear)
        BigBoulderStamp.cs     # a chunk's share of every boulder cluster reaching it (air, leaves or water above ground, soil
                               #   under it); its band
        BoulderGenerator.cs    # a rare 2-4 cell stone or cobblestone blob on the forest/taiga floor
        BoulderShape.cs        # one cluster's voxelized rock: leaned superellipsoid cut by a flat top, steep facets and chips,
                               #   sunk, propped over small gaps, biome material with cobble and moss patches, snow cap
        BoulderSite.cs         # one accepted cluster: its cells, blocks, above-ground flags and kept-clear column mask
        BranchPileGenerator.cs # crossed-stick branch piles: up to 4 long thin logs sharing one air cell above the ground
        StickGenerator.cs      # the worldgen scatter of branch piles: one or two sticks under leafy trees and, thinly, on
                               #   the open ground of the wooded biomes (Dynamic only)
        CairnGenerator.cs      # a 3-cell cobblestone stack with a pebble hat on a local summit
        TerrainCanyons.cs      # Dynamic warped dry open-canyon cut after water planning, with shore and elevated-water guards
        TerrainShelves.cs      # stepped Dynamic relief: the highland plateau lift with narrow escarpment risers and the
                               #   rare lowland tablelands (treads and smoothstep risers, badlands in the desert)
        CottonGenerator.cs     # wild cotton clumps in the savanna (PlantClumps + a climate gate)
        WildCropGenerator.cs   # Dynamic wild wheat (steppe) and wild barley (forest) clumps, one PlantClumpSpec per crop
        WheatFields.cs         # Dynamic wild wheat fields: site verdicts, ragged outline, goldenrod and grass patches, the stamp
        WheatFieldSite.cs      # one accepted field: its center and nominal radius
        DesertWellGenerator.cs # the desert's ring-and-roof well, dug into sand over sandstone
        FallenLogGenerator.cs  # a rare 3-5 cell hollow log of the biome's tree species lying on the floor
        FlowerGenerator.cs     # meadow flowers on warm, open grass
        DesertFloraGenerator.cs # Dynamic desert flora: the plain desert's cacti and flower clumps, the lively cover (dry grass,
                               #   one-color wildflower patches, shrubs, barrel cacti, agave), bones, all off dead sand
        FoliageGenerator.cs    # Legacy tuft/shrub ground cover and Dynamic density entry
        DynamicGroundCover.cs  # Dynamic weighted grass, fern, tall-fern pair and bush on dry biome ground
        MeadowGrass.cs         # Dynamic extra tall grass on open grass from a meadow field (seed offset 261): thick meadows, thin patches
        MeadowFlowers.cs       # Dynamic flower clumps: a clump field (262) and a one-kind-per-region field (263), two-tall sunflowers
        CliffVineGenerator.cs  # Dynamic wall-attached cliff_vine strands hanging from the top of forest/jungle/taiga cliff faces
        JungleBushGenerator.cs # Dynamic whole-footprint horizontal bushes on flat Jungle/Forest ground
        JungleMud.cs           # the jungle floor's mud: noise patches (seed offset 188) read by the column fill for jungle columns only
        IceSpikeGenerator.cs   # rare ice spike clusters (leaning tapering SweptForm cones) on the frozen plains
        LilyPadGenerator.cs    # pond pads and shared flower selection for ponds, cenotes and wetlands
        LavaPoolCrust.cs       # the obsidian bed and shore of a Charred lava lake or river (ColumnData.LavaPool), IsShore for snow, IsQuenched (the obsidian plug where water meets lava), Holds (a generated lava or oil cell is walled in)
        MeteorGenerator.cs     # a blast crater with scattered meteor rock
        BambooGroves.cs        # where the bamboo forests lie: a site per cell, its outline, ways and glade; IsGrove (the panda tag)
        BambooStamp.cs         # a bamboo forest's culms and litter floor, and the state of each culm piece
        CenoteGenerator.cs     # a jungle or savanna sinkhole: an overhanging lip, a sealed pool, vines, lily pads; IsNear
        OasisGenerator.cs      # a desert oasis site: a lobed pond, its bank, green and fade rings, the column shape, IsOasis (the camel tag)
        OasisFlora.cs          # the oasis stamp: its sealed pond bed, rocks, reeds and undergrowth thinning out from the water
        PebbleGenerator.cs     # ankle-high stones: 1-3 small boxes sharing one air cell above the surface, the rare flint
                               #   piles and, where none lies, the commoner pile of the surface's own stone (Dynamic only)
        PlantClumps.cs         # GL-free clumped-plant rule over a PlantClumpSpec (cell, jitter, radius, core, falloff)
        PlantClumpSpec.cs      # the shape of one clumped plant scatter for PlantClumps:
                               #   at most one clump per square cell of CellSize blocks
        ReedGenerator.cs       # shore reeds on the shallow water edge (PlantClumps)
        RockSaltGenerator.cs   # rock salt patches in the top cells of bare surface stone (the deep sea floor, soil-stripped
                               #   columns), on a 2D noise; HasSalt is the point query
        RuinedPillarGenerator.cs # broken stone columns standing on the surface
        SeaStackGenerator.cs   # stone stacks rising out of the sea near a shore (none on the archipelago shelf)
        SnowGenerator.cs       # cold weather: freezes surface water to ice (IsFrozenWater, the pack-ice band), lays one layered-snow cell per cold column (StampGround)
                               #   and dusts cold canopy tops (StampCanopy)
        SulfurDeposits.cs      # sulfur crusts and mounds on the scorchlands, denser by their lava, and pockets on hell's cave faces
        SurfaceClearance.cs    # Dynamic surface-writer top-Y admission below the cloud slab; Legacy unchanged
        StampBand.cs           # the world-y band a feature stamp can write (WriteBand); ChunkTerrainFill skips a
                               #   stamp whose band misses the chunk
        Underground/           # below the surface: ores, geodes, gravel pockets, lava, cave formations and mushrooms, hot springs, pools,
                               #   the barrier band
          BarrierGenerator.cs  # the barrier band over the overworld/hell border (BarrierBottomY..BarrierTopY): a gapless
                               #   core, patchy ramps on a 3D noise (seed offset 162); IsBarrier equals the stamp, stamped last
          CaveFormationChains.cs # a Dynamic world's tall formations: clusters, lengths by room, columns, the lava check
          CaveFormationGenerator.cs # stalactites and stalagmites: the cave_formations family's part table, the Legacy one-cell pass
          CaveFormationRocks.cs # a Dynamic world's last formation pass: each chain takes its root's rock (an embedded ore
                               #   borrows the rock beside it), no rock takes it away, a cut chain tapers again
          CoalGenerator.cs     # coal ore veins: the same deposits as MalachiteGenerator, thresholding the
                               #   OreNoiseLattice field of its own noise
          GeodeGenerator.cs    # a hollow, crystal-lined sphere deep in solid stone
          FormationPart.cs     # a formation's parts: tip, middle, base
          GlowMushroomGenerator.cs # lit mushrooms on dry, dark cave floors (Legacy per column, Dynamic in patches)
          GlowMushroomPatches.cs # a Dynamic world's mushroom patches: 3D patch cells, falloff, share by cave biome
          GravelPocketGenerator.cs # gravel and sand pockets buried in stone (falls blocks, see "Gravel pockets"),
                                   #   thresholding the OreNoiseLattice field inside the burial band
          BandedOre.cs         # one ore in an absolute world-Y band of stone on the OreNoiseLattice field of its own noise,
                               #   cave-biome richness; HasOre equals Stamp (tin and the LayeredOres use it)
          LayeredOres.cs       # the progression deposits (fireclay, seed offset 190), each a BandedOre, Dynamic worlds only
          BiomeOre.cs          # one ore in a world-Y band of stone under columns of its own surface biomes only, a threshold for
                               #   each; HasOre, given the column's biome, equals Stamp
          BiomeOres.cs         # the ores of single lands, each a BiomeOre, Dynamic only: frostburn (seed offset 194) and nickel
                               #   (246) under the taiga and, richer, the frozen wasteland, graphite (247) under the scorchlands
          TinGenerator.cs      # cassiterite ore veins: commoner than malachite, in the TinMinY..TinMaxY world-Y band, a BandedOre (seed offset 144)
          VulcaniteGenerator.cs # vulcanite ore veins over basalt only (the barrier band, the Magma Caverns), denser by the lava
                                #   (LavaProximity lowers the OreNoiseLattice threshold; seed offset 186)
        HematiteGenerator.cs # hematite (iron) ore veins: deep stone only, at or below HematiteMaxY (the lava
                               #   band), rarer than malachite, on the OreNoiseLattice field of its own noise
          HotSpringGenerator.cs # hot springs on cold dry land: the cached BowlPool site per cell, Meets/IsSite/IsPond, the sulfur floor
          IOreLatticeRule.cs   # an OreNoiseLattice stamp's host test and replacement block (a struct generic argument)
          LavaGenerator.cs     # deep lava pockets: cave floors at/below LavaMaxY pond over inside patch mask + pool roll
          MalachiteGenerator.cs # malachite ore veins: sparse large blobs where the OreNoiseLattice field of a
                                #   low-frequency 3D OpenSimplex2 noise exceeds its threshold
          OreNoiseLattice.cs   # the shared world-aligned ore and pocket noise lattice (OreNoiseStride): trilinear,
                               #   a cell whose corners are all under the threshold holds none, Stamp equals the
                               #   Exceeds point query bit for bit
          OreHostScan.cs       # one host scan of a chunk's stone and sandstone rows per lattice cell, shared by the
                               #   vein ores (PERF G14): each builds its mask from it, the cells it wrote are rescanned
          OreVeins.cs          # the overworld vein pass: malachite, coal, hematite, tin, LayeredOres, BiomeOres over one
                               #   OreHostScan, output equal to each deposit's own Stamp in order
          UndergroundPoolGenerator.cs # still cave pools on carved floors
      Trees/                   # the tree growth engine (see "Trees")
        DistantTrees.cs        # worldgen's tree canopies for that fill, stamped without growing a tree
        GrowthSignal.cs, TreeDirections.cs  # a pulse step, the six face dirs
        ITreeSpace.cs, VirtualTreeSpace.cs,
          WorldTreeSpace.cs, TreeCellReader.cs  # what a tree may grow
                                                #   into: worldgen heightmap view, live-world view, world reads
        CellSet.cs             # the cells a batch's trees occupy, as bits in 16³ bricks
        GrowthGround.cs        # the generated ground (or water) height under a growing tree, the last columns kept
        WoodState.cs, LeafState.cs  # the wood and leaf meanings of the per-block state byte
        TreeGraph.cs, TreeGrower.cs  # the node graph; Pulse / GrowToMaturity / GrowSteps / GrowFurther
        TreeSpecies.cs, TreeSpeciesCompiler.cs,
          TreeSpeciesRegistry.cs, TreeWorldgenRules.cs  # compiled species, its validation, the registry, worldgen rules
        TreeSupport.cs, TreeSupportResult.cs  # which wood stands: paths to an anchor (felling, crumbling)
        TreeFooting.cs                        # Dynamic placement gate: dry, uncarved ground under the trunk, no structure in reach
        TreeStump.cs                          # what a trunk cut above its root leaves: the root cell as the wood's stump (FellWood)
        TreeRoot.cs                           # a tree's root from any attached wood cell, up the stored parent directions
        TierPlan.cs            # one tree's tiers, arms and twigs, hashed once while a thread grows it
        TreeTiers.cs                          # growth.tiers compiled: the tiered logic's pure-hash tier, arm and twig rules
        Features/              # features[]: post-growth stages (roots, buttress, prop roots, root flares) and their registry
          RootsFeature.cs, ButtressFeature.cs  # roots down into carved air; buttress fins
          SprawlingRootsFeature.cs  # a duskfig's thick roots wandering over the ground
          PropRootsFeature.cs  # a mangrove's arching prop roots, kept only where they land on ground
          RootFlaresFeature.cs # a spruce's root-thick flares standing on the ground beside a thick root
          ITreeFeature.cs, TreeFeatureRegistry.cs,
            TreeFeatureSpec.cs # features[]: post-growth stages
        Logics/                # growth.logic direction choosers and their registry
          OakGrowthLogic.cs, ConiferGrowthLogic.cs,
            CactusGrowthLogic.cs, BaobabGrowthLogic.cs,
            UmbrellaGrowthLogic.cs, PalmGrowthLogic.cs, PalmLean.cs (upright or bowed),
            TieredGrowthLogic.cs  # oak, conifer, cactus (pitchfork arms), baobab,
                                 #   umbrella (bare limbs), palm (one leaning trunk),
                                 #   tiered (the spruce's straight trunk with uneven tiers of short level arms) logics
          GnarledGrowthLogic.cs, GnarledTreePlan.cs  # the duskfig: a skeleton planned whole (bowed trunk, level limbs, boughs)
                                 #   and grown in its order
          SpindleGrowthLogic.cs  # the ironbark: a tall bare trunk with a step or two aside, a small crown at the very top
          IGrowthLogic.cs, GrowthLogicRegistry.cs  # growth.logic: the direction chooser + its table
        Shape/                 # rasterizing a graph: cells, leaf clusters, trunk shapes and rims
          LeafCluster.cs, LeafClusterShape.cs  # leaves around live tips and their hydration
          ShellOffset.cs, TrunkShape.cs, TrunkRim.cs  # wide-trunk shells: offsets, footprint, rim style
          TreeRasterizer.cs, TreeCell.cs  # graph -> wood/shell/leaf cells with their state bytes
  assets/shaders/, assets/textures/   # GLSL shaders; block tiles (loaded into a TEXTURE_2D_ARRAY,
                                      #   one slice per file, at startup), item sprites, crosshair
  assets/textures/blocks/<group>/     # block tiles, sorted into group folders like data/blocks, one TEXTURE_2D_ARRAY slice per file in sorted name order
  assets/textures/blocks_material/    # index-parallel normal/metallic tiles (the material atlas); only the ores
  assets/textures/blocks_emissive/    # index-parallel emissive masks (red = glows) of the glowing tiles; no file glows whole
  assets/textures/items_emissive/     # emissive masks of glowing item sprites, by sprite file name; no file glows whole
  assets/textures/entities_emissive/  # emissive masks of glowing entity skins, by model file name; required
  assets/textures/items/<group>/      # item sprites, sorted into group folders like data/items
  assets/textures/environment/        # sun, moon and the break-progress frames
  assets/textures/particles/          # bubble, footprint and the sprite particles' strips (generate-particle-sprites.py)
  assets/textures/ui/                 # HUD icons (hearts); crosshair.png sits in textures/ itself
  assets/textures/ui/map/             # the map's pin arrow (tinted per kind), waystone, battle tower and tamed animal icons
  assets/textures/arcana/aspects/     # the 27 aspect icons of the new magic system, 32x32 (see "Arcana art")
  assets/textures/arcana/orb_fill.png # 5 gray fill levels of a partly filled orb, 32x32 frames (see "Arcana art")
  assets/textures/arcana/fx/          # spell effect strips (body loops, impacts, gas and its top, scan, tip glow) with a JSON each
  assets/fonts/                       # TTF for the UI text
  assets/sfx/                         # mined-block hit groups (<group>.wav / <group>_N.wav, see `sfx`), item pickups and
                                      #   the spell sounds (spell_cast, spell_impact; spell_fizzle is the buzz of a live wire; played by code, never a block),
                                      #   the air jump's poof, and the place_/break_ material groups, mob, player, item-use,
                                      #   station, door, explosion, splash and ui groups rendered from tools/sfx-patches
  assets/sfx/ambience/                # the day (birdsong) and night (cricket) ambience clips, in day/ and night/, and the rain loop
  assets/sfx/music/                   # the bosses' looping tracks (<track>.mp3) and their loops' lengths (tracks.json), from tools/sfx-patches
  assets/data/blocks/<group>/<name>.json  # one file per block, sorted into groups (garden, machines, plants, storage...);
                                      #   the file name alone is its string id
  assets/data/items/<group>/<name>.json  # groups: tools, weapons, armor, metals, food...: vine, branch, flint, bucket, water_bucket, lava_bucket
  assets/data/loot/<name>.json        # stone, wood, leaves, pebble
  assets/data/tags/<tag>.json         # tool tags (axe, pickaxe) a block's `tools` requirement names
  assets/data/entities/<name>.json    # slime, goblin: display name, hp, loot table, optional model
  assets/data/trees/<species>.json    # tree species (oak, spruce, cactus, baobab, stone_pine): wood and
                                      #   leaves, growth, thickness, leaf cluster, features, worldgen
  assets/data/molten/<name>.json      # molten materials (bronze, copper, glass, tin): tile + tint the liquid is drawn with
  assets/data/recipes/<out>.json      # crafting recipes: result, count, ingredients
  assets/data/recipes/cook/<in>.json  # campfire recipes: input -> result after cookSeconds
  assets/data/recipes/crush/<in>.json # quern recipes: input -> crushed result (plus optional byproducts)
  assets/data/recipes/spin/<in>.json  # spinning wheel recipes: inputCount of the input -> yarn after turns
  assets/data/recipes/weave/<in>.json # loom recipes, the same schema: yarn -> fabric
  assets/data/recipes/melt/<in>.json  # what a block or item melts into, and how many ml
  assets/data/recipes/cast/<out>.json # (fired mold + material) -> result, amount and cooling time
  assets/data/recipes/alloy/<name>.json # an alloy: result + parts (material, ml); a full set -> the summed ml of the result
  assets/data/recipes/forge/<out>.json # an anvil recipe: input + inputCount stacked on the anvil -> result + count
  assets/data/recipes/scrape/<out>.json # a fleshing beam recipe (the same schema): a raw hide -> a scraped hide
  assets/data/recipes/dry/<name>.json  # what drying racks dry: input or tag -> result after seconds, its weight and catalyst
  assets/data/recipes/cut/<out>.json   # a leather table recipe (the same schema): leather -> a piece of the leather set
  assets/data/particles/<name>.json   # sprite particles: blend, life, motion and fades of the strip of that name
  assets/data/effects/<name>.json     # status effects (burning, frostburn): duration, damage over time, speed
                                      #   factors, block actions, tint, particle, HUD icon, death phrase
  assets/models/block/<name>.json     # Minecraft Java block models, incl. the built-in parents
                                      #   cube, cube_all, cube_column, cube_bottom_top
  assets/models/entity/<name>.bbmodel # Blockbench entity projects (slime, goblin with its four
                                      #   clips) + <name>.png skins
  assets/models/item/<name>.bbmodel   # 3D items (an item's `heldModel`), skin embedded: javelin, arrow (a sprite in the hand, `spriteInHand`),
                                      #   wooden_staff and crystal_staff (each with a `tip` locator);
                                      #   and the flight-only models (an item's `throwModel`): ember_shard, bone
  assets/models/player/               # the player rig (player.bbmodel) and its skin (tools/generate-player-body.py)
  visual-examples/                    # the VOXEL_SCRIPT scenario JSONs (see `VOXEL_SCRIPT`)
```

`WorldGen/Caves/CaveEchoVolumes.cs`: deterministic sites that extend Frozen/Taiga and Desert echo materials through solid rock; shared point/map containment and echo policy.

`WorldGen/Caves/DesertCaves.cs`: bounded desert rooms with broad scale/aspect/depth variation and coherent inward/outward wall detail, composed with elongated noise tunnels.

`WorldGen/Caves/DesertSinkholes.cs`: the desert's banded sinkholes (Dynamic only): hashed sites per cell, the one per-cell `CellAt` rule (shaft, flared rim, strata shell, malachite stain, cavern, rubble, tunnels), the chunk stamp, the heightmap lowering `TerrainGenerator.Compute` ends with, and the tree-clearance query.

`WorldGen/Caves/JungleShafts.cs`: the jungle's leaf-covered shafts (Dynamic only): hashed sites per cell, the one per-cell `CellAt` rule (air, persistent leaf cap, hanging vines), the chunk stamp and the trunk-clearance query trees use.

`WorldGen/Features/Underground/CaveFluidSources.cs`: shared, spaced 3D source-group candidates for cave water and lava.

`WorldGen/Features/Underground/CaveLavaLakes.cs`: seed-owned bounded floods of natural cave depressions, flat contained source surfaces, depth-dependent size budgets, cross-chunk plans and local writes; profile-dependent plans reset at seed/profile Apply and quiesced final EndWorld.

`WorldGen/Features/Underground/CaveTerrainProbe.cs`: private pure completed-terrain queries without lakes/cave life, sharing production generation with independent scratch/maps and no generation-statistics side effects.
