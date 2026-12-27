using VoxelEngine.Items;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// The fuel rule every fired structure shares: an item burns in it when it declares <c>fuel.burnSeconds</c> and, if the
/// structure names a <c>fuels</c> tag (the alloy furnace's coal, the bloomery's coke), belongs to that tag.
/// </summary>
public static class StationFuel
{
    /// <summary>Whether <paramref name="fuel"/> may go into a structure whose profile names <paramref name="fuelTag"/>
    /// (null takes any fuel).</summary>
    public static bool Accepts(string? fuelTag, Item fuel) =>
        fuel.FuelSeconds > 0f && (fuelTag == null || ContentRegistry.IsInTag(fuelTag, fuel.Id));

    /// <summary>Whether a stored unit of <paramref name="fuelId"/> lies in the hearth as itself, to be seen and to drop when
    /// the hearth breaks. A bucket of liquid does not: it went back to the player when it was poured in.</summary>
    public static bool IsSolid(ushort fuelId) => ItemRegistry.TryGet(fuelId) is not { LiquidId: not 0 };
}
