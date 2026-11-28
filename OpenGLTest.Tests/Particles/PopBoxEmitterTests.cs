using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;
using VoxelEngine.Particles;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Particles;

public sealed class PopBoxEmitterTests
{
    private static readonly ushort[] Tiles = [10, 11, 12, 13, 14, 15];

    private static (List<Vertex> Verts, List<ushort> Indices) Emit(BlockHitbox grown, BlockHitbox crop)
    {
        var verts = new List<Vertex>();
        var indices = new List<ushort>();
        ushort offset = 0;
        PopBoxEmitter.EmitBox(verts, indices, ref offset, grown, crop, Vector3.Zero, Tiles);
        return (verts, indices);
    }

    [Fact]
    public void OnlyRenderersThePopCanCopyEverPop()
    {
        TestContent.EnsureLoaded();
        BlockType Block(string name) => BlockType.ById[ContentRegistry.RequireBlock(name).Id]!;
        // A plain block pops when mined and when placed; a pebble pile (its own emitter) never
        Assert.True(PopBoxEmitter.CanPop(Block("stone"), placing: false));
        Assert.True(PopBoxEmitter.CanPop(Block("stone"), placing: true));
        Assert.False(PopBoxEmitter.CanPop(Block("stone_pebble_pile"), placing: false));
        // The quern draws its plate and handle as an entity: hitting it shows the cracks, never a popped box
        Assert.False(PopBoxEmitter.CanPop(BlockType.ById[ContentRegistry.RequireBlock("quern").Id], placing: false));
        Assert.False(PopBoxEmitter.CanPop(null, placing: false));
    }

    [Fact]
    public void OneBoxEmitsSixQuadsWithChunkWinding()
    {
        var (verts, indices) = Emit(BlockHitbox.FullCube, BlockHitbox.FullCube);
        Assert.Equal(24, verts.Count);
        Assert.Equal(36, indices.Count);
        for (var q = 0; q < 6; q++)
        {
            var b = (ushort)(q * 4);
            var o = q * 6;
            Assert.Equal(new ushort[] { b, (ushort)(b + 1), (ushort)(b + 2), b, (ushort)(b + 2), (ushort)(b + 3) },
                indices.GetRange(o, 6));
        }
    }

    [Fact]
    public void FullCubeBoxSamplesWholeTiles()
    {
        var (verts, _) = Emit(BlockHitbox.FullCube, BlockHitbox.FullCube);
        for (var face = 0; face < 6; face++)
            for (var c = 0; c < 4; c++)
            {
                var v = verts[face * 4 + c];
                Assert.Equal(Tiles[face], v.Layer);
                Assert.Equal(face, v.Normal & 7);
            }
        foreach (var v in verts)
        {
            Assert.True(v.Uv.X is >= 0f and <= 1f);
            Assert.True(v.Uv.Y is >= 0f and <= 1f);
        }
        var xs = new List<float>();
        var ys = new List<float>();
        foreach (var v in verts)
        {
            xs.Add(v.Uv.X);
            ys.Add(v.Uv.Y);
        }
        Assert.Equal(0f, xs.Min(), 5);
        Assert.Equal(1f, xs.Max(), 5);
        Assert.Equal(0f, ys.Min(), 5);
        Assert.Equal(1f, ys.Max(), 5);
    }

    [Fact]
    public void SlabSidesCropToTheirHeightAtFullWidth()
    {
        var slab = new BlockHitbox(new Vector3(0f, 0f, 0f), new Vector3(1f, 0.25f, 1f));
        var (verts, _) = Emit(slab, slab);
        for (var face = 0; face < 4; face++)
        {
            var u0 = float.MaxValue;
            var u1 = float.MinValue;
            var v0 = float.MaxValue;
            var v1 = float.MinValue;
            for (var c = 0; c < 4; c++)
            {
                var uv = verts[face * 4 + c].Uv;
                u0 = MathF.Min(u0, uv.X);
                u1 = MathF.Max(u1, uv.X);
                v0 = MathF.Min(v0, uv.Y);
                v1 = MathF.Max(v1, uv.Y);
            }
            Assert.Equal(0f, u0, 5);
            Assert.Equal(1f, u1, 5);
            Assert.Equal(0.25f, v1 - v0, 5);
        }
    }

    [Fact]
    public void RaisedSlabAnchorsItsStripAtItsHeight()
    {
        var slab = new BlockHitbox(new Vector3(0f, 0.5f, 0f), new Vector3(1f, 0.75f, 1f));
        var (verts, _) = Emit(slab, slab);
        var v0 = float.MaxValue;
        var v1 = float.MinValue;
        for (var c = 0; c < 4; c++)
        {
            var uv = verts[c].Uv;
            v0 = MathF.Min(v0, uv.Y);
            v1 = MathF.Max(v1, uv.Y);
        }
        Assert.Equal(0.25f, v0, 5);
        Assert.Equal(0.5f, v1, 5);
    }

    [Fact]
    public void SlabTopKeepsItsFullFootprint()
    {
        var slab = new BlockHitbox(new Vector3(0f, 0f, 0f), new Vector3(1f, 0.25f, 1f));
        var (verts, _) = Emit(slab, slab);
        var u0 = float.MaxValue;
        var u1 = float.MinValue;
        var v0 = float.MaxValue;
        var v1 = float.MinValue;
        for (var c = 0; c < 4; c++)
        {
            var uv = verts[4 * 4 + c].Uv;
            u0 = MathF.Min(u0, uv.X);
            u1 = MathF.Max(u1, uv.X);
            v0 = MathF.Min(v0, uv.Y);
            v1 = MathF.Max(v1, uv.Y);
        }
        Assert.Equal(0f, u0, 5);
        Assert.Equal(1f, u1, 5);
        Assert.Equal(0f, v0, 5);
        Assert.Equal(1f, v1, 5);
    }

    [Fact]
    public void PositionsFollowTheGrownBoxAtTheBlockOrigin()
    {
        var crop = new BlockHitbox(new Vector3(0f, 0f, 0f), new Vector3(1f, 0.25f, 1f));
        var grown = new BlockHitbox(new Vector3(-0.05f, -0.05f, -0.05f), new Vector3(1.05f, 0.3f, 1.05f));
        var origin = new Vector3(3f, 41f, -7f);
        var verts = new List<Vertex>();
        var indices = new List<ushort>();
        ushort offset = 0;
        PopBoxEmitter.EmitBox(verts, indices, ref offset, grown, crop, origin, Tiles);
        var lo = new Vector3(float.MaxValue);
        var hi = new Vector3(float.MinValue);
        foreach (var v in verts)
        {
            lo = Vector3.Min(lo, v.Position);
            hi = Vector3.Max(hi, v.Position);
        }
        Assert.Equal(origin + grown.Min, lo);
        Assert.Equal(origin + grown.Max, hi);
    }

    [Fact]
    public void PopVertsStayFullBrightAndUnswayedLikeDrops()
    {
        var (verts, _) = Emit(BlockHitbox.FullCube, BlockHitbox.FullCube);
        foreach (var v in verts)
        {
            Assert.Equal(255, v.Sun);
            Assert.Equal(0, v.Block);
            Assert.False(v.IsSwaying);
            var r = (byte)(v.PackedColor & 0xFFu);
            var g = (byte)((v.PackedColor >> 8) & 0xFFu);
            var b = (byte)((v.PackedColor >> 16) & 0xFFu);
            var a = (byte)((v.PackedColor >> 24) & 0xFFu);
            Assert.Equal(r, g);
            Assert.Equal(r, b);
            Assert.Equal(255, a);
        }
    }

    [Fact]
    public void FacesKeepDirectionalShading()
    {
        var (verts, _) = Emit(BlockHitbox.FullCube, BlockHitbox.FullCube);
        byte TopShade(int c) => (byte)(verts[4 * 4 + c].PackedColor & 0xFFu);
        byte SideShade(int c) => (byte)(verts[c].PackedColor & 0xFFu);
        for (var c = 0; c < 4; c++)
        {
            Assert.Equal(TopShade(0), TopShade(c));
            Assert.Equal(SideShade(0), SideShade(c));
            Assert.True(TopShade(c) > SideShade(c));
        }
    }

    [Fact]
    public void SecondBoxContinuesTheIndexRun()
    {
        var verts = new List<Vertex>();
        var indices = new List<ushort>();
        ushort offset = 0;
        var slab = new BlockHitbox(new Vector3(0f, 0f, 0f), new Vector3(1f, 0.25f, 1f));
        PopBoxEmitter.EmitBox(verts, indices, ref offset, slab, slab, Vector3.Zero, Tiles);
        PopBoxEmitter.EmitBox(verts, indices, ref offset, slab, slab, Vector3.One, Tiles);
        Assert.Equal(48, verts.Count);
        Assert.Equal(72, indices.Count);
        Assert.Equal((ushort)24, indices[36]);
        Assert.Equal(verts[0].Position + Vector3.One, verts[24].Position);
    }

    /// <summary>
    /// The pop copies the chunk mesh: every popping model block (bar the per-face biome-tinted ones the box pop
    /// reproduces) pops in every state as exactly the model the mesher draws for that state, so no block made of
    /// several tiles or parts (a fleshing beam, a tanning vat, a crossed plant) can pop as boxes wearing one tile.
    /// </summary>
    [Fact]
    public void EveryModelBlockPopsAsTheModelTheMeshDrawsInEveryState()
    {
        TestContent.EnsureLoaded();
        var checkedAny = false;
        foreach (var type in BlockType.ById)
        {
            if (!PopBoxEmitter.CanPop(type, placing: false)
                || type is not { Renderer: BlockRenderer.Model, BiomeTint: null, BakedModel.Quads.Length: > 0 })
                continue;
            for (var state = 0; state < 256; state++)
            {
                var drawn = type.ModelForState((byte)state);
                if (drawn is not { Quads.Length: > 0 }) continue;
                Assert.Same(drawn, PopBoxEmitter.PopModel(type, (byte)state));
                checkedAny = true;
            }
        }
        Assert.True(checkedAny);
    }

    /// <summary>
    /// The pop is a copy of the chunk mesh, whatever renderer draws the block: every block that pops, standing alone
    /// in each state it is placed with, pops (<see cref="PopBoxEmitter.EmitPop"/>, the function the renderer streams)
    /// wearing on every side exactly the tiles the real chunk mesher draws there. A new partial-block renderer that
    /// dresses its boxes some other way than its <c>FaceTiles</c> fails here, instead of popping its end grain on every
    /// side in game (the support beam did).
    /// </summary>
    [Fact]
    public void EveryPoppableBlockPopsWearingTheTilesItsChunkMeshShows()
    {
        TestContent.EnsureLoaded();
        var cells = new List<(ushort Id, byte State)>();
        foreach (var type in BlockType.ById)
        {
            if (type == null || !PopBoxEmitter.CanPop(type, placing: false)) continue;
            byte[] states = type.Renderer == BlockRenderer.TreeWood
                ? [WoodState.Detached, WoodState.LyingX, WoodState.LyingZ]
                : [0, 1, 2, 3, 4, 5, 6, 7];
            foreach (var state in states)
                cells.Add((type.Id, state));
        }

        // Each block alone in a cell with air on all six sides (every other cell), so nothing culls or connects
        const int stride = 2;
        const int perChunk = Chunk.Size / stride * (Chunk.Size / stride) * (Chunk.Size / stride);
        var failures = new List<string>();
        var compared = 0;
        for (var start = 0; start < cells.Count; start += perChunk)
        {
            var (manager, center) = MeshTestWorld.WalledArea();
            var placed = new Dictionary<(int, int, int), (ushort Id, byte State)>();
            for (var i = 0; i < perChunk && start + i < cells.Count; i++)
            {
                var n = i;
                var x = n % (Chunk.Size / stride) * stride;
                n /= Chunk.Size / stride;
                var y = n % (Chunk.Size / stride) * stride;
                var z = n / (Chunk.Size / stride) * stride;
                center.SetBlockRaw(x, y, z, cells[start + i].Id, cells[start + i].State);
                placed[(x, y, z)] = cells[start + i];
            }

            var mesh = center.GenerateMeshData(manager)!;
            var meshTiles = new Dictionary<(int, int, int), HashSet<(int Face, ushort Tile)>>();
            CollectTiles(mesh.Vertices, meshTiles);
            CollectTiles(mesh.TranslucentVertices, meshTiles);

            foreach (var (cell, (id, state)) in placed)
            {
                // Drawn by another pass (a chest), or by nothing in this state: there is no mesh to copy
                if (!meshTiles.TryGetValue(cell, out var drawn)) continue;
                var type = BlockType.ById[id]!;
                var (x, y, z) = cell;
                var verts = new List<Vertex>();
                var indices = new List<ushort>();
                ushort offset = 0;
                PopBoxEmitter.EmitPop(verts, indices, ref offset, type, state, BlockShape.BoxesAt(id, manager, x, y, z),
                    0f, new Vector3(x, y, z));
                var popped = new Dictionary<(int, int, int), HashSet<(int Face, ushort Tile)>>();
                CollectTiles(verts, popped);
                var pop = popped.GetValueOrDefault(cell) ?? [];
                compared++;
                for (var face = 0; face < 6; face++)
                {
                    // A leaf fringe's fins are a hashed decoration reaching past the cell that the chunk mesh keeps
                    // drawing around the pop, so the pop does not copy them
                    var want = drawn.Where(t => t.Face == face && !(type.HasFringe && t.Tile == type.FringeTile))
                        .Select(t => t.Tile).Order().ToArray();
                    // A face the mesher leaves out (snow's bottom, resting on the ground) is hidden either way
                    if (want.Length == 0) continue;
                    var got = pop.Where(t => t.Face == face).Select(t => t.Tile).Order().ToArray();
                    if (!want.SequenceEqual(got))
                        failures.Add($"{type.Name} state {state} face {face}: mesh [{string.Join(",", want)}] pop [{string.Join(",", got)}]");
                }
            }
        }

        Assert.True(compared > 0);
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    // The (face, tile) pairs of every quad, keyed by the cell its center lies in
    private static void CollectTiles(List<Vertex> vertices, Dictionary<(int, int, int), HashSet<(int Face, ushort Tile)>> into)
    {
        for (var q = 0; q + 3 < vertices.Count; q += 4)
        {
            // Nudged inward, so a face on the cell's boundary counts for its own cell
            var face = vertices[q].Normal & 7;
            var mid = (vertices[q].Position + vertices[q + 1].Position + vertices[q + 2].Position + vertices[q + 3].Position) * 0.25f
                      - Chunk.CubeFaces[face].normal * 0.01f;
            var cell = ((int)MathF.Floor(mid.X), (int)MathF.Floor(mid.Y), (int)MathF.Floor(mid.Z));
            if (!into.TryGetValue(cell, out var set)) into[cell] = set = [];
            set.Add((face, vertices[q].Layer));
        }
    }

    /// <summary>A model pop grows every axis by the same absolute amount, so a short block jumps as far as it widens,
    /// and a flat axis stays flat.</summary>
    [Fact]
    public void AModelPopGrowsEveryAxisByTheSameAmount()
    {
        TestContent.EnsureLoaded();
        foreach (var name in new[] { "cobblestone_slab", "tall_grass" })
        {
            var model = ContentRegistry.RequireBlock(name).BakedModel!;
            var (restMin, restMax) = Bounds(EmitModel(model, 0f));
            var (min, max) = Bounds(EmitModel(model, 0.2f));
            var rest = restMax - restMin;
            var growth = max - min - rest;
            float[] restSize = [rest.X, rest.Y, rest.Z], grown = [growth.X, growth.Y, growth.Z];
            for (var axis = 0; axis < 3; axis++)
                Assert.Equal(restSize[axis] > 1e-4f ? 0.2f : 0f, grown[axis], 3);
        }
    }

    private static List<Vertex> EmitModel(VoxelEngine.Content.Models.BakedModel model, float grow)
    {
        var verts = new List<Vertex>();
        var indices = new List<ushort>();
        ushort offset = 0;
        PopBoxEmitter.EmitModel(verts, indices, ref offset, model, grow, Vector3.Zero);
        return verts;
    }

    private static (Vector3 Min, Vector3 Max) Bounds(List<Vertex> verts) =>
        (verts.Aggregate(new Vector3(float.MaxValue), (m, v) => Vector3.Min(m, v.Position)),
            verts.Aggregate(new Vector3(float.MinValue), (m, v) => Vector3.Max(m, v.Position)));

    /// <summary>A modelTint plant's model pop flags every quad tinted, so the per-draw field colors its gray tile.</summary>
    [Fact]
    public void AModelTintedPlantsModelPopIsTintedOnEveryQuad()
    {
        TestContent.EnsureLoaded();
        var plant = ContentRegistry.RequireBlock("tall_grass");
        Assert.NotNull(plant.ModelBiomeTint);
        var verts = new List<Vertex>();
        var indices = new List<ushort>();
        ushort offset = 0;
        PopBoxEmitter.EmitModel(verts, indices, ref offset, plant.BakedModel!, 0.1f, Vector3.Zero, tinted: true);
        Assert.NotEmpty(verts);
        Assert.All(verts, v => Assert.True(v.IsBiomeTinted));
    }
}
