using System;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms.Moves;

/// <summary>The coil, enraged only: the worm comes up and lays its whole body in a wall round its target, going round and
/// round and drawing in, with one gap between its head and its tail that goes round with it. Whoever is still inside when it
/// has drawn in is struck at from below; one that gets well away breaks it off.</summary>
internal sealed class CoilMove() : SandwormMove(SandwormConfig.CoilFirstSeconds)
{
    private Vector3 _center;
    private float _angle;
    private float _radius;
    private bool _held;

    /// <inheritdoc />
    public override SandwormPhase Phase => SandwormPhase.Coil;

    /// <inheritdoc />
    public override bool Wants(SandwormBrain brain, in SandwormSenses senses, Vector3 target, float distance) =>
        brain.Enraged && distance >= SandwormConfig.CoilMinRange && distance <= SandwormConfig.CoilMaxRange;

    /// <inheritdoc />
    public override void Begin(SandwormBrain brain, in SandwormSenses senses, Vector3 target)
    {
        _center = SandwormBrain.Horizontal(target);
        _angle = brain.YawRound(target, senses.Head);
        _radius = SandwormBrain.Horizontal(senses.Head - target).Length();
        _held = false;
        brain.MarkSurface(new Vector3(_center.X, senses.GroundY, _center.Z), 0f);
        brain.Enter(SandwormPhase.Coil);
    }

    /// <inheritdoc />
    public override bool Step(SandwormBrain brain, float dt, in SandwormSenses senses)
    {
        var over = senses.Target == null;
        if (senses.Target is { } prey)
        {
            var off = SandwormBrain.Horizontal(prey) - _center;
            var distance = off.Length();
            over = distance > SandwormConfig.CoilEscapeBlocks;
            // The wall drifts after its target, slower than anybody walks
            if (distance > 0.1f) _center += off / distance * MathF.Min(distance, SandwormConfig.CoilDriftSpeed * dt);
        }
        var share = MathUtils.Clamp01(brain.PhaseSeconds / SandwormConfig.CoilSeconds);
        _held = !over && share >= 1f;
        if (over || _held)
        {
            Rest(brain, SandwormConfig.CoilCooldownSeconds, SandwormConfig.CoilCooldownMinSeconds);
            return true;
        }

        var radius = MathUtils.Lerp(SandwormConfig.CoilRadiusBlocks, SandwormConfig.CoilEndRadiusBlocks,
            MathUtils.SmoothStep(0.5f, 1f, share));
        _radius = MathUtils.Damp(_radius, radius, SandwormConfig.CoilRadiusRate, dt);
        _angle += SandwormConfig.CoilSpeed / MathF.Max(1f, _radius) * dt;
        var goal = _center + new Vector3(MathF.Sin(_angle), 0f, MathF.Cos(_angle)) * _radius;
        brain.SwimTo(senses, goal, SandwormConfig.CoilSpeed * 1.5f, dt, SandwormConfig.SlideHeightBlocks);
        brain.MarkSurface(new Vector3(_center.X, senses.GroundY, _center.Z), 0f);
        brain.Telegraph = share;
        return false;
    }

    /// <inheritdoc />
    public override void After(SandwormBrain brain, in SandwormSenses senses)
    {
        if (_held && senses.Target is { } target) brain.LockOn(senses, target);
    }
}
