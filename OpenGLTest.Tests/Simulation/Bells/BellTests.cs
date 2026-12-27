using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Config;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation.Bells;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Bells;

/// <summary>
/// A bell's stroke and swing: every stroke changes the state byte (the only thing clients are sent), the bell leans away
/// from the hand first and hangs still at the end, its loop stays where it hangs, and while it swings its cell is out of
/// the chunk mesh.
/// </summary>
public sealed class BellTests
{
    private static readonly (int X, int Y, int Z) Cell = (8, 8, 8);

    public BellTests() => TestContent.EnsureLoaded();

    private static BlockType Bell => BlockType.Types.Values.First(t => t.IsBell);

    private static readonly Vector3[] Looks = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ];

    private static (ChunkManager Chunks, BellSwings Swings, (int X, int Y, int Z) Cell) Hung()
    {
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        center.SetBlockRaw(Cell.X, Cell.Y, Cell.Z, Bell.Id, 0);
        manager.Headless = true;
        var origin = center.Position * Chunk.Size;
        return (manager, new BellSwings(manager), ((int)origin.X + Cell.X, (int)origin.Y + Cell.Y, (int)origin.Z + Cell.Z));
    }

    [Fact]
    public void EveryStrokeChangesTheStateAndRemembersThePush()
    {
        foreach (var look in Looks)
        {
            byte state = 0;
            for (var i = 0; i < 4; i++)
            {
                var struck = BellState.Struck(state, look);
                Assert.NotEqual(state, struck);
                Assert.Equal(look, BellState.PushOf(struck));
                state = struck;
            }
        }
    }

    [Fact]
    public void ABellSwingsAwayFromTheHandFirstAndHangsStillAtTheEnd()
    {
        foreach (var look in Looks)
        {
            var (chunks, swings, cell) = Hung();
            swings.Start(cell, Bell.Id, BellState.Struck(0, look));
            Assert.True(chunks.SwingingCells.Contains(cell.X, cell.Y, cell.Z));

            swings.Update(0.1f);
            var swing = Assert.Single(swings.Active);
            var still = swing.Cell + new Vector3(0.5f, 0f, 0.5f);
            var lip = Vector3.Transform(new Vector3(0.5f, 0f, 0.5f), swing.Matrix);
            Assert.True(Vector3.Dot(lip - still, look) > 0.01f, $"struck along {look}, the lip moved {lip - still}");
            var loop = Vector3.Transform(new Vector3(0.5f, 1f, 0.5f), swing.Matrix);
            Assert.True(Vector3.Distance(loop, swing.Cell + new Vector3(0.5f, 1f, 0.5f)) < 1e-4f);

            for (var t = 0f; t < BellConfig.SwingSeconds; t += 0.1f) swings.Update(0.1f);
            Assert.Empty(swings.Active);
            Assert.False(chunks.SwingingCells.Contains(cell.X, cell.Y, cell.Z));
        }
    }

    [Fact]
    public void ABellStruckMidSwingGoesOnFromWhereItLeans()
    {
        var (_, swings, cell) = Hung();
        swings.Start(cell, Bell.Id, BellState.Struck(0, Vector3.UnitX));
        while (!swings.CanRing(cell) || swings.Active.Count == 0 || swings.Active[0].Lean.Length() < 0.05f) swings.Update(0.02f);
        var before = swings.Active[0].Lean;
        swings.Start(cell, Bell.Id, BellState.Struck(0, Vector3.UnitZ));
        swings.Update(1e-4f);
        Assert.True(Vector2.Distance(before, swings.Active[0].Lean) < 0.01f, "the bell jumped");
        Assert.False(swings.CanRing(cell));
    }

    [Fact]
    public void ABrokenBellStopsSwinging()
    {
        var (chunks, swings, cell) = Hung();
        swings.Start(cell, Bell.Id, BellState.Struck(0, Vector3.UnitX));
        swings.Update(0.05f);
        chunks.ChunkAt(cell.X, cell.Y, cell.Z)!.SetBlockRaw(Cell.X, Cell.Y, Cell.Z, 0, 0);
        swings.Update(0.05f);
        Assert.Empty(swings.Active);
        Assert.False(chunks.SwingingCells.Contains(cell.X, cell.Y, cell.Z));
    }

    [Fact]
    public void OnlyABellSwings()
    {
        var (chunks, swings, cell) = Hung();
        swings.Start(cell, ContentRegistry.RequireBlock("stone").Id, 1);
        swings.Update(0.05f);
        Assert.Empty(swings.Active);
        Assert.False(chunks.SwingingCells.Contains(cell.X, cell.Y, cell.Z));
        Assert.True(BlockActivation.HasRightClickActivation(Bell.Id));
    }
}
