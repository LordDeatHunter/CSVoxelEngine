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
/// vertex and index lists, and the chunk-volume group table (<see cref="LodGroup"/>). A single raw array is divided
/// into bounded pages by the transport; every count and product is checked before the first list or GPU allocation,
/// and every group must address whole quads inside its list.
/// </summary>
public static class LodNetCodec
{
    private const int Magic = 0x41444f4c; // LODA, little endian
    private const int HeaderWords = 18;
    private const int HeaderBytes = HeaderWords * sizeof(int);
    private const int GroupBytes = 20;
    private const int MaxVertices = ushort.MaxValue + 1;
    private const int MaxIndices = MaxVertices / 4 * 6;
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
            data.Vertices.Count > MaxVertices || data.Indices.Count > MaxIndices ||
            data.WaterVertices.Count > MaxVertices || data.WaterIndices.Count > MaxIndices ||
            data.Groups.Length > MaxGroupsAt(data.Level))
            throw new InvalidDataException("Unsupported LOD region.");
        var total = Size(data.Vertices.Count, data.Indices.Count, data.WaterVertices.Count, data.WaterIndices.Count,
            data.Groups.Length);
        if (total < 0) throw new InvalidDataException("LOD region length exceeds its logical bound.");
        foreach (var index in data.Indices)
            if (index >= data.Vertices.Count) throw new InvalidDataException("LOD terrain index is invalid.");
        foreach (var index in data.WaterIndices)
            if (index >= data.WaterVertices.Count) throw new InvalidDataException("LOD water index is invalid.");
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
        h[7] = data.Indices.Count;
        h[8] = data.WaterVertices.Count;
        h[9] = data.WaterIndices.Count;
        h[10] = data.Groups.Length;
        for (var i = 0; i < h.Length; i++) PutInt(bytes, i * 4, h[i]);
        var at = HeaderBytes;
        Copy(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(data.Vertices)));
        CopyIndices(data.Indices);
        Copy(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(data.WaterVertices)));
        CopyIndices(data.WaterIndices);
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

        // The wire keeps a region's indices 16-bit: Encode refused anything past MaxVertices above
        void CopyIndices(List<uint> indices)
        {
            foreach (var index in indices)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(at), (ushort)index);
                at += sizeof(ushort);
            }
        }
    }

    public static LodMeshData Decode(byte[] payload, WireIds? wire = null)
    {
        if (payload.Length < HeaderBytes || payload.Length > MaxLogicalBytes)
            throw new InvalidDataException("LOD logical payload length is invalid.");
        int H(int i) => GetInt(payload, i * 4);
        if (H(0) != Magic)
            throw new InvalidDataException("LOD schema is invalid.");
        for (var i = 11; i < HeaderWords; i++)
            if (H(i) != 0) throw new InvalidDataException("LOD schema is invalid.");
        var level = H(1);
        if (level < 0 || level >= LodRegion.Levels.Length)
            throw new InvalidDataException("LOD level is invalid.");
        var yMin = BitConverter.Int32BitsToSingle(H(4));
        var yMax = BitConverter.Int32BitsToSingle(H(5));
        if (!float.IsFinite(yMin) || !float.IsFinite(yMax) || yMin > yMax)
            throw new InvalidDataException("LOD bounds are invalid.");
        int nv = H(6), ni = H(7), nwv = H(8), nwi = H(9), ng = H(10);
        if (nv is < 0 or > MaxVertices || ni is < 0 or > MaxIndices || nwv is < 0 or > MaxVertices ||
            nwi is < 0 or > MaxIndices || ng < 0 || ng > MaxGroupsAt(level) ||
            Size(nv, ni, nwv, nwi, ng) != payload.Length)
            throw new InvalidDataException("LOD section lengths or counts are invalid.");
        var originX = (long)H(2) * LodRegion.Levels[level].RegionBlocks;
        var originZ = (long)H(3) * LodRegion.Levels[level].RegionBlocks;
        if (originX is < int.MinValue or > int.MaxValue || originZ is < int.MinValue or > int.MaxValue)
            throw new InvalidDataException("LOD region origin is outside representable world space.");

        var at = HeaderBytes;
        var vertices = ReadVertices(nv);
        var indices = ReadIndices(ni, nv);
        var waterVertices = ReadVertices(nwv);
        var waterIndices = ReadIndices(nwi, nwv);
        var groups = new LodGroup[ng];
        for (var i = 0; i < ng; i++)
        {
            groups[i] = new LodGroup(payload[at], payload[at + 1],
                BinaryPrimitives.ReadInt16LittleEndian(payload.AsSpan(at + 2)), GetInt(payload, at + 4),
                GetInt(payload, at + 8), GetInt(payload, at + 12), GetInt(payload, at + 16));
            at += GroupBytes;
        }

        CheckGroups(level, groups, ni, nwi);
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

        List<uint> ReadIndices(int count, int vertexCount)
        {
            var data = MemoryMarshal.Cast<byte, ushort>(payload.AsSpan(at, count * 2));
            var list = new List<uint>(count);
            foreach (var index in data)
            {
                if (index >= vertexCount) throw new InvalidDataException("LOD index is outside its vertex section.");
                list.Add(index);
            }

            at += count * 2;
            return list;
        }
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

    private static int Size(int nv, int ni, int nwv, int nwi, int ng)
    {
        if (nv < 0 || ni < 0 || nwv < 0 || nwi < 0 || ng < 0) return -1;
        var bytes = (long)HeaderBytes + ((long)nv + nwv) * Vertex.Size + ((long)ni + nwi) * 2 + (long)ng * GroupBytes;
        return bytes > MaxLogicalBytes ? -1 : (int)bytes;
    }

    private static int GetInt(ReadOnlySpan<byte> bytes, int at) =>
        BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(at, 4));

    private static void PutInt(Span<byte> bytes, int at, int value) =>
        BinaryPrimitives.WriteInt32LittleEndian(bytes.Slice(at, 4), value);
}
