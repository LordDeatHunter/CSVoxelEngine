using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using VoxelEngine.Config;
using VoxelEngine.Data;
using VoxelEngine.Effects.Flora;
using VoxelEngine.Rendering;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// Where in its cell a chunk's camera geometry lies, for the occlusion cull (<see cref="HizOcclusion"/>): the bounds of
/// all of it, and for each part of the index list (the solid part's six face buckets and everything after them) which of
/// <see cref="Grid"/> cubed equal boxes of those bounds hold any. The cull tests only those boxes, so the air of a chunk
/// never keeps its draws alive. Both are conservative: a swaying vertex counts with all the ground the wind can move it
/// over and a plant's also with all a body can push it over, and a quad marks every box its own box touches.
/// </summary>
public readonly struct ChunkOccupancy
{
    /// <summary>Boxes per axis; its cube is the bits of a mask.</summary>
    public const int Grid = PostProcessConfig.ChunkOcclusionSubBoxes;

    /// <summary>The mask of a draw that may lie anywhere in its bounds.</summary>
    public const ulong Everywhere = ulong.MaxValue;

    // The bounds are bytes of 1/8 block from 4 blocks outside the chunk, past anything a mesh reaches
    internal const float Unit = 1f / 8f;
    internal const float Origin = -4f;

    private const int RestPart = FaceBucketEnds.Count;
    private const int IndicesPerQuad = 6;

    // How far a box is grown for the float steps between here and the shader's own cut of the bounds, in blocks
    private const float Slack = 1f / 256f;

    [InlineArray(RestPart + 1)]
    private struct Masks
    {
        private ulong _mask;
    }

    private readonly Masks _masks;

    /// <summary>The low corner of the bounds, one byte per axis (<see cref="Corner"/>).</summary>
    public uint PackedMin { get; }

    /// <summary>The high corner of the bounds, one byte per axis (<see cref="Corner"/>).</summary>
    public uint PackedMax { get; }

    private ChunkOccupancy(uint packedMin, uint packedMax, in Masks masks)
    {
        PackedMin = packedMin;
        PackedMax = packedMax;
        _masks = masks;
    }

    /// <summary>A packed corner in the chunk's own space.</summary>
    internal static Vector3 Corner(uint packed) =>
        new Vector3(packed & 255, packed >> 8 & 255, packed >> 16 & 255) * Unit + new Vector3(Origin);

    /// <summary>The occupancy of the camera range, the first <paramref name="cameraCount"/> of
    /// <paramref name="indices"/>, whose solid part's buckets end at <paramref name="solidEnds"/>.</summary>
    internal static ChunkOccupancy Of(ReadOnlySpan<Vertex> vertices, ReadOnlySpan<uint> indices, int cameraCount,
        in FaceBucketEnds solidEnds)
    {
        if (cameraCount == 0) return default;

        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        for (var i = 0; i < cameraCount; i += IndicesPerQuad)
        {
            QuadBox(vertices, indices.Slice(i, IndicesPerQuad), out var a, out var b);
            low = Vector3.Min(low, a);
            high = Vector3.Max(high, b);
        }

        var packedMin = Pack(low, up: false);
        var packedMax = Pack(high, up: true);
        var min = Corner(packedMin);
        var perBlock = new Vector3(Grid) / (Corner(packedMax) - min);

        var masks = new Masks();
        var start = 0;
        for (var part = 0; part <= RestPart; part++)
        {
            var end = part < RestPart ? solidEnds[part] : cameraCount;
            var mask = 0ul;
            for (var i = start; i < end; i += IndicesPerQuad)
            {
                QuadBox(vertices, indices.Slice(i, IndicesPerQuad), out var a, out var b);
                mask |= Boxes((a - min) * perBlock, (b - min) * perBlock);
            }

            masks[part] = mask;
            start = Math.Max(start, end);
        }

        return new ChunkOccupancy(packedMin, packedMax, masks);
    }

    /// <summary>The boxes that hold geometry of <paramref name="count"/> indices from <paramref name="first"/> on, whole
    /// parts of the list <paramref name="solidEnds"/> describes (<see cref="ChunkIndexRanges.FacingRuns"/>).</summary>
    public ulong MaskOf(int first, int count, in FaceBucketEnds solidEnds)
    {
        var mask = 0ul;
        var start = 0;
        for (var part = 0; part < RestPart; part++)
        {
            if (start >= first && start < first + count) mask |= _masks[part];
            start = solidEnds[part];
        }

        return first + count > start ? mask | _masks[RestPart] : mask;
    }

    // The box a quad can be drawn in, the wind's reach and a passing body's push included
    private static void QuadBox(ReadOnlySpan<Vertex> vertices, ReadOnlySpan<uint> quad, out Vector3 min, out Vector3 max)
    {
        min = new Vector3(float.MaxValue);
        max = new Vector3(float.MinValue);
        foreach (var index in quad)
        {
            ref readonly var vertex = ref vertices[(int)index];
            var reach = new Vector3(vertex.IsSwaying ? ShadowCasterCull.SwayReachBlocks + Slack : Slack);
            var (pushedLow, pushedHigh) = FloraPush.ReachOf(vertex);
            min = Vector3.Min(min, vertex.Position - reach + pushedLow);
            max = Vector3.Max(max, vertex.Position + reach + pushedHigh);
        }
    }

    // The grid boxes from a to b, both in boxes from the bounds' low corner
    private static ulong Boxes(Vector3 a, Vector3 b)
    {
        int x0 = Slot(a.X), x1 = Slot(b.X), y0 = Slot(a.Y), y1 = Slot(b.Y), z0 = Slot(a.Z), z1 = Slot(b.Z);
        var mask = 0ul;
        for (var x = x0; x <= x1; x++)
        for (var y = y0; y <= y1; y++)
        for (var z = z0; z <= z1; z++)
            mask |= 1ul << (x * Grid + y) * Grid + z;
        return mask;
    }

    private static int Slot(float at) => Math.Clamp((int)MathF.Floor(at), 0, Grid - 1);

    // Rounded outward, so the bounds hold every point of the box they came from
    private static uint Pack(Vector3 corner, bool up)
    {
        var steps = (corner - new Vector3(Origin)) / Unit;
        return Step(steps.X) | Step(steps.Y) << 8 | Step(steps.Z) << 16;

        uint Step(float value) => (uint)Math.Clamp(up ? MathF.Ceiling(value) : MathF.Floor(value), 0f, 255f);
    }
}
