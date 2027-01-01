using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Alps;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.DesertHollows;
using VoxelEngine.WorldGen.DesertRocks;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.RiverCountry;
using VoxelEngine.WorldGen.Scorch;
using VoxelEngine.WorldGen.Wetlands;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.Chunks;

/// <summary>
/// The process-global, seed-dependent column-data cache and the accessors over it, extracted
/// from <see cref="Chunk"/>. Columns are a pure function of (world seed, chunk position), so
/// this is shared by chunk generation and the far LOD.
/// </summary>
public static class ColumnCache
{
    // The cap test used to be `ColumnCache.Count >= limit`, and ConcurrentDictionary.Count
    // acquires EVERY lock in the table; it was evaluated on every miss, on the path the four
    // chunk-gen threads and the far-LOD scanner (its IWorldSource.Fill) share. GenerationalCache counts its own inserts
    // with Interlocked instead. See GenerationalCache for the four-generation eviction rule.
    private static readonly GenerationalCache<(int X, int Z), ColumnData> Cache =
        new(WorldGenerationConfig.ColumnCacheCapacity, WorldGenerationConfig.ColumnCacheGenerations);

    // The far tile threads' own (DistantScanner): they pass over many times the columns the chunks, the scanner and the
    // main thread read, and would push those out of the shared one every few seconds
    private static readonly GenerationalCache<(int X, int Z), ColumnData> DistantCache =
        new(WorldGenerationConfig.DistantColumnCacheCapacity, WorldGenerationConfig.ColumnCacheGenerations);

    [ThreadStatic] private static bool t_readsDistant;

    /// <summary>Gives the calling worker thread the far tiles' cache from now on. Never the main thread.</summary>
    internal static void UseDistantCacheOnThisThread() => t_readsDistant = true;

    // Static, so a miss on any of the four chunk-gen threads does not allocate a closure per call.
    // The miss is where WorldgenReads counts a column (once per column, uncontended).
    private static readonly Func<(int X, int Z), ColumnData> Compute =
        static key =>
        {
            WorldgenReads.Note();
            return TerrainGenerator.Compute(key.X, key.Z);
        };

    /// <summary>
    /// Drops every cached column. <see cref="WorldSeed.Apply"/> calls it for a seed/world swap;
    /// <see cref="WorldSeed.EndWorld"/> also calls it after the last quiesced world releases its
    /// ownership. Both callers require lifecycle transitions and direct readers to be serialized.
    /// </summary>
    internal static void Reset()
    {
        Cache.Clear();
        DistantCache.Clear();
    }

    // WorldgenReads deliberately counts the miss (Compute), never a hit: Get is called per cell or
    // probe by the tree, fluid, carver and LOD code on the gen workers. After a WorldSeed.Apply
    // the cache is empty, so every read that follows is a counted miss.
    /// <summary>
    /// Returns the 2D generation inputs for a chunk column. Nothing generated is ever solid
    /// above Heights[x, z]; the block at that height is solid unless a cave or entrance carved
    /// it. Cached, deterministic, and safe to call from any thread.
    /// </summary>
    public static ColumnData Get(int chunkX, int chunkZ) =>
        (t_readsDistant ? DistantCache : Cache).GetOrAdd((chunkX, chunkZ), Compute);

    /// <summary>
    /// The terrain heightmap for a chunk column, indexed by (x &lt;&lt; SizeShift) | z. Ravines
    /// are already cut in; caves are not (they are 3D). See <see cref="Get"/>.
    /// </summary>
    public static int[] GetHeights(int chunkX, int chunkZ) => Get(chunkX, chunkZ).Heights;

    /// <summary>The column if it is already cached, never computing it (a caller on the main thread).</summary>
    public static bool TryPeek(int chunkX, int chunkZ, out ColumnData? column) => Cache.TryPeek((chunkX, chunkZ), out column);

    /// <summary>Per-column biomes for a chunk column, indexed like
    /// <see cref="GetHeights"/>. The far LOD reads this to pick biome surface tiles.</summary>
    public static Biome[] GetBiomes(int chunkX, int chunkZ) => Get(chunkX, chunkZ).Biomes;

    /// <summary>
    /// Fills one column of a chunk's block array from the chunk floor up to the terrain height:
    /// grass on top, dirt for dirtDepth blocks under it, stone below that. dirtDepth == 0 marks a
    /// bare stone column, deep ravine walls, where the top block is stone too. A wet column tops
    /// out in dirt instead. That is the fill of every grass biome (forest, taiga, steppe, savanna,
    /// the set <see cref="BiomeTraits.RimsWaterWithSand"/> names), whose shoreline columns build
    /// from sand, capped with gravel where <see cref="TerrainGenerator.IsGravelPatch"/> holds; the
    /// desert, the ocean and the frozen plains wear their own materials. <paramref name="terrainHeight"/>
    /// (ravines cut in) decides how deep to fill; <paramref name="bed"/> (ravines not cut) decides
    /// whether the column is water.
    /// </summary>
    internal static void GenerateColumn(ushort[] blocks, int chunkX, int chunkZ, int x, int z,
        int terrainHeight, int bed, int dirtDepth, int lowerBoundY, Biome biome, ColumnData? column = null)
    {
        var worldX = chunkX * Size + x;
        var worldZ = chunkZ * Size + z;

        var topBlock = TerrainGenerator.SurfaceBlock;
        var soilBlock = TerrainGenerator.SoilBlock;
        var soilDepth = dirtDepth;
        // The top of a bare Charred column: its charred stone, or a scorched column's glass
        var charredBare = TerrainGenerator.CharredStoneBlock;

        switch (biome)
        {
            case Biome.Desert:
                // Dune sand over sandstone. A ravine that stripped the soil (dirtDepth 0)
                // still reads as bare rock, the same rule the forest column uses.
                topBlock = TerrainGenerator.SandBlock;
                soilBlock = TerrainGenerator.SandstoneBlock;
                soilDepth = dirtDepth == 0 ? 0 : WorldGenerationConfig.SandstoneDepth;
                if (TerrainErg.IsCore(chunkX, chunkZ))
                {
                    soilBlock = TerrainGenerator.SandBlock;
                    soilDepth = WorldGenerationConfig.SandstoneDepth + 6;
                }
                // A lively stretch wears red sand on top (DesertZones); a bare-rock column keeps its rock
                else if (soilDepth > 0 && DesertZones.RedGroundAt(worldX, worldZ))
                {
                    topBlock = TerrainGenerator.RedSandBlock;
                }
                break;

            case Biome.Beach:
                // Deep sand over the rock
                (topBlock, soilBlock) = (TerrainGenerator.SandBlock, TerrainGenerator.SandBlock);
                soilDepth = dirtDepth == 0 ? 0 : BeachConfig.SandDepth;
                break;

            case Biome.Ocean:
                // A Dynamic shore column above the sand shelf's foot wears its stretch of coast (CoastShores):
                // sand, gravel, rock, a cliff, grass, mud or ice, by its land biome and the shore noise
                var shore = column?.Shore?[(x << SizeShift) | z] ?? default;
                if (shore.Kind != ShoreKind.None
                    && terrainHeight >= WorldGenerationConfig.SeaLevel - WorldGenerationConfig.OceanSandDepth)
                {
                    CoastShores.Materials(shore.Kind, shore.Land, worldX, worldZ, terrainHeight,
                        out topBlock, out soilBlock, out soilDepth);
                    break;
                }

                // Depth below the waterline picks the floor: shelf sand, slope gravel, deep
                // basin stone. Each material fills its own band, so there is no soil gradient.
                (topBlock, soilBlock) =
                    terrainHeight >= WorldGenerationConfig.SeaLevel - WorldGenerationConfig.OceanSandDepth
                        ? (TerrainGenerator.SandBlock, TerrainGenerator.SandBlock)
                        : terrainHeight >= WorldGenerationConfig.SeaLevel - WorldGenerationConfig.OceanGravelDepth
                            ? (TerrainGenerator.GravelBlock, TerrainGenerator.GravelBlock)
                            : (TerrainGenerator.RockBlock, TerrainGenerator.RockBlock);
                soilDepth = 2;
                break;

            case Biome.Frozen:
                // Frozen soil under the snow layer the snow pass lays on top, over stone. A ravine
                // that stripped the soil (dirtDepth 0) is bare rock, like the desert's.
                topBlock = TerrainGenerator.PermafrostBlock;
                soilBlock = TerrainGenerator.PermafrostBlock;
                soilDepth = dirtDepth == 0 ? 0 : 2;
                break;

            case Biome.Charred:
                // Dark rock dominates the province; ash pockets and shallow cinder give it
                // variation without replacing deep stone hosts for caves and ores.
                topBlock = TerrainNoise.VolcanicProvinceNoise.GetNoise(
                    worldX * WorldGenerationConfig.CharredMaterialSampleMultiplier,
                    worldZ * WorldGenerationConfig.CharredMaterialSampleMultiplier) > 0f
                    ? TerrainGenerator.CharredStoneBlock : TerrainGenerator.AshBlock;
                soilBlock = TerrainGenerator.CinderSoilBlock;
                soilDepth = dirtDepth == 0 ? 0 : Math.Min(dirtDepth, 2);
                // A scorched column's own cover (ScorchRelief): a dune's deep ash, a glass scar's or crater's obsidian
                switch (column?.Scorch?[(x << SizeShift) | z] ?? ScorchSurface.None)
                {
                    case ScorchSurface.Ash:
                        topBlock = soilBlock = TerrainGenerator.AshBlock;
                        if (soilDepth != 0) soilDepth = ScorchConfig.DuneAshDepth;
                        break;
                    case ScorchSurface.Glass:
                        topBlock = charredBare = LavaPoolCrust.CrustBlock;
                        break;
                }
                break;

            default:
                // Every grass biome (forest, taiga, steppe, savanna: the set
                // BiomeTraits.RimsWaterWithSand names, which the far LOD reads too) keeps the grass
                // over dirt set above. Sand and gravel ring actual water only: the height band plus
                // a lake or river rim.
                // Without the weight test a dry ravine floor in the band would wear sand in the
                // middle of the forest, which is what made random patches before.
                break;
        }

        // The fill loop's first depth is t, and subsequent depths decrease by one. No material
        // query is needed when the column starts above this chunk.
        var t = terrainHeight - lowerBoundY;
        if (t < 0) return;

        // The alpine dress (WorldGen/Alps) lays its own top on turf, a pale streak and loose stones
        var alpine = column?.Alpine?[(x << SizeShift) | z] ?? CraggySurface.Land;
        var bareTop = alpine switch
        {
            CraggySurface.Pale => AlpineTurf.PaleBlock,
            CraggySurface.Loose => TerrainGenerator.GravelBlock,
            CraggySurface.Bare => TerrainGenerator.RockBlock,
            _ => BlockType.Air,
        };

        // A funky column (FunkyTerrain) has exposed tops all down its band, not just at its height, so it always
        // takes its top and soil blocks
        var funky = column?.Funky;
        var funkyIndex = (x << SizeShift) | z;
        var isFunky = funky is not null && funky.Solid[funkyIndex] != UInt128.Zero;
        var needTop = soilDepth != 0 && (t < Size || isFunky);
        var needSoil = soilDepth != 0 && (Math.Max(1, t - (Size - 1)) <= Math.Min(soilDepth, t) || isFunky);

        if (biome is not Biome.Desert and not Biome.Ocean and not Biome.Frozen and not Biome.Charred
            and not Biome.Beach)
        {
            var beach = dirtDepth != 0 && TerrainGenerator.IsBeachHeight(terrainHeight)
                        && (needTop || needSoil)
                        && TerrainGenerator.SurfaceWaterWeight(worldX, worldZ) > 0f;
            // The jungle's river country has mud shores and grassy banks where another river has sand
            var riverGround = biome == Biome.Jungle && dirtDepth != 0
                ? column?.RiverGround?[(x << SizeShift) | z] ?? RiverGround.None
                : RiverGround.None;
            if (riverGround != RiverGround.None && terrainHeight >= column!.WaterLevel[(x << SizeShift) | z])
            {
                if (needTop) topBlock = riverGround == RiverGround.Mud ? JungleMud.MudBlock : TerrainGenerator.SurfaceBlock;
            }
            else if (beach)
            {
                soilBlock = TerrainGenerator.SandBlock;
                if (needTop)
                    topBlock = TerrainGenerator.IsGravelPatch(worldX, worldZ)
                        ? TerrainGenerator.GravelBlock
                        : TerrainGenerator.SandBlock;
            }
            else if (needTop)
            {
                topBlock = TerrainGenerator.IsWaterColumn(worldX, worldZ, bed)
                    ? TerrainGenerator.SoilBlock
                    : TerrainGenerator.SurfaceBlock;
                // The jungle floor is wet mud in noise patches (JungleMud); a ravine-stripped column stays rock
                if (biome == Biome.Jungle && topBlock == TerrainGenerator.SurfaceBlock
                    && JungleMud.IsMud(worldX, worldZ))
                    topBlock = JungleMud.MudBlock;
            }

            // A wetland's ground is mud and grass and its rims mud, never a beach (Wetland.SurfaceBlock); a flooded
            // column's dirt rots to mud with the water (StampMud)
            if (Wetland.IsWetland(biome))
            {
                if (beach) soilBlock = TerrainGenerator.SoilBlock;
                if (needTop) topBlock = Wetland.SurfaceBlock(biome, worldX, worldZ, topBlock);
            }
        }

        if (alpine == CraggySurface.Turf && soilDepth != 0) (topBlock, soilBlock) = (AlpineTurf.TurfBlock, TerrainGenerator.SoilBlock);

        if (isFunky)
        {
            // A band standing in water (a mega arch in the sea or a lake, a spire's overhang over a river) is stone
            // under the water and wears the land's cover above it: the coast's land cover over the sea, grass rather
            // than a water column's dirt elsewhere. A mega arch's rock (a sealed band) wears its cover straight on the
            // stone, with no soil under it, so its stepped sides read as rock with a mossy cap
            var (dryTop, drySoil, wetTop) = (topBlock, soilBlock, int.MinValue);
            var level = column!.WaterLevel[funkyIndex];
            if (bed < level)
            {
                wetTop = level;
                if (biome == Biome.Ocean)
                    CoastShores.LandCover(CoastShores.LandBiomeAt(worldX, worldZ), out dryTop, out drySoil);
                else if (dryTop == TerrainGenerator.SoilBlock)
                    dryTop = TerrainGenerator.SurfaceBlock;
            }
            var capOnly = false;
            switch (funky!.Cover?[funkyIndex] ?? BandCover.Default)
            {
                // A worldgen anomaly's earth (a floating island, a hollow hill) is grass over dirt whatever lies under it
                case BandCover.Earthen:
                    (dryTop, drySoil) = (TerrainGenerator.SurfaceBlock, TerrainGenerator.SoilBlock);
                    soilDepth = Math.Max(soilDepth, FunkyTerrainConfig.MaxSoilDepth);
                    break;
                // And a desert or stone one is rock through, its ground cell included, as is a desert formation's
                // (painted below)
                case BandCover.Bare or BandCover.Layered or BandCover.Swirled or BandCover.DryRock
                    or BandCover.HollowRock or BandCover.HollowSand or BandCover.HollowRubble or BandCover.HollowSlab:
                    soilDepth = 0;
                    break;
                // A leaning rock is bare, but the ground its front hangs over keeps the column's own cover
                case BandCover.Boulder:
                    (dryTop, drySoil) = (TerrainGenerator.RockBlock, TerrainGenerator.RockBlock);
                    if (FunkyColumns.CoverAbove(funky.Base[funkyIndex], funky.Solid[funkyIndex], funky.Base[funkyIndex]) > 0)
                        soilDepth = 0;
                    break;
                // A craggy range's ledge keeps the column's own ground; the hollow under it is bare
                case BandCover.CapOnly:
                    capOnly = true;
                    break;
                // A cliff prow wears its own land's cover over a bare wall and over the sea alike
                case BandCover.Turf or BandCover.LayeredTurf:
                    var land = column.Biomes[funkyIndex];
                    CoastShores.LandCover(land, out dryTop, out _);
                    if (land == Biome.Jungle && JungleMud.IsMud(worldX, worldZ)) dryTop = JungleMud.MudBlock;
                    drySoil = TerrainGenerator.RockBlock;
                    if (soilDepth == 0) (soilDepth, capOnly) = (1, true);
                    break;
                default:
                    if (funky.Sealed?[funkyIndex] == true) drySoil = TerrainGenerator.RockBlock;
                    break;
            }
            FunkyTerrain.FillColumn(blocks, x, z, lowerBoundY, funky!.Base[funkyIndex], funky.Solid[funkyIndex],
                topBlock, soilBlock, soilDepth, wetTop, dryTop, drySoil, capOnly);
            var paint = funky.Cover?[funkyIndex] ?? BandCover.Default;
            if (DesertRockStrata.Paints(paint))
                DesertRockStrata.Paint(blocks, x, z, worldX, worldZ, lowerBoundY, funky.Base[funkyIndex],
                    funky.Solid[funkyIndex], paint);
            else if (DesertHollowStrata.Paints(paint))
                DesertHollowStrata.Paint(blocks, x, z, worldX, worldZ, lowerBoundY, funky.Base[funkyIndex],
                    funky.Solid[funkyIndex], paint);
            return;
        }

        for (var y = 0; y < Size; y++)
        {
            var depth = terrainHeight - (lowerBoundY + y);
            if (depth < 0) break;

            blocks[Idx(x, y, z)] = soilDepth == 0
                ? biome == Biome.Charred && depth == 0 ? charredBare
                : depth == 0 && bareTop != BlockType.Air ? bareTop
                : depth == 0 && IsScree(column, chunkX, chunkZ, x, z, terrainHeight)
                    ? TerrainGenerator.GravelBlock : TerrainGenerator.RockBlock
                : depth == 0 ? topBlock
                : depth <= soilDepth ? soilBlock
                : TerrainGenerator.RockBlock;
        }
    }

    /// <summary>
    /// <see cref="TerrainGenerator.IsScree"/> for a column of a chunk. A generated <paramref name="column"/> carries
    /// the land height of every cell, so the four slope neighbors come from it (or from the neighbor chunk
    /// column's, which the mesh gate has ready anyway) instead of four more height evaluations; a supplied
    /// column has none and probes. Both give the same answer.
    /// </summary>
    private static bool IsScree(ColumnData? column, int chunkX, int chunkZ, int x, int z, int height)
    {
        var worldX = chunkX * Size + x;
        var worldZ = chunkZ * Size + z;
        if (!TerrainGenerator.IsScreeCandidate(worldX, worldZ, height)) return false;
        if (column?.Land is null) return TerrainGenerator.IsGentleByProbe(worldX, worldZ, height);
        var p = WorldGenerationConfig.ScreeSlopeProbe;
        return TerrainGenerator.IsGentle(height, LandAt(column, chunkX, chunkZ, x + p, z),
            LandAt(column, chunkX, chunkZ, x - p, z), LandAt(column, chunkX, chunkZ, x, z + p),
            LandAt(column, chunkX, chunkZ, x, z - p));
    }

    // The land height at a cell offset from this chunk column, which may lie in a neighbor column
    private static float LandAt(ColumnData column, int chunkX, int chunkZ, int x, int z)
    {
        var owner = (x | z) is >= 0 and < Size ? column : Get(chunkX + (x >> SizeShift), chunkZ + (z >> SizeShift));
        return owner.Land![((x & SizeMask) << SizeShift) | (z & SizeMask)];
    }
}
