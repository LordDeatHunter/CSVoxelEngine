using System;
using VoxelEngine.Player;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// The stand-and-trade combat model (GL-free): how many of a mob's blows a kit survives (armor subtracts flat from each,
/// <see cref="ArmorRules"/>), how many of its own blows the kill takes, and the edge, how much longer the player lasts
/// than the mob does.
/// </summary>
public static class CombatModel
{
    /// <summary>The health a second the mob takes off a player in <paramref name="kit"/>, before regeneration.</summary>
    public static float DamagePerSecond(Kit kit, Foe foe) =>
        Math.Max(1, ArmorRules.Reduce(foe.Hit, kit.Armor, DamageSource.Mob)) / foe.Pace;
}
