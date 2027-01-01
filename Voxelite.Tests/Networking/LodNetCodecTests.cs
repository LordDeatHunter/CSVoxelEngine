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

/// <summary>The far-LOD wire codec.</summary>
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
        var source = Sample([new LodGroup(0, 3, 2, 0, 1), new LodGroup(1, 3, -1, 4, 1), new LodGroup(1, 3, -1, LodGroup.Water, 1)]);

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

    [Theory]
    [InlineData(4, 3)]                  // past the end of the opaque list
    [InlineData(4, 1)]                  // short of it
    [InlineData(LodGroup.Water, 2)]     // water where the opaque mesh's belongs
    [InlineData(LodGroup.Water + 1, 2)] // no such direction
    public void GroupsThatDoNotCoverTheirMeshesAreRefused(byte face, ushort quads)
    {
        var bad = Sample([new LodGroup(0, 0, 0, face, quads), new LodGroup(0, 0, 0, LodGroup.Water, 1)]);
        Assert.Throws<InvalidDataException>(() => LodNetCodec.Encode(bad));

        // A payload carrying it is refused on decode as well
        var good = LodNetCodec.Encode(Sample([new LodGroup(0, 0, 0, 4, 2), new LodGroup(0, 0, 0, LodGroup.Water, 1)]));
        var groupAt = good.Length - 14;
        good[groupAt + 4] = face;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(good.AsSpan(groupAt + 5), quads);
        Assert.Throws<InvalidDataException>(() => LodNetCodec.Decode(good));
    }
}
