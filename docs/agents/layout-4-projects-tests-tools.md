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
  WhipSampler.cs                      # the delegate that says how the previewed whip is held, for PlayerPreviewState's lash
  WhipPreviewRenderer.cs              # draws the previewed whip's lash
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
OpenGLTest.Tests/                     # xUnit tests, headless (no window), only for what would really hurt (the functional-tests
                                      #   skill's bar); a test sits beside the area of the code it tests (by the type under
                                      #   test), a probe beside the area it probes, a helper of several areas in Support/;
                                      #   namespaces mirror the test folders (VoxelEngine.Tests.<folder>)
  VoxelEngine.Tests.csproj            # the test project (references the game, the server and DevStudio)
  GlobalUsings.cs                     # VoxelEngine.Core, VoxelEngine.Chunks, VoxelEngine.Content and VoxelEngine.Tests.Support
  Support/                     # cross-area fixtures: TestContent (the headless content load, and SwapIn/RestoreReal for the
                               #   registry-swap tests), SyntheticContentRoot (a temp asset root with N extra stone copies, so ids
                               #   pass 255), TestInventory, CastingServer (a loopback server on a flat floor with mages, mobs and
                               #   what each client was sent), TestProcessQos (opts the test process out of Windows' background
                               #   throttling, which starved chunk generation); small worlds: MeshTestWorld, MobTestWorld,
                               #   CaveTestWorld, FlatWorldSource, FlatMap, BurialChambers, TestGardens, TestWheels,
                               #   TowerSiteFixture, TreeWorldgenFixture, StampedTree, WideTreeSpecies, LodTestRegions, SkyIsle,
                               #   GeneratedCells; stubs and records:
                               #   StubTarget, StillMob, StubFireHost, RecordingArcanaOutlet, RecordingCommandHost and
                               #   RecordingCommandPlayer, PlayerListRecord, DropListExtensions, StorageCells, ChestStates,
                               #   QuestFixtures, RawOreCost, CoplanarFaces; and the [CollectionDefinition]s:
                               #   WorldgenSeedCollection, WorldgenShapeCacheCollection, ContentRegistrySwapCollection,
                               #   GameSettingsCollection, MapScannerCollection
  Audio/                       # which world sounds a server queues for its clients
  Commands/                    # the command dispatcher: rights, branches, answers
  Chunks/                      # chunk storage and its palettes, keys, the chunk manager, the column cache, the cell journal, mesh
                               #   scheduling, deferred remeshes and interrupted mesh applies
    Meshing/                   # greedy meshing against the per-voxel build, light; MeshBuildCostProbe
    Sources/                   # the generated and imported world sources
    Streaming/                 # the generation workers and the scan frontier
  Content/                     # the content loads and cross-references, every recipe chain and multiblock, progression reachability
                               #   (every item can be had from an empty pack), quests; Arcana/, Blocks/ (wide ids, per-id tables),
                               #   Models/, Structures/
  Core/                        # the world lifecycle, load gate and seed, voxel coordinates, the batched noise;
                               #   TestIsolationTraitTests keeps the seed collection and its trait in step
  DevStudio/                   # what DevStudio writes back to disk (quests, display blocks), a machine preview's state
  Entities/                    # shared mob rules (caps, targets, restore, drops, projectiles) and one folder per family: CaveMobs/,
                               #   Crawlers/, Dinosaurs/, Dummies/, Ents/, GardenMobs/, Goblins/, Hazards/, PyramidMobs/, Sandworms/, Slimes/,
                               #   Taming/, TowerMobs/, Wildlife/; *FightRig are the boss fights' stages
  Farming/                     # crops
  Graphics/                    # the chunk draw shader's contract, whole models; Vulkan/ (every GL entry point the game calls has its
                               #   Vulkan twin, the GLSL translation)
  Interaction/                 # a player's clicks on a small world: mining, placing, doors, buckets, stations, multiblocks, signs;
                               #   Outlines/, Wheels/; SupportTestWorld is the small world
  Items/                       # item uses, gear rules, ingot piles
  Lod/                         # the far LOD's mesher and cells
  Magic/                       # casts, channels, costs; Arcana/ (study, circles, binding, saves, Casting/ the forms, traits and the
                               #   self cast), Book/, Channels/
  Map/                         # the waypoint book
  Networking/                  # every wire codec (round trip, truncated and hostile input), chunk and LOD streaming
    Client/                    # the client's prediction, mirrors, join and mesh gates; NetworkEntitySyncTests
    Hosting/                   # hosting from the menu, the host's tick pace
    ServerSide/                # server authority over loopback TCP: GameServerTests and one class per feature a client can ask
                               #   for; movement and intent validation; StationFeedTests: every station reaches every client
  Particles/Crumble/           # CrumbleWorld, a host for block chips
  Player/                      # the body's movement, breath, health, mana, stamina, guard, grapple, climb, glide; Climate/, Look/,
                               #   Riding/
  Quests/                      # the quest log, unlocks and circles
  Railway/                     # track laying and cutting, carts, saves
  Rendering/                   # the Hi-Z cull's twin; Geometry/ (the geometry allocator, mesh buffer pool, ghost blocks)
  Saves/                       # every save codec, old saves, in-flight writes, the world store and names
  Settings/                    # the renderer choice
  Simulation/                  # the main-thread simulations: fluids, gravity, fire, leaf decay, random ticks, drops, kilns, casting,
                               #   managers of mobs; a folder per feature: Arcana/, Caves/, Charcoal/, Chests/, Dens/, Drying/,
                               #   Dungeons/, Ents/, Fire/, Fishing/, Fluids/, Garden/, Igloos/, Leatherwork/, Logistics/, Maps/,
                               #   Museum/, Power/, Pyramids/, Scenes/, Shrines/, Smithing/, Swarms/, Tower/, Weathering/
  UI/                          # the inventory's moves and rooms, settings, menus, the guide's discoveries, waystones, waypoints
  VisualTest/                  # every shipped visual scenario parses
  Weather/                     # weather
  Whips/                       # a whip's drawn lash against its range
  WorldGen/                    # determinism, chunk seams, stamp gates, the Legacy profiles frozen against LegacyEa201Identity.csv and
                               #   Sky/LegacySkyIdentity.csv, one folder per feature as in src; RingFillProbe, WorldgenCostProbe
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
  generate-livestock-item-sprites.py  # deterministic beef, buffalo meat, dried meat and cheese icons, and the cheese and milk tiles
  generate-dinosaur-models.py         # four dinosaur meshes and skins, preserving the T-rex's Blockbench tracks
                                      #   dinosaur_kit.py (shapes and eyes), dinosaur_clips.py (the other three rigs' clips)
  generate-dinosaur-item-sprites.py   # raw and cooked dinosaur meat; USER_TODO.md
  generate-trex-item-sprites.py       # the T-rex's tooth, the jaw blade, the tooth necklace and the bleeding's drop; USER_TODO.md
  generate-fossil-models.py           # the four dinosaurs' skeletons for the museum pedestals, a group for each part, with their stands; USER_TODO.md
  generate-fossil-sprites.py          # the fossil parts' icons, drawn from those skeletons, bone meal, and the old bone, fossil and brass tiles; USER_TODO.md
  generate-museum-pedestal-models.py  # models/block/{small,medium,large}_pedestal.json, cut at the cells' edges; --check
  sky_building_kit.py                 # the sky people's shared ramps (stone, timber, bark, slate, plaster, paper, bronze) and tile helpers
  generate-sky-stone-tiles.py         # cobbled skystone, skystone bricks, carved skystone and skystone tiles; USER_TODO.md
  generate-under-jungle-art.py        # the underground jungle's moss, giant leaf, roots, lampbell, lumen cluster, tar and its bubble, the duskfig's wood set and fig; USER_TODO.md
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
  generate-mire-art.py                # placeholder quicksand and deep mud tiles, from the grain of sand.png and mud.png; USER_TODO.md
  generate-mineral-art.py             # the sulfur, saltpeter and magnetite tiles and the sulfur, saltpeter, magnetite pebble,
                                      #   charcoal and black powder sprites; an argument writes a 1x/8x contact sheet
  generate-electric-ore-art.py        # the pentlandite, graphite, salt flat and lithium crust tiles and the nickel chunk, crushed
                                      #   nickel, graphite and lithium salt sprites; an argument writes a contact sheet; USER_TODO.md
  generate-skeleton-model.py          # deterministic skeleton (lanky archer with its bow) and skeleton_warrior (shorter,
                                      #   bulkier, empty handed: its dagger is the held item) .bbmodels (rigs from proportions,
                                      #   shared clips) and palette skins on the hell script's machinery;
                                      #   --check
  generate-crate-tiles.py             # placeholder crate, barrel and ore box tiles from the oak planks and iron ingot
                                      #   shades, and an ore heap tile per ore from its chunk sprite's shades
  generate-chest-textures.py          # chest skins, embedded wooden skin and six matching block tiles per variant; --check
  chest_designs.py                    # the 26 place chests' designs it paints: material, binding, emblem, dressing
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
  generate-den-map-art.py             # placeholder den map pin (a purple spider from above) and map item; --check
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
  generate-swarm-art.py               # the locust and scarab .bbmodels of the called swarms and the plague bow's sprite; USER_TODO.md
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
  generate-night-vision-goggles-sprite.py # the Night Vision Visor item sprite and its glow mask; USER_TODO.md; --check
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
  generate-sandworm-venom-sprites.py  # the venom gob's sprite and the drip and bubble strips (placeholder art)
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
  generate-jungle-shrine-art.py       # placeholder jungle shrine tiles, the offering bowls' and door bolt's models and the map icon; USER_TODO.md
  generate-jungle-river-art.py        # placeholder river country tiles (flowers, taro, fan palm, hyacinth, mossy log) and
                                      #   taro and orchid tea icons; USER_TODO.md
  generate-beach-art.py               # placeholder beach tiles (coconut palm, shells, starfish, driftwood, seaweed, frond,
                                      #   grass, oats) and coconut icons; USER_TODO.md
  generate-wasp-art.py                # the giant wasp's model and clips, its drops', paper's and honey's icons, the nest tiles and
                                      #   the four shaped nest block models, the honeyed icon; USER_TODO.md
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
  generate-player-eyewear.py          # the player's glasses, goggles, visor, blindfold, eyepatch, monocle, scouter and night vision visor: models and the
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
  generate-suspicious-acorn-sprite.py # placeholder: the acorn with the forest ent's knots and split on it; USER_TODO.md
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
  spare-sprites/                      # finished sprites set aside for later use, listed at the end of USER_TODO.md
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
  generate-cotton-yarn-art.py         # placeholder cotton boll, yarn and fabric sprites and the spinning wheel's and loom's
                                      #   lint, warp and cloth tiles; USER_TODO.md
  generate-farming-textures.py        # deterministic placeholder farming art: farmland dry/wet, wheat and barley stages, wild
                                      #   wheat/barley, picked cotton, seeds, wheat and barley; USER_TODO.md
  generate-garden-reward-art.py       # placeholder art of the Lost Garden's four rewards: the antler bow, vine whip, leaf glider and
                                      #   living staff icons, and the whip's, the glider's and the staff's models and skins; USER_TODO.md
  generate-banana-peel-art.py         # placeholder giant banana peel: its icon and the open peel's model, on lowpoly_kit; USER_TODO.md
  generate-whip-art.py                # placeholder art of the six whips: icons, handles, segments, knots and tips
  generate-grappling-hook-art.py      # placeholder grappling hook art: iron hook and grappling hook sprites, the hook and rope
                                      #   models and their skins; USER_TODO.md
```

Lantern sessions live in `OpenGLTest/src/Networking/ServerSide/LanternSessions.cs`; lantern interaction rules are covered by
`OpenGLTest.Tests/Interaction/LanternTests.cs` and the TCP tests in `ChestServerTests`.
