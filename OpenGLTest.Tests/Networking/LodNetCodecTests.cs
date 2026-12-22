using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Lod;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>
/// The far-LOD wire codec: a server-built region mesh and its chunk-volume group table survive the round trip
/// exactly, since a client renders it without being able to build it, and a group that addresses anything but whole
/// quads inside its list is refused before any allocation reaches the GPU.
/// </summary>
public sealed class LodNetCodecTests
{
    private static List<Vertex> Quad(float y, byte alpha) =>
    [
        new(new Vector3(0f, y, 0f), 10, 20, 30, alpha, new Vector2(0f, 0f), 7),
        new(new Vector3(2f, y, 0f), 10, 20, 30, alpha, new Vector2(1f, 0f), 7),
        new(new Vector3(2f, y, 2f), 10, 20, 30, alpha, new Vector2(1f, 1f), 7),
        new(new Vector3(0f, y, 2f), 10, 20, 30, alpha, new Vector2(0f, 1f), 7),
    ];

    private static List<uint> QuadIndices(int quads)
    {
        var indices = new List<uint>();
        for (var q = 0; q < quads; q++)
            indices.AddRange(new[] { 0, 1, 2, 0, 2, 3 }.Select(i => (uint)(q * 4 + i)));
        return indices;
    }

    private static LodMeshData Sample(LodGroup[] groups) =>
        new(1, -3, 4, [.. Quad(40f, 255), .. Quad(41f, 255)], QuadIndices(2), Quad(62.9f, 254), QuadIndices(1), 40f, 90f, groups);

    [Fact]
    public void ARegionMeshAndItsGroupsRoundTripExactly()
    {
        var source = Sample([new LodGroup(0, 3, 2, 0, 6, 0, 0), new LodGroup(1, 3, -1, 6, 6, 0, 6)]);

        var decoded = LodNetCodec.Decode(LodNetCodec.Encode(source));

        Assert.Equal((source.Level, source.X, source.Z), (decoded.Level, decoded.X, decoded.Z));
        Assert.Equal((source.YMin, source.YMax), (decoded.YMin, decoded.YMax));
        Assert.Equal(source.Indices, decoded.Indices);
        Assert.Equal(source.WaterIndices, decoded.WaterIndices);
        Assert.Equal(source.Groups, decoded.Groups);
        Assert.Equal(source.Vertices.Count, decoded.Vertices.Count);
        for (var i = 0; i < source.Vertices.Count; i++)
        {
            Assert.Equal(source.Vertices[i].Position, decoded.Vertices[i].Position);
            Assert.Equal(source.Vertices[i].PackedColor, decoded.Vertices[i].PackedColor);
            Assert.Equal(source.Vertices[i].Uv, decoded.Vertices[i].Uv);
            Assert.Equal(source.Vertices[i].Layer, decoded.Vertices[i].Layer);
        }

        Assert.Equal(source.WaterVertices[0].Position, decoded.WaterVertices[0].Position);
    }

    /// <summary>The densest region the mesher may build still travels: its limits and the transfer's belong together.</summary>
    [Fact]
    public void ARegionAtTheMeshersLimitsRoundTrips()
    {
        var vertices = Enumerable.Repeat(Quad(40f, 255), LodRegion.MaxVertices / 4).SelectMany(q => q).ToList();
        var water = Enumerable.Repeat(Quad(62f, 254), LodRegion.MaxWaterVertices / 4).SelectMany(q => q).ToList();
        var source = new LodMeshData(0, 0, 0, vertices, QuadIndices(vertices.Count / 4), water, QuadIndices(water.Count / 4),
            40f, 62f, [new LodGroup(0, 0, 2, 0, vertices.Count / 4 * 6, 0, water.Count / 4 * 6)]);

        var decoded = LodNetCodec.Decode(LodNetCodec.Encode(source));

        Assert.Equal(source.Vertices.Count, decoded.Vertices.Count);
        Assert.Equal(source.Indices, decoded.Indices);
        Assert.Equal(source.WaterIndices, decoded.WaterIndices);
    }

    /// <summary>The indices are left off the wire, so a mesh they could not be rebuilt for must not be sent.</summary>
    [Fact]
    public void AMeshOfAnythingButWholeQuadsIsRefused()
    {
        var bad = new LodMeshData(0, 0, 0, Quad(40f, 255), [0, 2, 1, 0, 2, 3], [], [], 40f, 40f, []);
        Assert.Throws<InvalidDataException>(() => LodNetCodec.Encode(bad));
    }

    [Fact]
    public void AnEmptyRegionRoundTrips()
    {
        var decoded = LodNetCodec.Decode(LodNetCodec.Encode(new LodMeshData(0, 0, 0, [], [], [], [], 0f, 0f, [])));

        Assert.Empty(decoded.Vertices);
        Assert.Empty(decoded.WaterVertices);
        Assert.Empty(decoded.Groups);
    }

    [Theory]
    [InlineData(0, 6, 0, 3)]  // not whole quads
    [InlineData(6, 12, 0, 0)] // past the end of the opaque list
    [InlineData(0, 0, 6, 6)]  // past the end of the water list
    public void AGroupOutsideWholeQuadsOfItsListIsRefused(int opaqueFirst, int opaqueCount, int waterFirst,
        int waterCount)
    {
        var bad = Sample([new LodGroup(0, 0, 0, opaqueFirst, opaqueCount, waterFirst, waterCount)]);
        Assert.Throws<InvalidDataException>(() => LodNetCodec.Encode(bad));

        // A payload carrying it is refused on decode as well
        var good = LodNetCodec.Encode(Sample([new LodGroup(0, 0, 0, 0, 6, 0, 0)]));
        var groupAt = good.Length - 20;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(good.AsSpan(groupAt + 4), opaqueFirst);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(good.AsSpan(groupAt + 8), opaqueCount);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(good.AsSpan(groupAt + 12), waterFirst);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(good.AsSpan(groupAt + 16), waterCount);
        Assert.Throws<InvalidDataException>(() => LodNetCodec.Decode(good));
    }

    [Fact]
    public void AGroupOutsideItsRegionsColumnsIsRefused()
    {
        var span = (byte)(LodRegion.Levels[1].RegionBlocks / Chunk.Size);
        Assert.Throws<InvalidDataException>(() => LodNetCodec.Encode(Sample([new LodGroup(span, 0, 0, 0, 6, 0, 0)])));
    }
}
