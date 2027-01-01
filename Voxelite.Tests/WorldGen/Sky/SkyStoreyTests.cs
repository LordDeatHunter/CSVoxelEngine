using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Sky.Ground;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>The sky's storeys over its first band.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyStoreyTests
{
    public SkyStoreyTests() => TestContent.EnsureLoaded();

    private static readonly int[] Seeds = [WorldSeed.Default, WorldSeed.Default + 7, WorldSeed.Default + 7919];

    /// <summary>Every ordinary island of <paramref name="storey"/> within <paramref name="reach"/> blocks of the origin.</summary>
    private static List<SkyIsland> IslandsOf(int storey, int reach)
    {
        var found = new List<SkyIsland>();
        SkyIslands.CollectIslands(-reach, -reach, reach, reach, found);
        found.RemoveAll(island => island.IsLandmass || island.Storey != storey);
        return found;
    }

    private static void ForEachSeed(Action body, int seeds = int.MaxValue)
    {
        try
        {
            foreach (var seed in Seeds.Take(seeds))
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                body();
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private static Chunk Generate(int cx, int cy, int cz)
    {
        var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        return chunk;
    }

    [Fact]
    public void UpperStoreyChunksEqualThePointQueryAcrossSeams() => ForEachSeed(() =>
    {
        var island = IslandsOf(2, 400).OrderByDescending(i => i.Radius).First();
        SkyIslands.Reach(island, out var low, out var high);
        var cx = (int)MathF.Floor(island.CenterX) >> Chunk.SizeShift;
        var cz = (int)MathF.Floor(island.CenterZ) >> Chunk.SizeShift;
        var solid = 0;
        for (var dcx = -1; dcx <= 0; dcx++)
        for (var dcz = -1; dcz <= 0; dcz++)
        for (var cy = low >> Chunk.SizeShift; cy <= high >> Chunk.SizeShift; cy++)
        {
            var chunk = Generate(cx + dcx, cy, cz + dcz);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var wx = (cx + dcx) * Chunk.Size + x;
                var wy = cy * Chunk.Size + y;
                var wz = (cz + dcz) * Chunk.Size + z;
                var block = chunk.GetLocalBlock(x, y, z);
                if (block != BlockType.Air) solid++;
                if (RuinPlacement.SkyRuinOwns(wx, wy, wz)) continue;
                Assert.Equal(ExpectedSky(wx, wy, wz), block);
            }
        }

        Assert.True(solid > 0, $"the chunks round {island} hold nothing");
    }, seeds: 1);

    // What the sky holds at a cell high over every column's ground: a sky tree's cell of any storey over the flora,
    // or a balancing stone's, else the island point query
    private static ushort ExpectedSky(int x, int y, int z)
    {
        var island = SkyIslandGenerator.BlockAt(x, y, z);
        if (BlockType.IsSolid(island)) return island;
        for (var storey = 0; storey < SkyStoreys.Count; storey++)
        {
            foreach (var tree in SkyTrees.TreesOf(SkyTrees.CellOf(x), SkyTrees.CellOf(z), storey))
            foreach (var cell in tree.Cells)
                if (cell.X == x && cell.Y == y && cell.Z == z)
                    return cell.Block;
            if (BalancingStones.StoneOf(BalancingStones.CellOf(x), BalancingStones.CellOf(z), storey) is not { } stone) continue;
            foreach (var cell in stone.Cells)
                if (cell.X == x && cell.Y == y && cell.Z == z)
                    return cell.Block;
        }
        return island;
    }
}
