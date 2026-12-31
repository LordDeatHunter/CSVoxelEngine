using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen;

/// <summary>
/// The grown tree shapes worldgen stamps and the far LOD reads: the SOLO shapes (one tree grown
/// alone over the heightmap, cached per trunk) and the <see cref="TreeBatch"/> of every 64x64 XZ
/// cell, whose trees grow together against the neighbor cells' solo shapes. Both caches are pure
/// functions of their key, read concurrently by the generation workers, the LOD builder and the
/// server's main-thread LOD builds. <see cref="TreeGenerator"/> owns the placement both read and
/// clears these caches in <see cref="TreeGenerator.ResetCaches"/>.
/// </summary>
internal static class TreeBatches
{
    /// <summary>
    /// One grown, rasterized tree: its species, base cell and every cell it writes in rasterizer
    /// order (wood first: the first <see cref="WoodCount"/> cells, nodes then shells, then the leaves), plus the
    /// vertical span of those cells. Immutable after build and shared across threads.
    /// </summary>
    internal sealed class TreeShape
    {
        public required TreeSpecies Species { get; init; }
        public required int X { get; init; }
        public required int BaseY { get; init; }
        public required int Z { get; init; }
        public required TreeCell[] Cells { get; init; }
        public required int WoodCount { get; init; }
        public required int MinY { get; init; }
        public required int MaxY { get; init; }

        /// <summary>
        /// Wraps a grown tree's rasterized cells, computing the vertical span (seeded with the
        /// base cell, so an empty raster still spans its base).
        /// </summary>
        internal static TreeShape Build(TreeSpecies species, int x, int baseY, int z, TreeCell[] cells, int woodCount)
        {
            var minY = baseY;
            var maxY = baseY;
            foreach (var cell in cells)
            {
                if (cell.Y < minY) minY = cell.Y;
                if (cell.Y > maxY) maxY = cell.Y;
            }

            return new TreeShape
            {
                Species = species,
                X = x,
                BaseY = baseY,
                Z = z,
                Cells = cells,
                WoodCount = woodCount,
                MinY = minY,
                MaxY = maxY,
            };
        }
    }

    // A tree is a pure function of its trunk's (x, z), but every chunk in reach (and the far-LOD
    // canopy sweep) needs it, and growing one costs far more than reading it. These are the SOLO
    // shapes: BuildBatch reads them as the neighbor cells' obstacles, on the generation workers
    // and (through the first LOD ring's batch canopy) the LOD builder thread; the safety
    // argument lives in GenerationalCache, the sizing knobs in WorldGenerationConfig.
    private static readonly GenerationalCache<(int X, int Z), TreeShape> ShapeCache =
        new(WorldGenerationConfig.TreeShapeCacheCapacity, WorldGenerationConfig.TreeShapeCacheGenerations);

    // Static delegate, not a lambda at the call site. GetOrAdd's factory takes the key alone, and
    // the caller has the species and baseY in hand by the time it reaches the cache -- but
    // capturing them would allocate a closure on EVERY call, hits included, on the four chunk-gen
    // threads and the LOD builder. Recomputing both from the key costs two cache-backed lookups on
    // a MISS only (FloraBiomeAt and HeightAt are pure, the same reads TryGetTree made), the same reason
    // Chunk.ComputeColumn and WormCarver.BuildCellFor are static fields.
    private static readonly Func<(int X, int Z), TreeShape> BuildShapeFor = static key =>
    {
        // Timed for WorldgenStats' `grow` figures: this is the miss path, shared by the
        // generation workers and the far-LOD canopy sweep on the LOD builder thread
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        TreeSpecies species;
        int baseY;
        if (WorldSeed.Profile == WorldGenProfile.Dynamic)
        {
            // The solo obstacle must be the same weighted (or oasis) species the batch stamps.
            if (!TreeTrunks.TryGet(key.X, key.Z, out var trunk))
                throw new InvalidOperationException($"No Dynamic tree roots at ({key.X}, {key.Z}).");
            species = trunk.Species;
            baseY = trunk.BaseY;
        }
        else
        {
            // Keep the historical Legacy solo recipe, including its oasis/biome mismatch.
            species = TreeGenerator.SpeciesByBiome[(int)TerrainGenerator.FloraBiomeAt(key.X, key.Z)]
                      ?? throw new InvalidOperationException($"No tree species grows at ({key.X}, {key.Z}).");
            baseY = TreeGenerator.HeightAt(key.X, key.Z) + 1;
        }
        var space = SpaceFor(species, new VirtualTreeSpace(GrowthGround));
        var graph = TreeGrower.GrowToMaturity(species, key.X, baseY, key.Z, space);
        var cells = TreeRasterizer.Rasterize(graph, species, space, out var woodCount).ToArray();
        var shape = TreeShape.Build(species, key.X, baseY, key.Z, cells, woodCount);
        _growsOnThread++;
        WorldgenStats.AddGrow(System.Diagnostics.Stopwatch.GetTimestamp() - start);
        return shape;
    };

    // Trees grown on this thread, solo or in a batch. Per-thread on purpose: a test proves a
    // synchronous call grew nothing even while other test classes generate chunks in parallel,
    // which the process-wide cache Misses counters cannot.
    [ThreadStatic] private static long _growsOnThread;

    /// <summary>Trees grown (solo or in a batch) on the calling thread so far; a test seam.</summary>
    internal static long GrowsOnThisThread => _growsOnThread;

    // The ground a tree grows over: the terrain heightmap, raised to the water level in a column
    // ChunkTerrainFill.FillWater floods (the same Bed < level rule), so no limb or leaf is planned into a
    // cell the stamp would then find full of water -- a drowned parent would leave the rest of
    // the limb floating above the surface. A static delegate field, built once, so a miss
    // allocates no delegate. Pure: reads only the deterministic column data.
    private static readonly Func<int, int, int> GrowthGround = static (x, z) =>
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var li = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        var height = column.Heights[li];
        var level = column.WaterLevel[li];
        return WorldGenerationConfig.WaterEnabled && column.Bed[li] < level ? Math.Max(height, level) : height;
    };

    // A species that overgrows water (a wading mangrove) grows over the water's floor, so its roots reach down through
    // the water to the ground under it; every other species over GrowthGround's water-raised ground
    private static VirtualTreeSpace SpaceFor(TreeSpecies species, VirtualTreeSpace space) =>
        species.OvergrowsWater ? space.WithGround(FloorGround) : space;

    // The terrain heightmap alone: the water's floor in a flooded column
    private static readonly Func<int, int, int> FloorGround = static (x, z) =>
        ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift)
            .Heights[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];

    /// <summary>Lifetime shape-cache misses, for the profiler's console line.</summary>
    internal static long ShapeCacheMisses => ShapeCache.Misses;

    /// <summary>The grown tree rooted at (x, z); only meaningful where <see cref="TreeGenerator.TryGetTree"/> is true.</summary>
    internal static TreeShape ShapeOf(int x, int z) => ShapeCache.GetOrAdd((x, z), BuildShapeFor);

    // Every tree of a 64x64 cell grown together (TreeBatch). Shared by Stamp on the generation
    // workers and the first LOD ring's canopy on the LOD builder; sizing knobs in
    // WorldGenerationConfig, the safety argument in GenerationalCache.
    private static readonly GenerationalCache<(int X, int Z), TreeBatch> BatchCache =
        new(WorldGenerationConfig.TreeBatchCacheCapacity, WorldGenerationConfig.TreeBatchCacheGenerations);

    // Static delegate, not a lambda at the call site: a closure would allocate on every call,
    // hits included, on the generation workers and the LOD builder (see BuildShapeFor).
    private static readonly Func<(int X, int Z), TreeBatch> BuildBatchFor = static key => BuildBatch(key.X, key.Z);

    /// <summary>The batch of every tree rooted in the cell (cellX, cellZ) (see <see cref="TreeGenerator.CellOf"/>).</summary>
    internal static TreeBatch BatchOf(int cellX, int cellZ) => BatchCache.GetOrAdd((cellX, cellZ), BuildBatchFor, BuildNeighborsFor);

    // What a worker does while another builds the batch it needs: builds the cells around it, which a ring filling outward
    // needs next. No build reads another batch, so holding one while waiting for another cannot close a cycle.
    private static readonly Func<(int X, int Z), int, bool> BuildNeighborsFor = static (key, step) =>
    {
        ReadOnlySpan<(int X, int Z)> around = [(1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1)];
        if (step >= around.Length) return false;
        BatchCache.GetOrAdd((key.X + around[step].X, key.Z + around[step].Z), BuildBatchFor);
        return true;
    };

    /// <summary>Lifetime batch-cache misses, for the profiler's console line.</summary>
    internal static long BatchCacheMisses => BatchCache.Misses;

    /// <summary>Lifetime batch-cache generation rotations, for the profiler's console line.</summary>
    internal static long BatchCacheRotations => BatchCache.Rotations;

    /// <summary>Batch misses served by waiting for another worker's build of the same cell
    /// (<see cref="SharedCacheBuilds"/>), for the profiler's console line.</summary>
    internal static long BatchSharedMisses => BatchCache.SharedMisses;

    /// <summary>
    /// The batch-grown tree rooted at (x, z): the shape the chunks stamp. Only meaningful where
    /// <see cref="TreeGenerator.TryGetTree"/> is true; for tests and probes.
    /// </summary>
    internal static TreeShape BatchShapeOf(int x, int z)
    {
        foreach (var tree in BatchOf(TreeGenerator.CellOf(x), TreeGenerator.CellOf(z)).Trees)
            if (tree.X == x && tree.Z == z)
                return tree;
        throw new InvalidOperationException($"No batch tree is rooted at ({x}, {z}).");
    }

    private readonly record struct BatchTrunk(float Hash, int X, int Z, TreeSpecies Species, int BaseY);

    // (hash, x, z) is the design's placement-hash order: a total order, never scan or dictionary
    // order. TreeGrower.SeedFor makes each tree's RNG independent of that order, so only the
    // obstacles differ between a tree's solo and batch growth.
    private static readonly Comparison<BatchTrunk> TrunkOrder = static (a, b) =>
    {
        var c = a.Hash.CompareTo(b.Hash);
        if (c != 0) return c;
        c = a.X.CompareTo(b.X);
        return c != 0 ? c : a.Z.CompareTo(b.Z);
    };

    // The occupied cells of the batch this thread is building; no batch build runs inside another
    [ThreadStatic] private static HashSet<long>? t_occupied;

    private static TreeBatch BuildBatch(int cellX, int cellZ)
    {
        var size = WorldGenerationConfig.TreeCellBlocks;
        var x0 = cellX << WorldGenerationConfig.TreeCellShift;
        var z0 = cellZ << WorldGenerationConfig.TreeCellShift;

        var trunks = new List<BatchTrunk>();
        for (var cx = x0 >> Chunk.SizeShift; cx < (x0 + size) >> Chunk.SizeShift; cx++)
        for (var cz = z0 >> Chunk.SizeShift; cz < (z0 + size) >> Chunk.SizeShift; cz++)
            foreach (var t in TreeTrunks.In(cx, cz))
                trunks.Add(new BatchTrunk(TreeGenerator.PlacementHash(t.X, t.Z), t.X, t.Z, t.Species, t.BaseY));

        if (trunks.Count == 0)
            return new TreeBatch { Trees = [], MinY = int.MaxValue, MaxY = int.MinValue };
        trunks.Sort(TrunkOrder);

        // The solo build's water-raised ground, so a batch tree sees the same terrain
        var space = VirtualTreeSpace.Over(GrowthGround, t_occupied ??= []);

        // Neighbor obstacles: the SOLO shapes of the neighbor cells' trunks, never their
        // batches (that would recurse and make the result depend on which cell was asked
        // first). The ring is 2R wide because both trees reach R from their trunks, and the
        // TreeGenerator's static constructor guarantees it stays inside the 8 adjacent cells. A pair farther
        // apart than the sum of their reaches can never share a cell (both stay inside their
        // reach boxes), so it is skipped, as is every trunk of a ring chunk column past the 2R.
        // Occupation is a set, so its order is irrelevant, but the scan order is fixed anyway.
        var ring = 2 * TreeGenerator.ReachHorizontal;
        for (var cx = (x0 - ring) >> Chunk.SizeShift; cx <= (x0 + size + ring - 1) >> Chunk.SizeShift; cx++)
        for (var cz = (z0 - ring) >> Chunk.SizeShift; cz <= (z0 + size + ring - 1) >> Chunk.SizeShift; cz++)
        {
            if (TreeGenerator.CellOf(cx << Chunk.SizeShift) == cellX && TreeGenerator.CellOf(cz << Chunk.SizeShift) == cellZ)
                continue;
            foreach (var neighbor in TreeTrunks.In(cx, cz))
                if (MeetsAny(neighbor, trunks))
                    space.OccupyAll(ShapeOf(neighbor.X, neighbor.Z).Cells);
        }

        var shapes = new TreeShape[trunks.Count];
        var minY = int.MaxValue;
        var maxY = int.MinValue;
        for (var i = 0; i < trunks.Count; i++)
        {
            var t = trunks[i];
            // One AddGrow per tree, so `grows` and `grow ms/tree` keep their meaning
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            var own = SpaceFor(t.Species, space);
            var graph = TreeGrower.GrowToMaturity(t.Species, t.X, t.BaseY, t.Z, own);
            var cells = TreeRasterizer.Rasterize(graph, t.Species, own, out var woodCount).ToArray();
            space.OccupyAll(cells);
            var shape = TreeShape.Build(t.Species, t.X, t.BaseY, t.Z, cells, woodCount);
            _growsOnThread++;
            WorldgenStats.AddGrow(System.Diagnostics.Stopwatch.GetTimestamp() - start);

            shapes[i] = shape;
            minY = Math.Min(minY, shape.MinY);
            maxY = Math.Max(maxY, shape.MaxY);
        }

        return new TreeBatch { Trees = shapes, MinY = minY, MaxY = maxY };
    }

    // Whether the trunk's tree stands close enough to one of the batch's to share a cell with it
    private static bool MeetsAny(in TreeTrunks.Trunk neighbor, List<BatchTrunk> trunks)
    {
        var reach = TreeRasterizer.ReachOf(neighbor.Species).Horizontal;
        foreach (var own in trunks)
        {
            var distance = Math.Max(Math.Abs(own.X - neighbor.X), Math.Abs(own.Z - neighbor.Z));
            if (distance <= reach + TreeRasterizer.ReachOf(own.Species).Horizontal) return true;
        }
        return false;
    }

    /// <summary>Drops the cached trunks, solo shapes and cell batches; called by <see cref="TreeGenerator.ResetCaches"/> only.</summary>
    internal static void ResetCaches()
    {
        TreeTrunks.ResetCache();
        ShapeCache.Clear();
        BatchCache.Clear();
    }
}
