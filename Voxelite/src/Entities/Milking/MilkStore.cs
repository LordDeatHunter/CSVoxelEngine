using System;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Entities.Milking;

/// <summary>
/// The milk one animal has left (<see cref="Animal.Milk"/>). It starts full and fills again by itself at its kind's rate.
/// Authoritative in singleplayer and on the server, where <c>MilkingManager</c> draws from it; saved with the animal, and
/// a client's mirror takes its share from a tamed animal's bond. GL-free.
/// </summary>
public sealed class MilkStore(MilkSpec spec)
{
    /// <summary>What its kind gives.</summary>
    public MilkSpec Spec { get; } = spec;

    /// <summary>The milk it has left, in milliliters.</summary>
    public float LeftMl { get; private set; } = spec.CapacityMl;

    /// <summary>The milk it has left as a share of what it holds, 0..1.</summary>
    public float Share => LeftMl / Spec.CapacityMl;

    /// <summary>Whether it has all it can hold.</summary>
    public bool IsFull => LeftMl >= Spec.CapacityMl;

    /// <summary>Whether it gives nothing until some has come back.</summary>
    public bool IsDry => LeftMl < MilkingConfig.DryBelowMl;

    /// <summary>Whether somebody is milking it right now: it stands still for them.</summary>
    public bool IsDrawn { get; set; }

    /// <summary>Some of it comes back.</summary>
    public void Refill(float deltaTime) => LeftMl = MathF.Min(Spec.CapacityMl, LeftMl + Spec.RefillMlPerSecond * deltaTime);

    /// <summary>Takes <paramref name="ml"/> out, never below empty.</summary>
    public void Take(float ml) => LeftMl = MathF.Max(0f, LeftMl - ml);

    /// <summary>Puts back what a save recorded, or what a server says it has left.</summary>
    public void Restore(float leftMl)
    {
        if (float.IsFinite(leftMl)) LeftMl = Math.Clamp(leftMl, 0f, Spec.CapacityMl);
    }
}
