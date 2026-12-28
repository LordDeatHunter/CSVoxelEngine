using System;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Shrines;

namespace VoxelEngine.Simulation.Shrines;

/// <summary>
/// The riddle of a shrine's offering bowls at play: one stone at a time goes from a bowl to the next one round, and the
/// riddle is solved when each bowl holds the number on its tablet (<see cref="ShrineNumbers"/>). How many stones a bowl
/// holds is its block's state, so everybody sees the same and a save keeps it.
/// </summary>
internal static class ShrineBowls
{
    /// <summary>What passing a stone came to.</summary>
    internal enum Outcome { Empty, Passed, Solved, Waits }

    /// <summary>
    /// Passes one stone out of bowl <paramref name="from"/> to the next, or <paramref name="back"/> to the one before, through
    /// <paramref name="writer"/>, whose frame budget must be fresh. Nothing moves unless every bowl is loaded.
    /// </summary>
    internal static Outcome Pass(ChunkManager chunks, TowerBlockWriter writer, ShrineFeatures features, int from, bool back)
    {
        const int count = ShrineNumbers.Bowls;
        Span<byte> held = stackalloc byte[count];
        if (!TryRead(chunks, features, held)) return Outcome.Waits;
        if (held[from] == 0) return Outcome.Empty;
        var to = (from + (back ? count - 1 : 1)) % count;
        held[from]--;
        held[to]++;
        // Bowls in two chunks can be saved a moment apart when the game dies: what that lost or doubled is put right here,
        // so the numbers always add up
        var sum = 0;
        for (var i = 0; i < count; i++) sum += held[i] - features.Wanted[i];
        held[to] = (byte)Math.Clamp(held[to] - sum, 0, ShrineNumbers.MaxStones);
        foreach (var i in (ReadOnlySpan<int>)[from, to])
        {
            var (x, y, z) = features.Bowls[i];
            writer.TryReplace(x, y, z, ShrinePalette.Bowl, ShrinePalette.Bowl, held[i]);
        }
        return held.SequenceEqual(features.Wanted) ? Outcome.Solved : Outcome.Passed;
    }

    private static bool TryRead(ChunkManager chunks, ShrineFeatures features, Span<byte> held)
    {
        for (var i = 0; i < held.Length; i++)
        {
            var (x, y, z) = features.Bowls[i];
            if (!chunks.TryGetCell(x, y, z, out var id, out var state) || id != ShrinePalette.Bowl) return false;
            held[i] = state;
        }
        return true;
    }
}
