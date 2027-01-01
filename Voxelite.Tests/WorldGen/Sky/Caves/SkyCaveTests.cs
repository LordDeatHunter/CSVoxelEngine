using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Sky.Caves;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Sky.Wonders;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky.Caves;

/// <summary>
/// The caves in a Dynamic world's large sky islands: nobody who walks into one is stuck, and the chunks hold what the built
/// island says, whichever of them a cave runs through.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyCaveTests : IDisposable
{
    public SkyCaveTests()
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

    private static List<SkyIslandPlan> Caved(int count)
    {
        var found = new List<SkyIslandPlan>();
        while (found.Count < count && SkyCaveSites.TryFindNearest(0, 500, 0, found.Contains) is { } plan) found.Add(plan);
        Assert.Equal(count, found.Count);
        return found;
    }

    private static ushort CellAt(int x, int y, int z)
    {
        var land = SkyIslandGenerator.BlockAt(x, y, z);
        if (BlockType.IsSolid(land)) return land;
        var grown = SkyGrowths.BlockAt(x, y, z, out _);
        return grown == BlockType.Air ? land : grown;
    }

    private static bool IsFree(int x, int y, int z) => !BlockType.IsSolid(CellAt(x, y, z));

    [Fact]
    public void EveryChamberIsWalkedToFromTheMouthAndBackPastWhatGrowsThere()
    {
        foreach (var plan in Caved(2))
        {
            var caves = plan.Body.Caves!;
            // Steps of a block at most go both ways, so what the walk reaches it also leaves
            var open = new Queue<(int X, int Y, int Z)>([caves.Landing]);
            var seen = new HashSet<(int X, int Y, int Z)>(open);
            while (open.TryDequeue(out var at))
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    for (var dy = -1; dy <= 1; dy++)
                    {
                        (int X, int Y, int Z) next = (at.X + dx, at.Y + dy, at.Z + dz);
                        var head = Math.Max(at.Y, next.Y) + 1;
                        if (caves.At(next.X, next.Z).IsEmpty || seen.Contains(next) || IsFree(next.X, next.Y - 1, next.Z)
                            || !IsFree(next.X, next.Y, next.Z) || !IsFree(next.X, head, next.Z) || !IsFree(at.X, head, at.Z)) continue;
                        seen.Add(next);
                        open.Enqueue(next);
                    }

            foreach (var chamber in caves.Chambers)
                Assert.True(seen.Any(at => Math.Abs(at.X - chamber.X) <= 2 && Math.Abs(at.Z - chamber.Z) <= 2 && Math.Abs(at.Y - chamber.Y) <= 4),
                    $"no way from {caves.Landing} to the {chamber.Kind} at ({chamber.X}, {chamber.Y}, {chamber.Z})");
        }
    }

    [Fact]
    public void TheChunksACaveRunsThroughHoldTheBuiltIsland()
    {
        var caves = Caved(1)[0].Body.Caves!;
        var chunks = new Dictionary<(int, int, int), Chunk>();
        for (var x = caves.MinX; x <= caves.MaxX; x++)
        for (var z = caves.MinZ; z <= caves.MaxZ; z++)
            foreach (var space in caves.At(x, z).ToArray())
            {
                if (!space.HasFloor || !space.HasCeiling) continue;
                for (int y = space.Floor; y <= space.Ceiling; y++)
                {
                    var key = (x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
                    if (!chunks.TryGetValue(key, out var chunk))
                        chunks[key] = chunk = new Chunk(null!, new Vector3(key.Item1, key.Item2, key.Item3), generateBlockData: true);
                    var stamped = chunk.GetLocalBlock(x & (Chunk.Size - 1), y & (Chunk.Size - 1), z & (Chunk.Size - 1));
                    var built = SkyIslandGenerator.BlockAt(x, y, z);
                    Assert.True(BlockType.IsSolid(built) ? stamped == built : y != space.Floor && y != space.Ceiling, $"({x}, {y}, {z})");
                    if (y > space.Floor && y < space.Ceiling) Assert.False(BlockType.IsSolid(built), $"rock in a cave at ({x}, {y}, {z})");
                }
            }

        Assert.True(chunks.Count > 1);
    }
}
