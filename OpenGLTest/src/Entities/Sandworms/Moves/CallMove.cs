using System;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms.Moves;

/// <summary>The call: the worm rears up out of the sand, drums and roars, and a few giant scarabs dig themselves out of
/// the mounds it marked round its target (<see cref="ScarabMounds"/>, <see cref="TryTake"/>). Only while the last brood is
/// all but gone (<see cref="SandwormBrain.CanCall"/>). The moment its rage starts it rears and roars whatever became of the
/// last brood, with no scarabs when they may not come.</summary>
internal sealed class CallMove() : SandwormMove(SandwormConfig.CallFirstSeconds)
{
    private bool _brood;
    private bool _came;
    private bool _due;

    /// <inheritdoc />
    public override bool Stands => true;

    /// <summary>The scarabs come out now, once a call; they come out round the brain's surface point and yaw.</summary>
    public bool TryTake()
    {
        var due = _due;
        _due = false;
        return due;
    }

    /// <inheritdoc />
    public override SandwormPhase Phase => SandwormPhase.Call;

    /// <inheritdoc />
    public override bool Wants(SandwormBrain brain, in SandwormSenses senses, Vector3 target, float distance) =>
        brain.CanCall && distance <= SandwormConfig.CallMaxRange;

    /// <inheritdoc />
    public override void Begin(SandwormBrain brain, in SandwormSenses senses, Vector3 target)
    {
        _brood = brain.CanCall;
        _came = false;
        brain.MarkSurface(new Vector3(target.X, senses.GroundY, target.Z), brain.Roll() * MathF.Tau);
        brain.Enter(SandwormPhase.Call);
    }

    /// <inheritdoc />
    public override bool Step(SandwormBrain brain, float dt, in SandwormSenses senses)
    {
        brain.HoldOver(senses, SandwormConfig.CallHeadHeight, dt, SandwormConfig.CallRiseRate);
        brain.Shake = MathUtils.Clamp01(brain.PhaseSeconds / SandwormConfig.CallRoarSeconds);
        if (_brood && !_came)
        {
            brain.Telegraph = MathUtils.Clamp01(brain.PhaseSeconds / SandwormConfig.CallEmergeSeconds);
            if (brain.PhaseSeconds >= SandwormConfig.CallEmergeSeconds)
            {
                _came = true;
                _due = true;
                ScarabMounds.Collect(brain.SurfacePoint, brain.SurfaceYaw, brain.Bursts);
            }
        }
        if (brain.PhaseSeconds < SandwormConfig.CallSeconds) return false;
        Rest(brain, SandwormConfig.CallCooldownSeconds, SandwormConfig.CallCooldownMinSeconds);
        return true;
    }
}
