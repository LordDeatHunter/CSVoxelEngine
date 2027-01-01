using System;

namespace VoxelEngine.Player;

/// <summary>
/// One stamina pool, the rule the player's (<see cref="PlayerStamina"/>) and a mount's
/// (<see cref="Entities.Taming.MountStamina"/>) both run on, GL-free: a spend floors at zero and pauses the refill for
/// a moment, emptying the pool exhausts it (no sprint until a share of it is back), and a cost is paid in full or
/// refused. The numbers (size, refill rates, pause, recover share) are its owner's.
/// </summary>
public sealed class StaminaPool(float max, float pauseSeconds, float recoverShare)
{
    private float _pause;

    /// <summary>The size of the pool.</summary>
    public float Max { get; } = max;

    /// <summary>Stamina left, 0..<see cref="Max"/>.</summary>
    public float Current { get; private set; } = max;

    /// <summary>The stamina as a share of the pool, 0..1.</summary>
    public float Fraction => Max > 0f ? Current / Max : 0f;

    /// <summary>Whether the pool ran dry and has not yet refilled to its recover share: no sprinting until it has.</summary>
    public bool IsExhausted { get; private set; }

    /// <summary>Whether a sprint may run: stamina left and not exhausted.</summary>
    public bool CanSprint => !IsExhausted && Current > 0f;

    /// <summary>Refills at <paramref name="ratePerSecond"/> for <paramref name="deltaTime"/> once the pause after the
    /// last spend has run out, lifting the exhaustion once the recover share is back.</summary>
    public void Regen(float ratePerSecond, float deltaTime)
    {
        deltaTime = Math.Max(0f, deltaTime);
        if (_pause > 0f)
        {
            _pause = Math.Max(0f, _pause - deltaTime);
            return;
        }
        Current = Math.Min(Max, Current + Math.Max(0f, ratePerSecond) * deltaTime);
        if (IsExhausted && Current >= Max * recoverShare)
            IsExhausted = false;
    }

    /// <summary>
    /// Pays <paramref name="cost"/>: a cost the pool cannot cover is refused and changes nothing, so an action is never
    /// half paid. A non-finite cost is refused; zero or less is a free success.
    /// </summary>
    public bool TrySpend(float cost)
    {
        if (!float.IsFinite(cost))
            return false;
        if (cost <= 0f)
            return true;
        if (Current < cost)
            return false;
        Take(cost);
        return true;
    }

    /// <summary>Spends <paramref name="amount"/> whether or not the pool covers it, flooring at zero (a sprint's drain,
    /// a cost a server already judged). A non-finite or non-positive amount spends nothing.</summary>
    public void Drain(float amount)
    {
        if (float.IsFinite(amount) && amount > 0f) Take(amount);
    }

    /// <summary>A full, rested pool again.</summary>
    public void Refill()
    {
        Current = Max;
        IsExhausted = false;
        _pause = 0f;
    }

    /// <summary>Takes the value another side simulated (a mirror of a mount somebody else rides): the share of the
    /// pool <paramref name="fraction"/> and whether it is exhausted.</summary>
    public void Mirror(float fraction, bool exhausted)
    {
        Current = Max * Math.Clamp(float.IsFinite(fraction) ? fraction : 1f, 0f, 1f);
        IsExhausted = exhausted;
        _pause = 0f;
    }

    // Spends without a check: the pool floors at zero, which exhausts it, and the refill waits
    private void Take(float amount)
    {
        Current = Math.Max(0f, Current - amount);
        _pause = pauseSeconds;
        if (Current <= 0f) IsExhausted = true;
    }
}
