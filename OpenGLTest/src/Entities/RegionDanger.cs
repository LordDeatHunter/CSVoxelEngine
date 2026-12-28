using System;
using System.Numerics;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Entities;

/// <summary>
/// The regional danger ladder (PR-12), GL-free and pure: how dangerous the surface's goblins, slimes
/// and wild animals are where they spawn, as a tier 0..3 from three things, the highest winning. Distance from the
/// world's origin on the ground (the starter ring is 0, then 1, 2 past <see cref="MobConfig.RegionMidRadiusBlocks"/>, 3
/// past <see cref="MobConfig.RegionFarRadiusBlocks"/>); the biome, by where the progression ladder puts it (the desert
/// and the taiga 1, the jungle 2, the frozen wastes and the charred land 3); and depth, read from the cave
/// difficulty tier (<see cref="CaveDifficulty.TierAt"/>, so the caves' own scale is the one rule): any cave is at least
/// 1, a deep one (<see cref="MobConfig.RegionDeepCaveTier"/>) 2 and the band above the barrier 3. The insects' home
/// (<see cref="InsectHome"/>) is <see cref="WaspConfig.HomeDangerTier"/>. A kind native to a
/// dangerous biome names the tier its own numbers are made for (<see cref="EntityType.HomeTier"/>) and is raised only
/// past it (<see cref="TierFor"/>). A tier scales health and damage (<see cref="Multiplier"/>); cave, hell and sky mobs
/// keep their own layer scaling and never take it. Any
/// hostile kind (<see cref="MayBeChampion"/>) but a boss may spawn a champion (CB-6, <see cref="RollChampion"/>): on the surface more often
/// the higher the tier (<see cref="ChampionChance"/>), elsewhere at <see cref="MobConfig.ChampionRealmChance"/>. A
/// champion is bigger, tougher and harder-hitting, and may roll one <see cref="ChampionTrait"/>.
/// </summary>
public static class RegionDanger
{
    /// <summary>The highest tier.</summary>
    public const int MaxTier = 3;

    /// <summary>The danger tier of a mob spawning with its body at <paramref name="position"/>.</summary>
    public static int TierAt(Vector3 position) =>
        Math.Max(Math.Max(DistanceTier(position), BiomeTier(position)), Math.Max(DepthTier(position.Y), HomeTierOfInsects(position)));

    // The underground jungle sits beside the sandworm in the progression, whatever its depth
    private static int HomeTierOfInsects(Vector3 position)
    {
        var (x, y, z) = position.BlockCell();
        return InsectHome.Contains(x, y, z) ? WaspConfig.HomeDangerTier : 0;
    }

    /// <summary>The tier of the distance from the origin on the ground.</summary>
    public static int DistanceTier(Vector3 position)
    {
        var distance = new Vector2(position.X, position.Z).Length();
        if (distance >= MobConfig.RegionFarRadiusBlocks) return 3;
        if (distance >= MobConfig.RegionMidRadiusBlocks) return 2;
        return distance >= MobConfig.RegionStarterRadiusBlocks ? 1 : 0;
    }

    /// <summary>The danger tier a natural spawn of a kind made for <paramref name="homeTier"/> takes at
    /// <paramref name="position"/>: how far the spot's tier lies past the kind's own, never below 0.</summary>
    public static int TierFor(Vector3 position, int homeTier) => Math.Max(0, TierAt(position) - Math.Max(0, homeTier));

    /// <summary>The tier of the biome over the spot.</summary>
    public static int BiomeTier(Vector3 position) => BiomeTier(TerrainGenerator.BiomeAt(position.X, position.Z));

    /// <summary>The tier of <paramref name="biome"/>, following the progression ladder: the desert (before the tower)
    /// and the taiga (beside it) 1, the jungle 2, the frozen wastes and the charred land 3, every other 0.</summary>
    public static int BiomeTier(Biome biome) => biome switch
    {
        Biome.Desert or Biome.Taiga => 1,
        Biome.Jungle => 2,
        Biome.Frozen or Biome.Charred => 3,
        _ => 0,
    };

    /// <summary>The tier of the depth: 0 above the caves, at least 1 in them, 2 from the deep caves, 3 near the
    /// barrier.</summary>
    public static int DepthTier(float y)
    {
        if (y <= WorldGenerationConfig.BarrierTopY + MobConfig.RegionBarrierMarginBlocks) return 3;
        if (y >= WorldGenerationConfig.CaveEchoBottomY) return 0;
        return CaveDifficulty.TierAt(y) >= MobConfig.RegionDeepCaveTier ? 2 : 1;
    }

    /// <summary>The health and damage multiplier of <paramref name="tier"/>: 1 at tier 0, rising with the tier.</summary>
    public static float Multiplier(int tier) => 1f + Math.Clamp(tier, 0, MaxTier) * MobConfig.RegionDangerPerTier;

    /// <summary>The chance a surface spawn at <paramref name="tier"/> is a champion: a little from the start, more with
    /// every tier.</summary>
    public static float ChampionChance(int tier) =>
        MobConfig.ChampionChanceBase + Math.Clamp(tier, 0, MaxTier) * MobConfig.ChampionChancePerTier;

    /// <summary>
    /// Whether a spawn with <paramref name="chance"/> of being a champion is one, and its trait, from three uniform rolls
    /// in 0..1: whether it is a champion, whether it has a trait (<see cref="MobConfig.ChampionTraitChance"/>), and which.
    /// An ordinary mob never has a trait.
    /// </summary>
    /// <summary>Whether a kind of <paramref name="attitude"/> may spawn a champion at all: only a hostile one; a
    /// neutral animal or a critter never does.</summary>
    public static bool MayBeChampion(EntityAttitude attitude) => attitude == EntityAttitude.Hostile;

    public static (bool Champion, ChampionTrait Trait) RollChampion(float chance, float championRoll, float traitChanceRoll,
        float traitRoll)
    {
        if (championRoll >= chance) return (false, ChampionTrait.None);
        if (traitChanceRoll >= MobConfig.ChampionTraitChance) return (true, ChampionTrait.None);
        return (true, (ChampionTrait)(1 + Math.Min(TraitCount - 1, (int)(traitRoll * TraitCount))));
    }

    // How many traits a champion can roll (every ChampionTrait but None)
    private const int TraitCount = (int)ChampionTrait.Chilling;

    /// <summary>A health pool or a hit of <paramref name="baseAmount"/> scaled to <paramref name="tier"/>, never below
    /// the base.</summary>
    public static int Scale(int baseAmount, int tier) =>
        Math.Max(baseAmount, (int)MathF.Round(baseAmount * Multiplier(tier)));

    /// <summary><paramref name="amount"/> raised by <paramref name="factor"/> for a <paramref name="champion"/> (rounded,
    /// never below the amount); unchanged for an ordinary mob.</summary>
    public static int ChampionScaled(int amount, bool champion, float factor) =>
        !champion ? amount : Math.Max(amount, (int)MathF.Round(amount * factor));

    /// <summary>The effect a venomous champion's hits apply.</summary>
    public const string VenomEffect = "venom";

    /// <summary>The effect a searing champion's hits apply, and the one a fireproof champion shrugs off.</summary>
    public const string BurningEffect = "burning";

    /// <summary>The effect a chilling champion's hits apply.</summary>
    public const string ChillEffect = "slowness";

    /// <summary>A hit of <paramref name="mob"/> landing on <paramref name="target"/>: a venomous champion envenoms it, a
    /// searing one sets it burning and a chilling one slows it.</summary>
    public static void OnHit(Mob mob, IMobTarget target)
    {
        var effect = mob.Trait switch
        {
            ChampionTrait.Venomous => VenomEffect,
            ChampionTrait.Searing => BurningEffect,
            ChampionTrait.Chilling => ChillEffect,
            _ => null,
        };
        if (effect != null) Status.StatusEffects.Apply(target, effect, 1f);
    }

    /// <summary>The tier, whether it is a champion and its trait packed in one byte for the wire and the save: the tier in
    /// the low two bits, the trait in the next three, the champion flag above.</summary>
    public static byte Pack(int tier, bool champion, ChampionTrait trait) =>
        (byte)(Math.Clamp(tier, 0, MaxTier) | (((byte)trait & TraitMask) << 2) | (champion ? ChampionBit : 0));

    /// <summary>The tier, champion flag and trait a <see cref="Pack"/> byte holds. A byte with a trait but no champion
    /// flag (an elite saved before champions) reads as a champion, since only a champion carries a trait; an undefined
    /// trait reads as none.</summary>
    public static (int Tier, bool Champion, ChampionTrait Trait) Unpack(byte packed)
    {
        var trait = (ChampionTrait)((packed >> 2) & TraitMask);
        if (!Enum.IsDefined(trait)) trait = ChampionTrait.None;
        var champion = (packed & ChampionBit) != 0 || trait != ChampionTrait.None;
        return (packed & 3, champion, trait);
    }

    private const int TraitMask = 7;
    private const int ChampionBit = 1 << 5;
}
