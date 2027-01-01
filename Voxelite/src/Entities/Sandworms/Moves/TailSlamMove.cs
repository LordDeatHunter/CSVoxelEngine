using System.Numerics;

namespace VoxelEngine.Entities.Sandworms.Moves;

/// <summary>The tail slam (CB-13): a target by the tail as a dash ends or a dive goes under (<see cref="Prime"/>) sees the
/// tail rise over where it stands, a point that is marked and churns, and come down on it once
/// (<see cref="TryTake"/>).</summary>
internal sealed class TailSlamMove() : SandwormMove(0f)
{
    // A dash that ended or a dive that went under allows one check on the next dig step
    private bool _primed;
    private bool _landed;
    private Vector3? _due;

    /// <inheritdoc />
    public override bool Stands => true;

    /// <summary>The body just came to rest on the sand: the next dig step may slam.</summary>
    public void Prime() => _primed = true;

    /// <inheritdoc />
    public override void Arm()
    {
        base.Arm();
        _primed = false;
    }

    /// <summary>Where the tail came down this frame, once.</summary>
    public bool TryTake(out Vector3 point)
    {
        point = _due ?? default;
        if (_due == null) return false;
        _due = null;
        return true;
    }

    /// <inheritdoc />
    public override SandwormPhase Phase => SandwormPhase.TailSlam;

    /// <inheritdoc />
    public override bool Wants(SandwormBrain brain, in SandwormSenses senses, Vector3 target, float distance)
    {
        if (!_primed) return false;
        _primed = false;
        // Only as the dig begins: a while later the body is under the sand again
        return brain.PhaseSeconds <= SandwormConfig.TailSlamPrimeSeconds
               && SandwormBrain.Horizontal(target - senses.Tail).Length() <= SandwormConfig.TailSlamReachBlocks;
    }

    /// <inheritdoc />
    public override void Begin(SandwormBrain brain, in SandwormSenses senses, Vector3 target)
    {
        brain.MarkSurface(new Vector3(target.X, senses.GroundY, target.Z), brain.Heading);
        brain.Marks.Add(brain.SurfacePoint);
        _landed = false;
        brain.Enter(SandwormPhase.TailSlam);
    }

    /// <inheritdoc />
    public override bool Step(SandwormBrain brain, float dt, in SandwormSenses senses)
    {
        brain.HoldUnder(senses, dt);
        if (!_landed)
        {
            brain.Telegraph = MathUtils.Clamp01(brain.PhaseSeconds / SandwormConfig.TailSlamWindupSeconds);
            if (brain.PhaseSeconds < SandwormConfig.TailSlamWindupSeconds) return false;
            _landed = true;
            _due = brain.SurfacePoint;
            brain.Bursts.Add(brain.SurfacePoint);
        }
        return brain.PhaseSeconds >= SandwormConfig.TailSlamWindupSeconds + SandwormConfig.TailSlamRecoverSeconds;
    }
}
