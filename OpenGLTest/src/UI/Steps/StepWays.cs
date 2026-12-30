using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Steps;

/// <summary>
/// Every way the loaded content makes or yields a thing, GL-free, by what it gives: all the recipe kinds, filling a bucket,
/// splitting a log, and where <see cref="StepSources"/> finds what the world holds. Built once, on the first question.
/// </summary>
public static class StepWays
{
    // The block a smoldered log turns into (CharcoalPileManager), and the tag of the logs that do
    internal const string CharredBlock = "charcoal_heap";
    private const string LogTag = "log";
    internal const string CampfireBlock = "branch_pile";

    private static readonly Lazy<Dictionary<int, StepWay[]>> ByNode = new(Build);

    private static readonly Lazy<Dictionary<int, int>> Ranks = new(() => ContentRegistry.Tags.Values
        .SelectMany(members => members.Select((id, at) => (Id: (int)id, At: at)))
        .GroupBy(member => member.Id).ToDictionary(g => g.Key, g => g.Min(member => member.At)));

    /// <summary>How far down its tag's list <paramref name="node"/> stands: a tag names its most ordinary member first
    /// (cobblestone before the sky's), and of several kinds as good the steps take that one.</summary>
    internal static int RankOf(int node) => Ranks.Value.GetValueOrDefault(node);

    /// <summary>The ways to <paramref name="node"/>, in a fixed order; none for a thing the data knows nothing of.</summary>
    public static IReadOnlyList<StepWay> For(int node) => ByNode.Value.GetValueOrDefault(node) ?? [];

    private static Dictionary<int, StepWay[]> Build()
    {
        var ground = Ground().ToList();
        var crafts = Crafts().ToList();
        var built = crafts.Concat(Fires()).Concat(Mills()).Concat(Works()).Concat(Soaks()).Concat(Metals()).Concat(Smelts())
            .Concat(Hands()).ToList();
        var makings = built.Concat(ground).Where(way => !way.Inputs.Any(i => i.Nodes.Any(n => way.Gives(n) > 0))).ToList();
        return makings.Concat(StepSources.All(Given(makings), Given(built).Except(Given(ground)).ToHashSet(),
                Given(crafts).Except(Given(ground)).ToHashSet()))
            .SelectMany(way => way.Outputs.Select(o => (o.Node, Way: way)))
            .GroupBy(pair => pair.Node)
            .ToDictionary(g => g.Key, g => g.Select(pair => pair.Way).Distinct().ToArray());
    }

    private static HashSet<int> Given(IEnumerable<StepWay> ways) => [.. ways.SelectMany(way => way.Outputs.Select(o => o.Node))];

    private static IEnumerable<StepWay> Crafts()
    {
        foreach (var recipe in ContentRegistry.CraftingRecipes)
            yield return Craft(recipe, StepKind.Make, recipe.BuiltAtSite ? "Build" : "Make",
                recipe.BuiltAtSite ? "build in the world"
                : recipe.NeedsStation ? CraftingStations.Where(recipe) : "by hand",
                recipe.BuiltAtSite ? (ushort)0 : recipe.StationId);
        if (Block(type => type.Power?.Machine == MachineKind.Assemble) is not { } assembler) yield break;
        foreach (var recipe in ContentRegistry.AssemblyRecipes)
            yield return Craft(recipe, StepKind.Machine, "Make", $"in {A(assembler.DisplayName)}, turned by power", assembler.Id);
    }

    private static StepWay Craft(CraftingRecipe recipe, StepKind kind, string verb, string where, ushort icon)
    {
        var tools = recipe.Ingredients.Where(i => i.IsTool).Select(i => i.IsTag ? $"any {i.Tag}" : A(Inventory.DisplayName(i.Id))).ToList();
        if (tools.Count > 0) where += $", with {string.Join(" and ", tools)}";
        return new StepWay(kind,
            [.. recipe.Ingredients.Where(i => !i.IsTool).Select(i => new StepWay.Input([.. i.AcceptedIds.Select(id => (int)id)], i.Count))],
            [(recipe.ResultId, recipe.ResultCount)], verb, where, icon) { Recipe = recipe };
    }

    private static IEnumerable<StepWay> Fires()
    {
        var kiln = Block(type => type.Kiln is { BakeCap: > 0 });
        ContentRegistry.TryResolveBlock(CampfireBlock, out var campfire);
        foreach (var recipe in ContentRegistry.CookRecipes)
            yield return Simple("Cook", recipe.InputId, 1, recipe.ResultId, recipe.ResultCount, "over a campfire", campfire);
        foreach (var recipe in ContentRegistry.BakeRecipes)
            if (kiln != null && ContentRegistry.CookRecipeForInput(recipe.InputId) == null)
                yield return Simple("Bake", recipe.InputId, 1, recipe.ResultId, recipe.ResultCount,
                    $"in {A(kiln.DisplayName)}, with fuel", kiln.Id);

        if (ContentRegistry.TryResolveBlock(CharredBlock, out var charred)
            && ContentRegistry.Tags.TryGetValue(LogTag, out var logs)
            && BlockType.ById[charred]!.LootTable?.PossibleItems() is { Count: 1 } coal)
            yield return new StepWay(StepKind.Make, [new StepWay.Input([.. logs.Select(id => (int)id)], 1)], [(coal.First(), 1)],
                "Burn", "stack logs, bury them in earth and light them", 0);

        if (Block(type => type.CokeOven != null) is not { } oven) yield break;
        foreach (var recipe in ContentRegistry.DryBurnRecipes)
        {
            List<(int, int)> gives = [(recipe.ResultId, recipe.ResultCount)];
            if (recipe.LiquidMl > 0) gives.Add((Molten(oven.CokeOven!.LiquidId), recipe.LiquidMl));
            yield return new StepWay(StepKind.Make, [Of(recipe.InputId, recipe.InputCount)], gives, "Burn",
                $"in {A(oven.DisplayName)}, with fuel", oven.Id);
        }
    }

    // What only changes earth and rock into earth and rock: what it gives may as well lie in the world
    private static IEnumerable<StepWay> Ground() =>
        ByHand(HandStationKind.Grind, "Crush into")
            .Concat(Powered(MachineKind.Crush, "Crush into", ContentRegistry.CrushRecipes.Where(r => r.MachineOnly)))
            .Concat(Powered(MachineKind.Wash, "Wash into", ContentRegistry.WashRecipes))
            .Concat(Converted(ContentRegistry.QuenchRecipes, StepKind.Make, "Wet into", "right-click water with it", 0));

    private static IEnumerable<StepWay> Mills() =>
        ByHand(HandStationKind.Spin, "Spin into")
            .Concat(ByHand(HandStationKind.Weave, "Weave into"))
            .Concat(Powered(MachineKind.Saw, "Saw into", ContentRegistry.SawRecipes))
            .Concat(Powered(MachineKind.Coil, "Wind into", ContentRegistry.CoilRecipes))
            .Concat(Powered(MachineKind.Cut, "Cut into", ContentRegistry.CutterRecipes));

    private static IEnumerable<StepWay> ByHand(HandStationKind kind, string verb) =>
        Block(type => type.HandStation == kind) is { } station
            ? Converted(ContentRegistry.HandStationRecipes(kind).Where(r => !r.MachineOnly), StepKind.Make, verb,
                $"in {A(station.DisplayName)}", station.Id)
            : [];

    private static IEnumerable<StepWay> Powered(MachineKind kind, string verb, IEnumerable<CrushRecipe> recipes) =>
        Block(type => type.Power?.Machine == kind) is { } machine
            ? Converted(recipes, StepKind.Machine, verb, $"in {A(machine.DisplayName)}, turned by power", machine.Id)
            : [];

    // Recipes that turn one thing or another into the very same are one way that takes any of them (a sawmill and the logs)
    private static IEnumerable<StepWay> Converted(IEnumerable<CrushRecipe> recipes, StepKind kind, string verb, string where, ushort icon)
    {
        foreach (var same in recipes.GroupBy(r => (r.Ingredients.Count(), r.Ingredients.First().Count,
                     string.Join(",", r.Outputs.Select(o => $"{o.Id}x{o.Count}")))))
        {
            List<(int, int)> gives = [.. same.First().Outputs.Select(o => ((int)o.Id, o.Count))];
            if (same.Key.Item1 == 1)
                yield return new StepWay(kind, [new StepWay.Input([.. same.Select(r => (int)r.Ingredients.First().Id)], same.Key.Count)],
                    gives, verb, where, icon);
            else
                foreach (var recipe in same)
                    yield return new StepWay(kind, [.. recipe.Ingredients.Select(i => Of(i.Id, i.Count))], gives, verb, where, icon);
        }
    }

    private static IEnumerable<StepWay> Works()
    {
        foreach (var recipe in ContentRegistry.WorkRecipes)
        {
            if (Block(type => type.WorkStation?.Recipes == recipe.Station) is not { } station) continue;
            List<StepWay.Input> takes = [Of(recipe.InputId, recipe.InputCount)];
            if (recipe.ExtraId != 0) takes.Add(Of(recipe.ExtraId, recipe.ExtraCount));
            List<(int, int)> gives = [(recipe.ResultId, recipe.ResultCount)];
            if (recipe.ByproductId != 0) gives.Add((recipe.ByproductId, recipe.ByproductCount));
            var where = $"on {A(station.DisplayName)}";
            if (station.WorkStation!.ToolTag is { } tool) where += $", with a {tool}";
            if (recipe.Hot) where += ", heated in a fire first";
            yield return new StepWay(StepKind.Make, takes, gives,
                recipe.Hot ? "Hammer" : char.ToUpperInvariant(recipe.Station[0]) + recipe.Station[1..], where, station.Id);
        }
        foreach (var type in BlockType.Types.Values.Where(type => type.StageWork is { GivesId: not 0 }))
            yield return Simple("Cut", type.Id, 1, type.StageWork!.GivesId, Math.Max(1, (int)type.StageCount),
                $"set it down, with a {type.StageWork.ToolTag}", type.Id);
    }

    private static IEnumerable<StepWay> Soaks()
    {
        foreach (var group in BlockType.Types.Values.Where(type => type.Drying != null)
                     .SelectMany(type => type.Drying!.Recipes.Select(recipe => (Rack: type, Recipe: recipe)))
                     .GroupBy(pair => pair.Recipe))
        {
            var (rack, recipe) = group.MinBy(pair => pair.Rack.Drying!.Capacity);
            List<StepWay.Input> takes = [Of(recipe.InputId, 1)];
            if (recipe.CatalystId != 0) takes.Add(Of(recipe.CatalystId, recipe.CatalystCount));
            yield return new StepWay(StepKind.Make, takes, [(recipe.ResultId, 1)], "Dry", $"on {A(rack.DisplayName)}", rack.Id);
        }
        if (Block(type => type.Barrel != null) is not { } barrel) yield break;
        foreach (var recipe in ContentRegistry.BarrelRecipes)
        {
            List<StepWay.Input> takes = [Of(recipe.InputId, 1)];
            var world = recipe.Liquid.FluidId != 0;
            if (!world) takes.Add(new StepWay.Input([Molten(recipe.Liquid.MaterialId)], recipe.LiquidMl));
            yield return new StepWay(StepKind.Make, takes,
                [recipe.ResultId != 0 ? (recipe.ResultId, recipe.ResultCount) : (Molten(recipe.ResultLiquid.MaterialId), recipe.ResultMl)],
                recipe.Verb, $"in {A(barrel.DisplayName)}" + (world ? $" filled with {recipe.Liquid.DisplayName}" : ""), barrel.Id);
        }
    }

    private static IEnumerable<StepWay> Metals()
    {
        // A finished piece is not told as a source of the metal it is made of; an ingot is the form metal is kept in
        var pieces = ContentRegistry.CastRecipesList.Select(r => r.ResultId)
            .Concat(ContentRegistry.WorkRecipes.Select(r => r.ResultId))
            .Concat(ContentRegistry.CraftingRecipes.Select(r => r.ResultId))
            .Where(id => ItemRegistry.TryGet(id) is not { IngotBlockId: not 0 }).ToHashSet();
        var melter = Smallest(type => type.Kiln is { HoldsCrucible: true, Boiler: false, Electric: false, IsVessel: false });
        if (melter != null)
            foreach (var recipe in ContentRegistry.MeltRecipes.Where(r => !r.Salvage && !pieces.Contains(r.InputId)))
                yield return new StepWay(StepKind.Make, [Of(recipe.InputId, 1)], [(Molten(recipe.MaterialId), recipe.AmountMl)],
                    "Melt", $"in a crucible in {A(melter.DisplayName)}, with fuel", melter.Id);
        if (Smallest(type => type.Kiln is { CanAlloy: true, Electric: false }) is { } smeltery)
            foreach (var recipe in ContentRegistry.AlloyRecipes)
                yield return new StepWay(StepKind.Alloy,
                    [.. recipe.Parts.Select(p => new StepWay.Input([Molten(p.MaterialId)], p.Ml))],
                    [(Molten(recipe.ResultId), recipe.SetMl)], "Mix", $"in {A(smeltery.DisplayName)}, with fuel", smeltery.Id);
        foreach (var recipe in ContentRegistry.CastRecipesList)
            yield return new StepWay(StepKind.Make, [new StepWay.Input([Molten(recipe.MaterialId)], recipe.AmountMl)],
                [(recipe.ResultId, recipe.ResultCount)], "Pour", $"into {A(Inventory.DisplayName(recipe.MoldId))}", recipe.MoldId);
    }

    private static IEnumerable<StepWay> Smelts()
    {
        foreach (var type in BlockType.Types.Values)
        {
            if (type.Bloomery is { OreId: not 0 } bloomery)
                yield return Simple("Smelt", bloomery.OreId, 1, bloomery.BloomId, 1,
                    $"in {A(type.DisplayName)}, with fuel and a bellows", type.Id);
            if (type.Kiln?.Carburize is { } steel)
                yield return new StepWay(StepKind.Make, [Of(steel.InputId, 1), Of(steel.CarburizerId, 1)], [(steel.ResultId, 1)],
                    "Smelt", $"in {A(type.DisplayName)}, with fuel and a bellows", type.Id);
        }
    }

    private static IEnumerable<StepWay> Hands()
    {
        foreach (var item in ItemRegistry.All)
        {
            if (item is { LiquidId: not 0, LiquidMl: > 0, LiquidEmptiedId: not 0 })
                yield return new StepWay(StepKind.Make,
                    [new StepWay.Input([Molten(item.LiquidId)], item.LiquidMl), Of(item.LiquidEmptiedId, 1)], [(item.Id, 1)],
                    "Fill", "with the empty bucket", 0);
            else if (item is { UseAction: ItemUseAction.PlaceFluid, UseFluidId: not 0, UseResultId: not 0 })
                yield return Simple("Fill", item.UseResultId, 1, item.Id, 1,
                    $"right-click {BlockType.ById[item.UseFluidId]!.DisplayName} with the empty bucket", 0);
        }
        foreach (var split in BlockType.Types.Values.Where(type => type.SplitLoot != null)
                     .Select(type => (type.Id, Gives: type.SplitLoot!.SureItems().Select(o => (Node: (int)o.Id, o.Count)).ToList()))
                     .Where(split => split.Gives.Count > 0)
                     .GroupBy(split => string.Join(",", split.Gives)))
            yield return new StepWay(StepKind.Make, [new StepWay.Input([.. split.Select(type => (int)type.Id)], 1)],
                split.First().Gives, "Split into", "a log on a tree stump, with an axe", 0);
    }

    private static StepWay Simple(string verb, ushort input, int inputs, ushort result, int results, string where, ushort icon) =>
        new(StepKind.Make, [Of(input, inputs)], [(result, results)], verb, where, icon);

    private static StepWay.Input Of(ushort id, int count) => new([id], count);

    /// <summary>The node of molten material <paramref name="id"/>.</summary>
    internal static int Molten(byte id) => AspectMaking.MaterialBase + id;

    private static BlockType? Block(Func<BlockType, bool> fits) => BlockType.Types.Values.FirstOrDefault(fits);

    // The kiln a player has first
    private static BlockType? Smallest(Func<BlockType, bool> fits) =>
        BlockType.Types.Values.Where(fits).MinBy(type => type.Multiblock?.Materials.Sum(m => m.Required) ?? 0);

    /// <summary><paramref name="noun"/> with its article.</summary>
    internal static string A(string noun) => ("AEIOUaeiou".Contains(noun[0]) ? "an " : "a ") + noun;
}
