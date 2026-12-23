using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Interaction;

/// <summary>
/// Which crafting stations (the blocks a recipe names as its <c>station</c>, a workbench) stand within
/// <see cref="PlayerConfig.CraftingStationReachBlocks"/> of an eye, GL-free: a cube of cells round it is read and every
/// station block found (either half of a two-cell one, read as its main half) goes into the crafter's
/// <see cref="Inventory.NearStations"/>, with a <see cref="StationUpgrade.Key"/> for every upgrade that station carries
/// itself (read from its state byte, which both halves share). The local player refreshes it every
/// <see cref="PlayerConfig.CraftingStationScanSeconds"/>; a server refreshes a player's before it judges a craft, so the
/// gate is the server's.
/// </summary>
public static class CraftingStations
{
    /// <summary>Clears <paramref name="into"/> and fills it with the station blocks within reach of
    /// <paramref name="eye"/> in <paramref name="chunks"/> and the upgrades each of them carries.</summary>
    public static void Refresh(HashSet<int> into, ChunkManager chunks, Vector3 eye)
    {
        into.Clear();
        var stations = ContentRegistry.CraftingStationIds;
        if (stations.Count == 0) return;
        var reach = PlayerConfig.CraftingStationReachBlocks;
        var r = (int)MathF.Ceiling(reach);
        int cx = MathUtils.FloorToInt(eye.X), cy = MathUtils.FloorToInt(eye.Y), cz = MathUtils.FloorToInt(eye.Z);
        for (var x = cx - r; x <= cx + r; x++)
        for (var y = cy - r; y <= cy + r; y++)
        for (var z = cz - r; z <= cz + r; z++)
        {
            if (!chunks.TryGetCell(x, y, z, out var id, out var state) || id == 0) continue;
            var main = TallBlock.LowerOf(id);
            if (!stations.Contains(main)) continue;
            if (Vector3.DistanceSquared(eye, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f)) > (reach + 0.5f) * (reach + 0.5f))
                continue;
            into.Add(main);
            foreach (var upgrade in BlockType.ById[main]!.Upgrades)
                if (upgrade.IsSet(state)) into.Add(StationUpgrade.Key(main, upgrade.Index));
        }
    }

    /// <summary>Where <paramref name="recipe"/> is crafted, for the craft card: "at a Workbench", "at a Workbench with a
    /// saw"; empty for a hand craft.</summary>
    public static string Where(CraftingRecipe recipe)
    {
        if (!recipe.NeedsStation) return "";
        var station = $"at a {Inventory.DisplayName(recipe.StationId)}";
        return recipe.Upgrade is { } upgrade ? $"{station} with {upgrade.Label}" : station;
    }
}
