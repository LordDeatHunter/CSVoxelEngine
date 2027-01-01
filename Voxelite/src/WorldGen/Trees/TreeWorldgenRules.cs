using System.Collections.Generic;
using VoxelEngine.WorldGen.Desert;

namespace VoxelEngine.WorldGen.Trees;

/// <summary>
/// Where worldgen plants a <see cref="TreeSpecies"/>: the biomes it grows in and the per-column
/// placement rules. Immutable; a species with no rules never generates naturally.
/// </summary>
public sealed class TreeWorldgenRules
{
    /// <summary>World profiles in which this species may generate.</summary>
    public required IReadOnlyList<WorldGenProfile> Profiles { get; init; }

    /// <summary>The biomes the species grows in; non-empty, no duplicates.</summary>
    public required IReadOnlyList<Biome> Biomes { get; init; }

    /// <summary>Whether the species is planted only inside an oasis disc (an oasis palm), never
    /// by the ordinary biome placement.</summary>
    public bool Oasis { get; init; }

    /// <summary>Chance per candidate column, 0..1.</summary>
    public required float Density { get; init; }

    /// <summary>Dynamic-only density, leaving the Legacy density unchanged.</summary>
    public required float DynamicDensity { get; init; }

    /// <summary>Explicit positive share in a Dynamic weighted row; null keeps the old primary choice.</summary>
    public float? DynamicWeight { get; init; }

    /// <summary>Minimum gap to another trunk in blocks.</summary>
    public required int Spacing { get; init; }

    /// <summary>
    /// Minimum Chebyshev gap in blocks to another tree of the same species, 0 for none: a landmark species
    /// (the baobab) stands alone among the biome's common trees. A column yields to any lower-hash column in
    /// that range whose species roll would pick this species too (<see cref="TreeGenerator"/>).
    /// </summary>
    public int LandmarkSpacing { get; init; }

    /// <summary>Largest height step across the footprint.</summary>
    public required int MaxSlope { get; init; }

    /// <summary>Soil depth the column needs.</summary>
    public required int MinSoil { get; init; }

    /// <summary>Lowest ground height the species grows on.</summary>
    public required int MinGround { get; init; }

    /// <summary>Highest ground height the species grows on.</summary>
    public required int MaxGround { get; init; }

    /// <summary>
    /// Share of <see cref="TerrainGenerator.ForestOpenness"/> thinning the species takes, 0..1:
    /// 1 thins it like the broadleaf forest, 0 ignores open regions entirely.
    /// </summary>
    public float Openness { get; init; } = 1f;

    /// <summary>
    /// Share of the Dynamic desert's life zones the species takes, 0..1 (<see cref="DesertZones.TreeShare"/>):
    /// 1 keeps it off dead sand and thickens it into groves in the lively stretches, 0 ignores the zones.
    /// </summary>
    public float DesertLife { get; init; }

    /// <summary>
    /// Share of the wide beaches' palm groves the species takes, 0..1 (<see cref="Coast.WideBeaches.GroveShare"/>):
    /// 1 gathers it into loose groups with open sand between, 0 ignores the groves.
    /// </summary>
    public float BeachGroves { get; init; }

    /// <summary>The part of a desert hollow the species grows in (<see cref="DesertHollows.DesertHollow"/>), whatever height
    /// that lies at.</summary>
    public DesertHollows.HollowGround Hollow { get; init; }

    /// <summary>Whether the species belongs to the jungle's river country alone
    /// (<see cref="VoxelEngine.WorldGen.RiverCountry.JungleRivers.IsAt"/>), which picks its trees from these species instead of the
    /// dense jungle's.</summary>
    public bool RiverCountry { get; init; }

    /// <summary>Whether the species keeps out of the spawn clearing (<see cref="WorldGenerationConfig.TreeSpawnClearRadius"/>).</summary>
    public bool SpawnClear { get; init; } = true;

    /// <summary>
    /// The block worldgen lays as this species' fallen (hollow) log on the floor of the biomes it
    /// is the tree of, a facing model block whose state byte holds the log's axis; 0 means none.
    /// </summary>
    public ushort FallenLogId { get; init; }

    /// <summary>The blocks a sapling of the species roots on; empty keeps the soil rule (see
    /// <c>TreeGrowthWriter.IsSaplingGround</c>).</summary>
    public ushort[] GroundIds { get; init; } = [];

    /// <summary>The deepest water the species roots in (<c>worldgen.wadeDepth</c>), its base one above the water
    /// surface; 0 keeps it on dry ground.</summary>
    public int WadeDepth { get; init; }

    /// <summary>Whether the species grows in <paramref name="biome"/>.</summary>
    public bool GrowsIn(Biome biome)
    {
        for (var i = 0; i < Biomes.Count; i++)
            if (Biomes[i] == biome) return true;
        return false;
    }

    /// <summary>Whether this immutable rule admits the selected world profile.</summary>
    public bool Allows(WorldGenProfile profile)
    {
        for (var i = 0; i < Profiles.Count; i++)
            if (Profiles[i] == profile) return true;
        return false;
    }

    /// <summary>The placement density for the selected profile.</summary>
    public float DensityFor(WorldGenProfile profile) =>
        profile == WorldGenProfile.Dynamic ? DynamicDensity : Density;
}
