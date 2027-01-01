using System;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms.Terrace;

/// <summary>
/// One smaller deck beside a waystone terrace and the stair or bridge to it, found by <see cref="TerraceRoom"/>. It is laid out in cells
/// (a, b): a runs out from the last cell of the main deck, b across that. The link takes a = 1 to <see cref="Link"/>, the deck the
/// <see cref="Depth"/> cells after it, from b = <see cref="From"/> to <see cref="To"/>, which always take in the link's
/// width. Immutable.
/// </summary>
/// <param name="OutU">The step a runs in, one of the terrace's own axes.</param>
/// <param name="Edge">How far from the middle the main deck ends on this side.</param>
/// <param name="Row">The row of its floor, counted from the main deck's.</param>
internal sealed record TerraceWing(TerraceWingKind Kind, int OutU, int OutV, int Edge, int Row, int Link, int Depth, int From, int To)
{
    /// <summary>The rows over its floor it is built in or wants free.</summary>
    internal const int Rows = 6;

    /// <summary>Half the width of the link's lane; its sides lie one farther out.</summary>
    internal const int LaneHalf = 1;

    internal int First => Link + 1;
    internal int Last => Link + Depth;
    internal int Middle => (From + To) / 2;

    /// <summary>The terrace's cell of (<paramref name="a"/>, <paramref name="b"/>).</summary>
    internal (int U, int V) At(int a, int b) => Turned(Edge + a, b);

    /// <summary>The terrace's step for a step in the wing.</summary>
    internal (int U, int V) Turned(int a, int b) => (OutU * a + Math.Abs(OutV) * b, OutV * a + Math.Abs(OutU) * b);

    /// <summary>Whether (<paramref name="u"/>, <paramref name="v"/>) lies in it or its link, or beside them.</summary>
    internal bool IsOver(int u, int v)
    {
        int a = OutU * u + OutV * v - Edge, b = Math.Abs(OutV) * u + Math.Abs(OutU) * v;
        return a >= 0 && a <= Last + 1 && b >= From - 1 && b <= To + 1;
    }
}
