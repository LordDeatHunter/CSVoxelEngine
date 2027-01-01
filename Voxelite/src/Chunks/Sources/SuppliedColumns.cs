using System;

namespace VoxelEngine.Chunks.Sources;

/// <summary>
/// The chunk columns a world source supplies itself (an imported map), seen by the tree stamp while that source has
/// worldgen fill a chunk beside them (<see cref="Around"/>): a tree rooted in a supplied column is the map's to hold, so
/// a generated chunk never draws the half of a worldgen tree that would have grown there. Thread-static, set and
/// cleared around one synchronous fill, so the generation workers never see each other's; it touches no
/// <c>GenerationalCache</c>, whose values stay a pure function of position and seed.
/// </summary>
internal static class SuppliedColumns
{
    [ThreadStatic] private static Func<int, int, bool>? _supplies;

    /// <summary>Whether block column (<paramref name="x"/>, <paramref name="z"/>) lies in a chunk column the fill
    /// running on this thread treats as supplied; false outside <see cref="Around"/>.</summary>
    internal static bool Holds(int x, int z) =>
        _supplies is { } supplies && supplies(x >> Chunk.SizeShift, z >> Chunk.SizeShift);

    /// <summary>Makes <paramref name="suppliesChunkColumn"/> (chunk x, chunk z) the supplied columns on this thread
    /// until the returned scope is disposed.</summary>
    internal static Scope Around(Func<int, int, bool> suppliesChunkColumn)
    {
        var previous = _supplies;
        _supplies = suppliesChunkColumn;
        return new Scope(previous);
    }

    /// <summary>Puts back the supplied columns that were in force before <see cref="Around"/>.</summary>
    internal readonly struct Scope(Func<int, int, bool>? previous) : IDisposable
    {
        public void Dispose() => _supplies = previous;
    }
}
