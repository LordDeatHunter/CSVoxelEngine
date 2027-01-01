using System;
using System.Numerics;
using VoxelEngine.Simulation.Igloos;
using VoxelEngine.WorldGen.Igloos;

namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>A lived-in igloo on the strip: the yeti that guards its hoard.</summary>
internal sealed class IglooReader(IglooDwellers dwellers, Func<double> now) : IDungeonReader
{
    public DungeonReadout? Read(Vector3 eye, DungeonReadout? last)
    {
        var (x, y, z) = eye.BlockCell();
        if (!IglooSites.TryFindAt(x, z, out var site) || !site.LivedIn || !InHall(site, x, y, z)) return null;
        var lives = dwellers.HasDweller(site);
        if (!lives && !(dwellers.IsDwellerSlain(site, now()) && last?.Theme == DungeonThemeKeys.Igloo)) return null;
        return new DungeonReadout(DungeonThemeKeys.Igloo, "", DungeonRow.WithLeft(DungeonPiece.Yeti, lives ? 1 : 0, 1));
    }

    private static bool InHall(IglooSite site, int x, int y, int z)
    {
        var (dx, dz) = (x - site.CenterX, z - site.CenterZ);
        return dx * dx + dz * dz <= site.Radius * site.Radius && y >= site.Ground && y <= site.TopY;
    }
}
