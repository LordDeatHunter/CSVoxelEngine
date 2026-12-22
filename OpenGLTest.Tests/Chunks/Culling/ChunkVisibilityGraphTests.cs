using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks.Culling;
using VoxelEngine.Chunks.Meshing;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Culling;

/// <summary>
/// The cave cull: a chunk's visibility set joins exactly the faces an open run of cells connects, and the walk from
/// the camera's chunk reaches a chunk only through such runs, so a cave sealed behind solid rock is never drawn while
/// anything the camera can see along open cells is.
/// </summary>
public sealed class ChunkVisibilityGraphTests
{
    public ChunkVisibilityGraphTests() => TestContent.EnsureLoaded();

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

    private static Chunk Solid(ChunkMap map, int x, int y, int z)
    {
        var chunk = new Chunk(null!, new Vector3(x, y, z), generateBlockData: false) { IsBlockDataReady = true };
        for (var i = 0; i < Chunk.BlockCount; i++)
        {
            var (lx, ly, lz) = (i >> 8, (i >> 4) & 15, i & 15);
            chunk.SetBlockRaw(lx, ly, lz, Stone, 0);
        }
        map[new Vector3(x, y, z)] = chunk;
        return chunk;
    }

    private static void Mesh(Chunk chunk) =>
        chunk.UpdateMesh(new ChunkMeshData([], [], [], [], false) { Visibility = ChunkVisibility.Compute(chunk.Storage) },
            null, null);

    [Fact]
    public void ATunnelJoinsOnlyTheFacesItOpensOnto()
    {
        var map = new ChunkMap();
        var chunk = Solid(map, 0, 0, 0);
        Assert.Equal(0UL, ChunkVisibility.Compute(chunk.Storage));

        // A straight tunnel along X through the middle
        for (var x = 0; x < Chunk.Size; x++)
            chunk.SetBlockRaw(x, 8, 8, BlockType.Air, 0);
        var set = ChunkVisibility.Compute(chunk.Storage);

        Assert.True(ChunkVisibility.Connected(set, 0, 1));
        Assert.True(ChunkVisibility.Connected(set, 1, 0));
        Assert.False(ChunkVisibility.Connected(set, 0, 3));
        Assert.False(ChunkVisibility.Connected(set, 2, 3));
    }

    [Fact]
    public void ACaveSealedBehindRockIsNotReachedButAnOpenOneIs()
    {
        var map = new ChunkMap();
        // Camera chunk at the origin (air, not loaded), then a solid chunk, then a hollow cave chunk past it
        var wall = Solid(map, 1, 0, 0);
        var cave = Solid(map, 2, 0, 0);
        for (var x = 2; x < 14; x++)
        for (var y = 2; y < 14; y++)
        for (var z = 2; z < 14; z++)
            cave.SetBlockRaw(x, y, z, BlockType.Air, 0);
        Solid(map, 3, 0, 0);
        Mesh(wall);
        Mesh(cave);
        Mesh(map[new Vector3(3, 0, 0)]);

        var graph = new ChunkVisibilityGraph(map);
        // Seal the camera in too, so the only way east is through the wall
        foreach (var (x, y, z) in new[] { (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) })
            Mesh(Solid(map, x, y, z));
        graph.Update(new Vector3(8f, 8f, 8f), 1, 1);

        Assert.True(graph.Sees(wall), "the camera's own neighbor is always reached");
        Assert.False(graph.Sees(cave), "a cave sealed behind solid rock was reached");

        // Dig through the wall: the cave opens onto the camera's chunk
        for (var x = 0; x < Chunk.Size; x++)
            wall.SetBlockRaw(x, 8, 8, BlockType.Air, 0);
        Mesh(wall);
        for (var x = 0; x < 3; x++)
            cave.SetBlockRaw(x, 8, 8, BlockType.Air, 0);
        Mesh(cave);
        graph.Update(new Vector3(8f, 8f, 8f), 1, 2);

        Assert.True(graph.Sees(cave));
    }

    // The walk's definition over the chunk table itself, one position at a time, which the packed walk over the
    // MeshedChunkWindow must reach exactly the same positions as
    private static HashSet<(int, int, int)> ReachedByTheTable(ChunkMap map, (int X, int Y, int Z) cam, out bool escaped)
    {
        const int reach = StreamingConfig.ChunkRadius + 1;
        var left = false;
        var seen = new HashSet<(int, int, int)> { cam };
        var queue = new Queue<((int X, int Y, int Z) At, int Entry, int Dirs)>();
        ulong SetOf((int X, int Y, int Z) at)
        {
            if (map.TryGetValue(at.X, at.Y, at.Z, out var chunk) && chunk.IsMeshed) return chunk.Visibility;
            left = true;
            return ChunkVisibility.All;
        }
        void Step((int X, int Y, int Z) at, int face, int dirs)
        {
            var (dx, dy, dz) = ChunkVisibility.Step(face);
            (int X, int Y, int Z) next = (at.X + dx, at.Y + dy, at.Z + dz);
            var (ox, oy, oz) = (next.X - cam.X, next.Y - cam.Y, next.Z - cam.Z);
            if (ox * ox + oy * oy + oz * oz > reach * reach) left = true;
            else if (seen.Add(next)) queue.Enqueue((next, face ^ 1, dirs | 1 << face));
        }

        SetOf(cam);
        for (var face = 0; face < ChunkVisibility.Faces; face++) Step(cam, face, 0);
        while (queue.TryDequeue(out var node))
        {
            var set = SetOf(node.At);
            for (var face = 0; face < ChunkVisibility.Faces; face++)
                if ((node.Dirs >> (face ^ 1) & 1) == 0 && ChunkVisibility.Connected(set, node.Entry, face))
                    Step(node.At, face, node.Dirs);
        }
        escaped = left;
        return seen;
    }

    [Theory]
    [InlineData(1, 0, 0, 0)]
    [InlineData(2, -40, 7, 900)]
    [InlineData(3, 31, -33, -64)]
    public void TheWalkReachesWhatTheChunkTableSays(int seed, int camX, int camY, int camZ)
    {
        var rng = new Random(seed);
        var map = new ChunkMap();
        var chunks = new List<Chunk>();
        // Random symmetric sets, some chunks missing or unmeshed; and chunks a whole window away left behind by a teleport,
        // which share their cells with the near ones and must read as nothing there
        void Fill(int dx, int radius, double loaded)
        {
            for (var x = -radius; x <= radius; x++)
            for (var y = -radius; y <= radius; y++)
            for (var z = -radius; z <= radius; z++)
            {
                if (rng.NextDouble() > loaded) continue;
                var at = new Vector3(camX + dx + x, camY + y, camZ + z);
                var chunk = new Chunk(null!, at, generateBlockData: false) { IsBlockDataReady = true };
                map[at] = chunk;
                chunks.Add(chunk);
                if (rng.NextDouble() < 0.02) continue;
                var set = 0UL;
                for (var a = 0; a < ChunkVisibility.Faces; a++)
                for (var b = a; b < ChunkVisibility.Faces; b++)
                    if (rng.NextDouble() < 0.3)
                        set |= 1UL << (a * ChunkVisibility.Faces + b) | 1UL << (b * ChunkVisibility.Faces + a);
                chunk.UpdateMesh(new ChunkMeshData([], [], [], [], false) { Visibility = set }, null, null);
            }
        }
        Fill(MeshedChunkWindow.Side, 3, 1);
        Fill(0, 9, 0.97);
        // Some of them unload again, freeing only the cells they still own
        for (var i = 0; i < chunks.Count; i += 5) map.TryRemove(chunks[i].Position, out _);

        var graph = new ChunkVisibilityGraph(map);
        graph.Update((new Vector3(camX, camY, camZ) + new Vector3(0.5f)) * Chunk.Size, 1, 1);

        var expected = ReachedByTheTable(map, (camX, camY, camZ), out var escaped);
        Assert.Equal(escaped, graph.SeesBeyondLoaded);
        foreach (var chunk in chunks)
        {
            var at = ((int)chunk.Position.X, (int)chunk.Position.Y, (int)chunk.Position.Z);
            if ((chunk.Position - new Vector3(camX, camY, camZ)).Length() <= StreamingConfig.ChunkRadius)
                Assert.Equal(expected.Contains(at), graph.Sees(chunk));
        }
    }

    // Flat terrain at Height in every column
    private sealed class FlatColumns(int height) : IColumnSource
    {
        public bool IsReady(int chunkX, int chunkZ) => true;

        public bool TryGet(int chunkX, int chunkZ, out ColumnTerrain terrain)
        {
            var heights = new int[Chunk.Size * Chunk.Size];
            Array.Fill(heights, height);
            terrain = new ColumnTerrain(heights, new int[Chunk.Size * Chunk.Size], 0.5f, 0.5f);
            return true;
        }
    }

    private static void Mesh(Chunk chunk, bool skyLight) =>
        chunk.UpdateMesh(new ChunkMeshData([], [], [], [], false)
            { Visibility = ChunkVisibility.Compute(chunk.Storage), HasSkyLight = skyLight }, null, null);

    [Fact]
    public void AViewOfSunlessRockDeepUnderTheTerrainSeesNoSkyAndALitChunkOrAShallowFrontierDoes()
    {
        var map = new ChunkMap();
        // Deep under terrain at y 64: the camera's chunk and its six neighbors, solid, meshed, no sky light
        const int deep = -10;
        Mesh(Solid(map, 0, deep, 0), skyLight: false);
        foreach (var (x, y, z) in new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) })
            Mesh(Solid(map, x, deep + y, z), skyLight: false);
        var graph = new ChunkVisibilityGraph(map);
        var eye = new Vector3(8f, deep * Chunk.Size + 8f, 8f);
        var terrain = new FlatColumns(64);

        graph.Update(eye, 1, 1, terrain);
        Assert.False(graph.SeesSky, "a walk sealed in sunless rock was said to see sky");

        // A reached chunk whose flood lit a cell with sun sees sky
        Mesh(Solid(map, 1, deep, 0), skyLight: true);
        graph.Update(eye, 1, 2, terrain);
        Assert.True(graph.SeesSky);
        Mesh(Solid(map, 1, deep, 0), skyLight: false);

        // An unmeshed neighbor is open, so the walk runs on through the unloaded space past it, judged by the terrain
        // estimate: all of it far under a high terrain stays sunless, while the same space under the y 64 terrain
        // comes within sun's reach of it, and unknown terrain may always see sky
        Solid(map, 0, deep + 1, 0);
        graph.Update(eye, 1, 3, new FlatColumns(100_000));
        Assert.False(graph.SeesSky, "space far under the terrain was said to see sky");
        graph.Update(eye, 1, 4, terrain);
        Assert.True(graph.SeesSky, "open space reaching up to the terrain was said to stay sunless");
        graph.Update(eye, 1, 5);
        Assert.True(graph.SeesSky, "with no terrain known the walk must assume sky");
    }

    [Fact]
    public void OnlyAWalkThatLeavesTheMeshedChunksSeesBeyondThem()
    {
        var map = new ChunkMap();
        // The camera's chunk and all six neighbors solid and meshed: the walk ends at the neighbors
        Mesh(Solid(map, 0, 0, 0));
        foreach (var (x, y, z) in new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) })
            Mesh(Solid(map, x, y, z));
        var graph = new ChunkVisibilityGraph(map);
        graph.Update(new Vector3(8f, 8f, 8f), 1, 1);
        Assert.False(graph.SeesBeyondLoaded, "a walk sealed in meshed rock was said to see past it");

        // A neighbor not meshed yet counts as open: the far terrain may show through it
        var hole = Solid(map, 0, 1, 0);
        graph.Update(new Vector3(8f, 8f, 8f), 1, 2);
        Assert.True(graph.SeesBeyondLoaded, "a walk through an unmeshed chunk was said to stay sealed");

        Mesh(hole);
        graph.Update(new Vector3(8f, 8f, 8f), 1, 3);
        Assert.False(graph.SeesBeyondLoaded);
    }
}
