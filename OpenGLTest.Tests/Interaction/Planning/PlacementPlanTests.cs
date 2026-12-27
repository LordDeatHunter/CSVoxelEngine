using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;
using VoxelEngine.Interaction.Outlines;
using VoxelEngine.Interaction.Planning;
using Xunit;

namespace VoxelEngine.Tests.Interaction.Planning;

/// <summary>
/// What a block of several cells in hand is previewed as is what a click places: the same cells, blocks and states, the
/// same outline as the standing object has from any of its cells, and a plan that does not fit is a placement refused.
/// Every block whose data says it fills more cells than its own is covered, whatever is added.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PlacementPlanTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private readonly Vector3 _floor;

    public PlacementPlanTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _floor = new Vector3(6, _world.Top, 6);
        _world.Load(6, _world.Top + 1, 6);
        _world.Load(6, _world.Top, 6);
    }

    public void Dispose() => _world.Dispose();

    // Every block an item places that fills several cells
    private static List<BlockType> Wide =>
        [.. BlockType.ById.OfType<BlockType>().Where(b => PlacementPlan.FillsSeveralCells(b) && b.HasItem)];

    private PlacementPlan? Plan(BlockType type) =>
        _world.World.Placer.Planner.Plan(_floor, Vector3.UnitY, type.Id, 0, _world.Player.Context.ViewDirection);

    // What stands in a box of cells round the floor cell, wide enough for any of them
    private Dictionary<Vector3, (ushort Id, byte State)> Around()
    {
        Dictionary<Vector3, (ushort, byte)> cells = [];
        for (var dx = -3; dx <= 3; dx++)
        for (var dy = 1; dy <= 4; dy++)
        for (var dz = -3; dz <= 3; dz++)
        {
            int x = (int)_floor.X + dx, y = _world.Top + dy, z = (int)_floor.Z + dz;
            cells[new Vector3(x, y, z)] = (_world.IdAt(x, y, z), _world.StateAt(x, y, z));
        }
        return cells;
    }

    private void Put(Dictionary<Vector3, (ushort Id, byte State)> cells)
    {
        foreach (var (c, (id, state)) in cells) _world.Set((int)c.X, (int)c.Y, (int)c.Z, id, state);
    }

    private static SortedSet<string> Lines(OutlineShape shape, Vector3 offset)
    {
        List<HitboxUnionEdges.Segment> segments = [];
        shape.Build(0f, segments);
        return [.. segments.Select(s => $"{Text(s.From + offset)} {Text(s.To + offset)}")];

        static string Text(Vector3 v) => $"{Round(v.X)},{Round(v.Y)},{Round(v.Z)}";
        static int Round(float f) => (int)MathF.Round(f * 1000f);
    }

    [Fact]
    public void AClickPlacesExactlyThePlannedCellsAndTheyStandInThePreviewsOutline()
    {
        var empty = Around();
        Assert.NotEmpty(Wide);
        var placed = 0;
        foreach (var type in Wide)
        foreach (var facing in new[] { 0, 1, 2, 3 })
        {
            _world.Player.Context.ViewDirection = Chunk.CubeFaces[facing].normal;
            if (Plan(type) is not { } plan) continue;
            Assert.True(plan.Cells.Count > 1, type.Name);
            Assert.Equal(plan.Fits, _world.Place(type.Id, _floor, Vector3.UnitY));

            var expected = new Dictionary<Vector3, (ushort Id, byte State)>(empty);
            if (plan.Fits)
            {
                placed++;
                foreach (var (cell, id, state) in plan.Cells) expected[cell] = (id, state);
            }
            Assert.Equal(expected, Around());

            if (plan.Fits)
            {
                var outline = Lines(plan.Outline(), plan.Main.Cell);
                foreach (var (cell, id, _) in plan.Cells)
                    Assert.Equal(outline, Lines(WholeBlock.OutlineAt(_world.Manager, id, (int)cell.X, (int)cell.Y, (int)cell.Z), cell));
            }
            Put(empty);
        }
        Assert.True(placed > 0);
    }

    [Fact]
    public void WithAnyOfItsCellsTakenItStillSaysWhereItWouldGoAndIsRefusedWhole()
    {
        var empty = Around();
        foreach (var type in Wide)
        {
            _world.Player.Context.ViewDirection = Chunk.CubeFaces[0].normal;
            if (Plan(type) is not { Fits: true } free) continue;
            // Walled in but for the aimed cell, so a wide block cannot move over either
            foreach (var cell in empty.Keys)
                if (cell != _floor + Vector3.UnitY)
                    _world.Set((int)cell.X, (int)cell.Y, (int)cell.Z, _world.Stone);
            var walled = Around();

            var plan = Plan(type);
            Assert.NotNull(plan);
            Assert.False(plan.Fits, type.Name);
            Assert.Equal(free.Cells.Select(c => c.Cell), plan.Cells.Select(c => c.Cell));
            Assert.False(_world.Place(type.Id, _floor, Vector3.UnitY));
            Assert.Equal(walled, Around());
            Put(empty);
        }
    }
}
