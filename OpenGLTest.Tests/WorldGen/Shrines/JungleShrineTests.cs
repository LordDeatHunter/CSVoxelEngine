using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Shrines;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Shrines;

/// <summary>The jungle shrines (<see cref="JungleShrinePlacement"/>): the way down can be walked, and only through the
/// doors, and no other part of worldgen cuts into it.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class JungleShrineTests : IDisposable
{
    public JungleShrineTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    [Fact]
    public void TheWayLeadsFromTheFrontStairsToTheLowerExitThroughTheDoorsAlone()
    {
        foreach (var site in ShrineSites.First(3))
        {
            var top = site.Temple.At(0, 1 - site.Shape.Rise, site.Shape.StairFoot);
            var cells = site.Cells().ToDictionary(c => c.At, c => c.Id);
            var foot = (site.Exit.X - site.Gate.DX, site.Exit.Y + 1, site.Exit.Z - site.Gate.DZ);
            Assert.True(Leads(site, cells, top, foot, doorsOpen: true), $"shrine {site.Key} cannot be walked");
            Assert.False(Leads(site, cells, top, foot, doorsOpen: false), $"shrine {site.Key} can be walked past its doors");
            // The bolt the doors can be forced by is before whoever comes from below, and nobody else
            var run = site.Pieces[0];
            var before = run.Frame.At(0, 0, run.Size - 2);
            Assert.True(Leads(site, cells, foot, before, doorsOpen: false), $"the bolt of shrine {site.Key} cannot be reached from below");
            Assert.False(Leads(site, cells, top, before, doorsOpen: false), $"the bolt of shrine {site.Key} can be reached from above");
        }
    }

    [Fact]
    public void TheChunksItCrossesHoldEveryCellOfIt()
    {
        var site = ShrineSites.First(1)[0];
        var parts = site.Cells().GroupBy(c => (VoxelCoords.WorldToChunk(c.At.X), VoxelCoords.WorldToChunk(c.At.Y),
            VoxelCoords.WorldToChunk(c.At.Z))).OrderBy(g => g.Key).ToList();
        // A spread of them: each chunk costs its whole worldgen
        for (var i = 0; i < parts.Count; i += Math.Max(1, parts.Count / 16))
        {
            var (cx, cy, cz) = parts[i].Key;
            var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(chunk);
            Assert.All(parts[i], cell =>
            {
                var (x, y, z) = VoxelCoords.LocalOf(cell.At.X, cell.At.Y, cell.At.Z);
                Assert.Equal(cell.Id, chunk.GetLocalBlock(x, y, z));
            });
        }
    }

    // A body two high walking a block up and any stair down; what the shrine does not write is rock, but for the
    // air over its top terrace
    private static bool Leads(JungleShrineSite site, Dictionary<(int X, int Y, int Z), ushort> cells,
        (int X, int Y, int Z) from, (int X, int Y, int Z) to, bool doorsOpen)
    {
        var seen = new HashSet<(int, int, int)> { from };
        var queue = new Queue<(int X, int Y, int Z)>([from]);
        while (queue.TryDequeue(out var at))
        {
            if (at == to) return true;
            foreach (var (dx, dz) in ((int, int)[])[(1, 0), (-1, 0), (0, 1), (0, -1)])
            for (var dy = -2; dy <= 1; dy++)
            {
                var next = (X: at.X + dx, Y: at.Y + dy, Z: at.Z + dz);
                if (IsOpen(next.X, next.Y - 1, next.Z)) continue;
                var clear = true;
                for (var y = next.Y; y <= Math.Max(next.Y, at.Y) + 1; y++) clear &= IsOpen(next.X, y, next.Z);
                if (clear && (dy < 1 || IsOpen(at.X, at.Y + 2, at.Z)) && seen.Add(next)) queue.Enqueue(next);
            }
        }
        return false;

        bool IsOpen(int x, int y, int z) => cells.TryGetValue((x, y, z), out var id)
            ? id == ShrinePalette.Door || id == ShrinePalette.DoorBolt ? doorsOpen : !BlockType.IsSolid(id)
            : y >= site.Temple.Y && site.Bounds.Holds(x, y, z);
    }
}
