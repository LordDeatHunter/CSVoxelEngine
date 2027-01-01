using System;
using VoxelEngine.Config;

namespace VoxelEngine.Player;

/// <summary>
/// How worn armor changes a blow (GL-free). A mob's blow or a blast loses armor's points flat; a blow from the surroundings (a
/// fall, a falling block, lava, a cactus) loses only a share of itself, <see cref="MaxShare"/> of it at most and rising with armor up to
/// that at <see cref="PlayerConfig.ArmorShareFullAt"/>, so the world stays dangerous in any armor. Either way a blow never
/// drops below its source's minimum (nor below itself: a 1-point hit stays 1). Drowning, suffocation, magic damage over time and the
/// climate's heat and cold, hot things in the hand and hot ground (heatproof gloves and boots are for those) and <c>/kill</c> bypass armor, and a blow with no named source is raw, which is what the save restore and
/// the client's health mirror use.
/// </summary>
public static class ArmorRules
{
    /// <summary>Whether armor never applies to blows from <paramref name="source"/>.</summary>
    public static bool Bypasses(DamageSource source) =>
        source is DamageSource.None or DamageSource.Drowning or DamageSource.Magic or DamageSource.Heat
            or DamageSource.Cold or DamageSource.Suffocation or DamageSource.HotCarry
            or DamageSource.HotGround or DamageSource.Command;

    /// <summary>The least a blow from <paramref name="source"/> keeps through armor.</summary>
    public static int MinDamage(DamageSource source) => source switch
    {
        DamageSource.Mob or DamageSource.Explosion => PlayerConfig.ArmorMinDamageMob,
        DamageSource.Fall or DamageSource.FallingBlock => PlayerConfig.ArmorMinDamageFall,
        DamageSource.Lava => PlayerConfig.ArmorMinDamageLava,
        DamageSource.Cactus => PlayerConfig.ArmorMinDamageCactus,
        _ => GearConfig.UniversalMinDamage,
    };

    /// <summary>The most of a blow from the surroundings armor can take off, as a share of the blow; 0 for a source armor
    /// reduces flat (a mob's blow, a blast) or not at all.</summary>
    public static float MaxShare(DamageSource source) => source switch
    {
        DamageSource.Fall or DamageSource.FallingBlock => PlayerConfig.ArmorMaxShareFall,
        DamageSource.Lava => PlayerConfig.ArmorMaxShareLava,
        DamageSource.Cactus => PlayerConfig.ArmorMaxShareCactus,
        _ => 0f,
    };

    /// <summary>The damage a blow of <paramref name="hit"/> deals through <paramref name="armor"/> points.</summary>
    public static int Reduce(int hit, int armor, DamageSource source)
    {
        if (hit <= 0 || armor <= 0 || Bypasses(source)) return Math.Max(0, hit);
        var floor = Math.Min(hit, MinDamage(source));
        var top = MaxShare(source);
        if (top <= 0f) return Math.Max(floor, hit - armor);
        var share = top * Math.Min(1f, armor / (float)PlayerConfig.ArmorShareFullAt);
        return Math.Max(floor, hit - (int)MathF.Round(hit * share));
    }
}
