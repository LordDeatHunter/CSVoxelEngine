using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.RandomTicks;
using VoxelEngine.Simulation.Weathering;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>Rules of the random tick (<see cref="RandomTickManager"/>) and its grass and vine behaviors.</summary>
public sealed class RandomTickTests
{
    public RandomTickTests() => TestContent.EnsureLoaded();

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;

    private static ushort Grass => Id("grass");
    private static ushort Dirt => Id("dirt");

    /// <summary>Two stacked loaded chunks of air (y 0..31) with a random tick seeded for repeatable draws.</summary>
    private sealed class Plot
    {
        public readonly ChunkManager Chunks = new(null!);
        public readonly RandomTickManager Ticks;

        public Plot(int seed = 7) : this(new Random(seed))
        {
        }

        public Plot(Random random)
        {
            for (var cy = 0; cy <= 1; cy++)
            {
                var chunk = new Chunk(null!, new Vector3(0, cy, 0), generateBlockData: false) { IsBlockDataReady = true };
                Chunks.Chunks[new Vector3(0, cy, 0)] = chunk;
            }
            Ticks = new RandomTickManager(new DropManager(), new FluidManager(), new LeafDecayManager(),
                new FallingBlockManager(), random);
        }

        public void Set(int x, int y, int z, ushort id, byte state = 0) =>
            Chunks.Chunks[new Vector3(0, y >> Chunk.SizeShift, 0)].SetBlockRaw(x, y & Chunk.SizeMask, z, id, state);

        public ushort At(int x, int y, int z)
        {
            Assert.True(Chunks.TryGetCell(x, y, z, out var id, out _));
            return id;
        }

        public void Tick(int x, int y, int z) => Ticks.ForceTick(Chunks, x, y, z);
    }

    // The grass cell every spread case ticks, well inside the lower chunk
    private const int GX = 8, GY = 8, GZ = 8;

    // Every offset of the 3x3x3 cube around a cell but the cell itself
    private static (int X, int Y, int Z)[] Cube =>
        (from dx in Enumerable.Range(-1, 3)
         from dy in Enumerable.Range(-1, 3)
         from dz in Enumerable.Range(-1, 3)
         where (dx, dy, dz) != (0, 0, 0)
         select (dx, dy, dz)).ToArray();

    private static int NonZero((int X, int Y, int Z) o) => (o.X != 0 ? 1 : 0) + (o.Y != 0 ? 1 : 0) + (o.Z != 0 ? 1 : 0);

    public static TheoryData<int, int, int> FaceAndEdgeNeighbors()
    {
        var data = new TheoryData<int, int, int>();
        // Straight above the grass a dirt cell covers it (the grass dies instead) and straight below the grass
        // covers the dirt: both have their own cases
        foreach (var o in Cube.Where(o => NonZero(o) <= 2 && (o.X != 0 || o.Z != 0)))
            data.Add(o.X, o.Y, o.Z);
        return data;
    }

    [Theory]
    [MemberData(nameof(FaceAndEdgeNeighbors))]
    public void GrassGreensExposedDirtAcrossAFaceOrAnEdge(int dx, int dy, int dz)
    {
        var plot = new Plot();
        plot.Set(GX, GY, GZ, Grass);
        plot.Set(GX + dx, GY + dy, GZ + dz, Dirt);

        plot.Tick(GX, GY, GZ);

        Assert.Equal(Grass, plot.At(GX + dx, GY + dy, GZ + dz));
        Assert.Equal(Grass, plot.At(GX, GY, GZ));
    }

    [Fact]
    public void TheClockTicksRandomCellsOfTheLoadedChunks()
    {
        // A lawn with one bare cell: only the random draws of the manager's own clock can green it
        var plot = new Plot(seed: 11);
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            plot.Set(x, GY, z, Grass);
        plot.Set(GX, GY, GZ, Dirt);

        for (var frame = 0; frame < 4000 && plot.At(GX, GY, GZ) == Dirt; frame++)
            plot.Ticks.Update(SimulationConfig.RandomTickSeconds, plot.Chunks, [Vector3.Zero], WeatheringInputs.Calm);

        Assert.Equal(Grass, plot.At(GX, GY, GZ));
    }

    [Fact]
    public void AScrapedSaltFlatGrowsItsCrustBackAndNeverClosesOver()
    {
        var plot = new Plot();
        var (pan, crust, stone) = (Id("salt_flat"), Id("lithium_crust"), Id("stone"));
        for (var x = 1; x <= 10; x++)
        for (var z = 1; z <= 10; z++)
            plot.Set(x, 8, z, pan);
        // One column lies under a block
        plot.Set(5, 9, 5, stone);

        for (var round = 0; round < 4000; round++)
        for (var x = 1; x <= 10; x++)
        for (var z = 1; z <= 10; z++)
            plot.Tick(x, 8, z);

        var crusts = Enumerable.Range(1, 10).Sum(x => Enumerable.Range(1, 10).Count(z => plot.At(x, 9, z) == crust));
        Assert.InRange(crusts, 5, 50);
        Assert.Equal(stone, plot.At(5, 9, 5));
        Assert.Equal(pan, plot.At(1, 8, 1));
    }
}
