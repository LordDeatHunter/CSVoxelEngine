using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;
using VoxelEngine.Interaction.Outlines;
using Xunit;

namespace VoxelEngine.Tests.Interaction.Outlines;

/// <summary>
/// One outline round a whole object: no line where two of its cells or boxes meet, every outer edge kept, and the same
/// lines whichever of its cells is looked at.
/// </summary>
public sealed class OutlineShapeTests
{
    private const float Eps = 1e-3f;

    public OutlineShapeTests() => TestContent.EnsureLoaded();

    public static TheoryData<string> Structures =>
        ["mud_brick_kiln", "bloomery", "alloy_furnace", "boiler", "stamp_mill"];

    private static BlockHitbox Cell(int x, int y, int z) => new(new Vector3(x, y, z), new Vector3(x + 1, y + 1, z + 1));

    // The outline's lines moved by the offset, each as text so that two outlines compare whatever order they were built in
    private static SortedSet<string> Lines(OutlineShape shape, Vector3 offset)
    {
        List<HitboxUnionEdges.Segment> segments = [];
        shape.Build(0f, segments);
        Assert.NotEmpty(segments);
        return [.. segments.Select(s => $"{Text(s.From + offset)} {Text(s.To + offset)}")];

        static string Text(Vector3 v) => $"{Round(v.X)},{Round(v.Y)},{Round(v.Z)}";
        static int Round(float f) => (int)MathF.Round(f * 1000f);
    }

    [Fact]
    public void TwoCellsOutlineAsTheOneBoxTheyMake()
    {
        var tall = OutlineShape.Of([new BlockHitbox(Vector3.Zero, new Vector3(1f, 2f, 1f))]);
        Assert.Equal(Lines(tall, default), Lines(OutlineShape.Of([Cell(0, 0, 0), Cell(0, 1, 0)]), default));
        var wide = OutlineShape.Of([new BlockHitbox(Vector3.Zero, new Vector3(1f, 1f, 2f))]);
        Assert.Equal(Lines(wide, default), Lines(OutlineShape.Of([Cell(0, 0, 0), Cell(0, 0, 1)]), default));
    }

    [Fact]
    public void AnLAndATKeepTheirInnerCornersAndNoSeam()
    {
        // An L of three cells has one inner corner, a T of four has two, each a line as deep as the shape
        AssertInnerCorners([Cell(0, 0, 0), Cell(1, 0, 0), Cell(0, 1, 0)], [(1f, 1f)]);
        AssertInnerCorners([Cell(0, 0, 0), Cell(1, 0, 0), Cell(2, 0, 0), Cell(1, 1, 0)], [(1f, 1f), (2f, 1f)]);
    }

    private static void AssertInnerCorners(BlockHitbox[] cells, (float X, float Y)[] corners)
    {
        List<HitboxUnionEdges.Segment> segments = [];
        OutlineShape.Of(cells).Build(0f, segments);
        foreach (var (x, y) in corners)
            Assert.Contains(segments, s => s.From.X == x && s.To.X == x && s.From.Y == y && s.To.Y == y);
        // A line that is part of the outline has open air on some side of it; a seam's middle has cells all round
        foreach (var s in segments)
        {
            var middle = (s.From + s.To) * 0.5f;
            var filled = 0;
            for (var side = 0; side < 8; side++)
            {
                var probe = middle + new Vector3((side & 1) == 0 ? -Eps : Eps, (side & 2) == 0 ? -Eps : Eps, (side & 4) == 0 ? -Eps : Eps);
                if (cells.Any(c => Inside(c, probe))) filled++;
            }
            // One, three or two diagonal quarters: never the half that a flat face with a seam in it has
            Assert.Contains(filled, new[] { 2, 6 });
        }
    }

    private static bool Inside(BlockHitbox box, Vector3 p) =>
        p.X > box.Min.X && p.X < box.Max.X && p.Y > box.Min.Y && p.Y < box.Max.Y && p.Z > box.Min.Z && p.Z < box.Max.Z;

    [Fact]
    public void AWheelIsOutlinedRoundWithNoLineBetweenItsCells()
    {
        for (byte state = 0; state < 3; state++)
        {
            var wheel = ContentRegistry.RequireBlock("water_wheel");
            var axis = WheelShape.AxisOf(wheel.Id, state);
            List<HitboxUnionEdges.Segment> segments = [];
            OutlineShape.OfWheel(axis, default).Build(0f, segments);

            // Every line runs as far from the axle as every other, so none crosses the disc, and every cell's middle is inside
            var center = new Vector3(0.5f);
            var radius = FromAxle(segments[0].From);
            Assert.All(segments, s => Assert.True(MathF.Abs(FromAxle(s.From) - radius) < Eps && MathF.Abs(FromAxle(s.To) - radius) < Eps));
            // ...and each ring closes
            Assert.All(segments.GroupBy(s => s.From), g => Assert.Contains(segments, s => s.To == g.Key));
            foreach (var (cell, _) in WheelShape.RimOf((0, 0, 0), axis))
                Assert.True(FromAxle(new Vector3(cell.X, cell.Y, cell.Z) + center) < radius);
            continue;

            float FromAxle(Vector3 p)
            {
                var d = p - center;
                return (axis switch { 0 => new Vector2(d.Y, d.Z), 1 => new Vector2(d.X, d.Z), _ => new Vector2(d.X, d.Y) }).Length();
            }
        }
    }

    [Theory]
    [MemberData(nameof(Structures))]
    public void EveryCellOfAFormedStructureOutlinesAllOfIt(string name)
    {
        var type = ContentRegistry.RequireBlock(name);
        var (manager, _) = MeshTestWorld.WalledArea();
        var anchor = new Vector3(6, 6, 6);
        Multiblock.Convert(manager, anchor, facing: 1, type, []);

        SortedSet<string>? whole = null;
        List<BlockHitbox> parts = [];
        foreach (var (dx, dy, dz) in Multiblock.Offsets(type.MultiblockSize))
        {
            int x = 6 + dx, y = 6 + dy, z = 6 + dz;
            var id = manager.GetBlockGlobal(x, y, z);
            if (!Multiblock.IsMultiblockCell(id)) continue;
            parts.AddRange(BlockShape.BoxesAt(id, manager, x, y, z)
                .Select(b => new BlockHitbox(b.Min + new Vector3(x, y, z), b.Max + new Vector3(x, y, z))));
            var lines = Lines(WholeBlock.OutlineAt(manager, id, x, y, z), new Vector3(x, y, z));
            whole ??= lines;
            Assert.Equal(whole, lines);
        }
        Assert.Equal(whole, Lines(OutlineShape.Of([.. parts]), default));
    }

    [Fact]
    public void AOneCellBlockIsOutlinedByItsOwnBoxes()
    {
        var (manager, chunk) = MeshTestWorld.WalledArea();
        foreach (var name in new[] { "stone", "oak_planks_stairs", "torch", "anvil" })
        {
            var id = ContentRegistry.RequireBlock(name).Id;
            chunk.SetBlockRaw(6, 6, 6, id, 0);
            Assert.Equal(BlockShape.BoxesAt(id, manager, 6, 6, 6), WholeBlock.OutlineAt(manager, id, 6, 6, 6).Boxes);
        }
    }
}
