using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Networking.ServerSide;

namespace VoxelEngine.Player.Riding;

/// <summary>What the server remembers between a rider's states (<see cref="MountMoveRules.Judge"/>).</summary>
public sealed class MountJudgeState
{
    /// <summary>The distance the mount may still cover: its pace saved up, at most <see cref="TamingConfig.SpeedBurstBlocks"/>.</summary>
    public float Allowance { get; set; } = TamingConfig.SpeedBurstBlocks;

    /// <summary>The feet height a walker last stood at (its jump is measured from there).</summary>
    public float GroundFeetY { get; set; } = float.NaN;

    /// <summary>Seconds a walker has been off the ground without coming down.</summary>
    public float HoverSeconds { get; set; }
}

/// <summary>
/// The server's check of a ridden mount's motion, which a rider's client predicts with <see cref="MountMotion"/>, GL-free:
/// in place of <see cref="MovementRules"/> for a rider, judged on the mount's feet the reported eye puts it at
/// (<see cref="MountMotion.EyeOverFeet"/>). A move is refused (the client snapped back to the mount) when it outruns
/// the mount's pace (its top speed with slack, saved up to a short burst), when the rider and mount's box would overlap
/// a solid cell, when a walker climbs higher than its jump and step allow or hangs in the air, and when a flyer climbs
/// faster than its climb or above its ceiling. A move over cells the server has not loaded is taken as reported.
/// </summary>
public static class MountMoveRules
{
    // A body this far over a supporting cell still stands on it
    private const float GroundProbeBlocks = 0.1f;
    // The box is judged a hair smaller than the one swept, so a body flush against a wall is not inside it
    private const float Skin = 0.02f;

    /// <summary>
    /// Judges a ridden mount of <paramref name="spec"/> and <paramref name="halfWidth"/> moving from
    /// <paramref name="previousFeet"/> to <paramref name="feet"/> over <paramref name="gapSeconds"/>: <see cref="MoveVerdict.Accepted"/>
    /// or <see cref="MoveVerdict.Rejected"/> (it stays at <paramref name="previousFeet"/>), never clamped, since the
    /// mount and its rider must stay one body.
    /// </summary>
    public static MoveVerdict Judge(Vector3 previousFeet, Vector3 feet, float gapSeconds, MountSpec spec, float halfWidth,
        ChunkManager chunks, MountJudgeState state)
    {
        gapSeconds = Math.Clamp(gapSeconds, 0f, 1f);
        var pace = spec.Speed * TamingConfig.SpeedSlackFactor + TamingConfig.SpeedSlackBlocksPerSecond;
        state.Allowance = MathF.Min(TamingConfig.SpeedBurstBlocks, state.Allowance + pace * gapSeconds);
        var step = feet - previousFeet;
        var across = MathF.Sqrt(step.X * step.X + step.Z * step.Z);
        if (across > state.Allowance) return MoveVerdict.Rejected;

        var center = MountMotion.BoxCenterOf(spec, feet);
        var half = MountMotion.HalfExtentsOf(spec, halfWidth) - new Vector3(Skin);
        if (!IsKnown(center, half, chunks))
        {
            state.Allowance -= across;
            return MoveVerdict.Accepted;
        }
        if (BoxSweep.IsColliding(center, half, chunks)) return MoveVerdict.Rejected;
        // A mount that was wedged where it last stood rose out of it as the ride does, so its rise counts from there
        previousFeet = MountMotion.Unwedged(spec, half, previousFeet, chunks);

        var verdict = spec.Flies
            ? JudgeFlight(previousFeet, feet, gapSeconds, spec, chunks)
            : JudgeWalk(previousFeet, feet, gapSeconds, spec, center, half, chunks, state);
        if (verdict == MoveVerdict.Accepted) state.Allowance -= across;
        return verdict;
    }

    private static MoveVerdict JudgeWalk(Vector3 previousFeet, Vector3 feet, float gapSeconds, MountSpec spec,
        Vector3 center, Vector3 half, ChunkManager chunks, MountJudgeState state)
    {
        if (float.IsNaN(state.GroundFeetY)) state.GroundFeetY = previousFeet.Y;
        var standing = BoxSweep.IsColliding(center - new Vector3(0f, GroundProbeBlocks, 0f), half, chunks);
        var afloat = InFluid(feet, chunks);
        if (standing || afloat)
        {
            state.GroundFeetY = feet.Y;
            state.HoverSeconds = 0f;
            return MoveVerdict.Accepted;
        }

        // Off the ground: no higher than a jump and a step over where it last stood, and coming down in time
        var jumpRise = spec.JumpSpeed * spec.JumpSpeed / (2f * TamingConfig.Gravity);
        if (feet.Y - state.GroundFeetY > jumpRise + spec.StepUp + TamingConfig.RiseSlackBlocks) return MoveVerdict.Rejected;
        state.HoverSeconds = feet.Y < previousFeet.Y - 1e-3f ? 0f : state.HoverSeconds + gapSeconds;
        return state.HoverSeconds > TamingConfig.HoverGraceSeconds ? MoveVerdict.Rejected : MoveVerdict.Accepted;
    }

    private static MoveVerdict JudgeFlight(Vector3 previousFeet, Vector3 feet, float gapSeconds, MountSpec spec,
        ChunkManager chunks)
    {
        var rise = feet.Y - previousFeet.Y;
        if (rise > spec.ClimbSpeed * TamingConfig.SpeedSlackFactor * gapSeconds + TamingConfig.RiseSlackBlocks)
            return MoveVerdict.Rejected;
        // Over its ceiling it may only come down
        var height = MountMotion.HeightOverGround(feet, spec.CeilingBlocks, chunks);
        return rise > 1e-3f && height > spec.CeilingBlocks + TamingConfig.CeilingSlackBlocks
            ? MoveVerdict.Rejected
            : MoveVerdict.Accepted;
    }

    /// <summary>Whether a ridden mount of <paramref name="spec"/> with feet at <paramref name="feet"/> stands on
    /// something (a flyer settled on the ground, a walker off a jump).</summary>
    public static bool Stands(MountSpec spec, float halfWidth, Vector3 feet, ChunkManager chunks) =>
        BoxSweep.IsColliding(MountMotion.BoxCenterOf(spec, feet) - new Vector3(0f, GroundProbeBlocks, 0f),
            MountMotion.HalfExtentsOf(spec, halfWidth) - new Vector3(Skin), chunks);

    // Whether the chunks under the box and just below it are loaded
    private static bool IsKnown(Vector3 center, Vector3 half, ChunkManager chunks)
    {
        var (x, top, z) = (center + new Vector3(0f, half.Y, 0f)).BlockCell();
        var (_, bottom, _) = (center - new Vector3(0f, half.Y + 1f, 0f)).BlockCell();
        return chunks.ChunkAt(x, top, z) != null && chunks.ChunkAt(x, bottom, z) != null;
    }

    private static bool InFluid(Vector3 feet, ChunkManager chunks)
    {
        var (x, y, z) = feet.BlockCell();
        return chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.IsFluid(id);
    }
}
