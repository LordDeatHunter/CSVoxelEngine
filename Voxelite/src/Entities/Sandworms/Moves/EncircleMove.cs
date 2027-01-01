using System;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms.Moves;

/// <summary>The encircle (CB-13), enraged only: the worm circles its target under the sand, the circle following it, then
/// a ring of eruptions with one gap closes in on where it stood (<see cref="SandRing"/>) while the worm goes on
/// round. Whoever is still inside when the last ring is up is struck at from below.</summary>
internal sealed class EncircleMove() : SandwormMove(0f)
{
    private Vector3 _center;
    private float _angle;

    /// <summary>The closing ring running now, or null.</summary>
    public SandRing? Ring { get; private set; }

    /// <inheritdoc />
    public override SandwormPhase Phase => SandwormPhase.Circle;

    /// <inheritdoc />
    public override bool Wants(SandwormBrain brain, in SandwormSenses senses, Vector3 target, float distance) =>
        brain.Enraged && distance >= SandwormConfig.RingMinRange && distance <= SandwormConfig.RingMaxRange;

    /// <inheritdoc />
    public override void Begin(SandwormBrain brain, in SandwormSenses senses, Vector3 target)
    {
        _center = target;
        _angle = brain.YawRound(target, senses.Head);
        brain.Enter(SandwormPhase.Circle);
    }

    /// <summary>Closes a ring on <paramref name="center"/> (ground level) at once, its gap facing
    /// <paramref name="gapYaw"/>.</summary>
    public void StartRing(SandwormBrain brain, Vector3 center, float gapYaw)
    {
        _center = center;
        brain.Heading = gapYaw;
        brain.MarkSurface(center, gapYaw);
        Ring = new SandRing(center, gapYaw);
        brain.Enter(SandwormPhase.Ring);
    }

    /// <inheritdoc />
    public override bool Step(SandwormBrain brain, float dt, in SandwormSenses senses)
    {
        if (Ring == null)
        {
            if (senses.Target is { } target) _center = target;
            GoRound(brain, dt, senses);
            brain.MarkSurface(new Vector3(_center.X, senses.GroundY, _center.Z), brain.SurfaceYaw);
            brain.Telegraph = MathUtils.Clamp01(brain.PhaseSeconds / SandwormConfig.CircleSeconds);
            brain.Shake = brain.Telegraph * 0.6f;
            if (brain.PhaseSeconds >= SandwormConfig.CircleSeconds)
                StartRing(brain, brain.SurfacePoint, brain.Roll() * MathF.Tau);
            return false;
        }

        GoRound(brain, dt, senses);
        brain.Telegraph = 1f;
        Ring.Tick(dt, brain.Marks, brain.Bursts);
        brain.Eruption = new SandEruption(Ring, SandwormConfig.RingRadius, SandwormConfig.RingHeight,
            SandwormConfig.RingDamage, SandwormConfig.RingLift);
        if (!Ring.Done) return false;
        Ring = null;
        Rest(brain, SandwormConfig.RingCooldownSeconds, SandwormConfig.RingCooldownMinSeconds);
        return true;
    }

    /// <inheritdoc />
    public override void After(SandwormBrain brain, in SandwormSenses senses)
    {
        if (senses.Target is { } target && SandwormBrain.Horizontal(target - _center).Length() <= SandwormConfig.RingStartRadius)
            brain.LockOn(senses, target);
    }

    private void GoRound(SandwormBrain brain, float dt, in SandwormSenses senses)
    {
        _angle += MathF.Tau * SandwormConfig.CircleTurnsPerSecond * dt;
        var goal = _center + new Vector3(MathF.Sin(_angle), 0f, MathF.Cos(_angle)) * SandwormConfig.CircleRadiusBlocks;
        brain.SwimTo(senses, goal, brain.Furious(SandwormConfig.DigSpeed, SandwormConfig.DigSpeedMax) * 1.5f, dt);
    }
}
