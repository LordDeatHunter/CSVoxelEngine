using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Audio;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Fossils;
using VoxelEngine.Content.Loot;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Effects.Lighting;

namespace VoxelEngine.Content.Blocks;

/// <summary>Loads <c>data/blocks</c>: validates each block file, builds its <see cref="BlockType"/>, fills the per-id tables and the models and tint lists <see cref="ContentRegistry.BakeModels"/> bakes, then resolves the cross-block references (hardening, multiblock part and source, wall block, upper half).</summary>
internal static class BlockLoader
{
    /// <summary>The <c>light.color</c> a block's JSON declared, or null when it declared none.</summary>
    internal static float[]? DeclaredLightColor(ushort id) =>
        ContentRegistry.BlockDefinitions.TryGetValue(id, out var definition) ? definition.Light?.Color : null;

    /// <summary>
    /// The block-light palette slot of a block's <c>light.color</c>: 0 (the default warm
    /// color) when none is declared, else the color's registered slot. Validated like a
    /// molten material's color; a color on a block that emits nothing is an error.
    /// </summary>
    private static byte ResolveLightColor(float[]? color, int emission, string path)
    {
        if (color == null) return 0;
        if (emission == 0)
            throw new InvalidOperationException(
                $"Block '{path}' sets light.color but emits no light; light.color needs light.emission > 0.");
        if (color.Length != 3)
            throw new InvalidOperationException(
                $"Block '{path}' has {color.Length} light.color components; expected exactly 3 (r, g, b in 0..255).");
        foreach (var component in color)
            if (!float.IsFinite(component) || component < 0f || component > 255f)
                throw new InvalidOperationException(
                    $"Block '{path}' has light.color component {component}; expected 0..255.");
        return BlockLightPalette.Register(new Vector3(color[0], color[1], color[2]) / 255f, path);
    }

    internal static void LoadBlocks(List<(string Name, string Path)> files, List<BlockFamilyExpander.Made> made)
    {
        var types = new Dictionary<ushort, BlockType>();
        var links = new BlockLinkResolver();

        foreach (var (name, path) in files)
            Load(name, path, ContentFiles.ReadJson<BlockDefinition>(path));
        foreach (var block in made)
            Load(block.Name, $"{block.Path} ({block.Name})", block.Definition);

        void Load(string name, string path, BlockDefinition definition)
        {
            var id = ContentRegistry.BlockIds[name];

            var type = BuildType(definition, name, id, path, out var stackSolidAt);
            links.Queue(id, definition, path);
            if (definition.BiomeTint != null)
            {
                var (palette, faces) = BiomeTintFaces.Expand(definition.BiomeTint, path);
                ContentRegistry.BiomeTintPending.Add((id, palette, faces, path));
                PaintedTiles.Collect(definition.BiomeTint, path);
            }

            if (definition.ModelTint != null)
                ContentRegistry.ModelTintPending.Add((id, definition.ModelTint, path));

            ContentRegistry.BlockModels[id] = ResolveModel(definition.Model, path);
            if (definition.Stages is { } stages)
                ContentRegistry.StageModels[id] = Array.ConvertAll(stages, stage => ResolveModel(stage, path));
            ContentRegistry.BlockDefinitions[id] = definition;
            types[id] = type;
            RegisterTables(type, stackSolidAt);
            if (definition.Spritesheet != null)
                TextureSheetRegistry.Add(BlockSchemaParser.ParseSpritesheet(definition.Spritesheet, path));
            if (definition.EdgeSheet != null) EdgeSheets.Add(definition.EdgeSheet, path);
        }

        links.Resolve(types);
        BlockType.Types = types;

        // Swept needs the multiblock links: a part is swept when its anchor is a power block, and the space of a museum
        // pedestal is what the pedestals are found by
        foreach (var type in types.Values)
            BlockType.SweptById[type.Id] = type.Power != null || type.Pipe != PipeKind.None || type.Lantern
                                           || type.WheelHubId != 0 || type.Electric != null || type.WaspNest > 0
                                           || (type.MultiblockAnchorId != 0 && BlockType.ById[type.MultiblockAnchorId]?.Power != null);
        foreach (var type in types.Values)
            if (type.Pedestal is { } pedestal) BlockType.SweptById[pedestal.SpaceId] = true;

        // The vectorized set of covering ids, built once every block's tables are written: every
        // covering id as a char, since the search runs over the id span reinterpreted as chars
        var coverChars = new List<char>();
        for (var id = 1; id < BlockTables.IdCount; id++)
            if (BlockType.CoversSkyById[id]) coverChars.Add((char)id);
        BlockType.SkyCoverChars = SearchValues.Create(coverChars.ToArray());
    }

    /// <summary>
    /// Validates one block file and builds its <see cref="BlockType"/>. The rules run in a fixed
    /// order, so a file with several mistakes always reports the same one first.
    /// <paramref name="stackSolidAt"/> is the stack count at which the block turns solid, which
    /// the per-id tables carry but the type does not.
    /// </summary>
    private static BlockType BuildType(BlockDefinition definition, string name, ushort id, string path,
        out int stackSolidAt)
    {
        var renderer = BlockFieldRules.ParseRenderer(definition, path);
        var paneProfile = BlockFieldRules.ParsePane(definition, renderer, path);
        var pipeKind = BlockFieldRules.ParsePipe(definition, renderer, path);
        BlockFieldRules.ValidateMultiblock(definition, renderer, path);
        var multiblockPlan = BlockSchemaParser.ParseMultiblockPlan(definition.Multiblock, path);
        var hearthEdge = BlockSchemaParser.HearthEdge(definition, multiblockPlan, path);
        BlockFieldRules.ValidateStatusFlags(definition, path);
        BlockFieldRules.ValidateUnbreakable(definition, renderer, path);
        BlockFieldRules.ValidateCoversSky(definition, renderer, path);
        BlockFieldRules.ValidateOneSided(definition, path);
        var (tipHardness, woodLootBands, handMaxThickness, shellLoot) = BlockFieldRules.ParseWood(definition, renderer, path);

        var emission = BlockFieldRules.ParseEmission(definition, path);
        var lightColorSlot = ResolveLightColor(definition.Light?.Color, emission, path);
        var flamePoints = BlockSchemaParser.ParseFlame(definition, renderer, path);
        var signFaces = BlockSchemaParser.ParseSignFace(definition, renderer, path);
        var flowTuning = BlockFieldRules.ParseFlow(definition, path);

        // A fluid's behavior follows from being a fluid, so the registry forces it rather
        // than trusting the file: nothing collides with water, it darkens no face, it has
        // no inventory slot or loot, and it is never support-fragile (it is what pops
        // those blocks). It stays replaceable, which is set in RegisterTables for every block.
        var fluid = definition.Fluid ?? false;
        var falls = definition.Falls ?? false;
        var stack = BlockFieldRules.ParseStacking(definition, fluid, falls, path);
        stackSolidAt = stack.StackSolidAt;
        var support = BlockFieldRules.ParseSupport(definition, fluid, falls, path);
        var (horizontalFacing, supportAttached) =
            BlockSchemaParser.ParseFacingAndSupport(definition, renderer, fluid, falls, stack.StackMax,
                support.NeedsSupport, path, out var supportAbove);
        if (definition.Lantern && (renderer != BlockRenderer.Model || fluid || falls || !support.NeedsSupport
            || !supportAbove || horizontalFacing || supportAttached || stack.StackMax > 0 || definition.Unbreakable == true
            || definition.Chest != null))
            throw new InvalidOperationException($"{path}: lantern requires a breakable supported model with its own state byte");
        if (definition.CrucibleStand && (renderer != BlockRenderer.Model || fluid || falls || !support.NeedsSupport
            || definition.HasItem != false))
            throw new InvalidOperationException($"{path}: crucibleStand requires a supported model block with hasItem false");
        var facingFromLook = BlockSchemaParser.ParseFacingFromLook(definition, horizontalFacing, supportAttached, path);
        var facesViewer = BlockSchemaParser.ParseFacesViewer(definition, facingFromLook, path);
        var stageCount = StageFieldRules.ParseStageCount(definition, renderer, horizontalFacing, stack.StackMax, fluid, path);
        var axisFromFace = BlockSchemaParser.ParseAxisFromFace(definition, renderer, horizontalFacing, stageCount, path);
        var facesAny = definition.Facing == "any";
        var electric = ElectricParser.Parse(definition, horizontalFacing, facesAny, path);
        var openHitboxes = BlockSchemaParser.ParseOpen(definition, horizontalFacing, path);
        var solid = !fluid && (definition.Solid ?? true);
        BlockFieldRules.ValidateStackSolidity(stack.StackSolidAt, solid, path);
        var replaceableByPlacement = BlockFieldRules.ParseReplaceableByPlacement(definition, fluid, solid, path);
        BlockFieldRules.ValidateFarTop(definition, fluid, solid, path);

        var ground = BlockFieldRules.ParseGroundTraits(definition, fluid, path);
        var material = BlockSchemaParser.ParseMaterial(definition.Material, path);
        var emissive = BlockSchemaParser.ParseEmissive(definition.Emissive, path);
        var hardness = BlockFieldRules.ParseHardness(definition, path);
        var (requiresTool, tools) = BlockFieldRules.ParseTools(definition, path);

        var hitboxes = BlockSchemaParser.ParseHitboxes(definition.Hitbox, path);
        var collidesByHitbox = BlockSchemaParser.ResolveCollidesByHitbox(definition, hitboxes, solid, fluid, stack.StackMax, path);
        // A pane's boxes follow its arms (PaneShape); the registered set is the lone post, and
        // a solid pane always collides by that live shape rather than the whole cell
        if (renderer == BlockRenderer.Pane)
        {
            hitboxes = paneProfile!.Boxes(0);
            collidesByHitbox = solid;
        }
        // A pipe's likewise follow its arms (PipeShape); the registered set is the lone core
        if (renderer == BlockRenderer.Pipe)
        {
            hitboxes = PipeShape.Boxes(0);
            collidesByHitbox = solid;
        }
        var bodySurface = BlockFieldRules.ParseBodySurface(definition, renderer, fluid, solid, ground.MovementSpeed,
            collidesByHitbox, stack.StackMax, path);
        var mire = MireParser.Parse(definition, renderer, solid, ground.MovementSpeed, collidesByHitbox, stack.StackMax, path);

        var type = new BlockType
        {
            Name = name,
            DisplayName = definition.Name ?? name,
            Description = definition.Description,
            Lore = definition.Lore,
            InGuide = (definition.Guide ?? true) && definition.Chest is not { Loot: not null } and not { Tiers: not null },
            Id = id,
            Sfx = ResolveSfx(path, definition.Sfx),
            PlaceSfx = ResolveEditSfx(path, "placeSfx", definition.PlaceSfx,
                BlockSounds.PlaceGroupFor(ResolveSfx(path, definition.Sfx, warn: false))),
            BreakSfx = ResolveEditSfx(path, "breakSfx", definition.BreakSfx,
                BlockSounds.BreakGroupFor(ResolveSfx(path, definition.Sfx, warn: false))),
            LandSfx = ResolveEditSfx(path, "landSfx", definition.LandSfx,
                BlockSounds.LandGroupFor(ResolveSfx(path, definition.Sfx, warn: false))),
            InsertSfx = ResolveEditSfx(path, "insertSfx", definition.InsertSfx,
                BlockSounds.InsertGroupFor(ResolveSfx(path, definition.Sfx, warn: false))),
            StepSfx = fluid ? null : ResolveStepSfx(path, definition),
            FootprintVisibility = Math.Clamp(definition.FootprintVisibility ?? FootprintConfig.DefaultVisibility, 0f, 1f),
            FootprintPersistence = Math.Max(definition.FootprintPersistence ?? FootprintConfig.DefaultPersistenceSeconds, 0f),
            Hardness = hardness,
            BladeFactor = BlockFieldRules.ParseBladeFactor(definition, path),
            Hatch = BlockFieldRules.ParseHatch(definition, path),
            WaspNest = BlockFieldRules.ParseWaspNest(definition, path),
            RequiresTool = requiresTool,
            Tools = tools,
            MiningTools = MiningToolRules.For(tools, ResolveSfx(path, definition.Sfx, warn: false)),
            Solid = solid,
            MovementSpeed = ground.MovementSpeed,
            FallSpeed = ground.FallSpeed,
            Friction = ground.Friction,
            PebbleWeight = ground.PebbleWeight,
            FootstepDust = ground.FootstepDust,
            Bounces = definition.Bounce ?? false,
            WindRipples = definition.WindRipples ?? false,
            SoftLanding = bodySurface.SoftLanding,
            Sink = bodySurface.Sink,
            BlocksSight = definition.BlocksSight ?? true,
            Nectar = definition.Nectar ?? false,
            Worms = definition.Worms ?? false,
            Targetable = BlockFieldRules.ParseTargetable(definition, solid, path),
            Contact = BlockFieldRules.ParseContact(definition, path),
            HotGround = BlockFieldRules.ParseHotGround(definition, solid, path),
            CullSelf = definition.CullSelf ?? false,
            // Tree wood is drawn at any thickness down to a 1 px twig, so it never darkens
            // its neighbors, whatever the file says (forced here, where CastsAoById is mirrored)
            CastsAmbientOcclusion = !fluid && (definition.CastsAO ?? solid) && renderer != BlockRenderer.TreeWood,
            Cutout = definition.Cutout ?? false,
            Translucent = definition.Translucent ?? false,
            OneSided = definition.OneSided ?? false,
            Sway = definition.Sway ?? false,
            Material = material,
            Emissive = emissive,
            LightEmission = emission,
            LightColorSlot = lightColorSlot,
            NaturalLight = definition.Light?.Natural ?? false,
            FlamePoints = flamePoints,
            SignFaces = signFaces,
            Renderer = renderer,
            Pane = paneProfile,
            Pipe = pipeKind,
            MultiblockCellBoxes = BlockSchemaParser.ParseMultiblockBoxes(definition.Multiblock, multiblockPlan, path),
            MultiblockFitting = BlockSchemaParser.ParseFitting(definition.Multiblock?.Fitting, "multiblock.fitting", path),
            Kiln = ElectricParser.Furnace(BlockSchemaParser.ParseKiln(definition.Kiln, path, hearthEdge), electric),
            Electric = electric,
            // A multiblock anchor turns about the axis across its opening, which its facing already names
            Power = BlockSchemaParser.ParsePower(definition.Power, axisFromFace || renderer == BlockRenderer.Multiblock, path),
            Bloomery = BlockSchemaParser.ParseBloomery(definition.Bloomery, hearthEdge, path),
            CokeOven = BlockSchemaParser.ParseCokeOven(definition.CokeOven, multiblockPlan, path),
            Pedestal = PedestalParser.Parse(definition.Pedestal, multiblockPlan, path),
            PlacementRefusal = definition.PlacementRefusal,
            WorkStation = BlockSchemaParser.ParseWorkStation(definition.Workstation, renderer, path,
                BlockSounds.PlaceGroupFor(ResolveSfx(path, definition.Sfx, warn: false))),
            Barrel = BarrelParser.Parse(definition.Barrel, renderer, path),
            FilledFormOf = FilledFormOf(definition, path),
            Drying = DryingParser.Parse(definition, renderer, horizontalFacing, path),
            ArcanaWork = ArcanaWorkParser.Parse(definition, renderer, path),
            HandStation = BlockSchemaParser.ParseHandStation(definition.HandStation, renderer, path),
            Upgrades = StationUpgradeParser.Parse(definition, horizontalFacing, path, ResolveModel),
            IsBellows = definition.Bellows ?? false,
            Withers = definition.Withers ?? false,
            MovesInPlace = (definition.MovesInPlace ?? false) || (definition.Bell ?? false),
            IsBell = BlockFieldRules.ParseBell(definition, renderer, horizontalFacing, stageCount, path),
            IsFightSeal = definition.FightSeal ?? false,
            FluidOutlet = definition.FluidOutlet ?? false,
            IsFaucet = definition.Faucet ?? false,
            SpellBuilder = definition.SpellBuilder ?? false,
            Waystone = definition.Waystone ?? false,
            WaystoneName = BlockFieldRules.ParseWaystoneName(definition, path),
            IsStump = definition.Stump ?? false,
            SplitLoot = BlockSchemaParser.ParseSplitLoot(definition, path),
            SplitHits = BlockSchemaParser.ParseSplitHits(definition, path),
            TapHole = TapHoleParser.Parse(definition, renderer, path),
            StandsOnStump = definition.StumpLog != null,
            Chest = BlockSchemaParser.ParseChest(definition.Chest, renderer, path),
            Lantern = definition.Lantern,
            CrucibleStand = definition.CrucibleStand,
            RailBuffer = definition.RailBuffer,
            StackMax = (byte)stack.StackMax,
            TipHardness = tipHardness,
            HandMaxThickness = handMaxThickness,
            WoodLootBands = woodLootBands ?? [new WoodLootBand(0, null, true)],
            ShellLoot = shellLoot,
            HasItem = !fluid && (definition.HasItem ?? true),
            NeedsSupport = support.NeedsSupport,
            BreaksHolder = definition.BreaksHolder ?? false,
            FlowResistant = support.FlowResistant,
            Douses = definition.Douses ?? false,
            WarmRadius = BlockFieldRules.ParseWarmRadius(definition, path),
            WarmsSheltered = definition.Warms?.Sheltered ?? false,
            HeatsWaterReach = BlockFieldRules.ParseHeatsWater(definition, solid, fluid, path),
            CutBySwings = definition.CutBySwings ?? false,
            Climbable = BlockFieldRules.ParseClimbable(definition, solid, fluid, path),
            SupportFullFace = support.FullFace,
            SupportAttached = supportAttached,
            SupportAbove = supportAbove,
            HangsFromItself = BlockFieldRules.ParseHangsFromItself(definition, supportAbove, path),
            HangsOrStands = BlockFieldRules.ParseHangsOrStands(definition, supportAbove, stageCount, path),
            SupportKin = BlockFieldRules.ParseSupportKin(definition, support.NeedsSupport, path),
            RandomTick = BlockFieldRules.ParseRandomTick(definition, supportAbove, path),
            StageCount = stageCount,
            StageNames = StageFieldRules.ParseStageNames(definition, stageCount, path),
            PlacedStage = StageFieldRules.ParsePlacedStage(definition, stageCount, path),
            StageFromLook = StageFieldRules.ParseStageFromLook(definition, stageCount, path),
            Harvest = StageFieldRules.ParseHarvest(definition, stageCount, path),
            StageWork = StageFieldRules.ParseStageWork(definition, stageCount, path),
            StageHitboxes = StageFieldRules.ParseStageHitboxes(definition, stageCount, path),
            HasHorizontalFacing = horizontalFacing,
            FacesAny = facesAny,
            FacingFromLook = facingFromLook,
            FacesViewer = facesViewer,
            AxisFromFace = axisFromFace,
            Openable = openHitboxes != null,
            SideHinged = BlockSchemaParser.ParseSideHinged(definition, path),
            OpenSfx = ResolveOpenSfx(path, definition.Open),
            ReplaceableByPlacement = replaceableByPlacement,
            Falls = falls,
            Fluid = fluid,
            FluidTickDivisor = (byte)flowTuning.TickDivisor,
            FluidRange = (byte)flowTuning.Range,
            FluidInfinite = definition.Flow?.Infinite ?? true,
            FluidSwimSpeed = flowTuning.SwimSpeed,
            Wets = flowTuning.Wets,
            FluidFrays = definition.Flow?.Frays ?? false,
            FluidStill = definition.Flow?.Still ?? false,
            FluidRestores = definition.Flow?.Restores ?? false,
            FluidSounds = ResolveFluidSounds(path, definition.Flow?.Sounds),
            Waves = BlockFieldRules.ParseWaves(definition.Flow?.Waves, path),
            Mire = mire,
            EyeFog = flowTuning.EyeFog ?? mire?.Murk,
            Explosive = ExplosiveParser.ParseBlock(definition, path),
            LootTable = fluid ? LootTable.None : ResolveLoot(name, definition.Loot, path),
            Hitboxes = hitboxes ?? [BlockHitbox.FullCube],
            CollidesByHitbox = collidesByHitbox,
            SwimBreaks = collidesByHitbox && (definition.SwimBreaks ?? false),
            HardensToId = 0,
            HardensTouchingId = 0,
            Burn = BurnRules.Resolve(definition, ResolveSfx(path, definition.Sfx, warn: false), renderer, path),
            Shatters = definition.Shatters ?? false,
            SleeperEntity = string.IsNullOrWhiteSpace(definition.Sleeper) ? null : definition.Sleeper.Trim(),
            Unbreakable = definition.Unbreakable ?? false,
            SiteLocked = definition.SiteLocked ?? false,
            SitePlaceable = definition.SitePlaceable ?? false,
            CoversSky = definition.CoversSky ?? false
        };
        // A facing block's selection boxes turn with it, exactly like its model will in BakeModels
        if (horizontalFacing)
            type.RotatedHitboxes = axisFromFace
                ? HorizontalFacing.WithUpright(HorizontalFacing.RotateBoxes(type.Hitboxes))
                : HorizontalFacing.RotateBoxes(type.Hitboxes);
        if (facesAny) type.RotatedHitboxes = FaceMount.TurnBoxes(type.Hitboxes);
        // ...and an openable block's open boxes follow the closed ones (DoorState.OpenBit)
        if (openHitboxes != null)
        {
            type.RotatedHitboxes = [.. type.RotatedHitboxes!, .. HorizontalFacing.RotateBoxes(openHitboxes)];
            // ...and a side-hinged block's mirrored sets follow those (DoorState.HingeRightBit)
            if (type.SideHinged)
                type.RotatedHitboxes =
                [
                    .. type.RotatedHitboxes,
                    .. HorizontalFacing.RotateBoxes(HorizontalFacing.MirrorBoxes(type.Hitboxes)),
                    .. HorizontalFacing.RotateBoxes(HorizontalFacing.MirrorBoxes(openHitboxes)),
                ];
            ContentRegistry.OpenModels[id] = ResolveModel(definition.Open!.Model, path);
        }
        return type;
    }

    /// <summary>Writes the flat per-id tables hot paths read instead of <see cref="BlockType.ById"/>.</summary>
    private static void RegisterTables(BlockType type, int stackSolidAt)
    {
        var id = type.Id;
        BlockType.ById[id] = type;
        BlockType.Emission[id] = type.LightEmission;
        BlockType.LightSlot[id] = type.LightColorSlot;
        BlockType.ManMadeEmission[id] = type.NaturalLight ? (byte)0 : type.LightEmission;
        BlockType.SolidById[id] = type.Solid;
        BlockType.CollidesByHitboxById[id] = type.CollidesByHitbox;
        BlockType.OpenableById[id] = type.Openable;
        BlockType.StackSolidStateById[id] = (byte)stackSolidAt;
        BlockType.MovementSpeedById[id] = type.MovementSpeed;
        BlockType.FallSpeedById[id] = type.FallSpeed;
        BlockType.ClimbableById[id] = type.Climbable;
        BlockType.FrictionById[id] = type.Friction;
        BlockType.PebbleWeightById[id] = type.PebbleWeight;
        BlockType.FootstepDustById[id] = type.FootstepDust;
        BlockType.BounceById[id] = type.Bounces;
        BlockType.SoftLandingById[id] = type.SoftLanding;
        BlockType.SinkById[id] = type.Sink;
        BlockType.MireById[id] = type.Mire;
        BlockType.BlocksSightById[id] = type.BlocksSight;
        BlockType.UntargetableById[id] = !type.Targetable;
        BlockType.ContactById[id] = type.Contact;
        BlockType.HotGroundById[id] = type.HotGround;
        BlockType.CastsAoById[id] = type.CastsAmbientOcclusion;
        BlockType.TreeWoodById[id] = type.Renderer == BlockRenderer.TreeWood;
        BlockType.PaneById[id] = type.Renderer == BlockRenderer.Pane;
        BlockType.PaneProfileById[id] = type.Pane;
        BlockType.PipeKindById[id] = type.Pipe;
        BlockType.FluidById[id] = type.Fluid;
        BlockType.FluidTickDivisorById[id] = type.FluidTickDivisor;
        BlockType.FluidRangeById[id] = type.FluidRange;
        BlockType.FluidInfiniteById[id] = type.FluidInfinite;
        BlockType.SwimSpeedById[id] = type.FluidSwimSpeed;
        BlockType.WetsById[id] = type.Wets;
        BlockType.StillFluidById[id] = type.FluidStill;
        BlockType.FrayingFluidById[id] = type.FluidFrays;
        BlockType.RestoresById[id] = type.FluidRestores;
        BlockType.HardensToById[id] = type.HardensToId;
        BlockType.HardensTouchingById[id] = type.HardensTouchingId;
        BlockType.BurnById[id] = type.Burn;
        BlockType.ShattersById[id] = type.Shatters;
        BlockType.UnbreakableById[id] = type.Unbreakable;
        BlockType.SiteLockedById[id] = type.SiteLocked;
        BlockType.CoversSkyById[id] = type.CoversSky;
        BlockType.FreezesToById[id] = type.FreezesToId;
        BlockType.MeltsToById[id] = type.MeltsToId;
        BlockType.HeatsWaterById[id] = type.HeatsWaterReach;
        BlockType.MaxHeatsWaterReach = Math.Max(BlockType.MaxHeatsWaterReach, type.HeatsWaterReach);
        BlockType.FallsById[id] = type.Falls;
        // Fragile blocks are washed away by a flow instead of stopping it; a flow-resistant
        // one (a cave formation) is rock and stays standing
        BlockType.ReplaceableById[id] = type.NeedsSupport && !type.FlowResistant;
        // A flagged block is taken over in place by a placement aimed at it
        BlockType.ReplaceableByPlacementById[id] = type.ReplaceableByPlacement;
    }

    private static LootTable? ResolveLoot(string blockName, string? loot, string path)
    {
        return loot switch
        {
            // Omitted: the table sharing this block's name, or "drop yourself" when there is none
            null => ContentRegistry.LootTables.GetValueOrDefault(blockName),
            "none" => LootTable.None,
            _ => ContentRegistry.LootTables.TryGetValue(loot, out var table)
                ? table
                : throw new InvalidOperationException(
                    $"Block '{path}' names loot table '{loot}', which does not exist.")
        };
    }

    // A block's sfx is non-fatal: an unknown group is a warning and the default, not a crash,
    // so a block still plays *something* while the audio asset is being authored.
    internal static string ResolveSfx(string path, string? name, bool warn = true)
    {
        if (string.IsNullOrWhiteSpace(name)) return SfxLibrary.DefaultGroup;
        if (ContentRegistry.SfxGroups.ContainsKey(name)) return name;

        if (warn)
            Log.Warn($"Block '{path}' names sfx group '{name}', which has no .wav files under assets/sfx; using '{SfxLibrary.DefaultGroup}'.");
        return SfxLibrary.DefaultGroup;
    }

    // A block's own place, break, land or insert group (its placeSfx/breakSfx/landSfx/insertSfx) or its work station's
    // finish: unset is the material's default, unknown a warning and that default
    internal static string ResolveEditSfx(string path, string field, string? name, string fallback)
    {
        if (string.IsNullOrWhiteSpace(name)) return fallback;
        if (ContentRegistry.SfxGroups.ContainsKey(name)) return name;

        Log.Warn($"Block '{path}' names {field} group '{name}', which has no .wav files under assets/sfx; using '{fallback}'.");
        return fallback;
    }

    // What a flipping block's lid sounds like: unset or unknown is silence
    private static string? ResolveOpenSfx(string path, BlockDefinition.OpenDefinition? open)
    {
        if (open?.Sfx is not { } name) return null;
        if (open.Hinge != null)
            throw new InvalidOperationException($"Block '{path}' has an open.sfx and an open.hinge; a door has the doors' own sounds.");
        if (ContentRegistry.SfxGroups.ContainsKey(name)) return name;
        Log.Warn($"Block '{path}' names open.sfx group '{name}', which has no .wav files under assets/sfx; it stays silent.");
        return null;
    }

    // The barrel a block is the filled form of, 0 for any other block; whether that is one is checked once all are loaded
    private static ushort FilledFormOf(BlockDefinition definition, string path)
    {
        if (definition.FilledFormOf == null) return 0;
        return definition.Barrel == null && ContentFiles.TryResolve(definition.FilledFormOf, out var barrel)
            ? barrel
            : throw new InvalidOperationException($"Block '{path}' is filledFormOf '{definition.FilledFormOf}'; expected another block, and no barrel itself.");
    }

    // The authored step sound, else its material's; silent for a hit group no step belongs to
    private static string? ResolveStepSfx(string path, BlockDefinition definition) =>
        ResolveOptionalSfx(path, "stepSfx", definition.StepSfx)
        ?? (BlockSounds.StepGroupFor(ResolveSfx(path, definition.Sfx, warn: false)) is { } step
            && ContentRegistry.SfxGroups.ContainsKey(step) ? step : null);

    /// <summary>A sound group a block may name or leave out: unset or unknown is null, the latter with a warning.</summary>
    internal static string? ResolveOptionalSfx(string path, string field, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (ContentRegistry.SfxGroups.ContainsKey(name)) return name;

        Log.Warn($"Block '{path}' names {field} group '{name}', which has no .wav files under assets/sfx; it is ignored.");
        return null;
    }

    private static FluidSounds? ResolveFluidSounds(string path, BlockDefinition.FluidSoundsDefinition? sounds) => sounds == null
        ? null
        : new FluidSounds(ResolveOptionalSfx(path, "flow.sounds.scoop", sounds.Scoop),
            ResolveOptionalSfx(path, "flow.sounds.enter", sounds.Enter), ResolveOptionalSfx(path, "flow.sounds.exit", sounds.Exit));

    private static BlockModel ResolveModel(JsonElement model, string path)
    {
        try
        {
            switch (model.ValueKind)
            {
                case JsonValueKind.String:
                    return ContentRegistry.ModelFiles!.Resolve(model.GetString()!);
                case JsonValueKind.Object:
                    var inline = model.Deserialize<ModelDefinition>(ContentFiles.JsonOptions)
                                 ?? throw new InvalidOperationException("the inline model is empty");
                    return ContentRegistry.ModelFiles!.ResolveInline(inline, path);
                default:
                    throw new InvalidOperationException("'model' must be a model name or an inline model object");
            }
        }
        catch (Exception e)
        {
            throw new InvalidOperationException($"Block '{path}': {e.Message}", e);
        }
    }
}
