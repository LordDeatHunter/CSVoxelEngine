using System;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms.Moves;

/// <summary>The leap: the worm draws its head up out of the sand, then throws its whole body in one high arc at the spot
/// its target is running to, which is marked, and goes back under there with the shockwave of a dive. Under the arc one is
/// safe from everything but the head.</summary>
internal sealed class LeapMove() : SandwormMove(SandwormConfig.LeapFirstSeconds)
{
    private bool _flying;

    /// <inheritdoc />
    public override SandwormPhase Phase => SandwormPhase.Leap;

    /// <inheritdoc />
    public override bool Wants(SandwormBrain brain, in SandwormSenses senses, Vector3 target, float distance) =>
        distance >= SandwormConfig.LeapMinRange && distance <= SandwormConfig.LeapMaxRange
        && TakeChance(brain, SandwormConfig.LeapChance);

    /// <inheritdoc />
    public override void Begin(SandwormBrain brain, in SandwormSenses senses, Vector3 target)
    {
        _flying = false;
        Aim(brain, senses, target);
        brain.Enter(SandwormPhase.Leap);
    }

    /// <inheritdoc />
    public override bool Step(SandwormBrain brain, float dt, in SandwormSenses senses)
    {
        brain.Telegraph = MathUtils.Clamp01(brain.PhaseSeconds / (SandwormConfig.LeapWindupSeconds + SandwormConfig.LeapFlightSeconds));
        if (!_flying)
        {
            brain.HoldOver(senses, SandwormConfig.LeapHeadHeight, dt, SandwormConfig.CallRiseRate);
            if (senses.Target is { } target) Aim(brain, senses, target);
            if (brain.PhaseSeconds < SandwormConfig.LeapWindupSeconds) return false;
            _flying = true;
            brain.Heading = brain.SurfaceYaw;
            brain.Velocity = BodyMotion.Lob(brain.SurfacePoint - senses.Head, SandwormConfig.LeapFlightSeconds);
            return false;
        }

        brain.Velocity -= new Vector3(0f, BodyMotion.Gravity * dt, 0f);
        var down = brain.Velocity.Y < 0f && senses.Head.Y <= senses.GroundY - SandwormConfig.BurrowDepthBlocks * 0.5f;
        if (!down) return false;
        brain.NoteDive(new Vector3(senses.Head.X, senses.GroundY, senses.Head.Z));
        Rest(brain, SandwormConfig.LeapCooldownSeconds, SandwormConfig.LeapCooldownMinSeconds);
        return true;
    }

    /// <inheritdoc />
    public override void After(SandwormBrain brain, in SandwormSenses senses) => brain.PrimeSlam();

    // It lands where the target will be by then, as far as it can tell; the spot is fixed once it is in the air
    private static void Aim(SandwormBrain brain, in SandwormSenses senses, Vector3 target)
    {
        var spot = SandwormBrain.Lead(target, senses.TargetVelocity, SandwormConfig.LeapFlightSeconds * SandwormConfig.LeapLeadShare);
        var way = SandwormBrain.Horizontal(spot - senses.Head);
        var reach = way.Length();
        if (reach > SandwormConfig.LeapMaxRange) spot = senses.Head + way * (SandwormConfig.LeapMaxRange / reach);
        brain.MarkSurface(new Vector3(spot.X, senses.GroundY, spot.Z), MathF.Atan2(way.X, way.Z));
    }
}
