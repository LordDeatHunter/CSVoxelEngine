using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Trees;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>
/// The jungle's leaf-covered shafts: a pure per-cell rule that the chunk stamp follows exactly across seams, a mouth
/// capped by persistent leaves with vines hanging only from the cap, a hole open down from the mouth, no trunk in a
/// mouth, and nothing at all outside Dynamic.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class JungleShaftTests(ITestOutputHelper output)
{
    private const int Cell = WorldGenerationConfig.JungleShaftCellBlocks;

    /// <summary>The first few shafts of seed 1337's Dynamic world near its jungle at (4004, 811).</summary>
    private static List<(int X, int Z, int Top, int Bottom)> Sites(int wanted)
    {
        var sites = new List<(int, int, int, int)>();
        for (var ring = 0; ring <= 24 && sites.Count < wanted; ring++)
        for (var cx = 4004 / Cell - ring; cx <= 4004 / Cell + ring; cx++)
        for (var cz = 811 / Cell - ring; cz <= 811 / Cell + ring; cz++)
        {
            if (Math.Max(Math.Abs(cx - 4004 / Cell), Math.Abs(cz - 811 / Cell)) != ring || sites.Count >= wanted) continue;
            if (JungleShafts.TryGetSite(cx, cz, out var x, out var z, out var top, out var bottom))
                sites.Add((x, z, top, bottom));
        }
        return sites;
    }

    private static void InDynamic(Action body)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try
        {
            body();
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private static int TopAt(int x, int z) =>
        ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift).Heights[VoxelCoords.ColumnIndex(x & Chunk.SizeMask, z & Chunk.SizeMask)];

    [Fact]
    public void TheStampWritesExactlyWhatThePointRuleSaysAcrossEverySeam() => InDynamic(() =>
    {
        var site = Sites(1)[0];
        var cover = ContentRegistry.RequireBlock("mahogany_leaves").Id;
        var vine = ContentRegistry.RequireBlock("jungle_vine").Id;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var kinds = new HashSet<JungleShafts.Kind>();

        // Every chunk the shaft can touch, its seams included
        for (var cx = (site.X - 12) >> Chunk.SizeShift; cx <= (site.X + 12) >> Chunk.SizeShift; cx++)
        for (var cz = (site.Z - 12) >> Chunk.SizeShift; cz <= (site.Z + 12) >> Chunk.SizeShift; cz++)
        for (var cy = (site.Bottom - 4) >> Chunk.SizeShift; cy <= (site.Top + 8) >> Chunk.SizeShift; cy++)
        {
            var column = ColumnCache.Get(cx, cz);
            int x0 = cx * Chunk.Size, y0 = cy * Chunk.Size, z0 = cz * Chunk.Size;
            var blocks = new ushort[Chunk.BlockCount];
            Array.Fill(blocks, stone);
            byte[]? state = null;
            JungleShafts.Stamp(blocks, ref state, column, x0, y0, z0);

            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            for (var y = 0; y < Chunk.Size; y++)
            {
                var kind = JungleShafts.CellAt(x0 + x, y0 + y, z0 + z, column.Heights[VoxelCoords.ColumnIndex(x, z)]);
                kinds.Add(kind);
                var idx = Chunk.Idx(x, y, z);
                var expected = kind switch
                {
                    JungleShafts.Kind.None => stone,
                    JungleShafts.Kind.Cover => cover,
                    JungleShafts.Kind.Vine => vine,
                    _ => BlockType.Air,
                };
                Assert.Equal(expected, blocks[idx]);
                if (kind == JungleShafts.Kind.Cover)
                    Assert.True(LeafState.IsPersistent(state![idx]), "a cap leaf would decay");
            }
        }
        Assert.Contains(JungleShafts.Kind.Cover, kinds);
        Assert.Contains(JungleShafts.Kind.Vine, kinds);
        Assert.Contains(JungleShafts.Kind.Air, kinds);
    });

    [Fact]
    public void AGeneratedShaftIsCappedOpenBelowHungOnlyFromItsCapAndHoldsNoTrunk() => InDynamic(() =>
    {
        var cover = ContentRegistry.RequireBlock("mahogany_leaves").Id;
        var vine = ContentRegistry.RequireBlock("jungle_vine").Id;
        foreach (var site in Sites(3))
        {
            output.WriteLine($"shaft at ({site.X}, {site.Top}, {site.Z}) down to {site.Bottom}");
            var chunks = new Dictionary<(int, int, int), ushort[]>();
            ushort Read(int x, int y, int z)
            {
                var key = (x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
                if (!chunks.TryGetValue(key, out var blocks))
                {
                    var chunk = new Chunk(null!, new Vector3(key.Item1, key.Item2, key.Item3), generateBlockData: false);
                    ChunkTerrainFill.GenerateBlockData(chunk);
                    chunks[key] = blocks = chunk.Storage.ToDense();
                }
                return blocks[Chunk.Idx(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask)];
            }

            // Under the mouth's center the hole is open (air or a hanging vine) all the way past the shallowest foot
            var top = TopAt(site.X, site.Z);
            for (var y = top - 1; y > top - WorldGenerationConfig.JungleShaftMinDepth + 2; y--)
            {
                var id = Read(site.X, y, site.Z);
                Assert.True(id == BlockType.Air || id == vine, $"the shaft at ({site.X}, {site.Z}) is closed at y {y} by {id}");
            }

            for (var x = site.X - 6; x <= site.X + 6; x++)
            for (var z = site.Z - 6; z <= site.Z + 6; z++)
            {
                var columnTop = TopAt(x, z);
                if (JungleShafts.CellAt(x, columnTop, z, columnTop) == JungleShafts.Kind.None) continue;
                // The mouth's own cells are cap or open, never the ground they replaced, and no trunk roots there
                var mouth = Read(x, columnTop, z);
                Assert.True(mouth == cover || mouth == BlockType.Air || BlockType.IsTreeWood(mouth),
                    $"the mouth at ({x}, {columnTop}, {z}) holds {mouth}");
                Assert.False(TreeGenerator.TryGetTree(x, z, out _, out _), $"a trunk roots in the mouth at ({x}, {z})");

                // A vine hangs from the cap or another vine
                for (var y = columnTop - 1; y > columnTop - WorldGenerationConfig.JungleShaftVineMaxLength - 1; y--)
                {
                    if (Read(x, y, z) != vine) continue;
                    var above = Read(x, y + 1, z);
                    Assert.True(above == cover || above == vine, $"a vine at ({x}, {y}, {z}) hangs from {above}");
                }
            }
        }
    });

    [Fact]
    public void ALegacyWorldHasNoShafts()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        for (var cx = 4004 / Cell - 4; cx <= 4004 / Cell + 4; cx++)
        for (var cz = 811 / Cell - 4; cz <= 811 / Cell + 4; cz++)
            Assert.False(JungleShafts.TryGetSite(cx, cz, out _, out _, out _, out _));
        Assert.Equal(JungleShafts.Kind.None, JungleShafts.CellAt(4004, 30, 811, 32));
    }
}
