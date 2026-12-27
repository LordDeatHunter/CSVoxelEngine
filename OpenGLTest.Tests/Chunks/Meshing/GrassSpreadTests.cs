using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>
/// Turf lying on the tops of the blocks beside it (<c>GrassSpread</c>): its roots along the edge a block shares with it, a
/// corner where they only touch diagonally, nothing on a block that is no full dry open cube, the same from both mesh
/// paths, and a tail of the camera range only near chunks draw. Runs alone: the leaf style that turns it off is process-wide.
/// </summary>
[Collection("Leaf style")]
public sealed class GrassSpreadTests : IDisposable
{
    private static readonly Vector3 Turf = new(8, 8, 8);

    public GrassSpreadTests() => TestContent.EnsureLoaded();

    public void Dispose() => LeafStyle.Current = LeafStyle.Fancy;

    private static BlockType Grass => ContentRegistry.RequireBlock("grass");

    // The overlay quads of a chunk holding these cells
    private static List<Vertex[]> Overlays(bool greedy, params (Vector3 Cell, string Block)[] cells)
    {
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        foreach (var (at, block) in cells)
            center.SetBlockRaw((int)at.X, (int)at.Y, (int)at.Z, ContentRegistry.RequireBlock(block).Id, 0);
        center.SetBlockRaw((int)Turf.X, (int)Turf.Y, (int)Turf.Z, Grass.Id, 0);
        var mesh = center.GenerateMeshData(manager, greedy);
        Assert.NotNull(mesh);
        return mesh.Vertices.Chunk(4).Where(q => GrassSpread.IsOverlay(q[0])).ToList();
    }

    private static IEnumerable<Vector3> Around() =>
        from dx in Enumerable.Range(-1, 3)
        from dz in Enumerable.Range(-1, 3)
        where dx != 0 || dz != 0
        select new Vector3(dx, 0, dz);

    private static Vector3 Middle(Vertex[] quad) => quad.Aggregate(Vector3.Zero, (sum, v) => sum + v.Position) / quad.Length;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EveryBlockAroundTurfWearsItTowardTheTurf(bool greedy)
    {
        var overlays = Overlays(greedy, [.. Around().Select(d => (Turf + d, "stone"))]);
        foreach (var d in Around())
        {
            var on = overlays.Where(q => (Middle(q) - new Vector3(0, 1, 0)).Floor() == Turf + d).ToList();
            var corner = d.X != 0 && d.Z != 0;
            // Seen from above with +Z up, the block lies where its tile does on the sheet
            var tile = TextureAtlas.TileOf("grass_top_textureless" + (d.Z > 0 ? "_top" : d.Z < 0 ? "_bottom" : "")
                                                                   + (d.X > 0 ? "_right" : d.X < 0 ? "_left" : ""));
            // A strip lies on both quarters along the edge, a corner on the one quarter that touches the turf
            Assert.Equal(corner ? 1 : 2, on.Count);
            Assert.All(on.SelectMany(q => q), v =>
            {
                Assert.Equal(tile, v.Layer);
                Assert.True(v.IsBiomeTinted);
                Assert.Equal(Turf.Y + 1f, v.Position.Y);
                var local = v.Position - (Turf + d);
                Assert.Equal((local.X, 1f - local.Z), (v.Uv.X, v.Uv.Y));
            });
        }
        Assert.Equal(12, overlays.Count);
    }

    [Theory]
    [InlineData("cobblestone_slab")]
    [InlineData("glass")]
    [InlineData("oak_leaves")]
    [InlineData("grass")]
    public void OnlyAFullOpaqueBlockThatIsNoTurfTakesIt(string beside)
    {
        foreach (var greedy in new[] { true, false })
            Assert.Empty(Overlays(greedy, (Turf + Vector3.UnitX, beside)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ACoveredTopNeitherSpreadsNorTakesTurf(int covered)
    {
        foreach (var greedy in new[] { true, false })
            Assert.Empty(Overlays(greedy, (Turf + Vector3.UnitX, "stone"), (Turf + new Vector3(covered, 1, 0), "stone")));
    }

    [Fact]
    public void WaterOnTheBlockKeepsTurfOffIt()
    {
        foreach (var greedy in new[] { true, false })
            Assert.Empty(Overlays(greedy, (Turf + Vector3.UnitX, "stone"), (Turf + new Vector3(1, 1, 0), "water")));
    }

    [Fact]
    public void AStyleWithoutTheLeafFringeSpreadsNone()
    {
        LeafStyle.Current = LeafStyle.Fast;
        Assert.Empty(Overlays(true, (Turf + Vector3.UnitX, "stone")));
        LeafStyle.Current = LeafStyle.Balanced;
        Assert.NotEmpty(Overlays(true, (Turf + Vector3.UnitX, "stone")));
    }

    [Fact]
    public void FarChunksLeaveOutExactlyTheTurf()
    {
        var (manager, center) = ShadowCasterMeshTests.Soup(1);
        var mesh = center.GenerateMeshData(manager, greedy: true, shadowCasters: true)!;
        var ranges = ChunkIndexRanges.Of(mesh);
        var near = ranges.CameraIndexCount(fins: true, spread: true);
        var far = ranges.CameraIndexCount(fins: true, spread: false);

        Assert.True(near > far, "the soup spread no turf");
        for (var i = 0; i < near; i += 6)
            Assert.Equal(i >= far, GrassSpread.IsOverlay(mesh.Vertices[(int)mesh.Indices[i]]));
    }

    [Fact]
    public void TheTurfNeverReachesFartherThanTheLeafFringe()
    {
        for (var level = 0; level < FringeDistance.Names.Length; level++)
        {
            var fringe = FringeDistance.BlocksOf(level);
            Assert.InRange(FringeDistance.SpreadReach(fringe), 0f, fringe);
            Assert.True(float.IsFinite(FringeDistance.SpreadReach(fringe)));
        }
    }

    [Fact]
    public void BothMeshPathsLayTheSameTurf()
    {
        (Vector3, string)[] cells =
        [
            (Turf + new Vector3(1, 0, 0), "dirt"), (Turf + new Vector3(2, 0, 0), "grass"), (Turf + new Vector3(0, 0, 1), "sand"),
            (Turf + new Vector3(1, 0, 1), "stone"), (Turf + new Vector3(2, 1, 1), "stone"),
        ];
        Assert.Equal(Overlays(false, cells).Select(Describe).Order(), Overlays(true, cells).Select(Describe).Order());

        static string Describe(Vertex[] quad) => string.Join(";", quad.Select(v =>
            $"{v.Position} {v.PackedColor} {v.Uv} {v.Layer} {v.Sun} {v.Block} {v.Normal} {v.LightTint}"));
    }
}
