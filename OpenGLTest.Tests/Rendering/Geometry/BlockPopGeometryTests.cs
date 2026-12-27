using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;
using VoxelEngine.Interaction;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Rendering.Geometry;

/// <summary>
/// The mining and placement pop is the popping cell's own chunk geometry, grown: at rest it is exactly what the chunk
/// mesher draws for that cell, whatever renderer draws the block and whatever its neighbors connect, so a block can
/// never pop wearing another tile, shape or facing than the world shows.
/// </summary>
public sealed class BlockPopGeometryTests
{
    public BlockPopGeometryTests() => TestContent.EnsureLoaded();

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    /// <summary>
    /// Every block that pops, alone in a cell in each of a spread of states, pops at rest as exactly the quads the chunk
    /// mesh draws for that cell (when it draws any): positions, UVs, tiles, face, shade and tint, sway and water flags. Only the vertex
    /// light differs (the pop is lit per draw).
    /// </summary>
    [Fact]
    public void EveryBlocksPopAtRestIsItsCellsChunkMesh()
    {
        var cells = new List<(ushort Id, byte State)>();
        foreach (var type in BlockType.ById)
        {
            if (type == null || type.Id == BlockType.Air || !BlockPopGeometry.CanPop(type, placing: false)) continue;
            // A block with moving parts is ABlockAnotherPassDrawsPopsAsItsStaticModel's: its chunk mesh lacks them
            if (type.BakedModel is { Parts.Length: > 0 }) continue;
            // The chunk mesh draws a wheel's cell as the water in it: AWheelPopsWholeFromAnyOfItsCells
            if (WheelShape.IsWheelCell(type.Id)) continue;
            foreach (var state in StatesOf(type))
                cells.Add((type.Id, state));
        }

        // Each block alone with air on all six sides, so nothing culls or connects, and far enough apart that a crystal's
        // spikes stay nearest to their own cell
        const int stride = 4;
        const int perAxis = Chunk.Size / stride;
        var compared = 0;
        var failures = new List<string>();
        for (var start = 0; start < cells.Count; start += perAxis * perAxis * perAxis)
        {
            var (manager, center) = MeshTestWorld.WalledArea();
            var placed = new List<(int X, int Y, int Z, ushort Id, byte State)>();
            for (var i = 0; i < perAxis * perAxis * perAxis && start + i < cells.Count; i++)
            {
                var (x, y, z) = (i % perAxis * stride, i / perAxis % perAxis * stride, i / (perAxis * perAxis) * stride);
                center.SetBlockRaw(x, y, z, cells[start + i].Id, cells[start + i].State);
                placed.Add((x, y, z, cells[start + i].Id, cells[start + i].State));
            }

            var mesh = center.GenerateMeshData(manager, greedy: false)!;
            var meshed = ByNearestCell(placed.Select(p => new Vector3(p.X, p.Y, p.Z)).ToList(),
                mesh.Vertices.Concat(mesh.TranslucentVertices).ToList());

            var pop = new BlockPopGeometry();
            foreach (var (x, y, z, id, state) in placed)
            {
                var cell = new Vector3(x, y, z);
                // A cell another pass draws (a chest) is ABlockAnotherPassDrawsPopsAsItsStaticModel's
                if (meshed.GetValueOrDefault(cell) is not { } want) continue;
                List<Vertex> got = pop.TryBuild(manager, cell, id, 0f) ? [.. pop.Vertices] : [];
                compared++;
                if (Mismatch(want, got) is { } why)
                    failures.Add($"{BlockType.ById[id]!.Name} state {state}: {why}");
            }
        }

        Assert.True(compared > 0);
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    /// <summary>A popping cell takes its neighbors as the chunk mesh does: a post with a beam running into its side
    /// pops with the stub the world draws toward that beam, and a stone block pops without the face it hides.</summary>
    [Fact]
    public void APopShowsTheNeighborConnectionsAndCullingItsChunkMeshShows()
    {
        var beam = Block("oak_support_beam");
        var stone = Block("stone");
        var (manager, center) = MeshTestWorld.WalledArea();
        var post = new Vector3(4, 4, 4);
        center.SetBlockRaw(4, 4, 4, beam, Placement.UprightHollow);
        center.SetBlockRaw(8, 4, 4, beam, Placement.UprightHollow);
        center.SetBlockRaw(5, 4, 4, beam, 2);
        center.SetBlockRaw(4, 8, 4, stone, 0);
        center.SetBlockRaw(4, 7, 4, stone, 0);

        var pop = new BlockPopGeometry();
        Assert.True(pop.TryBuild(manager, new Vector3(8, 4, 4), beam, 0f));
        var lonePost = pop.Vertices.Count;
        Assert.True(pop.TryBuild(manager, post, beam, 0f));
        Assert.True(pop.Vertices.Count > lonePost, "the joined post popped without its stub toward the beam");
        Assert.True(pop.Vertices.Max(v => v.Position.X) > post.X + 0.75f + 1e-4f, "the stub does not reach the beam");

        // The upper stone sits on the lower one: neither pops the face they share
        Assert.True(pop.TryBuild(manager, new Vector3(4, 8, 4), stone, 0f));
        Assert.DoesNotContain(pop.Vertices, v => (v.Normal & 7) == 5);

        var mesh = center.GenerateMeshData(manager, greedy: false)!;
        var cells = new List<Vector3> { post, new(8, 4, 4), new(5, 4, 4), new(4, 8, 4), new(4, 7, 4) };
        var meshed = ByNearestCell(cells, mesh.Vertices);
        Assert.True(pop.TryBuild(manager, post, beam, 0f));
        Assert.Null(Mismatch(meshed[post], [.. pop.Vertices]));
    }

    /// <summary>
    /// A block of two cells (a door, a workbench, a sarcophagus) is hit, outlined and popped as the one object it is:
    /// whichever half is aimed at, the pop is both cells' chunk geometry, the boxes that draw the outline and the cracks
    /// span both cells, and the two halves give the same whole. A half whose other half is gone stands alone again.
    /// </summary>
    [Fact]
    public void ATwoCellBlockPopsAndIsOutlinedAsOneFromEitherHalf()
    {
        var checkedPairs = 0;
        foreach (var type in BlockType.ById)
        {
            if (type == null || !BlockPopGeometry.CanPop(type, placing: false)) continue;
            if (type.BakedModel is { Parts.Length: > 0 }) continue;
            for (byte facing = 0; facing < 4; facing++)
            {
                var first = new Vector3(6, 6, 6);
                if (!TallBlock.TryGetPartner(type.Id, facing, first, out var second, out var secondId)) continue;
                if (BlockType.ById[secondId] is not { } other || !BlockPopGeometry.CanPop(other, placing: false)) continue;
                var (manager, center) = MeshTestWorld.WalledArea();
                center.SetBlockRaw(6, 6, 6, type.Id, facing);
                center.SetBlockRaw((int)second.X, (int)second.Y, (int)second.Z, secondId, facing);
                var mesh = center.GenerateMeshData(manager, greedy: false)!;
                var drawn = mesh.Vertices.Concat(mesh.TranslucentVertices).ToList();
                if (drawn.Count == 0) continue;

                var pop = new BlockPopGeometry();
                Assert.True(pop.TryBuild(manager, first, type.Id, 0f), type.Name);
                var fromFirst = pop.Vertices.Select(v => v.Position).ToList();
                Assert.True(pop.TryBuild(manager, second, secondId, 0f), other.Name);
                var fromSecond = pop.Vertices.Select(v => v.Position).ToList();

                Assert.Equal(drawn.Count, fromFirst.Count);
                Assert.Equal(drawn.Count, fromSecond.Count);
                foreach (var vertex in drawn)
                {
                    Assert.Contains(fromFirst, p => Vector3.DistanceSquared(p, vertex.Position) < 1e-6f);
                    Assert.Contains(fromSecond, p => Vector3.DistanceSquared(p, vertex.Position) < 1e-6f);
                }

                var boxesFromFirst = WholeBlock.BoxesAt(manager, type.Id, 6, 6, 6);
                var boxesFromSecond = WholeBlock.BoxesAt(manager, secondId, (int)second.X, (int)second.Y, (int)second.Z);
                Assert.Equal(boxesFromFirst.Length, boxesFromSecond.Length);
                Assert.Equal(Bounds(boxesFromFirst, first), Bounds(boxesFromSecond, second));
                Assert.Contains(boxesFromFirst, box => Vector3Utils.Floor(box.Center) == second - first);

                // Without its other half a half is outlined and popped alone
                center.SetBlockRaw((int)second.X, (int)second.Y, (int)second.Z, BlockType.Air, 0);
                Assert.True(boxesFromFirst.Length > WholeBlock.BoxesAt(manager, type.Id, 6, 6, 6).Length, type.Name);
                Assert.True(pop.TryBuild(manager, first, type.Id, 0f));
                Assert.True(pop.Vertices.Count < drawn.Count, type.Name);
                checkedPairs++;
            }
        }

        Assert.True(checkedPairs > 0, "no two-cell block was checked");
    }

    /// <summary>A big wheel is popped as the one object it is: every one of its cells, dry or holding water, pops the same
    /// whole wheel in the same place, and a rim cell whose hub is gone pops nothing.</summary>
    [Fact]
    public void AWheelPopsWholeFromAnyOfItsCells()
    {
        var hubId = Block("water_wheel");
        foreach (var state in new byte[] { 0, 2, 4 })
        {
            var (manager, center) = MeshTestWorld.WalledArea();
            var rim = TestWheels.Raise(center, (6, 6, 6), state, inWater: true);
            var pop = new BlockPopGeometry();
            Assert.True(pop.TryBuild(manager, new Vector3(6, 6, 6), hubId, 0f));
            var whole = pop.Vertices.Select(v => v.Position).ToList();

            foreach (var ((x, y, z), _) in rim)
            {
                Assert.True(pop.TryBuild(manager, new Vector3(x, y, z), center.GetLocalBlock(x, y, z), 0f));
                Assert.Equal(whole.Count, pop.Vertices.Count);
                for (var i = 0; i < whole.Count; i++)
                    Assert.True(Vector3.Distance(whole[i], pop.Vertices[i].Position) < 1e-3f);
            }

            center.SetBlockRaw(6, 6, 6, BlockType.Air, 0);
            foreach (var ((x, y, z), _) in rim)
                Assert.False(pop.TryBuild(manager, new Vector3(x, y, z), center.GetLocalBlock(x, y, z), 0f));
        }
    }

    private static (Vector3 Min, Vector3 Max) Bounds(BlockHitbox[] boxes, Vector3 cell)
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var box in boxes)
        {
            min = Vector3.Min(min, box.Min + cell);
            max = Vector3.Max(max, box.Max + cell);
        }
        return (min, max);
    }

    /// <summary>The pop draws nothing for a cell that holds another block now, or one nothing draws as a block.</summary>
    [Fact]
    public void APopNeedsTheCellToStillHoldItsBlockAndToDrawSomething()
    {
        var stone = Block("stone");
        var (manager, center) = MeshTestWorld.WalledArea();
        center.SetBlockRaw(3, 3, 3, stone, 0);
        center.SetBlockRaw(9, 3, 3, Block("ingot_pile"), 0);
        var pop = new BlockPopGeometry();
        Assert.False(pop.TryBuild(manager, new Vector3(3, 3, 3), Block("dirt"), 0.1f));
        Assert.False(pop.TryBuild(manager, new Vector3(6, 6, 6), BlockType.Air, 0.1f));
        Assert.True(pop.TryBuild(manager, new Vector3(3, 3, 3), stone, 0.1f));
        Assert.False(pop.TryBuild(manager, new Vector3(9, 3, 3), Block("ingot_pile"), 0.1f));
    }

    /// <summary>A block another pass draws instead of the chunk mesh (a chest, whose lid swings) pops as the static
    /// model of its state, the shape that pass draws at rest.</summary>
    [Fact]
    public void ABlockAnotherPassDrawsPopsAsItsStaticModel()
    {
        // A chest, which its chunk leaves out whole, and a machine, whose chunk draws only what stands still
        PopsAsItsStaticModel(BlockType.ById.First(t => t?.Chest != null)!, meshesNothing: true);
        PopsAsItsStaticModel(ContentRegistry.RequireBlock("trip_hammer"), meshesNothing: false);
    }

    private static void PopsAsItsStaticModel(BlockType chest, bool meshesNothing)
    {
        var (manager, center) = MeshTestWorld.WalledArea();
        for (byte facing = 0; facing < 4; facing++)
        {
            center.SetBlockRaw(4, 4, 4, chest.Id, facing);
            var meshed = center.GenerateMeshData(manager, greedy: false)!.Vertices.Count;
            Assert.Equal(meshesNothing, meshed == 0);
            Assert.True(meshed < chest.ModelForState(facing)!.Quads.Length * 4);

            var pop = new BlockPopGeometry();
            Assert.True(pop.TryBuild(manager, new Vector3(4, 4, 4), chest.Id, 0f));
            var model = chest.ModelForState(facing)!;
            Assert.Equal(model.Quads.Length * 4, pop.Vertices.Count);
            for (var q = 0; q < model.Quads.Length; q++)
            for (var j = 0; j < 4; j++)
            {
                Assert.Equal(model.Quads[q].Tile, pop.Vertices[q * 4 + j].Layer);
                Assert.True(Vector3.Distance(new Vector3(4, 4, 4) + model.Quads[q].Positions[j], pop.Vertices[q * 4 + j].Position) < 1e-4f);
            }
        }
    }

    /// <summary>A pop grows every axis of the geometry's own bounds by the same absolute amount about their middle,
    /// keeps a flat axis flat, and lands at the cell.</summary>
    [Fact]
    public void APopGrowsEveryAxisByTheSameAmountAboutItsOwnMiddle()
    {
        // A slab's footprint (1 x 0.25 x 1) and a flat quad standing in the cell (0 thick along X)
        var vertices = new List<Vertex>
        {
            At(0f, 0f, 0f), At(1f, 0.25f, 1f), At(0.5f, 0f, 0.2f), At(0.5f, 0.25f, 0.8f),
        };
        var origin = new Vector3(10f, 20f, 30f);
        BlockPopGeometry.Grow(vertices, 0.2f, origin);
        var min = vertices.Aggregate(new Vector3(float.MaxValue), (m, v) => Vector3.Min(m, v.Position));
        var max = vertices.Aggregate(new Vector3(float.MinValue), (m, v) => Vector3.Max(m, v.Position));
        Assert.Equal(1.2f, (max - min).X, 4);
        Assert.Equal(0.45f, (max - min).Y, 4);
        Assert.Equal(1.2f, (max - min).Z, 4);
        // About the bounds' own middle, so a low block rises as it widens
        Assert.Equal(origin + new Vector3(0.5f, 0.125f, 0.5f), (min + max) * 0.5f);

        var flat = new List<Vertex> { At(0.5f, 0f, 0f), At(0.5f, 1f, 1f) };
        BlockPopGeometry.Grow(flat, 0.2f, Vector3.Zero);
        Assert.All(flat, v => Assert.Equal(0.5f, v.Position.X, 5));
    }

    /// <summary>A block set in a wall shows one face, yet pops as the whole block: the face swells out toward the eye
    /// by half the growth instead of only widening in its own plane, level with the chunk mesh it should cover.</summary>
    [Fact]
    public void ABlockShowingOneFacePopsOutOfItsWall()
    {
        var stone = Block("stone");
        var (manager, center) = MeshTestWorld.WalledArea();
        for (var x = 3; x <= 5; x++)
        for (var y = 3; y <= 4; y++)
        for (var z = 3; z <= 5; z++)
            center.SetBlockRaw(x, y, z, stone, 0);

        var pop = new BlockPopGeometry();
        const float grow = 0.2f;
        Assert.True(pop.TryBuild(manager, new Vector3(4, 4, 4), stone, grow));
        Assert.Equal(4, pop.Vertices.Count);
        Assert.All(pop.Vertices, v => Assert.Equal(5f + grow * 0.5f, v.Position.Y, 4));
    }

    /// <summary>Only blocks the chunk mesh draws whole, in their own cell, pop; a placement that grows a stack does not.</summary>
    [Fact]
    public void OnlyBlocksTheChunkMeshDrawsWholePop()
    {
        Assert.True(BlockPopGeometry.CanPop(BlockType.ById[Block("stone")], placing: true));
        Assert.True(BlockPopGeometry.CanPop(BlockType.ById[Block("oak_support_beam")], placing: true));
        Assert.False(BlockPopGeometry.CanPop(null, placing: false));
        foreach (var type in BlockType.ById)
        {
            if (type == null) continue;
            if (type.Renderer is BlockRenderer.Quern or BlockRenderer.Multiblock or BlockRenderer.Fluid)
                Assert.False(BlockPopGeometry.CanPop(type, placing: false), $"{type.Name} is drawn only in part, or across cells");
            if (type.StackMax > 0)
                Assert.False(BlockPopGeometry.CanPop(type, placing: true), $"placing {type.Name} grows its stack in place");
        }
    }

    // The placement states every block is checked in: the low facings and flags, and for tree wood the placed logs
    private static IEnumerable<byte> StatesOf(BlockType type)
    {
        for (byte state = 0; state < 8; state++) yield return state;
        if (type.Renderer != BlockRenderer.TreeWood) yield break;
        yield return WoodState.Detached;
        yield return WoodState.LyingX;
        yield return WoodState.LyingZ;
    }

    // Null when the two vertex sets are the same, pairing each vertex with an equal one: everything of a vertex the
    // pop must copy (all but its baked light: sun, block, light tint), positions and UVs to float rounding
    private static string? Mismatch(List<Vertex> mesh, List<Vertex> pop)
    {
        if (mesh.Count != pop.Count) return $"mesh {mesh.Count} vertices, pop {pop.Count}";
        var unmatched = new List<Vertex>(mesh);
        foreach (var v in pop)
        {
            var i = unmatched.FindIndex(m => Same(m, v));
            if (i < 0) return $"the pop's vertex at {v.Position} (tile {v.Layer}, face {v.Normal & 7}) is not in the mesh";
            unmatched.RemoveAt(i);
        }
        return null;
    }

    private static bool Same(Vertex a, Vertex b) =>
        Vector3.Distance(a.Position, b.Position) < 1e-4f && Vector2.Distance(a.Uv, b.Uv) < 1e-4f
        && a.PackedColor == b.PackedColor && a.Layer == b.Layer && (a.Normal & 0x3F) == (b.Normal & 0x3F)
        && a.WaterSurface == b.WaterSurface;

    // The chunk mesh's vertices, quad by quad, keyed by the placed cell nearest the quad's middle (a leaf fringe's
    // fins reach past their cell, never as far as the next placed one)
    private static Dictionary<Vector3, List<Vertex>> ByNearestCell(List<Vector3> cells, List<Vertex> vertices)
    {
        var byCell = new Dictionary<Vector3, List<Vertex>>();
        for (var q = 0; q + 3 < vertices.Count; q += 4)
        {
            var mid = (vertices[q].Position + vertices[q + 1].Position + vertices[q + 2].Position + vertices[q + 3].Position) * 0.25f;
            var cell = cells.MinBy(c => Vector3.DistanceSquared(c + new Vector3(0.5f), mid));
            if (!byCell.TryGetValue(cell, out var list)) byCell[cell] = list = [];
            for (var j = 0; j < 4; j++) list.Add(vertices[q + j]);
        }
        return byCell;
    }

    private static Vertex At(float x, float y, float z) =>
        new(new Vector3(x, y, z), 255, 255, 255, 255, Vector2.Zero, (ushort)0);
}
