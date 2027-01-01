using System;

namespace VoxelEngine.Player.Climate;

/// <summary>
/// What worn gear holds off of the climate, each a share 0..1 (1 is full protection): <paramref name="Warmth"/>
/// against the cold, <paramref name="Cooling"/> against the scorchlands' heat and <paramref name="DeepCooling"/>
/// against hell's and the volcano's. The sum of every worn piece's <c>equip.warmth</c>, <c>equip.cooling</c> and
/// <c>equip.deepCooling</c> (which defaults to its cooling), clamped (<see cref="Items.GearStatsCalculator.Climate"/>).
/// </summary>
public readonly record struct ClimateProtection(float Warmth, float Cooling, float DeepCooling)
{
    /// <summary>Nothing worn that protects.</summary>
    public static readonly ClimateProtection None = new(0f, 0f, 0f);

    /// <summary>The share that protects against a heat of <paramref name="level"/>.</summary>
    public float CoolingAgainst(HeatLevel level) => level == HeatLevel.Deep ? DeepCooling : Cooling;

    /// <summary>This protection plus one piece's, each share clamped to 0..1.</summary>
    public ClimateProtection Plus(float warmth, float cooling, float deepCooling) => new(
        Math.Clamp(Warmth + warmth, 0f, 1f), Math.Clamp(Cooling + cooling, 0f, 1f),
        Math.Clamp(DeepCooling + deepCooling, 0f, 1f));
}
