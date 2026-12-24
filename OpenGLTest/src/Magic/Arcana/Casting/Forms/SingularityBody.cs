using System;
using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// A singularity: it drifts from the staff's tip toward the aimed point at <see cref="FieldFormsConfig.SingularitySpeed"/>
/// (stopping at the first solid cell unless it phases), holds there for its reading's duration, and the whole time draws
/// every mob, drop and enemy missile within its pull radius toward itself (a mob the faster the nearer it is; a missile
/// that reaches it is swallowed; a boss or a big mob barely slides). Then it collapses: every mob within its collapse
/// radius takes the cast's damage and traits, and the landing is reported as one that already gathered. A black hole
/// (<see cref="SingularityForm.IsBlackHole"/>) pulls wider and harder and draws its caster in from further still.
/// </summary>
internal sealed class SingularityBody : SpellBody
{
    private readonly bool _blackHole;
    private readonly float _scale;
    private readonly float _pullRadius;
    private readonly float _hold;
    private readonly float _life;
    private Vector3 _goal;
    private bool _arrived;
    private float _held;
    private float _casterClock;

    public SingularityBody(FormCast cast, bool blackHole)
        : base(cast, cast.Origin, cast.Direction * FieldFormsConfig.SingularitySpeed,
            MathF.Max(0.2f, cast.Reading.Size * FieldFormsConfig.SingularityCorePerSize) * (blackHole ? FieldFormsConfig.BlackHoleScale : 1f))
    {
        _blackHole = blackHole;
        _scale = blackHole ? FieldFormsConfig.BlackHoleScale : 1f;
        var tuning = cast.Traits.Tuning;
        _pullRadius = MathF.Max(1.5f, cast.Reading.Size * FieldFormsConfig.SingularityPullPerSize) * _scale
                      * (1f + 0.25f * tuning.Pull);
        _hold = MathF.Max(0.5f, cast.Reading.Duration * FieldFormsConfig.SingularityHoldPerDuration);
        _goal = cast.Target;
        _life = Vector3.Distance(cast.Origin, cast.Target) / FieldFormsConfig.SingularitySpeed + _hold + 1f;
    }

    public override SpellBodyShape Shape => SpellBodyShape.Singularity;

    protected override float LifeSeconds => _life;

    /// <summary>How far around it the pull reaches, in blocks.</summary>
    public float PullRadius => _pullRadius;

    public override bool Update(float deltaTime)
    {
        var world = Cast.World;
        if (!_arrived) Drift(deltaTime);
        else _held += deltaTime;

        Pull(deltaTime);
        if (Cast.Traits.Tuning.Bounces > 0) world.Missiles.ReturnWithin(Cast.Caster, Position, Radius * 2f);
        if (!_arrived || _held < _hold) return true;
        Collapse();
        return false;
    }

    // Toward the goal (a seeking one follows the nearest mob there), stopped by the first solid cell unless it phases
    private void Drift(float deltaTime)
    {
        var world = Cast.World;
        var tuning = Cast.Traits.Tuning;
        if (tuning.Seek > 0 && Seeking.Nearest(world.Mobs, _goal, FieldTraitsConfig.SeekReach * tuning.Seek) is { } prey)
            _goal = prey.Position;
        var to = _goal - Position;
        var distance = to.Length();
        var step = FieldFormsConfig.SingularitySpeed * deltaTime;
        if (distance <= step)
        {
            Position = _goal;
            Arrive();
            return;
        }
        var next = Position + to / distance * step;
        if (tuning.Phase <= 0 && world.IsSolidAt(next))
        {
            Arrive();
            return;
        }
        if (tuning.Phase > 0 && world.Shatters(next)) world.Shatter(next);
        Velocity = to / distance * FieldFormsConfig.SingularitySpeed;
        Position = next;
    }

    private void Arrive()
    {
        _arrived = true;
        Velocity = Vector3.Zero;
    }

    private void Pull(float deltaTime)
    {
        var world = Cast.World;
        foreach (var mob in SpellTargeting.Within(world.Mobs, Position, _pullRadius))
        {
            var near = 1f - Vector3.Distance(mob.Position, Position) / _pullRadius;
            SpellGrip.Draw(mob, Position, _scale * float.Lerp(FieldFormsConfig.SingularityPullEdgeSpeed,
                FieldFormsConfig.SingularityPullCoreSpeed, Math.Clamp(near, 0f, 1f)));
        }
        var drops = world.Drops;
        for (var i = 0; i < drops.Count; i++)
        {
            var to = Position - drops[i].Position;
            var distanceSquared = to.LengthSquared();
            if (distanceSquared > _pullRadius * _pullRadius || distanceSquared < 0.04f) continue;
            drops[i].Push(to / MathF.Sqrt(distanceSquared) * (FieldFormsConfig.SingularityPullCoreSpeed * 2f * _scale * deltaTime));
        }
        world.Missiles.DrawWithin(Position, _pullRadius, 4f * _scale * deltaTime);

        if (!_blackHole) return;
        _casterClock -= deltaTime;
        if (_casterClock > 0f) return;
        _casterClock = FieldFormsConfig.BlackHoleCasterGapSeconds;
        if (Vector3.Distance(Cast.Caster.Eye, Position) <= _pullRadius * FieldFormsConfig.BlackHoleCasterReachShare)
            world.DrawCaster(Cast, Position, FieldFormsConfig.BlackHoleCasterSpeed);
    }

    private void Collapse()
    {
        var world = Cast.World;
        var radius = MathF.Max(1f, Cast.Reading.Size * FieldFormsConfig.SingularityCollapsePerSize * _scale);
        var struck = false;
        foreach (var mob in SpellTargeting.Within(world.Mobs, Position, radius + 0.5f))
        {
            var away = mob.Position - Position;
            struck |= world.Hit(Cast, mob, Cast.Damage, Position,
                away.LengthSquared() > 1e-4f ? Vector3.Normalize(away) : Vector3.UnitY);
        }
        world.Land(Cast, Position, radius * 2f, struck, gathered: true);
    }
}
