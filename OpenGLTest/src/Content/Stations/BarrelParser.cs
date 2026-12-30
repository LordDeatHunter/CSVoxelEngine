using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;

namespace VoxelEngine.Content.Stations;

/// <summary>Reads a block's <c>barrel</c> object and links each barrel to its filled form. A broken entry throws naming the
/// block.</summary>
internal static class BarrelParser
{
    /// <summary>Most of one item a barrel may keep: a stack's count rides the wire in a byte.</summary>
    internal const int MaxStore = byte.MaxValue;

    private const float MaxFuseSeconds = 60f;

    /// <summary>The profile of the <c>barrel</c> object, or null without one. A barrel is a plain model block.</summary>
    internal static BarrelProfile? Parse(BlockDefinition.BarrelDefinition? definition, BlockRenderer renderer, string path)
    {
        if (definition == null) return null;
        if (renderer is not BlockRenderer.Model)
            throw new InvalidOperationException($"Block '{path}' declares a barrel with renderer \"{renderer}\"; a barrel is a plain model block.");
        if (definition.CapacityMl is not ({ } capacity and >= 1 and <= 10000))
            throw new InvalidOperationException($"Block '{path}' has barrel.capacityMl {definition.CapacityMl}; expected 1..10000.");
        if (definition.Inside is not { Width: { } width, Floor: { } floor, Brim: { } brim }
            || !(width is > 0f and <= 16f) || !(floor >= 0f && floor < brim && brim <= 16f))
            throw new InvalidOperationException($"Block '{path}' needs barrel.inside with a width of up to 16 and a floor below its brim.");

        var stores = new List<BarrelStore>();
        foreach (var store in definition.Stores ?? [])
        {
            if (store.Item == null || !ContentFiles.TryResolve(store.Item, out var item))
                throw new InvalidOperationException($"Block '{path}' stores '{store.Item}', which is not a registered block or item.");
            if (store.Count is not ({ } count and >= 1 and <= MaxStore))
                throw new InvalidOperationException($"Block '{path}' stores {store.Count} of '{store.Item}'; expected 1..{MaxStore}.");
            if (stores.Any(s => s.ItemId == item))
                throw new InvalidOperationException($"Block '{path}' stores '{store.Item}' twice.");
            var charge = store.Explosive == null ? null : ExplosiveParser.ParseStore(store.Explosive, $"Block '{path}'");
            if (store.Fuse is { } seconds && (!(seconds > 0f && seconds * count <= MaxFuseSeconds) || charge != null || store.Fill == null))
                throw new InvalidOperationException($"Block '{path}' has a fuse of {seconds} s for each '{store.Item}'; expected above 0, at most {MaxFuseSeconds} s for all of them, a fill to draw it with and nothing explosive.");
            stores.Add(new BarrelStore(item, count, store.Fill, charge, store.Fuse ?? 0f));
        }
        if (stores.Count(s => s.Charge != null) is var charges && charges > 1 || stores.Count(s => s.FuseSeconds > 0f) > charges)
            throw new InvalidOperationException($"Block '{path}' may store one explosive, and one fuse for it.");
        return new BarrelProfile(capacity, stores, width / 16f, floor / 16f, brim / 16f);
    }

    /// <summary>Links every barrel to the one block that is its filled form. Runs once every block is loaded.</summary>
    internal static void LinkFilledForms()
    {
        foreach (var type in BlockType.Types.Values)
        {
            if (type.FilledFormOf == 0) continue;
            if (BlockType.ById[type.FilledFormOf]?.Barrel is not { FilledId: 0 } barrel)
                throw new InvalidOperationException($"Block '{type.Name}' is filledFormOf a block that is no barrel, or that has a filled form already.");
            barrel.FilledId = type.Id;
        }
        foreach (var type in BlockType.Types.Values)
            if (type.Barrel is { FilledId: 0 })
                throw new InvalidOperationException($"Barrel '{type.Name}' has no filled form: no block names it in filledFormOf.");
    }
}
