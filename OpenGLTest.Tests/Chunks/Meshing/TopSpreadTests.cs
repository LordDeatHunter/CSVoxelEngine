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
/// Blocks spreading onto the tops of the blocks beside them (<c>TopSpread</c>): a strip along the edge a block shares with
/// one, a corner where they only touch diagonally, the higher rank on the lower, nothing on a block that is no full dry
/// open cube, the same from both mesh paths, and a tail of the camera range only near chunks draw. Runs alone: the leaf style that turns it off is process-wide.
/// </summary>
[Collection("Leaf style")]
public sealed class TopSpreadTests : IDisposable
{
    private static readonly Vector3 Turf = new(8, 8, 8);

    public TopSpreadTests() => TestContent.EnsureLoaded();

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
        return mesh.Vertices.Chunk(4).Where(q => TopSpread.IsOverlay(q[0])).ToList();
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
    public void OnlyAFullOpaqueBlockOfALowerRankTakesIt(string beside)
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

    [Theory]
    [InlineData("cobblestone_slab", false)]
    [InlineData("glass", false)]
    [InlineData("oak_leaves", false)]
    [InlineData("wooden_chest", false)]
    [InlineData("tall_grass", true)]
    [InlineData("torch", true)]
    public void OnlyASolidBlockOnTopKeepsABlockFromSpreading(string above, bool spreads)
    {
        foreach (var greedy in new[] { true, false })
        foreach (var d in new[] { Vector3.UnitX, Vector3.UnitX + Vector3.UnitZ })
            Assert.Equal(spreads, Overlays(greedy, (Turf + d, "stone"), (Turf + Vector3.UnitY, above)).Count > 0);
    }

    [Fact]
    public void OfTwoBlocksThatSpreadTheHigherRankLiesOnTheOther()
    {
        string[] names = [.. ContentRegistry.BlockIds.Keys.Where(n => ContentRegistry.RequireBlock(n).Spreads)];
        foreach (var name in names)
        {
            var other = ContentRegistry.RequireBlock(name);
            var overlays = Overlays(true, (Turf + Vector3.UnitX, name));
            if (other.SpreadRank == Grass.SpreadRank)
            {
                Assert.Empty(overlays);
                continue;
            }
            var (upper, on) = other.SpreadRank > Grass.SpreadRank ? (other, Turf) : (Grass, Turf + Vector3.UnitX);
            Assert.NotEmpty(overlays);
            Assert.All(overlays, q =>
            {
                Assert.Contains(q[0].Layer, upper.SpreadTiles);
                Assert.Equal(on, (Middle(q) - new Vector3(0, 1, 0)).Floor());
            });
        }
    }

    [Fact]
    public void ATileLiesOnEveryQuarterItReachesAndNoOther()
    {
        // The planks' long ends reach past the middle of the block beside them, the grass blades do not
        var wide = false;
        foreach (var name in ContentRegistry.BlockIds.Keys.Where(n => ContentRegistry.RequireBlock(n) is { Spreads: true } t && t.SpreadRank != Grass.SpreadRank))
        foreach (var d in Around())
        {
            var overlays = Overlays(true, (Turf + 3 * Vector3.UnitZ, name), (Turf + 3 * Vector3.UnitZ + d, "stone"))
                .Where(q => q[0].Layer == ContentRegistry.RequireBlock(name).SpreadTiles[BlockType.SpreadIndex(-(int)d.X, -(int)d.Z)]).ToList();
            var tile = overlays[0][0].Layer;
            var reached = Enumerable.Range(0, 4).Count(quarter => TextureAtlas.HasTexels(tile, quarter & 1, quarter >> 1));
            Assert.Equal(reached, overlays.Count);
            Assert.All(overlays, q =>
            {
                var uv = q.Aggregate(Vector2.Zero, (sum, v) => sum + v.Uv) / 4;
                Assert.True(TextureAtlas.HasTexels(tile, uv.X > 0.5f ? 1 : 0, uv.Y > 0.5f ? 1 : 0));
            });
            wide |= d.Z == 0 && reached == 4;
        }
        Assert.True(wide, "no block's strip reaches past the middle");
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
            Assert.Equal(i >= far, TopSpread.IsOverlay(mesh.Vertices[(int)mesh.Indices[i]]));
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
