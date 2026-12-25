namespace VoxelEngine.Items;

/// <summary>
/// A blade's charged heavy attack (item JSON <c>heavy</c>): holding the attack past a tap raises the blade overhead, and
/// releasing once it has charged for <paramref name="ChargeSeconds"/> brings it down as one slow, crushing blow
/// (<see cref="Interaction.SwordSwing.Heavy"/>) worth <paramref name="DamageFactor"/> times the blade's damage, paid
/// with <paramref name="StaminaCost"/> stamina. A release before the charge is full starts the ordinary chain over at its first swing instead.
/// </summary>
/// <param name="ChargeSeconds">Seconds the blade must be held up (after the tap window) before the blow is ready.</param>
/// <param name="DamageFactor">The blow's damage as a multiple of the blade's <c>entityDamage</c>.</param>
/// <param name="StaminaCost">Stamina the blow costs; a player who cannot pay it never starts the charge.</param>
public sealed record HeavyProfile(float ChargeSeconds, float DamageFactor, float StaminaCost);
