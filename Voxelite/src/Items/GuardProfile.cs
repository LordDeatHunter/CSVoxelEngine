using System.Numerics;

namespace VoxelEngine.Items;

/// <summary>
/// How an item guards when its holder raises it (item JSON <c>guard</c>): the stamina a blocked blow costs, how long the
/// raise takes before it turns anything, whether it is sturdy enough (a shield) to turn a heavy blow as well as an
/// ordinary melee one, whether it is broad enough (a shield again) to stop what is thrown or shot at it, and how the
/// raised item is turned in the hand. A sword guards dearly; a better shield blocks for
/// less.
/// </summary>
/// <param name="StaminaPerBlock">Stamina one blocked blow costs; a guard the pool cannot pay for lets the blow land.</param>
/// <param name="RaiseSeconds">Seconds from the press until the guard is up.</param>
/// <param name="BlocksHeavy">Whether it turns <see cref="Entities.HitKind.Heavy"/> blows too (a shield).</param>
/// <param name="Sound">The sound group a block plays (a wooden shield's knock, a metal one's ring).</param>
/// <param name="RaisedRotation">Degrees the raised guard adds to the item's own <c>display.rotation</c>, in the same
/// <c>[pitch, yaw, roll]</c> order: a sword's flat turned to the front with the blade across the body, a shield turned
/// from the arm it is carried on to face the blow.</param>
/// <param name="BlocksProjectiles">Whether it stops <see cref="Entities.HitKind.Projectile"/> hits too (a shield).</param>
public sealed record GuardProfile(float StaminaPerBlock, float RaiseSeconds, bool BlocksHeavy, string Sound,
    Vector3 RaisedRotation = default, bool BlocksProjectiles = false);
