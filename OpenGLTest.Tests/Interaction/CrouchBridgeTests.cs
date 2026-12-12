using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The crouch bridging target (<see cref="CrouchBridge"/>): looking down at the edge of the block underfoot, or past
/// it straight down through the empty cell beyond while leaning out, targets that block's outward face; only from that
/// half of the block, only into a free cell, never for a block that is not underfoot or a look out over the void.
/// </summary>
public sealed class CrouchBridgeTests
{
    public CrouchBridgeTests() => TestContent.EnsureLoaded();

    private const int FloorY = 4;

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

    /// <summary>A stone floor at y = 4 covering x &lt; 8, air beyond (and a deep floor at y = 0 everywhere).</summary>
    private static ChunkManager Ledge()
    {
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        chunk.IsBlockDataReady = true;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            chunk.SetBlockRaw(x, 0, z, Stone, 0);
            if (x < 8) chunk.SetBlockRaw(x, FloorY, z, Stone, 0);
        }
        manager.Chunks[Vector3.Zero] = chunk;
        return manager;
    }

    private static Vector3 Eye(float x, float z) => new(x, FloorY + 1 + Camera.EyeHeight, z);

    private static bool Targets(ChunkManager manager, Vector3 eye, Vector3 point, out Vector3 support, out Vector3 face) =>
        CrouchBridge.TryTarget(eye, Vector3.Normalize(point - eye), World.InteractionReach, manager, out support, out face);

    [Fact]
    public void LookingDownAtTheEdgeUnderfootTargetsTheSupportsOutwardFace()
    {
        var manager = Ledge();
        Assert.True(Targets(manager, Eye(7.8f, 8.5f), new Vector3(7.9f, FloorY + 1f, 8.5f), out var support, out var face));
        Assert.Equal(new Vector3(7, FloorY, 8), support);
        Assert.Equal(Vector3.UnitX, face);
    }

    [Fact]
    public void LeaningOutAndLookingStraightDownPastTheEdgeStillTargetsIt()
    {
        var manager = Ledge();
        // The center is past the edge at x = 8 while the footprint still stands on the block; the ray misses the block
        // and goes down through the empty cell beyond to the deep floor
        var eye = Eye(8.2f, 8.5f);
        Assert.True(Targets(manager, eye, new Vector3(8.25f, 0f, 8.5f), out var support, out var face));
        Assert.Equal(new Vector3(7, FloorY, 8), support);
        Assert.Equal(Vector3.UnitX, face);
    }

    [Fact]
    public void TheBackHalfOfTheBlockOrAnAimAwayFromTheEdgeIsNoBridge()
    {
        var manager = Ledge();
        // Standing on the inland half, looking toward the edge
        Assert.False(Targets(manager, Eye(7.3f, 8.5f), new Vector3(7.45f, FloorY + 1f, 8.5f), out _, out _));
        // At the edge but looking back inland
        Assert.False(Targets(manager, Eye(7.8f, 8.5f), new Vector3(7.6f, FloorY + 1f, 8.5f), out _, out _));
    }

    [Fact]
    public void AnOccupiedCellBeyondABlockNotUnderfootOrABlockInTheWayIsNoBridge()
    {
        var manager = Ledge();
        manager.Chunks[Vector3.Zero].SetBlockRaw(8, FloorY, 8, Stone, 0);
        Assert.False(Targets(manager, Eye(7.8f, 8.5f), new Vector3(7.9f, FloorY + 1f, 8.5f), out _, out _));

        // The floor's edge two blocks ahead is not the block stood on
        Assert.False(Targets(Ledge(), Eye(5.8f, 8.5f), new Vector3(7.9f, FloorY + 1f, 8.5f), out _, out _));

        // A look out over the void that never passes through the cell beyond the edge
        Assert.False(Targets(Ledge(), Eye(7.8f, 8.5f), new Vector3(12f, FloorY + 3f, 8.5f), out _, out _));
    }
}
