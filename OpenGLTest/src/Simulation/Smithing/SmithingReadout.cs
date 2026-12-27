using System;
using VoxelEngine.Config;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Simulation.Leatherwork;
using VoxelEngine.Simulation.WorkStations;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Smithing;

/// <summary>
/// The one-line status of an iron works block, shown under the look-at label while the crosshair rests on it: how hot
/// a lit bloomery is (landings on its bellows keep it at the band), what it holds, what waits to be collected, and
/// what lies on a work station (an anvil, a fleshing beam) and how far its recipe has been worked. GL-free, so the HUD
/// and the tests read the same text.
/// </summary>
public static class SmithingReadout
{
    /// <summary>The status line of a bloomery.</summary>
    public static string Bloomery(BloomeryManager.BloomeryState state)
    {
        if (state.Lit)
        {
            var zone = BloomeryRules.Smelts(state.Heat) ? "good" : "too cold";
            var progress = state.UnitProgress / BloomeryConfig.SecondsPerOre;
            return $"Heat {(int)MathF.Round(state.Heat * 100f)}% ({zone})   Ore {state.Ore}   Smelted {(int)(progress * 100f)}%";
        }

        if (state.Blooms > 0)
            return $"{state.Blooms} bloom{(state.Blooms == 1 ? "" : "s")} - empty hand collects";
        if (state.Heating.ResultCount > 0)
            return $"{Inventory.DisplayName(state.Heating.ResultId)} x{state.Heating.ResultCount} - empty hand collects";

        var text = $"Ore {state.Ore}/{state.Profile.OreCap}   Fuel {state.Fuel}/{state.Profile.FuelCap}";
        return BloomeryManager.HasWork(state) && state.Fuel > 0 ? text + "   (strike to light)" : text;
    }

    /// <summary>The status line of a coke oven: what to do with it next.</summary>
    public static string CokeOven(CokeOvenState state)
    {
        if (state.Lit) return state.Charges > 0 ? $"Dry-burning {(int)(state.Progress01 * 100f)}%" : "Burning out";
        if (state.ResultCount > 0) return $"{Inventory.DisplayName(state.ResultId)} x{state.ResultCount} - empty hand collects";
        if (state.Charges == 0) return "Load coal or wood above, fuel below";
        return state.Fuel == 0 ? "Needs fuel in the firebox" : "Strike to light";
    }

    /// <summary>The status line of a tanning vat: the waiting result, the batch's progress or what it lacks, or what
    /// it holds while no batch is in; null when it holds nothing.</summary>
    public static string? Vat(TanningVatManager.VatState state)
    {
        if (state.Profile is not { } profile || state.Bath is not { } bath || state.IsEmpty) return null;
        if (state.Leather > 0)
            return $"{Inventory.DisplayName(bath.ResultId)} x{state.Leather} - empty hand collects";
        var water = state.Water ? "water" : "no water";
        var stock = $"{Inventory.DisplayName(profile.TanninId)} {state.Bark}   {water}";
        if (state.Hides == 0) return $"{stock}   (add {Inventory.DisplayName(profile.First.InputId)})";
        var batch = $"{Inventory.DisplayName(bath.InputId)} x{state.Hides}";
        if (TanningRules.CanTan(state))
            return $"Tanning {batch} {(int)(TanningRules.Progress01(state, bath) * 100f)}%";
        var lacking = !state.Water
            ? "needs water"
            : $"needs {Inventory.DisplayName(profile.TanninId)} {state.Bark}/{TanningRules.TanninNeeded(state, bath)}";
        return $"{batch}   {lacking}";
    }

    /// <summary>The status line of a work station (the recipe being worked and its hits, the stack's input and size,
    /// and a finished result waiting for its collect item), or null when nothing lies on it. A pool station always has
    /// a line (<see cref="Pool"/>).</summary>
    public static string? WorkStation(WorkStationManager.State state)
    {
        if (state.Pool) return Pool(state);
        var waiting = state.FinishedCount > 0
                      && ContentRegistry.WorkRecipeForResult(state.FinishedId) is { } done
            ? $"{Inventory.DisplayName(done.ResultId)} x{state.FinishedCount} (right-click with {Inventory.DisplayName(done.CollectWithId)})"
            : null;
        var extra = state.ExtraCount > 0 ? $"   + {Inventory.DisplayName(state.ExtraId)} x{state.ExtraCount}" : "";
        if (state.InputCount <= 0)
            return extra.Length == 0 ? waiting : extra.TrimStart(' ', '+') + (waiting == null ? "" : $"   {waiting}");

        var stack = $"{Inventory.DisplayName(state.InputId)} x{state.InputCount}{extra}";
        var work = state.Selected is { } recipe
            ? $"Working {Inventory.DisplayName(recipe.ResultId)} {state.Hits}/{recipe.Hits}{Lacking(state, recipe)}"
            : state.Working is { } only
                ? $"{stack}   (strike to work){Lacking(state, only)}"
                : $"{stack}   (right-click with the tool to pick)";
        return waiting == null ? work : $"{work}   {waiting}";
    }

    // What the recipe still needs stacked beside the stack before a hit counts (a chain tunic's leather), or nothing
    private static string Lacking(WorkStationManager.State state, WorkRecipe recipe) =>
        recipe.ExtraId == 0 || state.Affords(recipe)
            ? ""
            : $"   needs {recipe.ExtraCount} {Inventory.DisplayName(recipe.ExtraId)} beside it"
              + (recipe.TakesExtra(state.ExtraId) ? $" ({state.ExtraCount} there)" : "");

    // A pool station (a potter's table): the pick with its hits and its cost against the pool, else what the pool holds
    // and how to pick, or how to fill it while it is empty
    private static string Pool(WorkStationManager.State state)
    {
        if (state.Selected is { } recipe)
        {
            var cost = $"{Inventory.DisplayName(recipe.InputId)} {state.InputCount}/{recipe.InputCount}";
            return $"Working {Inventory.DisplayName(recipe.ResultId)} {state.Hits}/{recipe.Hits}   {cost}"
                   + (state.Affords(recipe) ? "" : " (not enough)");
        }
        var pick = BlockType.ById[state.BlockId]?.WorkStation?.BareHanded == true
            ? "right-click with an empty hand to pick"
            : "right-click with the tool to pick";
        if (state.InputCount > 0) return $"{Inventory.DisplayName(state.InputId)} x{state.InputCount}   ({pick})";
        return state.OfferedHere is [var first, ..] ? $"Empty   (right-click with {Inventory.DisplayName(first.InputId)} to fill it)" : "Empty";
    }
}
