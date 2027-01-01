using System.Collections.Generic;
using VoxelEngine.Content.Stations;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Barrels;

/// <summary>What a barrel says about itself, GL-free: the bars and the line under its look-at label, and the lines of a
/// carried one's tooltip.</summary>
public static class BarrelReadout
{
    /// <summary>One bar per liquid, one per thing kept dry and one for the running recipe; null for an empty barrel.</summary>
    public static List<StationBar>? Bars(BarrelManager.BarrelState? state)
    {
        if (state is not { Contents: { IsEmpty: false } contents, Profile: { } profile }) return null;
        var bars = new List<StationBar>();
        foreach (var (liquid, ml) in contents.Liquids)
            bars.Add(new StationBar($"{liquid.DisplayName} {ml}/{profile.CapacityMl} ml", ml / (float)profile.CapacityMl, StationBarKind.Fuel));
        foreach (var (id, count) in contents.Items)
            if (profile.StoreOf(id) is { } store)
                bars.Add(new StationBar(store.FuseSeconds > 0f ? $"Fuse {Seconds(count * store.FuseSeconds)}" : $"{Inventory.DisplayName(id)} {count}/{store.Cap}",
                    count / (float)store.Cap, StationBarKind.Fuel));
        if (BarrelRules.Running(contents) is { } recipe)
            bars.Add(new StationBar(recipe.Working, contents.Progress, StationBarKind.Progress));
        return bars.Count == 0 ? null : bars;
    }

    /// <summary>What soaks or waits in it and what to do about it, or null when the bars say it all.</summary>
    public static string? Detail(BarrelManager.BarrelState? state)
    {
        if (state is not { Contents: var contents, Profile: { } profile }) return null;
        if (BarrelRules.ChargeOf(contents, profile) is { FuseSeconds: 0f }) return NoFuse;
        foreach (var (id, count) in contents.Items)
        {
            if (profile.StoreOf(id) != null) continue;
            var stack = $"{Inventory.DisplayName(id)} x{count}";
            if (BarrelRules.RecipeOf(contents) is not { } recipe) return $"{stack} - crouch with an empty hand to take it out";
            return BarrelRules.Running(contents) != null
                ? stack
                : $"{stack}   needs {recipe.Liquid.DisplayName} {contents.MlOf(recipe.Liquid)}/{BarrelRules.NeededMl(contents, recipe)} ml";
        }
        return null;
    }

    private const string NoFuse = "No fuse: explodes at once when lit";

    private static string Seconds(float seconds) => $"{seconds:0.#} s";

    /// <summary>One line per liquid and per item and one for the fuse of its powder, for the tooltip of a carried
    /// <paramref name="barrel"/>.</summary>
    public static IEnumerable<string> Lines(BarrelContents contents, BarrelProfile barrel)
    {
        foreach (var (liquid, ml) in contents.Liquids) yield return $"{ml} ml {liquid.DisplayName}";
        var running = contents.Progress > 0f ? BarrelRules.Running(contents) : null;
        foreach (var (id, count) in contents.Items)
            if (barrel.StoreOf(id) is not { FuseSeconds: > 0f })
                yield return $"{count} {Inventory.DisplayName(id)}"
                             + (running?.InputId == id ? $", {running.Working.ToLowerInvariant()} {(int)(contents.Progress * 100f)}%" : "");
        if (BarrelRules.ChargeOf(contents, barrel) is { } charge)
            yield return charge.FuseSeconds > 0f ? $"Fuse {Seconds(charge.FuseSeconds)}" : NoFuse;
    }
}
