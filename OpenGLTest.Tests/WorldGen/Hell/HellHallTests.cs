using System;
using VoxelEngine.WorldGen.Hell;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Hell;

/// <summary>
/// Hell's halls (<see cref="HellHalls"/>): the bias is zero outside a hall and only ever lowers the cavern threshold, so a
/// hall only opens cells; a hall's core is far more open than the caverns around it; the slab stays sealed under a hall;
/// and the stamp equals the point query across chunk seams inside a hall core.
/// </summary>
[Collection("Worldgen seed")]
public sealed class HellHallTests
{
    private const int Layer = 1;

    public HellHallTests() => TestContent.EnsureLoaded();

    private static int LayerTop(int layer) => WorldGenerationConfig.HellTopY - layer * WorldGenerationConfig.HellLayerPeriodBlocks;

    /// <summary>A chunk column whose whole 3x3 ring of chunk columns lies in a hall core of <see cref="Layer"/>.</summary>
    private static (int Cx, int Cz) CoreColumn()
    {
        for (var cx = -300; cx <= 300; cx += 2)
        for (var cz = -300; cz <= 300; cz += 2)
        {
            var core = true;
            for (var x = (cx - 1) * Chunk.Size; x <= (cx + 2) * Chunk.Size && core; x += Chunk.Size / 2)
            for (var z = (cz - 1) * Chunk.Size; z <= (cz + 2) * Chunk.Size && core; z += Chunk.Size / 2)
                core = HellHalls.InCore(x, Layer, z);
            if (core) return (cx, cz);
        }

        throw new InvalidOperationException($"no hall core found in layer {Layer}");
    }

    [Fact]
    public void TheBiasIsZeroOutsideAHallAndNeverFallsAsTheHallValueRises()
    {
        Assert.Equal(0f, HellHalls.BiasOf(-1f));
        Assert.Equal(0f, HellHalls.BiasOf(WorldGenerationConfig.HellHallStartValue));
        var previous = 0f;
        for (var v = -1f; v <= 1f; v += 0.01f)
        {
            var bias = HellHalls.BiasOf(v);
            Assert.True(bias >= previous && bias >= 0f && bias <= WorldGenerationConfig.HellHallMaxBias);
            previous = bias;
        }

        Assert.Equal(WorldGenerationConfig.HellHallMaxBias, HellHalls.BiasOf(WorldGenerationConfig.HellHallCoreValue));
    }

    [Fact]
    public void AHallCoreIsFarMoreOpenThanTheCavernsOutsideHalls()
    {
        var top = LayerTop(Layer);
        int coreOpen = 0, coreTotal = 0, plainOpen = 0, plainTotal = 0;
        for (var x = -2048; x < 2048; x += 16)
        for (var z = -2048; z < 2048; z += 16)
        {
            var value = HellHalls.ValueAt(x, Layer, z);
            var core = value >= WorldGenerationConfig.HellHallCoreValue;
            if (!core && value > WorldGenerationConfig.HellHallStartValue) continue;
            for (var y = top; y > top - HellGenerator.PocketHeight; y -= 3)
            {
                var open = HellGenerator.IsOpen(x, y, z);
                if (core) { coreTotal++; coreOpen += open ? 1 : 0; }
                else { plainTotal++; plainOpen += open ? 1 : 0; }
            }
        }

        Assert.True(coreTotal > 0 && plainTotal > 0, "the sample found no hall core or no plain cavern");
        var coreShare = (double)coreOpen / coreTotal;
        var plainShare = (double)plainOpen / plainTotal;
        Assert.True(coreShare > plainShare * 1.5, $"hall core open share {coreShare:F3} vs {plainShare:F3} outside halls");
    }

    [Fact]
    public void TheSlabStaysSealedUnderAHall()
    {
        var (cx, cz) = CoreColumn();
        var slabTop = LayerTop(Layer) - HellGenerator.PocketHeight;
        for (var y = slabTop; y > slabTop - WorldGenerationConfig.HellSlabThicknessBlocks; y--)
        for (var x = cx * Chunk.Size; x < (cx + 1) * Chunk.Size; x++)
        for (var z = cz * Chunk.Size; z < (cz + 1) * Chunk.Size; z++)
            Assert.False(HellGenerator.IsOpen(x, y, z));
    }

    [Fact]
    public void TheStampEqualsThePointQueryAcrossChunkSeamsInAHallCore()
    {
        var (cx, cz) = CoreColumn();
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        var top = LayerTop(Layer);
        int[] floors =
        [
            (top - 8) >> Chunk.SizeShift << Chunk.SizeShift,
            (top - HellGenerator.PocketHeight / 2) >> Chunk.SizeShift << Chunk.SizeShift,
            // The chunk across the slab, so the mask spans two layers
            (top - HellGenerator.PocketHeight - 4) >> Chunk.SizeShift << Chunk.SizeShift,
        ];
        var sawAir = false;
        foreach (var y0 in floors)
        for (var x0 = (cx - 1) * Chunk.Size; x0 <= (cx + 1) * Chunk.Size; x0 += Chunk.Size)
        for (var z0 = (cz - 1) * Chunk.Size; z0 <= (cz + 1) * Chunk.Size; z0 += Chunk.Size)
        {
            HellGenerator.Stamp(blocks, x0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var got = blocks[Chunk.Idx(x, y, z)];
                Assert.Equal(HellGenerator.BlockAt(x0 + x, y0 + y, z0 + z), got);
                sawAir |= got == BlockType.Air;
            }
        }

        Assert.True(sawAir, "a hall core chunk holds no air");
    }
}
