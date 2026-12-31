# Layout, part 2: Graphics through Rendering

File tree of `OpenGLTest/src/` (part 2 of 4): Graphics, Interaction, Items, Juice, Lod, Magic, Networking, Particles, Platform, Player, Rendering.

```
    Graphics/                  # GL resource wrappers: Mesh, Shader, textures and the atlases,
                               #   the block/item mesh caches, cutout mips, tile materials
      BlockCubeCache.cs        # lazily built cube meshes, one per block type, always the whole object (`WholeModel`, GL-free: a two-cell block's halves stacked, a multiblock's volume, fitted to one cell; `GetLookAt` spins it about its visual center)
      BlockCubeEmitter.cs      # GL-free geometry of a block's standalone cube copies (debris chips, the color chip, a modelTint
                               #   plant's debris model): a unit cube in its face tiles or biome tint tiles, or a baked model
      BlockEmissive.cs         # a block's emissive JSON: strength and the optional tile filter (TileMaterials spreads it)
      CutoutMipmap.cs          # GL-free coverage-preserving mip chain for cutout tiles (alpha rescaled per level)
      FluidLayerSprites.cs     # a filled bucket's pixels: the base sprite under a drawn fluid layer recolored to the liquid's ramp, and its glow mask
      ItemMeshCache.cs         # lazily built extruded-sprite meshes plus their GL textures, with per-frame meshes for looping sprites, the held-model mesh of a 3D item (TryGetShape) and the flight model of one that flies as its own shape (TryGetThrown)
      GpuMemory.cs             # the GPU's dedicated memory from the NVX or ATI extension (null when neither), read once at startup
      HardwareProbe.cs         # the thin GL adapter: GL renderer and vendor, GpuMemory, cores and RAM -> HardwareInfo
      Mesh.cs                  # an indexed triangle mesh in the shared Vertex layout (ushort or uint indices), with its vertex
                               #   bounds (BoundsMin/BoundsMax) for the entity draw culls
      MeshVertexArray.cs       # the one vertex array all meshes draw with, pointed at a mesh's buffers per draw
      Shader.cs                # a compiled GL program from vertex/fragment sources, with
                               #   an optional defines prefix (the CHUNK_DRAW variants); CreateCompute builds a
                               #   compute program (the Hi-Z build and cull)
      TextureFolder.cs         # the block tiles under textures/blocks and its group folders, by file name; refuses two of one name
      TextureAtlas.cs          # loads the individual block textures in
                               #   assets/textures/blocks/*.png into one TEXTURE_2D_ARRAY at startup (Prepare decodes on any
                               #   thread, Upload is the GL part), and the
                               #   index-parallel material and emissive-mask arrays (BuildMaterial, BuildEmissive);
                               #   cuts the spritesheets and turf sheets into tiles and paints the PaintedTiles;
                               #   TileOpaque marks the fully opaque slices the shadow caster merge may use
      TextureLoader.cs         # uploads textures for the shared Vertex layout
      ImageFile.cs             # reads a PNG as top-first RGBA, decoded ahead by the startup workers when it is queued
      PngFile.cs               # writes GL read-back pixels (bottom-first) as a PNG: screenshots and the menu backdrop
      TileMaterials.cs         # the per-atlas-layer material table the world fragment shader indexes by fLayer:
                               #   metallic, roughness, normal strength and emissive strength
      Vulkan/                  # the Vulkan renderer: the GL calls the game makes, recorded as Vulkan (see "The Vulkan renderer")
        VulkanBackend.cs       # the composition root behind the function table: owns every part below, frame end and present, disposal
        VulkanDevice.cs        # instance, GPU pick, device, queue and the features required (Unsupported says what a machine lacks)
        VulkanException.cs     # thrown for a GL feature the backend does not map and for failed Vulkan calls
        VulkanMemory.cs        # suballocates device memory by use, spills to shared memory when the card is full; MemoryBlock.cs, GpuAllocation.cs, MemoryUse.cs, PageMemory.cs are its parts
        SparsePages.cs         # the memory blocks behind sparse buffers: committing them and taking them back
        CommandStream.cs       # command buffers, submission on a timeline, and what is freed once the GPU is past it
        ImageBarriers.cs       # image layout changes and the barriers between uses (ImageUse.cs)
        VulkanBuffers.cs       # GL buffer objects: storage, uploads, renaming of the ones filled every frame
        VulkanTextures.cs      # GL textures, samplers and framebuffers: storage, uploads, copies, mipmaps, read-back
        VulkanPrograms.cs      # compiles and links shaders into modules and layouts, and the compute pipelines
        GraphicsPipelines.cs   # the graphics pipelines by PipelineKey.cs, their warm-up on worker threads, the driver cache on disk
        PipelineArchive.cs     # the list on disk of the pipelines earlier runs drew with, by program hash
        PipelineStates.cs      # GL enums to Vulkan blend, compare, topology and vertex formats
        VertexLayouts.cs       # a vertex array as one program reads it, each distinct layout kept once
        RenderState.cs         # the GL state a draw reads (blend, depth, cull, masks, viewport, scissor)
        RenderPasses.cs        # begins passes at the first draw, folds clears into them
        FeedbackLoops.cs       # draws that sample the image they render to
        GlBindings.cs          # what is bound to each texture, image and storage unit
        DrawRecorder.cs        # a draw or dispatch: pipeline, dynamic state, descriptors, uniforms, then the command
        VulkanQueries.cs       # timer queries and fences
        PresentThread.cs       # hands finished frames to the window on a thread of its own
        WindowTarget.cs        # the swapchain, present mode and the final upside-down copy to the window
        EntryPoints/           # one static function per GL call, by area (state, buffers, textures, framebuffers, programs, draws)
        Objects/               # the plain objects behind GL names: buffers, textures, samplers, framebuffers, vertex arrays, programs
        Shaders/               # GlslTranslator.cs (GL-free: GLSL for Vulkan, tested), its result types, SpirvCompiler.cs (shaderc, cached on disk)
    Interaction/               # GL-free block interaction rules: raycast, mining, combat, placement, support,
                               #   doors and tall blocks, multiblocks, the selection outline, chat commands;
                               #   and the World components that run them for a player: block edits,
                               #   placement, left and right click, throws, station clicks, mob strikes
      BlockEditor.cs           # World component: the removal edit paths (RemoveBlock, FellWood, tall blocks),
                               #   multiblock convert/revert, toppling-tree landing, the prediction report, LOD notify
      FellRemesh.cs            # holds a fell's chunks on their mesh until the falling tree's worker mesh is in (a client's
                               #   removed tree cells too, until their fell message claims them), with timeouts
      QuenchInteraction.cs     # a right-click on water wets the held flour into dough (recipes/quench)
      ArcanaWorksInteraction.cs # the arcana works' right-clicks: feed and stir an alembic; put an orb on an
                               #   orb table; let a held partial orb's gas out (crouched)
      ArcanaWorksOutlet.cs     # the arcana works' drops, sounds and item pipes in the world (IArcanaWorksOutlet)
      OrbTableInteraction.cs   # a player at an orb table: put an orb on, open the screen, judge and apply each press on it
      OrbTableMove.cs, OrbTableAction.cs # one press on the orb table's screen: pick, infuse, stop, put or take orbs
      StageWorkInteraction.cs  # the click that works a staged block by hand (a knife on a cheese)
      ShearInteraction.cs      # the right-click with a knife that shears a cloud sheep
      DummyInteraction.cs      # the sneaking right-click that takes a training dummy back
      SignInteraction.cs       # the empty hand's right-click on a sign, which opens it to write
      SideConfigInteraction.cs # opens a pipe's side configuration or a machine's screen (MayConfigure), Apply sets a role or cuts a side
      MetalLadle.cs            # filling the vessel in hand with a furnace's molten metal, at the furnace or its faucet
      SmelteryInteractions.cs  # the smeltery's clicks (built by BlockInteractions): the empty hand's metal list claim, the
                               #   metal pick, a faucet's pour on and off into the mold under it
      BellInteraction.cs       # World component: the right-click that rings a bell (the authoritative side strikes, a client claims)
      BlockInteractions.cs     # World component: the campfire, quern, kiln and cast mold right-clicks, openables
      BlockPlacer.cs           # World component: placement by a PlacementPlan (PlaceBlockAtFace and its callers), the place pop,
                               #   pick block, the last placement hit
      Players/PlayerActions.cs # World component: any player's block actions: aim, break, reap, place, swim through pads
      BlockRaycaster.cs        # the DDA block raycast + line-of-sight segment test, split out of Camera.cs
      BlockSupport.cs          # GL-free needsSupport rule: the cell holding a block up (below, or
                               #   behind the front of a support "attached" block)
      CrouchBridge.cs          # GL-free crouch bridging target: the block underfoot and its outward face a crouched look
                               #   down at its edge places against (outline, placement and the server's Place replay)
      WeaponPace.cs            # GL-free: a melee weapon's damage per second and average hit from its swing pattern
      ChopRow.cs               # the row of a wide trunk one chop shares its damage over: which blocks, dealing, taking it down
      Combat.cs                # GL-free punch rules: the forward cone (30° half-angle), whom a left click strikes (GatherTargets)
                               #   and entity damage, shared by the punch loop and the tests
      SwingTarget.cs           # one mob a left click reaches: how far, and the very point struck
      DoorState.cs             # GL-free state byte of an openable block: facing in bits 0-1, the
                               #   open bit 2, a side-hinged block's hinge bit 3, the shape counts
      DoubleDoor.cs            # GL-free double-door rules: a door's latch side, its partner (same facing,
                               #   opposite hinge, read off the state bytes) and the state a placed door starts with
      LeftClickAction.cs       # World component: the crosshair target, mining (UpdateBlockBreaking), the punch, what a
                               #   landed swing strikes, the look-at label and crosshair state
      BladeAttack.cs           # the left click with a blade: slice combo, sword chain and heavy charge, scythe sweep
      MinedDamage.cs           # where a mined block's damage is kept: WoodDamage for natural wood, BlockWear for the rest
      Mining.cs                # GL-free mining rules: the tools/requiresTool gate, the right-tool rule
                               #   (IsRightTool: anything else mines like a bare hand), block damage per
                               #   hit and hit pace shared by the break loop, the server's BreakProgress and the tests
      RailMining.cs            # the held left click on laid track: aim, blows, progress, the marked section
      MobStrikes.cs            # World component: a landed hit's damage, shove, sparks and floating number
      Multiblock.cs            # GL-free multiblock structure rules: the cells of a volume of any size
                               #   (Offsets(size)), the state byte (facing + offset from the anchor),
                               #   anchor resolution, the integrity check, Convert and Revert
      MultiblockPlacement.cs   # which volume of a given size a right-click meant: the rightmost, then
                               #   lowest candidate holding the clicked cell, and the facing the opening takes
      Placement.cs             # GL-free placement rules: which cell a right-click fills (a stack
                               #   flagged replaceableByPlacement, layered snow, is taken over in
                               #   place), what a placement may write over, and TryMount (a torch
                               #   on a block's side becomes its wallBlock, facing the hit normal; the look's facing or stage)
      RightClickAction.cs      # World component: the right-click chain (TryUseSelected: stations, the spell table,
                               #   a staff's cast, the item's use, placement; one overload hands back the outcome)
                               #   and the timed use charge
      ChargeCasting.cs         # the local player's spell charge: begun by a held right-click on a staff, released as a
                               #   cast, dropped by a slot change, a screen or a blow; predicts what the server times
      RightClickOutcome.cs     # what claimed a right-click: a station, a chest, the spell table, a waystone, a tower altar, the item's use, a placement or a cast
      SelectionOutlineMesh.cs  # GL-free selection outline: thin beams (no glLineWidth), one per segment
      HitboxUnionEdges.cs      # GL-free: the edge segments of the union of a block's hitboxes (no lines on seams)
      Outlines/
        OutlineShape.cs        # GL-free: what one whole object's outline is drawn round: its cells' boxes, or a wheel's disc
        HiddenLines.cs         # GL-free: the parts of a preview's outline the object itself would hide from the eye
        OutlineCache.cs        # the last outline's segments, rebuilt only when its shape or growth changes
      Planning/
        PlacementPlanner.cs    # the rules of one placement: which cells it fills, as what, and whether it may; writes nothing
        PlacementPlan.cs       # GL-free: the planned cells and their joint outline, for the placement and its preview alike
        PlannedCell.cs         # one cell of a plan: block and state byte
      SelectionPulse.cs        # GL-free twin of the outline's breathing opacity (steady while mining)
      SliceCombo.cs            # the blade's two-phase slice combo: press/click/queue/advance state
      SwordCombo.cs            # the sword's cut / back cut / chop chain: click/queue/advance state and the
                               #   window after a swing in which a click let go continues the chain
      SwordSwing.cs            # the three sword swings, in chain order, and the tool swings and the heavy blow outside it
      HeavyCharge.cs           # GL-free click-versus-hold rule of a blade's press (tap, charge, heavy with its share, late)
      ScytheSweep.cs           # GL-free scythe harvest rules: where a swing's harvest is centered, the cells round it nearest first
      ReapSwing.cs             # GL-free: a scythe's one swing as the left click drives it (start, the strike and the harvest at its
                               #   impact, no second swing until it has played out)
      ReapStep.cs              # what a ReapSwing asks for on one update: none, start, land
      SwingAim.cs              # GL-free: what the crosshair ray of a click rests on, and which mobs it leaves the click to
                               #   (a nearer block takes it; read by Combat.GatherTargets)
      SwordSwings.cs           # GL-free per-swing rules: the chain's successor, power, targets, cone vs
                               #   hemisphere, shove and hit-stop weight
      WholeBlock.cs            # GL-free: the object a world cell belongs to (multiblock anchor, a two-cell block's lower half), for whatever names the block under the crosshair; a half's present other half the whole object's boxes (BoxesAt) for the face highlight, cracks and pop, and its one outline (OutlineAt)
      TallBlock.cs             # GL-free two-cell block rules (a door, a waystone; a wide workbench and a long sarcophagus, SideOffset): each
                               #   half's partner cell and block, and the lower (main) half every half drops and picks as
      CraftingStations.cs      # GL-free: the crafting stations (a workbench) within reach of an eye and the upgrades each
                               #   carries, for Inventory.NearStations; the card's "at a Workbench with a saw" (Where)
      Ghosts/                  # GhostCell (missing, done, wrong), GhostLook (none, outline, block), GhostSpot, MultiblockGhost: the
                               #   structure a held book shows in the world, SiteGhost: the big machine to set down; GL-free
      Wheels/                  # the big water wheels: WheelCells (GL-free: which cells of a wheel stand, what one may stand in, a
                               #   blast's clear of the rest) and WheelEdits (World component: place, take down, preview, the
                               #   sweep that grows or drops an old one)
      Stations/                # clicks every kind of station shares
        StationTakeOut.cs      # BlockInteractions component: a crouched right-click takes all of a station's inputs back out
      Upgrades/                # a crafting station's upgrades (a saw, a wirecutter, the King's Jaw on a workbench)
        StationUpgrades.cs     # GL-free: which upgrade an item sets, whether any is set, the state with one set or taken off
        ChestUpgradeInteraction.cs # BlockInteractions component: an upgrade kit on a chest makes it the next one, contents kept
        StationUpgradeInteraction.cs # BlockInteractions component: a right-click sets an upgrade on both halves, refuses
                               #   a copy with a toast; opens the window, takes a tool off, wears one, hands a break its loot
        NearStationTools.cs    # GL-free: the tools a crafter's recipes would wear, one per upgrade in reach (NearStationTool)
        NearStationTool.cs     # one of them: its station's cell, the upgrade, the crafts it has left
        BarrelInteraction.cs   # BlockInteractions component: pouring into a barrel, scooping out of it and putting things in
        CokeOvenInteraction.cs # BlockInteractions component: loading, feeding, emptying and tapping a coke oven
        StationFittingInteraction.cs # BlockInteractions component: builds a shell around its found part (a bare hand
                               #   shows the hint), fits a smeltery's retort
      ThrowAction.cs           # World component: Q drops, the throw charge and release, a bow's shot (ShootFor),
                               #   the projectiles in flight
      BowShot.cs               # GL-free bow shot rules: drawing needs ammo, the least release, speed and damage by
                               #   the draw, the critical full draw
      AimSpread.cs             # GL-free stray of a shot or throw launched on the move: a cone widening with speed
    Items/                     # the Item class hierarchy ItemFactory hands out per use action, and the registry
      MaterialAge.cs           # the ages a player goes through by the metal they make (oak, bronze, steel, magmasteel)
      BlockItem.cs             # the Item every placeable block also is, so hotbar,
                               #   drops and recipes resolve both through ItemRegistry
      SweepProfile.cs          # a scythe's sweep (radius and block tag), from an item's sweep object
      BowProfile.cs            # a bow's ammo, speed, damage, arrow gravity, string and volley, from an item's bow object
      ThrowBolt.cs             # a throwable that flies off at a click: speed, gravity, life, cooldown (throwBolt)
      ShotLook.cs              # what a bow's shot leaves in the air at a full draw, as sprite particle names (bow.fullDraw)
      BladeHold.cs             # how a blade sits in the fist (grip, sharp side, flipped) and its sprite-space matrix
      RodProfile.cs            # a fishing rod's cast speed and line (the tip in sprite space), from an item's rod object
      GrappleProfile.cs        # a grappling hook's reach, reel speed, models and strike on a mob, from an item's equip.grapple object
      PetrifiedForm.cs         # what a petrified item turns back into: an item, a mob or a garden's small key
      GlideProfile.cs          # a glider's level and dive speeds or a parachute's sink and steering, and its model, from an item's equip.glide object
      FistProfile.cs           # what gloves add to a bare hand (punch damage, undead share, block share, onHit), from equip.fists
      BaitProfile.cs           # what an item does on a rod's hook (range and bite factors), from an item's bait object
      BucketPickupItem.cs      # scoops a targeted fluid source into the item (empty bucket)
      BucketPlaceItem.cs       # pours a fluid source into the targeted cell (full bucket), becoming the empty item again (kept full in creative)
      CrucibleInventory.cs     # GL-free helper that adds a crucible and hands back its stack
      LiquidVessels.cs         # the one liquid-vessel rule: Judge (takes, holds something else, full, no container, not heatproof),
                               #   Fill by ml with the bucket -> liquid-form morph, SettleEmpty back to the empty form, MayStandAsCrucible
      VesselVerdict.cs         # why a container refuses a liquid (or that it takes it)
      FluidLayer.cs            # what a filled bucket shows: three heights and each liquid's colors, as item frames
      CrucibleItem.cs          # a vessel whose molten contents ride on its own ItemStack
      FirestarterItem.cs       # the firestarter's own code class: the worked example of a per-item override
      GrowItem.cs              # ash: grows the tree the targeted cell belongs to by a few pulses, or the unripe crop it holds by a few stages
      GuardProfile.cs          # how an item guards (JSON guard): stamina per block, raise time, heavy blows, sound
      HeavyProfile.cs          # a sword's charged heavy blow (JSON heavy): charge time, damage factor, stamina cost
      DrinkItem.cs             # a drink (drink): gives its status effect, spent once, refused while the effect is on
      DrinkProfile.cs          # what a drink gives: effect and seconds, and the empty vessel it leaves
      SipProfile.cs            # what a vessel of a liquid is drunk by: which liquid, how much a sip takes and heals
      HealItem.cs              # restores health (a bandage): heals the player the use
                               #   runs for by PlayerConfig.BandageHealAmount
      IgniteItem.cs            # strikes a spark at the aimed block: a dry explosive block primes, a fully built firepit lights
      IItemUseWorld.cs         # what an Item override may query and change during Item.OnUse
      Item.cs, ItemFactory.cs  # the abstract item; the per-use.action factory building the singletons
      ItemRegistry.cs          # every item by shared id: pure items (vine, branch, flint, ...) plus
                               #   one BlockItem per placeable block
      WireProfile.cs           # an item that is strung as a wire: flow, insulation, strand texture
      RailRole.cs              # what an item is to the railway (JSON rail): track, cart or chest cart
      ShrapnelProfile.cs       # GL-free one hit's bone-shrapnel payload and the rule that resolves it from the
                               #   held weapon and the worn bone_shrapnel ability
      RestoreManaItem.cs       # a mana draught (restore_mana): refills a share of the pool, spent once, refused at a full pool
      ItemUseResult.cs         # outcome of Item.OnUse: did the use take effect, what
                               #   the tool morphs into, and whether the player punches
      PlaceEntityItem.cs       # sets up a fixture entity (place_entity): the training dummy
      PlaceStackItem.cs        # builds up a multi-state block (flint or obsidian on a pebble pile)
      PlaceIngotItem.cs        # lays an ingot onto an ingot pile or grounds a fresh one (mixed metals)
      PlainItem.cs             # a plain pickup: no right-click behavior (vine, branch, compass)
      PlantTreeItem.cs         # plants a sapling of the item's Item.UseTreeName species
                               #   on the aimed ground (an acorn on dirt or grass)
      PlaceMapItem.cs          # a map (tower or volcano, use.place): starts a read of the nearest unmarked place of its kind (MapReadings)
      WaystoneScrollItem.cs    # a waystone scroll: reading it discovers its waystone and leaves the paper
      SummonItem.cs            # the summon item (a dragonfly wing for the sandworm): wakes the boss use.entity names at the aimed cell or the user's own, desert only
      StaffBinding.cs          # GL-free staff slot rules: bind a recipe valid against the staff's tags, clear,
                               #   cycle (wrapping), select, resolve saved part keys
      StaffItem.cs             # a spell staff: slots, tier and allowed part tags; its spells ride its ItemStack
      WorldItemUse.cs          # World component: the one IItemUseWorld implementation, DispatchUse and the
                               #   dispatching player (bucket, pile, prime, heal, grow and plant wrappers)
    Juice/                     # game-feel rules: camera shake, kick, FOV and tilt terms, hit-stop,
                               #   damage direction and fringe, the low-health vignette, pops and shatters
      BlastImpulse.cs          # GL-free blast shove: away from the center, falling to zero at the radius
      BreakKick.cs             # GL-free camera nudge of a heavy mining hit: strength from the block's hardness, harder on the breaking hit
      DamageDirection.cs       # GL-free damage direction arc: the last blow's world direction, its fade and
                               #   its screen direction from the view yaw (the vignette pass's third term)
      DamageFringe.cs          # GL-free twin of the post pass's damage chromatic fringe: strength from the flash, edge weight
      LowHealthVignette.cs     # the low-health warning: how strongly the screen edge pulses red
      PlacePop.cs              # GL-free twin of the placement pop: the growth a freshly placed
                               #   block's pop is drawn with (BlockPopGeometry, SelectionPasses.RenderBlockPop)
      ShakeFalloff.cs          # GL-free camera-shake trauma of a world event (blast, tree thud) by its distance
      SprintFov.cs             # GL-free rule of the sprint FOV widening: how many
                               #   degrees the view eases out by while the player sprints
      StrafeTilt.cs            # GL-free rule of the strafe camera tilt: the view
                               #   rolls a little toward the side the player strafes to
      SurfacingDroplets.cs     # GL-free timing of the droplets streaking down after the eye surfaces from water
      SwingHitStop.cs          # GL-free hit-stop of one swing clock (PlayerModel's punch or slice)
      ThrowZoom.cs             # GL-free throw charge zoom: the FOV target from the charge and its spring step
      ToolShatter.cs           # GL-free rules of a tool that ran out of durability
      PickupSparkle.cs         # GL-free pickup sparkle: the item's glint color and tint, and the burst of Glint stars
      PickupFx.cs              # one collected drop (item, rarity, position), as the server tells nearby players
      WorkHitJolt.cs           # GL-free twin of the jolt a tool's hit gives the pile on a work station (SmithingPasses.DrawPile)
      ClayShaping.cs           # GL-free twin of a pool station's shaping: the lump shrinking as the piece grows in its
                               #   place, the eased progress, the hit's squash and stretch and its bits of clay
    Lod/                       # the far LOD from real blocks (plans/LOD.md): scanned cells, region meshes, exclusive visibility
      Cells/                   # the recorded world the region builds read
        LodCellRules.cs        # the one rule turning a 2x2x2 group of blocks or cells into a cell (solid/fluid/air, the
                               #   exposed-first representative block, the fluid surface)
        LodSnow.cs             # settles thin snow into the block it lies on before the cells are made
        LodChunkCells.cs       # one chunk's cells at 2, 4 and 8 blocks, compact (uniform or palette + byte per cell)
        LodColumnReader.cs     # reads one chunk column into a record: live, else saved, else the source's fill or distant fill;
                               #   which chunk rows a column's band and its sky hold
        LodPalette.cs          # block names as a byte palette, shared by the saved records and tiles
        LodColumnRecord.cs     # one chunk column's scanned band of LodChunkCells, immutable (WithChunk publishes anew)
        LodCellStore.cs        # every scanned column: in memory, persisted per world in lod/ groups, changed-column queue,
                               #   eviction of saved groups far from every focus
        LodFarScanner.cs       # the LodScan thread: nearest-first columns around every focus out to the outer ring, read
                               #   through LodColumnReader; re-reads chunks a write made stale
      Distant/                 # the outermost ring, a chunk a block (see "The outermost ring")
        DistantTile.cs         # one region's 32x32 columns of whole-chunk cells, immutable (With takes new records over)
        DistantTileStore.cs    # the tiles: in memory, persisted per world in lod/far/, changed-tile queue, eviction
        DistantScanner.cs      # the LodFar threads: requested tiles nearest first, and recorded columns taken over
      LodBuildOutcome.cs       # what one LodGen worker spin did (Built / Idle / Throttled), which picks its back-off
      LodCoverPass.cs          # per-frame exclusive visibility: which chunk-sized groups of each region draw (never within
                               #   LodConfig.NearHideChunks, never under a chunk shown in full or a faded-in finer region)
      LodDrawRuns.cs           # a region's visible index ranges and the piece each lies in, adjacent groups merged
      LodGroup.cs              # one chunk volume's quads in one direction (or its water): column, row, face, quad count
      LodLevelTint.cs          # VOXEL_LOD_TINT: every level in a color of its own, a dev aid
      LodLevelSpec.cs          # one LOD ring's parameters (cell size, region size, region radius, group size)
      LodManager.cs            # the far-LOD composition root: builds the components, drains changed columns into dirty
                               #   regions, unloads out-of-range regions, uploads finished builds, streamed regions, the camera
      LodMeshData.cs           # one finished region build (vertex/index lists, Y bounds, group table) on its way to the main thread
      LodRegion.cs             # an uploaded far-LOD region: the Levels table, its pool slices, groups and visible runs, the
                               #   draw-order comparers, its bounds (BoundsMin/BoundsMax, which every LOD pass culls by);
                               #   BuildMeshData forwards to LodVoxelMesher
      LodRegionClaims.cs       # the LodGen claim and build protocol: queued/dirty/building/waiting sets, the closest-first
                               #   scan, the in-flight cap, the finished-build queue, MarkColumnChanged
      LodPiece.cs              # one height slab of a region's opaque mesh in one direction, the least a pass skips
      LodReach.cs              # how far the far LOD may reach while the GPU has no memory left: the farthest regions go first
      LodRebuildHold.cs        # which changed regions wait for their rebuild: hidden behind real chunks, or rebuilt a moment ago
      LodRegionSet.cs          # the main-thread region set: RegionList swap-removes and the region-set version
      LodVoxelMesher.cs        # the region mesher: recorded cells into culled, direction-shaded, greedy-merged faces by height slab, direction
                               #   and chunk volume in Z order, water as sheets at their real surface, faces under it wet like a chunk's,
                               #   level-0 surface skirts on the chunk grid; null until every column is recorded
      LodWorkerPool.cs         # the LodGen threads: Start (refused while a straggler lives), the worker loop, the joining Stop
    Magic/                     # the cast pipeline: the one SpellCaster seam and its GL-free rules (see the Cast intent)
      Book/                    # the Codex Arcana, GL-free (see "The Codex Arcana" in arcana.md), namespace VoxelEngine.Magic.Book
        BookHold.cs            # the local player's per-frame hold: candidate, fill and undo, short click to the menu,
                               #   the scan intents a client sends, what the page shows
        BookPage.cs            # what a book's left page shows (thing, note, fill) and the ink and rise shares of a fill
        BookPageNote.cs        # Scanning, Studied or Nothing
        BookPrompt.cs          # the prompt line for a candidate and its verdict
        BookScanRules.cs       # the one scan judgement both sides run, and what a ray rests on (Aimed)
        BookScanVerdict.cs     # Scanned or why not
        BookScans.cs           # a world's scans (World.Scans): Begin/Complete over the rules, the local hold, item
                               #   studies, the offered moment, the learned cards
        BookSketches.cs        # the ink sketches by thing, built from captured icons
        HeldBook.cs            # which items are the codex, or either book, and whether one is in the hand
        InkSketch.cs           # an icon turned into ink tones and the order they are laid down (Reveal)
        LearnedToasts.cs       # the queue of learned-aspect cards, one at a time
        MomentProbe.cs         # what a moment's rule reads at an eye: sky, weather, depth, layer, place
        MomentScene.cs         # the chunks, clock and weather a probe is taken from
        Moments.cs             # each moment id's detection rule, CanDetect, the wire order, the one offered
        ScanProgress.cs        # one player's hold clock: a completion counts for the thing it began on, once it lasted
        ScanTarget.cs          # what is scanned: kind, thing key, cell or id
        ScanTargetKind.cs      # Block, Mob, Moment, Item
        ScanTargetNames.cs     # a target's display name
      CastRisk.cs              # the pure fizzle roll and backfire damage, with the gear resistance hook
      CastPacing.cs            # one caster's pace (the spell's interval: cast cooldown or channel tick; network slack
                               #   passed in) and whether the last delivery continued a held channel
      CastRefusalNotice.cs     # why a held cast cannot start (no mana, no health, a staff that cannot cast it, a spell
                               #   table under the aim), told on the HUD toast once a hold
      CastRules.cs             # the pure cast judgement: held staff, selected bound slot, valid recipe, pacing,
                               #   then mana spent (or, for a client's prediction, only checked)
      CastVerdict.cs           # why a cast was refused, or Cast
      HeldStaff.cs             # the held staff's stack, its selected slot, and the select/cycle/bind/clear that write it
                               #   (the spell table's prediction and the server's inventory rules share TryBind/TryClear)
      KnownSpellParts.cs       # the one known-part rule (creative, or Inventory.KnowsPart) the spell builder, the client
                               #   prediction and the server share
      ReagentCost.cs           # GL-free: the reagent items a bind owes (only those new to the slot), CanPay and Pay
      SpellBoltPreview.cs      # GL-free: cosmetic bolts, a casting client's own prediction or the ones a server
                               #   announced (SpellProjectile's flight and stop test, sparks only; never strikes, applies
                               #   or writes anything)
      Arcana/                  # the arcana's GL-free rules (see arcana.md): circles, their compile, study, staffs, orbs
        ArcanaOrb.cs           # one placed orb: an aspect at tier 1 (normal) or 2 (greater)
        SpellCircle.cs         # a heart and four ring places; turned, mirrored, its text form and parse
        CircleKey.cs           # the canonical key over the circle's rotations and mirrors
        RingReactions.cs, RingReaction.cs, PlaceState.cs # the ring rule: opposite neighbors cancel, untorn neighbors fuse
        CircleCompiler.cs      # circle -> SpellReading or a CircleVerdict (pure, never throws)
        SpellReading.cs        # the compiled spell: form, traits with strengths, cost (mana or health), held/charged,
                               #   power, reach, size, duration
        CircleVerdict.cs       # why a circle does not compile or bind, or Ok
        SpellText.cs           # the generated name, description, numbers line, hint and verdict text
        ArcanaStudy.cs         # the player's study: scanned things, progress, learned (events), discovered spells and names
        ScanVerdict.cs, ScanOutcome.cs, RenameVerdict.cs # what a scan or a rename did
        StaffArcanaLimits.cs   # a staff's spells, ring places, groups and tier, and the check; its favorite aspect's bonus (Favor)
        StaffCirclesComponent.cs # the circles bound on a staff stack, beside its StaffComponent
        CircleBinding.cs       # the bind transaction: spend filled orbs, give empty ones back, all or nothing
        IOrbLedger.cs, InventoryOrbLedger.cs # what holds the orbs, and the inventory's ledger
        OrbItem.cs             # an orb item: empty or filled, normal or greater, its item name and capacity
        OrbFillComponent.cs, OrbPour.cs, OrbFilling.cs # a partly filled orb's gas and the pour rule
        OrbFillFrames.cs       # the orb_fill frame an orb's gas shows (table and icon), a partial orb item's tier
        ArcanaStackCodec.cs    # the save form of staff circles and an orb's fill
        HeldCircles.cs         # binding a circle to the held staff: the screen's prediction and the server's rule (Judge, TryBind)
        Casting/               # casting a bound circle (see "Casting a circle" in arcana.md)
          CircleCaster.cs      # the world's one circle caster: judges a cast, runs its form, steps the bodies, raises Discovered
          CircleCastRules.cs, CircleCast.cs # the GL-free judge (pacing, mana or health, cooldown) and the judged cast
          ISpellForm.cs, SpellForms.cs, FormCast.cs, FormWorld.cs # a form, the registry by id, one cast, and what a form may do to the world
          ISpellTrait.cs, SpellTraits.cs, FormTuning.cs, TraitHit.cs, TraitTouch.cs, TraitLand.cs # a trait, a cast's traits, and what they are told
          CastDiscovery.cs     # finds every form and trait class by reflection, so adding one edits no list
          SpellBody.cs, SpellBodyView.cs, SpellBodyBoard.cs # a thing in flight, its plain view, and the views posted or mirrored
          SpellLook.cs, WetMobs.cs, SpellDiscoveries.cs # a spell's color and sprite; the mobs soaked; the discovery flourish's queue
          SpellBodyShape.cs, TraitGate.cs # what a body is drawn as (the view's last field); a trait's once-per-while gate
          HoldResistance.cs, StuckMetal.cs # who can be held and for how long (bosses never); the mobs with shards in them
          SharedLanding.cs     # one landing for a cast of many bodies (the volley's shards): reported when the last one ends
          Charging/            # SpellCharge (the charge rule: level, cost, the charged reading), HeldCharge (a player's
                               #   held charge), ChargeLook (what the others are shown), ChargeOrbs (GL-free: the orbs' places)
          Forms/               # PlainBoltForm and BoltBody (the fallback), SprayForm, BoulderForm and BoulderBody, BeamForm;
                               #   SpikesForm, SpikeRunBody, SpikeBody; VinesForm, VineRunBody, VineBody; GroundRun (the
                               #   walk along the ground both use); JetForm and JetArc; GustForm and GustBody; ChainForm,
                               #   ChainJumps, ArcBody; LanceForm, LanceBody; VolleyForm, ShardBody; FormSight (the aim
                               #   through plants), FormTargets and BodySweep (the mobs a form reaches)
                               #   the field forms, each a <Name>Form and <Name>Body: Singularity, Bubble, Slam, Pane, Maw,
                               #   Pulse, Spirit
          Forces/              # what the field forms and traits share: SpellGrip (draw, lift, who resists), MissileGrip (enemy
                               #   arrows and spells: slow, return, swallow), Seeking (nearest prey, a capped turn), PhaseRay
                               #   (a way through blocks, the target a phasing field is set on), Steering (a flying body's
                               #   seek turn per block flown), RunWill (seek, phase and bounce on a ground run)
          Traits/              # BurnTrait, ChillTrait, SoakTrait, HeavyTrait, PushTrait; RootTrait, ChainTrait,
                               #   LeechTrait and ThreadBody, StickTrait and StuckBody, LingerTrait, CloudTrait, ZoneTraits
                               #   and ZoneBody, SplitTrait and SplinterBody, WitherTrait, EncaseTrait and IceBody,
                               #   SkyfallTrait and SkyStrikeBody, TraitDamage; PullTrait and PullSwirlBody, LiftTrait, BounceTrait, RepeatTrait
                               #   and EchoBody, DevourTrait and HungryRemnantBody, PhaseTrait, SeekTrait, GlowTrait and
                               #   MoteBody, BlindTrait
          Shapes/              # drawing a shaped body: ISpellShape, SpellShapes (the registry), ShapeBody, ShapeStrips
                               #   (the gray shape_* strips and their tint), and one class per shape (SpikeShape, VineShape,
                               #   ArcShape, LanceShape, ShardShape, StuckShape, ThreadShape, PatchShape, CloudShape,
                               #   IceShape, GustShape, CreepShape, SingularityShape, BubbleShape, SlamShape, PaneShape,
                               #   MawShape, PulseShape, SpiritShape, MoteShape), ShapeMath; GustSweep (the torn grass and
                               #   dust a gust crescent throws off the ground, cosmetic)
          Self/                # casting on yourself (see "Casting on yourself" in arcana.md): SelfReading (the circle read
                               #   on yourself), SelfCast (what a heart or trait receives; Apply refreshes an effect),
                               #   SelfDelivery (heart, traits, wrap), SelfEffects (the shared rules: cool, warm, soak,
                               #   charge, graze, ping, draw, cleanse, spirit, pane, zone), SelfWards (FormWorld.Wards: still
                               #   healing, the static discharge, the blows seen), ISelfHeart and SelfHearts (the registry),
                               #   the bodies DropDrawBody, SelfEchoBody, WardSpiritBody and WardPaneBody, and Hearts/ (one
                               #   ISelfHeart per form: StoneSkinHeart, HighJumpHeart, DouseHeart, BloodTradeHeart,
                               #   LightStepHeart, IronSkinHeart, StaticHeart, RadiantHeart, CoolHeart, WarmHeart,
                               #   VerdantHeart, SpiritHeart, PaneHeart, DrawHeart, QuickenHeart, GrazeHeart, PingHeart)
      Beams/                   # a beam's laser: SpellBeam (one laser: ends, color, glow, strength), SpellBeams (GL-free:
                               #   the flashed lasers, hold then fade), SpellBeamRibbon (GL-free: its camera-facing quad,
                               #   narrowed at the camera), SpellFlare and SpellFlareKind (GL-free: the tip and contact
                               #   flares' quad), SpellBeamRenderer (draws beams and flares additively, blooming by glow)
      Channels/                # a caster's held channel, apart from how it is drawn: HeldChannel (held, renewed, ended),
                               #   ChannelLook and ChannelForm (what it is drawn as), StaffLook and StaffLookCodec (what a
                               #   staff shows, on the player list), ChannelBeams (one followed beam per caster),
                               #   ChannelStreams (a held stream's puffs from every caster's tip), ChannelJets (a held
                               #   jet's ribbon from every caster's tip)
      Sprites/                 # the spells' animated strips: SpellStrip and SpellStripSet (arcana/fx strips by aspect),
                               #   ISpriteStrips (a family of strips the renderer draws from), SpriteStripLayers (its frames),
                               #   SpellSprite (one billboard), SpellImpacts (the impact bursts), SelfWraps (a self cast's
                               #   strip winding up a body), EchoPings (the viewer's ping marks, drawn through stone),
                               #   SpellSpriteRenderer
      Tip/                     # where magic leaves a staff: StaffTip (GL-free: the drawn tip and the rest-pose twin),
                               #   StaffTips (the local, a remote and a context's tip), SpellAim (the aim rule: crosshair
                               #   target, from the tip unless shut), TipGlows (the ready glow at every staff's tip)
      SpellFx.cs, SpellFxKind.cs # one thing a spell shows as plain data: Bolt / Line / Ring / Impact / Cast / Beam / Wrap / Ping, its color, and
                               #   the player whose own client already predicted it
      WorldSpellFx.cs          # where a world's spell visuals go: played at once, or queued for a server's broadcast
      SpellCast.cs             # what the effect hook receives: caster, staff, slot, design, stats, eye, aim and staff tip
      SpellBlockImpact.cs      # what an element's impact flags do to a landed-on cell (prime, light, grow, and
                               #   ignite/freeze/thaw through StatusEffectBlockWriter.ApplyAt), every write hooked
      SpellCaster.cs           # World component: the one cast seam (playing gate, CastRules, the Effect hook and the
                               #   cosmetic Feedback hook; never spends or fires on a client), behind World.Caster.CastFor/SpellEffect
      SpellEffects.cs          # World component (authoritative only): the Effect hook; starts a SpellRun, flies the
                               #   bolts its stages launch and hands their landings to SpellStages; the `cast` op's TestCast
      SpellRun.cs              # one cast being carried out: caster, design, each stage's stats, the mob-hit budget
      SpellStages.cs           # delivers one stage by its shape (bolt, beam, aura, self), lands it on mobs and cells
                               #   (the impact sound) and runs its trigger: burst, chain, or the next stage as a payload
      SpellTargeting.cs        # GL-free: the living mobs within a radius, nearest first (aura, burst, chain, payload aim)
      SpellFeedback.cs         # World component (never on a headless server): the Feedback hook's cast/fizzle sound and
                               #   spark burst for the local player's cast, a client's first-stage preview (bolt, beam
                               #   line, aura ring), remote cast bursts
      SpellFlight.cs           # what one bolt update ended in: Flying, HitMob, HitCell, Spent
      SpellImpactRules.cs      # GL-free: a stage's direct and secondary damage, range and radius from its factors,
                               #   the impacts that are block actions
      SpellProjectile.cs       # GL-free: one bolt in flight (straight, sub-stepped, BoxSweep and first non-air
                               #   cell, mob overlap, spent after its range); Resolve flies it to its end at once (a beam)
      SpellSparks.cs           # GL-free: the shared spell sparks (the element's color, the trail, the impact, the cast
                               #   burst, a beam or chain line, an aura or burst ring)
    Mires/                     # ground a body sinks into (see "Quicksand and deep mud" in player-systems.md)
      MireProfile.cs           # one mire block's numbers
      MireContact.cs           # what a body is sunk in, read from the live cells; whether a point is under one
      MireEffort.cs            # still, walking, climbing the bank, struggling
      MireRules.cs             # the one rule: calm depth, jump, vertical speed; players and mobs
      MireTracker.cs, MireStir.cs # a body's memory for its sounds: went in, worked on
      MireBubbles.cs           # the slow bubbles on a mire that has them (tar)
      MireEffects.cs           # the sounds and clods, per client, from the bodies it sees
    Map/                       # the map's GL-free data (see "Map and minimap"): tiles, layers, the scan, colors, pins
      ChunkMapCells.cs         # IMapCells over the live chunks
      IMapCells.cs             # what the scanner reads: a chunk's state (unloaded, empty, blocks), its blocks, a cell, a column's tint fields
      MapColors.cs             # a block's map color (its top tile's alpha-weighted mean, its tint palette) and kind (clear, solid, fluid)
      MapColumnScanner.cs      # one chunk column into a MapTile for a layer: the first visible cell, fluid and cave depth, relief
      MapLayer.cs              # the scan window (surface, sky band, cave slice at the eye) and the rule that picks it
      MapLayerSelector.cs      # the current layer with the hold on a kind change
      MapPins.cs               # the frame's pins: the player, other players, mobs by attitude, discovered waystones,
                               #   marked towers and discovered dungeons (their kind's icon and label)
      MapReveal.cs             # the minimap's layer change: the stack of layer pictures, each growing over the older ones
                               #   from the center; the wait for tiles, a change midway, the cut
      MapTile.cs               # one chunk column of one layer: 16x16 packed sRGB texels (alpha 0 unexplored) and heights
      MapTracker.cs            # the tiles of a client world: rescans a column on its chunks' remesh or when it comes in
                               #   range, nearest first a few a frame; the roof probe
      Markers/                 # what the HUD compass points at, GL-free, namespace VoxelEngine.Map.Markers
        CompassKind.cs, CompassKinds.cs # one kind of icon (key, label, sample pin); a pin's kind, and every kind for the panel
        CompassMarker.cs, CompassMarkers.cs # one icon of the bar; the pick: the nearest of each kind shown, every player
      Waypoints/               # the player's waypoints, GL-free, namespace VoxelEngine.Map.Waypoints
        Waypoint.cs, WaypointAdd.cs # one waypoint; what came of adding one (added, known, full)
        WaypointBook.cs        # a world's waypoints: create, take a shared one once, edit, delete, the one death waypoint, restore
        WaypointPalette.cs     # the eight colors
        WaypointShare.cs       # a waypoint as a chat line carries it, and TryClean, the bounds on one from anywhere else
    Networking/                # the GL-free multiplayer protocol and codecs both sides share
                               #   (see "Multiple players and chat"); the client and the server side below
      ArcanaStudyCodec.cs      # a player's study snapshot (ArcanaSaveData) and a spell rename on the wire
      ChatMessageCodec.cs      # one ChatMessage frame (kind, sender, text, optional link, optional waypoint), its one writer and
                               #   reader; a link that does not fit its text or an impossible waypoint is a malformed frame
      WaypointNetCodec.cs      # a shared waypoint's bytes, in WaypointShare and at the end of a ChatMessage
      ChunkNetCodec.cs         # the chunk payload (mode byte, then one id | id palette + index bytes | ushort per
                               #   cell, then the state; malformed -> InvalidDataException) and column terrain
                               #   (heights, water levels, corner climate), Deflate-compressed
      InventoryIntent.cs       # one client inventory intent (select, drop, equip, craft, creative grant/clear, pick)
      InventoryIntentCodec.cs  # its bounds-checked wire form
      MachineReportCodec.cs    # the watched machine's cell up, its MachineReport down
      LanternNetCodec.cs       # held/placed requests and versioned authoritative fuel/storage answers
      InventoryNetCodec.cs     # the server-owned inventory on the wire (the save JSON shape)
      QuestStateCodec.cs       # a player's quest progress on the wire (NetMessage.QuestState, the save JSON shape)
      LodNetCodec.cs           # bounded far-LOD region payload: the mesh lists and their chunk-volume group table
      LodEditInvalidations.cs  # bounded changed-column region key coalescing (every level's region holding it) and global fallback
      LodTransfer.cs           # nonce, digest and ordered 64 KiB page exchange
      NetAttacks.cs            # what each NetAttackKind stands for: the attack pattern it needs in hand, the
                               #   sword swing it names, the NetPlayerAction it is rebroadcast as
      BlastCodec.cs            # the Blasts frame (center and radius per blast), bounds-checked, and which blasts a player is near enough to feel
      NetCellChangeCodec.cs    # one BlockChanges/BlockCorrection cell on the wire (the server writes, the client reads)
      NetEntity.cs             # NetEntityKind/NetEntity (ItemId: a drop's, explosive's or falling block's id, or a goblin's
                               #   torches or a skeleton's role and outfit) and NetCellChange
      NetBossMark.cs           # the EntityList entry every boss's ground mark shares: number and kind, outline, clock
      NetMagmaMark.cs          # a Magma Elemental's ground mark as an EntityList entry sharing its boss's id
      NetGardenMark.cs         # a garden boss's ground mark, likewise
      NetPharaohMark.cs        # a pharaoh's mark, likewise
      NetEntityCodec.cs        # one EntityList entry on the wire (the server writes, the client reads)
      NetPlayerAction.cs       # the swing a player just made, as the server rebroadcasts it in each
                               #   player list entry (with a counter that moves on every new one)
      GroupNetCodec.cs         # the group frames (GroupAction, GroupState), NetGroupAction, GroupNotice, GroupStateData
      PlayerLookCodec.cs       # a player's character look: the end of the hello and the PlayerLooks message, bounds-checked
      PlayerNames.cs           # the player-name rule (2..16 printable ASCII, no spaces), a server's sanitizer, defaults
      NetPlayerFlags.cs        # the PlayerState flags byte (creative, flying), a request to the server
      NetProtocol.cs           # NetMessage ids, length-prefixed framing, PacketWriter/PacketReader
      PlayerStatusCodec.cs     # PlayerStatusData (modes, health, dead, knockback) and its bounds-checked wire form
      ServerAddress.cs         # host[:port] parsing and formatting (the default port)
      SoundEventCodec.cs       # the SoundEvents frame (group, position per sound), bounds-checked, and which
                               #   queued sounds one player is sent (in earshot, not its own)
      SpellBodiesCodec.cs      # the spell bodies near a player (NetMessage.SpellBodies): SelectFor, Write, Read
      SwarmsCodec.cs           # the called swarms near a player (NetMessage.Swarms): SelectFor, Write, Read
      SpellFxCodec.cs          # the SpellFx frame (kind, two points, size, speed, color, caster per effect), bounds-checked,
                               #   and which queued effects one player is sent (near, not its own prediction)
      PickupFxCodec.cs         # the PickupFx frame (item, rarity, position per pickup), bounds-checked, and which
                               #   queued pickups one player is sent (near)
      PickupNoteCodec.cs       # the OwnPickups frame (what the player itself picked up or was given), bounds-checked
      GardenNetCodec.cs        # the GardenShow frame: what a Lost Garden's gates and keys do
      DungeonReadoutCodec.cs   # the DungeonReadout frame: what the dungeon strip tells one player, bounds-checked
      SceneNetCodec.cs         # the Scene frame: the camera shots a player is taken to watch
      BlockFireCodec.cs        # the BlockFire frame (burning cells set with their clocks, or ended with the reason), bounds-checked
      BlockDamageCodec.cs      # the BlockDamage frame (mined cells: damage, bite face, the hit's share, natural wood), bounds-checked
      TreeFellCodec.cs         # the TreeFelled frame (pivot, direction, pivot-relative felled blocks), bounds-checked
      StationNetCodec.cs       # the StationState snapshot: campfires, querns, kilns, cast molds
      GrappleNetCodec.cs       # a grappling hook's look (state, point, rope) at the end of PlayerState and of each PlayerList entry
      WaystoneNetCodec.cs      # the waystone messages: the rename request, a player's rows (WaystoneNetRow) and the
                               #   activation answer (WaystoneOpened), bounds-checked
      GardenPuzzleNetCodec.cs  # the Lost Gardens' touched puzzles (GardenPuzzles), bounds-checked
      SignNetCodec.cs          # the sign messages: a client's writing (SignWrite) and every written sign (SignTexts), bounds-checked
      StatueNetCodec.cs        # the garden statues that differ from how they were carved (GardenStatues), bounds-checked
      WireIds.cs               # the server's id name tables in its hello and the client's translation of every wire id
      WorldIntent.cs           # one client world intent (break start/complete, place, use, throw, attack, cast, hammer,
                               #   waystone trip)
      WorldIntentCodec.cs      # its bounds-checked wire form, with the sequence id
      Client/                  # the client: connection, streamed chunks and far LOD, the World mirror, predictions, remote players
        ClientChunkStreamer.cs # requests streamed chunks/columns and applies them, no worldgen; the
                               #   client's IColumnSource
        ClientLodStreamer.cs   # requests and applies server-built far regions
        ClientJoinGate.cs      # GL-free: holds a joining client behind its loading screen (look held) until its nearby
                               #   terrain has streamed in and meshed, by the WorldLoadGate rule
        ClientCommandHost.cs   # a connected client's ICommandHost, for completing a command line only (the names online)
        ClientSession.cs       # the client's session: connect, the connecting screen, the network pump and cadences,
                               #   message dispatch, every send, the disconnect
        ClientMirror.cs        # World component, client mode: applies the server's cells, entities, stations,
                               #   health and player list (ApplyNetwork*, SyncRemotePlayers)
        ClientIntents.cs       # World component: the predicted cells and intents a client's world reports for its connection to send
        OtherPlayers.cs        # World component: the other players this side draws, seated and eased each frame
        ClientPrediction.cs    # GL-free: a client's pending predictions vs the server's answers (sequence ids)
        ExplosiveMirrors.cs    # the server's primed blocks and lit sticks as a client sees them, and its own throws ahead of the answer
        LureMirror.cs          # the server's fishing lures as a client sees them: reconciled by id, airborne ones flown on
        NetworkClient.cs       # the client: connect + handshake, reader thread, inbound queue, sends
        PlayerLookMirror.cs    # GL-free: the other players' looks by id, until a player list no longer names them
        RemotePlayer.cs        # another player as the client sees them: pose smoothing + a PlayerModel
        WaystoneMirror.cs      # GL-free: the waystone rows the server sent, its activation answer and the trip awaiting
                               #   its landing correction
      Hosting/                 # opening a saved world as a server, for the dedicated server and for hosting from the game
        HostedServer.cs        # a world hosted from the game: TryStart, the per-frame Tick (world when due, then pump) on the
                               #   main thread, Stop (saves, releases the folder, drops the UPnP mapping), the LAN JoinLine and the
                               #   LoopbackAddress
        HostTickPacer.cs       # GL-free: which frames update the hosted world (about 60 a second, with all the time since the
                               #   last update; every frame at or below 60 fps)
        LanAddress.cs          # GL-free: the address others join at (up, non-loopback IPv4, gateway adapter and private
                               #   range preferred, never link-local); NetworkInterfaceInfo
        ServerLaunch.cs        # the shared launch: save-format gate (IsHostable), world source, save store lock, operators,
                               #   seed, the server-mode World and the listening GameServer; a typed ServerLaunchFailure
        UpnpMapping.cs         # the opt-in router port mapping (Mono.Nat, UPnP or NAT-PMP) in the background: 5 s discovery,
                               #   TCP on the server port under a per-session description, lease renewal, deletes only its own
      ServerSide/              # the server's side of a session: GameServer and its components, the connected player
                               #   and the rules its intents and moves are judged by (the dedicated CLI is OpenGLTest.Server)
        BookScanReplay.cs      # a client's scan intents judged on the server: start, complete, cancel, and the
                               #   gesture the others are shown
        BladeCharge.cs         # GL-free: the server's clock of a raised blade, which caps a heavy blow's claimed charge
        AttackPacing.cs        # GL-free: the shortest gap from one attack to the next (a punch's pace, a
                               #   slice's swing, the sword swing before the one asked for)
        BreakProgress.cs       # GL-free: a player's mining on the server, judged against the held item's hits
        ChestSessions.cs       # the chest each player has open: open, take/put intents, the contents kept current
        MachineSessions.cs     # the machine whose screen each player has open: its report, sent when it changed
        ClientConnection.cs    # one connected socket: id, name, its OutboundQueue, idle
                               #   clock (LastInboundAt), the far-LOD regions queued for it
        FishingSessions.cs     # sends each angler its reel minigame bar every pump (FishingState), one null once it is down
        GameServer.cs          # the composition root: builds the components, owns the public surface,
                               #   Start/Stop and the Pump (one thread), and dispatches each inbound message (Handle)
        Inbound.cs             # one frame a reader thread queued (a null payload: remove it)
        InventoryIntentRules.cs # GL-free: what the server accepts of an intent, against that player's inventory
        GardenSessions.cs      # sends a garden's shows to the players near it
        SceneSessions.cs       # sends a scene's shots, and its end, to the player who watches it
        GroupSessions.cs       # group actions and states, the per-tick share, groups.json saves
        IntentReplay.cs        # world and inventory intents replayed for their player and
                               #   answered (BlockCorrection, InventoryState, IntentResult)
        LanternSessions.cs     # lantern open/close intents for each player's own lantern
        MovementRules.cs       # GL-free movement rubberband: speed clamp, then collision, rise and hover checks
        GrappleClaim.cs        # the hook a player claims, judged (worn hook, cooldown, a biting anchor within reach), the release's lift
                               #   and the pace of a striking hook's blows
        GlideClaim.cs          # the open glider a player claims, judged (worn, dry, unhurt, never up, a drop it allows)
        MovementState.cs       # a player's per-connection movement memory (airborne-still time, the airtime rise budget's
                               #   climb, takeoff and bounce, the lift credit)
        MoveVerdict.cs         # Accepted / Clamped / Rejected
        NetValidation.cs       # server movement, edit-reach, intent-eye and visible-face sanity rules
        OperatorList.cs        # the operators (the only players who may be creative): ops.json in the world folder plus --op,
                               #   matched by save slug; Remove and ToJson for /op and /deop
        PlayerGroups.cs        # GL-free groups: invite codes, join/leave, the quest, tower and dungeon-mark share, the file
        PlayerSessions.cs      # join (hello), PlayerState judging, status ticks, saves, unique
                               #   names, the player list, leave and the idle sweep
        RateLimiter.cs         # GL-free token bucket (a player's edit rate)
        ServerOperators.cs     # the server's IOperatorAdmin: /op and /deop change the list, save ops.json, resend the
                               #   status of every online player under that name (a deop ends creative); the host can't be deopped
        ServerPlayer.cs        # a connected player on the server: own Inventory, creative/flight flags, pose,
                               #   its PlayerContext, newest sequence id, mining progress, edit rate, attack pace,
                               #   cast pacing (Casting), its PlayerHealth/fall tracking/respawn eye, mob-hit sink,
                               #   correction numbers, its open chest, the waystone it stands at, a waiting trip
        OutboundQueue.cs       # a connection's outgoing frames in order, written (and chunks packed) on its own thread
        ServerBroadcasts.cs    # the cell journal (BlockChanges), entities under stable ids,
                               #   stations and the day clock
        ServerChat.cs          # chat relay; a player's command line runs on GameCommands with operator
                               #   rights when listed as an operator, its answers system lines to that player
        ServerCommandHost.cs   # the server's ICommandHost: the players online, the clock (broadcast),
                               #   mobs, towers, announcements broadcast
        ServerCommandPlayer.cs # a connected player's ICommandPlayer: a teleport corrects its client, a mode
                               #   change sends its status (creative only while MayBeCreative), a grant syncs
        ServerState.cs         # what the components share: world, client and player tables,
                               #   pending connections, clock, join spawn, the operators and the hosting player
        ServerTransport.cs     # TCP listener, accept thread, per-connection reader threads
        SharedBreaks.cs        # adds up what the players deal to one block: kept, counted toward the others' breaks, broadcast
        StaleStateGravity.cs   # the server's own gravity for a body whose client stopped reporting
        StreamRequests.cs      # chunk, column and far-LOD region requests and the LOD queue, paced by each connection;
                               #   columns not generated yet are built on a pool thread
        TerrainRequests.cs     # one client's waiting chunk and column requests: one answer each, oldest first
        HeldChunks.cs          # the chunks a client was sent: the only ones it is told cell changes for
        StationFeed.cs         # when a client is due a station snapshot: changed, after a prediction, or once in a while
        LodTransferCredit.cs   # pure per-client queued nonce and active-transfer ownership
        WaystoneSessions.cs    # waystones for each player: discovery on a replayed Use (WaystoneOpened),
                               #   the rows kept current, the rename, the trip judged, held and landed
        ChestFilterSessions.cs # the magnifying glass for each player: its term kept, the matching chests around it sent
        GardenPuzzleSessions.cs # the Lost Gardens' puzzles sent to each player at join and on every change
        DungeonSessions.cs     # the dungeon strip for each player: read a few times a second, sent when it changed
        SignSessions.cs        # signs for each player: a writing judged, the texts sent at join and on every change
        StatueSessions.cs      # garden statues for each player: what changed about them, sent at join and on every change
        WireCellState.cs       # the state a cell travels with: an untouched pebble pile as the explicit pile the server counts
    Particles/                 # every particle system (debris, bubbles, fire, leaves,
                               #   splashes, dust) and its renderer; the ParticleRing buffer
      WorldParticles.cs        # World component: the cosmetic particle and trail systems and their shared frame
      ExplosiveEffects.cs      # World component: a blast's boom, shake, flash, fireball, smoke and sparks by its radius, or queued on a server; the sparks off lit fuses, the hiss of burning blocks
      AmbientEffects.cs        # World component: the fire cells (campfires, lit kilns, goblin torches), cosmetic
                               #   world effects (steam puffs, lava vents, spring steam, torch flames, bubbles,
                               #   water splashes, blast shake)
      FrostMobEffects.cs       # the yeti's cosmetics off its mirrored attacks: slam chips and shake, roar breath, boulder burst
      CrystalShine.cs          # the sparkles off the crystal tips near the eye; run by AmbientEffects
      BearEffects.cs           # the chips and the shake of a bear's slam, off what its body reports on either side
      TRexEffects.cs           # the T-rex's steps, dust, shakes, breath, voice and bursting stones, off what its body reports on either side
      RaptorEffects.cs         # the crumbs a galeraptor's rock sheds onto the spot it is aimed at, off its mirrored phase, and its bursting sound
      ProjectileEnds.cs        # the projectiles of one item that left the draw list since the last look (a boulder that burst)
      GardenMobEffects.cs      # the Lost Garden mobs' chips, shakes and sounds, off the cues of their clips (GardenCue)
      FurnaceEffects.cs        # flue smoke and embers of lit kilns and bloomeries, and the spark burst out of a
                               #   bloomery's throat when its heat jumps (BlastSparks); run by AmbientEffects
      BlockDebris.cs           # one chunk of mining debris: a small cube textured as the block it broke off from
      BlockDebrisSystem.cs     # owns the live mining debris: small textured cubes chipped off
                               #   on every mining hit, plus a bigger burst when leaves or a plant break
      BubbleParticle.cs        # one underwater billboard of a BubbleProfile (exhaled bubble, vent bubble, mote): rises or sinks, wobbles, pops at the surface
      BubbleProfile.cs         # the look and motion of one bubble family: Exhale, Vent, Mote
      BubbleParticleRenderer.cs # draws every live BubbleParticle as a camera-facing billboard in one dynamic draw
      Foam/                    # the foam where falls and streams meet flat water (WaterFoam)
      Footprints/              # the footprints walkers leave on soft ground
        FootprintRules.cs      # GL-free: a print's alpha over its life (hold, then fade) and its quad's corners
        FootprintSystem.cs     # the live prints (one per Footsteps footfall, capped, aged, dropped with their block)
        FootprintRenderer.cs   # draws them as flat dark quads on the ground (footprint-*.glsl, footprint.png)
      Telegraphs/              # a boss's ground marks: where a winding-up attack will land
        BossGroundMarks.cs     # GL-free: whose attacks are marked at all: a boss's (Mob.IsBoss), by its own collector below
        GroundMark.cs          # GL-free: one cone, disc, ring or strip of ground with its wind-up fill and tint (and Covers)
        GroundMarkMesh.cs      # GL-free: tessellates marks into flat quads (along/across uv, fill in the vertex alpha)
        GroundMarkRenderer.cs  # draws them as translucent decals over the ground (ground-mark-*.glsl)
        KingGroundMarks.cs     # GL-free: a Skeleton King's marks from its Windup and its live eruptions, cages and rains
        MagmaGroundMarks.cs    # GL-free: a Magma Elemental's marks and the ring where it will surface
        GardenGroundMarks.cs   # GL-free: a garden boss's marks, standing thorns in their own color
        PharaohGroundMarks.cs  # GL-free: a pharaoh's marks, the sun's in gold, the sand's in sand
        SandwormGroundMarks.cs # GL-free: a sandworm's set pieces and stand, its breach and dive, its scarabs and its pools
        YetiShockRing.cs       # GL-free: the frost ring that runs out from a yeti's slam, the look of its impact
      BubbleParticleSystem.cs  # live underwater billboards: the exhale at the player's mouth, swim-stroke bursts, and what UnderwaterAmbience adds
      UnderwaterAmbience.cs    # marine snow around a submerged eye (by open water) and bubble streams off hashed sea-floor vents
      Crumble/                 # a broken block falling apart in chunky pieces with real physics
        BlockCrumbles.cs       # World component: every break and blast reported here, launched, or noted for the wire on a server
        BlockCutter.cs         # GL-free: cuts drawn geometry into uneven box pieces, clipping its faces and closing the cuts
        BlockPieces.cs         # GL-free: which geometry a breaking cell is cut from, and what sheds chips instead
        CrumbleBurst.cs        # one break's live pieces and the geometry they draw from
        CrumblePiece.cs        # one piece: its box, its life and its shrinking away
        CrumblePool.cs         # every live burst, under one cap
        CutPiece.cs            # a piece as cut: its box and its run of indices
        PieceBody.cs           # opaque, an open glass shard or a tinted lump of ice
        PieceFace.cs           # GL-free: a drawn quad or triangle, its side and plane, and its texture laid on a cut
        PieceSolids.cs         # GL-free: the solid boxes a block's shape is, if it is any
        RigidBox.cs            # GL-free: a tumbling box: impulses, friction, rest
        SolidBox.cs            # the terrain's solid boxes round a piece and which of their sides are open
      DebrisLook.cs            # what a BlockDebris chip looks like, i.e. which cached cube BlockCubeCache draws it with
      FireParticle.cs          # one fire particle: an ember, a smoke puff, a steam puff or an air jump cloud puff, or a pickup glint (tinted, delayed, dot -> plus -> hollow plus), or a heal aura's rising plus or its glow
      FloorConqueredEffects.cs # World component: the clear jingle and the shockwave shells pulsing out of a conquered battle-tower floor
      BlockFireEffects.cs      # what burning blocks throw: budgeted embers and smoke, the collapse or steam where a fire
                               #   ends, and the clustered point lights of the fires nearest the eye
      FireParticleKinds.cs     # the JSON names of the FireParticleKinds
      ParticleLook.cs          # one name for a fire particle kind or a sprite particle (an effect's particle, an item's flightTrail)
      ParticleEmitter.cs       # puffs a ParticleLook into the system that draws it
      FireParticleRenderer.cs  # batches flame anchors and free particle billboards
      FallSpray.cs             # the mist at the lip and the end of a fraying fall, and its murmur
      FireParticleSystem.cs    # animated flame anchors and the ring of drifting particles
      HealAura.cs              # the named heal aura: green pluses rising in a ring round a healed body and a faint glow; the
                               #   own first-person view keeps the middle clear
      FootstepDust.cs          # the sprint footstep dust rule, GL-free: when a footfall happens
                               #   (FootfallsBetween) and whether it kicks up a puff (Kicks)
      GoreAmount.cs            # how much a body of a given height bleeds and bursts, GL-free: a small one sheds its share
      GroundDust.cs            # the cosmetic ground dust: a landing from a real fall kicks up a puff of chips of the block landed on
      LandingDust.cs           # the landing-dust rule, GL-free: how many chips a landing kicks up and how fast they fly
      LeafLook.cs              # what a falling leaf wears: its species' tile and, for a biome-tinted leaf, the cell's tint
      LeafParticle.cs          # one falling leaf billboard (sway, tumble, rest, fade); LeafParticleSystem owns them
      LeafParticleRenderer.cs  # the falling leaves as one back-to-front billboard draw
      LeafParticleSystem.cs    # falling leaves: ambient fall off any species' canopy near the camera + bursts where it was disturbed
      ParticleRing.cs          # a fixed-capacity, order-preserving particle store
      SliceTrail.cs            # GL-free ring of blade-tip samples in the swinging player's owner frame, plus a live head
      SliceTrailGlow.cs        # GL-free twin of slice-trail-fragment.glsl: the soft body, the white core, the streak lanes
      SliceTrailRenderer.cs    # the additive ribbon draw of one SliceTrail (slice-trail-*.glsl)
      SliceTrailRibbon.cs      # GL-free builder of the tapered, age-faded Catmull-Rom ribbon quads of a SliceTrail
      ProjectileTrails.cs      # the particles a flying projectile sheds and bursts into (an item's flightTrail: the fire wisp's firebolt)
      SliceTrailSystem.cs      # World component: feeds the local and remote players' slice trails; AssumedBlade
      TreeShudder.cs           # GL-free: the leaf cells above and around a chopped trunk cell, thinned to a few, that an axe hit shakes loose
      HotMetalQuenchEffects.cs # the steam, spitting droplets and dying sparks where dropped hot metal cooled in water
      WaterScaldEffects.cs     # the steam and hiss of a mob water hurts (MobWater.Scalds: the magmaborn)
      WaterSplash.cs           # GL-free splash rule (droplets by crossing speed) + Track: a body's droplets off the water top
      Splashes/                # the splash standing where a body fell into any fluid, GL-free
        BodySplashes.cs        # steps every body's WaterSplashTracker: players, mobs, drops, projectiles, falling cubes, primed blocks
        FluidSplash.cs         # one splash: size and life by speed and body, how far sheet, fingers and jet have risen
        FluidSplashSystem.cs   # the live splashes: spawned by WaterSplash.Track, aged out, capped
        FluidSplashMesh.cs     # their shape as thrown-fluid quads: the crown, its fingers, the jet's strands, the drops
      WaterRipple.cs           # GL-free: one splash ripple (edge radius, slope and phase by age; wider, longer and steeper for a harder crossing)
      RippleWave.cs            # GL-free twin of test-fragment.glsl's RippleEnvelope/RippleSlopeAt: the wave packet trailing a ripple's edge
      Sprites/                 # particles drawn from animated strips (data/particles, textures/particles), GL-free:
                               #   SpriteParticleDefinition, -Kind and -Registry (the data), SpriteParticle, SpiralPath and
                               #   SpriteParticleSystem (the live and held ones), SpriteParticleStrips (their array layers),
                               #   ChargedShotTrails (a bow's shot), ShotIntensity (how much of it a draw leaves)
      PedestalDust.cs          # the dust a fossil part shakes off as it is set on its pedestal
      Garden/                  # GardenPuzzleEffects: the Lost Gardens' puzzles' stars, dust, glimmers and scratching;
                               #   WaterfallEffects: a pool's stars, mist and murmur; PetrifiedEffects: a thing breaking out of its stone
      Swarms/                  # the called locusts and scarabs as seen and heard: SwarmFlock makes up each insect from the swarm's few
                               #   numbers, SwarmCloud is one swarm's, SwarmInsect one insect's pose
      LavaBubbles/             # the bubbles that swell out of open lava and pop (see "Lava bubbles" in rendering.md)
        LavaBubble.cs          # GL-free: one bubble's life: its dome and its ring at its age
        LavaDome.cs, LavaDrop.cs # the dome's size, strain and tear at one moment; a drop a burst flung
        LavaBubbleSystem.cs    # where they rise, the bursts' drops and sound; never on a server
        LavaBubbleInstance.cs, LavaBubblePart.cs # one dome, ring or drop as the shader's instance attributes
        LavaBubbleRenderer.cs  # all of them in one instanced draw (lava-bubble-*.glsl)
      LavaStirs/               # what moves in the lava (the Magma Elemental) heaves, drags and tears its surface
        LavaStir.cs            # GL-free: one disturbance (a disc or a ring: drag, swirl, heave, heat) and its weight, the shader's twin
        LavaStirSystem.cs      # GL-free: the live ones: held for a frame by their maker, or left behind to spread and settle
        LavaStirField.cs       # GL-free: packs those in sight into the world shaders' uLavaStir* arrays
      RippleSystem.cs          # the live ripples: spawned by WaterSplash.Track, aged out, capped
      RippleField.cs           # GL-free: packs the ripples nearest the eye into the water shader's uRippleShape/uRippleWave arrays
      WaterSplashTracker.cs    # GL-free per-body water crossing memory: in water last frame, speed from its own height
      Collapse/                # falling-rubble shows: a defeated tower's collapse, the volcano boss's smash (never on a server)
        CollapseDebris.cs      # one block thrown off the tower: tumbles, bounces and rolls on the terrain (read-only), then bursts
        TowerCollapseEffects.cs # World component: the chips, thrown blocks and rumble of a defeated tower's falling cells,
                               #   fed by TowerBlockWriter's replaced hook or a client's journal (ShowsCollapse)
        StatueCrumbleEffects.cs # World component: a garden statue breaking, its chips and jolt, fed the same two ways
        StatueBreak.cs         # one statue's figure falling to pieces: how it stood, its age, its BoneFalls
        VolcanoBossEffects.cs  # the Magma Elemental's show: a burst, jolt and sound per struck mark and clip cue, its lava stirs, glide sparks, boulder chips
        PharaohEffects.cs      # the pharaoh's show: his sand, storm and ward, the light of sun and obelisks, the crook's line, curse wisps, a burst,
                               #   jolt and sound per struck mark and cue
        FloorChips.cs          # chips off whatever the floor is made of where a boss's blow lands
        BossWaves.cs           # the chips along the running shockwaves of one boss (garden bosses, forest ent)
        GardenBossEffects.cs   # the garden bosses' show: ceiling dust, a burst, jolt and sound per struck mark and cue
        GardenBossDeaths.cs    # the show after a garden boss's death: the Old Bloom's dust, the stag's motes, leaves, lights and sounds;
                               #   the forest ent's leaves and crumbs
        EntEffects.cs          # the forest ents' show: a sleeper's creak, waking in soil and leaves, a burst, jolt and sound per mark and cue,
                               #   the leaves its crown sheds block by block
      Sandworms/               # the sandworm's show (never on a server)
        SandwormEffects.cs     # by phase: the running mound and quake, churned sand, bursts, dust, roars, the falling-in death, and its sounds
        SandwormStandEffects.cs # the stand's: the rise, running sand, fumes and stream, heaves, the bow's crash, the shudder, bubbling venom
        SandwormEffectRules.cs # GL-free numbers: chips and speed by closeness, the mound by depth, the quake by distance
        SandSpray.cs           # sand chips thrown up off the ground: a burst, or a churn at a rate
      Heave/                   # ground blocks raised by a boss (never on a server)
        GroundHeave.cs         # GL-free: ground round a strike pops up in a ripple, a rise burst spikes, a wind-up trembles, a mound runs over a sandworm; no write
        GroundWave.cs          # GL-free: a garden boss's shockwave as a ring (or a sector of one) of raised blocks, its crest at the strike radius
        HeavedBlock.cs         # one heaving block: its cell center, block, biome tint, start, height, seconds, tremble flag, wave
    Platform/                  # Silk.NET window and input setup
      DisplayMode.cs           # puts the live window into Windowed, Borderless or Fullscreen on its monitor, through GLFW
      InputManager.cs          # keyboard/mouse context
      Relaunch.cs              # starts the game again after a renderer change
      WindowManager.cs         # Silk.NET window setup, for OpenGL or Vulkan, and applying the picked mode and resolution
      WindowIcon.cs            # the window's title bar and taskbar icon: the iron pickaxe sprite upscaled to 256 px, set on Load
    Player/                    # the player: camera, physics, water phases, body probes, health,
                               #   fall tracking, the rig and model (its posing components live in Posing/),
                               #   sprint toggle, death messages
      Accounts/PlayerAccounts.cs # World component: whose inventory, pool or context it is: quest credit, toasts, resent snapshots
      Breath.cs                # GL-free air under water: drain, refill, drowning ticks, the wire step (see "Drowning")
      BodyCollision.cs         # GL-free, state-free player-body collision rule (BodyCollides, which the server's
                               #   MovementRules and PlayerBodyProbe judge by), the stepped axis moves and auto-step, stepping by BoxSweep.StepSize,
                               #   the footing test the crouch edge slowdown reads (IsSupported), and the falling-cube shove behind Camera.PushOutOf
      CrouchEdge.cs            # GL-free crouch edge slowdown: the footing margin toward a move and the speed factor PlayerPhysics
                               #   scales a crouched grounded body's move by (MathUtils.CrouchEdgeSpeed, PlayerConfig.CrouchEdge*)
      Camera.cs                # the camera's pose, mouse look, eye water state and IMobTarget side, and the facade over
                               #   its components (ViewProjectionCache, ModeToggles, HeadMotion, ShoulderRig); the view and
                               #   projection matrices and the cache key; movement lives in PlayerPhysics.cs, the body
                               #   collision and the falling-cube shove in BodyCollision.cs, the DDA walk in
                               #   Interaction/BlockRaycaster.cs
      CameraMode.cs            # F5 camera modes, FirstPerson -> Shoulder -> Orbit
      BurnClock.cs             # a steady burn into whole points of damage, one blow a second (HotCarry, HotGround)
      HotGround.cs             # what standing on a hot block (magma, ember crystal) burns off the feet
      HotCarry.cs              # what hot metal and full crucibles on the hotbar burn off their carrier
      DeathMessages.cs         # the death line from the blow PlayerHealth recorded
      FallTracker.cs           # GL-free fall-damage rule: peak/grounded chain fed one feet height at a time
                               #   (singleplayer's LocalPlayer.UpdateHealth and each ServerPlayer's accepted states)
      MobPlatforms.cs          # GL-free rule for standing on a platform mob (a sky jellyfish's bell): Catch for the
                               #   local physics' ride, Supports for the server's judgment of a reported body
      HeldItemPose.cs          # GL-free held-item sizing and the drawn sprite matrix (SpriteMatrix, BackOffset), shared
                               #   by PlayerPasses, the slice trail and DevStudio
      HeadMotion.cs            # the per-frame view juice (bob, roll, landing dip, hit kick, FOV punch, sprint FOV, throw
                               #   zoom, strafe tilt, crouch drop, death view, damage arc and droplet aging) folded into
                               #   Roll/BobHeight/BobStrafe/CurrentFov
      LocalPlayer.cs           # World component: the local player's spawn settle, health, death and respawn,
                               #   body model, hurt and punch feedback, the saved-player apply, its PlayerContext
      ModeToggles.cs           # the creative (C) and double-tap flight toggles and the sprint latch
      MapTeleport.cs           # GL-free: where a creative right-click on the [M] map puts the player (same height)
      PlayerArrival.cs         # holds the player over a destination still loading (spawn, respawn, /tp, waystone) and
                               #   lands it by the body's collision rule: the column's top for the spawn, out of any solid
      PlayerBodyProbe.cs       # GL-free body probes over the live chunk map: known (loaded), grounded (a sink
                               #   layer counts), in water, in lava (BurningFluid), the sink layer top, a cushioned
                               #   landing (bounce or softLanding), ground within a reach, a bounce block below; what the
                               #   server judges a remote player's body by
      PlayerContext.cs         # who an interaction runs for: eye, aim, inventory, creative (local camera or a
                               #   server's connected player), threaded through every World interaction path
      PlayerHealth.cs          # the player's survival pool, 0-100 HP drawn as 10 hearts (1 heart = 10 HP)
      PlayerMana.cs            # GL-free mana pool: slow regen, spend (creative free, short refused), max from learned
                               #   aspects (SetLearnedAspects), wire values (see "Mana")
      PlayerStamina.cs         # the player's stamina: activity-rated refill, sprint drain, whole-or-refused spends, over a StaminaPool
      StaminaPool.cs           # GL-free stamina pool the player and mounts share: regen pause after a spend, exhaustion until a recover share
      StaminaActivity.cs       # what the body does this frame (idle, walking, airborne, sprinting, boost-swimming, clinging), which sets the refill
      Guard/                   # the guard (held right-click with a shield or a sword), namespace VoxelEngine.Player.Guard
        PlayerGuard.cs         # GL-free guard state: raise (paid), up after the raise time, block, spent until re-pressed
        GuardState.cs          # lowered, raising, up, spent
        GuardRules.cs          # what guards (shield first, else the main hand), which hit kinds it turns, the front cone
        LocalGuard.cs          # the local player's guard: begin/end from the input, each block's sound, sparks and wear
      Dodge/                   # the dodge (a sprinting jump to a side or back), namespace VoxelEngine.Player.Dodge
        PlayerDodge.cs         # GL-free dodge clock: start (paid), active (no blow lands), rest before the next
        DodgeDirection.cs      # left, right, back, back-left, back-right
        DodgeRules.cs          # which held keys make a jump a dodge, its heading and speed curve, the view's lean and dip
      Glide/                   # the glider, namespace VoxelEngine.Player.Glide
        GlideWing.cs           # GL-free glide state: open, fold, speed, sink, heading and bank, a parachute's drift, the counters sounds read
        GlideRules.cs          # the speeds a look settles at, the turn, the bank, a parachute's lean and the speed's share
      Grapple/                 # the grappling hook, namespace VoxelEngine.Player.Grapple
        HookStrikes.cs         # the blow of a hook that strikes a mob: dealt in singleplayer and on the server, asked for by a client
        GrappleHook.cs         # GL-free hook state: throw, flight, bite, call back, reel and extend, let go, the counters sounds read
        GrappleSounds.cs       # the bite, the reel's loop and the taut rope's creak, for the local hook and the others'
        GrappleState.cs        # idle, flying, attached, returning
        GrappleRules.cs        # what a hook bites, the first bite and the first mob along a ray, the hand and eye pivot, the line cut, the held check
        GrappleSwing.cs        # the rope pendulum in fixed substeps (gravity, push, drag, collision, the rope's limit and winch),
                               #   the tether for walking frames and the coast after letting go
        GrappleMotion.cs       # PlayerPhysics's hook: the frame's input and the hop of a release mid-reel, the swing that takes the
                               #   frame, the tether, the coast after letting go
        GrappleLook.cs         # what is drawn of a hook (state, point, rope length), for the local and remote players
        GrappleRope.cs         # the drawn rope: its sag, points along the curve, the segment and hook matrices, and how it narrows near the eye
      Scenes/                  # the temporary camera of a scene, namespace VoxelEngine.Player.Scenes
        SceneCamera.cs         # GL-free: cuts through black to a row of shots, cuts back by its own clock; Camera answers with it
        SceneShot.cs           # one shot: from, to, look-at (and where to), field of view, seconds
        CameraSight.cs         # how far a camera may stand off before a block is in the way (the F5 rig and the scenes), and whether it sees a point (Sees)
      Ledge/                   # the grippy gloves' ledge climb, namespace VoxelEngine.Player.Ledge
        LedgeClimb.cs          # GL-free hold state: grab, hang, climb, slide back, let go, stamina drain, the wire byte
        LedgeGrip.cs           # a caught edge: wall normal and yaw, top, hang eye, and the one climb path (EyeAt(progress))
        LedgeHands.cs          # GL-free: whether a mouse button may act on or just after a ledge (no click on the ledge)
        LedgeRules.cs          # GL-free ledge rules: the grab test, room to climb, the edge still there, the server's HoldsBody and HangsBody
        LedgeStep.cs           # what a frame on the ledge did: still holding, let go, or finished on top
      SavedPlayerPools.cs      # restores a saved player's inventory, then sizes the mana for its known parts, then
                               #   health and mana (singleplayer and a server's players share the order)
      PlayerModel.cs           # blocky Minecraft-like player model with two-segment limbs: the state owner and facade
                               #   (Update, triggers, GetPose/GetPartMatrix/GetHandAnchorMatrix) over Posing/
      Riding/                  # riding a mount (see "Riding" in player-systems.md): StandingSpot (a free spot to stand near a
                               #   point: a dismount, a pet turning up beside its owner), MountMotion (GL-free mount physics:
                               #   walk, jump, step-up, swim, flight, the nose-first glide, ceiling, landing), MountMoveRules (the server's judge of a
                               #   rider's state), MountSway (the seat's offset as the mount's Torso and body effect move it,
                               #   for the look only), RideSession (the local ride on Camera.Ride: keys, seat, carry), Rides (World's
                               #   rides: mounting into a seat, dismounting, ending, the server's riders, the front rider's stamina
                               #   report, client mirror and remote pinning)
      Posing/                  # the posing components PlayerModel owns (see PlayerModel.cs), namespace VoxelEngine.Player.Posing
        ArmOverlays.cs         # lays the pose-specific arm frames (jump, swim stroke and float, the guard, punch chamber, cocked throw) over the base frames
        ArmSolver.cs           # the two-bone arm math: hand offset for a shoulder pitch and elbow, the joints that reach an offset,
                               #   and the arm frames that put the fist on a point with the elbow toward a pole (Reach)
        ChestClearance.cs      # GL-free: turns an arm held across the body clear of a fuller chest
        BeardPose.cs           # GL-free: how the loose end of a long beard hangs before the chest whatever the head's pitch
        BookPose.cs            # the held Codex Arcana: its frame in front of the chest, the palm under its spine, held/raise/turn/burst
                               #   and its page
        BowPose.cs             # a bow's two-handed draw: side-on body, both fists solved onto the arrow's line (bow hand out, string
                               #   hand back to the jaw), the release's snap, follow-through and kick (UsePose.Bow)
        BowString.cs           # GL-free bow string: the tips and the nock, the rod segments, the nocked arrow and the
                               #   bow stood up in the bow hand (Held: grip on the fist, flex, kick, the first-person look)
        FishingLine.cs         # GL-free fishing line: the rod's tip, the dangling hook, the sag curve, the hook's rods and the
                               #   bait sprite's matrix
        CastMotion.cs          # the staff cast's gesture as pure functions of the cast clock: raise, thrust, recoil, return
        DodgeMotion.cs         # the dodge's slide (whole-body lean, legs, arms) as pure functions of the dodge clock
      BladeSwingFrame.cs     # what the right arm, the body and the held blade do on one frame of a blade swing (a slice
                               #   or a sword swing): the one struct the body code reads of either
        NeckClearance.cs       # GL-free: how far the first-person torso and legs stand back to keep the open neck out of the frame
        BodyPartMatrices.cs    # the world matrices of the body parts and the held item's hand anchor (GetPartMatrix/GetHandAnchorMatrix bodies)
        LedgePose.cs           # the ledge hang and climb: the hands on the edge, the legs and lean by the climb's progress
        HairSwing.cs           # the hanging parts of long hair: two-link chains off the head, held clear of the torso
        GlidePose.cs           # the hang under an open glider or parachute: both fists overhead, the legs, the bank, the model's own frame
        ReachPose.cs           # an arm reaching toward a point, eased in and out: the grappling hook's rope, a sap extractor's tap hole
        FlightPose.cs          # the creative-flight pose: legs sway and trail bent back, the torso leans, scaling with flight speed to the PlayerConfig.Flight* caps
        LimbFrames.cs          # the arm-frame builders (FrameOf, UpperFrame, ForeFrame, Blend) and the shoulder socket
        PoseBuilder.cs         # assembles the frame's joint pose: gait and jump blend, then swim, mods, jab, throw and use in order
        PoseMods.cs            # the secondary-motion values ComputeMods hands to ApplyMods
        PourPose.cs            # a crucible poured into a mold: the lower/tip/stream staging, the bow, the arm solved onto the hold
                               #   point, the bowl carried level and tipped on the palm and the stream's falling arc
        EatingPose.cs          # head-relative food grip, bite timing and crumb emission
        WrapPose.cs            # the bandage wrap: the free arm across the body, the fist winding round its forearm, the tug,
                               #   the heal cue (fade, aura), the unwind on a let-go and the carry-over into a new press
        WrapStrip.cs           # the wound strip's geometry: plates on the forearm's faces in winding order and the loose end
        WrapPalette.cs         # the strip's three shades: the lightest colors of the item's sprite
        PickaxeMotion.cs       # view-space mining arc, wrist timing and the palm grip used in the game and DevStudio
        PunchPose.cs           # the jab: phase weights and the two-bone IK that drives the fist along the aim
        SecondaryMotion.cs     # the body-wide mods (landing dip, crouch, flinch, sway, twist, swim tilt, death fall) and ApplyMods
        SkirtDrape.cs          # where each point of a skirt's cloth hangs over the legs (see "Character looks")
        ShoulderReach.cs       # where each shoulder is pulled toward its reaching arm (the target of the owner's pull springs)
        SliceMotion.cs         # the slice swing's phase shapes as pure functions of the slice clock, and its BladeSwingFrame
        SwordMotion.cs         # the sword's cut, back cut and chop as pure functions of their clocks (one Shape
                               #   each), and their BladeSwingFrames
        RidePose.cs            # the rider's astride pose on a ground mount, leaning one on a flyer and flat one on a broad back, eased in and out
        SwimPose.cs            # the swim stroke shape and the swim and surface-float leg pose
        ThrowPose.cs           # the right arm's throw and timed-use overrides
      Swimming/                # the swim rules, namespace VoxelEngine.Player.Swimming
        SwimStroke.cs          # GL-free: the swim heading (the look in 3D under water, level at the surface), the paddle,
                               #   the stroke clock and the stamina-paid boost kick that keeps momentum
        LilyPads.cs            # GL-free lily pad rules: the swim-through test BodyCollision reads, the pads a swimmer breaks
                               #   (CellsToBreak: gently rising without sprint spares a pad) and the climb onto a pad (ClimbOnto)
      PlayerPhysics.cs         # walk/fly/swim input -> body position (moved through BodyCollision),
                               #   knockback, water state, pass-through and ground-friction probes; owns and ticks the ViewShake
      Look/                    # what a character looks like (see "Character looks" in player-systems.md): PlayerLook (build, style
                               #   and color choices), BodyType, LookSlot, LookColor(s) (what colors what), LookSide, LookStyle(s) (the loaded styles), LookTint (gray art to a
                               #   color), LookSkin (paints the body texture), SockFit (which cuffs and folds the shoes leave free), LookImage,
                               #   LookLids and EyeLids (the eyes' paints with the lids down), EyeBlink (when a character blinks),
                               #   WaistFit (moves a belt out over the worn shirt and pants),
                               #   TorsoShape (the waist and bust, laid on torso and clothes), Scar with ScarPlace and ScarRegion, Scars (the loaded
                               #   ones and which exclude each other), ScarOverlap (measures that), ScarPaint (a look's scars on its skin and nose), ScarCover (what worn hides one), BodySheet (where the skin's texels lie on the body)
      PlayerRig.cs             # the posed shape: pivots, cuboids, skin palette, mesh building (Blockbench or Steve)
      ArmorLook.cs             # what armor a body wears (an item id per slot) and what on its eyes, the parts each slot covers
      ArmorModels.cs           # loads textured Blockbench rigs per wearable item or skeleton outfit
      ShoulderRig.cs           # the F5 rig (mode cycle, shoulder offset march, tilted view direction, orbit body facing)
                               #   and the crosshair raycast along it
      SinkLayer.cs             # GL-free sink-block rule: the solid part of a sink block, feet in its soft layer,
                               #   the slow hold (SinkBlockSpeed) the physics, the collision and the server share
      SpawnOverrides.cs        # VOXEL_SPAWN / VOXEL_LOOK parsing and the origin surface spawn search
      SprintToggle.cs          # the sprint latch, GL-free: flipped on each fresh press
                               #   with the sprint-toggle setting on, else it follows the key
      ViewProjectionCache.cs   # the bit-compared view*projection and frustum cache over Camera.ViewProjKey (PERF_TODO R7/R11)
      ViewShake.cs             # the damage view shake: trauma fed by Camera.AddShake, decayed each frame by
                               #   PlayerPhysics.Update into the view offset and roll the view matrix and its cache key read
      WaterImmersion.cs, WaterPhase.cs  # GL-free water depth states: the submerged share of the body and
                                        #   its phase (Dry / Wade / Float / Swim)
      Climate/                 # the climate's heat and cold on a player (see "Climate: heat and cold"), GL-free
        ClimateConditions.cs   # what the climate does to one body now: heat and cold level, water, fire, night, snow
        ClimateExposure.cs     # the two gauges: fill, thaw, the hurt threshold, heat drain, cold hits, slowdown, wire steps
        ClimateProbe.cs        # reads a player's ClimateConditions off an authoritative world (column, fires, roof)
        ClimateProtection.cs   # worn warmth, cooling and deep cooling shares, summed and clamped
        ClimateSky.cs          # the sky's part in the cold: night and precipitation
        ClimateStep.cs         # one step's heat and cold damage
        ClimateSurroundings.cs # what an authoritative World hands every probe: the sky and the lit fire cells
        ClimateTint.cs         # the heat haze's strength and the frost curve the crystals and the slowdown follow
        ClimateWarnings.cs     # the HUD line on the frame a gauge reaches its hurt threshold
        ClimateZones.cs        # the pure where-rule: deep heat, scorch, frozen, taiga, sheltered
        ColdLevel.cs, HeatLevel.cs # the cold and heat kinds a place has
        FrostVignette.cs       # the frost crystals' shown strength: eased, melting capped, the red hit flash
    Quests/                    # GL-free quest progress (see "Quests (U-15)")
      QuestLog.cs              # one player's progress: the unlock rule, the event methods, Completed, Export/Import by id
      QuestToastQueue.cs       # the quest-complete cards, one at a time: slide in, hold, slide out
    Rendering/                 # the GL render passes and their GL-free gates: RenderManager plus its pass components,
                               #   WorldRenderer, GPU timing, the texture-unit cache, shadow cascades, reflection reuse
      ChunkOcclusionCuller.cs  # the opaque pass's Hi-Z occlusion cull: the pyramid texture, the build and cull compute
                               #   programs (hiz-build-compute.glsl, hiz-cull-compute.glsl), Cull between segments
      ChunkWorldProgram.cs     # one CHUNK_DRAW world program (OpaqueChunks with OPAQUE_ONLY, or TranslucentChunks)
                               #   and its uniform locations; Use(viewProj), Draw, DrawRange
      EmissiveTextures.cs      # which item sprites and entity skins glow: texture -> (mask, strength), read by
                               #   RenderManager.SetDrawUniforms off the draw's unit-0 binding
      FarShadowReuse.cs        # the GL-free gate behind the far cascade's reuse: re-render on no map, the moonlight
                               #   handover, a key-light turn, a re-center, eye depth along the light, age or a caster
                               #   geometry change (LightingConfig.FarShadowReuse*), within the Shadow Quality's
                               #   Tolerance (High: the factory limits; Medium: a looser turn, age and caster-change
                               #   limit, ~5x fewer renders); visual-examples/far-shadow.json
                               #   (VOXEL_TIME=400, shots near 430) is the far-shadow pop check
      AutoRenderScale.cs       # GL-free: the Auto render scale's step controller (whole-frame GPU time vs the frame budget)
      FrameLighting.cs         # the frame's light, sky, fog and eye state, computed once a frame by SetLighting (the
                               #   sun/moon key light, eye adaptation, biome grade, glare, godrays and dazzle strength, point lights,
                               #   WindDirection) and read live by every pass; FireLightOffset
      GpuPassTimer.cs          # the per-pass TIME_ELAPSED query ring and its once-a-frame GpuTimingGate latch
                               #   (BeginGpuFrame, BeginGpuPass/EndGpuPass, EndGpuFrame, LogQueryCounts); reports each
                               #   whole timed frame's GPU time (the Auto render scale's input)
      GpuTimingGate.cs         # the GL-free decision behind the per-pass GPU timer queries
      HizOcclusion.cs          # GL-free twin of hiz-cull-compute.glsl: the sub-boxes of a chunk's bounds, outward screen
                               #   rect and nearest depth, the strict occlusion test, SegmentStarts; its exactness proof
      HizPyramid.cs            # GL-free twin of hiz-build-compute.glsl: the padded max-depth pyramid, LevelFor, MaxOver
      ReflectionEntities.cs    # the live entities ReflectionPass.RenderReflection may draw into the water mirror
      ReflectionPass.cs        # the planar water mirror: its target (CreateReflectionTarget), the temporal reuse and
                               #   RenderReflection (the mirrored chunks, LOD, sky, clouds and entities)
      ReflectionCull.cs        # GL-free: which opaque chunks and LOD regions can reach the mirror's clip plane
                               #   (top + TopMarginBlocks at or above WaterPlaneY); the rest draw no pixel;
                               #   MirrorView is the one mirror pose and MirrorMayRender the conservative
                               #   could-render gate the shadow pass reads before the mirror decides
      ReflectionReuse.cs       # the GL-free decision behind the reflection pass's temporal reuse (and which mobs
                               #   stir it: StirsMirror)
      RenderManager.cs         # the composition root of the frame's GL state: owns every GL resource and fixes
                               #   their creation and disposal order (LoadResources, Dispose); the world programs,
                               #   their one-time and per-frame uniforms (InitWorldProgram, ApplyFrameUniforms,
                               #   SetDrawUniforms) and the CHUNK_DRAW variants of the world/shadow programs;
                               #   BeginFrame (binds and clears the HDR target, draws the sky), BindWorldTextures,
                               #   SetViewport; ForgetWorld drops a disposed world's refs
                               #   cloud shadows: CloudShadowTexture bakes CloudField's level
                               #   grid into an R8 map bound ONCE on unit 8 (nothing else may
                               #   bind that unit); CloudShadow in test-fragment.glsl projects
                               #   each fragment up the sun ray to CloudHeight and dims the sun
                               #   term there, off while uCloudShadowStrength is 0 (DevStudio,
                               #   clouds turned off); visual-examples/cloud-shadows.json
                               #   owns the two ChunkGeometryPools and the ChunkDrawBatch every chunk
                               #   pass draws through; builds the pass components below and carries
                               #   the static facade DevStudio and tests read (PlayerModelPath,
                               #   the held-item sizing, PoseHeldItem, FireLightOffset, GroundAmbientOf)
      RenderScaler.cs          # the Render Scale option's pick of the frame's render size (fixed level or Auto)
      RenderTargets.cs         # the window (OutputSize) and render (ViewportSize) sizes; the HDR scene target (RGBA16F
                               #   color, sampleable depth, the color-only FBO the contact AO draws through), the scene
                               #   copies, the half-res rays target and, below 100%, the post pass's RGBA8 image the
                               #   upscale stretches, all recreated with the render size; BindSceneTarget (every mid-frame restore);
                               #   CopyScene snapshots the frame's color/depth to units 3/4
                               #   for the water pass's refraction (see Water rendering above)
      ForcefieldUniforms.cs    # uploads the forcefield film's look and the hit that dissolves it to a world program's uForcefield* uniforms
      FloraPushUniforms.cs     # uploads the bodies that push plants (FloraPushField) to a world or shadow program's uFloraPush* uniforms
      SheetUniforms.cs         # owns the animation arrays and uploads the spritesheet playback table to each world program
      LavaStirUniforms.cs      # uploads the lava stirs (LavaStirField) and their look to a world program's uLavaStir* uniforms
      RippleUniforms.cs        # uploads the splash ripples (RippleField) and their wave packet to a world program's uRipple* uniforms
      Shores/ShorePass.cs      # the shore field's two textures and the wave clock's uniforms for the world programs
      Shores/ShoreSheetPass.cs # what a wave spills over level land and throws up a wall, and its drops
      ShadowCascade.cs         # one sun shadow cascade: radius, map size, depth FBO/texture, texel-stepped center (StepCenter) and light view-proj;
                               #   LightAxes, TargetOf; the far one is cached: UpdateReused holds its center and view-proj
                               #   until FarShadowReuse asks for a render, MarkRendered confirms it, Invalidate drops it
      ShadowCasterCull.cs      # GL-free: which chunk casters can reach a near shadow texel any consumer samples
                               #   this frame (camera and mirror pyramids in light space, PCF/normal-offset reach,
                               #   sway and overhang growth); the near cascade only (the cached far map draws its
                               #   whole box); its class doc lists every consumer of units 1 and 7
      ShadowPass.cs            # depth-only directional shadow passes (RenderShadows, which times
                               #   itself as shadowNear/shadowFar) run first
                               #   each frame into two cascades: the near one (90 blocks, unit 1)
                               #   with chunk and entity casters, then a coarse far one (352
                               #   blocks, unit 7) with chunk casters plus the LOD
                               #   regions (foliage cast opaque via uOpaqueCasters, no entities);
                               #   SampleShadow in test-fragment.glsl reads the near map and
                               #   blends in one far tap where the near box fades out, and LOD
                               #   fragments receive the far cascade through the same path
                               #   (the two ShadowCascades are RenderManager's, built by CreateShadowMap);
                               #   the far map is cached: it is re-rendered only on frames FarShadowReuse
                               #   asks for (decided in FrameLighting.UpdateShadowCamera, since BeginFrame
                               #   uploads uLightViewProjFar first) and skipped otherwise, and a re-render
                               #   draws every chunk and LOD caster in its cascade box with no receiver cull;
                               #   near chunk casters are culled to the box and then to the receiver hull
                               #   (ShadowCasterCull, pixel-identical), so a new shadow-map consumer or a
                               #   new world-program view must add its pyramid there or call KeepAll;
                               #   the mob casters (slimes, rig parts, held items: MayCast) take the same box
                               #   and receiver tests on their mesh's world box (Frustum.WorldBox) and write
                               #   only uLightMVP (uModel feeds the sway alone, which no entity vertex has);
                               #   the other entity casters are not culled
      TerrainPasses.cs         # the chunk and far-LOD draws: RenderLod (each region's visible
                               #   runs, front to back, back faces culled), RenderWorld (opaque, front to back), CullWater (the translucent and
                               #   water draw lists) and RenderWorldTranslucent (back to front); the four chunk
                               #   passes are one MultiDrawElementsIndirect each, and the mirror shares its scratch lists;
                               #   owns the any-samples-passed query ring around the water draw that feeds WaterSight
      TextureUnitCache.cs      # the GL-free bookkeeping behind the render-state rebind cache (PERF_TODO R5)
      TextureUnits.cs          # the one texture-unit binder every pass binds through (ActiveUnit, BindUnit,
                               #   BindLazy, InvalidateTextureUnits) over the one TextureUnitCache
      WaterSight.cs            # GL-free: whether a water pixel showed lately (the mirror's pixel gate rules)
      WorldRenderer.cs         # World component: the world's frame (Render, every pass in order) and its UI (RenderUI)
      Actors/                  # the entity and station draws: mobs, loose objects, the player, the stations
        BookHolder.cs          # one drawn book: its pose, mesh matrix and light
        BookPagePass.cs        # the ink over a held Codex Arcana: the sketch, rising aspect icons, the turning page, the
                               #   idle corner and the learned burst
        GrapplePass.cs         # every player's grappling hook: the textured rope segments and the hook model its item names
        GardenPass.cs          # a Lost Garden's moving gates and vines from their blocks' models, their hearts' pieces, the floating keys
        ChannelPass.cs         # the root channels: turning tiles, the root coming to life, the arrows, and the water in the grooves
        FluidSplashPass.cs     # draws the standing fluid splashes with the world shader's look of each fluid
        SealSlabPass.cs        # a burial chamber's slab while it slides, each cell from its own block's model
        GliderPass.cs          # every player's open glider, and the local one's shadow
        WhipPass.cs            # every held whip's lash, and the local one's shadow
        ModelMeshes.cs         # the meshes and skins of the models items name for the hooks, gliders and whips, loaded on first sight
        SpriteQuadBatch.cs     # a batch of textured world-space quads (shared with ArcanaWorksPass, GardenPanelPass and DevStudio)
        GardenPanelPass.cs     # the pictures and numbers on the Lost Gardens' murals, dials and sign stones
        ArcanaWorksPass.cs     # every alembic's gas and the orb on each orb table, drawn before the blended glass
        ArcanaGasQuads.cs      # the gas layers (gas/gas_top strips, aspect colors, the stir's swirl) and an orb's fill as
                               #   quads, shared by ArcanaWorksPass and DevStudio's MACHINES section
        GasLayerEase.cs        # GL-free: an alembic's drawn layers easing to what its glass holds (linear color, heights)
        BellPasses.cs          # the swinging bells' draws: the block's own mesh leaning about its hook; the entity and shadow passes
        DoorPasses.cs          # the swinging doors' draws: both halves as one panel turned by DoorSwingShape.PanelMatrix,
                               #   one mesh per door block and hinge; the entity and near-shadow passes
        PowerPartPasses.cs     # the power blocks' moving parts (Chunk.PartCells): each part posed by PartPose, instanced per
                               #   part mesh; the entity and shadow passes. PowerPartScene.cs: what one frame of it reads
        RailPasses.cs          # the track (a stretched piece per half block along each span, matrices and light cached per
                               #   span), the switches' set way, the ghost (green or red), the next start, the section pointed
                               #   out and its cracks, and the carts; their shadow casters
        WirePasses.cs          # the electric wires: a box piece per stretch of the sag, matrices and light cached per wire,
                               #   instanced per strand; the ghost (its own color or red) and the shadow casters
        SwarmPass.cs           # the insects of called swarms, instanced: the scarab, the locust and its beating wings
        StatuePasses.cs        # the garden statues' figures over their plinth blocks, what they hold, the pieces of broken ones;
                               #   Gather serves the camera and the shadow pass
        FossilPasses.cs        # the skeletons on the museum pedestals, instanced, their shadows, and the faint preview of the part in hand
        FossilMeshes.cs        # a skeleton's meshes: one for each part and one for the whole of it
        EntOakPasses.cs        # the oaks the sleeping forest ents pass for: built on a worker, kept in step with the world and the
                               #   leaf style, drawn for the camera, the near shadow map and the mirror
        EntOakMeshes.cs        # one oak's meshes on the GPU: wood, leaves, fringe
        EntOakStages.cs        # one oak growing up or shedding its crown: a mesh a step, built ahead on a worker
        ChestPasses.cs         # the chest draws: the base and lid of its model (shared or its own) for every chest cell
                               #   (Chunk.ChestCells), posed by ChestLids, one texture per chest.skin, gold or dimmed under a
                               #   magnifying glass; the entity and near-shadow passes
        CrumblePasses.cs       # the pieces of broken blocks: one upload per break, one draw per piece, glass and ice blended last
        MobPasses.cs           # the mob draws (RenderMobs, DrawMirrorMobs): slimes, goblins, every rigged kind and the
                               #   sandworm gathered into an EntityInstanceBatch, one instanced draw per part mesh;
                               #   the slime mesh and skin, one RigMeshes per clip-animated kind, SlimeTransform,
                               #   a rigged kind's held items (EntityType.Held) at their hands; every part, armor
                               #   piece and held item is skipped when Frustum.MayDraw says it cannot reach a
                               #   pixel of the pass's view (entity pass and water mirror alike)
        ArmorMeshes.cs         # wearable project meshes and skin shared across color and shadow draws
        BoneFall.cs            # detached skeleton bones and equipment, shared by color and shadow passes
        RigMeshes.cs           # one clip-animated kind's rig, part meshes (in its RigSkeleton's order), skin and reach, and
                               #   each part's and held item's matrix (posed, or fallen off: BoneFall)
        ObjectPasses.cs        # drops, thrown items, primed blocks, lit sticks, falling blocks, mining debris, a collapsing tower's
                               #   thrown blocks (RenderCollapseDebris) and toppling trees
                               #   (Render*/Draw* pairs; the mirror reuses the Draw* cores)
        PlayerFigure.cs        # one character's textures: the painted body (also with its lids down) and each style model's, for its PlayerLook
        SkirtMesh.cs           # one wearer's skirt: its cloth laid anew over the legs when their pose changed
        PlayerFigures.cs       # the figures per wearer and the meshes they share; owned by PlayerPasses and DevStudio
        PlayerPasses.cs        # the player body, held item and remote players (RenderPlayer, RenderHeldItem, RenderRemotePlayers),
                               #   the player rig and its meshes; the held sprite through HeldItemPose and DrawItemSprite,
                               #   and the assumed blade (SliceTrailSystem.AssumedBlade) while a remote player swings
        CharredStickPass.cs    # the campfires' charred sticks and the pieces a burnt-through one crumbles into
        BarrelPass.cs          # what stands in an open barrel: its liquids, what soaks in them, the powder's surface and its fuse, burning on a lit one
        CordSweep.cs           # GL-free: the faces of a square cord swept along a bent line
        DryingRackPass.cs      # what hangs on a drying rack: the pieces, the cheese's rope sling, the crumbs of salt
        SmithingPasses.cs      # the works' draws: a bloomery's charge in the throat, fuel bed, blooms and
                               #   heat glow (BloomeryLayout), the stack and waiting results on a work station (anvil,
                               #   fleshing beam, leather table), a pool station's lump becoming its piece (ClayShaping); uses
                               #   StationPasses' meshes and ember quad
        PoolBowl.cs            # the inside of a crucible or bucket a molten pool is drawn in
        StationPasses.cs       # the station passes ride inside entityPass: RenderCampfireCooking,
                               #   RenderQuerns (the input lying on the runner stone and turning with
                               #   it, QuernRenderer.InputSeat), RenderKilns (crucible mesh, molten pool, the last charged
                               #   input hovering over the rim and shrinking into it, stored
                               #   fuel lying flat) and RenderCastings (the pouring liquid
                               #   dissolving into the cast, drawn at CastingRenderer.ResultSize
                               #   — the pocket's width — not drop size)
        MilkJetPass.cs         # the jets of milk under animals being milked: the station pass's liquid stream, thin
        BuildingSitePass.cs    # the machines being built: the parts that are in solid, the missing ones and the ghost see-through
        StumpLogPass.cs        # the logs standing on stumps: a whole log is its block cube, a log being split
                               #   its two SplitLogHalf meshes (built on first sight, owned here), leaning apart
      Atmosphere/              # the sky dome and the cloud layer: their passes, GL-free twins and the cloud-shadow map
        CloudCopies.cs         # the GL-free arithmetic behind the cloud layer's 3x3
                               #   sweep: where each copy of the field sits this frame
        CloudCover.cs          # whether the cloud layer, as CloudRenderer draws it, stands between an eye and the sky along a ray
        CloudInterior.cs       # the view from inside a drawn cloud: the eye's depth in the volume, the eased in-cloud
                               #   amount (fades the layer out) and the veil it lays over the view, lit like the clouds
        CloudTiles.cs          # GL-free twin of the cloud cull: per-tile vertex bounds of the field mesh and the
                               #   frustum-culled indirect commands both cloud sweeps draw (an order-preserving
                               #   subsequence of the full instanced draw; the margin covers
                               #   GL's -w near clip, which Frustum's z >= 0 near plane does not)
        CloudRenderer.cs       # draws the cloud layer: one static mesh built once from CloudField, drawn as
                               #   frustum-culled tile runs (CloudTiles), one MultiDrawElementsIndirect per
                               #   sweep (depth pre-pass, then color; the water mirror one color sweep with depth
                               #   writes, singleSweep), main view and mirror each culled with
                               #   its own viewProj; WarmUp, called at the end of RenderManager.LoadResources,
                               #   pays the first-use draw cost at load (one triangle into a private 1x1
                               #   RGBA16F/Depth24 target under both cull faces, every state restored)
        CloudShadowTexture.cs  # the cloud-shadow coverage map: one R8 GL_TEXTURE_2D of CloudField.Cells texels per side
        SkyDomeFrame.cs        # what the sky dome needs each frame beyond its SkyPalette: the night sky's stars
        SkyPasses.cs           # the sky wherever the depth is still clear (RenderSceneSky/RenderSky, called by
                               #   WorldRenderer after the terrain when nothing fades: SkyRenderer, then the additive sun
                               #   disc from assets/textures/environment/sun.png via RenderSun and the
                               #   moon via RenderMoon), pinned to the far plane; RenderClouds draws the cloud
                               #   layer
        SkyRenderer.cs         # the full-screen sky dome pass (sky-fragment.glsl)
        PrecipitationRenderer.cs # falling rain, snow and dust generated from the vertex id in a world-anchored box around
                               #   the eye (precipitation-*.glsl), kept from under cover by a RoofMap texture
      Geometry/                # CPU-side geometry for draws: the chunk geometry pools and their allocator, the indirect draw
                               #   batch, the entity instance ring and batch, the mesh list pool, the block pop
        GhostBlockGeometry.cs  # GL-free mesh of the blocks a shown structure still wants, by the chunk mesher (CellBatchMesher)
        SitePartGeometry.cs    # GL-free cut of a machine's model into the what is in and still missing (SiteLook), at the height reached
        BlockPopGeometry.cs    # GL-free mining and placement pop: the cell's own chunk geometry (CellMesher) grown about its
                               #   bounds and hitboxes (a two-cell block's other half with it), rebuilt each frame; CanPop (not a quern, multiblock, fluid, or a stack being placed)
        ChunkDrawBatch.cs      # persistent-mapped 3-slot ring of DrawElementsIndirectCommands +
                               #   the vec4(origin, alpha) ChunkInfo SSBO read via gl_DrawID; DrawRange
                               #   issues a pass as consecutive segments (the opaque occlusion cull)
        EntityInstance.cs      # one instanced entity draw's 256-byte record (model, MVP, light + alpha, status tint,
                               #   champion aura, hit flash, foliage color, decay), the shaders' std430 EntityInstance byte for byte
        EntityInstanceBatch.cs # one pass's entity draws grouped by (mesh, unit-0 texture, self-lit): StateOf, DrawGroup
                               #   (Mesh.RenderInstanced), Clear; the mob draws and the mob shadow casters
        EntityInstanceRing.cs  # persistent-mapped 3-slot SSBO of EntityInstance at binding 3, rotating with
                               #   ChunkDrawBatch (whose fence frees its slot); Reserve hands out a draw's base instance
        DrawElementsIndirectCommand.cs # one glMultiDrawElementsIndirect command (GL's layout), shared by the chunk
                               #   batch and the cloud tile runs
        ChunkGeometryPool.cs   # the shared chunk vertex buffers (opaque, translucent, LOD):
                               #   BufferStorage VBO+VAO and one QuadIndices buffer, NamedBufferSubData uploads in 64 KB pieces, grow by committing
                               #   sparse pages in place (SparseBufferPages) or else by copy;
                               #   ContentVersion (moves on every upload, free and NoteDrawSetChange, a LOD
                               #   visible-run change), summed by RenderManager.FarCasterVersion for the far shadow
        SparseBufferPages.cs   # GL_ARB_sparse_buffer, loaded by name: reserve a sparse buffer, commit its pages
        GeometryAllocator.cs   # GL-free first-fit free list with coalescing, in units of
                               #   64 vertices; hands out the pools' GeometrySlices;
                               #   ContentVersion moves on every successful allocate and free, never on Grow
        QuadIndices.cs         # GL-free: the one index pattern of every pooled mesh (quads in order), its fill and its check
        MeshBufferPool.cs      # recycles the vertex and index lists a mesh build fills, by size class, and its per-thread build scratch
        ListShelf.cs           # one kind of MeshBufferPool list by size class: per-thread stacks over locked shared ones,
                               #   moved half a stack at a time; a class's idle lists capped on all threads together
      Overlays/                # drawn over the scene: the UI pass (UiPasses, UIRenderer and its page renderers, the text cache), the damage vignette, the
                               #   selection outline and mining pop, and the world-space healthbars, damage numbers, notice pips and particles
        AspectIconTextures.cs  # the aspect icons as UI textures with their half-size pictures, and the one Draw every page uses
        BookHudRenderer.cs     # the Codex Arcana's HUD: prompt and fill bar, moment hint, learned card, the look label's
                               #   aspects line
        Book/                  # the books' pages (namespace VoxelEngine.Rendering.Overlays.Book)
          BookCovers.cs        # a book's cover colors and the tabs cut from them
          BookPageKit.cs       # ink, headings, wrapped text and buttons, shared by every page
          GuidePageRenderer.cs # the guide's section tabs, list and counts, and which right page to draw
          GuideEntryRenderer.cs # a block's, item's or creature's page: picture, lines, stat bars, aspects
          GuidePlanRenderer.cs # a multiblock's plan: materials, its blocks in 3D up to a layer, the slider
          GhostPass.cs         # the shown structure's outlined cells, after the translucent pass
          ScanGlowPass.cs      # the shimmer over a block the open codex has not studied yet, on the whole object
          GhostBlocks.cs       # its missing blocks as one translucent mesh, built on a worker, after the clouds
          GhostSweeps.cs       # the two sweeps (depth, then color) every see-through ghost of blocks is drawn with (GhostSweepStyle: pale, or a site's verdigris)
        BookMenuRenderer.cs    # draws the open book (BookMenuView at BookMenuLayout): aspects, study, spells, the guide's pages
        IconCapture.cs         # renders one item, block or mob icon into pixels inside a UI pass (32x32, or DevStudio's portraits)
        BlockFireRenderer.cs   # draws every burning block as one batch (char on its faces, flame sheets off them) from each
                               #   cell's own mesh, re-meshed a few cells a frame; two draws however many burn
        BillboardPasses.cs     # the world-space billboard draws: healthbars, damage numbers, notice pips and the
                               #   leaf, fire and bubble particles and the slice trails (RenderSliceTrails)
        Dungeons/DungeonStripRenderer.cs # the strip of the dungeon the player is in: panel, emblem, pieces that crack, keys
                               #   flying to it
        ChatRenderer.cs        # the chat HUD: draws the log from ChatLogLayout (link runs colored and underlined) and the
                               #   input line; LinkCommandAt, the click hit-test over the same layout
        CraftListRenderer.cs   # the crafting page's list: a row per item with its parts, the open row's ways, the made answer
        RecipeStepsRenderer.cs # the popup with the steps to an item: a box per step, ticked or lit (UI/Steps)
        DamageNumberRenderer.cs # draws the floating damage numbers (DamageNumberPool)
                                #   as world-space text that always faces the camera
        DropdownRenderer.cs    # draws a DropdownState: the box with the chosen option and a "v" marker, and the open list
                               #   (hovered row lit, chosen one gold); used by DevStudio's quest editor
        DamageVignetteRenderer.cs # full-screen damage vignette: one oversized triangle with
                                  #   a radial fragment gradient, drawn inside the UI pass (and the heat's edge haze)
        EntityHealthbarRenderer.cs # five hearts floating above every live mob, always facing the camera: one draw, the
                               #   rows (center + HeartFills) in an SSBO at binding 4, the quads built from the
                               #   vertex id by entity-heartrow-vertex.glsl on a two-slice sprite (shell, full)
        NameTagRenderer.cs     # the other players' names over their heads
        SignRenderer.cs        # the sign's edit screen: a title, the alignment buttons, a field a line, DONE; geometry from SignLayout
        AmountMenuRenderer.cs  # the "how many?" popup over the [E] panel; geometry from AmountMenuLayout
        ChestFilterRenderer.cs # the magnifying glass's chest search screen; geometry from ChestFilterLayout
        DummySignRenderer.cs   # the damage per second on the training dummies' signs, on the rig's own board
        SignTextRenderer.cs    # the writing on the signs near the eye, flat on their boards
        PedestalPlateRenderer.cs # the museum pedestals' brass plates: the dinosaur's name and how many bones are missing
        WorldTextBatch.cs      # short texts in the world, one draw: facing the camera (damage numbers, name tags) or flat (signs)
        SideConfigRenderer.cs  # a pipe's side configuration panel: a row per side, LINKED/CUT, the four roles
        ForgeRenderer.cs       # a work station's recipe list: the station's name, the stacked input, a grid of recipe cards
                               #   (result icon, rarity name, input cost) with a hover look, CLOSE; geometry from ForgeLayout
        OrbFillIconRenderer.cs # the gas over a partly filled orb's icon (hotbar, inventory rows): its orb_fill frame, tinted
        HudRenderer.cs         # crosshair, hearts, hotbar and its feedback, toasts, FPS and profiler, tooltip,
                               #   player list, the status effect icons (DrawEffects); owns the crosshair, heart and
                               #   effect icon sprites
        InventoryPanelRenderer.cs # the [E] panel's inventory list: title, filter chips, item search, rows of the shown
                                  #   categories, creative catalog buttons, scrollbar; DrawEntryRow, the row both lists share
        InventoryGridRenderer.cs # the same list as a grid: a hotbar slot per entry with icon, count and its row's marks, small
        SidePanelRenderer.cs   # the [E] panel's side panel: CRAFTING / EQUIPMENT page buttons, the recipe search and
                               #   the crafting list, or the equipment card and the picked item's preview
        RarityChromeRenderer.cs # the rarity chrome over a list row or the tooltip box: one uChrome quad of the ui
                                #   program (RarityChrome.For's uniforms), reset to 0 right after; Ui.Chrome
        Widgets/               # the shared widget renderers UIRenderer builds (namespace VoxelEngine.Rendering.Overlays.Widgets)
          BevelRenderer.cs     # the pixel-bevel boxes (one uBevel quad, Bevel.For's uniforms, reset to 0 right after) and
                               #   the shared widgets, from those and the look's sprite pieces: panels, dialogs, plates, slots,
                               #   buttons, tabs and chips with an eased hover and a held press, fields, wells and tiles, a list's
                               #   scrollbar and edge fades, headings; Ui.Bevel
          SkinRenderer.cs      # one nine-slice piece of the look's sheet per quad (uBevel 2), its blend and accent, the big
                               #   frame with its sprues; owns the sheet's texture
          QuestPageListRenderer.cs # the quest book's page list: a tile per page with its icon, name, tally and lamp (also DevStudio's)
          LiquidBarRenderer.cs # a HUD liquid bar: one uLiquid quad of the ui program (LiquidBar.For's uniforms), reset
                               #   to 0 right after; Ui.LiquidBars
          ColorPickerRenderer.cs # the color picker: gradients from one fading quad, handles, swatches, the hex field
          InputFieldRenderer.cs # the one-line text field (sunken bevel, body font, placeholder, selection, blinking caret,
                                #   scrolled to the caret) and its caret hit-test; Ui.InputFields
          IconButtonRenderer.cs # small square buttons with a flat glyph (ButtonIcon) and a tooltip; Ui.IconButtons
          ItemSlotRenderer.cs  # the pieces of an item slot (box, durability bar, corner texts) the hotbar and the grid share; Ui.Slots
          SearchListRenderer.cs # a searched, scrolled list (search field, well, clipped rows drawn by the page); Ui.SearchLists
          TextBlockRenderer.cs # wrapped text fitted to a box by TextBlock's rule (wrap, shrink, cut last), cached; Ui.TextBlocks
          FontScope.cs         # what UIRenderer.UseFont returns: disposing it puts the previous font back
        Climate/               # the climate's overlays (namespace VoxelEngine.Rendering.Overlays.Climate)
          ClimateGaugeRenderer.cs # the heat and cold bars with their icons beside the hearts, a notch at the hurt threshold
          FrostLayout.cs       # GL-free: the frost crystals as geometry, faceted ice blades and frost ferns laid out once
                               #   per aspect, each with its growth window (Growth/WidthShare twin the vertex shader)
          FrostVignetteRenderer.cs # uploads FrostLayout and draws it grown to FrostVignette's strength, one draw in the UI pass
        Riding/                # riding's overlays (namespace VoxelEngine.Rendering.Overlays.Riding)
          MountCardRenderer.cs # the ridden mount's card left of the offhand slot: icon, name, health and stamina liquid bars
        Fishing/               # fishing's overlays (namespace VoxelEngine.Rendering.Overlays.Fishing)
          BaitMenuRenderer.cs  # draws the bait menu (BaitMenuView at BaitMenuLayout): bait cards with their counts
          FishingBarRenderer.cs # draws the reel minigame bar (FishingBarState): label by outcome, zone, pull side,
                               #   marker, the catch's progress and the outside timer
        Menus/                 # the menu renderers (namespace VoxelEngine.Rendering.Overlays.Menus)
          CharacterPageRenderer.cs # the main menu's character page: preview, tabs, tiles, picker, buttons, the discard popup
          CharacterFigureRenderer.cs # a character in a frame of the UI pass: lit (uLight), depth-tested, cut off at the frame
          CharacterTiles.cs    # the figures on the page's tiles, a few rebuilt a frame
          LoadingScreenRenderer.cs # the loading/saving card (wrapped world name, spinner, caption, sunken bar) over its
                                   #   picture, and the picture covering, then vanishing tile by tile over, the first playing frames
          LoadingMosaicRenderer.cs # the reveal's draw: copies the loading picture off the frame, then every tile MosaicPattern
                                   #   still shows in one instanced draw (mosaic-*.glsl); built per reveal, released after it
          MainPageRenderer.cs  # the main page: the cast name, the stem and its branches, the metal running to the lit entry, the plates
          MenuBackdropRenderer.cs # the snapshot behind the menus, drifting under a dim: the main menu's (latest world, clear,
                                  #   or the look's floor) and the loading screen's (the loaded world's, blurred a little, or a plain dark ground)
          MenuRenderer.cs      # the pause menu, the death screen and every main-menu page in the look's frames, with
                               #   their hit-tests; names, details and notices in the body font
          WorldPictures.cs     # the small snapshot on each world's row: read on a worker, uploaded when ready
          SettingsPageRenderer.cs # the shared settings page: two columns of section cards, switches, sliders, option arrows
        NoticePipRenderer.cs   # draws the "!" a goblin pops over its head the moment it first notices a player
        SelectionPasses.cs     # the mining and placement pop (RenderBlockPop), the selection's face highlight
                               #   (RenderBlockSelection), its outline and that of what a held door or wheel
                               #   would fill (QueuePreview), queued and drawn after the water (RenderQueuedOutlines), and the crack overlay (RenderBlockBreaking)
        CircleScreenRenderer.cs # the circle screen (CircleScreenView at CircleScreenLayout): the orb pack, the living circle
                               #   (spokes, fusion arcs, broken arcs, pulses, shutters), the staff's slots, the note, BIND and CLEAR
        OrbTableScreenRenderer.cs # the orb table's screen (OrbTableView at OrbTableLayout): the gas tray, the cradle's gauge,
                               #   INFUSE filling with the gas, the orb shelf
        ArcaneScreenKit.cs     # what both arcane tables' screens draw with: palette, table art and CLOSE tab, buttons, orbs,
                               #   dotted rings, tip, wrapped text, all in whole art texels
        SpellDiscoveryRenderer.cs # the "spell discovered" card of a first cast (SpellDiscoveries)
        EntityIconRenderer.cs  # an entity drawn as a UI icon (a quest's entity icon, DevStudio's icon grid): its rig meshes in
                               #   the rest pose through the UI shader, built per kind on first use (UIRenderer.EntityIcons)
        GroupRenderer.cs       # the GROUP button and the group card over the quest book and the map screen
        MapRenderer.cs         # the top-right minimap (square scissored or round via uClipCircle, pins held to the rim) and
                               #   the [M] map screen (regions, pins, the waystone and pointer readouts, the buttons)
        Stations/              # the crafting stations' windows (namespace VoxelEngine.Rendering.Overlays.Stations)
          MachineScreenRenderer.cs # a machine's screen: state line, stage, side, role and recipe cards, recipe grid
          SupplyPipeRenderer.cs # the glass between a machine and its chests with the items in it (SupplyFlow), and its collar
          SiteSignRenderer.cs  # the sign beside a building site (SiteSign at SiteSignLayout)
          StationToolsRenderer.cs # a station's tools: a slot per upgrade, durability bars, tooltips, faint icons in empty slots
        Navigation/            # finding the way (namespace VoxelEngine.Rendering.Overlays.Navigation)
          MapIconTextures.cs   # the map's icons (ui/map/<sprite>.png, loaded on first use) and how a pin draws with them
          CompassPanelRenderer.cs # the compass's panel of icon switches (CompassPanelView at CompassPanelLayout)
          WaypointRenderer.cs  # the waypoint popup and list over the map screen (WaypointView at WaypointLayout)
        MapRegionTextures.cs   # one single-slice RGBA8 array texture (a view into blocks of 64 made ahead) per 8x8 chunk-column region of a layer's picture (the current one's patched per rescanned tile)
        QuestBookRenderer.cs   # the [P] quest book (grid, edges, node frames, icons and gateway signs, the page list, the details panel) and the quest toast card;
                               #   owns the node textures; DrawGraph (backdrop, grid, edges, nodes) is shared with
                               #   DevStudio's quest editor
        WaystoneRenderer.cs    # the waystone screen: the discovery popup, the rename dialog and the teleport list (rows with realm
                               #   tag and distance, lost rows dimmed, search field, the mana footer)
        TopStripRenderer.cs    # the top-center HUD strip (compass or clock) and the look-at label below it
                               #   (LookLabelTop)
        UiPasses.cs            # the UI hand-off: RenderUI, RenderChat, RenderTooltip, RenderPlayerList;
                               #   RenderMenuFrame: a world-less frame (main menu or the opaque
                               #   loading/saving screen) straight into framebuffer 0, no HDR,
                               #   lighting or GPU timer; RenderLoadingOverlay: the fade over the
                               #   first playing frames
        UIRenderer.cs          # the UI's GL resources (ui program, count font, text batch, item icons) and shared
                               #   primitives (rects, text, icons, input field); builds the page renderers as internal properties
        UITextCache.cs         # memoized per-frame HUD strings (FPS, compass, coordinates, counts)
      ScreenSpace/             # full-screen and screen-space passes: post (tonemap, FXAA), contact AO, godrays, sun dazzle and lens flare, underwater rays
        BloomRenderer.cs       # the bloom: the glow buffer down a Karis-weighted 13-tap mip chain and back up a tent,
                               #   added onto the HDR scene before the tonemap (twin Bloom)
        ContactAoRenderer.cs   # the screen-space contact AO pass (SH-28, contact-ao-fragment.glsl, twin ContactAo)
        GodraysRenderer.cs     # the godrays: a half-res shadow-map march over dry air, then a radial composite toward the sun
        MistRenderer.cs        # the near-player mist pass (mist-fragment.glsl, twin Mist), alpha-blended over the HDR scene
        HalfResTarget.cs       # the GL-free sizing arithmetic behind the half-resolution underwater-rays render target
        PostEffects.cs         # the post pass's per-frame camera effects (exposure, grade, ...) handed to PostProcessRenderer
        PostProcessRenderer.cs # the frame's final full-screen pass: one oversized triangle
                               #   (the shape SkyRenderer draws) shaded by post-fragment.glsl
        ScreenPasses.cs        # the full-screen passes: RenderBloom, RenderPostProcess (tonemap, FXAA, the post
                               #   effects), RenderUnderwaterRays, RenderMist, RenderPrecipitation, RenderGodrays, RenderSunDazzle and
                               #   RenderContactAo: the multiplicative screen-space contact AO
                               #   (ContactAoRenderer) drawn through the color-only HDR FBO while
                               #   sampling the HDR depth texture, placed mid entity pass
        SunDazzleRenderer.cs   # the sun dazzle and lens flare: a 1x1 eased depth-tap visibility of the sun's disc, then the glow
                               #   and the flare's circles over the frame
        UnderwaterRaysRenderer.cs # additive full-screen sun shafts while the eye is submerged
        UpscaleRenderer.cs     # below a 100% render scale: the post pass's image stretched over the window with
                               #   contrast-adaptive sharpening (upscale-fragment.glsl)
```
