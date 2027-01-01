using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

public sealed class WaterRavineTests
{
    public WaterRavineTests() => TestContent.EnsureLoaded();

    private static ushort Water() => ContentRegistry.RequireBlock("water").Id;

    [Fact]
    public void GeneratedWaterDoesNotWakeIntoOpenAirAboveATerrainTop()
    {
        var found = false;
        var cx = 0;
        var cz = 0;
        var z = 0;
        var top = 0;
        for (var ax = 0; ax <= 16 && !found; ax++)
        for (var az = 0; az <= 16 && !found; az++)
        {
            var a = ColumnCache.Get(ax, az);
            var b = ColumnCache.Get(ax + 1, az);
            // Both chunks dry and above the waterline: no generated water can interfere.
            if (a.MinHeight < 1 || b.MinHeight < 1) continue;

            for (var t = 0; t < Chunk.Size && !found; t++)
            {
                var h = b.Heights[t];
                if (h < 1 || h > Chunk.Size - 2) continue;
                // The source must sit inside its own column's terrain, where generated fluid
                // lives (a carved pocket); a source above both its terrain top and water level
                // is poured water, which wakes against any replaceable neighbor by design
                if (a.Heights[(Chunk.SizeMask << Chunk.SizeShift) | t] < h + 1) continue;
                cx = ax;
                cz = az;
                z = t;
                top = h;
                found = true;
            }
        }
        Assert.True(found, "no above-waterline chunk pair with a low terrain top found");

        Assert.NotEqual(Water(), WakeAcrossBorder(cx, cz, z, top + 1, targetCarved: false));
        Assert.Equal(Water(), WakeAcrossBorder(cx, cz, z, top, targetCarved: true));
    }

    /// <summary>
    /// Queues two horizontally adjacent dry chunks, puts a water source on the last column of
    /// the left one, and settles one tick. Returns the block id that ends up on the first column
    /// of the right chunk, at the same Y and Z, which is where the water can only arrive through
    /// the wake-up path.
    /// </summary>
    private static ushort WakeAcrossBorder(int cx, int cz, int z, int worldY, bool targetCarved)
    {
        var manager = new ChunkManager(null!);
        var left = new Vector3(cx, 0, cz);
        var right = new Vector3(cx + 1, 0, cz);
        manager.QueueChunk(left);
        manager.QueueChunk(right);

        var ly = worldY & Chunk.SizeMask;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        manager.Chunks[left].SetBlockRaw(Chunk.SizeMask, ly - 1, z, stone, 0);
        manager.Chunks[left].SetBlockRaw(Chunk.SizeMask, ly, z, Water(), FluidState.Source);
        if (targetCarved) manager.Chunks[right].SetBlockRaw(0, ly, z, 0, 0);

        var fluids = new FluidManager();
        var drops = new DropManager();
        fluids.WakeLoadedChunks(manager);
        fluids.Update(1f, manager, drops);

        var targetX = (cx + 1) * Chunk.Size;
        Assert.True(manager.TryGetCell(targetX, worldY, cz * Chunk.Size + z, out var id, out _));
        return id;
    }
}
