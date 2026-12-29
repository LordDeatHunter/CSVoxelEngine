using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Loot;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Items;

namespace VoxelEngine.UI.Steps;

/// <summary>
/// Where a thing comes from in the world, read from the loot tables, GL-free: the blocks that give it and the tool they
/// need, the plants it is picked from, the creatures that leave it, the trees and animals a liquid is drawn from, and the
/// chests that hold it. What the data does not say is left out.
/// </summary>
internal static class StepSources
{
    // The most sources one line names
    private const int Named = 2;

    // The tag of the props that hold loot
    private const string PropTag = "loot_props";

    // Earth lies in the world even when it can be packed by hand (mud)
    private const string EarthTag = "charcoal_cover";

    /// <summary>
    /// A way for each thing and each kind of source that has it. A thing in <paramref name="made"/> is made by some recipe,
    /// so a creature or a prop that has one by chance counts as little as a chest. A block in <paramref name="built"/> was
    /// put where it stands, so breaking it is no source of itself, and one in <paramref name="crafted"/> none of anything.
    /// </summary>
    internal static IEnumerable<StepWay> All(IReadOnlySet<int> made, IReadOnlySet<int> built, IReadOnlySet<int> crafted)
    {
        var blocks = BlockType.Types.Values.OrderBy(type => type.Id).ToList();
        var mined = new Dictionary<ushort, List<(BlockType Block, int Others)>>();
        var held = new Dictionary<ushort, List<string>>();
        foreach (var block in blocks.Where(block => IsNatural(block, crafted)))
            foreach (var (id, others) in Drops(block))
                if (ContentRegistry.IsInTag(PropTag, block.Id)) Add(held, id, block.DisplayName);
                else if (id != block.Id || !built.Contains(id)) Add(mined, id, (block, others));
        foreach (var (id, from) in mined)
        {
            // The block that gives this and little else is the one to look for
            var ranked = from.OrderBy(f => f.Block.Id != id).ThenBy(f => f.Others).ThenBy(f => !f.Block.HasItem).ThenBy(f => f.Block.Id).Select(f => f.Block).ToList();
            if (ranked[0].Id == id) ranked.RemoveRange(1, ranked.Count - 1);
            yield return Raw(StepKind.Gather, id, $"{VerbFor(ranked[0])} {Names(ranked.Select(block => block.DisplayName))}{ToolFor(ranked[0])}", 0);
        }

        var picked = new Dictionary<ushort, List<string>>();
        foreach (var block in blocks.Where(block => block.Harvest != null))
            foreach (var id in block.Harvest!.Loot.PossibleItems())
                Add(picked, id, block.DisplayName);
        foreach (var (id, from) in picked)
            yield return Raw(StepKind.Gather, id, $"harvest ripe {Names(from)}", 0);

        var creatures = EntityRegistry.ByName.Values.OrderBy(type => type.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
        var left = new Dictionary<ushort, List<string>>();
        foreach (var creature in creatures)
            foreach (var id in creature.LootTable?.PossibleItems() ?? new HashSet<ushort>())
                Add(left, id, creature.DisplayName);
        foreach (var (id, from) in left)
            yield return Raw(made.Contains(id) ? StepKind.Found : StepKind.Creature, id, $"dropped by {Names(from)}", 0);

        foreach (var chest in blocks.Where(block => block.Chest != null))
            foreach (var id in chest.Chest!.Tables.Select(ContentRegistry.LootTableFor).OfType<LootTable>().SelectMany(t => t.PossibleItems()))
                Add(held, id, chest.DisplayName);
        foreach (var (id, from) in held)
            yield return Raw(StepKind.Found, id, $"found in {Names(from)}", 0);

        foreach (var milked in creatures.Where(type => type.Milk != null).GroupBy(type => type.Milk!.MaterialId))
            yield return Raw(StepKind.Creature, StepWays.Molten(milked.Key),
                $"milk a tamed {Names(milked.Select(type => type.DisplayName))}", 0);
        var tapper = ItemRegistry.FindByAction(ItemUseAction.TapSap);
        foreach (var tapped in blocks.Where(block => block.TapHole != null).GroupBy(block => block.TapHole!.MaterialId))
            if (tapper != null)
                yield return Raw(StepKind.Creature, StepWays.Molten(tapped.Key),
                    $"tap {Names(tapped.Select(block => block.DisplayName))} with {StepWays.A(tapper.Name)}", tapper.Id);
    }

    private static bool IsNatural(BlockType block, IReadOnlySet<int> crafted) =>
        block is { Fluid: false, Unbreakable: false, Multiblock: null, MultiblockAnchorId: 0, Chest: null, SubmergedInId: 0 }
        && block.OnBreak == BlockBreakAction.Drop
        && (ContentRegistry.IsInTag(EarthTag, block.Id) || !crafted.Contains(block.Id) && !crafted.Contains(BlockType.PickId(block.Id)))
        && !IsNamed(block, StepWays.CharredBlock) && !IsNamed(block, StepWays.CampfireBlock);

    private static bool IsNamed(BlockType block, string name) => ContentRegistry.TryResolveBlock(name, out var id) && id == block.Id;

    // What breaking the block can give, with how many other things it can give instead
    private static IEnumerable<(ushort Id, int Others)> Drops(BlockType block)
    {
        if (block.Renderer == BlockRenderer.TreeWood)
        {
            if (block.HasItem && block.WoodLootBands.Any(band => band.Self)) yield return (block.Id, 0);
            foreach (var id in block.WoodLootBands.SelectMany(band => band.Table?.PossibleItems() ?? new HashSet<ushort>()).Distinct())
                yield return (id, 1);
            yield break;
        }
        if (block.LootTable == null)
        {
            if (block.HasItem) yield return (block.Id, 0);
            yield break;
        }
        var items = block.LootTable.PossibleItems();
        foreach (var id in items) yield return (id, items.Count - 1);
    }

    private static string VerbFor(BlockType block) => (block.MiningTools.Count > 0 ? block.MiningTools[0] : "") switch
    {
        "pickaxe" => "mine",
        "axe" when block.RequiresTool || block.Renderer == BlockRenderer.TreeWood => "cut",
        _ => "break",
    };

    // ", with a Copper Pickaxe or better" where nothing less breaks it, ", best with an axe" where a hand does
    private static string ToolFor(BlockType block)
    {
        if (!block.RequiresTool || block.Tools is not { Count: > 0 } tools)
            return block.MiningTools.Count > 0 ? $", best with {StepWays.A(block.MiningTools[0])}" : "";
        var (kind, power) = tools.First();
        var kinds = ItemRegistry.All.Where(item => item.IsTool && ContentRegistry.IsInTag(kind, item.Id)).ToList();
        var least = kinds.Where(item => Mining.MeetsRequired(item.ToolPower, power)).OrderBy(item => item.ToolPower).FirstOrDefault();
        return least == null || kinds.All(item => item.ToolPower >= least.ToolPower)
            ? $", with {StepWays.A(kind)}"
            : $", with {StepWays.A(least.Name)} or better";
    }

    private static StepWay Raw(StepKind kind, int node, string where, ushort icon) => new(kind, [], [(node, 1)], "", where, icon);

    private static void Add<T>(Dictionary<ushort, List<T>> into, ushort id, T source)
    {
        if (!into.TryGetValue(id, out var list)) into[id] = list = [];
        list.Add(source);
    }

    private static string Names(IEnumerable<string> names)
    {
        var all = new List<string>();
        // A stalactite's middle is no news after the stalactite
        foreach (var name in names)
            if (!all.Exists(known => name == known || name.StartsWith(known + " ", StringComparison.Ordinal))) all.Add(name);
        return all.Count > Named
            ? $"{string.Join(", ", all.Take(Named))} and others"
            : string.Join(" or ", all);
    }
}
