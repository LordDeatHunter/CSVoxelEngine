using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.WorldGen;

/// <summary>
/// The trees rooted in each chunk column (<see cref="TreeGenerator.TryGetTree"/> asked once per block column): a tree
/// batch, the up to eight cells whose trees grow against its trunks and the sticks round them all ask for the same
/// ones. A pure function of its key, read by the generation workers and the LOD builders;
/// <see cref="TreeGenerator.ResetCaches"/> clears it.
/// </summary>
internal static class TreeTrunks
{
    /// <summary>One worldgen tree before it is grown: its column, species and base cell.</summary>
    internal readonly record struct Trunk(int X, int Z, TreeSpecies Species, int BaseY);

    private static readonly GenerationalCache<(int X, int Z), Trunk[]> Cache =
        new(WorldGenerationConfig.TreeTrunkCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    // Static delegate: a lambda at the call site would allocate on every call, hits included
    private static readonly Func<(int X, int Z), Trunk[]> FindFor = static key => Find(key.X, key.Z);

    /// <summary>Every tree rooted in the chunk column, in x then z order.</summary>
    internal static Trunk[] In(int chunkX, int chunkZ) => Cache.GetOrAdd((chunkX, chunkZ), FindFor);

    /// <summary>Whether (x, z) roots a tree: <see cref="TreeGenerator.TryGetTree"/> through the cache.</summary>
    internal static bool TryGet(int x, int z, out Trunk trunk)
    {
        foreach (var candidate in In(x >> Chunk.SizeShift, z >> Chunk.SizeShift))
        {
            if (candidate.X != x || candidate.Z != z) continue;
            trunk = candidate;
            return true;
        }

        trunk = default;
        return false;
    }

    private static Trunk[] Find(int chunkX, int chunkZ)
    {
        List<Trunk>? found = null;
        var (x0, z0) = (chunkX << Chunk.SizeShift, chunkZ << Chunk.SizeShift);
        for (var x = x0; x < x0 + Chunk.Size; x++)
        for (var z = z0; z < z0 + Chunk.Size; z++)
            if (TreeGenerator.TryGetTree(x, z, out var species, out var baseY))
                (found ??= []).Add(new Trunk(x, z, species, baseY));
        return found?.ToArray() ?? [];
    }

    internal static void ResetCache() => Cache.Clear();
}
