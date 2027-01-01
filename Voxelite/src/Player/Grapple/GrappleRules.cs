using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;

namespace VoxelEngine.Player.Grapple;

/// <summary>
/// The grappling hook's shared rules, GL-free, read alike by the thrower's client (<see cref="GrappleHook"/>) and the
/// server judging its reports: what a hook bites (a solid cell: plants, fluids, leaves and clouds let it through), where
/// the rope is tied to the body, and when terrain cuts the rope's straight line.
/// </summary>
public static class GrappleRules
{
    /// <summary>Whether a hook bites a cell holding <paramref name="blockId"/> in <paramref name="state"/>: a solid cell
    /// the body would collide with, not a pass-through one (leaves) nor a sink one (a cloud).</summary>
    public static bool Bites(ushort blockId, byte state) =>
        BlockType.IsSolidCell(blockId, state) && BlockType.MovementSpeedOf(blockId) <= 0f && BlockType.SinkOf(blockId) <= 0f;

    /// <summary>Whether the cell holding <paramref name="point"/> is one a hook bites. An unloaded cell reads as air.</summary>
    public static bool BitesAt(Vector3 point, ChunkManager chunks)
    {
        var (x, y, z) = point.BlockCell();
        return Bites(chunks.GetBlockGlobal(x, y, z), chunks.GetStateGlobal(x, y, z));
    }

    /// <summary>The sound a hook biting at <paramref name="anchor"/> makes: the thunk of the block it bit being placed.</summary>
    public static string BiteSfx(Vector3 anchor, ChunkManager chunks)
    {
        var (x, y, z) = anchor.BlockCell();
        return BlockType.PlaceSfxOf(chunks.GetBlockGlobal(x, y, z)) ?? Audio.SfxLibrary.StoneGroup;
    }

    /// <summary>Where the rope is tied to a body whose eye is at <paramref name="eye"/>: the hand it was thrown from.</summary>
    public static Vector3 Hand(Vector3 eye) => eye - new Vector3(0f, GrappleConfig.HandDropBlocks, 0f);

    /// <summary>The eye a rope tied at <paramref name="anchor"/> pivots: the anchor raised by the hand's drop, so the
    /// rope's limit on the hand is the same limit on the eye.</summary>
    public static Vector3 EyePivot(Vector3 anchor) => anchor + new Vector3(0f, GrappleConfig.HandDropBlocks, 0f);

    /// <summary>
    /// Whether a cell the hook bites lies on the straight line from <paramref name="hand"/> to <paramref name="anchor"/>,
    /// apart from the anchor's own cell: terrain cutting the rope. Sampled at <see cref="GrappleConfig.FlightProbeBlocks"/>.
    /// </summary>
    public static bool LineCut(Vector3 hand, Vector3 anchor, ChunkManager chunks)
    {
        var delta = anchor - hand;
        var length = delta.Length();
        if (length < 1e-3f) return false;
        var anchorCell = anchor.BlockCell();
        var samples = (int)MathF.Ceiling(length / GrappleConfig.FlightProbeBlocks);
        for (var i = 0; i < samples; i++)
        {
            var point = hand + delta * (i / (float)samples);
            if (point.BlockCell() == anchorCell) return false;
            if (BitesAt(point, chunks)) return true;
        }
        return false;
    }

    /// <summary>
    /// Flies a hook from <paramref name="from"/> <paramref name="distance"/> blocks along the unit
    /// <paramref name="direction"/>: the first point a bitten cell is met at, just inside its face
    /// (<see cref="GrappleConfig.BiteDepthBlocks"/>), or null when the path stays clear.
    /// </summary>
    public static Vector3? FirstBite(Vector3 from, Vector3 direction, float distance, ChunkManager chunks)
    {
        var samples = Math.Max(1, (int)MathF.Ceiling(distance / GrappleConfig.FlightProbeBlocks));
        var previous = from;
        for (var i = 1; i <= samples; i++)
        {
            var point = from + direction * (distance * i / samples);
            if (!BitesAt(point, chunks))
            {
                previous = point;
                continue;
            }
            // Halve the step down to the face the hook went in through, then sink it a hair past it
            var outside = previous;
            var inside = point;
            for (var k = 0; k < 8; k++)
            {
                var middle = (outside + inside) * 0.5f;
                if (BitesAt(middle, chunks)) inside = middle;
                else outside = middle;
            }
            var bite = outside + direction * GrappleConfig.BiteDepthBlocks;
            return BitesAt(bite, chunks) ? bite : inside;
        }
        return null;
    }

    /// <summary>
    /// The first mob a hook's tip, a box of <paramref name="halfExtent"/>, meets on its way from <paramref name="from"/>
    /// <paramref name="distance"/> blocks along the unit <paramref name="direction"/>, and where the tip is then; null
    /// when it meets none. A mob a player keeps (a pet, a mount) is flown past.
    /// </summary>
    public static (Mob Mob, Vector3 Point)? FirstMob(Vector3 from, Vector3 direction, float distance, float halfExtent,
        IReadOnlyList<Mob>? mobs)
    {
        if (mobs == null || mobs.Count == 0) return null;
        var samples = Math.Max(1, (int)MathF.Ceiling(distance / GrappleConfig.StrikeProbeBlocks));
        for (var i = 1; i <= samples; i++)
        {
            var point = from + direction * (distance * i / samples);
            if (ThrownProjectile.FindMobHit(point, halfExtent, mobs) is { IsKept: false } mob) return (mob, point);
        }
        return null;
    }

    /// <summary>
    /// The server's check of a reported hold: the thrower wears a hook (<paramref name="reach"/> is its reach, null for
    /// none), the anchor's cell is one a hook bites, and the anchor lies within the reach (plus
    /// <see cref="GrappleConfig.ServerReachSlackBlocks"/>) of the body's accepted eye.
    /// </summary>
    public static bool HoldAllowed(float? reach, Vector3 eye, Vector3 anchor, ChunkManager chunks) =>
        reach is { } r && BitesAt(anchor, chunks)
                       && Vector3.Distance(Hand(eye), anchor) <= r + GrappleConfig.ServerReachSlackBlocks;
}
