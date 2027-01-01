using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Simulation.Barrels;

/// <summary>
/// What is in one barrel: its liquids by the ml, its items by kind and how far the recipe running in it is. The same value
/// stands in the placed barrel (<see cref="BarrelManager"/>), on the item of a carried one (an
/// <see cref="UI.InventoryPanel.ItemStack"/> component), in the save and on the wire, so breaking and placing a barrel only
/// moves it. Immutable and value-like: the lists are sorted and hold no empty entry, and every change returns a new one.
/// What may go in, and what happens to it, is <see cref="BarrelRules"/>.
/// </summary>
public readonly struct BarrelContents : IEquatable<BarrelContents>
{
    /// <summary>Most kinds of liquid, and most kinds of item, one barrel holds; the save and wire readers refuse more.</summary>
    public const int MaxKinds = 8;

    // Sorted, every entry above 0, never mutated after construction; null for none
    private readonly BarrelFill[]? _liquids;
    private readonly BarrelStack[]? _items;

    /// <summary>These liquids and items (entries of one kind are summed, empty ones dropped; a negative sum throws) with
    /// the running recipe <paramref name="progress"/> of the way.</summary>
    public BarrelContents(IEnumerable<BarrelFill> liquids, IEnumerable<BarrelStack> items, float progress = 0f)
    {
        var fills = liquids.GroupBy(l => l.Liquid).Select(g => new BarrelFill(g.Key, g.Sum(l => l.Ml))).Where(l => l.Ml != 0)
            .OrderBy(l => l.Liquid.MaterialId).ThenBy(l => l.Liquid.FluidId).ToArray();
        var stacks = items.GroupBy(i => i.Id).Select(g => new BarrelStack(g.Key, g.Sum(i => i.Count))).Where(i => i.Count != 0)
            .OrderBy(i => i.Id).ToArray();
        if (fills.Any(l => l.Ml < 0 || l.Liquid == default) || stacks.Any(i => i.Count < 0 || i.Id == 0))
            throw new ArgumentException("a barrel cannot hold less than nothing");
        _liquids = fills.Length == 0 ? null : fills;
        _items = stacks.Length == 0 ? null : stacks;
        Progress = progress;
    }

    /// <summary>The liquids in it, a world fluid before what a recipe made of it.</summary>
    public IReadOnlyList<BarrelFill> Liquids => _liquids ?? [];

    /// <summary>The items in it, by id.</summary>
    public IReadOnlyList<BarrelStack> Items => _items ?? [];

    /// <summary>How far the recipe running in it is, 0..1; 0 when none runs.</summary>
    public float Progress { get; }

    /// <summary>Whether nothing is in it.</summary>
    public bool IsEmpty => _liquids == null && _items == null;

    /// <summary>Milliliters over every liquid.</summary>
    public int LiquidMl => Liquids.Sum(l => l.Ml);

    /// <summary>Milliliters of one liquid.</summary>
    public int MlOf(BarrelLiquid liquid)
    {
        foreach (var fill in Liquids)
            if (fill.Liquid == liquid) return fill.Ml;
        return 0;
    }

    /// <summary>How many of one item.</summary>
    public int CountOf(ushort id)
    {
        foreach (var stack in Items)
            if (stack.Id == id) return stack.Count;
        return 0;
    }

    /// <summary>With <paramref name="ml"/> more (or less) of a liquid.</summary>
    public BarrelContents WithLiquid(BarrelLiquid liquid, int ml) => new(Liquids.Append(new BarrelFill(liquid, ml)), Items, Progress);

    /// <summary>With <paramref name="count"/> more (or fewer) of an item.</summary>
    public BarrelContents WithItem(ushort id, int count) => new(Liquids, Items.Append(new BarrelStack(id, count)), Progress);

    /// <summary>With no items at all.</summary>
    public BarrelContents WithoutItems() => new(Liquids, [], Progress);

    /// <summary>With the running recipe <paramref name="progress"/> of the way.</summary>
    public BarrelContents WithProgress(float progress) => new(Liquids, Items, progress);

    public bool Equals(BarrelContents other) =>
        Progress.Equals(other.Progress) && Liquids.SequenceEqual(other.Liquids) && Items.SequenceEqual(other.Items);

    public override bool Equals(object? obj) => obj is BarrelContents other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Progress);
        foreach (var fill in Liquids) hash.Add(fill);
        foreach (var stack in Items) hash.Add(stack);
        return hash.ToHashCode();
    }

    public static bool operator ==(BarrelContents left, BarrelContents right) => left.Equals(right);

    public static bool operator !=(BarrelContents left, BarrelContents right) => !left.Equals(right);

    public override string ToString() => $"Barrel[{string.Join(", ", Liquids)}; {string.Join(", ", Items)}; {Progress:0.00}]";
}
