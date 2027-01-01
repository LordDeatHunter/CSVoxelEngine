using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Stumps;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>Rules of the log standing on a stump (<see cref="StumpManager"/>).</summary>
public sealed class StumpManagerTests
{
    private static readonly (int X, int Y, int Z) Cell = (4, 1, 4);

    public StumpManagerTests() => TestContent.EnsureLoaded();

    private static ushort OakLog => ContentRegistry.RequireBlock("oak_log").Id;
    private static ushort OakStump => ContentRegistry.RequireBlock("oak_stump").Id;

    private static ChunkManager World(ushort blockAtCell)
    {
        var chunks = new ChunkManager(null!);
        StampedTree.WriteCell(chunks, Cell, blockAtCell, 0);
        return chunks;
    }

    // Looking at the stump's top from above and to the side
    private static (Vector3 Eye, Vector3 Direction) Aim(float dx = 0f, float dz = 0f)
    {
        var target = new Vector3(Cell.X + 0.5f + dx, Cell.Y + StumpConfig.StumpTop, Cell.Z + 0.5f + dz);
        var eye = new Vector3(Cell.X + 0.5f, Cell.Y + 2f, Cell.Z - 2f);
        return (eye, Vector3.Normalize(target - eye));
    }

    [Fact]
    public void TakingTheLogGivesTheSameLogBack()
    {
        var chunks = World(OakStump);
        var stumps = new StumpManager();
        var (eye, direction) = Aim();
        Assert.True(stumps.TryPlace(chunks, Cell.X, Cell.Y, Cell.Z, OakLog, eye, direction));

        Assert.Equal(OakLog, stumps.TryTake(Cell.X, Cell.Y, Cell.Z));
        Assert.Null(stumps.LogAt(Cell.X, Cell.Y, Cell.Z));
        Assert.Equal(0, stumps.TryTake(Cell.X, Cell.Y, Cell.Z));
    }

    [Fact]
    public void AStumpThatIsGoneDropsItsLog()
    {
        var chunks = World(OakStump);
        var stumps = new StumpManager();
        var drops = new DropManager();
        var (eye, direction) = Aim();
        stumps.TryPlace(chunks, Cell.X, Cell.Y, Cell.Z, OakLog, eye, direction);

        StampedTree.WriteCell(chunks, Cell, BlockType.Air, 0);
        stumps.Update(0.05f, chunks, drops);

        Assert.Null(stumps.LogAt(Cell.X, Cell.Y, Cell.Z));
        Assert.Contains(drops.Drops, d => d.BlockId == OakLog);
    }

    [Fact]
    public void TheSaveCarriesTheLogAndDropsOneThatIsNoLog()
    {
        var chunks = World(OakStump);
        var stumps = new StumpManager();
        var (eye, direction) = Aim(dx: 0.12f);
        stumps.TryPlace(chunks, Cell.X, Cell.Y, Cell.Z, OakLog, eye, direction);

        var restored = new StumpManager();
        Assert.Equal(0, restored.Restore(stumps.Capture()));
        var was = stumps.LogAt(Cell.X, Cell.Y, Cell.Z)!;
        var now = restored.LogAt(Cell.X, Cell.Y, Cell.Z)!;
        Assert.Equal((was.LogId, was.OffsetX, was.OffsetZ, was.Yaw), (now.LogId, now.OffsetX, now.OffsetZ, now.Yaw));

        var data = stumps.Capture();
        data[0].Log = "oak_planks";
        Assert.Equal(1, new StumpManager().Restore(data));
    }
}
