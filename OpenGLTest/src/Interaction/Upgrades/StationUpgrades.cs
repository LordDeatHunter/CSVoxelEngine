using VoxelEngine.Content.Stations;

namespace VoxelEngine.Interaction.Upgrades;

/// <summary>
/// GL-free rules over a station's upgrade list and its state byte (<see cref="StationUpgrade"/>): which upgrade an item
/// sets, which one a crouched empty hand takes back, and the state with one set or taken off, the facing kept.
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

    /// <summary>The upgrade listed last of those a station in <paramref name="state"/> carries, or null for none: the one
    /// a crouched empty hand takes back first.</summary>
    public static StationUpgrade? LastSet(StationUpgrade[] upgrades, byte state)
    {
        for (var i = upgrades.Length - 1; i >= 0; i--)
            if (upgrades[i].IsSet(state)) return upgrades[i];
        return null;
    }

    /// <summary>The state with <paramref name="upgrade"/> set.</summary>
    public static byte With(byte state, StationUpgrade upgrade) => (byte)(state | upgrade.StateBit);

    /// <summary>The state with <paramref name="upgrade"/> taken off.</summary>
    public static byte Without(byte state, StationUpgrade upgrade) => (byte)(state & ~upgrade.StateBit);
}
