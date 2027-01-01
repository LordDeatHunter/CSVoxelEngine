using System.Collections.Generic;
using VoxelEngine.Content.Stations;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Electricity;

/// <summary>What the look-at label says of an electric block: its network's supply, demand and flow, and a battery's
/// charge. The numbers are the server's in multiplayer.</summary>
internal static class ElectricReadout
{
    /// <summary>The status line, or null for a block that has none of its own (a dynamo that stands still leaves the line
    /// to its shafts, which know why).</summary>
    public static string? Detail(World world, ushort blockId, (int X, int Y, int Z) cell)
    {
        if (BlockType.ById[blockId]?.Electric is not { } profile) return null;
        var at = ElectricManager.BlockAt(world.GetChunkManager(), cell);
        if (profile.Kind == ElectricKind.Dynamo && world.Stations.Power.SpeedAt(at) <= 0f) return null;
        if (world.Electricity.Networks.ReadingAt(at) is not { } reading) return "Not wired to anything";
        return reading.Satisfaction is > 0f and < 0.995f
            ? $"{reading.Text}   Short: {reading.Satisfaction:P0}"
            : reading.Text;
    }

    /// <summary>A battery's charge bar.</summary>
    public static List<StationBar>? Bars(World world, ushort blockId, (int X, int Y, int Z) cell)
    {
        if (BatteryCharges.ProfileOf(blockId) is not { } battery) return null;
        var charge = world.Electricity.Batteries.At(cell);
        return [new StationBar($"Charge {ElectricText.ChargeText(charge, battery)}", charge / battery.Capacity, StationBarKind.Fuel)];
    }
}
