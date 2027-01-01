using System;

namespace VoxelEngine.Railway;

/// <summary>
/// A stretch of one span, from <see cref="From"/> to <see cref="To"/> blocks along it: what a blow of a pickaxe takes up
/// (<see cref="At"/>, the rail aimed at and the one on each side of it) and what the ground lost under it takes
/// (<see cref="TrackWatch"/>). The rest of the span stays (<see cref="TrackCut"/>). GL-free.
/// </summary>
public readonly record struct TrackSection(float From, float To)
{
    /// <summary>How long one rail is taken to be, in blocks.</summary>
    public const float RailBlocks = 1f;

    /// <summary>The shortest piece of a span that may stay behind on its own; a shorter one goes with the section.</summary>
    public const float MinStubBlocks = 1f;

    /// <summary>The rail <paramref name="along"/> blocks along a span of <paramref name="length"/> and its two neighbors.</summary>
    public static TrackSection At(float length, float along) =>
        Fit(length, along - RailBlocks * 1.5f, along + RailBlocks * 1.5f);

    /// <summary>The section between two distances, held to the span and widened over an end too short to stay.</summary>
    public static TrackSection Fit(float length, float from, float to) => new(
        from < MinStubBlocks ? 0f : from,
        to > length - MinStubBlocks ? length : to);

    /// <summary>Whether a distance along the span lies in it.</summary>
    public bool Holds(float along) => along >= From && along <= To;

    /// <summary>The distance along the span of its middle.</summary>
    public float Middle => (From + To) * 0.5f;

    /// <summary>How long it is, in blocks.</summary>
    public float Length => MathF.Max(0f, To - From);
}
