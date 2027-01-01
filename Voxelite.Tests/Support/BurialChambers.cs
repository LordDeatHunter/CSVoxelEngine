using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Pyramids;
using VoxelEngine.WorldGen.Pyramids;

namespace VoxelEngine.Tests.Support;

/// <summary>A pyramid set down so that its burial chamber lies on a flat test floor. Nothing of it is built: the hall is
/// open air, and only what the fight for it writes stands in the doorway.</summary>
internal static class BurialChambers
{
    /// <summary>The pyramid whose chamber's doorway wall is at (<paramref name="x"/>, <paramref name="z"/>) and whose hall's
    /// floor cells are at <paramref name="floorY"/>.</summary>
    internal static PyramidSite SiteAt(int x, int floorY, int z)
    {
        var probe = Site(0, 0, 0);
        var chamber = probe.Layout.Chamber;
        var (dx, dz) = probe.ToWorld(chamber.U0, 0);
        return Site(x - dx, floorY - chamber.FloorY, z - dz);
    }

    /// <summary>Marks every trap and sarcophagus of the pyramid as spent, so only the pharaoh is left in it.</summary>
    internal static void Quiet(PyramidRecord record)
    {
        for (var i = 0; i < record.Site.Features.Sarcophagi.Count; i++) record.Risen.Add(i);
        for (var i = 0; i < record.Site.Layout.Rooms.Count; i++) record.Sprung.Add(i);
    }

    /// <summary>The eye of somebody standing <paramref name="along"/> blocks in from the doorway wall (before it when
    /// negative) and <paramref name="across"/> from the middle of the hall.</summary>
    internal static Vector3 EyeAt(PyramidRecord record, float along, float across = 0f) =>
        record.Chamber.PointAt(along, Camera.EyeHeight + 0.01f, across);

    /// <summary>How many cells of the doorway hold the slab.</summary>
    internal static int SlabCells(PyramidRecord record, ChunkManager chunks)
    {
        var count = 0;
        foreach (var cell in record.Chamber.SlabCells)
            if (chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) && BlockType.ById[id] is { IsFightSeal: true }) count++;
        return count;
    }

    private static PyramidSite Site(int x, int baseY, int z) =>
        new(9, 9, x, z, baseY, PyramidConfig.MinHalfWidth, 0, 0, 0x9A9Aul);
}
