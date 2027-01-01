using System;
using System.Numerics;

namespace VoxelEngine.Data;

/// <summary>
/// What a vertex of a rooted plant knows of its plant, packed into <see cref="Vertex.WaterSurface"/>: the way from the
/// vertex to the plant's stem (the middle of its cell) in bits 0-4 (x) and 5-9 (z), in <see cref="OffsetSteps"/> steps a
/// block from -1 on, and the plant's height in <see cref="HeightSteps"/> steps a block, less one, in bits 10-13. Bit 14 is
/// always set, so a code is never 0. The way only has to lead into the right cell (<see cref="StemOf"/>), so every vertex
/// of a plant bends by the very same stem. <c>FloraPush</c> in test-vertex.glsl and shadow-vertex.glsl unpacks it.
/// </summary>
public static class StemCode
{
    /// <summary>The tallest plant a code holds, in blocks: two cells.</summary>
    public const float MaxHeight = HeightMask / (float)HeightSteps + 1f / HeightSteps;

    private const int OffsetSteps = 16;
    private const int HeightSteps = 8;
    private const int OffsetMask = 31;
    private const int HeightMask = 15;
    private const int Marker = 1 << 14;

    /// <summary>The water word of a model vertex at <paramref name="position"/> in its cell: the code of its plant of
    /// <paramref name="plantHeight"/> blocks, or <paramref name="waterSurface"/> untouched where that is 0 (no plant that
    /// bends).</summary>
    internal static ushort Word(Vector3 position, float plantHeight, ushort waterSurface) =>
        plantHeight > 0f ? Encode(new Vector2(0.5f - position.X, 0.5f - position.Z), plantHeight) : waterSurface;

    /// <summary>Packs the way to the stem, along x and z, and the plant's height.</summary>
    public static ushort Encode(Vector2 toStem, float height)
    {
        var tall = Math.Clamp((int)MathF.Ceiling(height * HeightSteps) - 1, 0, HeightMask);
        return (ushort)(Marker | tall << 10 | Offset(toStem.Y) << 5 | Offset(toStem.X));

        static int Offset(float blocks) => Math.Clamp((int)MathF.Round((blocks + 1f) * OffsetSteps), 0, OffsetMask);
    }

    /// <summary>Inverse of <see cref="Encode"/>.</summary>
    public static (Vector2 ToStem, float Height) Decode(ushort code) =>
        (new Vector2(code & OffsetMask, code >> 5 & OffsetMask) / OffsetSteps - Vector2.One,
            ((code >> 10 & HeightMask) + 1) / (float)HeightSteps);

    /// <summary>Where the stem of a vertex at <paramref name="at"/> (x and z in its mesh) stands: the middle of its cell.</summary>
    public static Vector2 StemOf(Vector2 at, ushort code)
    {
        var near = at + Decode(code).ToStem;
        return new Vector2(MathF.Floor(near.X) + 0.5f, MathF.Floor(near.Y) + 0.5f);
    }
}
