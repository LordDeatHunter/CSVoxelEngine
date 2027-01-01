namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the Dynamic wetlands (<see cref="VoxelEngine.WorldGen.Wetlands.Wetland"/>): the swamp and the mangrove
/// swamp, their province, their sea-level hummock profile and their flora
/// (<see cref="VoxelEngine.WorldGen.Wetlands.WetlandFlora"/>).
/// </summary>
public static class WetlandConfig
{
    // Seed offsets of the wetland noises, clear of every TerrainNoise and feature channel (those stop at 263)
    public const int ProvinceSeedOffset = 411;
    public const int HummockSeedOffset = 412;
    public const int GroundSeedOffset = 413;

    // The wetland province: one low-frequency noise. The swamp takes the share above SwampProvinceStart..End of
    // temperate or warm wet land; the mangrove the share above MangroveProvinceStart..End of warm wet coast, so
    // mangroves are commoner along a tropical shore than swamps are inland.
    public const float ProvinceFrequency = 1f / 1600f;
    public const float SwampProvinceStart = 0.30f;
    public const float SwampProvinceEnd = 0.46f;
    public const float MangroveProvinceStart = -0.5f;
    public const float MangroveProvinceEnd = -0.3f;

    // The province is lowland only: both weights fade out as the relief's highland weight, cordillera support or
    // tableland mask (whichever is largest) climbs from UplandStart to UplandEnd.
    public const float UplandStart = 0.02f;
    public const float UplandEnd = 0.2f;

    // The swamp keeps off the cold: its "not cold" share falls from 1 at ColdFadeStart to 0 at ColdFadeEnd, well under
    // the cold biomes' line (taiga reaches down to a cold weight near 0.55 on its dry edge), so neither the swamp nor its
    // shape and water ever reach a taiga or tundra.
    public const float ColdFadeStart = 0.05f;
    public const float ColdFadeEnd = 0.4f;

    // The mangrove's coast: its weight rises with the (folded) ocean weight from MangroveCoastStart to
    // MangroveCoastEnd, so it lines the land side of the shore (the ocean biome starts at OceanShoreWeight).
    public const float MangroveCoastStart = 0.02f;
    public const float MangroveCoastEnd = 0.10f;

    // The sea-level profile a wetland pulls its land onto: SeaLevel + bias + hummock noise * amplitude, never
    // deeper than MaxPoolDepth under the sea level, so a pool is 1..MaxPoolDepth deep. The swamp is mostly
    // hummocks with pools between, the mangrove mostly water with mud islets.
    public const float HummockFrequency = 1f / 11f;
    public const float SwampLevelBias = 0f;
    public const float SwampHummockAmplitude = 3.2f;
    public const float MangroveLevelBias = -1.6f;
    public const float MangroveHummockAmplitude = 3.0f;
    public const int MaxPoolDepth = 3;
    // A weight lays none of the profile up to ShapeStart and all of it from ShapeEnd (Wetland.ShapeShare)
    public const float ShapeStart = 0.2f;
    public const float ShapeEnd = 0.6f;

    // Only lowland is flattened: the profile's weight fades out as the land it replaces climbs from
    // LowlandStart to LowlandEnd, so a hill or a range inside the province stands out of the marsh as dry ground.
    public const float LowlandStart = 18f;
    public const float LowlandEnd = 34f;

    // The swamp's ground mix: mud where the ground noise tops SwampMudThreshold, grass elsewhere; the mangrove's
    // hummocks are all mud.
    public const float GroundFrequency = 1f / 9f;
    public const float SwampMudThreshold = 0.15f;

    // --- Wetland flora (WetlandFlora) ---
    // Lily pads on a pool's surface cell, reeds standing in the shallows (pools at most ReedMaxDepth deep) and
    // tall ferns, ferns and grass on a hummock, each a per-column hash roll; a mangrove's waterline cell beside
    // its wood tangles into roots at MangroveRootTangleChance.
    public const float LilyPadChance = 0.22f;
    public const float ReedChance = 0.30f;
    public const int ReedMaxDepth = 1;
    public const float HummockCoverChance = 0.55f;
    public const float HummockTallFernShare = 0.25f;
    public const float HummockFernShare = 0.35f;
    public const float MangroveRootTangleChance = 0.6f;
}
