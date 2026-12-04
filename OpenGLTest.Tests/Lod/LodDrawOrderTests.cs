using System.Collections.Generic;
using VoxelEngine.Lod;
using Xunit;

namespace VoxelEngine.Tests.Lod;

/// <summary>
/// The LOD passes submit through <c>ChunkDrawBatch</c>, and <c>glMultiDrawElementsIndirect</c> executes its commands in
/// array order, so the sorts in <c>TerrainPasses</c> are the submission order: opaque regions front to back, so the
/// near ones fill the depth buffer first, and water sheets back to front, so they blend over what lies behind them.
/// The levels need no order of their own, since no two of them ever draw the same chunk volume.
/// </summary>
public sealed class LodDrawOrderTests
{
    private static List<float> Distances() => [400f, 100f, 900f, 25f];

    [Fact]
    public void OpaqueRegionsDrawFrontToBack()
    {
        var list = Distances();
        list.Sort(LodRegion.CompareOpaqueDraw);
        Assert.Equal([25f, 100f, 400f, 900f], list);
    }

    [Fact]
    public void WaterSheetsDrawBackToFront()
    {
        var list = Distances();
        list.Sort(LodRegion.CompareWaterDraw);
        Assert.Equal([900f, 400f, 100f, 25f], list);
    }
}
