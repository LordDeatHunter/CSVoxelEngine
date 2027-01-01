using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// A structure may have any shape and any blocks. These hold every structure rule to made-up patterns no shipped block
/// has: an L, a footprint that is not square, one with no block at its volume's low corner, two materials, gaps left
/// alone and cells that must be empty, on all four facings. A made-up pattern stands in for the kiln's while a world is
/// checked, since a part finds its structure through the registry, so the class runs alone.
/// </summary>
[Collection("Content registry swap")]
public sealed class MultiblockPatternTests
{
    public MultiblockPatternTests() => TestContent.EnsureLoaded();

    private static readonly Dictionary<string, string> Key = new() { ["S"] = "stone", ["D"] = "dirt" };

    // Layers from the ground up, rows from the front back, cells from west to east
    private static readonly Dictionary<string, string[][]> Shapes = new()
    {
        ["L"] = [["SSS", "S  "], ["S  ", "   "]],
        ["wide"] = [["SDS", "SSS"], ["SSS", "DSS"]],
        ["cornerless"] = [["   ", " SD"], [" S ", "SSS"]],
        ["tower"] = [["SS", "SS"], ["DD", "DD"], ["DD", "DD"], ["SD", "DS"]],
        ["arch"] = [["S.S"], ["S.S"], ["DDD"]],
    };

    public static TheoryData<string, int> OnEveryFacing()
    {
        var data = new TheoryData<string, int>();
        foreach (var shape in Shapes.Keys)
            for (var facing = 0; facing < 4; facing++)
                data.Add(shape, facing);
        return data;
    }

    private static BlockType Kiln => ContentRegistry.RequireBlock("mud_brick_kiln");
    private static readonly Vector3 Anchor = new(6, 6, 6);

    private static MultiblockPattern Pattern(string shape)
    {
        // A plan refuses a key entry its layers never use, so each shape gets only its own
        var used = Key.Where(entry => Shapes[shape].SelectMany(layer => layer).Any(row => row.Contains(entry.Key)))
            .ToDictionary(entry => entry.Key, entry => entry.Value);
        return new(Kiln, MultiblockPlan.Parse(Shapes[shape], used), name => ContentRegistry.RequireBlock(name!).Id);
    }

    // Every cell of the authored drawing as it stands in the world, turned by the same rule as the model
    private static Dictionary<(int, int, int), char> Drawn(string shape, int facing, Vector3 origin)
    {
        var layers = Shapes[shape];
        var size = new VolumeSize(layers[0][0].Length, layers.Length, layers[0].Length);
        var cells = new Dictionary<(int, int, int), char>();
        for (var y = 0; y < size.Y; y++)
        for (var z = 0; z < size.Z; z++)
        for (var x = 0; x < size.X; x++)
        {
            var at = origin + MultiblockShape.RotatePoint(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), facing, size);
            cells[((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y), (int)MathF.Floor(at.Z))] = layers[y][z][x];
        }
        return cells;
    }

    private static ushort BlockOf(char mark) =>
        Key.TryGetValue(mark.ToString(), out var name) ? ContentRegistry.RequireBlock(name).Id : BlockType.Air;

    private static void AsTheKiln(MultiblockPattern pattern, Action check)
    {
        var kiln = Kiln;
        var own = kiln.Multiblock;
        kiln.Multiblock = pattern;
        try
        {
            check();
        }
        finally
        {
            kiln.Multiblock = own;
        }
    }

    [Theory]
    [MemberData(nameof(OnEveryFacing))]
    public void ItStandsAsDrawnAndEveryCellFindsTheAnchor(string shape, int facing)
    {
        var pattern = Pattern(shape);
        var drawn = Drawn(shape, facing, pattern.OriginOf(Anchor, facing));
        AsTheKiln(pattern, () =>
        {
            var (manager, _) = MeshTestWorld.WalledArea();
            Multiblock.Convert(manager, Anchor, facing, Kiln, []);

            foreach (var ((x, y, z), mark) in drawn)
            {
                Assert.True(manager.TryGetCell(x, y, z, out var id, out _));
                Assert.Equal(char.IsLetter(mark), Multiblock.IsMultiblockCell(id));
                if (!char.IsLetter(mark)) continue;
                Assert.True(Multiblock.TryResolveAnchor(manager, x, y, z, out var anchor, out var turned, out var type));
                Assert.Equal((Anchor, facing, Kiln), (anchor, turned, type));
            }
            Assert.Equal(Kiln.Id, manager.GetBlockGlobal((int)Anchor.X, (int)Anchor.Y, (int)Anchor.Z));
            Assert.True(Multiblock.IsIntact(manager, Anchor, facing, Kiln, out _));
        });
    }

    [Theory]
    [MemberData(nameof(OnEveryFacing))]
    public void ARevertGivesEveryCellItsOwnBlockAndLeavesTheGapsAlone(string shape, int facing)
    {
        var pattern = Pattern(shape);
        var origin = pattern.OriginOf(Anchor, facing);
        var drawn = Drawn(shape, facing, origin);
        var stranger = ContentRegistry.RequireBlock("cobblestone").Id;
        AsTheKiln(pattern, () =>
        {
            var (manager, center) = MeshTestWorld.WalledArea();
            foreach (var ((x, y, z), mark) in drawn)
                if (mark == MultiblockPlan.OutsideMark) center.SetBlockRaw(x, y, z, stranger, 0);
            Multiblock.Convert(manager, Anchor, facing, Kiln, []);

            var mined = Anchor + pattern.CellsAt(facing)[^1].Offset;
            var state = manager.GetStateGlobal((int)mined.X, (int)mined.Y, (int)mined.Z);
            // The mined cell drops the block it was built from
            Assert.Equal(BlockOf(drawn[((int)mined.X, (int)mined.Y, (int)mined.Z)]), Multiblock.SourceOf(Kiln.MultiblockPartId, state));

            Multiblock.Revert(manager, Anchor, facing, Kiln, mined, []);
            foreach (var ((x, y, z), mark) in drawn)
            {
                var expected = new Vector3(x, y, z) == mined ? BlockType.Air
                    : mark == MultiblockPlan.OutsideMark ? stranger : BlockOf(mark);
                Assert.Equal(expected, manager.GetBlockGlobal(x, y, z));
            }
        });
    }

    [Theory]
    [MemberData(nameof(OnEveryFacing))]
    public void AClickOnAnyBlockOfItsFrontFindsTheBuild(string shape, int facing)
    {
        var pattern = Pattern(shape);
        var world = Drawn(shape, facing, pattern.OriginOf(Anchor, facing)).ToDictionary(c => c.Key, c => BlockOf(c.Value));
        ushort Read(int x, int y, int z) => world.GetValueOrDefault((x, y, z));
        var normal = MultiblockShape.FrontNormal(facing);
        var clickable = pattern.CellsAt(facing).ToArray().Select(c => Anchor + c.Offset)
            .Where(c => Read((int)(c.X + normal.X), (int)c.Y, (int)(c.Z + normal.Z)) == BlockType.Air).ToList();
        Assert.NotEmpty(clickable);

        foreach (var cell in clickable)
        {
            Assert.True(MultiblockPlacement.TryFindVolume(Read, pattern, cell, normal, -normal, out var anchor, out var found), $"{cell}");
            Assert.Equal((Anchor, facing), (anchor, found));
        }

        // Any one block swapped for another, and it is no build of this
        foreach (var part in pattern.CellsAt(facing).ToArray())
        {
            var (x, y, z) = VoxelCoords.BlockCellOf(Anchor + part.Offset);
            var own = world[(x, y, z)];
            world[(x, y, z)] = ContentRegistry.RequireBlock("cobblestone").Id;
            Assert.All(clickable, c => Assert.False(MultiblockPlacement.TryFindVolume(Read, pattern, c, normal, -normal, out _, out _)));
            world[(x, y, z)] = own;
        }
    }

    [Fact]
    public void ACellThatMustBeEmptyIsAirAndOneOutsideMayHoldAnything()
    {
        Assert.True(Forms("arch", '.', BlockType.Air));
        Assert.False(Forms("arch", '.', ContentRegistry.RequireBlock("cobblestone").Id));
        Assert.True(Forms("L", ' ', ContentRegistry.RequireBlock("cobblestone").Id));

        static bool Forms(string shape, char mark, ushort filled)
        {
            var pattern = Pattern(shape);
            var world = Drawn(shape, 0, pattern.OriginOf(Anchor, 0)).ToDictionary(c => c.Key, c => c.Value == mark ? filled : BlockOf(c.Value));
            return MultiblockPlacement.TryFindVolume((x, y, z) => world.GetValueOrDefault((x, y, z)), pattern, Anchor,
                MultiblockShape.FrontNormal(0), -MultiblockShape.FrontNormal(0), out _, out _);
        }
    }
}
