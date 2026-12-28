namespace VoxelEngine.Effects.Water.Shores;

/// <summary>
/// How the waves of a fluid run up its shores (<c>flow.waves</c>): one comes every <paramref name="Every"/> seconds, rises
/// <paramref name="From"/> blocks out, takes <paramref name="Approach"/> seconds to the edge, spills up to
/// <paramref name="Reach"/> blocks over it and is back after <paramref name="Wash"/> seconds more. Its crest stands
/// <paramref name="Height"/> blocks over the surface and breaks into <paramref name="Foam"/> (0..1) of foam. At a wall it washes
/// up to <paramref name="Climb"/> blocks up the face instead.
/// </summary>
public sealed record ShoreProfile(float Every, float From, float Approach, float Reach, float Wash, float Height, float Foam,
    float Climb);
