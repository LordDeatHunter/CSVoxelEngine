# Layout, part 4: other projects, tests, tools

File tree (part 4 of 4): DevStudio, the dedicated server, the wiki exporter, the test project, `USER_TODO.md` and `tools/`.

```
.github/workflows/                    # CI: wiki.yml builds and deploys the wiki; release.yml publishes win/linux zips of the game
                                      #   and server to a GitHub Release when a pushed commit message has [release] (dev-tools.md, "Releases")
OpenGLTest.DevStudio/                 # the preview and authoring tool (ITEMS, ENTITIES, TREES, MACHINES, STATUES and QUESTS sections)
  VoxelEngine.DevStudio.csproj        # the project file (references the game project)
  GlobalUsings.cs                     # VoxelEngine.Core and the Shader alias
  AnimationClock.cs                   # the playback controls of DevStudio's timeline
  StudioTab.cs                        # the sections DevStudio's left panel opens
  DebugSceneRenderer.cs               # a minimal standalone renderer for DevStudio: content registry, block atlas
  EntityPreviewState.cs               # GL-free state of the ENTITIES tab
  TreeMeshes.cs                       # the TREES section's chunk-mesher meshes, rebuilt when its state's version moves
  StatuePreviewState.cs               # GL-free state of the STATUES tab: the garden statue's sign, head, arms, tremor and gift
  DevStudioProgram.cs                 # standalone DevStudio entry point: the window, its input and what each section renders
  StudioSections.cs                   # GL-free: every section's state, timeline, searched list and selection, and which is open
  StudioLaunch.cs                     # the DEV_STUDIO_* variables that set the studio up for a scripted capture
  StudioCamera.cs                     # GL-free: the orbit, pan, zoom and first-person look, and the dragged model's offset
  DevStudioUi.cs                      # immediate-mode UI for DevStudio in the game's look: the section's right panel and
                                      #   the animation dock (mode chips over the timeline)
  Machines/                           # the MACHINES section
    MachineSection.cs, MachineGroup.cs # its two tabs (MACHINES, MULTIBLOCKS) on one timeline, and the name lookup
    MachinePreviewState.cs            # GL-free state of one tab: a machine's parts, a hearth's embers or an arcana work
    ArcanaWorkPreview.cs              # GL-free: the gas an alembic holds (run, stir, idle) and the orb a table fills
    EmberBed.cs                       # one bed of embers in a lit multiblock
    MachineSceneRenderer.cs           # draws the shown block: housing, moving parts, embers, gas and orb
  Widgets/                            # the widgets the sections share
    SectionPanel.cs                   # the left panel: the section drop-down, the search, the machine tabs and the list
    SearchField.cs, SearchList.cs     # the search field, and a list filtered by the one matching rule (GL-free)
    StudioGrid.cs                     # a list's scrolled slots: icon squares or rows
    GridEntry.cs                      # one item or block of the ITEMS grid, and all of them in its order
    StudioTooltip.cs                  # the hovered icon's tooltip: the game's ItemTooltip, or a plain name
    EntityPortraits.cs                # the entities' icons rendered once and kept as textures
  StudioWidgets.cs                    # the draw primitives every DevStudio page shares: buttons, chips, slots, sliders
                                      #   and text that shrinks, cuts or wraps by the game's overflow rule
  DebugButton.cs, DebugSlider.cs      # what a DevStudioUi button does, and one editable number (a labeled track)
  ItemDisplayEditor.cs                # editable copy of the selected item's display block plus the preview-only renderer tweaks
  ItemJsonDisplayWriter.cs            # writes an item's display block back into its JSON file
  PlayerPreviewState.cs               # GL-free state behind DevStudio's player animations (the ITEMS tab)
  IconEntry.cs, IconKind.cs           # one entry of the QUESTS tab's icon grid (item, block or entity) and its quest name
  QuestIconPicker.cs                  # GL-free icon grid filter: every item, block and entity, the search query and kind toggles
  QuestEditHistory.cs                 # the quest editor's undo and redo stacks: records a step when the quests' text changes,
                                      #   one gesture (a typed field, a drag) as one step, a new edit clears redo
  QuestEditSnapshot.cs                # one history step: every graph copied, each quest's on-disk id, the selection and open page
  QuestEditorCanvas.cs                # the QUESTS tab's canvas: the open page (QuestBookRenderer.DrawGraph), a camera per page, drags, links
  QuestPagePanel.cs                   # the canvas's page list with its MOVE and GATE buttons
  QuestPlacement.cs                   # GL-free: where quests stand, moving them between pages, gateways and their free spots
  QuestPreview.cs                     # the lenient book the editor draws from quests that need not compile
  QuestRequirementFields.cs           # a requirement's types, which target each takes, reading and setting it
  QuestSelectionList.cs               # the right panel's list of several selected quests
  QuestEditorPage.cs                  # the QUESTS tab: the canvas (QuestEditorCanvas), top bar,
                                      #   quest fields and requirement rows, and their mouse and keyboard handling
  QuestEditorState.cs                 # GL-free quest editing rules: add, delete, move, link (cycle-safe), rename,
                                      #   fields, requirements, the lenient preview book, compile errors, dirty
                                      #   tracking, save and revert (all, or one quest)
  EditorDocument.cs                   # one content file being edited (generic): the definition, the copy and id its
                                      #   file holds, deleted and dirty; the save, revert and undo rules use it
  QuestLabelDocument.cs               # one quest book label file being edited (labels/<name>.json)
  QuestDocument.cs                    # one quest file being edited: the quest, the copy and id its file holds, and
                                      #   whether it was deleted (the file goes on the next save)
  QuestWriter.cs                      # writes a quest file back in the shipped files' hand-written JSON layout
  SliceTrailSampler.cs                # the delegate that poses the previewed blade for PlayerPreviewState's slice trail
  TreePreviewState.cs                 # GL-free state of the TREES tab: species, seed, step, per-step
                                      #   snapshots, ground plane and framing bounds
OpenGLTest.Server/                    # the dedicated CLI server (see "Multiple players and chat"); the server
                                      #   core it runs is in the game's Networking/ServerSide/
  VoxelEngine.Server.csproj           # the project file (references the game project)
  GlobalUsings.cs                     # VoxelEngine.Core and VoxelEngine.Config
  ServerProgram.cs                    # content load, world/port prompts, ServerLaunch, the tick loop and the signals
  ServerConsole.cs                    # the lines typed in the terminal: read on a thread, run as commands by the loop
OpenGLTest.WikiExport/                # headless exporter for the wiki (wiki/): grows every tree species step by step
                                      #   over flat ground (DevStudio's TREES setup) and writes per-step cell
                                      #   diffs; CI runs it before the wiki build (`dotnet run --project
                                      #   OpenGLTest.WikiExport -- <treesDir> [<sheetsDir>]`); also writes the lava
                                      #   spritesheet in the colors the game shows
  Program.cs                          # content load, then TreeExporter.WriteAll, SheetExporter.WriteAll, BucketSpriteExporter.WriteAll and
                                      #   MadeTileExporter.WriteAll
  BucketSpriteExporter.cs             # every filled bucket's sprite with its liquid laid over it (the wiki's item pictures)
  MadeTileExporter.cs                 # the block tiles made at load: the painted icon tiles and each turf sheet's top
  SheetExporter.cs                    # a burning fluid's spritesheet through LavaGlow, opaque (the wiki's lava page)
  TreeExporter.cs                     # GrowSteps/CellsAt (the engine calls) and the per-species JSON writer: one step
                                      #   per pulse up to maturity
  TreeStepDiff.cs                     # the cells (wood, leaf or other: vines) to write and remove between
                                      #   two steps, and Apply (the replay)
OpenGLTest.Tests/                     # xUnit tests, headless (no window); a test sits beside the area
                                      #   of the code it tests (by the type under test), a probe beside
                                      #   the area it probes, a helper of several areas in Support/;
                                      #   namespaces mirror the test folders (VoxelEngine.Tests.<folder>)
  VoxelEngine.Tests.csproj            # the test project (references the game, the server and DevStudio)
  GlobalUsings.cs                     # VoxelEngine.Core, VoxelEngine.Chunks, VoxelEngine.Content and VoxelEngine.Tests.Support
  Support/                     # cross-area fixtures: CastingServer (a loopback server on a flat floor with mages, mobs
                               #   and what each client was sent), BurialChambers (a pyramid whose chamber lies on a flat floor),
                               #   PlayerListRecord (a NetMessage.PlayerList read as the loopback tests need it),
                               #   TestContent (the headless content load, and
                               #   SwapIn/RestoreReal for the registry-swap tests), SyntheticContentRoot (a
                               #   temp asset root with N extra stone copies, so ids pass 255), TestInventory (a pre-stocked Inventory),
                               #   DropListExtensions (a drop list read as the items in its piles), RecordingArcanaOutlet (what the arcana works drop),
                               #   TestProcessQos (opts the test process out of Windows' background throttling, which starved chunk generation),
                               #   MeshTestWorld, MobTestWorld, ShoreTestWorld (a land half by a water half), FlatWorldSource, FlatMap (5x5 flat chunk columns for a fight), LodTestRegions (recorded far-LOD columns), StampedTree,
                               #   WideTreeSpecies, TreeWorldgenFixture, StubTarget, PharaohHall (a burial hall with a risen pharaoh), StillMob, TestGardens (real and made-up Lost Gardens), TestWheels (a whole water wheel, its rim dry or flooded), SkyZoneFinder (sky zones under the seed),
                               #   the stand-and-trade combat model: Kit (a worn kit and weapon), Foe (a mob's health, hit
                               #   and pace) and CombatModel (hits to die, blows to kill, the edge between them),
                               #   GeneratedCells (generated chunks on demand for the waterfall tests' cell reads),
                               #   ChunkColumnRings (chunk columns nearest ring first, for the worldgen site searches),
                               #   SyntheticGear (gear items with made-up abilities and modifiers), TowerSiteFixture
                               #   (synthetic tower sites of any radius, floor count and turn), CaveTestWorld,
                               #   CubeCells (a cube multiblock's cells, worked out apart from its pattern),
                               #   CoplanarFaces (the faces of posed parts that would z-fight),
                               #   UiFonts (the two UI fonts baked headlessly, for label-fit tests)
                               #   (a carved, evenly lit cave for the cave spawn searches), StorageCells (cells with
                               #   N distinct ids and the smallest-storage rule, for the save and net codec tests),
                               #   RecordingCommandHost and RecordingCommandPlayer (a headless command world),
                               #   RawOreCost (an item's ore chunks and processing steps, walked back through the recipes),
                               #   ChestStates (a chest cell state as generation writes it, tier and seal),
                               #   ChunkUnloads (runs an unload, spread over frames, to its end)
                               #   and the six [CollectionDefinition]s (ContentRegistrySwapCollection
                               #   runs the tests that swap the registry, LeafStyleCollection and
                               #   GameSettingsCollection the ones that set the leaf style and the settings)
  Audio/                       # the sfx library, the ambience clips and scheduler, and the rain loop
  Commands/                    # the command trees: branch order, rights over a subtree, the answers, every game
                               #   command (CommandDispatcherTests), completion (CommandSuggestionTests) and the
                               #   linked /locate answer (LocateCommandTests)
  Chunks/                      # chunk storage, keys and map, the chunk manager and its mesh scheduling, the
                               #   column cache, fluid surfaces, lava vents, EntityLight; the replay probes
    MeshApplyRecoveryTests.cs  # interrupted applies preserve queued tails and return each owned buffer once
    Meshing/                   # greedy and per-voxel meshing, smooth light, the light volume,
                               #   opaque-roof edit and restore lighting, plant sway, face clusters (crystals, ore rocks), cell batches, the shadow caster range;
                               #   the mesh-cost probe (with the caster range's index share);
                               #   controlled registered glow-moss block-light propagation through a sealed water channel
    Sources/                   # the generated and imported world sources
    Streaming/                 # the generation workers, the scan frontier, the streaming foci
  Content/                     # the registry and its baked tables (a spent fluid bucket's empty bucket: CraftRemainderTests): blocks, models, shapes (panes,
                               #   tree wood, multiblocks), the Lost Garden's blocks as a player's (GardenBlockContentTests), loot, recipes, kiln and molds, spell parts and
                               #   recipes, status effects and the status block flags, the tower lock blocks, the
                               #   pacing relations (PacingTests: digging per kit, chain steps, boss margins; ZoneLadderTests: each
                               #   zone's mobs against its kit, the kit below and two below; ProgressionReachabilityTests:
                               #   every recipe, drop and furnace part walked from an empty pack by zone, and every machine built
                               #   from a metal plate; HotMetalTests: every forge input has a hot form; ChainArmorTests:
                               #   armor from chain with a second input, each set's blows), the volcano
                               #   map's underground-only chests (VolcanoMapLootTests), the pyramid map's drop outside pyramids only
                               #   (PyramidMapLootTests), the forest ent's drops being an oak's (ForestEntLootTests) (flat); Models/ holds the held models' tips, glow masks and a
                               #   blossom's petals (HeldPetalTests);
                               #   Blocks/ holds the per-id tables and WideIdRegistryTests (a registry past
                               #   the byte range, meshed, saved and streamed)
                               #   ColumnCacheGenerationTests compares material-query gating with the legacy column fill
    Arcana/                    # the arcana loader's refusals, the sources (every thing carries, every aspect learnable,
                               #   no recipe loop gains), ArcanaCoverageReport (the coverage helper the report prints)
  Core/                        # the Core utilities and the src-root types (World lifecycle, WorldSeed, WorldLoadGate);
                               #   OpenSimplex2BatchTests: the AVX2 noise twin equals the scalar noise bit for bit;
                               #   pending saved-entity admission and teardown (WorldLifecycleTests.NullEntityAdmission)
  Effects/                     # mirrors src/Effects: one folder per sub-domain of shader twins
    Tower/                     # the trembling tower: when it begins, grows and stops, dust off its own stone (TowerTremorTests)
    Fire/                      # BlockFireGeometryTests: char on every face, flames on sides and top only, sized by the face,
                               #   the spark on its face, the box for an undrawn block, the ember budget
    Flora/                     # plants leaning away from bodies: the lean and which vertices take it (FloraPushTests), who
                               #   counts, the nearest and the easing (FloraPushFieldTests)
    Climate/                   # the biome tint field and its chunk, LOD, pop and texture consumers
    Lighting/                  # the campfire flicker and the block-light tint code
    Post/                      # bloom, biome grade, contact AO, eye adaptation, godrays, sun dazzle, lens flare, underwater wobble
    Sky/                       # aurora, silver lining, moon, moonlight, sky palette, stars, glare, wind, the cave
                               #   biome atmosphere (CaveClimateTests)
    Surfaces/                  # emissive, forcefield (at rest and struck), glass, grass, ice, lava, leaf and ore twins, the snow sparkle shader term
    Water/                     # deep-water fog, the waterline fresnel, sun glitter, the shore foam shader term
  Electricity/                 # ElectricityTests: a wire paid and dropped once, reach and blocks, a battery's charge through
                               #   break, pack and placing, the save, the dynamo and motor loop running down
  Entities/                    # the Mob base and the shared mob rules (caps, targets, notice, interest, fall,
                               #   lava, ledge, loot, body separation, only hostiles as champions), clips and the animator, drops, projectiles,
                               #   damage numbers
    GardenMobs/                # the Lost Garden mobs: a bloom's faces, shutting and rooting, hiding, the packed pose and the save,
                               #   the boar's charge, dodge, stun and harrying, the spore's height band and bolt
    Goblins/                   # goblin AI, aim and stones, flee, dodge, pack alert,
                               #   torches, cave spawns, the chieftain, the content contract (mirrors src/Entities/Goblins)
    Dummies/                   # the training dummy: DamageMeterTests (the bout rule), TrainingDummyTests (never dies, moves or
                               #   despawns, its save); the loopback is Networking/ServerSide/TrainingDummyServerTests
    HellMobs/                  # hell mob contracts, layer difficulty, brute blow, caster cast and bolt burn
    SkyMobs/                   # sky mob contracts, zone difficulty, the flyer's hover, the golem's shockwave and
                               #   ledge caution, the galeraptor's duel rules (GaleraptorDuelTests)
    CaveMobs/                  # cave mob contracts, the depth tier and its scaling, the shard band, each attack's event
    Crawlers/                  # the leg contract and solver, climbing a cliff, rounding a ledge, the knock off a wall,
                               #   footholds, the wire stance, the cave spawn share, the venom bite, the slowing web;
                               #   the scorpion's sting, pinch, venom spit and desert-only spawns; a stuck crawler's
                               #   leap and path, every path step a crawler move, the leap's arc (CrawlerNavigationTests)
    Ents/                      # the forest ent headless (EntFightRig): asleep until struck, announced blows, near and far attacks,
                               #   its shieldable arm, rage, leash and the way back to a tree: EntFightTests; the oak it passes
                               #   for, its bare trunk, its room, its mesh parts and its tint: EntOakTests
    GardenMobs/                # the garden bosses headless (GardenFightRig): hearts and petals, damage by side, a charge into a
                               #   pillar, the marks' warnings and what they cover, called mobs, the sweep's arms, a dead heart's
                               #   rocks, wake, reset, defeat
    PyramidMobs/               # the mummy's rise, lunge, fire weakness, day leave and sinking; the pharaoh's seat, rise,
                               #   scaling and boss bar; that no place in his hall is a shelter, his rage can be lived through and nothing of
                               #   his fight is left behind (PharaohRulesTests)
    TowerMobs/                 # the skeleton's contract, bow band and line of sight, melee, undead, the ambient rattle's timer and range gate; the
                               #   Skeleton King's contract, leash, shockwave and volley fan, its brain's phases and choices
    Sandworms/                 # the sandworm's chain, brain and pose, its melee through the real punch path, that it never idles
                               #   (SandwormNeverIdlesTests), that a swing lands where it is aimed (SandwormSwingTests), its later moves
                               #   (SandwormSetPiecesTests), its living body and its death (SandwormShowTests)
    Taming/                    # TamingTests (food, saddles, seats, staying, parking, the bond), CompanionTests (the pet mouse: undying,
                               #   fetching and what it leaves, staying, catching up, a wild one's bait)
    Wildlife/                  # the animals of the wild, a file per kind or group; LivestockTests: the food lure, a wronged grazer or buffalo
    Hazards/                   # what stands fire, what water hurts, the way round harm (mirrors src/Entities/Hazards);
                               #   HazardSteeringCostProbe prints what that costs
    Slimes/                    # slime sizes, hops, knockback, split and merge (mirrors src/Entities/Slimes)
  Farming/                     # FarmingTests: tilling needs an open top, seeds only on farmland, harvest by hand and by
                               #   scythe resets the stage and drops the yield, a crop pops with its farmland, cotton picking,
                               #   planted cotton growing, picked and growing back
  Graphics/                    # shader defines and the chunk-draw shader guard, cutout mips, tile materials; Vulkan/: every
                               #   shader file compiles for Vulkan, every GL call has its counterpart, uniform writes,
                               #   the pipelines remembered between runs
  Interaction/                 # raycast and targeting, mining and the right-tool rule (RightToolTests), a wide trunk's row (ChopRowTests), what a held
                               #   button works on with mobs about (MiningHoldTests), a cheese salted, ripened on its timer and cut (CheeseTests, CheeseServerTests over the wire), whom a click goes to
                               #   (SwingAimTests; through the real click path, CrosshairClickTests), combat and the slice combo,
                               #   placement (a garden block's: GardenBlockPlacementTests), support, doors and stairs, multiblocks, the selection
                               #   outline, the bow's shot (BowShotTests), the stray on the move (AimSpreadTests), the slingshot's ammo, damage and fork hold (SlingshotTests), the cobweb and its blade and fall flags
                               #   (CobwebTests), the rope's climb, chain and flags (RopeTests), signs (SignTests), the potter's table
                               #   (PotteryWorldTests), a structure built around its found part (StationFittingWorldTests), a blade's on-hit
                               #   effects (OnHitEffectsTests), the two-cell sarcophagus (SarcophagusTests: placing, breaking across a chunk border,
                               #   the lock on either half, old worlds' loose halves joined); its own helper
                               #   SupportTestWorld
  DevStudio/                   # the OpenGLTest.DevStudio project: the timeline, the
                               #   preview states (the machines' and the arcana works' among them), the sections and their search, the display editor and its JSON writer, the quest editor
                               #   and the quest writer
  Items/                       # item uses (acorn, firestarter, heal, grow-tree,
                               #   timed use, a map's read: PlaceMapItemTests), the staff slot binding and the hierarchy;
                               #   its own helper StubItemUseWorld
  Juice/                       # game-feel rules: blast shake, damage direction and fringe,
                               #   hit-stop, the vignette, pops, FOV and tilt, droplets, tool shatter
  Lod/                         # (Cells/: the real-block cell rules, the store's disk round trip, the scanner, a re-read
                               #   chunk reporting only the levels it changed) the region
                               #   mesher (a placed wall reads as its block, waits for every column, culled faces, fluid
                               #   sheets, groups), the cover pass (nothing near the camera, one of chunk and levels per
                               #   chunk volume), the ladder of cell sizes (each a real band, none skipped), draw order, buffer pool, an incomplete region waiting for its last column;
                               #   LodMeshDensityProbe, a measurement harness printing real regions' vertex budget;
                               #   Distant/: the outermost ring's tiles, scanner, regions and where it may draw;
                               #   Cells/LodScanCostProbe, the scanner's ms per column and a hash of every recorded cell
  Magic/                       # (Arcana/StaffFavoriteTests: which spells a staff's favorite aspect favors, and that a cast goes by it;
                               #   Arcana/Casting/SpellFormsTests: the form and trait registries, the bodies' wire form;
                               #   FormRulesTests, TraitRulesTests: a rule per form and per trait on a CastingServer;
                               #   SpellChargeTests: the charge rule, its wire forms, every shape drawn; FieldFormsTests and FieldTraitsTests: the
                               #   field forms' and their traits' rules; SteeringTraitsTests: seek, phase and bounce change
                               #   every flying and ground form, and each lands where it ends; ElementWeaknessTests: fire glances off hell mobs, water
                               #   scalds a magmaborn; Self/SelfHeartRulesTests and SelfTraitRulesTests: each
                               #   heart's and trait's rule on yourself, and every heart with every orb cast on yourself)
                               #   the cast rules, pacing and held-staff lookup, a refused cast told once a hold
                               #   (CastRefusalNoticeTests), a self cast's wrap in first person (Sprites/SelfWrapsTests),
                               #   the spell effects (bolt flight,
                               #   (Book/: the Codex Arcana's scan rules, hold clock, page and sketch, look label, prompt,
                               #   cards and codecs, BookScanRulesTests)
                               #   impact rules, the element impacts on a server world), the stages (beam, aura,
                               #   burst, chain, payload, the hit budget, what a server announces), channeled spells, reagent costs,
                               #   the sparks, the cast
                               #   feedback and a client's preview bolt; Beams/ (flash, ribbon, flare), Tip/ (the staff
                               #   tip and its twin, the aim rule), Channels/ (the held channel, the staff look's wire
                               #   form, the followed beam of a client); its own helper StaffFixture
    Arcana/                    # the circle compile (turn and mirror invariance, cancel and fuse, never throws, cost
                               #   order), the study, the bind and orb rules, the arcana saves
  Map/                         # the map's layer rule and switch hold, the column scan (plants seen through, fluid depth, unexplored,
                               #   cave rock, relief), the tracker (rescans on a remesh, keeps an explored tile, drops a left cave
                               #   slice, the roof probe), the layer change (MapRevealTests: start, growth, a change midway, the cuts) and the pins
                               #   (attitude, a mob's heading, waypoints); FakeMapCells is their world
    Markers/                   # the compass's pick: the nearest of each kind, every player, hidden kinds, the panel's list
    Waypoints/                 # the waypoint book (a shared one taken once, the one death waypoint, the cap, restore) and the
                               #   bounds on a shared one
  Networking/                  # protocol and codecs (the chat line's link and waypoint: ChatMessageCodecTests), end-to-end chunk and
                               #   imported-world streaming
    Client/                    # client streaming, the mesh gate, the join gate (loopback), predictions and intent flow, the entity
                               #   mirror, remote players, worldgen isolation
    Hosting/                   # the shared server launch's refusals (locked, old format, port in use) leave nothing live or
                               #   locked, a hosted world serves its host over loopback and releases the world on Stop,
                               #   the LAN address pick (HostingTests); the hosted world's 60 Hz pacing (HostTickPacerTests)
    ServerSide/                # the server player and its status (the eye's cave biome: ServerPlayerCaveBiomeTests),
                               #   the frost mobs' attacks, missiles, cold and hits reaching a client (FrostLandsServerTests),
                               #   movement and intent rules, operators, the loopback GameServer and the server-mode World
                               #   (a client's volcano or pyramid map read, marked and spent on the server: MapServerTests;
                               #   a remote player feeding and stirring an alembic, mirrored with the orb table, and presses on its screen judged: ArcanaWorksServerTests;
                               #   everybody's look told before the first list naming them, broken ones refused: PlayerLookServerTests;
                               #   a client milking a cow others see run dry, a wild one answering, a pet mouse's catch: LivestockServerTests;
                               #   a sign's writing reaching the other clients, one from out of reach refused: SignServerTests;
                               #   a mill nobody touched seen turning by a client that joins: SkyHomeServerTests;
                               #   a gift in a garden statue's hands reaching the others and a late joiner: StatueServerTests;
                               #   clients solving a Lost Garden's flowers, channels and path, everybody told: GardenPuzzleServerTests;
                               #   a client's petrified key off its pedestal and into the waterfall: GardenWaterfallServerTests;
                               #   the Codex Arcana's scans judged for two clients, the study sent to its owner: BookScanServerTests;
                               #   the vine whip's strike, an open glider, the antler bow's volley and the living staff's price: GardenRewardServerTests;
                               #   a garden's key, gate and scene for those inside, near and skipping: GardenGateServerTests;
                               #   a tower's last scene for two viewers and a late joiner, its shots' clear view: TowerSceneServerTests;
                               #   what a player placed in a locked dungeon broken by another, its own blocks kept: PlacedSiteBlockServerTests;
                               #   a garden's boss raised for a client and its death conquering the garden for it: GardenBossServerTests;
                               #   a forest ent asleep, struck and slain as a client is told of it: ForestEntServerTests;
                               #   the fight for a burial chamber with several players: PharaohFightServerTests;
                               #   a remote player warming in a hot spring, its client streaming the same hot water: HotSpringServerTests;
                               #   a circle bound on the server, a refused bind, a held spray seen by a second client and
                               #   a first cast told to the caster alone: SpellCircleServerTests;
                               #   a self cast landing on the server, mirrored by the caster's client and seen by a
                               #   watcher, and a charge on yourself: SelfCastServerTests;
                               #   a client mirroring a smoldering charcoal pile and its end, and a stamp mill's mix: CharcoalServerTests;
                               #   a thrown, a ground and a held form seen by a second client and a charge the server
                               #   times: FormsALoopbackTests;
                               #   field forms hurting a mob and shown to a watcher in their shapes, a bubble, a starved
                               #   maw, a single repeat and a pulse's shattering: FieldFormsServerTests;
                               #   a body in the way of a placed block, a head stuck in a block and sand landing on a
                               #   player and a mob: EntityBlockServerTests;
                               #   Q over the open panel throwing a listed item: ListedThrowServerTests;
                               #   two players' hits adding up on one block, its damage kept, told and forgotten, a wide trunk's row, and an
                               #   empty server standing still: SharedBreakServerTests);
                               #   LodPagedEditLoopbackTests drives two framed LOD peers without a World or GL, a recorded
                               #   column change invalidating their transfers
  Particles/                   # every particle system and the dust, splash and pop emitters, the heal aura (HealAuraTests);
                               #   Sprites/: the sprite particles and a bow's shot by its draw
    Crumble/                   # a broken block's pieces: they fill it at first, stay out of the terrain, end in time and
                               #   under the cap (BlockCrumblesTests), in a small stone-floored area (CrumbleWorld)
    Collapse/                  # a defeated tower's collapse show: its rule, thrown blocks burst and never write a cell
                               #   (TowerCollapseEffectsTests)
    LavaStirs/                 # a lava stir's weight, the store that ages the ones left behind, the packing and the
                               #   array size both shader stages declare (LavaStirTests)
    Heave/                     # the king's slam heave: only exposed ground in the radius, the ripple, the settle, no write; a running mound
  Player/                      # the authored body's joints in every pose (PlayerBodyTests), camera, physics, water phases and
                               #   swimming, health and fall tracking, suffocation (SuffocationTests),
                               #   the player model, creative, sprint, stamina, the guard, the ledge climb and its hands, the glider and the
                               #   server's check of it (GlideTests), the saved-player restore,
                               #   the bow string's geometry (BowStringTests), pick grip and recovery (PickaxeMotionTests),
                               #   eating reach and once-per-bite crumbs (EatingPoseTests), the bandage wrap's rest-to-rest
                               #   motion, winding, strip growth, heal cue, unwind and re-press (WrapPoseTests)
    Scenes/                    # a scene's camera: ends by itself, changes the view only in the black (SceneCameraTests)
    Climate/                   # the climate: gauges, threshold, hits, slowdown, zones, the probe (hot water's warmth and its
                               #   afterglow), protection, the frost crystals' easing, melt and flash (FrostVignetteTests)
  Railway/                     # the track rules (TrackPlannerTests: straight and arc spans, arc length, every limit, bridged
                               #   gaps, joins without a gap or kink, switches, freed cells), the cart motion (CartMotionTests:
                               #   energy, no runaway, friction, frame-rate independence, switches and steering, track ends,
                               #   drives, unloaded chunks, the rider's push), a client's smooth mirror (CartMirrorTests), the save
                               #   (RailSavesTests), taking up one section of a span (TrackCutTests) and the blows it takes, by a
                               #   pickaxe only (TrackMiningTests); the loopback
                               #   RailServerTests (laying, two riders, a shared chest cart) sit in Networking/ServerSide/
  Quests/                      # the quest log's unlock, progress, obtain-on-gain and save rules; the toast queue; the spell
                               #   circles' learn, bind, discover and selfcast requirements and the shipped path to a first cast (QuestCircleTests)
  Rendering/                   # render-pass gates: GPU timing, reflection reuse, shadow cascades, the texture-unit cache,
                               #   the Hi-Z occlusion twins (HizOcclusionTests), the Auto render scale (AutoRenderScaleTests)
    Atmosphere/                # cloud copies, cover, interior and shadow
    Geometry/                  # the geometry allocator and the LOD pool; every block meshes to quads in order (QuadIndicesTests); the mesh list pool's threading and cap (MeshBufferPoolTests); the geometry-layout probe; the block pop is its cell's chunk mesh
    Actors/                    # an alembic's drawn gas easing: snap on first sight, frame-rate independent, linear blend (GasLayerEaseTests)
    Overlays/                  # healthbars, text batching, the HUD text cache; Climate/: the frost layout's clear center, reach and growth (FrostLayoutTests)
    ScreenSpace/               # the half-res target
  Saves/                       # codecs and stores of world, chunk, player, entity
                               #   and server saves, names, seed parsing, world sources; the explored map's save
                               #   (MapSaveTests: round trip, damaged file, cave never saved, a world hands it to the next), the waypoints'
                               #   files (WaypointKeeperTests: per world, per server),
                               #   entity numeric-field admission (EntitySaveNumericAdmissionTests)
  Settings/                    # the recommended-preset rule (never higher on a weaker machine, the integrated cap,
                               #   software and unknown hardware, the GPU kind from real strings) and the presets
                               #   (apply every option, Custom after an edit, first start vs a saved file, Reset), the
                               #   VOXEL_GRAPHICS override's token order and rejects (GraphicsOverrideTests), the renderer a start picks
  Simulation/                  # the main-thread simulations: fluids (hot water: HotWaterTests; oil beside water and lava: OilFluidTests; water through a water wheel's cells: FloodedWheelTests), falling blocks and what they land on (FallingBlockStrikeTests), leaf decay, tree growth
                               #   and felling, saplings, the stations, drops, the mob managers and spawning; the random
                               #   tick (RandomTickTests: grass spread and die-back, vine growth and its cap, the clock;
                               #   MudTests: dirt soaking to mud on its tick; FarmlandTickTests: moisture reach, crops grow
                               #   only on wet farmland, dry or covered farmland reverts, picked cotton regrows)
                               #   rubber tapping (TapManagerTests: holes only on mature trunk wood, draining conserves ml,
                               #   full or foreign vessels refuse, refill never overfills, felling forgets the hole, the cast)
                               #   milking (MilkingManagerTests: conserves ml, ends and holds, refills, the save)
    Charcoal/                  # the charcoal pile (CharcoalPileTests: lit only covered but for one gap, whole logs only, the
                               #   size limit, smoldered through to charred logs, opened to burn and ash, the save, frozen unloaded)
    Fire/                      # block fires: FireRulesTests (reach, spread and douse chances, tame fires), BlockFireTests (the
                               #   burning set on a bare chunk: strike, spark, spread, vigor, caps, water, TNT, a standing trunk,
                               #   mirror, snapshot, save), BlockFireWorldTests (ash, a chest's content, a felled trunk, rain);
                               #   beside them Content/BurnRulesTests (no wooden block forgotten, the `flammable` forms),
                               #   Networking/BlockFireCodecTests and ServerSide/BlockFireServerTests (the loopback: a client
                               #   sees a fire start, spread and end, a joiner is sent it, a burnt chest, a burning player),
                               #   with Support/StubFireHost recording what a fire asks of the world
    Camps/                     # goblin camps: the fire first, torch-bearing goblins round it, one a dark night
    Dungeons/                  # a dungeon's sleepers (DungeonSleepersTests: laid down near a player only, woken by a
                               #   player close but not sneaking, the ambush and pack alarm, the chest alarm, a killed
                               #   one's bed spent while a despawned one's lays another, every bed's kind can lie down;
                               #   DungeonDiscoveryTests: marked once near a mapped kind, never an unmapped one, the marks
                               #   through the save and the snapshot; Readouts/DungeonReadersTests: what the HUD strip is told
                               #   of each dungeon, no hidden mummy, silent in a place that is done)
    Caves/                     # the cave spawn filter and rules, the cave mob manager (spawns by biome, tier, caps, attacks), the desert's
                               #   mummies by night against its scorpions by day (DesertSurfaceSpawnTests)
    SpawnBoosts/               # the spawn boosts: the rows and the clock (SpawnBoostClockTests: only in place, per player,
                               #   none for the immune, headroom), the wildlife's on a shore (ShoreBoostTests: the place
                               #   judge, crab beach, own headroom past a full budget, the hard cap, lake and sea fish)
    Ents/                      # the forest ents' sites: one tree asleep near a player, set aside, a slain one gone for good
    Dens/                      # the living den: hatching, trampled and nearby sac bursts, the broodmother's rise,
                               #   cooldown and its save, the den's spider spawns, the webshot bow's temporary webs
    Arcana/                    # the arcana works: the glass's layers, its stir (fuse, cancel, torn: GasColumnTests), an alembic
                               #   placed for real smelting only while steamed, its pause when full, the save (ArcanaWorksWorldTests); the orb table: one
                               #   press one orb, run dry and gone on with, into a pipe or popped out, nothing made or lost
                               #   (OrbTableWorldTests); ArcanaWorksRig (both standing in a live world)
    Drying/                    # the drying rack: pegs, each on its own clock, the roof's pause, drops, save, wire
    Leatherwork/               # the tanning vat: water, bark and batch rules, the pause, the finish, collect, sweep, save, wire
    WorkStations/              # the work station on the anvil and the fleshing beam: stack, offer, pick or auto-pick, hits,
                               #   a result waiting for its collect item, sweep, save, wire; the pool station (PoolStationTests)
    Chests/                    # chests, tower chests, the underground ruin chests' cave biome tables (CaveChestTests) and
                               #   the lid: open while viewed, the wobble, the model's facing, no chunk quads (ChestLidTests),
                               #   the magnifying glass's gold and dimmed chests (ChestFilterTests)
    Garden/                    # what wakes a hidden garden mob and what does not, the pack's call, the garrison's cap
    Scenes/                    # who a scene takes and when each is given back (SceneStageTests)
    Pyramids/                  # the pyramid manager: lock and conquest, saves, traps hurting mobs, sarcophagi waking,
                               #   natural spawns refused inside (PyramidManagerTests); the fight for the burial chamber and its
                               #   scene's clear views (PharaohFightTests, PharaohSceneShotsTests)
    Garden/                    # GardenManagerTests: the lock and the placing rule in a real world too, the save, a client's copy,
                               #   discovery; GardenNatureTests: no animal placed or drifting in; GardenStatuesTests: giving, sealing, turning,
                               #   one rubble a statue once, the save and the wire; StatuePoseTests: the wrists turn thumbs outward,
                               #   mirrored, the palms under a gift; Puzzles/: LivePuzzleTests (right and wrong
                               #   answers, state round trips), GardenPuzzlesTests (finished rooms, save, wire, conquest, a
                               #   client's water beside its server's), ChannelFlowTests (the channels' water on its way);
                               #   Restoration/PetrifiedRestorerTests: each thing back to what it was, one at a time, still water;
                               #   GardenProgressTests: any order of rooms and keys; GardenPlayTests: key gates, fights, scenes,
                               #   the save, the scene's camera; GardenLifeTests: who is posted in which room, a hall's boss raised,
                               #   let go and beaten
    Tower/                     # the skeleton manager: forced spawn and the hard cap, no natural spawn, rake, arrows,
                               #   despawn reports; the floor locks (TowerRulesTests, SkeletonPileManagerTests,
                               #   TowerBlockWriterTests, TowerManagerTests, TowerManagerSaveTests: stations.json); the
                               #   altar and the king (TowerAltarTests, TowerAltarWorldTests, SkeletonKingManagerTests);
                               #   the end of the forcefield before the collapse (TowerDomeFallTests);
                               #   the collapse (TowerCollapseTests) and its cost probe (TowerCollapseCostProbe)
    Maps/                      # the tower, volcano, pyramid and lost garden maps' marks (PlaceMarkingTests: the next place out, conquered towers
                               #   skipped and forgotten, a read in a world spends on success, refused and kept, the save)
    Waystones/                 # waystone names, the registry's discovery, rename, lost and save rules; the teleport rule,
                               #   the arrival search, the realm tag and a trip in a headless world
  Status/                      # the status effect set, the Apply API, the speed factors and the block rule and writer
  UI/                          # the canvas, settings, scroll lists, text wrap, the rarity style table and the
                               #   rarity chrome twin (RarityStyleTests, RarityChromeTests)
    AmountMenu/                # the "how many?" popup's count clamps, typing and slider, and its place on the canvas (AmountMenuViewTests)
    Riding/                    # the mount's HUD card stays on screen, in the hotbar's band and clear of every slot (MountCardLayoutTests)
    Dungeons/                  # the dungeon strip: pieces cracking in turn, its layout clear of the other HUD at every scale
    Hud/                       # chat (its log layout and link hit-test: ChatLogLayoutTests), clock, compass, hit marker,
                               #   hotbar feedback, toasts, tooltips, the look label, screenshot paths, the liquid bars (LiquidBarTests)
    InventoryPanel/            # the inventory and its save shape, the [E] panel layout, crafting cards, the creative catalog, a tool a recipe wears (WornToolCraftTests), search
                               #   and its scope, the tab counts, the right-click equip
    Menus/                     # main and pause menus, the loading screen and its mosaic reveal (LoadingMosaicTests), text fields (digits-only), the HOST page's
                               #   port check, refusals and new-world-then-host; Character/ (the character page's rules, its pieces' colors, its scars and its geometry)
    Guide/                     # the Field Guide: GuideCatalogTests (what is listed and counted), DiscoveryTests (each source, scans, saves,
                               #   notices), GuideLoreTests, GuidePageTests (hit test, scrolling, bars, unknown things unnamed);
                               #   Magic/Book/HeldBookTests, Interaction/MultiblockGhostTests,
                               #   Rendering/Geometry/GhostBlockGeometryTests, the loopback FieldGuideServerTests
    BookMenuTests.cs           # the Codex Arcana's menu: every control hit at its middle, scroll clamps, what an aspect's page
                               #   may tell at each stage
    Circle/                    # the circle screen: the draft's rules and the bind question, layout hit-tests on every
                               #   canvas, the note (missing iff a bind is refused, a hint that gives nothing away)
    OrbTable/                  # the orb table's screen: layout hit-tests on every canvas, pick order, INFUSE's reasons, the shelf
    Waystone/                  # the waystone screen's page rules, rows and layout hit-tests
    Waypoints/                 # the waypoint popup's and list's page rules, search, two-click delete and layout hit-tests
    QuestBookLayoutTests.cs    # the quest book's zoom about the pointer, drag-to-pan and visible-only hit test
    QuestBookPagesTests.cs     # the pages: gateways lead both ways, a view per page, tallies that add up, the new lamp
    QuestTrackerTests.cs       # equipping replaces, locked quests refuse, completion unequips
    CompassPanelTests.cs       # the compass's panel: a row flips its kind alone, a click beside it closes, the rows fit
    MapLayoutTests.cs          # the map's world <-> canvas round trip and north-up axes, the minimap's rim clamp (both shapes),
                               #   the screen's buttons, zoom about the pointer, pan-stops-following and CENTER
  VisualTest/                  # scenario parsing and ops, PNG capture
  WorldGen/                    # terrain, biomes, lakes, ravines, clouds, the generational
                               #   cache, the tree front end and batches, worldgen stats,
                               #   the worldgen cost probe and the stage-timer tests; RingFillProbe (opt-in,
                               #   VOXEL_RING_PROBE=1) fills chunk spheres on the workers' thread count from cold caches
                               #   and prints wall, CPU, allocation and an output hash; SharedCacheBuildsTests pin the
                               #   workers' shared cache misses; WorldGenProfileIdentityTests
                               #   compare real column/chunk output to frozen EA identity fixture;
                               #   DynamicClimateOceanTests cover bounded spatial scale, basin, shore and ecotones;
                               #   S2aTerrainTests cover actual Dynamic shelf/canyon columns, water and reset behavior;
                               #   S2MaterialsTests cover generated bare-arid rock bands and material boundaries
                               #   S3aTerrainTests cover connected sand cores, generated sand, outside-root feature exclusion and dune faces;
                               #   DynamicIslandReliefTests cover the island profile's budget cap and the near-shore thinning;
                               #   FunkyTerrainTests cover the funky terrain's zero-weight identity, determinism, band
                               #   bounds, water and Legacy gates, rarity, the speckle tidy, the cover-based fill with
                               #   its stone underside, the cleanup (floaters, deep hollows), drips and cave-stamp tops
                               #   FunkyLandmarkSpacingTests: spires and arches avoid funky patches, arches keep
                               #   SpireGap from spire clusters and anomalies LandmarkGap from both
    Arches/                    # MegaArchTests: sizes span small to huge with the large ones rarer, water or grassland
                               #   away from spawn, the roof joined to the floor through its pillars, the arches open
                               #   (water at the waterline), every hollow near the sky, no carver or pocket in a pillar,
                               #   chunk sides keep every arch cell (no seam), determinism, Legacy none; per-site
                               #   variety (full-turn headings, wandering legs, uneven radii and gaps, span crowns, top
                               #   profiles, spire legs at either end), every span open, legs on the bed, vines only on
                               #   mild moist sites hanging from rock into air
    DesertRocks/               # DesertRockTests: every kind turns up, only in the desert; spawn, oases, anomalies and
                               #   towers clear; nothing floats; arches open under the crown; hollows roofed and open
                               #   to the sky; several sandstone strata and no stone; determinism; prints cost and poses
    Monoliths/                 # MonolithTests: groups only on their land, rarer than the pillars, clear of the spawn,
                               #   the other landmarks (and the anomalies clear of them) and towers; wide, dry, a level
                               #   green crown; seam-free across chunk sides; a function of the seed
    Anomalies/                 # AnomalyTests: every kind turns up on its own land (desert bare, none on Charred,
                               #   wetland or Legacy), spawn and towers clear, each kind's shape on the real columns,
                               #   chunk sides keep every form cell, no small floater or sealed hollow, determinism;
                               #   prints frequencies, cost and scenario poses; SinkholeTests: a desert pit is
                               #   sandstone through, a pit elsewhere keeps plain stone, uneven floor, determinism
    Frost/                     # FrostTerrainTests: the frost shape only on Frozen land (never Legacy), mountain zones
                               #   rougher than the plains and the massifs stepped, cracks in the heightmap and never
                               #   beside water, determinism
    Scorch/                    # ScorchTests: every anomaly kind appears in the Charred province and none outside it
                               #   (nor in Legacy), almost no plain stretch, determinism, forms keep every cell across
                               #   chunk sides, no small floating mass, generated lava walled in; prints cost and spots
    Spires/                    # SpireTests: rare clusters in grassland and hill country, a fall only by a river or
                               #   lake, a sealed spring in the horn's tip over a falling sheet into the water, poured
                               #   off an overhang and already settled, chunk sides keep every form cell (no seam),
                               #   water clear under an overhang, raised heights, determinism, Legacy none
    Ranges/                    # ExtremeRangesTests: absent on Legacy, at the spawn and past the coast; the climb stays
                               #   between land and summit and under the ceiling; rare but present; a steep rise out of
                               #   low land; bare rock without funk; no hanging water; a pure function of position and seed.
                               #   RockTowersTests: none on Legacy or at the spawn, the identity off a tower, firm land, both
                               #   kinds, a sheer bare wall and a green karst top, order-independent samples.
                               #   WildMassifsTests: none on Legacy or at the spawn, the identity off a massif, no sea, several
                               #   biomes, horns far over their foothills within a short run, concave profiles, a walled-in tarn,
                               #   order-independent samples.
                               #   CraggyRangesTests: none on Legacy or at the spawn, the identity off a range, off sea, desert
                               #   and river channels, order-independent, no chunk seam, a ledge to climb by single steps on
                               #   every range, hollows under a solid roof, no floating rock (LooseRock).
                               #   TrailRangesTests: none on Legacy or at the spawn, a great summit over the clouds and under
                               #   the sky's, only a great range takes a craggy one's place, a trail walked by single steps from
                               #   foot to near the top with headroom, a thick roof, nothing loose, nothing in the way, no cloud
                               #   in the rock, no tree over the clouds, order-independent.
                               #   Uplands/FootShelfTests: the same gates, raise only, gathered at the ranges' feet, walked up
                               #   from the grassy sides and walled on the other
                               #   bounds, water and Legacy gates, rarity, the speckle tidy and the cover-based fill;
                               #   WetlandTests cover the Legacy gate, the mangrove's coast, the shape identity, shallow
                               #   pools without dry pits and mangrove roots that all end on the ground
    Features/                  # every feature generator (mirrors src/WorldGen/Features); TablelandTests cover the
                               #   tableland stair, mask zeros, real treads and the desert risers' strata; BigBoulderTests
                               #   the Legacy gate, firm ground, cross-border identity, trunk clearance and purity; SulfurDepositsTests the
                               #   scorchlands' and hell's sulfur share
      Underground/             # coal, malachite, hematite, tin, frostburn, vulcanite, the barrier, gravel pockets, cave life, hot springs (HotSpringTests: shore, sizes, sulfur floor, purity, Meets) (mirrors src/WorldGen/Features/Underground)
    Caves/                     # the cave biomes: point query equals stamp, the map, bands, determinism, safe palettes,
                               #   the desert sinkholes (DesertSinkholeTests: desert only, open shaft, no hanging sand, seams),
                               #   the cave shape and worm factor, the ore richness, the exclusive ores, and the spot
                               #   finder behind cave-biomes.json, the eye probe (EyeCaveBiomeProbeTests), the cave
                               #   dressing's rules and its spot finder (CaveDressingTests, CaveDressingSpotTests), the saltpeter and
                               #   magnetite (CaveMineralsTests), the
                               #   cave floor crates' rules (CaveCratesTests) and their counts and spots over three seeds
                               #   with the outposts' ore crates (CrateSpotTests, a process of its own), the
                               #   jungle groves (JungleGroveTests) (mirrors
                               #   the cave chambers (ChamberRuleTests: every band holds them, links and passage ends,
                               #   nothing near the barrier, standing floors, none in Legacy) and their landform rules (ChamberLandformTests)
                               #   src/WorldGen/Caves)
    Chambers/                  # what reads the chamber caves (ChamberNeighborTests: carve equals the point query across
                               #   seams, generation order, links both ways and air reaching the joined room, ground to
                               #   stand on, the barrier, sealed rooms, the sea) on the ChamberRegion fixture (finished
                               #   chunks round a chamber with its chamber-air mask)
    Coast/                     # shore kinds per climate, low cliffs, offshore feature sites, shapes and stamp
                               #   (mirrors src/WorldGen/Coast)
    Coast/                     # the sea cliffs: the Legacy and spawn identity, a sheer face on the ocean line, pure
                               #   sites, every kind's opening and still water against the point twin, the grotto glow,
                               #   the clearing and the tree footing (SeaCliffTests; mirrors src/WorldGen/Coast)
    Desert/                    # DesertZonesTests: zones pure and seeded, dead sand bare, lively cover, red ground, ridges, skeletons; OilPoolTests: held, level, flush, clear, one pool per column, findable (mirrors src/WorldGen/Desert)
    Hell/                      # the hell caverns, biomes, palette and flora (mirrors src/WorldGen/Hell)
    Water/                     # big water (mirrors src/WorldGen/Water): BigWaterShapeTests (grade 0 is the ordinary
                               #   river, big rivers wider and deeper, Legacy unchanged, pond islands dry in water),
                               #   WaterfallTests (sealed spring over a falling column, already settled under the fluid
                               #   simulation, streamed cell for cell, no tree roots in a fall, Legacy none, determinism),
                               #   WindingLakeTests (sea-level water behind its banks, no pond or great lake inside, the
                               #   flank only lowers and stays continuous, islets and braid islands dry, Legacy/spawn kept),
                               #   RiverMouthTests (a river at the coast line reaches the sea over several seeds, beaches
                               #   stand elsewhere, raised rivers down before the coast, Legacy kept)
    Sky/                       # the solid cloud patches, the cloud sea, the sky islands, the sky biomes and their
                               #   flora, the sky's own ground (SkyGroundTests, and what stands on it, SkyGroundFeatureTests), the sky people's homes
                               #   (Homes/SkyHomesTests: placement, paths, clearances; Homes/SkyHomeBuildingTests: every room reached), the storeys
                               #   (SkyStoreyTests), the cloud batches (SkyCloudBatchTests), a Dynamic world's
                               #   organic islands (OrganicIslandTests), the strange ones among them (Wonders/SkyWonderTests: a hollow is open and
                               #   lit, nothing in a grove hovers, a fall is held by its bed and never moves) and a Legacy world's sky kept exactly
                               #   (LegacySkyIdentityTests against the embedded LegacySkyIdentity.csv)
    Outposts/                  # the abandoned outposts: a pure site under its cover, posts, ropes and lanterns held
                               #   across chunk seams, its ore crates of the depth's ores on solid floor off the lanes,
                               #   none in a Legacy world (OutpostTests)
    RailTunnels/               # the underground railways: links agree from either end, outposts connect or hold their
                               #   waystone, generated spans join inside the limits, every span has room and ground, the
                               #   stage's cost, network numbers over seeds (RailNetworkTests, RailTunnelStampTests)
    Ents/                      # where the forest ents stand: pure, in the forest, clear of trees and structures; /locate ent
    Dens/                      # the spider dens: a pure site, the cavern's dressing and heart chest, the cracks open
                               #   past the shell, the point lookup (mirrors src/WorldGen/Dens)
    Structures/                # templates, the ruins and their waystone satellites, the battle towers (TowerShellTests:
                               #   stair, landings, the door and roof seal flood fills (the parapet and the forcefield
                               #   dome), the closed doors; TowerPlacementTests: rarity,
                               #   point query equals stamp, generated chunks, every floor's piles; TowerLightsTests: the
                               #   lights in the walls), the /locate search
                               #   (StructureLocatorTests: exactly the nearest, the ring cap, the landing), the loot chest seal
                               #   (LootChestSealTests: a generated tower's chests are sealed), the buried dungeons
                               #   (Dungeons/DungeonTests: bad files refused, heart first, floors, cover, the way in never into
                               #   the heart, the unbroken rope, the open walkable tunnel to its mouth, an outpost's linked
                               #   shaft roped to its floor and never walling its hall, stamp equals point query), the sky
                               #   citadels (Citadels/SkyCitadelTests: keep and towers in reach, the slope, a walkable deck
                               #   with head room, the vault, stamp equals point query) (mirrors src/WorldGen/Structures)
    Pyramids/                  # PyramidLayoutTests: the main path open, every room reachable, the treasury behind the seal,
                               #   sealed rooms behind one layer of mineable plug, purity, mobs on floor, one retort, the
                               #   chunk stamp equal to the point query across every seam; PyramidWaystoneTests: one
                               #   waystone a pyramid, whole in one chunk, in sight of the doorway, walked round two wide,
                               #   a landing looking the way in; PyramidNeighborsTests: no ruin, crypt, outpost, station
                               #   or den in or under a real pyramid
    Garden/                    # GardenLayoutTests: hill or island over every space, one tree, every key order solvable;
                               #   GardenCellsTests: whole locked walls, a walk to every room, no dark turf; GardenReliefTests: level puzzle floors, free doorways;
                               #   GardenWorldTests:
                               #   chunk stamp equal to the point query, one waystone, no ruin or citadel on a garden;
                               #   Statues/: StatueBodyTests (gaze and drawn head agree), StatuePuzzleTests (both layouts in
                               #   every room, no statue hides anything); Puzzles/GardenFurnitureTests: every room furnished, no
                               #   kind twice without need, hints reached first, answers right; Puzzles/FloorPuzzleTests: gifts,
                               #   channels, path and climb can be done, nobody stuck in a pit; Puzzles/WaterfallTests: the pool
                               #   held in, stone beyond the ring, the key in reach
    Trees/                     # the tree growth engine, flat over src's Trees/Shape, Logics and Features
    Volcanoes/                 # pure Charred classifier, cone/caldera/deep-shaft/chamber geometry and content/profile controls;
                               #   real cave-lake fluid rejection/cache lifecycle
    Ocean/                     # the archipelago shelf; S6a pure/natural rock controls; sediments, formation stamps and caps;
                               #   habitat classifier, floor materials and coral mound rules; habitat floor and
                               #   mound stamps on registered blocks; kelp and seagrass
USER_TODO.md                          # placeholder art list: every stand-in asset an agent added, its generator and
                                      #   what a replacement must keep (see "Placeholder art" under "Content")
tools/                                # asset generators: models, animation clips, sounds and the wiki scenarios, each
                                      #   re-run byte-identical; most pixel art is committed art now, but the generators
                                      #   below still write the entity models/skins and a few placeholder sprites (listed
                                      #   in USER_TODO.md)
  generate-circle-screen-art.py       # placeholder circle screen art (table, staff slot, closed place) in the spell
                                      #   dial's and the Codex Arcana's palettes; USER_TODO.md; --check
  generate-orb-table-screen-art.py    # placeholder orb table screen art (table, gas and orb wells) in the circle screen's
                                      #   palette; USER_TODO.md; --check
  generate-codex-arcana-art.py        # the held Codex Arcana's model and skin, its page texture and the menu's book art, in the
                                      #   hand-drawn sprite's palette (never the sprite itself)
  generate-field-guide-art.py         # the Field Guide's sprite, held model and skin and its menu book, from the codex
                                      #   generator's shapes in bark colors; USER_TODO.md; --check
  generate-goblin-clips.py            # generates both goblin rigs, pixel skins and animation clips
  generate-app-icon.py                # the application icon assets/icon/app.ico (16-256 px, nearest-neighbor from the
                                      #   player-made iron pickaxe sprite); the .exe's ApplicationIcon; --check compares
  generate-bite-sfx.py               # seeded bite clips for fruit, bread, meat and seafood
  sfx-patches/                        # the synthesized sound effects' sources: one sfxer patch JSON per clip in
                                      #   assets/sfx, make_patches.py (authors the patches), render.py (renders them to
                                      #   16-bit stereo 44100 Hz wavs; --check compares) and a README with the loudness targets
    make_music.py                     # writes the bosses' tracks (music/<track>.json) from their scores; --proof lists notes out of range and
                                      #   semitones that sound together
    scores/orchestra.py               # the score language: a piece's meter, tempo and chords, where each player sits, phrases as text, timing
                                      #   and loudness as players have them, one hall
    scores/<track>.py                 # one boss's music each: old_bloom, antlered_one, skeleton_king, pharaoh, magma_elemental, sandworm
  profiling/                          # analyzers for VOXEL_TRACE timelines and dotnet-trace speedscope captures (dev-tools.md, "Deep profiling")
  generate-hell-mob-models.py         # deterministic hellbrute/cinderwitch .bbmodel (rig + clips) and skins, and the
                                      #   ember_shard sprite; its header pins the rig and clip contract, --check
  generate-sky-soil-art.py            # skysoil, skystone and the sky grass tiles (gray tint tiles and colored icons) as
                                      #   palette swaps of dirt, stone and grass; refuses an unmapped color; USER_TODO.md
  generate-balancing-stones-art.py    # pale and raked gravel, weathered skystone, the dwarf pine's log and leaves; USER_TODO.md
  calm-sky-flora-tiles.py             # one-time palette swap that calmed the sky oak, crystal and apple leaves and the crystal log
  generate-livestock-models.py        # deterministic cow and buffalo .bbmodels (rigs, clips, embedded skins)
  generate-livestock-item-sprites.py  # deterministic beef, buffalo meat, dried meat, milk bucket and cheese icons, and the cheese and milk tiles
  sky_building_kit.py                 # the sky people's shared ramps (stone, timber, bark, slate, plaster, paper, bronze) and tile helpers
  generate-sky-stone-tiles.py         # cobbled skystone, skystone bricks, carved skystone and skystone tiles; USER_TODO.md
  generate-windcedar-art.py           # the windcedar's log, leaves, planks, beam, door, ladder, carved panel and cone; USER_TODO.md
  generate-sky-home-art.py            # slate roof, eave, plaster, framed plaster, paper screen and lantern, straw mat, bronze bell,
                                      #   roof tile items; USER_TODO.md
  generate-sky-furniture.py           # the sky homes' hearth, kettle, table, ware, quilt tiles and chest skin; USER_TODO.md
  generate-sky-harvest-art.py         # foxtail millet, tea bush, lantern pod tiles and the icons of what they become; USER_TODO.md
  build-sky-homes.py                  # draws the sky people's structure templates (data/structures/sky_*.json)
  generate-sky-fauna-models.py        # deterministic sky_manta, cloud_sheep and shrine_fox .bbmodels (rigs, clips, embedded skins) and the manta's and fox's glow layers
  generate-sky-fauna-item-sprites.py  # deterministic cloud_wool, raw_mutton and cooked_mutton icons
  generate-sky-mob-models.py          # deterministic galeraptor/cloudgolem .bbmodel (rig + clips) on the hell script's
                                      #   machinery; it never writes the painted skins or sprites; --check
  generate-desert-fauna-models.py     # deterministic vulture and giant_scarab .bbmodels (rigs, clips, embedded skins) on
                                      #   mob_rig_kit; USER_TODO.md
  generate-coke-oven-art.py           # the coke oven's tiles, fire bricks, bronze plating, treated planks, creosote; USER_TODO.md
  generate-coke-oven-model.py         # models/block/coke_oven.json, the 2x4x2 tower (CokeOvenLayout mirrors its spots)
  generate-charcoal-heap-tiles.py     # placeholder side and end tiles of the charred log a charcoal pile leaves; USER_TODO.md
  generate-mineral-art.py             # the sulfur, saltpeter and magnetite tiles and the sulfur, saltpeter, magnetite pebble,
                                      #   charcoal and black powder sprites; an argument writes a 1x/8x contact sheet
  generate-skeleton-model.py          # deterministic skeleton (lanky archer with its bow) and skeleton_warrior (shorter,
                                      #   bulkier, empty handed: its dagger is the held item) .bbmodels (rigs from proportions,
                                      #   shared clips) and palette skins on the hell script's machinery;
                                      #   --check
  generate-crate-tiles.py             # placeholder crate, barrel and ore box tiles from the oak planks and iron ingot
                                      #   shades, and an ore heap tile per ore from its chunk sprite's shades
  generate-chest-textures.py          # chest skins, embedded wooden skin and six matching block tiles per variant; --check
  generate-tower-lock-textures.py     # deterministic placeholder tower_door (portcullis cutout) and
                                      #   tower_altar_top tiles, stdlib PNG writer, small palettes; listed in USER_TODO.md; --check
  generate-tower-lamp-textures.py     # the tower's wall lights (tower_lamp and its two palettes) with their glow masks, a
                                      #   barred window in each tower brick's own tile; listed in USER_TODO.md; --check
  generate-furnace-textures.py        # native 32px kiln masonry, iron and copper fittings, tuyere, dial and stamp mill tiles, --check
  generate-bellows-textures.py        # 32px machine fittings, bellows, steel, sailcloth and washer bath, --check
  generate-small-critter-models.py    # deterministic firefly, butterfly, beetle and frog .bbmodels (authored 4x, drawn at the
                                      #   entity file's scale), clips, skins and the firefly's emissive mask, on the critter and
                                      #   hell scripts' machinery; listed in USER_TODO.md; --check
  generate-critter-models.py          # deterministic dragonfly, crow and deer .bbmodels (their own bone sets around the
                                      #   humanoid six, clips) and skins with cutout texels, on the hell script's machinery;
                                      #   models only, no mob class yet; --check
  generate-jungle-mob-models.py       # deterministic jungle stalker and venom spitter .bbmodels, clips and skins, on the
                                      #   critter script's machinery; USER_TODO.md; --check
  generate-volcano-map-art.py         # placeholder volcano map item (the tower map's parchment, scorched, a cone) and its map pin; --check
  generate-pyramid-map-art.py         # placeholder pyramid map item (the tower map's parchment, a stepped pyramid, a red X); --check
  generate-lost-garden-map-art.py     # placeholder Lost Garden map pin (a hill with a leafed doorway) and map item; --check
  generate-garden-blocks-art.py       # placeholder tiles and glow masks of the Lost Garden's blocks; USER_TODO.md; --check
  generate-garden-figure-model.py     # placeholder block models and tile of the statue a player places; USER_TODO.md; --check, --boxes prints its hitboxes
  generate-garden-statue-art.py       # placeholder tiles of the garden statues' plinths, the stone button and the tuft; USER_TODO.md; --check
  garden_greens.py                    # the bush's ramp and the bush, sunflower and buttercup leaves every plant generator draws with (a library)
  garden_icon_art.py                  # painter of the puzzle icons and the blossoms the puzzle plants wear (a library of generate-garden-puzzle-art.py)
  generate-garden-puzzle-art.py       # placeholder tiles, glow masks and icon sheet of the Lost Garden's puzzles; USER_TODO.md; --check
  generate-garden-falls-art.py        # placeholder restoring water, wet rock, pool bed, petrified key and item sprites; USER_TODO.md; --check
  generate-garden-floor-art.py        # placeholder tiles of the leaf floor, the climb room and the channels' root; USER_TODO.md; --check
  generate-garden-channel-art.py      # placeholder tiles and the block models of the root channels, spring, basin and planter; USER_TODO.md; --check
  generate-garden-key-art.py          # placeholder small key skin and HUD icon of the Lost Garden; USER_TODO.md
  generate-quest-node-textures.py     # deterministic placeholder quest book node frames (circle, hex) and the check badge
  generate-dial-sprites.py            # the clock (hands, sun and moon disc) and compass sheets; the cases' brushed grain is
                                      #   dial-src/grain.png, noise from Pixel Composer (dial-src/build-grain.py)
  generate-lava-texture.py            # the lava spritesheet (4x4-block frames: a melt layer and a rocks layer), lava.aseprite and lava_still.png
  generate-ice-translucent-tile.py    # recolors the ice tile for the translucent pass: its four shades to a deeper blue
                                      #   ramp with partial alpha (frost streaks more opaque); listed in USER_TODO.md
  generate-forcefield-texture.py      # deterministic placeholder tower_forcefield tile (a faint honeycomb, only the fallback
                                      #   of the world shader's forcefield term), integer geometry; listed in USER_TODO.md; --check
  generate-desert-flora-tiles.py      # deterministic placeholder red_sand, barrel_cactus side/top, agave,
                                      #   globemallow, lupine, desert_marigold and dry_grass tiles; listed in USER_TODO.md
  generate-crystals.py                # the sapphire, amethyst, jade and ember crystal tiles, the facet tiles of the crystals
                                      #   growing out of them, and the glow masks of both, one palette per gem; solids from
                                      #   arcana_fx_forms.py; needs Pillow and numpy; listed in USER_TODO.md; --check
  generate-ore-rocks.py               # the facet tile of the rocks in each ore's faces, one palette per ore, and frostburn's
                                      #   glow mask; needs Pillow; listed in USER_TODO.md
  generate-vulcanite-sprites.py       # deterministic placeholder vulcanite tool heads and sword: palette swaps of the iron
                                      #   sprites' metal onto vulcanite_shard's shades, stdlib PNG reader and writer; never writes
                                      #   the committed vulcanite art; listed in USER_TODO.md; --check
  generate-magmasteel-sprites.py      # deterministic placeholder magmasteel ingot, axe, pickaxe and heads: palette swaps of the
                                      #   iron sprites onto a fixed ember ramp, on the vulcanite script's PNG code; USER_TODO.md; --check
  generate-log-inner-tiles.py         # deterministic placeholder hollow_<species>_log_inner tiles for the logs with no hollow
                                      #   log (a split log's cut face): oak's inner tile with its ramp swapped for each end tile's; USER_TODO.md
  generate-cinnabar-sprite.py         # deterministic placeholder items/cinnabar.png: a cluster of blocky crystals in the
                                      #   cinnabar ore tile's eight shades; USER_TODO.md
  generate-gear-recipes-sprites.py    # deterministic placeholder copper_hammer and copper_hammer_head:
                                      #   palette swaps of the bronze hammer onto fixed ramps; USER_TODO.md
  generate-blade-sprites.py           # the nine large swords sharing one drawing (iron, steel, tin, lead, silver, gold, bronze,
                                      #   rimesteel, magmasteel) and their blades, those metals' and copper's daggers and dagger heads,
                                      #   a ramp per metal; writes only missing files unless metals are named; USER_TODO.md; --check
  generate-rimesteel-tool-sprites.py  # the rimesteel pickaxe, axe, hoe, scythe and hammer and their heads: steel's and vulcanite's
                                      #   silhouettes shaded in rimesteel's ramp; USER_TODO.md; --check
  generate-progression-sprites.py     # original galena, argentite, gold, cassiterite and cinnabar tiles and available ore items,
                                      #   plus five-shade swaps for progression gear and materials
  progression_art_common.py           # shared by the progression overhaul's art scripts below: texture paths, hex ramps,
                                      #   the luminance-rank recolor, the ASCII painter, the one-texel outline, --check
  generate-chest-ring-sprites.py      # deterministic placeholder ring_of_* sprites: the hand-drawn tin_ring band repainted
                                      #   per metal, with a stone, studs or an engraving stamped on; USER_TODO.md; --check
  generate-ring-of-plenty-sprite.py   # deterministic placeholder ring_of_plenty sprite: the tin_ring band in brass with a
                                      #   sprout-green grain; USER_TODO.md; --check
  generate-frostburn-sprites.py       # deterministic placeholder frostburn shard, ingot and rimesteel armor
                                      #   icons (the steel icons repainted pale, cracks of cold fire from their gems); USER_TODO.md; --check
  generate-centipede-gear-sprites.py  # deterministic placeholder centipede hide, salted hide, leather and armor icons: the
                                      #   leather armor's outlines filled with overlapping lit plates; USER_TODO.md; --check
  generate-metal-chain-sprites.py     # one chain pattern in seven metal palettes; --check
  generate-electric-art.py            # the electric networks' placeholder tiles, bulbs, wire strands, insulated wire sprites and
                                      #   effect icon; USER_TODO.md
  generate-electric-models.py         # their block models: connector, pole, dynamo, motor, furnace, batteries, lamps; USER_TODO.md
  generate-railway-art.py             # the railway's placeholder art: track and cart skins, item sprites, drive and buffer
                                      #   tiles, the track piece and minecart bbmodels (see USER_TODO.md)
  generate-metal-plate-sprites.py     # the hand-drawn plate (calm banded face, bright rim) repainted in each metal's swatches; --check
  generate-wire-sprites.py            # the wire and spring of every plate metal in the plate's ramp, the wirecutter and the wound
                                      #   wire tile; USER_TODO.md; --check
  generate-progression-loot-sprites.py # deterministic placeholder station part (master's
                                      #   tuyere), yeti fur and claw, mummy wrap, pharaoh's khopesh; USER_TODO.md; --check
  generate-progression-block-tiles.py # full-block frostburn crystals, igloo and pyramid tiles (bricks, carved
                                      #   signs, floor, pillar, sarcophagus faces, traps); USER_TODO.md; --check
  generate-pyramid-trap-tiles.py      # the pyramid's trap and door tiles (pressure plate, cracked tiles, false wall, sand
                                      #   hatch, seal, armed spikes) from its brick and tile art; USER_TODO.md
  generate-pyramid-waystone-tiles.py  # waystone_pyramid_stone/_runes/_runes_upper: the Mossy Waystone's tiles recolored
                                      #   to ochre sandstone, lapis and gold (placeholder, USER_TODO.md)
  generate-desert-waystone-tiles.py   # waystone_desert_stone/_runes/_runes_upper: the Mossy Waystone's tiles in terracotta
                                      #   and turquoise, with a sun-over-dunes sign (placeholder, USER_TODO.md)
  generate-pyramid-cracked-bricks.py  # pyramid_bricks_cracked, the mineable plug: the bricks with two hairline cracks;
                                      #   USER_TODO.md
  generate-pyramid-slab-tiles.py      # the burial chamber's slab: a winged scarab in relief cut into six tiles; USER_TODO.md
  generate-pyramid-map-icon.py        # the pyramid's map mark icon (ui/map/pyramid.png); USER_TODO.md
  generate-pharaohs-khopesh.py        # the Pharaoh's Khopesh item sprite after the model's blade; USER_TODO.md
  generate-pharaohs-mask.py           # the Pharaoh's Mask: the worn model (models/armor, gold face, striped nemes, cobra, beard; skin
                                      #   embedded) and its icon from the same ramps; USER_TODO.md; --check
  generate-cave-mob-models.py         # deterministic shardling, sporeling and magmaborn .bbmodels (humanoid rigs, clips) and
                                      #   palette skins, on the hell script's machinery; listed in USER_TODO.md; --check
  generate-magma-elemental-clips.py   # writes the Magma Elemental's fight clips into its .bbmodel (re-runnable)
  build-magma-elemental-foot.py       # builds the tiers of melt under its skirt and the waist's core, from the skirt's own plates (re-runnable)
  generate-garden-boss-models.py      # deterministic old_bloom and antlered_one .bbmodels, clips, skins and glow masks;
                                      #   USER_TODO.md
  generate-forest-ent-model.py        # deterministic forest_ent .bbmodel, clips, skin and glow mask; USER_TODO.md
  generate-heartwood-cudgel.py        # the Heartwood Cudgel item sprite; USER_TODO.md
  generate-death-scythe-sprite.py     # the Death Scythe item sprite, the user's 16x16 drawing redone at 32x32; USER_TODO.md; --check
  generate-fang-dagger-sprite.py      # the Fang Dagger item sprite, drawn row by row; USER_TODO.md
  garden_boss_kit.py                  # the garden bosses' palettes, painters, shapes and shared props (roots, boulders); not run by itself
  generate-breaking-basalt-art.py     # placeholder tiles of the arena deck's two warning stages
  generate-volcano-mob-models.py      # deterministic cinder_knight and ashcaller .bbmodels and skins on the cave
                                      #   script's painters and clips (never runs it: some of its skins are hand-edited);
                                      #   USER_TODO.md; --check

  generate-skeleton-king-model.py     # deterministic skeleton_king .bbmodel (crowned rig with its club, clips) and palette
                                      #   skin, on the hell and skeleton scripts' machinery; listed in USER_TODO.md; --check
  generate-mold-models.ps1            # the twenty-two cast molds' block models under assets/models/block/, from their sprites' alpha silhouettes
  generate-washed-ore-sprites.py     # placeholder washed ores and trace flecks from the crushed sprites; USER_TODO.md
  generate-sandworm-model.py          # deterministic sandworm .bbmodel, skin and fang sprite (placeholder art); --check
  generate-spell-sfx.py               # deterministic placeholder spell sounds (spell_cast/impact/fizzle.wav), --check
  generate-bone-pile-texture.py       # deterministic placeholder bone_pile tile (the pebble renderer's chips): ivory, 4 colors
  generate-bleached-skull-art.py      # bone tile and 16 x 14 skull portrait in a 32 x 32 tile; --check
  generate-desert-strata-tiles.py     # deterministic placeholder orange, cream and dark red sandstone tiles (5 colors each,
                                      #   independently drawn wavy beds and mineral seams), listed in USER_TODO.md
  generate-brood-item-sprites.py      # deterministic placeholder sprite of the royal silk; USER_TODO.md
  generate-staff-sprites.py           # deterministic icon and glow mask of the crystal staff, drawn to match its 3D model (the wooden one is hand-drawn)
                                      #   (--check compares without writing); USER_TODO.md
  generate-cobweb-texture.py          # deterministic placeholder cobweb tile: an orb web of 1 px threads, 3 colors
  generate-rope-texture.py            # deterministic placeholder rope tile: a 4 px twisted strand, 4 colors
  generate-brazier-tile.py            # placeholder brazier tile: coals in four fire shades behind a black iron cage
  generate-chain-texture.py           # placeholder chain tile: a strand of links in five iron shades (cutout)
  generate-charred-bricks-tile.py     # placeholder charred bricks: the tower bricks' courses on the charred stone's ramp
  generate-poi-ruin-tiles.py          # deterministic placeholder porous bone_block (5 colors), goblin_bedroll
                                      #   (7) and chieftain_bedroll (6) tiles of the places of interest; USER_TODO.md
  generate-dungeon-strip-art.py       # placeholder icons of the HUD's dungeon strip (ui/dungeons/): an emblem a dungeon, the
                                      #   pieces whole, cracked and broken, the boss faces, the lock; USER_TODO.md
  generate-dungeon-map-icons.py       # deterministic placeholder map pin of the goblin hideout (ui/map/hideout.png, 9 colors);
                                      #   USER_TODO.md
  arcana_art_common.py                # shared by the generate-arcana-* scripts: the aspect color table, the five-swatch
                                      #   ramps, the ASCII pixel-map reader and the PNG writer
  arcana_emblem_brush.py              # the 32x32 brush the aspect icons are drawn with: shapes as texel sets, shading into
                                      #   a fixed ramp, the contour lit on one side
  generate-arcana-aspect-icons.py     # the 27 aspect icons (textures/arcana/aspects/), one small drawn object each, 32x32
  generate-arcana-orbs.py             # the orb item sprites (orb_*, greater_orb_*), their items_emissive masks and
                                      #   arcana/orb_fill.png: one glass shell, a hand-placed interior per aspect
  generate-arcana-works-tiles.py      # placeholder tiles of the alembic (bronze, band, cap, rim, glass), the orb table, their pipe port and the gas pipe
                                      #   (generate-pipe-sprites.py's drawing in copper and violet); USER_TODO.md
  generate-spell-shapes.py            # the gray shape strips of the spell bodies (textures/arcana/fx/shape_*.png and .json); --check
  generate-arcana-fx.py               # the effect strips and their JSON (textures/arcana/fx/): palettes, gas, gas_top,
                                      #   scan, tip glow; no randomness; --check
  arcana_fx_strips.py                 # the strip writer of both: frames to a strip, its JSON, the tiling check, --check
  arcana_fx_forms.py                  # the shaded forms bodies, impacts and shapes share: solids, crystals, leaves, liquid, bolts
  arcana_fx_debris.py                 # what the impacts throw off: sparks, dust, slabs, splinters, shards, crumbs
  arcana_fx_kit.py                    # their drawing kit: grid, hashes, periodic noise, shape masks, cleanup, the fields
  arcana_fx_bodies.py                 # the 17 body loops (32 px), one draw function per aspect
  arcana_fx_impacts.py                # the 17 impact one-shots (64 px), one draw function per aspect
  arcana-fx-src/                      # Pixel Composer source of the strips' noise: build-fields.py (builds fields.pxc
                                      #   and exports), pack-fields.py, and the packed gray fields vapor.png, flame.png
  generate-apple-tree-tiles.py        # placeholder apple_leaves (the sky oak's leaves with apples set in) and hanging_apple
                                      #   tiles, cut from the user's items/apple.png; USER_TODO.md
  generate-particle-sprites.py        # the sprite particles' strips (textures/particles): shots, altar ritual, motes; USER_TODO.md; --check, --sheet
  generate-papyrus-art.py             # placeholder papyrus plant tiles, papyrus, papyrus paper and waystone scroll icons; USER_TODO.md; --check
  generate-wooden-bucket-art.py       # placeholder wooden bucket icon, recolored from the iron one; USER_TODO.md; --check
  generate-magnifying-glass-art.py    # placeholder magnifying glass icon; USER_TODO.md; --check
  generate-date-art.py                # placeholder date icon and hanging_dates cross tile (7 browns, 4 oranges); USER_TODO.md; --check
  generate-tamed-map-icon.py          # placeholder tamed animal map icon (ui/map/tamed.png, a paw print); USER_TODO.md; --check
  generate-water-wheel-model.py       # the water wheel's 3x3 model (two rims, spokes, paddles) from existing tiles
  generate-waypoint-icons.py          # placeholder waypoint, death and spawn icons (ui/map/) and the flat pencil, X and share glyphs
                                      #   (ui/icons/); USER_TODO.md; --check
  generate-wildlife-item-sprites.py   # placeholder dragonfly wing sprite; --check
  generate-bloom-scenario.py          # writes visual-examples/bloom.json: a setblock-built obsidian stage in the sky holding
                                      #   the lights, glowing plants, emissive blocks, lava and a waystone, with bloom on/off shots
  generate-frost-lands-art.py         # the frost lands' placeholder art: the fur pelt tile, the hearth stone and frost bolt sprites
  generate-fur-gear-art.py            # the yeti fur hood, cloak and snow boots: their worn models under models/armor (leather
                                      #   under rows of fur locks) and their icons; USER_TODO.md; --check
  generate-emissive-masks.py          # the placeholder emissive masks (blocks_emissive/, items_emissive/), each picked from
                                      #   its texture's own texels by a rule (warm, bright, vivid, bluish); USER_TODO.md; --check
  generate-volcano-waystone-textures.py # stone, carved glyphs and crystal tiles for all five realms; --check
  generate-fire-wisp-sprites.py       # deterministic placeholder sprites of the firebolt and the wisp ember; --check
  generate-hammer-sprites.py          # placeholder sprites of the iron, steel, vulcanite and magmasteel hammers and heads (bronze's, recolored); USER_TODO.md; --check
  generate-handsaw-sprites.py         # placeholder sprites of the bronze handsaw, its cast blade and the blade's mold silhouette
                                      #   (mold_saw.png, input to generate-mold-models.ps1); USER_TODO.md
  generate-slingshot-sprite.py        # placeholder slingshot sprite: a shaded fork from bow.png's and leather.png's colors;
                                      #   USER_TODO.md
  generate-grippy-gloves-art.py       # placeholder grippy gloves art: the items/grippy_gloves.png icon and the worn
                                      #   models/armor/grippy_gloves.bbmodel (leather gloves' rig plus a slime fingertip
                                      #   cap and palm pad, embedded skin), all from texel grids; USER_TODO.md
  generate-player-shoes.py            # the character's shoe styles: data files, paints, models and their textures; stops on faces
                                      #   that would flicker; USER_TODO.md; --check
  generate-player-socks.py            # the character's socks and tights: data files, paints, models of cuffs and folds; USER_TODO.md; --check
  player_shoe_kit.py                  # the shoes' and socks' lofts, texel painting by position, texture packing, .bbmodel writing and fit
                                      #   check; writes nothing
  generate-spring-boots-art.py        # placeholder spring boots art: the items/spring_boots.png icon and the worn model
  generate-workbench-upgrade-art.py   # the King's Jaw icon, the workbench_saw, workbench_wirecutter and workbench_side_jaw models (the plain bench
                                      #   halves plus elements) and their five workbench_* tiles; USER_TODO.md
  lowpoly_kit.py                      # shared by the fish, king crab, saddle, projectile, yeti, mummy, pharaoh and worn armor model generators:
                                      #   lofts, boxes and plates painted texel by texel, packed into one skin and saved as a .bbmodel with its
                                      #   clips and locators; writes nothing
  mob_rig_kit.py                      # on top of lowpoly_kit for the humanoid mob generators: ring shapes, mirrored limb parts, a keyframe
                                      #   Clip builder with events, planted-leg IK and the save that also writes the emissive mask; writes nothing
  desert_undead_art.py                # palettes and painters (bandages, husk, gold) shared by the mummy and pharaoh generators; writes nothing
  generate-yeti-model.py              # deterministic yeti .bbmodel (three blocks tall, fur slabs, hand and boulder locators, ten clips)
                                      #   and its emissive mask; USER_TODO.md
  generate-mummy-model.py             # deterministic mummy .bbmodel (hanging linen strip bones, one glowing eye, eight clips) and its
                                      #   emissive mask; USER_TODO.md
  generate-pharaoh-model.py           # deterministic pharaoh .bbmodel (khopesh, crook, a mask shard that breaks off, twenty clips with
                                      #   the throne pair) and its emissive mask; USER_TODO.md
  pharaoh_props.py                    # the props of his fight, hidden parts of that model: obelisks, scarabs, sun disc, crook's hook; not run by itself
  generate-pharaoh-fight-sprites.py   # placeholder cursed orb (item and glow mask) and the sand, sun and curse particles; USER_TODO.md
  player_hair_kit.py                  # on top of lowpoly_kit for the player's hair: locks and tubes along a path, the shell on the skull,
                                      #   the strand paint, the check for coplanar faces; writes nothing
  generate-player-long-hair.py        # deterministic long hairstyles (models/player/hair/ and data/look/hair/); USER_TODO.md
  garden_stone.py                     # the Lost Garden's one carved stone: its ramps and a relief shaded from a height map, for
                                      #   the statue's skin, the block tiles and the puzzles; writes nothing
  garden_mob_art.py                   # palettes, painters and shapes (leaf blades, thorns, tubes) of the Lost Garden's mobs; writes nothing
  generate-garden-mob-models.py       # deterministic garden_statue, thornling, spitter_bloom, moss_boar and drift_spore .bbmodels with
                                      #   their emissive masks, and the bloom_seed and drift_seed sprites; USER_TODO.md
  generate-player-beards.py           # deterministic facial hair of the player: a .bbmodel per style, the stubble paint and the
                                      #   assets/data/look/beard entries; refuses faces that lie on each other; USER_TODO.md
  render-model-preview.py             # a preview sheet of a .bbmodel (front, side, three-quarter; any clip at any times) drawn in
                                      #   Python, to look at a generated model without the game
  generate-player-body.py             # the player's body: player.bbmodel (closed joints, neck, hands, feet) and its
                                      #   gray skin.png with the underclothes; USER_TODO.md; --check
  generate-player-faces.py            # the player's eyes, mouths, noses and ears: paints, models and the data/look entries; refuses faces
                                      #   that would flicker; USER_TODO.md; --check
  player_eye_lids.py                  # the same eyes half shut and shut, derived from the open art or drawn by hand; writes nothing
  generate-player-scars.py            # the player's healed scars: a paint and a data/look/scars entry each, drawn for the right side and
                                      #   mirrored for the left; USER_TODO.md; --check
  generate-player-eyewear.py          # the player's glasses, goggles, visor, blindfold, eyepatch, monocle and scouter: models and the
                                      #   data/look/eyewear entries; refuses faces that would flicker; USER_TODO.md; --check
  generate-frost-centipede-armor.py   # the ten worn rimesteel_* and centipede_* models under models/armor, pivoted like the player's parts;
                                      #   --preview also writes a dressed body to look at in DevStudio (never commit it); USER_TODO.md
  player_shirt_kit.py                 # what the shirts are made of: cloth painted from folds, ribs and trims, hems, sleeves and plates,
                                      #   the .bbmodel writer and the check for flickering faces; writes nothing
  generate-player-shirts.py           # every shirt of the character look (look/shirt/<id>.json with its colors, models/player/shirt/<id>.png and
                                      #   .bbmodel), or only the ids named; USER_TODO.md; --check
  generate-player-waist.py            # the belts, the sash, the obi and the cincher of the character look (models/player/waist, look/waist/<id>.json),
                                      #   with player_shirt_kit.py; refuses faces that would flicker; USER_TODO.md; --check
  generate-player-pants.py            # the character's pants and skirts (models/player/pants, look/pants/<id>.json), with player_pants_kit.py; --check
  generate-player-underwear.py        # what the character wears under everything: the shirt style none (a top on a female) and the pants
                                      #   style underwear, with player_pants_kit.py; USER_TODO.md; --check
  generate-projectile-models.py       # the placeholder flight models (an item's `throwModel`): models/item/ember_shard.bbmodel and
                                      #   bone.bbmodel, skins embedded, in the item sprites' own swatches; USER_TODO.md
  generate-saddle-art.py              # adds the placeholder saddle groups (the camel's second, saddle2, too) to camel.bbmodel and dragonfly.bbmodel and its texels
                                      #   to their skins' empty rows, leaving the rest byte for byte (its header has the rider's
                                      #   seats); run it after generate-critter-models.py; USER_TODO.md; --check
  generate-fish-art.py                # deterministic trout and catfish .bbmodels (the salmon's rig and clips; the catfish
                                      #   adds whisker bones) and their raw and cooked item sprites; USER_TODO.md
  generate-king-crab-model.py         # deterministic king_crab .bbmodel (the crab's rig, three blocks across, with its clips
                                      #   plus slam and guard), legs posed by two-bone IK; USER_TODO.md
  generate-flour-sprite.py            # placeholder flour sprite: an open cloth sack heaped with flour; USER_TODO.md
  generate-dough-sprite.py            # placeholder dough sprite: a pale slumped ball with a folded seam; USER_TODO.md
  generate-bread-sprite.py            # placeholder bread sprite: a golden scored loaf; USER_TODO.md
  generate-stone-pebble-art.py        # placeholder pebble sprites and cobbled tiles of each stone and the flint pile's tile,
                                      #   recolored by luminance rank from flint.png, cobblestone.png and stone.png; USER_TODO.md
  generate-swamp-mangrove-art.py      # placeholder swamp oak and mangrove bark, mangrove leaves, hanging moss, mangrove roots
                                      #   and the propagule sprite (recolors by luminance rank, hashed root bands); USER_TODO.md
  generate-jungle-rework-art.py       # placeholder mahogany bark/leaves, jungle vine, overgrown stone and mossy cobblestone tiles,
                                      #   recolored by luminance rank onto fixed ramps (moss patches hashed); USER_TODO.md
  generate-grass-skirt-texture.py    # placeholder grass_side_long_textureless.png, the short side overlay grown to 18 rows
                                      #   (the sky grass's twin comes from generate-sky-soil-art.py, run after it); USER_TODO.md
  generate-turf-sheets.py            # placeholder 3x3 edge sheets and hanging blades of the garden, petrified and frosted turf, the
                                      #   grass's in their own colors around their untouched tops; USER_TODO.md
  generate-leaf-fringe-textures.py   # placeholder sparse leaf-fringe tiles: each species' leaf tile kept only inside
                                      #   seeded jagged clumps, wrapped so the tile repeats; USER_TODO.md
  generate-player-hair.py            # the player's 13 short and medium hairstyles (models/player/hair/*.bbmodel, data/look/hair/*.json),
                                     #   built from locks and tufts; refuses faces that would flicker; USER_TODO.md; --check, or style ids
  generate-plant-textureless.py      # the fern gray _textureless tiles: each colored twin's luminance cut at its quartiles
  generate-limestone-tile.py         # placeholder limestone tile: the stone tile's values on a pale warm-gray ramp with two
                                      #   bedding seams; USER_TODO.md
  generate-palm-tiles.py             # placeholder palm tiles: diamond-scale bark side, ring end, overlapping cutout palm fans; USER_TODO.md
  generate-ground-cover-art.py       # poppy, buttercup, cornflower, sunflower (stem and head) and gray cliff vine tiles
  generate-shrubs.py                 # foliage-tinted bush leaves and sprays, desert shrubs and dead twigs
  generate-grove-tiles.py            # moss, fungal soil, stems, caps, gills and hanging lights with matching glow masks
  generate-wiki-shots.mjs             # the wiki's screenshot scenarios (visual-examples/wiki-*.json) and wiki/data/screenshots.json from one spec of poses and captions
  perf-bench.py                       # frame-time benchmark: percentiles, 1% lows, CPU/GPU bound, two builds interleaved or
                                      #   VOXEL_ARMS in one process, each difference with a confidence interval and a verdict
  perf-lab.ps1                        # runs visual-examples/perf-lab/*.json (one feature per test world) and tabulates
                                      #   frame/CPU/GPU and the costliest sections per marked phase, plus results.csv;
                                      #   -Graphics runs each scenario once per VOXEL_GRAPHICS variant, -Repeat interleaves rounds
  test.py                             # runs the xUnit suite in tiers: fast (no Category=Slow/Probe), --changed (the test
                                      #   areas the diff maps to), --full; the Isolation=Seed classes run in their own
                                      #   sharded processes beside the parallel rest (functional-tests skill)
  scroll-sprite.py                    # utility: lays one sprite out as a scrolling animation sheet (frames wrapped toward a direction,
                                      #   N px/frame, vertical/horizontal/square), PNG in and out, stdlib only
  generate-cotton-crop-art.py         # placeholder farmed cotton: its three growing stages and the cotton seeds; USER_TODO.md
  generate-farming-textures.py        # deterministic placeholder farming art: farmland dry/wet, wheat and barley stages, wild
                                      #   wheat/barley, picked cotton, seeds, wheat and barley; USER_TODO.md
  generate-garden-reward-art.py       # placeholder art of the Lost Garden's four rewards: the antler bow, vine whip, leaf glider and
                                      #   living staff icons, and the whip's, the glider's and the staff's models and skins; USER_TODO.md
  generate-grappling-hook-art.py      # placeholder grappling hook art: iron hook and grappling hook sprites, the hook and rope
                                      #   models and their skins; USER_TODO.md
```

Lantern sessions live in `OpenGLTest/src/Networking/ServerSide/LanternSessions.cs`; lantern interaction rules are covered by
`OpenGLTest.Tests/Interaction/LanternTests.cs` and the TCP tests in `ChestServerTests`.
