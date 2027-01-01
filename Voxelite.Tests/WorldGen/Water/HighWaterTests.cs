using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Water;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Water;

/// <summary>Inland water above the sea level (<see cref="HighRivers"/>, <see cref="WaterSeal"/>, <see
/// cref="ElevatedWaterSeal"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class HighWaterTests : IDisposable
{
    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private static readonly (int X, int Z)[] Neighbors = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    // Rings of 16-block squares scanned for river steps, outward from the spawn clearing
    private const int StepScanRings = 80;

    /// <summary>A river step: the upper wet column, the 4-neighbor wet column below it and both water levels, as
    /// generated.</summary>
    private readonly record struct Step(int UpperX, int UpperZ, int LowerX, int LowerZ, int Upper, int Lower);

    [Fact]
    public void RaisedWaterAndItsCascadesStayPutWhenTheSimulationWakesThem()
    {
        foreach (var step in Steps(2))
        {
            var world = new GeneratedCells();
            // The step and the river round it
            const int reach = Chunk.Size;
            int minX = step.UpperX - reach, maxX = step.UpperX + reach;
            int minZ = step.UpperZ - reach, maxZ = step.UpperZ + reach;
            int minY = step.Lower - Chunk.Size, maxY = step.Upper + 2;
            var before = new Dictionary<(int, int, int), (ushort, byte)>();
            for (var x = minX - 1; x <= maxX + 1; x++)
            for (var z = minZ - 1; z <= maxZ + 1; z++)
            for (var y = minY - 1; y <= maxY + 1; y++)
                before[(x, y, z)] = world.Cell(x, y, z);

            var fluids = new FluidManager();
            var scheduled = 0;
            foreach (var ((x, y, z), (id, _)) in before)
            {
                if (x < minX || x > maxX || z < minZ || z > maxZ || y < minY || y > maxY) continue;
                if (!BlockType.IsFluid(id) || y <= WorldGenerationConfig.SeaLevel) continue;
                fluids.ScheduleAround(x, y, z);
                scheduled++;
            }
            Assert.True(scheduled > 0);
            var drops = new DropManager();
            for (var tick = 0; tick < 24; tick++) fluids.Update(1f, world.Manager, drops);

            foreach (var ((x, y, z), cell) in before)
                Assert.True(cell == world.Cell(x, y, z),
                    $"step at ({step.UpperX},{step.UpperZ}): ({x},{y},{z}) went from {cell} to {world.Cell(x, y, z)}");
        }
    }

    [Fact]
    public void AStreamedCascadeReachesAClientCellForCell()
    {
        var step = Steps(1)[0];
        var key = new Vector3(step.LowerX >> Chunk.SizeShift, step.Upper >> Chunk.SizeShift, step.LowerZ >> Chunk.SizeShift);
        var chunk = new Chunk(null!, key, generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        int cx = (int)key.X, cy = (int)key.Y, cz = (int)key.Z;
        var sent = ChunkNetCodec.Encode(WireCellState.ResolveChunk(chunk.CaptureForNetwork(), cx, cy, cz));
        var received = ChunkNetCodec.Decode(sent);
        Assert.Equal(chunk.CaptureForNetwork().Storage.ToDense(), received.Storage.ToDense());
        var flowing = 0;
        for (var i = 0; i < Chunk.BlockCount; i++)
        {
            if (!BlockType.IsFluid(received.Storage.Get(i))) continue;
            var sentState = chunk.StateArray?[i] ?? 0;
            if (sentState != FluidState.Source) flowing++;
            Assert.Equal(sentState, received.State?[i] ?? 0);
        }
        Assert.True(flowing > 0, "the cascade's chunk holds no flowing water");
    }

    private static void Dynamic()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    /// <summary>The first <paramref name="count"/> river steps of the default Dynamic world nearest the spawn (asserts
    /// there are that many, so a rule test never passes on an empty world): a channel column near a river's center line
    /// whose 4-neighbor stands at a lower river level, both wet at those levels in the generated columns.</summary>
    private static List<Step> Steps(int count)
    {
        Dynamic();
        var columns = new Columns();
        var steps = new List<Step>();
        const int square = Chunk.Size;
        const int first = HighWaterConfig.RiverSpawnClear / square;
        for (var ring = first; ring < first + StepScanRings && steps.Count < count; ring++)
        for (var gx = -ring; gx <= ring && steps.Count < count; gx++)
        for (var gz = -ring; gz <= ring && steps.Count < count; gz++)
        {
            if (Math.Max(Math.Abs(gx), Math.Abs(gz)) != ring) continue;
            if (TryStepIn(columns, gx * square, gz * square, out var step)) steps.Add(step);
        }
        Assert.True(steps.Count == count, $"only {steps.Count} river steps near the spawn");
        return steps;
    }

    // The first step in the 16x16 square at (x0, z0), read cheaply off the level field before the columns confirm it
    private static bool TryStepIn(Columns columns, int x0, int z0, out Step step)
    {
        for (var x = x0; x < x0 + Chunk.Size; x++)
        for (var z = z0; z < z0 + Chunk.Size; z++)
        {
            if (WaterBodies.RiverWeight(x, z, out var reach) <= WorldGenerationConfig.WaterBodyThreshold) continue;
            if (reach >= 0.5f) continue;
            var upper = HighRivers.LevelAt(x, z);
            if (upper <= WorldGenerationConfig.SeaLevel) continue;
            foreach (var (dx, dz) in Neighbors)
            {
                var lower = HighRivers.LevelAt(x + dx, z + dz);
                if (lower >= upper) continue;
                if (!columns.Wet(x, z, out var up) || up != upper) continue;
                if (!columns.Wet(x + dx, z + dz, out var down) || down != lower) continue;
                step = new Step(x, z, x + dx, z + dz, upper, lower);
                return true;
            }
        }
        step = default;
        return false;
    }

    /// <summary>Generated column data on demand, keyed by chunk column.</summary>
    private sealed class Columns
    {
        private readonly Dictionary<(int, int), ColumnData> _cache = new();

        private (ColumnData Column, int Index) At(int x, int z)
        {
            var key = (x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!_cache.TryGetValue(key, out var column)) _cache[key] = column = TerrainGenerator.Compute(key.Item1, key.Item2);
            return (column, ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask));
        }

        internal bool Wet(int x, int z, out int level)
        {
            var (column, i) = At(x, z);
            level = column.WaterLevel[i];
            return column.Bed[i] < level && !column.LavaPool[i];
        }
    }
}
