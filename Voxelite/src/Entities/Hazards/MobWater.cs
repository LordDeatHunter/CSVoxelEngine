using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.StatusEffects;

namespace VoxelEngine.Entities.Hazards;

/// <summary>
/// The rule of a mob water hurts (a kind whose entity file's <c>weakTo</c> names <see cref="SoakedEffect"/>: the
/// magmaborn), GL-free: its body box touches water, standing or flowing, or it is still soaked from a splash or a spell.
/// <see cref="MobHazards"/> bills it in the authoritative simulation; the steam and the hiss
/// (<see cref="Particles.WaterScaldEffects"/>) ask the same question on every side that draws.
/// </summary>
public static class MobWater
{
    /// <summary>The status effect of a body wet through (<c>assets/data/effects/soaked.json</c>).</summary>
    public const string SoakedEffect = "soaked";

    /// <summary>Whether a cell of block <paramref name="id"/> is full of water: water itself, or a plant standing in it.</summary>
    public static bool IsWater(ushort id) =>
        BlockType.IsWater(id) || (!BlockType.IsFluid(id) && BlockType.HoldsFluid(id));

    /// <summary>Whether any cell of the body box centered at <paramref name="center"/> (horizontal half extent
    /// <paramref name="halfExtent"/>, vertical <paramref name="halfHeight"/>) holds water. An unloaded cell does not.</summary>
    public static bool BodyInWater(Vector3 center, float halfExtent, float halfHeight, ChunkManager chunks)
    {
        var half = new Vector3(halfExtent, halfHeight, halfExtent);
        VoxelCoords.CellRange(center - half, center + half, out var minX, out var minY, out var minZ, out var maxX, out var maxY, out var maxZ);
        for (var x = minX; x <= maxX; x++)
        for (var y = minY; y <= maxY; y++)
        for (var z = minZ; z <= maxZ; z++)
            if (chunks.TryGetCell(x, y, z, out var id, out _) && IsWater(id))
                return true;
        return false;
    }

    /// <summary>Whether <paramref name="mob"/> is wet through (its effects, the server's mirror on a client).</summary>
    public static bool IsSoaked(Mob mob) =>
        mob.Effects.Mask != 0 && StatusEffectRegistry.TryGet(SoakedEffect, out var soaked)
                              && mob.Effects.IsActive(soaked);

    /// <summary>Whether water is hurting <paramref name="mob"/> right now: it is a kind water hurts, and it stands in some
    /// or is soaked.</summary>
    public static bool Scalds(Mob mob, ChunkManager chunks) =>
        mob.Harm.Water && !mob.IsDying
                       && (IsSoaked(mob) || BodyInWater(mob.Position, mob.BodyHalfExtent, mob.BodyHalfHeight, chunks));
}
