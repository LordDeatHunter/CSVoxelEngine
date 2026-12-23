using System;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

// Shares a collection with TreeWorldgenTests so its shape-cache reset never lands between
// TrunkShapeIsCachedAcrossChunks' two adjacent ShapeOf calls - that assertion compares the shapes
// by reference. See WorldgenShapeCacheCollection.
[Collection("Worldgen shape cache")]
public sealed class WorldgenTests
{
    public WorldgenTests() => TestContent.EnsureLoaded();

    private static int SurfaceChunkY()
    {
        var heights = ColumnCache.GetHeights(0, 0);
        var max = 0;
        foreach (var h in heights)
            if (h > max) max = h;
        return max >> Chunk.SizeShift;
    }

    [Fact]
    public void SameChunkGeneratesIdenticalBlocks()
    {
        var pos = new Vector3(0, SurfaceChunkY(), 0);
        var a = new Chunk(null!, pos, generateBlockData: true);
        var b = new Chunk(null!, pos, generateBlockData: true);

        Assert.Equal(a.SurfaceMinY, b.SurfaceMinY);
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
            Assert.Equal(a.GetLocalBlock(x, y, z), b.GetLocalBlock(x, y, z));
    }

    [Fact]
    public void TrunkShapeIsCachedAcrossChunks()
    {
        // Biomes put desert and ocean beside the origin, so walk chunk columns until one is
        // forest (where trees grow) instead of assuming a fixed square is wooded.
        var found = false;
        for (var cx = 0; cx <= 64 && !found; cx++)
        for (var cz = -64; cz <= 64 && !found; cz++)
        {
            if (TerrainGenerator.BiomeAt(cx * Chunk.Size + Chunk.Size / 2, cz * Chunk.Size + Chunk.Size / 2) != Biome.Forest)
                continue;

            for (var x = cx * Chunk.Size; x < cx * Chunk.Size + Chunk.Size && !found; x++)
            for (var z = cz * Chunk.Size; z < cz * Chunk.Size + Chunk.Size && !found; z++)
            {
                if (!TreeGenerator.TryGetTree(x, z, out _, out _))
                    continue;
                // The same instance twice: the second call hit the shape cache (item 25) instead
                // of growing the tree again.
                Assert.Same(TreeBatches.ShapeOf(x, z), TreeBatches.ShapeOf(x, z));
                found = true;
            }
        }

        Assert.True(found);
    }

    [Fact]
    public void BeachColumnsNeverCapWithGrass()
    {
        var sand = ContentRegistry.RequireBlock("sand").Id;
        var gravel = ContentRegistry.RequireBlock("gravel").Id;
        var rock = ContentRegistry.RequireBlock("stone").Id;
        var checkedColumns = 0;

        // Ring outward from the origin to the shore: a pond now sits at its own surface instead of
        // being dug down to the waterline, so the beach band only occurs where the sea meets land.
        for (var r = 0; r <= 32 && checkedColumns < 4; r++)
        for (var cx = -r; cx <= r && checkedColumns < 4; cx++)
        for (var cz = -r; cz <= r && checkedColumns < 4; cz++)
        {
            if (r > 0 && cx != -r && cx != r && cz != -r && cz != r) continue;
            var heights = ColumnCache.GetHeights(cx, cz);
            for (var i = 0; i < heights.Length && checkedColumns < 4; i++)
            {
                var h = heights[i];
                if (!TerrainGenerator.IsBeachHeight(h)) continue;

                var lx = i >> Chunk.SizeShift;
                var lz = i & Chunk.SizeMask;
                // On land the band is a beach only where it rims water: a dry river-valley floodplain
                // or ravine floor at this height keeps its grass
                float wx = cx * Chunk.Size + lx, wz = cz * Chunk.Size + lz;
                if (TerrainGenerator.BiomeAt(wx, wz) != Biome.Ocean && TerrainGenerator.SurfaceWaterWeight(wx, wz) <= 0f)
                    continue;
                var chunk = new Chunk(null!, new Vector3(cx, h >> Chunk.SizeShift, cz),
                    generateBlockData: true);
                var ly = h - (int)chunk.Position.Y * Chunk.Size;
                if (ly < 0 || ly >= Chunk.Size) continue;
                var id = chunk.GetLocalBlock(lx, ly, lz);

                // Carves and water may take the surface, trees never plant this low, and
                // bare ravine rock wins over the beach — anything else solid must be the beach
                if (id != BlockType.Air && !BlockType.IsFluid(id)
                    && !TreeGenerator.IsTreeBlock(id) && id != rock)
                    Assert.True(id == sand || id == gravel,
                        $"beach column ({cx * Chunk.Size + lx},{h},{cz * Chunk.Size + lz}) caps with {id}");
                checkedColumns++;
            }
        }

        Assert.True(checkedColumns > 0);
    }

    /// <summary>
    /// Nothing generated is solid above the heightmap but the blocks that stand on it: tree wood
    /// and leaves, and the fallen logs lying on the floor.
    /// </summary>
    [Fact]
    public void OnlyTreeAndFallenLogBlocksStandAboveTheHeightmap()
    {
        var cy = SurfaceChunkY();
        var pos = new Vector3(0, cy, 0);
        var chunk = new Chunk(null!, pos, generateBlockData: true);
        var heights = ColumnCache.GetHeights(0, 0);

        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var h = heights[(x << Chunk.SizeShift) | z];
            for (var ly = 0; ly < Chunk.Size; ly++)
            {
                if (cy * Chunk.Size + ly <= h) continue;
                var id = chunk.GetLocalBlock(x, ly, z);
                Assert.True(!BlockType.IsSolid(id) || TreeGenerator.IsTreeBlock(id) || FallenLogGenerator.IsFallenLog(id),
                    $"solid block {id}, neither a tree nor a fallen log, above height {h} at ({x},{ly},{z})");
            }
        }
    }

    /// <summary>
    /// First ocean chunk column whose whole 16x16 footprint ends below sea level, so the chunk at
    /// chunk-Y 0 is kept alive by <c>needsWater</c> yet is entirely above its own terrain —
    /// exactly the case C10's carve guard skips (MaxHeight &lt; lowerBoundY == 0). It must be
    /// ocean: a forest basin below the waterline is now dry, so only ocean is guaranteed wet
    /// (see TerrainGenerator.IsWaterColumn).
    /// </summary>
    private static (int cx, int cz) FindSubmergedChunkColumn()
    {
        // Gate on the cheap biome test first: GetColumnData is a full column of noise.
        for (var cx = -160; cx <= 160; cx++)
        for (var cz = -160; cz <= 160; cz++)
        {
            if (TerrainGenerator.BiomeAt(cx * Chunk.Size + 8, cz * Chunk.Size + 8) != Biome.Ocean)
                continue;
            if (ColumnCache.Get(cx, cz).MaxHeight < WorldGenerationConfig.SeaLevel)
                return (cx, cz);
        }

        Assert.Fail("no fully submerged ocean chunk column within 160 chunks");
        return (0, 0);
    }

    [Fact]
    public void CarversWriteNothingBelowTheColumnTop()
    {
        // The premise C10's guard rests on: over a chunk whose columns all end below its
        // floor, both carvers are pure no-ops. The probe starts all-solid so NoiseCaves'
        // `blocks[idx] == BlockType.Air` continue cannot mask a write.
        var (cx, cz) = FindSubmergedChunkColumn();
        var column = ColumnCache.Get(cx, cz);
        var probe = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        Array.Fill(probe, TerrainGenerator.RockBlock);

        NoiseCaves.Carve(probe, column, cx * Chunk.Size, 0, cz * Chunk.Size);
        WormCarver.Carve(probe, column, cx * Chunk.Size, 0, cz * Chunk.Size);

        Assert.DoesNotContain(BlockType.Air, probe);
    }

    [Fact]
    public void CarversDoWriteInsideTheTerrain()
    {
        // Positive control: the same all-solid probe well inside the terrain does come back
        // carved, so CarversWriteNothingBelowTheColumnTop cannot pass vacuously.
        var found = false;
        for (var cx = 0; cx < 24 && !found; cx++)
        for (var cz = 0; cz < 24 && !found; cz++)
        {
            var column = ColumnCache.Get(cx, cz);
            var cy = (column.MinHeight - 48) >> Chunk.SizeShift;
            var probe = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
            Array.Fill(probe, TerrainGenerator.RockBlock);

            NoiseCaves.Carve(probe, column, cx * Chunk.Size, cy * Chunk.Size, cz * Chunk.Size);
            WormCarver.Carve(probe, column, cx * Chunk.Size, cy * Chunk.Size, cz * Chunk.Size);

            found = Array.IndexOf(probe, BlockType.Air) >= 0;
        }

        Assert.True(found);
    }

    [Fact]
    public void SubmergedSeaChunkGeneratesIdenticalBlocks()
    {
        // Same shape as SameChunkGeneratesIdenticalBlocks, but on the chunk C10's guard
        // actually fires on: fully submerged, so the carvers are skipped and only the
        // needsWater body runs.
        var (cx, cz) = FindSubmergedChunkColumn();
        Assert.True(ColumnCache.Get(cx, cz).MaxHeight < WorldGenerationConfig.SeaLevel);

        var pos = new Vector3(cx, 0, cz);
        var a = new Chunk(null!, pos, generateBlockData: true);
        var b = new Chunk(null!, pos, generateBlockData: true);

        Assert.Equal(a.SurfaceMinY, b.SurfaceMinY);
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
            Assert.Equal(a.GetLocalBlock(x, y, z), b.GetLocalBlock(x, y, z));

        // A cold sea's top cell freezes, so the flooded layer may hold its ice instead of water
        var water = ContentRegistry.RequireBlock("water").Id;
        var ice = ContentRegistry.RequireBlock("ice").Id;
        var flooded = false;
        for (var x = 0; x < Chunk.Size && !flooded; x++)
        for (var y = 0; y < Chunk.Size && !flooded; y++)
        for (var z = 0; z < Chunk.Size && !flooded; z++)
            flooded = a.GetLocalBlock(x, y, z) == water || a.GetLocalBlock(x, y, z) == ice;
        Assert.True(flooded, $"submerged chunk ({cx},0,{cz}) holds neither water nor its ice");
    }

    [Fact]
    public void DesertColumnsAreNeverCold()
    {
        // The temperate band: desert lives on the warm ramp and snow on the cold ramp, and the two
        // ramps never overlap, so a desert column sits off the cold ramp entirely and never under
        // snow. Scans the dithered column biomes (what the mesher and LOD actually wear), not just
        // BiomeAt, since the border dither must never push sand back toward the cold side. Every third chunk
        // column each way within 2048 blocks, on a 4-block lattice inside it: the climate bands are hundreds of
        // blocks wide, so that crosses every desert and cold region of the area, and the dither inside the
        // columns it reads, at a ninth of the column generations.
        const int radiusChunks = 2048 / Chunk.Size;
        const int chunkStride = 3;
        const int step = 4;
        var foundDesert = false;
        var foundCold = false;
        for (var cz = -radiusChunks; cz <= radiusChunks; cz += chunkStride)
        for (var cx = -radiusChunks; cx <= radiusChunks; cx += chunkStride)
        for (var lx = 0; lx < Chunk.Size; lx += step)
        for (var lz = 0; lz < Chunk.Size; lz += step)
        {
            var x = cx * Chunk.Size + lx;
            var z = cz * Chunk.Size + lz;
            var biome = ColumnCache.Get(cx, cz).Biomes[(lx << Chunk.SizeShift) | lz];
            foundCold |= biome is Biome.Taiga or Biome.Frozen || SnowGenerator.DepthAt(x, z, 0) > 0;
            if (biome != Biome.Desert) continue;
            foundDesert = true;

            // The messages are formatted only on a failure
            var cold = TerrainGenerator.ColdWeight(x, z);
            if (cold != 0f) Assert.Fail($"desert at ({x},{z}) is on the cold ramp (cold {cold})");
            if (SnowGenerator.DepthAt(x, z, 0) != 0) Assert.Fail($"desert at ({x},{z}) lies under snow");
        }

        Assert.True(foundDesert, "scan area holds no desert");
        Assert.True(foundCold, "scan area holds no taiga/frozen or snow");
    }
}
