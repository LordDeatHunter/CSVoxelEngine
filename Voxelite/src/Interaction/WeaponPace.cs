using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.Player;

namespace VoxelEngine.Interaction;

/// <summary>
/// How hard a melee weapon hits over time, from the same rules the attack loop runs (GL-free): a sword's chain is the
/// cut, the back cut and the chop, each at its own length (<see cref="PlayerModel.SwordDuration"/>, at the blade's <see cref="Combat.SwordPace"/>) and power
/// (<see cref="Combat.SwordDamage"/>); a slice's combo is a full swing and a half-power return
/// (<see cref="Combat.SliceDamage"/>), each <see cref="PlayerModel.SliceDuration"/> long; a scythe's is its one long sweep and a
/// whip's its lash held to the full. Used to tune a weapon by its
/// damage per second (PR-8) rather than by its raw <c>entityDamage</c>, and by the tests.
/// </summary>
public static class WeaponPace
{
    /// <summary>Damage per second one enemy takes from a held <paramref name="weapon"/> swung without a break.</summary>
    public static float DamagePerSecond(Item weapon) => weapon.Attack switch
    {
        AttackPattern.Sword => ChainDamage(weapon) / (ChainSeconds * Combat.SwordPace(weapon)),
        AttackPattern.Slice => (Combat.SliceDamage(weapon, false) + Combat.SliceDamage(weapon, true))
                               / (2f * Combat.SliceSeconds(weapon)),
        AttackPattern.Scythe => Combat.SwordDamage(weapon, SwordSwing.ScytheReap)
                                / PlayerModel.SwordDuration(SwordSwing.ScytheReap),
        AttackPattern.Whip when weapon.Whip is { } whip => whip.Damage / whip.CycleSeconds,
        _ => 0f,
    };

    /// <summary>The average damage of one swing of the weapon's own pattern.</summary>
    public static float AverageHit(Item weapon) => weapon.Attack switch
    {
        AttackPattern.Sword => ChainDamage(weapon) / 3f,
        AttackPattern.Slice => (Combat.SliceDamage(weapon, false) + Combat.SliceDamage(weapon, true)) / 2f,
        AttackPattern.Scythe => Combat.SwordDamage(weapon, SwordSwing.ScytheReap),
        AttackPattern.Whip when weapon.Whip is { } whip => whip.Damage,
        _ => 0f,
    };

    private static float ChainSeconds =>
        PlayerModel.SwordDuration(SwordSwing.Cut) + PlayerModel.SwordDuration(SwordSwing.BackCut)
        + PlayerModel.SwordDuration(SwordSwing.Chop);

    private static float ChainDamage(Item weapon) =>
        Combat.SwordDamage(weapon, SwordSwing.Cut) + Combat.SwordDamage(weapon, SwordSwing.BackCut)
        + Combat.SwordDamage(weapon, SwordSwing.Chop);
}
