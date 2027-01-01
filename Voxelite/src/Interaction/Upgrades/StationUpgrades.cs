using VoxelEngine.Content.Stations;

namespace VoxelEngine.Interaction.Upgrades;

/// <summary>
/// GL-free rules over a station's upgrade list and its state byte (<see cref="StationUpgrade"/>): which upgrade an item
/// sets, whether any is set, and the state with one set or taken off, the facing kept.
/// </summary>
public static class StationUpgrades
{
    /// <summary>The first upgrade of <paramref name="upgrades"/> that item <paramref name="id"/> sets, or null.</summary>
    public static StationUpgrade? For(StationUpgrade[] upgrades, ushort id)
    {
        foreach (var upgrade in upgrades)
            if (upgrade.Accepts(id)) return upgrade;
        return null;
    }

    /// <summary>Whether a station in <paramref name="state"/> carries any of <paramref name="upgrades"/>.</summary>
    public static bool AnySet(StationUpgrade[] upgrades, byte state)
    {
        foreach (var upgrade in upgrades)
            if (upgrade.IsSet(state)) return true;
        return false;
    }

    /// <summary>The state with <paramref name="upgrade"/> set.</summary>
    public static byte With(byte state, StationUpgrade upgrade) => (byte)(state | upgrade.StateBit);

    /// <summary>The state with <paramref name="upgrade"/> taken off.</summary>
    public static byte Without(byte state, StationUpgrade upgrade) => (byte)(state & ~upgrade.StateBit);
}
