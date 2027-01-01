using System;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms.Moves;

/// <summary>The sand ridge (CB-9): the worm drives a ridge of sand along the line to where its target is going
/// (<see cref="SandRidge"/>) and swims under its front, then turns back to its target while the last of it
/// erupts.</summary>
internal sealed class RidgeMove() : SandwormMove(0f)
{
    /// <summary>The ridge running now, or null.</summary>
    public SandRidge? Ridge { get; private set; }

    /// <inheritdoc />
    public override SandwormPhase Phase => SandwormPhase.Ridge;

    /// <inheritdoc />
    public override bool Wants(SandwormBrain brain, in SandwormSenses senses, Vector3 target, float distance) =>
        distance >= SandwormConfig.RidgeMinRange && distance <= SandwormConfig.RidgeMaxRange
        && TakeChance(brain, SandwormConfig.RidgeChance);

    /// <inheritdoc />
    public override void Begin(SandwormBrain brain, in SandwormSenses senses, Vector3 target)
    {
        var aim = SandwormBrain.Lead(target, senses.TargetVelocity, SandwormConfig.LeadMaxSeconds * 0.5f) - senses.Head;
        var start = new Vector3(senses.Head.X, senses.GroundY, senses.Head.Z);
        Ridge = new SandRidge(start, aim);
        brain.Heading = MathF.Atan2(Ridge.Direction.X, Ridge.Direction.Z);
        brain.MarkSurface(start, brain.Heading);
        brain.Enter(SandwormPhase.Ridge);
    }

    /// <inheritdoc />
    public override bool Step(SandwormBrain brain, float dt, in SandwormSenses senses)
    {
        if (Ridge == null) return true;
        Ridge.Tick(dt, brain.Marks, brain.Bursts);
        brain.Eruption = new SandEruption(Ridge, SandwormConfig.RidgeRadius, SandwormConfig.RidgeHeight,
            SandwormConfig.RidgeDamage, SandwormConfig.RidgeLift);
        if (Ridge.Done)
        {
            Ridge = null;
            Rest(brain, SandwormConfig.RidgeCooldownSeconds, SandwormConfig.RidgeCooldownMinSeconds);
            return true;
        }

        var direction = Ridge.Direction;
        if (Ridge.FrontDone && senses.Target is { } target && SandwormBrain.Horizontal(target - senses.Head) is var to
            && to.LengthSquared() > 1f)
            direction = Vector3.Normalize(to);
        brain.Swim(senses, direction, SandwormConfig.RidgeSpeed, dt);
        return false;
    }
}
