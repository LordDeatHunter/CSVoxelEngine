using System;
using VoxelEngine.Config;

namespace VoxelEngine.Player;

/// <summary>
/// The player's stamina, GL-free. It refills at a rate set by the <see cref="StaminaActivity"/> (pausing briefly after
/// any spend), sprinting drains it, and a cost is paid in full or refused (<see cref="TrySpend"/>). Emptying the pool
/// exhausts the player: no sprint until <see cref="CombatConfig.ExhaustedRecoverShare"/> of it is back. A free player
/// (creative, flying) is kept full. The side that moves the body simulates it (singleplayer, and a client for its own
/// player), since only that side knows the body's motion. The pool itself is a <see cref="StaminaPool"/>. Owned by <see cref="PlayerHealth"/>; the physics ticks it.
/// </summary>
public sealed class PlayerStamina
{
    private readonly StaminaPool _pool = new(CombatConfig.StaminaMax, CombatConfig.RegenPauseSeconds,
        CombatConfig.ExhaustedRecoverShare);

    /// <summary>The size of the pool.</summary>
    public float Max => _pool.Max;

    /// <summary>Stamina left, 0..<see cref="Max"/>.</summary>
    public float Current => _pool.Current;

    /// <summary>The stamina as a share of the pool, 0..1.</summary>
    public float Fraction => _pool.Fraction;

    /// <summary>Whether the pool ran dry and has not yet refilled to <see cref="CombatConfig.ExhaustedRecoverShare"/>:
    /// no sprinting until it has.</summary>
    public bool IsExhausted => _pool.IsExhausted;

    /// <summary>Whether a sprint may run: stamina left and not exhausted.</summary>
    public bool CanSprint => _pool.CanSprint;

    /// <summary>How fast the pool refills per second while doing <paramref name="activity"/>: idle beats walking,
    /// walking beats the air, and a sprint (on foot or boost-swimming) never refills.</summary>
    public static float RegenRate(StaminaActivity activity) => activity switch
    {
        StaminaActivity.Idle => CombatConfig.IdleRegenPerSecond,
        StaminaActivity.Walking => CombatConfig.WalkRegenPerSecond,
        StaminaActivity.Airborne => CombatConfig.AirborneRegenPerSecond,
        _ => 0f,
    };

    /// <summary>What a body is doing for stamina's sake: on a ledge first, then sprinting, then boost-swimming, then in
    /// the air, then moving.</summary>
    public static StaminaActivity Classify(bool sprinting, bool airborne, bool moving, bool swimBoosting = false,
        bool clinging = false) =>
        clinging ? StaminaActivity.Clinging
        : sprinting ? StaminaActivity.Sprinting
        : swimBoosting ? StaminaActivity.SwimBoosting
        : airborne ? StaminaActivity.Airborne
        : moving ? StaminaActivity.Walking
        : StaminaActivity.Idle;

    /// <summary>
    /// Advances the pool by <paramref name="deltaTime"/>: a <paramref name="free"/> player is kept full; a sprint drains
    /// <see cref="CombatConfig.SprintDrainPerSecond"/>; anything else refills at <see cref="RegenRate"/> once the pause
    /// after the last spend has run out.
    /// </summary>
    public void Tick(float deltaTime, StaminaActivity activity, bool free)
    {
        deltaTime = Math.Max(0f, deltaTime);
        if (free)
        {
            Refill();
            return;
        }
        if (activity == StaminaActivity.Sprinting)
        {
            _pool.Drain(CombatConfig.SprintDrainPerSecond * deltaTime);
            return;
        }
        _pool.Regen(RegenRate(activity), deltaTime);
    }

    /// <summary>
    /// Pays <paramref name="cost"/> (a jump, a guard, a heavy swing). A <paramref name="free"/> player pays nothing; a
    /// cost the pool cannot cover is refused and changes nothing, so an action is never half paid. A non-finite cost is
    /// refused; zero or less is a free success.
    /// </summary>
    public bool TrySpend(float cost, bool free)
    {
        if (!float.IsFinite(cost))
            return false;
        return free || _pool.TrySpend(cost);
    }

    /// <summary>Spends <paramref name="amount"/> whether or not the pool covers it, flooring at zero (a client paying
    /// for a block its server already judged). A non-finite or non-positive amount spends nothing.</summary>
    public void Drain(float amount) => _pool.Drain(amount);

    /// <summary>A full, rested pool again (a respawn, creative).</summary>
    public void Refill() => _pool.Refill();
}
