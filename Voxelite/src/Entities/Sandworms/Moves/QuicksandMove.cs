using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms.Moves;

/// <summary>The quicksand: the head comes up, swells, and heaves a glob of wet sand at the marked spot its target stands on
/// (<see cref="Take"/>); where it lands the sand turns soft for a while and drags at whoever wades in it. Enraged, a second
/// glob lands beside the first, the way its target runs. The leap that follows comes down on whoever is still in it.</summary>
internal sealed class QuicksandMove() : SandwormMove(SandwormConfig.QuicksandFirstSeconds)
{
    private readonly List<Vector3> _due = [];
    private bool _thrown;

    /// <inheritdoc />
    public override bool Stands => true;

    /// <summary>Moves the spots of the globs heaved this frame to <paramref name="into"/>.</summary>
    public void Take(List<Vector3> into)
    {
        into.AddRange(_due);
        _due.Clear();
    }

    /// <summary>The ground point glob <paramref name="index"/> is heaved at, from the brain's surface point and
    /// yaw.</summary>
    public static Vector3 SpotOf(Vector3 point, float yaw, int index) =>
        point + new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)) * (SandwormConfig.QuicksandSpreadBlocks * index);

    /// <summary>How many globs an <paramref name="enraged"/> worm heaves.</summary>
    public static int GlobsOf(bool enraged) => enraged ? 2 : 1;

    /// <inheritdoc />
    public override SandwormPhase Phase => SandwormPhase.Quicksand;

    /// <inheritdoc />
    public override bool Wants(SandwormBrain brain, in SandwormSenses senses, Vector3 target, float distance) =>
        distance >= SandwormConfig.QuicksandMinRange && distance <= SandwormConfig.QuicksandMaxRange;

    /// <inheritdoc />
    public override void Begin(SandwormBrain brain, in SandwormSenses senses, Vector3 target)
    {
        _thrown = false;
        var runs = SandwormBrain.Horizontal(senses.TargetVelocity);
        if (runs.LengthSquared() < 1f) runs = SandwormBrain.Horizontal(target - senses.Head);
        brain.MarkSurface(new Vector3(target.X, senses.GroundY, target.Z), MathF.Atan2(runs.X, runs.Z));
        brain.Enter(SandwormPhase.Quicksand);
    }

    /// <inheritdoc />
    public override bool Step(SandwormBrain brain, float dt, in SandwormSenses senses)
    {
        brain.HoldOver(senses, SandwormConfig.QuicksandHeadHeight, dt, SandwormConfig.CallRiseRate);
        brain.Telegraph = MathUtils.Clamp01(brain.PhaseSeconds / SandwormConfig.QuicksandWindupSeconds);
        if (!_thrown && brain.PhaseSeconds >= SandwormConfig.QuicksandWindupSeconds)
        {
            _thrown = true;
            for (var i = 0; i < GlobsOf(brain.Enraged); i++) _due.Add(SpotOf(brain.SurfacePoint, brain.SurfaceYaw, i));
        }
        if (brain.PhaseSeconds < SandwormConfig.QuicksandWindupSeconds + SandwormConfig.QuicksandRecoverSeconds) return false;
        Rest(brain, SandwormConfig.QuicksandCooldownSeconds, SandwormConfig.QuicksandCooldownMinSeconds);
        return true;
    }

    /// <inheritdoc />
    public override void After(SandwormBrain brain, in SandwormSenses senses)
    {
        if (senses.Target is { } target && SandwormBrain.Horizontal(target - senses.Head).Length() is >= SandwormConfig.LeapMinRange
                and <= SandwormConfig.LeapMaxRange)
            brain.FollowWith(SandwormPhase.Leap);
    }
}
