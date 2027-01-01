using System.Collections.Generic;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Structures.Dungeons;

/// <summary>
/// The sleeper beds a dungeon's rooms hold (<see cref="BlockType.SleeperEntity"/>): every cell of the layout, inside a room
/// over its floor, whose block names a sleeper, in world coordinates. A pure scan of the site's layout, so the sleeper
/// tracker finds a site's beds without reading the world; GL-free.
/// </summary>
public static class SleeperCells
{
    /// <summary>The bed cells of <paramref name="site"/> with the entity each one holds.</summary>
    public static List<(int X, int Y, int Z, string Entity)> Of(DungeonSite site)
    {
        var beds = new List<(int X, int Y, int Z, string Entity)>();
        var layout = site.Layout;
        foreach (var room in layout.Rooms)
        {
            var floorRow = layout.FloorRow(room.Floor);
            for (var lx = room.X + 1; lx < room.MaxX; lx++)
            for (var lz = room.Z + 1; lz < room.MaxZ; lz++)
            for (var row = floorRow + 1; row < floorRow + layout.FloorHeight - 1; row++)
            {
                var cell = layout.CellAt(lx, row, lz);
                if (cell <= 0 || BlockType.ById[StructureCell.BlockOf(cell)]?.SleeperEntity is not { } entity) continue;
                beds.Add((site.CenterX + lx, site.FloorY + row, site.CenterZ + lz, entity));
            }
        }
        return beds;
    }
}
