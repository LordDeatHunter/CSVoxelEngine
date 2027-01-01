using System;
using VoxelEngine.Simulation;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// How one kind of kiln behaves, compiled from its anchor block's <c>kiln</c> object
/// (<see cref="BlockType.Kiln"/>): how many fuel units its hearth holds, how fast it melts, and
/// whether it may alloy two metals, plus where its model puts the hearth's props
/// (<see cref="Layout"/>). The kiln manager reads it through the anchor's block id, so the plain
/// kiln and a larger furnace share one state, save and wire shape.
/// </summary>
/// <param name="FuelCap">Units of fuel the hearth holds at once.</param>
/// <param name="MeltSpeed">Multiplier on the melt pace: 2 melts a chunk in half the time.</param>
/// <param name="CanAlloy">Whether the kiln may hold two metals at once and alloy them.</param>
public sealed record KilnProfile(int FuelCap, float MeltSpeed, bool CanAlloy)
{
    /// <summary>Fuel cap of a kiln object that names none.</summary>
    public const int DefaultFuelCap = 4;

    /// <summary>Smallest legal fuel cap.</summary>
    public const int MinFuelCap = 1;

    /// <summary>Largest legal fuel cap.</summary>
    public const int MaxFuelCap = 64;

    /// <summary>Largest legal melt speed (the smallest is anything above 0).</summary>
    public const float MaxMeltSpeed = 8f;

    /// <summary>Seconds a kiln of speed 1 takes to melt one <see cref="KilnManager.MeltChunkMl"/>
    /// chunk of a crucible's pending charge.</summary>
    public const float BaseMeltSeconds = 2f;

    /// <summary>The plain kiln's profile: the defaults of an empty <c>kiln</c> object.</summary>
    public static readonly KilnProfile Default = new(DefaultFuelCap, 1f, false);

    /// <summary>Where this kiln's model puts its opening, crucible, fire and fuel: the layout of
    /// its anchor's <c>multiblock.size</c> (<see cref="KilnLayout.ForSize"/>), the plain kiln's
    /// by default.</summary>
    public KilnLayout Layout { get; init; } = KilnLayout.Kiln;

    /// <summary>The item tag its hearth burns (<c>fuels</c>, <see cref="StationFuel.Accepts"/>); null burns any fuel.</summary>
    public string? FuelTag { get; init; }

    /// <summary>Whether its electric network heats it (an electric furnace, <see cref="ElectricKind.Furnace"/>): it takes no
    /// fuel, is never lit by hand, and works at the share of its draw it gets.</summary>
    public bool Electric { get; init; }

    /// <summary>Multiplier on the pace of the bake chamber (<c>bakeSpeed</c>).</summary>
    public float BakeSpeed { get; init; } = 1f;

    /// <summary>Units of one bake input its bake chamber holds (<c>bakeCap</c>, recipes/bake); 0 bakes nothing.</summary>
    public int BakeCap { get; init; }

    /// <summary>Cold metal pieces its fire heats at once (<c>reheatCap</c>, <see cref="HotMetals"/>), in the same chamber;
    /// 0 heats none.</summary>
    public int ReheatCap { get; init; }

    /// <summary>The most its chamber ever holds of one input, baking or heating.</summary>
    public int ChamberCap => Math.Max(BakeCap, ReheatCap);

    /// <summary>Milliliters the structure itself holds when it is its own vessel (<c>vesselMl</c>, the smeltery: no
    /// crucible, metal charged straight in and poured out through a faucet); 0 for a kiln that melts into a
    /// crucible.</summary>
    public int VesselMl { get; init; }

    /// <summary>Whether the structure is its own vessel (<see cref="VesselMl"/> above 0).</summary>
    public bool IsVessel => VesselMl > 0;

    /// <summary>Whether a crucible stands in its hearth: its layout has a bowl for one (a one-cell stove's hearth is too
    /// small, so it only burns fuel and bakes).</summary>
    public bool HoldsCrucible => Layout.HasBowl;

    /// <summary>Whether it is a boiler (<c>boiler</c>): lit, with water at it, it steams a steam engine against it
    /// (<c>Simulation.Power.SteamSupply</c>).</summary>
    public bool Boiler { get; init; }

    /// <summary>The cold liquid its fire also burns, out of a tank of its own (<c>liquid</c>, a boiler's creosote), or null.</summary>
    public string? LiquidName { get; init; }

    /// <summary>Milliliters of <see cref="LiquidName"/> the tank holds (<c>liquidMl</c>); 0 without one.</summary>
    public int LiquidCapMl { get; init; }

    /// <summary>The id of <see cref="LiquidName"/>, set once the molten materials are loaded; 0 without one.</summary>
    public byte LiquidId { get; internal set; }

    /// <summary>How it carburizes iron blooms into steel (<c>carburize</c>), or null when it does not.</summary>
    public CarburizeProfile? Carburize { get; init; }

    /// <summary>Seconds this kiln takes to melt one <see cref="KilnManager.MeltChunkMl"/> chunk
    /// while lit.</summary>
    public float MeltSeconds => BaseMeltSeconds / MeltSpeed;

    /// <summary>
    /// A validated profile: <paramref name="fuelCap"/> in
    /// <see cref="MinFuelCap"/>..<see cref="MaxFuelCap"/> and <paramref name="meltSpeed"/> above 0
    /// and at most <see cref="MaxMeltSpeed"/>; anything else throws an
    /// <see cref="ArgumentException"/> saying which.
    /// </summary>
    public static KilnProfile Create(int fuelCap, float meltSpeed, bool canAlloy)
    {
        if (fuelCap is < MinFuelCap or > MaxFuelCap)
            throw new ArgumentException($"fuelCap {fuelCap}; a kiln holds {MinFuelCap}..{MaxFuelCap} fuel units.");
        if (!float.IsFinite(meltSpeed) || meltSpeed <= 0f || meltSpeed > MaxMeltSpeed)
            throw new ArgumentException($"meltSpeed {meltSpeed}; a kiln melts at a speed above 0 and at most {MaxMeltSpeed}.");
        return new KilnProfile(fuelCap, meltSpeed, canAlloy);
    }
}
