using System.Linq;
using System.Numerics;
using Xunit;

namespace VoxelEngine.Tests.Chunks;

/// <summary>
/// Which chunks a one-cell edit queues for an async rebuild, from a player (<see cref="ChunkManager.MarkEditDirty"/>) or
/// a simulation writing through <see cref="ChunkCellCache"/> (the fluid tick, the leaf decay, the random ticks): every
/// chunk whose light volume holds the cell when the swap changes light or shadow, otherwise only the chunks the cell
/// touches, since the light flood reads nothing of a cell but its emission, color slot and light passing.
/// </summary>
public sealed class EditRemeshScopeTests
{
    public EditRemeshScopeTests() => TestContent.EnsureLoaded();

    private static readonly Vector3 Center = MeshTestWorld.HighAbove;

    // The 3x3x3 chunks around Center, empty and ready, so every chunk in light radius of a cell in the center is loaded
    private static (ChunkManager Manager, Chunk Center) Neighborhood()
    {
        var manager = new ChunkManager(null!) { Headless = true };
        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
        for (var z = -1; z <= 1; z++)
        {
            var chunk = new Chunk(null!, Center + new Vector3(x, y, z), generateBlockData: false) { IsBlockDataReady = true };
            manager.Chunks[chunk.Position] = chunk;
        }
        return (manager, manager.Chunks[Center]);
    }

    // A placeable block whose swap with air does (or does not) change light or shadow, chosen by the rule itself
    private static ushort BlockWhere(bool changesLight) => BlockType.Types.Keys
        .Where(id => id != BlockType.Air && !BlockType.IsUnbreakable(id))
        .First(id => ChunkCellCache.ChangesLightOrShadow(BlockType.Air, id) == changesLight);

    private static Vector3 Cell(int x, int y, int z) => Center * Chunk.Size + new Vector3(x, y, z);

    private static bool Dirty(ChunkManager manager, Vector3 offset) =>
        manager.IsChunkDirty(ChunkKey.Pack(Center + offset));

    [Fact]
    public void ALightNeutralEditInsideAChunkQueuesNoOtherChunk()
    {
        var (manager, center) = Neighborhood();
        var neutral = BlockWhere(changesLight: false);

        Assert.True(center.PlaceBlockAt(Cell(8, 8, 8), neutral, manager));
        Assert.Equal(0, manager.DirtyCount);

        Assert.True(center.RemoveBlockAt(Cell(8, 8, 8), manager));
        Assert.Equal(0, manager.DirtyCount);
    }

    [Fact]
    public void ALightNeutralEditOnAnEdgeQueuesOnlyTheChunksTheCellTouches()
    {
        var (manager, center) = Neighborhood();

        // On the chunk's low x and low y faces: the x and y neighbors and the edge-diagonal across both
        Assert.True(center.PlaceBlockAt(Cell(0, 0, 8), BlockWhere(changesLight: false), manager));

        Assert.True(Dirty(manager, new Vector3(-1, -1, 0)));
        Assert.False(Dirty(manager, new Vector3(1, 1, 1)));
        Assert.False(Dirty(manager, new Vector3(0, 0, -1)));
    }

    [Fact]
    public void AnEditThatChangesLightQueuesTheWholeLightRadius()
    {
        var (manager, center) = Neighborhood();

        Assert.True(center.PlaceBlockAt(Cell(8, 8, 8), BlockWhere(changesLight: true), manager));

        // A corner chunk the cell touches in no way still meshes the cell's light or shadow
        Assert.True(Dirty(manager, new Vector3(1, 1, 1)));
        Assert.True(Dirty(manager, new Vector3(-1, -1, -1)));
        Assert.False(Dirty(manager, Vector3.Zero));
    }

    [Fact]
    public void ALightChangeQueuesOnlyTheChunksWhoseLightVolumeHoldsTheCell()
    {
        var (manager, center) = Neighborhood();

        // On the low x face: the chunk below in x floods over it, the one above in x starts its volume one cell past it
        Assert.True(center.PlaceBlockAt(Cell(0, 8, 8), BlockWhere(changesLight: true), manager));

        Assert.True(Dirty(manager, new Vector3(-1, 1, 1)));
        Assert.False(Dirty(manager, new Vector3(1, 0, 0)));
        Assert.False(Dirty(manager, new Vector3(1, 1, 1)));
    }

    [Fact]
    public void ASimulationWriteThatChangesLightRelightsItsWholeReachAtTheFlush()
    {
        // The fluid tick's write path (lava flowing into air): the glow must not stop at the touched chunks
        var (manager, _) = Neighborhood();
        var cells = new ChunkCellCache();
        cells.BeginFrame(manager);

        Assert.True(cells.Write((int)Cell(8, 8, 8).X, (int)Cell(8, 8, 8).Y, (int)Cell(8, 8, 8).Z,
            BlockWhere(changesLight: true), 0, remesh: true));
        Assert.False(Dirty(manager, new Vector3(1, 1, 1)));
        cells.FlushDirty(manager);

        Assert.True(Dirty(manager, new Vector3(1, 1, 1)));
        Assert.True(Dirty(manager, new Vector3(-1, -1, -1)));
        Assert.True(Dirty(manager, Vector3.Zero));
    }

    [Fact]
    public void ASimulationWriteThatLeavesLightAloneQueuesOnlyTheTouchedChunks()
    {
        // Water flowing into air: a light-neutral swap, so a settling pond costs no light-radius rebuilds
        var (manager, _) = Neighborhood();
        var cells = new ChunkCellCache();
        cells.BeginFrame(manager);

        var cell = Cell(8, 8, 8);
        Assert.True(cells.Write((int)cell.X, (int)cell.Y, (int)cell.Z, BlockWhere(changesLight: false), 0, remesh: true));
        cells.FlushDirty(manager);

        Assert.Equal(1, manager.DirtyCount);
        Assert.True(Dirty(manager, Vector3.Zero));
    }
}
