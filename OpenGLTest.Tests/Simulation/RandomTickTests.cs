using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.RandomTicks;
using VoxelEngine.Simulation.Weathering;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// Rules of the random tick (<see cref="RandomTickManager"/>) and its grass and vine behaviors: grass greens
/// exposed dirt in its 18-neighborhood (never across a corner diagonal, never dirt whose top a solid block
/// fills, always dirt under a plant, a beam or air) and dies back to dirt when a block covers its own top; a
/// vine grows one cell into the empty cell below its lowest cell only, until its strand reaches the hanging
/// cap; and the manager's own clock reaches the cells of the loaded chunks near a player and no others. Soaking dirt into mud is
/// <see cref="MudTests"/>.
/// </summary>
public sealed class RandomTickTests
{
    public RandomTickTests() => TestContent.EnsureLoaded();

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;

    private static ushort Grass => Id("grass");
    private static ushort Dirt => Id("dirt");
    private static ushort Stone => Id("stone");
    private static ushort Vine => Id("jungle_vine");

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

    public static TheoryData<int, int, int> CornerNeighbors()
    {
        var data = new TheoryData<int, int, int>();
        foreach (var o in Cube.Where(o => NonZero(o) == 3)) data.Add(o.X, o.Y, o.Z);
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

    [Theory]
    [MemberData(nameof(CornerNeighbors))]
    public void GrassNeverReachesDirtAcrossACornerDiagonal(int dx, int dy, int dz)
    {
        var plot = new Plot();
        plot.Set(GX, GY, GZ, Grass);
        plot.Set(GX + dx, GY + dy, GZ + dz, Dirt);

        for (var i = 0; i < 64; i++) plot.Tick(GX, GY, GZ);

        Assert.Equal(Dirt, plot.At(GX + dx, GY + dy, GZ + dz));
    }

    [Fact]
    public void DirtStraightUnderTheGrassIsCoveredByItAndNeverGreens()
    {
        var plot = new Plot();
        plot.Set(GX, GY, GZ, Grass);
        plot.Set(GX, GY - 1, GZ, Dirt);

        for (var i = 0; i < 64; i++) plot.Tick(GX, GY, GZ);

        Assert.Equal(Dirt, plot.At(GX, GY - 1, GZ));
    }

    // Blocks over the dirt (or the grass): a solid one filling the cell's bottom face covers it, anything else
    // (a plant, a solid beam through the middle, a fluid, air) leaves it open
    public static TheoryData<string, bool> Covers => new()
    {
        { "stone", true },
        { "cobblestone_slab", true },
        { "tall_grass", false },
        { "oak_support_beam", false },
        { "water", false },
    };

    [Theory]
    [MemberData(nameof(Covers))]
    public void OnlyACoveringBlockKeepsGrassOffTheDirtUnderIt(string cover, bool covers)
    {
        var plot = new Plot();
        plot.Set(GX, GY, GZ, Grass);
        plot.Set(GX + 1, GY, GZ, Dirt);
        plot.Set(GX + 1, GY + 1, GZ, Id(cover));

        for (var i = 0; i < 64; i++) plot.Tick(GX, GY, GZ);

        Assert.Equal(covers ? Dirt : Grass, plot.At(GX + 1, GY, GZ));
    }

    [Theory]
    [MemberData(nameof(Covers))]
    public void GrassDiesBackToDirtOnlyUnderACoveringBlock(string cover, bool covers)
    {
        var plot = new Plot();
        plot.Set(GX, GY, GZ, Grass);
        plot.Set(GX, GY + 1, GZ, Id(cover));

        plot.Tick(GX, GY, GZ);

        Assert.Equal(covers ? Dirt : Grass, plot.At(GX, GY, GZ));
    }

    /// <summary>Every block that fills its cell kills the grass under it: the plain cubes, leaves, and tree trunks at full
    /// thickness, however their corners are beveled.</summary>
    [Fact]
    public void GrassDiesUnderEveryBlockThatFillsItsCell()
    {
        var survived = new List<string>();
        byte[] whole = [0];
        byte[] logs = [WoodState.Detached, WoodState.LyingX, WoodState.LyingZ,
            WoodState.Encode(WoodState.FullCube, WoodState.ParentRoot, false), WoodState.Encode(WoodState.FullCube, WoodState.ParentRoot, true)];
        foreach (var type in BlockType.Types.Values)
        foreach (var state in BlockType.IsTreeWood(type.Id) ? logs : whole)
        {
            if (!BlockType.HoldsFullFace(type.Id, state) || !BlockType.IsSolidCell(type.Id, state)) continue;
            var plot = new Plot();
            plot.Set(GX, GY, GZ, Grass);
            plot.Set(GX, GY + 1, GZ, type.Id, state);

            plot.Tick(GX, GY, GZ);

            if (plot.At(GX, GY, GZ) != Dirt) survived.Add($"{type.Name} ({state})");
        }
        Assert.Empty(survived);
    }

    [Fact]
    public void ATickGreensOneDirtCellAtATimeAndSpreadsFromTheNewGrass()
    {
        var plot = new Plot();
        plot.Set(GX, GY, GZ, Grass);
        for (var x = GX + 1; x <= GX + 3; x++) plot.Set(x, GY, GZ, Dirt);
        plot.Set(GX - 1, GY, GZ, Dirt);

        plot.Tick(GX, GY, GZ);
        var greened = new[] { GX - 1, GX + 1 }.Count(x => plot.At(x, GY, GZ) == Grass);
        Assert.Equal(1, greened);
        // Two cells away is out of the grass's reach until a nearer cell has greened
        Assert.Equal(Dirt, plot.At(GX + 2, GY, GZ));

        for (var x = GX; x <= GX + 2; x++)
        for (var i = 0; i < 16; i++)
            plot.Tick(x, GY, GZ);
        Assert.Equal(Grass, plot.At(GX + 3, GY, GZ));
    }

    [Fact]
    public void AVineGrowsOneCellIntoTheAirBelowItsLowestCell()
    {
        var plot = new Plot();
        plot.Set(GX, 20, GZ, Stone);
        plot.Set(GX, 19, GZ, Vine);
        plot.Set(GX, 18, GZ, Vine);

        // A cell with vine below it has nowhere to grow
        plot.Tick(GX, 19, GZ);
        Assert.Equal(BlockType.Air, plot.At(GX, 17, GZ));

        plot.Tick(GX, 18, GZ);
        Assert.Equal(Vine, plot.At(GX, 17, GZ));
        Assert.Equal(BlockType.Air, plot.At(GX, 16, GZ));
    }

    [Theory]
    [InlineData("stone")]
    [InlineData("water")]
    [InlineData("tall_grass")]
    public void AVineNeverGrowsIntoAnOccupiedCell(string below)
    {
        var plot = new Plot();
        plot.Set(GX, 20, GZ, Stone);
        plot.Set(GX, 19, GZ, Vine);
        var occupant = Id(below);
        plot.Set(GX, 18, GZ, occupant);

        for (var i = 0; i < 8; i++) plot.Tick(GX, 19, GZ);

        Assert.Equal(occupant, plot.At(GX, 18, GZ));
    }

    [Fact]
    public void AVineStopsGrowingOnceItsStrandReachesTheHangingCap()
    {
        Assert.True(SimulationConfig.VineMaxHangLength < 30, "the plot's two chunks must have room below the cap");
        var plot = new Plot();
        const int ceiling = 31;
        plot.Set(GX, ceiling, GZ, Stone);
        plot.Set(GX, ceiling - 1, GZ, Vine);

        // Tick the strand's lowest cell far more often than the cap needs
        var lowest = ceiling - 1;
        for (var i = 0; i < SimulationConfig.VineMaxHangLength * 2; i++)
        {
            plot.Tick(GX, lowest, GZ);
            if (plot.At(GX, lowest - 1, GZ) == Vine) lowest--;
        }

        Assert.Equal(SimulationConfig.VineMaxHangLength, ceiling - lowest);
        Assert.Equal(BlockType.Air, plot.At(GX, lowest - 1, GZ));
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

    // Counts the cells drawn from a chunk, whatever else the behaviors draw
    private sealed class CellDraws() : Random(3)
    {
        public int Count { get; private set; }

        public override int Next(int maxValue)
        {
            if (maxValue == Chunk.BlockCount) Count++;
            return base.Next(maxValue);
        }
    }

    /// <summary>A pass is spread over the frames it takes: however short they are, a chunk still draws its cells once a
    /// tick, no more and no fewer.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(40)]
    public void AChunkTicksAtTheSameRateAtAnyFrameRate(int framesPerTick)
    {
        var draws = new CellDraws();
        var plot = new Plot(draws);
        plot.Set(GX, GY, GZ, Grass);

        const int ticks = 5;
        for (var frame = 0; frame < framesPerTick * ticks; frame++)
            plot.Ticks.Update(SimulationConfig.RandomTickSeconds / framesPerTick, plot.Chunks, [Vector3.Zero], WeatheringInputs.Calm);

        Assert.Equal(ticks * SimulationConfig.RandomTickCellsPerChunk, draws.Count);
    }

    [Fact]
    public void TheClockLeavesChunksBeyondThePlayersSimulationRadiusAlone()
    {
        var plot = new Plot(seed: 11);
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            plot.Set(x, GY, z, Grass);
        plot.Set(GX, GY, GZ, Dirt);
        Vector3[] farAway = [new(SimulationConfig.RandomTickChunkRadius + 1, 0, 0)];

        for (var frame = 0; frame < 4000; frame++)
            plot.Ticks.Update(SimulationConfig.RandomTickSeconds, plot.Chunks, farAway, WeatheringInputs.Calm);

        Assert.Equal(Dirt, plot.At(GX, GY, GZ));
    }

    [Fact]
    public void AScrapedSaltFlatGrowsItsCrustBackAndNeverClosesOver()
    {
        var plot = new Plot();
        var (pan, crust) = (Id("salt_flat"), Id("lithium_crust"));
        for (var x = 1; x <= 10; x++)
        for (var z = 1; z <= 10; z++)
            plot.Set(x, 8, z, pan);
        // One column lies under a block
        plot.Set(5, 9, 5, Stone);

        for (var round = 0; round < 4000; round++)
        for (var x = 1; x <= 10; x++)
        for (var z = 1; z <= 10; z++)
            plot.Tick(x, 8, z);

        var crusts = Enumerable.Range(1, 10).Sum(x => Enumerable.Range(1, 10).Count(z => plot.At(x, 9, z) == crust));
        Assert.InRange(crusts, 5, 50);
        Assert.Equal(Stone, plot.At(5, 9, 5));
        Assert.Equal(pan, plot.At(1, 8, 1));
    }
}
