using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.TowerMobs;

namespace VoxelEngine.Particles.Telegraphs;

/// <summary>
/// The ground marks of a Skeleton King (GL-free): where each attack winding up will land, filling in as its blow nears
/// (the bludgeon's cone and its shockwave's ring, the charge's lane, the whirlwind's disc, a rise's lines, red; the spots a
/// summon raises its dead on, green), and the hazards it already set going (the unburst rest of each eruption line, every
/// cage and rain spot until it bursts or the bones fall). Read from the king's own state, so the authoritative world and a
/// client's mirror draw the same marks.
/// </summary>
public static class KingGroundMarks
{
    /// <summary>Appends every mark of <paramref name="king"/> to <paramref name="into"/>.</summary>
    public static void Collect(SkeletonKing king, List<GroundMark> into)
    {
        if (king.IsDead) return;
        if (king.Windup is { } windup && king.TelegraphLeft > 0f)
            AddWindup(king, windup, into);

        var blow = JuiceConfig.TelegraphBlowColor;
        foreach (var eruption in king.Eruptions)
        {
            var reach = eruption.BurstBlocks;
            var left = MobConfig.SkeletonKingEruptionLengthBlocks - reach;
            if (left <= 0f) continue;
            foreach (var line in eruption.Directions)
                into.Add(GroundMark.Strip(eruption.Origin + line * reach, line, left,
                    MobConfig.SkeletonKingEruptionRadius, 1f, blow));
        }
        foreach (var cage in king.Cages)
        {
            if (cage.Done) continue;
            foreach (var spot in cage.Points)
                into.Add(GroundMark.Disc(spot, MobConfig.SkeletonKingEruptionRadius, cage.Marking01, blow));
        }
        foreach (var rain in king.Rains)
        {
            if (rain.Done) continue;
            foreach (var spot in rain.Points)
                into.Add(GroundMark.Disc(spot, JuiceConfig.GroundMarkSpotRadius, rain.Marking01, blow));
        }
    }

    // The marks of the attack winding up, filled by how far its wind-up has run
    private static void AddWindup(SkeletonKing king, KingWindup windup, List<GroundMark> into)
    {
        var fill = windup.Seconds > 0f ? Math.Clamp(1f - king.TelegraphLeft / windup.Seconds, 0f, 1f) : 1f;
        var feet = windup.Feet;
        var forward = windup.Forward;
        var blow = JuiceConfig.TelegraphBlowColor;
        switch (windup.Variant)
        {
            case SkeletonKing.SlamVariant:
                into.Add(Bludgeon(feet, forward, fill));
                into.Add(GroundMark.Ring(feet, MobConfig.SkeletonKingBludgeonRingRadius - RingBandBlocks,
                    MobConfig.SkeletonKingBludgeonRingRadius, fill, blow));
                break;
            case SkeletonKing.ChargeVariant:
                into.Add(GroundMark.Strip(feet, forward, ChargeLaneBlocks, MobConfig.SkeletonKingChargeReach, fill, blow));
                break;
            case SkeletonKing.WhirlVariant:
                into.Add(Whirl(feet, fill));
                break;
            case SkeletonKing.EruptionVariant:
                foreach (var line in windup.RiseLines ?? [forward])
                    into.Add(GroundMark.Strip(feet, line, MobConfig.SkeletonKingEruptionLengthBlocks,
                        MobConfig.SkeletonKingEruptionRadius, fill, blow));
                break;
            case SkeletonKing.SummonVariant:
                // The spots the king marked when it started (SkeletonKing.SummonSpot), however it turns meanwhile
                foreach (var spot in king.Telegraph)
                    into.Add(GroundMark.Disc(spot, JuiceConfig.GroundMarkSpotRadius, fill, JuiceConfig.TelegraphSummonColor));
                break;
        }
    }

    /// <summary>The bludgeon's cone from a king with its feet at <paramref name="feet"/> facing
    /// <paramref name="forward"/>: the ground <see cref="SkeletonKing.InBludgeon"/> hits.</summary>
    public static GroundMark Bludgeon(Vector3 feet, Vector3 forward, float fill) =>
        GroundMark.Cone(feet, forward, 0f, MobConfig.SkeletonKingBludgeonReach,
            MathUtils.ToRadians(MobConfig.SkeletonKingBludgeonHalfAngleDegrees), fill, JuiceConfig.TelegraphBlowColor);

    /// <summary>The whirlwind's disc round a king with its feet at <paramref name="feet"/>: the ground its sweep
    /// (<see cref="SkeletonKing.InRing"/> at <see cref="MobConfig.SkeletonKingWhirlRadius"/>) hits.</summary>
    public static GroundMark Whirl(Vector3 feet, float fill) =>
        GroundMark.Disc(feet, MobConfig.SkeletonKingWhirlRadius, fill, JuiceConfig.TelegraphBlowColor);

    // How wide the band marking the bludgeon's shockwave ring is: its edge, since everything grounded inside it is hit
    private const float RingBandBlocks = 0.6f;

    // How far a charge rushes: its speed over its seconds, at the king's walk speed
    private static float ChargeLaneBlocks => MobConfig.SkeletonKingWalkSpeed * MobConfig.SkeletonKingChargeSpeedFactor
        * MobConfig.SkeletonKingChargeSeconds;
}
