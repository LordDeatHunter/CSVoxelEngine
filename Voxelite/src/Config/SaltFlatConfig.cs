namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the desert's salt flats (WorldGen/Desert/SaltFlats): small dead-level pans of cracked white salt with thin
/// lithium crusts lying on them, which grow back. Dynamic worlds only.
/// </summary>
public static class SaltFlatConfig
{
    /// <summary>Worldgen switch (<c>VOXEL_WORLDGEN</c>), like every other feature's.</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("SaltFlats");

    // --- Where: at most one per 2^CellShift-block cell, rolled at Chance, on the desert only ---
    public const int CellShift = 8;
    public const float Chance = 0.5f;
    /// <summary>How many spots of its cell a site tries before it gives up: most of a desert is too steep for a pan.</summary>
    public const int Tries = 12;
    /// <summary>How many cells round the player's own <c>/locate salt_flat</c> searches.</summary>
    public const int LocateRings = 12;
    /// <summary>The desert weight the center needs: well inside a desert.</summary>
    public const float MinDesertWeight = 0.75f;

    // --- The pan: 14 to 30 blocks across, ragged, dead level, the ground sloping to it on every side ---
    public const float MinRadius = 7f;
    public const float MaxRadius = 13f;
    public const float Lobing = 0.3f;
    /// <summary>How far each column's edge is pushed in or out, in blocks.</summary>
    public const float RimJitter = 0.6f;
    /// <summary>The ring round the pan the ground slopes to it in, and its rise per block: a pan stands only where the ground
    /// lies within their product of its level, so nothing steps at the ring's outer edge.</summary>
    public const int BankWidth = 8;
    public const float BankSlope = 0.5f;
    /// <summary>How deep the salt goes, in blocks.</summary>
    public const int Depth = 2;
    /// <summary>The share of a fresh pan's columns with a lithium crust.</summary>
    public const float CrustChance = 0.12f;
}
