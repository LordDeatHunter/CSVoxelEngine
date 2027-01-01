using System.Collections.Generic;
using System.Linq;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Drying;

/// <summary>What the look-at label says of a drying rack: what is done, what dries, the catalyst the next piece lacks,
/// and what keeps it from drying. GL-free,
/// so the HUD and the tests read the same text.</summary>
public static class DryingReadout
{
    /// <summary>The status line, for a rack whose air is <paramref name="air"/>; null while nothing hangs on it.</summary>
    public static string? Detail(RackState rack, DryingAir air)
    {
        if (rack.IsEmpty) return null;
        var pegs = Enumerable.Range(0, rack.Pegs.Length).Where(i => rack.Pegs[i].InputId != 0).ToArray();
        var parts = new List<string>();
        var dry = pegs.Where(rack.IsDry).GroupBy(rack.ItemOn).Select(g => $"{Inventory.DisplayName(g.Key)} x{g.Count()} - take it off").FirstOrDefault();
        if (dry != null) parts.Add(dry);
        var fresh = pegs.Where(i => !rack.IsDry(i)).GroupBy(rack.ItemOn).Select(g => $"{Inventory.DisplayName(g.Key)} x{g.Count()}").ToArray();
        if (fresh.Length == 0) return dry;
        parts.Add(string.Join(", ", fresh));

        var progress = rack.Progress01();
        if (rack.NextUnstarted is >= 0 and var next)
            parts.Add($"{Inventory.DisplayName(rack.RecipeOn(next)!.CatalystId)} {rack.Pegs[next].Catalyst} of {rack.RecipeOn(next)!.CatalystCount}"
                      + (progress != null ? " for the next" : ""));
        if (air == DryingAir.Roofed) parts.Add("needs open sky");
        else if (air == DryingAir.Wet) parts.Add("waits for the rain to stop");
        else if (progress is { } done) parts.Add($"drying {(int)(done * 100f)}%");
        return string.Join("   ", parts);
    }

    /// <summary>The bar of a rack with something still drying: how far the first of it is.</summary>
    public static List<StationBar>? Bars(RackState? rack) =>
        rack?.Progress01() is { } progress ? [new StationBar("Drying", progress, StationBarKind.Progress)] : null;
}
