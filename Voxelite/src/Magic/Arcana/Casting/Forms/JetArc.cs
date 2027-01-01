using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// The path of water's jet, GL-free and shared by the side that delivers it and every side that draws it: a drop
/// flown from the staff's tip at <see cref="FormFlightConfig.JetSpeed"/> under
/// <see cref="FormFlightConfig.JetGravity"/>, so the stream bends a little, in stretches of
/// <see cref="FormFlightConfig.JetStepBlocks"/> until its reach is spent, a solid cell or a fluid stops it, or a mob's
/// body is in the way.
/// </summary>
internal static class JetArc
{
    /// <summary>The most points a traced jet has.</summary>
    public const int MaxPoints = 64;

    /// <summary>
    /// Traces the jet into <paramref name="points"/> (at least <see cref="MaxPoints"/> long) and returns how many it
    /// wrote, the first being <paramref name="origin"/>. <paramref name="mob"/> is the mob that stopped it and
    /// <paramref name="cell"/> the cell, each null when it was not that.
    /// </summary>
    public static int Trace(Vector3 origin, Vector3 direction, float reach, float halfWidth, ChunkManager chunks,
        IReadOnlyList<Mob>? mobs, Span<Vector3> points, out Mob? mob, out Vector3? cell)
    {
        mob = null;
        cell = null;
        var position = origin;
        var velocity = direction * FormFlightConfig.JetSpeed;
        var dt = FormFlightConfig.JetStepBlocks / FormFlightConfig.JetSpeed;
        var count = 0;
        points[count++] = position;
        for (var flown = 0f; flown < reach && count < MaxPoints; flown += FormFlightConfig.JetStepBlocks)
        {
            velocity.Y -= FormFlightConfig.JetGravity * dt;
            position += velocity * dt;
            points[count++] = position;
            var (x, y, z) = position.BlockCell();
            if (chunks.TryGetCell(x, y, z, out var id, out _) && (BlockType.IsSolid(id) || BlockType.IsFluid(id)))
            {
                cell = new Vector3(x, y, z);
                break;
            }
            if (mobs == null || FormTargets.FirstIn(mobs, position, halfWidth) is not { } struck) continue;
            mob = struck;
            break;
        }
        return count;
    }

    /// <summary>The jet's half width for a reading of <paramref name="size"/>.</summary>
    public static float HalfWidthOf(float size) => MathF.Max(0.15f, size * FormFlightConfig.JetHalfWidthPerSize);
}
