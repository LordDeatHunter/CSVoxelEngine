namespace VoxelEngine.Config;

/// <summary>
/// The wild massifs' knobs (<c>WorldGen/Ranges/WildMassifs</c>, Dynamic worlds only): rare landmark massifs of one to
/// three horn peaks with concave flanks that sweep up from the land into sharp tips, a notched saddle between them that
/// can hold a moraine-dammed tarn, and terraced foothills, in any land biome. Changing a cell size, a chance, a seed
/// offset or a shape number re-lays every massif of an existing seed.
/// </summary>
public static class WildMassifConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("WildMassif");

    // --- Seed offsets and salts (audited unused) ---
    public const int WarpSeedOffset = 621;
    public const int RoughSeedOffset = 622;
    /// <summary>The candidate hash salt ("WMAS").</summary>
    public const int Salt = 0x574D4153;

    // --- Where ---

    /// <summary>Side of a candidate cell (blocks): one massif candidate per cell, its center anywhere inside.</summary>
    public const int CellBlocks = 640;

    /// <summary>Chance a cell rolls a candidate; land, climate and neighbor refusals thin it further.</summary>
    public const float Chance = 0.45f;

    /// <summary>Blocks kept clear between a massif's reach and a rock tower's outline.</summary>
    public const float TowerGap = 24f;

    // --- Peaks ---

    /// <summary>Chance of a lone horn; past it, of a twin; the rest are three-horn chains.</summary>
    public const float OnePeakShare = 0.2f;
    public const float TwoPeakShare = 0.75f;

    /// <summary>The main horn's rise over the massif's base land (blocks), before the ceiling clamp.</summary>
    public const float MinHeight = 95f;
    public const float MaxHeight = 150f;
    /// <summary>The other horns' share of the main horn's height.</summary>
    public const float SecondaryMinShare = 0.72f;
    public const float SecondaryMaxShare = 0.95f;
    /// <summary>A massif whose main horn the ceiling squashes below this rise is refused.</summary>
    public const float MinClampedHeight = 70f;
    /// <summary>Blocks kept under the Dynamic relief ceiling by the highest tip, roughness included.</summary>
    public const float CeilingMargin = 3f;

    /// <summary>A horn's footprint radius per block of its height: small is needle-steep, large is broad.</summary>
    public const float RadiusPerHeightMin = 0.62f;
    public const float RadiusPerHeightMax = 0.8f;

    /// <summary>Exponent of the concave profile <c>H (1 - r)^p</c>: 1 is a straight cone, higher sweeps the flanks
    /// out into a shallow foot under a steep, sharp tip.</summary>
    public const float ProfileExponentMin = 2.1f;
    public const float ProfileExponentMax = 2.6f;

    /// <summary>Spacing of neighboring horns in their mean radius: under 1 their footprints overlap into a saddle.</summary>
    public const float SpacingMin = 0.72f;
    public const float SpacingMax = 0.95f;

    /// <summary>How far a horn's outline lobes in or out (share of its radius): the lobes are its aretes and gullies.</summary>
    public const float Lobing = 0.15f;

    /// <summary>Domain warp of the horns' footprint (blocks), so the outlines are ragged rather than round.</summary>
    public const float WarpBlocks = 7f;
    public const float WarpFrequency = 1f / 45f;

    /// <summary>Crag roughness (blocks) on the upper faces, from a ridged noise; none on the foot.</summary>
    public const float RoughBlocks = 3f;
    public const float RoughFrequency = 1f / 24f;
    /// <summary>Rise (blocks) over which the roughness fades in from the foot.</summary>
    public const float RoughFadeRise = 30f;

    // --- Foothills and the fade into the land ---

    /// <summary>Terrace step height (blocks) of the foothills and the riser share of a step.</summary>
    public const float TerraceStep = 4f;
    public const float TerraceRiserStart = 0.62f;
    /// <summary>The foothills are terraced up to this share of the main horn's height, fading out over the top third.</summary>
    public const float TerraceTopShare = 0.36f;

    /// <summary>Normalized distance (share of the nearest horn's outline) at which the massif starts fading into the
    /// land; at 1 the land is untouched.</summary>
    public const float FadeStart = 0.72f;

    // --- Surface ---

    /// <summary>Slope (blocks per block) past which a column is bare rock instead of the biome's ground.</summary>
    public const float BareSlope = 1.15f;
    /// <summary>Slope past which snow slides off a face in patches, so rock shows through on the steep upper faces.</summary>
    public const float SnowShedSlope = 2.2f;
    /// <summary>Rough-noise level a steep column must pass to shed its snow: lower sheds more.</summary>
    public const float SnowShedThreshold = 0.6f;

    // --- Tarn ---

    /// <summary>Chance a multi-horn massif holds a tarn in its first saddle, where the ground can hold water and the
    /// saddle has room between the tips.</summary>
    public const float TarnChance = 1f;
    /// <summary>Tarn radius (blocks), wobbled by a lobed outline; shrunk to keep clear of the horn tips, and dropped below
    /// 0.6 of the minimum.</summary>
    public const float TarnMinRadius = 10f;
    public const float TarnMaxRadius = 17f;
    public const float TarnLobing = 0.18f;
    /// <summary>Share of a horn's radius its tip keeps clear of a tarn's lip.</summary>
    public const float TarnTipClearance = 0.15f;
    /// <summary>How far under the saddle crest the water stands, and the bowl's depth under the water.</summary>
    public const float TarnSink = 1f;
    public const float TarnDepth = 5f;
    /// <summary>The moraine lip round the water: its width (blocks) and height over the surface.</summary>
    public const float RimWidth = 3f;
    public const float RimHeight = 1.6f;
    /// <summary>How fast the moraine dam falls away outside its lip (blocks per block).</summary>
    public const float DamSlope = 0.9f;

    // --- Cache ---
    public const int CacheCapacity = 1024;
    public const int CacheGenerations = 4;
}
