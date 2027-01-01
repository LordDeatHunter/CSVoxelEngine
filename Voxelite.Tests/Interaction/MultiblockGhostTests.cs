using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;
using VoxelEngine.Interaction.Ghosts;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The multiblock a book shows in the world: it follows the look until it is fixed, grows right, up and away from the
/// player, judges every cell against the world, shows what is missing as blocks once it is fixed, and a build that fills
/// it is one the structure really forms from. Also the pattern behind it: what the book counts is what the layers hold.
/// </summary>
public sealed class MultiblockGhostTests
{
    private readonly Dictionary<(int, int, int), ushort> _world = [];

    public MultiblockGhostTests() => TestContent.EnsureLoaded();

    private static List<MultiblockPattern> Patterns =>
        BlockType.ById.Select(type => type?.Multiblock).OfType<MultiblockPattern>().ToList();

    private (ushort, byte) Read(int x, int y, int z) => (_world.GetValueOrDefault((x, y, z)), 0);

    private static MultiblockGhost Fixed(MultiblockPattern pattern, Vector3 forward)
    {
        var ghost = new MultiblockGhost();
        ghost.Show(pattern);
        ghost.Follow((10, 5, 10), forward);
        Assert.True(ghost.Fix());
        return ghost;
    }

    [Fact]
    public void TheCountedMaterialsAreWhatTheLayersHold()
    {
        Assert.NotEmpty(Patterns);
        foreach (var pattern in Patterns)
        {
            var cells = pattern.Steps().Select(o => pattern.CellAt(o.Right, o.Up, o.Back)).ToList();
            Assert.Equal(pattern.Size.Count, cells.Count);
            Assert.Equal(cells.Count(c => c.IsPart), pattern.Materials.Sum(m => m.Required + m.Optional));
            Assert.All(pattern.Materials, m => Assert.Equal(m.Required, cells.Count(c => c.Id == m.Id && !c.Optional)));
        }
    }

    [Fact]
    public void ItFollowsTheLookUntilItIsFixedAndStaysThere()
    {
        var ghost = new MultiblockGhost();
        ghost.Show(Patterns[0]);
        Assert.False(ghost.Fix());
        ghost.Follow((1, 2, 3), Vector3.UnitX);
        ghost.Follow((4, 5, 6), Vector3.UnitX);
        Assert.Equal((4, 5, 6), ghost.Corner);
        ghost.Follow(null, Vector3.UnitX);
        Assert.Empty(ghost.Cells(Read));

        ghost.Follow((4, 5, 6), Vector3.UnitX);
        Assert.True(ghost.Fix());
        ghost.Follow((7, 8, 9), Vector3.UnitZ);
        Assert.Equal((4, 5, 6), ghost.Corner);

        ghost.Cancel();
        Assert.Null(ghost.Pattern);
        Assert.Empty(ghost.Cells(Read));
    }

    [Theory]
    [InlineData(1f, 0f)]
    [InlineData(-1f, 0f)]
    [InlineData(0f, 1f)]
    [InlineData(0f, -1f)]
    public void ABuildThatFillsTheOutlineFormsTheStructure(float forwardX, float forwardZ)
    {
        var forward = new Vector3(forwardX, 0f, forwardZ);
        foreach (var pattern in Patterns)
        {
            _world.Clear();
            var ghost = Fixed(pattern, forward);
            Assert.Contains(ghost.Cells(Read), c => c.State == GhostCell.Missing);
            foreach (var spot in ghost.Cells(Read).ToList())
                if (spot.State == GhostCell.Missing) _world[spot.Cell] = spot.Wanted;
            Assert.All(ghost.Cells(Read), c => Assert.Equal(GhostCell.Done, c.State));

            // The picked corner is on the front, at the left: a click on it, or on the first block after a cut corner, from
            // where the player stood finds the volume
            var clicked = new Vector3(10, 5, 10);
            while (Read((int)clicked.X, 5, (int)clicked.Z).Item1 == 0) clicked += Vector3.Cross(forward, Vector3.UnitY);
            Assert.True(MultiblockPlacement.TryFindVolume((x, y, z) => Read(x, y, z).Item1, pattern,
                clicked, -forward, forward, out var anchor, out var facing));
            var low = ghost.Cells(Read).Select(c => new Vector3(c.Cell.X, c.Cell.Y, c.Cell.Z)).Aggregate(Vector3.Min);
            Assert.Equal(low, pattern.OriginOf(anchor, facing));
        }
    }

    [Fact]
    public void AnotherBlockInTheWayIsWrongAndWaterIsNot()
    {
        var pattern = Patterns[0];
        var ghost = Fixed(pattern, Vector3.UnitX);
        _world[(10, 5, 10)] = ContentRegistry.RequireBlock("dirt").Id;
        Assert.Equal(GhostCell.Wrong, ghost.Cells(Read).Single(c => c.Cell == (10, 5, 10)).State);
        _world[(10, 5, 10)] = ContentRegistry.RequireBlock("water").Id;
        Assert.Equal(GhostCell.Missing, ghost.Cells(Read).Single(c => c.Cell == (10, 5, 10)).State);
        // The finished structure fills it too
        foreach (var spot in ghost.Cells(Read).ToList()) _world[spot.Cell] = pattern.Anchor.MultiblockPartId;
        Assert.All(ghost.Cells(Read), c => Assert.Equal(GhostCell.Done, c.State));
    }

    [Fact]
    public void OnlyAFixedBuildShowsItsMissingBlocksAsBlocks()
    {
        var pattern = Patterns.First(p => p.Materials.Any(m => m.Optional > 0));
        _world[(10, 5, 10)] = pattern.CellAt(0, 0, 0).Id;
        _world[(10, 6, 10)] = ContentRegistry.RequireBlock("dirt").Id;
        _world[(10, 7, 10)] = ContentRegistry.RequireBlock("water").Id;

        var ghost = new MultiblockGhost();
        ghost.Show(pattern);
        ghost.Follow((10, 5, 10), Vector3.UnitX);
        Assert.All(ghost.Cells(Read), spot => Assert.Equal(GhostLook.Outline, spot.Look));

        Assert.True(ghost.Fix());
        var spots = ghost.Cells(Read).ToDictionary(spot => spot.Cell);
        Assert.Equal(GhostLook.None, spots[(10, 5, 10)].Look);
        // Neither inside another block nor under water could a ghost block be seen
        Assert.Equal(GhostLook.Outline, spots[(10, 6, 10)].Look);
        Assert.Equal(GhostLook.Outline, spots[(10, 7, 10)].Look);
        var others = spots.Values.Where(spot => spot.Cell is not (10, _, 10)).ToList();
        Assert.All(others, spot => Assert.Equal(spot.State == GhostCell.Missing ? GhostLook.Block : GhostLook.None, spot.Look));
        // The inside, which may stay empty, asks for nothing
        var shown = others.Count(spot => spot.Look == GhostLook.Block);
        Assert.Equal(pattern.Materials.Sum(m => m.Required) - 3, shown);
    }

    [Fact]
    public void TheInsideOfAShellMayStayEmpty()
    {
        var pattern = Patterns.First(p => p.Materials.Any(m => m.Optional > 0));
        var inside = pattern.Steps().Select(o => pattern.CellAt(o.Right, o.Up, o.Back)).First(c => c.Optional);
        Assert.Equal(GhostCell.Done, MultiblockGhost.Judge(pattern, inside, BlockType.Air, 0));
        Assert.Equal(GhostCell.Done, MultiblockGhost.Judge(pattern, inside, inside.Id, 0));
        Assert.Equal(GhostCell.Missing, MultiblockGhost.Judge(pattern, inside with { Kind = MultiblockCellKind.Block }, BlockType.Air, 0));
    }
}
