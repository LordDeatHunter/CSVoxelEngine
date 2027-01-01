using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>The jungle's leaf-covered shafts.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class JungleShaftTests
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
}
