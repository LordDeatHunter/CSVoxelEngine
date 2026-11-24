namespace VoxelEngine.Items;

/// <summary>
/// How an item guards when its holder raises it (item JSON <c>guard</c>): the stamina a blocked blow costs, how long the
/// raise takes before it turns anything, and whether it is sturdy enough (a shield) to turn a heavy blow as well as an
/// ordinary melee one. A sword guards dearly; a better shield blocks for less.
/// </summary>
/// <param name="StaminaPerBlock">Stamina one blocked blow costs; a guard the pool cannot pay for lets the blow land.</param>
/// <param name="RaiseSeconds">Seconds from the press until the guard is up.</param>
/// <param name="BlocksHeavy">Whether it turns <see cref="Entities.HitKind.Heavy"/> blows too (a shield).</param>
/// <param name="Sound">The sound group a block plays (a wooden shield's knock, a metal one's ring).</param>
public sealed record GuardProfile(float StaminaPerBlock, float RaiseSeconds, bool BlocksHeavy, string Sound);
