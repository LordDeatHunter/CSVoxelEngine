using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using VoxelEngine.Chunks;
using VoxelEngine.Data;
using VoxelEngine.Lod;

namespace VoxelEngine.Networking;

/// <summary>
/// The checked wire form of one far-LOD region (<see cref="LodMeshData"/>): a fixed header, the opaque and water
/// vertex lists, and the chunk-volume group table (<see cref="LodGroup"/>). Every four vertices are one quad of the same
/// six indices, so the indices do not travel: <see cref="Decode"/> writes them. A single raw array is divided
/// into bounded pages by the transport; every count and product is checked before the first list or GPU allocation,
/// and every group must address whole quads inside its list.
/// </summary>
public static class LodNetCodec
{
    private const int Magic = 0x41444f4c; // LODA, little endian
    private const int HeaderWords = 18;
    private const int HeaderBytes = HeaderWords * sizeof(int);
    private const int GroupBytes = 20;
    public const int MaxLogicalBytes = 12 * 1024 * 1024;

    // Every chunk volume of a region's columns over the whole representable band
    private static int MaxGroupsAt(int level)
    {
        var span = LodRegion.Levels[level].RegionBlocks / Chunk.Size;
        return span * span * (short.MaxValue + 1) / Chunk.Size;
    }

    public static byte[] Encode(LodMeshData data)
    {
        if (data.Level < 0 || data.Level >= LodRegion.Levels.Length ||
            !float.IsFinite(data.YMin) || !float.IsFinite(data.YMax) || data.YMin > data.YMax ||
            data.Vertices.Count > LodRegion.MaxVertices || data.WaterVertices.Count > LodRegion.MaxWaterVertices ||
            data.Groups.Length > MaxGroupsAt(data.Level))
            throw new InvalidDataException("Unsupported LOD region.");
        var total = Size(data.Vertices.Count, data.WaterVertices.Count, data.Groups.Length);
        if (total < 0) throw new InvalidDataException("LOD region length exceeds its logical bound.");
        if (!AreQuads(data.Vertices.Count, data.Indices) || !AreQuads(data.WaterVertices.Count, data.WaterIndices))
            throw new InvalidDataException("LOD indices are not whole quads.");
        CheckGroups(data.Level, data.Groups, data.Indices.Count, data.WaterIndices.Count);

        var bytes = new byte[total];
        Span<int> h = stackalloc int[HeaderWords];
        h[0] = Magic;
        h[1] = data.Level;
        h[2] = data.X;
        h[3] = data.Z;
        h[4] = BitConverter.SingleToInt32Bits(data.YMin);
        h[5] = BitConverter.SingleToInt32Bits(data.YMax);
        h[6] = data.Vertices.Count;
        h[7] = data.WaterVertices.Count;
        h[8] = data.Groups.Length;
        for (var i = 0; i < h.Length; i++) PutInt(bytes, i * 4, h[i]);
        var at = HeaderBytes;
        Copy(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(data.Vertices)));
        Copy(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(data.WaterVertices)));
        foreach (var g in data.Groups)
        {
            bytes[at] = g.Ci;
            bytes[at + 1] = g.Cj;
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(at + 2), g.Cy);
            PutInt(bytes, at + 4, g.OpaqueFirst);
            PutInt(bytes, at + 8, g.OpaqueCount);
            PutInt(bytes, at + 12, g.WaterFirst);
            PutInt(bytes, at + 16, g.WaterCount);
            at += GroupBytes;
        }

        if (at != bytes.Length) throw new InvalidDataException("LOD size calculation drifted.");
        return bytes;

        void Copy(ReadOnlySpan<byte> span)
        {
            span.CopyTo(bytes.AsSpan(at));
            at += span.Length;
        }
    }

    public static LodMeshData Decode(byte[] payload, WireIds? wire = null)
    {
        if (payload.Length < HeaderBytes || payload.Length > MaxLogicalBytes)
            throw new InvalidDataException("LOD logical payload length is invalid.");
        int H(int i) => GetInt(payload, i * 4);
        if (H(0) != Magic)
            throw new InvalidDataException("LOD schema is invalid.");
        for (var i = 9; i < HeaderWords; i++)
            if (H(i) != 0) throw new InvalidDataException("LOD schema is invalid.");
        var level = H(1);
        if (level < 0 || level >= LodRegion.Levels.Length)
            throw new InvalidDataException("LOD level is invalid.");
        var yMin = BitConverter.Int32BitsToSingle(H(4));
        var yMax = BitConverter.Int32BitsToSingle(H(5));
        if (!float.IsFinite(yMin) || !float.IsFinite(yMax) || yMin > yMax)
            throw new InvalidDataException("LOD bounds are invalid.");
        int nv = H(6), nwv = H(7), ng = H(8);
        if (nv is < 0 or > LodRegion.MaxVertices || nwv is < 0 or > LodRegion.MaxWaterVertices || nv % 4 != 0 ||
            nwv % 4 != 0 || ng < 0 || ng > MaxGroupsAt(level) || Size(nv, nwv, ng) != payload.Length)
            throw new InvalidDataException("LOD section lengths or counts are invalid.");
        var originX = (long)H(2) * LodRegion.Levels[level].RegionBlocks;
        var originZ = (long)H(3) * LodRegion.Levels[level].RegionBlocks;
        if (originX is < int.MinValue or > int.MaxValue || originZ is < int.MinValue or > int.MaxValue)
            throw new InvalidDataException("LOD region origin is outside representable world space.");

        var at = HeaderBytes;
        var vertices = ReadVertices(nv);
        var indices = QuadIndices(nv);
        var waterVertices = ReadVertices(nwv);
        var waterIndices = QuadIndices(nwv);
        var groups = new LodGroup[ng];
        for (var i = 0; i < ng; i++)
        {
            groups[i] = new LodGroup(payload[at], payload[at + 1],
                BinaryPrimitives.ReadInt16LittleEndian(payload.AsSpan(at + 2)), GetInt(payload, at + 4),
                GetInt(payload, at + 8), GetInt(payload, at + 12), GetInt(payload, at + 16));
            at += GroupBytes;
        }

        CheckGroups(level, groups, indices.Count, waterIndices.Count);
        if (at != payload.Length) throw new InvalidDataException("LOD tail length is invalid.");
        return new LodMeshData(level, H(2), H(3), vertices, indices, waterVertices, waterIndices, yMin, yMax, groups);

        List<Vertex> ReadVertices(int count)
        {
            var data = MemoryMarshal.Cast<byte, Vertex>(payload.AsSpan(at, count * (int)Vertex.Size));
            var list = new List<Vertex>(count);
            foreach (var vertex in data)
            {
                var v = vertex;
                if (!float.IsFinite(v.Position.X) || !float.IsFinite(v.Position.Y) ||
                    !float.IsFinite(v.Position.Z) || !float.IsFinite(v.Uv.X) || !float.IsFinite(v.Uv.Y))
                    throw new InvalidDataException("LOD vertex is nonfinite.");
                if (wire is not null) v.Layer = wire.TileToLocal(v.Layer);
                list.Add(v);
            }

            at += count * (int)Vertex.Size;
            return list;
        }
    }

    // The indices of a list of quads, four vertices each: what the LOD mesher writes
    private static List<uint> QuadIndices(int vertices)
    {
        var indices = new List<uint>(vertices / 4 * 6);
        for (var start = 0u; start < vertices; start += 4)
            indices.AddRange([start, start + 1, start + 2, start, start + 2, start + 3]);
        return indices;
    }

    private static bool AreQuads(int vertices, List<uint> indices)
    {
        if (vertices % 4 != 0 || indices.Count != vertices / 4 * 6) return false;
        var span = CollectionsMarshal.AsSpan(indices);
        var start = 0u;
        for (var i = 0; i < span.Length; i += 6, start += 4)
            if (!span.Slice(i, 6).SequenceEqual([start, start + 1, start + 2, start, start + 2, start + 3])) return false;
        return true;
    }

    // Each group owns whole quads inside its list, in a column of the region
    private static void CheckGroups(int level, LodGroup[] groups, int indices, int waterIndices)
    {
        var span = LodRegion.Levels[level].RegionBlocks / Chunk.Size;
        foreach (var g in groups)
        {
            if (g.Ci >= span || g.Cj >= span ||
                g.OpaqueFirst < 0 || g.OpaqueCount < 0 || g.OpaqueFirst % 6 != 0 || g.OpaqueCount % 6 != 0 ||
                (long)g.OpaqueFirst + g.OpaqueCount > indices ||
                g.WaterFirst < 0 || g.WaterCount < 0 || g.WaterFirst % 6 != 0 || g.WaterCount % 6 != 0 ||
                (long)g.WaterFirst + g.WaterCount > waterIndices)
                throw new InvalidDataException("LOD group is invalid.");
        }
    }

    private static int Size(int nv, int nwv, int ng)
    {
        var bytes = HeaderBytes + ((long)nv + nwv) * Vertex.Size + (long)ng * GroupBytes;
        return bytes > MaxLogicalBytes ? -1 : (int)bytes;
    }

    private static int GetInt(ReadOnlySpan<byte> bytes, int at) =>
        BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(at, 4));

    private static void PutInt(Span<byte> bytes, int at, int value) =>
        BinaryPrimitives.WriteInt32LittleEndian(bytes.Slice(at, 4), value);
}
