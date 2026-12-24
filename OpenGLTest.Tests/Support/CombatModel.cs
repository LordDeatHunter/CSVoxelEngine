using System;
using VoxelEngine.Player;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// The stand-and-trade combat model (GL-free): how many of a mob's blows a kit survives (armor subtracts flat from each,
/// <see cref="ArmorRules"/>), how many of its own blows the kill takes, and the edge, how much longer the player lasts
/// than the mob does. The ladder rules in <c>ZoneLadderTests</c> are written over it.
/// </summary>
public static class CombatModel
{
    /// <summary>The mob's blows that kill a player in <paramref name="kit"/> from full health; the kit's health
    /// regeneration takes back its share of each blow over the mob's pace, and one that outheals the mob never dies
    /// (<see cref="int.MaxValue"/>).</summary>
    public static int HitsToDie(Kit kit, Foe foe)
    {
        var net = Math.Max(1, ArmorRules.Reduce(foe.Hit, kit.Armor, DamageSource.Mob)) - kit.HealthRegen * foe.Pace;
        return net <= 0f ? int.MaxValue : (int)MathF.Ceiling(kit.Health / net);
    }

    /// <summary>The health a second the mob takes off a player in <paramref name="kit"/>, before regeneration.</summary>
    public static float DamagePerSecond(Kit kit, Foe foe) =>
        Math.Max(1, ArmorRules.Reduce(foe.Hit, kit.Armor, DamageSource.Mob)) / foe.Pace;

    /// <summary>The kit's blows that kill the mob from full health.</summary>
    public static int BlowsToKill(Kit kit, Foe foe) => (int)MathF.Ceiling(foe.Health / kit.AverageHit);

    /// <summary>Seconds of hitting the kill takes.</summary>
    public static float SecondsToKill(Kit kit, Foe foe) => BlowsToKill(kit, foe) * kit.SwingSeconds;

    /// <summary>Seconds the mob takes to kill the player, standing and trading.</summary>
    public static float SecondsToDie(Kit kit, Foe foe) => HitsToDie(kit, foe) * foe.Pace;

    /// <summary>How many times longer the player lasts than the mob: above 1 the player wins a straight trade.</summary>
    public static float Edge(Kit kit, Foe foe) => SecondsToDie(kit, foe) / SecondsToKill(kit, foe);
}
