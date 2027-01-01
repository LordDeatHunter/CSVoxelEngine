using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using VoxelEngine.Saves;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Dens;

namespace VoxelEngine.Simulation.Dens;

/// <summary>
/// Keeps which extra spider dens a saved world goes without (<see cref="ExtraDens"/>). The list is worked out once, the first
/// time the world is opened by a game that knows them, from the chunks saved by then, and written at once: a chunk edited
/// later, beside a den already there, must never take that den away.
/// </summary>
internal static class WithheldDenSave
{
    /// <summary>The file in a world's save folder: the withheld cells as [x, z] pairs.</summary>
    internal const string FileName = "dens.json";

    /// <summary>Applies the world's list, making it first when the world has none. Before any worldgen thread starts. A Legacy
    /// world has no extra dens, so it keeps no list.</summary>
    internal static void Load(ChunkSaveStore store)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return;
        if (TryRead(store) is { } saved)
        {
            ExtraDens.Withhold(saved);
            return;
        }
        ExtraDens.Withhold([]);
        var cells = ExtraDens.Meeting(store.IndexedChunks);
        ExtraDens.Withhold(cells);
        store.EnqueueFile(FileName, JsonSerializer.SerializeToUtf8Bytes(cells.Select(c => new[] { c.X, c.Z }).ToArray()));
    }

    private static List<(int X, int Z)>? TryRead(ChunkSaveStore store)
    {
        if (store.ReadFile(FileName) is not { } bytes) return null;
        try
        {
            return JsonSerializer.Deserialize<int[]?[]>(bytes)?.Where(c => c is { Length: 2 }).Select(c => (c![0], c[1])).ToList();
        }
        catch (JsonException e)
        {
            Log.Warn($"Spider dens: working out {FileName} anew, the saved one is unreadable ({e.Message})");
            return null;
        }
    }
}
