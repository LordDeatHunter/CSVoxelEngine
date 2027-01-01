using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Hell;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features.Underground;

/// <summary>Vulcanite veins.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class VulcaniteTests
{
    private const int Volume = Chunk.Size * Chunk.Size * Chunk.Size;

    public VulcaniteTests() => TestContent.EnsureLoaded();

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;

    private static ushort Basalt => VulcaniteGenerator.HostBlock;

    /// <summary>The row of hell layer <paramref name="layer"/> standing right over its lava level.</summary>
    private static int ShoreRow(int layer)
    {
        for (var y = HellLayers.Top(layer); y >= HellLayers.Bottom(layer); y--)
            if (HellGenerator.RowsAboveLava(y) == 1) return y;
        throw new InvalidOperationException($"hell layer {layer} has no row over its lava level");
    }

    /// <summary>The floor of the chunk holding world row <paramref name="y"/>.</summary>
    private static int ChunkFloor(int y) => (y >> Chunk.SizeShift) * Chunk.Size;

    [Fact]
    public void TheStampReplacesOnlyBasaltAndEqualsThePointQuery()
    {
        // A hell chunk by the lava and one in the band's core, each mostly basalt with other blocks mixed in
        ushort[] others = [Id("hellrock"), Id("lava"), Id("stone"), BlockType.Air];
        var blocks = new ushort[Volume];
        var input = new ushort[Volume];
        var oreCells = 0;
        foreach (var y0 in new[] { ChunkFloor(ShoreRow(0)), ChunkFloor(WorldGenerationConfig.BarrierFullTopY - 1) })
        for (var x0 = 0; x0 < 64; x0 += Chunk.Size)
        for (var z0 = -32; z0 < 32; z0 += Chunk.Size)
        {
            for (var i = 0; i < Volume; i++)
                input[i] = i % 5 == 0 ? others[i / 5 % others.Length] : Basalt;
            Array.Copy(input, blocks, Volume);
            VulcaniteGenerator.Stamp(blocks, x0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var i = Chunk.Idx(x, y, z);
                Assert.Equal(VulcaniteGenerator.Over(input[i], x0 + x, y0 + y, z0 + z), blocks[i]);
                if (input[i] != Basalt) Assert.Equal(input[i], blocks[i]);
                if (blocks[i] == VulcaniteGenerator.OreBlock) oreCells++;
            }
        }

        Assert.True(oreCells > 0, "no vulcanite in basalt by the lava or in the band");
    }

    [Fact]
    public void InRealChunksVulcaniteSitsOnlyWhereTheBandOrHellLaidBasalt()
    {
        // A Magma Caverns column of hell's top layer, its chunk by the lava, and a chunk of the band's core
        var magma = Enumerable.Range(0, 4096).Select(i => (Cx: i % 64, Cz: i / 64))
            .First(c => HellBiomes.AtLayer(c.Cx * Chunk.Size, 0, c.Cz * Chunk.Size) == HellBiome.MagmaCaverns
                        && HellBiomes.AtLayer(c.Cx * Chunk.Size + Chunk.Size - 1, 0, c.Cz * Chunk.Size + Chunk.Size - 1) == HellBiome.MagmaCaverns);
        (int Cx, int Cy, int Cz)[] chunks =
        [
            (magma.Cx, ShoreRow(0) >> Chunk.SizeShift, magma.Cz),
            (magma.Cx, (ShoreRow(0) >> Chunk.SizeShift) + 1, magma.Cz),
            (3, (WorldGenerationConfig.BarrierFullTopY - 1) >> Chunk.SizeShift, -2),
            (0, (WorldGenerationConfig.BarrierFullTopY + 10) >> Chunk.SizeShift, 1),
        ];

        var basaltOrOre = 0;
        foreach (var (cx, cy, cz) in chunks)
        {
            var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(chunk);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var block = chunk.GetLocalBlock(x, y, z);
                if (block == Basalt) basaltOrOre++;
                if (block != VulcaniteGenerator.OreBlock) continue;

                basaltOrOre++;
                int wx = cx * Chunk.Size + x, wy = chunk.LowerBoundY + y, wz = cz * Chunk.Size + z;
                Assert.True(VulcaniteGenerator.HasOre(wx, wy, wz), $"ore off the vein field at {wx},{wy},{wz}");
                var laid = HellGenerator.InHell(wy) ? HellGenerator.BlockAt(wx, wy, wz) == Basalt : BarrierGenerator.IsBarrier(wx, wy, wz);
                Assert.True(laid, $"ore where neither the band nor hell laid basalt at {wx},{wy},{wz}");
            }
        }

        Assert.True(basaltOrOre > 0, "the sampled chunks hold no basalt, so the rule was never tested");
    }
}
