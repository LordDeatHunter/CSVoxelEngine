using System;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>An inclusive rectangle of columns in a garden's own frame (<see cref="GardenSite.ToLocal"/>).</summary>
public readonly record struct GardenBox(int U0, int V0, int U1, int V1)
{
    public int Width => U1 - U0 + 1;
    public int Depth => V1 - V0 + 1;
    public int CenterU => (U0 + U1) >> 1;
    public int CenterV => (V0 + V1) >> 1;

    public bool Holds(int u, int v) => u >= U0 && u <= U1 && v >= V0 && v <= V1;

    /// <summary>The box grown by <paramref name="by"/> on every side (shrunk by a negative one).</summary>
    public GardenBox Grown(int by) => new(U0 - by, V0 - by, U1 + by, V1 + by);

    /// <summary>Whether at least <paramref name="gap"/> columns lie between the two boxes.</summary>
    public bool IsApart(in GardenBox other, int gap) =>
        U1 + gap < other.U0 || other.U1 + gap < U0 || V1 + gap < other.V0 || other.V1 + gap < V0;

    /// <summary>The distance of the farthest corner from the garden's middle.</summary>
    public float FarthestCorner()
    {
        float u = Math.Max(Math.Abs(U0), Math.Abs(U1));
        float v = Math.Max(Math.Abs(V0), Math.Abs(V1));
        return MathF.Sqrt(u * u + v * v);
    }

    /// <summary>The first and last column of the side <paramref name="side"/> (<see cref="GardenLink.Side"/>), across it.</summary>
    internal (int From, int To) Span(int side) => (side & 1) == 0 ? (V0, V1) : (U0, U1);

    /// <summary>The box <paramref name="width"/> across from <paramref name="across"/> on and <paramref name="length"/> deep
    /// that lies against this one's side <paramref name="side"/>, with the wall between them.</summary>
    internal GardenBox Against(int side, int across, int width, int length)
    {
        const int wall = GardenConfig.ShellBlocks;
        var end = across + width - 1;
        return side switch
        {
            0 => new GardenBox(U1 + wall + 1, across, U1 + wall + length, end),
            1 => new GardenBox(across, V1 + wall + 1, end, V1 + wall + length),
            2 => new GardenBox(U0 - wall - length, across, U0 - wall - 1, end),
            _ => new GardenBox(across, V0 - wall - length, end, V0 - wall - 1),
        };
    }
}
