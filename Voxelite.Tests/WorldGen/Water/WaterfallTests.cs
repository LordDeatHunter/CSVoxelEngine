using System;
using System.Collections.Generic;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Water;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Water;

/// <summary>The Dynamic world's generated waterfalls (<see cref="WaterfallSites"/>, <see cref="WaterfallStamp"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WaterfallTests : IDisposable
{
    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private const int ScanCells = 40;

    [Fact]
    public void AGeneratedFallIsAlreadySettled()
    {
        foreach (var site in Sites(2))
        {
            var world = new GeneratedCells();
            var (minX, minZ, maxX, maxZ) = site.Box;
            int minY = site.Level - 1, maxY = site.SpringY + 1;
            var before = new Dictionary<(int, int, int), (ushort, byte)>();
            for (var x = minX - 1; x <= maxX + 1; x++)
            for (var z = minZ - 1; z <= maxZ + 1; z++)
            for (var y = minY; y <= maxY; y++)
                before[(x, y, z)] = world.Cell(x, y, z);

            var fluids = new FluidManager();
            foreach (var ((x, y, z), (id, _)) in before)
                if (BlockType.IsFluid(id)) fluids.ScheduleAround(x, y, z);
            var drops = new DropManager();
            for (var tick = 0; tick < 20; tick++) fluids.Update(1f, world.Manager, drops);

            foreach (var ((x, y, z), cell) in before)
                Assert.True(cell == world.Cell(x, y, z),
                    $"fall at ({site.SpringX},{site.SpringZ}): ({x},{y},{z}) went from {cell} to {world.Cell(x, y, z)}");
        }
    }

    /// <summary>The first <paramref name="count"/> accepted sites of the default Dynamic world near the origin (asserts
    /// there is at least one, so a rule test never passes on an empty world).</summary>
    private static List<WaterfallSite> Sites(int count)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        var sites = new List<WaterfallSite>();
        for (var gx = -ScanCells; gx < ScanCells && sites.Count < count; gx++)
        for (var gz = -ScanCells; gz < ScanCells && sites.Count < count; gz++)
        {
            var site = WaterfallSites.SiteAt(gx, gz);
            if (site.Accepted) sites.Add(site);
        }
        Assert.NotEmpty(sites);
        return sites;
    }
}
