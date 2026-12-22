using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>
/// The Dynamic world's dense ground cover: the meadow grass share follows its field and the climate, flower
/// clumps grow one kind per region with whole sunflowers, and cliff vines hang only where a wall holds them.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GroundCoverTests : IDisposable
{
    // An open forest/steppe meadow and a steep forest river valley of the default seed (Dynamic)
    private static readonly (int X, int Z) Meadow = (-36, 18);
    private static readonly (int X, int Z) Valley = (316, -220);

    public GroundCoverTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    [Fact]
    public void MeadowGrassThickensWithItsFieldAndTheWetness()
    {
        Assert.True(MeadowGrass.ShareAt(1f, 1f) > MeadowGrass.ShareAt(-1f, 1f));
        Assert.True(MeadowGrass.ShareAt(0f, 1f) > MeadowGrass.ShareAt(0f, 0f));
        for (var f = -1f; f < 1f; f += 0.05f)
            Assert.True(MeadowGrass.ShareAt(f + 0.05f, 0.5f) >= MeadowGrass.ShareAt(f, 0.5f));
        // Out-of-range wetness clamps, and no share leaves [0, 1]
        Assert.Equal(MeadowGrass.ShareAt(0.2f, 1f), MeadowGrass.ShareAt(0.2f, 3f));
        Assert.InRange(MeadowGrass.ShareAt(1f, 1f), 0f, 1f);
        Assert.InRange(MeadowGrass.ShareAt(-1f, 0f), 0f, 1f);
    }

    [Fact]
    public void FlowerClumpsGrowOnlyAboveTheirThresholdAndThickenInward()
    {
        Assert.Equal(0f, MeadowFlowers.ClumpShare(GroundCoverConfig.FlowerClumpThreshold));
        Assert.Equal(0f, MeadowFlowers.ClumpShare(-1f));
        var previous = 0f;
        for (var f = GroundCoverConfig.FlowerClumpThreshold + 0.01f; f <= 1f; f += 0.01f)
        {
            var share = MeadowFlowers.ClumpShare(f);
            Assert.True(share > 0f && share >= previous);
            previous = share;
        }
    }

    [Fact]
    public void TheKindFieldReachesEveryKindInOrder()
    {
        const int count = 5;
        var seen = new HashSet<int>();
        var last = 0;
        for (var f = -1.5f; f <= 1.5f; f += 0.01f)
        {
            var k = MeadowFlowers.KindIndex(f, count);
            Assert.InRange(k, 0, count - 1);
            Assert.True(k >= last, "the kind bands follow the field in order");
            last = k;
            seen.Add(k);
        }
        Assert.Equal(count, seen.Count);
    }

    [Fact]
    public void EveryMeadowFlowerIsItsRegionsKindAndEverySunflowerIsWhole()
    {
        var grass = ContentRegistry.RequireBlock("grass").Id;
        var sunflower = ContentRegistry.RequireBlock("sunflower").Id;
        var top = ContentRegistry.RequireBlock("sunflower_top").Id;
        var kinds = new HashSet<ushort>();
        foreach (var (name, _) in GroundCoverConfig.MeadowFlowerKinds) kinds.Add(ContentRegistry.RequireBlock(name).Id);

        var flowers = 0;
        foreach (var chunk in SurfaceChunks(Meadow, 4))
        {
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 1; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var id = chunk.GetLocalBlock(x, y, z);
                var wx = (int)chunk.Position.X * Chunk.Size + x;
                var wz = (int)chunk.Position.Z * Chunk.Size + z;
                if (id == top)
                {
                    Assert.Equal(sunflower, chunk.GetLocalBlock(x, y - 1, z));
                    continue;
                }
                if (!kinds.Contains(id)) continue;
                flowers++;
                Assert.Equal(grass, chunk.GetLocalBlock(x, y - 1, z));
                Assert.Equal(MeadowFlowers.KindAt(wx, wz), id);
                if (id == sunflower)
                    Assert.True(y + 1 < Chunk.Size && chunk.GetLocalBlock(x, y + 1, z) == top,
                        $"a sunflower at ({wx}, {wz}) has no head");
            }
        }
        Assert.True(flowers > 0, "no meadow flowers around the sample meadow");
    }

    [Fact]
    public void EveryCliffVineHangsOnAFullFaceAboveItsGround()
    {
        var vine = ContentRegistry.RequireBlock("cliff_vine").Id;
        var found = 0;
        foreach (var chunk in SurfaceChunks(Valley, 2))
        {
            var cx = (int)chunk.Position.X;
            var cz = (int)chunk.Position.Z;
            var heights = ColumnCache.GetHeights(cx, cz);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                if (chunk.GetLocalBlock(x, y, z) != vine) continue;
                found++;
                var wy = (int)chunk.Position.Y * Chunk.Size + y;
                Assert.True(wy > heights[(x << Chunk.SizeShift) | z], "a vine below its column's ground");
                // The wall lies opposite the facing the state byte holds (the face's outward normal)
                var facing = chunk.GetLocalState(x, y, z);
                Assert.InRange(facing, 0, 3);
                var back = -Chunk.CubeFaces[facing].normal;
                var bx = x + (int)back.X;
                var bz = z + (int)back.Z;
                if ((uint)bx >= Chunk.Size || (uint)bz >= Chunk.Size) continue;
                Assert.True(BlockType.HoldsFullFace(chunk.GetLocalBlock(bx, y, bz), chunk.GetLocalState(bx, y, bz)),
                    $"a vine at y {wy} faces {facing} away from no wall");
            }
        }
        Assert.True(found > 0, "no cliff vines on the sample valley's walls");
    }

    /// <summary>Generated chunks over a square of chunk columns round a world column, every y chunk that
    /// holds a part of the column's surface range.</summary>
    private static IEnumerable<Chunk> SurfaceChunks((int X, int Z) center, int radius)
    {
        var ccx = center.X >> Chunk.SizeShift;
        var ccz = center.Z >> Chunk.SizeShift;
        for (var cx = ccx - radius; cx <= ccx + radius; cx++)
        for (var cz = ccz - radius; cz <= ccz + radius; cz++)
        {
            var column = ColumnCache.Get(cx, cz);
            var bottom = MathUtils.FloorDiv(column.MinHeight, Chunk.Size);
            var topChunk = MathUtils.FloorDiv(column.MaxHeight + 2, Chunk.Size);
            for (var cy = bottom; cy <= topChunk; cy++)
                yield return new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: true);
        }
    }
}
