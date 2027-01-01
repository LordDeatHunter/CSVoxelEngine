using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Dens;

/// <summary>
/// The dens a Dynamic world has over the first ones (<see cref="SpiderDenConfig.ExtraChance"/>), and which of them this
/// world goes without: a den that would reach into a chunk the world had saved before it knew of them is withheld for good, so
/// nothing a player built or dug is ever cut into. The withheld cells are part of what the world is, like its seed: they are
/// set before its workers start (<see cref="Withhold"/>) and cleared by <see cref="WorldSeed.Apply(int, WorldGenProfile)"/>.
/// GL-free.
/// </summary>
public static class ExtraDens
{
    private static HashSet<(int X, int Z)> _withheld = [];

    /// <summary>Whether this world goes without the den of cell (<paramref name="cellX"/>, <paramref name="cellZ"/>).</summary>
    internal static bool IsWithheld(int cellX, int cellZ) => _withheld.Contains((cellX, cellZ));

    /// <summary>Makes <paramref name="cells"/> the ones without their extra den, and drops every cached site. Legal only while
    /// no worldgen thread runs.</summary>
    internal static void Withhold(IEnumerable<(int X, int Z)> cells)
    {
        _withheld = [.. cells];
        SpiderDenSites.ResetCache();
    }

    /// <summary>The cells whose extra den, cavern or crack, reaches into one of <paramref name="savedChunks"/>
    /// (<see cref="ChunkKey"/>).</summary>
    internal static List<(int X, int Z)> Meeting(IEnumerable<long> savedChunks)
    {
        var met = new HashSet<(int X, int Z)>();
        foreach (var chunk in savedChunks)
        {
            ChunkKey.Unpack(chunk, out var cx, out var cy, out var cz);
            var min = new Vector3(cx, cy, cz) * Chunk.Size;
            foreach (var cell in SpiderDenSites.CellsReaching(cx * Chunk.Size, cz * Chunk.Size))
            {
                if (met.Contains(cell) || !SpiderDenSites.IsExtra(cell.CellX, cell.CellZ)) continue;
                if (SpiderDenSites.TryGetSite(cell.CellX, cell.CellZ, out var site) && site.Meets(min, min + new Vector3(Chunk.Size)))
                    met.Add(cell);
            }
        }
        return [.. met];
    }
}
