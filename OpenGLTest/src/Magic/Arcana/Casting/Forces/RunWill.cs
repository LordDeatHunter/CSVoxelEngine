using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting.Forms;

namespace VoxelEngine.Magic.Arcana.Casting.Forces;

/// <summary>
/// What the traits that steer a spell do to a run over the ground (frost's spikes, growth's vines,
/// <see cref="GroundRun"/>): a seeking run turns a little toward the nearest mob ahead every
/// <see cref="FieldTraitsConfig.SeekRunLookBlocks"/> it runs; at a wall a phasing run burrows through one up to
/// <see cref="FieldTraitsConfig.PhaseRunWallBlocks"/> thick per point and comes out on the far side, and a bouncing run
/// glances off it, once per point of <see cref="FormTuning.Bounces"/>. One per run (a vine's branch has its own).
/// Authoritative only.
/// </summary>
internal sealed class RunWill(FormCast cast)
{
    private readonly FormTuning _tuning = cast.Traits.Tuning;
    private int _bounces = cast.Traits.Tuning.Bounces;
    private float _untilLook;

    /// <summary>The run to go on with after <paramref name="run"/> ran <paramref name="step"/> blocks: turned toward a
    /// mob when it seeks and one is ahead, else the same run.</summary>
    public GroundRun Steer(GroundRun run, float step)
    {
        if (_tuning.Seek <= 0) return run;
        _untilLook -= step;
        if (_untilLook > 0f) return run;
        _untilLook = FieldTraitsConfig.SeekRunLookBlocks;
        if (Seeking.Nearest(cast.World.Mobs, run.Position, FieldTraitsConfig.SeekReach * _tuning.Seek, run.Heading) is not { } prey)
            return run;
        var to = (prey.Position - run.Position) with { Y = 0f };
        if (to.LengthSquared() < 0.25f) return run;
        var turned = Seeking.Turn(run.Heading, to, FieldTraitsConfig.SeekRunTurn * _tuning.Seek) with { Y = 0f };
        if (Vector3.DistanceSquared(turned, run.Heading) < 1e-6f) return run;
        return run.Fork(turned) ?? run;
    }

    /// <summary>The run that goes on after <paramref name="run"/> ended at a wall: through it when the spell phases,
    /// off it when it still has a bounce; null when the run is over.</summary>
    public GroundRun? AfterEnd(GroundRun run)
    {
        if (_tuning.Phase > 0 && run.Beyond(FieldTraitsConfig.PhaseRunWallBlocks * _tuning.Phase) is { } beyond)
            return beyond;
        if (_bounces <= 0 || run.Rebounded() is not { } back) return null;
        _bounces--;
        cast.World.Impact(cast, run.Position + Vector3.UnitY * 0.5f, 0.6f);
        return back;
    }
}
