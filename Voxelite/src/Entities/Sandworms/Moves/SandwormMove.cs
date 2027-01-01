using System;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms.Moves;

/// <summary>
/// One set piece of the sandworm's fight, started from its dig (<see cref="SandwormBrain"/>): when it wants to be used,
/// how it begins and what the head does each step until it is over. The brain owns the head's motion and the signals the
/// world reads; a move writes them through it. A move that keeps the head about where it is says so
/// (<see cref="Stands"/>), and the brain never starts two of those without a stretch of real travel between them, so the
/// worm never seems stuck.
/// </summary>
internal abstract class SandwormMove(float firstCooldown)
{
    private float _cooldown = firstCooldown;
    private bool _armed = true;

    /// <summary>Whether the head stays about where it is while the move runs.</summary>
    public virtual bool Stands => false;

    /// <summary>The phase it begins in, which names it.</summary>
    public abstract SandwormPhase Phase { get; }

    /// <summary>Whether a scenario's or a test's order for <paramref name="ordered"/> is for this move
    /// (<see cref="SandwormBrain.Order"/>).</summary>
    public virtual bool Answers(SandwormPhase ordered) => Phase == ordered;

    /// <summary>Whether its cooldown is over.</summary>
    public bool IsReady => _cooldown <= 0f;

    /// <summary>Counts its cooldown down.</summary>
    public void Cool(float dt) => _cooldown = MathF.Max(0f, _cooldown - dt);

    /// <summary>A new dig: the move may take its chance once more.</summary>
    public virtual void Arm() => _armed = true;

    /// <summary>Whether the worm should do this now, digging at a target at <paramref name="target"/>,
    /// <paramref name="distance"/> blocks off over the ground. Asked only while <see cref="IsReady"/>.</summary>
    public abstract bool Wants(SandwormBrain brain, in SandwormSenses senses, Vector3 target, float distance);

    /// <summary>Starts it.</summary>
    public abstract void Begin(SandwormBrain brain, in SandwormSenses senses, Vector3 target);

    /// <summary>One step of it; true once it is over, and the dig goes on.</summary>
    public abstract bool Step(SandwormBrain brain, float dt, in SandwormSenses senses);

    /// <summary>Called once it is over and the worm digs again.</summary>
    public virtual void After(SandwormBrain brain, in SandwormSenses senses) { }

    /// <summary>Starts its cooldown over, somewhere from <paramref name="calm"/> to <paramref name="furious"/> seconds by
    /// the worm's fury.</summary>
    protected void Rest(SandwormBrain brain, float calm, float furious) => _cooldown = brain.Furious(calm, furious);

    /// <summary>One roll at <paramref name="chance"/> a dig: false for the rest of the dig once it was taken.</summary>
    protected bool TakeChance(SandwormBrain brain, float chance)
    {
        if (!_armed) return false;
        _armed = false;
        return brain.Roll() < chance;
    }
}
