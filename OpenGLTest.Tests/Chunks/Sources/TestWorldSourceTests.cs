using System;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Content.Structures;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Sources;

/// <summary>
/// The perf lab's <see cref="TestWorldSource"/>: the filled chunks are exactly the layout's cells (later shapes
/// winning, air carving), each column reports its own topmost solid cell and water level, so the ground snap,
/// the fluid wake and the far LOD read the test world rather than worldgen, and a pool dug into the floor lies
/// still while one that breaks through the floor drains. The layout parser's defaults follow the floor.
/// </summary>
public sealed class TestWorldSourceTests
{
    public TestWorldSourceTests() => TestContent.EnsureLoaded();

    private static TestWorldLayout Layout(string json)
    {
        using var document = JsonDocument.Parse(json);
        return TestWorldLayout.Parse(document.RootElement);
    }

    // Every cell of chunk (cx, cy, cz), filled through a chunk manager, against the source's own BlockAt
    private static void AssertFillMatchesCells(TestWorldSource source, int cx, int cy, int cz)
    {
        var manager = new ChunkManager(null!) { WorldSource = source };
        manager.QueueChunk(new Vector3(cx, cy, cz));
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var (wx, wy, wz) = (cx * Chunk.Size + x, cy * Chunk.Size + y, cz * Chunk.Size + z);
            Assert.Equal(source.BlockAt(wx, wy, wz), manager.GetBlockGlobal(wx, wy, wz));
        }
    }

    [Fact]
    public void FilledChunksHoldExactlyTheLayoutsCellsWithLaterShapesWinning()
    {
        var source = new TestWorldSource(Layout("""
            {
              "floor": { "top": 0, "thickness": 3 },
              "shapes": [
                { "shape": "box", "block": "stone", "min": [2, 1, 2], "max": [9, 8, 9] },
                { "shape": "box", "block": "air", "min": [4, 3, 4], "max": [6, 5, 6] },
                { "shape": "sphere", "block": "sandstone", "center": [20, 6, 6], "radius": 5 }
              ]
            }
            """));

        // The carving box is listed after the stone, so its cells are air
        Assert.Equal(BlockType.Air, source.BlockAt(5, 4, 5));
        Assert.NotEqual(BlockType.Air, source.BlockAt(3, 2, 3));
        // The floor stops at its thickness: void below
        Assert.NotEqual(BlockType.Air, source.BlockAt(30, -2, 30));
        Assert.Equal(BlockType.Air, source.BlockAt(30, -3, 30));

        AssertFillMatchesCells(source, 0, 0, 0);
        AssertFillMatchesCells(source, 1, 0, 0);
        AssertFillMatchesCells(source, 0, -1, 0);
    }

    [Fact]
    public void AStructureStandsTurnedOverTheShapesAndLeavesWhatItsTemplateLeaves()
    {
        const string gate = "sky_gate";
        var source = new TestWorldSource(Layout($$"""
            { "floor": { "top": 0 }, "structures": [ { "name": "{{gate}}", "pos": [3, 0, 5], "turns": 1 } ] }
            """));
        var template = StructureRegistry.Of(StructureKind.SkyHome).Single(t => t.Name == gate);
        for (var x = 0; x < template.Size; x++)
        for (var y = 0; y < template.Height; y++)
        for (var z = 0; z < template.Size; z++)
        {
            var cell = template.CellAt(1, x, y, z);
            if (cell >= 0) Assert.Equal(StructureCell.BlockOf(cell), source.BlockAt(3 + x, y, 5 + z));
            else Assert.Equal(y == 0, source.BlockAt(3 + x, y, 5 + z) != BlockType.Air);
        }
        AssertFillMatchesCells(source, 0, 0, 0);
        Assert.Throws<InvalidOperationException>(() => new TestWorldSource(Layout("""{ "structures": [ { "name": "no_such_house", "pos": [0, 0, 0] } ] }""")));
    }

    [Fact]
    public void AShapesStateFillsItsCellsAndALaterShapeTakesItBack()
    {
        var source = new TestWorldSource(Layout("""
            { "shapes": [
              { "shape": "box", "block": "cobblestone_stairs", "min": [1, 1, 1], "max": [3, 1, 1], "state": 2 },
              { "shape": "box", "block": "stone", "min": [2, 1, 1], "max": [2, 1, 1] } ] }
            """));
        var manager = new ChunkManager(null!) { WorldSource = source };
        manager.QueueChunk(Vector3.Zero);
        byte StateAt(int x) => manager.TryGetCell(x, 1, 1, out _, out var state) ? state : byte.MaxValue;
        Assert.Equal(2, StateAt(1));
        Assert.Equal(0, StateAt(2));
        Assert.Equal(2, StateAt(3));
        Assert.Equal(0, StateAt(4));
    }

    [Fact]
    public void EachColumnReportsItsTopmostSolidCellOrTheVoid()
    {
        var source = new TestWorldSource(Layout("""
            {
              "shapes": [
                { "shape": "sphere", "block": "stone", "center": [40, 20, 40], "radius": 6 }
              ]
            }
            """));

        for (var x = 32; x < 48; x++)
        for (var z = 32; z < 48; z++)
        {
            var column = source.GetColumn(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(z));
            var height = column.Heights[VoxelCoords.ColumnIndex(VoxelCoords.WorldToLocal(x), VoxelCoords.WorldToLocal(z))];
            if (height == TestWorldSource.VoidHeight)
            {
                for (var y = 14; y <= 26; y++)
                    Assert.False(BlockType.IsSolid(source.BlockAt(x, y, z)));
                continue;
            }

            Assert.True(BlockType.IsSolid(source.BlockAt(x, height, z)));
            for (var y = height + 1; y <= 26; y++)
                Assert.False(BlockType.IsSolid(source.BlockAt(x, y, z)));
        }

        // The void layout's pad is what the origin column stands on
        var pad = source.Layout.Pad!.Value;
        Assert.Equal(pad.Y, source.GetColumn(0, 0).Heights[VoxelCoords.ColumnIndex(pad.X, pad.Z)]);
    }

    [Fact]
    public void APoolInsideTheFloorLiesStillAndOneThroughTheFloorDrains()
    {
        static FluidManager WakePool(int floorThickness)
        {
            var source = new TestWorldSource(Layout($$"""
                {
                  "floor": { "top": 0, "thickness": {{floorThickness}} },
                  "shapes": [ { "shape": "box", "block": "water", "min": [3, -5, 3], "max": [12, 0, 12] } ]
                }
                """));
            var manager = new ChunkManager(null!) { WorldSource = source };
            for (var cy = -1; cy <= 0; cy++)
            for (var cx = -1; cx <= 1; cx++)
            for (var cz = -1; cz <= 1; cz++)
                manager.QueueChunk(new Vector3(cx, cy, cz));
            var fluids = new FluidManager();
            fluids.WakeLoadedChunks(manager);
            return fluids;
        }

        Assert.Equal(0, WakePool(floorThickness: 10).PendingCells);
        Assert.True(WakePool(floorThickness: 3).PendingCells > 0, "a pool deeper than its floor never woke");
    }

    [Fact]
    public void TheDefaultsFollowTheFloor()
    {
        var voidLayout = Layout("{ }");
        var floorLayout = Layout("""{ "floor": { } }""");

        // A void needs somewhere to stand and has nothing for the far LOD to draw; a floor is both
        Assert.NotNull(voidLayout.Pad);
        Assert.False(voidLayout.FarLod);
        Assert.Null(floorLayout.Pad);
        Assert.True(floorLayout.FarLod);
        Assert.False(Layout("""{ "floor": { }, "farLod": false }""").FarLod);
        Assert.Null(Layout("""{ "pad": false }""").Pad);
        // The spawners stay off unless asked for
        Assert.False(voidLayout.NaturalMobs);
        Assert.True(new TestWorldSource(floorLayout).DrawsFarLod);
        Assert.False(new TestWorldSource(voidLayout).DrawsFarLod);
    }

    [Theory]
    [InlineData("""{ "shapes": [ { "shape": "cone", "block": "stone" } ] }""", "shape")]
    [InlineData("""{ "shapes": [ { "shape": "box", "min": [0, 0, 0], "max": [1, 1, 1] } ] }""", "block")]
    [InlineData("""{ "shapes": [ { "shape": "sphere", "block": "stone", "center": [0, 0, 0] } ] }""", "radius")]
    [InlineData("""{ "shapes": [ { "shape": "box", "block": "stone", "min": [0, 0, 0], "max": [1, 1, 1], "state": 256 } ] }""", "state")]
    [InlineData("""{ "biome": "moon" }""", "biome")]
    [InlineData("""{ "floor": { "thickness": 0 } }""", "thickness")]
    public void ABadLayoutIsRefusedNamingTheField(string json, string field)
    {
        var e = Assert.Throws<InvalidOperationException>(() => Layout(json));
        Assert.Contains(field, e.Message);
    }

    [Fact]
    public void AnUnknownBlockIsRefusedWhenTheSourceIsBuilt()
    {
        var layout = Layout("""{ "shapes": [ { "shape": "box", "block": "no_such_block", "min": [0, 0, 0], "max": [1, 1, 1] } ] }""");
        var e = Assert.Throws<InvalidOperationException>(() => new TestWorldSource(layout));
        Assert.Contains("no_such_block", e.Message);
    }
}
