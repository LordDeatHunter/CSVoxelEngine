using System.Collections.Generic;
using Voxelite.Map;

namespace Voxelite.Saves;

/// <summary>Reads the explored map and marks parser-rejected bytes for preservation on a later replacement.</summary>
internal static class MapSaveReader
{
    internal static IReadOnlyList<(MapLayer Layer, MapTile Tile)>? Read(ChunkSaveStore? store)
    {
        if (store == null) return null;
        var tiles = MapSaveCodec.TryParse(store.ReadFile(MapSaveCodec.FileName), out var rejected);
        if (rejected) store.MarkUnreadableFile(MapSaveCodec.FileName);
        return tiles;
    }
}
