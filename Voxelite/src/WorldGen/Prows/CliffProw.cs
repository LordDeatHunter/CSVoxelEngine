using System;

namespace VoxelEngine.WorldGen.Prows;

/// <summary>What a prow was rolled and measured to: its root at the wall's edge, its heading, its shape in blocks, and the land
/// it grows from, whose ground and rock it wears out over whatever lies under it
/// (<c>Layered</c> where that rock is an arid wall's bare layers).</summary>
internal readonly record struct CliffProwShape(float X, float Z, float Angle, float Top, float Reach, float RootHalfWidth,
    float TipHalfWidth, float Rise, float Bend, float FootDepth, float TipThickness, float Sweep, bool OnRange,
    Biome Land, bool Layered);

/// <summary>
/// One cliff prow: a tongue of rock from the edge of a wall out over the drop. Its top runs on from the root's level, its
/// outline narrows to a blunt tip, and its underside hangs a thickness under the top that grows from the tip back to the
/// wall's foot in one curve. A pure function of the column, given only the ground there, so chunks agree on it without
/// reading each other; every column is one unbroken run of rock, and the runs join from the tip back into the wall.
/// </summary>
internal sealed class CliffProw
{
    private static FastNoiseLite _outline = null!;
    private static FastNoiseLite _flutes = null!;
    private static FastNoiseLite _topNoise = null!;

    internal readonly CliffProwShape Shape;
    private readonly float _cos;
    private readonly float _sin;

    internal CliffProw(CliffProwShape shape)
    {
        Shape = shape;
        (_sin, _cos) = MathF.SinCos(shape.Angle);
        // The root's two corners and the tip's, grown by everything that can push the outline out
        var side = shape.RootHalfWidth + CliffProwConfig.FlareBlocks + Rough + MathF.Abs(shape.Bend);
        var (minX, minZ, maxX, maxZ) = (float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
        foreach (var along in (ReadOnlySpan<float>)[-CliffProwConfig.BackBlocks, shape.Reach])
        foreach (var across in (ReadOnlySpan<float>)[-side, side])
        {
            var (x, z) = At(along, across);
            (minX, minZ, maxX, maxZ) = (MathF.Min(minX, x), MathF.Min(minZ, z), MathF.Max(maxX, x), MathF.Max(maxZ, z));
        }
        Box = ((int)MathF.Floor(minX), (int)MathF.Floor(minZ), (int)MathF.Ceiling(maxX), (int)MathF.Ceiling(maxZ));
    }

    private const float Rough = CliffProwConfig.OutlineBlocks + CliffProwConfig.FluteBlocks;

    /// <summary>The farthest a prow's box reaches from its root.</summary>
    internal static readonly int MaxExtent = (int)MathF.Ceiling(CliffProwConfig.MaxReach
        + CliffProwConfig.MaxRootHalfWidth + CliffProwConfig.FlareBlocks + Rough
        + CliffProwConfig.MaxBend) + 2;

    /// <summary>The inclusive world box no cell of the prow lies outside of.</summary>
    internal (int MinX, int MinZ, int MaxX, int MaxZ) Box { get; }

    /// <summary>Rebuilds the noises from the current seed (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed()
    {
        _outline = TerrainNoise.MakeNoise(CliffProwConfig.OutlineSeedOffset, CliffProwConfig.OutlineFrequency, octaves: 2);
        _flutes = TerrainNoise.MakeNoise(CliffProwConfig.FluteSeedOffset, CliffProwConfig.FluteFrequency);
        _topNoise = TerrainNoise.MakeNoise(CliffProwConfig.TopSeedOffset, CliffProwConfig.TopFrequency);
    }

    /// <summary>The world point <paramref name="along"/> blocks out from the root and <paramref name="across"/> to its side.</summary>
    internal (float X, float Z) At(float along, float across) =>
        (Shape.X + along * _cos - across * _sin, Shape.Z + along * _sin + across * _cos);

    internal bool Meets(int minX, int minZ, int maxX, int maxZ) =>
        minX <= Box.MaxX && maxX >= Box.MinX && minZ <= Box.MaxZ && maxZ >= Box.MinZ;

    /// <summary>
    /// The prow's rock in column (<paramref name="x"/>, <paramref name="z"/>) over the ground at row
    /// <paramref name="ground"/>: its lowest and highest rows, the lowest right on the ground where the belly meets it.
    /// False where the prow has none.
    /// </summary>
    internal bool TryColumn(int x, int z, int ground, out int bottom, out int top)
    {
        bottom = top = 0;
        var dx = x - Shape.X;
        var dz = z - Shape.Z;
        var along = dx * _cos + dz * _sin;
        if (along < -CliffProwConfig.BackBlocks || along > Shape.Reach) return false;
        var out01 = MathF.Max(along, 0f) / Shape.Reach;
        var across = dz * _cos - dx * _sin - Shape.Bend * out01 * out01;
        if (MathF.Abs(across) > Shape.RootHalfWidth + CliffProwConfig.FlareBlocks + Rough) return false;

        var outline = _outline.GetNoise(x, z);
        var flute = _flutes.GetNoise(x, z);
        var half = HalfWidthAt(along) + CliffProwConfig.OutlineBlocks * outline + CliffProwConfig.FluteBlocks * flute;
        var side = MathF.Abs(across) / MathF.Max(half, 0.1f);
        if (side >= 1f) return false;

        var level = Shape.Top + Shape.Rise * MathF.Max(along, 0f)
            + CliffProwConfig.TopBlocks * _topNoise.GetNoise(x, z) * MathUtils.SmoothStep(0f, 14f, along)
            - 2f * MathUtils.SmoothStep(0.8f, 1f, side);
        // Behind the edge it only evens the land out, rising off it slowly at first and closing any gully by the edge
        if (along < 0f)
        {
            var back = 1f + along / CliffProwConfig.BackBlocks;
            level = MathF.Min(level, ground + 7f * back + 40f * back * back * back);
        }
        top = (int)MathF.Floor(level);
        if (top <= ground) return false;

        var thickness = Shape.TipThickness
            + (Shape.FootDepth - Shape.TipThickness) * MathF.Pow(1f - out01, Shape.Sweep);
        thickness *= 1f - CliffProwConfig.SideCut * side * side * side;
        var unlit = MathF.Max(half - MathF.Abs(across) - CliffProwConfig.LitDepth, 0f);
        thickness += CliffProwConfig.KeelRate * unlit * unlit;
        // The thin tip stays whole and even, the thick belly is the roughest
        thickness += (CliffProwConfig.BellyFluteBlocks * flute + CliffProwConfig.OutlineBlocks * outline)
                     * MathF.Min(thickness / CliffProwConfig.FullRoughThickness, 1f);
        bottom = top + 1 - Math.Max((int)MathF.Round(thickness), CliffProwConfig.LeastThickness);
        if (along < 0f || bottom <= ground + CliffProwConfig.LeastGap) bottom = ground + 1;
        return true;
    }

    /// <summary>Whether a tree candidate at (<paramref name="x"/>, <paramref name="z"/>) gives way to the prow's open top, by
    /// its 0..1 <paramref name="relativeHash"/>: most of them on the prow, all of them toward the tip.</summary>
    internal bool ClearsTree(int x, int z, float relativeHash)
    {
        var dx = x - Shape.X;
        var dz = z - Shape.Z;
        var along = dx * _cos + dz * _sin;
        if (along < 0f || along > Shape.Reach) return false;
        var out01 = along / Shape.Reach;
        var across = dz * _cos - dx * _sin - Shape.Bend * out01 * out01;
        return MathF.Abs(across) < HalfWidthAt(along) + Rough
               && (relativeHash >= CliffProwConfig.TreeKeep || out01 > CliffProwConfig.TreelessFrom);
    }

    /// <summary>Half the prow's smooth width <paramref name="along"/> blocks out: flared into the wall, narrowing evenly and
    /// rounded off over the tip's own half width.</summary>
    internal float HalfWidthAt(float along)
    {
        var out01 = Math.Clamp(along / Shape.Reach, 0f, 1f);
        var half = MathUtils.Lerp(Shape.RootHalfWidth, Shape.TipHalfWidth, MathF.Pow(out01, 1.15f));
        var flare = 1f - Math.Clamp(along / CliffProwConfig.FlareLength, 0f, 1f);
        half += CliffProwConfig.FlareBlocks * flare * flare;
        var cap = (along - (Shape.Reach - Shape.TipHalfWidth)) / Shape.TipHalfWidth;
        return cap <= 0f ? half : half * MathF.Sqrt(MathF.Max(1f - cap * cap, 0f));
    }
}
