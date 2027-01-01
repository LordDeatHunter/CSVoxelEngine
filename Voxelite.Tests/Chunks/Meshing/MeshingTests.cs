using System;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

public sealed class MeshingTests
{
    public MeshingTests() => TestContent.EnsureLoaded();

    [Fact]
    public void SharedFaceIsCulledBetweenCubes()
    {
        // Under a complete roof so light is uniform: the two cubes' shared face is culled
        // and the greedy pass merges the remaining coplanar pairs (+-Y, +-Z) into six quads
        var (manager, center) = MeshTestWorld.DarkRoofArea(MeshTestWorld.HighAbove);
        var stone = ContentRegistry.RequireBlock("stone").Id;
        center.SetBlockRaw(8, 8, 8, stone, 0);
        center.SetBlockRaw(9, 8, 8, stone, 0);

        var mesh = center.GenerateMeshData(manager);
        Assert.NotNull(mesh);
        Assert.All(mesh.Vertices, vertex =>
        {
            Assert.Equal((byte)0, vertex.Sun);
            Assert.Equal((byte)0, vertex.Block);
        });
        Assert.Equal(24, mesh.Vertices.Count);
        Assert.Equal(36, mesh.Indices.Count);

        // The per-quad path keeps the ten faces apart
        var scalar = center.GenerateMeshData(manager, greedy: false);
        Assert.NotNull(scalar);
        Assert.Equal(40, scalar.Vertices.Count);
        Assert.Equal(60, scalar.Indices.Count);
    }

    [Fact]
    public void MissingFaceNeighborAbandonsTheBuild()
    {
        var (manager, center) = MeshTestWorld.WalledArea();
        manager.Chunks.TryRemove(Vector3.UnitX, out _);

        Assert.Null(center.GenerateMeshData(manager));
    }

    [Fact]
    public void AnEmptyBuildLeavesNoNeighborForTheNextBuildOnThisThread()
    {
        var (manager, center) = MeshTestWorld.WalledArea();
        Assert.NotNull(center.GenerateMeshData(manager));

        manager.Chunks.TryRemove(Vector3.UnitX, out _);

        Assert.Null(center.GenerateMeshData(manager));
    }

    // One air cell in the neighbor plane that touches the center exposes exactly one face,
    // which also pins the orientation of each boundary plane the fast path inspects.
    [Theory]
    [InlineData(1, 0, 0, 0, 8, 8)]
    [InlineData(-1, 0, 0, 15, 8, 8)]
    [InlineData(0, 1, 0, 8, 0, 8)]
    [InlineData(0, -1, 0, 8, 15, 8)]
    [InlineData(0, 0, 1, 8, 8, 0)]
    [InlineData(0, 0, -1, 8, 8, 15)]
    public void HoleInNeighborPlaneEmitsOneFace(int ox, int oy, int oz, int hx, int hy, int hz)
    {
        var (manager, center) = MeshTestWorld.WalledArea();
        MeshTestWorld.FillWalledArea(manager, ContentRegistry.RequireBlock("stone").Id);
        manager.Chunks[new Vector3(ox, oy, oz)].SetBlockRaw(hx, hy, hz, 0, 0);

        var mesh = center.GenerateMeshData(manager);
        Assert.NotNull(mesh);
        Assert.Equal(4, mesh.Vertices.Count);
        Assert.Equal(6, mesh.Indices.Count);
    }

    [Fact]
    public void VertexPackingRoundTrips()
    {
        Assert.Equal(32u, Vertex.Size);
        // Tile-local UVs are floats: a merged quad spans whole tiles, a font glyph a sub-texel
        // rectangle, and both have to come back exactly
        var v = new Vertex(new Vector3(1f, 2f, 3f), 10, 20, 30, 255,
            new Vector2(13.5f, 0.25f), 300, 7f / 15f, 3f / 15f, new Vector3(0f, 0f, 1f), 1f);
        Assert.Equal(13.5f, v.UV.X);
        Assert.Equal(0.25f, v.UV.Y);
        Assert.Equal(300, v.Layer);
        Assert.Equal(0, v.WaterSurface);
        // The single-slice overload lands on layer 0 with the UV untouched
        var sprite = new Vertex(Vector3.Zero, 255, 255, 255, 255, new Vector2(0.125f, 0.875f));
        Assert.Equal(0, sprite.Layer);
        Assert.Equal(0.125f, sprite.UV.X);
        Assert.Equal(7f / 15f, v.Sun / 255f, 3);
        Assert.Equal(3f / 15f, v.Block / 255f, 3);
        Assert.Equal(1, v.Normal & 7);
        Assert.True(v.IsSwaying);
        foreach (var (normal, index) in new[]
                 {
                     (new Vector3(0, 0, -1), 0), (new Vector3(0, 0, 1), 1),
                     (new Vector3(-1, 0, 0), 2), (new Vector3(1, 0, 0), 3),
                     (new Vector3(0, 1, 0), 4), (new Vector3(0, -1, 0), 5),
                 })
            Assert.Equal(index, new Vertex(Vector3.Zero, 255, 255, 255, 255,
                Vector2.Zero, 1f, 0f, normal, 0f).Normal);

        // Bit 3 rides alongside the face index rather than replacing it
        var submerged = new Vertex(Vector3.Zero, 255, 255, 255, 255,
            Vector2.Zero, 1f, 0f, Vector3.UnitY, 0f, submerged: true);
        Assert.Equal(4 | 8, submerged.Normal);
        Assert.Equal(4, submerged.Normal & 7);

        // The 10-bit block-light tint code shares the attribute-5 ushort with the face and flag
        // bits: every code round-trips without disturbing them, and vice versa
        for (var tint = 0; tint < 1024; tint++)
        {
            var t = new Vertex(Vector3.Zero, 255, 255, 255, 255, Vector2.Zero, 0, 1f, 0f,
                -Vector3.UnitX, 1f, submerged: true, tint: (ushort)tint);
            Assert.Equal(tint, t.BlockTint);
            Assert.Equal(2, t.Normal & 7);
            Assert.True(t.IsSubmerged);
            Assert.True(t.IsSwaying);

            // A normal off the axes replaces the face code alone
            var tilted = new Vertex(Vector3.Zero, 255, 255, 255, 255, Vector2.Zero, 0, 1f, 0f, tint: (ushort)tint);
            tilted.SetModelNormal(Vector3.Normalize(new Vector3(1f, 2f, -3f)));
            Assert.Equal(tint, tilted.BlockTint);
            Assert.False(tilted.IsSubmerged || tilted.IsBiomeTinted || tilted.IsSwaying);
        }

        // The baked water surface survives its quarter-block quantization
        foreach (var y in new[] { -44f, -0.25f, 0f, 8f / 9f, 12.75f, 200.5f })
        {
            var encoded = Vertex.EncodeWaterSurface(y);
            Assert.NotEqual(0, encoded);
            Assert.True(MathF.Abs(Vertex.DecodeWaterSurface(encoded) - y) <= 1f / 8f, $"{y}");
        }

        // Every surface code names a higher surface than the one before it
        for (var code = 2; code <= 127; code++)
            Assert.True(WaterSurfaceCodes.DecodeSurfaceCode(-32, code) > WaterSurfaceCodes.DecodeSurfaceCode(-32, code - 1), $"code {code}");
    }

    [Fact]
    public void ClearingBorderCellExposesNeighborFace()
    {
        // High above the terrain so sunlight is uniform: only culling decides the face count.
        var h = MeshTestWorld.HighAbove;
        var manager = new ChunkManager(null!);
        var eastPos = h + Vector3.UnitX;
        foreach (var pos in new[] { eastPos, h, eastPos + Vector3.UnitX, eastPos + Vector3.UnitY,
            eastPos - Vector3.UnitY, eastPos + Vector3.UnitZ, eastPos - Vector3.UnitZ })
        {
            var chunk = new Chunk(null!, pos, generateBlockData: false);
            chunk.IsBlockDataReady = true;
            manager.Chunks[pos] = chunk;
        }

        var stone = ContentRegistry.RequireBlock("stone").Id;
        manager.Chunks[h].SetBlockRaw(15, 8, 8, stone, 0);
        var east = manager.Chunks[eastPos];
        east.SetBlockRaw(0, 8, 8, stone, 0);

        // The neighbor's west face is culled against the border cell: five faces remain.
        var before = east.GenerateMeshData(manager);
        Assert.NotNull(before);
        Assert.Equal(20, before.Vertices.Count);
        Assert.Equal(30, before.Indices.Count);

        // Clearing the border cell brings the sixth face back with no other change.
        manager.Chunks[h].SetBlockRaw(15, 8, 8, 0, 0);
        var after = east.GenerateMeshData(manager);
        Assert.NotNull(after);
        Assert.Equal(24, after.Vertices.Count);
        Assert.Equal(36, after.Indices.Count);
    }
}
