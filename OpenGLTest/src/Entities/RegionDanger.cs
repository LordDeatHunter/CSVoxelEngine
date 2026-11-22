using System;
using System.Numerics;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Entities;

/// <summary>
/// The regional danger ladder (plans/PROGRESSION.md PR-12), GL-free and pure: how dangerous the surface's goblins, slimes
/// and wild animals are where they spawn, as a tier 0..3 from three things, the highest winning. Distance from the
/// world's origin on the ground (the starter ring is 0, then 1, 2 past <see cref="MobConfig.RegionMidRadiusBlocks"/>, 3
/// past <see cref="MobConfig.RegionFarRadiusBlocks"/>); the biome (the jungle is 2); and depth, read from the cave
/// difficulty tier (<see cref="CaveDifficulty.TierAt"/>, so the caves' own scale is the one rule): any cave is at least
/// 1, a deep one (<see cref="MobConfig.RegionDeepCaveTier"/>) 2 and the band above the barrier 3. A tier scales health
/// and damage (<see cref="Multiplier"/>), and from tier 2 a share of spawns are elites with one <see cref="EliteTrait"/>
/// (<see cref="RollElite"/>). Cave, hell and sky mobs keep their own layer scaling and never take this.
/// </summary>
public static class RegionDanger
{
    /// <summary>The highest tier.</summary>
    public const int MaxTier = 3;

    /// <summary>The danger tier of a mob spawning with its body at <paramref name="position"/>.</summary>
    public static int TierAt(Vector3 position) =>
        Math.Max(Math.Max(DistanceTier(position), BiomeTier(position)), DepthTier(position.Y));

    /// <summary>The tier of the distance from the origin on the ground.</summary>
    public static int DistanceTier(Vector3 position)
    {
        var distance = new Vector2(position.X, position.Z).Length();
        if (distance >= MobConfig.RegionFarRadiusBlocks) return 3;
        if (distance >= MobConfig.RegionMidRadiusBlocks) return 2;
        return distance >= MobConfig.RegionStarterRadiusBlocks ? 1 : 0;
    }

    /// <summary>The tier of the biome over the spot (the jungle is 2, every other 0).</summary>
    public static int BiomeTier(Vector3 position) =>
        TerrainGenerator.BiomeAt(position.X, position.Z) == Biome.Jungle ? 2 : 0;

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

    /// <summary>The chance a spawn at <paramref name="tier"/> is an elite: none under tier 2.</summary>
    public static float EliteChance(int tier) => tier < 2 ? 0f : (tier - 1) * MobConfig.EliteChancePerTier;

    /// <summary>The elite trait a spawn at <paramref name="tier"/> rolls from two uniform rolls in 0..1 (whether, then
    /// which); <see cref="EliteTrait.None"/> for an ordinary mob.</summary>
    public static EliteTrait RollElite(int tier, float chanceRoll, float traitRoll)
    {
        if (chanceRoll >= EliteChance(tier)) return EliteTrait.None;
        return (EliteTrait)(1 + Math.Min(2, (int)(traitRoll * 3f)));
    }

    /// <summary>A health pool or a hit of <paramref name="baseAmount"/> scaled to <paramref name="tier"/>, more for an
    /// elite's health (<paramref name="eliteHealth"/>), never below the base.</summary>
    public static int Scale(int baseAmount, int tier, bool eliteHealth = false) =>
        Math.Max(baseAmount, (int)MathF.Round(baseAmount * Multiplier(tier) * (eliteHealth ? MobConfig.EliteHealthFactor : 1f)));

    /// <summary>The effect a venomous elite's hits apply.</summary>
    public const string VenomEffect = "venom";

    /// <summary>A hit of <paramref name="mob"/> landing on <paramref name="target"/>: a venomous elite envenoms it.</summary>
    public static void OnHit(Mob mob, IMobTarget target)
    {
        if (mob.Elite == EliteTrait.Venomous) Status.StatusEffects.Apply(target, VenomEffect, 1f);
    }

    /// <summary>The tier and trait packed in one byte for the wire (tier in the low two bits).</summary>
    public static byte Pack(int tier, EliteTrait elite) => (byte)(Math.Clamp(tier, 0, MaxTier) | ((byte)elite << 2));

    /// <summary>The tier and trait a <see cref="Pack"/> byte holds.</summary>
    public static (int Tier, EliteTrait Elite) Unpack(byte packed) =>
        (packed & 3, (EliteTrait)Math.Min(3, packed >> 2));
}
