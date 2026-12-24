using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// The front of a run of spikes: it speeds over the ground (<see cref="GroundRun"/>) and raises a
/// <see cref="SpikeBody"/> every <see cref="FormFlightConfig.SpikeSpacingBlocks"/>, leaning them to alternating sides
/// so the run reads as a jagged ridge. The steering traits act on it through its <see cref="RunWill"/>. It is over
/// when its reach is spent or the ground ends, and lands there.
/// </summary>
internal sealed class SpikeRunBody(FormCast cast, GroundRun run, float reach, float height, HashSet<Mob> struck)
    : SpellBody(cast, run.Position, run.Heading * FormFlightConfig.SpikeRunSpeed, 0.35f)
{
    private readonly RunWill _will = new(cast);
    private GroundRun _run = run;
    private float _left = reach;
    private float _untilSpike;
    private int _raised;

    public override SpellBodyShape Shape => SpellBodyShape.Creep;

    public override bool Update(float deltaTime)
    {
        var travel = MathF.Min(FormFlightConfig.SpikeRunSpeed * MathF.Max(0f, deltaTime), _left);
        while (travel > 0f)
        {
            var step = MathF.Min(travel, MathF.Max(_untilSpike, 0.01f));
            if (!_run.Advance(step))
            {
                if (_will.AfterEnd(_run) is not { } next) return End();
                _run = next;
            }
            travel -= step;
            _left -= step;
            _untilSpike -= step;
            _run = _will.Steer(_run, step);
            if (_untilSpike > 0f) continue;
            _untilSpike = FormFlightConfig.SpikeSpacingBlocks;
            if (_run.OnGround) Raise();
        }
        Position = _run.Position + Vector3.UnitY * 0.25f;
        Velocity = _run.Heading * FormFlightConfig.SpikeRunSpeed;
        return _left > 0f || End();
    }

    private bool End()
    {
        Cast.World.Land(Cast, _run.Position + Vector3.UnitY * (height * 0.5f), MathF.Max(1f, height), struck.Count > 0);
        return false;
    }

    private void Raise()
    {
        var side = new Vector3(-_run.Heading.Z, 0f, _run.Heading.X) * (_raised % 2 == 0 ? 1f : -1f);
        // Three heights in turn, so the ridge is ragged without a dice roll
        var tall = height * (0.8f + 0.2f * (_raised * 2 % 3) * 0.5f);
        var stand = FormFlightConfig.SpikeStandSeconds + FormFlightConfig.SpikeStandPerSpike * _raised;
        Cast.World.Launch(new SpikeBody(Cast, _run.Position + side * FormFlightConfig.SpikeStaggerBlocks, _run.Heading, tall,
            stand, struck));
        _raised++;
    }
}
