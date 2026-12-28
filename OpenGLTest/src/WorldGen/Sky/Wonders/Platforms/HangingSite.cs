using System;
using VoxelEngine.WorldGen.Sky.Wonders.Platforms.Terrace;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms;

/// <summary>
/// Where one platform hangs under its island (<see cref="HangingSiteSearch"/>), kept with the island's body: the column in the
/// middle of its floor and the floor's row, how it is turned, and the way down to it. It is laid out in cells (u, v) round that
/// column: u runs toward the way down, v across it. The way is a rope: over the rim from a jetty when <see cref="ByRim"/>, else
/// down a shaft of one column through the rock. Immutable.
/// </summary>
/// <param name="Out">The direction u runs in, in quarter turns: +X, +Z, -X, -Z.</param>
/// <param name="WayTop">The row of the land's top the way starts from.</param>
internal sealed record HangingSite(ulong Hash, HangingStyle Style, int X, int Y, int Z, int Out, HangingMeasure Measure, int WayU, int WayTop,
    bool ByRim)
{
    // The rows kept clear of trees over the head of the way, and the columns round it
    private const int HeadRows = 8, HeadColumns = 3;

    /// <summary>How far a floor's build may reach under its row: the lower decks of the tiers, a hung load, a lantern.</summary>
    internal const int Under = 12;

    internal int HalfU => Measure.HalfU;
    internal int HalfV => Measure.HalfV;
    internal int WayV => Measure.WayV;

    private int OutX => Out == 0 ? 1 : Out == 2 ? -1 : 0;
    private int OutZ => Out == 1 ? 1 : Out == 3 ? -1 : 0;

    /// <summary>The world column of cell (<paramref name="u"/>, <paramref name="v"/>).</summary>
    internal (int X, int Z) Column(int u, int v) => (X + u * OutX - v * OutZ, Z + u * OutZ + v * OutX);

    /// <summary>The engine facing (0 -Z, 1 +Z, 2 -X, 3 +X) of the unit step (<paramref name="du"/>, <paramref name="dv"/>).</summary>
    internal byte Facing(int du, int dv)
    {
        int dx = du * OutX - dv * OutZ, dz = du * OutZ + dv * OutX;
        return (byte)(dz < 0 ? 0 : dz > 0 ? 1 : dx < 0 ? 2 : 3);
    }

    /// <summary>Whether u runs along the world's X.</summary>
    internal bool AlongX => OutX != 0;

    /// <summary>The smaller decks round a terrace, none on any other platform.</summary>
    internal TerraceWing[] Wings { get; init; } = [];

    /// <summary>The farthest u its floor and way reach: the floor's edge, a terrace's balcony, or the landing under a jetty.</summary>
    internal int ReachU => Math.Max(HalfU + (Style is HangingStyle.WaystoneTerrace ? TerraceDeck.Balcony : 0) + 1, WayU + 1);

    /// <summary>The cells any part of it lies in with one free round them, its wings included.</summary>
    internal (int MinU, int MaxU, int MinV, int MaxV) Bounds()
    {
        var (minU, maxU, minV, maxV) = (-HalfU - 1, ReachU, -HalfV - 1, HalfV + 1);
        foreach (var wing in Wings)
        foreach (var b in (int[])[wing.From - 1, wing.To + 1])
        {
            var (u, v) = wing.At(wing.Last + 1, b);
            (minU, maxU, minV, maxV) = (Math.Min(minU, u), Math.Max(maxU, u), Math.Min(minV, v), Math.Max(maxV, v));
        }

        return (minU, maxU, minV, maxV);
    }

    /// <summary>Whether no tree may grow into the cell: the head of the way, the rope's run and the floor's own room.</summary>
    internal bool KeepsClear(int x, int y, int z)
    {
        if (y < Y - Under || y > WayTop + HeadRows) return false;
        int dx = x - X, dz = z - Z;
        int u = dx * OutX + dz * OutZ, v = dz * OutX - dx * OutZ;
        var fromWay = Math.Max(Math.Abs(u - WayU), Math.Abs(v - WayV));
        if (y >= WayTop - 1) return fromWay <= HeadColumns;
        foreach (var wing in Wings)
            if (wing.IsOver(u, v) && y <= Y + wing.Row + TerraceWing.Rows) return true;
        return fromWay <= 1 || y <= Y + Measure.Clear && u >= -HalfU - 1 && u <= ReachU && Math.Abs(v) <= HalfV + 1;
    }

    /// <summary>Whether the point lies within <paramref name="margin"/> of the columns of it and its way, from a little under it up.</summary>
    internal bool IsBeside(float x, float y, float z, float margin)
    {
        if (y < Y - Under - margin) return false;
        float dx = x - X, dz = z - Z;
        float u = dx * OutX + dz * OutZ, v = dz * OutX - dx * OutZ;
        var bounds = Bounds();
        return u >= bounds.MinU - margin && u <= bounds.MaxU + margin && v >= bounds.MinV - margin && v <= bounds.MaxV + margin;
    }

    /// <summary>Whether another platform hangs too near this one, or their ways do.</summary>
    internal bool Crowds(HangingSite other)
    {
        const int gap = HangingPlatformConfig.Apart;
        var reach = Math.Max(ReachU, HalfV) + Math.Max(other.ReachU, other.HalfV) + gap;
        return Math.Abs(X - other.X) < reach && Math.Abs(Z - other.Z) < reach;
    }
}
