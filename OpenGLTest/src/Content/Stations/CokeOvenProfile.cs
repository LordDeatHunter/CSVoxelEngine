using System;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// How one kind of coke oven behaves, compiled from its anchor block's <c>cokeOven</c> object
/// (<see cref="BlockType.CokeOven"/>). Where its fire burns and its liquid stands is <see cref="CokeOvenLayout"/>, which
/// mirrors its model.
/// </summary>
/// <param name="LoadCap">Charges of one dry-burn recipe the chamber holds, burnt together as one batch.</param>
/// <param name="FuelCap">Units of fuel the firebox holds.</param>
/// <param name="KindleSeconds">Seconds of fire a batch owes before its charges count: heating the chamber through.</param>
/// <param name="LiquidName">The cold molten material its batches sweat out (<c>liquid</c>).</param>
/// <param name="TankMl">How much of that liquid its trough holds; the rest burns off.</param>
public sealed record CokeOvenProfile(int LoadCap, int FuelCap, float KindleSeconds, string LiquidName, int TankMl)
{
    /// <summary>Largest legal <see cref="LoadCap"/> and <see cref="FuelCap"/>.</summary>
    public const int MaxCap = 64;

    /// <summary>Largest legal <see cref="TankMl"/>.</summary>
    public const int MaxTankMl = 60000;

    /// <summary>A profile that burns nothing, for a block id that is not (or no longer) a coke oven.</summary>
    public static readonly CokeOvenProfile Default = new(1, 1, 0f, "", 0);

    /// <summary>The id of <see cref="LiquidName"/>, set once the molten materials are loaded.</summary>
    public byte LiquidId { get; internal set; }

    /// <summary>A validated profile; a number out of its range throws an <see cref="ArgumentException"/> saying which.</summary>
    public static CokeOvenProfile Create(int loadCap, int fuelCap, float kindleSeconds, string? liquid, int tankMl)
    {
        if (loadCap is < 1 or > MaxCap) throw new ArgumentException($"loadCap {loadCap}; expected 1..{MaxCap} charges.");
        if (fuelCap is < 1 or > MaxCap) throw new ArgumentException($"fuelCap {fuelCap}; expected 1..{MaxCap} units.");
        if (!float.IsFinite(kindleSeconds) || kindleSeconds is < 0f or > 3600f)
            throw new ArgumentException($"kindleSeconds {kindleSeconds}; expected 0..3600.");
        if (string.IsNullOrWhiteSpace(liquid)) throw new ArgumentException("no liquid; name the molten material it sweats out.");
        if (tankMl is < 1 or > MaxTankMl) throw new ArgumentException($"tankMl {tankMl}; expected 1..{MaxTankMl}.");
        return new CokeOvenProfile(loadCap, fuelCap, kindleSeconds, liquid, tankMl);
    }
}
