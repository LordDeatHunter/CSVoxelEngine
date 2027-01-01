using VoxelEngine.Player;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// A mount's stamina, GL-free: a <see cref="StaminaPool"/> sized and paced by its kind's <see cref="MountStaminaSpec"/>,
/// with the player's feel (a pause after each spend, exhausted when empty until <see cref="TamingConfig.StaminaRecoverShare"/>
/// is back). The side that simulates the ride ticks it (singleplayer, the driving client); a server takes the driving
/// client's report and rests it while nobody drives, and every other client mirrors the server's value.
/// </summary>
public sealed class MountStamina(MountStaminaSpec spec)
{
    private readonly StaminaPool _pool = new(spec.Max, TamingConfig.StaminaRegenPauseSeconds, TamingConfig.StaminaRecoverShare);

    /// <summary>The numbers it runs on.</summary>
    public MountStaminaSpec Spec { get; } = spec;

    /// <summary>The stamina as a share of the pool, 0..1.</summary>
    public float Fraction => _pool.Fraction;

    /// <summary>Whether it ran dry and has not yet recovered: it walks, never sprints, jumps or climbs.</summary>
    public bool IsExhausted => _pool.IsExhausted;

    /// <summary>Whether it may sprint or climb now.</summary>
    public bool CanSprint => _pool.CanSprint;

    /// <summary>One frame of <paramref name="effort"/>: a sprint or a climb drains, anything else refills (fast on the
    /// ground, slow otherwise) once the pause after the last spend is over.</summary>
    public void Tick(float deltaTime, MountEffort effort)
    {
        switch (effort)
        {
            case MountEffort.Sprinting:
                _pool.Drain(Spec.SprintPerSecond * deltaTime);
                break;
            case MountEffort.Climbing:
                _pool.Drain(Spec.ClimbPerSecond * deltaTime);
                break;
            case MountEffort.Moving:
                _pool.Regen(Spec.AirRegenPerSecond, deltaTime);
                break;
            default:
                _pool.Regen(Spec.RegenPerSecond, deltaTime);
                break;
        }
    }

    /// <summary>Pays for a jump: false (and nothing spent) when exhausted or short of its cost.</summary>
    public bool TryJump() => !_pool.IsExhausted && _pool.TrySpend(Spec.JumpCost);

    /// <summary>Takes the value the side that simulates it reported (<paramref name="fraction"/> of the pool).</summary>
    public void Mirror(float fraction, bool exhausted) => _pool.Mirror(fraction, exhausted);

    /// <summary>A full, rested pool again.</summary>
    public void Refill() => _pool.Refill();
}
