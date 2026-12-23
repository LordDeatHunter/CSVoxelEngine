using System.Linq;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// A player's kit as the stand-and-trade model sees it: the armor and pool its worn pieces give, and the average blow and
/// swing length of its weapon (both through the gear's damage and attack-speed factors).
/// </summary>
public sealed record Kit(string Name, int Armor, float Health, float AverageHit, float SwingSeconds)
{
    /// <summary>The kit of <paramref name="weapon"/> and the shipped <paramref name="wear"/> items, read through the same
    /// rules the game runs (<see cref="GearStatsCalculator"/>, <see cref="WeaponPace"/>, <see cref="PlayerHealth"/>).</summary>
    public static Kit Of(string name, string weapon, params string[] wear)
    {
        var stats = GearStatsCalculator.Compute(wear.Select(piece => new ItemStack(1, ContentRegistry.RequireItem(piece))));
        var blade = ContentRegistry.RequireItem(weapon);
        var hit = WeaponPace.AverageHit(blade) * stats.DamageFactor;
        var perSecond = WeaponPace.DamagePerSecond(blade) * stats.DamageFactor * stats.AttackSpeedFactor;
        return new Kit(name, stats.Armor, PlayerHealth.MaxHealth + stats.MaxHealth, hit, hit / perSecond);
    }

    /// <summary>Damage per second this kit deals to one enemy.</summary>
    public float DamagePerSecond => AverageHit / SwingSeconds;
}
