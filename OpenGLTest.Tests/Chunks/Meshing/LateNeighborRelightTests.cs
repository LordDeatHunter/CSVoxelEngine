using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>
/// A mesh build may light a chunk while an edge or corner chunk of its neighborhood is still
/// missing and reads as air. When that chunk arrives the light must be rebuilt, or a roof slab
/// in it (a battle tower's ceiling over a floor chunk) leaves a sunlit patch under it for good.
/// </summary>
public sealed class LateNeighborRelightTests
{
    private static readonly Vector3 Diagonal = MeshTestWorld.HighAbove + new Vector3(1, 1, 0);

    public LateNeighborRelightTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ADiagonalRoofArrivingLateIsRelitUnder()
    {
        var (manager, center) = RoofedNeighborhood();
        var roof = manager.Chunks[Diagonal];
        var snapshot = roof.TakeSnapshot(null);
        manager.Chunks.TryRemove(Diagonal, out _);

        var leaky = Sun(center.GenerateMeshData(manager)!, 15, 8, 8);
        Assert.True(leaky > 0, "the missing roof chunk did not read as open sky; the test shows nothing");
        Assert.False(manager.IsChunkDirty(ChunkKey.Pack(center.Position)));

        manager.ApplyStreamedChunk(Diagonal, snapshot);
        Assert.True(manager.IsChunkDirty(ChunkKey.Pack(center.Position)),
            "the late roof chunk did not re-dirty the chunk lit without it");
        Assert.Equal(0, Sun(center.GenerateMeshData(manager)!, 15, 8, 8));
    }

    [Fact]
    public void AnAllAirArrivalWakesNoDiagonalNeighbor()
    {
        var (manager, center) = RoofedNeighborhood();
        var empty = new Chunk(null!, Diagonal, generateBlockData: false) { IsBlockDataReady = true };
        var snapshot = empty.TakeSnapshot(null);
        manager.Chunks.TryRemove(Diagonal, out _);
        Assert.NotNull(center.GenerateMeshData(manager));

        manager.ApplyStreamedChunk(Diagonal, snapshot);
        Assert.False(manager.IsChunkDirty(ChunkKey.Pack(center.Position)));
    }

    /// <summary>The 27 chunks around a high-up center floored with stone, with a stone slab over the whole layer above it.</summary>
    private static (ChunkManager Manager, Chunk Center) RoofedNeighborhood()
    {
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        for (var dz = -1; dz <= 1; dz++)
        {
            var position = center.Position + new Vector3(dx, dy, dz);
            if (!manager.Chunks.TryGetValue(position, out var chunk))
            {
                chunk = new Chunk(null!, position, generateBlockData: false) { IsBlockDataReady = true };
                manager.Chunks[position] = chunk;
            }
            if (dy != 1) continue;
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
                chunk.SetBlockRaw(x, 0, z, stone, 0);
        }
        // A floor, so the center is not all air and its build runs the light flood
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            center.SetBlockRaw(x, 4, z, stone, 0);
        return (manager, center);
    }

    private static byte Sun(ChunkMeshData mesh, int x, int y, int z) =>
        (byte)(mesh.Light![Chunk.Idx(x, y, z)] >> 4);
}
