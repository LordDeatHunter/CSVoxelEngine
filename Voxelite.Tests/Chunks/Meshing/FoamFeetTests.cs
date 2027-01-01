using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

public sealed class FoamFeetTests
{
    public FoamFeetTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AFallFoamsWhereItMeetsFlatWaterAndNeverOnBareGround()
    {
        var (manager, center) = MeshTestWorld.WalledArea();
        var water = ContentRegistry.RequireBlock("water").Id;
        for (var x = 4; x <= 8; x++)
        for (var z = 4; z <= 8; z++)
            center.SetBlockRaw(x, 4, z, water, FluidState.Source);
        for (var y = 5; y <= 9; y++) center.SetBlockRaw(6, y, 6, water, FluidState.Falling);

        var foot = Assert.Single(center.GenerateMeshData(manager)!.FoamFeet!);
        Assert.Equal(new Vector3(6, 5, 6), Chunk.LocalOfIdx(FoamFeet.CellOf(foot)));
        Assert.All(Enumerable.Range(0, FoamFeet.Sides.Length), side => Assert.True(FoamFeet.HasSide(foot, side)));

        // The same fall with only its own skirt round it
        for (var x = 4; x <= 8; x++)
        for (var z = 4; z <= 8; z++)
            center.SetBlockRaw(x, 4, z, water, FluidState.Flowing(1));
        center.SetBlockRaw(6, 4, 6, water, FluidState.Falling);
        Assert.Null(center.GenerateMeshData(manager)!.FoamFeet);

        // And one that reaches the bed of a pool that stands round it
        for (var x = 4; x <= 8; x++)
        for (var z = 4; z <= 8; z++)
            if (x != 6 || z != 6) center.SetBlockRaw(x, 4, z, water, FluidState.Source);
        Assert.Single(center.GenerateMeshData(manager)!.FoamFeet!);
    }
}
