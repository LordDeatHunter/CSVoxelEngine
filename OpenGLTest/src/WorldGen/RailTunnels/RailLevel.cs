using System;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.RailTunnels;

/// <summary>
/// The level the old railways run at: a smooth field round <see cref="RailTunnelConfig.LevelBaseY"/>, so neighboring
/// stations sit near enough in height for a gentle line between them. A pure function of the column and the seed.
/// </summary>
public static class RailLevel
{
    private const int Salt = 0x7A11;

    /// <summary>The bed row (the row a station's track lies in, over the cell holding it up) at column (x, z).</summary>
    public static int BedAt(int x, int z)
    {
        var unit = ValueLattice.Sample(x, 0f, z, RailTunnelConfig.LevelSpacing, Salt);
        return (int)MathF.Round(RailTunnelConfig.LevelBaseY + (unit * 2f - 1f) * RailTunnelConfig.LevelAmplitude);
    }
}
