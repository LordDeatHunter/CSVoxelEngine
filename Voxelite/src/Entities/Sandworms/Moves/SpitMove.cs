using System.Numerics;

namespace VoxelEngine.Entities.Sandworms.Moves;

/// <summary>The spit (PR-10): at range the head comes up over the sand, waits a moment and lobs its blasts one after
/// another (<see cref="Take"/>), more of them enraged. A worm whose target is gone stops at once.</summary>
internal sealed class SpitMove() : SandwormMove(SandwormConfig.SpitCooldownSeconds)
{
    private float _clock;
    private int _left;
    private int _due;

    /// <inheritdoc />
    public override bool Stands => true;

    /// <summary>The blasts due this frame; resets the count.</summary>
    public int Take()
    {
        var due = _due;
        _due = 0;
        return due;
    }

    /// <inheritdoc />
    public override SandwormPhase Phase => SandwormPhase.Spit;

    /// <inheritdoc />
    public override bool Wants(SandwormBrain brain, in SandwormSenses senses, Vector3 target, float distance) =>
        distance >= SandwormConfig.SpitMinRange;

    /// <inheritdoc />
    public override void Begin(SandwormBrain brain, in SandwormSenses senses, Vector3 target)
    {
        _left = brain.Enraged ? SandwormConfig.SpitBlastsEnraged : SandwormConfig.SpitBlasts;
        _clock = SandwormConfig.SpitWindupSeconds;
        brain.Enter(SandwormPhase.Spit);
    }

    /// <inheritdoc />
    public override bool Step(SandwormBrain brain, float dt, in SandwormSenses senses)
    {
        brain.HoldOver(senses, SandwormConfig.SpitHeadHeight, dt);
        _clock -= dt;
        while (_clock <= 0f && _left > 0 && senses.Target != null)
        {
            _due++;
            _left--;
            _clock += SandwormConfig.SpitIntervalSeconds;
        }
        if (senses.Target != null && (_left > 0 || _clock > 0f)) return false;
        Rest(brain, SandwormConfig.SpitCooldownSeconds, SandwormConfig.SpitCooldownMinSeconds);
        return true;
    }
}
