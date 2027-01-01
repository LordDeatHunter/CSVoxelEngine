using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// The creeping front of a vine: it follows the ground (<see cref="GroundRun"/>), lays a <see cref="VineBody"/>
/// behind it stretch by stretch, hurts each mob it reaches once (which is where the spell's traits grab it) and, when
/// it is the main vine, sends a shorter branch to alternating sides every
/// <see cref="FormFlightConfig.VineBranchEvery"/> stretches. The steering traits act on each front through its own
/// <see cref="RunWill"/>; the main vine lands where it ends.
/// </summary>
internal sealed class VineRunBody(FormCast cast, GroundRun run, float reach, bool branches, HashSet<Mob> struck)
    : SpellBody(cast, run.Position, run.Heading * FormFlightConfig.VineRunSpeed, 0.3f)
{
    private readonly RunWill _will = new(cast);
    private GroundRun _run = run;
    private float _left = reach;
    private float _untilStretch = FormFlightConfig.VineSegmentBlocks;
    private Vector3 _laidTo = run.Position;
    private int _laid;

    public override SpellBodyShape Shape => SpellBodyShape.Creep;

    public override bool Update(float deltaTime)
    {
        var travel = MathF.Min(FormFlightConfig.VineRunSpeed * MathF.Max(0f, deltaTime), _left);
        while (travel > 0f)
        {
            var step = MathF.Min(travel, MathF.Max(_untilStretch, 0.01f));
            var alive = _run.Advance(step);
            travel -= step;
            _left -= step;
            _untilStretch -= step;
            Grab();
            if (!alive || _untilStretch <= 0f || _left <= 0f) Lay();
            if (!alive)
            {
                if (_will.AfterEnd(_run) is not { } next) return End();
                _run = next;
                _laidTo = next.Position;
                continue;
            }
            var steered = _will.Steer(_run, step);
            if (steered == _run) continue;
            Lay();
            _run = steered;
        }
        Position = _run.Position + Vector3.UnitY * 0.2f;
        Velocity = _run.Heading * FormFlightConfig.VineRunSpeed;
        return _left > 0f || End();
    }

    private bool End()
    {
        if (branches) Cast.World.Land(Cast, _run.Position + Vector3.UnitY * 0.5f, 1.5f, struck.Count > 0);
        return false;
    }

    // The stretch from where the vine was laid to up to the front
    private void Lay()
    {
        _untilStretch = FormFlightConfig.VineSegmentBlocks;
        var to = _run.Position;
        var way = to - _laidTo;
        var length = way.Length();
        if (length < 0.1f || !_run.OnGround) return;
        var seconds = FormFlightConfig.VineSeconds + Cast.Reading.Duration * 0.25f;
        Cast.World.Launch(new VineBody(Cast, (_laidTo + to) * 0.5f + Vector3.UnitY * 0.08f, way / length,
            length * 0.5f + 0.08f, seconds));
        Cast.World.Touch(Cast, new Vector3(MathF.Floor(to.X), MathF.Floor(to.Y - 0.5f), MathF.Floor(to.Z)));
        _laidTo = to;
        _laid++;
        if (branches && _laid % FormFlightConfig.VineBranchEvery == 0) Branch();
    }

    private void Branch()
    {
        var angle = FormFlightConfig.VineBranchAngle * (_laid / FormFlightConfig.VineBranchEvery % 2 == 0 ? 1f : -1f);
        var heading = Vector3.Transform(_run.Heading, Matrix4x4.CreateRotationY(angle));
        if (_run.Fork(heading) is { } fork)
            Cast.World.Launch(new VineRunBody(Cast, fork, MathF.Max(1.5f, _left * FormFlightConfig.VineBranchReachShare),
                branches: false, struck));
    }

    private void Grab()
    {
        var world = Cast.World;
        var front = _run.Position;
        for (var i = 0; i < world.Mobs.Count; i++)
        {
            var mob = world.Mobs[i];
            if (!FormTargets.IsTarget(mob) || struck.Contains(mob)) continue;
            var reach = FormFlightConfig.VineGrabBlocks + mob.BodyHalfExtent;
            var dx = mob.Position.X - front.X;
            var dz = mob.Position.Z - front.Z;
            if (dx * dx + dz * dz > reach * reach) continue;
            if (MathF.Abs(mob.Position.Y - front.Y) > FormFlightConfig.VineGrabHeightBlocks + mob.BodyHalfHeight) continue;
            struck.Add(mob);
            world.Hit(Cast, mob, Cast.Damage, front, _run.Heading);
        }
    }
}
