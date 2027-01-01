using System;
using System.Collections.Generic;
using VoxelEngine.Content.Recipes;

namespace VoxelEngine.Interaction.Upgrades;

/// <summary>
/// The station tools a crafter's recipes would wear, one per <see cref="Content.Stations.StationUpgrade.Key"/> beside
/// <see cref="UI.InventoryPanel.Inventory.NearStations"/>: of several stations in reach that carry the upgrade, the one
/// whose tool is the most worn, and of equally worn ones the first by cell, so a client and the server pick the same.
/// Filled by <see cref="StationUpgradeInteraction.RefreshNear"/>. A key without a tool here wears nothing.
/// </summary>
public sealed class NearStationTools
{
    private readonly Dictionary<int, NearStationTool> _tools = new();
    private Action<NearStationTool, int>? _wear;

    /// <summary>Starts a new scan, whose tools <paramref name="wear"/> wears by a number of crafts.</summary>
    internal void Begin(Action<NearStationTool, int> wear)
    {
        _tools.Clear();
        _wear = wear;
    }

    /// <summary>Offers a tool found under <paramref name="key"/>, kept when it goes before the one there.</summary>
    internal void Offer(int key, NearStationTool tool)
    {
        if (!_tools.TryGetValue(key, out var kept)
            || (tool.UsesLeft, tool.Cell).CompareTo((kept.UsesLeft, kept.Cell)) < 0)
            _tools[key] = tool;
    }

    /// <summary>How many crafts of <paramref name="recipe"/> the tool it names lasts; <see cref="int.MaxValue"/> for a
    /// recipe that wears none.</summary>
    public int UsesLeft(CraftingRecipe recipe) =>
        recipe.NeedsUpgrade && _tools.TryGetValue(recipe.StationKey, out var tool) ? tool.UsesLeft : int.MaxValue;

    /// <summary>Wears the tool <paramref name="recipe"/> names by one use a craft.</summary>
    internal void Wear(CraftingRecipe recipe, int crafts)
    {
        if (UsesLeft(recipe) != int.MaxValue) _wear?.Invoke(_tools[recipe.StationKey], crafts);
    }
}
