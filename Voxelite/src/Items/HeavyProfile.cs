using System;

namespace VoxelEngine.Items;

/// <summary>
/// A blade's charged heavy attack (item JSON <c>heavy</c>): holding the attack past a tap raises the blade overhead, and
/// releasing brings it down as one slow, crushing blow (<see cref="Interaction.SwordSwing.Heavy"/>). Held up for
/// <paramref name="ChargeSeconds"/> it is worth <paramref name="DamageFactor"/> times the blade's damage and costs
/// <paramref name="StaminaCost"/> stamina; let go sooner it is worth less and costs less, by the share of the charge
/// (0..1) it was held for. The attack loop and the server read the same shares here.
/// </summary>
/// <param name="ChargeSeconds">Seconds the blade must be held up (after the tap window) before the blow is at its strongest.</param>
/// <param name="DamageFactor">The fully charged blow's damage as a multiple of the blade's <c>entityDamage</c>.</param>
/// <param name="StaminaCost">Stamina the fully charged blow costs; a player who cannot pay it never starts the charge.</param>
public sealed record HeavyProfile(float ChargeSeconds, float DamageFactor, float StaminaCost)
{
    /// <summary>The share of a full charge, 0..1, a blade held up for <paramref name="seconds"/> has.</summary>
    public float ShareOf(float seconds) => MathUtils.Clamp01(seconds / ChargeSeconds);

    /// <summary>The blow's damage as a multiple of the blade's <c>entityDamage</c> at a <paramref name="share"/> of the
    /// charge: from <see cref="CombatConfig.HeavyUnchargedDamageFactor"/> up to <see cref="DamageFactor"/>.</summary>
    public float DamageFactorAt(float share) => share >= 1f
        ? DamageFactor
        : MathUtils.Lerp(MathF.Min(CombatConfig.HeavyUnchargedDamageFactor, DamageFactor), DamageFactor, share);

    /// <summary>The stamina the blow costs at a <paramref name="share"/> of the charge: nothing uncharged, like the
    /// ordinary swing it is worth, up to <see cref="StaminaCost"/>.</summary>
    public float StaminaCostAt(float share) => StaminaCost * MathUtils.Clamp01(share);

    /// <summary>The most of a charge <paramref name="stamina"/> can pay for.</summary>
    public float AffordableShare(float stamina) => stamina >= StaminaCost ? 1f : MathUtils.Clamp01(stamina / StaminaCost);
}
