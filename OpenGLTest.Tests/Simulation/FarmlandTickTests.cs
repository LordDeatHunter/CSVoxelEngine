using System;
using System.Numerics;
using VoxelEngine.Farming;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.RandomTicks;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// The farming random ticks (<see cref="FarmlandTick"/>, <see cref="Ripen"/>, <see cref="FarmlandMoisture"/>): farmland is
/// wet exactly while water stands within its reach on its own level or one above; wet farmland grows the crop on it one
/// stage per tick up to ripe and never past it, dry farmland grows nothing; dry bare farmland turns back into dirt (after
/// one tick's grace when it was wet), covered farmland always does, and farmland under a crop never reverts; a picked
/// cotton plant grows back to its ripe stage and a ripe one stays.
/// </summary>
public sealed class FarmlandTickTests
{
    public FarmlandTickTests() => TestContent.EnsureLoaded();

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;

    private static ushort Farmland => Id("farmland");
    private static ushort Dirt => Id("dirt");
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

    [Fact]
    public void DryFarmlandGrowsNothingAndKeepsItsCrop()
    {
        var field = new Field();
        // Marked wet, but no water anywhere: the tick dries it and the crop waits
        field.Set(FX, FY, FZ, Farmland, FarmlandMoisture.Wet);
        field.Set(FX, FY + 1, FZ, Wheat, 1);
        for (var i = 0; i < 4; i++) field.Tick(FX, FY, FZ);
        Assert.Equal((Farmland, FarmlandMoisture.Dry), field.At(FX, FY, FZ));
        Assert.Equal((Wheat, (byte)1), field.At(FX, FY + 1, FZ));
    }

    [Fact]
    public void DryBareFarmlandRevertsToDirtAfterOneTickOfGraceWhenItWasWet()
    {
        var field = new Field();
        field.Set(FX, FY, FZ, Farmland, FarmlandMoisture.Wet);
        field.Tick(FX, FY, FZ);
        Assert.Equal((Farmland, FarmlandMoisture.Dry), field.At(FX, FY, FZ));
        field.Tick(FX, FY, FZ);
        Assert.Equal(Dirt, field.At(FX, FY, FZ).Id);
    }

    [Fact]
    public void WetBareFarmlandStays()
    {
        var field = new Field();
        field.Set(FX, FY, FZ, Farmland, FarmlandMoisture.Dry);
        field.Set(FX - 3, FY, FZ, Water);
        field.Tick(FX, FY, FZ);
        field.Tick(FX, FY, FZ);
        Assert.Equal((Farmland, FarmlandMoisture.Wet), field.At(FX, FY, FZ));
    }

    [Fact]
    public void CoveredFarmlandRevertsToDirtEvenWhenWet()
    {
        var field = new Field();
        field.Set(FX, FY, FZ, Farmland, FarmlandMoisture.Wet);
        field.Set(FX + 1, FY, FZ, Water);
        field.Set(FX, FY + 1, FZ, Id("stone"));
        field.Tick(FX, FY, FZ);
        Assert.Equal(Dirt, field.At(FX, FY, FZ).Id);
    }

    [Fact]
    public void APickedCottonPlantGrowsBackAndARipeOneStays()
    {
        var cotton = ContentRegistry.RequireBlock("cotton_plant");
        var harvest = cotton.Harvest!;
        var field = new Field();
        field.Set(FX, FY, FZ, Id("grass"));
        field.Set(FX, FY + 1, FZ, cotton.Id, harvest.Reset);
        field.Tick(FX, FY + 1, FZ);
        Assert.Equal((cotton.Id, harvest.Ripe), field.At(FX, FY + 1, FZ));
        field.Tick(FX, FY + 1, FZ);
        Assert.Equal((cotton.Id, harvest.Ripe), field.At(FX, FY + 1, FZ));
    }
}
