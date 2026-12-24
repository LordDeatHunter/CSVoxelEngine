using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.RandomTicks;
using VoxelEngine.Simulation.Weathering;
using VoxelEngine.Weather;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Weathering;

/// <summary>
/// A small loaded world for the weathering rules: chunk column (0, 0) with a ground chunk (y 0..15) and an all-air
/// chunk over it (y 16..31), so its column tops can be judged, a climate of the test's choosing on every corner the
/// sky's climate lookup reads, and a random tick seeded for repeatable draws.
/// </summary>
internal sealed class WeatheringPlot
{
    public readonly ChunkManager Chunks = new(null!);
    public readonly RandomTickManager Ticks;

    /// <summary>Full snow under the sky (a hard rain, which a cold climate turns to snow).</summary>
    public static readonly WeatherState Snowing = WeatherState.Of(WeatherKind.Rain, 1f);

    public WeatheringPlot(float warmth, int seed = 7)
    {
        for (var cy = 0; cy <= 1; cy++)
            Chunks.Chunks[new Vector3(0, cy, 0)] = new Chunk(null!, new Vector3(0, cy, 0), generateBlockData: false)
                { IsBlockDataReady = true };
        var climate = new ClimateSource();
        for (var cx = -1; cx <= 1; cx++)
        for (var cz = -1; cz <= 1; cz++)
            climate.Set(cx, cz, warmth);
        Chunks.ColumnSource = climate;
        Ticks = new RandomTickManager(new DropManager(), new FluidManager(), new LeafDecayManager(),
            new FallingBlockManager(), new Random(seed));
    }

    public static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;

    public static BlockType Snow => ContentRegistry.RequireBlock("snow");

    public void Set(int x, int y, int z, ushort id, byte state = 0) =>
        Chunks.Chunks[new Vector3(0, y >> Chunk.SizeShift, 0)].SetBlockRaw(x, y & Chunk.SizeMask, z, id, state);

    public (ushort Id, byte State) At(int x, int y, int z)
    {
        Assert.True(Chunks.TryGetCell(x, y, z, out var id, out var state));
        return (id, state);
    }

    /// <summary>The snow cell's layers, 0 when the cell holds no snow.</summary>
    public int Layers(int x, int y, int z)
    {
        var (id, state) = At(x, y, z);
        return id == Snow.Id ? state : 0;
    }

    /// <summary>One weather draw of column (x, z) under <paramref name="weather"/>, past its chance gate.</summary>
    public void Snowfall(int x, int z, WeatherState weather, IReadOnlyList<IReadOnlyList<Vector3>>? fires = null) =>
        Ticks.ForceSnowfall(Chunks, new WeatheringInputs(weather, true, fires ?? []), x, z, focusChunkY: 0);

    /// <summary>One random tick of the cell (x, y, z) under <paramref name="inputs"/>.</summary>
    public void Tick(int x, int y, int z, WeatheringInputs inputs) => Ticks.ForceTick(Chunks, x, y, z, inputs);

    private sealed class ClimateSource : IColumnSource
    {
        private readonly Dictionary<(int, int), ColumnTerrain> _columns = new();

        public void Set(int cx, int cz, float warmth) =>
            _columns[(cx, cz)] = new ColumnTerrain(new int[Chunk.Size * Chunk.Size], new int[Chunk.Size * Chunk.Size], warmth, 0.5f);

        public bool IsReady(int chunkX, int chunkZ) => _columns.ContainsKey((chunkX, chunkZ));

        public bool TryGet(int chunkX, int chunkZ, out ColumnTerrain terrain) =>
            _columns.TryGetValue((chunkX, chunkZ), out terrain);
    }
}
