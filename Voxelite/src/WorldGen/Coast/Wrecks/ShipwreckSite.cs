namespace VoxelEngine.WorldGen.Coast.Wrecks;

/// <summary>
/// One shipwreck, as its cell's hash and its beach decided it (<see cref="ShipwreckSites"/>). <see cref="Blueprint"/>
/// holds every cell it writes, so each chunk it crosses stamps its own part of the same wreck.
/// </summary>
/// <param name="CenterX">The column under the hull's middle.</param>
/// <param name="CenterZ">The column under the hull's middle.</param>
/// <param name="Ground">The world y of the sand there.</param>
/// <param name="Inland">The way the whole end points, away from the sea, as a horizontal facing (north -Z 0, south +Z 1,
/// west -X 2, east +X 3). The broken end is the other one.</param>
/// <param name="Stern">Whether the half is the stern; else the bow.</param>
/// <param name="Hash">The hash its lie, its breaks and its loose pieces are drawn from.</param>
public sealed record ShipwreckSite(int CenterX, int CenterZ, int Ground, int Inland, bool Stern, ulong Hash)
{
    private ShipwreckBlueprint? _blueprint;

    /// <summary>The cells the wreck writes; built once, a pure function of the site and the ground round it.</summary>
    internal ShipwreckBlueprint Blueprint => _blueprint ??= ShipwreckBlueprint.Build(this);

    /// <summary>The lowest world y the wreck writes.</summary>
    public int BottomY => Ground - ShipwreckConfig.Depth;

    /// <summary>The highest world y the wreck writes.</summary>
    public int TopY => Ground + ShipwreckConfig.Top;

    /// <summary>The x and z step of a horizontal facing.</summary>
    internal static (int X, int Z) StepOf(int facing) => facing switch
    {
        0 => (0, -1),
        1 => (0, 1),
        2 => (-1, 0),
        _ => (1, 0),
    };
}
