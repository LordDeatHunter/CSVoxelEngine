using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Sky.Wonders;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky.Wonders;

/// <summary>The strange islands of a Dynamic world.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyWonderTests : IDisposable
{
    private static readonly SkyIslandFeature[] Wonders = [SkyIslandFeature.Hollow, SkyIslandFeature.Grove, SkyIslandFeature.Falls];

    public SkyWonderTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static List<SkyIslandPlan> Islands(SkyIslandFeature feature, int count)
    {
        var found = new List<SkyIslandPlan>();
        for (var reach = 1; reach < 14 && found.Count < count; reach++)
        for (var tier = 0; tier < 2; tier++)
        for (var x = -reach; x <= reach; x++)
        for (var z = -reach; z <= reach; z++)
        {
            if (Math.Max(Math.Abs(x), Math.Abs(z)) != reach) continue;
            for (var y = 0; y < SkyIslandSites.Rows(tier) && found.Count < count; y++)
                if (SkyIslandSites.At(x, y, z, tier) is { } plan && plan.Body.Feature == feature) found.Add(plan);
        }

        Assert.Equal(count, found.Count);
        return found;
    }

    [Fact]
    public void WhatAnIslandCarriesIsTheSameAfterACacheResetAndInTheChunks()
    {
        foreach (var feature in Wonders)
        {
            var plan = Islands(feature, 1)[0];
            var cells = SkyGrowths.Of(plan).All().OrderBy(c => (c.X, c.Y, c.Z)).ToArray();
            Assert.NotEmpty(cells);
            Assert.Equal(cells.Length, cells.Select(c => (c.X, c.Y, c.Z)).Distinct().Count());
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            Assert.Equal(cells, SkyGrowths.Of(plan).All().OrderBy(c => (c.X, c.Y, c.Z)));

            foreach (var part in cells.GroupBy(c => (c.X >> Chunk.SizeShift, c.Y >> Chunk.SizeShift, c.Z >> Chunk.SizeShift)).Take(12))
            {
                var chunk = new Chunk(null!, new Vector3(part.Key.Item1, part.Key.Item2, part.Key.Item3), generateBlockData: true);
                foreach (var cell in part)
                {
                    var stamped = chunk.GetLocalBlock(cell.X & (Chunk.Size - 1), cell.Y & (Chunk.Size - 1), cell.Z & (Chunk.Size - 1));
                    // Land keeps its cell, and the crown of an ordinary tree beside may grow through a vine or the water
                    if (stamped != cell.Block)
                        Assert.True(!BlockType.IsSolid(cell.Block) && BlockType.IsSolid(stamped)
                                    || BlockType.IsSolid(SkyIslandGenerator.BlockAt(cell.X, cell.Y, cell.Z)),
                            $"{BlockType.ById[stamped]?.Name} for {BlockType.ById[cell.Block]!.Name} at ({cell.X}, {cell.Y}, {cell.Z})");
                }
            }
        }
    }

    [Fact]
    public void TheWaterOfAFallNeverMovesNorLetsOtherWaterIn()
    {
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        manager.Chunks[Vector3.Zero] = chunk;
        chunk.SetBlockRaw(8, 9, 8, SkyFall.Water, FluidState.Flowing(3));
        for (var y = 4; y < 9; y++) chunk.SetBlockRaw(8, y, 8, SkyFall.Water, SkyFall.Veil(8 - y));
        var before = Snapshot(manager);

        var fluids = new FluidManager();
        for (var y = 3; y < 11; y++) fluids.ScheduleAround(8, y, 8);
        for (var i = 0; i < 40; i++) fluids.Update(0.25f, manager, new DropManager());
        Assert.Equal(before, Snapshot(manager));
    }

    private static List<(ushort, byte)> Snapshot(ChunkManager manager)
    {
        var cells = new List<(ushort, byte)>();
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            Assert.True(manager.TryGetCell(x, y, z, out var id, out var state));
            cells.Add((id, state));
        }

        return cells;
    }
}
