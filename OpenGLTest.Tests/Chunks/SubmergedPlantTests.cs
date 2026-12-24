using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Chunks;

/// <summary>A submerged plant (kelp) is a cell full of its fluid: for the surface, the swimmer and what its removal leaves.</summary>
public sealed class SubmergedPlantTests
{
    public SubmergedPlantTests() => TestContent.EnsureLoaded();

    private static ushort WaterId => ContentRegistry.RequireBlock("water").Id;
    private static ushort StoneId => ContentRegistry.RequireBlock("stone").Id;
    private static ushort KelpId => ContentRegistry.RequireBlock("kelp").Id;

    // A stone floor under a pool of source water, with a three-cell kelp stalk at (8, 1..3, 8)
    private static (ChunkManager Chunks, Chunk Center) KelpPool()
    {
        var (manager, center) = MeshTestWorld.WalledArea();
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            center.SetBlockRaw(x, 0, z, StoneId, 0);
        for (var x = 4; x < 12; x++)
        for (var z = 4; z < 12; z++)
        for (var y = 1; y <= 8; y++)
            center.SetBlockRaw(x, y, z, WaterId, FluidState.Source);
        for (var y = 1; y <= 3; y++)
            center.SetBlockRaw(8, y, 8, KelpId, 0);
        return (manager, center);
    }

    [Fact]
    public void ThePlantHoldsItsFluidWithoutBeingOne()
    {
        Assert.True(BlockType.HoldsFluid(KelpId));
        Assert.False(BlockType.IsFluid(KelpId));
        Assert.True(BlockType.HoldsFluid(WaterId));
        Assert.False(BlockType.HoldsFluid(StoneId));
        Assert.False(BlockType.IsReplaceable(KelpId));
    }

    [Fact]
    public void ACellOfKelpHasTheSurfaceOfTheWaterItStandsIn()
    {
        var (chunks, center) = KelpPool();
        var origin = center.Position * Chunk.Size;
        int x = (int)origin.X + 8, y = (int)origin.Y, z = (int)origin.Z + 8;

        // Inside the stalk and in the open water beside it the surface is the same
        Assert.Equal(chunks.GetFluidSurfaceGlobal(x + 1, y + 2, z), chunks.GetFluidSurfaceGlobal(x, y + 2, z));
        // The water cell over the stalk's top is still stacked water
        Assert.Equal(y + 4f, chunks.GetFluidSurfaceGlobal(x, y + 3, z));
        // So an eye inside the kelp is under water
        Assert.True(PlayerBodyProbe.EyeInFluid(new Vector3(x + 0.5f, y + 2.5f, z + 0.5f), chunks, out var fluid));
        Assert.False(BurningFluid.Is(fluid));
    }

    [Fact]
    public void RemovingAPlantCellLeavesASourceOfItsFluid()
    {
        var (chunks, center) = KelpPool();
        var origin = center.Position * Chunk.Size;
        var cell = new Vector3(origin.X + 8, origin.Y + 2, origin.Z + 8);

        Assert.Equal(KelpId, center.ClearBlockAt(cell));

        Assert.True(chunks.TryGetCell((int)cell.X, (int)cell.Y, (int)cell.Z, out var id, out var state));
        Assert.Equal(WaterId, id);
        Assert.Equal(FluidState.Source, state);
    }
}
