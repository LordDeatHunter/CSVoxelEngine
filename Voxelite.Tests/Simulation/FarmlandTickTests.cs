using System;
using System.Numerics;
using VoxelEngine.Farming;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.RandomTicks;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>The farming random ticks (<see cref="FarmlandTick"/>, <see cref="Ripen"/>, <see
/// cref="FarmlandMoisture"/>).</summary>
public sealed class FarmlandTickTests
{
    public FarmlandTickTests() => TestContent.EnsureLoaded();

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;

    private static ushort Farmland => Id("farmland");
    private static ushort Water => Id("water");
    private static ushort Wheat => Id("wheat_crop");
    private static byte Ripe => BlockType.ById[Wheat]!.Harvest!.Ripe;

    // The farmland cell every case ticks, well inside the chunk
    private const int FX = 8, FY = 4, FZ = 8;

    /// <summary>One loaded chunk of air with a random tick over it.</summary>
    private sealed class Field
    {
        public readonly ChunkManager Chunks = new(null!);
        public readonly RandomTickManager Ticks;

        public Field()
        {
            var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
            Chunks.Chunks[Vector3.Zero] = chunk;
            Ticks = new RandomTickManager(new DropManager(), new FluidManager(), new LeafDecayManager(),
                new FallingBlockManager(), new Random(3));
        }

        public void Set(int x, int y, int z, ushort id, byte state = 0) =>
            Chunks.Chunks[Vector3.Zero].SetBlockRaw(x, y, z, id, state);

        public (ushort Id, byte State) At(int x, int y, int z)
        {
            Assert.True(Chunks.TryGetCell(x, y, z, out var id, out var state));
            return (id, state);
        }

        public void Tick(int x, int y, int z) => Ticks.ForceTick(Chunks, x, y, z);
    }

    [Theory]
    [InlineData(FarmingConfig.FarmlandWaterReach, 0, true)]
    [InlineData(-FarmingConfig.FarmlandWaterReach, 1, true)]
    [InlineData(FarmingConfig.FarmlandWaterReach + 1, 0, false)]
    [InlineData(1, 2, false)]
    [InlineData(1, -1, false)]
    public void FarmlandIsWetOnlyWithWaterWithinReachAtItsLevelOrOneAbove(int dx, int dy, bool wet)
    {
        var field = new Field();
        field.Set(FX, FY, FZ, Farmland);
        field.Set(FX + dx, FY + dy, FZ + dx, Water);
        Assert.Equal(wet, FarmlandMoisture.IsWet(field.Chunks, FX, FY, FZ, Water));
    }

    [Fact]
    public void WetFarmlandGrowsItsCropAStagePerTickUpToRipeAndNoFurther()
    {
        var field = new Field();
        field.Set(FX, FY, FZ, Farmland, FarmlandMoisture.Wet);
        field.Set(FX + 2, FY, FZ, Water);
        field.Set(FX, FY + 1, FZ, Wheat, 0);

        for (var stage = 1; stage <= Ripe; stage++)
        {
            field.Tick(FX, FY, FZ);
            Assert.Equal((Wheat, (byte)stage), field.At(FX, FY + 1, FZ));
        }
        field.Tick(FX, FY, FZ);
        Assert.Equal((Wheat, Ripe), field.At(FX, FY + 1, FZ));
        Assert.Equal((Farmland, FarmlandMoisture.Wet), field.At(FX, FY, FZ));
    }
}
