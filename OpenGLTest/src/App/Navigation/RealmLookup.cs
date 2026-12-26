using VoxelEngine.Simulation.Waystones;

namespace VoxelEngine.App.Navigation;

/// <summary>The realm a block of a loaded world lies in, for the waystone and waypoint lists.</summary>
internal static class RealmLookup
{
    /// <summary>By the block's height and its column's surface, when the column source has it
    /// (<see cref="WaystoneRealms.Classify"/>).</summary>
    internal static WaystoneRealm At(World? world, int x, int y, int z)
    {
        int? surface = null;
        if (world?.GetChunkManager().ColumnSource is { } columns
            && columns.TryGet(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(z), out var terrain) && !terrain.IsEmpty)
            surface = terrain.Heights[VoxelCoords.ColumnIndex(VoxelCoords.WorldToLocal(x), VoxelCoords.WorldToLocal(z))];
        return WaystoneRealms.Classify(y, surface);
    }
}
