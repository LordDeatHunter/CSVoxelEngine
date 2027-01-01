using System;
using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>What <c>linger</c> and <c>cloud</c> share: where a zone goes for a landing, and when one may be left.</summary>
internal static class ZoneTraits
{
    /// <summary>
    /// Whether a trait may leave something where <paramref name="cast"/> just landed: never for a delivery a trait
    /// sent on, and at most once per <paramref name="gapSeconds"/> for one caster, so the many landings of one cast
    /// (a splash, a run of spikes, a held form's ticks) leave one.
    /// </summary>
    public static bool MayLeave(FormCast cast, string traitId, float gapSeconds) =>
        !cast.Secondary && cast.World.Gate.Open(cast.Caster, traitId, cast.World.Now, gapSeconds);

    /// <summary>The top of the ground at or under <paramref name="point"/>, within
    /// <see cref="TraitEffectConfig.PatchGroundSearchBlocks"/>; null over a deeper drop.</summary>
    public static Vector3? GroundUnder(FormWorld world, Vector3 point)
    {
        var x = MathUtils.FloorToInt(point.X);
        var z = MathUtils.FloorToInt(point.Z);
        var top = MathUtils.FloorToInt(point.Y + 0.5f);
        for (var y = top; y >= top - TraitEffectConfig.PatchGroundSearchBlocks; y--)
        {
            if (!world.Chunks.TryGetCell(x, y, z, out var id, out _)) return null;
            if (BlockType.IsSolid(id) || BlockType.IsFluid(id)) return new Vector3(point.X, y + 1f, point.Z);
        }
        return null;
    }

    /// <summary>The middle of the top face of <paramref name="cell"/>.</summary>
    public static Vector3 TopOf(Vector3 cell) => new(MathF.Floor(cell.X) + 0.5f, MathF.Floor(cell.Y) + 1f, MathF.Floor(cell.Z) + 0.5f);
}
