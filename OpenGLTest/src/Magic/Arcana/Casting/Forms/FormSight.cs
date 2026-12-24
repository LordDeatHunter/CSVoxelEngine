using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Where a form that flies through plants is aimed, GL-free and shared by the side that delivers it and every side
/// that draws it: the caster's look is followed to the first solid cell, fluid or mob (a tuft of grass does not stop
/// it, as it does not stop the form), and the form leaves the staff's tip toward that point, so what the crosshair
/// is on is what it flies at.
/// </summary>
internal static class FormSight
{
    private const float StepBlocks = 0.2f;
    private const float ProbeHalfExtent = 0.12f;

    /// <summary>
    /// Follows the line from <paramref name="from"/> along <paramref name="direction"/> for at most
    /// <paramref name="reach"/> blocks and returns where it ends: in the first solid or fluid cell
    /// (<paramref name="cell"/>), on the first mob (<paramref name="mob"/>), or at its reach.
    /// </summary>
    public static Vector3 Land(Vector3 from, Vector3 direction, float reach, ChunkManager chunks,
        IReadOnlyList<Mob>? mobs, out Mob? mob, out Vector3? cell)
    {
        mob = null;
        cell = null;
        var point = from;
        for (var flown = 0f; flown < reach; flown += StepBlocks)
        {
            point = from + direction * MathF.Min(flown + StepBlocks, reach);
            var (x, y, z) = point.BlockCell();
            if (chunks.TryGetCell(x, y, z, out var id, out _) && (BlockType.IsSolid(id) || BlockType.IsFluid(id)))
            {
                cell = new Vector3(x, y, z);
                return point;
            }
            if (mobs == null || FormTargets.FirstIn(mobs, point, ProbeHalfExtent) is not { } struck) continue;
            mob = struck;
            return point;
        }
        return point;
    }

    /// <summary>The unit direction a form leaves <paramref name="origin"/> (the staff's tip) in to fly at what the
    /// look from <paramref name="eye"/> along <paramref name="look"/> lands on within <paramref name="reach"/>.</summary>
    public static Vector3 Aim(Vector3 eye, Vector3 look, Vector3 origin, float reach, ChunkManager chunks,
        IReadOnlyList<Mob>? mobs)
    {
        look = look.NormalizeSafeOr(-Vector3.UnitZ);
        var way = Land(eye, look, reach, chunks, mobs, out _, out _) - origin;
        // A point at the tip itself gives no direction: the form then leaves along the look
        return way.LengthSquared() < 1f ? look : Vector3.Normalize(way);
    }

    /// <summary>The direction <paramref name="cast"/> flies in: aimed through plants for a cast from a staff, as
    /// given for a delivery a trait sent on.</summary>
    public static Vector3 DirectionOf(FormCast cast) => cast.Secondary
        ? cast.Direction
        : Aim(cast.Caster.Eye, cast.Caster.Forward, cast.Origin, MathF.Max(cast.Reading.Reach, CircleCastConfig.MinAimBlocks),
            cast.World.Chunks, cast.World.Mobs);
}
