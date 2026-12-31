# Layout, part 1: src root through Farming

File tree of `OpenGLTest/` (part 1 of 4): the src root, App, Audio, Chunks, Config, Content, Core, Data, Effects, Entities, Farming. Grep it by file name.

```
OpenGLTest/
  VoxelEngine.csproj           # the game (net10.0); <None Update> rules copy assets/ to the output directory
  GlobalUsings.cs              # project-wide usings: VoxelEngine.Core and the Shader alias (see "Code organization")
  src/                         # the app entry and the core types only (Program, World and its phase/seed/load gate, BlockType)
    Program.cs                 # entry point and composition root: window callbacks, the components, the AppScreen
                               #   flow (Menu/Loading/Playing/Saving), the deferred open/save/connect and the world lifecycle;
                               #   the frame-order OnUpdate/OnRender orchestration
    World.cs                   # the composition root: owns Camera, ChunkManager, ChunkGenerationWorker, LodManager,
                               #   the simulations and the per-job components (BlockEditor, BlockPlacer, LeftClickAction,
                               #   RightClickAction, ThrowAction, SpellCaster, LocalPlayer, ClientMirror, WorldPersistence, MobDirector, WorldRenderer,
                               #   ...); runs Update/UpdateClient/UpdateLoading, the Loading phase and SaveAndDispose,
                               #   and holds the dedicated server's public facade (BreakBlockFor, TryUseSelected, ...)
    WorldPhase.cs              # Loading / Playing / Disposed
    WorldLoadGate.cs           # GL-free: when a loading world may play (ready sphere meshed, or timeout); load progress
    WorldSeed.cs               # the runtime world seed: Apply reseeds worldgen + resets caches/LOD edits; BeginWorld/EndWorld
    BlockType.cs               # runtime block record built from JSON, plus the per-id lookup tables
                               #   the mesher and gameplay read (ById, Emission, IsSolid/Occludes/...)
    App/                       # the app's components, built once by Program.OnLoad; they read the live world and screen through Program
      AppScreen.cs             # what the window is showing: Menu / Loading / Playing / Saving
      ChatInput.cs             # the chat's keys, submitting a line (a singleplayer command runs on GameCommands), the command
                               #   autocomplete (Tab, Shift+Tab, the per-frame SyncCompletion), the scenario chat op and the Tab
                               #   player list's names
      LocalCommandHost.cs      # singleplayer's ICommandHost: the local player, the world's clock, mobs and towers, chat announcements
      LocalCommandPlayer.cs    # singleplayer's ICommandPlayer: the camera, the world's inventory and LocalPlayer.Kill
      DevDiagnostics.cs        # the startup build line, the VOXEL_TIME read, the live debug flag (X, VOXEL_DEBUG), the X debug line
                               #   and the HUD's frame counter (CountFrame, ShownFps)
      SceneInput.cs            # the input while a scene holds the view (built by GameplayInput): nothing but the wish to leave it,
                               #   Escape or jump held
      SignInput.cs             # the sign's edit screen input (built by GameplayInput): opens on an empty hand's right-click, types,
                               #   DONE or Escape writes the sign (sent as SignWrite when connected)
      AmountMenuInput.cs       # the "how many?" popup's input (built by InventoryPanelInput): opened by a ctrl-click on a chest or
                               #   inventory row or Ctrl+Q, its slider, wheel, keys and buttons, the confirmed chest move or throw
      AmountMenuControl.cs     # the mouse and keys every "how many?" popup shares: slider, wheel, buttons, digits, confirm
      OrbTableInput.cs         # the orb table's screen input (built by GameplayInput): opens on its right-click, each press one
                               #   OrbTableMove, applied or sent as an OrbTable intent; closes when the table is gone or far
      OrbTableAmountInput.cs   # that screen's "how many?" popup: orbs put on or taken off
      ChestFilterInput.cs      # the magnifying glass's chest search input (built by GameplayInput): CONFIRM, CLEAR, Enter
      SideConfigInput.cs       # a pipe's side configuration and a machine's screen (built by GameplayInput): open on a right-click,
                               #   role and LINKED/CUT clicks applied (and sent as a SideConfig intent when connected), closes
      MachineScreenInput.cs    # fills a machine's screen from the world or the server's report each frame, answers its clicks
      StationToolsInput.cs     # a crafting station's window of tools (built by GameplayInput): opens on its crouched right-click, a
                               #   click takes a tool (applied or sent as TakeStationTool), closes when the station is gone or far
      FishingInput.cs          # the rod's input (built by GameplayInput): crouch + right-click opens the bait menu, a held
                               #   right-click winds up and casts, a click reels in, the reel minigame's buttons (sent as
                               #   FishCast/FishReel/FishInput/FishBait intents when connected)
      ForgeInput.cs            # a work station's recipe list input, and a smeltery's metal list (OpenMetals, PickMetal), (built by GameplayInput): open on its tool's right-click on a
                               #   stacked station (anvil, leather table), cursor and look capture, card clicks pick, the close
                               #   rules; connected, predicts and sends the Forge intent
      Book/GhostInput.cs       # the right-click that fixes the structure a held book outlines in the world or sets a big
                               #   machine's ghost down, and the left-click that puts the latter away
      Book/GuideInput.cs       # the guide pages' input: sections, search, entries, the plan's slider and turning, SHOW IN WORLD
      BookInput.cs             # both books' menu input: opens it when the hold asks (the Field Guide on any press), tabs, aspect
                               #   and spell picks, the study page's search, click and drag, the rename field, scrolling, the scan sounds
      GameplayInput.cs         # a playing world's per-frame polled input: key edges, hotbar, right-click chain, pause-gated world update, mining, middle pick;
                               #   frees the cursor while the chat is open (SyncChatCursor); saves a due F2 or scripted screenshot
                               #   (CaptureScreenshotIfDue)
      HostSession.cs           # the world this game hosts: start from the HOST page (remembers the port and UPnP choice in
                               #   GameSettings), the per-frame Tick, the chat's join line once, the pause menu's HostLines, Stop
      InputEvents.cs           # the window's mouse and keyboard events, routed to whatever owns them on the current screen, with the button press/release sounds (PointerOnButton); (a click on a chat link
                               #   suggests its command)
      CharacterInput.cs        # the mouse on the main menu's character page: presses, drags, releases, the wheel (built by MenuInput)
      FieldPointer.cs          # the mouse's side of text fields: a press places the caret, Shift extends, holding drags a selection (menu fields, the chat line,
                               #   [E] and chest search, the waystone screen's rename and search fields)
      TextFieldKeys.cs         # maps key events (and the Ctrl/Shift state and clipboard) onto TextFieldEditing for the focused field
      KeyRepeat.cs             # presses a held editing key (Ctrl+V, Backspace, Delete, Left, Right) again after a delay; stepped by
                               #   InputEvents each frame (KeyRepeatTests)
      InventoryPanelInput.cs   # the [E] panel's input: the filter chips, clicks on the inventory list, the right-click equip,
                               #   scrollbar, item search keys, creative buttons, hovered row, tooltip; scenario tab/row/search glue
      CraftingPanelInput.cs    # the side panel's input: page buttons, recipe search (keys, Up/Down, Enter), what a click on
                               #   the crafting list does, the craft and its intent, its tooltips and wheel
      RecipeStepsInput.cs      # the input of the steps popup a crafting row's [?] opens: flip buttons, wheel, tooltips
      RowDragInput.cs          # dragging a listed [E] row or a hotbar slot onto a hotbar slot, equipment slot, chest or the panel: press, per-frame lift, drop
      GroupInput.cs            # the group card's input (built by GameplayInput, used by the quest book and the map):
                               #   the GROUP button, create / join by code / leave sent to the server, the code field
      MenuInput.cs             # the pause menu's and shared settings page's input, and applying the window-level settings
      QuestBookInput.cs        # the [P] quest book's input (built by GameplayInput): the toggle, cursor and look capture, the
                               #   press that pans past the drag threshold or selects on release, the wheel zoom,
                               #   the page keys and list, and the jumps to a quest
      MapInput.cs              # the [M] map screen's input (built by GameplayInput): the toggle, cursor and look capture, the
                               #   press that pans past the drag threshold or presses CENTER / the minimap shape, the wheel zoom,
                               #   a creative right-click's teleport
      ScenarioUi.cs            # the app's IScenarioUi: lets a VOXEL_SCRIPT run open the [E] panel and the circle screen, pick a tab or row,
                               #   type a search, hold the pointer and drive the waystone screen, the anvil's recipe list, the chat, the quest book and the map screen
                               #   through the real input components
      WorldAmbience.cs         # the surface ambience, the rain bed, the open wind and the cave draft, the thunder, the glider's wind and the bosses' music (which the first two give way to), driven from the frame's lighting while a world plays, silenced on the menus;
                               #   starts the ambience decode once the first world's ready sphere has meshed
      LookDirector.cs          # which look the interface wears: the player's age or their pick, and the line that greets a new age
      LoadingCover.cs          # the loading screen over a playing world: advances its mosaic reveal, draws it, releases
                               #   what the reveal held
      BackdropCapture.cs       # the menu backdrop snapshot: once per pause-menu opening, reads the world frame before the UI
                               #   pass, shrinks it (BackdropImage.ForSaving) and writes the world's backdrop.png on a worker
      ScenarioMenus.cs         # a scenario's menu op: shows a main-menu page or the loading/saving screen in place of the world
                               #   (ShownScreen, read by Program's render), plays or holds the loading screen's reveal over it, opens the
                               #   pause menu, and can fill the menu with long sample entries
      ScriptedHost.cs          # the throwaway world a "hosted" scenario hosts
      ArcanaInput.cs           # the circle screen's input: open from the table, or the hold-a-staff toast; close on E/Escape or
                               #   a changed held staff; cursor and look capture; press, drag and release; the bind and
                               #   clear requests
      Navigation/              # finding the way, namespace VoxelEngine.App.Navigation
        WaypointInput.cs       # the waypoint popup's and list's input over the map screen (built by MapInput): the double click,
                               #   the rows' buttons, the wheel, typing, and taking a waypoint shared in the chat
        CompassPanelInput.cs   # the compass panel's input: the crouched right-click that opens it, a row's switch, saving the choice
        ClockInput.cs          # the held clock: the crouched right-click that switches its hands and its sun and moon disc
        RealmLookup.cs         # the realm a block of a loaded world lies in, for the waystone and waypoint lists
      WaystoneInput.cs         # the waystone screen's input: discover on a right-click, the popup, rename dialog and teleport list,
                               #   cursor and look capture, clicks, keys, wheel, the close rules, the trip request; connected,
                               #   opens on the server's answer and sends the rename and the trip intent
    Audio/                     # sound: the sfx library, mixer and manager, the surface ambience clips, the OpenAL output
      AmbienceManager.cs       # the surface ambience: random day/night clips, decoded once LoadClips asks, faded out underground and under water
      AmbienceScheduler.cs     # when the next ambience clip starts and from which pool (device-free, tested)
      RainAmbience.cs          # the rain loop: as loud as the eye's rain, faded by depth and through the clouds, muffled by sky light
      MusicDuck.cs             # how much of the ambience and the rain is heard under music: the fade out, the fade back in (device-free, tested)
      GlideWind.cs             # the wind past an open glider: an AmbientLoop, louder and brighter with the speed
      MuffledLoop.cs           # a 16-bit .wav looped through a stereo low-pass (the rain, the wind), and its reader
      BossMusic.cs             # plays the nearest fighting boss's track, decoded in the background, faded in and out
      MusicLoop.cs             # a decoded track going round without a seam; moves its loudness every sample
      MusicLibrary.cs          # the tracks under assets/sfx/music and their loops' lengths (tracks.json; MusicTrack)
      AudioDevice.cs           # the shared OpenAL Soft device and context (refcounted; natives for Windows, Linux, macOS);
                               #   asks for or forbids HRTF (SetHrtf, live through alcResetDeviceSOFT) and logs its status;
                               #   moves to the system's new default output (FollowDefaultOutput)
      AudioOutput.cs           # streams a 16-bit PCM IWaveProvider to a head-locked OpenAL source, refilled by AudioPump
      AudioPump.cs             # the one refill thread for every AudioOutput (starts with the first, ends with the last);
                               #   polls FollowDefaultOutput
      SfxLibrary.cs            # maps the loose .wav files under a folder onto sound groups (and names the
                               #   code-played ones: item_pickup, spell_cast, spell_impact, spell_fizzle, skeleton_rattle, skeleton_hit, skeleton_death, crow_hit, crow_death, crow_caw, duck_ambient, ui_press, ui_release, ignite_fail, fuse, sizzle, boar_hit, boar_death, boar_ambient, dire_boar_hit, dire_boar_death, dire_boar_ambient, goblin_hit, goblin_death, slime_hit, slime_death, slime_jump, slime_land)
      AmbientCallTimer.cs      # a randomized repeat timer for ambient calls (skeleton rattle, crow caw); Tick fires once per interval
      SfxManager.cs            # one-shot sound effects: Play mixes a clip centered through one AudioOutput, PlayAt
                               #   plays its mono downmix in 3D (SpatialVoices) against the listener SetListener sets
                               #   and Hold keeps a loop going there (HeldLoops)
      HeldLoops.cs             # the loops of what goes on sounding: one voice a group, eased in and out, held every tick
      Ambient/                 # what each side hears from the state it shows, and the beds under it
        AmbientLoop.cs         # one looping bed: a MuffledLoop on its own output, eased in volume and brightness
        OpenWind.cs            # the wind in the open: louder with height, storm and dust, gone below ground
        CaveAmbience.cs        # a cave's draft and its single drips
        Thunder.cs             # the clap after each lightning slot's flash, late and dull by its distance
        BodyStateSounds.cs     # status effects gained, ticking and gone, and the respawn cue
        FishingSounds.cs       # the cast, the bite and the reel of every line shown
        FireMobSounds.cs       # the scorchback's roll and crash, the firebolt's burst
        FellSounds.cs          # a felled tree: giving way, groaning and rushing while it falls, cracking where it breaks
        StationLoops.cs        # the loops of lit campfires and working alembics
        BookSounds.cs          # the codex and the guide: opening, closing, pages, the quill
      WorldVoices.cs           # ticks the sounds each side makes from what it shows: calls, mob voices, hums, ropes
      SfxMixer.cs              # mixes any number of overlapping 16-bit stereo 44100 Hz clips over a silent baseline, on a
                               #   world bus (muffled under water) and a dry interface bus
      UnderwaterMuffle.cs      # GL-free: the under-water muffle amount's easing, its gains and the low-pass coefficient
      LandingSfx.cs            # GL-free: a landing's volume from its fall and its group from the block or platform mob
                               #   under the feet; Sound plays it centered (own) or at the feet (server: queued)
      SoundFalloff.cs          # GL-free: a positional sound's distance gain and the earshot a server sends within
      SpatialVoices.cs         # the pool of OpenAL 3D sources positional one-shots and loops play on (the oldest
                               #   one-shot taken when full)
      FootstepSfx.cs           # GL-free footstep rules: when a footfall is audible, the mob stride accumulator
      Footsteps.cs             # plays the block-underfoot step group at the player's gait footfalls and each walking
                               #   mob's (Mob.TryTakeFootfall); raises FootfallTaken for anything following the steps
      BlockSounds.cs           # GL-free: a block's material from its hit group, and that material's place_/break_/land_/
                               #   insert_ groups, and its step_ group
      ButtonClickSounds.cs     # GL-free: the two halves of a UI button click, ui_press on the mouse button going down on one and ui_release on it coming up
      ItemUseSounds.cs         # GL-free: the group an item use plays by its action when the item names no use.sfx
      WorldSoundHooks.cs       # subscribes the world's event sources to their sounds (chest lids, door swings, the
                               #   a fuse lit or put out, slime hops, quern turns, a bellows' return), per side: seen locally or sent by the server
      WorldSounds.cs           # where a World's components send sounds (SoundEvent): played here, or on a server
                               #   queued for the players in earshot (see "World sounds")
    Chunks/                    # chunk storage and lifecycle, the column cache and column terrain, the light
                               #   query entities read (EntityLight); meshing, world sources and streaming below
      BlockIdMask.cs           # a fixed set of block ids as one flag per id, for the per-entry tests of a sweep over every loaded chunk
      BoxSweep.cs              # GL-free, state-free solid-box axis sweep every loose body shares (drops, explosives, falling
                               #   blocks, projectiles, goblins, slimes, debris): StepSize, OffsetAxis, IsColliding, MoveOnAxis
      BurningFluid.cs          # GL-free burning-fluid (lava) cell test over a box, behind MobLava.BodyInLava and
                               #   PlayerBodyProbe.InLava
      CellWriteHook.cs         # one world's raw-cell-write observer (Written), shared by every chunk its ChunkManager makes;
                               #   a server journals its own world's writes through it, never another world's
      IBurningCells.cs         # "is this block on fire" for code that holds only the chunks (ChunkManager.Burning; the world's
                               #   BlockFireManager): IsBurning and the body test Touches
      CellKey.cs               # packs a world block cell into one long (fluid and leaf-decay schedules, tree growth sets),
                               #   forwarding to ChunkKey's one 21-bit bit math
      Chunk.cs                 # one 16^3 chunk: the volatile reference to its id storage (ChunkBlocks), the per-block
                               #   state byte, the published light snapshot, the raw writers and edit API, save/network
                               #   snapshots, its WriteHook, and its GPU slices (UpdateMesh, MarkMeshedHeadless); GenerateBlockData,
                               #   RestoreFrom and GenerateMeshData forward to WorldGen/ChunkTerrainFill, ChunkRestore
                               #   and Meshing/ChunkMeshBuilder
      BlockWear.cs             # the damage of mined blocks left standing, per cell, forgotten a while after the last hit
      ChunkBlocks.cs           # a chunk's palette-compressed ids: Uniform (one id), Indexed (256-id palette + one index
                               #   byte per cell) or Direct (ushort per cell); one-way upgrades, FromDense compaction,
                               #   the single-writer lock-free rules, the thread-static DenseScratch
      ChunkCellCache.cs        # a simulation's per-frame cell access: the 16-slot chunk cache, TryGetCell, the raw Write
                               #   that queues the touched chunks, the MarkDirty batch; one instance per owner
      EditedCells.cs           # what a batch of cell writes leaves to remesh: the touched chunks and each one's light box, flushed once
      ChunkFluidQueries.cs     # the fluid surface, column-top and flow queries over the loaded cells (behind ChunkManager.GetFluid*)
      ChunkKey.cs              # packs a chunk position into one long, so the chunk
                               #   dictionaries hash one integer instead of three floats; the one 21-bit bit math, which CellKey shares at block scale
      ChunkManager.cs          # the chunk lifecycle and composition root: load/restore/stream-in/unload against a focus list
                               #   (unload only outside every focus's radius), saves of edited chunks, the world cell queries;
                               #   composes ChunkMeshScheduler, ChunkRenderLists and PlayerPlacedIndex and forwards their public members;
                               #   owns the world's CellWrites hook
      ChunkMap.cs              # the loaded-chunk table (ChunkManager.Chunks): a ConcurrentDictionary keyed on a packed ChunkKey long
      ChunkRenderLists.cs      # Renderable / TranslucentRenderable / ChestChunks / EmitterChunks swap-remove bookkeeping, the fade-in list, MeshVersion and VisibilityVersion (behind ChunkManager's forwarders)
      FightSealFilter.cs       # leaves a fight's slab (fightSeal blocks) out of a chunk's save copy
      ChunkRestore.cs          # rebuilds a chunk from a ChunkSnapshot (a save, a world source's map, a streamed chunk):
                               #   shares a Uniform storage, clones a compact one or recompacts an edited one, copies
                               #   state, recounts, surface floor, fluid frontier, publishes (behind Chunk.RestoreFrom)
      ColumnCache.cs           # the process-global column-data cache, its accessors and the column fill
      ColumnTerrain.cs         # one chunk column's terrain: heights, water levels, corner climate (warmth, wetness)
      EntityLight.cs           # GL-free world light query for entity draws (drops, pops, debris, the player, ...)
      EntityLightSample.cs     # sun and block light (each 0..1) one entity draw is lit with
      IManMadePointLights.cs   # the man-made point lights (lit stations) a world registers on ChunkManager
                               #   for the mob spawn searches' torch-safe ground
      IColumnSource.cs         # the seam a mesh build, the fluid-surface query and the pop/debris tint read
                               #   chunk-column terrain through (ChunkManager.ColumnSource): IsReady + TryGet
      PaletteSweep.cs          # every loaded cell holding one of a BlockIdMask's ids, walking only the SweptChunks index (power, pipes, machines)
      SweptChunks.cs           # ChunkMap.Swept: the loaded chunks that may hold a BlockType.SweptById block (a superset fed by the
                               #   storage, the raw writes and the table's set/remove, pruned by the sweep), so a sweep skips the ring
      PlayerPlacedIndex.cs     # the player-placed cells bucketed by chunk, the restored-placement queue and its adoption, the unload snapshot's placed indices
      Culling/                 # which chunks the camera's passes may skip, answered from flat arrays
        ChunkCullTable.cs      # box corner, flags and cave cell per Renderable chunk, tested eight at a time (FrustumLanes)
        ChunkVisibilityGraph.cs # the cave cull: the walk from the camera's chunk over the chunks' visibility sets, recording the positions a line of sight reaches
        MeshedChunkWindow.cs   # ChunkMap.Meshed: the meshed chunks' visibility sets, sky-light answers and IsShownInFull by position modulo 64, what the walk and the LOD cover read
      Meshing/                 # the mesh build: the greedy pass, the procedural emitters, the light volume and corner light
        CellBatchMesher.cs     # GL-free: meshes any TreeCell set with the real chunk mesher over scratch chunks
                               #   at their real positions inside an empty ring (DevStudio's TREES tab)
        CellMesher.cs          # GL-free: one cell's geometry exactly as its chunk draws it (the same resolve, padded snapshot
                               #   and VoxelEmitter, with its neighbors), cell-local; what the mining and placement pop draws,
                               #   or the block alone in the open (TryMeshAlone), what a broken one is cut from
        ChunkFaceTables.cs     # the mesher's per-face tables (neighbor/AO deltas, the AO neighbor table AONeighbors,
                               #   ShadeLut, SmoothLightDivisor) and the shared corner/UV helpers (BoxFaceCorners,
                               #   TiledUv, CropUv, VertexAO)
        ChunkLighting.cs       # the corner light queries over a build's light, and the build's 3x3 column terrain
        LightFlood.cs          # the light volume and flood (sky + colored lamps), as bits a level at a time; the sky cover rule (BT-10)
        ChunkMeshBuilder.cs    # the per-chunk mesh build: neighborhood resolve, padded snapshot, the light flood,
                               #   the greedy pass and the VoxelEmitter loop over the rest (behind Chunk.GenerateMeshData)
        ChunkMeshData.cs       # CPU-side mesh of one chunk (opaque + translucent lists, light snapshot, vents, flame points, visibility set)
        ChunkOccupancy.cs      # bounds of a chunk's camera geometry and which of their 4^3 boxes hold any, for the occlusion cull
        ChunkIndexRanges.cs    # where a chunk's opaque list parts lie and which index runs the camera, mirror and shadow passes draw
        FaceBucketEnds.cs      # the per-face-direction buckets of a chunk's solid part, and whether a bucket can face an eye
        ChunkVisibility.cs     # a chunk's face-to-face visibility set for the cave cull: the components of its open cells at mesh time
        ChunkMeshScheduler.cs  # the dirty set, the thread-pool mesh runners, the completed queue and budgeted upload,
                               #   the immediate remesh paths (behind ChunkManager.Update, MarkDirty, ImmediateRemesh*), the remesh
                               #   holds (HoldRemesh: a chunk kept on its mesh, e.g. a felled tree's until its falling copy is drawn)
        DirtyChunkPicker.cs    # which dirty chunks start building this frame: nearest-first walk past the scan cap, the capped scan,
                               #   and the meshing preconditions (six face neighbors, nine columns ready)
        MeshShortage.cs        # GPU memory too short for every near chunk: the nearest show, the farthest wait and are tried again
        RemeshPacer.cs         # far chunks that already show a mesh rebuild once per interval at most
        ThinWoodBite.cs        # the chop slit of a thin (node-and-tubes) wood cell: the bite box, box subtraction, emission
        SwingingCells.cs       # the cells of the doors that are mid-swing (thread-safe): out of the chunk mesh and the body sweeps until the panel arrives
        WoodDamage.cs          # the permanent chop damage per natural trunk cell (damage + first-hit side face) the mesher reads, and the damage -> slit depth rule
      ChunkMesher.cs         # the binary greedy pass, the biome-tinted cube face and model-tint helpers, and the box-face/quad primitives the emitters share
        FaceLight.cs           # a cell face's four smooth corner-light codes, bilinearly sampled by the procedural emitters
        FluidEmitter.cs        # a fluid cell's surface and side quads: order-independent corner heights, corner light, per-corner flow codes
        FoamFeet.cs            # where moving water comes down onto flat water, and which sides of it foam
        LeafStyle.cs           # the Leaves setting as the mesher reads it: fast and balanced cull leaf-vs-leaf and fill holes, only fast grows no fringe
        LeafFringe.cs          # the bushy canopy outline: the sparse quad in front of a fringe leaf block's outward faces, shared by both mesh paths
        GrassSkirt.cs          # the long blades hanging off a turf block's open sides: which sides, and the sloped quad both mesh paths emit
        TopSpread.cs           # blocks lying on the tops of the blocks beside them: which tops take it, and their quarters and overlays for both mesh paths
        FaceCluster.cs         # what grows out of a block's open faces (a gem's crystals, an ore's rocks): which faces grow it, its
                               #   emission for both mesh paths, and the item model's quads
        ClusterFrame.cs        # one side of a cell as the right-handed space its cluster grows in
        ClusterGrowth.cs       # rolls a cluster's pieces from its hash: a lead spike and its ring, or a few rocks
        ClusterPiece.cs        # one spike (a tapering shaft with a point) or rock (a squat frustum with a flat top), facet by facet
        ClusterShape.cs        # none, spikes or rocks
        ClusterReach.cs        # which chunks mesh their crystals and ore rocks: those near a focus; the bare ones are remembered and built again when one comes near
        SpikeFace.cs           # a face that grew crystals, packed, and the per-chunk sample of them the sparkles start from
        FringeDistance.cs      # the Leaf Fringe Distance option's levels and rule: a chunk draws its fins while its box is within reach of the eye, its spreading turf within a shorter one
        GreedyKey.cs           # the greedy pass's packed face key (id 0-15, AO 16-23, submerged 24, water surface 25-31): Pack, WithSurface and the decoders
        HotWaterCells.cs       # the mesher's hot-water reader: the padded snapshot plus the heaters (heatsWater blocks) within reach in the chunk below
        GreedyCells.cs         # the greedy pass's view of a snapshot: per-cell traits and light, which faces show as bit rows, a face's corner AO and light
        CellTraits.cs          # the one byte per block that view reads (BlockType.TraitsById): AO, passes light, occludes, greedy
        CubeFaceQuad.cs        # one plain cube face ready but for its place, plain or biome-tinted: what both mesh paths emit
        VertexQuad.cs          # the four vertices of a quad, by value
        MeshScratch.cs         # per-thread scratch buffers of a mesh build: the greedy pass, the neighborhood, the columns, the face corners
        ShadowCasterMesh.cs    # the depth-only shadow caster range: solid cube faces merged ignoring texture/AO/light, solid
                               #   sub-cell rectangles (tree wood, snow) coalesced, two-sided twins drawn once; the fins, then the spreading turf laid out as the camera range's tail
        BeamEmitter.cs         # a timber beam cell from the padded snapshot: body along its axis + a stub to each beam pointing at it
        PipeEmitter.cs         # a pipe cell from the padded snapshot: core + an arm per connection, capped except into a joined pipe or an opaque cube
        PaneEmitter.cs         # a pane cell from the padded snapshot: post + arms, no face between
                               #   connected panes, caps culled against a same-shaped pane above/below
        StackEmitter.cs        # the stack-block emitters: pebble piles, branch piles, layered snow
        TreeWoodEmitter.cs     # tree wood: a thin cell's node box, tubes and plugs; the beveled pixel-rim trunk shell (RimBoxes)
        VoxelEmitter.cs        # the one definition of how a cell looks: picks the cell's emitter by renderer or replays its
                               #   state's baked model (culling, AO, tint, sway, fringe, face clusters); run by the chunk build and CellMesher
        WaterSurfaceCodes.cs   # the 7-bit water-surface code a submerged face keys on (SubmergedSurfaceCode), its decode, BakedWaterSurface
      Sources/                 # where a world's terrain comes from: IWorldSource and its implementations (see "World sources")
        GeneratedWorldSource.cs # the default IWorldSource: ColumnCache.Get + Chunk.GenerateBlockData, byte-identical
                                #   to the path before world sources existed
        ImportedMapSource.cs   # an IWorldSource over a pre-built map folder (<world>/import/), worldgen outside it
        IWorldSource.cs        # where a world's terrain comes from (extends IColumnSource): GetColumn (a complete
                               #   ColumnData), Supplies, Fill(chunk); thread-safe, deterministic (see "World sources")
        SuppliedColumns.cs     # thread-static: the map columns whose rooted trees a fill beside an imported map skips
        TestWorldLayout.cs     # a profiling scenario's testWorld: void or flat floor, pad, biome, far LOD, natural mobs,
                               #   shapes, structures; parsed GL- and registry-free (dev-tools.md, "Test worlds and the perf lab")
        TestWorldStructure.cs  # one structure template a TestWorldLayout stamps: name, corner, quarter turns
        TestWorldShape.cs      # one block-filled box, sphere or vertical cylinder of a TestWorldLayout
        TestWorldSource.cs     # the IWorldSource over a TestWorldLayout: every column supplied, heights and water levels
                               #   read off its cells, no far LOD in a void
        WorldgenColumnSource.cs # the singleplayer/generated-server IColumnSource over ColumnCache; a server
                                #   with a custom world source uses that source, the client's is the ClientChunkStreamer
      Streaming/               # the chunk-generation workers, their shared scan frontier and the streaming foci
        ChunkGenerationWorker.cs # background threads creating chunks around every streaming focus (one
                                 #   ChunkScanFrontier per focus, served round-robin)
        ChunkScanFrontier.cs   # the shared resume point for the chunk-generation workers' closest-first offset scan (PERF_TODO C3)
        StreamingFocus.cs      # the published focus chunks (camera, or every connected player on a server):
                               #   an immutable array swapped only when a focus changes chunk
    Commands/                  # GL-free chat commands, shared by singleplayer, the server and a client's autocomplete (see "Chat")
      CommandNode.cs           # one step of a command tree: children tried in order, Handler, Permission (holds for the subtree),
                               #   MultiplayerOnly (a root's), Description, Syntax
      LiteralNode.cs           # a fixed word (a command, a subcommand), case-insensitive, with a root's aliases
      ArgumentNode.cs          # an argument: its IArgumentType and the name its value is read back by
      Cmd.cs                   # starts a literal step (Cmd.Literal)
      Arg.cs                   # starts an argument step: Word, Int, Number, Coordinates, Player, PlayerName, Entity, Item, Command
      CommandBuilder.cs        # the fluent extensions: Then (a possible next step), Executes, Requires, MultiplayerOnly,
                               #   Describe, Alias
      CommandDispatcher.cs     # the trees and the one walk over them: Execute (answers unknown, refused, a bad token or the
                               #   usage), Suggest (the completions for the word at the caret, and the usage), Usage, Visible
      CommandContext.cs        # a parsed line for a handler: Source, Get<T>, Self, Player (an online player), Reply
      CommandSource.cs         # who runs a line: name, rights, feet (the base of ~), Self, Host, Reply; Has/MayRun (a root
                               #   exists here and the rights allow it)
      CommandPermission.cs     # Everyone / Operator
      CommandException.cs      # a handler's refusal, answered as a system line
      ICommandHost.cs          # the world a command runs in: players, the clock, SpawnEntity, Towers, Announce, Operators
                               #   (null in singleplayer)
      IOperatorAdmin.cs        # a server's operator list as /op and /deop change it: TryOp, TryDeop
      ICommandPlayer.cs        # a player a command acts on: Feet, modes, Teleport, Give, TrySetModes, Kill
      Suggestion.cs            # one completion: what it inserts and what the popup shows
      CommandSuggestions.cs    # Suggest's answer: ReplaceStart, the ranked completions, the usage hint
      MobSelector.cs           # which mobs a command picks: a kind (or any) within a radius of a point (Matches)
      SuggestionRanking.cs     # filters and orders completions: prefix match, then a match inside, by letter-pair similarity
      GameCommands.cs          # Create: the dispatcher with every game command registered
      Arguments/               # IArgumentType (TokenCount, Syntax, TryParse, CouldStart, Suggest) and its kinds: WordArgument,
                               #   IntArgument, NumberArgument, CoordinatesArgument (x y z with ~), PlayerArgument (exact or
                               #   unique prefix), PlayerNameArgument (any name, online or not), EntityArgument (EntityRegistry),
                               #   ItemArgument (block/ and item/ pinned names, TryResolve; ContentItem), CommandNameArgument
                               #   (/help's), TextArgument (the rest of the line)
      Definitions/             # one class per command with its Register: HelpCommand, TeleportCommand (LineTo, the /tp a link
                               #   suggests), GiveCommand, SpawnCommand (LookSpawnPoint), TimeCommand, WeatherCommand, MistCommand, GameModeCommand, FlyCommand, KillCommand,
                               #   KillMobsCommand (/killmobs, alias /butcher), TamedCommand (/tamed summon),
                               #   LocateCommand (Tower, Volcano, Pyramid, Den, Ent, UndergroundJungle, Outpost, Railway, BasaltRuin, OilPool, SaltFlat, Mire, Garden, SkyHome, SkyHamlet: the linked /locate answers), ConquerCommand (/conquer lost_garden), SeedCommand (/seed: the world's seed, run where the world lives), OperatorCommands (/op and /deop,
                               #   multiplayer-only), SayCommand (/say, the server's own chat line), StopCommand (/stop, /quit: the server's terminal only)
    Config/                    # every tuning constant, one static class per domain (all const or static
                               #   readonly, read concurrently by every thread; namespace VoxelEngine.Config)
      RiverCountryConfig.cs    # the jungle's river country: where, rivers, fords, islands, shores, mud, plants
      BambooConfig.cs          # the bamboo forests: cell and chance, size, ground, culm density and height, ways through
      BeachConfig.cs           # the wide beaches: stretches, reach, profile, dunes, palm groves, ground props, /locate
      ShipwreckConfig.cs       # the shipwrecks: cell, chance, hull sizes, tilt, fit
      CoastConfig.cs           # the Dynamic coasts: shore band and noise, low cliffs, offshore feature sites and shapes
      BoulderConfig.cs         # the big lone boulders (Dynamic): cell and chance, sizes and giants, sink, facets, clusters,
                               #   prop gap, water depth, clearance, material patches and the verdict cache
      WheatFieldConfig.cs      # the wild wheat fields (Dynamic): cell, spots, size, outline, flatness, patches, trees kept
      BigWaterConfig.cs        # big water (Dynamic): big-river mask, width, valley and bed; pond islands; waterfall
                               #   cells, candidates, reach, drop, width, slot and the verdict cache
      FarmingConfig.cs         # farming: farmland's water reach
      DryingConfig.cs          # drying racks: the roof search, the air check, the crumbs of salt on a piece
      HeatConfig.cs            # hot metal: how long a cold piece takes to heat, its light
      FloraPushConfig.cs       # plants leaning away from bodies: how many bodies, reach, lean, press, easing
      ShoreConfig.cs           # the shore field and its waves: fade distances, budget, the size a body needs, weather swell
      FishingConfig.cs         # fishing: the line's dangle and sag, the cast, the lure, attraction and the bite, the reel minigame
      StationDisplayConfig.cs  # how stations show what they hold: the quern input's seat floor, the clay shaping's
                               #   lump and piece sizes, squash, hit settle time and bits
      SpireConfig.cs           # the funky spires: cluster cells and gates, form spread and footprint, horn, column and
                               #   crest shapes, ledges and lobes, water headroom, the fall's water search, chance and drop
      MegaArchConfig.cs        # the mega arches: cells, chance and size skew, pillar radius, span and lean, crown, roof
                               #   thickness, dome, width and rugged top, per-site variety (jitters, wander, lift, slope,
                               #   span rise and soffit, top profiles, leg joints), the spire leg, vines, water depth and
                               #   land spread
      ScorchConfig.cs          # the shattered scorchlands: strength ramp and fades, districts, fissures, plateaus,
                               #   craters, ridges, sinkholes, dunes, scars, the forms (shards, slabs, rocks), open air
      AltarRitualConfig.cs     # the tower altar's show: tablets, signs, idle motes, gathering, column, light, the arrival's burst
      AnomalyConfig.cs         # the worldgen anomalies: cells, chance, spot tries, spawn clearing, coast, open air,
                               #   and each kind's sizes (islands, ledges, pillars, needles, sinkholes, slots and
                               #   bridges, mushroom rocks, hollow hills)
      MonolithConfig.cs        # the rock monoliths: cells, chance, spot tries, spawn clearing, landmark gap, footprint,
                               #   ceiling and snow margin, group sizes, tower, fin and dome sizes, the sculpting
      LeaningRockConfig.cs     # the giant leaning rocks: cells, spot tries, flatness, the wedge's sizes, faces, cobble, companion
      DesertRockConfig.cs      # the desert rock formations: cells, chance, spot tries, desert weight, clearances, the
                               #   kind weights and each kind's sizes, the hollows' roof, the strata warps and region
      FunkyTerrainConfig.cs    # the funky terrain: mask frequency and thresholds, reach, lift, upper and lower
                               #   steepness, lattice, shape noise, cleanup sizes, drips, the soil cap and stone underside
      FrostTerrainConfig.cs    # the frozen wasteland's shape: frost weight ramps, zones, plains, spiky ranges, blocky
                               #   massifs, the cracks (cells, warp, mask, width, depth) and their water clearance
      ExtremeRangeConfig.cs    # the extreme ranges: seed offsets, region, warped spine, wall and dome, crest and crag
                               #   fields, wet and arid summits, face steps, bare and scree profiles
      RockTowerConfig.cs       # the rock towers: seed offsets and salt, region, cell and chances, karst climate gate,
                               #   highland and cordillera gates, wall, wobble, Dolomite and karst tiers, crown, apron, meadow
      WildMassifConfig.cs      # the wild massifs: seed offsets and salt, cell and chance, horn heights, radii, profile
                               #   exponent and spacing, lobing, warp, crags, terraces, fade, bare and snow-shed slopes, tarn
      CraggyRangeConfig.cs     # the craggy ranges: seed offsets and salt, cell and chance, body, cross section, ribs, ledge
                               #   paths, hollows, bare slope and green tops
      CliffProwConfig.cs       # the cliff prows: cells and edge search, the land a site needs, reach, root, tip, sweep, keel,
                               #   roughness, trees, path and water headroom
      TrailRangeConfig.cs      # the great and mid ranges: salts, cells and chances, bodies, summit ceiling, trail walk and grades,
                               #   carved and extruding stretches, roof, rim, snow line and cloud gap
      PassageConfig.cs         # the mountain passages: cell, scan, what a crossing must be, size, arch, broken walls, seal, turf
      FootShelfConfig.cs       # the foot shelves: cell, chances near a range and elsewhere, size, wall, grassy skirt, boulders
      SeaCliffConfig.cs        # the sea cliffs: region, plateau and foot, lean, notch and roughness, rubble, rock bands,
                               #   site cells, kind shares and each kind's sizes, the grotto glow
      DummyConfig.cs           # the training dummy: body, bout, wobble spring, sign text sizes and range
      CrumbleConfig.cs         # broken blocks' pieces: count and size, caps, life, launch, blast, bounce and friction
      FootprintConfig.cs       # footprints: default visibility and persistence, fade share, cap, print size and tint
      AudioConfig.cs           # ambience clip folders, volume, gaps and outdoor gate; the rain loop's fades and muffle; the sfx volume
      BlinkConfig.cs           # a character's blink: the gaps, how long the lids are half down and shut, the double ones
      BloomeryConfig.cs        # iron smelting: the bloomery's heat band, cold reverse rate, bellows landing heat, smelt time, the anvil's slack
      HighWaterConfig.cs       # high water (Dynamic): river level grid, margin and step, river falls, tarn rim and flatness
      HudConfig.cs             # selection outline and pulse, hotbar name fade, pop and flash, the loading screen
      LoadingMosaicConfig.cs   # the loading screen's mosaic reveal (length, tile size, batch shares, a tile's time and offset) and the snapshot's
                               #   sizes and blurs for the menu and the loading screen
      GraphicsConfig.cs        # the recommended-preset thresholds: VRAM, core and RAM per tier, the integrated GPU's cap
      GroundCoverConfig.cs     # Dynamic ground cover: meadow grass field and shares, flower clump field, kinds and sunflower share,
                               #   cliff vine drop, chance and strand length
                               #   and the machine it needs, the tier for an unknown GPU
      UiConfig.cs              # the menus' and panels' feel: hover ease, press depth, drop shadow, scroll fades and scrollbar,
                               #   wrapped text's line spacing and shrink floor
      LiquidBarConfig.cs       # the HUD liquid bars (mana, stamina): art pixel, flow speeds, edge glow, motes, drain ghost
      RarityStyleConfig.cs     # the rarity chrome's per-rarity layer strengths (opacity, wash, glow, sheen, sparkle,
                               #   pulse depth) and its shape and motion knobs; Common all zero
      JuiceConfig.cs           # landing and footstep dust, slime splat, hit sparks, death poof, blast shake and
                               #   push, falling-block dust, lava steam, tree thud, tower collapse, splashes, tool shatter, pickup
                               #   sparkle, low-health vignette, damage arc, surfacing droplets
      LanternConfig.cs         # eight fuel slots, slime duration ratio and raised hanging carry pose
      LightingConfig.cs        # alpha cutoff, atlas anisotropy, light spread, shadow cascades, point and fire
                               #   lights, fog, tonemap exposure, eye adaptation
      LodConfig.cs             # the far LOD from real blocks: cell solidity thresholds, the scanned band, scanner pacing
      ManaConfig.cs            # the mana pool: start max, growth per known part and its cap, the refill time
      CommandConfig.cs         # chat command tuning: /spawn's look reach and miss distance, /killmobs' widest radius
      CombatConfig.cs          # combat tuning: the stamina pool (max, refill per activity, sprint drain, spend pause, jump cost,
                               #   exhaustion), the guard (raise cost, front cone, blocked shove, guarded walk)
      WhipConfig.cs            # whips: the hold's and lash's times, the early damage share, aim margin, shove, how the lash hangs and rolls, volumes
      MapConfig.cs             # the map: the cave slice's roof probe, step and depth, the layer switch hold, the scan radius and
                               #   budget, the tile cap, the relief and depth shading, the minimap's size and scale, the map
                               #   screen's zoom range, the pin sizes
      QuestConfig.cs           # the quest toast's timing and size; the quest book's grid step, node and gateway size, zoom range, drag threshold, page list
      CircleCastConfig.cs      # casting spell circles: the forms' numbers (spray, boulder, beam, plain bolt), the traits'
                               #   (burn, chill, soak, heavy, push), the stream puffs, the bodies' wire range, the hint's cost words
      FormFlightConfig.cs      # the spikes, jet, gust, vines, chain, lance and volley forms' numbers, the bodies kept
                               #   per caster, the big-mob hold share
      TraitEffectConfig.cs     # the root, chain, leech, stick, linger, cloud, split, wither, encase and skyfall traits' numbers
      SpellChargeConfig.cs     # charging a spell: the tap and full times, what a full charge adds and costs, the orbs
      FieldFormsConfig.cs      # the field forms' numbers: singularity, bubble, slam, pane, maw, pulse, spirit, and their drawing
      FieldTraitsConfig.cs     # the pull, lift, bounce, repeat, devour, phase, seek, glow and blind traits' numbers
      SelfCastConfig.cs        # casting on yourself: durations, the air lift, blood and leech trades, warming and cooling,
                               #   storm, hunger, the drop draw, the ping, the spirit, the pane, the zone, the wrap, the glow
      BarrelConfig.cs          # the barrel: the ml of one source of a world fluid, how a part of its powder shrinks its blast
      ArcanaConfig.cs          # the arcana: the recipe keep (crafting loss), aspects shown per thing, orb capacities, the
                               #   ring size, the greater heart's cost and power factors, health per mana, the stat floor,
                               #   a spell name's length
      SpellConfig.cs           # spell recipe rules: when complexity starts to fizzle, the chance per unit and its cap;
                               #   the staff slot cap and the cast cooldown (CastCooldownSeconds)
      WildlifeConfig.cs        # the wild animals: their budget and spawn ring, species weights and groups, gaits,
                               #   the deer's and the boars' bodies, speeds and temper
      BearConfig.cs            # the bears: spawn weights, a BearTuning per species, the swipe and the slam, its effects
      PandaConfig.cs           # the panda: body and pace, spawn weight and group, how far it is called home, its call
      YetiConfig.cs            # the yeti: spawn weights, body, temper, the swipe, slam, boulder and roar, its effects
      FrostMobConfig.cs        # the frost stalker and the frost wisp: spawn weights, packs, pounce, bolt and warmth drain
      FreshwaterFishConfig.cs  # the trout and the catfish: spawn weight, body, cruise, hover band, water depth, school
      KingCrabConfig.cs        # the King Crab miniboss: spawn weight, body, gait, notice, pinch, slam, guard
      TamingConfig.cs          # taming and riding: the feeding calm and the grudge, the lure distance, following, parking,
                               #   the mount reach, the ride's accelerations and gravity, the server's ride slack
      SpawnBoostConfig.cs      # the spawn boosts: the place judge's cadence and radii, each boost's interval, headroom, ring and group
      MagmaElementalConfig.cs  # the Magma Elemental's body, stations, phases, timings and every attack's reach and damage
      GardenBossConfig.cs      # the Lost Garden's bosses: bodies, hearts, damage by side, pace, every attack's tell and reach, the boulder fall
      GardenDeathConfig.cs     # the garden bosses' ends: when each part of the two scenes runs, their colors, dust, plants and spirit
      ForestEntConfig.cs       # the forest ent: where one stands, who raises it, its body, pace and every attack's reach
      EntDeathConfig.cs        # the forest ent's end: when its crown turns, its eyes go out, moss takes it and it comes apart
      GaleraptorConfig.cs      # the galeraptor's body, flight, turns, enrage and every attack's tell, reach and damage
      HazardConfig.cs          # mobs keeping out of harm: the look ahead, the search's reach and budget, following a way round
      FireConfig.cs            # block fires: the wood and kindling burn defaults, the fire tick, spread chance, tries and vigor,
                               #   the caps, rain's douse and spread factors, the spark, and the look's budgets (lights, embers, draw reach)
      CharcoalConfig.cs        # the charcoal pile: size and gap limits, smolder, grace and burn times, check cadence, smoke
      ExplosionConfig.cs       # blasts and lit fuses: loot, chaining, the budget a frame, a stick's flight, look and sound by radius
      MilkingConfig.cs         # milking: the reach, the dry line, the spurts of the stream
      CompanionConfig.cs       # the pet mouse: how far it roams and fetches, whose drops it leaves, catching up, its bait
      TappingConfig.cs         # rubber tapping: the drain rate, the dry line a hole must refill past, the drips, their sound, the spout
      MineralConfig.cs         # the black-powder minerals: saltpeter patches (dry caves), magnetite batches (deep caves), sulfur crusts,
                               #   mounds and hell pockets
      MobConfig.cs             # mob caps and shared mob rules (flight's probes, arrival and wander rise), layer difficulty, hell and sky mobs, slimes, goblins (flee, dodge, pack, torches, notice
                               #   pip, cave weights), the cave mobs and their depth tier, healthbars, damage numbers, the realm layer
                               #   difficulty step
      NetworkConfig.cs         # multiplayer cadences, movement, edit and intent rules (the attack and cast slack),
                               #   timeouts, LOD streaming
      NightVisionConfig.cs     # night vision: its least light, fade and the green view's ramp, lines, grain and edge
      ParticleConfig.cs        # falling leaves, mining debris, campfire, lava and torch embers and smoke, bubbles,
                               #   spring steam, the cave biome motes (CaveMote*)
      PlayerConfig.cs          # break overlay, camera and swing feel (sprint FOV, strafe tilt, hit-stop, throw
                               #   zoom), water depth states, lava speed, throws, slime block, sink blocks, bandage
      PostProcessConfig.cs     # biome grade, damage fringe, underwater wobble, FXAA, contact AO, godrays, sun dazzle, lens flare, GPU timer
                               #   gate
      PyramidConfig.cs         # the desert pyramids: placement, the stepped shape and dune, the dungeon grid, levels and
                               #   rooms, the traps' timing and harm, the manager's scan
      PyramidMobConfig.cs      # the mummies (inside and on the desert's surface) and the pharaoh: health, blows, lunge,
                               #   rise, a pyramid's own harder ones, the curse, stagger, the mask's phase, the boss bar
      PharaohMovesConfig.cs    # the pharaoh's moves: every blow, size and time of them, the ward, his patience
      PharaohFightConfig.cs    # the fight for the burial chamber: its scene's shots and timing, the slab's slide, its end
      SaveConfig.cs            # autosave, save writer retries and shutdown, teardown joins and drain, entity restore
      ScorpionConfig.cs        # the giant scorpion: body, pinch and sting, desert cave and surface spawn chances
      GardenMobConfig.cs       # the Lost Garden's room mobs: cap and despawn, then per kind body, wake radius, blows, shots,
                               #   charge, drift, and the chips and shakes of their show
      GiantScarabConfig.cs     # the giant scarab: body, snap, horn charge and its throw, the shell's arc, cave and night surface spawns
      WaspConfig.cs            # the giant wasp, its nests and buzz, and the insects' home: spawns, danger, nests hung
      RaptorConfig.cs, PterodactylConfig.cs, TriceratopsConfig.cs  # the dinosaurs: body and pace; the pack, the ring, leap and
                               #   bite; circles, ledges and the dive; temper, charge, crash and ram
      TRexConfig.cs            # the T-rex: when one comes, its sleep, pace, blows, hold, stones, rage, what it tramples and its show
      JungleShrineConfig.cs    # the jungle shrines: the square, how ways are tried, the puzzle and the doors, the simulation
      TrapConfig.cs            # the dart and spike traps of the pyramids and the jungle shrines: tell, speed, damage, rearming
      DinosaurSpawnConfig.cs   # where and how many dinosaurs turn up in the underground jungle
      SkyMantaConfig.cs        # the sky manta: body, circles and a group's spacing, beats and glides, bank, flight when hurt, spawns
      CloudSheepConfig.cs      # the cloud sheep: body, bounds, the slow fall, fear, herd, wool and its regrowth, herd spawns
      ShrineFoxConfig.cs       # the shrine fox: watching, stages, the cache, its trail, its spawn clock and ring
      VultureConfig.cs         # the vulture: soaring flight, carrion and how long it lasts, whom it watches and dives at, its blows
      SandwormConfig.cs        # the sandworm boss: chain, burrow, breach, air and dash numbers, contact, the sand and quake effects
      SwarmConfig.cs           # the called locusts and scarabs: caps, bites, reach, lives, speeds, wire rate, how they are shown and heard
      SandwormStandConfig.cs   # its stand: when, the column, its attacks, the damage it takes; the rhythm of the hunt
      ShrapnelConfig.cs        # the bone shrapnel: the charm's weaker default burst, the factor a worn charm raises a
                               #   blade's own by, the fragments' life, speed, gravity and launch spread, the live cap
      SimulationConfig.cs      # fluid tick, tree felling, reactive growth, leaf decay, ash, saplings, the heatsWater reach limit
      CampfireConfig.cs        # how a campfire's burning stick chars and crumbles
      KilnConfig.cs            # the kiln's share of a campfire's cooking time
      SignConfig.cs            # signs: lines, characters, the most kept, how far and how big the writing draws
      SkyIslandBodyConfig.cs   # a Dynamic world's organic sky islands: size tiers, spacing, body noises, keels, pockets, lakes, caches
      SkyGroundConfig.cs       # a Dynamic world's sky ground: soil and flanks, woods, trees, plants, ponds, balancing stones
      SkyCaveConfig.cs         # the caves in the large sky islands: which have them, the rock kept, kinds, openings, what is in them
      SkyWonderConfig.cs       # the strange islands: how often, the hollow's room and garden, the grove, the waterfall
      HangingPlatformConfig.cs # the platforms hung under islands: how often, tries, strand and climb limits, wear, chests, calm, the waystone terraces
      SkyHomeConfig.cs         # the sky people's homes: cells, shares, tries, foot and path limits, the hamlet, the foxes' draw
      SkyHarvestConfig.cs      # the sky's wild harvest: millet and tea clumps, lantern pods
      SkyIslandConfig.cs       # the sky layer's worldgen (L-12): island zones (Zone*: cells, sizes, tiers, gap),
                               #   Legacy islands (Island*: cells, radii, dome, taper, stalactites, the flora headroom),
                               #   the sky biomes and their flora (L-13: SkyBiome*, Meadow*/Frost* rates, vines,
                               #   the tree cells and chances) and the cloud sea (CloudSea*: its band from
                               #   SkyConfig.SkyCloudSea*, cover and detail noises)
      BellConfig.cs            # a rung bell's swing (length, cycles, lean) and how soon it can be struck again
      DoorConfig.cs            # the side-hinged doors' swing: its length and the per-tick push cap
      IgniteConfig.cs         # the spark-striking items' tuning: a missed strike's short wait as a fraction of the item's useDelay
      ScytheConfig.cs          # the scythe's swing: its length, targets, shove, hit-stop and where an unaimed harvest is centered
      SpiderConfig.cs          # the giant spider, the broodmother and the spiderling: body, bite, cave and surface spawn chances
      CaveLifeConfig.cs        # the scattered cave dressing: web clusters and cover, vine reach and rates, loam depth,
                               #   accents and plants, ice regions, glow mushroom patches, tall formations
      CrateConfig.cs           # the crates worldgen leaves underground: the cave floor chance, the boost near an
                               #   outpost, stacks and askew lids, the depth tiers of the mix, the outposts' ore crates
      UnderJungleConfig.cs     # the underground jungle: halls and ways, floor, roof, pillars, water, light, plants, trees
      FossilConfig.cs          # the dinosaurs' bones in the rock: how often, where, whose
      MuseumConfig.cs          # the museum pedestals: sweep, aim, plate and draw ranges, the outline, sounds, dust
      ElectricConfig.cs        # the electric networks: a wire's reach, sag and cost, the sweep and balance paces, the shock,
                               #   the lamps' levels
      RailConfig.cs            # the railway: gravity along track, friction and drag, top speed, pushes and brakes, drives,
                               #   end-of-track tipping and buffers, the seat, cart hits and the chest cart's slots
      PowerConfig.cs           # the power networks: turns a second, a crank's spin, the sweep pace, the longest network
      PourConfig.cs            # a crucible's pour on the body: lowering and tip timing and angle, the hold point, the bow, the stream's look
      PipeConfig.cs            # the pipes: the item and fluid transfer paces, items per transfer, the longest network
      BookConfig.cs            # the Codex Arcana: scan and short-click seconds, the undo pace, mob reach and server slack, the
                               #   moments' thresholds, the page's ink share, turn, burst and corner timings
      ArcanaWorksConfig.cs     # the arcana works: glass capacity, smelt time, input cap, gas transfer pace and units, the
                               #   orb table's caps, its infusion's grace and bubbles, the stir's swirl, the drawn gas's ease
      MachineMotionConfig.cs   # the machines' moving parts: the hammer, stamp, bellows and press strokes' shares, the catch-up limits
      MachineConfig.cs         # the powered machines: a machine's input cap, a mechanical bellows' stroke pace and press
      OutpostConfig.cs         # the abandoned outposts: cell and chance, hall size and cover, props, huts, gallery
                               #   length and frames, prop and rope drops
      RailTunnelConfig.cs      # the underground railways: the outposts' lead shares, station and link chances, the level,
                               #   cover, grade, the bore, frames and lanterns, collapses, webs and carts
      SpiderDenConfig.cs       # the spider dens: cell and chance, cavern size, cover, warp, cracks, web and bone density
      IglooConfig.cs           # the igloos: cell and biome chances, hall, tunnel, side dome and cellar sizes, the fit
                               #   rules, decay shares, the dweller's wake range and respawn
      StatusEffectConfig.cs    # status effects: the duration scale cap, the block writer's reach and write caps,
                               #   the mob tint strength, the particle emitter cap and rate
      SkyConfig.cs             # day length, sun and glare, sky dome, stars, moon, moonlight, aurora, clouds, wind,
                               #   the sky-island cloud sea (SkyCloudSea*), the realm layer fog (HellFog*, SkyAltitudeTint),
                               #   the cave biome atmosphere (CaveFog*, CaveAmbient*)
      AtmosphereConfig.cs      # the surface biomes' own air (one SurfaceAtmosphere each) and the shared mist's tuning
      WeatherConfig.cs         # the dynamic weather: spell length and chances, overcast/storm sky, sun and cloud shares,
                               #   heavy-weather fog and mist, lightning, the falling rain/snow/dust and their roof map
      WeatheringConfig.cs      # snow building up and melting: the weather draw, settle chance, cap and drift step, fire
                               #   melt reach, the sun's thaw
      StreamingConfig.cs       # view radius, per-frame mesh, dirty and scan budgets, thread counts, LOD build and
                               #   upload budgets, loading budgets and gate
      LilyPadConfig.cs         # lily pads: how far under a pad a body passes through it, the rise that spares it, the fall that goes through
      LedgeConfig.cs           # the ledge climb: grab reach and facing, hang height, climb and slide speeds, drains, server slack
      GardenConfig.cs          # the Lost Gardens: how often and where, the plate, the hill, the tree, the floors' depths, the boss hall,
                               #   light spacing, the nooks and puzzles, how one is found
      GardenStatueConfig.cs    # the garden's statues: head turn rate, the gift's size and motion, tremor, breaks, draw distance
      GardenPlayConfig.cs      # playing a Lost Garden: gate and vine times, key reach, the fights' waves, the floor's scene
      SceneConfig.cs           # a scene's cut time, bar height and the hold that skips it
      TowerSceneConfig.cs      # the end of a tower's forcefield: the shots, when the altar fires, the dome goes and the tower trembles, beam, motes, light, dust, sounds
      GrappleConfig.cs         # the grappling hook: flight and return speeds, cooldown, shortest rope, reel and
                               #   extend rates, swing push and drag, substep, release hop, line-cut time, server slack
      GlideConfig.cs           # the glide: look angles, speed, sink and turn rates, bank, a parachute's steering, reopen rest, the server's slack
      StumpConfig.cs           # the log standing on a tree stump: size, reach on the stump's top, wobble length, tilt and blow gap
      SwimConfig.cs            # swimming: stroke time, paddle and boost speeds, the speed cap, glide drag and paddle pickup,
                               #   backing share, the surface dive pitch and the dive heading share
      SurfaceShadingConfig.cs  # per-tile shader terms (ore, snow, leaf backlight, grass shimmer, sand ripples, ice,
                               #   glass, wet albedo, lava, oil), biome tint palette, LOD sky exposure, leaf sway
      DesertConfig.cs          # the desert life zones (life field, dead/lively ramps), dune ridges, red ground, lively cover and skeletons
      OilPoolConfig.cs         # the desert oil pools: cell, chance, clearances, the bowl's shape, the tar stain and rim dressing
      LavaBubbleConfig.cs      # the lava's bubbles: how often, how big, how long, their drops and their sound
      MireConfig.cs            # ground a body sinks into: the calm share, climb, jump and drag, drops, its sounds and clods
      MirePitConfig.cs         # the natural quicksand and deep mud pits: chances by biome, size, depth, clearances, finds
      SaltFlatConfig.cs        # the desert salt flats: cell, chance, the pan's size and bank, the share of columns with a lithium crust
      ChamberConfig.cs         # the cave chambers: site grid, chance by depth, dome sizes, links, passage sizes, field
                               #   warp/detail/roll
      ChamberFormConfig.cs     # the chamber landforms: themes per size, forms per area, clear floor, pillar proportions
      WetlandConfig.cs         # the swamps and mangroves: province, coast and lowland ramps, hummock profile, mud, flora
      WaypointConfig.cs        # how many waypoints a player keeps, their coordinate bounds, the double click's time and reach
      WaterFoamConfig.cs       # the foam at the foot of falls and streams: caps, reach, rates, throw, tint
      WaterRenderConfig.cs     # reflection and its reuse, waves, refraction, absorption, caustics, underwater rays
                               #   and fog, flow, foam, glitter, SSR, deep-water fog, LOD water sheet
      UplandsConfig.cs         # the double hills (stacked tiers), the earth pillars (fields, shape, strata, tree clearing, alcove), the hill
                               #   outcrops and the lifted land (cells, sizes, lift, tier, fades, rim soil)
      KarstConfig.cs           # the karst islets: sea and lake clusters, islet sizes, rise, dome, tilt, tier, notch, water gates
      WorldFeatureConfig.cs    # pebbles, flowers, foliage, cotton and the scenery generators
      WorldgenSwitches.cs      # VOXEL_WORLDGEN_OFF: the worldgen *Enabled flags, read once at startup, for perf runs
      WorldGenerationConfig.cs # the seed and every worldgen knob: terrain, water levels, biomes, snow and ice, ores,
                               #   lava, ravines, caves, worms, islands and archipelagos (Island*, Archipelago*),
                               #   tree placement, worldgen cache sizes, and every realm layer Y band (Barrier*,
                               #   Hell*, CloudSlab*, SkyIsland*, ordered by LayerBandTests) with
                               #   the barrier's patch noise (BarrierEnabled, BarrierPatchFrequency) and the hell
                               #   caverns (HellEnabled, HellNoiseStride, HellCavern*, HellEdge*, HellOpenThreshold*,
                               #   HellLava*) and biomes (HellBiome*, HellAshlands*, HellFungal*, HellPool*,
                               #   Hell*SkinBlocks, HellEmberCrystalRate, HellMagmaFloorRate) and flora (HellVine*,
                               #   Hell*VineRate, HellGlowFernRate, HellEmberBloomRate, HellTree*), and the solid
                               #   cloud patches (CloudPatchesEnabled, CloudPatchFrequency, CloudPatchThreshold,
                               #   CloudPatchCoreValue, CloudPatchDetailFrequency), and the cave biomes
                               #   (CaveBiome*, CaveEcho*, CaveDeep*, CaveSubBiomeFrequency, Cave*AccentRate), their
                               #   shape (CaveShapeScale*, Cave*CheeseBoost, CaveMagmaCavernBoost, CaveFungalTunnelBoost,
                               #   Cave*WormRadiusFactor), the Y-band ores' cave richness (*CrystalShift, *FungalShift,
                               #   *EchoShift, *MagmaDeepShift beside each ore's threshold) and the exclusive cave ores
                               #   (CaveOresEnabled, CaveAmethyst*, CaveJade*, CaveCinnabar*)
    Content/                   # the data-driven content pipeline (ContentRegistry) — see "Content" below
      ContentRegistry.cs       # the static facade: owns the content tables, assigns ids, runs Load / BakeModels /
                               #   Reset in order and serves the public lookups (RequireBlock, recipes, tags, ...)
      ContentFiles.cs          # the one JsonSerializerOptions, JSON file listing and reading, name -> id resolution
      HotMetals.cs             # the hot form of every metal piece, made at load: cold <-> hot ids, the reheat recipes
      PaintedTiles.cs          # the colored icon tiles made at load from a biome tint's gray ones (`paints`, `itemColor`)
      EdgeSheets.cs            # the 3x3 block textures (`edgeSheet`) and the atlas names of their tiles
      EntityLoader.cs          # data/entities -> EntityRegistry (hp, loot table, the parsed .bbmodel, the held item)
      TamingParser.cs          # an entity file's "tame" and "mount" objects -> TameSpec and MountSpec
      VoiceParser.cs           # an entity file's "voice" object -> EntityVoice, checked against the model's clips
      MilkParser.cs            # an entity file's "milk" object -> MilkSpec
      ItemLoader.cs            # data/items -> ItemRegistry (use, tool, display, spritesheet); the item-use check
      BowParser.cs             # an item's bow object -> BowProfile (ammo, speed, damage, the string's tips in sprite texels,
                               #   a volley's arrows, spread and pin)
      SwarmCallParser.cs       # an item's hitSwarm or bow.swarm object -> SwarmCall
      ThrowBoltParser.cs       # an item's throwBolt object -> ThrowBolt
      BladeParser.cs           # an item's blade object -> BladeHold (the grip texel, the sharp side, a flipped hold)
      RodParser.cs             # an item's rod and bait objects -> RodProfile (cast speed, line, the held model's tip) and BaitProfile
      WhipParser.cs            # an item's whip object -> WhipProfile
      GrappleParser.cs         # a grapple-slot item's equip.grapple object -> GrappleProfile (reach, reel speed, models, strike), checked against the slot
      PetrifiedParser.cs       # an item's petrified object -> PetrifiedForm (an item, a mob or the garden key), checked
      GlideParser.cs           # a glider's or parachute's equip.glide object -> GlideProfile (mode, speeds, sinks, model), checked against the slot
      FistsParser.cs           # a gloves item's equip.fists object -> FistProfile (bare-fist damage, undead share, block share, onHit), checked against the slot
      PassiveParser.cs         # passive objects (equip.passives, a blade's onHit, equip.fists.onHit) -> GearPassive, with their refusals
      ExplosiveParser.cs       # a block's or item's explosive object -> ExplosiveProfile (radius, damage, fuse, lit sprite), with its refusals
      ExplosiveProfile.cs      # what an explosive goes off as
      ThrowModelParser.cs      # an item's throwModel object -> ThrowModel (the flight-only shape and how it turns), with its refusals
      VesselLinkResolver.cs    # resolves the items' liquidForms and emptyForm names to ids once every item is loaded
      TagLoader.cs             # data/tags -> the tag sets; warns on a tool tag no item provides
      TreeSpeciesLoader.cs     # data/trees -> TreeSpeciesRegistry (TreeSpeciesCompiler) and the pixel-rim table
      Blocks/                  # block-side enums and resolved tables (renderer, attack, use, biome tint faces)
        BlockRenderer.cs, AttackPattern.cs, ItemUseAction.cs  # geometry/attack/use enums
        BlockActivation.cs     # whether a block does something on a right-click, from its data; a held block never places
                               #   against one unless crouched (RightClickAction's use-before-place rule)
        BiomeTintFaces.cs      # a block's resolved biomeTint: palette + per-face base/tinted tiles
        BlockFieldRules.cs     # a block JSON's plain per-field rules: renderer, flow, stacking, support, ground traits, tools,
                               #   the status flags (ValidateStatusFlags), the random tick behavior (ParseRandomTick)
        TapHoleParser.cs       # a block's tapHole object -> TapHoleProfile (liquid, thickest-needed wood, chance, capacity, refill)
        TapHoleProfile.cs      # a rubber log's tap holes: the liquid they give, the wood thickness they need, how many cells carry
                               #   one, how much a hole holds and how fast it refills
        BlockLinkResolver.cs   # the cross-block references (hardening, freezesTo/meltsTo, multiblock, wall block, upper half,
                               #   pickAs, randomTick target/becomes), queued per file and resolved once all load
        FloodedBlocks.cs       # the blocks a fluid stands in and runs through (JSON `floods`): what a cell holds to a fluid (See), and
                               #   flooding or drying one (TryFill)
        FloodedTwinExpander.cs # makes the flooded twin's definition of every block with `floods`
        RandomTickKind.cs      # a block's random tick behavior (randomTick.behavior): none, grassSpread, soak, growDown,
                               #   farmland, ripen, melt, growCrust
        StageFieldRules.cs     # a block JSON's stages (2..MaxStages models), the one a placement starts in, harvest (loot, ripe, reset), stageWork
                               #   and per-stage hitbox rules
        StageWorkProfile.cs    # what a click with a tool does to a staged block: the tool tag, what it gives, its sound
        HarvestProfile.cs      # a staged block's harvest: its loot, the ripe and reset stages, the next stage toward ripe
        BlockLoader.cs         # data/blocks -> BlockType and the per-id tables: LoadBlocks, BuildType and RegisterTables
        BlockFamilyExpander.cs # data/block_families -> a block definition per rock and part (template + part + the rock's
                               #   tile, sound, tools, hardness share, drop); ids, loot and the family table around the load
        BlockFamily.cs         # a loaded block family: each rock's part ids and the embedded blocks that borrow a rock
        HatchProfile.cs        # a block's hatch: the entity and the min..max a break hatches (a spider egg sac)
        BlockSchemaParser.cs   # a block JSON's shape fields: material, flame, facing/support, pane, open, hitboxes, tree wood
        ContactProfile.cs      # what a block does to a body touching it: damage, interval, moving only, mobs, effect
        BurnProfile.cs         # how one block burns: catch chance, burn seconds, ash chance, kindling, spills (BlockType.Burn)
        FluidSounds.cs         # a fluid's own scoop, enter and exit groups (flow.sounds)
        MiningToolRules.cs     # a block's right tools (BlockType.MiningTools), as a rule over block data: its `tools` tags,
                               #   else by hit sound (wood the axe; rock, metal, glass the pickaxe; plants a blade or the axe)
        BurnRules.cs           # what burns, as a rule over block data: a declared `flammable`, else anything with the wood hit
                               #   sound, never what could not burn away whole; resolves a BurnProfile and checks its ranges
        SpreadTargets.cs       # a block's spreadWhitelist / spreadBlacklist (names, #tags) -> which blocks it spreads onto
        BlockTables.cs         # sizes every BlockType per-id table to the loaded id count (Allocate, air's defaults) and
                               #   bounds peer ids (IsAssignedId on the server, RequireAssigned on the client)
      Definitions/             # the JSON DTOs
        MireDefinition.cs      # a block's `mire` object; Blocks/MireParser.cs checks it and builds the MireProfile
        ContactDamageDefinition.cs # a block's `contactDamage`: a number or an object (its JSON converter)
        FlammableDefinition.cs # a block's `flammable`: true, false, [catch, burn] or an object (its JSON converter)
        BlockDefinition.cs, ItemDefinition.cs,
          LootTableDefinition.cs, ModelDefinition.cs  # JSON DTOs
        BlockFamilyDefinition.cs # JSON shape of assets/data/block_families/<family>.json: template, textures, parts, rocks, embedded
        HarvestDefinition.cs   # JSON shape of a block's "harvest" object: loot, ripe, reset
        OneOrManyConverter.cs  # reads a field holding one object or an array of them as an array (a blade's onHit)
        AlloyRecipeDefinition.cs # JSON shape of assets/data/recipes/alloy/<name>.json: result + parts
        CastRecipeDefinition.cs # (fired mold, material) -> result + cooling
        BarrelRecipeDefinition.cs # JSON shape of assets/data/recipes/barrel/<name>.json
        DryBurnRecipeDefinition.cs # JSON shape of assets/data/recipes/dry_burn/<name>.json
        DryingRecipeDefinition.cs # JSON shape of assets/data/recipes/dry/<name>.json
        CookRecipeDefinition.cs # JSON shape of assets/data/recipes/cook/<name>.json
        CrushRecipeDefinition.cs # JSON shape of assets/data/recipes/crush/<name>.json (and quench, with its sfx)
        EntityDefinition.cs    # JSON shape of assets/data/entities/<name>.json
        VoiceDefinition.cs     # JSON shape of an entity's "voice" object: idle call, hum, the sounds of its clips
        FoliageDefinition.cs   # its foliage: the green a skin's leaves are painted in and the groups they are
        WorkRecipeDefinition.cs # JSON shape of assets/data/recipes/<station>/<result>.json (forge, scrape, cut, shape): input +
                               #   inputCount -> result + count in hits, optional byproduct
        MeltRecipeDefinition.cs # block/item -> (material, ml)
        MoltenMaterialDefinition.cs # a molten metal: id, tile, tint
        RecipeDefinition.cs    # JSON shape of assets/data/recipes/<name>.json
        SpellPartDefinition.cs # JSON shape of assets/data/spell/<kind>/<name>.json
        StatusEffectDefinition.cs # JSON shape of assets/data/effects/<name>.json
        DungeonDefinition.cs   # JSON shape of assets/data/dungeons/<name>.json, one buried dungeon kind
        DungeonBannerDefinition.cs # JSON shape of a dungeon's "banner" object: title, icon, color
        AditDefinition.cs      # JSON shape of a dungeon's "adit" object: tunnel length, lining, beam, step, door, width, height
        IFileNamedDefinition.cs # a definition whose id is its file name (a quest, a quest book label)
        QuestDefinition.cs     # JSON shape of assets/data/quests/<id>.json, one quest (its id is the file name)
        QuestLabelDefinition.cs # JSON shape of assets/data/quests/labels/<name>.json, one free text in the quest book
        QuestPageDefinition.cs # JSON shape of assets/data/quests/pages/<id>.json, one page of the quest book
        QuestRequirementDefinition.cs # JSON shape of one quest requirement
        RoomDoorDefinition.cs  # JSON shape of one room template door (side, offset)
        TagDefinition.cs       # JSON shape of assets/data/tags/<name>.json
        TreeSpeciesDefinition.cs # JSON DTO of assets/data/trees/<species>.json
      Dungeons/                # buried dungeon kinds (see "Buried dungeons")
        DungeonSpec.cs         # one compiled kind: room set, heart, cell, chance, salt, biomes, floors, room caps, extent,
                               #   cover and its access; Reach, Allows
        DungeonAccess.cs       # how a dungeon is reached (its Reach past the layout): ShaftAccess or AditAccess
        DungeonBanner.cs       # its name, emblem and color on the HUD's dungeon strip
        ShaftAccess.cs         # the rope shaft: entrance template, its anchor row, lining and rope blocks
        AditAccess.cs          # the tunnel: max length, lining, beam, step (Climbs), door and its upper half, passage half width and height
        DungeonLoader.cs       # data/dungeons/*.json -> specs, after the structures; Compile is pure, errors name the file
        DungeonRegistry.cs     # every kind in file-name order (its Index), published once by ContentRegistry.Load
      Look/                    # LookLoader: the character styles (assets/data/look/<slot>/) with their paint and models;
                               #   ScarLoader: the scars (assets/data/look/scars/) with their paints
      Loot/                    # compiled loot tables, loot context, wood loot bands
        LootTable.cs, LootContext.cs  # compiled loot tables and the world cell they roll at
        ChampionLootTiers.cs     # champion loot: the age tiers by the killer's quests and the boss bonuses (data/loot/champion/tiers.json)
        LootTableCompiler.cs   # data/loot -> compiled LootTables (pools, rolls, ranges)
        WoodLootBand.cs        # one thickness band of a tree_wood block's loot (self or a table)
      Models/                  # Minecraft model format and Blockbench projects: parents, baking, quads
        ModelBaker.cs, BakedModel.cs, BakedQuad.cs  # elements -> atlas-ready quads + full-cube flags
        ModelPart.cs, ModelPartParser.cs  # a model's moving parts (`parts`): motion, axis, origin, ratio, travel, drive, curve
        PartPose.cs            # GL-free: a part's matrix from the cell's turn and the machine's work cycle, laid into any placed shape
        HeldModel.cs           # GL-free: a 3D item's shape (item JSON `heldModel`), its cubes flattened and turned into the sprite's space,
                               #   and its tip (a `tip` locator, else the highest point)
        HeldPetal.cs           # GL-free: one petal of a held model's blossom (a `petal_*` group), its hinge and its opened matrix
        ThrowModel.cs          # GL-free: the shape an item flies as and nowhere else (item JSON `throwModel`), with its ThrowFlight
        ThrowFlight.cs         # how a flying projectile's drawn copy turns: spin, point or tumble
        BbmodelLoader.cs       # Blockbench projects, nested groups, skin and keyframe animations
        BbmodelGeometry.cs     # rotated boxes and triangle/quad meshes, per-corner UVs and rest bounds
        BlockModel.cs, ModelLoader.cs  # Minecraft model format: parent chains, #texture refs
        RailModels.cs          # the track piece (models/railway/track_piece.bbmodel) and minecart (minecart.bbmodel) rigs and skins
        StatueModel.cs         # the garden statue's figure (models/entity/garden_statue.bbmodel): its rig, its skin with cracks
        ChestModel.cs          # the chests' Blockbench models: the shared one (models/block/chest.bbmodel) with the
                               #   open/close/wobble clips and each chest's own (chest.model, RigOf), the contract check, SkinPath, Root (facing) and PartMatrix
        ModelBakeSteps.cs      # BakeModels' steps: facing/multiblock bake checks, BakesGreedy, tint resolution, parent self-check,
                               #   BakeExtraModel (an open or stage model, baked like the block's own)
      Recipes/                 # compiled craft, cook, crush, melt, cast, alloy and forge recipes
        AlloyRecipe.cs         # one alloy: a set of molten parts (material, ml) -> the same ml of the result
        CastRecipe.cs          # (fired mold, material) -> result + cooling
        BarrelRecipe.cs        # one compiled barrel recipe: its liquid, input, result or made liquid, seconds
        BarrelRecipeLoader.cs  # loads recipes/barrel
        DryBurnLoader.cs       # loads recipes/dry_burn into the coke oven's recipes and ties the ovens to their liquid
        DryingLoader.cs        # loads recipes/dry and gives every drying rack the recipes it can bear
        DryBurnRecipe.cs       # one compiled dry-burn recipe: a charge, its product, seconds and ml of liquid
        CookRecipe.cs          # one compiled campfire recipe: raw input, cooked result and seconds on the fire
        CraftingRecipe.cs      # one compiled crafting recipe: what it makes and what one craft consumes
        CrushRecipe.cs         # one compiled quern recipe: crushable input and the crushed result (a spinning wheel's and a
                               #   loom's too, with an input count and turns)
        MachineRecipe.cs       # one recipe a powered machine works: accepted inputs, an input count a unit, result, byproducts
        WorkRecipe.cs          # one work-station recipe of a station folder: so many of an input stacked on the station ->
                               #   the result in hits (one per result), its byproduct and the item a waiting result needs
        MeltRecipe.cs          # block/item -> (material, ml)
        MeltSalvage.cs         # the melt recipes of finished metal items, worked out from what they were made of
        RecipeLoader.cs        # data/recipes (craft, cook, crush, melt, cast, alloy, and every work station folder the blocks
                               #   name: forge, scrape, cut) and data/molten -> the compiled lists
      Shapes/                  # hitboxes and the shape resolvers (pane, multiblock, tree wood, snow, facing, break overlay, split log)
        BlockHitbox.cs         # one axis-aligned selection box in cell-local 0..1 space
        BlockShape.cs          # the one live-world box resolver (raycast, outline, pop,
                               #   shape collision): tree wood, snow, pane, facing, plain
        BreakOverlayUv.cs      # cell-space crop of the block-breaking crack sprite for one hitbox face
        FaceMount.cs           # a block mounted on any face (facing: any): the state byte's face, its turned points and boxes
        HorizontalFacing.cs    # quarter turns about a footprint's center: points, boxes,
                               #   baked models (multiblocks at their size, facing blocks at 1)
        SplitLogHalf.cs        # one half of a log split on a stump: the baked model cropped to its side of the cut
                               #   (UVs cropped, not squashed) and closed with the hitboxes' section in the splitFace tile
        MultiblockBoxes.cs     # a shaped multiblock's `multiblock.boxes` turned to each facing and cut up per
                               #   cell (Build), and the piece a cell's state byte names (At)
        MultiblockPattern.cs   # how a multiblock is built, every structure rule's one source: each cell's block, the
                               #   anchor's place and the cells turned to a facing, the counts, one structure inside another
        MultiblockPlan.cs      # the same as an anchor's JSON writes it, by block name: a cube or drawn layers and a key
        MultiblockCellKind.cs  # what a pattern says of a cell: a block, a cube's inside, must be empty, not part of it
        VolumeSize.cs          # a multiblock volume's cells along each axis, turned to a facing; cell indices
        MultiblockShape.cs     # a multiblock volume's geometry (sides of up to 4): rotating a point,
                               #   a direction or a whole baked model to a facing; the legal sizes
        MultiblockSlices.cs    # a long multiblock's model cut up per cell and facing, so each cell meshes its own piece
        PaneProfile.cs         # one pane block's dimensions (its "pane" JSON): post and
                               #   arm widths, the rails an arm fills, interned; its boxes
        BeamShape.cs           # the beam renderer's shape: axis from the state byte, which neighbor beams get a stub, the boxes
        HangingReach.cs        # how far a hanging lantern's chain climbs into the block above (its lowest face) and the extended chain quads
        PipeShape.cs           # the pipe renderer's shape: core and arms, which neighbors join, the state's cut sides, boxes
        PaneShape.cs           # the pane renderer's shape: which neighbors get an arm,
                               #   post/arm boxes, the cached hitboxes per arm mask
        SnowShape.cs           # state-aware hitbox shape of layered snow
        WheelShape.cs          # a big water wheel's cells: hub and rim places per axis, which hub a cell names, the disc's boxes
        TreeWoodShape.cs       # the one tree_wood shape rule: which cells connect (parent
                               #   edges, never detached wood), node and tube hitboxes,
                               #   body overlap and the beveled pixel-rim boxes (RimBoxes)
        TapHoles.cs            # the pure tap-hole rule: which mature trunk cell carries a hole and on which side (a position hash,
                               #   no branch on that face), Classify (hole, not a hole, too young), the hole point and the hole tile
        TapSpot.cs             # what a tap aimed at a cell finds: not a hole, too young, the hole
      Arcana/                  # the arcana's content (see arcana.md): aspects, traits, moments and what carries them
        ArcanaAspect.cs        # one compiled aspect: name, color, group, opposite, studies, heart form, ring effect,
                               #   greater profile, fusion parents
        AspectGroup.cs, ArcanaTrait.cs, TraitAmount.cs, HeartForm.cs, GreaterProfile.cs # the aspect's parts
        AspectAmount.cs        # one aspect at a tier and an amount, the shared order
        ArcanaMoment.cs        # one moment (a lightning strike, an aurora) the book can scan
        ArcanaKeys.cs          # the text form of an aspect at a tier (fire, fire+) and the empty place
        ArcanaAspectDefinition.cs, ArcanaTraitDefinition.cs, ArcanaMomentDefinition.cs, ArcanaSourcesDefinition.cs # JSON shapes
        ArcanaCatalog.cs       # every aspect, trait and moment by id, base and fused, FusionOf
        ArcanaLoader.cs        # data/arcana/ -> the catalog; refuses inconsistencies naming the file (pure Read for tests)
        ArcanaRegistry.cs      # the published catalog
        ArcanaSourceLoader.cs  # data/arcana/sources/ -> what every block, item, mob and moment carries (listed, then
                               #   derived from recipes, then family rules)
        ArcanaSourceTable.cs, ArcanaSources.cs # the cheap lookup (ArcanaSources.For(id), ForMob, ForMoment, ForThing)
        SourceOrigin.cs        # where a thing's aspects came from: Listed, Recipe or Family
        ArcanaThings.cs        # the scannable thing keys: block/ or item/ names, mob/, moment/
        FamilyRule.cs          # one family rule (by tag, sound group, name affix or kind) and its match
        AspectMaking.cs, RecipeMakings.cs # every recipe kind as one input/output making, materials in milliliters
        RecipeAspects.cs       # the derivation: per strongly connected recipe group, cheapest offer, loss, no loop gain
        StaffArcanaParser.cs   # a staff's "arcana" object -> StaffArcanaLimits, and the check of its favorite aspect
      Spells/                  # spell parts, recipes and designs (MG-2): kinds, the compiled part, its registry and
                               #   loader, the recipe and design compile
        SpellPartKind.cs, SpellPart.cs  # element/shape/modifier/trigger/reagent; one compiled part keyed <kind>/<name>
        SpellDelivery.cs       # how a shape delivers its element: Projectile (default), Self, Beam or Aura
        SpellOnHit.cs          # what a trigger does where the stage lands: Burst, Chain or Payload
        SpellDesign.cs         # a slot's whole spell: stages linked by payload triggers, its key list (">" between
                               #   stages), the design compile (links, stage limit, cost and complexity by depth)
        SpellImpact.cs         # [Flags] what an element does where it lands: ignite, freeze, thaw, prime, light, grow
        SpellPartRegistry.cs   # every part by key, published once by ContentRegistry.Load
        SpellPartLoader.cs     # data/spell/<kind>/*.json -> parts; ReadParts and Compile are pure (tests)
        SpellRecipe.cs         # one stage: element + shape + modifiers + trigger -> cost, verdict, fizzle, factors
        SpellStats.cs, SpellVerdict.cs  # what a recipe compiles to; the first rule it breaks
      Quests/                  # quests (see "Quests (U-15)"): the compiled quest book, loader and registry
        QuestBook.cs           # every compiled quest, by index and id, with the pages and labels
        QuestPage.cs           # one compiled page: id, name, icon; Only, the one page of a book without page files
        QuestPageCompiler.cs   # data/quests/pages/*.json -> the pages, and every quest's places on them (parents must stand on the child's page)
        QuestPlace.cs          # a quest's position on one page
        QuestLoader.cs         # data/quests/*.json -> a QuestBook; Compile is pure (tests); refuses cycles and unknown names
        QuestRegistry.cs       # the published QuestBook, set once by ContentRegistry.Load
        QuestType.cs           # one compiled quest: id, text, icon, places (its page, then its gateways), shape, parents, children, requirements
        QuestRequirement.cs, QuestRequirementKind.cs  # obtain/craft/break/place/kill/study with its target and count, and the
                               #   spell circles' learn/bind/discover, which name nothing
        QuestShape.cs          # Hex / Circle node frame
        QuestLabel.cs          # one compiled quest book label: text, page, position, size, color
        QuestLabelSize.cs, QuestLabelColor.cs # a label's size (small/medium/large) and color names
        QuestUnlock.cs         # when a quest unlocks (all parents done, any parent done, always)
        QuestReveal.cs         # when a quest shows as a locked preview before it unlocks (unlocked, always, a parent or
                               #   all parents shown, a parent done, a parent done with all shown)
      StatusEffects/           # status effects (MG-4b): the compiled effect, its block actions, loader and registry
        StatusEffect.cs        # one compiled effect: duration, tick, damage share, factors, block actions, visuals; Bit
        StatusEffectBlockAction.cs # [Flags] Ignite / Freeze / Thaw, what an effect's tick does to the cells around
        StatusEffectLoader.cs  # data/effects/*.json -> effects (id = file-name order, at most MaxKinds); Compile is pure
        StatusEffectRegistry.cs # every effect by name and id, KnownMask, published once by ContentRegistry.Load
        StatusEffectWard.cs    # what an effect does to a player's body beyond damage and slowing (a self cast's ward)
      Fossils/                 # the museum pedestals and the dinosaurs that stand on them (see "Museum pedestals"); namespace VoxelEngine.Content.Fossils
        PedestalProfile.cs     # a pedestal anchor's compiled `pedestal`: its space's box and block, its plate
        PedestalParser.cs      # reads it
        FossilDefinition.cs    # JSON shape of assets/data/fossils/<name>.json
        FossilSkeleton.cs      # one dinosaur: parts and their bits, model groups, where it stands on its pedestal
        FossilRegistry.cs      # all of them, by save id and by part
      Structures/              # structure templates (see "Structure templates and ruins")
        StructureCell.cs       # the packed template/tower cell: block id bits 0-15, state 16-23, None (-1) writes nothing
        HomeSpec.cs            # a skyHome template's foot (block and layer) and the column its path begins at, for its four turns
        RoomDoor.cs            # one door of a room template: its wall cell and RoomSide
        RoomSide.cs            # North / South / West / East: the wall of a room footprint a door lies on
        RoomSpec.cs            # a room template's set, doors and stair hole cells, precomputed for its four turns
        StructureKind.cs       # Surface / Underground / Hell / Sky / TowerFloor / TowerAltar / Room / Outpost / Entrance / Citadel /
                               #   SkyHome: which placement uses it
        StructureLoader.cs     # data/structures/*.json -> templates; a two-cell block stands whole, a satellite holds
                               #   exactly one waystone, a ruin none; a room's doors, stairs and set height (CompileRoom)
        StructureRegistry.cs   # templates by kind and role: Of (ruins), SatellitesOf (waystones), TryPick(..., satellite),
                               #   RoomsOf(set)
        StructureTemplate.cs   # one compiled template: kind, Satellite, weight, size, height, ground layer, MaxStep, four
                               #   turns, its RoomSpec when a room, its HomeSpec when a sky home
        StructureTurn.cs       # how a cell's state turns with its template: facings, timbers, quarter-turn stages, multiblocks
      Stations/                # GL-free render constants of the kiln, quern and casting passes, molten materials
        KilnRenderer.cs, QuernRenderer.cs,
          CastingRenderer.cs   # GL-free placement/animation
                               #   constants tying a station's render pass to its
                               #   authored model (the crucible bowl, fuel lump and
                               #   pending-charge sizes every kiln shares; the mold
                               #   pocket levels and the cooling dissolve curves)
        BloomeryLayout.cs      # the bloomery model's tapping arch and throat and where its fuel bed, blooms, ore
                               #   charge (ChargeStack), fire, glow and smoke lie; ToWorld onto a facing
        BloomeryProfile.cs     # a bloomery anchor's compiled `bloomery` object (caps, item ids, tuyere cells and IsTuyere)
        CokeOvenLayout.cs      # the coke oven model's firebox, embers, trough and vent; ToWorld onto a facing
        CokeOvenProfile.cs     # a coke oven anchor's compiled `cokeOven` object
        KilnLayout.cs          # one kiln model's opening (the stove's one cell, the kiln's, the furnace's) and its bowl (HasBowl), fire, fuel rows (FuelSlotLocal), ember bed,
                               #   flue and mouth spots, per structure size (Kiln 2, Furnace 3, ForSize), and
                               #   ToWorld onto a facing
        PowerProfile.cs        # a power block's compiled `power` object (PowerKind: shaft, crank, water wheel, machine, gearbox,
                               #   clutch; a source's output and capacity; a machine's kind, seconds and draw)
        HandStationKind.cs     # what a station a hand or a shaft turns does: grind (quern), spin (spinning wheel), weave (loom)
        MachineKind.cs         # what a powered machine does: crush, saw, bellows
        ElectricProfile.cs, ElectricKind.cs, ElectricParser.cs  # a block's compiled `electric` object (see electricity.md)
        KilnProfile.cs         # a kiln anchor's compiled `kiln` object: fuel cap, melt speed (MeltSeconds), can-alloy,
                               #   fuels tag, bake cap and the Layout of its multiblock size
        MoltenMaterial.cs      # a molten metal: id, tile, tint
        StationFuel.cs         # the shared fuel rule: burns, and belongs to the structure's fuels tag if it names one
        CarburizeProfile.cs    # a smeltery's compiled kiln.carburize object: input, carburizer, result, seconds, cap, tuyeres
        TuyereCells.cs         # the shared tuyere rule: validate the cells against a volume, and match a turned bellows cell
        BarrelProfile.cs       # a barrel's compiled `barrel` object: its capacity, stores, inside and filled form
        BarrelStore.cs         # one thing a barrel keeps dry: its item, cap, tile, and what it explodes as or how long it burns as a fuse
        BarrelLiquid.cs        # a liquid a barrel can hold: a world fluid or a cold molten material
        BarrelParser.cs        # a block's barrel object -> BarrelProfile, and each barrel's link to its filled form
        DryingProfile.cs       # a drying rack's compiled `drying` object: its capacity, the recipes it bears, how their loads hang, the crumbs' block
        DryingHang.cs          # how a load of so many pieces hangs on a rack: its size, pegs by facing and turns
        DryingRecipe.cs        # one thing drying racks dry: input, result, seconds, weight, its catalyst
        DryingParser.cs        # a block's drying object -> DryingProfile, refusing a bad capacity, crust and pegs
        StationFitting.cs      # a found part a structure is built around or a furnace's slot needs: item, where-to-look hint
        WorkStationProfile.cs  # a work station's compiled `workstation` object: tool tag (null: an empty hand), recipe
                               #   folder, surface height, stack, pool
        StationUpgrade.cs      # one upgrade a crafting station carries: name, item, tag, label, models, its state bit,
                               #   the near-station key
        StationUpgradeParser.cs # compiles a block's `upgrades` list and checks their tags once tags load
        StationUpgradeModels.cs # bakes a station's 4 * 2^n facing shapes: the plain half plus what each upgrade in the combination adds
        StationPort.cs         # one slot of a station a pipe works: fuel, melt, bake/baked, carburize/steel, ore, bloom, ...
        StationPortCatalog.cs  # which ports each station block has (a part its anchor's), in or out, their names
        ArcanaWorkKind.cs, ArcanaWorkProfile.cs, ArcanaWorkParser.cs # a block's compiled `arcanaWork` object (alembic or
                               #   orb table, its tier; Of resolves an alembic's glass to the alembic) and its parser
        SpritePose.cs          # the face-up pose and size-dependent resting lift
                               #   shared by every item sprite lying on a station
                               #   (the cooled cast, kiln fuel)
    Core/                      # GL-free utilities: math, springs, vectors, color space, logging, the frame
                               #   profiler, launch mode, voxel coordinates, file IO, the assets-directory lookup and the
                               #   vendored FastNoiseLite (never reformat)
      AssetRoot.cs             # the assets-directory lookup the server, DevStudio and
                               #   the test fixture share
      BodyMotion.cs            # GL-free, state-free velocity steps every loose body shares (drops, explosives, falling
                               #   blocks, projectiles, goblins, slimes, debris): gravity, sinking, floating,
                               #   water drag, bounce, ground scrub, and their numbers
      ColorSpace.cs            # exact sRGB transfer functions
      FastNoiseLite.cs         # vendored, don't reformat
      FileUtils.cs             # ReadFile: reads a file by path (assets are opened relative to the working directory)
      FrameArms.cs             # opt-in VOXEL_ARMS in-process A/B: rotates blocks of frames through prototype arms or graphics options
      FrameLog.cs              # opt-in VOXEL_FRAMELOG: one CSV row per frame (section CPU, pass GPU, fence wait, GC) for tools/perf-bench.py
      FrameProfiler.cs         # per-frame CPU timing, collected on every frame, plus
                               #   per-pass GPU timing, which is gated by GpuTimingGate, call counts and GC pauses
      LaunchMode.cs            # GL-free rule: VOXEL_SCRIPT/SPAWN/LOOK bypass the menu (storeless world)
      WorkerPriority.cs        # Lower: a background worker's lower priority, a nice value on Linux where .NET ignores priorities; RestoreForJoin: normal again to be joined
      Log.cs                   # async console sink: every diagnostic line is enqueued and written by one background thread in order
      MathUtils.cs             # lerp/easing/pulse/sweep helpers for animation curves + shared constants; Terrace,
                               #   the one stair rule of terraced terrain
      PixelCircle.cs           # round outlines on the block grid: half-block radius, runs that never grow to the diagonal
      OpenSimplex2Batch.cs     # the worldgen OpenSimplex2 (scalar FastNoiseLite built here, one octave or FBm) and its
                               #   bit-identical AVX2 twin, eight points a call; the ore stamps and cave lattices sample through it
      Spring.cs                # a damped spring that carries its own velocity
      TraceRecorder.cs         # opt-in VOXEL_TRACE timeline: every profiler section call and worker zone, written as a Chrome trace at exit
      Vector2Utils.cs          # extension operations on Vector2 mirroring Vector3Utils
      Vector3Utils.cs          # extension operations on Vector3 that are repeated across gameplay, physics and render code
      VersionedSet.cs          # an ordered set counting its real changes (Version): the marked towers, the dungeon marks
      VoxelCoords.cs           # chunk/world coordinate math shared by generation, physics and scheduling code
    Data/                      # Vertex struct (32 B: float pos, rgba, float tile-local UV, sun/block bytes, a normal/sway/tint
                               #   ushort, ushort array-texture layer), cube geometry, frustum/plane math, direction tables
      CubeVertexPositions.cs   # the eight named corner positions of the unit cube
      Frustum.cs               # the six normalized view-frustum planes of a view-projection
      FrustumLanes.cs          # the same test for eight equal cubes at once (the chunk passes)
                               #   matrix and an allocation-free AABB visibility test; MayDraw / WorldBox /
                               #   MayDrawBox: the exact cull of a model-transformed mesh box, near plane
                               #   skipped since GL clips past it (FrustumDrawCullTests)
      Plane.cs                 # one plane (normal + distance): Normalize and the signed distance to a point
      Hsv.cs                   # a color as hue, saturation and brightness, to and from Rgba; a gray keeps the hue it had
      HexColor.cs              # colors as #RRGGBB text, read in the long or short form with or without the #
      StemCode.cs              # a rooted plant's stem and height packed into Vertex.WaterSurface, for the push of a body
      Rgba.cs                  # straight (non-premultiplied) 8-bit RGBA color, matching the packing Vertex expects
      UvRect.cs                # an axis-aligned region of one slice of an array texture, in 0..1 UV space
      Vector3Directions.cs     # integer companion to CardinalDirections, in the SAME
                               #   order (Up, Down, Left, Right, Forward, Backward)
      Vertex.cs                # the one vertex layout every textured mesh shares (chunks, LOD, drops, icons, UI, sun)
    Effects/                   # GL-free twins of shader terms, by sub-domain
      Fire/                    # the look of a burning block, GL-free: FireVertex (the batch's vertex: char or flame) and
                               #   BlockFireGeometry (a cell's own mesh into char quads and flame sheets, a spark, a box)
      Climate/                 # the biome tint lattice and palettes, the eye's climate
        BiomeTint.cs           # GL-free biome tint: Climate -> palette -> vertex tint on a 16-block lattice, Gain, Shade, CellTint
        BiomeTintField.cs      # one palette's four lattice corners over a 16-block field, sampled bilinearly
        BiomeTintFields.cs     # a mesh build's grass and foliage fields, both from one climate evaluation per corner
        BiomeTintPalette.cs    # Grass / Foliage: which palette a biomeTint block reads
        PlantTint.cs           # the palette a modelTint plant wears: that of the turf it stands on
        EyeClimate.cs          # GL-free climate at a world column from an IColumnSource's stored corner climate (no worldgen)
        EyeSurfaceBiomeProbe.cs # the surface biome under one player's eye, memoized per column (authoritative side only)
      Pyramid/                 # the slab of a burial chamber, GL-free, namespace VoxelEngine.Effects.Pyramid (SealSlabPass draws it)
        ChamberSealEffects.cs  # hears of the slab's cells and plays its slide: sand, dust, the jolt
        ChamberSealShow.cs     # one slab while it slides: its cells out of the chunk mesh, how far it hangs over its place
      Flora/                   # plants lean away from bodies, GL-free
        FloraBody.cs           # one body that pushes: whose, feet, radius, height
        FloraBodies.cs         # who counts at each Plants Move Away level: the player, other players, mobs
        FloraPushField.cs      # the nearest bodies as the shaders' uFloraPush* arrays, each easing in and out
        FloraPush.cs           # how far a plant's vertex moves, the vertex shaders' twin, and the box it stays in
      Dungeons/DungeonHud.cs   # the local player's dungeon strip and what feeds it: the world's readers or the server
      Garden/                  # what is seen and heard of the Lost Gardens' gates and keys, GL-free (GardenPass draws it)
        GardenEffects.cs       # plays each GardenShow: the moving gates, leaves, glints, warm lights, sounds, floating keys, a
                               #   taken key's flight to the dungeon strip
        GardenGateShow.cs      # one gate or doorway of vines while it moves (GardenShowMode, GardenShowCell): out of the chunk mesh,
                               #   its clock, when each ring withers
        GardenWither.cs        # how a cell of leaves browns, curls and shrinks, ring by ring
        GardenHeartShapes.cs   # a gate's center tile cut into the pieces that move: the lock's plate, petals, knot, sigil lines
        GardenHeartMotion.cs   # the pose (GardenPose) of each piece and of the turning key over the opening
        GardenKeyView.cs       # one floating small key as drawn this frame
        ChannelEffects.cs      # the root channels near the camera: a view a room, dust, drops, spurts, the root's leaves, the tile aimed at
        ChannelView.cs         # one room of them: the tiles that turn and the blooming root, out of the chunk mesh, their poses
        ChannelWater.cs        # the water in the grooves as quads: how far each tile has filled, the spring's pool, the basin
      Lighting/                # the block-light palette, its two-slot tint code and the campfire flicker
        BlockLightPalette.cs   # GL-free 8-slot block-light color palette (slot 0 = the default warm torch color)
        LightFlicker.cs        # GL-free per-cell flicker phase + curve for the campfire point lights
        NightVision.cs         # the night vision visor's least light and the fade it and the green view (NightView) come on by
        FireLight.cs           # one dynamic point light: cell, linear color, strength (a held block uses its own light.color and emission)
        FireLightSelection.cs  # which dynamic point lights get the shader's few slots: the ones nearest the eye
        PointLightCull.cs      # drops the fire lights whose range cannot reach anything a view draws, before the upload
        StationPointLights.cs  # the world's IManMadePointLights: lit campfires, kilns and bloomeries
        LightTint.cs           # GL-free 10-bit two-slot tint code: FromSamples/FromWeights/Decode, the C# twin of the shader decode
      Post/                    # the post pass and screen-space effects: tonemap, bloom, eye
                               #   adaptation, biome grade, contact AO, godrays, sun dazzle, lens flare, underwater wobble
        BiomeGrade.cs          # GL-free post color grade from the eye's climate: warm over desert, cool over snow, eased
        Bloom.cs               # GL-free twin of the bloom chain: mip count and sizes, Karis weight, tent, composite weight
        ContactAo.cs           # GL-free twin of contact-ao-fragment.glsl (SH-28)
        ContactAoTaps.cs       # the nine raw window depths the contact AO pass reads around one pixel (ContactAo.Occlusion)
        EyeAdaptation.cs       # GL-free exposure target from the voxel light at the eye, eased slower into the dark
        Godrays.cs             # GL-free twin of the godrays' strength (facing, sun height, cloud, wet), scatter and phase
        LensFlare.cs           # GL-free twin of the lens flare's circles: its strength (off the sun, in view), cover, centers and shape
        LensFlareGhost.cs      # one circle of the lens flare: offset along the flare's line, radius, hollow, softness, tint, brightness
        SunDazzle.cs           # GL-free twin of the sun dazzle: its strength (facing, disc, wet), disc radius, visibility ease and glow
        Tonemap.cs             # the C# twin of post-fragment.glsl's tonemap, used only
                               #   by tests: exposure, then a per-channel clamp to 0..1, and Grade, the display grade
                               #   (contrast S-curve on the luma, vibrance that spares saturated colors and near-whites)
        Shockwave.cs           # one expanding cylindrical shell the post pass bends the screen with (a conquered tower floor's pulse)
        UnderwaterWobble.cs    # GL-free twin of the post pass's underwater screen sway: the offset and its wrapped clock
      Sky/                     # sun, moon, stars, aurora, glare, silver lining, wind and the day cycle
        Aurora.cs              # GL-free twin of the aurora's fade (eye coldness x star visibility) and its wrapped noise drift
        CloudSilverLining.cs   # GL-free twin of the clouds' silver lining: sun gate, forward lobe, thinness along the view
        DayCycle.cs            # GL-free sun direction, dayness and night factor of the lighting clock
                               #   (FrameLighting.SetLighting and the slime size roll both read it)
        LayerClimate.cs        # GL-free realm layer sky: hell tint and altitude shift of the eye's height, eased,
                               #   applied to the sRGB SkyPalette; the hell layer index
        CaveAtmosphere.cs      # one cave biome atmosphere: strength plus full-strength fog color, fog near/far, ambient tint
        CaveClimate.cs         # GL-free cave biome atmosphere: per-biome target, the ease, the palette shift, fog
                               #   distances, ambient factor and motes (CB-3)
        DistanceFog.cs         # GL-free twin of the world shader's distance fog: the haze ramp and the far terrain's
        EyeAtmosphere.cs       # the open air at the eye, eased: the surface biome's air and the local weather, faded
                               #   indoors and above the clouds; the palette shift, sun/shadow/cloud shares, fog, mist
        Mist.cs                # GL-free twin of mist-fragment.glsl (Mist.Amount, an exponential height fog along the ray;
                               #   Mist.VeilAmount and Mist.Compose, the uniform veil over it) and MistParams, one frame's mist
        MistVeil.cs            # one frame's uniform veil (an all-round fog of constant density: the inside of a cloud);
                               #   Plus adds another source's
        SurfaceAtmosphere.cs   # one surface biome's air: sky hue and mixes, fog range, ground mist; TowardHue
        SurfaceClimate.cs      # GL-free surface biome atmosphere: per-biome target, the ease, the palette shift, mist density
        Moonlight.cs           # GL-free key-light rule: sun by day, moon at night, handed over with both dark
        MoonPhase.cs           # GL-free moon: the day's phase (steps at noon), its light direction, lit share, visibility
        SkyPalette.cs          # GL-free zenith/horizon/glow sky palette and the C# reference of SkySample
        ShootingStar.cs        # GL-free twin of the night dome's shooting stars: hashed slots, the great-circle streak, its light
        StarField.cs           # GL-free twin of the night dome's star field (cells, hash, visibility)
        SunGlare.cs            # GL-free sun lens glare: per-frame intensity and its sky falloff
        Wind.cs                # the one wind of the world: a horizontal direction that turns slowly
                               #   and steadily with the lighting clock (window time plus VOXEL_TIME)
      Surfaces/                # per-tile terms of test-fragment.glsl: emissive, forcefield, glass, grass, ice, lava, leaves, ore
        EmissiveTerm.cs        # GL-free twin of the emissive term: texel times mask times strength, fogged into the glow
        HeatLook.cs            # GL-free twin of the hot metal look: heat by the texel's brightness, shimmer, a share of the metal's hue
        ForcefieldShimmer.cs   # GL-free twin of the tower dome's forcefield film: rim, honeycomb patches and rising band
        GlassSheen.cs          # GL-free twin of the glass sheen: fresnel weight and the sky folded into the blend
        GrassShimmer.cs        # GL-free twin of the grass wind shimmer: gust-carried bands, distance fade, the face gate
        SandRipple.cs          # GL-free twin of the sand wind ripples: texel-snapped asymmetric stripes, sun tilt, fade, the windRipples tile slots
        IceGlint.cs            # GL-free twin of the ice tile term: fresnel sky sheen weight, gated sun highlight
        LavaGlow.cs            # GL-free twin of the lava glow: how molten a stored texel is and the color the shader shows it in
        LavaPatches.cs         # GL-free twin of the lava patches: the key in the lava tile's alpha, the heat and rock fields, which plates and rocks change
        LavaPulse.cs           # GL-free twin of the lava glow pulse: the slow noise field and the brightness factor
        LeafBacklight.cs       # GL-free twin of the leaf backlight: lobe around the sun, sun and light-through gates
        OreGlint.cs            # GL-free twin of the ore glint: grain mask, sparkle cycle, dot/plus/ring frames, sun/distance gate
        ForcefieldDissolve.cs  # GL-free twin of the struck film: rings from the hit, the charge, the patchy way it goes, when a cell is gone
        ForcefieldHit.cs       # where and how long ago an altar's beam struck a dome, as the world shader is told
      Tower/                   # what is seen and heard of a tower's forcefield ending (TowerRecord.DomeSeconds is its clock)
        AltarRitual.cs         # GL-free: how far each part of the altar ritual's show is at a share of its time
        AltarRitualEffects.cs  # the roof altar's wait, ritual and the king's arrival, from the tower record alone
        TowerBeam.cs           # GL-free quads of the gathering motes, the altar's flare, the beam and the light at the hit
        TowerBeamRenderer.cs   # draws them (tower-beam-fragment.glsl), into the scene target before the translucent pass
        TowerShow.cs           # one dome's end as drawn this frame: its shape and its clock
        TowerTremor.cs         # GL-free: how hard the tower trembles by the clock, and where its top is swayed to
        TowerTremble.cs        # the trembling tower as the chunk programs lean it (uTremble* in test-vertex.glsl)
        TowerTremorEffects.cs  # its dust and grit, rumble and camera shake, and which tower the renderer shudders
        TowerDomeEffects.cs    # every dome ending near the camera: sounds, sparks off the film, lights, shake, the film's hit
      Water/                   # deep-water and ocean fog, the underwater view ray, the wet waterline fresnel, sun glitter
        DeepWaterFog.cs        # the deep-water darkness curve: per-channel fog dim from the eye's depth, red first
        OpenWater.cs           # how open the water around a submerged eye is (probe share, weight), the ocean fog shade
        Shores/                # where the shores round the eye are ("Shore waves" in rendering.md)
          ShoreField.cs        # the wrapping map of tiles round the eye: finds the still surfaces, follows remeshes
          ShoreSolver.cs       # a tile solved from the surfaces round it: distance to the edge, strength, spill
          ShoreTile.cs         # one tile: its surfaces and its texels
          ShoreColumn.cs       # one solved column
          ShoreGround.cs       # what stands beside a surface: level land, a wall, or nothing for a wave
          ShoreWall.cs         # one block's width of wall a wave washes up
          ShoreFluids.cs       # the fluids with waves and their numbers
          ShoreMark.cs         # what a fluid's waves leave on the ground (flow.waves.mark)
          ShoreProfile.cs      # how a fluid's waves go (flow.waves)
        WaterGoggles.cs        # what clear water sight (the goggles) changes: a farther wet fog, most of the deep-water dim lifted
        SurfaceFresnel.cs      # GL-free twin of the surface fresnel terms in test-fragment.glsl:
                               #   the shared Schlick helper the ore path reads
        UnderwaterPath.cs      # the wet share of a submerged eye's view ray: the fog charges only the water part
        WaterGlitter.cs        # GL-free twin of the sun glitter on water: mirror lobe, sparkle life and spot, gate
    Electricity/               # the electric networks and their hanging wires (see electricity.md); GL-free
      ElectricitySystem.cs     # World.Electricity: the wires, networks, batteries, shocks and clicks; hanging, cutting, falling
      WireGraph.cs, WireSpan.cs, WireCurve.cs  # every wire with its lookups; one wire; the sagging line all of them share
      WireRules.cs, WirePlan.cs, WireVerdict.cs  # whether a wire may be hung, its cost, and the reason it may not
      WireClicks.cs, WireLook.cs  # the local player's right-clicks and ghost; the look-at label of both
      WireWatch.cs             # cell writes where a wire is tied (CellWriteHook.Track): the wires that lost a connector
      WireShock.cs             # bodies near live bare wires get the electrocuted effect
      MachineHums.cs           # the loops of the electric and shaft-driven machines at work near the listener
      WireChange.cs            # a journal entry the server streams to its clients
      ElectricManager.cs       # finds, joins and balances the loaded networks; the lamps' and gauges' levels; the mirror
      ElectricNetworks.cs, ElectricNetwork.cs, ElectricNode.cs  # splitting blocks into networks, one network's balance, a node
      BatteryCharges.cs, ChargeComponent.cs  # what each battery holds, by cell and on its item
      LevelGauge.cs            # a share to one of a few levels, with slack
      ElectricReading.cs, ElectricReadout.cs, ElectricText.cs  # a network's numbers, the look-at label, the tooltip
      Net/                     # WireNetCodec and WireSessions (the server's journal pump, a column's wires)
      Saves/                   # ElectricSaveData (stations.json's Electricity) and ElectricSaves
    Entities/                  # mobs (the Mob base and the shared GL-free mob rules; the goblin, the hell mobs and the slime below), item drops, projectiles,
                               #   primed blocks, lit sticks, falling blocks, damage numbers, the entity animator and clips
      AnimationClip.cs         # GL-free Blockbench keyframe clip: per-bone rotation/position/scale
                               #   tracks, linear/catmull-rom/step, loop/once/hold, timeline events
      BossSelection.cs         # GL-free pick of the boss the HUD's boss bar shows and of the one whose music plays: the nearest living IsBoss mob within its
                               #   BossBarRange (the sandworm's unlimited, the Skeleton King's MobConfig.SkeletonKingBossBarRangeBlocks)
      ContactDamage.cs         # GL-free: which harmful blocks (a cactus, thorns) a body box touches
      ContactTicker.cs         # one body's contact clock: resting pricks per interval, thorn pricks as it moves
      ContactTouch.cs          # what a body touches at one moment: the worst resting and the worst moving block
      DamageNumber.cs          # one floating damage number in a DamageNumberPool: where it started, the damage it shows
      DamageNumberPool.cs      # the floating damage numbers over struck mobs, in one fixed array: a hit claims a free slot
      EntityAnimator.cs        # GL-free per-entity animator: idle/walk (or idle/fly) locomotion + one-shot action
                               #   layer, events, parent-chain part matrices, HandAnchor
      EntityModel.cs           # a runtime entity model: the cubes parsed from a Blockbench project
      EntityAttitude.cs        # Hostile / Neutral: how a kind treats a player (its file's attitude), which colors its map pin
      EntityHeldItem.cs        # an item every spawn of a kind carries in one hand (its file's held / offhand) and its world matrix
      EntityType.cs            # one entity kind loaded from assets/data/entities/<name>.json: its display name, health pool
      FallingBlock.cs          # a gravity-affected block (sand, gravel) in flight
      FallingBlockLanding.cs   # a falling cube written back as a block: cell, block, fall, submerged (its dust)
      FlightSteering.cs        # GL-free flight rules (a swimmer too: surface ceiling, dry and shallow-cell probe): chase goal, floor probe, hover/clearance height, bob, steered
                               #   velocity, the wall probe that slides or lifts a flyer (RiggedMob.Fly)
      SwimDepth.cs             # GL-free swimmer depth rules: column water depth, depth a body needs, in-water test,
                               #   nearest deep column (out of the shallows), nearest water (a beached flop)
      FoliagePaint.cs          # the leaves painted on a mob's skin, and the factor to the foliage tint of where it stands
      FlightTuning.cs          # one flying kind's speeds, acceleration, hover band, clearance and bob (Validate)
      MobCaps.cs, IMobPopulation.cs  # the natural and hard mob caps every kind shares, over the
                                     #   living count each registered manager reports
      IMobTarget.cs            # what a mob chases and hurts: eye, immunity, TakeHit (Camera, ServerPlayer), which says whether it landed
      HitKind.cs               # what kind of blow a mob hit is (melee, heavy, projectile, area): what a guard can turn
      ItemDrop.cs              # a pile of one collectable (Count) left behind by mining: usually a block, sometimes a pure item (see Item); also a stuck throw
      DropStick.cs             # what a thrown item that stays where it landed is stuck in (none, terrain, a mob's body), or that a pet carries it
      FloatDepth.cs            # GL-free: how deep a floating walker sits in the water, and the fluid surface over its feet
      LedgeProbe.cs            # GL-free: the drop to the first ground in a column, and whether a mob takes it
      BodyPart.cs              # one box of a body hit in parts (BodyPart) and all of them turned with it (BodyParts), GL-free
      EntityContract.cs        # the startup checks of a clip-animated kind's model: the humanoid groups, a clip,
                               #   a clip's timeline event (RequireHumanoid), each naming the model file
      Mob.cs                   # abstract base of every hostile (Slime, Goblin, the hell mobs): position, health,
                               #   facing, hit flash, body box, TakeDamage/Shove
      BodyDecay.cs             # GL-free: how far a dead body has withered, is overgrown and has come apart (RiggedMob.DecayOf)
      MobFallDamage.cs         # GL-free mob fall damage: a share of the mob's pool per block past its safe height
      MobInterest.cs           # GL-free per-mob interest: sight checks, losing a hidden target, idle
                               #   time, the idle despawn gate and wander goals
      MobLava.cs               # GL-free mob lava rule: body box in a burning fluid (BurningFluid), damage per tick
      MobLoot.cs               # GL-free loot toss: the up-and-out launch a killed mob's drops get
      MotionEstimate.cs        # GL-free velocity estimate from a body's positions (a server player's heading)
      MobTargets.cs            # GL-free target rules: body contact, nearest non-immune target, min distance, out of play
      RegionDanger.cs          # GL-free regional danger ladder: tier from distance, biome and depth, the health and
                               #   damage multiplier, the champion roll, OnHit (venom, burning, slow), Pack/Unpack for saves and the wire
      ChampionTrait.cs         # None / Armored / Swift / Venomous / Fireproof / Searing / Chilling: a champion's extra
      Hazards/                 # what of the world hurts a mob, and how it keeps out of it, namespace VoxelEngine.Entities.Hazards
        MobHarm.cs             # GL-free: what hurts one mob (lava, fire, water, thorns), the one answer billing and avoiding share
        MobHazards.cs          # one mob's hazard clocks: lava, water, soaked, suffocation, thorns (Mob.UpdateHazards)
        MobWater.cs            # GL-free: the rule of a mob water hurts (weakTo soaked): body in water, soaked, scalded
        HazardBody.cs          # a mob's body as its ground is judged: feet, size, what hurts it
        HarmProbe.cs           # GL-free: does a body, a cell or a column hurt it, is its way closed, a flyer kept clear, spawn floors
        Footing.cs             # what a walker finds in a column and at what height
        FootingKind.cs         # open, wall, drop or harmful
        HazardSteering.cs      # one mob's steering: the look ahead, the way round, the way out, a runner's turn aside, hop landings
        HazardSearch.cs        # the small local A* for the way round harm or out of it
        HazardBudget.cs        # the searches all mobs of a world share in a tick
      Guarding/                # a mob's guard (CB-7), namespace VoxelEngine.Entities.Guarding
        MobGuard.cs            # GL-free guard: threat, reaction delay, hold, cooldown, frontal block, heavy break, counter
        GuardTuning.cs         # one guarding kind's reach, chances and timings
        MobGuardState.cs       # down, reacting, up, cooldown, staggered
        GuardOutcome.cs        # what a blow did to the guard: none, blocked, broken
        MobBlow.cs             # what kind of blow struck a mob: ranged, melee, heavy
      RealmMob.cs              # abstract realm mob (the hell and sky mobs): the chase frame (face, Decide, Locomote: a
                               #   walk by default, a flyer steers), the throttled line of sight (SeesTarget), ChestOf,
                               #   the attack clip and its replicated count (StartAttack, AttackCount, MirrorAttackCount)
      RiggedMob.cs             # abstract walking or flying mob animated from its clips (Goblin, the realm mobs): the
                               #   EntityAnimator, walk/auto-jump/float physics or Fly, facing, death/spawn/hurt clips,
                               #   the mirror's animation and BodyEffect (a flyer's pitch and bank)
      LitStick.cs              # a thrown explosive with its fuse lit: tumbles, bounces lightly, rolls to rest; a client's
                               #   copy glides to where the server has it
      PrimedBlock.cs           # an explosive block (a powder barrel) with its fuse lit: falls and collides with blocks like
                               #   the item drops (BoxSweep), blinks faster to the end, knows where its fuse burns
      ThrownProjectile.cs      # a thrown item or a goblin stone in flight: falls under Gravity,
                               #   its damage scaled by the charge, hits a mob or stops on a block
      VantageSeeker.cs         # GL-free vantage seeking: a ranged mob without a line walks around its target to a
                               #   standable, reachable spot with one (the skeleton archer)
      ArrowVolley.cs           # what the arrows of one volley-bow draw share: the pin on a mob two of them strike
      GardenMobs/              # the Lost Garden's room mobs and bosses (see "Lost Garden mobs" and
                               #   "Lost Garden bosses" in realm-mobs.md)
        GardenMob.cs           # the shared base: hiding and waking, cues, packed pose, saved state, the death's fade
        GardenMobState.cs      # how one was placed: hidden, a bloom's face, a harrying boar, a spore's home height
        GardenCue.cs           # what a body just did that is worth a sound or chips (flags)
        GardenFace.cs          # the face a bloom grows from: floor, ceiling or one of four walls
        GardenFaces.cs         # GL-free: a face's normal, the model's turn, its anchor in a cell, whether a block holds it
        WokenStatue.cs         # the statue that steps down: fist and slam, proof against arrows and fire
        Thornling.cs           # the pack seedpod hidden as a bush: claw, small leap, wakes when its plant is cut
        SpitterBloom.cs        # the rooted flower: turning head, a fan of seeds, shut petals, a weak snap
        MossBoar.cs            # the boar: pawing, the straight charge, the stun on a wall, the gore, harrying
        BoarStance.cs          # calm, charging or stunned
        DriftSpore.cs          # the floating seedling: sideways drift in a height band, the glow and the straight bolt
        GardenArena.cs         # the hall as plain data: walls, ceiling, pillars; open floor, clamping, runs, ways round a pillar
        GardenPillar.cs        # one pillar's footprint
        GardenArenaSurvey.cs   # makes a hall from the blocks round a boss placed by hand
        GardenBoss.cs          # what both bodies share on both sides: sleep, marks, cues, the wire, posing their props
        GardenFight.cs         # what both fights share (authoritative): who is in the hall, what marks strike, wake and reset
        GardenMark.cs          # one ground mark: outline, warning and run; Covers and its GroundMark
        GardenMarkKind.cs      # what a mark announces
        GardenBlow.cs          # a blow a fight landed, for the manager to bill
        GardenBlows.cs         # each mark kind's damage, block kind and throw
        GardenBossCue.cs       # the moments the show answers
        GardenProps.cs         # poses the rig's roots, thorns, boulders, seeds and vine from the marks
        GardenAdds.cs          # the room mobs a boss called and that still live; lets go of strays and old ones
        GardenCall.cs          # one called mob: its kind, where, a spore's height and throw
        BoulderFall.cs         # the shared shockwave and the marked boulders after it; the rocks of a dead heart
        BloomLeaves.cs         # the Old Bloom's covering leaves: which one a blow falls on, its sway and its bit on the wire
        OldBloom.cs            # the rooted flower: three hearts, petals, whom a blow finds
        BloomFight.cs          # its turns of attacks, the sweep's arms, the peel, what it lets out, a heart's death
        BloomBarrage.cs        # the roots it sends at whoever keeps out of its reach, beside its other attacks
        BloomMove.cs           # its clips in attack-count order
        AntleredOne.cs         # the stag: damage by the side of the blow, stuck, charging, raging
        AntlerFight.cs         # its stalking, charge, crash, sweep, stomp, kick and leap, the batches it calls
        AntlerMove.cs          # its clips in attack-count order
        Deaths/                # what becomes of the two bosses' bodies (see "Their ends" in realm-mobs.md)
          BloomDecay.cs        # the Old Bloom's decay by time and part: withering, hearts going out, crumbling
          StagDecay.cs         # the Antlered One's: stone, moss, coming apart; its antlers stay green
          StagAfterlife.cs     # its plants and its spirit: when it shows, where it bounds, how it is posed
          SpiritPose.cs        # two clips crossfaded with the head turned to a viewer
          SprigBed.cs          # plants the fallen body, the same on every side
          Sprig.cs             # one plant: block, root, turn, size, when it opens
      BossMarks/               # what the bosses' ground marks share, whatever a boss's own mark looks like
        IBossMark.cs           # what a mark must tell the ledger: its number, clock and what is left of it
        MarkClock.cs           # lead and run of a mark's one clock
        MarkLedger.cs          # a body's live marks, on both sides: lay, run, strike; mirror from the wire, coast between snapshots
        PendingList.cs         # things that happened, each taken once by whoever shows them
      Ents/                    # the forest ent (see "Forest ent" in tower-and-bosses.md)
        ForestEnt.cs           # the body: a tree asleep, its place, walking, its clips and gait, what hurts it, the wire's stance
        EntOak.cs              # GL-free: the grown oak it passes for asleep, a function of its foot cell; which leaves have room, its
                               #   younger ages, the order its crown comes off in
        EntDecay.cs            # GL-free: what each part of a dead one looks like by the seconds since the killing blow
        EntOakMesh.cs          # GL-free: that oak through the chunk mesher, split into wood, leaves and fringe fins
        EntFight.cs            # its fight in the open (authoritative): who is near, stalking, each attack's marks, rage, the way home
        EntMove.cs             # its clips in attack-count order
        EntBlows.cs            # each mark kind's damage, block kind and throw
      Goblins/                 # the goblin: the mob, its stone aim and its torch roll
        Goblin.cs              # the goblin: body physics, throw-then-melee AI, clip/event contract
                               #   (ValidateContent), animation-driven release/impact events
        GoblinAim.cs           # GL-free low-arc ballistic solver for the thrown stones, and its lead solve
        AimTracker.cs          # a ranged mob's eye on its target through the wind-up: smoothed velocity, the
                               #   ground under it, the led launch velocity at the release (every ranged mob)
        GoblinTorches.cs       # GL-free torch roll for a goblin spawn (night, depth, one uniform roll)
      HellMobs/                # hell's mobs (see "Hell mobs"): the shared base, the two kinds, the layer difficulty
        HellMob.cs             # abstract hell mob (a RealmMob): the layer it spawned in and its layer-scaled pool
        Hellbrute.cs           # the melee brute: walk, a charge with a clear line, the melee clip's impact event
        Cinderwitch.cs         # the fire caster: the range band, a cast with a clear line, the release event's bolt
        LayerDifficulty.cs     # GL-free: the per-layer multiplier (health, damage, cast cooldown) and pack size;
                               #   ScaleBy, the rounding every realm's difficulty scales through
      Posing/                  # rig poses, namespace VoxelEngine.Entities.Posing
        IBonePose.cs           # a pose of a Blockbench rig: each bone's animated local transform
        RigPose.cs             # GL-free: composes a pose down the rig's parent chain into a part's world matrix
        RigSkeleton.cs         # GL-free: a rig resolved to indices: the whole pose in one pass (parents first), hand
                               #   anchors, and how far any clip can carry a part from the feet
        RigSurface.cs          # GL-free: random points on a posed rig's skin, with the color painted there
        SurfacePoint.cs        # one such point
        ClipPose.cs            # one clip sampled at one time as a pose, no layers (a chest's lid); default = rest
        SquashPose.cs          # a pose with one bone squashed over it, its children kept their size (a sky jellyfish's bell)
        ChainFollow.cs         # GL-free: the follow-the-leader step of a body chain with its bend limit (sandworm)
      Taming/                  # taming and mounts (see "Taming and mounts"): TameSpec and MountSpec (an entity file's tame and mount,
                               #   its seats), RiderPose (how its riders sit), RideStart (where a ride on one that never lands began), MountStaminaSpec, MountStamina and MountEffort (a mount's stamina and what it costs),
                               #   TameBond (owner, saddles, stay, a rider per seat, the net flags), Taming (what a click on an
                               #   animal does, the seat a rider gets, one feeding), TamingInteraction (the right-click on an animal,
                               #   the crouched unsaddle), PetFollow (stay or follow the owner), a companion's
                               #   PetRoam (round its owner), PetFetching and FetchErrand (drops brought to the owner) and CompanionCatchUp
                               #   (never left behind), GroundBait (a wild one eats its food off the ground), FoodTrust and FoodMood (the stages
                               #   in which food held out wins a wild one over: wary, hungry, spooked), TamedSummon (/tamed summon), MountItems (the saddle's item name)
                               #   MountChestSpec (the chests a mount can carry, where a look hits them) and MountChests (who reaches them)
      Dinosaurs/               # the underground jungle's three (see "Dinosaurs" in realm-mobs.md): Raptor and the PackOrder (a PackRole) its pack gives it,
                               #   Pterodactyl, WingRoom (room for its wings along a way) and WingCircle, Triceratops, ChargeWall (what ends a charge);
                               #   TRex with TRexBody (its parts, what a blow reaches), TRexSlumber (what wakes it), TRexGrip (its hold), TRexBlows (which TRexBlow comes next) and TRexShows
      Milking/                 # what a kind gives when milked (MilkSpec) and the milk one animal has left (MilkStore)
      Wildlife/                # the animals of the wild (see "Wildlife"): WildlifeSpecies and WildlifeSpeciesInfo (the one table, a row per species), Animal (heeding, idle habits, gaits, sleep), Deer and GrazerTuning (the deer and its kin: mountain goat, snow hare, penguin, camel, cow, ostrich), Rat (the hostile cave rat and plague rat: run in, bite, back off), Bird and BirdTuning (the shy birds: owl, seagull, parrot, and the duck, which floats; they flee), IItemThief and PrizeErrand (the item thieves' shared errand: crow, seagull), PerchSearch (the tree-top and open-water perch searches), WaterStrider (the skater of the water's surface), Squirrel and TrunkClimb (the trunk climber and its rules), Earthworm (turned up by mined earth, leashed to its patch), Tumbleweed (the ball the wind rolls, a blow in a storm), Bat (the bat and the roosting cave bat), Hummingbird and NectarVisit (the flower round), Vulture (the desert's scavenger: wheels over carrion and the badly hurt, feeds, dives), GiantScarab (the desert caves' charger: tell, horn charge, shell in front, the burrow at morning), WindSeed (the sky meadows' drifter),
                               #   AnimalSleep (one animal's bedtime, drowsiness and startled wake-ups, GL-free), the
                               #   WildlifeSpecies table, Deer (watches, bolts, grazes), Boar (neutral until
                               #   hurt, then charges and gores; the dire boar, the buffalo and the moose are the same class by ChargerTuning), Bear and BearTuning (brown and polar bear: neutral until someone comes near, a roar, then swipes and slams), Grudge (whom a boar or bear has it in for), Crab (beach
                               #   scuttler: neutral until hurt, then raises its claws and pinches), KingCrab (the beach
                               #   miniboss: threatens, pinches, a telegraphed slam, claws up guard its front), FlyingAnimal
                               #   (lands, rests, takes off; posture for mirrors), Crow (flock pest: swoops, pecks, caws),
                               #   WildlifeCalls (one species' ambient call on a randomized timer, played when one is in earshot), WildlifeCallSet (the crow's caw, the duck's quacks and the boar and dire boar grunts), WaspBuzz (the loops of the wasps' wings),
                               #   GiantWasp (its nest's guard: circles, dives, stings, backs off, goes home),
                               #   Dragonfly (waterside hunter: darts and bites), JungleStalker (hides, crouches, pounces,
                               #   retreats; also the frost stalker, by StalkerTuning: one record of numbers per kind),
                               #   Yeti (swipe, ground slam, lobbed boulder, chilling roar), FrostWisp (follows, casts chilling bolts, drains warmth), VenomSpitter (keeps its distance, spits venom globs),
                               #   Scorchback (Charred plated beast: hurt it curls into a ball that takes less, rolls, and lunges; only the lunge hurts),
                               #   FireSalamander (Charred lizard: neutral until hurt, then hisses, runs its attacker down, a burning bite),
                               #   FireWisp (flame spirit leashed to the lava it rose from: casts firebolts at trespassers, friendly to the wisp charm's wearer),
                               #   CorpseBloom (rooted jungle ambusher: poison burst and a lingering cloud), Centipede (jungle hunter: its head crawls every surface on a CrawlDrive, bites with venom),
                               #   CentipedeRig (the model's joints front to back and their link lengths), CentipedeSpine (its body chain: the joints trail the head's path round turns and up walls),
                               #   AquaticAnimal (a swimmer: kept under the surface, beached it flops and suffocates; posture bits), Fish (cod, salmon, tuna, trout, catfish: a school, darts from a threat), Shark (charges and bites), Jellyfish (drifts, stings what touches it),
                               #   SkyJellyfish (the sky islands' giant: glides down, pulses itself back up, carries whoever stands on its bell),
                               #   the critters (one hit point, never noticing anybody): FlyingCritter and Critter (their flying and walking
                               #   bases), Firefly (the glowing flies: firefly night swarms and hell's ember fly), Butterfly (day flutterer), Beetle (the beetles: beetle, scarab, cinder beetle, dung beetle, ladybug), Frog (the frog and the dart frog, whose skin is a touch effect)
                               #   (waterside hopper), ShellCritter (snail, crystal snail, hermit crab, skull crab: withdraw into the shell while somebody is near; a hurt skull crab pinches with poison), SkittishCritter and SkittishTuning (mouse, lizard, grasshopper, jerboa: bolt from whoever comes near), Moth (four species on one rig: moth, ember moth, frost moth, ash moth), LightLure (the
                               #   reusable light-drawn flight: the nearest glow in sight, circled), CritterHours (any / day / night, and the night-factor rule)
        Sky/                   # the sky islands' animals (see "The sky islands' animals"), namespace VoxelEngine.Entities.Wildlife.Sky
          SkyManta.cs          # the gliding giant: follows its circle, beats, glides, rolls, banks; leaves when hurt, comes to its food; tamed it hovers or follows
          MantaHover.cs        # GL-free: where a manta hovers beside somebody
          MantaCircle.cs       # GL-free: a circle in the air, a mate's own one, the spot at an angle
          CloudSheep.cs        # the woolly grazer: fear, bounds, the slow fall, the fleece and its regrowth
          ShrineFox.cs         # the leading fox: its errand from watching to vanishing
          FoxMood.cs           # what the fox is about
          FoxTrail.cs          # GL-free: the walkable way over its island to the cell of the cache
      SkyMobs/                 # the sky islands' mobs (see "Sky mobs"): the shared base, the two kinds, the zone difficulty
        SkyMob.cs              # abstract sky mob (a RealmMob): the zone tier it spawned in and its tier-scaled pool
        Galeraptor.cs          # the dueling flyer: FlightTuning and the RaptorPhase machine (swoop, opening, volley, gust, boulder)
        RaptorPhase.cs         # the galeraptor's phases (hover ... boulder fall), their wire values
        RaptorAttack.cs        # its four attacks: swoop, volley, gust, boulder
        SwoopPlan.cs           # GL-free: a committed swoop's fixed line and the landing spot past its target
        GustPush.cs            # GL-free: how far a push may slide a target before a ledge (SafeBlocks, CapSpeed)
        RaptorMark.cs          # the ground its gust or boulder will strike, fixed as it aims; never drawn
        RaptorMarkKind.cs      # which of the two: a cone or a disc
        Cloudgolem.cs          # the ground bruiser: walk with ledge caution, the slam clip's impact event, the shockwave
        SkyDifficulty.cs       # GL-free: the zone tier's multiplier (health, damage), pack size, the bruiser's big-zone gate
      CaveMobs/                # the cave sub-biomes' mobs (see "Cave mobs"): the shared base, the three kinds, the depth tier
        CaveMob.cs             # abstract cave mob (a RealmMob): its depth tier, fixed at spawn, and its tier-scaled pool
        CaveDifficulty.cs      # GL-free: the depth tier of a y (TierAt), Clamp, the tier's multiplier (health, damage)
        CaveCaster.cs          # abstract caster: the range band, a cast with a clear line, the release event's missile
        CasterTuning.cs        # one caster kind's numbers (body, gait, band, cast pace, missile speed and damage)
        MeleeBrute.cs          # abstract brute: walk in, the melee clip's impact event, a blow with knockback and burning
        BruteTuning.cs         # one brute kind's numbers (body, gait, reach, blow, knockback, burn share)
        Shardling.cs           # the crystal caves' caster (a CaveCaster): its shard chills
        Sporeling.cs           # the fungal caves' walker: the melee clip's impact event as a spore burst (InBurst)
        Magmaborn.cs           # the magma deep's brute (a MeleeBrute): a burning blow
        CinderKnight.cs        # the volcano dungeon's armored brute (a MeleeBrute)
        Ashcaller.cs           # the volcano dungeon's caster (a CaveCaster): burning magma bolts
        MagmaElemental.cs      # the volcano dungeon's boss, the body on both sides: clips by attack count, state, marks, damage rules
        MagmaFight.cs          # its fight (authoritative): stations, phrases, attacks laid as marks, strikes, phases, reset
        MagmaArena.cs          # the chamber as the fight reads it: center, lava height, arms, stations, sectors, footing
        MagmaBreaks.cs         # GL-free: which breakable arena pieces are cracked or gone: the cap, the crack warning, mending
        MagmaBreakStage.cs     # Whole / Cracked / Glowing / Gone
        MagmaGroundAttacks.cs  # GL-free: the surge down a walk and the eruption round the deck, laid as marks
        MagmaPhrases.cs        # the phrase book per phase and the rule that picks the next phrase
        MagmaRanged.cs         # GL-free: where its ranged attacks land (the lance's fan, the barrage's row, the ground under a fighter)
        MagmaMark.cs           # one ground mark of an attack: kind, outline, clock; Covers and its GroundMark
        MagmaMarkKind.cs       # what a mark announces (surfacing, slam, crush, smash, sweep, boulder, surge, eruption, bomb)
        MagmaMove.cs           # its clips in attack-count order
        MagmaAttack.cs         # the attacks a phrase is made of
        MagmaBlow.cs           # a blow the fight landed, for the manager to bill
        MagmaFall.cs           # a boulder or bomb the fight set flying
        MagmaCue.cs            # the clip moments the show answers (surface, roar, death burst)
      PyramidMobs/             # the desert pyramid's undead (see "Desert pyramid mobs" in realm-mobs.md)
        Mummy.cs               # the slow, tough melee brute with a lunge; rises from a sarcophagus or out of the sand,
                               #   sinks by day once its leave is spent; undead, weak to fire
        MummyEntrance.cs       # how a mummy enters the world, the clip it opens with (none, out of the sand, from its
                               #   sarcophagus)
        Pharaoh.cs             # the throne's miniboss, its body: seated, eyes dark, until its fight, held while watched; clips and cues,
                               #   what a blow does to it (outside, sand, ward, stagger), the mask at half health, its wire state
        PharaohMove.cs         # its clips in attack-count order, which a client's mirror replays
        PharaohCue.cs          # the clip moments the show answers
        PharaohCombat.cs       # the fight, authoritative side: who fights it, which move next and for whom, the scarabs' chase, the storm's eye
        PharaohMoves.cs        # the choreography: each move's marks and orbs as beats timed by its clip's events
        PharaohStrikes.cs      # bills the marks: the hardest blow a fighter and frame, sparing, mercy after a pull
        PharaohWard.cs         # when the sand ward rises and falls, the swallowed shots sent back
        FighterTrack.cs        # what is remembered of one fighter: ground, neglect and patience, what spares them
        PharaohArena.cs        # the hall as the fight sees it: places in it, walls, clamping
        PharaohMark.cs, PharaohMarkKind.cs  # one thing that lies, stands or runs in the hall: outline, lead and run, where the blade is
        PharaohGround.cs       # what each mark covers among the others (shade, beams stopped by obelisks) and its GroundMarks
        PharaohBlow.cs, PharaohBlows.cs  # a landed blow for the manager to bill; the blow of each mark kind
        PharaohShot.cs         # a cursed orb to let fly
        PharaohProps.cs        # poses obelisks, scarabs, sun disc, hook and thrown khopesh from the marks
      TowerMobs/               # the battle tower's mobs (see "Skeleton" and "Battle tower"): the skeleton, the Skeleton
                               #   King and the floor-tier pile waves and limits
        Skeleton.cs            # the undead archer or warrior (a RealmMob, Role by kind): melee stab or punch at its impact
                               #   event, the archer's bow shot at its release event inside its band with a clear line (it
                               #   backs away nearer), two attack clips over one count, its role, outfit and wire look byte
        SkeletonRole.cs        # Archer / Warrior: how a tower skeleton fights, named by its entity kind
        KingWindup.cs          # the Skeleton King attack winding up as it was aimed (variant, feet, facing, length, rise lines)
        SkeletonArmor.cs       # None / Leather / Copper: one piece of a skeleton's outfit
        SkeletonOutfit.cs      # GL-free: a skeleton's armor (one of 16 head/chest/legs outfits), its roll by role, its
                               #   damage share and the rig parts covered by each slot
        SkeletonRattle.cs      # the skeletons' ambient bone rattle: a randomized timer plays a skeleton_rattle clip when a
                               #   skeleton is in earshot of the camera (World ticks it; injected play and random, GL-free)
        SkeletonKing.cs        # the tower boss (a RealmMob, IsBoss, IsUndead): slam, volley, summon, eruption and rain over one count,
                               #   the ward (ScaleDamage), its running eruptions and rains and their cues, the wind-up telegraph,
                               #   the leash to its home (HomeMove, EnforceLeash), the unengaged reset, the volley burst and its
                               #   scatter, the slam's landing cue for the ground heave
        SkeletonKingBrain.cs   # GL-free: phases by health share (the first observation silent, a phase change owes a summon,
                               #   the second form a roar), a weighted attack pick over what range, sight and cooldowns allow
                               #   (never three in a row) with an injected roll, the phase-3 second form
        SkeletonKingAttack.cs  # None / Slam / Volley / Summon / Eruption / Rain / Charge / Cage / Whirl / Roar
        BoneEruption.cs        # GL-free: the king's block rise, 1-3 fanned lines whose points crack then burst in order
        BoneRain.cs            # GL-free: the king's rain, its seeded marked spots and the one fall after the delay
        BoneCage.cs            # GL-free: the king's cage, a seeded ring of spots with one gap and the one burst after the delay
        BoneBurst.cs           # GL-free: the king's volley as a burst, its bones due one after another over a window
        SkeletonKingHome.cs    # where a king is leashed: its tower (or none), the altar-top feet, the leash radius
        TowerDifficulty.cs     # GL-free: the floor tier's pack size (PackSize) and piles per pile spot (PilesPerSpot), clamp
        TowerFloorRef.cs       # the tower (by placement cell) and floor whose lock a bound skeleton counts toward
      Voices/                  # what mobs sound like besides hit and death: EntityVoice (the entity file's voice compiled), MobVoices (plays it)
      Sandworms/               # the desert boss (see "Sandworm"): the mob, its chain, its brain, its body and its pose
        Sandworm.cs            # the mob: the head is its position, the exposed segments by the sand surface, the segment hit tests and
                               #   damage split, its tint and hit sound, the contact test; also the client mirror mode (phase, target and velocity from the server)
        SandwormBrain.cs       # GL-free state machine: thump, dig, breach, air (dive or slide), dash, retreat; the head velocity and the signals
        Moves/                 # GL-free set pieces, one class each on SandwormMove (when it wants to start, how it begins and steps):
                               #   CallMove, CoilMove, EncircleMove, LeapMove, QuicksandMove, RidgeMove, SpitMove, TailSlamMove,
                               #   StandMove (the stand, its attacks dealt by StandBag)
        SandwormPhase.cs       # every phase; the number is the wire's, so a new one goes last
        SandwormColumn.cs      # GL-free: the pose of the standing worm by phase and clock, and when its plates are open
        VenomShot.cs           # GL-free: one mouthful of venom let go: where it lands, its flight, whether it bursts
        SandwormStance.cs      # GL-free: what the body is posed from (phase, its clock, facing, the set piece's point)
        SandwormPosture.cs     # GL-free: what the body does beyond trailing the head: settles, rears, slams, coils, stands, dies
        SandwormPulse.cs       # GL-free: the waves down the body, a blow's ripple, petals, teeth and plates, the collapse of a dead one
        SandwormBody.cs        # GL-free: the capsule of each segment a blow finds, as long as it is drawn
        SandwormTrail.cs       # GL-free: where a server's worm was a moment ago, for swings at the body a client saw
        SandwormMirror.cs      # GL-free: what a client's copy knows instead of a brain; replays the set pieces from point and yaw
        SandEruption.cs        # what the points erupting this step do, billed once a target for each ridge or ring
        ScarabMounds.cs        # GL-free: where the scarabs of a call come out and those of a stand land, from a point and a yaw
        QuicksandPool.cs       # one pool it left, of quicksand or venom: its center and the seconds it has left
        SandRidge.cs           # GL-free sand ridge: a line from the head, each point marked by the front then erupting after a delay
        SandRing.cs            # GL-free encircle ring: rings closing on a center, one gap left open, each marked then erupting
        SandwormChain.cs       # GL-free follow-the-leader chain of segments: fixed link lengths, a bend limit, the taper
        SandwormPose.cs        # GL-free world matrices of the model parts: a segment's, the inner tooth ring's, a petal's, a plate's
      Dummies/                 # the training dummy (see "Training dummy"): TrainingDummy (the body, its hits and its sway),
                               #   DamageMeter (the damage per second over a bout, and how it is written)
      Crawlers/                # the mobs that walk every surface on solved legs (see "Spiders", "Scorpion")
        CrawlerMob.cs          # abstract crawler (a CaveMob) on a CrawlDrive: the ranged shot's aim and release,
                               #   the drawn orientation, its part matrices, wire stance and model contract
        CrawlDrive.cs          # the crawl of a mob on any surface (crawlers, the centipede's head): toward its target,
                               #   the leap and the path when it stalls, the ceiling drop, the knock off a wall
        CrawlOrder.cs          # what a mob asks of its CrawlDrive for one frame
        CrawlerNavigator.cs    # GL-free: notices a stalled chase, follows a planned path foothold by foothold
        CrawlerPathfinder.cs   # GL-free A* over block faces: along a face, climb, wrap an edge, let go and fall
        CrawlerFoothold.cs     # one path step: an air cell and the face held there, its body center, a fall marker
        Spider.cs              # the giant spider, the broodmother and the spiderling: the bite's impact event, the web
                               #   shot (not a spiderling's), death on its back
        SpiderKind.cs          # which Spider a spider is: regular, broodmother, spiderling
        Scorpion.cs            # the giant scorpion: sting first, pinch while the sting recovers, spit out of reach,
                               #   which blow landed
        ScorpionStrike.cs      # which of its three attacks a scorpion landed
        SurfaceCrawler.cs      # GL-free body physics on any face of the grid: cling, climb a wall, wrap an edge, fall,
                               #   float and grab; a leap's launch velocity
        CrawlFrame.cs          # GL-free: the six faces by wire index, a heading as an angle on a face, the body rotation
        CrawlerRig.cs          # the leg contract read from a model once: hips, segment lengths, resting foot points
        CrawlerLegs.cs         # the eight feet: planted holds probed in the world, alternating steps, the feet's plane
        LegIk.cs               # GL-free analytic two-bone solver: upper and lower rotations that put the foot on a point
        CrawlerPose.cs         # the IBonePose of a crawler: clips for the body, solved legs unless the action keys them
      Slimes/                  # the slime: the mob, its sizes and its merge
        Slime.cs               # a slime: a gel cube that hops toward the player and only hurts on contact while it is off the ground
        SlimeMerge.cs          # GL-free slime merge: who merges (same size, touching, past the cooldown),
                               #   the merged size, center and health
        SlimeSize.cs           # GL-free per-size slime stats: body scale, health, contact damage,
                               #   loot rolls, each 1 + (size - 1) * its config step; the spawn size roll
    Farming/                   # farming, namespace VoxelEngine.Farming: tilling, farmland moisture, crops, harvest
      Tilling.cs               # GL-free: what a hoe makes of a cell (tillsTo, an open top, the plant over it) and its stage
      TillItem.cs              # the hoe (use.action "till"): till the aimed cell, wear the hoe, its use delay
      PlantCropItem.cs         # seeds (use.action "plant_crop"): plant the crop on its farmland in its first stage
      FarmlandMoisture.cs      # GL-free: wet while water stands within FarmlandWaterReach, same level or one above
      CropHarvest.cs           # the right-click and scythe harvest of a ripe staged block: loot (authoritative), reset stage
```
