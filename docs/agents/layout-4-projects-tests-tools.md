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
  SheetExporter.cs                    # every fluid's spritesheet, opaque, lava's through LavaGlow (the wiki's fluid pages)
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
                               #   CaveTestWorld, FlatWorldSource, FlatMap, BurialChambers, TestGardens, TestWheels, TestExplosives,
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
                               #   managers of mobs; a folder per feature: Arcana/, Barrels/, Building/, Caves/, Charcoal/, Chests/, Dens/, Drying/,
                               #   Dungeons/, Ents/, Fire/, Fishing/, Fluids/, Garden/, Igloos/, Logistics/, Maps/,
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
  generate-panda-model.py             # deterministic panda .bbmodel (rig, clips, embedded skin)
  generate-bamboo-art.py              # the bamboo's tiles and its fifteen culm models, and the litter's tiles
  generate-livestock-models.py        # deterministic cow and buffalo .bbmodels (rigs, clips, embedded skins)
  generate-moose-model.py             # deterministic moose .bbmodel on the livestock's rig and shared clips
  generate-ostrich-model.py           # deterministic ostrich .bbmodel (rig, solved bird's stride, clips, skin, saddle) and its egg's held model
  generate-ostrich-item-art.py        # the ostrich's four food icons
  generate-bear-models.py             # deterministic brown bear and polar bear .bbmodels (rigs, clips, embedded skins)
  generate-dinosaur-models.py         # four dinosaur meshes and skins, preserving the T-rex's Blockbench tracks
                                      #   dinosaur_kit.py (shapes and eyes), dinosaur_clips.py (the other three rigs' clips)
  generate-fossil-models.py           # the four dinosaurs' skeletons for the museum pedestals, a group for each part, with their stands; USER_TODO.md
  generate-museum-pedestal-models.py  # models/block/{small,medium,large}_pedestal.json, cut at the cells' edges; --check
  build-sky-homes.py                  # draws the sky people's structure templates (data/structures/sky_*.json)
  generate-sky-fauna-models.py        # deterministic sky_manta, cloud_sheep and shrine_fox .bbmodels (rigs, clips, embedded skins) and the manta's and fox's glow layers
  generate-sky-mob-models.py          # deterministic galeraptor/cloudgolem .bbmodel (rig + clips) on the hell script's
                                      #   machinery; it never writes the painted skins or sprites; --check
  generate-desert-fauna-models.py     # deterministic vulture and giant_scarab .bbmodels (rigs, clips, embedded skins) on
                                      #   mob_rig_kit; USER_TODO.md
  generate-coke-oven-model.py         # models/block/coke_oven.json, the 2x4x2 tower (CokeOvenLayout mirrors its spots)
  generate-skeleton-model.py          # deterministic skeleton (lanky archer with its bow) and skeleton_warrior (shorter,
                                      #   bulkier, empty handed: its dagger is the held item) .bbmodels (rigs from proportions,
                                      #   shared clips) and palette skins on the hell script's machinery;
                                      #   --check
  texture_folders.py                  # imported by the generators: a flat textures/blocks|items/<name>.png path reaches the file in its group
  generate-barrel-art.py              # the barrel's models (open, lidded) and tiles (staves, hoop, inside, rim, boards, powder, fuse)
  generate-provision-crate.py         # the provision crate's four tiles (slats, food, linen cloth)
  generate-chest-textures.py          # chest skins, embedded wooden skin and six matching block tiles per variant; --check
  generate-chest-models.py            # the upgrade ladder's chests, each a model of its own: .bbmodel, skin, static twin, tiles, kit sprite
  chest_upgrade_designs.py            # the seven chests it writes, as boxes and materials
  chest_model_kit.py                  # imported by it: ramps, materials, the box list and its bbmodel, skin and twin
  chest_designs.py                    # the 26 place chests' designs it paints: material, binding, emblem, dressing
  generate-small-critter-models.py    # deterministic firefly, butterfly, beetle and frog .bbmodels (authored 4x, drawn at the
                                      #   entity file's scale), clips, skins and the firefly's emissive mask, on the critter and
                                      #   hell scripts' machinery; listed in USER_TODO.md; --check
  generate-critter-models.py          # deterministic dragonfly, crow and deer .bbmodels (their own bone sets around the
                                      #   humanoid six, clips) and skins with cutout texels, on the hell script's machinery;
                                      #   models only, no mob class yet; --check
  generate-jungle-mob-models.py       # both stalker models, clips and coats, plus the venom spitter rig and clips
                                      #   (keeps the painted toad skin). Supports --check
  generate-garden-figure-model.py     # placeholder block models and tile of the statue a player places; USER_TODO.md; --check, --boxes prints its hitboxes
  garden_greens.py                    # the bush's ramp and the bush, sunflower and buttercup leaves every plant generator draws with (a library)
  garden_icon_art.py                  # shared relief artwork for open blossoms and puzzle icons
  generate-garden-puzzle-art.py       # Lost Garden buds, flowers, puzzle stones, plants, glow masks and icon sheet (supports --check)
  generate-garden-channel-art.py      # tiles and block models for the root channels, spring, basin and planter (supports --check)
  generate-quest-node-textures.py     # deterministic placeholder quest book node frames (circle, hex) and the check badge
  generate-fluid-textures.py          # every other fluid's spritesheet (water, restoring water, oil, mires, milk, latex, creosote, tannin) and water's caustic net
  generate-lava-texture.py            # the lava spritesheet (4x4-block frames: a melt layer and a rocks layer), lava.aseprite and lava_still.png
  generate-lava-bubble-texture.py     # the skin of the lava's bubbles (particles/lava_bubble.png): variants by shade, alpha the tear rank
  generate-electric-models.py         # their block models: connector, pole, dynamo, motor, furnace, batteries, lamps; USER_TODO.md
  generate-railway-art.py             # the railway's placeholder art: track and cart skins, drive and buffer
                                      #   tiles, the track piece and minecart bbmodels (see USER_TODO.md)
  generate-pyramid-map-icon.py        # the pyramid's map mark icon (ui/map/pyramid.png); USER_TODO.md
  generate-swarm-art.py               # the locust and scarab .bbmodels of the called swarms and the plague bow's sprite; USER_TODO.md
  generate-pharaohs-mask.py           # the Pharaoh's Mask: the worn model (models/armor, gold face, striped nemes, cobra, beard; skin
                                      #   embedded) and its icon from the boss's palette; --check
  generate-cave-mob-models.py         # deterministic shardling, sporeling and magmaborn .bbmodels (humanoid rigs, clips) and
                                      #   palette skins, on the hell script's machinery; listed in USER_TODO.md; --check
  generate-magma-elemental-clips.py   # writes the Magma Elemental's fight clips into its .bbmodel (re-runnable)
  build-magma-elemental-foot.py       # builds the tiers of melt under its skirt and the waist's core, from the skirt's own plates (re-runnable)
  generate-garden-boss-models.py      # deterministic old_bloom and antlered_one .bbmodels, clips, skins and glow masks;
                                      #   USER_TODO.md
  generate-forest-ent-model.py        # deterministic forest_ent .bbmodel, clips, skin and glow mask; USER_TODO.md
  garden_boss_kit.py                  # the garden bosses' palettes, painters, shapes and shared props (roots, boulders); not run by itself
  generate-volcano-mob-models.py      # deterministic cinder_knight and ashcaller .bbmodels and skins on the cave
                                      #   script's painters and clips (never runs it: some of its skins are hand-edited);
                                      #   USER_TODO.md; --check

  generate-skeleton-king-model.py     # deterministic skeleton_king .bbmodel (crowned rig with its club, clips) and palette
                                      #   skin, on the hell and skeleton scripts' machinery; listed in USER_TODO.md; --check
  generate-mold-models.ps1            # the twenty-two cast molds' block models under assets/models/block/, from their sprites' alpha silhouettes
  generate-sandworm-model.py          # deterministic sandworm .bbmodel, skin and fang sprite (placeholder art); --check
  generate-spell-sfx.py               # deterministic placeholder spell sounds (spell_cast/impact/fizzle.wav), --check
  generate-dungeon-strip-art.py       # placeholder icons of the HUD's dungeon strip (ui/dungeons/): an emblem a dungeon, the
                                      #   pieces whole, cracked and broken, the boss faces, the lock; USER_TODO.md
  generate-dungeon-map-icons.py       # deterministic placeholder map pin of the goblin hideout (ui/map/hideout.png, 9 colors);
                                      #   USER_TODO.md
  arcana_art_common.py                # shared by the generate-arcana-* scripts: the aspect color table, the five-swatch
                                      #   ramps, the ASCII pixel-map reader and the PNG writer
  arcana_emblem_brush.py              # the 32x32 brush the aspect icons are drawn with: shapes as texel sets, shading into
                                      #   a fixed ramp, the contour lit on one side
  generate-arcana-aspect-icons.py     # the 27 aspect icons (textures/arcana/aspects/), one small drawn object each, 32x32
  generate-dynamite-art.py            # the dynamite stick, its lit look and the spark's glow mask
  generate-edge-sheets.py             # grows raw stone and plank edge sheets from their middle tiles and previews the finished cobble sheets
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
  generate-particle-sprites.py        # the sprite particles' strips (textures/particles): shots, altar ritual, motes; USER_TODO.md; --check, --sheet
  generate-jungle-shrine-art.py       # strangler root, jungle waystone tiles, offering bowl and door bolt models and map icon; USER_TODO.md
  generate-wasp-art.py                # the giant wasp's model and clips, the stinger, paper and honey icons, the nest tiles and
                                      #   the four shaped nest block models, the honeyed icon; USER_TODO.md
  generate-wheat-field-art.py         # field_wheat, goldenrod and their far tiles seen from above (wheat_field_top, goldenrod_field_top)
  generate-tamed-map-icon.py          # placeholder tamed animal map icon (ui/map/tamed.png, a paw print); USER_TODO.md; --check
  generate-water-wheel-model.py       # the water wheel's 3x3 model (two rims, spokes, paddles) from existing tiles
  generate-waypoint-icons.py          # placeholder waypoint, death and spawn icons (ui/map/) and the flat pencil, X, share, list and grid glyphs
                                      #   (ui/icons/); USER_TODO.md; --check
  generate-bloom-scenario.py          # writes visual-examples/bloom.json: a setblock-built obsidian stage in the sky holding
                                      #   the lights, glowing plants, emissive blocks, lava and a waystone, with bloom on/off shots
  generate-frost-lands-art.py         # the frost wisp skin and glow mask, fur pelt tile, hearth stone and frost bolt sprites
  generate-fur-gear-art.py            # the yeti fur hood, cloak and snow boots: their worn models under models/armor (leather
                                      #   under rows of fur locks) and their icons; USER_TODO.md; --check
  generate-emissive-masks.py          # the placeholder emissive masks (blocks_emissive/, items_emissive/), each picked from
                                      #   its texture's own texels by a rule (warm, bright, vivid, bluish); USER_TODO.md; --check
  generate-grippy-gloves-art.py       # placeholder grippy gloves art: the items/armor/grippy_gloves.png icon and the worn
                                      #   models/armor/grippy_gloves.bbmodel (leather gloves' rig plus a slime fingertip
                                      #   cap and palm pad, embedded skin), all from texel grids; USER_TODO.md
  generate-player-shoes.py            # the character's shoe styles: data files, paints, models and their textures; stops on faces
                                      #   that would flicker; USER_TODO.md; --check
  generate-player-socks.py            # the character's socks and tights: data files, paints, models of cuffs and folds; USER_TODO.md; --check
  player_shoe_kit.py                  # the shoes' and socks' lofts, texel painting by position, texture packing, .bbmodel writing and fit
                                      #   check; writes nothing
  generate-trinket-art.py             # placeholder sprites of the least-used-material trinkets, weapons, quill arrow (and its model's skin) and quill; USER_TODO.md
  generate-silk-textiles.py           # the silk yarns and fabrics, and the fiber, warp and cloth tiles of silk and cloud wool on the wheel and the loom
  generate-spring-boots-art.py        # placeholder spring boots art: the items/armor/spring_boots.png icon and the worn model
  generate-workbench-upgrade-art.py   # the King's Jaw icon, the workbench_saw, workbench_wirecutter and workbench_side_jaw models (the plain bench
                                      #   halves plus elements) and their five workbench_* tiles; USER_TODO.md
  lowpoly_kit.py                      # shared by the fish, king crab, saddle, projectile, yeti, mummy, pharaoh and worn armor model generators:
                                      #   lofts, boxes and plates painted texel by texel, packed into one skin and saved as a .bbmodel with its
                                      #   clips and locators; writes nothing
  mob_rig_kit.py                      # on top of lowpoly_kit for the humanoid mob generators: ring shapes, mirrored limb parts, a keyframe
                                      #   Clip builder with events, planted-leg IK and the save that also writes the emissive mask; writes nothing
  eyelids.py                          # the lids of every mob that sleeps, added to a finished model of either generator family: geometry,
                                      #   paint in the skin's free room and the keys of the sleep clip; writes nothing
  desert_undead_art.py                # palettes and painters for the mummy, pharaoh and wearable mask; writes nothing
  generate-yeti-model.py              # deterministic yeti .bbmodel (three blocks tall, fur slabs, hand and boulder locators, ten clips)
                                      #   and its emissive mask; USER_TODO.md
  generate-mummy-model.py             # deterministic mummy .bbmodel (layered linen and five loose strip bones, one glowing eye, eight clips) and its
                                      #   emissive mask
  generate-pharaoh-model.py           # deterministic pharaoh .bbmodel (khopesh, crook, a breakaway mask on a 288 px skin, twenty clips with
                                      #   the throne pair) and its emissive mask
  pharaoh_props.py                    # the props of his fight, hidden parts of that model: obelisks, scarabs, sun disc, crook's hook; not run by itself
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
  generate-player-hair.py            # the player's 13 short and medium hairstyles (models/player/hair/*.bbmodel, data/look/hair/*.json),
                                     #   built from locks and tufts; refuses faces that would flicker; USER_TODO.md; --check, or style ids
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
  generate-garden-reward-art.py       # placeholder art of the Lost Garden's four rewards: the antler bow, vine whip, leaf glider and
                                      #   living staff icons, and the whip's, the glider's and the staff's models and skins; USER_TODO.md
  generate-banana-peel-art.py         # placeholder giant banana peel: its icon and the open peel's model, on lowpoly_kit; USER_TODO.md
  generate-ui-look-art.py             # the UI looks' sprite sheets (textures/ui/looks/): frames, slots, plates; draws bronze; SkinSheet; USER_TODO.md
  ui_look_kit.py                      # its shared parts: the lit height field, slots, running metal, the title's letters
  ui_look_oak.py, ui_look_steel.py, ui_look_magmasteel.py # the pieces of the other looks
  generate-ironbark-art.py            # placeholder art of the ironbark: bark, rings, leaves and fringe, seed; USER_TODO.md
  generate-whip-art.py                # placeholder art of the six whips: icons, handles, segments, knots and tips
  generate-grappling-hook-art.py      # placeholder grappling hook art: iron hook and grappling hook sprites, the hook and rope
                                      #   models and their skins; USER_TODO.md
```

Lantern sessions live in `OpenGLTest/src/Networking/ServerSide/LanternSessions.cs`; lantern interaction rules are covered by
`OpenGLTest.Tests/Interaction/LanternTests.cs` and the TCP tests in `ChestServerTests`.
