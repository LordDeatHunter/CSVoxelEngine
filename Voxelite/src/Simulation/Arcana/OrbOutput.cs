using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation.Logistics;

namespace VoxelEngine.Simulation.Arcana;

/// <summary>
/// Where an orb table's filled orbs go, GL-free: they wait for an item pipe whose side against the table draws from it (on
/// auto or on its <see cref="StationPort.Filled"/> port), however full that pipe's far end is; with none they pop out over
/// an open side.
/// </summary>
public static class OrbOutput
{
    // A small hop: sideways and up, blocks per second
    private const float HopOut = 1.4f, HopUp = 2.6f;

    // How far from the table's middle an orb leaves through a side when something stands on top of it
    private const float SideReach = 0.7f;

    /// <summary>Whether an item pipe draws the filled orbs of the table at <paramref name="table"/>.</summary>
    public static bool HasPipe(ChunkManager chunks, SideRoles itemSides, (int X, int Y, int Z) table)
    {
        var ports = StationPortCatalog.PortsOf(chunks.GetBlockGlobal(table.X, table.Y, table.Z));
        for (var face = 0; face < SideRoles.Faces.Length; face++)
        {
            var (dx, dy, dz) = SideRoles.Faces[face];
            var (x, y, z) = (table.X + dx, table.Y + dy, table.Z + dz);
            var toward = SideRoles.Opposite(face);
            if (PipeShape.KindOf(chunks.GetBlockGlobal(x, y, z)) != PipeKind.Item
                || (PipeShape.ConnectionMaskAt(chunks, x, y, z) & 1 << toward) == 0 || !itemSides.Pulls((x, y, z), toward))
                continue;
            var port = itemSides.PortOf((x, y, z), toward);
            if (port == SideRoles.AutoPort || port < ports.Count && ports[port] == StationPort.Filled) return true;
        }
        return false;
    }

    /// <summary>Whether every cell round the table is loaded, so a pipe that stands in the next chunk is not taken for
    /// gone.</summary>
    public static bool IsSettled(ChunkManager chunks, (int X, int Y, int Z) table)
    {
        foreach (var (dx, dy, dz) in SideRoles.Faces)
            if (chunks.ChunkAt(table.X + dx, table.Y + dy, table.Z + dz) == null) return false;
        return true;
    }

    /// <summary>Where an orb leaves the table and the hop it takes: off the top toward the first open side, out through that
    /// side when the top is covered, and straight up when no side is open.</summary>
    public static (Vector3 At, Vector3 Hop) ExitOf(ChunkManager chunks, (int X, int Y, int Z) table)
    {
        var middle = new Vector3(table.X + 0.5f, table.Y + 0.5f, table.Z + 0.5f);
        var top = middle + new Vector3(0f, 0.8f, 0f);
        var covered = IsShut(chunks, table.X, table.Y + 1, table.Z);
        foreach (var (dx, dy, dz) in SideRoles.Faces)
        {
            if (dy != 0 || IsShut(chunks, table.X + dx, table.Y, table.Z + dz)) continue;
            var side = new Vector3(dx, 0f, dz);
            return covered
                ? (middle + side * SideReach, side * HopOut)
                : (top, side * HopOut + new Vector3(0f, HopUp, 0f));
        }
        return (top, new Vector3(0f, HopUp, 0f));
    }

    private static bool IsShut(ChunkManager chunks, int x, int y, int z) =>
        BlockType.IsSolid(chunks.GetBlockGlobal(x, y, z));
}
