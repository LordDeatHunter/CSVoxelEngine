using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.DesertHollows;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.RiverCountry;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;
using VoxelEngine.WorldGen.Uplands;
using VoxelEngine.WorldGen.Water.Shores;

namespace VoxelEngine.WorldGen;

/// <summary>
/// The worldgen front-end over the tree growth engine (<see cref="TreeGrower"/>): decides which
/// columns root a tree and of which <see cref="TreeSpecies"/> (each species' <c>worldgen</c>
/// rules), grows every tree to maturity over the terrain heightmap and stamps the rasterized
/// cells into chunks. The trees of one 64x64 XZ cell grow together (<see cref="TreeBatch"/>),
/// each avoiding the cells of the batch's earlier trees and the SOLO shapes (one tree grown
/// alone, cached per trunk) of the neighbor cells' trees. Like <see cref="WormCarver"/>'s
/// cells, a batch is a pure function of its cell key: any chunk stamps the share of every
/// nearby batch that crosses it, so neighbors agree without shared state. Growth only uses cells above the terrain
/// heightmap, wood only replaces air or leaves and leaves only settle into air, so trees never
/// bury terrain and caves (carved before this runs) never lose rock to them.
/// The solo shapes and cell batches live in <see cref="TreeBatches"/> and the chunk stamp in
/// <see cref="TreeStamper"/>; this class keeps the placement and forwards their public entry points.
/// </summary>
public static class TreeGenerator
{
    // One placement stream for every species, so spacing compares like with like across a biome
    // border and the gate order is identical for all of them.
    private const int PlacementSalt = 0x7E5715;
    private const ulong DynamicSpeciesSalt = 0xD1A0C5EEC15UL;

    /// <summary>Every registered species in ordinal name order (never dictionary order).</summary>
    private static readonly TreeSpecies[] Species;

    /// <summary>The worldgen species of each biome (indexed by the enum value), null where none grows.</summary>
    internal static readonly TreeSpecies?[] SpeciesByBiome;

    /// <summary>The species planted inside an oasis disc, or null when none declares
    /// <c>worldgen.oasis</c>.</summary>
    private static readonly TreeSpecies? OasisSpecies;

    private sealed class ProfileTable
    {
        internal required TreeSpecies?[] Primary { get; init; }
        internal required TreeSpecies[][] Choices { get; init; }
        internal required TreeSpecies? Oasis { get; init; }
        /// <summary>The weighted trees of the jungle's river country, which grow nowhere else.</summary>
        internal required TreeSpecies[] RiverCountry { get; init; }
        /// <summary>The tree of the desert hollows' clefts and that of their basins (<see cref="HollowGround"/>).</summary>
        internal required TreeSpecies? Cleft { get; init; }
        internal required TreeSpecies? Basin { get; init; }
        internal required float MaxDensity { get; init; }
        internal required int MinSpacing { get; init; }
        internal required int ReachHorizontal { get; init; }
        internal required int ReachUp { get; init; }
        internal required int ReachDown { get; init; }
        internal required int ReachChunkRadius { get; init; }
    }

    private static readonly ProfileTable LegacyTable;
    private static readonly ProfileTable DynamicTable;
    private static ProfileTable ActiveTable => WorldSeed.Profile == WorldGenProfile.Dynamic ? DynamicTable : LegacyTable;

    /// <summary>The species planted at a column: an oasis palm inside its disc, none round a Dynamic cenote, desert sinkhole or salt flat or in a bamboo grove, otherwise the
    /// Legacy first biome member or a separately rolled Dynamic eligible member.</summary>
    private static TreeSpecies? SpeciesAt(int x, int z, Biome? headWoodland)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic)
            return OasisSpecies != null && OasisGenerator.IsDisc(x, z)
                ? OasisSpecies
                : SpeciesByBiome[(int)TerrainGenerator.FloraBiomeAt(x, z)];

        if (DynamicTable.Oasis != null && OasisGenerator.IsDisc(x, z)) return DynamicTable.Oasis;
        // A desert hollow grows its own trees, a few snags on the bare basin and tall ones in the clefts
        var part = DesertHollowSites.At(x, z)?.GroundAt(x, z) ?? HollowGround.None;
        if (part != HollowGround.None)
            return part == HollowGround.Cleft ? DynamicTable.Cleft : part == HollowGround.Basin ? DynamicTable.Basin : null;
        // No tree stands over a cenote's pit or close round its rim
        if (CenoteGenerator.IsNear(x, z)) return null;
        if (DesertSinkholes.IsNear(x, z)) return null;
        // Nothing grows on a salt flat
        if (SaltFlats.Meets(x, z, x, z)) return null;
        // A bamboo grove is bamboo alone
        if (BambooGroves.IsGrove(x, z)) return null;
        var biome = TerrainGenerator.FloraBiomeAt(x, z);
        if (headWoodland is { } woodland && LakeHeads.IsOpen(biome)) biome = woodland;
        // The river country's trees stand apart, so its rivers show between them
        if (headWoodland is null && biome == Biome.Jungle && DynamicTable.RiverCountry.Length > 0 && JungleRivers.IsAt(x, z))
            return ChooseDynamicSpecies(DynamicTable.RiverCountry, x, z);
        return DynamicSpeciesFor(biome, x, z);
    }

    /// <summary>The immutable Dynamic row, exposed read-only for content contract checks.</summary>
    internal static IReadOnlyList<TreeSpecies> DynamicRowFor(Biome biome) =>
        Array.AsReadOnly(DynamicTable.Choices[(int)biome]);

    /// <summary>The selected species of an actual Dynamic biome row, without a terrain query.</summary>
    internal static TreeSpecies? DynamicSpeciesFor(Biome biome, int x, int z)
    {
        var choices = DynamicTable.Choices[(int)biome];
        if (choices.Length == 0) return null;
        return ChooseDynamicSpecies(choices, x, z);
    }

    /// <summary>The separately salted root choice, before any picked-species placement gate.</summary>
    internal static TreeSpecies ChooseDynamicSpecies(TreeSpecies[] choices, int x, int z)
    {
        if (choices.Length == 0) throw new ArgumentException("Need at least one eligible tree species.", nameof(choices));
        if (choices.Length == 1) return choices[0];
        double total = 0;
        foreach (var species in choices) total += species.Worldgen!.DynamicWeight!.Value;
        var roll = (SplitMix64.Mix(PlacementBits(x, z) ^ DynamicSpeciesSalt) >> 11) * (1.0 / (1UL << 53)) * total;
        foreach (var species in choices)
        {
            roll -= species.Worldgen!.DynamicWeight!.Value;
            if (roll < 0) return species;
        }
        return choices[^1];
    }

    // Leaves of every species, by id. Sized once at first touch (see the static constructor), so
    // a read must go through IsLeaf unless the id is known to be loaded content.
    internal static readonly bool[] LeafById;

    // Wood and leaves of every species with a canopy. A leafless species (cactus) has no canopy,
    // so its wood is left out.
    private static readonly bool[] CanopyBlockById;

    // The highest worldgen density: a column whose placement hash is at or above it can never
    // root anything, so it is rejected before any noise is read.
    private static float MaxDensity => ActiveTable.MaxDensity;

    /// <summary>How far horizontally any worldgen tree reaches from its trunk (<see cref="TreeRasterizer.ReachOf"/>).</summary>
    public static int ReachHorizontal => ActiveTable.ReachHorizontal;

    /// <summary>How far above its base cell any worldgen tree reaches.</summary>
    public static int ReachUp => ActiveTable.ReachUp;

    /// <summary>How far below its base cell any worldgen tree reaches (its roots, or leaves hanging past the base).</summary>
    public static int ReachDown => ActiveTable.ReachDown;

    /// <summary><see cref="ReachHorizontal"/> in whole chunks, rounded up.</summary>
    public static int ReachChunkRadius => ActiveTable.ReachChunkRadius;

    // Explicit so the tables are built the first time anything touches this class, not at
    // whatever point beforefieldinit would allow; RequireLoaded enforces that this is after
    // ContentRegistry.Load, so the per-id tables are sized for the loaded content
    static TreeGenerator()
    {
        BlockTables.RequireLoaded(nameof(TreeGenerator));
        LeafById = new bool[BlockTables.IdCount];
        CanopyBlockById = new bool[BlockTables.IdCount];

        Species = TreeSpeciesRegistry.All.OrderBy(s => s.Name, StringComparer.Ordinal).ToArray();

        LegacyTable = BuildTable(WorldGenProfile.Legacy);
        DynamicTable = BuildTable(WorldGenProfile.Dynamic);
        SpeciesByBiome = LegacyTable.Primary;
        OasisSpecies = LegacyTable.Oasis;

        foreach (var species in Species)
        {
            if (!species.HasLeaves) continue;
            LeafById[species.LeavesId] = true;
            CanopyBlockById[species.LeavesId] = true;
            if (species.FruitLeavesId != 0)
                LeafById[species.FruitLeavesId] = CanopyBlockById[species.FruitLeavesId] = true;
            CanopyBlockById[species.WoodId] = true;
        }
    }

    private static ProfileTable BuildTable(WorldGenProfile profile)
    {
        var biomes = Enum.GetValues<Biome>();
        var primary = new TreeSpecies?[biomes.Max(b => (int)b) + 1];
        var choices = new TreeSpecies[primary.Length][];
        foreach (var biome in biomes)
        {
            var members = Species.Where(s => s.Worldgen?.Allows(profile) == true
                && s.Worldgen.GrowsIn(biome) && !s.Worldgen.Oasis && !s.Worldgen.RiverCountry
                && s.Worldgen.Hollow != HollowGround.Cleft).ToArray();
            primary[(int)biome] = members.FirstOrDefault();
            var weighted = profile == WorldGenProfile.Dynamic
                ? members.Where(s => s.Worldgen!.DynamicWeight.HasValue).ToArray()
                : [];
            choices[(int)biome] = profile == WorldGenProfile.Dynamic && weighted.Length > 0
                ? weighted
                : members.Take(1).ToArray();
            if (weighted.Length > 1)
            {
                var spacing = weighted[0].Worldgen!.Spacing;
                if (weighted.Any(s => s.Worldgen!.Spacing != spacing))
                    throw new InvalidOperationException($"Dynamic {biome} tree species need the same spacing.");
            }
        }

        var riverCountry = Species.Where(s => profile == WorldGenProfile.Dynamic
            && s.Worldgen is { RiverCountry: true, DynamicWeight: not null } rules && rules.Allows(profile)).ToArray();
        if (riverCountry.Any(s => s.Worldgen!.Spacing != riverCountry[0].Worldgen!.Spacing))
            throw new InvalidOperationException("The river country's tree species need the same spacing.");
        var eligible = profile == WorldGenProfile.Dynamic
            ? choices.SelectMany(row => row ?? []).Concat(Species.Where(s => s.Worldgen?.Allows(profile) == true
                && (s.Worldgen.Oasis || s.Worldgen.Hollow != HollowGround.None))).Concat(riverCountry).Distinct().ToArray()
            : Species.Where(s => s.Worldgen?.Allows(profile) == true).ToArray();
        var reachHorizontal = 0;
        var reachUp = 0;
        var reachDown = 0;
        var maxDensity = 0f;
        var minSpacing = eligible.Length == 0 ? 0 : eligible.Min(s => s.Worldgen!.Spacing);
        foreach (var species in eligible)
        {
            maxDensity = Math.Max(maxDensity, species.Worldgen!.DensityFor(profile));
            var (horizontal, up, down) = TreeRasterizer.ReachOf(species);
            reachHorizontal = Math.Max(reachHorizontal, horizontal);
            // A wading species' base stands up to its wade depth over its ground (the water floor), and every
            // reader of the up reach measures from the ground
            reachUp = Math.Max(reachUp, up + species.Worldgen!.WadeDepth);
            reachDown = Math.Max(reachDown, down);
        }
        if (2 * reachHorizontal > WorldGenerationConfig.TreeCellBlocks)
            throw new InvalidOperationException(
                $"{profile} tree reach {reachHorizontal} x 2 exceeds the {WorldGenerationConfig.TreeCellBlocks}-block batch cell.");
        return new ProfileTable
        {
            Primary = primary,
            Choices = choices,
            Oasis = eligible.FirstOrDefault(s => s.Worldgen!.Oasis),
            RiverCountry = riverCountry,
            Cleft = eligible.FirstOrDefault(s => s.Worldgen!.Hollow == HollowGround.Cleft),
            Basin = eligible.FirstOrDefault(s => s.Worldgen!.Hollow == HollowGround.Basin),
            MaxDensity = maxDensity,
            MinSpacing = minSpacing,
            ReachHorizontal = reachHorizontal,
            ReachUp = reachUp,
            ReachDown = reachDown,
            ReachChunkRadius = (reachHorizontal + Chunk.Size - 1) / Chunk.Size,
        };
    }

    /// <summary>
    /// The world y range <see cref="Stamp"/> can write in a chunk whose neighborhood (<see
    /// cref="ChunkTerrainFill.NeighborhoodHeights"/>) has ground heights between the two bounds. A tree it stamps
    /// roots within <see cref="ReachHorizontal"/> of the chunk, so inside that neighborhood, on its base cell one
    /// above the ground (<see cref="TryGetTree"/>), and every cell of it, roots included, lies within <see
    /// cref="ReachDown"/> below and <see cref="ReachUp"/> above that base (<see cref="TreeRasterizer.ReachOf"/>).
    /// </summary>
    internal static StampBand WriteBand(int neighborhoodMinHeight, int neighborhoodMaxHeight) =>
        new(neighborhoodMinHeight + 1 - ReachDown, neighborhoodMaxHeight + 1 + ReachUp);

    /// <summary>Stamps every tree whose volume can intersect the chunk at (worldX0, worldY0, worldZ0) (<see cref="TreeStamper.Stamp"/>).</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0) =>
        TreeStamper.Stamp(blocks, ref state, worldX0, worldY0, worldZ0);

    /// <summary>
    /// Whether (x, z) roots a tree, of which species and at which base cell (the air cell over
    /// the column's ground): a <see cref="TryGetSite"/> that, in a Dynamic world, keeps its footing
    /// (<see cref="TreeFooting"/>: no carved or flooded ground under the trunk, no surface structure
    /// in reach), checked last as the dearest gate. A Legacy world keeps generating exactly what it did.
    /// </summary>
    public static bool TryGetTree(int x, int z, out TreeSpecies species, out int baseY) =>
        TryGetSite(x, z, out species, out baseY)
        && (WorldSeed.Profile != WorldGenProfile.Dynamic
            || TreeFooting.Holds(species, x, baseY, z, TreeRasterizer.ReachOf(species).Horizontal));

    /// <summary>
    /// Whether (x, z) passes every placement gate over the heightmap, before the footing. The gates
    /// run cheapest first and are side-effect free: the placement hash against the profile's highest
    /// density and closest spacing, species choice, species density and lowest-hash spacing, the keep-clear sites and
    /// the spawn clearing, openness thinning, then water, soil, ground height and slope.
    /// </summary>
    internal static bool TryGetSite(int x, int z, out TreeSpecies species, out int baseY)
    {
        species = null!;
        baseY = 0;

        var own = PlacementHash(x, z);
        if (own >= MaxDensity)
            return false;
        // Every species keeps at least this spacing. Hashes only, so nearly every column leaves before any noise is read
        var minSpacing = ActiveTable.MinSpacing;
        if (!WinsSpacing(x, z, own, minSpacing))
            return false;

        // A lake's peninsula head or island grows its own amount of trees (LakeHeads)
        var wood = 0f;
        var woodland = Biome.Forest;
        var onHead = WorldSeed.Profile == WorldGenProfile.Dynamic && LakeHeads.TryWoodAt(x, z, out wood, out woodland);
        if (onHead && own >= wood)
            return false;

        var found = SpeciesAt(x, z, onHead ? woodland : null);
        if (found?.Worldgen == null)
            return false;
        var rules = found.Worldgen;
        var density = onHead ? wood : rules.DensityFor(WorldSeed.Profile);
        if (own >= density)
            return false;
        if (rules.Spacing > minSpacing && !WinsSpacing(x, z, own, rules.Spacing))
            return false;

        var reach = TreeRasterizer.ReachOf(found).Horizontal;
        if (FeatureExclusion.Intersects(x - reach, z - reach, x + reach, z + reach)
            || WaystonePlacement.SpawnIntersects(x - reach, z - reach, x + reach, z + reach))
            return false;
        // A trunk never stands in a jungle shaft's mouth (its crown may hang over one)
        if (JungleShafts.IntersectsDisc(x, z, TreeRasterizer.BlockRadius(found.MaxPx) + 1))
            return false;

        // Keep the origin spawn in the open (see TreeSpawnClearRadius)
        if (rules.SpawnClear
            && Math.Abs(x) <= WorldGenerationConfig.TreeSpawnClearRadius
            && Math.Abs(z) <= WorldGenerationConfig.TreeSpawnClearRadius)
            return false;

        if (own >= density * TerrainErg.Retention(x, z))
            return false;
        // An oasis palm thins from the water's edge out through the green ring (OasisGenerator.PalmShare)
        if (rules.Oasis && own >= density * OasisGenerator.PalmShare(x, z))
            return false;

        // Open regions thin the trees (see TerrainGenerator.ForestOpenness), each species by its
        // own share of it. The mask is read only for the few columns that already pass the raw
        // density, so the common case never pays for the noise.
        if (rules.Openness > 0f && !onHead
            && own >= density * (1f - rules.Openness * TerrainGenerator.ForestOpenness(x, z)))
            return false;

        // The desert's life zones: none on dead sand, groves in the lively stretches (Legacy: no zones)
        if (rules.DesertLife > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic
            && own >= density * (1f - rules.DesertLife * (1f - DesertZones.TreeShare(DesertZones.Life(x, z)))))
            return false;

        // The wide beaches' palms stand in loose groves
        if (rules.BeachGroves > 0f
            && own >= density * (1f - rules.BeachGroves * (1f - WideBeaches.GroveShare(x, z))))
            return false;

        // How far up its density the column rolled, for the meadows that keep only the lowest; a head keeps its own amount
        var rank = onHead ? 0f : own / density;
        // An earth-pillar field is an open meadow and keeps trunks off its spires (Uplands)
        if (EarthPillars.ClearsTree(x, z, rank))
            return false;
        // A rock tower stands in open ground (Ranges)
        if (RockTowers.ClearsTree(x, z, rank))
            return false;
        // Nor on the dry towers or their scree slopes, and few round them
        if (DryTowers.DryTowerSites.ClearsTree(x, z, rank))
            return false;
        // Nor on a wild massif's bare faces and risers
        if (WildMassifs.ClearsTree(x, z))
            return false;
        // A cliff prow's top is an open meadow
        if (Prows.CliffProwSites.ClearsTree(x, z, rank))
            return false;
        // An alpine region has hardly a tree in its valleys and none on its slopes
        if (Alps.AlpineRegions.ClearsTree(x, z, own / density))
            return false;
        // Nor in front of a mountain passage's mouth
        if (Passages.MountainPassages.ClearsTree(x, z))
            return false;
        // No trunk stands on a hill outcrop's rock or close round it (Dynamic)
        if (HillOutcrops.IsNear(x, z))
            return false;
        // ... nor in or close round a big boulder (Dynamic)
        if (BigBoulders.IsNear(x, z))
            return false;
        // ... nor in the crown of a sleeping forest ent, which stands there as a tree of its own (Dynamic)
        if (Ents.EntSites.IsNear(x, z))
            return false;
        // A wild wheat field is open land with hardly a tree in it (Dynamic)
        if (WheatFields.ClearsTree(x, z, rank))
            return false;

        // A landmark species stands alone among the biome's common trees
        if (rules.LandmarkSpacing > 0 && YieldsToLandmark(found, x, z, own))
            return false;

        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var li = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        var height = column.Heights[li];
        // Nothing grows in water; a trunk in a lake or river would still poke its crown out of
        // the surface. A dry basin below the waterline is land, so the test is the wet one. A wading
        // species (a mangrove) is the exception: in water at most its wade depth deep, its base stands
        // one above the surface and its roots reach down through the water to the floor. Nothing wades in lava or oil.
        var baseGround = height;
        if (TerrainGenerator.IsWaterColumn(x, z, height))
        {
            var level = column.WaterLevel[li];
            if (rules.WadeDepth <= 0 || level - height > rules.WadeDepth || column.LavaPool[li] || column.OilPool[li])
                return false;
            baseGround = level;
        }
        if (column.DirtDepth[li] < rules.MinSoil || column.Alpine?[li] == Ranges.CraggySurface.Turf)
            return false;
        // The trees climb a craggy range's shoulders and ledges as far as its soil does
        var treeLine = rules.MaxGround + (column.Craggy?[li] == true ? CraggyRangeConfig.TreeLineLift : 0);
        // On a lake's head they stand close to the water, and a hollow's floor may lie under the sea level
        var lowest = onHead ? Math.Min(rules.MinGround, WorldGenerationConfig.SeaLevel + 1) : rules.MinGround;
        var hollow = rules.Hollow == HollowGround.None ? null : DesertHollowSites.At(x, z);
        if (height > treeLine || height < lowest && hollow == null)
            return false;
        // Where a cleft's walls close over its room, the open ground is the basin's
        if (rules.Hollow == HollowGround.Cleft && hollow?.IsCleftFloor(height) != true) return false;
        if (!SurfaceClearance.Allows(baseGround, 1 + TreeRasterizer.ReachOf(found).Up))
            return false;

        var slope = rules.MaxSlope;
        if (Math.Abs(HeightAt(x + 1, z) - height) > slope
            || Math.Abs(HeightAt(x - 1, z) - height) > slope
            || Math.Abs(HeightAt(x, z + 1) - height) > slope
            || Math.Abs(HeightAt(x, z - 1) - height) > slope)
            return false;

        species = found;
        baseY = baseGround + 1;
        return true;
    }

    // Lowest-hash spacing: no other column within the spacing (Chebyshev) has a lower placement hash
    private static bool WinsSpacing(int x, int z, float own, int spacing)
    {
        for (var dx = -spacing; dx <= spacing; dx++)
        for (var dz = -spacing; dz <= spacing; dz++)
        {
            if (dx == 0 && dz == 0) continue;
            if (PlacementHash(x + dx, z + dz) < own)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Whether a column rolling the landmark <paramref name="species"/> yields to another column within its
    /// <see cref="TreeWorldgenRules.LandmarkSpacing"/> that rolls it too with a lower hash and wins the shared
    /// spacing. Hashes only, no terrain: that column may still fail a later gate and leave a gap, but two such trees
    /// never stand closer than the landmark spacing.
    /// </summary>
    private static bool YieldsToLandmark(TreeSpecies species, int x, int z, float own)
    {
        var rules = species.Worldgen!;
        var s = rules.LandmarkSpacing;
        for (var dx = -s; dx <= s; dx++)
        for (var dz = -s; dz <= s; dz++)
        {
            if (dx == 0 && dz == 0) continue;
            int nx = x + dx, nz = z + dz;
            var hash = PlacementHash(nx, nz);
            if (hash < own && RollsSpecies(species, nx, nz) && WinsSpacing(nx, nz, hash, rules.Spacing))
                return true;
        }
        return false;
    }

    // Whether the column's species roll would pick the species in any biome it grows in (the column's own biome unread)
    private static bool RollsSpecies(TreeSpecies species, int x, int z)
    {
        var table = ActiveTable;
        var dynamic = WorldSeed.Profile == WorldGenProfile.Dynamic;
        foreach (var biome in species.Worldgen!.Biomes)
        {
            if (!dynamic)
            {
                if (table.Primary[(int)biome] == species) return true;
                continue;
            }
            var row = table.Choices[(int)biome];
            if (row.Length > 0 && ChooseDynamicSpecies(row, x, z) == species) return true;
        }
        return false;
    }

    // The raw placement bits of a column: PlacementHash derives the placement float from them, and
    // any other per-tree roll (the Dynamic species pick) derives its own, so they all share one source.
    private static ulong PlacementBits(int x, int z) =>
        SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ PlacementSalt);

    /// <summary>The column's placement hash in [0, 1): the density gate, spacing and batch order.</summary>
    internal static float PlacementHash(int x, int z) =>
        (SplitMix64.Mix(PlacementBits(x, z) + 0x9E3779B97F4A7C15UL) >> 40) * (1f / (1 << 24));

    /// <summary>
    /// The tree batch cell holding a coordinate. Arithmetic shift is floor division, so negative
    /// coordinates group into the right cell (<c>/</c> would round toward zero and split cell -1 in two).
    /// </summary>
    internal static int CellOf(int coord) => coord >> WorldGenerationConfig.TreeCellShift;

    internal static int HeightAt(int x, int z) =>
        ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift)
            .Heights[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];

    /// <summary>Whether a block id is the leaves of any tree species (false for an id past the
    /// table, which a later, wider content load can produce).</summary>
    public static bool IsLeaf(ushort blockId)
    {
        var table = LeafById;
        return (uint)blockId < (uint)table.Length && table[blockId];
    }

    /// <summary>Wood or leaves of a species with a canopy: the blocks whose break shakes leaves loose.
    /// A leafless species' wood (cactus) is excluded because it has no canopy.
    /// False for an id past the table, as <see cref="IsLeaf"/>.</summary>
    public static bool IsTreeBlock(ushort blockId)
    {
        var table = CanopyBlockById;
        return (uint)blockId < (uint)table.Length && table[blockId];
    }

    /// <summary>
    /// Drops the cached tree shapes and cell batches; only <see cref="WorldSeed.Apply"/> (and tests) call it, since
    /// both are a function of the seed.
    /// </summary>
    internal static void ResetCaches() => TreeBatches.ResetCaches();
}
