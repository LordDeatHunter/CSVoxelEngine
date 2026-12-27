using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Culling;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.Rendering.Geometry;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Culling;

/// <summary>
/// The flat rows the chunk passes cull from say of every renderable chunk what the chunk itself says, whatever joined, left
/// or remeshed before, and a chunk's fade-in runs once at real speed however often it leaves and rejoins the list.
/// </summary>
public sealed class ChunkCullTableTests
{
    public ChunkCullTableTests() => TestContent.EnsureLoaded();

    // A chunk's slices come from the GL pools, which a headless test has none of
    private static void SetOpaque(Chunk chunk, bool mesh) =>
        typeof(Chunk).GetProperty(nameof(Chunk.OpaqueSlice))!.SetValue(chunk, mesh ? default(GeometrySlice) : null);

    private static List<Chunk> Kept(ChunkCullTable table, FrustumLanes planes, int flags)
    {
        var kept = new List<Chunk>();
        for (var i = 0; i < table.Count; i += ChunkCullTable.Lanes)
        {
            var (x, y, z) = table.Corners(i);
            for (var rows = table.Rows(i, planes.Intersects(x, y, z), flags); rows != 0; rows &= rows - 1)
                kept.Add(table.Chunks[i + BitOperations.TrailingZeroCount(rows)]);
        }

        return kept;
    }

    [Fact]
    public void TheRowsFollowTheRenderableChunksThroughEveryChange()
    {
        var rng = new Random(5);
        var lists = new ChunkRenderLists();
        var chunks = new List<Chunk>();
        for (var i = 0; i < 1500; i++)
        {
            var at = new Vector3(rng.Next(-20, 20), rng.Next(-9, 9), rng.Next(-20, 20));
            chunks.Add(new Chunk(null!, at, generateBlockData: false) { SurfaceMinY = rng.Next(-40, 40) });
        }

        for (var step = 0; step < 8000; step++)
        {
            var chunk = chunks[rng.Next(chunks.Count)];
            SetOpaque(chunk, rng.NextDouble() < 0.7);
            lists.SyncRenderable(chunk);
        }

        var projection = Matrix4x4.CreatePerspectiveFieldOfView(1.2f, 1.6f, 0.2f, 400f);
        for (var view = 0; view < 20; view++)
        {
            var eye = new Vector3(rng.Next(-99, 99) + 0.3f, rng.Next(-99, 99) + 0.6f, rng.Next(-99, 99) + 0.1f);
            var look = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, 0.7f);
            var frustum = new Frustum(Matrix4x4.CreateLookAt(eye, eye + look, Vector3.UnitY) * projection);
            var expected = lists.Renderable.Where(c => frustum.IntersectsAABB(c.WorldMin, c.WorldMax)).ToList();

            Assert.Equal(expected, Kept(lists.CullTable, new FrustumLanes(frustum, Chunk.Size), ChunkCullTable.Opaque));
            // Grown, as for plants leaning out of their chunk
            var margin = new Vector3(1.6f);
            Assert.Equal(lists.Renderable.Where(c => frustum.IntersectsAABB(c.WorldMin - margin, c.WorldMax + margin)),
                Kept(lists.CullTable, new FrustumLanes(frustum, Chunk.Size, margin.X), ChunkCullTable.Opaque));
            Assert.Equal(expected.Where(ChunkCullTable.MayCast),
                Kept(lists.CullTable, new FrustumLanes(frustum, Chunk.Size), ChunkCullTable.Casts));
        }

        for (var row = 0; row < lists.CullTable.Count; row++)
        {
            var at = lists.Renderable[row].Position;
            Assert.Equal(MeshedChunkWindow.CellOf((int)at.X, (int)at.Y, (int)at.Z), lists.CullTable.CellAt(row));
        }
    }

    [Fact]
    public void AFadeRunsAtRealSpeedToItsEndAndPausesWhileTheChunkHasNothingToDraw()
    {
        var lists = new ChunkRenderLists();
        var map = new ChunkMap();
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        map[Vector3.Zero] = chunk;
        chunk.UpdateMesh(new ChunkMeshData([], [], [], [], false), null, null);
        void Show(bool mesh)
        {
            SetOpaque(chunk, mesh);
            lists.SyncRenderable(chunk);
        }

        const double step = Chunk.MAX_LIFETIME / 8;
        lists.AdvanceFades(step);
        Assert.Equal(0, chunk.lifetime);

        // Emptied and drawn again within one frame: still one fade, not two
        Show(true);
        Show(false);
        Show(true);
        lists.AdvanceFades(step);
        Assert.Equal(step, chunk.lifetime, 9);

        Show(false);
        lists.AdvanceFades(step);
        Assert.Equal(step, chunk.lifetime, 9);

        Show(true);
        map.Meshed.Set(chunk);
        map.Meshed.ForgetChangedColumns();
        Assert.False(map.Meshed.IsShownInFull(0, 0, 0));
        for (var i = 0; i < 8; i++) lists.AdvanceFades(step);
        Assert.True(chunk.lifetime >= Chunk.MAX_LIFETIME);

        // The end of a fade is no mesh event, so the LOD cover hears of it through the window
        Assert.True(map.Meshed.IsShownInFull(0, 0, 0));
        Assert.True(map.Meshed.ChangedWithin(0, 0, 4));
        Assert.False(map.Meshed.ChangedWithin(4, 0, 4));
    }
}
