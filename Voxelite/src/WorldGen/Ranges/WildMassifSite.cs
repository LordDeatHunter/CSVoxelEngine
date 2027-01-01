using System;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// One horn of a <see cref="WildMassifSite"/>: its tip, its rise over the massif's base, its footprint radius, the
/// lobed outline that cuts its aretes and gullies, and the exponent of its concave profile.
/// </summary>
internal readonly record struct MassifHorn(float X, float Z, float Height, float Radius, float Exponent,
    LobedOutline Outline)
{
    /// <summary>The distance of (x, z) from the tip in shares of the outline there: 1 on the outline.</summary>
    internal float Distance(float x, float z)
    {
        var dx = x - X;
        var dz = z - Z;
        return MathF.Sqrt(dx * dx + dz * dz) / (Radius * Outline.Factor(dx, dz));
    }

    /// <summary>The horn's rise at normalized distance <paramref name="r"/>: <c>H (1 - r)^p</c>, a concave flank
    /// from a sharp tip to a shallow foot, 0 at and past the outline.</summary>
    internal float Rise(float r) => r >= 1f ? 0f : Height * MathF.Pow(1f - r, Exponent);

    /// <summary>The flank's slope (blocks per block) at normalized distance <paramref name="r"/>, the outline's own
    /// lobing ignored.</summary>
    internal float Slope(float r) =>
        r >= 1f ? 0f : Exponent * Height * MathF.Pow(1f - r, Exponent - 1f) / Radius;
}

/// <summary>
/// The tarn of a <see cref="WildMassifSite"/>: a small lake in its first saddle at <see cref="Surface"/>, held in by a
/// moraine lip and dam that the height term raises round it.
/// </summary>
internal readonly record struct MassifTarn(float X, float Z, float Radius, int Surface, LobedOutline Outline)
{
    /// <summary>The farthest a column the tarn shapes lies from its center: the lobed shore, the lip and the dam
    /// falling from the lip's height down to <paramref name="baseHeight"/>.</summary>
    internal float Reach(float baseHeight) =>
        Radius * (1f + WildMassifConfig.TarnLobing) + WildMassifConfig.RimWidth
        + MathF.Max(0f, Surface + WildMassifConfig.RimHeight - baseHeight) / WildMassifConfig.DamSlope + 1f;

    /// <summary>Signed blocks of (x, z) past the shore: negative over the water.</summary>
    internal float PastShore(float x, float z)
    {
        var dx = x - X;
        var dz = z - Z;
        return MathF.Sqrt(dx * dx + dz * dz) - Radius * Outline.Factor(dx, dz);
    }
}

/// <summary>
/// One accepted wild massif (<see cref="WildMassifs"/>): its center (the main horn's tip), the base land it rises
/// from, its horns, an optional tarn and how far its columns reach. Immutable and a pure function of its cell and the
/// seed, so it is safe in the verdict cache.
/// </summary>
internal sealed record WildMassifSite(float CenterX, float CenterZ, float Reach, float BaseHeight, MassifHorn[] Horns,
    MassifTarn? Tarn, float TarnReach);
