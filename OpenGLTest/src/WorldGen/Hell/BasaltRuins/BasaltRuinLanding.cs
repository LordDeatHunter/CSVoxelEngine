using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Hell.BasaltRuins;

/// <summary>
/// Where a teleport to a basalt ruin lands (<c>/locate basalt_ruin</c>): inside the ruin's first room, which the layout
/// always centers on the site, on its ground floor. The first inside column, scanning out from the room's center, whose
/// collapsed cells (<see cref="BasaltRuinDecay"/>) are air two high over a standing floor cell; the room's center itself
/// when none is (the collapse never reaches the ground floor's first two rows, so only rubble, a chest or a pillar there
/// can refuse a cell). GL-free and pure.
/// </summary>
public static class BasaltRuinLanding
{
    /// <summary>The landing cell (the feet's cell) of <paramref name="site"/>, in world coordinates.</summary>
    public static (int X, int Y, int Z) Of(BasaltRuinSite site)
    {
        var room = site.Layout.Rooms[0];
        var cx = room.X + room.Size / 2;
        var cz = room.Z + room.Size / 2;
        var reach = room.Size / 2 - 1;
        for (var r = 0; r <= reach; r++)
        for (var dx = -r; dx <= r; dx++)
        for (var dz = -r; dz <= r; dz++)
        {
            if (System.Math.Max(System.Math.Abs(dx), System.Math.Abs(dz)) != r) continue;
            var (x, z) = (cx + dx, cz + dz);
            if (!room.CoversInside(x, z) || !Clear(site, x, z)) continue;
            return (site.CenterX + x, site.FloorY + 1, site.CenterZ + z);
        }
        return (site.CenterX + cx, site.FloorY + 1, site.CenterZ + cz);
    }

    // Air at rows 1 and 2 over a floor cell that still stands
    private static bool Clear(BasaltRuinSite site, int x, int z) =>
        IsAir(BasaltRuinDecay.CellAt(site, x, 1, z)) && IsAir(BasaltRuinDecay.CellAt(site, x, 2, z))
        && BasaltRuinDecay.CellAt(site, x, 0, z) is var floor && floor >= 0 && StructureCell.BlockOf(floor) != BlockType.Air;

    private static bool IsAir(int cell) => cell >= 0 && StructureCell.BlockOf(cell) == BlockType.Air;
}
