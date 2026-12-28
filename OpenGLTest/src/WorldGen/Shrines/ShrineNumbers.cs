using System;

namespace VoxelEngine.WorldGen.Shrines;

/// <summary>
/// The riddle of a shrine's three offering bowls: the number of stones each one wants, carved on the tablet over it, and the
/// number lying in each at the start. The stones only ever move from one bowl to the next, and there are exactly as many as
/// the three numbers add up to, so whatever has been moved the riddle can always still be solved.
/// </summary>
internal static class ShrineNumbers
{
    internal const int Bowls = 3;

    /// <summary>The most stones one bowl holds (the block's stages), so also the most there are in all.</summary>
    internal const int MaxStones = 12;

    /// <summary>The highest number a tablet shows.</summary>
    internal const int MaxNumber = 9;

    internal static (byte[] Wanted, byte[] Start) Roll(ulong hash)
    {
        var random = new SplitMix64(hash);
        // One number with a bar in it, one or two dots' worth each beside it
        var wanted = new[] { (byte)random.NextInt(5, 8), (byte)random.NextInt(1, 4), (byte)random.NextInt(1, 3) };
        for (var i = Bowls - 1; i > 0; i--)
        {
            var j = random.NextInt(i + 1);
            (wanted[i], wanted[j]) = (wanted[j], wanted[i]);
        }
        var total = wanted[0] + wanted[1] + wanted[2];
        var start = new byte[Bowls];
        do
        {
            start[0] = (byte)random.NextInt(total + 1);
            start[1] = (byte)random.NextInt(total - start[0] + 1);
            start[2] = (byte)(total - start[0] - start[1]);
        } while (Misplaced(wanted, start) < JungleShrineConfig.MinMisplaced);
        return (wanted, start);
    }

    /// <summary>How many stones lie in a bowl that does not want them.</summary>
    internal static int Misplaced(ReadOnlySpan<byte> wanted, ReadOnlySpan<byte> held)
    {
        var over = 0;
        for (var i = 0; i < Bowls; i++) over += Math.Max(0, held[i] - wanted[i]);
        return over;
    }
}
