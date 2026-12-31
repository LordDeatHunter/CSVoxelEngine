using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VoxelEngine.Audio;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Content.Loot;
using VoxelEngine.Content.Look;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Quests;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Spells;
using VoxelEngine.Content.Stations;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Content.Structures;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Entities;
using VoxelEngine.Graphics;
using VoxelEngine.Items;
using VoxelEngine.Particles.Sprites;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Content;

/// <summary>
/// Loads every block, item, loot table, tag and model from <c>assets/data</c> and
/// <c>assets/models</c>, hands out ids and fills the static tables on
/// <see cref="BlockType"/> and <see cref="ItemRegistry"/>.
///
/// Two phases, both on one thread at startup (the game's own content thread, <see cref="Startup.StartupContent"/>) and
/// both before the <see cref="World"/> (and therefore any worker thread that reads the tables) exists:
/// <list type="number">
/// <item><see cref="Load"/> parses everything and assigns ids. No GL, no atlas.</item>
/// <item><see cref="BakeModels"/> runs after <see cref="TextureAtlas.Prepare"/> and turns the
/// parsed models into atlas-ready quads, which is also when the defaults that depend on a
/// model being a full cube (occlusion, light passing) are settled.</item>
/// </list>
/// Code that has to name one specific piece of content asks for it by file name afterwards
/// through <see cref="RequireBlock"/> / <see cref="RequireItem"/>, which throw rather than
/// return a wrong id.
///
/// Every failure names the file it came from: content errors are authoring mistakes, and a
/// startup crash pointing at the offending JSON beats a block that silently renders wrong.
/// </summary>
public static class ContentRegistry
{
    internal static readonly Dictionary<string, ushort> BlockIds = new(StringComparer.Ordinal);
    internal static readonly Dictionary<string, ushort> ItemIds = new(StringComparer.Ordinal);
    internal static readonly Dictionary<string, LootTable> LootTables = new(StringComparer.Ordinal);
    internal static readonly Dictionary<string, HashSet<ushort>> Tags = new(StringComparer.Ordinal);
    internal static readonly Dictionary<ushort, BlockModel> BlockModels = new();

    // The open model of every openable block (its "open" object), flattened at load and baked
    // beside the closed model in BakeModels
    internal static readonly Dictionary<ushort, BlockModel> OpenModels = new();

    // The stage models of every staged block (its "stages" array, a crop's growth), flattened at load and baked in
    // BakeModels into BlockType.StageModels
    internal static readonly Dictionary<ushort, BlockModel[]> StageModels = new();

    // Items that declare a "model": flattened at load like a block's, baked in BakeModels so a
    // station can draw the item as real geometry (the crucible standing in a kiln's hearth).
    internal static readonly Dictionary<ushort, BlockModel> ItemModels = new();
    internal static readonly Dictionary<ushort, BlockDefinition> BlockDefinitions = new();

    /// <summary>The loaded block families by file name (<see cref="BlockFamilyExpander"/>).</summary>
    public static readonly Dictionary<string, BlockFamily> BlockFamilies = new(StringComparer.Ordinal);
    internal static readonly List<CraftingRecipe> Recipes = [];

    /// <summary>What only an assembler makes (<c>recipes/assemble</c>, the crafting schema): no bench and no hand works
    /// these (insulated wire).</summary>
    internal static readonly List<CraftingRecipe> AssemblyRecipes = [];
    internal static readonly List<CookRecipe> CookRecipes = [];

    /// <summary>Kiln bake recipes, baked in a lit kiln's bake chamber: <c>recipes/bake</c> (the campfire's schema), then
    /// every campfire recipe those leave out (<see cref="RecipeLoader.BakeWhatCampfiresCook"/>).</summary>
    internal static readonly List<CookRecipe> BakeRecipes = [];
    internal static readonly List<CrushRecipe> CrushRecipes = [];

    /// <summary>Water quench recipes (<c>recipes/quench</c>): the quern's schema, a hot forged part turned into the
    /// finished one by right-clicking water with it.</summary>
    internal static readonly List<CrushRecipe> QuenchRecipes = [];

    /// <summary>Sawmill recipes (<c>recipes/saw</c>): the quern's schema, a log sawn into planks and sawdust by a powered
    /// sawmill.</summary>
    internal static readonly List<CrushRecipe> SawRecipes = [];

    /// <summary>The ore washer's recipes (<c>recipes/wash</c>, the quern's schema with byproducts): crushed ore into washed
    /// ore and a trace's flecks.</summary>
    internal static readonly List<CrushRecipe> WashRecipes = [];

    /// <summary>The spring coiler's recipes (<c>recipes/coil</c>, the quern's schema with an input count): wire into
    /// springs, which nothing else makes.</summary>
    internal static readonly List<CrushRecipe> CoilRecipes = [];

    /// <summary>The cutter's own recipes (<c>recipes/cutter</c>, the quern's schema with an input count): plates into more
    /// wire than a hand's wirecutter gets, glass into panes, paper and bandages.</summary>
    internal static readonly List<CrushRecipe> CutterRecipes = [];

    /// <summary>The spinning wheel's recipes (<c>recipes/spin</c>, the quern's schema with an input count and turns).</summary>
    internal static readonly List<CrushRecipe> SpinRecipes = [];

    /// <summary>The loom's recipes (<c>recipes/weave</c>, the spinning wheel's schema).</summary>
    internal static readonly List<CrushRecipe> WeaveRecipes = [];

    /// <summary>Every one-input recipe only a machine works, beside the crushing it shares with the quern.</summary>
    internal static IEnumerable<CrushRecipe> MachineOnlyRecipes =>
        SawRecipes.Concat(WashRecipes).Concat(CoilRecipes).Concat(CutterRecipes);

    /// <summary>The coke oven's recipes (<c>recipes/dry_burn</c>), one an input.</summary>
    internal static readonly List<DryBurnRecipe> DryBurnRecipesList = [];

    /// <summary>The barrel's recipes (<c>recipes/barrel</c>), one an input.</summary>
    internal static readonly List<BarrelRecipe> BarrelRecipesList = [];
    internal static readonly List<MoltenMaterial> MoltenMaterialsList = [];
    internal static readonly List<MeltRecipe> MeltRecipes = [];
    internal static readonly List<CastRecipe> CastRecipes = [];
    internal static readonly List<AlloyRecipe> AlloyRecipesList = [];
    internal static readonly List<WorkRecipe> WorkRecipesList = [];

    /// <summary>The recipe folders whose stations keep their input as a pool (<see cref="Stations.WorkStationProfile.Pool"/>).</summary>
    internal static readonly HashSet<string> PoolStations = new(StringComparer.Ordinal);

    // Blocks declaring a "biomeTint", validated at load (so a bad face names its file before any
    // GL) and resolved to atlas tiles in BakeModels, the first point the tiles exist.
    internal static readonly List<(ushort Id, BiomeTintPalette Palette, BlockDefinition.BiomeTintFaceDefinition?[] Faces, string Path)>
        BiomeTintPending = [];

    // Blocks declaring a "modelTint": a sub-cell model block whose own quads are climate-tinted,
    // validated and resolved in BakeModels beside the cube-face biomeTint list.
    internal static readonly List<(ushort Id, string? Palette, string Path)> ModelTintPending = [];

    internal static string AssetsRoot = "assets";
    internal static ModelLoader? ModelFiles;

    // Every sfx group discovered under assets/sfx at load, used to validate block "sfx" names.
    internal static IReadOnlyDictionary<string, IReadOnlyList<string>> SfxGroups =
        new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>The music tracks by name (<see cref="MusicLibrary"/>), which an entity's <c>music</c> names.</summary>
    internal static IReadOnlyDictionary<string, MusicTrack> MusicTracks = new Dictionary<string, MusicTrack>();

    /// <summary>
    /// Parses <c>data/items</c>, <c>data/blocks</c>, <c>data/loot</c> and every model they
    /// reference, assigns ids (air = 0, then blocks by name, then items by name) and publishes
    /// the runtime tables, plus the <c>data/effects</c> status effects and the <c>data/spell</c> parts, which take no block or item ids. Models are flattened here but not baked — that needs the atlas.
    /// </summary>
    public static void Load(string assetsRoot)
    {
        AssetsRoot = assetsRoot;
        Reset();
        VesselLinkResolver.Clear();

        ModelFiles = new ModelLoader(Path.Combine(assetsRoot, "models"), ContentFiles.JsonOptions);
        SfxGroups = SfxLibrary.Scan(Path.Combine(assetsRoot, "sfx"));
        MusicTracks = MusicLibrary.Scan(Path.Combine(assetsRoot, "sfx"));

        var blockFiles = ContentFiles.JsonFilesUnder(Path.Combine(assetsRoot, "data", "blocks"));
        var itemFiles = ContentFiles.JsonFilesUnder(Path.Combine(assetsRoot, "data", "items"));
        // The blocks the families make for each of their rocks take ids like any file
        var families = BlockFamilyExpander.Expand(Path.Combine(assetsRoot, "data", "block_families"), blockFiles);
        // ...as do the flooded twins of the blocks a fluid stands in
        List<BlockFamilyExpander.Made> made = [.. families.Blocks, .. FloodedTwinExpander.Expand(blockFiles)];

        // 0 is air, so blocks and items share the remaining ids; the per-id tables are sized to
        // exactly this many before any loader writes one. ushort.MaxValue is never assigned: it is the
        // wire's "the server has no such id" (WireIds.NotOnServer)
        var heated = HotMetals.NamesIn(Path.Combine(assetsRoot, "data"), itemFiles.Select(file => file.Name));
        var total = 1 + blockFiles.Count + made.Count + itemFiles.Count + heated.Count;
        if (total > ushort.MaxValue)
            throw new InvalidOperationException(
                $"{blockFiles.Count + made.Count} blocks + {itemFiles.Count + heated.Count} items exceed the {ushort.MaxValue - 1} ids a block or item id can hold.");
        BlockTables.Allocate(total);

        var nextId = 1;
        foreach (var (name, path) in blockFiles)
        {
            if (name == "air")
                throw new InvalidOperationException($"'{path}' may not be named 'air': id 0 is reserved for empty cells.");
            BlockIds[name] = (ushort)nextId++;
        }
        foreach (var block in made)
            BlockIds[block.Name] = (ushort)nextId++;

        foreach (var (name, _) in itemFiles)
            ItemIds[name] = (ushort)nextId++;
        // Hot metal comes last: its forms are made from the items above
        foreach (var name in heated)
            HotMetals.Register(name, (ushort)nextId++);

        // The items and the status effects name them
        SpriteParticleRegistry.Load(assetsRoot);
        ItemLoader.LoadItems(itemFiles);
        LootTableCompiler.LoadLootTables(Path.Combine(assetsRoot, "data", "loot"));
        BlockFamilyExpander.ResolveLoot(families);
        BlockLoader.LoadBlocks(blockFiles, made);
        BlockFamilyExpander.Publish(families);
        BarrelParser.LinkFilledForms();
        PublishBlockItems();
        TagLoader.LoadTags(Path.Combine(assetsRoot, "data", "tags"));
        StageFieldRules.ValidateStageWork();
        RecipeLoader.LoadRecipes(Path.Combine(assetsRoot, "data", "recipes"), Recipes);
        RecipeLoader.LoadRecipes(Path.Combine(assetsRoot, "data", "recipes", "assemble"), AssemblyRecipes);
        RecipeLoader.ValidateSites(Recipes);
        foreach (var recipe in Recipes)
            if (recipe.NeedsStation) StationIds.Add(recipe.StationId);
        RecipeLoader.LoadCookRecipes(Path.Combine(assetsRoot, "data", "recipes", "cook"), CookRecipes, "Cook");
        RecipeLoader.LoadCookRecipes(Path.Combine(assetsRoot, "data", "recipes", "bake"), BakeRecipes, "Bake");
        RecipeLoader.BakeWhatCampfiresCook();
        RecipeLoader.LoadCrushRecipes(Path.Combine(assetsRoot, "data", "recipes", "crush"), CrushRecipes, "Crush");
        RecipeLoader.LoadCrushRecipes(Path.Combine(assetsRoot, "data", "recipes", "quench"), QuenchRecipes, "Quench");
        RecipeLoader.LoadCrushRecipes(Path.Combine(assetsRoot, "data", "recipes", "saw"), SawRecipes, "Saw");
        RecipeLoader.LoadCrushRecipes(Path.Combine(assetsRoot, "data", "recipes", "wash"), WashRecipes, "Wash");
        RecipeLoader.LoadCrushRecipes(Path.Combine(assetsRoot, "data", "recipes", "coil"), CoilRecipes, "Coil");
        RecipeLoader.LoadCrushRecipes(Path.Combine(assetsRoot, "data", "recipes", "cutter"), CutterRecipes, "Cutter");
        RecipeLoader.LoadCrushRecipes(Path.Combine(assetsRoot, "data", "recipes", "spin"), SpinRecipes, "Spin");
        RecipeLoader.LoadCrushRecipes(Path.Combine(assetsRoot, "data", "recipes", "weave"), WeaveRecipes, "Weave");
        DryBurnLoader.Load(Path.Combine(assetsRoot, "data", "recipes", "dry_burn"));
        DryingLoader.Load(Path.Combine(assetsRoot, "data", "recipes", "dry"));
        RecipeLoader.LoadMoltenMaterials(Path.Combine(assetsRoot, "data", "molten"));
        RecipeLoader.LoadMeltRecipes(Path.Combine(assetsRoot, "data", "recipes", "melt"));
        RecipeLoader.LoadCastRecipes(Path.Combine(assetsRoot, "data", "recipes", "cast"));
        RecipeLoader.LoadAlloyRecipes(Path.Combine(assetsRoot, "data", "recipes", "alloy"));
        VesselLinkResolver.Resolve();
        DryBurnLoader.ResolveLiquids();
        BarrelRecipeLoader.Load(Path.Combine(assetsRoot, "data", "recipes", "barrel"));
        RecipeLoader.LoadWorkRecipes(Path.Combine(assetsRoot, "data", "recipes"));
        MeltSalvage.AddRecipes();
        EntityLoader.LoadEntities(assetsRoot);
        ChestModel.Load(assetsRoot);
        RailModels.Load(assetsRoot);
        StatueModel.Load(assetsRoot);
        Fossils.FossilRegistry.Load(assetsRoot);
        LookLoader.Load(assetsRoot);
        ScarLoader.Load(assetsRoot);
        TreeSpeciesLoader.LoadTreeSpecies(Path.Combine(assetsRoot, "data", "trees"));
        StatusEffectLoader.LoadEffects(Path.Combine(assetsRoot, "data", "effects"));
        SpellPartLoader.LoadSpellParts(Path.Combine(assetsRoot, "data", "spell"));
        ArcanaLoader.Load(Path.Combine(assetsRoot, "data", "arcana"));
        ArcanaSourceLoader.Load(Path.Combine(assetsRoot, "data", "arcana"), ArcanaRegistry.Catalog);
        StaffArcanaParser.ValidateFavorites();
        ItemLoader.ValidateItemUses(itemFiles);
        ItemLoader.ValidateGear();
        EntityLoader.ValidateImmunities();
        EntityLoader.ValidateHatches();
        BlockFieldRules.ValidateContactEffects();
        GearSetLoader.LoadSets(Path.Combine(assetsRoot, "data", "sets"));
        StructureLoader.LoadStructures(Path.Combine(assetsRoot, "data", "structures"));
        DungeonLoader.LoadDungeons(Path.Combine(assetsRoot, "data", "dungeons"));
        QuestLoader.LoadQuests(Path.Combine(assetsRoot, "data", "quests"));
        ChampionLootTiers.Load(Path.Combine(assetsRoot, "data", "loot", "champion", "tiers.json"));
        Railway.TrackLimitsLoader.Load(Path.Combine(assetsRoot, "data", "railway", "track.json"));
    }

    /// <summary>
    /// Wraps every placeable block in a <see cref="BlockItem"/> and registers those alongside
    /// the pure items, so drops, recipes and the hotbar resolve blocks and items through one
    /// <see cref="ItemRegistry"/>. Runs after <see cref="BlockLoader.LoadBlocks"/>, which is when the
    /// HasItem/fluid flags first exist; the mirror is <see cref="Inventory.CategoryOf"/>.
    /// </summary>
    private static void PublishBlockItems()
    {
        var blocks = BlockType.Types.Values
            .Where(type => type is { HasItem: true, Fluid: false })
            .Select(type => new BlockItem(type))
            .ToList();

        ItemRegistry.PublishBlockItems(blocks);
    }

    /// <summary>
    /// Bakes every block's model against the stitched atlas and settles the defaults that
    /// depend on the result. Call once, right after <see cref="TextureAtlas.Build"/>.
    /// </summary>
    public static void BakeModels()
    {
        foreach (var (id, model) in BlockModels)
        {
            var type = BlockType.ById[id]!;
            var definition = BlockDefinitions[id];

            BakedModel baked;
            try
            {
                baked = ModelBaker.Bake(model);
            }
            catch (Exception e) when (e is not InvalidOperationException)
            {
                throw new InvalidOperationException(
                    $"Failed to bake the model of block '{type.Name}' ('{model.Source}'): {e.Message}", e);
            }

            type.BakedModel = baked;
            type.FaceTiles = baked.FaceTiles;
            type.Top = baked.FaceTiles[4];
            type.Bottom = baked.FaceTiles[5];
            type.Side = baked.FaceTiles[0];
            type.FarTop = definition.FarTop is { } farTop ? TextureAtlas.TileOf(farTop) : null;

            // A cutout block must never hide a neighbor's face, whatever the author wrote:
            // a face culled behind one shows through the texture's holes as an X-ray.
            // A translucent block must never hide a neighbor's face either, or the
            // neighbor shows a hole through the glass.
            type.OccludesNeighbors = !type.Cutout && !type.Translucent && (definition.Occludes ?? baked.IsFullCube);
            type.PassesLight = definition.Light?.Passes ?? !baked.IsFullCube;

            // A fluid's model is a full cube (it only supplies the tile), but its surface sits
            // below the cell top and it must never hide a neighbor or shade its own cell dark
            if (type.Fluid)
            {
                type.OccludesNeighbors = false;
                type.PassesLight = true;
            }

            switch (type.Renderer)
            {
                // A multiblock cell's model says nothing about the cell it sits in: the anchor holds
                // the whole structure (so its bake is never a full cube of its own cell) and a
                // part draws nothing at all. A structure that fills its cube covers its neighbors,
                // so it occludes by default (a shaped one writes occludes: false, since a neighbor's
                // face shows past it); and its quads carry no cullface, so they
                // are lit from the anchor's own cell, which means light has to reach that cell.
                // Explicit JSON still wins, and the cutout/translucent guard above is kept.
                // Tree wood is a full cube at full thickness and a thin node and tubes below it, and
                // the per-id mirrors cannot see the state byte: it never hides a neighbor (the mesher
                // culls same-block full-thickness faces itself) and always lets light through
                case BlockRenderer.TreeWood:
                    type.OccludesNeighbors = false;
                    type.PassesLight = true;
                    break;
                case BlockRenderer.Multiblock or BlockRenderer.MultiblockPart:
                    type.OccludesNeighbors = !type.Cutout && !type.Translucent && (definition.Occludes ?? true);
                    type.PassesLight = definition.Light?.Passes ?? true;
                    break;
            }

            if (type.Renderer == BlockRenderer.Multiblock)
            {
                ModelBakeSteps.ValidateMultiblockBake(type, baked);
                var pattern = type.Multiblock!;
                type.RotatedModels = [.. Enumerable.Range(0, 4)
                    .Select(facing => MultiblockShape.Rotate(baked, facing, pattern.Size, pattern.AnchorAt(facing)))];
                if (pattern.IsLong) type.MultiblockCellModels = MultiblockSlices.Cut(baked, pattern);
            }

            // A swaying sub-cell model is a plant standing on the ground, not a canopy cube hung
            // between its neighbors: its sway grows from its own base to its own top.
            if (type.Sway && type.Renderer == BlockRenderer.Model && !baked.IsFullCube && baked.Quads.Length > 0)
            {
                var minY = float.MaxValue;
                var maxY = float.MinValue;
                foreach (var quad in baked.Quads)
                foreach (var position in quad.Positions)
                {
                    minY = MathF.Min(minY, position.Y);
                    maxY = MathF.Max(maxY, position.Y);
                }

                type.SwaysFromRoot = true;
                type.SwayBaseY = minY;
                type.SwayTopY = maxY;
            }

            // A placed log lies on its side along the look: its two lying shapes, picked by the state byte
            // (WoodState.LyingAxis) where the mesher would draw the upright cube
            if (type.AxisFromFace && type.Renderer == BlockRenderer.TreeWood)
                type.LyingModels = ModelBakeSteps.BakeLyingModels(type, baked);

            // A facing block (a wall torch) is authored facing north and turned about its own cell
            // to the other three; the mesher picks the model by the state byte's low two bits
            if (type.HasHorizontalFacing)
            {
                ModelBakeSteps.ValidateFacingBake(type, baked);
                type.RotatedModels =
                [
                    baked,
                    HorizontalFacing.RotateModel(baked, 1, 1f),
                    HorizontalFacing.RotateModel(baked, 2, 1f),
                    HorizontalFacing.RotateModel(baked, 3, 1f),
                ];
                // A log authored along Z also stands upright: shapes 4-7 (the state byte's bit 2)
                if (type.AxisFromFace)
                    type.RotatedModels = HorizontalFacing.WithUpright(type.RotatedModels);

                // An openable block's open model follows its four closed ones, indexed by the
                // state byte's open bit beside the facing (DoorState.OpenBit)
                if (type.Openable)
                {
                    var open = ModelBakeSteps.BakeExtraModel(type, OpenModels[id], "open");
                    ModelBakeSteps.ValidateFacingBake(type, open);
                    type.RotatedModels = [.. type.RotatedModels, .. HorizontalFacing.RotateModels(open)];
                    // A side-hinged block's mirrored closed and open models follow those, picked by
                    // the hinge bit (DoorState.HingeRightBit)
                    if (type.SideHinged)
                        type.RotatedModels =
                        [
                            .. type.RotatedModels,
                            .. HorizontalFacing.RotateModels(HorizontalFacing.MirrorModel(baked)),
                            .. HorizontalFacing.RotateModels(HorizontalFacing.MirrorModel(open)),
                        ];
                }
            }

            // A block mounted on any face is authored standing on a floor
            if (type.FacesAny)
            {
                ModelBakeSteps.ValidateFacingBake(type, baked);
                type.RotatedModels = FaceMount.TurnModels(baked);
            }

            // A station's upgrades (a saw on a workbench) show in the shapes after its four facings, picked by the
            // upgrade bits beside the facing (StationUpgrade.StateBit)
            if (type.HasHorizontalFacing)
                StationUpgradeModels.Bake(type);

            // A staged block (a crop, farmland) draws the model of the stage its state byte names
            if (StageModels.TryGetValue(id, out var stages))
                type.StageModels = Array.ConvertAll(stages, stage => ModelBakeSteps.BakeExtraModel(type, stage, "stage"));

            BlockType.OccludesById[id] = type.OccludesNeighbors;
            BlockType.FullCubeById[id] = type.Solid && type.Renderer == BlockRenderer.Model && !type.Fluid && baked.IsFullCube;
            BlockType.PassesLightById[id] = type.PassesLight;
            // A bellows leaves the chunk mesh while it is pressed down (BellowsSquash), which only the per-quad
            // path can do per cell, so it never joins the greedy pass; nor does a garden gate's cell, which does the
            // same while it withers, nor anything else that moves in its place, nor a fight's slab, which does while it
            // slides, nor a staged block, whose look changes with the state byte the greedy pass never reads
            BlockType.GreedyById[id] = type.Renderer == BlockRenderer.Model && !type.Fluid && !type.IsBellows
                                       && !type.Withers
                                       && !type.MovesInPlace
                                       && !type.IsFightSeal
                                       && type.StageModels == null
                                       && ModelBakeSteps.BakesGreedy(baked);
            BlockType.TraitsById[id] = BlockTables.TraitsOf(id);
        }

        BlockType.FightSealIds =
            [.. BlockType.ById.OfType<BlockType>().Where(static type => type.IsFightSeal).Select(static type => type.Id)];

        // Needs every block's greedy flag and face tiles, settled just above.
        ModelBakeSteps.ResolveBiomeTints();
        ModelBakeSteps.ResolveModelTints();
        ModelBakeSteps.ResolveFringes();
        ModelBakeSteps.ResolveSkirts();
        ModelBakeSteps.ResolveSpreads();
        ModelBakeSteps.ResolveClusters();
        ModelBakeSteps.ResolveSplitFaces();
        ModelBakeSteps.ResolveTapHoleTiles();
        ModelBakeSteps.ResolveSolidCasterFaces();
        ModelBakeSteps.ChainStackedSway();

        // An item that declares a model bakes exactly like a block's, minus every cell-shaped
        // conclusion (occlusion, light, greedy): it is drawn as an entity mesh, never as a cell.
        foreach (var (id, model) in ItemModels)
        {
            var item = ItemRegistry.TryGet(id)
                ?? throw new InvalidOperationException(
                    $"Item id {id} declares model '{model.Source}' but no item with that id is registered.");
            try
            {
                item.BakedModel = ModelBaker.Bake(model);
            }
            catch (Exception e) when (e is not InvalidOperationException)
            {
                throw new InvalidOperationException(
                    $"Failed to bake the model of item '{item.Name}' ('{model.Source}'): {e.Message}", e);
            }
        }

        ModelBakeSteps.BakeRecipeModels();

        // A molten pool is drawn as one tinted atlas tile, so its slice resolves with the blocks'.
        foreach (var material in MoltenMaterialsList)
        {
            try
            {
                material.Tile = TextureAtlas.TileOf(material.TextureName);
            }
            catch (KeyNotFoundException e)
            {
                throw new InvalidOperationException(
                    $"Molten material 'data/molten/{material.Name}.json' names texture '{material.TextureName}', which is not an atlas tile.", e);
            }
        }

        // Only now do the blocks know their FaceTiles, which is what the material table is keyed by.
        TileMaterials.Build(TextureAtlas.LayerCount, BlockType.Types.Values);

        ModelBakeSteps.SelfCheckBuiltInParents();
    }

    /// <summary>
    /// Id of a block or item by name. A bare name resolves against blocks first, then
    /// items; a <c>block/</c> or <c>item/</c> prefix pins it to one of the two.
    /// </summary>
    public static ushort Require(string name)
    {
        if (ContentFiles.TryResolve(name, out var id)) return id;
        throw new InvalidOperationException($"No block or item named '{name}' is registered.");
    }

    /// <summary>
    /// The block registered under <paramref name="name"/> (its JSON file name), for the few
    /// features that have to name one specific block. Blocks only, so an item sharing the name
    /// can never be picked up by mistake.
    /// </summary>
    public static BlockType RequireBlock(string name)
    {
        if (BlockIds.TryGetValue(name, out var id)) return BlockType.ById[id]!;
        throw new InvalidOperationException($"No block named '{name}' is registered.");
    }

    /// <summary>
    /// The id of the block registered under <paramref name="name"/> (its JSON file name), or
    /// false when no block has that name. Blocks only, like <see cref="RequireBlock"/>; the chunk
    /// save loader uses it to map a saved palette name back to this run's id, so a renamed or
    /// removed block degrades to air instead of failing the load. Read-only after
    /// <see cref="Load"/>, so worker threads may call it.
    /// </summary>
    public static bool TryResolveBlock(string name, out ushort id) => BlockIds.TryGetValue(name, out id);

    /// <summary>
    /// The id of the pure item registered under <paramref name="name"/> (its JSON file name), or
    /// false when no item has that name. Items only, the counterpart of
    /// <see cref="TryResolveBlock"/>; the player and entity save loaders use it (through
    /// <see cref="SaveNames"/>) to map a saved item name back to this run's id, so a removed item
    /// is dropped instead of failing the load. Read-only after <see cref="Load"/>, so any thread
    /// may call it.
    /// </summary>
    public static bool TryResolveItem(string name, out ushort id) => ItemIds.TryGetValue(name, out id);

    /// <summary>The item registered under that JSON file name; items only, like
    /// <see cref="RequireBlock"/>.</summary>
    public static Item RequireItem(string name) => ItemRegistry.RequireItem(name);

    /// <summary>The compiled loot table of that name, or null when there is none.</summary>
    public static LootTable? LootTableFor(string name) =>
        LootTables.GetValueOrDefault(name);

    /// <summary>Every compiled crafting recipe, in file-name order.</summary>
    public static IReadOnlyList<CraftingRecipe> CraftingRecipes => Recipes;

    /// <summary>The recipe that builds block <paramref name="resultId"/> in the world
    /// (<see cref="CraftingRecipe.BuiltAtSite"/>), or null when it is not built so.</summary>
    public static CraftingRecipe? SiteRecipeFor(ushort resultId) => Recipes.Find(r => r.BuiltAtSite && r.ResultId == resultId);

    /// <summary>Every block some crafting recipe names as its station (a workbench).</summary>
    public static IReadOnlySet<ushort> CraftingStationIds => StationIds;

    /// <summary>Whether block <paramref name="id"/> is a crafting station, either half of a two-cell one.</summary>
    public static bool IsCraftingStation(ushort id) =>
        StationIds.Contains(id) || BlockType.ById[id] is { SideMainId: not 0 } side && StationIds.Contains(side.SideMainId);

    private static readonly HashSet<ushort> StationIds = [];

    /// <summary>First recipe making this id, or null when nothing crafts it.</summary>
    public static CraftingRecipe? RecipeForResult(ushort id)
    {
        foreach (var recipe in Recipes)
            if (recipe.ResultId == id) return recipe;
        return null;
    }

    /// <summary>Recipe by file name, or null when there is none.</summary>
    public static CraftingRecipe? RecipeByName(string name)
    {
        foreach (var recipe in Recipes)
            if (recipe.Name.Equals(name, StringComparison.Ordinal)) return recipe;
        return null;
    }

    /// <summary>First cook recipe taking this id, or null when it is not cookable.</summary>
    public static CookRecipe? CookRecipeForInput(ushort id)
    {
        foreach (var recipe in CookRecipes)
            if (recipe.InputId == id) return recipe;
        return null;
    }

    /// <summary>The kiln bake recipe taking this id, or null when it does not bake; a metal piece only heats
    /// (<see cref="HotMetals.ReheatRecipeFor"/>).</summary>
    public static CookRecipe? BakeRecipeForInput(ushort id)
    {
        foreach (var recipe in BakeRecipes)
            if (recipe.InputId == id) return recipe;
        return null;
    }

    /// <summary>Every dry-burn recipe of the coke oven.</summary>
    public static IReadOnlyList<DryBurnRecipe> DryBurnRecipes => DryBurnRecipesList;

    /// <summary>The coke oven's recipe taking this id, or null when it does not dry-burn.</summary>
    public static DryBurnRecipe? DryBurnRecipeForInput(ushort id)
    {
        foreach (var recipe in DryBurnRecipesList)
            if (recipe.InputId == id) return recipe;
        return null;
    }

    /// <summary>Every recipe of the barrel.</summary>
    public static IReadOnlyList<BarrelRecipe> BarrelRecipes => BarrelRecipesList;

    /// <summary>The barrel's recipe taking this id, or null when nothing in a barrel soaks it.</summary>
    public static BarrelRecipe? BarrelRecipeForInput(ushort id)
    {
        foreach (var recipe in BarrelRecipesList)
            if (recipe.InputId == id) return recipe;
        return null;
    }

    /// <summary>Whether a barrel holds <paramref name="liquid"/>: some barrel recipe takes or makes it.</summary>
    public static bool IsBarrelLiquid(BarrelLiquid liquid)
    {
        foreach (var recipe in BarrelRecipesList)
            if (recipe.Liquid == liquid || (recipe.ResultMl > 0 && recipe.ResultLiquid == liquid)) return true;
        return false;
    }

    /// <summary>The item that stands for a molten material in a list (a smeltery's metal cards): the one that melts into
    /// it named <c>*_ingot</c>, else the first that melts into it, else 0.</summary>
    public static ushort IconOfMaterial(byte materialId)
    {
        ushort first = 0;
        foreach (var recipe in MeltRecipes)
        {
            if (recipe.MaterialId != materialId) continue;
            if (recipe.Name.EndsWith("_ingot", StringComparison.Ordinal)) return recipe.InputId;
            if (first == 0) first = recipe.InputId;
        }
        return first;
    }

    /// <summary>The quench recipe taking this id, or null when water does nothing to it.</summary>
    public static CrushRecipe? QuenchRecipeForInput(ushort id)
    {
        foreach (var recipe in QuenchRecipes)
            if (recipe.InputId == id) return recipe;
        return null;
    }

    /// <summary>First crush recipe a quern or a hammer's blow works on this id, or null when it is not crushable by hand
    /// (a machine-only recipe, such as a mix, needs the stamp mill).</summary>
    public static CrushRecipe? CrushRecipeForInput(ushort id)
    {
        foreach (var recipe in CrushRecipes)
            if (recipe.InputId == id && !recipe.MachineOnly) return recipe;
        return null;
    }

    /// <summary>Every recipe a hand-turned station of <paramref name="kind"/> works (a quern's without the machine-only
    /// ones).</summary>
    public static IEnumerable<CrushRecipe> HandStationRecipes(HandStationKind kind) => kind switch
    {
        HandStationKind.Spin => SpinRecipes,
        HandStationKind.Weave => WeaveRecipes,
        _ => CrushRecipes.Where(r => !r.MachineOnly),
    };

    /// <summary>The recipe a hand-turned station of <paramref name="kind"/> works on this id, or null.</summary>
    public static CrushRecipe? HandStationRecipe(HandStationKind kind, ushort id)
    {
        if (kind == HandStationKind.Grind) return CrushRecipeForInput(id);
        foreach (var recipe in kind == HandStationKind.Spin ? SpinRecipes : WeaveRecipes)
            if (recipe.InputId == id) return recipe;
        return null;
    }

    /// <summary>Whether some machine-only crush recipe (the stamp mill's) takes this id among its ingredients: what a
    /// quern refuses with a word rather than silently.</summary>
    public static bool IsMachineCrushIngredient(ushort id) =>
        CrushRecipes.Any(r => r.MachineOnly && r.Ingredients.Any(i => i.Id == id));

    /// <summary>Every molten material, in file-name order; ids are 1-based positions in it.</summary>
    public static IReadOnlyList<MoltenMaterial> MoltenMaterials => MoltenMaterialsList;

    /// <summary>Molten material by file name, or null when there is none.</summary>
    public static MoltenMaterial? MoltenMaterialByName(string name)
    {
        foreach (var m in MoltenMaterialsList)
            if (m.Name.Equals(name, StringComparison.Ordinal)) return m;
        return null;
    }

    /// <summary>Molten material by id, or null for 0 ("no material") and anything out of range.</summary>
    public static MoltenMaterial? MoltenMaterialById(byte id) =>
        id >= 1 && id <= MoltenMaterialsList.Count ? MoltenMaterialsList[id - 1] : null;

    /// <summary>The melt recipe taking this id (a hot piece melts as its cold one does), or null when it does not
    /// melt.</summary>
    public static MeltRecipe? MeltRecipeForInput(ushort id)
    {
        id = HotMetals.ColdOf(id);
        foreach (var recipe in MeltRecipes)
            if (recipe.InputId == id) return recipe;
        return null;
    }

    /// <summary>Every compiled metalworks recipe, in file-name order.</summary>
    public static IReadOnlyList<CastRecipe> CastRecipesList => CastRecipes;

    /// <summary>The cast recipe for this mold and molten material, or null when the pair casts nothing.</summary>
    public static CastRecipe? CastRecipeFor(ushort moldId, byte materialId)
    {
        foreach (var recipe in CastRecipes)
            if (recipe.MoldId == moldId && recipe.MaterialId == materialId) return recipe;
        return null;
    }

    /// <summary>Every compiled alloy recipe, in file-name order: what an alloy kiln makes of a
    /// crucible's mixed metals (<see cref="Simulation.AlloyRules"/>).</summary>
    public static IReadOnlyList<AlloyRecipe> AlloyRecipes => AlloyRecipesList;

    /// <summary>Every compiled work recipe of every station, in station then file-name order
    /// (<see cref="Simulation.WorkStations.WorkStationManager"/>).</summary>
    public static IReadOnlyList<WorkRecipe> WorkRecipes => WorkRecipesList;

    /// <summary>The work recipe making this id, or null when no station makes it.</summary>
    public static WorkRecipe? WorkRecipeForResult(ushort id)
    {
        foreach (var recipe in WorkRecipesList)
            if (recipe.ResultId == id) return recipe;
        return null;
    }

    /// <summary>Whether the stations of recipe folder <paramref name="station"/> keep their input as a pool of material
    /// (<see cref="Stations.WorkStationProfile.Pool"/>: a potter's table's clay).</summary>
    public static bool IsPoolStation(string? station) => station != null && PoolStations.Contains(station);

    /// <summary>Whether this id is an input of <paramref name="station"/>'s work recipes, so it stacks on such a
    /// station.</summary>
    public static bool IsWorkInput(string station, ushort id)
    {
        if (id == BlockType.Air) return false;
        foreach (var recipe in WorkRecipesList)
            if (recipe.TakesInput(id) && recipe.Station == station) return true;
        return false;
    }

    /// <summary>Whether this id is the second input (<see cref="WorkRecipe.ExtraId"/>) of a <paramref name="station"/>
    /// recipe whose first input is <paramref name="inputId"/> (any recipe of the folder when that is 0), so it stacks
    /// beside such a stack.</summary>
    public static bool IsWorkExtra(string station, ushort inputId, ushort id)
    {
        if (id == BlockType.Air) return false;
        foreach (var recipe in WorkRecipesList)
            if (recipe.TakesExtra(id) && recipe.Station == station && (inputId == 0 || recipe.TakesInput(inputId)))
                return true;
        return false;
    }

    /// <summary>Whether any cast recipe pours into this block, i.e. whether it is a usable mold.</summary>
    public static bool IsCastMold(ushort id)
    {
        if (id == BlockType.Air) return false;
        foreach (var recipe in CastRecipes)
            if (recipe.MoldId == id) return true;
        return false;
    }

    private static void Reset()
    {
        BlockIds.Clear();
        ItemIds.Clear();
        LootTables.Clear();
        Tags.Clear();
        Recipes.Clear();
        AssemblyRecipes.Clear();
        StationIds.Clear();
        CookRecipes.Clear();
        BakeRecipes.Clear();
        CrushRecipes.Clear();
        QuenchRecipes.Clear();
        SawRecipes.Clear();
        WashRecipes.Clear();
        CoilRecipes.Clear();
        CutterRecipes.Clear();
        SpinRecipes.Clear();
        WeaveRecipes.Clear();
        DryBurnRecipesList.Clear();
        BarrelRecipesList.Clear();
        MoltenMaterialsList.Clear();
        MeltRecipes.Clear();
        CastRecipes.Clear();
        AlloyRecipesList.Clear();
        WorkRecipesList.Clear();
        PoolStations.Clear();
        BlockModels.Clear();
        OpenModels.Clear();
        StageModels.Clear();
        ItemModels.Clear();
        BlockDefinitions.Clear();
        BlockFamilies.Clear();
        TextureSheetRegistry.Reset();
        EdgeSheets.Reset();
        PaintedTiles.Reset();
        BiomeTintPending.Clear();
        ModelTintPending.Clear();
        SfxGroups = new Dictionary<string, IReadOnlyList<string>>();
        MusicTracks = new Dictionary<string, MusicTrack>();
        ItemRegistry.Reset();
        HotMetals.Reset();
        EntityRegistry.Reset();
        ChestModel.Reset();
        RailModels.Reset();
        StatueModel.Reset();
        Fossils.FossilRegistry.Reset();
        TreeSpeciesRegistry.Reset();
        SpellPartRegistry.Reset();
        ArcanaRegistry.Reset();
        ArcanaSources.Reset();
        StatusEffectRegistry.Reset();
        QuestRegistry.Reset();
        ChampionLootTiers.Reset();

        BlockLightPalette.Reset();
        TileMaterials.Reset();
        ModelFiles = null;
    }

    /// <summary>Whether a block id belongs to a loaded tag.</summary>
    public static bool IsInTag(string tag, ushort id) =>
        Tags.TryGetValue(tag, out var members) && members.Contains(id);
}
